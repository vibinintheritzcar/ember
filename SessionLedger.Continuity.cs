using System.IO;
using System.Text;
using System.Text.Json;

namespace Ember;

/// Interface freeze for Continuity v1. W1 replaces these bodies with the tested schema-v2 behavior.
public sealed partial class SessionLedger
{
    const int MaxImportBytes = 16 * 1024 * 1024;
    bool policyConfigured;
    bool lastMasterEnabled;
    LedgerPolicy lastPolicy = new();

    public bool ReadOnly { get; private set; }
    public LedgerPolicy Policy { get; private set; } = new();
    public string ClearMarkerPath => path + ".cleared.json";

    /// Global clear baseline written by ClearAll. Log events older than this must not be re-added.
    public DateTime? ClearedAt => clearedAt;
    /// Per-character clear baselines written by ClearCharacter.
    public IReadOnlyDictionary<string, DateTime> ClearedCharacters => clearedCharacters;
    /// The clear baseline that applies to a character, or null when history was never cleared.
    public DateTime? ClearedAtFor(string character)
    {
        DateTime? at = clearedAt;
        if (!string.IsNullOrWhiteSpace(character) && clearedCharacters.TryGetValue(character.Trim(), out var scoped)
            && (at == null || scoped > at)) at = scoped;
        return at;
    }

    /// Applies the master switch and, when supplied, the category policy. A null policy keeps the
    /// current policy and watermarks (legacy/test path). Ingest watermarks are only moved forward:
    /// a first enable starts a fresh baseline when there is no history to resume, and re-enabling
    /// a category never backfills log events from the period it was off.
    public void Configure(bool enabled, LedgerPolicy? policy = null, DateTime? now = null)
    {
        if (policy == null)
        {
            // Legacy/test path: no policy or watermark changes.
            if (enabled)
            {
                if (!Loaded) Load();
                Enabled = true;
            }
            else
            {
                if (Enabled && Loaded) Save();
                Enabled = false;
            }
            lastMasterEnabled = enabled;
            return;
        }
        var next = policy;
        var stamp = now ?? DateTime.Now;
        if (enabled && !Loaded) Load();
        if (!Loaded)
        {
            Policy = lastPolicy = next;
            policyConfigured = true;
            lastMasterEnabled = false;
            Enabled = false;
            return;
        }
        if (ReadOnly)
        {
            Policy = lastPolicy = next;
            policyConfigured = true;
            lastMasterEnabled = enabled;
            Enabled = enabled;
            return;
        }
        bool changed = false;
        bool first = !policyConfigured;
        bool setBoth = enabled && ((first && Store.Sessions.Count == 0) || (!first && !lastMasterEnabled));
        if (setBoth)
        {
            // Fresh first enable, or the master was off: do not collect the log tail retroactively.
            if (Store.TradeIngestAfter != stamp) { Store.TradeIngestAfter = stamp; changed = true; }
            if (Store.EvaluationIngestAfter != stamp) { Store.EvaluationIngestAfter = stamp; changed = true; }
        }
        else if (enabled)
        {
            if (next.SaveTrades && !lastPolicy.SaveTrades) { Store.TradeIngestAfter = stamp; changed = true; }
            if (next.SaveEvaluations && !lastPolicy.SaveEvaluations) { Store.EvaluationIngestAfter = stamp; changed = true; }
        }
        Policy = next;
        lastPolicy = next;
        lastMasterEnabled = enabled;
        policyConfigured = true;
        if (enabled)
        {
            Enabled = true;
            if (changed) Save();
        }
        else
        {
            if (Enabled) Save();
            Enabled = false;
        }
    }

    public bool CloseCurrent(string character, EndedReason reason, DateTime now)
    {
        if (!Enabled || !Loaded || ReadOnly) return false;
        var sessions = Store.Sessions.Where(s => s.ClosedAt == null
            && (string.IsNullOrWhiteSpace(character) || SameCharacter(s.Character, character))).ToList();
        if (sessions.Count == 0) return false;
        var previous = sessions.Select(s => (Session: s, s.ClosedAt, s.EndedReason)).ToList();
        foreach (var session in sessions) CloseSession(session, now, reason);
        if (Save()) return true;
        foreach (var state in previous)
        {
            state.Session.ClosedAt = state.ClosedAt;
            state.Session.EndedReason = state.EndedReason;
        }
        return false;
    }

    /// One open session per character; a log-backed session always wins over a manual fallback.
    public LedgerSession? OpenSessionFor(string character) =>
        Store.Sessions.Where(s => s.ClosedAt == null
                && (string.IsNullOrWhiteSpace(character) || SameCharacter(s.Character, character)))
            .OrderByDescending(s => s.LogSessionStart != default)
            .ThenByDescending(s => s.LastSeenAt)
            .FirstOrDefault();

    /// Records the player's actual price/item/note. The listed whisper values are preserved and
    /// the state is never changed by an edit.
    public bool SetTradeActual(string id, decimal? amount, string? currency, string? item, string? note, DateTime now)
    {
        if (!Enabled || !Loaded || ReadOnly || string.IsNullOrWhiteSpace(id) || !Policy.SaveTrades) return false;
        var trade = Store.Sessions.SelectMany(s => s.Trades).LastOrDefault(t => t.Id == id);
        if (trade == null) return false;
        var previousAmount = trade.ActualAmount;
        var previousCurrency = trade.ActualCurrency;
        var previousItem = trade.Item;
        var previousNote = trade.Note;
        var previousSource = trade.PriceSource;
        var previousEdited = trade.UserEdited;
        var previousUpdatedAt = trade.UpdatedAt;
        trade.ActualAmount = amount;
        trade.ActualCurrency = string.IsNullOrWhiteSpace(currency) ? null : currency.Trim();
        if (item != null) trade.Item = item.Trim();
        if (note != null) trade.Note = note;
        trade.PriceSource = LedgerPriceSource.UserEdited;
        trade.UserEdited = true;
        trade.UpdatedAt = now;
        if (Save()) return true;
        trade.ActualAmount = previousAmount;
        trade.ActualCurrency = previousCurrency;
        trade.Item = previousItem;
        trade.Note = previousNote;
        trade.PriceSource = previousSource;
        trade.UserEdited = previousEdited;
        trade.UpdatedAt = previousUpdatedAt;
        return false;
    }

    public bool AddManualTrade(LedgerTrade trade, DateTime now) => AddManualTrade("", trade, now);

    /// A user-entered sale/purchase that had no whisper. It is completed unless explicitly cancelled,
    /// and it attaches to the supplied character's open session (or a fallback for that character).
    public bool AddManualTrade(string character, LedgerTrade trade, DateTime now)
    {
        if (!Enabled || !Loaded || ReadOnly || trade == null || !Policy.SaveTrades) return false;
        var previousId = trade.Id;
        if (string.IsNullOrWhiteSpace(trade.Id)) trade.Id = "manual-" + Guid.NewGuid().ToString("N")[..12];
        if (Store.Sessions.SelectMany(s => s.Trades).Any(t => t.Id == trade.Id)) return false;
        var previousManual = trade.Manual;
        var previousSource = trade.PriceSource;
        var previousState = trade.State;
        var previousAt = trade.At;
        var previousUpdatedAt = trade.UpdatedAt;
        var sessionCount = Store.Sessions.Count;
        var session = SessionForWrite(character, now);
        var createdSession = Store.Sessions.Count > sessionCount;
        var previousLastSeenAt = session.LastSeenAt;
        trade.Manual = true;
        trade.PriceSource = LedgerPriceSource.UserEntered;
        if (trade.State == TradeState.Pending) trade.State = TradeState.Completed;
        if (trade.At == default) trade.At = now;
        trade.UpdatedAt = now;
        session.Trades.Add(trade);
        if (session.LogSessionStart == default && now > session.LastSeenAt) session.LastSeenAt = now;
        if (Save()) return true;
        session.Trades.Remove(trade);
        if (createdSession) Store.Sessions.Remove(session);
        else session.LastSeenAt = previousLastSeenAt;
        trade.Id = previousId;
        trade.Manual = previousManual;
        trade.PriceSource = previousSource;
        trade.State = previousState;
        trade.At = previousAt;
        trade.UpdatedAt = previousUpdatedAt;
        return false;
    }

    /// Removes a row and remembers its id so a re-ingest of the same whisper cannot resurrect it.
    public bool DeleteTrade(string id, DateTime now)
    {
        if (!Enabled || !Loaded || ReadOnly || string.IsNullOrWhiteSpace(id) || !Policy.SaveTrades) return false;
        var session = Store.Sessions.LastOrDefault(s => s.Trades.Any(t => t.Id == id));
        var trade = session?.Trades.LastOrDefault(t => t.Id == id);
        if (session == null || trade == null) return false;
        var index = session.Trades.IndexOf(trade);
        var wasDismissed = session.DismissedTradeIds.Contains(id);
        session.Trades.Remove(trade);
        session.DismissedTradeIds.Add(id);
        if (Save()) return true;
        session.Trades.Insert(Math.Clamp(index, 0, session.Trades.Count), trade);
        if (!wasDismissed) session.DismissedTradeIds.Remove(id);
        return false;
    }

    public bool SetNote(string sessionId, string note, DateTime now)
    {
        if (!Enabled || !Loaded || ReadOnly || !Policy.SaveNotes) return false;
        var session = Store.Sessions.FirstOrDefault(s => s.Id == sessionId);
        if (session == null) return false;
        var text = note ?? "";
        if (session.Notes == text) return false;
        var previous = session.Notes;
        session.Notes = text;
        if (Save()) return true;
        session.Notes = previous;
        return false;
    }

    /// One row per distinct item+kind per session; a repeat updates the timestamp/result/note.
    public bool RecordEvaluation(string character, LedgerEvaluation evaluation, DateTime now)
    {
        if (!Enabled || !Loaded || ReadOnly || evaluation == null || !Policy.SaveEvaluations) return false;
        var item = (evaluation.Item ?? "").Trim();
        if (item == "") return false;
        var at = evaluation.At == default ? now : evaluation.At;
        if (Store.EvaluationIngestAfter is DateTime ingestAfter && at < ingestAfter) return false;
        var name = string.IsNullOrWhiteSpace(character) ? "Unknown" : character.Trim();
        var cleared = ClearedAtFor(name);
        if (cleared is DateTime clearAt && at < clearAt) return false;
        var sessionCount = Store.Sessions.Count;
        var session = SessionForWrite(name, now);
        var createdSession = Store.Sessions.Count > sessionCount;
        var previousEvaluations = session.Evaluations.ToList();
        var previousLastSeenAt = session.LastSeenAt;
        var id = KeyFor(session.Id + evaluation.Kind + NormalizeItem(item));
        var existing = session.Evaluations.FirstOrDefault(e => e.Id == id);
        DateTime previousAt = default;
        string? previousResult = null;
        string? previousNote = null;
        if (existing != null)
        {
            previousAt = existing.At;
            previousResult = existing.Result;
            previousNote = existing.Note;
            existing.At = at;
            existing.Result = evaluation.Result;
            existing.Note = evaluation.Note;
        }
        else
        {
            if (session.Evaluations.Count >= 200)
                session.Evaluations = session.Evaluations.OrderByDescending(e => e.At).Take(199).OrderBy(e => e.At).ToList();
            session.Evaluations.Add(new LedgerEvaluation
            {
                Id = id,
                At = at,
                Kind = evaluation.Kind,
                Item = item,
                BaseType = evaluation.BaseType,
                Slot = evaluation.Slot,
                Result = evaluation.Result,
                Note = evaluation.Note
            });
        }
        if (session.LogSessionStart == default && now > session.LastSeenAt) session.LastSeenAt = now;
        if (Save()) return true;
        if (createdSession)
        {
            Store.Sessions.Remove(session);
        }
        else
        {
            session.Evaluations = previousEvaluations;
            if (existing != null)
            {
                existing.At = previousAt;
                existing.Result = previousResult;
                existing.Note = previousNote;
            }
            session.LastSeenAt = previousLastSeenAt;
        }
        return false;
    }

    public bool SetBuildGoals(string character, int done, int total, DateTime now)
    {
        if (!Enabled || !Loaded || ReadOnly) return false;
        var session = OpenSessionFor(character);
        if (session == null) return false;
        total = Math.Max(0, total);
        done = Math.Clamp(done, 0, total);
        if (session.BuildGoalsDone == done && session.BuildGoalsTotal == total) return false;
        var previousDone = session.BuildGoalsDone;
        var previousTotal = session.BuildGoalsTotal;
        session.BuildGoalsDone = done;
        session.BuildGoalsTotal = total;
        if (Save()) return true;
        session.BuildGoalsDone = previousDone;
        session.BuildGoalsTotal = previousTotal;
        return false;
    }

    /// Envelope export. The clear marker is a separate file and is never part of the store.
    public string Export(DateTime now)
    {
        if (!Loaded) Load(backup: false);
        var envelope = new
        {
            app = "EmberJournal",
            schema = Math.Max(SchemaVersion, Store.SchemaVersion),
            exportedAt = now,
            store = Store
        };
        return JsonSerializer.Serialize(envelope, Format);
    }

    /// Validates an export without writing anything. Accepts the current envelope and the old
    /// raw SessionStore (v1) format for compatibility.
    JournalImportResult ParseImport(string json, out SessionStore? store)
    {
        store = null;
        if (string.IsNullOrWhiteSpace(json)) return new(false, "The file is empty.", 0, 0, 0);
        if (Encoding.UTF8.GetByteCount(json) > MaxImportBytes)
            return new(false, "The file is larger than 16 MB.", 0, 0, 0);
        JsonDocument document;
        try { document = JsonDocument.Parse(json); }
        catch (JsonException) { return new(false, "The file is not valid JSON.", 0, 0, 0); }
        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return new(false, "The file is not an Ember journal export.", 0, 0, 0);
            bool envelope = root.TryGetProperty("app", out var app) || root.TryGetProperty("store", out _);
            if (envelope)
            {
                if (!root.TryGetProperty("app", out app) || app.ValueKind != JsonValueKind.String
                    || app.GetString() != "EmberJournal")
                    return new(false, "This is not an Ember journal export.", 0, 0, 0);
                if (!root.TryGetProperty("schema", out var schemaElement) || !schemaElement.TryGetInt32(out var schema))
                    return new(false, "The export is missing its schema version.", 0, 0, 0);
                if (schema > SchemaVersion)
                    return new(false, "This export was created by a newer Ember (schema " + schema + ").", 0, 0, 0);
                if (schema < 1)
                    return new(false, "The export schema is invalid.", 0, 0, 0);
                if (!root.TryGetProperty("store", out var storeElement) || storeElement.ValueKind != JsonValueKind.Object)
                    return new(false, "The export has no readable session history.", 0, 0, 0);
                try { store = JsonSerializer.Deserialize<SessionStore>(storeElement.GetRawText(), Format); }
                catch (Exception ex) when (ex is JsonException or NotSupportedException)
                {
                    return new(false, "The export history could not be read.", 0, 0, 0);
                }
                if (store != null && store.SchemaVersion > SchemaVersion)
                    return new(false, "This export was created by a newer Ember (schema " + store.SchemaVersion + ").", 0, 0, 0);
            }
            else
            {
                var version = root.TryGetProperty("SchemaVersion", out var versionElement) && versionElement.TryGetInt32(out var parsed)
                    ? parsed
                    : 2;
                if (version > SchemaVersion)
                    return new(false, "This history was created by a newer Ember (schema " + version + ").", 0, 0, 0);
                try { store = JsonSerializer.Deserialize<SessionStore>(json, Format); }
                catch (Exception ex) when (ex is JsonException or NotSupportedException)
                {
                    return new(false, "The file is not valid session history.", 0, 0, 0);
                }
            }
            if (store == null || store.Sessions == null)
                return new(false, "The file has no readable session history.", 0, 0, 0);
            Normalize(store);
            store.SchemaVersion = SchemaVersion;
            int trades = store.Sessions.Sum(s => s.Trades.Count);
            int evaluations = store.Sessions.Sum(s => s.Evaluations.Count);
            return new(true, "Ready to import " + store.Sessions.Count + " sessions.",
                store.Sessions.Count, trades, evaluations);
        }
    }

    public JournalImportResult PreviewImport(string json) => ParseImport(json, out _);

    /// Replaces the current history after a pre-import backup. Validation happens before any write.
    public JournalImportResult Import(string json, DateTime now)
    {
        if (!Loaded) Load();
        if (ReadOnly)
            return new(false, "This history was created by a newer Ember and cannot be replaced.", 0, 0, 0);
        var result = ParseImport(json, out var imported);
        if (!result.Ok || imported == null) return result;
        if (File.Exists(path))
        {
            // Milliseconds plus a GUID keep two imports in the same second from overwriting each other.
            var backup = path + ".pre-import-" + now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N")[..8];
            try { File.Copy(path, backup, true); }
            catch { return new(false, "The current history could not be backed up.", 0, 0, 0); }
        }
        imported.SchemaVersion = SchemaVersion;
        imported.UpdatedAt = now;
        imported.TradeIngestAfter = imported.TradeIngestAfter is DateTime tradeAfter && tradeAfter > now ? tradeAfter : now;
        imported.EvaluationIngestAfter = imported.EvaluationIngestAfter is DateTime evaluationAfter && evaluationAfter > now ? evaluationAfter : now;
        var previous = Store;
        Store = imported;
        if (!Persist(backup: false))
        {
            Store = previous;
            return new(false, "The imported history could not be written.", 0, 0, 0);
        }
        Loaded = true;
        ReadOnly = false;
        fallbackStart = default;
        fallbackCharacter = "";
        // The import replaces history, so the old clear baseline must not suppress it any more.
        clearedAt = null;
        clearedCharacters.Clear();
        TryDelete(ClearMarkerPath);
        TryDelete(ClearMarkerPath + ".tmp");
        foreach (var old in Residue(ClearMarkerPath)) TryDelete(old);
        TryDelete(path + ".bak");
        LastNotice = "";
        return new(true, "Imported " + result.Sessions + " sessions.", result.Sessions, result.Trades, result.Evaluations);
    }

    Dictionary<string, DateTime> SnapshotCharacters() =>
        new(clearedCharacters, StringComparer.OrdinalIgnoreCase);

    void RestoreCharacters(Dictionary<string, DateTime> previous)
    {
        clearedCharacters.Clear();
        foreach (var pair in previous) clearedCharacters[pair.Key] = pair.Value;
    }

    /// Deletes ledger.json and .bak, then keeps only a timestamp marker so old log lines do not
    /// reappear. The marker is written first: when that fails nothing else is touched.
    public bool ClearAll()
    {
        if (!Loaded) Load();
        if (ReadOnly) return false;
        var previousClearedAt = clearedAt;
        var previousCharacters = SnapshotCharacters();
        clearedAt = DateTime.Now;
        clearedCharacters.Clear();
        if (!WriteMarker())
        {
            clearedAt = previousClearedAt;
            RestoreCharacters(previousCharacters);
            LastNotice = "Session history could not be cleared; the clear marker could not be written.";
            return false;
        }
        var deleted = DeleteLedgerFiles();
        fallbackStart = default;
        fallbackCharacter = "";
        Store = new SessionStore();
        Loaded = true;
        LastNotice = deleted ? "" : "Session history was cleared, but some history files could not be deleted.";
        return deleted;
    }

    /// Removes only that character's sessions (and their rows), keeping other characters. The
    /// marker records a per-character baseline and is written before the store is rewritten.
    public bool ClearCharacter(string character)
    {
        character = (character ?? "").Trim();
        if (character == "") return false;
        if (!Loaded) Load();
        if (ReadOnly) return false;
        var previousClearedAt = clearedAt;
        var previousCharacters = SnapshotCharacters();
        var markerExisted = File.Exists(ClearMarkerPath);
        var snapshot = Store.Sessions.ToList();
        clearedCharacters[character] = DateTime.Now;
        if (!WriteMarker())
        {
            clearedAt = previousClearedAt;
            RestoreCharacters(previousCharacters);
            LastNotice = "Session history for " + character + " could not be cleared; the clear marker could not be written.";
            return false;
        }
        var removed = Store.Sessions.RemoveAll(s => SameCharacter(s.Character, character));
        bool persisted;
        bool storeFailed = false;
        if (removed == 0)
        {
            // Nothing to rewrite, but temp/corrupt copies could still hold this character's rows.
            persisted = DeleteClearResidue(deleteBackup: false);
        }
        else if (Store.Sessions.Count == 0)
        {
            persisted = DeleteLedgerFiles();
        }
        else
        {
            persisted = Persist(backup: false);
            if (persisted)
            {
                // The old .bak and corrupt copies may still contain the cleared rows.
                persisted = DeleteClearResidue(deleteBackup: true);
            }
            else
            {
                // Keep the in-memory view consistent with the untouched file.
                Store.Sessions = snapshot;
                storeFailed = true;
            }
        }
        if (!persisted)
        {
            if (storeFailed)
            {
                // Nothing was rewritten: a failed clear must not leave a baseline that claims
                // it succeeded, nor a marker claiming the character is gone.
                clearedAt = previousClearedAt;
                RestoreCharacters(previousCharacters);
                if (markerExisted) WriteMarker();
                else
                {
                    TryDelete(ClearMarkerPath);
                    TryDelete(ClearMarkerPath + ".tmp");
                }
            }
            LastNotice = storeFailed
                ? "Session history for " + character + " could not be updated; the clear was not applied."
                : "Session history was cleared for " + character + ", but some old copies could not be deleted.";
            return false;
        }
        if (SameCharacter(fallbackCharacter, character)) { fallbackStart = default; fallbackCharacter = ""; }
        Loaded = true;
        LastNotice = "";
        return true;
    }

    public static JournalSummary Summarize(IEnumerable<LedgerSession> sessions, DateTime? now = null)
    {
        var list = (sessions ?? []).Where(s => s != null).ToList();
        if (list.Count == 0)
            return new(0, TimeSpan.Zero, 0, TimeSpan.Zero, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, default, default, 0);
        var stats = list.Select(s => Stats(s, now)).ToList();
        // Extreme but readable timestamps must not overflow the aggregate.
        long ticks = 0;
        foreach (var stat in stats)
            ticks = stat.Duration.Ticks > long.MaxValue - ticks ? long.MaxValue : ticks + stat.Duration.Ticks;
        var duration = TimeSpan.FromTicks(ticks);
        var maps = list.Sum(s => s.Maps.Count);
        var mapSeconds = list.Sum(s => s.Maps.Sum(m => ClampSeconds(m.DurationSeconds)));
        var average = maps == 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(ClampSeconds(mapSeconds / maps));
        var hours = Math.Max(1.0 / 60.0, duration.TotalHours);
        var rate = maps == 0 ? 0 : Math.Round(maps / hours, 1);
        var latestBuild = list.Where(s => s.BuildGoalsTotal > 0)
            .OrderByDescending(s => s.LastSeenAt).ThenByDescending(s => s.BuildGoalsTotal).FirstOrDefault();
        var from = list.Min(s => s.StartedAt);
        var to = list.Max(EndOf);
        return new(
            list.Count, duration, maps, average, rate,
            stats.Sum(s => s.Whispers), stats.Sum(s => s.CompletedWhisper), stats.Sum(s => s.CompletedManual),
            stats.Sum(s => s.Purchases), stats.Sum(s => s.Pending), stats.Sum(s => s.Cancelled),
            stats.Sum(s => s.Evaluations),
            list.SelectMany(s => s.Evaluations).Select(e => NormalizeItem(e.Item))
                .Where(item => item != "").Distinct(StringComparer.Ordinal).Count(),
            stats.Max(s => s.CampaignDone), stats.Max(s => s.AtlasDone),
            latestBuild?.BuildGoalsDone ?? 0, latestBuild?.BuildGoalsTotal ?? 0,
            from, to,
            list.Sum(s => s.Trades.Count(t => t.Incoming && t.State == TradeState.Completed
                && (t.ActualAmount != null || t.Manual))));
    }
}
