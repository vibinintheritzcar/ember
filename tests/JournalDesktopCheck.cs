#nullable enable
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Ember;

/// W2 desktop checks: the Journal settings reach the ledger policy, explicit price checks and
/// compares record one row per item, and clear resets the live pace. Run by DesktopCheck (W4 dispatch).
/// A check that throws NotImplementedException from a SessionLedger.Continuity stub is reported as a
/// W1 dependency. Run(true) permits those during pre-W1 development; the shipping Run() fails instead,
/// so a stub can never hide a regression. Every other exception always fails the suite.
public static class JournalDesktopCheck
{
    const string TestRing = "Item Class: Rings\nRarity: Rare\nTest Ring\nGold Ring\n--------\n+50 to maximum Life\n+10% to Fire Resistance";
    const string OtherRing = "Item Class: Rings\nRarity: Rare\nOther Ring\nGold Ring\n--------\n+25 to maximum Life\n+12% to Fire Resistance";
    const string ThirdRing = "Item Class: Rings\nRarity: Rare\nThird Ring\nGold Ring\n--------\n+30 to maximum Life";
    const string PasteCandidate = "Item Class: Rings\nRarity: Rare\nPasted Candidate\nGold Ring\n--------\n+40 to maximum Life";
    const string PastedEquipped = "Item Class: Rings\nRarity: Rare\nPasted Equipped\nGold Ring\n--------\n+45 to maximum Life";
    const string UseBCandidate = "Item Class: Rings\nRarity: Rare\nUse B Candidate\nGold Ring\n--------\n+35 to maximum Life";
    static readonly List<string> Failed = [];
    static readonly List<string> Blocked = [];

    sealed class JournalStubHttp : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
    }

    sealed class JournalTestGame : GameInput
    {
        public string HoveredText = TestRing;
        public override nint GameWindow() => 1;
        public override Task<string> CopyHovered(nint target) => Task.FromResult(HoveredText);
    }

    public static void Run(bool allowW1Stubs = false)
    {
        Failed.Clear();
        Blocked.Clear();
        var previousStorage = Profile.StorageFolder;
        if (!previousStorage.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase))
            throw new Exception("Journal desktop storage is not isolated under the temporary folder: " + previousStorage);
        _ = Application.Current ?? new Application();
        var folder = Directory.CreateTempSubdirectory("EmberJournalCheck");
        var storage = Path.Combine(folder.FullName, "storage");
        Profile.StorageFolder = storage;
        var trade = new TradeFixture();
        var tradeFolder = TradeFixture.Seed();
        var profile = new Profile("openrouter/free", Secret: "", Log: Path.Combine(folder.FullName, "none"), Pinned: "Kaelen",
            Options: new Preferences(Research: false, League: "Standard", Toggle: "U", Analyze: "J", Capture: "I", Pass: "K", Price: "O"));
        var win = new MainWindow(profile, new Journal(folder.FullName), new Router(new HttpClient(new JournalStubHttp())))
        {
            Game = new JournalTestGame(),
            RefreshModels = false,
            PersistBounds = false,
            Startup = new NoopStartupRegistration(),
            Prices = new Market(new HttpClient(trade), tradeFolder),
            Lookups = new Knowledge(new HttpClient(trade)),
            ShowActivated = false,
            ShowInTaskbar = false,
            Left = -4000
        };
        win.Show();
        void Tick() => win.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        T Find<T>(string name) => (T)win.FindName(name)!;
        void Click(string name) => Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Render(string name)
        {
            win.UpdateLayout();
            Directory.CreateDirectory("obj");
            var bmp = new RenderTargetBitmap((int)win.ActualWidth, (int)win.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(win);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var stream = File.Create("obj/" + name + ".png");
            enc.Save(stream);
        }
        object? Private(string name, params object?[] args) =>
            typeof(MainWindow).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(win, args);
        SessionLedger Ledger() => (SessionLedger)typeof(MainWindow).GetField("ledger", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(win)!;
        T Field<T>(string name) => (T)typeof(MainWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(win)!;
        void SetField(string name, object? value) =>
            typeof(MainWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(win, value);
        Profile CurrentProfile() => Field<Profile>("profile");
        void Repoint(Profile next) => SetField("profile", next);
        void OpenSettings()
        {
            Click("NavSettings");
            Tick();
        }
        void SetJournalSettings(bool master, bool trades, bool evaluations, bool notes, int retention)
        {
            OpenSettings();
            Find<CheckBox>("SaveSessionHistory").IsChecked = master;
            Find<CheckBox>("SaveTradeHistory").IsChecked = trades;
            Find<CheckBox>("SaveItemEvaluations").IsChecked = evaluations;
            Find<CheckBox>("SaveSessionNotes").IsChecked = notes;
            Find<ComboBox>("HistoryRetention").SelectedValue = retention;
            Tick();
            Click("SaveSettings");
            Tick();
            if (Find<FrameworkElement>("Notice").IsVisible) throw new Exception("Saving Journal settings failed: " + Find<TextBlock>("Notice").Text);
            if (!Find<FrameworkElement>("Chat").IsVisible) throw new Exception("Save did not return to Chat");
        }
        List<LedgerEvaluation> Evaluations() => Ledger().Store.Sessions.SelectMany(s => s.Evaluations).ToList();
        bool WaitForPriceResult()
        {
            var until = DateTime.UtcNow.AddSeconds(8);
            var field = typeof(MainWindow).GetField("lastPrice", BindingFlags.Instance | BindingFlags.NonPublic)!;
            while (DateTime.UtcNow < until)
            {
                Tick();
                if (field.GetValue(win) != null) return true;
                Thread.Sleep(20);
            }
            return field.GetValue(win) != null;
        }
        void PriceCheck(string raw)
        {
            typeof(MainWindow).GetField("lastPrice", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(win, null);
            Private("PriceHovered", raw);
            if (!WaitForPriceResult()) throw new Exception("The fake trade site did not complete the price check");
            Tick();
            Private("CloseCard");
            Tick();
        }
        void SeedLogSession()
        {
            var logPath = Path.Combine(folder.FullName, "Client.txt");
            File.WriteAllText(logPath, string.Join("\n",
            [
                "2026/12/13 05:00:00 1 1 [INFO Client 77] : Kaelen (Deadeye) is now level 85",
                "2026/12/13 05:00:00 2 1 [DEBUG Client 77] Generating level 75 area \"MapMire\"",
                "2026/12/13 05:00:00 3 1 [INFO Client 77] : You have entered Mire.",
                "2026/12/13 05:04:00 4 1 [INFO Client 77] : You have entered Hideout.",
                "2026/12/13 05:05:00 5 1 [DEBUG Client 77] Generating level 80 area \"MapSteppe\"",
                "2026/12/13 05:05:00 6 1 [INFO Client 77] : You have entered Steppe.",
                "2026/12/13 05:11:00 7 1 [INFO Client 77] : You have entered Hideout.",
                "2026/12/13 05:12:00 8 1 [INFO Client 77] @From BuyerAlpha: Hi, I would like to buy your Storm Band listed for 15 exalted in Standard"
            ]));
            SetJournalSettings(master: true, trades: true, evaluations: true, notes: true, retention: 100);
            Repoint(CurrentProfile() with { Log = logPath, IncludeArea = true });
            Private("ReadArea");
            Tick();
            if (Ledger().Store.Sessions.Count != 1) throw new Exception("History did not ingest the fixture session: " + Ledger().Store.Sessions.Count);
        }
        static string LogLine(DateTime at, int pid, string body) =>
            at.ToString("yyyy/MM/dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) + " 1 1 [INFO Client " + pid + "] " + body;
        /// The Mark sold / Cancel buttons the HUD builds for an incoming whisper.
        Button? WhisperButton(string label) =>
            Find<StackPanel>("WhisperRows").Children.OfType<StackPanel>()
                .SelectMany(row => row.Children.OfType<WrapPanel>())
                .SelectMany(panel => panel.Children.OfType<Button>())
                .FirstOrDefault(button => Equals(button.Content, label));
        void RequireDomain()
        {
            // Summarize is a pure W1-only aggregate: calling it on an empty store proves the domain is
            // implemented without creating a session, trade or evaluation.
            SessionLedger.Summarize(Array.Empty<LedgerSession>());
        }

        try
        {
            Check("SettingsPersist", () =>
            {
                SetJournalSettings(master: true, trades: false, evaluations: true, notes: false, retention: 250);
                OpenSettings();
                if (Find<CheckBox>("SaveSessionHistory").IsChecked != true
                    || Find<CheckBox>("SaveTradeHistory").IsChecked != false
                    || Find<CheckBox>("SaveItemEvaluations").IsChecked != true
                    || Find<CheckBox>("SaveSessionNotes").IsChecked != false
                    || Find<ComboBox>("HistoryRetention").SelectedValue is not int keep || keep != 250)
                    throw new Exception("Journal settings did not survive a save and reopen");
                if (CurrentProfile().Prefs.SaveTradeHistory || CurrentProfile().Prefs.SaveSessionNotes
                    || !CurrentProfile().Prefs.SaveItemEvaluations || CurrentProfile().Prefs.HistoryRetentionSessions != 250)
                    throw new Exception("Preferences did not store the Journal toggles or retention");
                var retentionBox = Find<ComboBox>("HistoryRetention");
                retentionBox.BringIntoView();
                Tick();
                win.UpdateLayout();
                Render("journal-settings");
                // Compact 360 px render of the same group; restore the 440 px layout afterwards.
                Find<CheckBox>("Small").IsChecked = true;
                Tick();
                Click("SaveSettings");
                Tick();
                OpenSettings();
                Find<ComboBox>("HistoryRetention").BringIntoView();
                Tick();
                win.UpdateLayout();
                Render("journal-settings-compact");
                Find<CheckBox>("Small").IsChecked = false;
                Tick();
                Click("SaveSettings");
                Tick();
                if (win.Width < 400) throw new Exception("Settings did not restore the 440 px window width");
            });

            Check("PolicyReachesLedger", () =>
            {
                SetJournalSettings(master: true, trades: false, evaluations: true, notes: false, retention: 500);
                var ledger = Ledger();
                var expected = new LedgerPolicy(SaveTrades: false, SaveEvaluations: true, SaveNotes: false, RetentionSessions: 500);
                if (!ledger.Enabled) throw new Exception("Enabling the master did not enable the ledger");
                if (ledger.Policy != expected) throw new Exception($"Ledger policy mismatch: {ledger.Policy}");
                SetJournalSettings(master: false, trades: true, evaluations: false, notes: true, retention: 50);
                if (ledger.Enabled) throw new Exception("Disabling the master left the ledger enabled");
                var off = new LedgerPolicy(SaveTrades: true, SaveEvaluations: false, SaveNotes: true, RetentionSessions: 50);
                if (ledger.Policy != off) throw new Exception($"Disabled ledger policy mismatch: {ledger.Policy}");
            });

            Check("RetentionClamps", () =>
            {
                var clamp = typeof(MainWindow).GetMethod("ClampRetention", BindingFlags.Static | BindingFlags.NonPublic)
                    ?? throw new Exception("ClampRetention is missing");
                int Clamp(int value) => (int)clamp.Invoke(null, [value])!;
                if (Clamp(999) != 500 || Clamp(300) != 250 || Clamp(7) != 50 || Clamp(100) != 100)
                    throw new Exception($"Retention clamp is wrong: 999→{Clamp(999)} 300→{Clamp(300)} 7→{Clamp(7)}");
                // A stale profile value must be shown and saved as the nearest documented choice.
                Repoint(CurrentProfile() with { Options = CurrentProfile().Prefs with { HistoryRetentionSessions = 999 } });
                OpenSettings();
                if (Find<ComboBox>("HistoryRetention").SelectedValue is not int selected || selected != 500)
                    throw new Exception("Settings did not clamp a stale retention of 999 to 500");
                Click("SaveSettings");
                Tick();
                if (CurrentProfile().Prefs.HistoryRetentionSessions != 500)
                    throw new Exception("Saving did not persist the clamped retention: " + CurrentProfile().Prefs.HistoryRetentionSessions);
            });

            Check("KeyHintSaysCtrl8", () =>
            {
                Private("ConfigureKeys");
                Tick();
                if (!Find<TextBlock>("KeyHint").Text.Contains("Ctrl+1 to Ctrl+8"))
                    throw new Exception("Key hint still hides the Journal shortcut: " + Find<TextBlock>("KeyHint").Text);
            });

            Check("SeedLiveSession", SeedLogSession);

            Check("BuildGoalsSnapshot", () =>
            {
                RequireDomain();
                Repoint(CurrentProfile() with
                {
                    Builds = new()
                    {
                        ["Kaelen"] = new BuildData(Checklist: [new BuildGoal("g1", "Cap fire resistance", true), new BuildGoal("g2", "Buy Ingenuity", false)])
                    }
                });
                Private("RenderInspector");
                Tick();
                var session = Ledger().Store.Sessions.Single(s => s.Character == "Kaelen");
                if (session.BuildGoalsDone != 1 || session.BuildGoalsTotal != 2)
                    throw new Exception($"Build goals did not reach the ledger: {session.BuildGoalsDone}/{session.BuildGoalsTotal}");
            });

            Check("PriceCheckRecordsOne", () =>
            {
                RequireDomain();
                PriceCheck(TestRing);
                var rows = Evaluations().Where(e => e.Kind == EvaluationKind.PriceCheck).ToList();
                if (rows.Count != 1) throw new Exception("A price check recorded " + rows.Count + " rows");
                if (rows[0].Item != "Test Ring") throw new Exception("Price check row item was '" + rows[0].Item + "'");
                if (rows[0].Result is not { Length: > 0 } result || !result.Contains("median of"))
                    throw new Exception("Price check row lost the result band: " + rows[0].Result);
            });

            Check("PriceCheckRepeatUpdates", () =>
            {
                RequireDomain();
                PriceCheck(TestRing);
                var rows = Evaluations().Where(e => e.Kind == EvaluationKind.PriceCheck).ToList();
                if (rows.Count != 1) throw new Exception("A repeated price check added a second row: " + rows.Count);
            });

            Check("CompareRecordsOne", () =>
            {
                RequireDomain();
                Private("EnsureGear");
                var gearStore = Field<Inventory>("gearStore");
                gearStore.Equipped["Ring"] = OtherRing;
                SetField("item", "");
                Private("SetItem", TestRing);
                Tick();
                var rows = Evaluations().Where(e => e.Kind == EvaluationKind.Compare).ToList();
                if (rows.Count != 1) throw new Exception("Setting candidate B recorded " + rows.Count + " compare rows");
                if (rows[0].Item != "Test Ring") throw new Exception("Compare row item was '" + rows[0].Item + "'");
                if (rows[0].Result == null) throw new Exception("Compare row lost the verdict");
                var note = rows[0].Note;
                if (note == null || !note.Contains("Other Ring"))
                    throw new Exception("Compare row did not name the equipped item: " + note);
            });

            Check("CompareRepeatUpdates", () =>
            {
                RequireDomain();
                Private("SetItem", TestRing);
                Tick();
                var rows = Evaluations().Where(e => e.Kind == EvaluationKind.Compare).ToList();
                if (rows.Count != 1) throw new Exception("Repeating the same candidate added a compare row: " + rows.Count);
            });

            Check("PasteBRecordsCompare", () =>
            {
                RequireDomain();
                Private("EnsureGear");
                var gearStore = Field<Inventory>("gearStore");
                gearStore.Equipped["Ring"] = OtherRing;
                Private("SetItem", PasteCandidate);
                Tick();
                var before = Evaluations().Single(e => e.Kind == EvaluationKind.Compare && e.Item == "Pasted Candidate");
                if (before.Note != "vs Other Ring") throw new Exception("AutoCompare did not seed the paste-B case: " + before.Note);
                try { Clipboard.SetText(PastedEquipped); }
                catch (System.Runtime.InteropServices.COMException ex) { throw new Exception("Clipboard unavailable for the paste-B check", ex); }
                Private("PasteItem", Find<Button>("PasteRight"), new RoutedEventArgs());
                Tick();
                var rows = Evaluations().Where(e => e.Kind == EvaluationKind.Compare && e.Item == "Pasted Candidate").ToList();
                if (rows.Count != 1) throw new Exception("Paste B added or removed compare rows: " + rows.Count);
                if (rows[0].Note != "vs Pasted Equipped") throw new Exception("Paste B did not update the compare note: " + rows[0].Note);
            });

            Check("UseBRecordsCompare", () =>
            {
                RequireDomain();
                Private("EnsureGear");
                SetField("item", UseBCandidate);
                SetField("comparison", "");
                SetField("savedSlot", null);
                Private("DrawItems");
                Tick();
                var list = Find<StackPanel>("EquippedList");
                var useB = list.Children.OfType<DockPanel>()
                    .SelectMany(row => row.Children.OfType<Button>())
                    .FirstOrDefault(button => Equals(button.Content, "Use B"));
                if (useB == null) throw new Exception("The equipped slot is missing its Use B action");
                useB.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Tick();
                var rows = Evaluations().Where(e => e.Kind == EvaluationKind.Compare && e.Item == "Use B Candidate").ToList();
                if (rows.Count != 1) throw new Exception("Use B recorded " + rows.Count + " compare rows");
                if (rows[0].Note != "vs Other Ring") throw new Exception("Use B lost the equipped title: " + rows[0].Note);
            });

            Check("RenderDoesNotRecord", () =>
            {
                RequireDomain();
                int before = Evaluations().Count;
                Click("ToolsButton");
                Tick();
                Private("DrawItems");
                Click("Tab1");
                Click("Tab2");
                Click("Tab3");
                Click("Tab0");
                Tick();
                Private("DrawItems");
                Tick();
                if (Evaluations().Count != before)
                    throw new Exception("Rendering or switching tabs recorded an evaluation");
            });

            Check("DisabledEvaluationWritesNothing", () =>
            {
                RequireDomain();
                SetJournalSettings(master: true, trades: true, evaluations: false, notes: true, retention: 100);
                int before = Evaluations().Count;
                PriceCheck(ThirdRing);
                Private("SetItem", ThirdRing);
                Tick();
                if (Evaluations().Count != before)
                    throw new Exception("Disabled item evaluations were still written");
            });

            Check("RecapAppendsJournalCounts", () =>
            {
                RequireDomain();
                SetJournalSettings(master: true, trades: true, evaluations: true, notes: true, retention: 100);
                var session = Ledger().OpenSessionFor("Kaelen");
                if (session == null) throw new Exception("The fixture session is not open in the ledger");
                var stats = SessionLedger.Stats(session, DateTime.Now);
                Click("CopyRecap");
                Tick();
                var text = "";
                try { text = Clipboard.GetText(); }
                catch (System.Runtime.InteropServices.COMException) { return; }
                if (stats.Evaluations > 0 && !text.Contains("Evaluations: " + stats.Evaluations))
                    throw new Exception("Recap is missing the evaluation count: " + text);
                if (stats.BuildGoalsTotal > 0 && !text.Contains($"Build goals: {stats.BuildGoalsDone}/{stats.BuildGoalsTotal}"))
                    throw new Exception("Recap is missing the build goal count: " + text);
                if (text.Contains("Buyer")) throw new Exception("Recap leaked a seller name");
            });

            Check("HistoryOffReadKeepsBackup", () =>
            {
                SetJournalSettings(master: false, trades: true, evaluations: true, notes: true, retention: 100);
                var ledger = Ledger();
                var file = ledger.FilePath;
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                if (File.Exists(file + ".bak")) File.Delete(file + ".bak");
                var saved = new SessionStore
                {
                    SchemaVersion = 1,
                    UpdatedAt = DateTime.Now.AddMinutes(-5),
                    Sessions =
                    [
                        new LedgerSession
                        {
                            Id = "fixture-off",
                            Character = "Kaelen",
                            League = "Standard",
                            StartedAt = DateTime.Now.AddMinutes(-30),
                            LogSessionStart = DateTime.Now.AddMinutes(-30),
                            LastSeenAt = DateTime.Now.AddMinutes(-5)
                        }
                    ]
                };
                File.WriteAllText(file, System.Text.Json.JsonSerializer.Serialize(saved, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
                // Take the load path again as a fresh app would, with history off.
                typeof(SessionLedger).GetProperty("Loaded")!.GetSetMethod(true)!.Invoke(ledger, [false]);
                typeof(SessionLedger).GetProperty("Store")!.GetSetMethod(true)!.Invoke(ledger, [new SessionStore()]);
                Private("DrawSessionHistory");
                Tick();
                if (File.Exists(file + ".bak"))
                    throw new Exception("Reading history with history off created or updated ledger.json.bak");
                if (ledger.Store.Sessions.Count != 1)
                    throw new Exception("Read-only history did not load the stored session");
                SetJournalSettings(master: true, trades: true, evaluations: true, notes: true, retention: 100);
            });

            Check("PinnedLedgerOwner", () =>
            {
                // Pinned to Kaelen, but the log shows Mira playing a map and receiving a whisper.
                if (CurrentProfile().Pinned != "Kaelen") throw new Exception("The fixture profile is not pinned to Kaelen");
                var ledger = Ledger();
                int kaelenMaps = ledger.Store.Sessions.Where(s => s.Character == "Kaelen").Sum(s => s.Maps.Count);
                int kaelenTrades = ledger.Store.Sessions.Where(s => s.Character == "Kaelen").Sum(s => s.Trades.Count);
                var at = DateTime.Now.AddMinutes(-6);
                var miraLog = Path.Combine(folder.FullName, "ClientMira.txt");
                File.WriteAllText(miraLog, string.Join("\n",
                [
                    LogLine(at, 88, ": Mira (Pathfinder) is now level 78"),
                    LogLine(at, 88, "Generating level 76 area \"MapAshen\""),
                    LogLine(at, 88, ": You have entered Ashen."),
                    LogLine(at.AddMinutes(4), 88, ": You have entered Hideout."),
                    LogLine(at.AddMinutes(5), 88, "@From BuyerBeta: Hi, I would like to buy your Storm Band listed for 12 exalted in Standard")
                ]));
                // The ingest watermark only stops a fresh enable from backfilling the log; this check is
                // about attribution, so clear it instead of moving the fixture clock into the future.
                ledger.Store.TradeIngestAfter = null;
                Repoint(CurrentProfile() with { Log = miraLog });
                Private("ReadArea");
                Tick();
                var mira = ledger.Store.Sessions.SingleOrDefault(s => s.Character == "Mira")
                    ?? throw new Exception("The logged character Mira did not get a ledger session");
                if (mira.Maps.Count != 1)
                    throw new Exception("Mira did not own her map run: " + mira.Maps.Count);
                if (!mira.Trades.Any(trade => trade.Incoming))
                    throw new Exception("Mira did not own her whisper trade");
                if (ledger.Store.Sessions.Where(s => s.Character == "Kaelen").Sum(s => s.Maps.Count) != kaelenMaps
                    || ledger.Store.Sessions.Where(s => s.Character == "Kaelen").Sum(s => s.Trades.Count) != kaelenTrades)
                    throw new Exception("The pinned Kaelen build stole the Mira map or trade");
                if (Field<string>("active") != "Kaelen")
                    throw new Exception("Pinning stopped driving the build/UI: active is " + Field<string>("active"));
                // Kaelen's campaign, Atlas and checklist must not be snapshotted into Mira's session.
                Private("EnsureGear");
                var gear = Field<Inventory>("gearStore");
                gear.CampaignDone.Add(Campaign.Acts[0].steps[0].id);
                gear.AtlasDone.Add(Atlas.Groups[0].group + "|" + Atlas.Groups[0].entries[0].name);
                Repoint(CurrentProfile() with
                {
                    Builds = new()
                    {
                        ["Kaelen"] = new BuildData(Checklist: [new BuildGoal("g1", "Cap fire resistance", true), new BuildGoal("g2", "Buy Ingenuity", false)])
                    }
                });
                Private("InspectContext", win, new RoutedEventArgs());
                Tick();
                Find<Expander>("AtlasExpander").IsExpanded = true;
                Tick();
                // Checking a campaign step and an Atlas milestone run the same guarded snapshot paths.
                var campaignStep = Find<StackPanel>("CampaignSteps").Children.OfType<DockPanel>()
                    .Select(row => row.Children.OfType<CheckBox>().FirstOrDefault())
                    .FirstOrDefault(check => check is { IsChecked: false })
                    ?? throw new Exception("The campaign checklist rendered no unchecked step");
                campaignStep.IsChecked = true;
                Tick();
                var atlasStep = Find<StackPanel>("AtlasEntries").Children.OfType<Border>()
                    .Select(card => card.Child as StackPanel)
                    .SelectMany(stack => stack?.Children.OfType<CheckBox>() ?? Enumerable.Empty<CheckBox>())
                    .FirstOrDefault(check => check.IsChecked == false)
                    ?? throw new Exception("The Atlas reference rendered no unchecked milestone");
                atlasStep.IsChecked = true;
                Tick();
                var miraProgress = ledger.Store.Sessions.Single(s => s.Character == "Mira");
                if (miraProgress.CampaignDone.Count != 0 || miraProgress.AtlasDone.Count != 0 || miraProgress.BuildGoalsTotal != 0)
                    throw new Exception($"Mira's session received the pinned build's progression: campaign {miraProgress.CampaignDone.Count}, atlas {miraProgress.AtlasDone.Count}, goals {miraProgress.BuildGoalsDone}/{miraProgress.BuildGoalsTotal}");
                if (gear.CampaignDone.Count < 2 || gear.AtlasDone.Count < 2)
                    throw new Exception($"The pinned build lost its own progress: campaign {gear.CampaignDone.Count}, atlas {gear.AtlasDone.Count}");
                Find<Expander>("AtlasExpander").IsExpanded = false;
                Private("Cancel", win, new RoutedEventArgs());
                Tick();
            });

            Check("TradesOffHudReadOnly", () =>
            {
                // Trade history off: the HUD still lists the whisper, but Mark sold / Cancel must not write.
                SetJournalSettings(master: true, trades: false, evaluations: true, notes: true, retention: 100);
                var whisper = Field<GameLog>("game").Whispers.Last(w => w.Incoming);
                var key = SessionLedger.KeyFor(whisper.Id);
                if (Ledger().StateOf(key) != TradeState.Pending)
                    throw new Exception("The fixture trade is not pending in the ledger: " + Ledger().StateOf(key));
                Find<Expander>("WhispersExpander").IsExpanded = true;
                Private("DrawWhispers");
                Tick();
                var mark = WhisperButton("Mark sold") ?? throw new Exception("The whisper row is missing Mark sold");
                if (mark.IsEnabled) throw new Exception("Mark sold stayed enabled while trade history was off");
                if (!ToolTipService.GetShowOnDisabled(mark) || mark.ToolTip is not string markTip || !markTip.Contains("off in Settings"))
                    throw new Exception("The disabled Mark sold tooltip is hidden or empty: " + mark.ToolTip);
                if (!Find<TextBlock>("WhisperSummary").Text.Contains("read-only"))
                    throw new Exception("The HUD does not explain the read-only trade buttons: " + Find<TextBlock>("WhisperSummary").Text);
                mark.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Tick();
                if (Ledger().StateOf(key) != TradeState.Pending)
                    throw new Exception("Mark sold wrote a trade state while trade history was off");
                if (Field<HashSet<string>>("soldWhispers").Contains(whisper.Id))
                    throw new Exception("Mark sold updated the HUD sold set while trade history was off");
                var cancel = WhisperButton("Cancel") ?? throw new Exception("The whisper row is missing Cancel");
                if (cancel.IsEnabled) throw new Exception("Cancel stayed enabled while trade history was off");
                if (!ToolTipService.GetShowOnDisabled(cancel))
                    throw new Exception("The disabled Cancel tooltip is hidden");
                cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Tick();
                if (Ledger().StateOf(key) != TradeState.Pending)
                    throw new Exception("Cancel wrote a trade state while trade history was off");
                Find<Expander>("WhispersExpander").IsExpanded = false;
                SetJournalSettings(master: true, trades: true, evaluations: true, notes: true, retention: 100);
            });

            Check("TradeSaveFailureKeepsPending", () =>
            {
                // A real persist failure: ledger.json.tmp is a directory, so Persist() cannot write or move it.
                var ledger = Ledger();
                var whisper = Field<GameLog>("game").Whispers.Last(w => w.Incoming);
                var key = SessionLedger.KeyFor(whisper.Id);
                if (ledger.StateOf(key) != TradeState.Pending)
                    throw new Exception("The fixture trade is not pending in the ledger: " + ledger.StateOf(key));
                var tmp = ledger.FilePath + ".tmp";
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                Directory.CreateDirectory(tmp);
                try
                {
                    Find<Expander>("WhispersExpander").IsExpanded = true;
                    Private("DrawWhispers");
                    Tick();
                    var mark = WhisperButton("Mark sold") ?? throw new Exception("The whisper row is missing Mark sold");
                    if (!mark.IsEnabled) throw new Exception("Mark sold is disabled before the forced save failure: " + Find<TextBlock>("WhisperSummary").Text);
                    mark.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Tick();
                    if (Ledger().StateOf(key) != TradeState.Pending)
                        throw new Exception("A failed save left the trade at " + Ledger().StateOf(key) + " instead of Pending");
                    if (Field<HashSet<string>>("soldWhispers").Contains(whisper.Id))
                        throw new Exception("A failed save still marked the whisper sold in the HUD");
                    if (!Find<TextBlock>("Notice").Text.Contains("Could not save"))
                        throw new Exception("A failed save showed no error: " + Find<TextBlock>("Notice").Text);
                    if (WhisperButton("Sold") != null)
                        throw new Exception("A failed save still rendered the Sold state");
                    // The same click works as soon as the tmp path is writable again; the stale warning clears.
                    Directory.Delete(tmp, true);
                    var retry = WhisperButton("Mark sold") ?? throw new Exception("Mark sold disappeared after the failed save");
                    retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Tick();
                    if (Ledger().StateOf(key) != TradeState.Completed)
                        throw new Exception("The trade did not save after the tmp path recovered: " + Ledger().StateOf(key));
                    if (!Field<HashSet<string>>("soldWhispers").Contains(whisper.Id))
                        throw new Exception("The recovered save did not mark the whisper sold in the HUD");
                    if (Find<TextBlock>("Notice").Text.Contains("Could not save"))
                        throw new Exception("The HUD kept the failure notice after a successful save");
                    var sold = WhisperButton("Sold") ?? throw new Exception("The saved row lost its Sold action");
                    sold.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Tick();
                    if (Ledger().StateOf(key) != TradeState.Pending)
                        throw new Exception("Reverting the recovered trade did not save: " + Ledger().StateOf(key));
                }
                finally
                {
                    if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                    Find<Expander>("WhispersExpander").IsExpanded = false;
                }
            });

            Check("TradeWriteFailureNotSaved", () =>
            {
                // Writes are allowed again, but the cleared store has no row for the listed whisper, so the
                // write cannot land. Mark sold must report the failure instead of claiming the trade saved.
                SetJournalSettings(master: true, trades: true, evaluations: true, notes: true, retention: 100);
                Private("ClearSessionHistoryConfirmed");
                Tick();
                Private("ReadArea");
                Tick();
                var whisper = Field<GameLog>("game").Whispers.Last(w => w.Incoming);
                var key = SessionLedger.KeyFor(whisper.Id);
                if (Ledger().StateOf(key) != null) throw new Exception("The cleared ledger still holds the whisper row");
                Find<Expander>("WhispersExpander").IsExpanded = true;
                Private("DrawWhispers");
                Tick();
                var mark = WhisperButton("Mark sold") ?? throw new Exception("The whisper row is missing Mark sold");
                if (!mark.IsEnabled) throw new Exception("Mark sold is disabled although trade history is on: " + Find<TextBlock>("WhisperSummary").Text);
                mark.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Tick();
                if (Field<HashSet<string>>("soldWhispers").Contains(whisper.Id))
                    throw new Exception("A failed trade write was reported as sold in the HUD");
                if (!Find<TextBlock>("Notice").Text.Contains("Could not save"))
                    throw new Exception("A failed trade write showed no error: " + Find<TextBlock>("Notice").Text);
                if (WhisperButton("Sold") != null)
                    throw new Exception("A failed trade write still rendered the Sold state");
                if (Ledger().Store.Sessions.SelectMany(s => s.Trades).Any(t => t.State == TradeState.Completed))
                    throw new Exception("A failed trade write still completed a ledger row");
                Find<Expander>("WhispersExpander").IsExpanded = false;
            });

            Check("TraySettingsKeepsDraft", () =>
            {
                // The tray menu calls Settings directly, without rail navigation: unsaved My build drafts must survive.
                Private("EditBuild", win, new RoutedEventArgs());
                Tick();
                if (!Find<FrameworkElement>("Editor").IsVisible) throw new Exception("My build did not open");
                var goals = Find<TextBox>("Build");
                var skills = Find<TextBox>("Skills");
                goals.Text = "Unsaved draft goal";
                skills.Text = "Unsaved draft skill";
                Tick();
                Private("Settings", win, new RoutedEventArgs());
                Tick();
                if (!Find<FrameworkElement>("Editor").IsVisible) throw new Exception("Tray Settings hid My build with unsaved drafts");
                if (Find<FrameworkElement>("Options").IsVisible) throw new Exception("Tray Settings opened over My build drafts");
                if (goals.Text != "Unsaved draft goal" || skills.Text != "Unsaved draft skill")
                    throw new Exception("Tray Settings dropped the unsaved build draft");
                Private("Cancel", win, new RoutedEventArgs());
                Tick();
            });

            Check("ClearResetsPace", () =>
            {
                RequireDomain();
                var before = DateTime.Now.AddHours(-2);
                SetField("sessionResetAt", before);
                Field<HashSet<string>>("soldWhispers").Add("fixture-whisper");
                Private("ClearSessionHistoryConfirmed");
                Tick();
                if (Field<DateTime?>("sessionResetAt") is not DateTime reset || reset <= before || DateTime.Now - reset > TimeSpan.FromMinutes(1))
                    throw new Exception("Clear did not reset the live pace window to now: " + Field<DateTime?>("sessionResetAt"));
                if (Field<HashSet<string>>("soldWhispers").Count != 0) throw new Exception("Clear did not forget the sold whispers");
                if (Ledger().Store.Sessions.Count != 0) throw new Exception("Clear left sessions in the ledger");
                if (File.Exists(Ledger().FilePath)) throw new Exception("Clear left ledger.json behind");
                if (!File.Exists(Ledger().ClearMarkerPath)) throw new Exception("Clear did not write the timestamp marker");
            });
        }
        finally
        {
            win.Close();
            Profile.StorageFolder = previousStorage;
            try { journal_cleanup(folder, tradeFolder); } catch { }
        }

        if (Failed.Count > 0) throw new Exception("Journal desktop FAIL: " + string.Join(" | ", Failed));
        if (Blocked.Count > 0)
        {
            foreach (var name in Blocked) Console.WriteLine("Journal desktop BLOCKED (W1): " + name);
            if (!allowW1Stubs)
                throw new Exception("Journal desktop FAIL: W1 stubs blocked " + Blocked.Count + " check(s): " + string.Join(" | ", Blocked));
            Console.WriteLine("Journal desktop PASS (" + Blocked.Count + " check(s) waiting on W1 stubs)");
        }
        else Console.WriteLine("Journal desktop PASS");

        static void journal_cleanup(DirectoryInfo folder, string tradeFolder)
        {
            try { folder.Delete(true); } catch { }
            try { Directory.Delete(tradeFolder, true); } catch { }
        }

        void Check(string name, Action run)
        {
            try { run(); Console.WriteLine("ok " + name); }
            catch (Exception ex) when (IsStub(ex)) { Blocked.Add(name + " — " + ex.GetBaseException().Message); }
            catch (Exception ex) { Failed.Add(name + " — " + ex.Message); }
        }
    }

    static bool IsStub(Exception error)
    {
        for (var e = error; e != null; e = e.InnerException) if (e is NotImplementedException) return true;
        return false;
    }
}
