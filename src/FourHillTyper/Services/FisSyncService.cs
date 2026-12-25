using FourHillTyper.Data;
using FourHillTyper.Models;

namespace FourHillTyper.Services;

public sealed class FisSyncService : BackgroundService
{
    private const string WcStandings2027Url =
        "https://www.fis-ski.com/DB/ski-jumping/cup-standings.html?sectorcode=JP&seasoncode=2027&cupcode=WC&gendercode=M";

    private const string WcStandings2026Url =
        "https://www.fis-ski.com/DB/ski-jumping/cup-standings.html?sectorcode=JP&seasoncode=2026&cupcode=WC&gendercode=M";

    private readonly SqliteRepository _repo;
    private readonly HttpClient _httpClient;
    private readonly ILogger<FisSyncService> _logger;
    private readonly GoogleSheetsBackupService? _sheetsBackup;
    private readonly SemaphoreSlim _syncLock = new(1, 1);
    private readonly SemaphoreSlim _nationSyncLock = new(1, 1);
    private DateTimeOffset _lastManualSyncUtc = DateTimeOffset.MinValue;
    private DateTimeOffset _lastAthletesSyncUtc = DateTimeOffset.MinValue;

    public FisSyncService(
        SqliteRepository repo,
        HttpClient httpClient,
        ILogger<FisSyncService> logger,
        GoogleSheetsBackupService? sheetsBackup = null)
    {
        _repo = repo;
        _httpClient = httpClient;
        _logger = logger;
        _sheetsBackup = sheetsBackup;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Wait for Google Sheets startup reconciliation (capped at 25s) before initial FIS sync
        try
        {
            if (_sheetsBackup is not null && _sheetsBackup.IsEnabled)
            {
                using var waitCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                waitCts.CancelAfter(TimeSpan.FromSeconds(25));
                try
                {
                    await _sheetsBackup.WaitForStartupReconcileAsync(waitCts.Token);
                }
                catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
                {
                    _logger.LogWarning("Timed out waiting for startup Google Sheets reconciliation; proceeding with FIS sync");
                }
            }

            await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
            await SyncAllAsync(force: true, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Initial FIS sync encountered an error");
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = GetNextPollDelay(DateTimeOffset.UtcNow);
            try
            {
                await Task.Delay(delay, stoppingToken);
                await SyncAllAsync(force: false, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Background FIS sync cycle failed");
            }
        }
    }

    public async Task<(bool Ran, string Message)> TriggerManualSyncAsync(CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        if (now - _lastManualSyncUtc < TimeSpan.FromSeconds(45))
        {
            var waitSec = (int)Math.Ceiling(45 - (now - _lastManualSyncUtc).TotalSeconds);
            return (false, $"Synchronizacja wykonana niedawno — poczekaj {waitSec} s przed ponowną aktualizacją z FIS.");
        }

        _lastManualSyncUtc = now;
        var summary = await SyncAllAsync(force: true, ct);
        return (true, summary);
    }

    public async Task<(bool Ok, IReadOnlyList<AthleteRecord> Athletes, string? ErrorMessage)> GetOrFetchActiveNationAthletesAsync(
        string nation,
        CancellationToken ct = default)
    {
        var normalized = nation.Trim().ToUpperInvariant();
        var nowUtc = DateTimeOffset.UtcNow;
        var cacheTtl = TimeSpan.FromHours(12);

        var lastSync = _repo.GetNationRosterSyncTime(normalized);
        if (lastSync.HasValue && nowUtc - lastSync.Value < cacheTtl)
        {
            return (true, _repo.GetAthletesByNation(normalized), null);
        }

        if (!await _nationSyncLock.WaitAsync(TimeSpan.FromSeconds(15), ct))
        {
            return (false, [], $"Trwa pobieranie listy skoczków ({normalized}) z FIS. Spróbuj ponownie za chwilę.");
        }

        try
        {
            lastSync = _repo.GetNationRosterSyncTime(normalized);
            if (lastSync.HasValue && DateTimeOffset.UtcNow - lastSync.Value < cacheTtl)
            {
                return (true, _repo.GetAthletesByNation(normalized), null);
            }

            var url = $"https://www.fis-ski.com/DB/ski-jumping/biographies.html?sectorcode=JP&gendercode=M&nationcode={Uri.EscapeDataString(normalized)}&status=O&search=true&limit=2000";
            var html = await FetchHtmlSafeAsync(url, ct);
            if (string.IsNullOrEmpty(html))
            {
                if (lastSync.HasValue)
                {
                    return (true, _repo.GetAthletesByNation(normalized), null);
                }

                return (false, [], $"Nie udało się pobrać listy skoczków ({normalized}) z fis-ski.com. Spróbuj ponownie za chwilę.");
            }

            var parsed = FisHtmlParser.ParseActiveBiographies(html, normalized);
            if (parsed.Count > 0)
            {
                _repo.UpsertAthletes(parsed, overwriteWcStats: false);
            }

            _repo.RecordNationRosterSync(normalized, parsed.Count, DateTimeOffset.UtcNow);
            return (true, _repo.GetAthletesByNation(normalized), null);
        }
        finally
        {
            _nationSyncLock.Release();
        }
    }

    public async Task<string> SyncAllAsync(bool force, CancellationToken ct = default)
    {
        if (!await _syncLock.WaitAsync(TimeSpan.FromSeconds(5), ct))
        {
            return "Synchronizacja FIS jest już w toku.";
        }

        var nowUtc = DateTimeOffset.UtcNow;
        try
        {
            var updatedAthletes = 0;
            var updatedResults = 0;

            // 1. Sync World Cup athletes (2026/2027 current rankings + 2025/2026 roster for returning jumpers)
            if (force || nowUtc - _lastAthletesSyncUtc >= TimeSpan.FromHours(3))
            {
                var html2026 = await FetchHtmlSafeAsync(WcStandings2026Url, ct);
                if (!string.IsNullOrEmpty(html2026))
                {
                    var athletes2026 = FisHtmlParser.ParseCupStandings(html2026, includeWcStats: false);
                    if (athletes2026.Count > 0)
                    {
                        _repo.UpsertAthletes(athletes2026, overwriteWcStats: false);
                    }
                }

                var html2027 = await FetchHtmlSafeAsync(WcStandings2027Url, ct);
                if (!string.IsNullOrEmpty(html2027))
                {
                    var athletes2027 = FisHtmlParser.ParseCupStandings(html2027, includeWcStats: true);
                    if (athletes2027.Count > 0)
                    {
                        _repo.UpsertAthletes(athletes2027, overwriteWcStats: true);
                        updatedAthletes = athletes2027.Count;
                        _lastAthletesSyncUtc = nowUtc;
                    }
                }
            }

            // 2. Sync Event Schedules across the 4 hills (63030, 63031, 63032, 63033)
            var events = _repo.GetAllEvents();
            var distinctFisEventIds = events
                .Where(e => e.EventType != EventType.Overall)
                .Select(e => e.FisEventId)
                .Distinct()
                .ToList();

            var discoveredEvents = 0;
            foreach (var fisEventId in distinctFisEventIds)
            {
                var eventUrl = $"https://www.fis-ski.com/DB/general/event-details.html?sectorcode=JP&eventid={fisEventId}&seasoncode=2027";
                var eventHtml = await FetchHtmlSafeAsync(eventUrl, ct);
                if (string.IsNullOrEmpty(eventHtml))
                {
                    continue;
                }

                discoveredEvents += SyncHillScheduleItems(_repo, fisEventId, FisHtmlParser.ParseEventSchedule(eventHtml));
            }

            // Reload events after potential schedule updates/discoveries; sync non-overall races first
            events = _repo.GetAllEvents();
            var nonOverallEvents = events
                .Where(e => e.EventType != EventType.Overall)
                .OrderBy(e => e.StartsAtUtc)
                .ThenBy(e => e.SortOrder)
                .ToList();

            foreach (var ev in nonOverallEvents)
            {
                if (ev.Status == EventStatus.Cancelled)
                {
                    continue;
                }

                // Skip already-official single races unless forced
                if (!force && ev.Status == EventStatus.Official)
                {
                    continue;
                }

                // Avoid polling race pages that are still > 36 hours in the future unless forced (startlists appear ~24h before)
                if (!force && ev.StartsAtUtc - nowUtc > TimeSpan.FromHours(36))
                {
                    continue;
                }

                var raceHtml = await FetchHtmlSafeAsync(ev.FisResultsUrl, ct);
                if (string.IsNullOrEmpty(raceHtml))
                {
                    continue;
                }

                var parsed = FisHtmlParser.ParseRaceResults(raceHtml);
                if (parsed.DiscoveredAthletes.Count > 0)
                {
                    _repo.UpsertAthletes(parsed.DiscoveredAthletes, overwriteWcStats: false);
                }

                if (parsed.HasOfficialResults)
                {
                    _repo.SaveEventResults(ev.Id, parsed.RankedResults, EventStatus.Official, nowUtc);
                    updatedResults++;
                }
                else
                {
                    _repo.TouchEventSyncTime(ev.Id, nowUtc);
                }
            }

            // Reload events to check tournament completion across all competitions (original + replacement)
            events = _repo.GetAllEvents();
            var tournamentComplete = IsTournamentComplete(events);
            var overallEv = events.FirstOrDefault(e => e.EventType == EventType.Overall);
            if (overallEv is not null && (force || overallEv.StartsAtUtc - nowUtc <= TimeSpan.FromHours(36) || tournamentComplete))
            {
                var overallHtml = await FetchHtmlSafeAsync(overallEv.FisResultsUrl, ct);
                if (!string.IsNullOrEmpty(overallHtml))
                {
                    var parsed = FisHtmlParser.ParseRaceResults(overallHtml);
                    if (parsed.DiscoveredAthletes.Count > 0)
                    {
                        _repo.UpsertAthletes(parsed.DiscoveredAthletes, overwriteWcStats: false);
                    }

                    if (parsed.HasOfficialResults)
                    {
                        var targetStatus = tournamentComplete ? EventStatus.Official : EventStatus.Provisional;
                        _repo.SaveEventResults(overallEv.Id, parsed.RankedResults, targetStatus, nowUtc);
                        updatedResults++;
                    }
                    else
                    {
                        _repo.TouchEventSyncTime(overallEv.Id, nowUtc);
                    }
                }
                else if (tournamentComplete &&
                         overallEv.Status == EventStatus.Provisional &&
                         _repo.GetEventResults(overallEv.Id).Count >= 10)
                {
                    _repo.UpdateEventStatus(overallEv.Id, EventStatus.Official, nowUtc);
                }
            }

            var extraPart = discoveredEvents > 0 ? $"wykryto {discoveredEvents} dod. zawodów, " : "";
            var msg = $"Zsynchronizowano z fis-ski.com ({(updatedAthletes > 0 ? $"{updatedAthletes} skoczków PŚ, " : "")}{extraPart}zaktualizowano {updatedResults} tabel wyników).";
            _repo.LogSync("OK", msg, nowUtc);
            if (discoveredEvents > 0 || updatedResults > 0)
            {
                _sheetsBackup?.ScheduleExport("fis-sync");
            }

            return msg;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "FIS sync failed");
            var err = $"Błąd synchronizacji FIS: {ex.Message}";
            _repo.LogSync("WARN", err, nowUtc);
            return err;
        }
        finally
        {
            _syncLock.Release();
        }
    }

    public static bool IsTournamentComplete(IReadOnlyList<TournamentEvent> events)
    {
        var competitions = events
            .Where(e => e.EventType == EventType.Competition)
            .ToList();
        return competitions.Count > 0 &&
               competitions.Any(c => c.Status == EventStatus.Official) &&
               competitions.All(c => c.Status is EventStatus.Official or EventStatus.Cancelled);
    }

    public static int SyncHillScheduleItems(
        SqliteRepository repo,
        int fisEventId,
        IReadOnlyList<ParsedScheduleItem> scheduleItems)
    {
        var events = repo.GetAllEvents();
        var byRaceId = events.ToDictionary(e => e.FisRaceId);
        var hillTemplate = events.FirstOrDefault(e => e.FisEventId == fisEventId && e.HillOrder > 0);
        var discoveredCount = 0;

        foreach (var sched in scheduleItems)
        {
            if (byRaceId.TryGetValue(sched.FisRaceId, out var existing))
            {
                DateTimeOffset? resolvedStarts = sched.StartsAtUtc;
                if (resolvedStarts is null && sched.RaceDateCet.HasValue)
                {
                    var existingCet = CentralEuropeanTime.ToCet(existing.StartsAtUtc);
                    if (DateOnly.FromDateTime(existingCet.DateTime) != sched.RaceDateCet.Value)
                    {
                        resolvedStarts = CentralEuropeanTime.FromLocalCet(
                            sched.RaceDateCet.Value.Year,
                            sched.RaceDateCet.Value.Month,
                            sched.RaceDateCet.Value.Day,
                            existingCet.Hour,
                            existingCet.Minute);
                    }
                }

                repo.UpdateEventSchedule(sched.FisRaceId, resolvedStarts, sched.FisCodex, sched.IsCancelled);
            }
            else if (hillTemplate is not null && !sched.IsCancelled && sched.IsMensIndividualReplacementCandidate)
            {
                var isQuali = string.Equals(sched.CategoryCode, "QUA", StringComparison.OrdinalIgnoreCase) ||
                              (sched.DisciplineTitle?.Contains("Qualification", StringComparison.OrdinalIgnoreCase) == true);
                var eventType = isQuali ? EventType.Qualification : EventType.Competition;
                var startsAtUtc = sched.StartsAtUtc ?? CentralEuropeanTime.FromLocalCet(
                    sched.RaceDateCet!.Value.Year,
                    sched.RaceDateCet.Value.Month,
                    sched.RaceDateCet.Value.Day,
                    16,
                    30);

                var hillSlug = hillTemplate.HillOrder switch
                {
                    1 => "oberstdorf",
                    2 => "gapa",
                    3 => "innsbruck",
                    4 => "bischofshofen",
                    _ => $"hill{hillTemplate.HillOrder}"
                };
                var newId = $"{hillSlug}-{(isQuali ? "quali" : "comp")}-{sched.FisRaceId}";
                var hsTag = hillTemplate.HillName
                    .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .LastOrDefault(p => p.StartsWith("HS", StringComparison.OrdinalIgnoreCase)) ?? "";
                var newTitle = isQuali
                    ? $"{hillTemplate.Venue} · Kwalifikacje dodatkowe"
                    : string.IsNullOrEmpty(hsTag)
                        ? $"{hillTemplate.Venue} · Konkurs dodatkowy"
                        : $"{hillTemplate.Venue} · Konkurs dodatkowy {hsTag}";

                var nextSortOrder = events
                    .Where(e => e.HillOrder == hillTemplate.HillOrder)
                    .Select(e => e.SortOrder)
                    .DefaultIfEmpty(hillTemplate.HillOrder * 2)
                    .Max() + 1 + discoveredCount;

                var discovered = new TournamentEvent(
                    Id: newId,
                    FisEventId: fisEventId,
                    FisRaceId: sched.FisRaceId,
                    FisCodex: sched.FisCodex ?? "",
                    EventType: eventType,
                    HillOrder: hillTemplate.HillOrder,
                    SortOrder: nextSortOrder,
                    Venue: hillTemplate.Venue,
                    Country: hillTemplate.Country,
                    HillName: hillTemplate.HillName,
                    Title: newTitle,
                    StartsAtUtc: startsAtUtc,
                    Status: EventStatus.Upcoming,
                    LastSyncedAtUtc: null);

                if (repo.InsertDiscoveredEvent(discovered))
                {
                    byRaceId[sched.FisRaceId] = discovered;
                    discoveredCount++;
                }
            }
        }

        return discoveredCount;
    }

    private TimeSpan GetNextPollDelay(DateTimeOffset nowUtc)
    {
        var events = _repo.GetAllEvents();
        // Poll faster (every 3 minutes) during active race window (-15 min to +4 hours after any non-official event start)
        var inActiveRaceWindow = events.Any(e =>
            e.Status != EventStatus.Official &&
            e.Status != EventStatus.Cancelled &&
            nowUtc >= e.StartsAtUtc - TimeSpan.FromMinutes(15) &&
            nowUtc <= e.StartsAtUtc + TimeSpan.FromHours(4));

        return inActiveRaceWindow ? TimeSpan.FromMinutes(3) : TimeSpan.FromMinutes(15);
    }

    private async Task<string?> FetchHtmlSafeAsync(string url, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("User-Agent", "FourHillTournamentTyper/1.0 (+https://www.fis-ski.com)");
            req.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml");

            using var resp = await _httpClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!resp.IsSuccessStatusCode)
            {
                _logger.LogWarning("FIS returned HTTP {StatusCode} for {Url}", (int)resp.StatusCode, url);
                return null;
            }

            return await resp.Content.ReadAsStringAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to fetch {Url}", url);
            return null;
        }
    }
}
