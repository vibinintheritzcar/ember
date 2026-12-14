using System.IO;
using System.Text.Json;
using Ember;

/// W1 core checks: schema v2 migration, clear marker, session lifecycle and fallback sessions.
public static class JournalCoreCheck
{
    public static void Run()
    {
        V1Migration();
        FutureSchemaIsReadOnly();
        ReadOnlyCorruptMarkerPreserved();
        ClearMarkerRoundTrip();
        ClearRemovesResidue();
        ClearCharacterScoped();
        ClearCharacterKeepsBackupOnFailure();
        LegacyClearWritesMarker();
        GracefulCloseEndsSession();
        ChatClosePhraseIgnored();
        PidChangeReplacesSession();
        FallbackClosesOnRealStart();
        InactivityIsInferred();
        InactivitySweepWithoutActivity();
        UserEndClosesAtNow();
        RestartSamePidResumes();
        ResetResumeThenClose();
        CharacterChangeSplitsSession();
        LeagueChangeUpdatesSession();
        TailSlideKeepsSession();
        ClockSkewAndOutOfOrder();
        PruneKeepsOpenSession();
        MissingLogStartsEmptyNoThrow();
        TradeEditPreservesListed();
        ReingestKeepsUserEdit();
        DeletedTradeStaysDeleted();
        ManualTradeCountsSeparately();
        ManualPurchaseSeparate();
        CompletionRateNeverOver100();
        ManualTradeFallback();
        ManualTradeCharacterFallback();
        NoSellerNameInLedger();
        EvaluationDedupe();
        EvaluationDisabledWritesNothing();
        EvaluationAttachesToFallback();
        TradeToggleNoBackfill();
        RetentionClampsAndPrunes();
        NotesToggle();
        BuildGoalsSnapshot();
        PolicyWatermarks();
        ConfigureLegacyAndPolicy();
        SummaryAggregates();
        ClearDeletesAndMarks();
        ClearCharacterOnly();
        ExportEnvelope();
        ImportPreviewDoesNotWrite();
        ImportLegacyRawV1();
        ImportRejectsBadFiles();
        ImportBacksUpCurrent();
        ImportBackupNamesAreUnique();
        ImportRollsBackOnWriteFailure();
        ImportRoundTrip();
        LoadWithoutBackupDoesNotTouchBak();
        SaveFailureIsReported();
        FailedSaveDoesNotPersist();
        ClearMarkerFailureLeavesStore();
        MalformedDataNormalizes();
        ManualTradeLeagueFallback();
        TradeStateRespectsToggle();
        Console.WriteLine("Journal core PASS");
    }

    static void V1Migration()
    {
        var dir = Scratch();
        try
        {
            var path = Path.Combine(dir, "ledger.json");
            var v1 = """
            {
              "SchemaVersion": 1,
              "UpdatedAt": "2026-12-01T12:00:00",
              "Sessions": [
                {
                  "Id": "s1",
                  "Character": "Kaelen",
                  "Class": "Deadeye",
                  "Level": 85,
                  "League": "Standard",
                  "LogSessionStart": "2026-12-01T09:00:00",
                  "StartedAt": "2026-12-01T09:00:00",
                  "LastSeenAt": "2026-12-01T11:00:00",
                  "ClosedAt": "2026-12-01T11:00:00",
                  "BaseVisits": 0,
                  "BaseLevels": 0,
                  "AreaLoads": 12,
                  "LevelUps": 2,
                  "Notes": "old note",
                  "Maps": [
                    { "Key": "MapBluff|900|1", "Zone": "Bluff", "AreaLevel": 79, "DurationSeconds": 300, "FinishedAt": "2026-12-01T09:30:00" }
                  ],
                  "Trades": [
                    { "Id": "tradehash1", "At": "2026-12-01T10:00:00", "Incoming": true, "Item": "Storm Band", "Amount": 5, "Currency": "exalted", "State": "Completed", "UpdatedAt": "2026-12-01T10:01:00" }
                  ]
                }
              ]
            }
            """;
            File.WriteAllText(path, v1);
            var ledger = new SessionLedger(path);
            ledger.Configure(true);
            Assert(!ledger.ReadOnly, "a v1 ledger must open writable");
            Assert(ledger.Store.SchemaVersion == 1, "in-memory schema should stay 1 until save");
            Assert(File.ReadAllText(path) == v1, "loading a v1 ledger must not rewrite it");
            var session = ledger.Store.Sessions.Single();
            Assert(session.EndedReason == EndedReason.Unknown, "v1 EndedReason should default to Unknown");
            Assert(session.Evaluations.Count == 0 && session.DismissedTradeIds.Count == 0
                && session.BuildGoalsDone == 0 && session.BuildGoalsTotal == 0, "v2 fields should default on a v1 read");
            Assert(session.Maps.Single().Zone == "Bluff" && session.Trades.Single().Item == "Storm Band"
                && session.Trades.Single().Amount == 5m && session.Trades.Single().State == TradeState.Completed,
                "v1 map/trade values must survive");
            Assert(ledger.Save(), "saving a migrated v1 ledger failed");
            var saved = JsonDocument.Parse(File.ReadAllText(path)).RootElement;
            Assert(saved.GetProperty("SchemaVersion").GetInt32() == 2, "save must write schema 2");
            var savedSession = saved.GetProperty("Sessions")[0];
            Assert(savedSession.GetProperty("Maps")[0].GetProperty("Zone").GetString() == "Bluff", "map lost on migration");
            Assert(savedSession.GetProperty("Trades")[0].GetProperty("Amount").GetDecimal() == 5m, "trade lost on migration");
            Assert(savedSession.TryGetProperty("EndedReason", out _) && savedSession.TryGetProperty("Evaluations", out _)
                && savedSession.TryGetProperty("DismissedTradeIds", out _), "v2 fields missing from the saved ledger");
            Assert(File.Exists(path + ".bak"), "saving must keep a .bak");
            Assert(JsonDocument.Parse(File.ReadAllText(path + ".bak")).RootElement.GetProperty("SchemaVersion").GetInt32() == 1,
                ".bak should preserve the pre-migration file");
        }
        finally { Cleanup(dir); }
    }

    static void FutureSchemaIsReadOnly()
    {
        var dir = Scratch();
        try
        {
            var path = Path.Combine(dir, "ledger.json");
            File.WriteAllText(path, """
            {
              "SchemaVersion": 99,
              "UpdatedAt": "2026-12-01T12:00:00",
              "UnknownField": true,
              "Sessions": [
                { "Id": "future", "Character": "Kaelen", "StartedAt": "2026-12-01T09:00:00", "LastSeenAt": "2026-12-01T10:00:00" }
              ]
            }
            """);
            var before = File.ReadAllBytes(path);
            var ledger = new SessionLedger(path);
            ledger.Configure(true);
            Assert(ledger.ReadOnly, "a future schema must load read-only");
            Assert(ledger.LastNotice.Contains("newer"), "notice should mention a newer Ember: " + ledger.LastNotice);
            Assert(ledger.Store.Sessions.Count == 1 && ledger.Store.Sessions[0].Character == "Kaelen",
                "known fields should still be readable");
            Assert(File.ReadAllBytes(path).SequenceEqual(before), "a future ledger must never be rewritten");
            Assert(!ledger.Save(), "Save must refuse a read-only ledger");
            Assert(!ledger.ClearAll(), "ClearAll must refuse a read-only ledger");
            Assert(File.ReadAllBytes(path).SequenceEqual(before), "read-only actions touched the file");
            Assert(!File.Exists(path + ".bak"), "a future ledger must not be backed up or overwritten");
            ledger.Configure(false);
            Assert(File.ReadAllBytes(path).SequenceEqual(before), "disabling must not rewrite a future ledger");
        }
        finally { Cleanup(dir); }
    }

    static void ReadOnlyCorruptMarkerPreserved()
    {
        var dir = Scratch();
        try
        {
            var path = Path.Combine(dir, "ledger.json");
            File.WriteAllText(path, """
            {
              "SchemaVersion": 99,
              "Sessions": []
            }
            """);
            File.WriteAllText(path + ".cleared.json", "{broken");
            var before = File.ReadAllBytes(path);
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.ReadOnly, "expected a read-only ledger");
            Assert(File.Exists(ledger.ClearMarkerPath), "a read-only load moved the corrupt marker");
            Assert(!Directory.EnumerateFiles(dir, "*.corrupt-*").Any(), "a read-only load wrote a corrupt copy");
            Assert(File.ReadAllBytes(path).SequenceEqual(before), "the future ledger was touched");
            Assert(ledger.LastNotice.Contains("clear marker"), "the corrupt marker should be reported: " + ledger.LastNotice);
            Assert(ledger.ClearedAt == null && ledger.ClearedCharacters.Count == 0, "a corrupt marker must not keep a baseline");
        }
        finally { Cleanup(dir); }
    }

    static void ClearMarkerRoundTrip()
    {
        var dir = Scratch();
        try
        {
            var path = Path.Combine(dir, "ledger.json");
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Gen(9, At(10, 1), "MapBluff"),
                Line(9, At(10, 1, 1), Enter("Bluff")),
                Line(9, At(10, 6), Enter("Hideout")),
                Line(9, At(10, 7), Whisper("Storm Band", 5, "Exalted Orbs")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 10)), "seed update failed");
            var tradeId = ledger.Store.Sessions.Single().Trades.Single().Id;
            Assert(ledger.SetTradeState(tradeId, TradeState.Completed, At(10, 11)), "seed second save failed");
            Assert(File.Exists(path) && File.Exists(path + ".bak"), "seed did not create ledger.json and .bak");
            Assert(ledger.ClearAll(), "ClearAll failed");
            Assert(!File.Exists(path) && !File.Exists(path + ".bak"), "ClearAll must delete ledger.json and .bak");
            Assert(ledger.ClearMarkerPath == path + ".cleared.json", "unexpected marker path " + ledger.ClearMarkerPath);
            Assert(File.Exists(ledger.ClearMarkerPath), "the clear marker was not written");
            var markerText = File.ReadAllText(ledger.ClearMarkerPath);
            var marker = JsonDocument.Parse(markerText).RootElement;
            var names = marker.EnumerateObject().Select(p => p.Name).ToArray();
            Assert(names.Length > 0 && names.All(n => n is "ClearedAt" or "Characters"),
                "the marker must only hold timestamps: " + string.Join(",", names));
            Assert(marker.TryGetProperty("ClearedAt", out var cleared) && cleared.ValueKind == JsonValueKind.String,
                "the marker needs a ClearedAt timestamp");
            Assert(!markerText.Contains("Kaelen") && !markerText.Contains("Storm Band") && !markerText.Contains("Sessions"),
                "the marker must not hold character/trade history");
            Assert(ledger.ClearedAt != null, "ClearAll did not set the in-memory baseline");
            Assert(ledger.ClearedCharacters.Count == 0, "ClearAll should clear per-character marks");
            Assert(ledger.Store.Sessions.Count == 0, "ClearAll did not reset the store");
            var baseline = ledger.ClearedAt;
            var reloaded = Ledger(dir);
            reloaded.Configure(true);
            Assert(reloaded.Store.Sessions.Count == 0, "cleared history came back");
            Assert(reloaded.ClearedAt == baseline, "Load must read the clear marker");
            Assert(reloaded.ClearedCharacters.Count == 0, "unexpected per-character marks after reload");
            Assert(reloaded.LastNotice == "", "unexpected notice: " + reloaded.LastNotice);
        }
        finally { Cleanup(dir); }
    }

    static void ClearRemovesResidue()
    {
        var dir = Scratch();
        try
        {
            var path = Path.Combine(dir, "ledger.json");
            var logPath = LogFile(dir, Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 1)), "seed failed");
            Assert(ledger.Save(), "second save failed");
            File.WriteAllText(path + ".tmp", "{stale");
            File.WriteAllText(ledger.ClearMarkerPath + ".tmp", "{stale");
            File.WriteAllText(path + ".corrupt-20200101-000000", "{old");
            File.WriteAllText(ledger.ClearMarkerPath + ".corrupt-20200101-000000", "{old");
            File.WriteAllText(path + ".pre-import-20200101-000000-abcdef12", "{old history");
            Assert(ledger.ClearAll(), "ClearAll failed");
            Assert(!File.Exists(path) && !File.Exists(path + ".bak"), "ledger files remain");
            Assert(!File.Exists(path + ".tmp") && !File.Exists(ledger.ClearMarkerPath + ".tmp"),
                "ClearAll must delete stale .tmp files");
            Assert(!Directory.EnumerateFiles(dir, "*.corrupt-*").Any(),
                "ClearAll must delete corrupt ledger and marker copies");
            Assert(!Directory.EnumerateFiles(dir, "*.pre-import-*").Any(),
                "ClearAll must delete pre-import backups");
            Assert(File.Exists(ledger.ClearMarkerPath), "the marker is missing");
        }
        finally { Cleanup(dir); }
    }

    static void ClearCharacterKeepsBackupOnFailure()
    {
        var dir = Scratch();
        try
        {
            var first = Sub(dir, "a");
            var second = Sub(dir, "b");
            var path = Path.Combine(dir, "ledger.json");
            var logA = LogFile(first, Line(9, At(9, 0), Ding("Kaelen", "Deadeye", 85)));
            var logB = LogFile(second, Line(10, At(9, 30), Ding("Mira", "Monk", 12)));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logA), "Kaelen", "Standard", At(9, 10)), "Kaelen seed failed");
            Assert(ledger.Update(GameLog.Read(logB), "Mira", "Standard", At(9, 40)), "Mira seed failed");
            Assert(File.Exists(path + ".bak"), "seed did not leave a .bak");
            // A directory where the atomic temp file belongs makes the scoped persist fail.
            Directory.CreateDirectory(path + ".tmp");
            Assert(!ledger.ClearCharacter("Kaelen"), "ClearCharacter must report a failed persist");
            Assert(File.Exists(path + ".bak"), "a failed scoped clear must keep the .bak");
            Assert(File.ReadAllText(path).Contains("Kaelen"), "a failed scoped clear must not rewrite the ledger");
            Assert(ledger.ClearedAtFor("Kaelen") == null, "a failed scoped clear left an in-memory baseline");
            Assert(!File.Exists(ledger.ClearMarkerPath), "a failed scoped clear wrote a marker");
        }
        finally { Cleanup(dir); }
    }

    static void LegacyClearWritesMarker()
    {
        var dir = Scratch();
        try
        {
            var path = Path.Combine(dir, "ledger.json");
            var logPath = LogFile(dir, Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 1)), "seed failed");
            ledger.Clear();
            Assert(!File.Exists(path) && !File.Exists(path + ".bak"), "legacy Clear must delete the ledger");
            Assert(ledger.Store.Sessions.Count == 0, "legacy Clear must reset the store");
            Assert(File.Exists(ledger.ClearMarkerPath), "legacy Clear must write the clear marker");
            Assert(ledger.ClearedAt != null, "legacy Clear must publish the baseline");
            var reloaded = Ledger(dir);
            reloaded.Configure(true);
            Assert(reloaded.Store.Sessions.Count == 0 && reloaded.ClearedAt != null, "legacy Clear did not persist");
        }
        finally { Cleanup(dir); }
    }

    static void ClearCharacterScoped()
    {
        var dir = Scratch();
        try
        {
            var first = Sub(dir, "a");
            var second = Sub(dir, "b");
            var path = Path.Combine(dir, "ledger.json");
            var logA = LogFile(first,
                Line(9, At(9, 0), Ding("Kaelen", "Deadeye", 85)),
                Gen(9, At(9, 1), "MapBluff"),
                Line(9, At(9, 1, 1), Enter("Bluff")));
            var logB = LogFile(second,
                Line(10, At(9, 30), Ding("Mira", "Monk", 12)),
                Gen(10, At(9, 31), "MapSteppe"),
                Line(10, At(9, 31, 1), Enter("Steppe")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logA), "Kaelen", "Standard", At(9, 10)), "Kaelen seed failed");
            Assert(ledger.Update(GameLog.Read(logB), "Mira", "Standard", At(9, 40)), "Mira seed failed");
            Assert(ledger.Store.Sessions.Count == 2, "expected two sessions");
            Assert(File.Exists(path + ".bak"), "seed did not leave a .bak");
            File.WriteAllText(path + ".tmp", "{stale");
            File.WriteAllText(ledger.ClearMarkerPath + ".tmp", "{stale");
            File.WriteAllText(path + ".corrupt-20200101-000000", "{old");
            File.WriteAllText(ledger.ClearMarkerPath + ".corrupt-20200101-000000", "{old");
            File.WriteAllText(path + ".pre-import-20200101-000000-abcdef12", "{old history");
            Assert(ledger.ClearCharacter("Kaelen"), "ClearCharacter failed");
            Assert(ledger.Store.Sessions.Count == 1 && ledger.Store.Sessions[0].Character == "Mira",
                "scoped clear removed the wrong sessions");
            Assert(File.Exists(path), "scoped clear must keep the ledger when other sessions remain");
            Assert(!File.ReadAllText(path).Contains("Kaelen"), "the cleared character is still in the ledger");
            Assert(!File.Exists(path + ".bak"), "scoped clear must not leave a .bak with cleared rows");
            Assert(!File.Exists(path + ".tmp") && !File.Exists(ledger.ClearMarkerPath + ".tmp"),
                "scoped clear must remove stale .tmp files");
            Assert(!Directory.EnumerateFiles(dir, "*.corrupt-*").Any(),
                "scoped clear must not leave corrupt copies that can hold cleared rows");
            Assert(!Directory.EnumerateFiles(dir, "*.pre-import-*").Any(),
                "scoped clear must delete pre-import backups");
            Assert(ledger.ClearedAtFor("Kaelen") != null, "per-character baseline missing");
            Assert(ledger.ClearedAtFor("Mira") == null, "the other character must not get a baseline");
            var reloaded = Ledger(dir);
            reloaded.Configure(true);
            Assert(reloaded.Store.Sessions.Count == 1 && reloaded.Store.Sessions[0].Character == "Mira",
                "scoped clear did not persist");
            Assert(reloaded.ClearedCharacters.ContainsKey("Kaelen"), "the marker did not reload the cleared character");
            Assert(reloaded.ClearCharacter("Mira"), "the last ClearCharacter failed");
            Assert(reloaded.Store.Sessions.Count == 0 && !File.Exists(path),
                "clearing the last character should delete the ledger");
            Assert(File.Exists(reloaded.ClearMarkerPath), "the marker is missing after the last character clear");
        }
        finally { Cleanup(dir); }
    }

    static void GracefulCloseEndsSession()
    {
        var dir = Scratch();
        try
        {
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Gen(9, At(10, 1), "MapBluff"),
                Line(9, At(10, 1, 1), Enter("Bluff")),
                Line(9, At(10, 6), "Closing game gracefully"));
            var log = GameLog.Read(logPath);
            Assert(log.SessionClosed, "SessionClosed was not detected");
            Assert(log.SessionClosedAt == At(10, 6), "SessionClosedAt was " + log.SessionClosedAt);
            Assert(log.SessionEnd == At(10, 6), "SessionEnd should include the close");
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(log, "Kaelen", "Standard", At(10, 7)), "the close update reported no change");
            var session = ledger.Store.Sessions.Single();
            Assert(session.ClosedAt == At(10, 6) && session.EndedReason == EndedReason.GameClosed,
                $"graceful close got {session.ClosedAt} / {session.EndedReason}");
            Assert(session.LastSeenAt == At(10, 6), "LastSeenAt should reach the close");
            Assert(SessionLedger.Stats(session).Duration == TimeSpan.FromMinutes(6),
                "duration was " + SessionLedger.Stats(session).Duration);
            Assert(!ledger.Update(log, "Kaelen", "Standard", At(10, 8)), "an already handled close changed the ledger again");
            Assert(ledger.Store.Sessions.Count == 1, "a post-close session was created");

            var closeOnly = Sub(dir, "closeonly");
            var closeOnlyPath = LogFile(closeOnly, Line(9, At(11, 0), "Closing game gracefully"));
            var closeOnlyLog = GameLog.Read(closeOnlyPath);
            Assert(closeOnlyLog.SessionClosed && closeOnlyLog.SessionClosedAt == At(11, 0), "close-only log was not parsed");
            Assert(!ledger.Update(closeOnlyLog, "Kaelen", "Standard", At(11, 1)),
                "a close-only log created a session");
            Assert(ledger.Store.Sessions.Count == 1, "a close-only log changed the history");
        }
        finally { Cleanup(dir); }
    }

    static void ChatClosePhraseIgnored()
    {
        var dir = Scratch();
        try
        {
            // The live client logs the bare system message `Closing game gracefully`; a chat
            // line that merely contains the phrase must not end the session.
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Line(9, At(10, 1), ": Buyer: Closing game gracefully"),
                Line(9, At(10, 2), "@From Buyer: Hi, I'd like to buy your Closing game gracefully listed for 5 Exalted Orbs in Standard"));
            var log = GameLog.Read(logPath);
            Assert(!log.SessionClosed && log.SessionClosedAt == default,
                "a chat line containing the phrase closed the session");
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(log, "Kaelen", "Standard", At(10, 3)), "chat log update failed");
            Assert(ledger.Store.Sessions.Single().ClosedAt == null, "a chat line closed the ledger session");

            var exact = Sub(dir, "exact");
            var exactPath = LogFile(exact, Line(9, At(11, 0), "Closing game gracefully"));
            var exactLog = GameLog.Read(exactPath);
            Assert(exactLog.SessionClosed && exactLog.SessionClosedAt == At(11, 0),
                "the exact system close message was not parsed");
        }
        finally { Cleanup(dir); }
    }

    static void PidChangeReplacesSession()
    {
        var dir = Scratch();
        try
        {
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Gen(9, At(10, 1), "MapBluff"),
                Line(9, At(10, 1, 1), Enter("Bluff")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 6)), "first process seed failed");
            var first = ledger.Store.Sessions.Single();
            Assert(first.LastSeenAt == At(10, 1, 1), "unexpected first LastSeenAt " + first.LastSeenAt);
            File.AppendAllText(logPath, "\n" + string.Join("\n",
                Line(10, At(10, 10), Ding("Kaelen", "Deadeye", 86)),
                Gen(10, At(10, 11), "MapBluff"),
                Line(10, At(10, 11, 1), Enter("Bluff"))));
            var next = GameLog.Read(logPath);
            Assert(next.SessionStart == At(10, 10), "PID reset did not restart the session: " + next.SessionStart);
            Assert(ledger.Update(next, "Kaelen", "Standard", At(10, 16)), "the replacement update changed nothing");
            Assert(ledger.Store.Sessions.Count == 2, "a PID change should leave old and new sessions");
            Assert(first.ClosedAt == At(10, 1, 1), "previous session closed at " + first.ClosedAt);
            Assert(first.EndedReason == EndedReason.ProcessReplaced, "previous reason " + first.EndedReason);
            var current = ledger.Store.Sessions.Single(s => s.ClosedAt == null);
            Assert(current.LogSessionStart == At(10, 10), "newed session start " + current.LogSessionStart);
            Assert(current.Level == 86, "new session level " + current.Level);
        }
        finally { Cleanup(dir); }
    }

    static void FallbackClosesOnRealStart()
    {
        var dir = Scratch();
        try
        {
            var ledger = Ledger(dir);
            ledger.Configure(true);
            var fallback = new LedgerSession
            {
                Id = "fallback",
                Character = "Kaelen",
                League = "Standard",
                StartedAt = At(9, 0),
                LastSeenAt = At(9, 0)
            };
            ledger.Store.Sessions.Add(fallback);
            Assert(ledger.OpenSessionFor("Kaelen") == fallback, "the fallback session should be open");
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Gen(9, At(10, 1), "MapBluff"),
                Line(9, At(10, 1, 1), Enter("Bluff")));
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 2)), "the real start changed nothing");
            Assert(fallback.ClosedAt == At(10, 0), "fallback closed at " + fallback.ClosedAt);
            Assert(fallback.EndedReason == EndedReason.ProcessReplaced, "fallback reason " + fallback.EndedReason);
            var real = ledger.OpenSessionFor("Kaelen");
            Assert(real != null && real.LogSessionStart == At(10, 0) && real.ClosedAt == null,
                "the log-backed session should be the open one");

            var preferDir = Sub(dir, "prefer");
            var prefer = Ledger(preferDir);
            prefer.Configure(true);
            var manual = new LedgerSession { Id = "manual", Character = "Kaelen", StartedAt = At(9, 40), LastSeenAt = At(9, 40) };
            var logBacked = new LedgerSession { Id = "real", Character = "Kaelen", LogSessionStart = At(9, 0), StartedAt = At(9, 0), LastSeenAt = At(9, 30) };
            prefer.Store.Sessions.Add(manual);
            prefer.Store.Sessions.Add(logBacked);
            Assert(prefer.OpenSessionFor("Kaelen") == logBacked, "OpenSessionFor must prefer the log-backed session");
            Assert(prefer.OpenSessionFor("") == logBacked, "OpenSessionFor(\"\") should return the preferred open session");
            Assert(prefer.OpenSessionFor("Mira") == null, "OpenSessionFor returned another character's session");
        }
        finally { Cleanup(dir); }
    }

    static void InactivityIsInferred()
    {
        var dir = Scratch();
        try
        {
            var logPath = LogFile(dir,
                Line(9, At(8, 0), Ding("Kaelen", "Deadeye", 85)),
                Gen(9, At(8, 1), "MapBluff"),
                Line(9, At(8, 1, 1), Enter("Bluff")),
                Line(9, At(8, 10), Enter("Hideout")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(8, 11)), "idle seed failed");
            var session = ledger.Store.Sessions.Single();
            Assert(session.LastSeenAt == At(8, 10) && session.ClosedAt == null, "the seed session should still be open");
            Assert(SessionLedger.EndOf(session) == At(8, 10), "an idle open session should display as ended at LastSeenAt");
            Assert(SessionLedger.Stats(session, At(10, 20)).Duration == TimeSpan.FromMinutes(10),
                "idle stats duration " + SessionLedger.Stats(session, At(10, 20)).Duration);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 20)), "the inactivity update changed nothing");
            Assert(session.ClosedAt == At(8, 10) && session.EndedReason == EndedReason.Inactivity,
                $"inactivity close got {session.ClosedAt} / {session.EndedReason}");
            Assert(ledger.Store.Sessions.Count == 1, "an inactivity close created a new session");
        }
        finally { Cleanup(dir); }
    }

    static void InactivitySweepWithoutActivity()
    {
        var dir = Scratch();
        try
        {
            var logPath = LogFile(dir,
                Line(9, At(8, 0), Ding("Kaelen", "Deadeye", 85)),
                Line(9, At(8, 10), Enter("Hideout")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(8, 11)), "idle seed failed");
            var session = ledger.Store.Sessions.Single();
            Assert(ledger.Update(new GameLog(), "Kaelen", "Standard", At(10, 20)),
                "the inactivity sweep did not run without log activity");
            Assert(session.ClosedAt == At(8, 10) && session.EndedReason == EndedReason.Inactivity,
                $"empty-log inactivity got {session.ClosedAt} / {session.EndedReason}");
            Assert(ledger.Store.Sessions.Count == 1, "an empty log created a session");
        }
        finally { Cleanup(dir); }
    }

    static void UserEndClosesAtNow()
    {
        var dir = Scratch();
        try
        {
            var logPath = LogFile(dir,
                Line(9, At(9, 0), Ding("Kaelen", "Deadeye", 85)),
                Gen(9, At(9, 1), "MapBluff"),
                Line(9, At(9, 1, 1), Enter("Bluff")),
                Line(9, At(9, 6), Enter("Hideout")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(9, 10)), "user end seed failed");
            var session = ledger.Store.Sessions.Single();
            Assert(ledger.CloseCurrent("Kaelen", EndedReason.UserEnded, At(9, 30)), "CloseCurrent failed");
            Assert(session.ClosedAt == At(9, 30) && session.EndedReason == EndedReason.UserEnded,
                $"user end got {session.ClosedAt} / {session.EndedReason}");
            Assert(session.LastSeenAt == At(9, 6), "user end should not invent activity");
            Assert(SessionLedger.EndOf(session) == At(9, 30), "a user end within two hours should be the end");
            Assert(SessionLedger.Stats(session).Duration == TimeSpan.FromMinutes(30),
                "user end duration " + SessionLedger.Stats(session).Duration);
            Assert(!ledger.CloseCurrent("Other", EndedReason.UserEnded, At(9, 31)),
                "closing an unknown character should return false");
        }
        finally { Cleanup(dir); }
    }

    static void RestartSamePidResumes()
    {
        var dir = Scratch();
        try
        {
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Gen(9, At(10, 1), "MapBluff", 80, 42),
                Line(9, At(10, 1, 1), Enter("Bluff")),
                Line(9, At(10, 6), Enter("Hideout")),
                Line(9, At(10, 7), Whisper("Storm Band", 5, "Exalted Orbs")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 10)), "restart seed failed");
            var reloaded = Ledger(dir);
            reloaded.Configure(true);
            Assert(reloaded.Store.Sessions.Count == 1, "reload changed the session count");
            File.AppendAllText(logPath, "\n" + string.Join("\n",
                Gen(9, At(10, 20), "MapSteppe", 80, 43),
                Line(9, At(10, 20, 1), Enter("Steppe")),
                Line(9, At(10, 25), Enter("Hideout")),
                Line(9, At(10, 26), Whisper("Gold Ring", 3, "Divine Orbs"))));
            Assert(reloaded.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 30)), "the resumed update changed nothing");
            var session = reloaded.Store.Sessions.Single();
            Assert(session.ClosedAt == null && session.Maps.Count == 2 && session.Trades.Count == 2,
                $"resume counted {session.Maps.Count} maps and {session.Trades.Count} trades");
            Assert(session.Maps.Select(m => m.Key).Distinct().Count() == 2, "a map was duplicated on resume");
            Assert(session.Trades.Select(t => t.Id).Distinct().Count() == 2, "a trade was duplicated on resume");
        }
        finally { Cleanup(dir); }
    }

    static void ResetResumeThenClose()
    {
        var dir = Scratch();
        try
        {
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Gen(9, At(10, 1), "MapBluff", 80, 42),
                Line(9, At(10, 1, 1), Enter("Bluff")),
                Line(9, At(10, 5), Enter("Hideout")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 6)), "reset seed failed");
            var first = ledger.Store.Sessions.Single();
            Assert(ledger.CloseCurrent("Kaelen", EndedReason.UserEnded, At(10, 7)), "the reset failed");
            File.AppendAllText(logPath, "\n" + Line(9, At(10, 8), Whisper("Storm Band", 5, "Exalted Orbs")));
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 8, 2)), "the resume changed nothing");
            var replacement = ledger.Store.Sessions.Single(s => s.ClosedAt == null);
            Assert(replacement != first, "the resume reopened the ended session");
            Assert(ledger.Store.Sessions.Count == 2, "the resume created an unexpected session count");
            File.AppendAllText(logPath, "\n" + Line(9, At(10, 9), "Closing game gracefully"));
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 9, 2)),
                "the graceful close after a reset/resume was ignored");
            Assert(replacement.ClosedAt == At(10, 9) && replacement.EndedReason == EndedReason.GameClosed,
                $"replacement close got {replacement.ClosedAt}/{replacement.EndedReason}");
            Assert(replacement.LastSeenAt == At(10, 9), "the close did not advance LastSeenAt");
            Assert(ledger.Store.Sessions.Count == 2, "the close created an extra session");
            Assert(first.ClosedAt == At(10, 7) && first.EndedReason == EndedReason.UserEnded,
                "the original reset session was overwritten");
        }
        finally { Cleanup(dir); }
    }

    static void CharacterChangeSplitsSession()
    {
        var dir = Scratch();
        try
        {
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Gen(9, At(10, 1), "MapBluff", 80, 42),
                Line(9, At(10, 1, 1), Enter("Bluff")),
                Line(9, At(10, 5), Enter("Hideout")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 6)), "Kaelen seed failed");
            var firstKaelen = ledger.Store.Sessions.Single(s => s.Character == "Kaelen");

            File.AppendAllText(logPath, "\n" + string.Join("\n",
                Line(9, At(10, 10), Ding("Mira", "Monk", 12)),
                Gen(9, At(10, 11), "MapSteppe", 80, 43),
                Line(9, At(10, 11, 1), Enter("Steppe")),
                Line(9, At(10, 15), Enter("Hideout"))));
            var toMira = GameLog.Read(logPath);
            Assert(toMira.Latest == "Mira", "latest character should be Mira, was " + toMira.Latest);
            Assert(ledger.Update(toMira, "Mira", "Standard", At(10, 16)), "the character change changed nothing");
            Assert(ledger.Store.Sessions.Count == 2, "a character change should leave two sessions");
            var mira = ledger.Store.Sessions.Single(s => s.Character == "Mira");
            var miraLastSeen = mira.LastSeenAt;
            Assert(firstKaelen.ClosedAt == At(10, 5) && firstKaelen.EndedReason == EndedReason.CharacterSwitch,
                $"Kaelen should end on the switch: {firstKaelen.ClosedAt}/{firstKaelen.EndedReason}");
            Assert(firstKaelen.Maps.Count == 1, "the old character's map was lost");
            Assert(mira.Maps.Count(m => m.Zone == "Bluff") == 0, "the old character's map leaked into the new character");
            Assert(mira.Class == "Monk" && mira.Level == 12, $"new character snapshot {mira.Class}/{mira.Level}");

            File.AppendAllText(logPath, "\n" + string.Join("\n",
                Line(9, At(10, 20), Ding("Kaelen", "Deadeye", 86)),
                Line(9, At(10, 20, 1), Whisper("Storm Band", 5, "Exalted Orbs"))));
            var back = GameLog.Read(logPath);
            Assert(back.Latest == "Kaelen", "latest should be Kaelen again, was " + back.Latest);
            Assert(ledger.Update(back, "Kaelen", "Standard", At(10, 20, 2)), "the switch back changed nothing");
            Assert(mira.ClosedAt == miraLastSeen && mira.EndedReason == EndedReason.CharacterSwitch,
                $"Mira should end on the switch back: {mira.ClosedAt}/{mira.EndedReason}");
            var kaelenSessions = ledger.Store.Sessions.Where(s => s.Character == "Kaelen").ToList();
            Assert(kaelenSessions.Count == 2, "the switch back should start a fresh Kaelen session");
            var fresh = kaelenSessions.Single(s => s.ClosedAt == null);
            Assert(fresh != firstKaelen, "the old Kaelen session was reopened");
            Assert(fresh.Maps.Count == 0, "an old map was re-attributed to the fresh Kaelen session");
            Assert(fresh.Trades.Count == 1, "the new Kaelen whisper was not recorded");
            Assert(firstKaelen.Maps.Count == 1 && mira.Maps.Count(m => m.Zone == "Bluff") == 0,
                "switching back re-attributed maps");
        }
        finally { Cleanup(dir); }
    }

    static void TailSlideKeepsSession()
    {
        var dir = Scratch();
        try
        {
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Gen(9, At(10, 1), "MapBluff", 80, 42),
                Line(9, At(10, 1, 1), Enter("Bluff")),
                Line(9, At(10, 5), Enter("Hideout")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 6)), "tail seed failed");
            var session = ledger.Store.Sessions.Single();
            Assert(session.ClientId == "9", "the client id was not stored: " + session.ClientId);
            // The 4 MiB tail window moves past the original start; the same client id must still
            // match the open session instead of starting a new process.
            LogFile(dir,
                Line(9, At(10, 7), Ding("Kaelen", "Deadeye", 85)),
                Gen(9, At(10, 12), "MapSteppe", 80, 43),
                Line(9, At(10, 12, 1), Enter("Steppe")),
                Line(9, At(10, 18), Enter("Hideout")));
            var slid = GameLog.Read(logPath);
            Assert(slid.Client == "9", "the client id was not parsed: " + slid.Client);
            Assert(slid.SessionStart == At(10, 7), "the simulated tail start is " + slid.SessionStart);
            Assert(ledger.Update(slid, "Kaelen", "Standard", At(10, 20)), "the tail slide changed nothing");
            Assert(ledger.Store.Sessions.Count == 1, "a slid tail created a new session");
            Assert(session.ClosedAt == null && session.EndedReason == EndedReason.Unknown,
                "the slid tail was treated as a process replacement");
            Assert(session.LogSessionStart == At(10, 0), "the earliest known start was lost");
            Assert(session.Maps.Count == 2, "the new map was not added: " + session.Maps.Count);
            Assert(session.Maps.Select(m => m.Key).Distinct().Count() == 2, "a map was duplicated after the tail slide");
        }
        finally { Cleanup(dir); }
    }

    static void LeagueChangeUpdatesSession()
    {
        var dir = Scratch();
        try
        {
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Gen(9, At(10, 1), "MapBluff"),
                Line(9, At(10, 1, 1), Enter("Bluff")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 2)), "league seed failed");
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Hardcore", At(10, 3)), "the league change changed nothing");
            Assert(ledger.Store.Sessions.Count == 1, "a league change created a second session");
            Assert(ledger.Store.Sessions[0].League == "Hardcore", "league was " + ledger.Store.Sessions[0].League);
        }
        finally { Cleanup(dir); }
    }

    static void ClockSkewAndOutOfOrder()
    {
        var dir = Scratch();
        try
        {
            var skewed = new LedgerSession { StartedAt = At(12, 0), LastSeenAt = At(11, 0) };
            Assert(SessionLedger.EndOf(skewed) == At(11, 0), "a start after last-seen should end at last-seen");
            Assert(SessionLedger.Stats(skewed).Duration == TimeSpan.Zero, "a negative duration should clamp to zero");
            var backClose = new LedgerSession { StartedAt = At(10, 0), LastSeenAt = At(10, 30), ClosedAt = At(10, 10) };
            Assert(SessionLedger.EndOf(backClose) == At(10, 10), "an explicit close should win within two hours");
            Assert(SessionLedger.Stats(backClose).Duration == TimeSpan.FromMinutes(10),
                "backwards close duration " + SessionLedger.Stats(backClose).Duration);

            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Gen(9, At(10, 1), "MapBluff", 80, 42),
                Line(9, At(10, 1, 1), Enter("Bluff")),
                Line(9, At(10, 10), Enter("Hideout")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 11)), "forward seed failed");
            var session = ledger.Store.Sessions.Single();
            Assert(session.LastSeenAt == At(10, 10), "forward LastSeenAt " + session.LastSeenAt);
            LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Gen(9, At(10, 1), "MapBluff", 80, 42),
                Line(9, At(10, 1, 1), Enter("Bluff")),
                Line(9, At(10, 5), Enter("Hideout")));
            ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 6));
            Assert(session.LastSeenAt == At(10, 10), "LastSeenAt moved backwards to " + session.LastSeenAt);
            Assert(SessionLedger.Stats(session, At(10, 6)).Duration >= TimeSpan.Zero, "negative session duration");
        }
        finally { Cleanup(dir); }
    }

    static void PruneKeepsOpenSession()
    {
        var dir = Scratch();
        try
        {
            var ledger = Ledger(dir);
            ledger.Configure(true);
            var open = new LedgerSession
            {
                Id = "open",
                Character = "Kaelen",
                LogSessionStart = At(0, 0),
                StartedAt = At(0, 0),
                LastSeenAt = At(0, 0)
            };
            ledger.Store.Sessions.Add(open);
            for (int i = 0; i < 150; i++)
            {
                var started = At(1, 0).AddMinutes(i);
                ledger.Store.Sessions.Add(new LedgerSession
                {
                    Id = "closed-" + i,
                    Character = "Kaelen",
                    LogSessionStart = started,
                    StartedAt = started,
                    LastSeenAt = started.AddMinutes(1),
                    ClosedAt = started.AddMinutes(2)
                });
            }
            Assert(ledger.Save(), "the prune save failed");
            Assert(ledger.Store.Sessions.Count == 101, "prune kept " + ledger.Store.Sessions.Count + " sessions");
            Assert(ledger.Store.Sessions.Any(s => ReferenceEquals(s, open)), "prune dropped the open session");
            Assert(ledger.Store.Sessions.Count(s => s.ClosedAt != null) == 100, "prune kept the wrong closed count");
        }
        finally { Cleanup(dir); }
    }

    static void MissingLogStartsEmptyNoThrow()
    {
        var dir = Scratch();
        try
        {
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(!ledger.Update(new GameLog(), "", "", At(10, 0)), "an empty GameLog reported a change");
            Assert(ledger.Store.Sessions.Count == 0, "an empty GameLog created a session");
            var emptyPath = Path.Combine(dir, "empty.txt");
            File.WriteAllText(emptyPath, "");
            var emptyLog = GameLog.Read(emptyPath);
            Assert(!emptyLog.SessionClosed && emptyLog.SessionClosedAt == default, "an empty log should have no close");
            Assert(!ledger.Update(emptyLog, "Kaelen", "Standard", At(10, 0)), "an empty log reported a change");
            Assert(ledger.Store.Sessions.Count == 0, "an empty log created a session");
        }
        finally { Cleanup(dir); }
    }

    static void TradeEditPreservesListed()
    {
        var dir = Scratch();
        try
        {
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Line(9, At(10, 7), Whisper("Storm Band", 5, "Exalted Orbs")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 10)), "trade seed failed");
            var session = ledger.Store.Sessions.Single();
            var trade = session.Trades.Single();
            Assert(ledger.SetTradeState(trade.Id, TradeState.Completed, At(10, 12)), "mark sold failed");
            Assert(ledger.SetTradeActual(trade.Id, 4m, "divine", "Storm Band (edited)", "haggled", At(10, 13)),
                "SetTradeActual failed");
            Assert(trade.Amount == 5m && trade.Currency == "exalted", "the listed whisper price changed");
            Assert(trade.ActualAmount == 4m && trade.ActualCurrency == "divine", "the actual price was not recorded");
            Assert(trade.Item == "Storm Band (edited)" && trade.Note == "haggled", "edited item/note lost");
            Assert(trade.PriceSource == LedgerPriceSource.UserEdited && trade.UserEdited, "edit provenance missing");
            Assert(trade.State == TradeState.Completed, "editing changed the trade state");
            Assert(trade.UpdatedAt == At(10, 13), "UpdatedAt was not set");
            Assert(ledger.SetTradeActual(trade.Id, 4m, "divine", null, null, At(10, 14)), "null item/note edit failed");
            Assert(trade.Note == "haggled", "a null note cleared the existing note");
            Assert(trade.Item == "Storm Band (edited)", "a null item changed the existing item");
        }
        finally { Cleanup(dir); }
    }

    static void ReingestKeepsUserEdit()
    {
        var dir = Scratch();
        try
        {
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Line(9, At(10, 7), Whisper("Storm Band", 5, "Exalted Orbs")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 10)), "seed failed");
            var session = ledger.Store.Sessions.Single();
            var trade = session.Trades.Single();
            Assert(ledger.SetTradeState(trade.Id, TradeState.Completed, At(10, 11)), "mark sold failed");
            Assert(ledger.SetTradeActual(trade.Id, 4m, "divine", "Storm Band (edited)", "haggled", At(10, 12)),
                "edit failed");
            File.AppendAllText(logPath, "\n" + Line(9, At(10, 14), Whisper("Gold Ring", 3, "Divine Orbs")));
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 15)), "re-ingest failed");
            Assert(trade.Item == "Storm Band (edited)" && trade.ActualAmount == 4m
                && trade.ActualCurrency == "divine" && trade.Note == "haggled", "re-ingest overwrote the user edit");
            Assert(trade.Amount == 5m && trade.Currency == "exalted", "re-ingest changed the listed price");
            Assert(trade.State == TradeState.Completed, "re-ingest changed the trade state");
            Assert(session.Trades.Count == 2, "the new whisper was not ingested");
        }
        finally { Cleanup(dir); }
    }

    static void DeletedTradeStaysDeleted()
    {
        var dir = Scratch();
        try
        {
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Line(9, At(10, 7), Whisper("Storm Band", 5, "Exalted Orbs")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 10)), "seed failed");
            var session = ledger.Store.Sessions.Single();
            var id = session.Trades.Single().Id;
            Assert(ledger.DeleteTrade(id, At(10, 11)), "DeleteTrade failed");
            Assert(session.Trades.Count == 0 && session.DismissedTradeIds.Contains(id), "delete bookkeeping failed");
            File.AppendAllText(logPath, "\n" + Line(9, At(10, 14), Whisper("Gold Ring", 3, "Divine Orbs")));
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 15)), "re-ingest failed");
            Assert(session.Trades.All(t => t.Id != id), "a deleted trade was resurrected");
            Assert(session.DismissedTradeIds.Contains(id), "the dismissed id was lost");
            Assert(session.Trades.Count == 1, "the new whisper was not ingested");
            var reloaded = Ledger(dir);
            reloaded.Configure(true);
            var reloadedSession = reloaded.Store.Sessions.Single();
            Assert(reloadedSession.DismissedTradeIds.Contains(id), "the dismissed id did not persist");
        }
        finally { Cleanup(dir); }
    }

    static void ManualTradeCountsSeparately()
    {
        var dir = Scratch();
        try
        {
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Line(9, At(10, 5), Whisper("Storm Band", 5, "Exalted Orbs")),
                Line(9, At(10, 6), Whisper("Gold Ring", 3, "Divine Orbs")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 10)), "seed failed");
            var session = ledger.Store.Sessions.Single();
            var first = session.Trades.First();
            Assert(ledger.SetTradeState(first.Id, TradeState.Completed, At(10, 11)), "mark sold failed");
            Assert(ledger.AddManualTrade(new LedgerTrade
            {
                At = At(10, 12),
                Incoming = true,
                Item = "Manual Sale",
                Amount = 10m,
                Currency = "exalted"
            }, At(10, 12)), "AddManualTrade failed");
            var stats = SessionLedger.Stats(session, At(10, 13));
            Assert(stats.Whispers == 2, "Whispers was " + stats.Whispers);
            Assert(stats.CompletedWhisper == 1, "CompletedWhisper was " + stats.CompletedWhisper);
            Assert(stats.CompletedManual == 1, "CompletedManual was " + stats.CompletedManual);
            Assert(stats.Completed == 2, "Completed was " + stats.Completed);
            Assert(stats.Pending == 1 && stats.Purchases == 0, $"pending/purchases {stats.Pending}/{stats.Purchases}");
            var rate = stats.Whispers == 0 ? 0 : 100.0 * stats.CompletedWhisper / stats.Whispers;
            Assert(rate == 50, "completion rate was " + rate);
        }
        finally { Cleanup(dir); }
    }

    static void ManualPurchaseSeparate()
    {
        var dir = Scratch();
        try
        {
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.AddManualTrade(new LedgerTrade
            {
                At = At(10, 0),
                Incoming = false,
                Item = "Bought Upgrade",
                Amount = 3m,
                Currency = "divine"
            }, At(10, 0)), "manual purchase failed");
            var session = ledger.Store.Sessions.Single();
            var stats = SessionLedger.Stats(session, At(10, 1));
            Assert(stats.Purchases == 1, "Purchases was " + stats.Purchases);
            Assert(stats.Completed == 0 && stats.Whispers == 0 && stats.CompletedManual == 0,
                "a purchase was counted as a sale");
            Assert(session.Trades.Single().Incoming == false, "the purchase direction was lost");
        }
        finally { Cleanup(dir); }
    }

    static void CompletionRateNeverOver100()
    {
        var dir = Scratch();
        try
        {
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Line(9, At(10, 7), Whisper("Storm Band", 5, "Exalted Orbs")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 10)), "seed failed");
            var session = ledger.Store.Sessions.Single();
            Assert(ledger.SetTradeState(session.Trades.Single().Id, TradeState.Completed, At(10, 11)), "mark sold failed");
            Assert(ledger.AddManualTrade(new LedgerTrade
            {
                At = At(10, 12),
                Incoming = true,
                Item = "Manual Sale",
                Amount = 2m,
                Currency = "divine"
            }, At(10, 12)), "manual sale failed");
            var stats = SessionLedger.Stats(session, At(10, 13));
            var rate = stats.Whispers == 0 ? 0 : 100.0 * stats.CompletedWhisper / stats.Whispers;
            Assert(stats.Whispers == 1 && stats.CompletedWhisper == 1 && stats.CompletedManual == 1,
                $"split {stats.Whispers}/{stats.CompletedWhisper}/{stats.CompletedManual}");
            Assert(rate == 100, "completion rate was " + rate);
        }
        finally { Cleanup(dir); }
    }

    static void ManualTradeFallback()
    {
        var dir = Scratch();
        try
        {
            var ledger = Ledger(dir);
            ledger.Configure(true);
            var now = At(10, 0);
            Assert(ledger.AddManualTrade(new LedgerTrade
            {
                At = now,
                Incoming = true,
                Item = "Manual Sale",
                Amount = 2m,
                Currency = "divine"
            }, now), "AddManualTrade failed");
            var session = ledger.Store.Sessions.Single();
            Assert(session.LogSessionStart == default && session.ClientId == "", "the fallback looks log-backed");
            Assert(session.StartedAt == now && session.LastSeenAt == now, "fallback times");
            Assert(session.EndedReason == EndedReason.Unknown, "fallback reason " + session.EndedReason);
            var trade = session.Trades.Single();
            Assert(trade.Manual && trade.PriceSource == LedgerPriceSource.UserEntered, "manual provenance");
            Assert(trade.State == TradeState.Completed, "manual trade should default to completed");
            Assert(trade.Id.StartsWith("manual-", StringComparison.Ordinal), "manual id " + trade.Id);
        }
        finally { Cleanup(dir); }
    }

    static void NoSellerNameInLedger()
    {
        var dir = Scratch();
        try
        {
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Line(9, At(10, 7), Whisper("Storm Band", 5, "Exalted Orbs")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 10)), "seed failed");
            var text = File.ReadAllText(Path.Combine(dir, "ledger.json"));
            Assert(!text.Contains("Buyer", StringComparison.Ordinal), "the ledger stored the seller name");
            var export = ledger.Export(At(10, 20));
            Assert(!export.Contains("Buyer", StringComparison.Ordinal), "the export stored the seller name");
        }
        finally { Cleanup(dir); }
    }

    static void EvaluationDedupe()
    {
        var dir = Scratch();
        try
        {
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Line(9, At(10, 7), Whisper("Storm Band", 5, "Exalted Orbs")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 10)), "seed failed");
            Assert(ledger.RecordEvaluation("Kaelen", new LedgerEvaluation
            {
                At = At(10, 10),
                Kind = EvaluationKind.PriceCheck,
                Item = "Storm Band",
                Result = "2 divine"
            }, At(10, 10)), "first evaluation failed");
            Assert(ledger.RecordEvaluation("Kaelen", new LedgerEvaluation
            {
                At = At(10, 12),
                Kind = EvaluationKind.PriceCheck,
                Item = "  storm   band ",
                Result = "3 divine",
                Note = "checked"
            }, At(10, 12)), "second evaluation failed");
            var session = ledger.Store.Sessions.Single();
            Assert(session.Evaluations.Count == 1, "duplicate evaluation rows: " + session.Evaluations.Count);
            var evaluation = session.Evaluations.Single();
            Assert(evaluation.At == At(10, 12) && evaluation.Result == "3 divine" && evaluation.Note == "checked",
                "the repeat did not update the row");
            Assert(evaluation.Id.Length == 20, "evaluation id " + evaluation.Id);
            Assert(ledger.RecordEvaluation("Kaelen", new LedgerEvaluation
            {
                At = At(10, 13),
                Kind = EvaluationKind.Compare,
                Item = "Storm Band",
                Result = "upgrade"
            }, At(10, 13)), "compare evaluation failed");
            Assert(session.Evaluations.Count == 2, "kind was not part of the dedupe key");
            var stats = SessionLedger.Stats(session, At(10, 14));
            Assert(stats.Evaluations == 2 && stats.DistinctItems == 1,
                $"evaluation stats {stats.Evaluations}/{stats.DistinctItems}");
        }
        finally { Cleanup(dir); }
    }

    static void EvaluationDisabledWritesNothing()
    {
        var dir = Scratch();
        try
        {
            var ledger = Ledger(dir);
            ledger.Configure(true, new LedgerPolicy(SaveEvaluations: false), At(10, 0));
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Line(9, At(10, 7), Whisper("Storm Band", 5, "Exalted Orbs")));
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 10)), "seed failed");
            var session = ledger.Store.Sessions.Single();
            Assert(!ledger.RecordEvaluation("Kaelen", new LedgerEvaluation
            {
                At = At(10, 10),
                Kind = EvaluationKind.PriceCheck,
                Item = "Storm Band"
            }, At(10, 10)), "an evaluation was written while disabled");
            Assert(session.Evaluations.Count == 0, "an evaluation row appeared");
            ledger.Configure(true, new LedgerPolicy(SaveEvaluations: true), At(10, 20));
            Assert(!ledger.RecordEvaluation("Kaelen", new LedgerEvaluation
            {
                At = At(10, 10),
                Kind = EvaluationKind.PriceCheck,
                Item = "Old Item"
            }, At(10, 10)), "an old evaluation was backfilled after re-enabling");
            Assert(ledger.RecordEvaluation("Kaelen", new LedgerEvaluation
            {
                At = At(10, 25),
                Kind = EvaluationKind.PriceCheck,
                Item = "New Item"
            }, At(10, 25)), "a new evaluation after the watermark was not stored");
            Assert(session.Evaluations.Count == 1 && session.Evaluations[0].Item == "New Item",
                "the evaluation watermark was not applied");
        }
        finally { Cleanup(dir); }
    }

    static void EvaluationAttachesToFallback()
    {
        var dir = Scratch();
        try
        {
            var ledger = Ledger(dir);
            ledger.Configure(true);
            var now = At(10, 0);
            Assert(ledger.RecordEvaluation("Kaelen", new LedgerEvaluation
            {
                At = now,
                Kind = EvaluationKind.Compare,
                Item = "Gold Ring"
            }, now), "fallback evaluation failed");
            var session = ledger.Store.Sessions.Single();
            Assert(session.Character == "Kaelen" && session.LogSessionStart == default && session.ClientId == "",
                "the evaluation did not create a fallback");
            Assert(session.StartedAt == now && session.LastSeenAt == now && session.EndedReason == EndedReason.Unknown,
                "fallback fields are wrong");
            Assert(session.Evaluations.Single().Item == "Gold Ring", "evaluation row missing");
        }
        finally { Cleanup(dir); }
    }

    static void TradeToggleNoBackfill()
    {
        var dir = Scratch();
        try
        {
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Line(9, At(10, 7), Whisper("Storm Band", 5, "Exalted Orbs")));
            var ledger = Ledger(dir);
            ledger.Configure(true, new LedgerPolicy(SaveTrades: false), At(10, 0));
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 10)), "seed failed");
            var session = ledger.Store.Sessions.Single();
            Assert(session.Trades.Count == 0, "a trade was stored while the toggle was off");
            ledger.Configure(true, new LedgerPolicy(SaveTrades: true), At(10, 20));
            ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 21));
            Assert(session.Trades.Count == 0, "re-enabling backfilled the old whisper");
            File.AppendAllText(logPath, "\n" + Line(9, At(10, 30), Whisper("Gold Ring", 3, "Divine Orbs")));
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 31)), "the new whisper was not stored");
            Assert(session.Trades.Count == 1 && session.Trades[0].Item == "Gold Ring",
                "the new whisper after the watermark was not stored");
        }
        finally { Cleanup(dir); }
    }

    static void RetentionClampsAndPrunes()
    {
        var dir = Scratch();
        try
        {
            var ledger = Ledger(dir);
            ledger.Configure(true, new LedgerPolicy(RetentionSessions: 50), At(10, 0));
            var open = new LedgerSession
            {
                Id = "open",
                Character = "Kaelen",
                StartedAt = At(0, 0),
                LastSeenAt = At(0, 0),
                LogSessionStart = At(0, 0)
            };
            ledger.Store.Sessions.Add(open);
            for (int i = 0; i < 51; i++)
            {
                var at = At(1, 0).AddMinutes(i);
                ledger.Store.Sessions.Add(new LedgerSession
                {
                    Id = "closed-" + i,
                    Character = "Kaelen",
                    StartedAt = at,
                    LastSeenAt = at.AddMinutes(1),
                    ClosedAt = at.AddMinutes(2),
                    LogSessionStart = at
                });
            }
            Assert(ledger.Save(), "the retention save failed");
            Assert(ledger.Store.Sessions.Count == 51, "retention kept " + ledger.Store.Sessions.Count + " sessions");
            Assert(ledger.Store.Sessions.Any(s => ReferenceEquals(s, open)), "retention dropped the open session");
            Assert(ledger.Store.Sessions.Count(s => s.ClosedAt != null) == 50, "retention kept the wrong closed count");

            for (int i = 0; i < 10; i++)
            {
                var at = At(2, 0).AddMinutes(i);
                ledger.Store.Sessions.Add(new LedgerSession
                {
                    Id = "extra-" + i,
                    Character = "Kaelen",
                    StartedAt = at,
                    LastSeenAt = at.AddMinutes(1),
                    ClosedAt = at.AddMinutes(2),
                    LogSessionStart = at
                });
            }
            ledger.Configure(true, new LedgerPolicy(RetentionSessions: 60), At(10, 1));
            Assert(ledger.Save(), "the clamped save failed");
            Assert(ledger.Store.Sessions.Count(s => s.ClosedAt != null) == 50,
                "60 was not clamped to 50: " + ledger.Store.Sessions.Count(s => s.ClosedAt != null));

            for (int i = 0; i < 501; i++)
                open.Maps.Add(new LedgerMapRun { Key = "m" + i, DurationSeconds = 1, FinishedAt = At(10, 0) });
            for (int i = 0; i < 201; i++)
                open.Trades.Add(new LedgerTrade { Id = "t" + i, At = At(10, 0) });
            for (int i = 0; i < 201; i++)
                open.Evaluations.Add(new LedgerEvaluation { Id = "e" + i, At = At(10, 0), Item = "item" + i });
            Assert(ledger.Save(), "the caps save failed");
            Assert(open.Maps.Count == 500 && open.Trades.Count == 200 && open.Evaluations.Count == 200,
                $"caps {open.Maps.Count}/{open.Trades.Count}/{open.Evaluations.Count}");
        }
        finally { Cleanup(dir); }
    }

    static void NotesToggle()
    {
        var dir = Scratch();
        try
        {
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Line(9, At(10, 7), Whisper("Storm Band", 5, "Exalted Orbs")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 10)), "seed failed");
            var session = ledger.Store.Sessions.Single();
            ledger.Configure(true, new LedgerPolicy(SaveNotes: false), At(10, 11));
            Assert(!ledger.SetNote(session.Id, "first note", At(10, 12)), "a note was written while disabled");
            Assert(session.Notes == "", "the disabled note was stored");
            ledger.Configure(true, new LedgerPolicy(SaveNotes: true), At(10, 13));
            Assert(ledger.SetNote(session.Id, "first note", At(10, 14)), "the note was not stored");
            Assert(session.Notes == "first note", "the note text was not stored");
            Assert(!ledger.SetNote(session.Id, "first note", At(10, 15)), "an unchanged note returned true");
            var reloaded = Ledger(dir);
            reloaded.Configure(true);
            Assert(reloaded.Store.Sessions.Single().Notes == "first note", "the note was not persisted");
        }
        finally { Cleanup(dir); }
    }

    static void BuildGoalsSnapshot()
    {
        var dir = Scratch();
        try
        {
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Line(9, At(10, 7), Whisper("Storm Band", 5, "Exalted Orbs")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 10)), "seed failed");
            var session = ledger.Store.Sessions.Single();
            Assert(ledger.SetBuildGoals("Kaelen", 7, 10, At(10, 11)), "SetBuildGoals failed");
            Assert(session.BuildGoalsDone == 7 && session.BuildGoalsTotal == 10, "goals snapshot");
            Assert(!ledger.SetBuildGoals("Kaelen", 7, 10, At(10, 12)), "an unchanged snapshot returned true");
            Assert(ledger.SetBuildGoals("Kaelen", -3, 10, At(10, 13)) && session.BuildGoalsDone == 0,
                "negative done was not clamped");
            Assert(ledger.SetBuildGoals("Kaelen", 20, 10, At(10, 14)) && session.BuildGoalsDone == 10,
                "done above total was not clamped");
            var stats = SessionLedger.Stats(session, At(10, 15));
            Assert(stats.BuildGoalsDone == 10 && stats.BuildGoalsTotal == 10, "Stats did not expose the build goals");
            Assert(!ledger.SetBuildGoals("Other", 1, 2, At(10, 15)), "goals were stored without an open session");
        }
        finally { Cleanup(dir); }
    }

    static void PolicyWatermarks()
    {
        var dir = Scratch();
        try
        {
            var fresh = Ledger(Sub(dir, "fresh"));
            fresh.Configure(true, new LedgerPolicy(), At(10, 0));
            Assert(fresh.Store.TradeIngestAfter == At(10, 0) && fresh.Store.EvaluationIngestAfter == At(10, 0),
                "a fresh enable did not set both watermarks");

            var restartDir = Sub(dir, "restart");
            var seeded = Ledger(restartDir);
            seeded.Configure(true);
            var seedLog = LogFile(restartDir,
                Line(9, At(9, 0), Ding("Kaelen", "Deadeye", 85)),
                Line(9, At(9, 5), Whisper("Storm Band", 5, "Exalted Orbs")));
            Assert(seeded.Update(GameLog.Read(seedLog), "Kaelen", "Standard", At(9, 10)), "restart seed failed");
            var restart = Ledger(restartDir);
            restart.Configure(true, new LedgerPolicy(), At(10, 0));
            Assert(restart.Store.TradeIngestAfter == null && restart.Store.EvaluationIngestAfter == null,
                "restart continuity must not set watermarks");
            restart.Update(GameLog.Read(seedLog), "Kaelen", "Standard", At(10, 1));
            Assert(restart.Store.Sessions.Count == 1 && restart.Store.Sessions[0].Trades.Count == 1,
                "restart continuity duplicated the session or its trade");

            var master = Ledger(Sub(dir, "master"));
            master.Configure(false, new LedgerPolicy(), At(10, 0));
            master.Configure(true, new LedgerPolicy(), At(10, 10));
            Assert(master.Store.TradeIngestAfter == At(10, 10) && master.Store.EvaluationIngestAfter == At(10, 10),
                "a master false->true did not reset both watermarks");

            var toggle = Ledger(Sub(dir, "toggle"));
            toggle.Configure(true, new LedgerPolicy(SaveTrades: false, SaveEvaluations: false), At(10, 0));
            Assert(toggle.Store.TradeIngestAfter == At(10, 0) && toggle.Store.EvaluationIngestAfter == At(10, 0),
                "the first enable did not set both watermarks");
            toggle.Configure(true, new LedgerPolicy(SaveTrades: true, SaveEvaluations: false), At(10, 10));
            Assert(toggle.Store.TradeIngestAfter == At(10, 10), "the trades false->true watermark was not set");
            Assert(toggle.Store.EvaluationIngestAfter == At(10, 0), "the evaluations watermark changed unexpectedly");
            toggle.Configure(true, new LedgerPolicy(SaveTrades: true, SaveEvaluations: true), At(10, 20));
            Assert(toggle.Store.TradeIngestAfter == At(10, 10), "the trades watermark changed on a no-op transition");
            Assert(toggle.Store.EvaluationIngestAfter == At(10, 20), "the evaluations false->true watermark was not set");
            toggle.Configure(true, new LedgerPolicy(SaveTrades: false, SaveEvaluations: true), At(10, 30));
            Assert(toggle.Store.TradeIngestAfter == At(10, 10), "a true->false transition changed the watermark");
        }
        finally { Cleanup(dir); }
    }

    static void SummaryAggregates()
    {
        var s1 = new LedgerSession
        {
            Id = "s1",
            Character = "Kaelen",
            StartedAt = At(10, 0),
            LastSeenAt = At(11, 0),
            ClosedAt = At(11, 0),
            BuildGoalsDone = 3,
            BuildGoalsTotal = 10
        };
        s1.CampaignDone = new HashSet<string> { "a", "b" };
        s1.AtlasDone = new HashSet<string> { "x" };
        s1.Maps.Add(new LedgerMapRun { DurationSeconds = 600, FinishedAt = At(10, 10) });
        s1.Maps.Add(new LedgerMapRun { DurationSeconds = 300, FinishedAt = At(10, 20) });
        s1.Trades.Add(new LedgerTrade { Incoming = true, State = TradeState.Completed, ActualAmount = 4m, Item = "Storm Band", At = At(10, 5) });
        s1.Trades.Add(new LedgerTrade { Incoming = true, State = TradeState.Completed, Manual = true, Item = "Manual Sale", At = At(10, 6) });
        s1.Trades.Add(new LedgerTrade { Incoming = true, State = TradeState.Completed, Item = "Whisper Priced", At = At(10, 7) });
        s1.Trades.Add(new LedgerTrade { Incoming = true, State = TradeState.Pending, Item = "Pending", At = At(10, 8) });
        s1.Trades.Add(new LedgerTrade { Incoming = true, State = TradeState.Cancelled, Item = "Cancelled", At = At(10, 9) });
        s1.Trades.Add(new LedgerTrade { Incoming = false, State = TradeState.Completed, Item = "Purchase", At = At(10, 10) });
        s1.Evaluations.Add(new LedgerEvaluation { Item = "Storm Band", Kind = EvaluationKind.PriceCheck, At = At(10, 1) });
        s1.Evaluations.Add(new LedgerEvaluation { Item = " storm band ", Kind = EvaluationKind.Compare, At = At(10, 2) });
        s1.Evaluations.Add(new LedgerEvaluation { Item = "Gold Ring", Kind = EvaluationKind.Compare, At = At(10, 3) });

        var s2 = new LedgerSession
        {
            Id = "s2",
            Character = "Mira",
            StartedAt = At(12, 0),
            LastSeenAt = At(12, 30),
            ClosedAt = At(12, 30),
            BuildGoalsDone = 5,
            BuildGoalsTotal = 8
        };
        s2.CampaignDone = new HashSet<string> { "c" };
        s2.AtlasDone = new HashSet<string> { "x", "y", "z" };
        s2.Maps.Add(new LedgerMapRun { DurationSeconds = 120, FinishedAt = At(12, 2) });
        s2.Trades.Add(new LedgerTrade { Incoming = true, State = TradeState.Completed, Item = "Whisper", At = At(12, 5) });
        s2.Trades.Add(new LedgerTrade { Incoming = false, State = TradeState.Completed, Manual = true, Item = "Manual Purchase", At = At(12, 6) });
        s2.Evaluations.Add(new LedgerEvaluation { Item = "Storm Band", Kind = EvaluationKind.PriceCheck, At = At(12, 1) });

        var summary = SessionLedger.Summarize([s1, s2], At(13, 0));
        Assert(summary.Sessions == 2, "sessions " + summary.Sessions);
        Assert(summary.Duration == TimeSpan.FromMinutes(90), "duration " + summary.Duration);
        Assert(summary.Maps == 3, "maps " + summary.Maps);
        Assert(summary.AverageMap == TimeSpan.FromSeconds(340), "average map " + summary.AverageMap);
        Assert(summary.MapsPerHour == 2.0, "maps/hr " + summary.MapsPerHour);
        Assert(summary.Whispers == 5, "whispers " + summary.Whispers);
        Assert(summary.CompletedWhisper == 3, "completed whisper " + summary.CompletedWhisper);
        Assert(summary.CompletedManual == 1, "completed manual " + summary.CompletedManual);
        Assert(summary.Purchases == 2, "purchases " + summary.Purchases);
        Assert(summary.Pending == 1 && summary.Cancelled == 1, $"pending/cancelled {summary.Pending}/{summary.Cancelled}");
        Assert(summary.Evaluations == 4, "evaluations " + summary.Evaluations);
        Assert(summary.DistinctItems == 2, "distinct items " + summary.DistinctItems);
        Assert(summary.CampaignDone == 2 && summary.AtlasDone == 3, $"campaign/atlas {summary.CampaignDone}/{summary.AtlasDone}");
        Assert(summary.BuildGoalsDone == 5 && summary.BuildGoalsTotal == 8,
            $"build goals {summary.BuildGoalsDone}/{summary.BuildGoalsTotal}");
        Assert(summary.From == At(10, 0) && summary.To == At(12, 30), $"range {summary.From}..{summary.To}");
        Assert(summary.PricedCompleted == 2, "priced completed " + summary.PricedCompleted);

        var empty = SessionLedger.Summarize([], At(13, 0));
        Assert(empty.Sessions == 0 && empty.Duration == TimeSpan.Zero && empty.Maps == 0
            && empty.From == default && empty.To == default, "empty summary");
    }

    static void ClearDeletesAndMarks()
    {
        var dir = Scratch();
        try
        {
            var now = DateTime.Now;
            var old = now.AddHours(-3);
            var path = Path.Combine(dir, "ledger.json");
            var logPath = LogFile(dir,
                Line(9, old, Ding("Kaelen", "Deadeye", 85)),
                Gen(9, old.AddMinutes(1), "MapBluff"),
                Line(9, old.AddMinutes(1).AddSeconds(1), Enter("Bluff")),
                Line(9, old.AddMinutes(6), Enter("Hideout")),
                Line(9, old.AddMinutes(7), Whisper("Storm Band", 5, "Exalted Orbs")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", old.AddMinutes(10)), "clear seed failed");
            Assert(ledger.ClearAll(), "ClearAll failed");
            Assert(!File.Exists(path) && !File.Exists(path + ".bak"), "clear kept the ledger files");
            Assert(File.Exists(ledger.ClearMarkerPath), "the clear marker is missing");
            Assert(!ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", now.AddMinutes(1)),
                "the cleared log re-created a session");
            Assert(ledger.Store.Sessions.Count == 0, "the cleared session reappeared");
            File.AppendAllText(logPath, "\n" + Line(9, now.AddMinutes(2), Whisper("New Ring", 2, "Divine Orbs")));
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", now.AddMinutes(3)),
                "the new event after the clear was not stored");
            var session = ledger.Store.Sessions.Single();
            Assert(session.Trades.Count(t => t.Item == "New Ring") == 1, "the new trade is missing");
            Assert(session.Maps.Count == 0, "a pre-clear map reappeared");
            Assert(session.Trades.All(t => t.Item != "Storm Band"), "a pre-clear whisper reappeared");
            var baseline = ledger.ClearedAt;
            Assert(baseline.HasValue, "the clear baseline is missing");
            Assert(session.StartedAt >= baseline!.Value, "the resumed session starts before the clear");
            Assert(session.LastSeenAt >= session.StartedAt, "the resumed session ends before it starts");
            Assert(session.AreaLoads == 0 && session.LevelUps == 0, "pre-clear counters leaked into the resumed session");
            var stats = SessionLedger.Stats(session);
            Assert(stats.Duration > TimeSpan.Zero && stats.Duration == session.LastSeenAt - session.StartedAt,
                "post-clear duration " + stats.Duration);
            var summary = SessionLedger.Summarize([session]);
            Assert(summary.From == session.StartedAt && summary.From >= baseline.Value,
                "summary From is not the post-clear start: " + summary.From);
            Assert(summary.Duration == stats.Duration, "summary duration " + summary.Duration);

            File.AppendAllText(logPath, "\n" + Line(9, now.AddMinutes(4), Ding("Kaelen", "Deadeye", 86)));
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", now.AddMinutes(5)),
                "the post-clear level-up was not stored");
            Assert(session.LevelUps == 1, "post-clear level-ups " + session.LevelUps);
            Assert(session.AreaLoads == 0, "post-clear area loads changed without a visit");
        }
        finally { Cleanup(dir); }
    }

    static void ClearCharacterOnly()
    {
        var dir = Scratch();
        try
        {
            var now = DateTime.Now;
            var old = now.AddHours(-3);
            var first = Sub(dir, "a");
            var second = Sub(dir, "b");
            var logA = LogFile(first,
                Line(9, old, Ding("Kaelen", "Deadeye", 85)),
                Line(9, old.AddMinutes(7), Whisper("Kaelen Item", 5, "Exalted Orbs")));
            var logB = LogFile(second,
                Line(10, old.AddMinutes(10), Ding("Mira", "Monk", 12)),
                Line(10, old.AddMinutes(17), Whisper("Mira Item", 3, "Divine Orbs")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logA), "Kaelen", "Standard", old.AddMinutes(10)), "Kaelen seed failed");
            Assert(ledger.Update(GameLog.Read(logB), "Mira", "Standard", old.AddMinutes(20)), "Mira seed failed");
            Assert(ledger.Store.Sessions.Count == 2, "two sessions were not created");
            Assert(ledger.ClearCharacter("Kaelen"), "ClearCharacter failed");
            Assert(ledger.Store.Sessions.All(s => s.Character != "Kaelen"), "Kaelen's session remained");
            Assert(ledger.Store.Sessions.Single(s => s.Character == "Mira").Trades.Any(t => t.Item == "Mira Item"),
                "Mira's row was removed");
            ledger.Update(GameLog.Read(logA), "Kaelen", "Standard", now.AddMinutes(1));
            Assert(ledger.Store.Sessions.All(s => s.Character != "Kaelen"),
                "the cleared character reappeared from the old log");
            Assert(ledger.Store.Sessions.Single(s => s.Character == "Mira").Trades.Any(t => t.Item == "Mira Item"),
                "Mira's row was lost on update");
            File.AppendAllText(logA, "\n" + Line(9, now.AddMinutes(2), Whisper("New Kaelen Item", 2, "Divine Orbs")));
            Assert(ledger.Update(GameLog.Read(logA), "Kaelen", "Standard", now.AddMinutes(3)),
                "the new Kaelen event was not stored");
            var kaelen = ledger.Store.Sessions.Single(s => s.Character == "Kaelen");
            Assert(kaelen.Trades.Count(t => t.Item == "New Kaelen Item") == 1, "the new Kaelen trade is missing");
            Assert(kaelen.Trades.All(t => t.Item != "Kaelen Item"), "an old Kaelen whisper reappeared");
            var baseline = ledger.ClearedAtFor("Kaelen");
            Assert(baseline.HasValue, "the character clear baseline is missing");
            Assert(kaelen.StartedAt >= baseline!.Value, "the resumed Kaelen session starts before the clear");
            Assert(kaelen.LastSeenAt >= kaelen.StartedAt, "the resumed Kaelen session ends before it starts");
            Assert(kaelen.AreaLoads == 0 && kaelen.LevelUps == 0, "pre-clear counters leaked into the resumed session");
            var stats = SessionLedger.Stats(kaelen);
            Assert(stats.Duration > TimeSpan.Zero && stats.Duration == kaelen.LastSeenAt - kaelen.StartedAt,
                "post-clear duration " + stats.Duration);
            var summary = SessionLedger.Summarize([kaelen]);
            Assert(summary.From == kaelen.StartedAt && summary.From >= baseline.Value,
                "summary From is not the post-clear start: " + summary.From);

            File.AppendAllText(logA, "\n" + Line(9, now.AddMinutes(4), Ding("Kaelen", "Deadeye", 86)));
            Assert(ledger.Update(GameLog.Read(logA), "Kaelen", "Standard", now.AddMinutes(5)),
                "the post-clear Kaelen level-up was not stored");
            Assert(kaelen.LevelUps == 1, "post-clear level-ups " + kaelen.LevelUps);
        }
        finally { Cleanup(dir); }
    }

    static void ExportEnvelope()
    {
        var dir = Scratch();
        try
        {
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Line(9, At(10, 7), Whisper("Storm Band", 5, "Exalted Orbs")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 10)), "seed failed");
            var json = ledger.Export(At(10, 20));
            var root = JsonDocument.Parse(json).RootElement;
            Assert(root.GetProperty("app").GetString() == "EmberJournal", "app marker");
            Assert(root.GetProperty("schema").GetInt32() == 2, "export schema");
            Assert(root.GetProperty("exportedAt").GetDateTime() == At(10, 20), "exportedAt");
            var names = root.EnumerateObject().Select(p => p.Name).ToArray();
            Assert(names.Length == 4 && names.Contains("app") && names.Contains("schema")
                && names.Contains("exportedAt") && names.Contains("store"), "envelope shape: " + string.Join(",", names));
            var store = root.GetProperty("store");
            Assert(store.GetProperty("SchemaVersion").GetInt32() == 2, "store schema");
            Assert(store.GetProperty("Sessions")[0].GetProperty("Trades")[0].GetProperty("Amount").GetDecimal() == 5m,
                "exported trade");
            Assert(!json.Contains("Buyer", StringComparison.Ordinal), "seller name in export");
            Assert(!json.Contains("cleared", StringComparison.OrdinalIgnoreCase), "clear marker in export");
        }
        finally { Cleanup(dir); }
    }

    static void ImportPreviewDoesNotWrite()
    {
        var dir = Scratch();
        try
        {
            var path = Path.Combine(dir, "ledger.json");
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Line(9, At(10, 7), Whisper("Storm Band", 5, "Exalted Orbs")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 10)), "seed failed");
            var before = File.ReadAllBytes(path);
            var preview = ledger.PreviewImport(ledger.Export(At(10, 20)));
            Assert(preview.Ok && preview.Sessions == 1 && preview.Trades == 1, "preview counts: " + preview.Message);
            Assert(File.ReadAllBytes(path).SequenceEqual(before), "PreviewImport wrote the ledger");
            Assert(!Directory.EnumerateFiles(dir, "ledger.json.pre-import-*").Any(), "PreviewImport wrote a backup");
        }
        finally { Cleanup(dir); }
    }

    static void ImportLegacyRawV1()
    {
        var dir = Scratch();
        try
        {
            var path = Path.Combine(dir, "ledger.json");
            var ledger = Ledger(dir);
            ledger.Configure(true);
            var raw = """
            {
              "SchemaVersion": 1,
              "UpdatedAt": "2026-12-01T12:00:00",
              "Sessions": [
                {
                  "Id": "legacy",
                  "Character": "Kaelen",
                  "Class": "Deadeye",
                  "Level": 85,
                  "League": "Standard",
                  "LogSessionStart": "2026-12-01T09:00:00",
                  "StartedAt": "2026-12-01T09:00:00",
                  "LastSeenAt": "2026-12-01T11:00:00",
                  "ClosedAt": "2026-12-01T11:00:00",
                  "Maps": [
                    { "Key": "m1", "Zone": "Bluff", "AreaLevel": 79, "DurationSeconds": 300, "FinishedAt": "2026-12-01T09:30:00" }
                  ],
                  "Trades": [
                    { "Id": "hash1", "At": "2026-12-01T10:00:00", "Incoming": true, "Item": "Storm Band", "Amount": 5, "Currency": "exalted", "State": "Completed", "UpdatedAt": "2026-12-01T10:01:00" }
                  ]
                }
              ]
            }
            """;
            var result = ledger.Import(raw, At(10, 0));
            Assert(result.Ok && result.Sessions == 1 && result.Trades == 1, "legacy import: " + result.Message);
            var session = ledger.Store.Sessions.Single();
            Assert(session.Character == "Kaelen" && session.Maps.Single().Zone == "Bluff"
                && session.Trades.Single().Item == "Storm Band", "legacy data was not imported");
            Assert(session.Evaluations.Count == 0 && session.EndedReason == EndedReason.Unknown,
                "legacy fields were not normalized");
            Assert(File.Exists(path), "the imported ledger was not written");
            var reloaded = Ledger(dir);
            reloaded.Configure(true);
            Assert(reloaded.Store.Sessions.Count == 1, "the legacy import did not persist");
        }
        finally { Cleanup(dir); }
    }

    static void ImportRejectsBadFiles()
    {
        var dir = Scratch();
        try
        {
            var ledger = Ledger(dir);
            ledger.Configure(true);
            var cases = new (string Json, string Expected)[]
            {
                ("{\"app\":\"Other\",\"schema\":2,\"store\":{\"SchemaVersion\":2,\"Sessions\":[]}}", "journal"),
                ("{\"app\":\"EmberJournal\",\"schema\":99,\"store\":{\"SchemaVersion\":99,\"Sessions\":[]}}", "newer"),
                ("{\"SchemaVersion\":99,\"Sessions\":[]}", "newer"),
                ("{not json", "json"),
                (new string('x', 16 * 1024 * 1024 + 2), "16"),
                ("{\"app\":\"EmberJournal\",\"schema\":2,\"store\":{\"SchemaVersion\":2,\"Sessions\":null}}", "history")
            };
            foreach (var (json, expected) in cases)
            {
                var preview = ledger.PreviewImport(json);
                Assert(!preview.Ok, "a bad import was accepted: " + expected);
                Assert(preview.Message.Contains(expected, StringComparison.OrdinalIgnoreCase),
                    $"message for {expected}: {preview.Message}");
                var imported = ledger.Import(json, At(10, 0));
                Assert(!imported.Ok, "a bad import was written: " + expected);
            }
            Assert(ledger.Store.Sessions.Count == 0, "a rejected import changed the store");
        }
        finally { Cleanup(dir); }
    }

    static void ImportBacksUpCurrent()
    {
        var dir = Scratch();
        try
        {
            var path = Path.Combine(dir, "ledger.json");
            var seedDir = Sub(dir, "seed");
            var seedLog = LogFile(seedDir, Line(9, At(9, 0), Ding("Kaelen", "Deadeye", 85)));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(seedLog), "Kaelen", "Standard", At(9, 10)), "seed failed");

            var otherDir = Sub(dir, "other");
            var otherLog = LogFile(otherDir, Line(10, At(10, 0), Ding("Mira", "Monk", 12)));
            var other = Ledger(otherDir);
            other.Configure(true);
            Assert(other.Update(GameLog.Read(otherLog), "Mira", "Standard", At(10, 10)), "other seed failed");

            var result = ledger.Import(other.Export(At(10, 20)), At(10, 30));
            Assert(result.Ok, "import failed: " + result.Message);
            var backups = Directory.EnumerateFiles(dir, "ledger.json.pre-import-*").ToList();
            Assert(backups.Count == 1, "pre-import backups: " + backups.Count);
            Assert(File.ReadAllText(backups[0]).Contains("Kaelen", StringComparison.Ordinal),
                "the backup does not hold the replaced history");
            Assert(ledger.Store.Sessions.Single().Character == "Mira", "the import did not replace the store");
            Assert(!File.Exists(path + ".tmp"), "the import left a .tmp file");
            var reloaded = Ledger(dir);
            reloaded.Configure(true);
            Assert(reloaded.Store.Sessions.Single().Character == "Mira", "the import did not persist");
        }
        finally { Cleanup(dir); }
    }

    static void ImportRoundTrip()
    {
        var dir = Scratch();
        try
        {
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Gen(9, At(10, 1), "MapBluff"),
                Line(9, At(10, 1, 1), Enter("Bluff")),
                Line(9, At(10, 6), Enter("Hideout")),
                Line(9, At(10, 7), Whisper("Storm Band", 5, "Exalted Orbs")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 10)), "seed failed");
            Assert(ledger.RecordEvaluation("Kaelen", new LedgerEvaluation
            {
                At = At(10, 8),
                Kind = EvaluationKind.PriceCheck,
                Item = "Storm Band",
                Result = "2 divine"
            }, At(10, 8)), "evaluation seed failed");
            var json = ledger.Export(At(10, 20));
            Assert(ledger.ClearAll(), "clear before import failed");
            Assert(File.Exists(ledger.ClearMarkerPath), "the marker was not written before import");
            var result = ledger.Import(json, At(10, 30));
            Assert(result.Ok && result.Sessions == 1 && result.Trades == 1 && result.Evaluations == 1,
                "round-trip import: " + result.Message);
            Assert(!File.Exists(ledger.ClearMarkerPath), "the import kept the clear marker");
            Assert(ledger.ClearedAt == null, "the import kept the in-memory clear baseline");
            var session = ledger.Store.Sessions.Single();
            Assert(session.Maps.Count == 1 && session.Trades.Single().Item == "Storm Band"
                && session.Evaluations.Single().Item == "Storm Band", "the imported rows are wrong");
            var reloaded = Ledger(dir);
            reloaded.Configure(true);
            Assert(reloaded.Store.Sessions.Count == 1 && reloaded.Store.Sessions[0].Maps.Count == 1
                && reloaded.Store.Sessions[0].Trades.Count == 1, "the import did not persist");
        }
        finally { Cleanup(dir); }
    }

    static void LoadWithoutBackupDoesNotTouchBak()
    {
        var dir = Scratch();
        try
        {
            var path = Path.Combine(dir, "ledger.json");
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Line(9, At(10, 7), Whisper("Storm Band", 5, "Exalted Orbs")));
            var seed = Ledger(dir);
            seed.Configure(true);
            Assert(seed.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 10)), "seed failed");
            Assert(!File.Exists(path + ".bak"), "the seed created a .bak");
            var fresh = new SessionLedger(path);
            fresh.Load(backup: false);
            Assert(fresh.Store.Sessions.Count == 1, "Load(false) did not read the primary");
            Assert(!File.Exists(path + ".bak"), "Load(false) created a .bak");
            File.WriteAllText(path + ".bak", "sentinel");
            fresh.Load(backup: false);
            Assert(File.ReadAllText(path + ".bak") == "sentinel", "Load(false) updated the .bak");

            var backupOnly = Sub(dir, "backuponly");
            var backupPath = Path.Combine(backupOnly, "ledger.json");
            File.WriteAllText(backupPath + ".bak", File.ReadAllText(path));
            var restored = new SessionLedger(backupPath);
            restored.Load(backup: false);
            Assert(restored.Store.Sessions.Count == 1, "Load(false) did not read the backup");
            Assert(!File.Exists(backupPath), "Load(false) copied the backup to the primary");
        }
        finally { Cleanup(dir); }
    }

    static void ManualTradeCharacterFallback()
    {
        var dir = Scratch();
        try
        {
            var ledger = Ledger(dir);
            ledger.Configure(true);
            var logPath = LogFile(dir, Line(9, At(9, 0), Ding("Kaelen", "Deadeye", 85)));
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(9, 10)), "Kaelen seed failed");
            var kaelen = ledger.Store.Sessions.Single(s => s.Character == "Kaelen");
            var kaelenTrades = kaelen.Trades.Count;
            var now = At(10, 0);
            Assert(ledger.AddManualTrade("Mira", new LedgerTrade
            {
                At = now,
                Incoming = true,
                Item = "Manual Sale",
                Amount = 2m,
                Currency = "divine"
            }, now), "the character-aware AddManualTrade failed");
            var mira = ledger.Store.Sessions.Single(s => s.Character == "Mira");
            Assert(mira.LogSessionStart == default && mira.ClientId == "", "the character fallback looks log-backed");
            Assert(mira.Trades.Single().Manual
                && mira.Trades.Single().PriceSource == LedgerPriceSource.UserEntered, "manual provenance");
            Assert(kaelen.Trades.Count == kaelenTrades, "the supplied character's trade attached to another session");
        }
        finally { Cleanup(dir); }
    }

    static void ConfigureLegacyAndPolicy()
    {
        var dir = Scratch();
        try
        {
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Store.TradeIngestAfter == null && ledger.Store.EvaluationIngestAfter == null,
                "the legacy one-arg Configure moved ingest watermarks");
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Line(9, At(10, 7), Whisper("Storm Band", 5, "Exalted Orbs")));
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 10)), "legacy tail update failed");
            Assert(ledger.Store.Sessions.Single().Trades.Count == 1,
                "the legacy one-arg Configure path did not ingest the tail whisper");

            ledger.Configure(true, new LedgerPolicy(SaveTrades: false, SaveNotes: false), At(10, 20));
            Assert(!ledger.Policy.SaveTrades && !ledger.Policy.SaveNotes, "the supplied policy was not applied");
            var tradeCount = ledger.Store.Sessions.Single().Trades.Count;
            File.AppendAllText(logPath, "\n" + Line(9, At(10, 30), Whisper("New Ring", 2, "Divine Orbs")));
            ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 31));
            Assert(ledger.Store.Sessions.Single().Trades.Count == tradeCount,
                "the toggled-off update stored a trade");

            var watermark = ledger.Store.TradeIngestAfter;
            ledger.Configure(true);
            Assert(!ledger.Policy.SaveTrades && !ledger.Policy.SaveNotes, "the one-arg path reset the policy");
            Assert(ledger.Store.TradeIngestAfter == watermark, "the one-arg path moved a watermark");

            ledger.Configure(true, new LedgerPolicy(RetentionSessions: 50), At(10, 40));
            Assert(ledger.Policy.RetentionSessions == 50, "the supplied retention was not applied");
        }
        finally { Cleanup(dir); }
    }

    static void ImportBackupNamesAreUnique()
    {
        var dir = Scratch();
        try
        {
            var logPath = LogFile(dir, Line(9, At(9, 0), Ding("Kaelen", "Deadeye", 85)));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(9, 10)), "seed failed");
            var json = ledger.Export(At(10, 0));
            Assert(ledger.Import(json, At(10, 30)).Ok, "the first import failed");
            Assert(ledger.Import(json, At(10, 30)).Ok, "the second import failed");
            var backups = Directory.EnumerateFiles(dir, "ledger.json.pre-import-*").ToList();
            Assert(backups.Count == 2, "two imports in one second collided: " + backups.Count);
        }
        finally { Cleanup(dir); }
    }

    static void ImportRollsBackOnWriteFailure()
    {
        var dir = Scratch();
        try
        {
            var path = Path.Combine(dir, "ledger.json");
            var seedDir = Sub(dir, "seed");
            var seedLog = LogFile(seedDir, Line(9, At(9, 0), Ding("Kaelen", "Deadeye", 85)));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(seedLog), "Kaelen", "Standard", At(9, 10)), "seed failed");
            var before = File.ReadAllBytes(path);

            var otherDir = Sub(dir, "other");
            var otherLog = LogFile(otherDir, Line(10, At(10, 0), Ding("Mira", "Monk", 12)));
            var other = Ledger(otherDir);
            other.Configure(true);
            Assert(other.Update(GameLog.Read(otherLog), "Mira", "Standard", At(10, 10)), "other seed failed");
            var json = other.Export(At(10, 20));

            Directory.CreateDirectory(path + ".tmp"); // force the atomic write to fail
            var result = ledger.Import(json, At(10, 30));
            Assert(!result.Ok, "the import should fail when the atomic write fails");
            Assert(ledger.Store.Sessions.Single().Character == "Kaelen", "the in-memory store was not rolled back");
            Assert(File.ReadAllBytes(path).SequenceEqual(before), "the primary ledger changed on a failed import");
            Assert(Directory.EnumerateFiles(dir, "ledger.json.pre-import-*").Any(),
                "the pre-import backup was not kept");
        }
        finally { Cleanup(dir); }
    }

    static void SaveFailureIsReported()
    {
        var dir = Scratch();
        try
        {
            var path = Path.Combine(dir, "ledger.json");
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Line(9, At(10, 7), Whisper("Storm Band", 5, "Exalted Orbs")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 10)), "seed failed");
            var session = ledger.Store.Sessions.Single();
            var trade = session.Trades.Single();
            Assert(ledger.SetTradeState(trade.Id, TradeState.Completed, At(10, 11)), "trade-state seed failed");
            Assert(ledger.SetNote(session.Id, "seed note", At(10, 12)), "note seed failed");
            Assert(ledger.SetTradeActual(trade.Id, 4m, "divine", "Storm Band (edited)", "haggled", At(10, 13)),
                "actual seed failed");
            Assert(ledger.SetBuildGoals("Kaelen", 2, 5, At(10, 14)), "goals seed failed");
            Assert(ledger.SetCampaign("Kaelen", ["a1-beira"], At(10, 15)), "campaign seed failed");
            Assert(ledger.SetAtlas("Kaelen", ["Pinnacle bosses|The Arbiter of Ash"], At(10, 16)),
                "atlas seed failed");
            Assert(ledger.RecordEvaluation("Kaelen", new LedgerEvaluation
            {
                At = At(10, 17), Kind = EvaluationKind.PriceCheck, Item = "Storm Band",
                Result = "listed", Note = "seed eval"
            }, At(10, 17)), "evaluation seed failed");
            var evaluation = session.Evaluations.Single();
            var tradeState = trade.State;
            var tradeUpdatedAt = trade.UpdatedAt;
            var actualAmount = trade.ActualAmount;
            var actualCurrency = trade.ActualCurrency;
            var tradeItem = trade.Item;
            var tradeNote = trade.Note;
            var tradeSource = trade.PriceSource;
            var tradeEdited = trade.UserEdited;
            var note = session.Notes;
            var goalsDone = session.BuildGoalsDone;
            var goalsTotal = session.BuildGoalsTotal;
            var campaign = session.CampaignDone.ToHashSet(StringComparer.Ordinal);
            var atlas = session.AtlasDone.ToHashSet(StringComparer.Ordinal);
            var evalAt = evaluation.At;
            var evalResult = evaluation.Result;
            var evalNote = evaluation.Note;
            var tradeCount = session.Trades.Count;
            var dismissedCount = session.DismissedTradeIds.Count;
            var evalCount = session.Evaluations.Count;
            var sessionCount = ledger.Store.Sessions.Count;
            var closedAt = session.ClosedAt;
            var endedReason = session.EndedReason;
            Assert(!ledger.LastSaveFailed, "a successful seed reported a save failure");
            var before = File.ReadAllBytes(path);

            Directory.CreateDirectory(path + ".tmp"); // force every atomic write to fail

            Assert(!ledger.SetTradeState(trade.Id, TradeState.Pending, At(10, 20)),
                "SetTradeState reported success on a failed save");
            Assert(trade.State == tradeState && trade.UpdatedAt == tradeUpdatedAt,
                "SetTradeState did not roll back on a failed save");
            Assert(ledger.LastSaveFailed, "a failed user mutation did not set LastSaveFailed");

            Assert(!ledger.SetNote(session.Id, "failed note", At(10, 21)),
                "SetNote reported success on a failed save");
            Assert(session.Notes == note, "SetNote did not roll back on a failed save");

            Assert(!ledger.SetTradeActual(trade.Id, 9m, "mirror", "Failed Item", "failed actual", At(10, 22)),
                "SetTradeActual reported success on a failed save");
            Assert(trade.ActualAmount == actualAmount && trade.ActualCurrency == actualCurrency
                && trade.Item == tradeItem && trade.Note == tradeNote && trade.PriceSource == tradeSource
                && trade.UserEdited == tradeEdited && trade.UpdatedAt == tradeUpdatedAt,
                "SetTradeActual did not roll back on a failed save");

            Assert(!ledger.DeleteTrade(trade.Id, At(10, 23)), "DeleteTrade reported success on a failed save");
            Assert(session.Trades.Count == tradeCount && session.Trades.Contains(trade)
                && !session.DismissedTradeIds.Contains(trade.Id)
                && session.DismissedTradeIds.Count == dismissedCount,
                "DeleteTrade did not restore the row and dismissed id");

            Assert(!ledger.SetBuildGoals("Kaelen", 4, 9, At(10, 24)),
                "SetBuildGoals reported success on a failed save");
            Assert(session.BuildGoalsDone == goalsDone && session.BuildGoalsTotal == goalsTotal,
                "SetBuildGoals did not roll back on a failed save");

            Assert(!ledger.SetCampaign("Kaelen", ["failed-campaign"], At(10, 25)),
                "SetCampaign reported success on a failed save");
            Assert(session.CampaignDone.SetEquals(campaign), "SetCampaign did not roll back on a failed save");
            Assert(!ledger.SetAtlas("Kaelen", ["failed-atlas"], At(10, 26)),
                "SetAtlas reported success on a failed save");
            Assert(session.AtlasDone.SetEquals(atlas), "SetAtlas did not roll back on a failed save");

            Assert(!ledger.RecordEvaluation("Kaelen", new LedgerEvaluation
            {
                At = At(10, 27), Kind = EvaluationKind.PriceCheck, Item = "Storm Band",
                Result = "failed", Note = "failed eval"
            }, At(10, 27)), "RecordEvaluation reported success on a failed save");
            Assert(evaluation.At == evalAt && evaluation.Result == evalResult && evaluation.Note == evalNote,
                "RecordEvaluation did not restore the updated row");
            Assert(!ledger.RecordEvaluation("Kaelen", new LedgerEvaluation
            {
                At = At(10, 28), Kind = EvaluationKind.Compare, Item = "New Eval", Result = "failed"
            }, At(10, 28)), "RecordEvaluation reported success for a new row on a failed save");
            Assert(session.Evaluations.Count == evalCount && session.Evaluations.All(e => e.Item != "New Eval"),
                "RecordEvaluation did not remove the new row");

            Assert(!ledger.AddManualTrade("Kaelen", new LedgerTrade
            {
                At = At(10, 29), Incoming = true, Item = "Failed Existing Manual", Amount = 2m, Currency = "divine"
            }, At(10, 29)), "AddManualTrade reported success on a failed save");
            Assert(session.Trades.Count == tradeCount && session.Trades.All(t => t.Item != "Failed Existing Manual"),
                "AddManualTrade left the trade in the open session");
            Assert(!ledger.AddManualTrade("Mira", new LedgerTrade
            {
                At = At(10, 30), Incoming = true, Item = "Failed Fallback Manual", Amount = 3m, Currency = "divine"
            }, At(10, 30)), "AddManualTrade reported success for a fallback on a failed save");
            Assert(ledger.Store.Sessions.Count == sessionCount
                && ledger.Store.Sessions.All(s => s.Character != "Mira"),
                "AddManualTrade left the fallback session behind");

            Assert(!ledger.CloseCurrent("Kaelen", EndedReason.UserEnded, At(10, 31)),
                "CloseCurrent reported success on a failed save");
            Assert(session.ClosedAt == closedAt && session.EndedReason == endedReason,
                "CloseCurrent did not restore the session state");
            Assert(File.ReadAllBytes(path).SequenceEqual(before), "a failed write changed the ledger");

            Directory.Delete(path + ".tmp");
            Assert(ledger.Save(), "the recovery save failed");
            Assert(!ledger.LastSaveFailed, "a successful save must clear LastSaveFailed");
            var persisted = File.ReadAllText(path);
            Assert(!persisted.Contains("failed note") && !persisted.Contains("Failed Item")
                && !persisted.Contains("failed actual") && !persisted.Contains("failed-campaign")
                && !persisted.Contains("New Eval") && !persisted.Contains("Failed Fallback Manual"),
                "a later successful save persisted the failed mutations");
            var reloaded = Ledger(dir);
            reloaded.Configure(true);
            var saved = reloaded.Store.Sessions.Single();
            var savedTrade = saved.Trades.Single();
            Assert(saved.Notes == note && saved.ClosedAt == null
                && saved.BuildGoalsDone == goalsDone && saved.BuildGoalsTotal == goalsTotal
                && saved.CampaignDone.SetEquals(campaign) && saved.AtlasDone.SetEquals(atlas)
                && saved.Evaluations.Count == evalCount && saved.Evaluations.Single().Result == evalResult
                && saved.Evaluations.Single().Note == evalNote
                && savedTrade.State == tradeState && savedTrade.ActualAmount == actualAmount
                && savedTrade.ActualCurrency == actualCurrency && savedTrade.Item == tradeItem
                && savedTrade.Note == tradeNote && savedTrade.UserEdited == tradeEdited
                && savedTrade.UpdatedAt == tradeUpdatedAt
                && !saved.DismissedTradeIds.Contains(savedTrade.Id)
                && saved.Trades.All(t => !t.Item.StartsWith("Failed ", StringComparison.Ordinal)),
                "a later successful save persisted the failed mutations");

            // Update is log ingestion, not a user mutation: it may report its change while the
            // save fails, and a later save persists it.
            Directory.CreateDirectory(path + ".tmp");
            File.AppendAllText(logPath, "\n" + Line(9, At(10, 40), Whisper("Late Ring", 1, "Divine Orbs")));
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 41)),
                "Update did not report its in-memory change");
            Assert(ledger.LastSaveFailed, "Update did not set LastSaveFailed");
            Directory.Delete(path + ".tmp");
            Assert(ledger.Save(), "the update recovery save failed");
            var updated = Ledger(dir);
            updated.Configure(true);
            Assert(updated.Store.Sessions.Single().Trades.Any(t => t.Item == "Late Ring"),
                "a later save lost the ingested trade");
        }
        finally { Cleanup(dir); }
    }

    static void FailedSaveDoesNotPersist()
    {
        var dir = Scratch();
        try
        {
            var path = Path.Combine(dir, "ledger.json");
            var logPath = LogFile(dir,
                Line(9, At(11, 0), Ding("Kaelen", "Deadeye", 85)),
                Line(9, At(11, 5), Whisper("Reload Ring", 2, "Divine Orbs")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(11, 10)), "seed failed");
            var session = ledger.Store.Sessions.Single();
            var trade = session.Trades.Single();
            Assert(ledger.SetTradeState(trade.Id, TradeState.Completed, At(11, 11)), "state seed failed");
            Assert(ledger.SetNote(session.Id, "before", At(11, 12)), "note seed failed");

            Directory.CreateDirectory(path + ".tmp");
            Assert(!ledger.SetTradeState(trade.Id, TradeState.Pending, At(11, 13)),
                "the failed state change was accepted");
            Assert(!ledger.SetNote(session.Id, "after", At(11, 14)), "the failed note was accepted");
            Assert(trade.State == TradeState.Completed && session.Notes == "before",
                "the failed mutations were not rolled back");

            Directory.Delete(path + ".tmp");
            Assert(ledger.Save(), "the recovery save failed");
            Assert(!ledger.LastSaveFailed, "a successful save must clear LastSaveFailed");
            var reloaded = Ledger(dir);
            reloaded.Configure(true);
            var saved = reloaded.Store.Sessions.Single();
            Assert(saved.Trades.Single().State == TradeState.Completed && saved.Notes == "before",
                "a later successful save persisted the failed state");
            Assert(!File.ReadAllText(path).Contains("after"), "the failed note reached the ledger");
        }
        finally { Cleanup(dir); }
    }

    static void ClearMarkerFailureLeavesStore()
    {
        var dir = Scratch();
        try
        {
            var path = Path.Combine(dir, "ledger.json");
            var logPath = LogFile(dir,
                Line(9, At(9, 0), Ding("Kaelen", "Deadeye", 85)),
                Line(10, At(9, 30), Ding("Mira", "Monk", 12)));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(9, 10)), "Kaelen seed failed");
            Assert(ledger.Update(GameLog.Read(logPath), "Mira", "Standard", At(9, 40)), "Mira seed failed");
            Assert(ledger.Store.Sessions.Count == 2, "expected two sessions");
            var before = File.ReadAllBytes(path);
            Directory.CreateDirectory(ledger.ClearMarkerPath); // the marker destination cannot be written

            Assert(!ledger.ClearAll(), "ClearAll reported success when the marker could not be written");
            Assert(ledger.ClearedAt == null, "a failed ClearAll set a global baseline");
            Assert(ledger.Store.Sessions.Count == 2, "a failed ClearAll reset the store");
            Assert(File.ReadAllBytes(path).SequenceEqual(before), "a failed ClearAll touched the ledger");
            Assert(ledger.LastNotice.Contains("marker"), "ClearAll did not explain the marker failure: " + ledger.LastNotice);

            Assert(!ledger.ClearCharacter("Kaelen"), "ClearCharacter reported success when the marker could not be written");
            Assert(ledger.ClearedCharacters.Count == 0 && ledger.ClearedAtFor("Kaelen") == null,
                "a failed ClearCharacter left a baseline");
            Assert(ledger.Store.Sessions.Count == 2, "a failed ClearCharacter removed sessions");
            Assert(File.ReadAllBytes(path).SequenceEqual(before), "a failed ClearCharacter touched the ledger");
            Assert(ledger.LastNotice.Contains("marker"), "ClearCharacter did not explain the marker failure: " + ledger.LastNotice);

            Directory.Delete(ledger.ClearMarkerPath, true);
            Assert(ledger.ClearAll(), "ClearAll failed after the marker path was freed");
            Assert(File.Exists(ledger.ClearMarkerPath) && ledger.Store.Sessions.Count == 0,
                "ClearAll did not write the marker and reset the store");
        }
        finally { Cleanup(dir); }
    }

    static void MalformedDataNormalizes()
    {
        var dir = Scratch();
        try
        {
            var path = Path.Combine(dir, "ledger.json");
            File.WriteAllText(path, """
            {
              "SchemaVersion": 2,
              "UpdatedAt": "2026-12-14T09:00:00",
              "Sessions": [
                null,
                {
                  "Id": "malformed",
                  "Character": null,
                  "ClientId": null,
                  "Class": null,
                  "League": null,
                  "Notes": null,
                  "StartedAt": "2026-12-14T10:00:00",
                  "LastSeenAt": "2026-12-14T09:00:00",
                  "Maps": [
                    { "Key": "huge", "Zone": null, "AreaLevel": 80, "DurationSeconds": 1e308, "FinishedAt": "2026-12-14T10:05:00" },
                    { "Key": "negative", "Zone": "Bluff", "AreaLevel": 80, "DurationSeconds": -5, "FinishedAt": "2026-12-14T10:06:00" },
                    null
                  ],
                  "Trades": [
                    { "Id": "trade", "At": "2026-12-14T10:07:00", "Incoming": true, "Item": null, "Amount": 1, "Currency": null, "Note": null, "State": "Pending", "UpdatedAt": "2026-12-14T10:07:00" },
                    null
                  ],
                  "Evaluations": [
                    { "Id": "eval", "At": "2026-12-14T10:08:00", "Kind": "PriceCheck", "Item": null },
                    null
                  ]
                },
                {
                  "Id": "bad-range",
                  "Character": "Kaelen",
                  "StartedAt": "2026-12-14T10:00:00",
                  "LastSeenAt": "2026-12-14T09:00:00",
                  "ClosedAt": "2026-12-14T08:00:00"
                }
              ]
            }
            """);
            var ledger = Ledger(dir);
            ledger.Configure(true);
            var sessions = ledger.Store.Sessions;
            Assert(sessions.Count == 2, "null session rows should be dropped");
            var malformed = sessions.Single(s => s.Id == "malformed");
            Assert(malformed.Character == "" && malformed.ClientId == "" && malformed.Class == ""
                && malformed.League == "" && malformed.Notes == "",
                "null session strings were not normalized");
            Assert(malformed.Maps.Count == 2, "null map rows should be dropped");
            Assert(malformed.Maps.Single(m => m.Key == "huge").DurationSeconds == 86400,
                "an extreme map duration was not clamped");
            Assert(malformed.Maps.Single(m => m.Key == "negative").DurationSeconds == 0,
                "a negative map duration was not clamped");
            var trade = malformed.Trades.Single();
            Assert(trade.Item == "" && trade.Currency == "" && trade.Note == "",
                "null trade strings were not normalized");
            Assert(malformed.Evaluations.Single().Item == "", "a null evaluation item was not normalized");
            Assert(malformed.LastSeenAt == malformed.StartedAt, "an inverted session range was not clamped");
            var bad = sessions.Single(s => s.Id == "bad-range");
            Assert(bad.StartedAt <= bad.LastSeenAt && bad.ClosedAt >= bad.StartedAt,
                "invalid session dates were not clamped");

            var stats = SessionLedger.Stats(malformed);
            Assert(stats.AverageMap == TimeSpan.FromHours(12), "average map time should be clamped: " + stats.AverageMap);
            Assert(double.IsFinite(stats.MapsPerHour), "maps/hour is not finite: " + stats.MapsPerHour);
            var summary = SessionLedger.Summarize([malformed, bad]);
            Assert(summary.Maps == 2 && double.IsFinite(summary.MapsPerHour),
                "summary stats failed on malformed data: " + summary);
            Assert(ledger.ForCharacter(null).Count() == 2, "a null character filter threw or filtered rows");
            Assert(ledger.ForCharacter("Kaelen").Count() == 1, "character filtering failed after normalization");
            Assert(ledger.SetCampaign(null, ["a1-beira"], At(10, 30)), "SetCampaign was not null-safe");
            Assert(ledger.SetAtlas(null, ["Pinnacle bosses|The Arbiter of Ash"], At(10, 31)),
                "SetAtlas was not null-safe");
            Assert(ledger.Save(), "a normalized store could not be saved");
            var reloaded = Ledger(dir);
            reloaded.Configure(true);
            Assert(reloaded.Store.Sessions.Count == 2
                && reloaded.Store.Sessions.Single(s => s.Id == "malformed").Maps.Count == 2,
                "the normalized store did not round-trip");
        }
        finally { Cleanup(dir); }
    }

    static void ManualTradeLeagueFallback()
    {
        var dir = Scratch();
        try
        {
            var logPath = LogFile(dir, Line(9, At(9, 0), Ding("Kaelen", "Deadeye", 85)));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(9, 10)), "seed failed");
            Assert(ledger.CloseCurrent("Kaelen", EndedReason.UserEnded, At(9, 20)), "closing the seed failed");
            var now = At(10, 0);
            Assert(ledger.AddManualTrade("Kaelen", new LedgerTrade
            {
                At = now, Incoming = true, Item = "Manual Sale", Amount = 2m, Currency = "divine"
            }, now), "the manual trade failed");
            var fallback = ledger.Store.Sessions.Single(s => s.Character == "Kaelen" && s.LogSessionStart == default);
            Assert(fallback.League == "Standard", "the fallback lost the character league: '" + fallback.League + "'");
            var filtered = ledger.Store.Sessions
                .Where(s => string.Equals(s.League, "Standard", StringComparison.OrdinalIgnoreCase))
                .SelectMany(s => s.Trades).ToList();
            Assert(filtered.Any(t => t.Item == "Manual Sale"),
                "the manual trade is hidden by the league filter");

            Assert(ledger.AddManualTrade("Mira", new LedgerTrade
            {
                At = now.AddMinutes(1), Incoming = false, Item = "Manual Buy", Amount = 1m, Currency = "divine"
            }, now.AddMinutes(1)), "the store-wide fallback trade failed");
            var mira = ledger.Store.Sessions.Single(s => s.Character == "Mira");
            Assert(mira.League == "Standard", "the store-wide fallback lost the league: '" + mira.League + "'");
            Assert(ledger.Store.Sessions.Where(s => s.League == "Standard").SelectMany(s => s.Trades)
                .Any(t => t.Item == "Manual Buy"), "the store-wide trade is hidden by the league filter");
        }
        finally { Cleanup(dir); }
    }

    static void TradeStateRespectsToggle()
    {
        var dir = Scratch();
        try
        {
            var path = Path.Combine(dir, "ledger.json");
            var logPath = LogFile(dir,
                Line(9, At(10, 0), Ding("Kaelen", "Deadeye", 85)),
                Line(9, At(10, 7), Whisper("Storm Band", 5, "Exalted Orbs")));
            var ledger = Ledger(dir);
            ledger.Configure(true);
            Assert(ledger.Update(GameLog.Read(logPath), "Kaelen", "Standard", At(10, 10)), "seed failed");
            var trade = ledger.Store.Sessions.Single().Trades.Single();
            var before = File.ReadAllBytes(path);
            var tradeState = trade.State;
            var tradeUpdatedAt = trade.UpdatedAt;
            var actualAmount = trade.ActualAmount;
            var tradeItem = trade.Item;
            var tradeEdited = trade.UserEdited;
            ledger.Configure(true, new LedgerPolicy(SaveTrades: false), At(10, 20));
            Assert(!ledger.SetTradeState(trade.Id, TradeState.Completed, At(10, 21)),
                "SetTradeState wrote while trades were off");
            Assert(trade.State == tradeState && trade.UpdatedAt == tradeUpdatedAt,
                "SetTradeState mutated the row while trades were off");
            Assert(!ledger.SetTradeActual(trade.Id, 8m, "mirror", "Blocked Item", "blocked", At(10, 22)),
                "SetTradeActual wrote while trades were off");
            Assert(trade.ActualAmount == actualAmount && trade.Item == tradeItem
                && trade.UserEdited == tradeEdited && trade.UpdatedAt == tradeUpdatedAt,
                "SetTradeActual mutated the row while trades were off");
            Assert(!ledger.DeleteTrade(trade.Id, At(10, 23)), "DeleteTrade wrote while trades were off");
            Assert(ledger.Store.Sessions.Single().Trades.Contains(trade)
                && !ledger.Store.Sessions.Single().DismissedTradeIds.Contains(trade.Id),
                "DeleteTrade removed the row while trades were off");
            Assert(File.ReadAllBytes(path).SequenceEqual(before),
                "a trade mutation touched the ledger while trades were off");
            ledger.Configure(true, new LedgerPolicy(SaveTrades: true), At(10, 30));
            Assert(ledger.SetTradeState(trade.Id, TradeState.Completed, At(10, 31)),
                "SetTradeState failed after trades were re-enabled");
            Assert(ledger.StateOf(trade.Id) == TradeState.Completed, "the state was not stored");
        }
        finally { Cleanup(dir); }
    }

    static SessionLedger Ledger(string dir) => new(Path.Combine(dir, "ledger.json"));

    static string Scratch()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ember-journal-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    static string Sub(string dir, string name)
    {
        var path = Path.Combine(dir, name);
        Directory.CreateDirectory(path);
        return path;
    }

    static void Cleanup(string dir)
    {
        try { Directory.Delete(dir, true); } catch { }
    }

    static string LogFile(string dir, params string[] lines)
    {
        var path = Path.Combine(dir, "Client.txt");
        File.WriteAllText(path, string.Join("\n", lines));
        return path;
    }

    static DateTime At(int hour, int minute, int second = 0) => new(2026, 12, 14, hour, minute, second);

    static string Line(int pid, DateTime at, string body) =>
        $"{at:yyyy/MM/dd HH:mm:ss} 1 1 [INFO Client {pid}] {body}";

    static string Gen(int pid, DateTime at, string areaId, int level = 80, int seed = 1) =>
        $"{at:yyyy/MM/dd HH:mm:ss} 1 1 [DEBUG Client {pid}] Generating level {level} area \"{areaId}\" with seed {seed}";

    static string Ding(string name, string cls, int level) => $": {name} ({cls}) is now level {level}";

    static string Enter(string zone) => $": You have entered {zone}.";

    static string Whisper(string item, decimal amount, string currency) =>
        $"@From Buyer: Hi, I'd like to buy your {item} listed for {amount} {currency} in Standard";

    static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception("Journal core: " + message);
    }
}
