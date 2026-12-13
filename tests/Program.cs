using Ember;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

class Check : HttpMessageHandler
{
    bool reject;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
    {
        var body = await req.Content.ReadAsStringAsync(ct);
        if (req.Headers.Authorization?.Parameter != "dummy" || body.Contains("dummy") || !body.Contains("Rarity") || !body.Contains("testbuild") || body.Contains("PRIVATE")) throw new Exception(body);
        if (!body.Contains("\"stream\":true")) throw new Exception();
        return new(reject ? System.Net.HttpStatusCode.Unauthorized : System.Net.HttpStatusCode.OK) { Content = new StringContent(": ping\n\ndata: {\"choices\":[{\"delta\":{\"content\":\"o\"}}]}\n\ndata: {\"choices\":[{\"delta\":{\"content\":\"k\"}}]}\n\ndata: [DONE]\n") };
    }
    [STAThread]
    static void Main(string[] args)
    {
        if (args.Contains("--review")) { Live.Run("stacks"); Live.Run("prices"); return; }
        if (args.Contains("--phase3")) { Phase3.Run(); return; }
        if (args.Contains("--desktop")) { DesktopCheck.Run(args.Contains("--live")); return; }
        if (args.Contains("--model")) { Live.Run(); return; }
        if (args.Contains("--live"))
        {
            var know = new Knowledge(new HttpClient());
            var result = know.Lookup("Galvanic Rounds Draven The Mysterious Shade", "", "Mausoleum of the Praetor", "Orb of Alchemy", "", default).GetAwaiter().GetResult();
            result.Add(know.Market("Headhunter", "", default, "UniqueAccessories").GetAwaiter().GetResult());
            result.Add(know.Skills("Crossbow", default).GetAwaiter().GetResult());
            foreach (var label in new[] { "PoE 2 Wiki", "Draven", "Mysterious Shade", "Galvanic Rounds", "Patch", "Mausoleum", "Skill gems" })
                if (!result.Any(s => s != null && s.Title.Contains(label) && s.Text.Length > 35 && RichAnswer.Safe(s.Url))) throw new Exception("Missing " + label);
            if (result.Count(s => s != null && s.Title.Contains("poe.ninja")) < 2) throw new Exception("Missing quote");
            foreach (var src in result) Console.WriteLine(src.Title + " " + src.Text[..Math.Min(125, src.Text.Length)]);
            return;
        }
        var path = Context.Locate();
        if (path != "") Console.WriteLine(GameLog.Read(path).Area);
        var file = Path.GetTempFileName();
        File.WriteAllText(file, "[DEBUG Client 1] Generating level 8 area \"abc\"\n[INFO Client 1] [SCENE] Set Source [Test]\n[INFO Client 1] : Example (Mercenary) is now level 9\n[INFO Client 1] Player: PRIVATE");
        var game = GameLog.Read(file);
        if (game.Area != "Test · Area level 8" || game.Characters["Example"].Level != 9) throw new Exception();
        File.AppendAllText(file, "\n[DEBUG Client 2] Generating level 10 area \"G1_10\"\n[INFO Client 2] [SCENE] Set Source [Next]\n[INFO Client 2] : Other (Monk) is now level 10");
        game = GameLog.Read(file);
        if (game.Act != "Act 1" || game.Latest != "Other" || game.Characters.Count != 2 || game.Levels != 1 || game.Visits != 1 || game.Trail.Count != 2) throw new Exception();
        File.Delete(file);
        string item = "Item Class: Rings\nRarity: Rare\nTest ring\n--------\nmods";
        if (Context.ItemTitle(item) != "Test ring") throw new Exception();
        var p = new Profile(Secret: Profile.Protect("dummy"), Build: "testbuild", IncludeArea: false);
        var hidden = Router.Messages(p with { IncludeCharacter = false, ShareBuild = false }, "PRIVATE", "", [], "Hi", "PRIVATE", new("PRIVATE"), game).Last().content;
        if (hidden.Contains("PRIVATE") || hidden.Contains("Next") || hidden.Contains("testbuild")) throw new Exception("Disabled context leaked");
        var shown = Router.Messages(p with { IncludeArea = true }, game.Area, "", [], "Hi", game.Characters["Other"].ToString(), new("Skill A"), game).Last().content;
        if (!shown.Contains("Skill A") || !shown.Contains("Monk") || !shown.Contains("Act 1") || shown.Contains("Other")) throw new Exception("Unexpected profile context");
        var handler = new Check();
        var router = new Router(new HttpClient(handler));
        var msgs = Router.Messages(p, "PRIVATE", item, [], "Hi");
        var chunks = new List<string>(); if (router.Ask(p, msgs, default, chunks.Add).GetAwaiter().GetResult() != "ok" || chunks.Count != 2) throw new Exception();
        using var cancel = new CancellationTokenSource();
        try { router.Ask(p, msgs, cancel.Token, _ => cancel.Cancel()).GetAwaiter().GetResult(); throw new Exception("Cancellation ignored"); }
        catch (OperationCanceledException) { }
        handler.reject = true;
        try { router.Ask(p, msgs, default).GetAwaiter().GetResult(); throw new Exception(); }
        catch (InvalidOperationException ex) when (ex.Message.Contains("key")) { }
        var app = new Application();
        var win = new MainWindow { RefreshModels = false };
        win.ShowActivated = false;
        win.ShowInTaskbar = false;
        win.Left = -5000; win.Show();
        win.UpdateLayout();
        var bmp = new RenderTargetBitmap((int)win.ActualWidth, (int)win.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(win);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var stream = File.Create("obj/preview.png"); encoder.Save(stream);
        void Click(string name) => ((Button)win.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Render(string name)
        {
            win.UpdateLayout();
            var image = new RenderTargetBitmap((int)win.ActualWidth, (int)win.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            image.Render(win);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image));
            using var output = File.Create("obj/" + name + ".png"); png.Save(output);
        }
        Click("Inspect"); Render("context"); Click("TogglePayload");
        if (!((TextBox)win.FindName("Payload")).Text.Contains("Context JSON")) throw new Exception();
        Click("Back"); Click("BuildBadge"); Render("build");
        var profiles = (ComboBox)win.FindName("Profiles");
        if (profiles.Items.Count > 1) { profiles.SelectedIndex = 1; profiles.SelectedIndex = 0; }
        Click("Discard");
        // First-run empty states for every panel, for design review.
        Click("ToolsButton"); Render("empty-compare");
        foreach (var (tab, name) in new[] { ("Tab1", "empty-craft"), ("Tab2", "empty-trade"), ("Tab3", "empty-stash") }) { Click(tab); Render(name); }
        Click("ChatLog"); Render("empty-history"); Click("NavChat");
        ((Button)win.FindName("Setup")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        win.UpdateLayout();
        if (!((FrameworkElement)win.FindName("Options")).IsVisible) throw new Exception();
        var settings = new RenderTargetBitmap((int)win.ActualWidth, (int)win.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        settings.Render(win);
        var snapshot = new PngBitmapEncoder(); snapshot.Frames.Add(BitmapFrame.Create(settings));
        using var second = File.Create("obj/settings.png"); snapshot.Save(second);
        var combo = (ComboBox)win.FindName("Model");
        win.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        combo.IsDropDownOpen = true; win.UpdateLayout();
        win.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        Console.WriteLine($"{combo.IsLoaded} {combo.IsDropDownOpen} {combo.ItemContainerGenerator.Status} {combo.SelectedValue}");
        combo.SelectedIndex = 1;
        if (combo.SelectedValue is not string || combo.ItemContainerGenerator.ContainerFromIndex(1) is not ComboBoxItem) throw new Exception();
        combo.IsDropDownOpen = false;
        win.Close();
        if (win.IsVisible) throw new Exception();
        win.Show();
        if (((ComboBox)win.FindName("Model")).Items.Count < 10) throw new Exception();
        app.Shutdown();
        Console.WriteLine("PASS");
    }
}




