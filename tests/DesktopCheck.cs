using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Text.Json;
using System.Reflection;
using System.Runtime.InteropServices;
using Ember;

class TestGame : GameInput
{
    public const string DefaultItem = "Item Class: Rings\nRarity: Rare\nTest Ring\nGold Ring\n--------\n+50 to maximum Life\n+10% to Fire Resistance";
    public nint Target;
    public string HoveredText = DefaultItem;
    public override nint GameWindow() => Target;
    public override Task<string> CopyHovered(nint target) => Task.FromResult(HoveredText);
}
class FakeGuideHttp : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
    {
        if (req.RequestUri!.ToString() == "https://mobalytics.gg/poe-2/builds/socket-error")
            throw new System.Net.Sockets.SocketException(11001);
        if (req.RequestUri!.ToString() == "https://mobalytics.gg/poe-2/builds/lightning-arrow-deadeye")
        {
            var html = """
            <html><head>
            <title>Lightning Arrow Deadeye · PoE 2</title>
            <meta property="og:description" content="Fast mapping bow build"/>
            </head><body>
            <h2>Skills</h2><ul><li>Lightning Arrow + Volt</li></ul>
            <h2>Goals</h2><ul><li>Cap elemental resistances</li><li>Reach 100 Spirit</li></ul>
            </body></html>
            """;
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(html, System.Text.Encoding.UTF8, "text/html") });
        }
        return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
    }
}
class DesktopCheck : HttpMessageHandler
{
    public bool Empty;
    public bool ReceivedItems, ReceivedWorkbench;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
    {
        var body = await req.Content.ReadAsStringAsync(token);
        ReceivedItems = body.Contains("Test Ring") && body.Contains("Other Ring");
        ReceivedWorkbench = body.Contains("priceCheck") && body.Contains("listedOnline") && body.Contains("3 exalted");
        var answer = "## Choose **Test Ring**\n\n| Modifier | A | B |\n|---|---|---|\n|Life|50|25|\n|Fire resistance|10%|12%|\n\n- More life on **Test Ring** [1]\n- Check your resistances.";
        var stream = "data: " + JsonSerializer.Serialize(new { choices = new[] { new { delta = new { content = Empty ? "" : answer } } }, usage = new { total_tokens = 236, cost = 0.0012 } }) + "\n\ndata: [DONE]\n";
        return new(System.Net.HttpStatusCode.OK) { Content = new StringContent(stream) };
    }
    [DllImport("user32.dll")] static extern nint SendMessage(nint window, int msg, nint w, nint l);
    [DllImport("user32.dll")] static extern int GetWindowLongW(nint h, int i);
    public static void Run(bool live)
    {
        var realProfilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EmberPoE2", "profile.json");
        byte[] realProfileBefore = File.Exists(realProfilePath) ? File.ReadAllBytes(realProfilePath) : null;
        if (!Profile.StorageFolder.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase))
            throw new Exception("Desktop test storage is not isolated under the temporary folder: " + Profile.StorageFolder);
        var folder = Directory.CreateTempSubdirectory("EmberCheck");
        var journal = new Journal(folder.FullName);
        var p = live ? Profile.Load() : new Profile(Secret: Profile.Protect("dummy"));
        if (live && (p.Model != "meta/muse-ember-1.1:free" || p.Secret == "")) throw new Exception("Expected free model");
        var profile = new Profile(p.Model, p.Secret, Log: Path.Combine(folder.FullName, "none"), Pinned: "Kaelen", Options: new(Research: live, League: "Standard", Toggle: "U", Analyze: "J", Capture: "I", Pass: "K", Price: "O"));
        var app = new Application();
        if (!live)
        {
            using var panel = new System.Windows.Forms.Form { Width = 420, Height = 180, ShowInTaskbar = false, StartPosition = System.Windows.Forms.FormStartPosition.Manual, Left = -2000, Top = 60 };
            panel.Controls.Add(new System.Windows.Forms.Label { BackColor = System.Drawing.Color.Navy, Text = "TEST ITEM · Ring", Width = 310, Height = 80 });
            panel.Show(); panel.Refresh(); System.Windows.Forms.Application.DoEvents(); Thread.Sleep(150); panel.Refresh();
            using var captured = MainWindow.CaptureClient(panel.Handle);
            if (!MainWindow.EncodeImage(captured).Url.StartsWith("data:image/jpeg")) throw new Exception("Capture failed");
            panel.Close();
        }
        var backend = new DesktopCheck();
        var trade = new TradeFixture(); var tradeFolder = TradeFixture.Seed();
        var game = new TestGame(); var win = new MainWindow(profile, journal, live ? null : new Router(new HttpClient(backend))) { Game = game, RefreshModels = false, PersistBounds = false, Startup = new NoopStartupRegistration(), GuideImporter = new BuildImporter(new HttpClient(new FakeGuideHttp()), checkDns: false), ShowActivated = false, ShowInTaskbar = false, Left = -4000, Prices = new Market(new HttpClient(trade), tradeFolder), Lookups = new Knowledge(new HttpClient(trade)) };
        win.Show();
        void Tick() => win.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        T Find<T>(string name) => (T)win.FindName(name);
        void Click(string name) => Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Private(string method, params object[] args) => typeof(MainWindow).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(win, args);
        void Render(string name)
        {
            Tick(); win.UpdateLayout();
            var bmp = new RenderTargetBitmap((int)win.ActualWidth, (int)win.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(win);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
            using var stream = File.Create("obj/" + name + ".png"); enc.Save(stream);
        }
        Tick();
        if (!live) Render("preview");
        var composerInput = Find<TextBox>("Input");
        composerInput.Focus(); Tick();
        if (Find<Border>("Composer").BorderBrush != Palette.Amber) throw new Exception("Chat composer focus cue missing");
        var hwnd = new WindowInteropHelper(win).Handle;
        SendMessage(hwnd, 0x312, 4, 0);
        if ((GetWindowLongW(hwnd, -20) & 32) == 0) throw new Exception("Click through");
        SendMessage(hwnd, 0x312, 4, 0);
        if ((GetWindowLongW(hwnd, -20) & 32) != 0) throw new Exception("Restore");
        if (!live)
        {
            Click("ToolsButton"); Render("empty-compare");
            Click("Tab1"); Render("empty-craft");
            Click("Tab2"); Render("empty-trade");
            Click("Tab3"); Render("empty-stash");
            Click("ChatLog"); Render("empty-history");
            // Chat History: auto-check AllCharacters when active character has 0 chats and another character has chats, including empty/null Character entries.
            var otherChat = new Conversation(Guid.NewGuid(), "OtherChar", DateTime.Now.AddMinutes(-5), [new("How much Spirit?", "Check your amulet.", [], new(42, 0.0001m), "openrouter/free")]);
            var defaultChat = new Conversation(Guid.NewGuid(), null!, DateTime.Now.AddMinutes(-10), [new("Default question?", "Default answer.", [], new(10, 0m), "openrouter/free")]);
            journal.Save(otherChat);
            journal.Save(defaultChat);
            Click("NavChat"); Click("ChatLog"); Tick();
            var allChars = Find<CheckBox>("AllCharacters");
            if (allChars.IsChecked != true || Find<StackPanel>("Results").Children.Count != 2)
                throw new Exception("AllCharacters auto-check failed");
            if (!Visuals<TextBlock>(Find<StackPanel>("Results")).Any(tb => tb.Text == "OtherChar") || !Visuals<TextBlock>(Find<StackPanel>("Results")).Any(tb => tb.Text == "Default"))
                throw new Exception("Character badge missing for OtherChar or Default");
            allChars.IsChecked = false; Tick();
            if (Find<StackPanel>("Results").Children[0] is DockPanel || !allChars.IsVisible)
                throw new Exception("AllCharacters uncheck filter failed");
            allChars.IsChecked = true; Tick();
            if (Find<StackPanel>("Results").Children.Count != 2)
                throw new Exception("AllCharacters re-check filter failed");
            journal.Remove(otherChat.Id);
            journal.Remove(defaultChat.Id);
            Click("NavChat"); Tick();
            // B-11: New Chat must not claim history was saved when SaveChats is off.
            {
                var profField = typeof(MainWindow).GetField("profile", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var saved = (Profile)profField.GetValue(win)!;
                var turns = (List<Message>)typeof(MainWindow).GetField("history", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(win)!;
                turns.Add(new("user", "fixture question")); turns.Add(new("assistant", "fixture answer"));
                profField.SetValue(win, saved with { Options = saved.Prefs with { SaveChats = false } });
                Click("Plus"); Tick();
                if (!Find<TextBlock>("Notice").Text.Contains("History saving is off"))
                    throw new Exception("New Chat lied about saving history: " + Find<TextBlock>("Notice").Text);
                turns.Add(new("user", "fixture question")); turns.Add(new("assistant", "fixture answer"));
                profField.SetValue(win, saved with { Options = saved.Prefs with { SaveChats = true } });
                Click("Plus"); Tick();
                if (!Find<TextBlock>("Notice").Text.Contains("saved in History"))
                    throw new Exception("New Chat did not report saved history: " + Find<TextBlock>("Notice").Text);
                profField.SetValue(win, saved);
            }
            // Track 3: Build snippet/URL importer, deduplication, Resistance & Spirit tracker, and per-character Checklist
            Click("BuildBadge"); Tick();
            Find<Expander>("ImportBuildExpander").IsExpanded = true;
            Find<TextBox>("ImportSnippet").Text = "Skills:\n- Lightning Arrow + Martial Tempo\nPassives:\n- Deadeye · Tailwind\nGoals:\n- Cap elemental resistances";
            Click("ApplyImportButton"); Tick();
            if (!Find<TextBox>("Skills").Text.Contains("Lightning Arrow") || Find<StackPanel>("ChecklistRows").Children.Count != 1)
                throw new Exception("Snippet import failed");
            Find<TextBox>("NewGoalInput").Text = "Buy Ingenuity belt";
            Click("AddGoalButton"); Tick();
            if (Find<StackPanel>("ChecklistRows").Children.Count != 2)
                throw new Exception("Manual AddGoal failed");
            Click("ApplyImportButton"); Tick();
            if (Find<StackPanel>("ChecklistRows").Children.Count != 2)
                throw new Exception("Checklist deduplication failed on repeat import");

            Find<TextBox>("GuideUrl").Text = "https://mobalytics.gg/poe-2/builds/socket-error";
            Click("FetchGuideButton");
            var errLimit = DateTime.UtcNow.AddSeconds(5);
            while (!Find<Button>("FetchGuideButton").IsEnabled && DateTime.UtcNow < errLimit) { Tick(); Thread.Sleep(20); }
            Tick();
            if (!Find<FrameworkElement>("ImportStatus").IsVisible || Find<TextBlock>("ImportStatus").Text == "")
                throw new Exception("SocketException during FetchGuideButton was not surfaced safely");

            Find<TextBox>("GuideUrl").Text = "https://mobalytics.gg/poe-2/builds/lightning-arrow-deadeye";
            Click("FetchGuideButton");
            var fetchLimit = DateTime.UtcNow.AddSeconds(5);
            while (!Find<Button>("FetchGuideButton").IsEnabled && DateTime.UtcNow < fetchLimit) { Tick(); Thread.Sleep(20); }
            Tick();
            if (!Find<TextBox>("Skills").Text.Contains("Volt")
                || !Find<TextBox>("Build").Text.Contains("Lightning Arrow Deadeye")
                || !Find<FrameworkElement>("ImportStatus").IsVisible
                || Find<StackPanel>("ChecklistRows").Children.Count != 3)
                throw new Exception($"Guide URL fetch/merge failed: {Find<TextBlock>("ImportStatus").Text} ({Find<StackPanel>("ChecklistRows").Children.Count})");

            Find<Expander>("TrackerExpander").IsExpanded = true;
            Find<TextBox>("FireResInput").Text = "62";
            Find<TextBox>("ColdResInput").Text = "75";
            Find<TextBox>("LightResInput").Text = "75";
            Find<TextBox>("ChaosResInput").Text = "20";
            Find<TextBox>("SpiritUsedInput").Text = "110";
            Find<TextBox>("SpiritMaxInput").Text = "100";
            Tick();
            var alertBanner = Find<Border>("TrackerAlertBanner");
            if (!alertBanner.IsVisible || alertBanner.BorderBrush != Palette.Warn
                || !Find<TextBlock>("TrackerSummary").Text.Contains("Fire 62%")
                || !Find<TextBlock>("TrackerSummary").Text.Contains("Spirit over by 10"))
                throw new Exception("Tracker uncapped/over-budget warning failed: " + Find<TextBlock>("TrackerSummary").Text);

            Find<TextBox>("FireResInput").Text = "75";
            Find<TextBox>("ChaosResInput").Text = "75";
            Find<TextBox>("SpiritUsedInput").Text = "90";
            Tick();
            if (alertBanner.BorderBrush != Palette.Gain
                || !Find<TextBlock>("TrackerSummary").Text.Contains("All resistances capped")
                || !Find<TextBlock>("TrackerSummary").Text.Contains("10 Spirit free"))
                throw new Exception("Tracker capped/in-budget gain state failed: " + Find<TextBlock>("TrackerSummary").Text);

            Find<TextBox>("FireResInput").Text = "62";
            Find<TextBox>("ChaosResInput").Text = "30";
            Tick();
            Find<Expander>("ChecklistExpander").IsExpanded = true;
            ((DockPanel)Find<StackPanel>("ChecklistRows").Children[0]).Children.OfType<CheckBox>().Single().IsChecked = true;
            Tick();
            Find<FrameworkElement>("ChecklistRows").BringIntoView(); Tick();
            Render("build");

            Find<TextBox>("NewGoalInput").Text = "Temp goal";
            Click("AddGoalButton"); Tick();
            if (Find<StackPanel>("ChecklistRows").Children.Count != 4) throw new Exception("Add temp goal failed");
            ((DockPanel)Find<StackPanel>("ChecklistRows").Children[3]).Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Tick();
            if (Find<StackPanel>("ChecklistRows").Children.Count != 3) throw new Exception("Delete checklist goal failed");

            Find<TextBox>("NewName").Text = "SecondChar";
            Click("AddProfileButton"); Tick();
            if (Find<TextBox>("FireResInput").Text != "" || Find<StackPanel>("ChecklistRows").Children[0] is DockPanel)
                throw new Exception("Switching to new character should show empty tracker/checklist");
            Find<ComboBox>("Profiles").SelectedValue = "Kaelen"; Tick();
            if (Find<TextBox>("FireResInput").Text != "62"
                || Find<StackPanel>("ChecklistRows").Children.Count != 3
                || ((DockPanel)Find<StackPanel>("ChecklistRows").Children[0]).Children.OfType<CheckBox>().Single().IsChecked != true)
                throw new Exception("StoreDraft/SwitchDraft dropped Checklist or Tracker");
            Click("SaveProfile"); Tick();
            Click("BuildBadge"); Tick();
            if (Find<TextBox>("FireResInput").Text != "62" || Find<StackPanel>("ChecklistRows").Children.Count != 3)
                throw new Exception("SaveBuild did not persist Checklist or Tracker");
            Click("NavSettings"); Tick();
            if (!Find<FrameworkElement>("Options").IsVisible || Find<FrameworkElement>("Editor").IsVisible)
                throw new Exception("Settings rail navigation from My build failed");
            Click("BuildBadge"); Tick();
            if (!Find<FrameworkElement>("Editor").IsVisible || Find<FrameworkElement>("Options").IsVisible)
                throw new Exception("My build rail navigation from Settings failed");
            Click("Discard"); Tick();
        }
        Click("Setup"); Tick();
        if (Find<CheckBox>("WhisperToast").IsChecked != true || Find<CheckBox>("WhisperSound").IsChecked == true || Find<CheckBox>("MiniTimer").IsChecked == true)
            throw new Exception("Track 7 Settings defaults mismatch");
        if (!live) Render("settings");
        var combo = Find<ListBox>("Model"); var count = combo.Items.Count;
        Find<CheckBox>("VisionOnly").IsChecked = true;
        if (combo.Items.Count == 0 || combo.Items.Count >= count || combo.Items.Cast<MainWindow.Choice>().Any(c => !c.vision)) throw new Exception("Vision filter");
        if (!live)
        {
            Find<CheckBox>("VisionOnly").IsChecked = false; Tick();
            Render("model-picker");
            // Duplicate hotkey warning & StartWithWindows (NoopStartupRegistration) check
            var priceKey = Find<TextBox>("PriceKey");
            var toggleKey = Find<TextBox>("ToggleKey");
            priceKey.Text = toggleKey.Text; Tick();
            if (!Find<FrameworkElement>("HotkeyWarning").IsVisible || !Find<TextBlock>("HotkeyWarningText").Text.Contains("Duplicate"))
                throw new Exception("Duplicate hotkey warning did not show");
            Find<FrameworkElement>("HotkeyWarning").BringIntoView(); Tick(); Render("settings-hotkey-warn");
            priceKey.Text = "O"; Tick();
            if (Find<FrameworkElement>("HotkeyWarning").IsVisible || Find<TextBlock>("HotkeyWarningText").Text != "")
                throw new Exception("Duplicate hotkey warning did not clear");
            Click("ResetHotkeys"); Tick();
            var keyBoxes = new[] { Find<TextBox>("ToggleKey"), Find<TextBox>("CaptureKey"), Find<TextBox>("ItemKey"), Find<TextBox>("PriceKey"), Find<TextBox>("PassKey") };
            if (string.Join("", keyBoxes.Select(b => b.Text)) != "QSDWP")
                throw new Exception("ResetHotkeys did not restore Q/S/D/W/P: " + string.Join("", keyBoxes.Select(b => b.Text)));
            keyBoxes[0].Text = "U"; keyBoxes[1].Text = "I"; keyBoxes[2].Text = "J"; keyBoxes[3].Text = "O"; keyBoxes[4].Text = "K"; Tick();
            var startWin = Find<CheckBox>("StartWithWindows");
            if (startWin.IsChecked == true) throw new Exception("StartWithWindows should start unchecked under NoopStartupRegistration");
            startWin.IsChecked = true;
            Find<CheckBox>("WhisperSound").IsChecked = true;
            Find<CheckBox>("MiniTimer").IsChecked = true;
            Find<CheckBox>("UpdateOnStartup").IsChecked = true;
            Find<CheckBox>("SaveSessionHistory").IsChecked = true;
            Tick();
            Click("SaveSettings"); Tick();
            if (Find<FrameworkElement>("Notice").IsVisible) throw new Exception("SaveSettings failed: " + Find<TextBlock>("Notice").Text);
            Click("Setup"); Tick();
            if (Find<CheckBox>("StartWithWindows").IsChecked == true) throw new Exception("StartWithWindows touched registry instead of NoopStartupRegistration");
            if (Find<CheckBox>("WhisperSound").IsChecked != true || Find<CheckBox>("MiniTimer").IsChecked != true
                || Find<CheckBox>("UpdateOnStartup").IsChecked != true || Find<CheckBox>("SaveSessionHistory").IsChecked != true)
                throw new Exception("WhisperSound, MiniTimer, UpdateOnStartup or SaveSessionHistory did not persist through Settings save/load");
            Find<CheckBox>("WhisperSound").IsChecked = false;
            Find<CheckBox>("MiniTimer").IsChecked = false;
            Find<CheckBox>("UpdateOnStartup").IsChecked = false;
            Find<CheckBox>("SaveSessionHistory").IsChecked = false;
            Tick(); Click("SaveSettings"); Tick();
            // B-14: an invalid saved shortcut must fall back instead of throwing at startup/reload.
            {
                var profField = typeof(MainWindow).GetField("profile", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var saved = (Profile)profField.GetValue(win)!;
                profField.SetValue(win, saved with { Options = saved.Prefs with { Toggle = "", Capture = "!!" } });
                Private("ConfigureKeys"); Tick();
                if (!Find<TextBlock>("Notice").Text.Contains("Shortcut settings were invalid"))
                    throw new Exception("Invalid shortcut fallback notice missing: " + Find<TextBlock>("Notice").Text);
                profField.SetValue(win, saved);
                Private("ConfigureKeys"); Tick();
            }
        }
        else Click("CloseSettings");
        var input = Find<TextBox>("Input");
        if (!live)
        {
            using var panel = new System.Windows.Forms.Form { Width = 420, Height = 180, ShowInTaskbar = false, StartPosition = System.Windows.Forms.FormStartPosition.Manual, Left = -2500, Top = 60 };
            panel.Controls.Add(new System.Windows.Forms.Label { BackColor = System.Drawing.Color.Navy, Text = "Fixture inventory", Width = 250, Height = 80 });
            panel.Show(); panel.Refresh(); System.Windows.Forms.Application.DoEvents(); Thread.Sleep(150); panel.Refresh(); game.Target = panel.Handle;
            SendMessage(hwnd, 0x312, 2, 0); Tick();
            if (!Find<FrameworkElement>("AttachmentStrip").IsVisible) throw new Exception("Capture shortcut " + Find<TextBlock>("Notice").Text + " " + Find<FrameworkElement>("AttachmentStrip").Visibility + " " + win.IsVisible);
            Private("ClearShot");
            SendMessage(hwnd, 0x312, 3, 0); Tick();
            if (!Find<FrameworkElement>("Toolkit").IsVisible || !Find<Button>("ModAction").IsEnabled) throw new Exception("Item shortcut");
            // Price key: copy the hovered item, live listings (fake trade site), card at the cursor, then into the workbench.
            SendMessage(hwnd, 0x312, 5, 0);
            Window card = null; var until = DateTime.UtcNow.AddSeconds(8);
            var cardField = typeof(MainWindow).GetField("card", BindingFlags.Instance | BindingFlags.NonPublic);
            while (DateTime.UtcNow < until) { Tick(); Thread.Sleep(20); card = (Window)cardField.GetValue(win); if (card != null && ((TextBlock)((FrameworkElement)card.Content).FindName("CardFigure")).Text != "") break; }
            if (card == null) throw new Exception("Price card " + Find<TextBlock>("Notice").Text);
            card.Left = -3000; Tick();
            var view = (FrameworkElement)card.Content; T Part<T>(string n) => (T)view.FindName(n);
            if (Part<TextBlock>("CardFigure").Text != "3" || Part<TextBlock>("CardUnit").Text != "EXALTED" || Part<StackPanel>("CardAsks").Children.Count != 3 || !((TextBlock)((ContentControl)Part<StackPanel>("CardLines").Children[0]).Content).Text.Contains("42 listed") || card.IsActive || card.ShowActivated) throw new Exception("Price card content " + Part<TextBlock>("CardUnit").Text + "|" + Part<StackPanel>("CardAsks").Children.Count + "|" + win.IsActive + "|" + Part<TextBlock>("CardFigure").Text + " " + ((TextBlock)((ContentControl)Part<StackPanel>("CardLines").Children[0]).Content).Text);
            if (Part<Border>("CardHazardBanner").IsVisible) throw new Exception("Hazard banner should be collapsed on rings");
            if (trade.SentCookie || !trade.LastSearch.Contains("explicit.stat_3299347043")) throw new Exception("Price query");
            if (Part<StackPanel>("CardFilterRows").Children.Count != 2) throw new Exception("Price card interactive filters");
            var figToggle = Part<Button>("CardFigureToggle");
            if (!figToggle.IsEnabled || !figToggle.IsHitTestVisible) throw new Exception("Figure toggle should be enabled and clickable");
            card.UpdateLayout();
            var shot = new RenderTargetBitmap((int)card.ActualWidth, (int)card.ActualHeight, 96, 96, PixelFormats.Pbgra32); shot.Render(card);
            var cardPng = new PngBitmapEncoder(); cardPng.Frames.Add(BitmapFrame.Create(shot)); using (var cardFile = File.Create("obj/price-card.png")) cardPng.Save(cardFile);
            figToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Tick();
            if (Part<TextBlock>("CardFigure").Text != "0.03" || Part<TextBlock>("CardUnit").Text != "DIVINE" || !Equals(figToggle.ToolTip, "Showing Divine · click for Exalted"))
                throw new Exception($"Price card flip to Divine failed: {Part<TextBlock>("CardFigure").Text} {Part<TextBlock>("CardUnit").Text}");
            card.UpdateLayout();
            var flippedShot = new RenderTargetBitmap((int)card.ActualWidth, (int)card.ActualHeight, 96, 96, PixelFormats.Pbgra32); flippedShot.Render(card);
            var flippedPng = new PngBitmapEncoder(); flippedPng.Frames.Add(BitmapFrame.Create(flippedShot)); using (var ff = File.Create("obj/price-card-flipped.png")) flippedPng.Save(ff);
            figToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Tick();
            if (Part<TextBlock>("CardFigure").Text != "3" || Part<TextBlock>("CardUnit").Text != "EXALTED")
                throw new Exception($"Price card flip back to Exalted failed: {Part<TextBlock>("CardFigure").Text} {Part<TextBlock>("CardUnit").Text}");
            Part<Button>("CardOpen").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Tick(); Thread.Sleep(50); Tick();
            if (cardField.GetValue(win) != null || !Find<FrameworkElement>("TradePage").IsVisible || Find<StackPanel>("LiveRows").Children.Count != 3 || Find<TextBlock>("EstimateFigure").Text != "3") throw new Exception("Card to workbench " + Find<StackPanel>("LiveRows").Children.Count);
            Find<FrameworkElement>("LiveSection").BringIntoView(); Tick(); Render("trade-live");
            // B-09: switching league clears live/base/quote results from the previous league.
            {
                var leagueBox = Find<ComboBox>("TradeLeague");
                var leagues = leagueBox.Items.Cast<object>().ToList();
                if (leagues.Count < 2) throw new Exception("League fixture did not provide a second league");
                var original = leagueBox.SelectedItem;
                leagueBox.SelectedItem = leagues.First(o => !Equals(o, original)); Tick();
                if (Find<StackPanel>("LiveRows").Children.Count != 0 || Find<FrameworkElement>("LiveSection").IsVisible
                    || Find<StackPanel>("BaseRows").Children.Count != 0 || Find<FrameworkElement>("QuoteCard").IsVisible)
                    throw new Exception("League switch left stale trade results");
                leagueBox.SelectedItem = original; Tick();
            }
            // Track 2: Stackable exchange pricing on Alt+W (zero trade API calls, total stack + unit price)
            game.HoveredText = "Item Class: Stackable Currency\nRarity: Currency\nLiquid Despair\n--------\nStack Size: 12/20";
            int tradeCallsBefore = trade.Requests.Count(r => r.Contains("/api/trade2/"));
            SendMessage(hwnd, 0x312, 5, 0);
            Window stackCard = null; until = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < until) { Tick(); Thread.Sleep(20); stackCard = (Window)cardField.GetValue(win); if (stackCard != null && ((TextBlock)((FrameworkElement)stackCard.Content).FindName("CardFigure")).Text != "") break; }
            if (stackCard == null) throw new Exception("Exchange stack card missing");
            stackCard.Left = -3000; Tick();
            var sView = (FrameworkElement)stackCard.Content; T SPart<T>(string n) => (T)sView.FindName(n);
            int tradeCallsAfter = trade.Requests.Count(r => r.Contains("/api/trade2/"));
            var cardUrlVal = typeof(MainWindow).GetField("cardUrl", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(win);
            var stackLine0 = ((TextBlock)((ContentControl)SPart<StackPanel>("CardLines").Children[0]).Content).Text;
            if (tradeCallsAfter != tradeCallsBefore || cardUrlVal != null || SPart<Button>("CardTrade").Visibility == Visibility.Visible || SPart<Expander>("CardFiltersExpander").Visibility == Visibility.Visible)
                throw new Exception("Exchange item hit trade API or showed trade controls");
            if (SPart<TextBlock>("CardFigure").Text != "96" || SPart<TextBlock>("CardUnit").Text != "EXALTED" || !stackLine0.Contains("Stack of 12") || !stackLine0.Contains("8 exalted each"))
                throw new Exception($"Exchange stack card content mismatch: {SPart<TextBlock>("CardFigure").Text} {SPart<TextBlock>("CardUnit").Text} | {stackLine0}");
            stackCard.UpdateLayout();
            var stackShot = new RenderTargetBitmap((int)stackCard.ActualWidth, (int)stackCard.ActualHeight, 96, 96, PixelFormats.Pbgra32); stackShot.Render(stackCard);
            var stackPng = new PngBitmapEncoder(); stackPng.Frames.Add(BitmapFrame.Create(stackShot)); using (var sf = File.Create("obj/price-card-stack.png")) stackPng.Save(sf);
            Private("CloseCard"); Tick();
            // Milestone 2: Normal-rarity exchange item omits "Normal " prefix on PriceCardView title
            game.HoveredText = "Item Class: Stackable Currency\nRarity: Normal\nBreach Splinter\n--------\nStack Size: 45/300";
            SendMessage(hwnd, 0x312, 5, 0);
            Window normExCard = null; until = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < until) { Tick(); Thread.Sleep(20); normExCard = (Window)cardField.GetValue(win); if (normExCard != null && ((TextBlock)((FrameworkElement)normExCard.Content).FindName("CardFigure")).Text != "") break; }
            if (normExCard == null) throw new Exception("Normal exchange card missing");
            normExCard.Left = -3000; Tick();
            var nView = (FrameworkElement)normExCard.Content;
            if (((TextBlock)nView.FindName("CardTitle")).Text != "Breach Splinter" || ((TextBlock)nView.FindName("CardFigure")).Text != "22.5")
                throw new Exception($"Normal exchange card title/price mismatch: '{((TextBlock)nView.FindName("CardTitle")).Text}' | '{((TextBlock)nView.FindName("CardFigure")).Text}'");
            Private("CloseCard"); Tick();
            // Track 5: Non-flippable currency keeps IsEnabled == true (full contrast) and IsHitTestVisible == false.
            trade.ChaosNonFlippable = true;
            game.HoveredText = "Item Class: Rings\nRarity: Rare\nChaos Band\nAmethyst Ring\n--------\n+25% to Chaos Resistance";
            SendMessage(hwnd, 0x312, 5, 0);
            Window chaosCard = null; until = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < until) { Tick(); Thread.Sleep(20); chaosCard = (Window)cardField.GetValue(win); if (chaosCard != null && ((TextBlock)((FrameworkElement)chaosCard.Content).FindName("CardFigure")).Text != "") break; }
            if (chaosCard == null) throw new Exception("Non-flippable chaos card missing");
            chaosCard.Left = -3000; Tick();
            var cView = (FrameworkElement)chaosCard.Content; T CPart<T>(string n) => (T)cView.FindName(n);
            var cToggle = CPart<Button>("CardFigureToggle");
            if (CPart<TextBlock>("CardFigure").Text != "5" || CPart<TextBlock>("CardUnit").Text != "CHAOS" || !cToggle.IsEnabled || cToggle.IsHitTestVisible || cToggle.Focusable)
                throw new Exception($"Non-flippable currency state mismatch: {CPart<TextBlock>("CardFigure").Text} {CPart<TextBlock>("CardUnit").Text} enabled={cToggle.IsEnabled} hit={cToggle.IsHitTestVisible}");
            Private("FlipCardDenomination"); Tick();
            if (CPart<TextBlock>("CardFigure").Text != "5" || CPart<TextBlock>("CardUnit").Text != "CHAOS")
                throw new Exception("Non-flippable currency should not flip");
            Private("CloseCard"); Tick(); trade.ChaosNonFlippable = false;
            // Track 5: Waystone Alt+W cursor card shows CardHazardBanner immediately (even with 0 listings) and hides when muted.
            trade.EmptySearch = true;
            game.HoveredText = "Item Class: Waystones\nRarity: Rare\nDoom Passage\nWaystone (Tier 15)\n--------\nItem Level: 80\n--------\nPlayers have -12% to all maximum Resistances\nPlayers cannot Regenerate Life, Mana or Energy Shield\nMonsters gain 28% of Damage as Extra Cold Damage\n+25% increased Waystone drop chance";
            SendMessage(hwnd, 0x312, 5, 0);
            var wsCard = (Window)cardField.GetValue(win);
            if (wsCard == null || !((Border)((FrameworkElement)wsCard.Content).FindName("CardHazardBanner")).IsVisible)
                throw new Exception("Waystone CardHazardBanner did not appear immediately");
            until = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < until)
            {
                Tick(); Thread.Sleep(20);
                wsCard = (Window)cardField.GetValue(win);
                var lines = (StackPanel)((FrameworkElement)wsCard.Content).FindName("CardLines");
                if (lines.Children.Count > 0 && ((TextBlock)((ContentControl)lines.Children[0]).Content).Text.Contains("No online listings match")) break;
            }
            wsCard.Left = -3000; Tick();
            var wView = (FrameworkElement)wsCard.Content; T WPart<T>(string n) => (T)wView.FindName(n);
            var wBanner = WPart<Border>("CardHazardBanner");
            if (!wBanner.IsVisible || wBanner.Background != Palette.WarnTint || wBanner.BorderBrush != Palette.Warn || !WPart<TextBlock>("CardHazardText").Text.Contains("3 hazards") || WPart<Button>("CardFigureToggle").Visibility == Visibility.Visible)
                throw new Exception($"Waystone 0-listing card hazard banner mismatch: vis={wBanner.IsVisible} text={WPart<TextBlock>("CardHazardText").Text}");
            wsCard.UpdateLayout();
            var wsShot = new RenderTargetBitmap((int)wsCard.ActualWidth, (int)wsCard.ActualHeight, 96, 96, PixelFormats.Pbgra32); wsShot.Render(wsCard);
            var wsPng = new PngBitmapEncoder(); wsPng.Frames.Add(BitmapFrame.Create(wsShot)); using (var wf = File.Create("obj/price-card-waystone.png")) wsPng.Save(wf);
            var gearStoreField = typeof(MainWindow).GetField("gearStore", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var activeGearStore = (Inventory)gearStoreField.GetValue(win)!;
            activeGearStore.MutedHazards.UnionWith(["-Max res", "No regen", "Extra damage"]);
            Private("CloseCard"); Tick();
            SendMessage(hwnd, 0x312, 5, 0);
            until = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < until)
            {
                Tick(); Thread.Sleep(20);
                wsCard = (Window)cardField.GetValue(win);
                var lines = wsCard == null ? null : (StackPanel)((FrameworkElement)wsCard.Content).FindName("CardLines");
                if (lines != null && lines.Children.Count > 0 && ((TextBlock)((ContentControl)lines.Children[0]).Content).Text.Contains("No online listings match")) break;
            }
            if (((Border)((FrameworkElement)wsCard!.Content).FindName("CardHazardBanner")).IsVisible)
                throw new Exception("Waystone CardHazardBanner should hide when all hazards are muted for active character");
            activeGearStore.MutedHazards.Clear();
            Private("CloseCard"); Tick(); trade.EmptySearch = false;
            game.HoveredText = TestGame.DefaultItem;
            Find<TextBox>("BaseType").Text = "Gold Ring"; Find<TextBox>("BaseLevel").Text = "75";
            Click("BaseButton"); until = DateTime.UtcNow.AddSeconds(5);
            while (Find<StackPanel>("BaseRows").Children.Count == 0 && DateTime.UtcNow < until) { Tick(); Thread.Sleep(20); }
            if (Find<StackPanel>("BaseRows").Children.Count != 3 || !trade.LastSearch.Contains("\"option\":\"normal\"") || !trade.LastSearch.Contains("\"min\":75")) throw new Exception("Base search " + Find<TextBlock>("BaseBasis").Text);
            Click("Tab1"); Find<Expander>("BaseSearchExpander").IsExpanded = true; Tick(); Find<FrameworkElement>("BaseRows").BringIntoView(); Tick(); Render("craft-bases");
            // M3: Price history (local recorded checkpoints), currency exchange rates + daily history, and unique roll grading.
            Click("Tab2"); Tick();
            if (!Find<FrameworkElement>("PriceHistorySection").IsVisible || Find<StackPanel>("PriceHistoryRows").Children.Count == 0) throw new Exception("Price history section");
            Find<FrameworkElement>("PriceHistorySection").BringIntoView(); Tick(); Render("price-history");
            Find<Expander>("RatesExpander").IsExpanded = true;
            until = DateTime.UtcNow.AddSeconds(5);
            while (Find<StackPanel>("RateRows").Children.Count == 0 && DateTime.UtcNow < until) { Tick(); Thread.Sleep(20); }
            if (Find<StackPanel>("RateRows").Children.Count < 3) throw new Exception("Currency rates rows");
            Find<StackPanel>("RateRows").Children.OfType<Button>().First(b => ((TextBlock)((DockPanel)b.Content).Children[^1]).Text == "Exalted Orb").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            until = DateTime.UtcNow.AddSeconds(5);
            while (Find<StackPanel>("RateHistory").Children.Count < 4 && DateTime.UtcNow < until) { Tick(); Thread.Sleep(20); }
            Tick();
            if (!Find<FrameworkElement>("RateHistory").IsVisible || Find<StackPanel>("RateHistory").Children.Count < 4) throw new Exception("Currency daily history");
            // Track 5: Trade RatesExpander Divine <-> Exalted split calculator
            Find<TextBox>("SplitInput").Text = "2.4 div"; Tick();
            if (Find<TextBlock>("SplitResult").Text != "2 div + 40 ex" || !Find<TextBlock>("SplitMeta").Text.Contains("2.4 div · 240 ex") || !Find<Button>("CopySplitButton").IsEnabled)
                throw new Exception($"Split calculator mismatch: '{Find<TextBlock>("SplitResult").Text}' | '{Find<TextBlock>("SplitMeta").Text}'");
            Click("CopySplitButton"); Tick();
            if (Equals(Find<Button>("CopySplitButton").Content, "✓"))
            {
                try { if (Clipboard.GetText() != "2 div + 40 ex") throw new Exception("CopySplitButton clipboard mismatch"); }
                catch (COMException) { }
            }
            Find<FrameworkElement>("RatesExpander").BringIntoView(); Tick(); Render("currency-rates");
            Find<TextBox>("SplitInput").Text = "bad input"; Tick();
            if (Find<TextBlock>("SplitResult").Text != "" || Find<Button>("CopySplitButton").IsEnabled || Find<TextBlock>("SplitMeta").Foreground != Palette.Muted || Find<TextBlock>("SplitMeta").Text == "")
                throw new Exception($"Split invalid state mismatch: result='{Find<TextBlock>("SplitResult").Text}' meta='{Find<TextBlock>("SplitMeta").Text}'");
            Find<TextBox>("SplitInput").Text = "2.4 div"; Tick();
            // M4: Saved trade searches (save, clear, reload)
            Find<Expander>("RatesExpander").IsExpanded = false;
            Find<Expander>("SavedSearchesExpander").IsExpanded = true;
            Find<TextBox>("SearchName").Text = "Life ring";
            Click("SaveSearchButton"); Tick();
            if (Find<StackPanel>("SavedSearchRows").Children.Count == 0) throw new Exception("Save search row");
            Find<TextBox>("TypeFilter").Text = "";
            ((Button)((StackPanel)((DockPanel)Find<StackPanel>("SavedSearchRows").Children[0]).Children[0]).Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Tick();
            if (Find<TextBox>("TypeFilter").Text != "Gold Ring") throw new Exception("Load saved search");
            Find<FrameworkElement>("SavedSearchesExpander").BringIntoView(); Tick(); Render("saved-searches");
            // Unique roll grading in Compare
            Click("Tab0");
            Private("SetItem", "Item Class: Belts\nRarity: Unique\nIngenuity\nUtility Belt\n--------\nItem Level: 82\n--------\n{ Unique Modifier }\n+72(40-80)% increased bonuses gained from Equipped Rings\n{ Unique Modifier }\n12(10-20)% increased Damage taken");
            Private("DrawItems"); Tick();
            if (!Find<FrameworkElement>("GradeCard").IsVisible || Find<TextBlock>("GradeFigure").Text != "80") throw new Exception("Unique grade card " + Find<TextBlock>("GradeFigure").Text);
            if (Find<FrameworkElement>("VerdictCard").IsVisible) throw new Exception("Verdict card should be hidden without a second item");
            Render("unique-grade");
            // M4: Waystone dangerous modifier warnings in Compare
            Private("SetItem", "Item Class: Waystones\nRarity: Rare\nDoom Passage\nWaystone (Tier 15)\n--------\nItem Level: 80\n--------\nPlayers have -12% to all maximum Resistances\nPlayers cannot Regenerate Life, Mana or Energy Shield\nMonsters gain 28% of Damage as Extra Cold Damage\n+25% increased Waystone drop chance");
            Private("DrawItems"); Tick();
            if (!Find<FrameworkElement>("HazardCard").IsVisible || Find<TextBlock>("HazardFigure").Text != "3" || Find<TextBlock>("HazardUnit").Text != "WARNINGS") throw new Exception("Hazard card " + Find<TextBlock>("HazardFigure").Text);
            Render("waystone-warnings");
            // M6: Mute one hazard pill, verify count drops and reset bar appears, then reset
            var muteBtn = ((DockPanel)((Border)Find<StackPanel>("HazardRows").Children[0]).Child).Children.OfType<Button>().First();
            muteBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Tick();
            if (Find<TextBlock>("HazardFigure").Text != "2" || !Find<FrameworkElement>("HazardMutedBar").IsVisible) throw new Exception("Hazard mute failed");
            Click("ResetHazards"); Tick();
            if (Find<TextBlock>("HazardFigure").Text != "3" || Find<FrameworkElement>("HazardMutedBar").IsVisible) throw new Exception("Hazard reset failed");
            if (Find<CheckBox>("CompareQuality20").IsVisible) throw new Exception("CompareQuality20 should be hidden on Waystones");
            // Track 6: Compare 20%-quality normalization (440 px)
            var wepA = "Item Class: Crossbows\nRarity: Rare\nDrop Bow\nCrossbow\n--------\nPhysical Damage: 20-40\nElemental Damage: 5-15, 10-30\nAttacks per Second: 1.50\n+20% to Fire Resistance";
            var wepB = "Item Class: Crossbows\nRarity: Rare\nEquipped Bow\nCrossbow\n--------\nQuality: +20%\nPhysical Damage: 24-48\nElemental Damage: 5-15, 10-30\nAttacks per Second: 1.50\n+10% to Fire Resistance";
            var cmpField = typeof(MainWindow).GetField("comparison", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Private("SetItem", wepA);
            cmpField.SetValue(win, wepB);
            Private("DrawItems"); Tick();
            var q20Box = Find<CheckBox>("CompareQuality20");
            if (!q20Box.IsVisible || q20Box.IsChecked != true
                || Find<TextBlock>("DeltaHeading").Text != "A minus B · projected at 20% quality"
                || Find<TextBlock>("Delta").Text.Contains("Listed hit DPS")
                || !Visuals<TextBlock>(Find<StackPanel>("FirstItem")).Any(tb => tb.Text.Contains("@20% Q · now 90")))
                throw new Exception("CompareQuality20 checked state mismatch: " + Find<TextBlock>("DeltaHeading").Text);
            if (!Find<FrameworkElement>("VerdictCard").IsVisible
                || !Find<TextBlock>("VerdictHeading").Text.Contains("Sidegrade")
                || !Visuals<TextBlock>(Find<StackPanel>("VerdictRows")).Any(tb => tb.Text.Contains("Fire Resistance")))
                throw new Exception("Compare verdict card mismatch: " + Find<TextBlock>("VerdictHeading").Text);
            Render("compare-quality20");
            q20Box.IsChecked = false; Tick();
            if (Find<TextBlock>("DeltaHeading").Text != "A minus B · listed changes"
                || !Find<TextBlock>("Delta").Text.Contains("-9 Listed hit DPS"))
                throw new Exception("CompareQuality20 unchecked state mismatch: " + Find<TextBlock>("Delta").Text);
            q20Box.IsChecked = true; Tick();
            cmpField.SetValue(win, "");
            // Milestone 2: Duplicate-roll DrawItems safety + Phys/Ele DPS breakdown + 0% quality hint
            Private("SetItem", "Item Class: Crossbows\nRarity: Rare\nSplit Bow\nCrossbow\n--------\nPhysical Damage: 20-40\nElemental Damage: 5-15, 10-30\nAttacks per Second: 1.50\n--------\n+20% to Fire Resistance\n+20% to Fire Resistance");
            Private("DrawItems"); Tick();
            var firstTexts = Visuals<TextBlock>(Find<StackPanel>("FirstItem")).Select(tb => tb.Text).ToList();
            if (!firstTexts.Any(t => t == "54 Phys DPS · 45 Ele/Chaos DPS")
                || !firstTexts.Any(t => t.Contains("0% quality · Whetstones/Scraps"))
                || firstTexts.Count(t => t == "+20% to Fire Resistance") != 2)
                throw new Exception("Duplicate-roll / DPS breakdown / 0% quality hint failed: " + string.Join(" | ", firstTexts));
            q20Box.IsChecked = false; Tick();
            if (!Visuals<TextBlock>(Find<StackPanel>("FirstItem")).Any(tb => tb.Text == "45 Phys DPS · 45 Ele/Chaos DPS"))
                throw new Exception("Unnormalized DPS breakdown mismatch");
            q20Box.IsChecked = true; Tick();
            // M6 + Track 2: Stash & vendor regex generator + custom presets in Craft
            Click("Tab1"); Find<Expander>("BaseSearchExpander").IsExpanded = false; Find<Expander>("RegexExpander").IsExpanded = true; Tick();
            if (!Find<TextBox>("RegexOutput").Text.StartsWith("\"!")) throw new Exception("Regex output " + Find<TextBox>("RegexOutput").Text);
            Find<TextBox>("RegexCustom").Text = "chaos res"; Tick();
            if (!Find<TextBox>("RegexOutput").Text.Contains("\"chaos res\"")) throw new Exception("Regex custom output " + Find<TextBox>("RegexOutput").Text);
            Find<TextBox>("RegexPresetName").Text = "Map & Chaos"; Click("SaveRegexPreset"); Tick();
            if (Find<StackPanel>("RegexPresetRows").Children.Count != 1) throw new Exception("Save regex preset failed");
            Find<FrameworkElement>("RegexExpander").BringIntoView(); Tick(); Render("regex-builder");
            Find<TextBox>("RegexPresetName").Text = "Temp Preset"; Click("SaveRegexPreset"); Tick();
            if (Find<StackPanel>("RegexPresetRows").Children.Count != 2) throw new Exception("Save second regex preset failed");
            Find<TextBox>("RegexCustom").Text = ""; Tick();
            var presetActions = (StackPanel)((DockPanel)Find<StackPanel>("RegexPresetRows").Children[1]).Children[0];
            ((Button)presetActions.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Tick();
            if (Find<TextBox>("RegexCustom").Text != "chaos res" || !Find<TextBox>("RegexOutput").Text.Contains("\"chaos res\"")) throw new Exception("Load regex preset failed");
            ((Button)presetActions.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Tick();
            var tempActions = (StackPanel)((DockPanel)Find<StackPanel>("RegexPresetRows").Children[0]).Children[0];
            ((Button)tempActions.Children[2]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Tick();
            if (Find<StackPanel>("RegexPresetRows").Children.Count != 1) throw new Exception("Delete regex preset failed");
            // B-13: over-limit filters are blocked before they reach the game.
            Find<TextBox>("RegexOutput").Text = new string('a', RegexBuilder.MaxLength + 1);
            Click("CopyRegex"); Tick();
            if (!Find<TextBlock>("Notice").Text.Contains($"up to {RegexBuilder.MaxLength} characters"))
                throw new Exception("Over-limit regex copy was not blocked: " + Find<TextBlock>("Notice").Text);
            // Milestone 2: RegexMode Waystone juice (highlight)
            Find<TextBox>("RegexCustom").Text = "";
            Find<ComboBox>("RegexMode").SelectedValue = "juice"; Tick();
            if (Find<TextBox>("RegexOutput").Text != "\"rarity of items|quantity of items\"")
                throw new Exception("RegexMode juice failed: " + Find<TextBox>("RegexOutput").Text);
            Find<ComboBox>("RegexMode").SelectedValue = "waystone"; Tick();
            // M8: Anoint lookup & Spirit budget calculator + Portable export (no API key) + Hotkey cheat-sheet
            Find<Expander>("RegexExpander").IsExpanded = false;
            Find<Expander>("AnointExpander").IsExpanded = true; Tick();
            Find<TextBox>("AnointSearch").Text = "Wild"; Tick();
            Find<TextBox>("SpiritMax").Text = "100"; Find<TextBox>("SpiritCosts").Text = "30, 30, 30"; Tick();
            if (Find<StackPanel>("AnointRows").Children.Count == 0 || !Find<TextBlock>("SpiritResult").Text.StartsWith("10 Spirit free")) throw new Exception("Anoint/Spirit UI " + Find<TextBlock>("SpiritResult").Text);
            Find<FrameworkElement>("AnointExpander").BringIntoView(); Tick(); Render("anoints-spirit");
            // Track 6: Craft Runes & Soul Cores reference (440 px)
            Find<Expander>("AnointExpander").IsExpanded = false;
            Find<Expander>("RunesExpander").IsExpanded = true; Tick();
            if (Find<StackPanel>("RuneRows").Children.Count != 15 || !Find<TextBlock>("RuneCount").Text.StartsWith("Showing 15 of"))
                throw new Exception($"RunesExpander default list mismatch: {Find<StackPanel>("RuneRows").Children.Count} | {Find<TextBlock>("RuneCount").Text}");
            Find<ComboBox>("RuneKind").SelectedValue = "Soul Core"; Tick();
            if (Find<StackPanel>("RuneRows").Children.Count == 0 || !Visuals<TextBlock>(Find<StackPanel>("RuneRows")).Any(tb => tb.Text.Contains("Soul Core")))
                throw new Exception("RuneKind Soul Core filter failed");
            Find<TextBox>("RuneSearch").Text = "Tacati"; Tick();
            if (Find<StackPanel>("RuneRows").Children.Count < 1 || !Visuals<TextBlock>(Find<StackPanel>("RuneRows")).Any(tb => tb.Text == "Soul Core of Tacati"))
                throw new Exception("RuneSearch Tacati failed");
            Find<ComboBox>("RuneKind").SelectedValue = "Rune";
            Find<TextBox>("RuneSearch").Text = "Iron"; Tick();
            if (Find<StackPanel>("RuneRows").Children.Count == 0 || !Visuals<TextBlock>(Find<StackPanel>("RuneRows")).Any(tb => tb.Text == "Iron Rune"))
                throw new Exception("RuneKind Rune + Iron search failed");
            Find<ComboBox>("RuneKind").SelectedValue = "All";
            Find<TextBox>("RuneSearch").Text = ""; Tick();
            // Milestone 2: RunesExpander live poe.ninja price badges (wait for async price load)
            var runePriceUntil = DateTime.UtcNow.AddSeconds(5);
            while (!Visuals<TextBlock>(Find<StackPanel>("RuneRows")).Any(tb => tb.Text.EndsWith(" ex") || tb.Text.EndsWith(" div")) && DateTime.UtcNow < runePriceUntil)
            { Tick(); Thread.Sleep(20); }
            if (!Visuals<TextBlock>(Find<StackPanel>("RuneRows")).Any(tb => tb.Text == "15 ex" || tb.Text == "1 ex"))
                throw new Exception("RunesExpander live poe.ninja prices missing");
            Find<Expander>("RunesExpander").BringIntoView(); Tick(); Render("craft-runes");
            // Milestone 2: OmensExpander divine->exalted conversion (not raw divine with ' ex')
            Find<Expander>("RunesExpander").IsExpanded = false;
            Find<Expander>("OmensExpander").IsExpanded = true; Tick();
            var omenPriceUntil = DateTime.UtcNow.AddSeconds(5);
            while (!Visuals<TextBlock>(Find<StackPanel>("OmenRows")).Any(tb => tb.Text == "1.2 div" || tb.Text == "45 ex") && DateTime.UtcNow < omenPriceUntil)
            { Tick(); Thread.Sleep(20); }
            var omenTexts = Visuals<TextBlock>(Find<StackPanel>("OmenRows")).Select(tb => tb.Text).ToList();
            if (!omenTexts.Contains("1.2 div") || !omenTexts.Contains("45 ex"))
                throw new Exception("OmensExpander Ritual ex conversion failed: " + string.Join(", ", omenTexts.Where(t => t.EndsWith(" ex") || t.EndsWith(" div"))));
            Find<ComboBox>("OmenKind").SelectedValue = "Essence"; Tick();
            var essenceTexts = Visuals<TextBlock>(Find<StackPanel>("OmenRows")).Select(tb => tb.Text).ToList();
            if (!essenceTexts.Contains("3 ex"))
                throw new Exception("OmensExpander Essence ex conversion failed: " + string.Join(", ", essenceTexts.Where(t => t.EndsWith(" ex") || t.EndsWith(" div"))));
            Find<ComboBox>("OmenKind").SelectedValue = "All"; Tick();
            Find<Expander>("OmensExpander").BringIntoView(); Tick(); Render("craft-omens");
            Find<Expander>("OmensExpander").IsExpanded = false;
            var exported = win.ExportBundleJson();
            if (!exported.Contains("\"Version\"") || exported.Contains("dummy") || exported.Contains("Secret")) throw new Exception("Portable export leaked secret or invalid");
            Click("HelpButton"); Tick();
            if (!Find<FrameworkElement>("HotkeySheet").IsVisible || Find<StackPanel>("HotkeyRows").Children.Count < 6) throw new Exception("Hotkey cheat-sheet");
            Render("hotkey-sheet");
            // Guided tour: replay from Help sheet, step through all 4 steps, save Mobalytics build link
            Click("StartTourButton"); Tick();
            if (!Find<FrameworkElement>("TourSheet").IsVisible || Find<TextBlock>("TourStepLabel").Text != "Step 1 of 4") throw new Exception("Tour step 1");
            Render("tour-step1");
            Click("TourNext"); Tick();
            if (Find<TextBlock>("TourStepLabel").Text != "Step 2 of 4") throw new Exception("Tour step 2");
            Render("tour-step2");
            Click("TourNext"); Tick();
            Find<TextBox>("TourGuideUrl").Text = "https://mobalytics.gg/poe-2/builds/lightning-arrow-deadeye";
            Find<TextBox>("TourGoals").Text = "Push T15 waystones safely";
            Tick(); Render("tour-step3");
            Click("TourNext"); Tick();
            if (Find<TextBlock>("TourStepLabel").Text != "Step 4 of 4") throw new Exception("Tour step 4");
            Render("tour-step4");
            Click("TourSkip"); Tick();
            if (Find<FrameworkElement>("TourSheet").IsVisible) throw new Exception("Tour close");
            // Track 2: Non-activating WhisperToast (baseline seeding, @From popup, clipboard quick-replies, toggle suppression)
            {
                var procToast = typeof(MainWindow).GetMethod("ProcessWhisperToasts", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var toastField = typeof(MainWindow).GetField("toast", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var w1 = new TradeWhisper(DateTime.Now.AddMinutes(-10), true, "OldBuyer", "Old Ring", 5, "exalted", "w-base-1");
                procToast.Invoke(win, [new[] { w1 }, false]); Tick();
                if (toastField.GetValue(win) != null) throw new Exception("Baseline whispers should not open toast");

                var w2 = new TradeWhisper(DateTime.Now, true, "BuyerOne", "Headhunter", 15, "divine", "w-new-1");
                procToast.Invoke(win, [new[] { w1, w2 }, false]); Tick();
                var toastWin = (Window)toastField.GetValue(win)!;
                if (toastWin == null || !toastWin.IsVisible || toastWin.ShowActivated) throw new Exception("Whisper toast did not open non-activating");
                var toastHwnd = new WindowInteropHelper(toastWin).Handle;
                if ((GetWindowLongW(toastHwnd, -20) & 0x08000000) == 0) throw new Exception("Whisper toast missing WS_EX_NOACTIVATE");
                toastWin.Left = -3000; Tick(); toastWin.UpdateLayout();
                var tView = (FrameworkElement)toastWin.Content; T TPart<T>(string n) => (T)tView.FindName(n);
                if (TPart<TextBlock>("ToastPlayer").Text != "BuyerOne" || TPart<TextBlock>("ToastItem").Text != "Headhunter" || TPart<TextBlock>("ToastPrice").Text != "15 divine")
                    throw new Exception("Whisper toast content mismatch");
                var tBmp = new RenderTargetBitmap((int)toastWin.ActualWidth, (int)toastWin.ActualHeight, 96, 96, PixelFormats.Pbgra32); tBmp.Render(toastWin);
                var tPng = new PngBitmapEncoder(); tPng.Frames.Add(BitmapFrame.Create(tBmp)); using (var tf = File.Create("obj/whisper-toast.png")) tPng.Save(tf);

                foreach (var (btnName, expectedClip) in new[] { ("ToastInvite", "/invite BuyerOne"), ("ToastWait", "@BuyerOne One moment, finishing a map!"), ("ToastThanks", "@BuyerOne Thanks for the trade, gl!") })
                {
                    var btn = TPart<Button>(btnName);
                    btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Tick();
                    if (btn.Content as string == "✓")
                    {
                        try { if (Clipboard.GetText() != expectedClip) throw new Exception($"Toast clipboard mismatch for {btnName}"); }
                        catch (COMException) { }
                    }
                }
                TPart<Button>("ToastClose").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Tick();
                if (toastField.GetValue(win) != null) throw new Exception("Whisper toast did not close");

                var profField = typeof(MainWindow).GetField("profile", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var savedProf = (Profile)profField.GetValue(win)!;
                // Milestone 2: WhisperToast dynamic tooltips reflect customized ReplyBusy / ReplyThanks templates
                profField.SetValue(win, savedProf with { Options = savedProf.Prefs with { ReplyBusy = "One sec, boss fight!", ReplyThanks = "Ty, stay safe!" } });
                var wCustom = new TradeWhisper(DateTime.Now, true, "CustomBuyer", "Prism Band", 4, "exalted", "w-custom-1");
                procToast.Invoke(win, [new[] { w1, w2, wCustom }, false]); Tick();
                var customToastWin = (Window)toastField.GetValue(win)!;
                var ctView = (FrameworkElement)customToastWin.Content;
                if (!Equals(((Button)ctView.FindName("ToastWait")).ToolTip, "Copy '@CustomBuyer One sec, boss fight!' to clipboard")
                    || !Equals(((Button)ctView.FindName("ToastThanks")).ToolTip, "Copy '@CustomBuyer Ty, stay safe!' to clipboard"))
                    throw new Exception($"WhisperToast dynamic tooltips mismatch: wait='{((Button)ctView.FindName("ToastWait")).ToolTip}' thanks='{((Button)ctView.FindName("ToastThanks")).ToolTip}'");
                ((Button)ctView.FindName("ToastClose")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Tick();

                profField.SetValue(win, savedProf with { Options = savedProf.Prefs with { WhisperToast = false } });
                var w3 = new TradeWhisper(DateTime.Now, true, "SuppressedBuyer", "Gold Ring", 2, "exalted", "w-sup-1");
                procToast.Invoke(win, [new[] { w1, w2, wCustom, w3 }, false]); Tick();
                if (toastField.GetValue(win) != null) throw new Exception("Whisper toast should be suppressed when disabled");
                profField.SetValue(win, savedProf);
            }
            // M5 & M6: Campaign guide & Atlas reference in Game context
            Click("Inspect"); Tick();
            Render("context");
            if (Find<ComboBox>("CampaignActBox").Items.Count != 6 || Find<StackPanel>("CampaignSteps").Children.Count < 5) throw new Exception("Campaign guide steps");
            if (string.IsNullOrWhiteSpace(Find<TextBlock>("CampaignNext").Text) || !Find<TextBlock>("CampaignNext").Text.StartsWith("Next:"))
                throw new Exception("Campaign next objective missing");
            var firstRow = Find<StackPanel>("CampaignSteps").Children[0];
            Private("RenderInspector"); Tick();
            if (!ReferenceEquals(firstRow, Find<StackPanel>("CampaignSteps").Children[0])) throw new Exception("RenderInspector rebuilt unchanged campaign rows");
            var firstCheck = ((DockPanel)Find<StackPanel>("CampaignSteps").Children[0]).Children.OfType<CheckBox>().Single();
            firstCheck.IsChecked = true; Tick();
            if (!Find<TextBlock>("CampaignSummary").Text.StartsWith("1 of ")) throw new Exception("Campaign summary " + Find<TextBlock>("CampaignSummary").Text);
            Render("campaign-guide");
            Find<Expander>("AtlasExpander").IsExpanded = true; Tick();
            if (Find<StackPanel>("AtlasEntries").Children.Count < 5) throw new Exception("Atlas entries");
            if (!Find<TextBlock>("AtlasProgress").Text.StartsWith("0 of ")) throw new Exception("Atlas progress initial: " + Find<TextBlock>("AtlasProgress").Text);
            var atlasCheck = Visuals<CheckBox>(Find<StackPanel>("AtlasEntries")).First();
            atlasCheck.IsChecked = true; Tick();
            if (!Find<TextBlock>("AtlasProgress").Text.StartsWith("1 of ")) throw new Exception("Atlas progress after check: " + Find<TextBlock>("AtlasProgress").Text);
            Find<FrameworkElement>("AtlasExpander").BringIntoView(); Tick(); Render("atlas-reference");
            // Track 4: Session tracker deepening (maps/hr, ex/hr, divine->exalted conversion, Invite quick-copy)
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
                    "2026/12/13 05:12:00 8 1 [INFO Client 77] @From BuyerAlpha: Hi, I would like to buy your Storm Band listed for 15 exalted in Standard",
                    "2026/12/13 05:15:00 9 1 [INFO Client 77] @From BuyerBeta: Hi, I would like to buy your Ingenuity listed for 1 divine in Standard"
                ]));
                var profField = typeof(MainWindow).GetField("profile", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var curProf = (Profile)profField.GetValue(win)!;
                profField.SetValue(win, curProf with { Log = logPath, Options = curProf.Prefs with { SaveSessionHistory = true } });
                var ledgerField = typeof(MainWindow).GetField("ledger", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var ledger = (SessionLedger)ledgerField.GetValue(win)!;
                // Enabling history does not backfill the log tail. Seed the policy/watermark before the
                // synthetic session so this fixture tests ingest, not first-enable suppression.
                ledger.Configure(true, LedgerPolicy.From(curProf.Prefs with { SaveSessionHistory = true }), new DateTime(2026, 12, 13, 4, 0, 0));
                Private("ReadArea"); Tick();
                if (ledger.Store.Sessions.Count != 1 || ledger.Store.Sessions[0].Maps.Count != 2 || ledger.Store.Sessions[0].Trades.Count != 2)
                    throw new Exception("Session ledger did not ingest the desktop session");
                Find<Expander>("SessionHistoryExpander").IsExpanded = true; Tick();
                if (!Find<TextBlock>("SessionHistoryStatus").Text.Contains("Local only") || Find<StackPanel>("SessionHistoryRows").Children.Count == 0)
                    throw new Exception("Session history UI missing: " + Find<TextBlock>("SessionHistoryStatus").Text);

                Find<Expander>("WhispersExpander").IsExpanded = true;
                var sessionExpander = Visuals<Expander>(Find<FrameworkElement>("Inspector")).First(ex => Equals(ex.Header, "Session & recent areas"));
                sessionExpander.IsExpanded = true;
                Tick();
                if (!Find<TextBlock>("Stats").Text.Contains("maps/hr"))
                    throw new Exception("Stats.Text missing maps/hr: " + Find<TextBlock>("Stats").Text);

                for (int s = 0; s < 2; s++)
                {
                    Visuals<Button>(Find<StackPanel>("WhisperRows")).First(b => Equals(b.Content, "Mark sold")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Tick();
                }
                var rateLimit = DateTime.UtcNow.AddSeconds(5);
                while (!Find<TextBlock>("WhisperSummary").Text.Contains("115 ex") && DateTime.UtcNow < rateLimit) { Tick(); Thread.Sleep(20); }
                Tick();

                var wSummary = Find<TextBlock>("WhisperSummary").Text;
                var sRates = Find<TextBlock>("SessionRates").Text;
                if (!wSummary.Contains("2 sold") || !wSummary.Contains("115 ex") || !wSummary.Contains("ex/hr") || !wSummary.Contains("maps/hr"))
                    throw new Exception("WhisperSummary missing ex/hr or maps/hr: " + wSummary);
                if (!sRates.Contains("2 sold") || !sRates.Contains("115 ex") || !sRates.Contains("ex/hr") || !sRates.Contains("maps/hr"))
                    throw new Exception("SessionRates missing ex/hr or maps/hr: " + sRates);
                var recapHead = Find<TextBlock>("SessionHeadline").Text;
                var recapDetail = Find<TextBlock>("SessionDetail").Text;
                if (!recapHead.Contains("2 maps") || !recapDetail.Contains("2 sold") || !recapDetail.Contains("115 ex"))
                    throw new Exception($"Session card mismatch: {recapHead} | {recapDetail}");
                Click("CopyRecap"); Tick();
                if (Equals(Find<Button>("CopyRecap").Content, "Copied"))
                {
                    try
                    {
                        var recapClip = Clipboard.GetText();
                        if (!recapClip.StartsWith("Ember · session recap") || !recapClip.Contains("Maps: 2")
                            || !recapClip.Contains("Trades: 2 sold") || !recapClip.Contains("Character: Kaelen") || recapClip.Contains("Buyer"))
                            throw new Exception("Session recap clipboard mismatch: " + recapClip);
                    }
                    catch (COMException) { }
                }
                if (ledger.Store.Sessions[0].Trades.Count(t => t.State == TradeState.Completed) != 2)
                    throw new Exception("Ledger did not record two completed trades");
                var cancelTrade = Visuals<Button>(Find<StackPanel>("WhisperRows")).First(b => Equals(b.Content, "Cancel"));
                cancelTrade.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Tick();
                if (!ledger.Store.Sessions[0].Trades.Any(t => t.State == TradeState.Cancelled))
                    throw new Exception("Ledger did not record a cancelled trade");
                Find<Expander>("SessionHistoryExpander").IsExpanded = true; Tick();
                if (!Visuals<TextBlock>(Find<StackPanel>("SessionHistoryTrades")).Any(tb => tb.Text == "Cancelled"))
                    throw new Exception("Session history did not show the cancelled trade");
                Find<FrameworkElement>("SessionHistoryExpander").BringIntoView(); Tick(); Render("session-history");

                var inviteBtn = Visuals<Button>(Find<StackPanel>("WhisperRows")).First(b => Equals(b.Content, "Invite"));
                if (!Visuals<Button>(Find<StackPanel>("WhisperRows")).Any(b => Equals(b.Content, "1m"))
                    || !Visuals<Button>(Find<StackPanel>("WhisperRows")).Any(b => Equals(b.Content, "TY")))
                    throw new Exception("WhisperRows missing 1m/TY buttons alongside Invite");
                inviteBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Tick();
                if (Equals(inviteBtn.Content, "✓"))
                {
                    try { if (!Clipboard.GetText().StartsWith("/invite Buyer")) throw new Exception("Whisper Invite clipboard mismatch"); }
                    catch (COMException) { }
                }

                Find<FrameworkElement>("SessionRates").BringIntoView(); Tick();
                // Milestone 2: MapRunRows populated with zone, level, and tabular duration
                var mapRunTexts = Visuals<TextBlock>(Find<StackPanel>("MapRunRows")).Select(tb => tb.Text).ToList();
                if (!Find<StackPanel>("MapRunRows").IsVisible || Find<StackPanel>("MapRunRows").Children.Count != 2
                    || !mapRunTexts.Contains("Mire · Lv 75") || !mapRunTexts.Contains("Steppe · Lv 80")
                    || !mapRunTexts.Contains("4m 00s") || !mapRunTexts.Contains("6m 00s"))
                    throw new Exception("MapRunRows mismatch: " + string.Join(" | ", mapRunTexts));
                Render("whispers-session");
                Visuals<ScrollViewer>(Find<FrameworkElement>("Inspector")).First().ScrollToHome(); Tick();
                Render("context");
                // Milestone 2: ResetSessionButton clears MapRunRows, maps/hr, and SessionRates
                Click("ResetSessionButton"); Tick();
                if (Find<StackPanel>("MapRunRows").Children.Count != 0
                    || Find<TextBlock>("Stats").Text.Contains("maps/hr")
                    || Find<TextBlock>("SessionRates").IsVisible
                    || !Find<TextBlock>("SessionHeadline").Text.Contains("no maps yet"))
                    throw new Exception($"ResetSessionButton failed: runs={Find<StackPanel>("MapRunRows").Children.Count}, stats='{Find<TextBlock>("Stats").Text}', session='{Find<TextBlock>("SessionHeadline").Text}'");
                typeof(MainWindow).GetField("sessionResetAt", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(win, null);
                Private("ReadArea"); Tick();
            }
            // Milestone 2: Stash ManualValueHint + LootTally divine->ex math + TallyCopy + TallyToStash (440 px)
            Click("ToolsButton"); Click("Tab3"); Tick();
            if (!Find<TextBlock>("ManualValueHint").IsVisible) throw new Exception("ManualValueHint should be visible when ManualValue is empty");
            Find<TextBox>("ManualValue").Text = "2.5"; Tick();
            if (Find<TextBlock>("ManualValueHint").IsVisible) throw new Exception("ManualValueHint should collapse when ManualValue has text");
            Find<TextBox>("ManualValue").Text = ""; Tick();
            if (!Find<TextBlock>("ManualValueHint").IsVisible) throw new Exception("ManualValueHint should re-appear when cleared");

            Find<Expander>("LootTallyExpander").IsExpanded = true; Tick();
            Find<TextBox>("TallyInput").Text = "1 Divine Orb\n14 Exalted Orb";
            Click("TallyAdd");
            var tallyUntil = DateTime.UtcNow.AddSeconds(5);
            while (!Find<TextBlock>("TallyTotal").IsVisible && DateTime.UtcNow < tallyUntil) { Tick(); Thread.Sleep(20); }
            var tallyText = Find<TextBlock>("TallyTotal").Text;
            if (!tallyText.Contains("114 ex") || !tallyText.Contains("1.14 div"))
                throw new Exception("LootTally divine->ex conversion mismatch: " + tallyText);
            Click("TallyCopy"); Tick();
            if (Equals(Find<Button>("TallyCopy").Content, "✓"))
            {
                try
                {
                    var clip = Clipboard.GetText();
                    if (clip == "") { Thread.Sleep(30); Tick(); clip = Clipboard.GetText(); }
                    if (clip != tallyText) throw new Exception($"TallyCopy clipboard mismatch: actual='{clip}' expected='{tallyText}'");
                }
                catch (COMException) { }
            }
            Find<Expander>("LootTallyExpander").BringIntoView(); Tick(); Render("stash-tally");
            Click("TallyToStash"); Tick();
            var vaultField = typeof(MainWindow).GetField("vault", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var curVault = (Inventory)vaultField.GetValue(win)!;
            if (Find<StackPanel>("TallyRows").Children.Count != 0 || Find<TextBlock>("TallyTotal").IsVisible
                || !curVault.Stash.Any(h => h.Name == "Divine Orb" && h.Count == 1)
                || !curVault.Stash.Any(h => h.Name == "Exalted Orb" && h.Count == 14))
                throw new Exception("TallyToStash did not add holdings or clear tally");
            Render("stash");
            curVault.Stash.Clear();
            Private("DrawStash"); Find<Expander>("LootTallyExpander").IsExpanded = false; Tick();
            Click("ToolsButton"); Click("Tab0");
            // Restore original rare ring for remaining checks
            Private("SetItem", "Item Class: Rings\nRarity: Rare\nTest Ring\nGold Ring\n--------\n+50 to maximum Life\n+10% to Fire Resistance");
            Private("DrawItems"); Tick();
            game.Target = 0; panel.Close();
            Click("CraftAction"); if (!input.Text.Contains("crafting")) throw new Exception("Craft");
            Click("ToolsButton"); Click("ModAction"); if (!input.Text.Contains("modifier")) throw new Exception("Mods");
            Click("ToolsButton"); Click("MarketAction"); if (!input.Text.Contains("valuable")) throw new Exception("Market");
            typeof(MainWindow).GetField("comparison", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(win, "Item Class: Rings\nRarity: Magic\nOther Ring\n--------\n+25 to maximum Life\n+12% to Fire Resistance");
            Click("ToolsButton"); Render("workbench"); Click("CompareAction");
            if (!input.Text.Contains("Compare")) throw new Exception("Comparison");
        }
        else input.Text = "I am a level 9 Mercenary. Recommend two early crossbow skills and the gem tier for each. Cite the table source. Answer in a short Markdown table.";
        void Send()
        {
            Click("Send"); var limit = DateTime.UtcNow.AddSeconds(135);
            while (input.IsReadOnly && DateTime.UtcNow < limit) { Tick(); Thread.Sleep(20); }
            if (input.IsReadOnly) throw new Exception("Timeout");
        }
        Send();
        var loaded = journal.Read("Kaelen");
        if (loaded.Count != 1 || journal.Read("Other").Count != 0) throw new Exception("Save failed: " + Find<TextBlock>("Notice").Text);
        var chat = loaded.Single(); var turn = chat.Turns.Single();
        Console.WriteLine(turn.Usage.Label + " · " + turn.Sources.Count + " sources");
        if (live) { Console.WriteLine(turn.Answer[..Math.Min(480, turn.Answer.Length)]); if (turn.Sources.Count == 0 || turn.Usage.Tokens == 0) throw new Exception(); }
        else if (!backend.ReceivedItems || !backend.ReceivedWorkbench || turn.Usage.Cost != 0.0012m || !RichAnswer.Render(turn).Children.OfType<ScrollViewer>().Any()) throw new Exception("Request/Markdown");
        if (File.ReadAllText(folder.GetFiles("*.chat").Single().FullName).Contains(turn.Question)) throw new Exception("Not encrypted");
        Conversation multiCharChat = null;
        if (!live)
        {
            multiCharChat = new Conversation(Guid.NewGuid(), "OtherChar", DateTime.Now.AddMinutes(-5), [new("How much Spirit?", "Check your amulet.", [], new(42, 0.0001m), "openrouter/free")]);
            journal.Save(multiCharChat);
        }
        Click("Plus"); Click("ChatLog");
        if (!live)
        {
            Find<CheckBox>("AllCharacters").IsChecked = true; Tick();
            if (!Visuals<TextBlock>(Find<StackPanel>("Results")).Any(tb => tb.Text == "Kaelen") || !Visuals<TextBlock>(Find<StackPanel>("Results")).Any(tb => tb.Text == "OtherChar"))
                throw new Exception("Multi-character badges missing");
            Render("history");
            Find<CheckBox>("AllCharacters").IsChecked = false; Tick();
        }
        var filter = Find<TextBox>("Search"); filter.Text = "NoMatchXXX";
        var results = Find<StackPanel>("Results");
        if (results.Children[0] is DockPanel) throw new Exception("No match");
        filter.Text = live ? "Mercenary" : "resistances";
        if (live) Render("history");
        ((Button)((DockPanel)results.Children[0]).Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Render(live ? "liveanswer" : "answer");
        if (Find<StackPanel>("Transcript").Children.Count != 2) throw new Exception("Reopen");
        if (!live)
        {
            backend.Empty = true; input.Text = "Test retry"; Send();
            if (input.Text != "Test retry" || journal.Read("Kaelen").Single().Turns.Count != 1) throw new Exception("Empty response");
        }
        if (!live)
        {
            var settings = typeof(MainWindow).GetField("profile", BindingFlags.Instance | BindingFlags.NonPublic);
            var cur = (Profile)settings.GetValue(win)!;
            settings.SetValue(win, cur with { Options = cur.Prefs with { Opacity = 0.75, Compact = true } });
            Private("ApplyDisplay"); Tick();
            if (win.Height != Math.Min(520, SystemParameters.WorkArea.Height - 24) || win.Width != 360 || win.Opacity != 0.75 || Find<FrameworkElement>("Shortcut").IsVisible) throw new Exception("Compact");
            Click("Plus"); Tick();
            Render("compact");
            Render("preview-compact");
            Click("ChatLog");
            Find<CheckBox>("AllCharacters").IsChecked = true; Tick();
            Render("history-compact");
            Find<CheckBox>("AllCharacters").IsChecked = false; Tick();
            ((Button)((DockPanel)Find<StackPanel>("Results").Children[0]).Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Tick(); Render("answer-compact");
            if (multiCharChat != null) journal.Remove(multiCharChat.Id);
            // Compact price card and the five-letter shortcut row at the narrow width.
            using var fake = new System.Windows.Forms.Form { Width = 300, Height = 120, ShowInTaskbar = false, StartPosition = System.Windows.Forms.FormStartPosition.Manual, Left = -2500, Top = 60 };
            fake.Show(); game.Target = fake.Handle;
            SendMessage(hwnd, 0x312, 5, 0);
            Window small = null; var wait = DateTime.UtcNow.AddSeconds(5);
            var cardSlot = typeof(MainWindow).GetField("card", BindingFlags.Instance | BindingFlags.NonPublic);
            while (DateTime.UtcNow < wait) { Tick(); Thread.Sleep(20); small = (Window)cardSlot.GetValue(win); if (small != null && ((TextBlock)((FrameworkElement)small.Content).FindName("CardFigure")).Text != "") break; }
            if (small != null) { small.Left = -3000; Tick(); small.UpdateLayout(); var b = new RenderTargetBitmap((int)small.ActualWidth, (int)small.ActualHeight, 96, 96, PixelFormats.Pbgra32); b.Render(small); var en = new PngBitmapEncoder(); en.Frames.Add(BitmapFrame.Create(b)); using (var f = File.Create("obj/price-card-compact.png")) en.Save(f); }
            if (small != null)
            {
                var cardView = (FrameworkElement)small.Content;
                if (((TextBlock)cardView.FindName("CardBasis")).Visibility != Visibility.Visible
                    || ((Expander)cardView.FindName("CardFiltersExpander")).Visibility != Visibility.Collapsed)
                    throw new Exception("Compact price card lost the basis or kept filters");
                small.Close();
            }
            game.Target = 0; fake.Close();
            Click("Setup"); Tick(); Render("settings-compact");
            Find<FrameworkElement>("PriceKey").BringIntoView(); Tick(); Render("settings-keys-compact"); Click("CloseSettings");
            Click("BuildBadge"); Tick();
            Find<Expander>("TrackerExpander").IsExpanded = true;
            Find<Expander>("ChecklistExpander").IsExpanded = true;
            Find<FrameworkElement>("TrackerExpander").BringIntoView(); Tick();
            Render("build-compact"); Click("Discard");
            // Compact workbench views
            Click("ToolsButton"); Click("Tab0");
            Private("SetItem", "Item Class: Crossbows\nRarity: Rare\nDrop Bow\nCrossbow\n--------\nPhysical Damage: 20-40\nElemental Damage: 5-15, 10-30\nAttacks per Second: 1.50\n+20% to Fire Resistance");
            typeof(MainWindow).GetField("comparison", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(win, "Item Class: Crossbows\nRarity: Rare\nEquipped Bow\nCrossbow\n--------\nQuality: +20%\nPhysical Damage: 24-48\nElemental Damage: 5-15, 10-30\nAttacks per Second: 1.50\n+10% to Fire Resistance");
            Private("DrawItems"); Tick();
            if (Find<TextBlock>("DeltaHeading").Text != "A minus B · projected at 20% quality")
                throw new Exception("Compact CompareQuality20 heading mismatch");
            Render("compare-quality20-compact");
            typeof(MainWindow).GetField("comparison", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(win, "");
            Private("SetItem", "Item Class: Rings\nRarity: Rare\nTest Ring\nGold Ring\n--------\n+50 to maximum Life\n+10% to Fire Resistance");
            Private("DrawItems"); Tick(); Render("workbench-compact");
            Private("SetItem", "Item Class: Waystones\nRarity: Rare\nDoom Passage\nWaystone (Tier 15)\n--------\nItem Level: 80\n--------\nPlayers have -12% to all maximum Resistances\nPlayers cannot Regenerate Life, Mana or Energy Shield");
            Private("DrawItems"); Tick(); Render("waystone-warnings-compact");
            Click("Tab1"); Find<Expander>("AnointExpander").IsExpanded = false; Find<Expander>("RunesExpander").IsExpanded = false; Find<Expander>("RegexExpander").IsExpanded = true; Tick();
            var compactPresetActions = (StackPanel)((DockPanel)Find<StackPanel>("RegexPresetRows").Children[0]).Children[0];
            ((Button)compactPresetActions.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Tick();
            Find<FrameworkElement>("RegexPresetRows").BringIntoView(); Tick(); Render("craft-compact");
            Find<Expander>("RegexExpander").IsExpanded = false; Find<Expander>("RunesExpander").IsExpanded = true; Tick();
            var compactRuneUntil = DateTime.UtcNow.AddSeconds(5);
            while (!Visuals<TextBlock>(Find<StackPanel>("RuneRows")).Any(tb => tb.Text.EndsWith(" ex") || tb.Text.EndsWith(" div")) && DateTime.UtcNow < compactRuneUntil)
            { Tick(); Thread.Sleep(20); }
            if (Find<StackPanel>("RuneRows").Children.Count != 15 || !Visuals<TextBlock>(Find<StackPanel>("RuneRows")).Any(tb => tb.Text.EndsWith(" ex")))
                throw new Exception("Compact RunesExpander rows or live price badges mismatch");
            Find<Expander>("RunesExpander").BringIntoView(new Rect(0, 0, 1, 260)); Tick(); Render("craft-runes-compact");
            Click("Tab2"); Find<Expander>("RatesExpander").IsExpanded = false; Tick(); Render("trade-compact");
            Find<Expander>("RatesExpander").IsExpanded = true; Tick();
            if (Find<TextBlock>("SplitResult").Text != "2 div + 40 ex" || !Find<Button>("CopySplitButton").IsEnabled)
                throw new Exception("Compact split calculator state mismatch: " + Find<TextBlock>("SplitResult").Text);
            Find<FrameworkElement>("RatesExpander").BringIntoView(); Tick(); Render("currency-rates-compact");
            Click("Tab3"); Tick();
            if (!Find<TextBlock>("ManualValueHint").IsVisible) throw new Exception("Compact ManualValueHint should be visible when empty");
            Render("stash-compact");
            Find<Expander>("LootTallyExpander").IsExpanded = true; Tick();
            Find<TextBox>("TallyInput").Text = "1 Divine Orb\n14 Exalted Orb";
            Click("TallyAdd");
            var compactTallyUntil = DateTime.UtcNow.AddSeconds(5);
            while (!Find<TextBlock>("TallyTotal").IsVisible && DateTime.UtcNow < compactTallyUntil) { Tick(); Thread.Sleep(20); }
            if (!Find<TextBlock>("TallyTotal").Text.Contains("114 ex"))
                throw new Exception("Compact LootTally mismatch: " + Find<TextBlock>("TallyTotal").Text);
            Find<Expander>("LootTallyExpander").BringIntoView(); Tick(); Render("stash-tally-compact");
            Click("TallyClear"); Find<Expander>("LootTallyExpander").IsExpanded = false; Tick();
            // Compact context & campaign guide check
            Click("Inspect"); Tick();
            var compactSessionExp = Visuals<Expander>(Find<FrameworkElement>("Inspector")).First(ex => Equals(ex.Header, "Session & recent areas"));
            compactSessionExp.IsExpanded = true; Tick();
            if (Find<StackPanel>("MapRunRows").Children.Count != 2 || !Find<Button>("ResetSessionButton").IsVisible)
                throw new Exception("Compact ContextView MapRunRows or ResetSessionButton missing");
            Find<FrameworkElement>("MapRunRows").BringIntoView(); Tick(); Render("context-runs-compact");
            Visuals<ScrollViewer>(Find<FrameworkElement>("Inspector")).First().ScrollToHome(); Tick();
            Render("context-compact");
            Find<FrameworkElement>("CampaignSteps").BringIntoView(); Tick(); Render("campaign-guide-compact");
            Find<Expander>("SessionHistoryExpander").IsExpanded = true;
            Find<FrameworkElement>("SessionHistoryExpander").BringIntoView(); Tick();
            if (Find<StackPanel>("SessionHistoryRows").Children.Count == 0) throw new Exception("Compact session history missing");
            Render("session-history-compact");
            // Compact popups & tour steps
            Click("HelpButton"); Tick(); Render("hotkey-sheet-compact");
            Click("StartTourButton"); Tick(); Render("tour-step1-compact");
            Click("TourNext"); Tick(); Click("TourNext"); Tick(); Render("tour-step3-compact");
            var tourNext = Find<Button>("TourNext");
            var tourSv = Visuals<ScrollViewer>(Find<FrameworkElement>("TourSheet")).FirstOrDefault();
            if (tourSv != null && tourNext.IsDescendantOf(tourSv))
            {
                var nextRect = tourNext.TransformToAncestor(tourSv).TransformBounds(new Rect(0, 0, tourNext.ActualWidth, tourNext.ActualHeight));
                if (nextRect.Bottom > tourSv.ViewportHeight + 0.5)
                    throw new Exception($"TourStep3 action buttons clipped at compact height: {nextRect.Bottom:0.#} > {tourSv.ViewportHeight:0.#}");
            }
            Click("TourNext"); Tick(); Render("tour-step4-compact");
            Click("TourSkip"); Tick();
            // Floating orb check and render
            SendMessage(hwnd, 0x312, 1, 0); Tick();
            var orb = (Window)typeof(MainWindow).GetField("orb", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(win);
            if (win.IsVisible || orb == null || !orb.IsVisible) throw new Exception("Floating button");
            orb.Left = -3000; Tick(); orb.UpdateLayout();
            var orbBmp = new RenderTargetBitmap((int)orb.ActualWidth, (int)orb.ActualHeight, 96, 96, PixelFormats.Pbgra32); orbBmp.Render(orb);
            var orbPng = new PngBitmapEncoder(); orbPng.Frames.Add(BitmapFrame.Create(orbBmp)); using (var of = File.Create("obj/orb.png")) orbPng.Save(of);
            ((Button)orb.Content).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Tick();
            if (!win.IsVisible || orb.IsVisible) throw new Exception("Floating restore");
            // Track 7: Mini-timer pill lifecycle & render
            File.AppendAllText(Path.Combine(folder.FullName, "Client.txt"),
                $"\n{DateTime.Now.AddMinutes(-3).AddSeconds(-42):yyyy/MM/dd HH:mm:ss} 8 1 [INFO Client 77] : You have entered Mire.\n");
            Private("ReadArea"); Tick();
            Click("Setup"); Tick();
            Find<CheckBox>("MiniTimer").IsChecked = true; Tick();
            Click("SaveSettings"); Tick();
            SendMessage(hwnd, 0x312, 1, 0); Tick();
            var mt = (Window)typeof(MainWindow).GetField("miniTimer", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(win)!;
            if (win.IsVisible || mt == null || !mt.IsVisible || mt.ShowActivated || !mt.Topmost || mt.ShowInTaskbar)
                throw new Exception("Mini-timer pill did not open non-activating and topmost on HideOverlay");
            var mtHwnd = new WindowInteropHelper(mt).Handle;
            int mtExStyle = GetWindowLongW(mtHwnd, -20);
            if ((mtExStyle & 0x08000000) == 0 || (mtExStyle & 0x00000080) == 0)
                throw new Exception($"Mini-timer missing WS_EX_NOACTIVATE|WS_EX_TOOLWINDOW: 0x{mtExStyle:X}");
            mt.Left = -3000; Tick(); mt.UpdateLayout();
            var mtView = (FrameworkElement)mt.Content; T MtPart<T>(string n) => (T)mtView.FindName(n);
            if (!MtPart<TextBlock>("PillMapTimer").Text.StartsWith("03:")
                || !MtPart<TextBlock>("PillMapsPerHour").Text.EndsWith("maps/hr")
                || !MtPart<TextBlock>("PillExPerHour").Text.EndsWith("ex/hr")
                || MtPart<System.Windows.Shapes.Ellipse>("PillStatusDot").Fill != Palette.Gain)
                throw new Exception($"Mini-timer pill metrics mismatch: {MtPart<TextBlock>("PillMapTimer").Text} | {MtPart<TextBlock>("PillMapsPerHour").Text} | {MtPart<TextBlock>("PillExPerHour").Text}");
            var mtBmp = new RenderTargetBitmap((int)mt.ActualWidth, (int)mt.ActualHeight, 96, 96, PixelFormats.Pbgra32); mtBmp.Render(mt);
            var mtPng = new PngBitmapEncoder(); mtPng.Frames.Add(BitmapFrame.Create(mtBmp)); using (var mf = File.Create("obj/mini-timer.png")) mtPng.Save(mf);
            MtPart<Button>("PillRestore").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Tick();
            if (!win.IsVisible || mt.IsVisible) throw new Exception("PillRestore / RestoreOverlay did not hide mini-timer");
            Click("Setup"); Tick();
            Find<CheckBox>("MiniTimer").IsChecked = false; Tick();
            Click("SaveSettings"); Tick();
            // Session history: reload from disk, verify the export payload and clear.
            {
                var ledger = (SessionLedger)typeof(MainWindow).GetField("ledger", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(win)!;
                bool NoSavedRows() => Find<StackPanel>("SessionHistoryRows").Children.Count == 0
                    || (Find<StackPanel>("SessionHistoryRows").Children.Count == 1
                        && Find<StackPanel>("SessionHistoryRows").Children[0] is TextBlock placeholder
                        && placeholder.Text.StartsWith("No saved sessions"));
                var saved = ledger.Store.Sessions.Count;
                ledger.Store.Sessions.Clear();
                Private("DrawSessionHistory"); Tick();
                if (!NoSavedRows())
                    throw new Exception("Session history rows survived an empty store");
                ledger.Load(); Private("DrawSessionHistory"); Tick();
                if (ledger.Store.Sessions.Count != saved || saved == 0 || Find<StackPanel>("SessionHistoryRows").Children.Count == 0)
                    throw new Exception("Session history did not reload from disk");
                var export = JsonSerializer.Serialize(ledger.Store, new JsonSerializerOptions { WriteIndented = true });
                if (!export.Contains("\"SchemaVersion\"") || export.Contains("Buyer") || export.Contains("Seller"))
                    throw new Exception("Session export payload is missing the schema or leaks a seller name");
                ledger.Clear(); Private("DrawSessionHistory"); Tick();
                if (ledger.Store.Sessions.Count != 0 || !NoSavedRows()
                    || Find<TextBlock>("SessionHistoryStatus").Text.Contains("saved locally"))
                    throw new Exception("Session history clear did not empty the ledger or UI");
            }
        }
        // The Journal suites open their own overlay windows. Release the main overlay first so the
        // two windows never compete for the same global Alt+ shortcuts, and keep the shared
        // Application alive for them (DesktopCheck still owns the final Shutdown).
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        typeof(MainWindow).GetField("exiting", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(win, true);
        win.Close();
        JournalDesktopCheck.Run();
        JournalUiCheck.Run();
        JournalQaCheck.Run();
        journal.Remove(chat.Id); folder.Delete(true); Directory.Delete(tradeFolder, true);
        app.Shutdown();
        byte[] realProfileAfter = File.Exists(realProfilePath) ? File.ReadAllBytes(realProfilePath) : null;
        bool profileMutated = (realProfileBefore == null) != (realProfileAfter == null)
            || (realProfileBefore != null && !realProfileBefore.AsSpan().SequenceEqual(realProfileAfter));
        if (profileMutated)
            throw new Exception("DesktopCheck mutated %LOCALAPPDATA%\\EmberPoE2\\profile.json");
        try
        {
            if (Profile.StorageFolder.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase) && Directory.Exists(Profile.StorageFolder))
                Directory.Delete(Profile.StorageFolder, true);
        }
        catch { }
        Console.WriteLine("Desktop PASS");
    }
    static IEnumerable<T> Visuals<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var deep in Visuals<T>(child)) yield return deep;
        }
    }
}


