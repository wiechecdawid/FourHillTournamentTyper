using System.Globalization;
using FourHillTyper.Models;
using Microsoft.Data.Sqlite;

namespace FourHillTyper.Data;

public sealed class SqliteRepository
{
    private readonly string _connectionString;

    public SqliteRepository(string databasePath)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(databasePath));
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            ForeignKeys = true
        };
        _connectionString = builder.ToString();
    }

    private SqliteConnection OpenConnection()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using var pragma = conn.CreateCommand();
        pragma.CommandText = "PRAGMA busy_timeout = 5000; PRAGMA foreign_keys = ON;";
        pragma.ExecuteNonQuery();
        return conn;
    }

    public void Initialize()
    {
        using var conn = OpenConnection();
        using (var wal = conn.CreateCommand())
        {
            wal.CommandText = "PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL;";
            wal.ExecuteNonQuery();
        }

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                CREATE TABLE IF NOT EXISTS users (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    username TEXT NOT NULL UNIQUE COLLATE NOCASE,
                    display_name TEXT NOT NULL,
                    password_hash TEXT NOT NULL,
                    created_at TEXT NOT NULL,
                    updated_at TEXT NOT NULL DEFAULT ''
                );

                CREATE TABLE IF NOT EXISTS sessions (
                    token_hash TEXT PRIMARY KEY,
                    user_id INTEGER NOT NULL REFERENCES users(id) ON DELETE CASCADE,
                    expires_at TEXT NOT NULL,
                    created_at TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS athletes (
                    competitor_id INTEGER PRIMARY KEY,
                    fis_code TEXT NOT NULL DEFAULT '',
                    full_name TEXT NOT NULL,
                    nation TEXT NOT NULL,
                    wc_rank INTEGER NULL,
                    wc_points INTEGER NOT NULL DEFAULT 0,
                    in_core_roster INTEGER NOT NULL DEFAULT 1,
                    updated_at TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS nation_roster_sync (
                    nation TEXT PRIMARY KEY,
                    synced_at TEXT NOT NULL,
                    active_count INTEGER NOT NULL
                );

                CREATE TABLE IF NOT EXISTS events (
                    id TEXT PRIMARY KEY,
                    fis_event_id INTEGER NOT NULL,
                    fis_race_id INTEGER NOT NULL,
                    fis_codex TEXT NOT NULL DEFAULT '',
                    event_type INTEGER NOT NULL,
                    hill_order INTEGER NOT NULL,
                    sort_order INTEGER NOT NULL,
                    venue TEXT NOT NULL,
                    country TEXT NOT NULL,
                    hill_name TEXT NOT NULL,
                    title TEXT NOT NULL,
                    starts_at_utc TEXT NOT NULL,
                    status INTEGER NOT NULL DEFAULT 0,
                    last_synced_at TEXT NULL
                );

                CREATE UNIQUE INDEX IF NOT EXISTS idx_events_fis_race_id ON events(fis_race_id);

                CREATE TABLE IF NOT EXISTS event_results (
                    event_id TEXT NOT NULL REFERENCES events(id) ON DELETE CASCADE,
                    competitor_id INTEGER NOT NULL REFERENCES athletes(competitor_id),
                    rank INTEGER NOT NULL,
                    points_text TEXT NOT NULL DEFAULT '',
                    PRIMARY KEY (event_id, competitor_id)
                );

                CREATE INDEX IF NOT EXISTS idx_event_results_rank ON event_results(event_id, rank);

                CREATE TABLE IF NOT EXISTS predictions (
                    user_id INTEGER NOT NULL REFERENCES users(id) ON DELETE CASCADE,
                    event_id TEXT NOT NULL REFERENCES events(id) ON DELETE CASCADE,
                    position INTEGER NOT NULL,
                    competitor_id INTEGER NOT NULL REFERENCES athletes(competitor_id),
                    updated_at TEXT NOT NULL,
                    PRIMARY KEY (user_id, event_id, position),
                    UNIQUE (user_id, event_id, competitor_id)
                );

                CREATE TABLE IF NOT EXISTS sync_log (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    synced_at TEXT NOT NULL,
                    status TEXT NOT NULL,
                    message TEXT NOT NULL
                );
                """;
            cmd.ExecuteNonQuery();
        }

        EnsureAthletesCoreRosterColumn(conn);
        EnsureUsersUpdatedAtColumn(conn);
        SeedInitialData(conn);
    }

    private static void EnsureAthletesCoreRosterColumn(SqliteConnection conn)
    {
        var hasColumn = false;
        using (var pragma = conn.CreateCommand())
        {
            pragma.CommandText = "PRAGMA table_info(athletes);";
            using var reader = pragma.ExecuteReader();
            while (reader.Read())
            {
                if (string.Equals(reader.GetString(1), "in_core_roster", StringComparison.OrdinalIgnoreCase))
                {
                    hasColumn = true;
                    break;
                }
            }
        }

        if (!hasColumn)
        {
            using var alter = conn.CreateCommand();
            alter.CommandText = "ALTER TABLE athletes ADD COLUMN in_core_roster INTEGER NOT NULL DEFAULT 1;";
            alter.ExecuteNonQuery();
        }
    }

    private static void EnsureUsersUpdatedAtColumn(SqliteConnection conn)
    {
        var hasColumn = false;
        using (var pragma = conn.CreateCommand())
        {
            pragma.CommandText = "PRAGMA table_info(users);";
            using var reader = pragma.ExecuteReader();
            while (reader.Read())
            {
                if (string.Equals(reader.GetString(1), "updated_at", StringComparison.OrdinalIgnoreCase))
                {
                    hasColumn = true;
                    break;
                }
            }
        }

        if (!hasColumn)
        {
            using var alter = conn.CreateCommand();
            alter.CommandText = "ALTER TABLE users ADD COLUMN updated_at TEXT NOT NULL DEFAULT '';";
            alter.ExecuteNonQuery();
        }

        using var backfill = conn.CreateCommand();
        backfill.CommandText = "UPDATE users SET updated_at = created_at WHERE updated_at = '';";
        backfill.ExecuteNonQuery();
    }

    private static void SeedInitialData(SqliteConnection conn)
    {
        using var tx = conn.BeginTransaction();

        foreach (var ev in TournamentSeed.GetDefaultEvents())
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT OR IGNORE INTO events
                (id, fis_event_id, fis_race_id, fis_codex, event_type, hill_order, sort_order, venue, country, hill_name, title, starts_at_utc, status, last_synced_at)
                VALUES ($id, $feid, $frid, $codex, $etype, $horder, $sorder, $venue, $country, $hname, $title, $starts, $status, NULL);
                """;
            cmd.Parameters.AddWithValue("$id", ev.Id);
            cmd.Parameters.AddWithValue("$feid", ev.FisEventId);
            cmd.Parameters.AddWithValue("$frid", ev.FisRaceId);
            cmd.Parameters.AddWithValue("$codex", ev.FisCodex);
            cmd.Parameters.AddWithValue("$etype", (int)ev.EventType);
            cmd.Parameters.AddWithValue("$horder", ev.HillOrder);
            cmd.Parameters.AddWithValue("$sorder", ev.SortOrder);
            cmd.Parameters.AddWithValue("$venue", ev.Venue);
            cmd.Parameters.AddWithValue("$country", ev.Country);
            cmd.Parameters.AddWithValue("$hname", ev.HillName);
            cmd.Parameters.AddWithValue("$title", ev.Title);
            cmd.Parameters.AddWithValue("$starts", FormatIso(ev.StartsAtUtc));
            cmd.Parameters.AddWithValue("$status", (int)ev.Status);
            cmd.ExecuteNonQuery();
        }

        long athleteCount;
        using (var checkCmd = conn.CreateCommand())
        {
            checkCmd.Transaction = tx;
            checkCmd.CommandText = "SELECT COUNT(*) FROM athletes;";
            athleteCount = (long)(checkCmd.ExecuteScalar() ?? 0L);
        }

        if (athleteCount == 0)
        {
            var nowIso = FormatIso(DateTimeOffset.UtcNow);
            foreach (var a in TournamentSeed.GetFallbackAthletes())
            {
                UpsertAthleteInternal(conn, tx, a, nowIso, overwriteWcStats: true);
            }
        }

        tx.Commit();
    }

    public UserRecord? CreateUser(string username, string displayName, string passwordHash)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        var now = DateTimeOffset.UtcNow;
        var nowIso = FormatIso(now);
        cmd.CommandText = """
            INSERT INTO users (username, display_name, password_hash, created_at, updated_at)
            VALUES ($u, $d, $p, $c, $upd)
            ON CONFLICT(username) DO NOTHING
            RETURNING id, username, display_name, password_hash, created_at, updated_at;
            """;
        cmd.Parameters.AddWithValue("$u", username);
        cmd.Parameters.AddWithValue("$d", displayName);
        cmd.Parameters.AddWithValue("$p", passwordHash);
        cmd.Parameters.AddWithValue("$c", nowIso);
        cmd.Parameters.AddWithValue("$upd", nowIso);

        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadUser(reader) : null;
    }

    public UserRecord UpsertReconciledUser(
        string username,
        string displayName,
        string passwordHash,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO users (username, display_name, password_hash, created_at, updated_at)
            VALUES ($u, $d, $p, $c, $upd)
            ON CONFLICT(username) DO UPDATE SET
                display_name = excluded.display_name,
                password_hash = excluded.password_hash,
                updated_at = excluded.updated_at
            RETURNING id, username, display_name, password_hash, created_at, updated_at;
            """;
        cmd.Parameters.AddWithValue("$u", username);
        cmd.Parameters.AddWithValue("$d", displayName);
        cmd.Parameters.AddWithValue("$p", passwordHash);
        cmd.Parameters.AddWithValue("$c", FormatIso(createdAtUtc));
        cmd.Parameters.AddWithValue("$upd", FormatIso(updatedAtUtc));

        using var reader = cmd.ExecuteReader();
        reader.Read();
        return ReadUser(reader);
    }

    public UserRecord? GetUserByUsername(string username)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, username, display_name, password_hash, created_at, updated_at FROM users WHERE username = $u LIMIT 1;";
        cmd.Parameters.AddWithValue("$u", username);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadUser(reader) : null;
    }

    public IReadOnlyList<UserRecord> GetAllUsers()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, username, display_name, password_hash, created_at, updated_at FROM users ORDER BY display_name COLLATE NOCASE ASC;";
        using var reader = cmd.ExecuteReader();
        var list = new List<UserRecord>();
        while (reader.Read())
        {
            list.Add(ReadUser(reader));
        }

        return list;
    }

    public void CreateSession(string tokenHash, long userId, DateTimeOffset expiresAtUtc)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            DELETE FROM sessions WHERE expires_at <= $now;
            INSERT INTO sessions (token_hash, user_id, expires_at, created_at)
            VALUES ($th, $uid, $exp, $now);
            """;
        cmd.Parameters.AddWithValue("$th", tokenHash);
        cmd.Parameters.AddWithValue("$uid", userId);
        cmd.Parameters.AddWithValue("$exp", FormatIso(expiresAtUtc));
        cmd.Parameters.AddWithValue("$now", FormatIso(DateTimeOffset.UtcNow));
        cmd.ExecuteNonQuery();
    }

    public UserRecord? GetUserBySessionTokenHash(string tokenHash, DateTimeOffset nowUtc)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT u.id, u.username, u.display_name, u.password_hash, u.created_at, u.updated_at
            FROM sessions s
            JOIN users u ON u.id = s.user_id
            WHERE s.token_hash = $th AND s.expires_at > $now
            LIMIT 1;
            """;
        cmd.Parameters.AddWithValue("$th", tokenHash);
        cmd.Parameters.AddWithValue("$now", FormatIso(nowUtc));
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadUser(reader) : null;
    }

    public void DeleteSession(string tokenHash)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM sessions WHERE token_hash = $th;";
        cmd.Parameters.AddWithValue("$th", tokenHash);
        cmd.ExecuteNonQuery();
    }

    public IReadOnlyList<TournamentEvent> GetAllEvents()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, fis_event_id, fis_race_id, fis_codex, event_type, hill_order, sort_order,
                   venue, country, hill_name, title, starts_at_utc, status, last_synced_at
            FROM events
            ORDER BY CASE WHEN event_type = 0 THEN 0 ELSE 1 END ASC,
                     hill_order ASC,
                     starts_at_utc ASC,
                     event_type ASC,
                     sort_order ASC;
            """;
        using var reader = cmd.ExecuteReader();
        var list = new List<TournamentEvent>();
        while (reader.Read())
        {
            list.Add(ReadEvent(reader));
        }

        return list;
    }

    public TournamentEvent? GetEventById(string eventId)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, fis_event_id, fis_race_id, fis_codex, event_type, hill_order, sort_order,
                   venue, country, hill_name, title, starts_at_utc, status, last_synced_at
            FROM events
            WHERE id = $id
            LIMIT 1;
            """;
        cmd.Parameters.AddWithValue("$id", eventId);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadEvent(reader) : null;
    }

    public bool InsertDiscoveredEvent(TournamentEvent ev)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT OR IGNORE INTO events
            (id, fis_event_id, fis_race_id, fis_codex, event_type, hill_order, sort_order, venue, country, hill_name, title, starts_at_utc, status, last_synced_at)
            VALUES ($id, $feid, $frid, $codex, $etype, $horder, $sorder, $venue, $country, $hname, $title, $starts, $status, NULL);
            """;
        cmd.Parameters.AddWithValue("$id", ev.Id);
        cmd.Parameters.AddWithValue("$feid", ev.FisEventId);
        cmd.Parameters.AddWithValue("$frid", ev.FisRaceId);
        cmd.Parameters.AddWithValue("$codex", ev.FisCodex);
        cmd.Parameters.AddWithValue("$etype", (int)ev.EventType);
        cmd.Parameters.AddWithValue("$horder", ev.HillOrder);
        cmd.Parameters.AddWithValue("$sorder", ev.SortOrder);
        cmd.Parameters.AddWithValue("$venue", ev.Venue);
        cmd.Parameters.AddWithValue("$country", ev.Country);
        cmd.Parameters.AddWithValue("$hname", ev.HillName);
        cmd.Parameters.AddWithValue("$title", ev.Title);
        cmd.Parameters.AddWithValue("$starts", FormatIso(ev.StartsAtUtc));
        cmd.Parameters.AddWithValue("$status", (int)ev.Status);
        return cmd.ExecuteNonQuery() > 0;
    }

    public void UpsertReconciledEvent(TournamentEvent ev)
    {
        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();

        string? existingId = null;
        using (var find = conn.CreateCommand())
        {
            find.Transaction = tx;
            find.CommandText = "SELECT id FROM events WHERE id = $id OR fis_race_id = $rid LIMIT 1;";
            find.Parameters.AddWithValue("$id", ev.Id);
            find.Parameters.AddWithValue("$rid", ev.FisRaceId);
            existingId = find.ExecuteScalar() as string;
        }

        if (existingId is null)
        {
            using var ins = conn.CreateCommand();
            ins.Transaction = tx;
            ins.CommandText = """
                INSERT OR IGNORE INTO events
                (id, fis_event_id, fis_race_id, fis_codex, event_type, hill_order, sort_order, venue, country, hill_name, title, starts_at_utc, status, last_synced_at)
                VALUES ($id, $feid, $frid, $codex, $etype, $horder, $sorder, $venue, $country, $hname, $title, $starts, $status, $synced);
                """;
            ins.Parameters.AddWithValue("$id", ev.Id);
            ins.Parameters.AddWithValue("$feid", ev.FisEventId);
            ins.Parameters.AddWithValue("$frid", ev.FisRaceId);
            ins.Parameters.AddWithValue("$codex", ev.FisCodex);
            ins.Parameters.AddWithValue("$etype", (int)ev.EventType);
            ins.Parameters.AddWithValue("$horder", ev.HillOrder);
            ins.Parameters.AddWithValue("$sorder", ev.SortOrder);
            ins.Parameters.AddWithValue("$venue", ev.Venue);
            ins.Parameters.AddWithValue("$country", ev.Country);
            ins.Parameters.AddWithValue("$hname", ev.HillName);
            ins.Parameters.AddWithValue("$title", ev.Title);
            ins.Parameters.AddWithValue("$starts", FormatIso(ev.StartsAtUtc));
            ins.Parameters.AddWithValue("$status", (int)ev.Status);
            ins.Parameters.AddWithValue("$synced", ev.LastSyncedAtUtc.HasValue ? FormatIso(ev.LastSyncedAtUtc.Value) : DBNull.Value);
            ins.ExecuteNonQuery();
        }
        else
        {
            using var upd = conn.CreateCommand();
            upd.Transaction = tx;
            upd.CommandText = """
                UPDATE events
                SET fis_codex = CASE WHEN $codex <> '' THEN $codex ELSE fis_codex END,
                    title = CASE WHEN $title <> '' THEN $title ELSE title END,
                    starts_at_utc = $starts,
                    status = $status,
                    last_synced_at = $synced
                WHERE id = $id;
                """;
            upd.Parameters.AddWithValue("$id", existingId);
            upd.Parameters.AddWithValue("$codex", ev.FisCodex);
            upd.Parameters.AddWithValue("$title", ev.Title);
            upd.Parameters.AddWithValue("$starts", FormatIso(ev.StartsAtUtc));
            upd.Parameters.AddWithValue("$status", (int)ev.Status);
            upd.Parameters.AddWithValue("$synced", ev.LastSyncedAtUtc.HasValue ? FormatIso(ev.LastSyncedAtUtc.Value) : DBNull.Value);
            upd.ExecuteNonQuery();
        }

        tx.Commit();
    }

    public void UpdateEventStatus(string eventId, EventStatus newStatus, DateTimeOffset syncedAtUtc)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE events
            SET status = $status,
                last_synced_at = $synced
            WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$status", (int)newStatus);
        cmd.Parameters.AddWithValue("$synced", FormatIso(syncedAtUtc));
        cmd.Parameters.AddWithValue("$id", eventId);
        cmd.ExecuteNonQuery();
    }

    public void UpdateEventSchedule(int fisRaceId, DateTimeOffset? startsAtUtc, string? fisCodex, bool isCancelled)
    {
        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();

        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                UPDATE events
                SET starts_at_utc = COALESCE($starts, starts_at_utc),
                    fis_codex = CASE WHEN $codex IS NOT NULL AND $codex <> '' THEN $codex ELSE fis_codex END,
                    status = CASE WHEN $cancelled = 1 THEN 3 WHEN status = 3 AND $cancelled = 0 THEN 0 ELSE status END
                WHERE fis_race_id = $rid;
                """;
            cmd.Parameters.AddWithValue("$starts", startsAtUtc.HasValue ? FormatIso(startsAtUtc.Value) : DBNull.Value);
            cmd.Parameters.AddWithValue("$codex", (object?)fisCodex ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$cancelled", isCancelled ? 1 : 0);
            cmd.Parameters.AddWithValue("$rid", fisRaceId);
            cmd.ExecuteNonQuery();
        }

        // Keep Overall Tournament deadline locked to Oberstdorf Qualification start time
        using (var syncOverall = conn.CreateCommand())
        {
            syncOverall.Transaction = tx;
            syncOverall.CommandText = """
                UPDATE events
                SET starts_at_utc = (SELECT starts_at_utc FROM events WHERE id = 'oberstdorf-quali')
                WHERE id = 'overall';
                """;
            syncOverall.ExecuteNonQuery();
        }

        tx.Commit();
    }

    public void UpsertAthletes(IEnumerable<AthleteRecord> athletes, bool overwriteWcStats)
    {
        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();
        var nowIso = FormatIso(DateTimeOffset.UtcNow);
        foreach (var athlete in athletes)
        {
            UpsertAthleteInternal(conn, tx, athlete, nowIso, overwriteWcStats);
        }

        tx.Commit();
    }

    public IReadOnlyList<AthleteRecord> GetAllAthletes()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT competitor_id, fis_code, full_name, nation, wc_rank, wc_points, in_core_roster
            FROM athletes
            ORDER BY CASE WHEN wc_rank IS NULL THEN 1 ELSE 0 END ASC,
                     wc_rank ASC,
                     wc_points DESC,
                     full_name COLLATE NOCASE ASC;
            """;
        using var reader = cmd.ExecuteReader();
        var list = new List<AthleteRecord>();
        while (reader.Read())
        {
            list.Add(ReadAthlete(reader));
        }

        return list;
    }

    public IReadOnlyList<AthleteRecord> GetPickerAthletes(IEnumerable<int>? includeCompetitorIds = null)
    {
        var extraIds = includeCompetitorIds is null
            ? []
            : includeCompetitorIds.ToHashSet();

        return GetAllAthletes()
            .Where(a => a.InCoreRoster || extraIds.Contains(a.CompetitorId))
            .ToList();
    }

    public IReadOnlyList<AthleteRecord> GetAthletesByNation(string nation)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT competitor_id, fis_code, full_name, nation, wc_rank, wc_points, in_core_roster
            FROM athletes
            WHERE UPPER(nation) = UPPER($nat)
            ORDER BY CASE WHEN wc_rank IS NULL THEN 1 ELSE 0 END ASC,
                     wc_rank ASC,
                     wc_points DESC,
                     full_name COLLATE NOCASE ASC;
            """;
        cmd.Parameters.AddWithValue("$nat", nation.Trim());
        using var reader = cmd.ExecuteReader();
        var list = new List<AthleteRecord>();
        while (reader.Read())
        {
            list.Add(ReadAthlete(reader));
        }

        return list;
    }

    public DateTimeOffset? GetNationRosterSyncTime(string nation)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT synced_at
            FROM nation_roster_sync
            WHERE nation = UPPER($nat)
            LIMIT 1;
            """;
        cmd.Parameters.AddWithValue("$nat", nation.Trim());
        var result = cmd.ExecuteScalar();
        return result is string text ? ParseIso(text) : null;
    }

    public void RecordNationRosterSync(string nation, int activeCount, DateTimeOffset syncedAtUtc)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO nation_roster_sync (nation, synced_at, active_count)
            VALUES (UPPER($nat), $synced, $count)
            ON CONFLICT(nation) DO UPDATE SET
                synced_at = excluded.synced_at,
                active_count = excluded.active_count;
            """;
        cmd.Parameters.AddWithValue("$nat", nation.Trim());
        cmd.Parameters.AddWithValue("$synced", FormatIso(syncedAtUtc));
        cmd.Parameters.AddWithValue("$count", activeCount);
        cmd.ExecuteNonQuery();
    }

    private static AthleteRecord ReadAthlete(SqliteDataReader reader) =>
        new(
            CompetitorId: reader.GetInt32(0),
            FisCode: reader.GetString(1),
            FullName: reader.GetString(2),
            Nation: reader.GetString(3),
            WorldCupRank: reader.IsDBNull(4) ? null : reader.GetInt32(4),
            WorldCupPoints: reader.GetInt32(5),
            InCoreRoster: reader.GetInt32(6) != 0);

    public void SaveEventResults(
        string eventId,
        IReadOnlyList<(AthleteRecord Athlete, int Rank, string PointsText)> results,
        EventStatus newStatus,
        DateTimeOffset syncedAtUtc)
    {
        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();
        var nowIso = FormatIso(syncedAtUtc);

        foreach (var (athlete, _, _) in results)
        {
            UpsertAthleteInternal(conn, tx, athlete, nowIso, overwriteWcStats: false);
        }

        using (var clearCmd = conn.CreateCommand())
        {
            clearCmd.Transaction = tx;
            clearCmd.CommandText = "DELETE FROM event_results WHERE event_id = $eid;";
            clearCmd.Parameters.AddWithValue("$eid", eventId);
            clearCmd.ExecuteNonQuery();
        }

        foreach (var (athlete, rank, pointsText) in results)
        {
            using var ins = conn.CreateCommand();
            ins.Transaction = tx;
            ins.CommandText = """
                INSERT OR REPLACE INTO event_results (event_id, competitor_id, rank, points_text)
                VALUES ($eid, $cid, $rank, $pts);
                """;
            ins.Parameters.AddWithValue("$eid", eventId);
            ins.Parameters.AddWithValue("$cid", athlete.CompetitorId);
            ins.Parameters.AddWithValue("$rank", rank);
            ins.Parameters.AddWithValue("$pts", pointsText);
            ins.ExecuteNonQuery();
        }

        using (var updEv = conn.CreateCommand())
        {
            updEv.Transaction = tx;
            updEv.CommandText = """
                UPDATE events
                SET status = $status,
                    last_synced_at = $synced
                WHERE id = $eid;
                """;
            updEv.Parameters.AddWithValue("$status", (int)newStatus);
            updEv.Parameters.AddWithValue("$synced", nowIso);
            updEv.Parameters.AddWithValue("$eid", eventId);
            updEv.ExecuteNonQuery();
        }

        tx.Commit();
    }

    public void TouchEventSyncTime(string eventId, DateTimeOffset syncedAtUtc)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE events SET last_synced_at = $synced WHERE id = $eid;";
        cmd.Parameters.AddWithValue("$synced", FormatIso(syncedAtUtc));
        cmd.Parameters.AddWithValue("$eid", eventId);
        cmd.ExecuteNonQuery();
    }

    public IReadOnlyList<EventResultRow> GetEventResults(string eventId)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT r.event_id, r.competitor_id, r.rank, r.points_text, a.full_name, a.nation
            FROM event_results r
            JOIN athletes a ON a.competitor_id = r.competitor_id
            WHERE r.event_id = $eid
            ORDER BY r.rank ASC, a.full_name ASC;
            """;
        cmd.Parameters.AddWithValue("$eid", eventId);
        using var reader = cmd.ExecuteReader();
        var list = new List<EventResultRow>();
        while (reader.Read())
        {
            list.Add(new EventResultRow(
                EventId: reader.GetString(0),
                CompetitorId: reader.GetInt32(1),
                Rank: reader.GetInt32(2),
                PointsText: reader.GetString(3),
                AthleteName: reader.GetString(4),
                Nation: reader.GetString(5)));
        }

        return list;
    }

    public Dictionary<string, List<EventResultRow>> GetAllResultsByEvent()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT r.event_id, r.competitor_id, r.rank, r.points_text, a.full_name, a.nation
            FROM event_results r
            JOIN athletes a ON a.competitor_id = r.competitor_id
            ORDER BY r.event_id ASC, r.rank ASC, a.full_name ASC;
            """;
        using var reader = cmd.ExecuteReader();
        var dict = new Dictionary<string, List<EventResultRow>>(StringComparer.Ordinal);
        while (reader.Read())
        {
            var row = new EventResultRow(
                EventId: reader.GetString(0),
                CompetitorId: reader.GetInt32(1),
                Rank: reader.GetInt32(2),
                PointsText: reader.GetString(3),
                AthleteName: reader.GetString(4),
                Nation: reader.GetString(5));
            if (!dict.TryGetValue(row.EventId, out var list))
            {
                list = [];
                dict[row.EventId] = list;
            }

            list.Add(row);
        }

        return dict;
    }

    public void SaveUserPredictions(long userId, string eventId, IReadOnlyList<int> orderedCompetitorIds, DateTimeOffset nowUtc)
    {
        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();
        var nowIso = FormatIso(nowUtc);

        using (var del = conn.CreateCommand())
        {
            del.Transaction = tx;
            del.CommandText = "DELETE FROM predictions WHERE user_id = $uid AND event_id = $eid;";
            del.Parameters.AddWithValue("$uid", userId);
            del.Parameters.AddWithValue("$eid", eventId);
            del.ExecuteNonQuery();
        }

        for (var i = 0; i < orderedCompetitorIds.Count; i++)
        {
            using var ins = conn.CreateCommand();
            ins.Transaction = tx;
            ins.CommandText = """
                INSERT INTO predictions (user_id, event_id, position, competitor_id, updated_at)
                VALUES ($uid, $eid, $pos, $cid, $upd);
                """;
            ins.Parameters.AddWithValue("$uid", userId);
            ins.Parameters.AddWithValue("$eid", eventId);
            ins.Parameters.AddWithValue("$pos", i + 1);
            ins.Parameters.AddWithValue("$cid", orderedCompetitorIds[i]);
            ins.Parameters.AddWithValue("$upd", nowIso);
            ins.ExecuteNonQuery();
        }

        tx.Commit();
    }

    public IReadOnlyList<PredictionEntry> GetUserPredictions(long userId, string eventId)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT p.user_id, p.event_id, p.position, p.competitor_id, p.updated_at, a.full_name, a.nation
            FROM predictions p
            JOIN athletes a ON a.competitor_id = p.competitor_id
            WHERE p.user_id = $uid AND p.event_id = $eid
            ORDER BY p.position ASC;
            """;
        cmd.Parameters.AddWithValue("$uid", userId);
        cmd.Parameters.AddWithValue("$eid", eventId);
        using var reader = cmd.ExecuteReader();
        var list = new List<PredictionEntry>();
        while (reader.Read())
        {
            list.Add(ReadPrediction(reader));
        }

        return list;
    }

    public IReadOnlyList<PredictionEntry> GetEventPredictions(string eventId)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT p.user_id, p.event_id, p.position, p.competitor_id, p.updated_at, a.full_name, a.nation
            FROM predictions p
            JOIN athletes a ON a.competitor_id = p.competitor_id
            WHERE p.event_id = $eid
            ORDER BY p.user_id ASC, p.position ASC;
            """;
        cmd.Parameters.AddWithValue("$eid", eventId);
        using var reader = cmd.ExecuteReader();
        var list = new List<PredictionEntry>();
        while (reader.Read())
        {
            list.Add(ReadPrediction(reader));
        }

        return list;
    }

    public IReadOnlyList<PredictionEntry> GetAllPredictions()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT p.user_id, p.event_id, p.position, p.competitor_id, p.updated_at, a.full_name, a.nation
            FROM predictions p
            JOIN athletes a ON a.competitor_id = p.competitor_id
            ORDER BY p.event_id ASC, p.user_id ASC, p.position ASC;
            """;
        using var reader = cmd.ExecuteReader();
        var list = new List<PredictionEntry>();
        while (reader.Read())
        {
            list.Add(ReadPrediction(reader));
        }

        return list;
    }

    public HashSet<string> GetUserSubmittedEventIds(long userId)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT DISTINCT event_id FROM predictions WHERE user_id = $uid;";
        cmd.Parameters.AddWithValue("$uid", userId);
        using var reader = cmd.ExecuteReader();
        var set = new HashSet<string>(StringComparer.Ordinal);
        while (reader.Read())
        {
            set.Add(reader.GetString(0));
        }

        return set;
    }

    public void LogSync(string status, string message, DateTimeOffset syncedAtUtc)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO sync_log (synced_at, status, message) VALUES ($at, $st, $msg);
            DELETE FROM sync_log WHERE id NOT IN (SELECT id FROM sync_log ORDER BY id DESC LIMIT 30);
            """;
        cmd.Parameters.AddWithValue("$at", FormatIso(syncedAtUtc));
        cmd.Parameters.AddWithValue("$st", status);
        cmd.Parameters.AddWithValue("$msg", message);
        cmd.ExecuteNonQuery();
    }

    public SyncStatusRecord? GetLatestSyncStatus()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT synced_at, status, message FROM sync_log ORDER BY id DESC LIMIT 1;";
        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        return new SyncStatusRecord(
            SyncedAtUtc: ParseIso(reader.GetString(0)),
            Status: reader.GetString(1),
            Message: reader.GetString(2));
    }

    private static void UpsertAthleteInternal(
        SqliteConnection conn,
        SqliteTransaction tx,
        AthleteRecord athlete,
        string nowIso,
        bool overwriteWcStats)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = overwriteWcStats
            ? """
              INSERT INTO athletes (competitor_id, fis_code, full_name, nation, wc_rank, wc_points, in_core_roster, updated_at)
              VALUES ($cid, $code, $name, $nat, $rank, $pts, $core, $upd)
              ON CONFLICT(competitor_id) DO UPDATE SET
                  fis_code = CASE WHEN excluded.fis_code <> '' THEN excluded.fis_code ELSE athletes.fis_code END,
                  full_name = excluded.full_name,
                  nation = CASE WHEN excluded.nation <> '' THEN excluded.nation ELSE athletes.nation END,
                  wc_rank = excluded.wc_rank,
                  wc_points = excluded.wc_points,
                  in_core_roster = MAX(athletes.in_core_roster, excluded.in_core_roster),
                  updated_at = excluded.updated_at;
              """
            : """
              INSERT INTO athletes (competitor_id, fis_code, full_name, nation, wc_rank, wc_points, in_core_roster, updated_at)
              VALUES ($cid, $code, $name, $nat, $rank, $pts, $core, $upd)
              ON CONFLICT(competitor_id) DO UPDATE SET
                  fis_code = CASE WHEN excluded.fis_code <> '' THEN excluded.fis_code ELSE athletes.fis_code END,
                  full_name = excluded.full_name,
                  nation = CASE WHEN excluded.nation <> '' THEN excluded.nation ELSE athletes.nation END,
                  in_core_roster = MAX(athletes.in_core_roster, excluded.in_core_roster),
                  updated_at = excluded.updated_at;
              """;
        cmd.Parameters.AddWithValue("$cid", athlete.CompetitorId);
        cmd.Parameters.AddWithValue("$code", athlete.FisCode);
        cmd.Parameters.AddWithValue("$name", athlete.FullName);
        cmd.Parameters.AddWithValue("$nat", athlete.Nation);
        cmd.Parameters.AddWithValue("$rank", athlete.WorldCupRank.HasValue ? athlete.WorldCupRank.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("$pts", athlete.WorldCupPoints);
        cmd.Parameters.AddWithValue("$core", athlete.InCoreRoster ? 1 : 0);
        cmd.Parameters.AddWithValue("$upd", nowIso);
        cmd.ExecuteNonQuery();
    }

    private static UserRecord ReadUser(SqliteDataReader reader)
    {
        var created = ParseIso(reader.GetString(4));
        var updatedRaw = reader.IsDBNull(5) ? "" : reader.GetString(5);
        var updated = string.IsNullOrEmpty(updatedRaw) ? created : ParseIso(updatedRaw);
        return new UserRecord(
            Id: reader.GetInt64(0),
            Username: reader.GetString(1),
            DisplayName: reader.GetString(2),
            PasswordHash: reader.GetString(3),
            CreatedAtUtc: created,
            UpdatedAtUtc: updated);
    }

    private static TournamentEvent ReadEvent(SqliteDataReader reader) =>
        new(
            Id: reader.GetString(0),
            FisEventId: reader.GetInt32(1),
            FisRaceId: reader.GetInt32(2),
            FisCodex: reader.GetString(3),
            EventType: (EventType)reader.GetInt32(4),
            HillOrder: reader.GetInt32(5),
            SortOrder: reader.GetInt32(6),
            Venue: reader.GetString(7),
            Country: reader.GetString(8),
            HillName: reader.GetString(9),
            Title: reader.GetString(10),
            StartsAtUtc: ParseIso(reader.GetString(11)),
            Status: (EventStatus)reader.GetInt32(12),
            LastSyncedAtUtc: reader.IsDBNull(13) ? null : ParseIso(reader.GetString(13)));

    private static PredictionEntry ReadPrediction(SqliteDataReader reader) =>
        new(
            UserId: reader.GetInt64(0),
            EventId: reader.GetString(1),
            Position: reader.GetInt32(2),
            CompetitorId: reader.GetInt32(3),
            UpdatedAtUtc: ParseIso(reader.GetString(4)),
            AthleteName: reader.GetString(5),
            Nation: reader.GetString(6));

    private static string FormatIso(DateTimeOffset dt) =>
        dt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset ParseIso(string text) =>
        DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUniversalTime();
}
