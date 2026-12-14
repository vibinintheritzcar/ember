using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Ember;

/// W4 end-to-end and failure-matrix checks for Continuity v1. These run through a real
/// MainWindow, its ledger and the recorded fixtures in JournalFixtures. Every check gets its own
/// temporary storage folder; the shared WPF Application is reused and never shut down.
public static class JournalQaCheck
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly List<string> Failed = [];
    static DateTime runStartedUtc;

    /// The render names the design promises. Tab renders exist at both 440 px and 360 px; the
    /// failure/empty states are included so a missing state cannot hide behind a green suite.
    static readonly (string Name, int Width)[] RequiredRenders =
    [
        ("journal-session", 440), ("journal-session-compact", 360),
        ("journal-history", 440), ("journal-history-compact", 360),
        ("journal-trades", 440), ("journal-trades-compact", 360),
        ("journal-progress", 440), ("journal-progress-compact", 360),
        ("journal-empty", 440), ("journal-empty-compact", 360),
        ("journal-off", 440), ("journal-off-compact", 360),
        ("journal-off-with-data", 440), ("journal-off-with-data-compact", 360),
        ("journal-corrupt", 440), ("journal-corrupt-compact", 360),
        ("journal-import-error", 440), ("journal-import-error-compact", 360),
        ("journal-read-only", 440), ("journal-read-only-compact", 360)
    ];

    public static void Run()
    {
        Failed.Clear();
        runStartedUtc = DateTime.UtcNow;
        var previousStorage = Profile.StorageFolder;
        if (!previousStorage.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase))
            throw new Exception("Journal QA storage is not isolated under the temporary folder: " + previousStorage);
        _ = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Theme.Install();
        try
        {
            Check("FixtureSanity", FixtureSanity);
            Check("PinnedAttribution", PinnedAttribution);
            Check("SaveFailureVisible", SaveFailureVisible);
            Check("RestartSamePid", RestartAcrossApp);
            Check("EmptyLeagueManualSale", EmptyLeagueManualSale);
            Check("OffStaleOpenSession", OffStaleOpenSession);
            Check("CorruptRecovery", CorruptRecovery);
            Check("MalformedLedger", MalformedLedger);
            Check("FutureSchemaReadOnly", FutureSchemaReadOnly);
            Check("HistoryCompletedSplit", HistoryCompletedSplit);
            Check("PrivacyGate", PrivacyGate);
            Check("ClearNoReappear", ClearNoReappear);
            Check("ClearMarkerFailure", ClearMarkerFailure);
            Check("SellerNameAudit", SellerNameAudit);
            Check("ImportPreviewAndReplace", ImportPreviewAndReplace);
            Check("LargeStorePaging", LargeStorePaging);
            Check("OffWithDataReadOnly", OffWithDataReadOnly);
            Check("RealCtrl8", RealCtrl8);
            Check("EvaluationCountsOnly", EvaluationCountsOnly);
            Check("CompactStateRenders", CompactStateRenders);
            Check("PrimaryStateRenders", PrimaryStateRenders);
            Check("Renders", Renders);
        }
        finally
        {
            Profile.StorageFolder = previousStorage;
        }
        if (Failed.Count > 0)
            throw new Exception("Journal QA FAIL (" + Failed.Count + "): " + string.Join(" | ", Failed));
        Console.WriteLine("Journal QA PASS");
    }

    // ---------------------------------------------------------------- Fixtures

    static void FixtureSanity()
    {
        var folder = TempFolder("FixtureSanity");
        try
        {
            string logPath = Path.Combine(folder, "Client.txt");
            string client = JournalFixtures.ClientSession();
            File.WriteAllText(logPath, client);
            string withoutCrLf = client.Replace("\r\n", "", StringComparison.Ordinal);
            if (!client.Contains("\r\n") || withoutCrLf.Contains('\n') || withoutCrLf.Contains('\r'))
                throw new Exception("Client.txt fixture is not clean CRLF");
            var log = GameLog.Read(logPath);
            if (log.Client != JournalFixtures.Pid.ToString()) throw new Exception("Fixture PID was not parsed: " + log.Client);
            if (log.Latest != JournalFixtures.Character) throw new Exception("Fixture level-up character was not parsed: " + log.Latest);
            if (!log.Characters.TryGetValue(JournalFixtures.Character, out var known)
                || known.Class != JournalFixtures.ClassName || known.Level != JournalFixtures.Level)
                throw new Exception("Fixture level-up class/level was not parsed");
            if (log.Visits != 1 || log.Levels != 1) throw new Exception($"Fixture visits/levels: {log.Visits}/{log.Levels}");
            if (log.MapRuns.Count != 1 || log.MapRuns[0].Zone != JournalFixtures.MapZone
                || log.MapRuns[0].AreaLevel != JournalFixtures.Level
                || Math.Abs((log.MapRuns[0].Duration - TimeSpan.FromMinutes(5)).TotalSeconds) > 1)
                throw new Exception("Fixture map run was not parsed as a five-minute MapFixture run");
            if (log.Whispers.Count != 1) throw new Exception("Fixture whisper count: " + log.Whispers.Count);
            var whisper = log.Whispers[0];
            if (!whisper.Incoming || whisper.Player != JournalFixtures.Seller || whisper.Item != JournalFixtures.Item
                || whisper.Amount != JournalFixtures.Amount || whisper.Currency != JournalFixtures.Currency)
                throw new Exception("Fixture whisper fields do not match the recorded buyer");
            if (!log.SessionClosed || log.SessionClosedAt != JournalFixtures.CloseAt || log.SessionEnd != JournalFixtures.CloseAt)
                throw new Exception("Fixture did not parse the exact `Closing game gracefully` timestamp");
            if (JournalFixtures.ClientSession(gracefulClose: false).Contains("Closing game gracefully"))
                throw new Exception("The running fixture must not contain a graceful close");

            File.WriteAllText(logPath, JournalFixtures.TailWindowClient());
            var longLog = GameLog.Read(logPath);
            if (longLog.MapRuns.Count != 120) throw new Exception("TailWindowClient did not produce 120 map runs: " + longLog.MapRuns.Count);
            if (longLog.Whispers.Count != 20) throw new Exception("TailWindowClient should honour the 20-whisper GameLog cap, saw " + longLog.Whispers.Count);
            if (longLog.Whispers[0].Player != "Seller100" || longLog.Whispers[^1].Player != "Seller119")
                throw new Exception("TailWindowClient seller fixtures were not parsed in order");

            string v1Folder = Path.Combine(folder, "v1");
            Directory.CreateDirectory(Path.Combine(v1Folder, "Sessions"));
            string v1Path = Path.Combine(v1Folder, "Sessions", "ledger.json");
            File.WriteAllText(v1Path, JournalFixtures.V1LedgerJson());
            var v1 = new SessionLedger(v1Path);
            v1.Configure(true);
            if (v1.ReadOnly) throw new Exception("The v1 fixture must open writable");
            if (v1.Store.Sessions.Count != 1 || v1.Store.Sessions[0].Maps.Count != 1
                || v1.Store.Sessions[0].Trades.Count != 1 || v1.Store.Sessions[0].CampaignDone.Count != 2
                || v1.Store.Sessions[0].AtlasDone.Count != 1)
                throw new Exception("The v1 fixture did not load its session, map, trade and progress sets");
            if (v1.Store.Sessions[0].Trades[0].State != TradeState.Completed)
                throw new Exception("The v1 fixture trade did not stay completed");
            if (!v1.Save()) throw new Exception("Migrating the v1 fixture failed to save");
            using (var document = JsonDocument.Parse(File.ReadAllText(v1Path)))
                if (document.RootElement.GetProperty("SchemaVersion").GetInt32() != 2)
                    throw new Exception("The v1 fixture was not written as schema 2 after a save");

            var longStore = JournalFixtures.LongStore();
            if (longStore.Sessions.Count != 120 || longStore.Sessions.Sum(s => s.Maps.Count) != 120
                || longStore.Sessions.Sum(s => s.Trades.Count) != 120)
                throw new Exception("LongStore is not 120 sessions / 120 maps / 120 trades");
            if (!JournalFixtures.LongStoreJson().Contains("\"SchemaVersion\": 2"))
                throw new Exception("LongStoreJson does not carry schema 2");

            var corrupt = JournalFixtures.CorruptFiles();
            string probeFolder = Path.Combine(folder, "probe");
            Directory.CreateDirectory(Path.Combine(probeFolder, "Sessions"));
            var probe = new SessionLedger(Path.Combine(probeFolder, "Sessions", "ledger.json"));
            probe.Configure(true, new LedgerPolicy(), DateTime.Now.AddHours(-1));
            if (probe.PreviewImport(corrupt.Ledger).Ok || probe.PreviewImport(corrupt.Backup).Ok)
                throw new Exception("The corrupt fixtures were accepted as journal history");
            if (probe.PreviewImport(JournalFixtures.FutureLedgerJson()).Ok)
                throw new Exception("The future-schema fixture was accepted for import");
            var v1Preview = probe.PreviewImport(JournalFixtures.V1LedgerJson());
            if (!v1Preview.Ok || v1Preview.Sessions != 1 || v1Preview.Trades != 1)
                throw new Exception("The v1 fixture is not accepted as an import: " + v1Preview.Message);
            Console.WriteLine("fixtures: {0} bytes Client.txt, {1} byte TailWindowClient, {2} sessions LongStore", client.Length, JournalFixtures.TailWindowClient().Length, longStore.Sessions.Count);
        }
        finally { Delete(folder); }
    }

    // ---------------------------------------------------------------- Cross-cutting regressions

    /// Review finding: `ReadArea` passes the pinned/displayed character to `SessionLedger.Update`,
    /// so a log that names Mira credits her map and whisper to pinned Kaelen. Pinning may keep the
    /// UI identity, but log-derived rows belong to the character the log names.
    /// Dependency: W1 ledger attribution / W2 live integration. Fails until that fix lands.
    static void PinnedAttribution()
    {
        var folder = TempFolder("Pinned");
        try
        {
            string logPath = Path.Combine(folder, "Client.txt");
            File.WriteAllText(logPath, JournalFixtures.MiraClientSession());
            using var scene = Open(folder, HistoryPrefs(), logPath, pinned: JournalFixtures.Character);
            var ledger = scene.Ledger;
            SetBackfill(ledger, JournalFixtures.SessionStart.AddMinutes(-1));
            ReadArea(scene.Win);

            string player = Find<TextBlock>(scene.Win, "Player").Text;
            if (player != JournalFixtures.Character)
                throw new Exception("Pinning stopped controlling the displayed character: " + player);

            var mira = ledger.Store.Sessions.Where(s => s.Character == JournalFixtures.Mira).ToList();
            if (mira.Count != 1)
                throw new Exception("The log-named character Mira did not own exactly one session: " + DescribeSessions(ledger));
            if (!mira[0].Maps.Any(m => m.Zone == JournalFixtures.MiraMapZone))
                throw new Exception("Mira's session does not own the map her Client.txt recorded: " + DescribeSessions(ledger));
            if (!mira[0].Trades.Any(t => t.Item == JournalFixtures.MiraItem))
                throw new Exception("Mira's session does not own the whisper she received: " + DescribeSessions(ledger));

            var kaelen = ledger.Store.Sessions.Where(s => s.Character == JournalFixtures.Character).ToList();
            if (kaelen.SelectMany(s => s.Maps).Any(m => m.Zone == JournalFixtures.MiraMapZone)
                || kaelen.SelectMany(s => s.Trades).Any(t => t.Item == JournalFixtures.MiraItem))
                throw new Exception("Pinned Kaelen owns Mira's log-derived map or trade: " + DescribeSessions(ledger));
        }
        finally { Delete(folder); }
    }

    /// Review finding: a failed ledger write still shows a success status on the note, manual-trade
    /// and end-session paths. `SetNote`, `AddManualTrade` and `CloseCurrent` either ignore `Save()`
    /// or ignore its false result, so the UI prints "saved/ended" even though `Persist` failed.
    /// Each path must surface the failure and must not print a success string; the in-memory change
    /// may stay (it is real until the process ends) but it must not be on disk.
    /// Dependency: W1 `LastSaveFailed`/Save result propagation + W3 status copy.
    static void SaveFailureVisible()
    {
        var folder = TempFolder("SaveFail");
        DirectoryInfo blocker = null;
        try
        {
            var store = new SessionStore { SchemaVersion = 2, UpdatedAt = DateTime.Now };
            var session = JournalFixtures.Session(maps: 2);
            session.Notes = "Seed note";
            store.Sessions.Add(session);
            using var scene = Open(folder, HistoryPrefs(), seedJson: JournalFixtures.StoreJson(store));
            var ledger = scene.Ledger;
            EnterJournal(scene.Win);

            string tmp = ledger.FilePath + ".tmp";
            Directory.CreateDirectory(tmp); // A directory at the tmp path makes File.WriteAllText fail.
            blocker = new DirectoryInfo(tmp);
            string diskBefore = File.Exists(ledger.FilePath) ? File.ReadAllText(ledger.FilePath) : "";
            var problems = new List<string>();

            Find<TextBox>(scene.Win, "JournalNote").Text = "blocked note";
            Click(scene.Win, "JournalSaveNote");
            Tick(scene.Win);
            string noteStatus = Find<TextBlock>(scene.Win, "JournalNoteStatus").Text;
            if (!ReportsFailure(noteStatus) || ReportsSuccess(noteStatus, "saved locally"))
                problems.Add("note save reported success while the ledger write failed: '" + noteStatus + "'");
            if (diskBefore != "" && File.ReadAllText(ledger.FilePath).Contains("blocked note", StringComparison.Ordinal))
                problems.Add("the blocked note reached the ledger file");
            Console.WriteLine("save-failure note: status='{0}' inMemoryRetained={1}", noteStatus, ledger.Store.Sessions.Single().Notes == "blocked note");

            Directory.Delete(tmp, true);
            blocker = null;
            Find<TextBox>(scene.Win, "JournalNote").Text = "recovered note";
            Click(scene.Win, "JournalSaveNote");
            Tick(scene.Win);
            string recovered = Find<TextBlock>(scene.Win, "JournalNoteStatus").Text;
            if (!ReportsSuccess(recovered, "saved locally"))
                problems.Add("note save did not recover after the write blocker was removed: '" + recovered + "'");

            Directory.CreateDirectory(tmp);
            blocker = new DirectoryInfo(tmp);

            Find<TextBox>(scene.Win, "JournalAddItem").Text = "Blocked Ring";
            Find<TextBox>(scene.Win, "JournalAddAmount").Text = "2";
            Find<TextBox>(scene.Win, "JournalAddCurrency").Text = "Divine Orb";
            Click(scene.Win, "JournalAddButton");
            Tick(scene.Win);
            string addStatus = Find<TextBlock>(scene.Win, "JournalAddStatus").Text;
            if (!ReportsFailure(addStatus) || ReportsSuccess(addStatus, "saved locally"))
                problems.Add("manual trade reported success while the ledger write failed: '" + addStatus + "'");
            bool manualRetained = ledger.Store.Sessions.SelectMany(s => s.Trades).Any(t => t.Item == "Blocked Ring");
            string diskAfterAdd = File.Exists(ledger.FilePath) ? File.ReadAllText(ledger.FilePath) : "";
            if (diskAfterAdd.Contains("Blocked Ring", StringComparison.Ordinal))
                problems.Add("the blocked manual trade reached the ledger file");
            Console.WriteLine("save-failure manual trade: status='{0}' inMemoryRetained={1}", addStatus, manualRetained);

            Click(scene.Win, "JournalEndSession");
            Tick(scene.Win);
            Click(scene.Win, "JournalEndSession");
            Tick(scene.Win);
            string endStatus = Find<TextBlock>(scene.Win, "JournalSessionStatus").Text;
            if (!ReportsFailure(endStatus) || ReportsSuccess(endStatus, "session ended"))
                problems.Add("end session reported success while the ledger write failed: '" + endStatus + "'");
            Console.WriteLine("save-failure end: status='{0}' inMemoryClosed={1}", endStatus, ledger.Store.Sessions.Single().ClosedAt != null);

            if (problems.Count > 0) throw new Exception(string.Join("; ", problems));
        }
        finally
        {
            if (blocker != null) { try { Directory.Delete(blocker.FullName, true); } catch { } }
            Delete(folder);
        }
    }

    // ---------------------------------------------------------------- Lifecycle

    static void RestartAcrossApp()
    {
        var folder = TempFolder("Restart");
        try
        {
            string logPath = Path.Combine(folder, "Client.txt");
            File.WriteAllText(logPath, JournalFixtures.ClientSession(gracefulClose: false));
            string id;
            using (var first = Open(folder, HistoryPrefs(), logPath))
            {
                first.KeepFolder = true;
                SetBackfill(first.Ledger, JournalFixtures.SessionStart.AddMinutes(-1));
                ReadArea(first.Win);
                var ledger = first.Ledger;
                if (ledger.Store.Sessions.Count != 1)
                    throw new Exception("First window did not create exactly one session: " + ledger.Store.Sessions.Count);
                var session = ledger.Store.Sessions[0];
                if (session.ClosedAt != null) throw new Exception("A running Client.txt session was closed");
                if (session.ClientId != JournalFixtures.Pid.ToString())
                    throw new Exception("The session did not keep the game client id: " + session.ClientId);
                if (session.Maps.Count != 1) throw new Exception("First window recorded " + session.Maps.Count + " maps");
                if (session.Trades.Count != 1) throw new Exception("First window recorded " + session.Trades.Count + " trades");
                id = session.Id;
            }
            using (var second = Open(folder, HistoryPrefs(), logPath))
            {
                var ledger = second.Ledger;
                ReadArea(second.Win);
                if (ledger.Store.Sessions.Count != 1)
                    throw new Exception("Restart duplicated the open session: " + ledger.Store.Sessions.Count);
                var session = ledger.Store.Sessions[0];
                if (session.Id != id) throw new Exception("Restart created a different session id");
                if (session.ClosedAt != null) throw new Exception("Restart closed the still-running session");
                if (session.Maps.Count != 1 || session.Trades.Count != 1)
                    throw new Exception($"Restart duplicated rows: {session.Maps.Count} maps / {session.Trades.Count} trades");

                File.AppendAllText(logPath, JournalFixtures.GracefulCloseLine());
                File.SetLastWriteTimeUtc(logPath, DateTime.UtcNow.AddSeconds(1));
                ReadArea(second.Win);
                if (session.ClosedAt == null) throw new Exception("`Closing game gracefully` did not close the session");
                if (session.EndedReason != EndedReason.GameClosed)
                    throw new Exception("Graceful close used " + session.EndedReason + " instead of GameClosed");
                if (session.ClosedAt != JournalFixtures.CloseAt)
                    throw new Exception($"Session closed at {session.ClosedAt:O}, expected {JournalFixtures.CloseAt:O}");
                if (ledger.Store.Sessions.Count != 1 || session.Maps.Count != 1 || session.Trades.Count != 1)
                    throw new Exception("Graceful close duplicated sessions or rows");
                EnterJournal(second.Win);
                if (!Find<TextBlock>(second.Win, "JournalSessionHeadline").Text.Contains("No open session"))
                    throw new Exception("Journal did not show the ended session state after a restart");
                SelectTab(second.Win, 1);
                if (Find<StackPanel>(second.Win, "JournalHistoryRows").Children.Count != 1)
                    throw new Exception("History lost the closed session after a restart");
            }
        }
        finally { Delete(folder); }
    }

    /// Review finding: a manual sale attaches to a fallback session whose League is empty, while
    /// the History/Trades league filters initialized to the only saved league ("Standard"). The new
    /// row is then invisible without touching a filter. A manual entry must appear in both tabs.
    /// Dependency: W2/W3 fallback-league filter handling.
    static void EmptyLeagueManualSale()
    {
        var folder = TempFolder("EmptyLeague");
        try
        {
            using var scene = Open(folder, HistoryPrefs(), seedJson: JournalFixtures.LongStoreJson(1));
            var ledger = scene.Ledger;
            EnterJournal(scene.Win);
            SelectTab(scene.Win, 1);
            if (Find<StackPanel>(scene.Win, "JournalHistoryRows").Children.Count != 1)
                throw new Exception("The empty-league fixture did not start with one saved session");
            if (Convert.ToString(Find<ComboBox>(scene.Win, "JournalHistoryLeague").SelectedValue) != "Standard")
                throw new Exception("The History league filter did not initialize to the saved league");
            SelectTab(scene.Win, 2);
            if (Convert.ToString(Find<ComboBox>(scene.Win, "JournalTradeFilterLeague").SelectedValue) != "Standard")
                throw new Exception("The Trades league filter did not initialize to the saved league");

            Find<TextBox>(scene.Win, "JournalAddItem").Text = "Manual Empty League Ring";
            Find<TextBox>(scene.Win, "JournalAddAmount").Text = "2";
            Find<TextBox>(scene.Win, "JournalAddCurrency").Text = "Divine Orb";
            Click(scene.Win, "JournalAddButton");
            Tick(scene.Win);

            var manual = ledger.Store.Sessions.FirstOrDefault(s => s.Trades.Any(t => t.Item == "Manual Empty League Ring"));
            if (manual == null) throw new Exception("The manual sale did not reach the ledger");
            if (manual.League != "Standard")
                throw new Exception("The manual fallback did not inherit the latest non-empty league: '" + manual.League + "'");
            if (Convert.ToString(Find<ComboBox>(scene.Win, "JournalTradeFilterLeague").SelectedValue) != "")
                throw new Exception("The Trades league filter was not reset to All leagues after the manual add");
            if (!manual.Trades.Any(t => t.Item == "Manual Empty League Ring" && t.State == TradeState.Completed && t.Manual))
                throw new Exception("The manual sale was not stored as a completed manual row");

            var tradeTexts = Texts(Find<StackPanel>(scene.Win, "JournalTradeRows"));
            if (!tradeTexts.Any(t => t.Contains("Manual Empty League Ring")))
                throw new Exception("A manual sale in an empty-league fallback session is hidden by the Trade league filter: "
                    + string.Join(" | ", tradeTexts));

            SelectTab(scene.Win, 1);
            var rows = Find<StackPanel>(scene.Win, "JournalHistoryRows");
            if (rows.Children.Count != 2 || !Find<TextBlock>(scene.Win, "JournalHistoryStatus").Text.StartsWith("2 of 2 sessions"))
                throw new Exception("The manual session does not appear in History without changing the league filter: "
                    + Find<TextBlock>(scene.Win, "JournalHistoryStatus").Text);
        }
        finally { Delete(folder); }
    }

    /// Review finding: with history off, a stored session that is still marked open is presented as
    /// "This session · Open · detected from Client.txt" even when it is hours stale. Off means no
    /// live session exists, so the Session tab must fall back to last-saved/read-only and History
    /// must not label an idle stored row as open.
    /// Dependency: W3 render-state copy (history-off/stale open session).
    static void OffStaleOpenSession()
    {
        var folder = TempFolder("OffStale");
        try
        {
            var now = DateTime.Now;
            var store = new SessionStore { SchemaVersion = 2, UpdatedAt = now };
            var stale = JournalFixtures.Session(character: JournalFixtures.Character,
                started: now.AddHours(-4), lastSeen: now.AddHours(-3), maps: 1);
            if (stale.ClosedAt != null) throw new Exception("Stale-open fixture is not open");
            store.Sessions.Add(stale);
            WriteLedger(folder, JournalFixtures.StoreJson(store));
            var before = LedgerSnapshot(folder);

            using var scene = Open(folder, new Preferences { SaveSessionHistory = false });
            EnterJournal(scene.Win);
            string headline = Find<TextBlock>(scene.Win, "JournalSessionHeadline").Text;
            string state = Find<TextBlock>(scene.Win, "JournalSessionState").Text;
            if (headline.StartsWith("This session"))
                throw new Exception("History off with a stored open session still claims a live session: " + headline);
            if (!headline.StartsWith("Last saved") && !headline.Contains("read-only", StringComparison.OrdinalIgnoreCase))
                throw new Exception("History off did not present the stored session as last saved/read-only: " + headline);
            if (state.Contains("detected from Client.txt", StringComparison.OrdinalIgnoreCase))
                throw new Exception("History off labelled the stored open session as detected/live: " + state);
            if (!(state.Contains("off", StringComparison.OrdinalIgnoreCase)
                || state.Contains("read-only", StringComparison.OrdinalIgnoreCase)
                || state.Contains("Stored locally", StringComparison.OrdinalIgnoreCase)))
                throw new Exception("History off did not mark the stored session read-only/last saved: " + state);

            SelectTab(scene.Win, 1);
            var card = Texts(Find<StackPanel>(scene.Win, "JournalHistoryRows"));
            if (card.Any(t => t.Contains("· open", StringComparison.OrdinalIgnoreCase)))
                throw new Exception("History labelled a >2h-idle stored session as open: " + string.Join(" | ", card));
            LedgerUnchanged(folder, before, "Reading a stale open session with history off");
        }
        finally { Delete(folder); }
    }

    /// Review finding: a hand-edited ledger with a null `Character` and a map whose
    /// `DurationSeconds` is double.MaxValue crashes `Stats` (TimeSpan overflow) or the character
    /// filter (NullReference). The Journal must sanitize, ignore with a notice, or preserve a
    /// readable row; it must never throw out of a render.
    /// Dependency: W1 normalize/clamp in SessionLedger + W3 render guards.
    static void MalformedLedger()
    {
        var folder = TempFolder("Malformed");
        try
        {
            using var scene = Open(folder, HistoryPrefs(), seedJson: JournalFixtures.MalformedLedgerJson());
            var ledger = scene.Ledger;
            if (ledger.Store.Sessions.Count != 2)
                throw new Exception("Malformed ledger did not keep its two sessions");

            string stage = "Session";
            try
            {
                EnterJournal(scene.Win);
                stage = "History";
                SelectTab(scene.Win, 1);
                stage = "History character filter";
                Find<ComboBox>(scene.Win, "JournalHistoryFilter").SelectedValue = JournalFixtures.Character;
                Tick(scene.Win);
                stage = "Trades";
                SelectTab(scene.Win, 2);
                stage = "Progress";
                SelectTab(scene.Win, 3);
            }
            catch (Exception ex)
            {
                throw new Exception($"Malformed ledger (null Character / double.MaxValue duration) threw on the {stage} tab: "
                    + ex.GetType().Name + ": " + ex.Message);
            }

            SelectTab(scene.Win, 1);
            var banner = Find<Border>(scene.Win, "JournalBanner");
            string notice = Find<TextBlock>(scene.Win, "JournalBannerText").Text;
            var rows = Find<StackPanel>(scene.Win, "JournalHistoryRows");
            if (!(banner.IsVisible && notice.Trim() != "") && rows.Children.Count == 0)
                throw new Exception("Malformed ledger opened silently with no readable rows and no notice");
            var texts = Texts(rows);
            if (texts.Any(t => t.Contains("null", StringComparison.OrdinalIgnoreCase)
                || t.Contains("∞", StringComparison.Ordinal) || t.Contains("Infinity", StringComparison.OrdinalIgnoreCase)
                || t.Contains("NaN", StringComparison.OrdinalIgnoreCase)))
                throw new Exception("Malformed ledger rendered an unsanitized value: " + string.Join(" | ", texts));
            Console.WriteLine("malformed ledger: {0} history rows, notice '{1}'", rows.Children.Count, notice);
        }
        finally { Delete(folder); }
    }

    /// Review finding: with two pending detected whispers and one completed sale, the History card
    /// prints `3 whisper` (every incoming non-manual row) and never shows a completed count, so a
    /// detected whisper looks like a sale. The card must show detected and completed separately.
    /// Dependency: W3 History card copy/stats split.
    static void HistoryCompletedSplit()
    {
        var folder = TempFolder("CompletedSplit");
        try
        {
            using var scene = Open(folder, HistoryPrefs(), seedJson: JournalFixtures.TradeSplitHistoryJson());
            var session = scene.Ledger.Store.Sessions.Single();
            var stats = SessionLedger.Stats(session, DateTime.Now);
            if (stats.Whispers != 3 || stats.Completed != 1 || stats.Pending != 2 || stats.CompletedWhisper != 1)
                throw new Exception($"Trade-split fixture stats are wrong: {stats}");

            EnterJournal(scene.Win);
            SelectTab(scene.Win, 1);
            string text = string.Join(" ", Texts(Find<StackPanel>(scene.Win, "JournalHistoryRows")));
            bool completed = Regex.IsMatch(text, @"\b1\b[^·]{0,24}(completed|confirmed|sold|sale)", RegexOptions.IgnoreCase)
                || Regex.IsMatch(text, @"(completed|confirmed|sold|sale)[^·]{0,24}\b1\b", RegexOptions.IgnoreCase);
            if (!completed)
                throw new Exception("History card does not show the one completed sale separately: " + text);
            bool detected = Regex.IsMatch(text, @"\b3\b[^·]{0,24}(detected|whisper)", RegexOptions.IgnoreCase)
                || Regex.IsMatch(text, @"(detected|whisper)[^·]{0,24}\b3\b", RegexOptions.IgnoreCase);
            if (!detected)
                throw new Exception("History card does not show the three detected whispers separately: " + text);
            Console.WriteLine("history trade split: " + text);
        }
        finally { Delete(folder); }
    }

    static void CorruptRecovery()
    {
        var corrupt = JournalFixtures.CorruptFiles();
        var valid = JournalFixtures.LongStoreJson(1);
        string recoveredFolder = TempFolder("Recovered");
        string lostFolder = TempFolder("Lost");
        string markerFolder = TempFolder("Marker");
        string renderFolder = TempFolder("CorruptRender");
        try
        {
            string recoveredPath = LedgerPath(recoveredFolder);
            WriteLedger(recoveredFolder, corrupt.Ledger);
            File.WriteAllText(recoveredPath + ".bak", valid);
            var recovered = new SessionLedger(recoveredPath);
            recovered.Configure(true, new LedgerPolicy(), DateTime.Now.AddMinutes(-1));
            if (recovered.Store.Sessions.Count != 1)
                throw new Exception("A valid .bak beside a corrupt primary was not recovered");
            if (!recovered.LastNotice.Contains("recovered", StringComparison.OrdinalIgnoreCase))
                throw new Exception("Recovery did not surface a notice: " + recovered.LastNotice);
            if (!File.Exists(recoveredPath) || File.ReadAllText(recoveredPath) != valid)
                throw new Exception("Recovery did not restore the primary from the valid .bak");

            string markerPath = LedgerPath(markerFolder);
            Directory.CreateDirectory(Path.GetDirectoryName(markerPath)!);
            File.WriteAllText(markerPath, valid);
            File.WriteAllText(markerPath + ".cleared.json", corrupt.Marker);
            var marked = new SessionLedger(markerPath);
            marked.Configure(true, new LedgerPolicy(), DateTime.Now.AddMinutes(-1));
            if (marked.Store.Sessions.Count != 1)
                throw new Exception("A corrupt clear marker discarded the readable ledger");
            if (!marked.LastNotice.Contains("clear marker", StringComparison.OrdinalIgnoreCase))
                throw new Exception("A corrupt marker did not surface a notice: " + marked.LastNotice);
            if (!Directory.EnumerateFiles(Path.GetDirectoryName(markerPath)!, "ledger.json.cleared.json.corrupt-*").Any())
                throw new Exception("The corrupt clear marker was not preserved");

            string lostPath = LedgerPath(lostFolder);
            WriteLedger(lostFolder, corrupt.Ledger);
            File.WriteAllText(lostPath + ".bak", corrupt.Backup);
            var lost = new SessionLedger(lostPath);
            lost.Configure(true, new LedgerPolicy(), DateTime.Now.AddMinutes(-1));
            if (lost.Store.Sessions.Count != 0) throw new Exception("Both-corrupt load did not start empty");
            if (!lost.LastNotice.Contains("could not be read", StringComparison.OrdinalIgnoreCase))
                throw new Exception("Both-corrupt load did not surface the recovery notice: " + lost.LastNotice);
            var copies = Directory.EnumerateFiles(Path.GetDirectoryName(lostPath)!, "ledger.json.corrupt-*").ToList();
            if (copies.Count < 2 || !copies.Any(c => c.EndsWith(".bak", StringComparison.OrdinalIgnoreCase)))
                throw new Exception("Both corrupt files were not preserved beside the ledger: " + string.Join(", ", copies.Select(Path.GetFileName)));

            using var scene = Open(renderFolder, HistoryPrefs(), seedJson: corrupt.Ledger);
            EnterJournal(scene.Win);
            var banner = Find<Border>(scene.Win, "JournalBanner");
            var text = Find<TextBlock>(scene.Win, "JournalBannerText");
            if (!banner.IsVisible || !text.Text.Contains("could not be read") || !text.Text.Contains("copy was kept"))
                throw new Exception("Journal did not show the corrupt/recovery banner: " + text.Text);
            if (!Directory.EnumerateFiles(Path.Combine(renderFolder, "Sessions"), "ledger.json.corrupt-*").Any())
                throw new Exception("The Journal corrupt render did not preserve a recovery copy");
            Render(scene.Win, "journal-corrupt");
            Compact(scene.Win);
            if (Find<UniformGrid>(scene.Win, "JournalTabs").Columns != 2) throw new Exception("Journal tabs did not wrap at 360 px");
            if (!text.IsVisible || text.ActualHeight < 18) throw new Exception("Corrupt banner clipped at 360 px");
            Render(scene.Win, "journal-corrupt-compact");
        }
        finally
        {
            Delete(recoveredFolder); Delete(lostFolder); Delete(markerFolder); Delete(renderFolder);
        }
    }

    static void FutureSchemaReadOnly()
    {
        var folder = TempFolder("Future");
        try
        {
            string path = LedgerPath(folder);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JournalFixtures.FutureLedgerJson());
            var bytes = File.ReadAllBytes(path);
            var stamp = File.GetLastWriteTimeUtc(path);
            var before = LedgerSnapshot(folder);
            using var scene = Open(folder, HistoryPrefs());
            var ledger = scene.Ledger;
            if (!ledger.ReadOnly) throw new Exception("A schema-99 ledger was opened writable");
            if (ledger.Store.Sessions.Count != 1) throw new Exception("Future-schema readable rows were discarded");
            EnterJournal(scene.Win);
            var banner = Find<TextBlock>(scene.Win, "JournalBannerText");
            if (!banner.Text.Contains("read-only")) throw new Exception("Future schema banner is not read-only: " + banner.Text);
            SelectTab(scene.Win, 1);
            if (!Find<Button>(scene.Win, "JournalExport").IsEnabled) throw new Exception("Export was disabled with future data");
            if (Find<Button>(scene.Win, "JournalImport").IsEnabled) throw new Exception("Import stayed enabled on a read-only ledger");
            if (Find<Button>(scene.Win, "JournalClear").IsEnabled) throw new Exception("Clear stayed enabled on a read-only ledger");
            Find<ComboBox>(scene.Win, "JournalHistoryFilter").SelectedValue = JournalFixtures.Character;
            Tick(scene.Win);
            if (Find<Button>(scene.Win, "JournalClearCharacter").IsEnabled)
                throw new Exception("Clear character stayed enabled on a read-only ledger");
            SelectTab(scene.Win, 0);
            if (Find<TextBox>(scene.Win, "JournalNote").IsEnabled)
                throw new Exception("The note editor stayed enabled on a read-only ledger");

            if (ledger.ClearAll()) throw new Exception("ClearAll wrote a future-schema ledger");
            var import = ledger.Import(JournalFixtures.LongStoreJson(1), DateTime.Now);
            if (import.Ok) throw new Exception("Import replaced a future-schema ledger");
            if (!import.Message.Contains("newer Ember")) throw new Exception("Future import refusal is not explained: " + import.Message);
            if (ledger.SetNote(ledger.Store.Sessions[0].Id, "should not write", DateTime.Now))
                throw new Exception("SetNote wrote a read-only ledger");
            if (ledger.SetTradeState(ledger.Store.Sessions[0].Trades[0].Id, TradeState.Pending, DateTime.Now))
                throw new Exception("SetTradeState wrote a read-only ledger");
            LedgerUnchanged(folder, before, "Opening and exercising a read-only Journal");
            if (!File.ReadAllBytes(path).SequenceEqual(bytes) || File.GetLastWriteTimeUtc(path) != stamp)
                throw new Exception("The future-schema ledger bytes or timestamp changed");

            SelectTab(scene.Win, 1);
            Render(scene.Win, "journal-read-only");
            Compact(scene.Win);
            if (!banner.IsVisible || banner.ActualHeight < 18) throw new Exception("Read-only banner clipped at 360 px");
            Render(scene.Win, "journal-read-only-compact");
            LedgerUnchanged(folder, before, "Rendering the read-only Journal");
        }
        finally { Delete(folder); }
    }

    // ---------------------------------------------------------------- Privacy and clear

    static void PrivacyGate()
    {
        var folder = TempFolder("Privacy");
        try
        {
            string logPath = Path.Combine(folder, "Client.txt");
            File.WriteAllText(logPath, JournalFixtures.ClientSession(gracefulClose: false));
            using var scene = Open(folder, HistoryPrefs(), logPath, includeArea: false, includeCharacter: false);
            var ledger = scene.Ledger;
            if (ledger.Store.Sessions.Count != 1)
                throw new Exception("History on + both AI toggles off did not read Client.txt locally");
            SetBackfill(ledger, JournalFixtures.SessionStart.AddMinutes(-1));
            ReadArea(scene.Win);
            var session = ledger.Store.Sessions.Single();
            if (session.AreaLoads < 1 || session.LevelUps != 1 || session.Maps.Count != 1)
                throw new Exception($"Local history lost map/level activity: {session.AreaLoads}/{session.LevelUps}/{session.Maps.Count}");
            if (session.Trades.Count != 1)
                throw new Exception("Local history lost the whisper trade while AI toggles were off");

            var win = scene.Win;
            if (Find<TextBlock>(win, "Player").Text != "Character hidden")
                throw new Exception("AI character context is not hidden");
            if (Find<TextBlock>(win, "Zone").Text != "Area hidden")
                throw new Exception("AI area context is not hidden");
            var game = Field<GameLog>(win, "game");
            var profile = Field<Profile>(win, "profile");
            if (!profile.ShareBuild || !profile.Prefs.ShareTools)
                throw new Exception("The privacy fixture expected ShareBuild and ShareTools on by default");
            const string buildGoal = "private build goal sentinel";
            const string workbenchSentinel = "PRIVATE WORKBENCH SENTINEL";
            var hiddenRequest = Router.Messages(
                profile with { ShareBuild = false, Options = profile.Prefs with { ShareTools = false } },
                game.Area, "", [], "Journal privacy check", game.Latest,
                new BuildData(Goals: buildGoal), game, new { priceCheck = workbenchSentinel }).Last().content;
            foreach (var forbidden in new[] { JournalFixtures.MapZone, JournalFixtures.Character, JournalFixtures.ClassName, "Hideout", buildGoal, workbenchSentinel })
                if (hiddenRequest.Contains(forbidden))
                    throw new Exception("Router.Messages leaked '" + forbidden + "' while the AI toggles were off");
            var control = Router.Messages(
                profile with { IncludeArea = true, IncludeCharacter = true, ShareBuild = true, Options = profile.Prefs with { ShareTools = true } },
                game.Area, "", [], "Journal privacy check", game.Latest,
                new BuildData(Goals: buildGoal), game, new { priceCheck = workbenchSentinel }).Last().content;
            foreach (var expected in new[] { JournalFixtures.MapZone, JournalFixtures.Character, buildGoal, workbenchSentinel })
                if (!control.Contains(expected))
                    throw new Exception("The privacy negative check is not meaningful: enabled toggles did not carry '" + expected + "'");

            EnterJournal(win);
            if (!Find<TextBlock>(win, "JournalSessionHeadline").Text.StartsWith("This session"))
                throw new Exception("Journal did not show the locally recorded session");
            if (!Find<TextBlock>(win, "JournalSessionDetail").Text.Contains("Character hidden"))
                throw new Exception("Journal Session did not honour the hidden-character setting");
        }
        finally { Delete(folder); }
    }

    static void ClearNoReappear()
    {
        var folder = TempFolder("Clear");
        try
        {
            string logPath = Path.Combine(folder, "Client.txt");
            File.WriteAllText(logPath, JournalFixtures.ClientSession(gracefulClose: false));
            using var scene = Open(folder, HistoryPrefs(), logPath);
            var ledger = scene.Ledger;
            SetBackfill(ledger, JournalFixtures.SessionStart.AddMinutes(-1));
            ReadArea(scene.Win);
            var before = ledger.Store.Sessions.Single();
            if (before.Maps.Count != 1 || before.Trades.Count != 1)
                throw new Exception("The pre-clear fixture did not record its map and trade");
            EnterJournal(scene.Win);
            SelectTab(scene.Win, 1);
            if (Find<StackPanel>(scene.Win, "JournalHistoryRows").Children.Count != 1)
                throw new Exception("History did not show the pre-clear session");
            Click(scene.Win, "JournalClear");
            if (!Find<TextBlock>(scene.Win, "JournalHistoryActionStatus").Text.Contains("Click Clear all again"))
                throw new Exception("Clear did not ask for the second confirmation");
            Click(scene.Win, "JournalClear");
            Tick(scene.Win);
            if (ledger.Store.Sessions.Count != 0)
                throw new Exception("Clear left sessions in memory");
            if (File.Exists(ledger.FilePath) || File.Exists(ledger.FilePath + ".bak"))
                throw new Exception("Clear left ledger.json or ledger.json.bak behind");
            if (!File.Exists(ledger.ClearMarkerPath)) throw new Exception("Clear did not write its timestamp marker");
            string marker = File.ReadAllText(ledger.ClearMarkerPath);
            using (var document = JsonDocument.Parse(marker))
            {
                if (!document.RootElement.TryGetProperty("ClearedAt", out var clearedElement)
                    || clearedElement.ValueKind != JsonValueKind.String
                    || !DateTime.TryParse(clearedElement.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var cleared)
                    || Math.Abs((DateTime.Now - cleared).TotalMinutes) > 5)
                    throw new Exception("The clear marker does not carry a parseable, current ClearedAt timestamp: " + marker);
                if (document.RootElement.TryGetProperty("Characters", out _))
                    throw new Exception("Clear all left per-character history in the marker");
            }
            foreach (var forbidden in new[] { JournalFixtures.Character, JournalFixtures.Item, JournalFixtures.Seller, JournalFixtures.MapZone })
                if (marker.Contains(forbidden))
                    throw new Exception("The clear marker kept history content: " + forbidden);
            string sessionsFolder = Path.GetDirectoryName(ledger.FilePath)!;
            var leftovers = Directory.EnumerateFiles(sessionsFolder).Select(Path.GetFileName).ToList();
            if (leftovers.Count != 1 || leftovers[0] != Path.GetFileName(ledger.ClearMarkerPath))
                throw new Exception("Clear left more than the timestamp marker in Sessions: " + string.Join(", ", leftovers));

            File.WriteAllText(logPath, JournalFixtures.OldClientSession());
            File.SetLastWriteTimeUtc(logPath, DateTime.UtcNow.AddSeconds(1));
            ReadArea(scene.Win);
            if (ledger.Store.Sessions.Count != 0)
                throw new Exception("Old timestamped lines reappeared after Clear");

            var oldStart = DateTime.Now.AddDays(-2).Date.AddHours(4);
            File.WriteAllText(logPath, JournalFixtures.ClientSession(oldStart, gracefulClose: false));
            File.SetLastWriteTimeUtc(logPath, DateTime.UtcNow.AddSeconds(2));
            ReadArea(scene.Win);
            if (ledger.Store.Sessions.Count != 0)
                throw new Exception("An old running-log tail reappeared after Clear");
            if (File.Exists(ledger.FilePath) || File.Exists(ledger.FilePath + ".bak"))
                throw new Exception("Old log lines recreated ledger files after Clear");
            if (ledger.Store.Sessions.SelectMany(s => s.Maps).Any(m => m.Zone == JournalFixtures.MapZone))
                throw new Exception("An old map row reappeared after Clear");

            File.WriteAllText(logPath, JournalFixtures.FreshActivity());
            File.SetLastWriteTimeUtc(logPath, DateTime.UtcNow.AddSeconds(3));
            ReadArea(scene.Win);
            if (ledger.Store.Sessions.Count != 1)
                throw new Exception("A genuinely new log event was blocked by the clear marker");
            if (ledger.Store.Sessions[0].Trades.Count != 0 || ledger.Store.Sessions[0].Maps.Count != 0)
                throw new Exception("The fresh post-clear session inherited old rows");
        }
        finally { Delete(folder); }
    }

    /// Review finding: when the clear marker cannot be written, `ClearAll` has already deleted
    /// ledger.json/.bak and still reports failure only in the UI; on the next start the untouched
    /// Client.txt re-ingests the old session. A failed marker write must not let cleared rows come
    /// back, and the failure must be visible.
    /// Dependency: W1 clear ordering/rollback.
    static void ClearMarkerFailure()
    {
        var folder = TempFolder("ClearMarkerFail");
        DirectoryInfo markerBlocker = null;
        try
        {
            string logPath = Path.Combine(folder, "Client.txt");
            File.WriteAllText(logPath, JournalFixtures.OldClientSession());
            using var scene = Open(folder, HistoryPrefs(), logPath);
            var ledger = scene.Ledger;
            ReadArea(scene.Win);
            if (!ledger.Store.Sessions.SelectMany(s => s.Maps).Any(m => m.Zone == JournalFixtures.MapZone))
                throw new Exception("The old log did not seed a pre-clear session");

            EnterJournal(scene.Win);
            SelectTab(scene.Win, 1);
            // Blocking the final marker path fails whether the product writes it directly or moves
            // a temp file onto it; the ledger deletion is the behavior under test.
            Directory.CreateDirectory(ledger.ClearMarkerPath);
            markerBlocker = new DirectoryInfo(ledger.ClearMarkerPath);

            Click(scene.Win, "JournalClear");
            if (!Find<TextBlock>(scene.Win, "JournalHistoryActionStatus").Text.Contains("Click Clear all again"))
                throw new Exception("Clear did not ask for the second confirmation");
            Click(scene.Win, "JournalClear");
            Tick(scene.Win);
            string status = Find<TextBlock>(scene.Win, "JournalHistoryActionStatus").Text;
            if (!ReportsFailure(status) || status.Contains("history cleared", StringComparison.OrdinalIgnoreCase))
                throw new Exception("Clear did not report the failed clear marker: '" + status + "'");
            if (File.Exists(ledger.ClearMarkerPath))
                throw new Exception("The clear marker was written despite the forced marker failure");

            var afterClear = Signature(ledger);
            ReadArea(scene.Win);
            if (Signature(ledger) != afterClear)
                throw new Exception("Old log lines reappeared in the same window after a failed clear: "
                    + DescribeSignature(afterClear) + " -> " + DescribeSignature(Signature(ledger)));

            // Simulate the next launch: no marker means log events older than the clear must still
            // not be re-ingested (and a retained ledger must dedupe them).
            var restarted = new SessionLedger(ledger.FilePath);
            restarted.Configure(true, new LedgerPolicy(), DateTime.Now);
            restarted.Update(GameLog.Read(logPath), JournalFixtures.Character, "Standard", DateTime.Now);
            var afterRestart = Signature(restarted);
            if (afterRestart != afterClear)
                throw new Exception("A failed clear marker let old log lines reappear after a restart: "
                    + DescribeSignature(afterClear) + " -> " + DescribeSignature(afterRestart));
        }
        finally
        {
            if (markerBlocker != null) { try { Directory.Delete(markerBlocker.FullName, true); } catch { } }
            Delete(folder);
        }
    }

    // ---------------------------------------------------------------- Export / import

    static void SellerNameAudit()
    {
        var folder = TempFolder("SellerAudit");
        var longFolder = TempFolder("SellerAuditLong");
        try
        {
            string logPath = Path.Combine(folder, "Client.txt");
            File.WriteAllText(logPath, JournalFixtures.ClientSession());
            var log = GameLog.Read(logPath);
            string path = LedgerPath(folder);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var ledger = new SessionLedger(path);
            ledger.Configure(true, new LedgerPolicy(), JournalFixtures.SessionStart.AddMinutes(-1));
            if (!ledger.Update(log, JournalFixtures.Character, "Standard", JournalFixtures.CloseAt.AddMinutes(1)))
                throw new Exception("The seller-audit session did not ingest");
            var trade = ledger.Store.Sessions.SelectMany(s => s.Trades).Single();
            if (trade.Id != SessionLedger.KeyFor(log.Whispers[0].Id) || trade.Id.Length != 20)
                throw new Exception("The whisper id was not stored as the expected 20-char hash");
            ledger.SetTradeState(trade.Id, TradeState.Completed, JournalFixtures.CloseAt.AddMinutes(2));
            string export = ledger.Export(DateTime.Now);
            string stored = File.ReadAllText(path);
            var rawId = log.Whispers[0].Id;
            foreach (var forbidden in new[] { JournalFixtures.Seller, "Buyer", "Hi, I would like", "|From|", rawId, "POESESSID", "sk-or-" })
            {
                if (export.Contains(forbidden, StringComparison.OrdinalIgnoreCase))
                    throw new Exception("The Journal export leaked '" + forbidden + "'");
                if (stored.Contains(forbidden, StringComparison.OrdinalIgnoreCase))
                    throw new Exception("The ledger file leaked '" + forbidden + "'");
            }
            if (!export.Contains("EmberJournal") || !export.Contains(JournalFixtures.Item))
                throw new Exception("The export envelope or allowed item name is missing");

            string longPath = Path.Combine(longFolder, "Client.txt");
            File.WriteAllText(longPath, JournalFixtures.TailWindowClient());
            var longLog = GameLog.Read(longPath);
            if (longLog.Whispers.Count != 20 || longLog.Whispers[0].Player != "Seller100" || longLog.Whispers[^1].Player != "Seller119")
                throw new Exception("The tail-window fixture did not retain Seller100..Seller119");
            var longLedger = new SessionLedger(LedgerPath(longFolder));
            longLedger.Configure(true, new LedgerPolicy(), DateTime.Today.AddDays(-1).AddHours(5).AddMinutes(59));
            longLedger.Update(longLog, JournalFixtures.Character, "Standard", DateTime.Today.AddHours(-1));
            var longTrades = longLedger.Store.Sessions.SelectMany(s => s.Trades).ToList();
            if (longTrades.Count != 20)
                throw new Exception("The tail-window fixture should ingest exactly the last 20 whispers, saw " + longTrades.Count);
            var expectedItems = longLog.Whispers.Select(w => w.Item).Order(StringComparer.Ordinal).ToList();
            var actualItems = longTrades.Select(t => t.Item).Order(StringComparer.Ordinal).ToList();
            if (!actualItems.SequenceEqual(expectedItems))
                throw new Exception("The tail-window ledger did not ingest exactly the retained whisper items");
            string longExport = longLedger.Export(DateTime.Now);
            string longStored = File.ReadAllText(longLedger.FilePath);
            foreach (var forbidden in new[] { "Seller000", "Seller019", "Seller100", "Seller119", "Hi, I would like", "|From|" })
            {
                if (longExport.Contains(forbidden, StringComparison.OrdinalIgnoreCase))
                    throw new Exception("The long Journal export leaked a seller or raw whisper: " + forbidden);
                if (longStored.Contains(forbidden, StringComparison.OrdinalIgnoreCase))
                    throw new Exception("The long ledger file leaked a seller or raw whisper: " + forbidden);
            }
            foreach (var whisper in longLog.Whispers)
                foreach (var forbidden in new[] { whisper.Player, whisper.Id })
                {
                    if (longExport.Contains(forbidden, StringComparison.Ordinal))
                        throw new Exception("The long Journal export leaked a raw whisper id or seller: " + whisper.Player);
                    if (longStored.Contains(forbidden, StringComparison.Ordinal))
                        throw new Exception("The long ledger file leaked a raw whisper id or seller: " + whisper.Player);
                }
        }
        finally { Delete(folder); Delete(longFolder); }
    }

    static void ImportPreviewAndReplace()
    {
        var folder = TempFolder("Import");
        var renderFolder = TempFolder("ImportRender");
        try
        {
            string logPath = Path.Combine(folder, "Client.txt");
            File.WriteAllText(logPath, JournalFixtures.ClientSession());
            var log = GameLog.Read(logPath);
            string path = LedgerPath(folder);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var ledger = new SessionLedger(path);
            ledger.Configure(true, new LedgerPolicy(), JournalFixtures.SessionStart.AddMinutes(-1));
            if (!ledger.Update(log, JournalFixtures.Character, "Standard", JournalFixtures.CloseAt.AddMinutes(1)))
                throw new Exception("The import base session did not ingest");
            var before = LedgerSnapshot(folder);
            var export = JournalFixtures.ExportJson(JournalFixtures.LongStore(3), DateTime.Now);
            var preview = ledger.PreviewImport(export);
            if (!preview.Ok || preview.Sessions != 3 || preview.Trades != 3)
                throw new Exception("Import preview did not count the replacement: " + preview.Message);
            LedgerUnchanged(folder, before, "PreviewImport");
            var corrupt = JournalFixtures.CorruptFiles();
            foreach (var bad in new[] { "", corrupt.Ledger, corrupt.Backup, JournalFixtures.FutureLedgerJson() })
            {
                var refused = ledger.PreviewImport(bad);
                if (refused.Ok || refused.Message == "")
                    throw new Exception("A bad import was accepted or silent");
                LedgerUnchanged(folder, before, "A refused PreviewImport");
            }

            var previousBytes = before["ledger.json"];
            var result = ledger.Import(export, DateTime.Now);
            if (!result.Ok || ledger.Store.Sessions.Count != 3 || ledger.Store.Sessions.Sum(s => s.Trades.Count) != 3)
                throw new Exception("Import replace failed: " + result.Message);
            var backups = Directory.EnumerateFiles(Path.GetDirectoryName(path)!, "ledger.json.pre-import-*").ToList();
            if (backups.Count != 1) throw new Exception("Import did not create exactly one pre-import backup: " + backups.Count);
            if (!File.ReadAllBytes(backups[0]).SequenceEqual(previousBytes))
                throw new Exception("The pre-import backup does not hold the previous ledger");
            using (var document = JsonDocument.Parse(File.ReadAllText(path)))
                if (document.RootElement.GetProperty("SchemaVersion").GetInt32() != 2
                    || document.RootElement.GetProperty("Sessions").GetArrayLength() != 3)
                    throw new Exception("The imported file does not hold three schema-2 sessions");
            var reopened = new SessionLedger(path);
            reopened.Configure(true, new LedgerPolicy(), DateTime.Now.AddMinutes(-1));
            if (reopened.Store.Sessions.Count != 3) throw new Exception("The imported ledger did not reload");
            var afterImport = LedgerSnapshot(folder);
            var future = ledger.Import(JournalFixtures.FutureLedgerJson(), DateTime.Now);
            if (future.Ok || !future.Message.Contains("newer Ember"))
                throw new Exception("A future-schema import was not refused with an explanation");
            LedgerUnchanged(folder, afterImport, "A refused future import");

            using var scene = Open(renderFolder, HistoryPrefs(), seedJson: JournalFixtures.LongStoreJson(2));
            EnterJournal(scene.Win);
            SelectTab(scene.Win, 1);
            var refusedPreview = scene.Ledger.PreviewImport(JournalFixtures.FutureLedgerJson());
            if (refusedPreview.Ok) throw new Exception("The import-error render fixture was accepted");
            var renderBefore = LedgerSnapshot(renderFolder);
            var status = Find<TextBlock>(scene.Win, "JournalHistoryActionStatus");
            status.Text = "Import refused: " + refusedPreview.Message;
            Tick(scene.Win);
            if (!status.IsVisible || !status.Text.Contains("newer Ember")) throw new Exception("Import error status was not shown");
            Render(scene.Win, "journal-import-error");
            Compact(scene.Win);
            status.BringIntoView();
            Tick(scene.Win);
            if (status.ActualHeight < 18) throw new Exception("Import error status clipped at 360 px");
            Render(scene.Win, "journal-import-error-compact");
            LedgerUnchanged(renderFolder, renderBefore, "Showing an import error");
        }
        finally { Delete(folder); Delete(renderFolder); }
    }

    // ---------------------------------------------------------------- Scale and off states

    static void LargeStorePaging()
    {
        var folder = TempFolder("Large");
        try
        {
            using var scene = Open(folder, HistoryPrefs(), seedJson: JournalFixtures.LongStoreJson(120));
            var ledger = scene.Ledger;
            EnterJournal(scene.Win);
            SelectTab(scene.Win, 1);
            var rows = Find<StackPanel>(scene.Win, "JournalHistoryRows");
            if (rows.Children.Count != 100) throw new Exception("History did not page at 100: " + rows.Children.Count);
            if (!Find<TextBlock>(scene.Win, "JournalHistoryStatus").Text.StartsWith("100 of 120"))
                throw new Exception("History paging status: " + Find<TextBlock>(scene.Win, "JournalHistoryStatus").Text);
            if (Find<Button>(scene.Win, "JournalLoadOlder").Visibility != Visibility.Visible)
                throw new Exception("History Load older is not offered for 120 sessions");
            Click(scene.Win, "JournalLoadOlder");
            if (rows.Children.Count != 120) throw new Exception("Load older did not reach all 120 sessions");
            if (Find<Button>(scene.Win, "JournalLoadOlder").Visibility == Visibility.Visible)
                throw new Exception("Load older stayed visible at the end");

            var watch = Stopwatch.StartNew();
            var summary = SessionLedger.Summarize(ledger.Store.Sessions, DateTime.Now);
            watch.Stop();
            if (watch.Elapsed > TimeSpan.FromSeconds(2))
                throw new Exception("Aggregation over 120 sessions took " + watch.Elapsed.TotalMilliseconds.ToString("0") + " ms");
            var allTrades = ledger.Store.Sessions.SelectMany(s => s.Trades).ToList();
            if (allTrades.Count != 120 || allTrades.Count(t => t.State == TradeState.Completed) != 75
                || allTrades.Count(t => t.State == TradeState.Pending) != 30
                || allTrades.Count(t => t.State == TradeState.Cancelled) != 15
                || allTrades.Count(t => t.Incoming) != 105 || allTrades.Count(t => !t.Incoming) != 15
                || allTrades.Count(t => t.Manual) != 6 || allTrades.Count(t => t.UserEdited) != 18
                || allTrades.Count(t => t.ActualAmount != null) != 15)
                throw new Exception($"LongStore trade mix is not the recorded 120/75/30/15 split: {allTrades.Count} trades");
            if (summary.Sessions != 120 || summary.Maps != 120
                || summary.Whispers != 99 || summary.CompletedWhisper != 54 || summary.CompletedManual != 6
                || summary.Purchases != 15 || summary.Pending != 30 || summary.Cancelled != 15
                || summary.Evaluations != 40 || summary.DistinctItems != 40
                || summary.CampaignDone != 2 || summary.AtlasDone != 2
                || summary.BuildGoalsDone != 0 || summary.BuildGoalsTotal != 5
                || summary.PricedCompleted != 18)
                throw new Exception("Summary did not aggregate the mixed fixture counts: " + summary);
            if (!Find<TextBlock>(scene.Win, "JournalHistoryHeadline").Text.Contains("120 sessions"))
                throw new Exception("History headline did not count 120 sessions: " + Find<TextBlock>(scene.Win, "JournalHistoryHeadline").Text);

            SelectTab(scene.Win, 2);
            var trades = Find<StackPanel>(scene.Win, "JournalTradeRows");
            if (trades.Children.Count != 100) throw new Exception("Trades did not page at 100: " + trades.Children.Count);
            if (!Find<TextBlock>(scene.Win, "JournalTradeStatus").Text.StartsWith("100 of 120 trades"))
                throw new Exception("Trade paging status: " + Find<TextBlock>(scene.Win, "JournalTradeStatus").Text);
            Click(scene.Win, "JournalTradeLoadMore");
            if (trades.Children.Count != 120) throw new Exception("Load more did not reach all 120 trades");
            if (Find<Button>(scene.Win, "JournalTradeLoadMore").Visibility == Visibility.Visible)
                throw new Exception("Load more stayed visible at the end");
            Console.WriteLine("paging: 120 sessions/trades in {0:0} ms, summary {1}", watch.Elapsed.TotalMilliseconds, summary.Sessions);
        }
        finally { Delete(folder); }
    }

    static void OffWithDataReadOnly()
    {
        var folder = TempFolder("OffWithData");
        try
        {
            WriteLedger(folder, JournalFixtures.LongStoreJson(5));
            var before = LedgerSnapshot(folder);
            using var scene = Open(folder, new Preferences { SaveSessionHistory = false });
            var ledger = scene.Ledger;
            EnterJournal(scene.Win);
            SelectTab(scene.Win, 1);
            var banner = Find<Border>(scene.Win, "JournalBanner");
            var bannerText = Find<TextBlock>(scene.Win, "JournalBannerText");
            if (!banner.IsVisible || !bannerText.Text.Contains("Session history is off") || !bannerText.Text.Contains("read-only"))
                throw new Exception("Off-with-data banner is missing: " + bannerText.Text);
            if (Find<StackPanel>(scene.Win, "JournalHistoryRows").Children.Count != 5)
                throw new Exception("Off-with-data history hid its stored rows");
            if (!Find<Button>(scene.Win, "JournalExport").IsEnabled)
                throw new Exception("Export became unreachable with history off");
            if (!Find<Button>(scene.Win, "JournalClear").IsEnabled)
                throw new Exception("Clear became unreachable with history off");
            if (Find<Button>(scene.Win, "JournalImport").IsEnabled)
                throw new Exception("Import stayed enabled with history off");
            if (!Find<TextBlock>(scene.Win, "JournalHistoryStatus").Text.Contains("read-only"))
                throw new Exception("Off-with-data status is not marked read-only");
            LedgerUnchanged(folder, before, "Reading off-with-data history");
            Render(scene.Win, "journal-off-with-data");
            Compact(scene.Win);
            if (!Find<Button>(scene.Win, "JournalExport").IsEnabled || !Find<Button>(scene.Win, "JournalClear").IsEnabled)
                throw new Exception("Export/Clear became unreachable at 360 px");
            if (Find<UniformGrid>(scene.Win, "JournalTabs").Columns != 2)
                throw new Exception("Journal tabs did not wrap at 360 px");
            if (!bannerText.IsVisible || bannerText.ActualHeight < 18)
                throw new Exception("Off-with-data banner clipped at 360 px");
            Render(scene.Win, "journal-off-with-data-compact");
            LedgerUnchanged(folder, before, "Rendering off-with-data at 360 px");
            if (ledger.ReadOnly) throw new Exception("History-off reading should stay writable for a later enable");
            if (File.Exists(ledger.FilePath + ".bak")) throw new Exception("Reading history off created ledger.json.bak");
        }
        finally { Delete(folder); }
    }

    // ---------------------------------------------------------------- Keyboard and evaluations

    /// Review finding: the only shortcut coverage called `RailIndex` and clicked the rail item, so a
    /// broken `PreviewKeyDown` wiring would pass. This sends a real Ctrl+8 through Win32 input to the
    /// foreground overlay and requires the keyboard path to open the Journal.
    /// Dependency: interactive desktop with foreground activation; the product path is verified, not
    /// `RailIndex` in isolation.
    static void RealCtrl8()
    {
        var folder = TempFolder("Ctrl8");
        try
        {
            using var scene = Open(folder, HistoryPrefs() with { Onboarded = true }, activated: true);
            var win = scene.Win;
            if (Find<FrameworkElement>(win, "Continuity").Visibility == Visibility.Visible)
                throw new Exception("The Ctrl+8 fixture started with the Journal already open");
            Key seenKey = Key.None;
            ModifierKeys seenModifiers = ModifierKeys.None;
            win.PreviewKeyDown += (_, e) => { seenKey = e.Key; seenModifiers = Keyboard.Modifiers; };

            nint handle = new System.Windows.Interop.WindowInteropHelper(win).Handle;
            for (int n = 0; n < 80 && Keyboard.Modifiers != ModifierKeys.None; n++) Thread.Sleep(25);
            if (Keyboard.Modifiers != ModifierKeys.None)
                throw new Exception("Could not release keyboard modifiers before the real Ctrl+8 event: " + Keyboard.Modifiers);

            win.Activate();
            win.Focus();
            Find<TextBox>(win, "Input").Focus();
            Keyboard.Focus(Find<TextBox>(win, "Input"));
            Tick(win);
            SetForegroundWindow(handle);
            Tick(win);
            if (GetForegroundWindow() != handle)
            {
                win.WindowState = WindowState.Minimized;
                win.WindowState = WindowState.Normal;
                win.Activate();
                SetForegroundWindow(handle);
                Tick(win);
            }
            bool foregroundBefore = GetForegroundWindow() == handle;
            if (!foregroundBefore)
                throw new Exception("The real Ctrl+8 check could not foreground the Journal window (interactive desktop required)");
            if (Keyboard.FocusedElement == null)
                throw new Exception("The real Ctrl+8 check could not give the Journal keyboard focus");

            System.Windows.Forms.SendKeys.SendWait("^8");
            for (int n = 0; n < 80 && Find<FrameworkElement>(win, "Continuity").Visibility != Visibility.Visible; n++)
            {
                Thread.Sleep(25);
                Tick(win);
            }
            for (int n = 0; n < 80 && Keyboard.Modifiers != ModifierKeys.None; n++) Thread.Sleep(25);

            if (Find<FrameworkElement>(win, "Continuity").Visibility != Visibility.Visible)
                throw new Exception("A real Ctrl+8 key event did not open the Journal (last key=" + seenKey
                    + ", modifiers=" + seenModifiers + ", focused=" + (Keyboard.FocusedElement?.GetType().Name ?? "none")
                    + ", foregroundBefore=" + foregroundBefore + ", foregroundAfter=" + (GetForegroundWindow() == handle) + ")");
            if (Find<FrameworkElement>(win, "Chat").Visibility != Visibility.Collapsed)
                throw new Exception("A real Ctrl+8 key event left Chat visible");
            if (Find<Button>(win, "NavContinuity").Tag as string != "on")
                throw new Exception("A real Ctrl+8 key event did not mark the Journal rail item active");
            if (Find<Button>(win, "JournalTab0") is not { Tag: "on" })
                throw new Exception("A real Ctrl+8 key event did not select the Session tab");
            Console.WriteLine("ctrl+8: real key event opened the Journal");
        }
        finally { Delete(folder); }
    }

    /// Review contract check: v1 shows evaluation counts, not recent evaluation rows. The design
    /// (`docs/superpowers/specs/...-journal-design.md`, Session tab) specifies
    /// `This session: ... · N items evaluated`; the History card carries the same count. A row
    /// browser is deferred. If v1 later ships rows, keep these counts and add a row assertion.
    static void EvaluationCountsOnly()
    {
        var folder = TempFolder("Evaluation");
        try
        {
            var store = new SessionStore { SchemaVersion = 2, UpdatedAt = DateTime.Now };
            var session = JournalFixtures.Session(maps: 1);
            session.Evaluations.Add(new LedgerEvaluation { Id = "eval-a", At = DateTime.Now.AddMinutes(-20), Kind = EvaluationKind.PriceCheck, Item = "Evaluated Ring", Result = "2 divine median" });
            session.Evaluations.Add(new LedgerEvaluation { Id = "eval-b", At = DateTime.Now.AddMinutes(-15), Kind = EvaluationKind.Compare, Item = "Evaluated Ring", Result = "upgrade" });
            session.Evaluations.Add(new LedgerEvaluation { Id = "eval-c", At = DateTime.Now.AddMinutes(-10), Kind = EvaluationKind.PriceCheck, Item = "Evaluated Amulet", Result = "no listings" });
            store.Sessions.Add(session);
            using var scene = Open(folder, HistoryPrefs(), seedJson: JournalFixtures.StoreJson(store));

            var stats = SessionLedger.Stats(scene.Ledger.Store.Sessions.Single(), DateTime.Now);
            if (stats.Evaluations != 3 || stats.DistinctItems != 2)
                throw new Exception($"Evaluation fixture stats are wrong: {stats}");
            EnterJournal(scene.Win);
            string headline = Find<TextBlock>(scene.Win, "JournalSessionHeadline").Text;
            if (!headline.Contains("3 items evaluated"))
                throw new Exception("Session headline lost the v1 evaluation count: " + headline);
            SelectTab(scene.Win, 1);
            string text = string.Join(" | ", Texts(Find<StackPanel>(scene.Win, "JournalHistoryRows")));
            if (!text.Contains("3 evaluated"))
                throw new Exception("History card lost the v1 evaluation count: " + text);
            Console.WriteLine("evaluations: counts-only v1 contract (3 rows, 2 distinct items); recent-row browser deferred");
        }
        finally { Delete(folder); }
    }

    // ---------------------------------------------------------------- Renders

    static void CompactStateRenders()
    {
        var emptyFolder = TempFolder("EmptyCompact");
        try
        {
            using var scene = Open(emptyFolder, HistoryPrefs());
            EnterJournal(scene.Win);
            if (!Find<TextBlock>(scene.Win, "JournalSessionHeadline").Text.Contains("No open session"))
                throw new Exception("The empty state did not show a missing open session: " + Find<TextBlock>(scene.Win, "JournalSessionHeadline").Text);
            Render(scene.Win, "journal-empty");
            Compact(scene.Win);
            if (Find<UniformGrid>(scene.Win, "JournalTabs").Columns != 2)
                throw new Exception("Empty state tabs did not wrap at 360 px");
            Render(scene.Win, "journal-empty-compact");
        }
        finally { Delete(emptyFolder); }

        var offFolder = TempFolder("OffCompact");
        try
        {
            using var scene = Open(offFolder, new Preferences { SaveSessionHistory = false });
            EnterJournal(scene.Win);
            var banner = Find<Border>(scene.Win, "JournalBanner");
            if (!banner.IsVisible || !Find<TextBlock>(scene.Win, "JournalBannerText").Text.Contains("Session history is off"))
                throw new Exception("The off state banner is missing at 360 px");
            if (Find<Button>(scene.Win, "JournalEndSession").IsEnabled)
                throw new Exception("The off state offered End session");
            Render(scene.Win, "journal-off");
            Compact(scene.Win);
            if (Find<UniformGrid>(scene.Win, "JournalTabs").Columns != 2)
                throw new Exception("Off state tabs did not wrap at 360 px");
            if (File.Exists(scene.Ledger.FilePath))
                throw new Exception("Opening the compact off state wrote a ledger");
            Render(scene.Win, "journal-off-compact");
        }
        finally { Delete(offFolder); }
    }

    /// Review finding: `Renders` depended on `JournalUiCheck` having run first (the 440 px Session,
    /// History, Trades and Progress renders were produced only there). This check creates those
    /// four states and their 360 px variants from this suite, so `Renders` is self-sufficient.
    static void PrimaryStateRenders()
    {
        var now = DateTime.Now;

        bool sessionWide = NeedsRender("journal-session", 440);
        bool sessionCompact = NeedsRender("journal-session-compact", 360);
        if (sessionWide || sessionCompact)
        {
            var sessionFolder = TempFolder("RenderSession");
            try
            {
                var store = new SessionStore { SchemaVersion = 2, UpdatedAt = now };
                var session = JournalFixtures.Session(started: now.AddHours(-2), lastSeen: now.AddMinutes(-1), maps: 6);
                for (int i = 0; i < 4; i++)
                    session.Trades.Add(RenderTrade("session-trade-" + i, now.AddMinutes(-20 + i), incoming: true, TradeState.Completed));
                for (int i = 0; i < 3; i++)
                    session.Evaluations.Add(new LedgerEvaluation { Id = "session-eval-" + i, At = now.AddMinutes(-10 + i), Kind = EvaluationKind.PriceCheck, Item = "Evaluated Ring " + i });
                session.CampaignDone = ["a1-beira", "a1-crowbell"];
                session.AtlasDone = ["Pinnacle bosses|The Arbiter of Ash", "Atlas mechanics|Waystones"];
                session.BuildGoalsDone = 3; session.BuildGoalsTotal = 7;
                store.Sessions.Add(session);
                using var scene = Open(sessionFolder, HistoryPrefs(), seedJson: JournalFixtures.StoreJson(store));
                EnterJournal(scene.Win);
                if (sessionWide) Render(scene.Win, "journal-session");
                if (sessionCompact)
                {
                    Compact(scene.Win);
                    if (Find<UniformGrid>(scene.Win, "JournalTabs").Columns != 2)
                        throw new Exception("Session tabs did not wrap at 360 px");
                    Render(scene.Win, "journal-session-compact");
                }
            }
            finally { Delete(sessionFolder); }
        }

        bool historyWide = NeedsRender("journal-history", 440);
        bool historyCompact = NeedsRender("journal-history-compact", 360);
        if (historyWide || historyCompact)
        {
            var historyFolder = TempFolder("RenderHistory");
            try
            {
                var store = new SessionStore { SchemaVersion = 2, UpdatedAt = now };
                for (int i = 0; i < 8; i++)
                {
                    var session = JournalFixtures.Session(i % 2 == 0 ? JournalFixtures.Character : JournalFixtures.Mira,
                        started: now.AddHours(-i * 4 - 4), lastSeen: now.AddHours(-i * 4 - 1), closed: now.AddHours(-i * 4 - 1), maps: 2 + i % 3);
                    session.Trades.Add(RenderTrade("history-trade-" + i, session.StartedAt.AddMinutes(20), incoming: true, TradeState.Completed));
                    for (int e = 0; e < i % 2; e++)
                        session.Evaluations.Add(new LedgerEvaluation { Id = "history-eval-" + i + "-" + e, At = session.StartedAt.AddMinutes(30 + e), Kind = EvaluationKind.PriceCheck, Item = "Evaluated " + i + "-" + e });
                    session.CampaignDone = ["a1-beira", "a1-crowbell"];
                    session.AtlasDone = ["Atlas mechanics|Waystones"];
                    session.BuildGoalsDone = 2; session.BuildGoalsTotal = 5;
                    store.Sessions.Add(session);
                }
                using var scene = Open(historyFolder, HistoryPrefs(), seedJson: JournalFixtures.StoreJson(store));
                EnterJournal(scene.Win);
                SelectTab(scene.Win, 1);
                if (historyWide) Render(scene.Win, "journal-history");
                if (historyCompact)
                {
                    Compact(scene.Win);
                    Render(scene.Win, "journal-history-compact");
                }
            }
            finally { Delete(historyFolder); }
        }

        bool tradesWide = NeedsRender("journal-trades", 440);
        bool tradesCompact = NeedsRender("journal-trades-compact", 360);
        if (tradesWide || tradesCompact)
        {
            var tradesFolder = TempFolder("RenderTrades");
            try
            {
                var store = new SessionStore { SchemaVersion = 2, UpdatedAt = now };
                var session = JournalFixtures.Session(started: now.AddHours(-2), lastSeen: now.AddMinutes(-1), maps: 3);
                for (int i = 0; i < 6; i++)
                    session.Trades.Add(RenderTrade("render-trade-" + i, now.AddMinutes(-i - 5), incoming: i % 2 == 0,
                        (i % 3) switch { 1 => TradeState.Completed, 2 => TradeState.Cancelled, _ => TradeState.Pending }));
                session.Trades.Add(new LedgerTrade
                {
                    Id = "render-long", At = now.AddMinutes(-3), Incoming = true,
                    Item = "A Very Long Item Name That Should Wrap Safely On Compact Widths",
                    Amount = 123.45m, Currency = "Exalted Orb", ActualAmount = 1234.56m, ActualCurrency = "Divine Orb",
                    State = TradeState.Completed, PriceSource = LedgerPriceSource.UserEdited, UserEdited = true
                });
                store.Sessions.Add(session);
                using var scene = Open(tradesFolder, HistoryPrefs(), seedJson: JournalFixtures.StoreJson(store));
                EnterJournal(scene.Win);
                SelectTab(scene.Win, 2);
                if (tradesWide) Render(scene.Win, "journal-trades");
                if (tradesCompact)
                {
                    Compact(scene.Win);
                    Render(scene.Win, "journal-trades-compact");
                }
            }
            finally { Delete(tradesFolder); }
        }

        bool progressWide = NeedsRender("journal-progress", 440);
        bool progressCompact = NeedsRender("journal-progress-compact", 360);
        if (progressWide || progressCompact)
        {
            var progressFolder = TempFolder("RenderProgress");
            try
            {
                var store = new SessionStore { SchemaVersion = 2, UpdatedAt = now };
                var older = JournalFixtures.Session(started: now.AddHours(-8), lastSeen: now.AddHours(-7), closed: now.AddHours(-7), maps: 2);
                older.CampaignDone = ["a1-beira"]; older.AtlasDone = ["Atlas mechanics|Waystones"];
                older.BuildGoalsDone = 1; older.BuildGoalsTotal = 5;
                var newer = JournalFixtures.Session(started: now.AddHours(-2), lastSeen: now.AddMinutes(-1), maps: 4);
                newer.CampaignDone = ["a1-beira", "a1-crowbell", "a1-king"];
                newer.AtlasDone = ["Atlas mechanics|Waystones", "Pinnacle bosses|The Arbiter of Ash"];
                newer.BuildGoalsDone = 2; newer.BuildGoalsTotal = 5;
                store.Sessions.Add(older); store.Sessions.Add(newer);
                using var scene = Open(progressFolder, HistoryPrefs(), seedJson: JournalFixtures.StoreJson(store));
                EnterJournal(scene.Win);
                SelectTab(scene.Win, 3);
                if (progressWide) Render(scene.Win, "journal-progress");
                if (progressCompact)
                {
                    Compact(scene.Win);
                    Render(scene.Win, "journal-progress-compact");
                }
            }
            finally { Delete(progressFolder); }
        }
    }

    /// True when a required render is absent, stale, or the wrong width, so the QA suite recreates
    /// it even when the preceding UI runner did not produce it.
    static bool NeedsRender(string name, int width)
    {
        string file = Path.Combine("obj", name + ".png");
        if (!File.Exists(file)) return true;
        if (File.GetLastWriteTimeUtc(file) < runStartedUtc.AddMinutes(-2)) return true;
        try { return InspectPng(file).Width != width; }
        catch { return true; }
    }

    static LedgerTrade RenderTrade(string id, DateTime at, bool incoming, TradeState state) => new()
    {
        Id = id,
        At = at,
        Incoming = incoming,
        Item = incoming ? "Saved Ring " + id : "Bought Ring " + id,
        Amount = 1 + id.Length % 5,
        Currency = incoming ? "Exalted Orb" : "Divine Orb",
        State = state,
        PriceSource = LedgerPriceSource.ListedWhisper,
        UpdatedAt = at.AddMinutes(1)
    };

    /// Renders no longer depend on the preceding `JournalUiCheck` runner: every required state is
    /// produced by this suite (primary tabs here, empty/off in CompactStateRenders, failure states in
    /// their checks). A missing or stale file is a real failure.
    static void Renders()
    {
        var missing = new List<string>();
        foreach (var (name, width) in RequiredRenders)
        {
            string file = Path.Combine("obj", name + ".png");
            if (!File.Exists(file)) { missing.Add(name); continue; }
            if (File.GetLastWriteTimeUtc(file) < runStartedUtc.AddMinutes(-2))
                throw new Exception("Render is stale, not produced by this run: " + name);
            var image = InspectPng(file);
            if (image.Width != width)
                throw new Exception($"{name} rendered at {image.Width}px, expected {width}px");
            if (image.Height < 400) throw new Exception($"{name} is only {image.Height}px tall");
            if (image.Colors < 8) throw new Exception($"{name} looks blank ({image.Colors} sampled colors)");
        }
        if (missing.Count > 0) throw new Exception("Missing Journal renders: " + string.Join(", ", missing));

        foreach (var file in Directory.EnumerateFiles("obj", "journal-*.png"))
        {
            var image = InspectPng(file);
            if (image.Width is not (440 or 360))
                throw new Exception(Path.GetFileName(file) + " has an unexpected width: " + image.Width);
            if (image.Height < 400 || image.Colors < 8)
                throw new Exception(Path.GetFileName(file) + " is blank or too short");
        }
        Console.WriteLine("renders: {0} journal PNGs present", Directory.EnumerateFiles("obj", "journal-*.png").Count());
    }

    static (int Width, int Height, int Colors) InspectPng(string file)
    {
        using var stream = File.OpenRead(file);
        var decoder = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var frame = decoder.Frames[0];
        var source = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        int width = source.PixelWidth, height = source.PixelHeight;
        int stride = width * 4;
        var pixels = new byte[stride * height];
        source.CopyPixels(pixels, stride, 0);
        var colors = new HashSet<int>();
        int step = Math.Max(1, width * height / 2000);
        for (int pixel = 0; pixel < width * height && colors.Count < 64; pixel += step)
        {
            int at = pixel * 4;
            colors.Add(pixels[at] | pixels[at + 1] << 8 | pixels[at + 2] << 16 | pixels[at + 3] << 24);
        }
        return (width, height, colors.Count);
    }

    // ---------------------------------------------------------------- Harness

    sealed class Scene : IDisposable
    {
        public MainWindow Win;
        public string Folder;
        public SessionLedger Ledger;
        public bool KeepFolder;
        bool deleted;
        public void Dispose()
        {
            CloseWindow(Win);
            if (KeepFolder || deleted) return;
            deleted = true;
            Delete(Folder);
        }
    }

    static Scene Open(string folder, Preferences prefs, string log = null, string seedJson = null,
        bool includeArea = true, bool includeCharacter = true, string pinned = JournalFixtures.Character, bool activated = false)
    {
        Profile.StorageFolder = folder;
        if (seedJson != null)
        {
            string path = LedgerPath(folder);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, seedJson);
        }
        var profile = new Profile(Secret: "", Log: log ?? Path.Combine(folder, "no-client.txt"),
            IncludeArea: includeArea, IncludeCharacter: includeCharacter, Pinned: pinned, Options: prefs);
        var win = new MainWindow(profile, null, null)
        {
            RefreshModels = false,
            PersistBounds = false,
            Startup = new NoopStartupRegistration(),
            ShowActivated = activated,
            ShowInTaskbar = false,
            Left = activated ? 40 : -4000,
            Top = activated ? 40 : 0
        };
        win.Show();
        Tick(win);
        return new Scene { Win = win, Folder = folder, Ledger = Field<SessionLedger>(win, "ledger") };
    }

    static Preferences HistoryPrefs() => new() { SaveSessionHistory = true };

    static void SetBackfill(SessionLedger ledger, DateTime from)
    {
        // Simulate the ingest watermark a store would have if history had been enabled before the
        // fixture log events. A first enable intentionally never backfills the tail.
        ledger.Store.TradeIngestAfter = from;
        ledger.Store.EvaluationIngestAfter = from;
    }

    static void ReadArea(MainWindow win)
    {
        typeof(MainWindow).GetMethod("ReadArea", Private)!.Invoke(win, null);
        Tick(win);
    }

    static void EnterJournal(MainWindow win)
    {
        Click(win, "NavContinuity");
        Tick(win);
    }

    static void SelectTab(MainWindow win, int index)
    {
        Click(win, "JournalTab" + index);
        Tick(win);
    }

    static void Compact(MainWindow win)
    {
        var field = typeof(MainWindow).GetField("profile", Private)!;
        var profile = (Profile)field.GetValue(win)!;
        field.SetValue(win, profile with { Options = profile.Prefs with { Compact = true } });
        typeof(MainWindow).GetMethod("ApplyDisplay", Private)!.Invoke(win, null);
        Tick(win);
        if (win.Width != 360) throw new Exception("Compact width is not 360: " + win.Width);
    }

    static void CloseWindow(MainWindow win)
    {
        try
        {
            typeof(MainWindow).GetField("exiting", Private)?.SetValue(win, true);
            win.Close();
            win.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }
        catch { }
    }

    static void Tick(Window win) => win.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    static void Click(MainWindow win, string name) =>
        Find<Button>(win, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    static T Find<T>(MainWindow win, string name) where T : class =>
        win.FindName(name) as T ?? throw new Exception("Missing Journal control: " + name);

    static T Field<T>(MainWindow win, string name) where T : class =>
        (T)typeof(MainWindow).GetField(name, Private)!.GetValue(win)!;

    static IEnumerable<T> Visuals<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var deep in Visuals<T>(child)) yield return deep;
        }
    }

    static List<string> Texts(DependencyObject root) => Visuals<TextBlock>(root).Select(t => t.Text).ToList();

    static bool ReportsFailure(string text) =>
        new[] { "could not", "cannot", "can't", "failed", "not saved", "not be saved", "unable", "error" }
            .Any(token => text.Contains(token, StringComparison.OrdinalIgnoreCase));

    static bool ReportsSuccess(string text, params string[] tokens) =>
        tokens.Any(token => text.Contains(token, StringComparison.OrdinalIgnoreCase));

    static string DescribeSessions(SessionLedger ledger) =>
        "[" + string.Join(" | ", ledger.Store.Sessions.Select(s =>
            $"{s.Character}: maps={string.Join(",", s.Maps.Select(m => m.Zone))} trades={string.Join(",", s.Trades.Select(t => t.Item))}")) + "]";

    static (int Sessions, int Maps, int Trades, int OldMaps) Signature(SessionLedger ledger) => (
        ledger.Store.Sessions.Count,
        ledger.Store.Sessions.Sum(s => s.Maps.Count),
        ledger.Store.Sessions.Sum(s => s.Trades.Count),
        ledger.Store.Sessions.SelectMany(s => s.Maps).Count(m => m.Zone == JournalFixtures.MapZone));

    static string DescribeSignature((int Sessions, int Maps, int Trades, int OldMaps) value) =>
        $"sessions={value.Sessions} maps={value.Maps} trades={value.Trades} oldMaps={value.OldMaps}";

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetForegroundWindow(nint hwnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern nint GetForegroundWindow();

    static void Render(MainWindow win, string name)
    {
        Tick(win);
        win.UpdateLayout();
        Directory.CreateDirectory("obj");
        var bitmap = new RenderTargetBitmap((int)win.ActualWidth, (int)win.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(win);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(Path.Combine("obj", name + ".png"));
        encoder.Save(stream);
    }

    static string TempFolder(string name) =>
        Directory.CreateTempSubdirectory("EmberJournalQa-" + name + "-").FullName;

    static string LedgerPath(string folder) => Path.Combine(folder, "Sessions", "ledger.json");

    static void WriteLedger(string folder, string text)
    {
        string path = LedgerPath(folder);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    static Dictionary<string, byte[]> LedgerSnapshot(string folder)
    {
        var sessions = Path.Combine(folder, "Sessions");
        if (!Directory.Exists(sessions)) return new(StringComparer.OrdinalIgnoreCase);
        return Directory.EnumerateFiles(sessions)
            .ToDictionary(Path.GetFileName, File.ReadAllBytes, StringComparer.OrdinalIgnoreCase);
    }

    static void LedgerUnchanged(string folder, Dictionary<string, byte[]> before, string what)
    {
        var after = LedgerSnapshot(folder);
        if (after.Count != before.Count)
            throw new Exception(what + " added or removed ledger files: " + string.Join(", ", after.Keys.Except(before.Keys)));
        foreach (var (name, bytes) in before)
        {
            if (!after.TryGetValue(name, out var current))
                throw new Exception(what + " removed " + name);
            if (!current.SequenceEqual(bytes))
                throw new Exception(what + " rewrote " + name);
        }
    }

    static void Delete(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch { }
    }

    static void Check(string name, Action run)
    {
        try
        {
            run();
            Console.WriteLine("ok journal-qa " + name);
        }
        catch (Exception ex)
        {
            Failed.Add(name + " — " + ex.Message);
            Console.WriteLine("FAIL journal-qa " + name + " — " + ex.Message);
        }
    }
}
