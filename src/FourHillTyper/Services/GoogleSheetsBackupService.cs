using System.Globalization;
using FourHillTyper.Data;
using FourHillTyper.Models;

namespace FourHillTyper.Services;

public sealed record GoogleSheetsBackupOptions(
    string BackupSheetId,
    string UsersSheetId,
    TimeSpan Interval)
{
    public bool HasBackupSheet => !string.IsNullOrWhiteSpace(BackupSheetId);
    public bool HasUsersSheet => !string.IsNullOrWhiteSpace(UsersSheetId);
    public bool IsEnabled => HasBackupSheet || HasUsersSheet;

    public static GoogleSheetsBackupOptions FromEnvironment()
    {
        var backupId = Environment.GetEnvironmentVariable("GOOGLE_BACKUP_SHEET_ID")?.Trim() ?? "";
        var usersId = Environment.GetEnvironmentVariable("GOOGLE_USERS_SHEET_ID")?.Trim() ?? "";
        var intervalRaw = Environment.GetEnvironmentVariable("GOOGLE_BACKUP_INTERVAL_MINUTES")?.Trim();
        var minutes = 30;
        if (int.TryParse(intervalRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) && parsed >= 1)
        {
            minutes = parsed;
        }

        return new GoogleSheetsBackupOptions(backupId, usersId, TimeSpan.FromMinutes(minutes));
    }
}

public sealed class GoogleSheetsBackupService : BackgroundService
{
    public const string TabLeaderboard = "Klasyfikacja";
    public const string TabPredictions = "Typy";
    public const string TabResults = "Wyniki_FIS";
    public const string TabEvents = "Wydarzenia";
    public const string TabUsers = "Uzytkownicy";

    private static readonly string[] BackupTabs = [TabLeaderboard, TabPredictions, TabResults, TabEvents];
    private static readonly string[] UsersTabs = [TabUsers];
    private static readonly TimeSpan DebounceDelay = TimeSpan.FromSeconds(20);

    private readonly SqliteRepository _repo;
    private readonly IGoogleSheetsClient _client;
    private readonly GoogleSheetsBackupOptions _options;
    private readonly ILogger<GoogleSheetsBackupService> _logger;

    private readonly SemaphoreSlim _syncLock = new(1, 1);
    private readonly SemaphoreSlim _wakeSignal = new(0, 1);
    private readonly TaskCompletionSource _startupReconcileTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private volatile bool _isDirty;
    private long _lastDirtyTickUtc;

    public GoogleSheetsBackupService(
        SqliteRepository repo,
        IGoogleSheetsClient client,
        GoogleSheetsBackupOptions options,
        ILogger<GoogleSheetsBackupService> logger)
    {
        _repo = repo;
        _client = client;
        _options = options;
        _logger = logger;

        if (_options.HasBackupSheet &&
            _options.HasUsersSheet &&
            string.Equals(_options.BackupSheetId, _options.UsersSheetId, StringComparison.Ordinal))
        {
            _logger.LogWarning(
                "GOOGLE_BACKUP_SHEET_ID and GOOGLE_USERS_SHEET_ID point to the same spreadsheet. Use two separate spreadsheets so password hashes are never exposed in a shared backup sheet.");
        }
    }

    public bool IsEnabled => _options.IsEnabled;

    public Task WaitForStartupReconcileAsync(CancellationToken ct = default)
    {
        if (!_options.IsEnabled)
        {
            return Task.CompletedTask;
        }

        return _startupReconcileTcs.Task.WaitAsync(ct);
    }

    public void ScheduleExport(string reason)
    {
        if (!_options.IsEnabled)
        {
            return;
        }

        _isDirty = true;
        Interlocked.Exchange(ref _lastDirtyTickUtc, DateTimeOffset.UtcNow.UtcTicks);
        try
        {
            if (_wakeSignal.CurrentCount == 0)
            {
                _wakeSignal.Release();
            }
        }
        catch (SemaphoreFullException)
        {
            // Already signaled
        }

        _logger.LogDebug("Queued Google Sheets backup ({Reason})", reason);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.IsEnabled)
        {
            _startupReconcileTcs.TrySetResult();
            return;
        }

        try
        {
            await ReconcileAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            _startupReconcileTcs.TrySetResult();
            return;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Startup Google Sheets reconciliation failed; continuing with local SQLite state");
        }
        finally
        {
            _startupReconcileTcs.TrySetResult();
        }

        var nextPeriodicUtc = DateTimeOffset.UtcNow + _options.Interval;

        while (!stoppingToken.IsCancellationRequested)
        {
            var now = DateTimeOffset.UtcNow;
            TimeSpan waitDelay;

            if (_isDirty)
            {
                var dirtyAt = new DateTimeOffset(Interlocked.Read(ref _lastDirtyTickUtc), TimeSpan.Zero);
                var dueAt = dirtyAt + DebounceDelay;
                waitDelay = dueAt > now ? dueAt - now : TimeSpan.Zero;
            }
            else
            {
                waitDelay = nextPeriodicUtc > now ? nextPeriodicUtc - now : TimeSpan.Zero;
            }

            if (waitDelay > TimeSpan.Zero)
            {
                try
                {
                    await _wakeSignal.WaitAsync(waitDelay, stoppingToken);
                    // If woken because dirty, re-loop to honor full debounce window
                    continue;
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }

            var exportReason = _isDirty ? "debounced-change" : "periodic";
            _isDirty = false;
            try
            {
                await ExportNowAsync(stoppingToken);
                _logger.LogInformation("Google Sheets backup completed ({Reason})", exportReason);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                _isDirty = true;
                break;
            }
            catch (Exception ex)
            {
                _isDirty = true;
                _logger.LogWarning(ex, "Google Sheets backup failed ({Reason}); will retry on next cycle", exportReason);
                nextPeriodicUtc = DateTimeOffset.UtcNow + TimeSpan.FromMinutes(2);
                continue;
            }

            nextPeriodicUtc = DateTimeOffset.UtcNow + _options.Interval;
        }

        // Best-effort final flush on graceful shutdown
        if (_isDirty)
        {
            try
            {
                using var shutdownCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await ExportNowAsync(shutdownCts.Token);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Final shutdown Google Sheets backup failed");
            }
        }
    }

    public async Task ReconcileAsync(CancellationToken ct = default)
    {
        if (!_options.IsEnabled)
        {
            return;
        }

        await _syncLock.WaitAsync(ct);
        try
        {
            var usersLocalAhead = false;
            var usersImported = 0;

            // Step A: Private Users Sheet (must run before predictions due to user FK)
            if (_options.HasUsersSheet)
            {
                await _client.EnsureTabsExistAsync(_options.UsersSheetId, UsersTabs, ct);
                var tabs = await _client.ReadTabsAsync(_options.UsersSheetId, UsersTabs, ct);
                var userRows = tabs.GetValueOrDefault(TabUsers) ?? [];
                (usersImported, usersLocalAhead) = ReconcileUsersFromSheet(userRows);
                if (userRows.Count <= 1 && _repo.GetAllUsers().Count > 0)
                {
                    usersLocalAhead = true;
                }
            }

            var mainLocalAhead = false;
            var mainImported = false;

            // Step B: Main Shareable Backup Sheet (Events -> Results -> Predictions)
            if (_options.HasBackupSheet)
            {
                await _client.EnsureTabsExistAsync(_options.BackupSheetId, BackupTabs, ct);
                var tabs = await _client.ReadTabsAsync(_options.BackupSheetId, BackupTabs, ct);

                var eventRows = tabs.GetValueOrDefault(TabEvents) ?? [];
                var resultRows = tabs.GetValueOrDefault(TabResults) ?? [];
                var pickRows = tabs.GetValueOrDefault(TabPredictions) ?? [];
                var leaderboardRows = tabs.GetValueOrDefault(TabLeaderboard) ?? [];

                // Snapshot event sync times BEFORE ReconcileEventsFromSheet updates events.last_synced_at
                // so ReconcileResultsFromSheet compares Sheet results against the actual age of local results.
                var preEventSyncTimes = _repo.GetAllEvents()
                    .ToDictionary(e => e.Id, e => e.LastSyncedAtUtc, StringComparer.Ordinal);

                var (eventsImported, eventsLocalAhead) = ReconcileEventsFromSheet(eventRows);
                var (resultsImported, resultsLocalAhead) = ReconcileResultsFromSheet(resultRows, preEventSyncTimes);
                var (picksImported, picksLocalAhead) = ReconcilePredictionsFromSheet(pickRows);

                mainImported = eventsImported > 0 || resultsImported > 0 || picksImported > 0;
                mainLocalAhead = eventsLocalAhead ||
                                 resultsLocalAhead ||
                                 picksLocalAhead ||
                                 leaderboardRows.Count <= 1 ||
                                 eventRows.Count <= 1 ||
                                 (usersImported > 0 && picksImported > 0);
            }

            // Step C: Even up discrepancies back to Sheets
            if (_options.HasUsersSheet && usersLocalAhead)
            {
                var usersExport = BuildUsersTabRows();
                await _client.WriteTabsAsync(_options.UsersSheetId, usersExport, ct);
            }

            if (_options.HasBackupSheet && (mainLocalAhead || mainImported))
            {
                var backupExport = BuildBackupTabsRows();
                await _client.WriteTabsAsync(_options.BackupSheetId, backupExport, ct);
            }

            _isDirty = false;
            _logger.LogInformation(
                "Google Sheets reconciliation complete (users imported={UsersImp}, users pushed={UsersPush}, main imported={MainImp}, main pushed={MainPush})",
                usersImported,
                usersLocalAhead,
                mainImported,
                mainLocalAhead || mainImported);
        }
        finally
        {
            _syncLock.Release();
        }
    }

    public async Task ExportNowAsync(CancellationToken ct = default)
    {
        if (!_options.IsEnabled)
        {
            return;
        }

        await _syncLock.WaitAsync(ct);
        try
        {
            if (_options.HasUsersSheet)
            {
                await _client.EnsureTabsExistAsync(_options.UsersSheetId, UsersTabs, ct);
                await _client.WriteTabsAsync(_options.UsersSheetId, BuildUsersTabRows(), ct);
            }

            if (_options.HasBackupSheet)
            {
                await _client.EnsureTabsExistAsync(_options.BackupSheetId, BackupTabs, ct);
                await _client.WriteTabsAsync(_options.BackupSheetId, BuildBackupTabsRows(), ct);
            }
        }
        finally
        {
            _syncLock.Release();
        }
    }

    private (int Imported, bool LocalAhead) ReconcileUsersFromSheet(List<List<string>> rows)
    {
        var localUsers = _repo.GetAllUsers();
        var localByUsername = localUsers.ToDictionary(u => u.Username, StringComparer.OrdinalIgnoreCase);
        var seenInSheet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var imported = 0;
        var localAhead = false;

        foreach (var row in rows.Skip(1))
        {
            var username = Cell(row, 0).Trim();
            var displayName = Cell(row, 1).Trim();
            var passwordHash = Cell(row, 2).Trim();
            if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(passwordHash))
            {
                continue;
            }

            if (string.IsNullOrEmpty(displayName))
            {
                displayName = username;
            }

            if (!TryParseUtc(Cell(row, 3), out var createdAt))
            {
                createdAt = DateTimeOffset.UtcNow;
            }

            if (!TryParseUtc(Cell(row, 4), out var updatedAt))
            {
                updatedAt = createdAt;
            }

            seenInSheet.Add(username);

            if (!localByUsername.TryGetValue(username, out var local))
            {
                _repo.UpsertReconciledUser(username, displayName, passwordHash, createdAt, updatedAt);
                imported++;
                continue;
            }

            var localUpdated = local.EffectiveUpdatedAtUtc;
            if (updatedAt > localUpdated)
            {
                _repo.UpsertReconciledUser(username, displayName, passwordHash, createdAt, updatedAt);
                imported++;
            }
            else if (localUpdated > updatedAt ||
                     !string.Equals(local.DisplayName, displayName, StringComparison.Ordinal) ||
                     !string.Equals(local.PasswordHash, passwordHash, StringComparison.Ordinal))
            {
                localAhead = true;
            }
        }

        if (localUsers.Any(u => !seenInSheet.Contains(u.Username)))
        {
            localAhead = true;
        }

        return (imported, localAhead);
    }

    private (int Imported, bool LocalAhead) ReconcileEventsFromSheet(List<List<string>> rows)
    {
        var localEvents = _repo.GetAllEvents();
        var localById = localEvents.ToDictionary(e => e.Id, StringComparer.Ordinal);
        var localByRaceId = localEvents.ToDictionary(e => e.FisRaceId);
        var seenLocalIds = new HashSet<string>(StringComparer.Ordinal);

        var imported = 0;
        var localAhead = false;

        foreach (var row in rows.Skip(1))
        {
            var id = Cell(row, 0).Trim();
            if (string.IsNullOrEmpty(id) ||
                !int.TryParse(Cell(row, 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out var fisEventId) ||
                !int.TryParse(Cell(row, 2), NumberStyles.Integer, CultureInfo.InvariantCulture, out var fisRaceId) ||
                !int.TryParse(Cell(row, 4), NumberStyles.Integer, CultureInfo.InvariantCulture, out var eventTypeInt) ||
                !int.TryParse(Cell(row, 5), NumberStyles.Integer, CultureInfo.InvariantCulture, out var hillOrder) ||
                !int.TryParse(Cell(row, 6), NumberStyles.Integer, CultureInfo.InvariantCulture, out var sortOrder) ||
                !TryParseUtc(Cell(row, 11), out var startsAtUtc) ||
                !int.TryParse(Cell(row, 12), NumberStyles.Integer, CultureInfo.InvariantCulture, out var statusInt))
            {
                continue;
            }

            if (!Enum.IsDefined(typeof(EventType), eventTypeInt) || !Enum.IsDefined(typeof(EventStatus), statusInt))
            {
                continue;
            }

            DateTimeOffset? lastSyncedAt = TryParseUtc(Cell(row, 13), out var parsedSync) ? parsedSync : null;
            var sheetEv = new TournamentEvent(
                Id: id,
                FisEventId: fisEventId,
                FisRaceId: fisRaceId,
                FisCodex: Cell(row, 3).Trim(),
                EventType: (EventType)eventTypeInt,
                HillOrder: hillOrder,
                SortOrder: sortOrder,
                Venue: Cell(row, 7).Trim(),
                Country: Cell(row, 8).Trim(),
                HillName: Cell(row, 9).Trim(),
                Title: Cell(row, 10).Trim(),
                StartsAtUtc: startsAtUtc,
                Status: (EventStatus)statusInt,
                LastSyncedAtUtc: lastSyncedAt);

            if (!localById.TryGetValue(id, out var local) && !localByRaceId.TryGetValue(fisRaceId, out local))
            {
                _repo.UpsertReconciledEvent(sheetEv);
                imported++;
                continue;
            }

            seenLocalIds.Add(local.Id);

            var sheetSynced = sheetEv.LastSyncedAtUtc ?? DateTimeOffset.MinValue;
            var localSynced = local.LastSyncedAtUtc ?? DateTimeOffset.MinValue;

            if (sheetSynced > localSynced ||
                (sheetSynced == localSynced &&
                 (sheetEv.Status > local.Status ||
                  (local.LastSyncedAtUtc is null && sheetEv.Status == EventStatus.Cancelled && local.Status == EventStatus.Upcoming))))
            {
                _repo.UpsertReconciledEvent(sheetEv);
                imported++;
            }
            else if (localSynced > sheetSynced ||
                     local.Status != sheetEv.Status ||
                     local.StartsAtUtc != sheetEv.StartsAtUtc ||
                     !string.Equals(local.FisCodex, sheetEv.FisCodex, StringComparison.Ordinal))
            {
                localAhead = true;
            }
        }

        if (localEvents.Any(e => !seenLocalIds.Contains(e.Id)))
        {
            localAhead = true;
        }

        return (imported, localAhead);
    }

    private (int Imported, bool LocalAhead) ReconcileResultsFromSheet(
        List<List<string>> rows,
        IReadOnlyDictionary<string, DateTimeOffset?> preEventSyncTimes)
    {
        var localEvents = _repo.GetAllEvents().ToDictionary(e => e.Id, StringComparer.Ordinal);
        var localResultsByEvent = _repo.GetAllResultsByEvent();

        var parsedGroups = new Dictionary<string, (EventStatus Status, DateTimeOffset SyncedAt, List<(AthleteRecord Athlete, int Rank, string PointsText)> Rows)>(StringComparer.Ordinal);

        foreach (var row in rows.Skip(1))
        {
            var eventId = Cell(row, 0).Trim();
            if (string.IsNullOrEmpty(eventId) ||
                !int.TryParse(Cell(row, 2), NumberStyles.Integer, CultureInfo.InvariantCulture, out var statusInt) ||
                !Enum.IsDefined(typeof(EventStatus), statusInt) ||
                !int.TryParse(Cell(row, 3), NumberStyles.Integer, CultureInfo.InvariantCulture, out var rank) ||
                rank < 1 ||
                !int.TryParse(Cell(row, 4), NumberStyles.Integer, CultureInfo.InvariantCulture, out var competitorId))
            {
                continue;
            }

            var athleteName = Cell(row, 5).Trim();
            if (string.IsNullOrEmpty(athleteName))
            {
                continue;
            }

            var nation = Cell(row, 6).Trim();
            var pointsText = Cell(row, 7).Trim();
            var syncedAt = TryParseUtc(Cell(row, 8), out var ts) ? ts : DateTimeOffset.MinValue;
            var status = (EventStatus)statusInt;

            if (!parsedGroups.TryGetValue(eventId, out var group))
            {
                group = (status, syncedAt, []);
            }
            else
            {
                var mergedSynced = syncedAt > group.SyncedAt ? syncedAt : group.SyncedAt;
                var mergedStatus = status == EventStatus.Official || group.Status == EventStatus.Official
                    ? EventStatus.Official
                    : status;
                group = (mergedStatus, mergedSynced, group.Rows);
            }

            group.Rows.Add((
                new AthleteRecord(competitorId, "", athleteName, nation, null, 0, InCoreRoster: true),
                rank,
                pointsText));
            parsedGroups[eventId] = group;
        }

        var imported = 0;
        var localAhead = false;

        foreach (var (eventId, group) in parsedGroups)
        {
            if (!localEvents.TryGetValue(eventId, out var localEv) || group.Rows.Count == 0)
            {
                continue;
            }

            var localHasResults = localResultsByEvent.TryGetValue(eventId, out var existingRows) && existingRows.Count > 0;
            var localSynced = preEventSyncTimes.TryGetValue(eventId, out var preSync) && preSync.HasValue
                ? preSync.Value
                : DateTimeOffset.MinValue;

            if (!localHasResults ||
                group.SyncedAt > localSynced ||
                (group.SyncedAt == localSynced && group.Status == EventStatus.Official && localEv.Status == EventStatus.Provisional))
            {
                _repo.SaveEventResults(eventId, group.Rows, group.Status, group.SyncedAt == DateTimeOffset.MinValue ? DateTimeOffset.UtcNow : group.SyncedAt);
                imported++;
            }
            else if (localSynced > group.SyncedAt || localEv.Status != group.Status || (existingRows?.Count ?? 0) != group.Rows.Count)
            {
                localAhead = true;
            }
        }

        foreach (var (eventId, rowsInLocal) in localResultsByEvent)
        {
            if (rowsInLocal.Count > 0 && !parsedGroups.ContainsKey(eventId))
            {
                localAhead = true;
            }
        }

        return (imported, localAhead);
    }

    private (int Imported, bool LocalAhead) ReconcilePredictionsFromSheet(List<List<string>> rows)
    {
        var localUsers = _repo.GetAllUsers().ToDictionary(u => u.Username, StringComparer.OrdinalIgnoreCase);
        var localEvents = _repo.GetAllEvents().ToDictionary(e => e.Id, StringComparer.Ordinal);
        var allLocalPicks = _repo.GetAllPredictions();

        var userById = localUsers.Values.ToDictionary(u => u.Id);
        var localGroups = new Dictionary<(string UsernameLower, string EventId), (UserRecord User, TournamentEvent Event, DateTimeOffset UpdatedAt, List<int> OrderedIds)>();

        foreach (var p in allLocalPicks)
        {
            if (!userById.TryGetValue(p.UserId, out var user) || !localEvents.TryGetValue(p.EventId, out var ev))
            {
                continue;
            }

            var key = (user.Username.ToLowerInvariant(), ev.Id);
            if (!localGroups.TryGetValue(key, out var g))
            {
                g = (user, ev, p.UpdatedAtUtc, []);
            }
            else if (p.UpdatedAtUtc > g.UpdatedAt)
            {
                g = (g.User, g.Event, p.UpdatedAtUtc, g.OrderedIds);
            }

            g.OrderedIds.Add(p.CompetitorId);
            localGroups[key] = g;
        }

        var sheetGroups = new Dictionary<(string UsernameLower, string EventId), List<(int Position, AthleteRecord Athlete, DateTimeOffset UpdatedAt)>>();

        foreach (var row in rows.Skip(1))
        {
            var eventId = Cell(row, 0).Trim();
            var username = Cell(row, 2).Trim();
            if (string.IsNullOrEmpty(eventId) ||
                string.IsNullOrEmpty(username) ||
                !int.TryParse(Cell(row, 4), NumberStyles.Integer, CultureInfo.InvariantCulture, out var pos) ||
                !int.TryParse(Cell(row, 5), NumberStyles.Integer, CultureInfo.InvariantCulture, out var competitorId) ||
                !TryParseUtc(Cell(row, 8), out var updatedAt))
            {
                continue;
            }

            var athleteName = Cell(row, 6).Trim();
            if (string.IsNullOrEmpty(athleteName))
            {
                athleteName = $"FIS #{competitorId}";
            }

            var nation = Cell(row, 7).Trim();
            var key = (username.ToLowerInvariant(), eventId);
            if (!sheetGroups.TryGetValue(key, out var list))
            {
                list = [];
                sheetGroups[key] = list;
            }

            list.Add((pos, new AthleteRecord(competitorId, "", athleteName, nation, null, 0, InCoreRoster: false), updatedAt));
        }

        var imported = 0;
        var localAhead = false;

        foreach (var (key, items) in sheetGroups)
        {
            if (!localUsers.TryGetValue(key.UsernameLower, out var user) || !localEvents.TryGetValue(key.EventId, out var ev))
            {
                continue;
            }

            var ordered = items.OrderBy(i => i.Position).ToList();
            if (ordered.Count != ev.MaxPicks)
            {
                continue;
            }

            var validPositions = ordered.Select((item, idx) => item.Position == idx + 1).All(ok => ok);
            var distinctIds = ordered.Select(i => i.Athlete.CompetitorId).Distinct().ToList();
            if (!validPositions || distinctIds.Count != ev.MaxPicks)
            {
                continue;
            }

            var sheetUpdatedAt = ordered.Max(i => i.UpdatedAt);

            if (!localGroups.TryGetValue(key, out var localGroup) || sheetUpdatedAt > localGroup.UpdatedAt)
            {
                _repo.UpsertAthletes(ordered.Select(i => i.Athlete), overwriteWcStats: false);
                _repo.SaveUserPredictions(user.Id, ev.Id, distinctIds, sheetUpdatedAt);
                imported++;
            }
            else if (localGroup.UpdatedAt > sheetUpdatedAt || !localGroup.OrderedIds.SequenceEqual(distinctIds))
            {
                localAhead = true;
            }
        }

        if (localGroups.Keys.Any(k => !sheetGroups.ContainsKey(k)))
        {
            localAhead = true;
        }

        return (imported, localAhead);
    }

    private Dictionary<string, List<List<string>>> BuildUsersTabRows()
    {
        var rows = new List<List<string>>
        {
            new() { "username", "display_name", "password_hash", "created_at_utc", "updated_at_utc" }
        };

        foreach (var u in _repo.GetAllUsers().OrderBy(u => u.Username, StringComparer.OrdinalIgnoreCase))
        {
            rows.Add([
                u.Username,
                u.DisplayName,
                u.PasswordHash,
                FormatUtc(u.CreatedAtUtc),
                FormatUtc(u.EffectiveUpdatedAtUtc)
            ]);
        }

        return new Dictionary<string, List<List<string>>>(StringComparer.Ordinal)
        {
            [TabUsers] = rows
        };
    }

    private Dictionary<string, List<List<string>>> BuildBackupTabsRows()
    {
        var users = _repo.GetAllUsers();
        var usersById = users.ToDictionary(u => u.Id);
        var events = _repo.GetAllEvents();
        var eventsById = events.ToDictionary(e => e.Id, StringComparer.Ordinal);
        var resultsByEvent = _repo.GetAllResultsByEvent();
        var predictions = _repo.GetAllPredictions();

        // 1. Klasyfikacja (human-readable scoreboard)
        var leaderboard = ScoringEngine.BuildLeaderboard(users, events, resultsByEvent, predictions);
        var lbRows = new List<List<string>>
        {
            new()
            {
                "Miejsce", "Nazwa użytkownika", "Gracz", "Kwalifikacje", "4 Skocznie",
                "Klasyfikacja 10x", "Live 4HT", "Trafienia dokładne", "Wysłane typy", "Punkty oficjalne"
            }
        };
        foreach (var entry in leaderboard)
        {
            lbRows.Add([
                entry.Rank.ToString(CultureInfo.InvariantCulture),
                entry.Username,
                entry.DisplayName,
                entry.QualiPoints.ToString(CultureInfo.InvariantCulture),
                entry.CompetitionPoints.ToString(CultureInfo.InvariantCulture),
                entry.OverallPoints.ToString(CultureInfo.InvariantCulture),
                entry.ProvisionalOverallPoints.ToString(CultureInfo.InvariantCulture),
                entry.ExactHits.ToString(CultureInfo.InvariantCulture),
                entry.SubmittedEventsCount.ToString(CultureInfo.InvariantCulture),
                entry.OfficialPoints.ToString(CultureInfo.InvariantCulture)
            ]);
        }

        // 2. Typy (all predictions with exact UTC + readable CET timestamps)
        var pickRows = new List<List<string>>
        {
            new()
            {
                "event_id", "event_title", "username", "display_name", "position",
                "competitor_id", "athlete_name", "nation", "updated_at_utc", "updated_at_cet"
            }
        };
        foreach (var p in predictions)
        {
            if (!usersById.TryGetValue(p.UserId, out var user) || !eventsById.TryGetValue(p.EventId, out var ev))
            {
                continue;
            }

            pickRows.Add([
                p.EventId,
                ev.Title,
                user.Username,
                user.DisplayName,
                p.Position.ToString(CultureInfo.InvariantCulture),
                p.CompetitorId.ToString(CultureInfo.InvariantCulture),
                p.AthleteName,
                p.Nation,
                FormatUtc(p.UpdatedAtUtc),
                CentralEuropeanTime.FormatCet(p.UpdatedAtUtc, includeYear: true)
            ]);
        }

        // 3. Wyniki_FIS
        var resultRows = new List<List<string>>
        {
            new()
            {
                "event_id", "fis_race_id", "status", "rank", "competitor_id",
                "athlete_name", "nation", "points_text", "last_synced_at_utc"
            }
        };
        foreach (var ev in events)
        {
            if (!resultsByEvent.TryGetValue(ev.Id, out var evResults) || evResults.Count == 0)
            {
                continue;
            }

            var syncedStr = ev.LastSyncedAtUtc.HasValue ? FormatUtc(ev.LastSyncedAtUtc.Value) : "";
            foreach (var r in evResults)
            {
                resultRows.Add([
                    ev.Id,
                    ev.FisRaceId.ToString(CultureInfo.InvariantCulture),
                    ((int)ev.Status).ToString(CultureInfo.InvariantCulture),
                    r.Rank.ToString(CultureInfo.InvariantCulture),
                    r.CompetitorId.ToString(CultureInfo.InvariantCulture),
                    r.AthleteName,
                    r.Nation,
                    r.PointsText,
                    syncedStr
                ]);
            }
        }

        // 4. Wydarzenia
        var eventRows = new List<List<string>>
        {
            new()
            {
                "event_id", "fis_event_id", "fis_race_id", "fis_codex", "event_type",
                "hill_order", "sort_order", "venue", "country", "hill_name",
                "title", "starts_at_utc", "status", "last_synced_at_utc"
            }
        };
        foreach (var ev in events)
        {
            eventRows.Add([
                ev.Id,
                ev.FisEventId.ToString(CultureInfo.InvariantCulture),
                ev.FisRaceId.ToString(CultureInfo.InvariantCulture),
                ev.FisCodex,
                ((int)ev.EventType).ToString(CultureInfo.InvariantCulture),
                ev.HillOrder.ToString(CultureInfo.InvariantCulture),
                ev.SortOrder.ToString(CultureInfo.InvariantCulture),
                ev.Venue,
                ev.Country,
                ev.HillName,
                ev.Title,
                FormatUtc(ev.StartsAtUtc),
                ((int)ev.Status).ToString(CultureInfo.InvariantCulture),
                ev.LastSyncedAtUtc.HasValue ? FormatUtc(ev.LastSyncedAtUtc.Value) : ""
            ]);
        }

        return new Dictionary<string, List<List<string>>>(StringComparer.Ordinal)
        {
            [TabLeaderboard] = lbRows,
            [TabPredictions] = pickRows,
            [TabResults] = resultRows,
            [TabEvents] = eventRows
        };
    }

    private static string Cell(List<string> row, int index) =>
        index < row.Count ? row[index] : "";

    private static string FormatUtc(DateTimeOffset dt) =>
        dt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static bool TryParseUtc(string raw, out DateTimeOffset result)
    {
        if (!string.IsNullOrWhiteSpace(raw) &&
            DateTimeOffset.TryParse(raw.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
        {
            result = parsed.ToUniversalTime();
            return true;
        }

        result = default;
        return false;
    }
}
