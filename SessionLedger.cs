using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ember;

/// State of an incoming or outgoing trade in the local ledger. A pending trade is one that was
/// whispered but not marked sold or cancelled; completed and cancelled are explicit user choices.
public enum TradeState { Pending, Completed, Cancelled }

public sealed class SessionStore
{
    public int SchemaVersion { get; set; } = 2;
    public DateTime UpdatedAt { get; set; }
    public DateTime? TradeIngestAfter { get; set; }
    public DateTime? EvaluationIngestAfter { get; set; }
    public List<LedgerSession> Sessions { get; set; } = [];
}

public sealed class LedgerSession
{
    public string Id { get; set; } = "";
    public string Character { get; set; } = "";
    public string ClientId { get; set; } = "";
    public string Class { get; set; } = "";
    public int Level { get; set; }
    public string League { get; set; } = "";
    public DateTime LogSessionStart { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime LastSeenAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public EndedReason EndedReason { get; set; }
    public string Notes { get; set; } = "";
    public int BaseVisits { get; set; }
    public int BaseLevels { get; set; }
    public int AreaLoads { get; set; }
    public int LevelUps { get; set; }
    public List<LedgerMapRun> Maps { get; set; } = [];
    public List<LedgerTrade> Trades { get; set; } = [];
    public List<LedgerEvaluation> Evaluations { get; set; } = [];
    public HashSet<string> DismissedTradeIds { get; set; } = [];
    public HashSet<string> CampaignDone { get; set; } = [];
    public HashSet<string> AtlasDone { get; set; } = [];
    public int BuildGoalsDone { get; set; }
    public int BuildGoalsTotal { get; set; }
}

public sealed class LedgerMapRun
{
    public string Key { get; set; } = "";
    public string Zone { get; set; } = "";
    public int AreaLevel { get; set; }
    public double DurationSeconds { get; set; }
    public DateTime FinishedAt { get; set; }
}

public sealed class LedgerTrade
{
    public string Id { get; set; } = "";
    public DateTime At { get; set; }
    public bool Incoming { get; set; }
    public string Item { get; set; } = "";
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "";
    public decimal? ActualAmount { get; set; }
    public string? ActualCurrency { get; set; }
    public string? Note { get; set; }
    public TradeState State { get; set; } = TradeState.Pending;
    public LedgerPriceSource PriceSource { get; set; }
    public bool UserEdited { get; set; }
    public bool Manual { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed record LedgerStats(
    int Maps, TimeSpan AverageMap, double MapsPerHour,
    int Completed, int Pending, int Cancelled, TimeSpan Duration,
    int CampaignDone, int AtlasDone,
    int Whispers = 0, int CompletedWhisper = 0, int CompletedManual = 0, int Purchases = 0,
    int Evaluations = 0, int DistinctItems = 0, int BuildGoalsDone = 0, int BuildGoalsTotal = 0);

/// Opt-in local session/trade ledger. No chat text, screenshots, API key or seller names are written.
/// It is intentionally a small JSON file with a `.bak` and a preserved corrupt copy, like the profile/inventory.
public sealed partial class SessionLedger
{
    public const int SchemaVersion = 2;
    const double MaxMapSeconds = 24 * 60 * 60;
    static readonly JsonSerializerOptions Format = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    readonly string path;
    DateTime fallbackStart;
    string fallbackCharacter = "";
    DateTime? clearedAt;
    readonly Dictionary<string, DateTime> clearedCharacters = new(StringComparer.OrdinalIgnoreCase);

    /// Tiny marker kept beside a deleted ledger so cleared log lines do not reappear.
    sealed class ClearMarker
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DateTime? ClearedAt { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string, DateTime>? Characters { get; set; }
    }

    public SessionLedger(string? filePath = null) =>
        path = filePath ?? Path.Combine(Profile.StorageFolder, "Sessions", "ledger.json");
    /// A stable, non-reversible key for a whispered trade. The raw id contains the seller name,
    /// so the ledger persists only this hash, never the name.
    public static string KeyFor(string raw) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(raw ?? "")))[..20];
    public string FilePath => path;
    public bool Enabled { get; private set; }
    public bool Loaded { get; private set; }
    public SessionStore Store { get; private set; } = new();
    public string LastNotice { get; private set; } = "";
    public bool LastSaveFailed { get; private set; }

    static SessionStore? TryRead(string file, out bool future)
    {
        future = false;
        try
        {
            if (!File.Exists(file)) return null;
            var text = File.ReadAllText(file);
            if (string.IsNullOrWhiteSpace(text)) return null;
            int version;
            try
            {
                using var document = JsonDocument.Parse(text);
                if (document.RootElement.ValueKind != JsonValueKind.Object) return null;
                version = document.RootElement.TryGetProperty("SchemaVersion", out var versionElement) && versionElement.TryGetInt32(out var parsed)
                    ? parsed
                    : 1;
            }
            catch (JsonException) { return null; }
            future = version > SchemaVersion;
            try
            {
                var store = JsonSerializer.Deserialize<SessionStore>(text, Format);
                if (store == null || store.Sessions == null)
                    return future ? new SessionStore { SchemaVersion = version } : null;
                Normalize(store);
                store.SchemaVersion = version;
                return store;
            }
            catch (Exception ex) when (future && ex is JsonException or NotSupportedException)
            {
                // A future schema may use enum values this version does not know; keep the file
                // untouched and show an empty read-only view instead of treating it as corrupt.
                return new SessionStore { SchemaVersion = version };
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    static double ClampSeconds(double seconds) =>
        double.IsFinite(seconds) ? Math.Clamp(seconds, 0, MaxMapSeconds) : 0;

    /// Readable but malformed data must never crash the Journal. Unknown strings become empty,
    /// numeric map durations are clamped to a sane day, and session timestamps are ordered.
    static void Normalize(SessionStore store)
    {
        store.Sessions = (store.Sessions ?? []).Where(s => s != null).ToList();
        foreach (var session in store.Sessions)
        {
            session.Id ??= "";
            session.Character ??= "";
            session.League ??= "";
            session.Class ??= "";
            session.Notes ??= "";
            session.ClientId ??= "";
            session.Maps = (session.Maps ?? []).Where(m => m != null).ToList();
            session.Trades = (session.Trades ?? []).Where(t => t != null).ToList();
            session.Evaluations = (session.Evaluations ?? []).Where(e => e != null).ToList();
            session.DismissedTradeIds = (session.DismissedTradeIds ?? []).Where(v => v != null).ToHashSet(StringComparer.Ordinal);
            session.CampaignDone = (session.CampaignDone ?? []).Where(v => v != null).ToHashSet(StringComparer.Ordinal);
            session.AtlasDone = (session.AtlasDone ?? []).Where(v => v != null).ToHashSet(StringComparer.Ordinal);
            foreach (var map in session.Maps)
            {
                map.Key ??= "";
                map.Zone ??= "";
                map.DurationSeconds = ClampSeconds(map.DurationSeconds);
            }
            foreach (var trade in session.Trades)
            {
                trade.Id ??= "";
                trade.Item ??= "";
                trade.Currency ??= "";
                trade.Note ??= "";
            }
            foreach (var evaluation in session.Evaluations)
            {
                evaluation.Id ??= "";
                evaluation.Item ??= "";
            }
            if (session.StartedAt == default) session.StartedAt = session.LastSeenAt;
            if (session.LastSeenAt == default) session.LastSeenAt = session.StartedAt;
            if (session.LastSeenAt < session.StartedAt) session.LastSeenAt = session.StartedAt;
            if (session.ClosedAt is DateTime closed && closed < session.StartedAt) session.ClosedAt = session.StartedAt;
        }
    }

    void Notice(string message) =>
        LastNotice = string.IsNullOrEmpty(LastNotice) ? message : LastNotice + " " + message;

    static void TryCopy(string from, string to)
    {
        try { File.Copy(from, to, true); } catch { /* a backup must never block the app */ }
    }

    public void Load(bool backup = true)
    {
        LastNotice = "";
        LastSaveFailed = false;
        ReadOnly = false;
        clearedAt = null;
        clearedCharacters.Clear();
        var primary = TryRead(path, out var primaryFuture);
        if (primary != null)
        {
            Store = primary;
            Loaded = true;
            if (primaryFuture)
            {
                ReadOnly = true;
                Notice("Session history was created by a newer Ember; this version will not modify it.");
                LoadMarker();
                return;
            }
            if (backup) TryCopy(path, path + ".bak");
            if (Store.UpdatedAt == default) Store.UpdatedAt = File.GetLastWriteTime(path);
            LoadMarker();
            return;
        }
        var backupFile = TryRead(path + ".bak", out var backupFuture);
        if (backupFile != null)
        {
            Store = backupFile;
            Loaded = true;
            if (backupFuture)
            {
                ReadOnly = true;
                Notice("Session history was created by a newer Ember; this version will not modify it.");
                LoadMarker();
                return;
            }
            Notice("Session history was recovered from the last good backup.");
            if (backup) TryCopy(path + ".bak", path);
            LoadMarker();
            return;
        }
        if (File.Exists(path) || File.Exists(path + ".bak"))
        {
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            try { if (File.Exists(path)) File.Move(path, path + ".corrupt-" + stamp, true); } catch { }
            try { if (File.Exists(path + ".bak")) File.Move(path + ".bak", path + ".corrupt-" + stamp + ".bak", true); } catch { }
            Notice("Session history could not be read. A copy was kept beside ledger.json.");
        }
        Store = new();
        Loaded = true;
        LoadMarker();
    }

    void LoadMarker()
    {
        clearedAt = null;
        clearedCharacters.Clear();
        if (!File.Exists(ClearMarkerPath)) return;
        try
        {
            var marker = JsonSerializer.Deserialize<ClearMarker>(File.ReadAllText(ClearMarkerPath), Format);
            if (marker == null) throw new JsonException("Empty clear marker");
            clearedAt = marker.ClearedAt;
            if (marker.Characters != null)
                foreach (var pair in marker.Characters)
                    if (!string.IsNullOrWhiteSpace(pair.Key)) clearedCharacters[pair.Key.Trim()] = pair.Value;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // Read-only means no sibling writes: leave a corrupt marker where it is.
            if (!ReadOnly)
            {
                var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
                try { File.Move(ClearMarkerPath, ClearMarkerPath + ".corrupt-" + stamp, true); } catch { }
            }
            clearedAt = null;
            clearedCharacters.Clear();
            Notice("The session clear marker could not be read. Older log events may appear again until you clear history once more.");
        }
    }

    bool WriteMarker()
    {
        try
        {
            var folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
            var marker = new ClearMarker
            {
                ClearedAt = clearedAt,
                Characters = clearedCharacters.Count == 0 ? null : new Dictionary<string, DateTime>(clearedCharacters, StringComparer.Ordinal)
            };
            File.WriteAllText(ClearMarkerPath + ".tmp", JsonSerializer.Serialize(marker, Format));
            File.Move(ClearMarkerPath + ".tmp", ClearMarkerPath, true);
            return true;
        }
        catch
        {
            // A failed marker write must not leave a partial file that looks like a marker.
            try { if (File.Exists(ClearMarkerPath + ".tmp")) File.Delete(ClearMarkerPath + ".tmp"); } catch { }
            return false;
        }
    }

    static bool TryDelete(string file)
    {
        try { if (File.Exists(file)) File.Delete(file); return true; }
        catch { return false; }
    }

    static List<string> Residue(string basePath)
    {
        try
        {
            var folder = Path.GetDirectoryName(basePath);
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return [];
            return Directory.EnumerateFiles(folder, Path.GetFileName(basePath) + ".corrupt-*").ToList();
        }
        catch { return []; }
    }

    static List<string> PreImportBackups(string basePath)
    {
        try
        {
            var folder = Path.GetDirectoryName(basePath);
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return [];
            return Directory.EnumerateFiles(folder, Path.GetFileName(basePath) + ".pre-import-*").ToList();
        }
        catch { return []; }
    }

    bool DeleteLedgerFiles()
    {
        bool ok = true;
        ok &= TryDelete(path);
        ok &= TryDelete(path + ".bak");
        ok &= TryDelete(path + ".tmp");
        ok &= TryDelete(ClearMarkerPath + ".tmp");
        foreach (var old in Residue(path)) ok &= TryDelete(old);
        foreach (var old in Residue(ClearMarkerPath)) ok &= TryDelete(old);
        // A pre-import backup can contain a complete prior history, including cleared rows.
        foreach (var old in PreImportBackups(path)) ok &= TryDelete(old);
        return ok;
    }

    /// Removes temporary/corrupt copies for a scoped clear. The .bak is only removed when the
    /// scoped persist succeeded; a corrupt copy may still hold the cleared character's rows.
    bool DeleteClearResidue(bool deleteBackup)
    {
        bool ok = true;
        ok &= TryDelete(path + ".tmp");
        ok &= TryDelete(ClearMarkerPath + ".tmp");
        if (deleteBackup) ok &= TryDelete(path + ".bak");
        foreach (var old in Residue(path)) ok &= TryDelete(old);
        foreach (var old in Residue(ClearMarkerPath)) ok &= TryDelete(old);
        foreach (var old in PreImportBackups(path)) ok &= TryDelete(old);
        return ok;
    }

    int RetentionLimit() => Policy.RetentionSessions switch
    {
        >= 500 => 500,
        >= 250 => 250,
        >= 100 => 100,
        _ => 50
    };

    void Prune()
    {
        // Keep enough history to be useful without letting one file grow forever. The open
        // session is always kept, even when it is older than the newest closed sessions.
        var limit = RetentionLimit();
        var open = Store.Sessions.Where(s => s.ClosedAt == null).ToList();
        var closed = Store.Sessions.Where(s => s.ClosedAt != null).OrderByDescending(s => s.LastSeenAt).Take(limit).ToList();
        if (open.Count + closed.Count != Store.Sessions.Count)
            Store.Sessions = open.Concat(closed).OrderBy(s => s.StartedAt).ToList();
        foreach (var session in Store.Sessions)
        {
            if (session.Maps.Count > 500) session.Maps = session.Maps.OrderByDescending(m => m.FinishedAt).Take(500).OrderBy(m => m.FinishedAt).ToList();
            if (session.Trades.Count > 200) session.Trades = session.Trades.OrderByDescending(t => t.At).Take(200).OrderBy(t => t.At).ToList();
            if (session.Evaluations.Count > 200) session.Evaluations = session.Evaluations.OrderByDescending(e => e.At).Take(200).OrderBy(e => e.At).ToList();
        }
    }

    bool Persist(bool backup = true)
    {
        if (ReadOnly) return false;
        try
        {
            Prune();
            // Records are stored in event order so display order is stable across reloads.
            foreach (var session in Store.Sessions)
            {
                if (session.Maps.Count > 1) session.Maps.Sort((a, b) => a.FinishedAt.CompareTo(b.FinishedAt));
                if (session.Trades.Count > 1) session.Trades.Sort((a, b) => a.At.CompareTo(b.At));
                if (session.Evaluations.Count > 1) session.Evaluations.Sort((a, b) => a.At.CompareTo(b.At));
            }
            var folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
            if (backup && File.Exists(path)) TryCopy(path, path + ".bak");
            Store.SchemaVersion = SchemaVersion;
            Store.UpdatedAt = DateTime.Now;
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(Store, Format));
            File.Move(path + ".tmp", path, true);
            LastSaveFailed = false;
            return true;
        }
        catch
        {
            LastSaveFailed = true;
            return false;
        }
    }

    public bool Save() => Enabled && Loaded && Persist();

    public bool Flush() => Save();

    /// Legacy call site (Profiles.cs) now gets the same marker-backed behavior as ClearAll.
    public void Clear() => ClearAll();

    DateTime FallbackStart(string character, DateTime now)
    {
        if (fallbackCharacter == character && fallbackStart != default) return fallbackStart;
        fallbackCharacter = character;
        fallbackStart = now;
        return fallbackStart;
    }

    static bool SameCharacter(string? left, string? right) =>
        string.Equals(left ?? "", right ?? "", StringComparison.OrdinalIgnoreCase);

    /// The stable key for an evaluation row: case- and whitespace-insensitive item titles.
    static string NormalizeItem(string? item) =>
        string.Join(' ', (item ?? "").Trim().ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// Character-based writes attach to that character's open session (log-backed wins); a manual
    /// fallback is created only when no open session exists, and it is clearly not a log session.
    LedgerSession SessionForWrite(string character, DateTime now)
    {
        var session = OpenSessionFor(character);
        if (session != null) return session;
        var name = string.IsNullOrWhiteSpace(character) ? "Unknown" : character.Trim();
        // A fallback belongs to the league the character last played, else the league the store
        // most recently saw. Without this, league-filtered history hides manual rows.
        var league = Store.Sessions
                .Where(s => s != null && !string.IsNullOrWhiteSpace(s.League) && SameCharacter(s.Character, name))
                .OrderByDescending(s => s.LastSeenAt)
                .Select(s => s.League)
                .FirstOrDefault()
            ?? Store.Sessions
                .Where(s => s != null && !string.IsNullOrWhiteSpace(s.League))
                .OrderByDescending(s => s.LastSeenAt)
                .Select(s => s.League)
                .FirstOrDefault()
            ?? "";
        session = new LedgerSession
        {
            Id = Guid.NewGuid().ToString("N")[..12],
            Character = name,
            ClientId = "",
            League = league,
            LogSessionStart = default,
            StartedAt = now,
            LastSeenAt = now,
            EndedReason = EndedReason.Unknown
        };
        Store.Sessions.Add(session);
        return session;
    }

    /// A ledger session and the parsed log belong together when both carry the same client id.
    /// v1/empty client ids keep the original start-time comparison for compatibility.
    static bool SameLogSession(LedgerSession session, string client, DateTime logStart) =>
        !string.IsNullOrWhiteSpace(client) && !string.IsNullOrWhiteSpace(session.ClientId)
            ? session.ClientId == client
            : Math.Abs((session.LogSessionStart - logStart).TotalSeconds) < 1;

    static bool MatchesLogSession(LedgerSession session, string character, string client, DateTime logStart) =>
        SameCharacter(session.Character, character) && SameLogSession(session, client, logStart);

    LedgerSession? OpenSession(string character, string client, DateTime logStart) =>
        Store.Sessions.LastOrDefault(s => s.ClosedAt == null && MatchesLogSession(s, character, client, logStart));

    static void CloseSession(LedgerSession session, DateTime at, EndedReason reason)
    {
        var closedAt = at == default ? session.LastSeenAt : at;
        if (closedAt < session.StartedAt) closedAt = session.StartedAt;
        if (session.ClosedAt == null) session.ClosedAt = closedAt;
        session.EndedReason = reason;
    }

    /// Ingest the current GameLog. Returns true when something material changed and was saved.
    public bool Update(GameLog log, string character, string league, DateTime now)
    {
        if (!Enabled || !Loaded || ReadOnly) return false;
        character = (character ?? "").Trim();
        if (character == "") character = (log.Latest ?? "").Trim();
        if (character == "") character = "Unknown";
        var client = (log.Client ?? "").Trim();
        var sessionStart = log.SessionStart;
        var logNowRaw = log.SessionEnd != default ? log.SessionEnd : now;
        bool activity = sessionStart != default || log.Visits > 0 || log.Levels > 0 || log.MapRuns.Count > 0 || log.Whispers.Count > 0;
        bool changed = false;

        // The active character ends other characters' open sessions. Switching back later starts
        // a fresh session instead of re-attributing the other character's maps/trades.
        if (character != "Unknown")
            foreach (var other in Store.Sessions.Where(s => s.ClosedAt == null && !SameCharacter(s.Character, character)).ToList())
            {
                CloseSession(other, other.LastSeenAt, EndedReason.CharacterSwitch);
                changed = true;
            }

        var openLogSession = sessionStart != default ? OpenSession(character, client, sessionStart) : null;

        // Inactivity is inferred even when the tail has no new activity; a session that just
        // received newer events is not idle. Empty/close-only logs never create a session.
        bool idleClosedLog = false;
        DateTime idleClosedAt = default;
        foreach (var idle in Store.Sessions.Where(s => s.ClosedAt == null && s.LastSeenAt != default
            && now - s.LastSeenAt > TimeSpan.FromHours(2)).ToList())
        {
            if (ReferenceEquals(idle, openLogSession) && logNowRaw > idle.LastSeenAt) continue;
            if (ReferenceEquals(idle, openLogSession)) { idleClosedLog = true; idleClosedAt = idle.LastSeenAt; }
            CloseSession(idle, idle.LastSeenAt, EndedReason.Inactivity);
            changed = true;
        }

        if (!activity)
        {
            if (changed) Save();
            return changed;
        }

        var logStart = sessionStart != default ? sessionStart : FallbackStart(character, now);
        var logNow = log.SessionEnd != default && log.SessionEnd > logStart ? log.SessionEnd : now;

        // A clear/character-clear baseline is a fresh start: older log events must never reappear.
        var cleared = ClearedAtFor(character);
        bool clearClamped = false;
        if (cleared is DateTime clearedBoundary)
        {
            if (logNow <= clearedBoundary)
            {
                if (changed) Save();
                return changed;
            }
            if (logStart < clearedBoundary) { logStart = clearedBoundary; clearClamped = true; }
        }

        // A graceful close with no open session left was already handled; an open replacement
        // (after a reset or an inactivity close) must still be closed at the close timestamp.
        if (log.SessionClosed)
        {
            var hasOpen = Store.Sessions.Any(s => s.ClosedAt == null && MatchesLogSession(s, character, client, logStart));
            var hasClosed = Store.Sessions.Any(s => s.ClosedAt != null && MatchesLogSession(s, character, client, logStart));
            if (!hasOpen && hasClosed)
            {
                if (changed) Save();
                return changed;
            }
        }

        if (idleClosedLog && logNow <= idleClosedAt)
        {
            if (changed) Save();
            return changed;
        }

        var logSession = sessionStart != default ? OpenSession(character, client, logStart) : null;

        // A new client process replaces anything else still open for this character: the older
        // process is inferred to have ended, and a manual fallback is superseded by real play.
        if (sessionStart != default)
        {
            foreach (var stale in Store.Sessions.Where(s => s.ClosedAt == null && SameCharacter(s.Character, character)
                && !ReferenceEquals(s, logSession)).ToList())
            {
                CloseSession(stale, stale.LogSessionStart == default ? logStart : stale.LastSeenAt, EndedReason.ProcessReplaced);
                changed = true;
            }
        }

        var session = OpenSession(character, client, logStart);
        if (session == null)
        {
            bool seenLogSession = Store.Sessions.Any(s => SameLogSession(s, client, logStart));
            // A clear resumes at the cleared baseline with the current log totals as the base, so
            // pre-clear area loads/level-ups never count and the duration starts at the clear.
            var started = clearClamped ? logStart : (seenLogSession ? now : (sessionStart != default ? sessionStart : now));
            session = new LedgerSession
            {
                Id = Guid.NewGuid().ToString("N")[..12],
                Character = character,
                ClientId = client,
                League = league ?? "",
                LogSessionStart = logStart,
                StartedAt = started,
                LastSeenAt = clearClamped ? started : (seenLogSession ? now : (logNow > started ? logNow : started)),
                BaseVisits = clearClamped || seenLogSession ? log.Visits : 0,
                BaseLevels = clearClamped || seenLogSession ? log.Levels : 0
            };
            session.AreaLoads = Math.Max(0, log.Visits - session.BaseVisits);
            session.LevelUps = Math.Max(0, log.Levels - session.BaseLevels);
            Store.Sessions.Add(session);
            changed = true;
        }
        if (!string.IsNullOrWhiteSpace(client) && session.ClientId != client) { session.ClientId = client; changed = true; }
        if (!string.IsNullOrWhiteSpace(league) && session.League != league) { session.League = league; changed = true; }
        var known = log.Characters.FirstOrDefault(p => SameCharacter(p.Key, session.Character)).Value;
        if (known != null)
        {
            if (!string.IsNullOrWhiteSpace(known.Class) && session.Class != known.Class) { session.Class = known.Class; changed = true; }
            if (known.Level > session.Level) { session.Level = known.Level; changed = true; }
        }
        var visits = Math.Max(session.AreaLoads, Math.Max(0, log.Visits - session.BaseVisits));
        var levels = Math.Max(session.LevelUps, Math.Max(0, log.Levels - session.BaseLevels));
        if (visits != session.AreaLoads) { session.AreaLoads = visits; changed = true; }
        if (levels != session.LevelUps) { session.LevelUps = levels; changed = true; }
        if (logNow > session.LastSeenAt) { session.LastSeenAt = logNow; changed = true; }

        foreach (var run in log.MapRuns
            .Where(r => r.FinishedAt >= session.StartedAt.AddSeconds(-5))
            .Where(r => cleared is not DateTime clearAt || r.FinishedAt >= clearAt))
        {
            var key = string.IsNullOrWhiteSpace(run.Key) ? $"{run.Zone}|{run.FinishedAt.Ticks}|{run.Duration.Ticks}" : run.Key;
            var existing = session.Maps.FirstOrDefault(m => m.Key == key);
            if (existing == null)
            {
                session.Maps.Add(new LedgerMapRun { Key = key, Zone = run.Zone, AreaLevel = run.AreaLevel, DurationSeconds = run.Duration.TotalSeconds, FinishedAt = run.FinishedAt });
                changed = true;
            }
            else if (existing.DurationSeconds != run.Duration.TotalSeconds || existing.FinishedAt != run.FinishedAt || existing.Zone != run.Zone || existing.AreaLevel != run.AreaLevel)
            {
                existing.DurationSeconds = run.Duration.TotalSeconds;
                existing.FinishedAt = run.FinishedAt;
                existing.Zone = run.Zone;
                existing.AreaLevel = run.AreaLevel;
                changed = true;
            }
        }
        foreach (var whisper in log.Whispers
            .Where(_ => Policy.SaveTrades)
            .Where(w => w.At >= session.StartedAt.AddSeconds(-5))
            .Where(w => Store.TradeIngestAfter is not DateTime ingestAfter || w.At >= ingestAfter)
            .Where(w => cleared is not DateTime clearAt || w.At >= clearAt))
        {
            var key = KeyFor(whisper.Id);
            if (session.DismissedTradeIds.Contains(key)) continue;
            var existing = session.Trades.FirstOrDefault(t => t.Id == key);
            if (existing == null)
            {
                session.Trades.Add(new LedgerTrade
                {
                    Id = key,
                    At = whisper.At,
                    Incoming = whisper.Incoming,
                    Item = whisper.Item,
                    Amount = whisper.Amount,
                    Currency = whisper.Currency,
                    State = TradeState.Pending,
                    PriceSource = LedgerPriceSource.ListedWhisper,
                    UpdatedAt = now
                });
                changed = true;
            }
            else if (!existing.UserEdited
                && (existing.Item != whisper.Item || existing.Amount != whisper.Amount || existing.Currency != whisper.Currency))
            {
                existing.Item = whisper.Item;
                existing.Amount = whisper.Amount;
                existing.Currency = whisper.Currency;
                changed = true;
            }
        }
        // `Closing game gracefully` is a detected end: it wins over the inactivity inference
        // and closes at the log timestamp, after any final activity in the same tail is ingested.
        if (log.SessionClosed && log.SessionClosedAt != default && session.ClosedAt == null)
        {
            CloseSession(session, log.SessionClosedAt, EndedReason.GameClosed);
            changed = true;
        }
        if (changed) Save();
        return changed;
    }

    public bool SetTradeState(string id, TradeState state, DateTime now)
    {
        if (!Enabled || !Loaded || ReadOnly || string.IsNullOrWhiteSpace(id) || !Policy.SaveTrades) return false;
        var trade = Store.Sessions.SelectMany(s => s.Trades).LastOrDefault(t => t.Id == id);
        if (trade == null || trade.State == state) return false;
        var previousState = trade.State;
        var previousUpdatedAt = trade.UpdatedAt;
        trade.State = state;
        trade.UpdatedAt = now;
        if (Save()) return true;
        trade.State = previousState;
        trade.UpdatedAt = previousUpdatedAt;
        return false;
    }

    public TradeState? StateOf(string id) =>
        Store.Sessions.SelectMany(s => s.Trades).LastOrDefault(t => t.Id == id)?.State;

    public bool SetCampaign(string? character, IEnumerable<string> done, DateTime now)
    {
        if (!Enabled || !Loaded || ReadOnly) return false;
        var session = Store.Sessions.LastOrDefault(s => s != null && s.ClosedAt == null
            && (string.IsNullOrEmpty(character) || SameCharacter(s.Character, character)));
        if (session == null) return false;
        var next = (done ?? []).Where(v => !string.IsNullOrWhiteSpace(v)).ToHashSet(StringComparer.Ordinal);
        if (session.CampaignDone.SetEquals(next)) return false;
        var previous = session.CampaignDone;
        session.CampaignDone = next;
        if (Save()) return true;
        session.CampaignDone = previous;
        return false;
    }

    public bool SetAtlas(string? character, IEnumerable<string> done, DateTime now)
    {
        if (!Enabled || !Loaded || ReadOnly) return false;
        var session = Store.Sessions.LastOrDefault(s => s != null && s.ClosedAt == null
            && (string.IsNullOrEmpty(character) || SameCharacter(s.Character, character)));
        if (session == null) return false;
        var next = (done ?? []).Where(v => !string.IsNullOrWhiteSpace(v)).ToHashSet(StringComparer.Ordinal);
        if (session.AtlasDone.SetEquals(next)) return false;
        var previous = session.AtlasDone;
        session.AtlasDone = next;
        if (Save()) return true;
        session.AtlasDone = previous;
        return false;
    }

    public bool CloseCurrent(string character, DateTime now) => CloseCurrent(character, EndedReason.UserEnded, now);

    public IEnumerable<LedgerSession> ForCharacter(string? character) =>
        Store.Sessions.Where(s => s != null && (string.IsNullOrEmpty(character) || SameCharacter(s.Character, character)))
            .OrderByDescending(s => s.LastSeenAt);

    public static DateTime EndOf(LedgerSession session)
    {
        var end = session.ClosedAt ?? session.LastSeenAt;
        // A reset after hours away should not turn an old log session into an all-day session.
        if (session.ClosedAt is DateTime closed && closed - session.LastSeenAt > TimeSpan.FromHours(2)) end = session.LastSeenAt;
        return end;
    }

    public static LedgerStats Stats(LedgerSession session, DateTime? now = null)
    {
        var end = EndOf(session);
        if (now is DateTime current && session.ClosedAt == null && current > end && current - end < TimeSpan.FromMinutes(10)) end = current;
        var duration = end > session.StartedAt ? end - session.StartedAt : TimeSpan.Zero;
        var avg = session.Maps.Count == 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(session.Maps.Average(m => ClampSeconds(m.DurationSeconds)));
        var hours = Math.Max(1.0 / 60.0, duration.TotalHours);
        var rate = session.Maps.Count == 0 ? 0 : Math.Round(session.Maps.Count / hours, 1);
        var incoming = session.Trades.Where(t => t.Incoming).ToList();
        var completed = incoming.Count(t => t.State == TradeState.Completed);
        var completedWhisper = incoming.Count(t => t.State == TradeState.Completed && !t.Manual);
        var completedManual = incoming.Count(t => t.State == TradeState.Completed && t.Manual);
        var purchases = session.Trades.Count(t => !t.Incoming && t.State == TradeState.Completed);
        var distinctItems = session.Evaluations.Select(e => NormalizeItem(e.Item))
            .Where(item => item != "").Distinct(StringComparer.Ordinal).Count();
        return new(session.Maps.Count, avg, rate,
            completed,
            incoming.Count(t => t.State == TradeState.Pending),
            incoming.Count(t => t.State == TradeState.Cancelled),
            duration, session.CampaignDone.Count, session.AtlasDone.Count,
            incoming.Count(t => !t.Manual), completedWhisper, completedManual, purchases,
            session.Evaluations.Count, distinctItems,
            session.BuildGoalsDone, session.BuildGoalsTotal);
    }
}
