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
    private readonly SemaphoreSlim _syncLock = new(1, 1);
    private DateTimeOffset _lastManualSyncUtc = DateTimeOffset.MinValue;
    private DateTimeOffset _lastAthletesSyncUtc = DateTimeOffset.MinValue;

    public FisSyncService(SqliteRepository repo, HttpClient httpClient, ILogger<FisSyncService> logger)
    {
        _repo = repo;
        _httpClient = httpClient;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Initial startup sync shortly after boot
        try
        {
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

            foreach (var fisEventId in distinctFisEventIds)
            {
                var eventUrl = $"https://www.fis-ski.com/DB/general/event-details.html?sectorcode=JP&eventid={fisEventId}&seasoncode=2027";
                var eventHtml = await FetchHtmlSafeAsync(eventUrl, ct);
                if (string.IsNullOrEmpty(eventHtml))
                {
                    continue;
                }

                foreach (var sched in FisHtmlParser.ParseEventSchedule(eventHtml))
                {
                    _repo.UpdateEventSchedule(sched.FisRaceId, sched.StartsAtUtc, sched.FisCodex, sched.IsCancelled);
                }
            }

            // Reload events after potential schedule updates, sync individual hills first, then Overall last
            events = _repo.GetAllEvents();
            var orderedForResults = events
                .OrderBy(e => e.EventType == EventType.Overall ? 1 : 0)
                .ThenBy(e => e.SortOrder)
                .ToList();

            var bischofshofenOfficial = events.Any(e => e.Id == "bischofshofen-comp" && e.Status == EventStatus.Official);

            foreach (var ev in orderedForResults)
            {
                // Skip already-official single races unless forced
                if (!force && ev.Status == EventStatus.Official && ev.EventType != EventType.Overall)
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
                    if (ev.Id == "bischofshofen-comp")
                    {
                        bischofshofenOfficial = true;
                    }

                    var targetStatus = ev.EventType == EventType.Overall && !bischofshofenOfficial
                        ? EventStatus.Provisional
                        : EventStatus.Official;

                    _repo.SaveEventResults(ev.Id, parsed.RankedResults, targetStatus, nowUtc);
                    updatedResults++;
                }
                else
                {
                    _repo.TouchEventSyncTime(ev.Id, nowUtc);
                }
            }

            var msg = $"Zsynchronizowano z fis-ski.com ({(updatedAthletes > 0 ? $"{updatedAthletes} skoczków PŚ, " : "")}zaktualizowano {updatedResults} tabel wyników).";
            _repo.LogSync("OK", msg, nowUtc);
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
