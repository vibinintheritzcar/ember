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
    public nint Target;
    public override nint GameWindow() => Target;
    public override Task<string> CopyHovered(nint target) => Task.FromResult("Item Class: Rings\nRarity: Rare\nTest Ring\nGold Ring\n--------\n+50 to maximum Life\n+10% to Fire Resistance");
}
class DesktopCheck : HttpMessageHandler
{
    public bool Empty;
    public bool ReceivedItems;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
    {
        var body = await req.Content.ReadAsStringAsync(token);
        ReceivedItems = body.Contains("Test Ring") && body.Contains("Other Ring");
        var answer = "## Choose **Test Ring**\n\n| Modifier | A | B |\n|---|---|---|\n|Life|50|25|\n|Fire resistance|10%|12%|\n\n- More life on **Test Ring** [1]\n- Check your resistances.";
        var stream = "data: " + JsonSerializer.Serialize(new { choices = new[] { new { delta = new { content = Empty ? "" : answer } } }, usage = new { total_tokens = 236, cost = 0.0012 } }) + "\n\ndata: [DONE]\n";
        return new(System.Net.HttpStatusCode.OK) { Content = new StringContent(stream) };
    }
    [DllImport("user32.dll")] static extern nint SendMessage(nint window, int msg, nint w, nint l);
    [DllImport("user32.dll")] static extern int GetWindowLongW(nint h, int i);
    public static void Run(bool live)
    {
        var folder = Directory.CreateTempSubdirectory("EmberCheck");
        var journal = new Journal(folder.FullName);
        var p = live ? Profile.Load() : new Profile(Secret: Profile.Protect("dummy"));
        if (live && (p.Model != "meta/muse-ember-1.1:free" || p.Secret == "")) throw new Exception("Expected free model");
        var profile = new Profile(p.Model, p.Secret, Log: Path.Combine(folder.FullName, "none"), Pinned: "Fixture", Options: new(Research: live, Toggle: "U", Analyze: "J", Capture: "I", Pass: "K"));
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
        var game = new TestGame(); var win = new MainWindow(profile, journal, live ? null : new Router(new HttpClient(backend))) { Game = game, RefreshModels = false, ShowActivated = false, ShowInTaskbar = false, Left = -4000 };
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
        var hwnd = new WindowInteropHelper(win).Handle;
        SendMessage(hwnd, 0x312, 4, 0);
        if ((GetWindowLongW(hwnd, -20) & 32) == 0) throw new Exception("Click through");
        SendMessage(hwnd, 0x312, 4, 0);
        if ((GetWindowLongW(hwnd, -20) & 32) != 0) throw new Exception("Restore");
        Click("Setup"); var combo = Find<ComboBox>("Model"); var count = combo.Items.Count;
        Find<CheckBox>("VisionOnly").IsChecked = true;
        if (combo.Items.Count == 0 || combo.Items.Count >= count || combo.Items.Cast<MainWindow.Choice>().Any(c => !c.vision)) throw new Exception("Vision filter");
        Click("CloseSettings");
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
        var loaded = journal.Read("Fixture");
        if (loaded.Count != 1 || journal.Read("Other").Count != 0) throw new Exception("Save failed: " + Find<TextBlock>("Notice").Text);
        var chat = loaded.Single(); var turn = chat.Turns.Single();
        Console.WriteLine(turn.Usage.Label + " · " + turn.Sources.Count + " sources");
        if (live) { Console.WriteLine(turn.Answer[..Math.Min(480, turn.Answer.Length)]); if (turn.Sources.Count == 0 || turn.Usage.Tokens == 0) throw new Exception(); }
        else if (!backend.ReceivedItems || turn.Usage.Cost != 0.0012m || !RichAnswer.Render(turn).Children.OfType<ScrollViewer>().Any()) throw new Exception("Request/Markdown");
        if (File.ReadAllText(folder.GetFiles("*.chat").Single().FullName).Contains(turn.Question)) throw new Exception("Not encrypted");
        Click("Plus"); Click("ChatLog");
        var filter = Find<TextBox>("Search"); filter.Text = "NoMatchXXX";
        var results = Find<StackPanel>("Results");
        if (results.Children[0] is DockPanel) throw new Exception("No match");
        filter.Text = live ? "Mercenary" : "resistances";
        Render("history");
        ((Button)((DockPanel)results.Children[0]).Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Render(live ? "liveanswer" : "answer");
        if (Find<StackPanel>("Transcript").Children.Count != 2) throw new Exception("Reopen");
        if (!live)
        {
            backend.Empty = true; input.Text = "Test retry"; Send();
            if (input.Text != "Test retry" || journal.Read("Fixture").Single().Turns.Count != 1) throw new Exception("Empty response");
        }
        if (!live)
        {
            var settings = typeof(MainWindow).GetField("profile", BindingFlags.Instance | BindingFlags.NonPublic);
            settings.SetValue(win, profile with { Options = profile.Prefs with { Opacity = 0.75, Compact = true } });
            Private("ApplyDisplay"); Tick();
            if (win.Height != Math.Min(520, SystemParameters.WorkArea.Height - 24) || win.Width != 360 || win.Opacity != 0.75 || Find<FrameworkElement>("Shortcut").IsVisible) throw new Exception("Compact");
            Render("compact");
            SendMessage(hwnd, 0x312, 1, 0); Tick();
            var orb = (Window)typeof(MainWindow).GetField("orb", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(win);
            if (win.IsVisible || orb == null || !orb.IsVisible) throw new Exception("Floating button");
            ((Button)orb.Content).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Tick();
            if (!win.IsVisible || orb.IsVisible) throw new Exception("Floating restore");
        }
        journal.Remove(chat.Id); folder.Delete();
        app.Shutdown();
        Console.WriteLine("Desktop PASS");
    }
}


