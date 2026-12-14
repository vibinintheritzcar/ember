using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Ember;

/// TDD checks for the Journal panel (Continuity v1, W3): rail/shortcut, Session, History,
/// Trades, Progress and their off/read-only states, plus 440 px and 360 px renders.
/// Every check is a plain throw; a silent run means all checks passed.
static class JournalUiCheck
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly List<string> Blocked = [];
    static bool allowW1Stubs;

    // W1 fills the frozen SessionLedger.Continuity stubs in a separate worktree. Run(true) is
    // the temporary pre-W1 harness; Run() is strict and fails on any W1 dependency.
    static void W1Blocked(string name)
    {
        if (!allowW1Stubs) throw new Exception("W1 dependency in strict mode: " + name);
        Blocked.Add(name);
    }

    // W1 fills the frozen SessionLedger.Continuity stubs in a separate worktree. Until that
    // lands, checks that need those calls record a dependency instead of failing the panel.
    static class Ready
    {
        public static bool Stats, Note, Close, Edit, Manual, Delete, Export, Import, Clear;
        static readonly List<string> ProbeFolders = [];

        public static void Detect()
        {
            var now = DateTime.Now;
            var statsSession = new LedgerSession
            {
                Id = "stats-probe", Character = "Probe", StartedAt = now.AddHours(-1), LastSeenAt = now,
                LogSessionStart = now.AddHours(-1), BuildGoalsDone = 3, BuildGoalsTotal = 7
            };
            statsSession.Trades.Add(new LedgerTrade { Id = "stats-trade", At = now, Incoming = true, Item = "Probe", Amount = 1, Currency = "Exalted Orb", State = TradeState.Pending });
            statsSession.Evaluations.Add(new LedgerEvaluation { Id = "stats-eval", At = now, Kind = EvaluationKind.PriceCheck, Item = "Probe" });
            var stats = SessionLedger.Stats(statsSession);
            Stats = stats.Whispers > 0 && stats.Evaluations > 0 && stats.BuildGoalsDone == 3;

            var note = Probe();
            Note = Try(() => note.SetNote("probe", "probe note", now));
            var close = Probe();
            Close = Try(() => close.CloseCurrent("Probe", EndedReason.UserEnded, now));
            var edit = Probe();
            Edit = Try(() => edit.SetTradeActual("probe-trade", 4, "Divine Orb", "Probe", "", now));
            var manual = Probe();
            Manual = Try(() => manual.AddManualTrade(new LedgerTrade
            {
                Id = "manual-probe", At = now, Incoming = true, Item = "Probe", Amount = 2, Currency = "Exalted Orb",
                State = TradeState.Completed, PriceSource = LedgerPriceSource.UserEntered, Manual = true, UserEdited = true
            }, now));
            var delete = Probe();
            Delete = Try(() => delete.DeleteTrade("probe-trade", now));
            var export = Probe();
            Export = Try(() => { export.Export(now); });
            var import = Probe();
            Import = Try(() => { import.PreviewImport("{}"); });
            var clear = Probe();
            Clear = Try(() => { clear.ClearAll(); });
        }

        static SessionLedger Probe()
        {
            string folder = Directory.CreateTempSubdirectory("EmberJournalProbe").FullName;
            ProbeFolders.Add(folder);
            var ledger = new SessionLedger(Path.Combine(folder, "Sessions", "ledger.json"));
            ledger.Configure(true, new LedgerPolicy());
            var now = DateTime.Now;
            var session = new LedgerSession
            {
                Id = "probe", Character = "Probe", StartedAt = now.AddHours(-1), LastSeenAt = now,
                LogSessionStart = now.AddHours(-1), Notes = "probe note"
            };
            session.Trades.Add(new LedgerTrade { Id = "probe-trade", At = now, Incoming = true, Item = "Probe", Amount = 1, Currency = "Exalted Orb", State = TradeState.Pending });
            session.Evaluations.Add(new LedgerEvaluation { Id = "probe-eval", At = now, Kind = EvaluationKind.PriceCheck, Item = "Probe" });
            ledger.Store.Sessions.Add(session);
            ledger.Save();
            return ledger;
        }

        static bool Try(Action action)
        {
            try { action(); return true; }
            catch (NotImplementedException) { return false; }
        }

        public static void Cleanup()
        {
            foreach (var folder in ProbeFolders)
                try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch { }
            ProbeFolders.Clear();
        }
    }

    public static void Run(bool allowW1Stubs = false)
    {
        JournalUiCheck.allowW1Stubs = allowW1Stubs;
        var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Theme.Install();
        var previousFolder = Profile.StorageFolder;
        Ready.Detect();
        try
        {
            RailAndShortcut();
            SessionTab();
            CategoryToggles();
            HistoryOnAiOff();
            SessionNote();
            SaveFailures();
            EndSession();
            OffState();
            OffWithOpenSession();
            StaleOpenSession();
            OffWithDataDoesNotWriteBackup();
            FutureSchemaReadOnly();
            CorruptOffBanner();
            HistoryPagingAndFilter();
            HistoryComparison();
            HistoryCompletedSplit();
            HistoryTrend();
            HistoryOffWithData();
            HistoryExportImport();
            TradeFilters();
            TradeLeagueFilter();
            TradePurchaseButton();
            TradeValueSplit();
            TradeEditActual();
            TradeManualAndRate();
            ManualSaleEmptyLeague();
            TradeDelete();
            TradesOffBanner();
            AddTradeDisabled();
            ProgressCampaign();
            ProgressSnapshotFallback();
            ProgressGoalsAndDelta();
            ProgressLinks();
            Renders();
        }
        finally
        {
            Ready.Cleanup();
            Profile.StorageFolder = previousFolder;
        }
        if (Blocked.Count > 0) Console.WriteLine("Journal UI W1-blocked: " + string.Join(", ", Blocked.Distinct()));
        Console.WriteLine("JournalUI PASS");
    }

    // ---------------------------------------------------------------- Rail and shortcut

    static void RailAndShortcut()
    {
        using var scene = Open(history: false);
        var win = scene.Win;
        var nav = Find<StackPanel>(win, "Nav");
        var settings = Find<Button>(win, "NavSettings");
        var journal = Find<Button>(win, "NavContinuity");
        int settingsAt = nav.Children.IndexOf(settings);
        if (settingsAt < 0 || nav.Children.IndexOf(journal) != settingsAt + 1) throw new Exception("Rail Journal is not directly after Settings");
        if (!Convert.ToString(journal.ToolTip)!.Contains("Ctrl+8")) throw new Exception("Journal rail tooltip lacks Ctrl+8");
        if (System.Windows.Automation.AutomationProperties.GetName(journal) != "Journal") throw new Exception("Journal rail automation name");
        if (journal.Content is not Icon icon || icon.Kind != "journal") throw new Exception("Journal rail icon");
        if (MainWindow.RailIndex(ModifierKeys.Control, Key.D1) != 0 || MainWindow.RailIndex(ModifierKeys.Control, Key.D7) != 6
            || MainWindow.RailIndex(ModifierKeys.Control, Key.D8) != 7)
            throw new Exception("Ctrl+1..8 rail mapping changed");
        if (MainWindow.RailIndex(ModifierKeys.None, Key.D8) != null || MainWindow.RailIndex(ModifierKeys.Control, Key.D9) != null)
            throw new Exception("Rail shortcut should require Ctrl and D1..D8");
        Click(win, "NavContinuity"); Tick(win);
        if (Find<FrameworkElement>(win, "Continuity").Visibility != Visibility.Visible) throw new Exception("Journal did not open");
        if (Find<FrameworkElement>(win, "Chat").Visibility != Visibility.Collapsed) throw new Exception("Chat stayed visible under Journal");
        if (journal.Tag as string != "on") throw new Exception("Journal rail item is not marked active");
        if (Find<TextBlock>(win, "JournalSessionHeadline").Text == "") throw new Exception("Journal Session tab is empty");
        if (Find<Button>(win, "JournalTab0") is not { Tag: "on" }) throw new Exception("Session tab is not selected");
    }

    // ---------------------------------------------------------------- Session

    static void SessionTab()
    {
        var now = DateTime.Now;
        using var scene = Open(history: true, seed: ledger =>
        {
            var session = Session("Kaelen", "Standard", now.AddHours(-2), now.AddMinutes(-1), null, 6, 3, 2);
            session.AtlasDone = ["Pinnacle bosses|The Arbiter of Ash", "Pinnacle bosses|Xesht, We That Are One", "Atlas mechanics|Waystones"];
            ledger.Store.Sessions.Add(session);
        });
        var win = scene.Win;
        EnterJournal(win);
        string headline = Find<TextBlock>(win, "JournalSessionHeadline").Text;
        if (!headline.Contains("6 maps") || !headline.Contains("wall clock") || !headline.Contains("whisper"))
            throw new Exception("Session headline: " + headline);
        string detail = Find<TextBlock>(win, "JournalSessionDetail").Text;
        if (!detail.Contains("Kaelen") || !detail.Contains("Standard") || !detail.Contains("Ranger"))
            throw new Exception("Session detail: " + detail);
        string progress = Find<TextBlock>(win, "JournalSessionProgress").Text;
        if (!progress.Contains("Campaign 2") || !progress.Contains("Atlas 3") || !progress.Contains("build goals 3/7"))
            throw new Exception("Session progress: " + progress);
        if (!Find<Button>(win, "JournalCopyRecap").IsEnabled) throw new Exception("Copy recap is disabled for an open session");
        if (!Find<Button>(win, "JournalEndSession").IsEnabled) throw new Exception("End session is disabled for an open session");
        if (!Find<TextBox>(win, "JournalNote").IsEnabled) throw new Exception("Session note is disabled while notes are on");
        if (!Find<TextBlock>(win, "JournalSessionState").Text.Contains("Client.txt")) throw new Exception("Session state does not name the source");
        if (Ready.Stats)
        {
            if (!headline.Contains("3 whispers") || !headline.Contains("1 confirmed sale") || !headline.Contains("2 items evaluated"))
                throw new Exception("Session counts from LedgerStats v2: " + headline);
        }
        else W1Blocked("Session trade/evaluation counts (LedgerStats v2)");
    }

    static void CategoryToggles()
    {
        var now = DateTime.Now;
        var prefs = new Preferences { SaveSessionNotes = false, SaveItemEvaluations = false };
        using var scene = Open(history: true, prefs: prefs, seed: ledger => ledger.Store.Sessions.Add(Session("Kaelen", "Standard", now.AddHours(-1), now.AddMinutes(-1), null, 1, 0, 0)));
        var win = scene.Win;
        EnterJournal(win);
        if (Find<TextBox>(win, "JournalNote").IsEnabled || Find<Button>(win, "JournalSaveNote").IsEnabled)
            throw new Exception("Notes stayed editable while session notes are off");
        if (!Find<TextBlock>(win, "JournalNoteStatus").Text.Contains("not being saved"))
            throw new Exception("Notes-off hint missing: " + Find<TextBlock>(win, "JournalNoteStatus").Text);
        if (!Find<TextBlock>(win, "JournalSessionState").Text.Contains("item evaluations are not being saved"))
            throw new Exception("Evaluations-off note missing from the session state: " + Find<TextBlock>(win, "JournalSessionState").Text);
    }

    static void HistoryOnAiOff()
    {
        string folder = Directory.CreateTempSubdirectory("EmberJournalPrivacy").FullName;
        string log = Path.Combine(folder, "Client.txt");
        File.WriteAllText(log, "[DEBUG Client 1] Generating level 10 area \"G1_10\"\n[INFO Client 1] [SCENE] Set Source [Journal Private Area]\n[INFO Client 1] : JournalTester (Monk) is now level 10\n");
        using var scene = Open(history: true, prefs: new Preferences(), pinned: "JournalTester", folder: folder, logPath: log, includeArea: false, includeCharacter: false);
        var win = scene.Win;
        if (Find<TextBlock>(win, "Player").Text != "Character hidden") throw new Exception("AI character context is not hidden while history reads locally");
        if (Find<TextBlock>(win, "Zone").Text != "Area hidden") throw new Exception("AI area context is not hidden while history reads locally");
        if (scene.Ledger.Store.Sessions.Count == 0) throw new Exception("History on + AI toggles off did not read Client.txt locally");
        var game = (GameLog)typeof(MainWindow).GetField("game", Private)!.GetValue(win)!;
        if (!game.Area.Contains("Journal Private Area")) throw new Exception("Fixture area was not parsed: " + game.Area);
        var profile = (Profile)typeof(MainWindow).GetField("profile", Private)!.GetValue(win)!;
        string request = Router.Messages(profile, game.Area, "", [], "Journal privacy check", game.Latest, new BuildData(Goals: "private build"), game).Last().content;
        if (request.Contains("Journal Private Area") || request.Contains("JournalTester"))
            throw new Exception("AI context leaked while both AI toggles were off");
        EnterJournal(win);
        if (!Find<TextBlock>(win, "JournalSessionDetail").Text.Contains("Character hidden"))
            throw new Exception("Journal Session did not honour the hidden character");
        if (!Find<TextBlock>(win, "JournalSessionHeadline").Text.StartsWith("This session"))
            throw new Exception("Journal did not show the locally recorded session: " + Find<TextBlock>(win, "JournalSessionHeadline").Text);
        if (scene.Ledger.Store.Sessions[0].AreaLoads < 1) throw new Exception("Locally read area activity was not recorded");
    }

    static void SessionNote()
    {
        var now = DateTime.Now;
        var scene = Open(history: true, seed: ledger => ledger.Store.Sessions.Add(Session("Kaelen", "Standard", now.AddHours(-1), now.AddMinutes(-1), null, 1, 0, 0, notes: "Old note")));
        var win = scene.Win;
        EnterJournal(win);
        var note = Find<TextBox>(win, "JournalNote");
        if (note.Text != "Old note") throw new Exception("Existing session note did not load");
        note.Text = "Boss attempt tonight";
        Click(win, "JournalSaveNote"); Tick(win);
        if (!Ready.Note)
        {
            W1Blocked("Session note save (SetNote)");
            CloseWindow(win);
            scene.DisposeFolder();
            return;
        }
        var saved = scene.Ledger.Store.Sessions.Single();
        if (saved.Notes != "Boss attempt tonight") throw new Exception("Session note was not written to the ledger");
        Click(win, "JournalSaveNote"); Tick(win);
        if (Find<TextBlock>(win, "JournalNoteStatus").Text.Contains("Could not"))
            throw new Exception("Saving an unchanged note reported a failure");
        CloseWindow(win);
        using var again = Open(history: true, folder: scene.Folder);
        EnterJournal(again.Win);
        if (Find<TextBox>(again.Win, "JournalNote").Text != "Boss attempt tonight") throw new Exception("Session note did not reload");
    }

    static void BreakLedgerWrites(SessionLedger ledger)
    {
        string tmp = ledger.FilePath + ".tmp";
        if (File.Exists(tmp)) File.Delete(tmp);
        if (!Directory.Exists(tmp)) Directory.CreateDirectory(tmp);
    }

    static void AllowLedgerWrites(SessionLedger ledger)
    {
        string tmp = ledger.FilePath + ".tmp";
        if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
    }

    static void SaveFailures()
    {
        var now = DateTime.Now;
        using (var scene = Open(history: true, seed: ledger =>
            ledger.Store.Sessions.Add(Session("Kaelen", "Standard", now.AddHours(-1), now.AddMinutes(-1), null, 0, 0, 0, notes: "Old note"))))
        {
            var win = scene.Win;
            EnterJournal(win);
            BreakLedgerWrites(scene.Ledger);
            Find<TextBox>(win, "JournalNote").Text = "A note that cannot save";
            Click(win, "JournalSaveNote"); Tick(win);
            string status = Find<TextBlock>(win, "JournalNoteStatus").Text;
            if (!status.Contains("Could not save")) throw new Exception("A refused note write was reported as saved: " + status);
            if (scene.Ledger.Store.Sessions.Single().Notes != "Old note")
                throw new Exception("A failed note save left the in-memory row ahead of the file");
            if (File.ReadAllText(scene.Ledger.FilePath).Contains("A note that cannot save"))
                throw new Exception("A failed note save reached the ledger file");
            AllowLedgerWrites(scene.Ledger);
            Click(win, "JournalSaveNote"); Tick(win);
            if (scene.Ledger.Store.Sessions.Single().Notes != "A note that cannot save")
                throw new Exception("The retry after a failed note save did not write the note");
            if (Find<TextBlock>(win, "JournalNoteStatus").Text.Contains("Could not"))
                throw new Exception("The successful note retry still reports a failure");
        }

        using (var scene = Open(history: true, seed: ledger =>
            ledger.Store.Sessions.Add(Session("Kaelen", "Standard", now.AddHours(-1), now.AddMinutes(-1), null, 0, 0, 0))))
        {
            var win = scene.Win;
            EnterJournal(win); Click(win, "JournalTab2"); Tick(win);
            BreakLedgerWrites(scene.Ledger);
            Find<TextBox>(win, "JournalAddItem").Text = "Lost Sale";
            Find<TextBox>(win, "JournalAddAmount").Text = "4";
            Find<TextBox>(win, "JournalAddCurrency").Text = "Divine Orb";
            Click(win, "JournalAddButton"); Tick(win);
            if (!Find<TextBlock>(win, "JournalAddStatus").Text.Contains("Could not save"))
                throw new Exception("A refused manual trade was reported as saved: " + Find<TextBlock>(win, "JournalAddStatus").Text);
            if (scene.Ledger.Store.Sessions.SelectMany(s => s.Trades).Any(t => t.Item == "Lost Sale"))
                throw new Exception("A failed manual trade stayed in the in-memory ledger");
            if (scene.Ledger.Store.Sessions.Count != 1)
                throw new Exception("A failed manual trade left an empty fallback session");
            if (Texts(Find<StackPanel>(win, "JournalTradeRows")).Any(t => t.Contains("Lost Sale")))
                throw new Exception("A failed manual trade still renders as a row");
        }

        using (var scene = Open(history: true, seed: ledger =>
            ledger.Store.Sessions.Add(Session("Kaelen", "Standard", now.AddHours(-1), now.AddMinutes(-1), null, 2, 0, 0))))
        {
            var win = scene.Win;
            EnterJournal(win);
            BreakLedgerWrites(scene.Ledger);
            Click(win, "JournalEndSession"); Tick(win);
            Click(win, "JournalEndSession"); Tick(win);
            if (!Find<TextBlock>(win, "JournalSessionStatus").Text.Contains("Could not end"))
                throw new Exception("A refused session close was reported as ended: " + Find<TextBlock>(win, "JournalSessionStatus").Text);
            if (scene.Ledger.Store.Sessions.Single().ClosedAt != null)
                throw new Exception("A failed session close left the in-memory row closed");
            if (Convert.ToString(Find<Button>(win, "JournalEndSession").Content) != "End session" || !Find<Button>(win, "JournalEndSession").IsEnabled)
                throw new Exception("A failed session close did not restore the End session action");
            if (!Find<TextBlock>(win, "JournalSessionHeadline").Text.StartsWith("This session"))
                throw new Exception("A failed session close stopped rendering the open session");
        }
    }

    static void EndSession()
    {
        var now = DateTime.Now;
        using var scene = Open(history: true, seed: ledger => ledger.Store.Sessions.Add(Session("Kaelen", "Standard", now.AddHours(-1), now.AddMinutes(-1), null, 2, 0, 0)));
        var win = scene.Win;
        EnterJournal(win);
        Click(win, "JournalEndSession"); Tick(win);
        if (Convert.ToString(Find<Button>(win, "JournalEndSession").Content) != "Confirm end" || !Find<TextBlock>(win, "JournalEndHint").IsVisible)
            throw new Exception("End session did not ask for confirmation");
        // The inline confirmation is only valid for six seconds; an expired arm must relabel itself.
        typeof(MainWindow).GetField("journalEndArmedAt", Private)!.SetValue(win, DateTime.Now.AddSeconds(-7));
        Click(win, "JournalTab0"); Tick(win);
        if (Convert.ToString(Find<Button>(win, "JournalEndSession").Content) != "End session" || Find<TextBlock>(win, "JournalEndHint").IsVisible)
            throw new Exception("End session confirmation did not expire after six seconds");
        Click(win, "JournalEndSession"); Tick(win);
        if (Convert.ToString(Find<Button>(win, "JournalEndSession").Content) != "Confirm end")
            throw new Exception("End session did not re-arm after the confirmation expired");
        Click(win, "JournalEndSession"); Tick(win);
        var session = scene.Ledger.Store.Sessions.Single();
        if (!Ready.Close)
        {
            if (session.ClosedAt != null) throw new Exception("Session closed without W1 CloseCurrent");
            W1Blocked("End session close (CloseCurrent)");
            return;
        }
        if (session.ClosedAt == null || session.EndedReason != EndedReason.UserEnded) throw new Exception("End session did not close with UserEnded");
        var reset = typeof(MainWindow).GetField("sessionResetAt", Private)!.GetValue(win);
        if (reset is not DateTime) throw new Exception("End session did not reset the live pace");
        if (!Find<TextBlock>(win, "JournalSessionHeadline").Text.Contains("No open session"))
            throw new Exception("Ended session still renders as open");
    }

    static void OffState()
    {
        using var scene = Open(history: false);
        var win = scene.Win;
        EnterJournal(win);
        if (!Find<Border>(win, "JournalBanner").IsVisible || !Find<TextBlock>(win, "JournalBannerText").Text.Contains("Session history is off"))
            throw new Exception("Off state banner missing");
        if (!Find<TextBlock>(win, "JournalBannerText").Text.Contains("No new maps or trades are recorded"))
            throw new Exception("Off state banner does not say no new maps or trades are recorded");
        if (!Find<Button>(win, "JournalOffSettings").IsVisible) throw new Exception("Off state lacks the Settings link");
        if (Find<Button>(win, "JournalCopyRecap").IsEnabled || Find<Button>(win, "JournalEndSession").IsEnabled)
            throw new Exception("Off state still offers session writes");
        if (Find<TextBox>(win, "JournalNote").IsEnabled) throw new Exception("Off state still offers a note");
        if (File.Exists(scene.Ledger.FilePath)) throw new Exception("Opening the off Journal wrote a ledger file");
        if (scene.Ledger.Store.Sessions.Count != 0) throw new Exception("Off Journal loaded phantom sessions");
        Render(win, "journal-off");
        Click(win, "JournalOffSettings"); Tick(win);
        if (Find<FrameworkElement>(win, "Options").Visibility != Visibility.Visible) throw new Exception("Settings link did not open Settings");
    }

    static void OffWithOpenSession()
    {
        var now = DateTime.Now;
        using var scene = Open(history: false, seed: ledger =>
            ledger.Store.Sessions.Add(Session("Kaelen", "Standard", now.AddHours(-1), now.AddMinutes(-1), null, 1, 0, 0)));
        var win = scene.Win;
        EnterJournal(win);
        if (Find<TextBlock>(win, "JournalSessionCardTitle").Text != "Last saved (read-only)")
            throw new Exception("Off session card is labelled: " + Find<TextBlock>(win, "JournalSessionCardTitle").Text);
        if (Find<TextBlock>(win, "JournalSessionState").Text != "Stored; live history is off.")
            throw new Exception("Off session state is not read-only: " + Find<TextBlock>(win, "JournalSessionState").Text);
        if (!Find<TextBlock>(win, "JournalSessionHeadline").Text.StartsWith("Last saved"))
            throw new Exception("Off session is presented as the live session: " + Find<TextBlock>(win, "JournalSessionHeadline").Text);
        if (!Find<Button>(win, "JournalCopyRecap").IsEnabled)
            throw new Exception("A stored session cannot be copied while history is off");
        if (Find<Button>(win, "JournalEndSession").IsEnabled || Find<TextBox>(win, "JournalNote").IsEnabled)
            throw new Exception("Off session still offers writes");
        Render(win, "journal-off-open");
    }

    static void StaleOpenSession()
    {
        var now = DateTime.Now;
        using var scene = Open(history: true);
        var win = scene.Win;
        EnterJournal(win);
        // Seed after the close-reading entry point so the row is still an open row with an old
        // LastSeenAt; the 4-second Update closes real stale rows as Inactivity.
        scene.Ledger.Store.Sessions.Add(Session("Kaelen", "Standard", now.AddHours(-4), now.AddHours(-3), null, 2, 0, 0));
        Click(win, "JournalTab0"); Tick(win);
        string state = Find<TextBlock>(win, "JournalSessionState").Text;
        if (!state.Contains("idle") || state.Contains("Open ·"))
            throw new Exception("A stale open session is presented as live: " + state);
        if (Find<TextBlock>(win, "JournalSessionCardTitle").Text != "Last saved")
            throw new Exception("Stale session card is labelled: " + Find<TextBlock>(win, "JournalSessionCardTitle").Text);
        if (!Find<TextBlock>(win, "JournalSessionHeadline").Text.StartsWith("Last saved"))
            throw new Exception("Stale session is presented as the live session");
        if (Find<Button>(win, "JournalEndSession").IsEnabled)
            throw new Exception("End session is enabled for a stale open row");
        Click(win, "JournalTab1"); Tick(win);
        var cards = Texts(Find<StackPanel>(win, "JournalHistoryRows"));
        if (!cards.Any(t => t.Contains(" · Kaelen · idle")))
            throw new Exception("History still labels the stale row open: " + string.Join(" | ", cards));
        if (cards.Any(t => t.Contains(" · Kaelen · open")))
            throw new Exception("History renders a stale open row as open");
    }

    static void OffWithDataDoesNotWriteBackup()
    {
        var now = DateTime.Now;
        using (var scene = Open(history: false, seed: ledger =>
        {
            ledger.Store.Sessions.Add(Session("Kaelen", "Standard", now.AddHours(-3), now.AddHours(-2), now.AddHours(-2), 1, 0, 0));
            ledger.Store.Sessions.Add(Session("Kaelen", "Standard", now.AddHours(-2), now.AddHours(-1), now.AddHours(-1), 1, 0, 0));
        }))
        {
            string bak = scene.Ledger.FilePath + ".bak";
            if (File.Exists(bak)) File.Delete(bak);
            File.WriteAllText(bak, "sentinel-backup");
            var stamp = File.GetLastWriteTimeUtc(bak);
            EnterJournal(scene.Win);
            Click(scene.Win, "JournalTab1"); Tick(scene.Win);
            if (Find<StackPanel>(scene.Win, "JournalHistoryRows").Children.Count != 2) throw new Exception("Off-with-data did not show stored sessions");
            if (!File.Exists(bak) || File.ReadAllText(bak) != "sentinel-backup" || File.GetLastWriteTimeUtc(bak) != stamp)
                throw new Exception("Opening history off rewrote ledger.json.bak");
        }
        using (var scene = Open(history: false, seed: ledger => ledger.Store.Sessions.Add(Session("Kaelen", "Standard", now.AddHours(-1), now.AddMinutes(-30), now.AddMinutes(-30), 1, 0, 0))))
        {
            string bak = scene.Ledger.FilePath + ".bak";
            if (File.Exists(bak)) throw new Exception("Seeding unexpectedly created a .bak");
            EnterJournal(scene.Win);
            if (File.Exists(bak)) throw new Exception("Opening history off created ledger.json.bak");
        }
    }

    static void FutureSchemaReadOnly()
    {
        string folder = Directory.CreateTempSubdirectory("EmberJournalFuture").FullName;
        Directory.CreateDirectory(Path.Combine(folder, "Sessions"));
        string file = Path.Combine(folder, "Sessions", "ledger.json");
        File.WriteAllText(file, "{\"SchemaVersion\":99,\"Sessions\":[{\"Id\":\"future-1\",\"Character\":\"Kaelen\",\"StartedAt\":\"2026-12-14T10:00:00\",\"LastSeenAt\":\"2026-12-14T10:05:00\",\"ClosedAt\":\"2026-12-14T10:06:00\",\"EndedReason\":\"GameClosed\",\"Maps\":[],\"Trades\":[],\"Evaluations\":[],\"CampaignDone\":[],\"AtlasDone\":[]}]}");
        var before = File.ReadAllBytes(file);
        var stamp = File.GetLastWriteTimeUtc(file);
        using var scene = Open(history: true, folder: folder);
        if (!scene.Ledger.ReadOnly) throw new Exception("Future schema was not opened read-only");
        if (!File.ReadAllBytes(file).SequenceEqual(before) || File.GetLastWriteTimeUtc(file) != stamp)
            throw new Exception("Opening a future-schema ledger rewrote it");
        if (File.Exists(file + ".bak")) throw new Exception("Opening a future-schema ledger created a .bak");
        EnterJournal(scene.Win);
        if (!Find<TextBlock>(scene.Win, "JournalBannerText").Text.Contains("read-only"))
            throw new Exception("Future-schema banner does not say read-only");
        if (Find<TextBlock>(scene.Win, "JournalSessionCardTitle").Text != "Last saved (read-only)")
            throw new Exception("Read-only session card is labelled: " + Find<TextBlock>(scene.Win, "JournalSessionCardTitle").Text);
        if (Find<TextBlock>(scene.Win, "JournalSessionState").Text != "Stored; read-only.")
            throw new Exception("Read-only session state is not read-only: " + Find<TextBlock>(scene.Win, "JournalSessionState").Text);
        if (Find<TextBox>(scene.Win, "JournalNote").IsEnabled || Find<Button>(scene.Win, "JournalEndSession").IsEnabled)
            throw new Exception("Future-schema state still offers writes");
    }

    static void CorruptOffBanner()
    {
        string folder = Directory.CreateTempSubdirectory("EmberJournalCorrupt").FullName;
        Directory.CreateDirectory(Path.Combine(folder, "Sessions"));
        string file = Path.Combine(folder, "Sessions", "ledger.json");
        File.WriteAllText(file, "this is not session json");
        using var scene = Open(history: false, folder: folder);
        EnterJournal(scene.Win);
        string banner = Find<TextBlock>(scene.Win, "JournalBannerText").Text;
        if (!banner.Contains("No new maps or trades are recorded") || !banner.Contains("recovery copy may be kept"))
            throw new Exception("Corrupt off banner: " + banner);
        if (!Directory.EnumerateFiles(Path.Combine(folder, "Sessions"), "ledger.json.corrupt-*").Any())
            throw new Exception("Corrupt ledger was not preserved beside the ledger");
    }

    // ---------------------------------------------------------------- History

    static void HistoryPagingAndFilter()
    {
        var now = DateTime.Now;
        using var scene = Open(history: true, seed: ledger =>
        {
            for (int i = 0; i < 120; i++)
                ledger.Store.Sessions.Add(Session(i < 80 ? "Kaelen" : "Mira", "Standard", now.AddHours(-i - 1), now.AddHours(-i), now.AddHours(-i), 1, 0, 0));
        });
        var win = scene.Win;
        EnterJournal(win);
        Click(win, "JournalTab1"); Tick(win);
        if (Find<StackPanel>(win, "JournalHistoryRows").Children.Count != 100) throw new Exception("History did not page at 100");
        if (!Find<TextBlock>(win, "JournalHistoryStatus").Text.StartsWith("100 of 120")) throw new Exception("History status: " + Find<TextBlock>(win, "JournalHistoryStatus").Text);
        Click(win, "JournalLoadOlder"); Tick(win);
        if (Find<StackPanel>(win, "JournalHistoryRows").Children.Count != 120) throw new Exception("Load older did not show all sessions");
        if (Find<Button>(win, "JournalLoadOlder").Visibility != Visibility.Collapsed) throw new Exception("Load older stayed visible at the end");
        var filter = Find<ComboBox>(win, "JournalHistoryFilter");
        filter.SelectedValue = "Kaelen"; Tick(win);
        if (Find<StackPanel>(win, "JournalHistoryRows").Children.Count != 80) throw new Exception("History character filter did not narrow to 80");
        if (!Find<TextBlock>(win, "JournalHistoryStatus").Text.StartsWith("80 of 80")) throw new Exception("Filtered history status: " + Find<TextBlock>(win, "JournalHistoryStatus").Text);
        filter.SelectedValue = ""; Tick(win);
        if (Find<StackPanel>(win, "JournalHistoryRows").Children.Count != 100) throw new Exception("History paging did not reset after the filter cleared");
    }

    static void HistoryComparison()
    {
        var now = DateTime.Now;
        using var scene = Open(history: true, seed: ledger =>
        {
            ledger.Store.Sessions.Add(Session("Kaelen", "Standard", now.AddHours(-6), now.AddHours(-5), now.AddHours(-5), 3, 1, 1));
            ledger.Store.Sessions.Add(Session("Kaelen", "Standard", now.AddHours(-4), now.AddHours(-3), now.AddHours(-3), 2, 0, 0));
            ledger.Store.Sessions.Add(Session("Mira", "Standard", now.AddHours(-3), now.AddHours(-2), now.AddHours(-2), 1, 0, 0));
            ledger.Store.Sessions.Add(Session("Ash", "Hardcore", now.AddHours(-2), now.AddHours(-1), now.AddHours(-1), 9, 0, 0));
        });
        var win = scene.Win;
        EnterJournal(win);
        Click(win, "JournalTab1"); Tick(win);
        string headline = Find<TextBlock>(win, "JournalHistoryHeadline").Text;
        if (!headline.Contains("Standard") || !headline.Contains("3 sessions")) throw new Exception("Comparison headline: " + headline);
        var rows = Find<StackPanel>(win, "JournalHistoryComparison").Children.OfType<TextBlock>().Select(t => t.Text).ToList();
        if (rows.Count != 2) throw new Exception("Comparison should list two Standard characters, saw " + rows.Count);
        if (!rows.Any(t => t.StartsWith("Kaelen")) || !rows.Any(t => t.StartsWith("Mira"))) throw new Exception("Comparison characters: " + string.Join(" | ", rows));
        if (rows.Any(t => t.Contains("Ash"))) throw new Exception("Comparison mixed in another league");
        if (!rows.Any(t => t.Contains("completed whisper") && t.Contains("manual") && t.Contains("purchases") && t.Contains("evaluated") && t.Contains("2026")))
            throw new Exception("Comparison row lacks a metric or date range: " + string.Join(" | ", rows));
        if (Ready.Stats)
        {
            if (!rows.Any(t => t.StartsWith("Kaelen") && t.Contains("1 completed whisper")))
                throw new Exception("Comparison did not use CompletedWhisper: " + string.Join(" | ", rows));
        }
        else W1Blocked("History comparison completed whisper count (LedgerStats v2)");
        if (Find<StackPanel>(win, "JournalSparkHost").Children.Count != 1) throw new Exception("Comparison sparkline missing");

        var leagueBox = Find<ComboBox>(win, "JournalHistoryLeague");
        if (leagueBox.Items.Count != 3) throw new Exception("History league filter lacks All/Standard/Hardcore: " + leagueBox.Items.Count);
        leagueBox.SelectedValue = "Hardcore"; Tick(win);
        if (Find<StackPanel>(win, "JournalHistoryRows").Children.Count != 1 || !Find<TextBlock>(win, "JournalHistoryHeadline").Text.StartsWith("Hardcore"))
            throw new Exception("History league filter did not scope rows and summary to Hardcore");
        leagueBox.SelectedValue = ""; Tick(win);
        if (Find<StackPanel>(win, "JournalHistoryRows").Children.Count != 4) throw new Exception("All-leagues History filter did not show every row");
        if (!Find<TextBlock>(win, "JournalHistoryHeadline").Text.StartsWith("All leagues"))
            throw new Exception("All-leagues history summary is not labelled: " + Find<TextBlock>(win, "JournalHistoryHeadline").Text);
        var allRows = Find<StackPanel>(win, "JournalHistoryComparison").Children.OfType<TextBlock>().Select(t => t.Text).ToList();
        if (allRows.Count != 3 || !allRows.Any(t => t.Contains("Kaelen · Standard")) || !allRows.Any(t => t.Contains("Ash · Hardcore")))
            throw new Exception("All-leagues comparison merged characters or leagues: " + string.Join(" | ", allRows));
    }

    static void HistoryCompletedSplit()
    {
        var now = DateTime.Now;
        using var scene = Open(history: true, seed: ledger =>
        {
            var session = Session("Kaelen", "Standard", now.AddHours(-2), now.AddMinutes(-1), null, 2, 3, 0);
            session.Trades.Add(new LedgerTrade
            {
                Id = "split-manual", At = now.AddMinutes(-5), Incoming = true, Item = "Manual Sale",
                Amount = 2, Currency = "Divine Orb", State = TradeState.Completed,
                PriceSource = LedgerPriceSource.UserEntered, Manual = true, UserEdited = true
            });
            ledger.Store.Sessions.Add(session);
        });
        var win = scene.Win;
        EnterJournal(win);
        Click(win, "JournalTab1"); Tick(win);
        var cards = Texts(Find<StackPanel>(win, "JournalHistoryRows"));
        if (!cards.Any(t => t.Contains("Completed 2 sales") && t.Contains("1 whisper / 1 manual") && t.Contains("3 detected whispers")))
            throw new Exception("History card does not split completed sales from detected whispers: " + string.Join(" | ", cards));
        Click(win, "JournalTab2"); Tick(win);
        string summary = Find<TextBlock>(win, "JournalTradeSummary").Text;
        if (!summary.Contains("Completed 2 sales") || !summary.Contains("1 whisper / 1 manual") || !summary.Contains("3 detected whispers"))
            throw new Exception("Trades summary does not separate completed sales from detected whispers: " + summary);
        string rate = Find<TextBlock>(win, "JournalTradeRate").Text;
        if (!rate.Contains("1 of 3 detected whispers") || rate.Contains("whispered sales"))
            throw new Exception("Completion rate wording still conflates whispers with sales: " + rate);
    }

    static void HistoryTrend()
    {
        var now = DateTime.Now;
        using var scene = Open(history: true, seed: ledger =>
        {
            for (int i = 0; i < 12; i++)
            {
                var session = Session("Kaelen", "Standard", now.AddHours(-13 + i), now.AddHours(-12 + i), now.AddHours(-12 + i), i < 10 ? 1 + i : 0, 0, 0);
                if (i < 10) session.Maps[0].DurationSeconds = 300 + i * 60;
                ledger.Store.Sessions.Add(session);
            }
        });
        var values = MainWindow.JournalTrend(scene.Ledger.Store.Sessions);
        var expected = scene.Ledger.Store.Sessions.Where(s => s.Maps.Count > 0).OrderBy(s => s.StartedAt).TakeLast(10)
            .Select(s => (double?)SessionLedger.Stats(s).MapsPerHour).ToArray();
        if (values.Length != 10) throw new Exception("Trend should use the last 10 sessions with maps, saw " + values.Length);
        for (int i = 0; i < expected.Length; i++)
            if (values[i] != expected[i]) throw new Exception("Trend values do not match maps/hr for sessions with maps");
        var win = scene.Win;
        EnterJournal(win);
        Click(win, "JournalTab1"); Tick(win);
        string label = Find<TextBlock>(win, "JournalTrendLabel").Text;
        if (!label.Contains("wall clock") || !label.Contains("last 10")) throw new Exception("Trend label: " + label);
        if (Find<StackPanel>(win, "JournalSparkHost").Children.Count != 1) throw new Exception("Trend sparkline missing");
    }

    static void HistoryOffWithData()
    {
        var now = DateTime.Now;
        using var scene = Open(history: false, seed: ledger =>
        {
            for (int i = 0; i < 5; i++)
                ledger.Store.Sessions.Add(Session("Kaelen", "Standard", now.AddHours(-i - 2), now.AddHours(-i - 1), now.AddHours(-i - 1), 1, 0, 0));
        });
        var win = scene.Win;
        EnterJournal(win);
        Click(win, "JournalTab1"); Tick(win);
        if (!Find<Border>(win, "JournalBanner").IsVisible || !Find<TextBlock>(win, "JournalBannerText").Text.Contains("Session history is off"))
            throw new Exception("Off-with-data banner missing");
        if (!Find<TextBlock>(win, "JournalBannerText").Text.Contains("No new maps or trades are recorded"))
            throw new Exception("Off-with-data banner does not state the write rule");
        if (Find<StackPanel>(win, "JournalHistoryRows").Children.Count != 5) throw new Exception("Stored sessions hidden while history is off");
        if (!Find<Button>(win, "JournalExport").IsEnabled || !Find<Button>(win, "JournalClear").IsEnabled)
            throw new Exception("Export or Clear became unreachable with history off");
        if (Find<Button>(win, "JournalImport").IsEnabled) throw new Exception("Import stayed enabled while history is off");
        if (!Find<TextBlock>(win, "JournalHistoryStatus").Text.Contains("read-only")) throw new Exception("Off-with-data status is not marked read-only");
        Render(win, "journal-off-with-data");
    }

    static void HistoryExportImport()
    {
        var now = DateTime.Now;
        using var scene = Open(history: true, seed: ledger =>
        {
            ledger.Store.Sessions.Add(Session("Kaelen", "Standard", now.AddHours(-3), now.AddHours(-2), now.AddHours(-2), 2, 1, 1));
            ledger.Store.Sessions.Add(Session("Mira", "Standard", now.AddHours(-2), now.AddHours(-1), now.AddHours(-1), 1, 0, 0));
        });
        if (!Ready.Export || !Ready.Import)
        {
            W1Blocked("History export/import round-trip (Export/PreviewImport)");
            return;
        }
        string json = scene.Ledger.Export(now);
        if (string.IsNullOrWhiteSpace(json) || !json.Contains("SchemaVersion")) throw new Exception("Journal export lacks the schema envelope");
        if (json.Contains("Buyer") || json.Contains("Seller") || json.Contains("POESESSID")) throw new Exception("Journal export leaked a seller or credential marker");
        var preview = scene.Ledger.PreviewImport(json);
        if (!preview.Ok || preview.Sessions != 2) throw new Exception("Journal import preview did not round-trip the session count: " + preview.Message);
    }

    // ---------------------------------------------------------------- Trades

    static void TradeFilters()
    {
        var now = DateTime.Now;
        using var scene = Open(history: true, seed: ledger =>
        {
            var kaelen = Session("Kaelen", "Standard", now.AddHours(-2), now.AddMinutes(-1), null, 0, 0, 0);
            var mira = Session("Mira", "Standard", now.AddHours(-2), now.AddHours(-1), now.AddHours(-1), 0, 0, 0);
            for (int i = 0; i < 60; i++)
            {
                kaelen.Trades.Add(Trade("k" + i, now.AddMinutes(-i - 1), i % 2 == 0, i % 3));
                mira.Trades.Add(Trade("m" + i, now.AddMinutes(-i - 1), i % 2 == 1, (i + 1) % 3));
            }
            ledger.Store.Sessions.Add(kaelen);
            ledger.Store.Sessions.Add(mira);
        });
        var win = scene.Win;
        EnterJournal(win);
        Click(win, "JournalTab2"); Tick(win);
        if (Find<StackPanel>(win, "JournalTradeRows").Children.Count != 100) throw new Exception("Trades did not page at 100");
        Click(win, "JournalTradeLoadMore"); Tick(win);
        if (Find<StackPanel>(win, "JournalTradeRows").Children.Count != 120) throw new Exception("Load more did not show all trades");
        Find<ComboBox>(win, "JournalTradeFilterStatus").SelectedValue = "completed"; Tick(win);
        int completed = Find<StackPanel>(win, "JournalTradeRows").Children.Count;
        if (completed != 40) throw new Exception("Completed filter should show 40, saw " + completed);
        Find<ComboBox>(win, "JournalTradeFilterStatus").SelectedValue = ""; Tick(win);
        Find<ComboBox>(win, "JournalTradeFilterDirection").SelectedValue = "purchase"; Tick(win);
        var texts = Texts(Find<StackPanel>(win, "JournalTradeRows"));
        if (texts.All(t => !t.Contains("Purchase"))) throw new Exception("Direction filter did not keep purchases");
        if (texts.Any(t => t.Contains(" · Sale · "))) throw new Exception("Direction filter mixed sales into purchases");
        Find<ComboBox>(win, "JournalTradeFilterDirection").SelectedValue = ""; Tick(win);
        Find<ComboBox>(win, "JournalTradeFilterCharacter").SelectedValue = "Mira"; Tick(win);
        if (Find<StackPanel>(win, "JournalTradeRows").Children.Count != 60) throw new Exception("Trade character filter did not narrow to Mira");
        Find<ComboBox>(win, "JournalTradeFilterCharacter").SelectedValue = ""; Tick(win);
        if (Find<ComboBox>(win, "JournalTradeFilterLeague").Items.Count != 2) throw new Exception("Trade league filter should offer All leagues + Standard");
    }

    static void TradeLeagueFilter()
    {
        var now = DateTime.Now;
        using var scene = Open(history: true, seed: ledger =>
        {
            var standard = Session("Kaelen", "Standard", now.AddHours(-2), now.AddMinutes(-1), null, 0, 0, 0);
            standard.Trades.Add(Trade("league-std", now.AddMinutes(-10), true, 1));
            var hardcore = Session("Kaelen", "Hardcore", now.AddHours(-4), now.AddHours(-3), now.AddHours(-3), 0, 0, 0);
            hardcore.Trades.Add(Trade("league-hc", now.AddMinutes(-20), true, 1));
            ledger.Store.Sessions.Add(standard);
            ledger.Store.Sessions.Add(hardcore);
        });
        var win = scene.Win;
        EnterJournal(win); Click(win, "JournalTab2"); Tick(win);
        if (Find<StackPanel>(win, "JournalTradeRows").Children.Count != 1 || !Find<TextBlock>(win, "JournalTradeSummary").Text.StartsWith("Standard"))
            throw new Exception("Trades default league scope is not Standard");
        var league = Find<ComboBox>(win, "JournalTradeFilterLeague");
        league.SelectedValue = "Hardcore"; Tick(win);
        if (Find<StackPanel>(win, "JournalTradeRows").Children.Count != 1 || !Find<TextBlock>(win, "JournalTradeSummary").Text.StartsWith("Hardcore"))
            throw new Exception("Trade league filter did not scope rows and summary to Hardcore");
        league.SelectedValue = ""; Tick(win);
        if (Find<StackPanel>(win, "JournalTradeRows").Children.Count != 2 || !Find<TextBlock>(win, "JournalTradeSummary").Text.StartsWith("All leagues"))
            throw new Exception("All-leagues trade scope is not labelled");
    }

    static void TradePurchaseButton()
    {
        var now = DateTime.Now;
        using var scene = Open(history: true, seed: ledger =>
        {
            var session = Session("Kaelen", "Standard", now.AddHours(-1), now.AddMinutes(-1), null, 0, 0, 0);
            session.Trades.Add(new LedgerTrade
            {
                Id = "buy-trade", At = now.AddMinutes(-15), Incoming = false, Item = "Bought Bow",
                Amount = 2, Currency = "Divine Orb", State = TradeState.Pending, PriceSource = LedgerPriceSource.ListedWhisper
            });
            ledger.Store.Sessions.Add(session);
        });
        var win = scene.Win;
        EnterJournal(win); Click(win, "JournalTab2"); Tick(win);
        var buttons = Visuals<Button>(Find<StackPanel>(win, "JournalTradeRows")).ToList();
        if (buttons.Any(b => (b.Content as string) == "Sold")) throw new Exception("Purchase row still offers the sale action");
        ClickVisual<Button>(Find<StackPanel>(win, "JournalTradeRows"), "Bought");
        Tick(win);
        var trade = scene.Ledger.Store.Sessions.Single().Trades.Single();
        if (trade.State != TradeState.Completed) throw new Exception("Bought did not complete the purchase");
        if (!Visuals<Button>(Find<StackPanel>(win, "JournalTradeRows")).Any(b => (b.Content as string) == "Undo bought"))
            throw new Exception("Completed purchase lacks an explicit Undo bought action");
    }

    static void TradeValueSplit()
    {
        var now = DateTime.Now;
        using var scene = Open(history: true, seed: ledger =>
        {
            var session = Session("Kaelen", "Standard", now.AddHours(-2), now.AddMinutes(-1), null, 0, 0, 0);
            session.Trades.Add(new LedgerTrade
            {
                Id = "listed", At = now.AddMinutes(-30), Incoming = true, Item = "Listed Sale",
                Amount = 5, Currency = "Exalted Orb", State = TradeState.Completed, PriceSource = LedgerPriceSource.ListedWhisper
            });
            session.Trades.Add(new LedgerTrade
            {
                Id = "edited", At = now.AddMinutes(-25), Incoming = true, Item = "Edited Sale",
                Amount = 9, Currency = "Exalted Orb", ActualAmount = 4, ActualCurrency = "Divine Orb",
                State = TradeState.Completed, PriceSource = LedgerPriceSource.UserEdited, UserEdited = true
            });
            session.Trades.Add(new LedgerTrade
            {
                Id = "manual-edited", At = now.AddMinutes(-20), Incoming = true, Item = "Manual Edited Sale",
                Amount = 2, Currency = "Chaos Orb", ActualAmount = 3, ActualCurrency = "Divine Orb",
                State = TradeState.Completed, PriceSource = LedgerPriceSource.UserEntered, Manual = true, UserEdited = true
            });
            ledger.Store.Sessions.Add(session);
        });
        var win = scene.Win;
        EnterJournal(win); Click(win, "JournalTab2"); Tick(win);
        string confirmed = Find<TextBlock>(win, "JournalTradeConfirmedValue").Text;
        string whisper = Find<TextBlock>(win, "JournalTradeWhisperValue").Text;
        if (!confirmed.Contains("7 Divine Orb")) throw new Exception("Confirmed value is wrong: " + confirmed);
        if (!confirmed.Contains("1 user-edited") || !confirmed.Contains("1 manual")) throw new Exception("Confirmed/manual counts overlap or are missing: " + confirmed);
        if (!whisper.Contains("5 Exalted Orb") || !whisper.Contains("1 listed-only")) throw new Exception("Whisper-priced value is wrong: " + whisper);
        if (Find<TextBlock>(win, "JournalTradeRate").Text.Contains("Recorded sold value"))
            throw new Exception("A merged confirmed/whisper-priced value is still shown");
    }

    static void TradeEditActual()
    {
        var now = DateTime.Now;
        using var scene = Open(history: true, seed: ledger =>
        {
            var session = Session("Kaelen", "Standard", now.AddHours(-1), now.AddMinutes(-1), null, 0, 0, 0);
            session.Trades.Add(new LedgerTrade
            {
                Id = "edit-trade", At = now.AddMinutes(-20), Incoming = true, Item = "Storm Band",
                Amount = 5, Currency = "Exalted Orb", State = TradeState.Pending, PriceSource = LedgerPriceSource.ListedWhisper
            });
            ledger.Store.Sessions.Add(session);
        });
        var win = scene.Win;
        EnterJournal(win); Click(win, "JournalTab2"); Tick(win);
        var trade = scene.Ledger.Store.Sessions.Single().Trades.Single();
        ClickVisual<Button>(Find<StackPanel>(win, "JournalTradeRows"), "Sold");
        Tick(win);
        if (trade.State != TradeState.Completed) throw new Exception("Mark sold did not complete the trade");
        if (!Texts(Find<StackPanel>(win, "JournalTradeRows")).Any(t => t == "Completed")) throw new Exception("Completed row has no text status");
        if (!Visuals<Button>(Find<StackPanel>(win, "JournalTradeRows")).Any(b => (b.Content as string) == "Undo sold"))
            throw new Exception("Completed sale always shows Sold with no explicit undo label");
        ClickVisual<Button>(Find<StackPanel>(win, "JournalTradeRows"), "Undo sold");
        Tick(win);
        if (trade.State != TradeState.Pending) throw new Exception("Undo sold did not return the row to Pending");
        ClickVisual<Button>(Find<StackPanel>(win, "JournalTradeRows"), "Sold");
        Tick(win);
        if (trade.State != TradeState.Completed) throw new Exception("Sold did not complete the trade after undo");
        ClickVisual<Button>(Find<StackPanel>(win, "JournalTradeRows"), "Edit");
        Tick(win);
        if (!Find<Border>(win, "JournalTradeEditPanel").IsVisible) throw new Exception("Edit did not open the actual-price row");
        string label = Find<TextBlock>(win, "JournalTradeEditLabel").Text;
        if (!label.Contains("Storm Band") || !label.Contains("5 Exalted Orb")) throw new Exception("Edit label lost the listed price: " + label);
        Find<TextBox>(win, "JournalTradeEditAmount").Text = "4";
        Find<TextBox>(win, "JournalTradeEditCurrency").Text = "Divine Orb";
        Click(win, "JournalTradeEditSave"); Tick(win);
        if (!Ready.Edit)
        {
            W1Blocked("Trade actual price (SetTradeActual)");
            return;
        }
        if (trade.ActualAmount != 4 || trade.ActualCurrency != "Divine Orb" || !trade.UserEdited || trade.PriceSource != LedgerPriceSource.UserEdited)
            throw new Exception("Actual price was not recorded as a user edit");
        if (Find<Border>(win, "JournalTradeEditPanel").IsVisible) throw new Exception("Edit panel stayed open after save");
        var row = Texts(Find<StackPanel>(win, "JournalTradeRows"));
        if (!row.Any(t => t.Contains("5 Exalted Orb") && t.Contains("actual 4 Divine Orb")))
            throw new Exception("Row does not show listed and actual prices: " + string.Join(" | ", row));
    }

    static void TradeManualAndRate()
    {
        var now = DateTime.Now;
        using var scene = Open(history: true, seed: ledger =>
        {
            var session = Session("Kaelen", "Standard", now.AddHours(-2), now.AddMinutes(-1), null, 0, 0, 0);
            session.Trades.Add(Trade("w1", now.AddMinutes(-30), true, 1));
            session.Trades.Add(Trade("w2", now.AddMinutes(-25), true, 0));
            session.Trades.Add(new LedgerTrade
            {
                Id = "manual-sale", At = now.AddMinutes(-20), Incoming = true, Item = "Manual Sale",
                Amount = 2, Currency = "Divine Orb", State = TradeState.Completed,
                PriceSource = LedgerPriceSource.UserEntered, Manual = true, UserEdited = true
            });
            ledger.Store.Sessions.Add(session);
        });
        var win = scene.Win;
        EnterJournal(win); Click(win, "JournalTab2"); Tick(win);
        if (Find<ComboBox>(win, "JournalAddDirection").Items.Count != 2) throw new Exception("Add trade direction has no Sale/Purchase options");
        Click(win, "JournalAddButton"); Tick(win);
        if (!Find<TextBlock>(win, "JournalAddStatus").Text.Contains("item name")) throw new Exception("Add trade did not validate an empty item: " + Find<TextBlock>(win, "JournalAddStatus").Text);
        if (!Ready.Stats)
        {
            W1Blocked("Manual/whisper split and completion rate (LedgerStats v2)");
            if (!Find<Button>(win, "JournalAddButton").IsEnabled) throw new Exception("Add trade is disabled while trades are on");
            return;
        }
        string summary = Find<TextBlock>(win, "JournalTradeSummary").Text;
        if (!summary.Contains("Completed 2 sales") || !summary.Contains("1 whisper / 1 manual") || !summary.Contains("2 detected whispers"))
            throw new Exception("Trade split: " + summary);
        string rate = Find<TextBlock>(win, "JournalTradeRate").Text;
        if (!rate.Contains("50%") || !rate.Contains("1 of 2 detected whispers")) throw new Exception("Completion rate should use detected whispers only, got: " + rate);
        if (!Find<Button>(win, "JournalAddButton").IsEnabled) throw new Exception("Add trade is disabled while trades are on");
        Find<ComboBox>(win, "JournalAddDirection").SelectedValue = "purchase";
        Find<TextBox>(win, "JournalAddItem").Text = "Bought Bow";
        Find<TextBox>(win, "JournalAddAmount").Text = "3";
        Find<TextBox>(win, "JournalAddCurrency").Text = "Divine Orb";
        Click(win, "JournalAddButton"); Tick(win);
        if (!Ready.Manual)
        {
            W1Blocked("Manual trade add (AddManualTrade)");
            return;
        }
        var bought = scene.Ledger.Store.Sessions.SelectMany(s => s.Trades).Single(t => t.Item == "Bought Bow");
        if (bought.Incoming || !bought.Manual || bought.State != TradeState.Completed || bought.PriceSource != LedgerPriceSource.UserEntered)
            throw new Exception("Manual purchase was not stored as a user-entered completed purchase");
        string after = Find<TextBlock>(win, "JournalTradeSummary").Text;
        if (!after.Contains("1 purchase")) throw new Exception("Purchases did not show separately: " + after);
        string afterRate = Find<TextBlock>(win, "JournalTradeRate").Text;
        if (!afterRate.Contains("50%")) throw new Exception("Manual trades changed the whisper completion rate: " + afterRate);
    }

    static void ManualSaleEmptyLeague()
    {
        var now = DateTime.Now;
        using var scene = Open(history: true, seed: ledger =>
        {
            ledger.Store.Sessions.Add(Session("Kaelen", "Standard", now.AddHours(-4), now.AddHours(-3), now.AddHours(-3), 1, 0, 0));
            ledger.Store.Sessions.Add(Session("Kaelen", "Standard", now.AddHours(-2), now.AddHours(-1), now.AddHours(-1), 1, 0, 0));
        });
        var win = scene.Win;
        EnterJournal(win); Click(win, "JournalTab2"); Tick(win);
        if (Find<ComboBox>(win, "JournalTradeFilterLeague").SelectedValue as string != "Standard")
            throw new Exception("Trades did not start in the latest stored league");
        Find<TextBox>(win, "JournalAddItem").Text = "Manual League Sale";
        Find<TextBox>(win, "JournalAddAmount").Text = "3";
        Find<TextBox>(win, "JournalAddCurrency").Text = "Divine Orb";
        Click(win, "JournalAddButton"); Tick(win);
        if (!Find<TextBlock>(win, "JournalAddStatus").Text.Contains("recorded"))
            throw new Exception("Manual trade was not recorded: " + Find<TextBlock>(win, "JournalAddStatus").Text);
        var league = (string)typeof(MainWindow).GetMethod("JournalLeague", Private)!.Invoke(win, null)!;
        if (league != "Standard")
            throw new Exception("A manual fallback did not inherit the latest stored league: " + league);
        if (!Texts(Find<StackPanel>(win, "JournalTradeRows")).Any(t => t.Contains("Manual League Sale")))
            throw new Exception("A manual sale in the empty fallback league is hidden by the league filter");
        if (Find<ComboBox>(win, "JournalTradeFilterLeague").SelectedValue as string != "")
            throw new Exception("Trades league filter was not reset to All leagues after adding a manual trade");
        if (!Find<TextBlock>(win, "JournalTradeSummary").Text.StartsWith("All leagues"))
            throw new Exception("Trades summary is not scoped to All leagues after the manual fallback: " + Find<TextBlock>(win, "JournalTradeSummary").Text);
        Click(win, "JournalTab1"); Tick(win);
        if (Find<StackPanel>(win, "JournalHistoryRows").Children.Count != 3)
            throw new Exception("History did not show the manual fallback session");
        if (Find<ComboBox>(win, "JournalHistoryLeague").SelectedValue as string != "")
            throw new Exception("History league filter was not reset to All leagues after adding a manual trade");
        if (!Find<TextBlock>(win, "JournalHistoryStatus").Text.Contains("All leagues"))
            throw new Exception("History status is not scoped to All leagues after the manual fallback: " + Find<TextBlock>(win, "JournalHistoryStatus").Text);
    }

    static void TradeDelete()
    {
        var now = DateTime.Now;
        using var scene = Open(history: true, seed: ledger =>
        {
            var session = Session("Kaelen", "Standard", now.AddHours(-1), now.AddMinutes(-1), null, 0, 0, 0);
            session.Trades.Add(Trade("delete-me", now.AddMinutes(-10), true, 1));
            ledger.Store.Sessions.Add(session);
        });
        var win = scene.Win;
        EnterJournal(win); Click(win, "JournalTab2"); Tick(win);
        if (!Ready.Delete) { W1Blocked("Trade delete (DeleteTrade)"); return; }
        ClickVisual<Button>(Find<StackPanel>(win, "JournalTradeRows"), "Delete");
        Tick(win);
        if (scene.Ledger.Store.Sessions.SelectMany(s => s.Trades).Any(t => t.Id == "delete-me")) throw new Exception("Delete did not remove the trade");
        if (!Texts(Find<StackPanel>(win, "JournalTradeRows")).Any(t => t.Contains("No saved trades"))) throw new Exception("Delete left a stale row");
    }

    static void TradesOffBanner()
    {
        var now = DateTime.Now;
        var prefs = new Preferences { SaveTradeHistory = false };
        using var scene = Open(history: true, prefs: prefs, seed: ledger =>
        {
            var session = Session("Kaelen", "Standard", now.AddHours(-1), now.AddMinutes(-1), null, 0, 0, 0);
            session.Trades.Add(Trade("off-1", now.AddMinutes(-10), true, 1));
            ledger.Store.Sessions.Add(session);
        });
        var win = scene.Win;
        EnterJournal(win); Click(win, "JournalTab2"); Tick(win);
        string banner = Find<TextBlock>(win, "JournalBannerText").Text;
        if (!Find<Border>(win, "JournalBanner").IsVisible || !banner.Contains("not being saved"))
            throw new Exception("Trades category-off banner missing: " + banner);
        if (Find<StackPanel>(win, "JournalTradeRows").Children.Count != 1) throw new Exception("Existing trades were hidden when the category is off");
        if (Find<Button>(win, "JournalAddButton").IsEnabled) throw new Exception("Add trade stayed enabled while trades are off");
        if (Find<Button>(win, "JournalAddOpen").IsEnabled) throw new Exception("The primary Add trade stayed enabled while trades are off");
        if (!Find<TextBlock>(win, "JournalAddStatus").Text.Contains("not being saved"))
            throw new Exception("Add trade status was not restored while trades are off");
        var buttons = Visuals<Button>(Find<StackPanel>(win, "JournalTradeRows")).ToList();
        if (buttons.Count == 0 || buttons.Any(b => b.IsEnabled)) throw new Exception("Trade row mutations stayed enabled while trades are off");
        Click(win, "JournalTab1"); Tick(win);
        if (!Find<Button>(win, "JournalExport").IsEnabled || !Find<Button>(win, "JournalClear").IsEnabled)
            throw new Exception("Export/Clear unreachable with the trade category off");
    }

    static void AssertAddDisabled(MainWindow win, string state)
    {
        if (Find<Button>(win, "JournalAddOpen").IsEnabled)
            throw new Exception("The primary Add trade is enabled while " + state);
        if (Find<Button>(win, "JournalAddButton").IsEnabled)
            throw new Exception("The Save trade action is enabled while " + state);
        if (Find<Expander>(win, "JournalAddExpander").IsEnabled)
            throw new Exception("The manual trade form is enabled while " + state);
    }

    static void AddTradeDisabled()
    {
        using (var scene = Open(history: false))
        {
            EnterJournal(scene.Win); Click(scene.Win, "JournalTab2"); Tick(scene.Win);
            AssertAddDisabled(scene.Win, "history is off");
        }
        string folder = Directory.CreateTempSubdirectory("EmberJournalReadOnlyTrade").FullName;
        Directory.CreateDirectory(Path.Combine(folder, "Sessions"));
        File.WriteAllText(Path.Combine(folder, "Sessions", "ledger.json"), "{\"SchemaVersion\":99,\"Sessions\":[]}");
        using (var scene = Open(history: true, folder: folder))
        {
            if (!scene.Ledger.ReadOnly) throw new Exception("Future schema was not opened read-only");
            EnterJournal(scene.Win); Click(scene.Win, "JournalTab2"); Tick(scene.Win);
            AssertAddDisabled(scene.Win, "the Journal is read-only");
        }
    }

    // ---------------------------------------------------------------- Progress

    static void ProgressCampaign()
    {
        var now = DateTime.Now;
        var build = new BuildData(Goals: "Maps", Checklist:
        [
            new BuildGoal("g1", "Cap elemental resistances", true),
            new BuildGoal("g2", "Reach 100 Spirit", false),
            new BuildGoal("g3", "Buy a better bow", false)
        ]);
        using var scene = Open(history: true, build: build, seed: ledger =>
        {
            var session = Session("Kaelen", "Standard", now.AddHours(-2), now.AddMinutes(-1), null, 1, 0, 0);
            session.CampaignDone = ["a1-beira"];
            session.AtlasDone = ["Pinnacle bosses|The Arbiter of Ash", "Pinnacle bosses|Xesht, We That Are One", "Atlas mechanics|Waystones"];
            session.BuildGoalsDone = 2; session.BuildGoalsTotal = 7;
            ledger.Store.Sessions.Add(session);
        });
        var win = scene.Win;
        EnterJournal(win); Click(win, "JournalTab3"); Tick(win);
        string campaign = Find<TextBlock>(win, "JournalProgressCampaign").Text;
        if (!campaign.Contains("Act 1") || !campaign.Contains("1 of 6")) throw new Exception("Campaign snapshot count: " + campaign);
        string next = Find<TextBlock>(win, "JournalProgressNext").Text;
        if (!next.Contains("The Crowbell")) throw new Exception("Next objective: " + next);
        int atlasTotal = Atlas.Groups.Sum(g => g.entries.Count);
        if (!Find<TextBlock>(win, "JournalProgressAtlas").Text.Contains($"3 of {atlasTotal}")) throw new Exception("Atlas count: " + Find<TextBlock>(win, "JournalProgressAtlas").Text);
        string goals = Find<TextBlock>(win, "JournalProgressGoals").Text;
        if (!goals.Contains("1 of 3") || !goals.Contains("Reach 100 Spirit")) throw new Exception("Build checklist goal: " + goals);

        // The helper prefers a step whose zone matches the current area, honors rewards-only,
        // and returns null when the act is complete.
        var temp = Path.GetTempFileName();
        try
        {
            File.WriteAllText(temp, "[INFO Client 1] [SCENE] Set Source [Hunting Grounds]\n");
            var log = GameLog.Read(temp);
            var start = new HashSet<string> { "a1-beira" };
            if (Campaign.NextStep(1, start, log)?.id != "a1-crowbell") throw new Exception("NextStep did not prefer the current zone");
            var permanent = new HashSet<string>(Campaign.Acts[0].steps.Where(s => s.permanent).Select(s => s.id));
            if (Campaign.NextStep(1, permanent, permanentOnly: true) != null) throw new Exception("NextStep ignored permanentOnly at the end of the rewards");
            var all = new HashSet<string>(Campaign.Acts[0].steps.Select(s => s.id));
            if (Campaign.NextStep(1, all) != null) throw new Exception("NextStep returned a step for a complete act");
        }
        finally { File.Delete(temp); }
    }

    static void ProgressSnapshotFallback()
    {
        var now = DateTime.Now;
        var act2 = Campaign.Acts[1];
        using var scene = Open(history: true, seed: ledger =>
        {
            var snapshot = Session("Kaelen", "Standard", now.AddHours(-3), now.AddHours(-2), now.AddHours(-2), 2, 0, 0);
            snapshot.CampaignDone = [act2.steps[0].id];
            snapshot.AtlasDone = ["A|1"];
            snapshot.BuildGoalsDone = 1; snapshot.BuildGoalsTotal = 4;
            ledger.Store.Sessions.Add(snapshot);
            // A manual fallback is newer but carries no log start or snapshot; it must not win.
            ledger.Store.Sessions.Add(new LedgerSession
            {
                Id = "manual-fallback", Character = "Kaelen", League = "",
                StartedAt = now.AddMinutes(-40), LastSeenAt = now.AddMinutes(-30)
            });
        });
        var win = scene.Win;
        EnterJournal(win); Click(win, "JournalTab3"); Tick(win);
        string campaign = Find<TextBlock>(win, "JournalProgressCampaign").Text;
        if (!campaign.Contains("Act 2") || !campaign.Contains("1 of"))
            throw new Exception("Progress did not take the snapshot act while the log is empty: " + campaign);
        string next = Find<TextBlock>(win, "JournalProgressNext").Text;
        if (!next.Contains(act2.steps[1].title))
            throw new Exception("Next objective did not follow the snapshot act: " + next);
        if (!Find<TextBlock>(win, "JournalProgressGoals").Text.Contains("1 of 4"))
            throw new Exception("Snapshot build goals were hidden by the manual fallback: " + Find<TextBlock>(win, "JournalProgressGoals").Text);
        var timeline = Texts(Find<StackPanel>(win, "JournalProgressTimeline"));
        if (!timeline.Any(t => t.Contains("first saved snapshot")) || timeline.Count > 2
            || timeline.Any(t => t.Contains("campaign") && t.Contains("-")))
            throw new Exception("Manual fallbacks created fake snapshot deltas: " + string.Join(" | ", timeline));
    }

    static void ProgressGoalsAndDelta()
    {
        var now = DateTime.Now;
        using var scene = Open(history: true, seed: ledger =>
        {
            var older = Session("Kaelen", "Standard", now.AddHours(-6), now.AddHours(-5), now.AddHours(-5), 0, 0, 0);
            older.CampaignDone = ["a1-beira"]; older.AtlasDone = ["A|1"]; older.BuildGoalsDone = 1; older.BuildGoalsTotal = 5;
            var newer = Session("Kaelen", "Standard", now.AddHours(-2), now.AddMinutes(-1), null, 0, 0, 0);
            newer.CampaignDone = ["a1-beira", "a1-crowbell", "a1-king"]; newer.AtlasDone = ["A|1", "A|2"]; newer.BuildGoalsDone = 2; newer.BuildGoalsTotal = 5;
            var miraOlder = Session("Mira", "Standard", now.AddHours(-8), now.AddHours(-7), now.AddHours(-7), 0, 0, 0);
            miraOlder.CampaignDone = ["a1-beira", "a1-crowbell", "a1-king"]; miraOlder.AtlasDone = ["A|1", "A|2"]; miraOlder.BuildGoalsDone = 2; miraOlder.BuildGoalsTotal = 5;
            var miraNewer = Session("Mira", "Standard", now.AddHours(-1), now.AddMinutes(-30), now.AddMinutes(-30), 0, 0, 0);
            miraNewer.CampaignDone = ["a1-beira"]; miraNewer.AtlasDone = ["A|1"]; miraNewer.BuildGoalsDone = 1; miraNewer.BuildGoalsTotal = 5;
            ledger.Store.Sessions.Add(older); ledger.Store.Sessions.Add(newer); ledger.Store.Sessions.Add(miraOlder); ledger.Store.Sessions.Add(miraNewer);
        });
        var deltas = MainWindow.JournalDeltas(scene.Ledger.Store.Sessions.Where(s => s.Character == "Kaelen"));
        if (deltas.Length != 2 || !deltas[0].Baseline) throw new Exception("JournalDeltas baseline missing");
        if (deltas[1].Campaign != 2 || deltas[1].Atlas != 1 || deltas[1].Goals != 1)
            throw new Exception($"JournalDeltas expected +2/+1/+1, saw +{deltas[1].Campaign}/+{deltas[1].Atlas}/+{deltas[1].Goals}");
        var win = scene.Win;
        EnterJournal(win); Click(win, "JournalTab3"); Tick(win);
        if (!Texts(Find<StackPanel>(win, "JournalProgressTimeline")).Any(t => t.Contains("+2 campaign") && t.Contains("+1 atlas")))
            throw new Exception("Progress timeline lacks the +2 campaign delta");
        if (!Find<TextBlock>(win, "JournalProgressGoals").Text.Contains("2 of 5")) throw new Exception("Snapshot build-goal state missing: " + Find<TextBlock>(win, "JournalProgressGoals").Text);
        Find<ComboBox>(win, "JournalProgressCharacter").SelectedValue = "Mira"; Tick(win);
        var miraText = Texts(Find<StackPanel>(win, "JournalProgressTimeline"));
        if (!miraText.Any(t => t.Contains("-2 campaign") && t.Contains("-1 atlas")))
            throw new Exception("Negative progress delta did not render as -2/-1: " + string.Join(" | ", miraText));
        if (miraText.Any(t => t.Contains("+-"))) throw new Exception("Negative progress delta rendered as +-1");
    }

    static void ProgressLinks()
    {
        var now = DateTime.Now;
        using var scene = Open(history: true, seed: ledger => ledger.Store.Sessions.Add(Session("Kaelen", "Standard", now.AddHours(-1), now.AddMinutes(-1), null, 0, 0, 0)));
        var win = scene.Win;
        EnterJournal(win); Click(win, "JournalTab3"); Tick(win);
        Click(win, "JournalOpenCampaign"); Tick(win);
        if (Find<FrameworkElement>(win, "Inspector").Visibility != Visibility.Visible) throw new Exception("Open campaign guide did not open Game context");
        Click(win, "NavContinuity"); Tick(win);
        Click(win, "JournalTab3"); Click(win, "JournalOpenBuild"); Tick(win);
        if (Find<FrameworkElement>(win, "Editor").Visibility != Visibility.Visible) throw new Exception("Open My build did not open the build editor");
    }

    // ---------------------------------------------------------------- Renders

    static void Renders()
    {
        var now = DateTime.Now;
        using (var scene = Open(history: true))
        {
            EnterJournal(scene.Win);
            Render(scene.Win, "journal-empty");
        }
        using (var scene = Open(history: true, seed: ledger => ledger.Store.Sessions.Add(Session("Kaelen", "Standard", now.AddHours(-2), now.AddMinutes(-1), null, 6, 4, 3))))
        {
            var win = scene.Win;
            EnterJournal(win);
            Render(win, "journal-session");
            Compact(win);
            if (Find<UniformGrid>(win, "JournalTabs").Columns != 2) throw new Exception("Journal tabs did not wrap at 360 px");
            Render(win, "journal-session-compact");
        }
        using (var scene = Open(history: true, seed: ledger =>
        {
            for (int i = 0; i < 8; i++)
            {
                var session = Session(i % 2 == 0 ? "Kaelen" : "Mira", "Standard", now.AddHours(-i * 4 - 4), now.AddHours(-i * 4 - 1), now.AddHours(-i * 4 - 1), 2 + i % 3, 1, i % 2);
                session.CampaignDone = ["a1-beira", "a1-crowbell"]; session.AtlasDone = ["A|1"]; session.BuildGoalsDone = 2; session.BuildGoalsTotal = 5;
                ledger.Store.Sessions.Add(session);
            }
        }))
        {
            var win = scene.Win;
            EnterJournal(win); Click(win, "JournalTab1"); Tick(win);
            Render(win, "journal-history");
            Compact(win);
            Render(win, "journal-history-compact");
        }
        using (var scene = Open(history: true, seed: ledger =>
        {
            var session = Session("Kaelen", "Standard", now.AddHours(-2), now.AddMinutes(-1), null, 3, 6, 2);
            for (int i = 0; i < 6; i++) session.Trades.Add(Trade("render" + i, now.AddMinutes(-i - 5), i % 2 == 0, i % 3));
            session.Trades.Add(new LedgerTrade
            {
                Id = "render-long", At = now.AddMinutes(-3), Incoming = true,
                Item = "A Very Long Item Name That Should Wrap Safely On Compact Widths",
                Amount = 123.45m, Currency = "Exalted Orb", ActualAmount = 1234.56m, ActualCurrency = "Divine Orb",
                State = TradeState.Completed, PriceSource = LedgerPriceSource.UserEdited, UserEdited = true
            });
            ledger.Store.Sessions.Add(session);
        }))
        {
            var win = scene.Win;
            EnterJournal(win); Click(win, "JournalTab2"); Tick(win);
            Render(win, "journal-trades");
            Find<FrameworkElement>(win, "JournalAddExpander").BringIntoView(); Tick(win); Render(win, "journal-trades-add");
            ClickVisual<Button>(Find<StackPanel>(win, "JournalTradeRows"), "Edit"); Tick(win);
            Find<FrameworkElement>(win, "JournalTradeEditPanel").BringIntoView(); Tick(win); Render(win, "journal-trades-edit");
            Click(win, "JournalTradeEditCancel"); Tick(win);
            Find<ScrollViewer>(win, "JournalScroll").ScrollToHome(); Tick(win);
            Compact(win);
            Render(win, "journal-trades-compact");
            Find<StackPanel>(win, "JournalTradeRows").BringIntoView(); Tick(win);
            Render(win, "journal-trades-compact-row");
        }
        using (var scene = Open(history: true, seed: ledger =>
        {
            var older = Session("Kaelen", "Standard", now.AddHours(-8), now.AddHours(-7), now.AddHours(-7), 2, 0, 0);
            older.CampaignDone = ["a1-beira"]; older.AtlasDone = ["A|1"]; older.BuildGoalsDone = 1; older.BuildGoalsTotal = 5;
            var newer = Session("Kaelen", "Standard", now.AddHours(-2), now.AddMinutes(-1), null, 4, 2, 1);
            newer.CampaignDone = ["a1-beira", "a1-crowbell", "a1-king"]; newer.AtlasDone = ["A|1", "A|2"]; newer.BuildGoalsDone = 2; newer.BuildGoalsTotal = 5;
            ledger.Store.Sessions.Add(older); ledger.Store.Sessions.Add(newer);
        }))
        {
            var win = scene.Win;
            EnterJournal(win); Click(win, "JournalTab3"); Tick(win);
            Render(win, "journal-progress");
            Compact(win);
            Render(win, "journal-progress-compact");
        }
    }

    // ---------------------------------------------------------------- Fixtures and harness

    static LedgerSession Session(string character, string league, DateTime start, DateTime lastSeen, DateTime? closed, int maps, int incomingCompleted, int evaluations, string notes = "")
    {
        var session = new LedgerSession
        {
            Id = Guid.NewGuid().ToString("N")[..12],
            Character = character,
            Class = "Ranger",
            Level = 90,
            League = league,
            StartedAt = start,
            LastSeenAt = lastSeen,
            ClosedAt = closed,
            EndedReason = closed == null ? EndedReason.Unknown : EndedReason.GameClosed,
            LogSessionStart = start,
            Notes = notes
        };
        for (int i = 0; i < maps; i++)
            session.Maps.Add(new LedgerMapRun
            {
                Key = session.Id + "-map-" + i, Zone = "Map " + (i + 1), AreaLevel = 80,
                DurationSeconds = 420 + i * 15, FinishedAt = start.AddMinutes((i + 1) * 7)
            });
        int trades = Math.Max(incomingCompleted, 0);
        for (int i = 0; i < trades; i++)
            session.Trades.Add(new LedgerTrade
            {
                Id = session.Id + "-trade-" + i, At = start.AddMinutes(i + 1), Incoming = true, Item = "Saved Item " + i,
                Amount = i + 1, Currency = "Exalted Orb", State = i == 0 ? TradeState.Completed : TradeState.Pending,
                PriceSource = LedgerPriceSource.ListedWhisper
            });
        if (trades > 0) session.Trades[0].State = TradeState.Completed;
        for (int i = 0; i < evaluations; i++)
            session.Evaluations.Add(new LedgerEvaluation
            {
                Id = session.Id + "-eval-" + i, At = start.AddMinutes(i + 1), Kind = EvaluationKind.PriceCheck, Item = "Evaluated " + i
            });
        session.CampaignDone = ["a1-beira", "a1-crowbell"];
        session.AtlasDone = ["Pinnacle bosses|The Arbiter of Ash", "Atlas mechanics|Waystones"];
        session.BuildGoalsDone = 3; session.BuildGoalsTotal = 7;
        return session;
    }

    static LedgerTrade Trade(string id, DateTime at, bool incoming, int state)
    {
        decimal amount = (id.GetHashCode() & 7) + 1;
        return new LedgerTrade
        {
            Id = id, At = at, Incoming = incoming, Item = id.StartsWith("m") ? "Mira Item " + id : "Kaelen Item " + id,
            Amount = amount, Currency = incoming ? "Exalted Orb" : "Divine Orb",
            State = state switch { 1 => TradeState.Completed, 2 => TradeState.Cancelled, _ => TradeState.Pending },
            PriceSource = LedgerPriceSource.ListedWhisper
        };
    }

    sealed class Scene : IDisposable
    {
        public MainWindow Win = null!;
        public string Folder = "";
        public SessionLedger Ledger = null!;
        bool folderDeleted;
        public void Dispose()
        {
            CloseWindow(Win);
            DisposeFolder();
        }
        public void DisposeFolder()
        {
            if (folderDeleted) return;
            folderDeleted = true;
            try { if (Directory.Exists(Folder)) Directory.Delete(Folder, true); } catch { }
        }
    }

    static Scene Open(bool history, Action<SessionLedger> seed = null, Preferences prefs = null, string pinned = "Kaelen", BuildData build = null, string folder = null, string logPath = null, bool includeArea = true, bool includeCharacter = true)
    {
        string actual = folder ?? Directory.CreateTempSubdirectory("EmberJournal").FullName;
        Profile.StorageFolder = actual;
        if (seed != null)
        {
            var seeded = new SessionLedger(Path.Combine(actual, "Sessions", "ledger.json"));
            seeded.Configure(true, new LedgerPolicy(RetentionSessions: 500));
            seed(seeded);
            // Write the fixture directly: the UI checks page through 120 sessions, more than the
            // v1 save-time prune keeps, and seeding must not depend on W1's retention policy.
            Directory.CreateDirectory(Path.Combine(actual, "Sessions"));
            File.WriteAllText(seeded.FilePath, JsonSerializer.Serialize(seeded.Store, new JsonSerializerOptions { WriteIndented = true }));
        }
        var options = (prefs ?? new Preferences()) with { SaveSessionHistory = history };
        var profile = new Profile(
            Secret: "",
            Log: logPath ?? Path.Combine(actual, "no-client.txt"),
            IncludeArea: includeArea,
            IncludeCharacter: includeCharacter,
            Pinned: pinned,
            Options: options,
            Builds: build == null ? null : new Dictionary<string, BuildData> { [pinned] = build });
        var win = new MainWindow(profile, null, null)
        {
            RefreshModels = false, PersistBounds = false, Startup = new NoopStartupRegistration(),
            ShowActivated = false, ShowInTaskbar = false, Left = -4000
        };
        win.Show();
        Tick(win);
        var ledger = (SessionLedger)typeof(MainWindow).GetField("ledger", Private)!.GetValue(win)!;
        return new Scene { Win = win, Folder = actual, Ledger = ledger };
    }

    static void CloseWindow(MainWindow win)
    {
        try
        {
            typeof(MainWindow).GetField("exiting", Private)?.SetValue(win, true);
            win.Close();
        }
        catch { }
    }

    static void EnterJournal(MainWindow win) { Click(win, "NavContinuity"); Tick(win); }

    static void Compact(MainWindow win)
    {
        var field = typeof(MainWindow).GetField("profile", Private)!;
        var profile = (Profile)field.GetValue(win)!;
        field.SetValue(win, profile with { Options = profile.Prefs with { Compact = true } });
        typeof(MainWindow).GetMethod("ApplyDisplay", Private)!.Invoke(win, null);
        Tick(win);
        if (win.Width != 360) throw new Exception("Compact width is not 360: " + win.Width);
    }

    static void Tick(Window win) => win.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    static void Click(MainWindow win, string name) => Find<Button>(win, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    static void ClickVisual<T>(DependencyObject root, string text) where T : Button
    {
        var button = Visuals<T>(root).FirstOrDefault(b => (b.Content as string) == text)
            ?? throw new Exception($"No {text} button under {root}");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    static T Find<T>(MainWindow win, string name) where T : class =>
        win.FindName(name) as T ?? throw new Exception("Missing Journal control: " + name);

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

    static void Render(MainWindow win, string name)
    {
        Tick(win); win.UpdateLayout();
        var bmp = new RenderTargetBitmap((int)win.ActualWidth, (int)win.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(win);
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
        Directory.CreateDirectory("obj");
        using var stream = File.Create("obj/" + name + ".png"); enc.Save(stream);
    }
}
