using Ember;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

class ProbeGameInput : GameInput
{
    public string HoveredText = "";
    public override nint GameWindow() => 1;
    public override Task<string> CopyHovered(nint target) => Task.FromResult(HoveredText);
}
class ProbeTradeHandler : TradeFixture
{
    public TaskCompletionSource<bool> DelayUniqueOverview;
    public TaskCompletionSource<bool> DelaySearch;
    public bool UniqueOverviewStarted;
    public bool SearchStarted;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
    {
        var url = req.RequestUri!.ToString();
        if (url.Contains("stash/current/item/overview") && DelayUniqueOverview is { } du)
        {
            UniqueOverviewStarted = true;
            await du.Task.WaitAsync(token);
        }
        if (url.Contains("/api/trade2/search/") && DelaySearch is { } ds)
        {
            SearchStarted = true;
            await ds.Task.WaitAsync(token);
        }
        return await base.SendAsync(req, token);
    }
}
class FakeBuildHttp : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
    {
        var url = req.RequestUri!.ToString();
        if (url == "https://mobalytics.gg/poe-2/builds/test")
        {
            var html = """
            <html><head>
            <title>LA Deadeye Guide</title>
            <meta property="og:description" content="Fast mapper"/>
            </head><body>
            <h2>Skills</h2><ul><li>Lightning Arrow + Martial Tempo</li></ul>
            <h2>Passives</h2><p>Tailwind</p>
            <h2>Goals</h2><ul><li>Get 75% Chaos Res</li></ul>
            </body></html>
            """;
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(html, System.Text.Encoding.UTF8, "text/html") });
        }
        if (url == "https://mobalytics.gg/redirect-local")
        {
            var r = new HttpResponseMessage(System.Net.HttpStatusCode.Redirect);
            r.Headers.Location = new Uri("http://127.0.0.1/");
            return Task.FromResult(r);
        }
        if (url == "https://mobalytics.gg/huge")
        {
            var big = new MemoryStream(new byte[513 * 1024]);
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StreamContent(big) });
        }
        return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
    }
}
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
        if (args.Contains("--journal")) { JournalCoreCheck.Run(); return; }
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
            foreach (var src in result) if (src != null) Console.WriteLine(src.Title + " " + src.Text[..Math.Min(125, src.Text.Length)]);
            return;
        }
        if (!Profile.StorageFolder.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase))
            throw new Exception("Test storage is not isolated under the temporary folder: " + Profile.StorageFolder);
        var path = Context.Locate();
        if (path != "") Console.WriteLine(GameLog.Read(path).Area);
        var file = Path.GetTempFileName();
        File.WriteAllText(file, "[DEBUG Client 1] Generating level 8 area \"abc\"\n[INFO Client 1] [SCENE] Set Source [Test]\n[INFO Client 1] : Example (Mercenary) is now level 9\n[INFO Client 1] Player: PRIVATE");
        var game = GameLog.Read(file);
        if (game.Area != "Test · Area level 8" || game.Characters["Example"].Level != 9) throw new Exception();
        File.AppendAllText(file, "\n[DEBUG Client 2] Generating level 10 area \"G1_10\"\n[INFO Client 2] [SCENE] Set Source [Next]\n[INFO Client 2] : Other (Monk) is now level 10");
        game = GameLog.Read(file);
        if (game.Act != "Act 1" || game.Latest != "Other" || game.Characters.Count != 2 || game.Levels != 1 || game.Visits != 1 || game.Trail.Count != 2) throw new Exception();
        File.WriteAllText(file, "[INFO Client 3] @From Buyer: Hi, I'd like to buy your Storm Band listed for 2 Divine Orbs in Standard");
        var contraction = GameLog.Read(file);
        if (contraction.Whispers.Count != 1 || contraction.Whispers[0].Currency != "divine" || contraction.Whispers[0].Amount != 2m)
            throw new Exception("Whisper contraction parsing failed");
        File.Delete(file);
        string item = "Item Class: Rings\nRarity: Rare\nTest ring\n--------\nmods";
        if (Context.ItemTitle(item) != "Test ring") throw new Exception();
        var p = new Profile(Secret: Profile.Protect("dummy"), Build: "testbuild", IncludeArea: false);
        var hidden = Router.Messages(p with { IncludeCharacter = false, ShareBuild = false }, "PRIVATE", "", [], "Hi", "PRIVATE", new("PRIVATE"), game).Last().content;
        if (hidden.Contains("PRIVATE") || hidden.Contains("Next") || hidden.Contains("testbuild")) throw new Exception("Disabled context leaked");
        var shown = Router.Messages(p with { IncludeArea = true }, game.Area, "", [], "Hi", game.Characters["Other"].ToString(), new("Skill A"), game).Last().content;
        if (!shown.Contains("Skill A") || !shown.Contains("Monk") || !shown.Contains("Act 1") || shown.Contains("Other")) throw new Exception("Unexpected profile context");
        // Workbench results reach the helper only while sharing is on; the persona and the player's own keys are in the system prompt.
        var bench = new { priceCheck = new { item = "SECRETBENCH" } };
        var benchOff = Router.Messages(p with { Options = new(ShareTools: false) }, "", "", [], "Hi", workbench: bench);
        var benchOn = Router.Messages(p with { Options = new(Price: "K") }, "", "", [], "Hi", workbench: bench);
        if (benchOff.Last().content.Contains("SECRETBENCH") || !benchOn.Last().content.Contains("SECRETBENCH")) throw new Exception("Workbench sharing toggle");
        if (!benchOn[0].content.Contains("veteran exile") || !benchOn[0].content.Contains("Alt+K over an item") || !benchOn[0].content.Contains("you are still Ember")) throw new Exception("Persona");
        // Model picker: starred, then free, then paid; each by usage rank, unranked last in listed order; search matches name or id.
        var models = new List<MainWindow.Choice> { new("a/paid-top", "A: Paid Top", false, rank: 1), new("b/free-new", "B: Free New", true), new("c/free-top", "C: Free Top", true, rank: 3), new("openrouter/free", "Free router", true), new("d/paid-low", "D: Paid Low", false, true, rank: 9), new("e/paid-new", "E: Paid New", false) };
        var order = MainWindow.Order(models, new HashSet<string>()).Select(c => c.id).ToArray();
        if (string.Join(",", order) != "openrouter/free,c/free-top,b/free-new,a/paid-top,d/paid-low,e/paid-new") throw new Exception("Model order " + string.Join(",", order));
        var faved = MainWindow.Order(models, new HashSet<string> { "e/paid-new" });
        if (faved[0].id != "e/paid-new" || !faved[0].Favorite || faved[1].Favorite) throw new Exception("Favorites");
        if (MainWindow.Order(models, new HashSet<string>(), "paid low").Single().id != "d/paid-low" || MainWindow.Order(models, new HashSet<string>(), "", true).Single().id != "d/paid-low") throw new Exception("Model search");
        if (models[0].Meta != "#1 · Paid" || new MainWindow.Choice("x", "X (free)", true, true, rank: 2).Meta != "#2 · Vision · Free" || new MainWindow.Choice("y", "Y", false, input: 0.000003m).Meta != "$3/M") throw new Exception("Model meta");
        var page = "x{\\\"date\\\":\\\"2026-12-12 00:00:00\\\",\\\"model_permaslug\\\":\\\"m/one-20261201\\\",\\\"variant\\\":\\\"free\\\",\\\"total_completion_tokens\\\":5,\\\"total_prompt_tokens\\\":5}" + "\"model_permaslug\":\"m/two-20261101\",\"variant\":\"standard\",\"total_completion_tokens\":50,\"total_prompt_tokens\":1}";
        var ranks = MainWindow.Ranks(page);
        if (ranks.Count != 2 || ranks["m/two-20261101|standard"] != 1 || ranks["m/one-20261201|free"] != 2) throw new Exception("Ranks " + string.Join(",", ranks));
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
        // Live price checks, offline: query building, listing parsing, currency conversion, rate-limit lockout, demand hints.
        {
            if (Market.Normal("+28% to [Resistances|Fire Resistance]") != "#% to fire resistance" || Market.Normal("Adds 7 to 14 Physical Damage to Attacks") != "adds # to # physical damage to attacks") throw new Exception("Stat text");
            var ring = Gear.Read("Item Class: Rings\nRarity: Rare\nTest Ring\nGold Ring\n--------\nItem Level: 70\n--------\n{ Prefix Modifier \"Rotund\" (Tier: 2) — Life }\n+100(100-119) to maximum Life\n{ Suffix Modifier \"of the Furnace\" (Tier: 4) — Fire }\n+30(26-30)% to Fire Resistance\n{ Suffix Modifier \"of Speed\" (Tier: 1) }\n+15% increased Movement Speed");
            var folderSeed = TradeFixture.Seed(); var fixture = new TradeFixture();
            var prices = new Market(new HttpClient(fixture), folderSeed);
            var index = prices.Stats().GetAwaiter().GetResult();
            var (q, mods) = Market.Query(ring, index);
            var text = System.Text.Json.JsonSerializer.Serialize(q);
            if (mods != 3 || !text.Contains("\"type\":\"Gold Ring\"") || !text.Contains("\"min\":85") || !text.Contains("\"min\":25") || !text.Contains("\"option\":\"rare\"") || text.Contains("ilvl")) throw new Exception("Rare query " + text);
            var (relaxed, _) = Market.Query(ring, index, .85m, 2);
            if (!System.Text.Json.JsonSerializer.Serialize(relaxed).Contains("\"type\":\"count\"")) throw new Exception("Relaxed query");
            // Downside modifiers are filtered in the beneficial direction; positive and negative roll signs both work.
            var downside = Gear.Read("Item Class: Rings\nRarity: Rare\nHazard Ring\nGold Ring\n--------\nItem Level: 70\n--------\n+100 to maximum Life\n10% increased Damage Taken\n-20% to Fire Resistance");
            var downsideQuery = System.Text.Json.JsonSerializer.Serialize(Market.Query(downside, index).query);
            if (!downsideQuery.Contains("\"max\":8") || !downsideQuery.Contains("\"min\":-17") || !downsideQuery.Contains("\"min\":85"))
                throw new Exception("Downside query direction " + downsideQuery);
            if (!Gear.IsDownside("10% increased Damage Taken") || !Gear.IsDownside("20% reduced maximum Life") || Gear.IsDownside("+100 to maximum Life") || Gear.IsDownside("-20% to Fire Resistance"))
                throw new Exception("Downside detection");
            var unique = Gear.Read("Item Class: Rings\nRarity: Unique\nGrim Coil\nGold Ring\n--------\n+40 to maximum Life");
            var uq = System.Text.Json.JsonSerializer.Serialize(Market.Query(unique, index).query);
            if (!uq.Contains("\"name\":\"Grim Coil\"") || uq.Contains("stat_")) throw new Exception("Unique query");
            var asks = Market.Listings(TradeFixture.Listings);
            if (asks.Count != 3 || asks[0].Price != "2 exalted" || asks[0].Mods[1] != "+20% to Fire Resistance" || asks[1].Title != "Gold Ring of the Hearth" || asks[2].Level != 80) throw new Exception("Listings");
            var rates = new Dictionary<string, QuoteValue> { ["Exalted Orb"] = new(0.01m, "divine"), ["Divine Orb"] = new(1m, "divine") };
            var band = Market.Band(asks, rates, prices.Currencies().GetAwaiter().GetResult());
            if (band == null || band.Median != 3 || band.Currency != "exalted" || band.Samples != 3) throw new Exception("Band " + band);
            var plain = Market.Band(asks, null, prices.Currencies().GetAwaiter().GetResult());
            if (plain == null || plain.Samples != 2 || plain.Currency != "exalted") throw new Exception("Band without rates");
            var result = prices.Check(ring, "Standard", rates).GetAwaiter().GetResult();
            if (result.Total != 42 || result.Listings.Count != 3 || !fixture.LastSearch.Contains("explicit.stat_2250533757") || fixture.SentCookie || !result.Url.StartsWith("https://www.pathofexile.com/trade2/search/poe2/Standard?q=")) throw new Exception("Price check");
            int before = fixture.Requests.Count;
            prices.Check(ring, "Standard", rates).GetAwaiter().GetResult();
            if (fixture.Requests.Count != before) throw new Exception("Price cache");
            try { prices.Run("Standard", Market.Query(Gear.Read(ring.Raw.Replace("Gold Ring", "Not A Base")), index).query, rates, "").GetAwaiter().GetResult(); throw new Exception("Bad base accepted"); }
            catch (ArgumentException ex) when (ex.Message.Contains("Unknown item base type")) { }
            fixture.Refuse = true;
            try { prices.Run("Standard", q, rates, "").GetAwaiter().GetResult(); throw new Exception("Refusal ignored"); }
            catch (RateLimited ex) when (ex.Seconds >= 45) { }
            before = fixture.Requests.Count;
            try { prices.Run("Standard", q, rates, "").GetAwaiter().GetResult(); throw new Exception("Lockout ignored"); }
            catch (RateLimited) { }
            if (fixture.Requests.Count != before) throw new Exception("Request sent during lockout");
            if (Worth.Of(ring, ring.Rolls[0]) != Worth.Demand.Prized || Worth.Of(ring, ring.Rolls[1]) != Worth.Demand.Wanted || Worth.Of(ring, ring.Rolls[2]) != Worth.Demand.None) throw new Exception("Demand hints");
            var boots = Gear.Read("Item Class: Boots\nRarity: Magic\nQuick Boots\nLeather Boots\n--------\n+15% increased Movement Speed");
            if (Worth.Of(boots, boots.Rolls[0]) != Worth.Demand.Wanted) throw new Exception("Boot demand");
            // A corrupt trade reference cache is replaced instead of breaking price checks until the three-day TTL.
            var healFolder = TradeFixture.Seed();
            var healFixture = new TradeFixture();
            File.WriteAllText(Path.Combine(healFolder, "trade-stats.json"), "{not json");
            var heal = new Market(new HttpClient(healFixture), healFolder);
            var healed = heal.Stats().GetAwaiter().GetResult();
            if (!healed.Values.Contains("explicit.stat_3299347043") || !healFixture.Requests.Any(r => r.Contains("/api/trade2/data/stats")))
                throw new Exception("Corrupt reference cache was not repaired");
            if (!File.ReadAllText(Path.Combine(healFolder, "trade-stats.json")).StartsWith("{\"result\""))
                throw new Exception("Repaired reference cache was not written");
            var fallbackFolder = TradeFixture.Seed();
            File.Delete(Path.Combine(fallbackFolder, "trade-stats.json"));
            File.Delete(Path.Combine(fallbackFolder, "trade-static.json"));
            var fallbackFixture = new TradeFixture { FailReference = true };
            var fallbackMarket = new Market(new HttpClient(fallbackFixture), fallbackFolder);
            var fallback = fallbackMarket.Check(ring, "Standard", rates).GetAwaiter().GetResult();
            if (fallback.Total != 42 || !fallback.Basis.Contains("modifier index unavailable") || fallback.Band == null)
                throw new Exception("Reference-data failure fallback: " + fallback.Basis);
            Directory.Delete(fallbackFolder, true);
            Directory.Delete(healFolder, true);
            Directory.Delete(folderSeed, true);
        }
        // Gear verdict: transparent, build-aware comparison of two items in the same slot.
        {
            var better = Gear.Read("Item Class: Rings\nRarity: Rare\nCandidate\nGold Ring\n--------\n+100 to maximum Life\n+30% to Fire Resistance");
            var worse = Gear.Read("Item Class: Rings\nRarity: Rare\nEquipped\nGold Ring\n--------\n+50 to maximum Life\n+10% to Fire Resistance");
            var nearCap = new BuildStats(FireRes: 40);
            var assessment = Upgrade.Compare(better, worse, nearCap)!;
            if (assessment.Call != UpgradeCall.Upgrade || assessment.Score < 2
                || !assessment.Reasons.Any(r => r.Text.Contains("maximum Life"))
                || !assessment.Reasons.Any(r => r.Text.Contains("below cap")))
                throw new Exception("Upgrade verdict failed: " + System.Text.Json.JsonSerializer.Serialize(assessment));
            var capped = Upgrade.Compare(better, worse, new BuildStats(FireRes: 55))!;
            if (capped.Call != UpgradeCall.Upgrade || !capped.Reasons.Any(r => r.Text.Contains("75% cap")))
                throw new Exception("Upgrade cap-crossing reason failed");
            var belowCap = Gear.Read("Item Class: Rings\nRarity: Rare\nPlain Ring\nGold Ring\n--------\n+50 to maximum Life");
            var uncapped = Upgrade.Compare(belowCap, better, new BuildStats(FireRes: 80))!;
            if (uncapped.Call != UpgradeCall.Downgrade || !uncapped.Reasons.Any(r => r.Text.Contains("below the 75% cap")))
                throw new Exception("Upgrade cap-breaking reason failed");
            var spiritDown = Gear.Read("Item Class: Rings\nRarity: Rare\nSpirit Ring\nGold Ring\n--------\n+20 to Spirit");
            var spiritUp = Gear.Read("Item Class: Rings\nRarity: Rare\nPlain Ring\nGold Ring\n--------\n+100 to maximum Life");
            var spirit = Upgrade.Compare(spiritDown, spiritUp, new BuildStats(SpiritUsed: 90, SpiritMax: 100))!;
            if (spirit.Call != UpgradeCall.Downgrade || !spirit.Reasons.Any(r => r.Text.Contains("exceed your Spirit")))
                throw new Exception("Upgrade Spirit budget reason failed");
            var downside = Gear.Read("Item Class: Rings\nRarity: Rare\nHazard Ring\nGold Ring\n--------\n20% increased Damage Taken");
            var clean = Gear.Read("Item Class: Rings\nRarity: Rare\nClean Ring\nGold Ring\n--------\n+20 to maximum Life");
            var hazard = Upgrade.Compare(downside, clean)!;
            if (hazard.Call == UpgradeCall.Upgrade || !hazard.Reasons.Any(r => r.Text.Contains("increased Damage Taken")))
                throw new Exception("Upgrade downside reason failed");
            var bootsA = Gear.Read("Item Class: Boots\nRarity: Rare\nFast Boots\nLeather Boots\n--------\n+20% increased Movement Speed");
            var bootsB = Gear.Read("Item Class: Boots\nRarity: Rare\nSlow Boots\nLeather Boots\n--------\n+5% increased Movement Speed");
            if (Upgrade.Compare(bootsA, bootsB)!.Reasons.All(r => !r.Text.Contains("Movement Speed")))
                throw new Exception("Upgrade movement speed reason failed");
            var bowA = Gear.Read("Item Class: Bows\nRarity: Rare\nFast Bow\nComposite Bow\n--------\nPhysical Damage: 80-120\nAttacks per Second: 1.5");
            var bowB = Gear.Read("Item Class: Bows\nRarity: Rare\nSlow Bow\nComposite Bow\n--------\nPhysical Damage: 40-60\nAttacks per Second: 1.5");
            if (Upgrade.Compare(bowA, bowB)!.Call != UpgradeCall.Upgrade)
                throw new Exception("Upgrade weapon DPS reason failed");
            if (Upgrade.Compare(better, bowA) != null) throw new Exception("Upgrade cross-slot comparison should be null");
        }
        var app = new Application();
        var win = new MainWindow { RefreshModels = false, PersistBounds = false, Startup = new NoopStartupRegistration() };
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
        var combo = (ListBox)win.FindName("Model");
        win.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        var all = combo.Items.Count;
        var picked = combo.Items.Cast<MainWindow.Choice>().First(c => !c.free && c.rank == 0).id;
        var search = (TextBox)win.FindName("ModelSearch");
        search.Text = picked; win.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        if (combo.Items.Count == 0 || combo.Items.Count >= all) throw new Exception("Search did not filter");
        combo.SelectedIndex = 0; win.UpdateLayout();
        var row = (ListBoxItem)combo.ItemContainerGenerator.ContainerFromIndex(0);
        var star = FindChild<Button>(row);
        star.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        search.Text = ""; win.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        var top = (MainWindow.Choice)combo.Items[0];
        if (top.id != picked || !top.Favorite || combo.SelectedValue as string != picked) throw new Exception("Starred model not on top");
        win.UpdateLayout();
        var pickerShot = new RenderTargetBitmap((int)win.ActualWidth, (int)win.ActualHeight, 96, 96, PixelFormats.Pbgra32); pickerShot.Render(win);
        var pickerPng = new PngBitmapEncoder(); pickerPng.Frames.Add(BitmapFrame.Create(pickerShot)); using (var f = File.Create("obj/model-picker.png")) pickerPng.Save(f);
        search.Text = "zzzz-no-model"; win.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        if (combo.Items.Count != 0 || !((TextBlock)win.FindName("ModelHint")).Text.StartsWith("No model matches")) throw new Exception("Empty search");
        search.Text = "";
        win.Close();
        if (win.IsVisible) throw new Exception();
        win.Show();
        if (((ListBox)win.FindName("Model")).Items.Count < 10) throw new Exception();
        // Unique item roll grading (Ctrl+Alt+C ranges, dual ranges, inverted downside stats, plain Ctrl+C fallback)
        var uniqueAdv = Gear.Read("Item Class: Belts\nRarity: Unique\nIngenuity\nUtility Belt\n--------\nItem Level: 82\n--------\n{ Unique Modifier }\n+72(40-80)% increased bonuses gained from Equipped Rings\n{ Unique Modifier }\nAdds 14(10-15) to 28(20-30) Fire Damage\n{ Unique Modifier }\n12(10-20)% increased Damage taken\n{ Unique Modifier }\nCannot be Frozen");
        var grade = uniqueAdv.Grade() ?? throw new Exception("Unique grade missing");
        if (grade.Graded != 3 || grade.Total != 4 || grade.Rolls[0].Percent != 80 || grade.Rolls[1].Percent != 80 || grade.Rolls[2].Percent != 80 || !grade.Rolls[2].Inverted || grade.Score != 80)
            throw new Exception($"Unique grade math: {grade.Score} ({grade.Graded}/{grade.Total})");
        if (Gear.Read("Item Class: Belts\nRarity: Unique\nIngenuity\nUtility Belt\n--------\n+72% increased bonuses gained from Equipped Rings").Grade() != null)
            throw new Exception("Plain unique should not grade without ranges");
        if (Gear.Read("Item Class: Rings\nRarity: Rare\nTest Ring\nGold Ring\n--------\n+50(40-60) to maximum Life").Grade() != null)
            throw new Exception("Rare should not receive unique grade");
        // Local price history recording and deduplication
        var histStore = new Inventory();
        var t0 = DateTime.Now.AddHours(-2);
        histStore.RecordBand("item1", new Band(8, 10, 12, 5, "exalted") { At = t0 });
        histStore.RecordBand("item1", new Band(8, 10, 12, 5, "exalted") { At = t0.AddMinutes(3) }); // dedup within 10 min
        histStore.RecordBand("item1", new Band(11, 13, 15, 7, "exalted") { At = t0.AddHours(1) });
        if (histStore.PriceHistory["item1"].Count != 2 || histStore.Bands["item1"].Median != 13)
            throw new Exception("PriceHistory dedup/record failed");
        // M4: Waystone and Precursor Tablet hazard scanning + SavedSearch persistence
        var waystone = Gear.Read("Item Class: Waystones\nRarity: Rare\nDoom Passage\nWaystone (Tier 15)\n--------\nItem Level: 80\n--------\nPlayers have -12% to all maximum Resistances\nPlayers cannot Regenerate Life, Mana or Energy Shield\nMonsters gain 28% of Damage as Extra Cold Damage\n+25% increased Waystone drop chance");
        var hits = Hazards.Scan(waystone);
        if (!Hazards.Applies(waystone) || hits.Count != 3 || hits.Count(h => h.Severe) != 2 || hits[0].Tag != "-Max res")
            throw new Exception($"Waystone hazards: {hits.Count}");
        var tablet = Gear.Read("Item Class: Tablets\nRarity: Magic\nBreach Precursor Tablet\n--------\nPlayers are Cursed with Temporal Chains\n10% increased Quantity of Items found in your Maps");
        var thits = Hazards.Scan(tablet);
        if (!Hazards.Applies(tablet) || thits.Count != 1 || !thits[0].Severe || thits[0].Tag != "Temporal Chains")
            throw new Exception($"Tablet hazards: {thits.Count}");
        if (Hazards.Applies(Gear.Read("Item Class: Rings\nRarity: Rare\nTest Ring\nGold Ring\n--------\n+50 to maximum Life")))
            throw new Exception("Hazards should not apply to rings");
        var s1 = new SavedSearch("s1", "Life ring", "Gold Ring", "Rare", 75, 20, "exalted", true, [new("+50 to maximum Life", "explicit.stat_3299347043", 40)]);
        histStore.SaveSearch(s1);
        histStore.SaveSearch(s1 with { MaxPrice = 15 }); // overwrite by name
        if (histStore.Searches.Count != 1 || histStore.Searches[0].MaxPrice != 15 || !histStore.Searches[0].Summary().Contains("Gold Ring · Rare"))
            throw new Exception("SavedSearch store failed");
        if (!histStore.RemoveSearch("s1") || histStore.Searches.Count != 0)
            throw new Exception("SavedSearch remove failed");
        // M5: Bundled PoE 2 1.0 6-Act campaign guide
        if (Campaign.Acts.Count != 6 || Campaign.Acts.Sum(a => a.steps.Count(s => s.permanent)) < 20)
            throw new Exception($"Campaign data: {Campaign.Acts.Count} acts");
        var campDone = new HashSet<string> { "a1-beira", "a1-king" };
        var (cDone, cTotal) = Campaign.Progress(1, campDone, permanentOnly: true);
        if (cDone != 2 || cTotal != 5) throw new Exception($"Campaign progress: {cDone}/{cTotal}");
        // M6: Per-character hazard muting, RegexBuilder, and offline Atlas reference
        var mutedHits = Hazards.Scan(waystone, new HashSet<string> { "No regen" });
        if (mutedHits.Count != 2 || mutedHits.Any(h => h.Tag == "No regen"))
            throw new Exception("Muted hazards filter failed");
        var rxExclude = RegexBuilder.Build([], ["maximum.*res", "regenerat"]);
        var rxInclude = RegexBuilder.Build(["movement speed", "maximum life"], []);
        if (rxExclude != "\"!maximum.*res|regenerat\"" || rxInclude != "\"movement speed|maximum life\"" || rxExclude.Length > RegexBuilder.MaxLength)
            throw new Exception($"RegexBuilder failed: {rxExclude} | {rxInclude}");
        if (Atlas.Groups.Count < 2 || Atlas.Groups.Sum(g => g.entries.Count) < 10)
            throw new Exception("Atlas reference missing");
        // M7: Pseudo-stat computation and read-only Client.txt trade whisper parsing
        var resRing = Gear.Read("Item Class: Rings\nRarity: Rare\nPrism Band\nGold Ring\n--------\n+30% to Fire Resistance\n+25% to Cold Resistance\n+10% to all Elemental Resistances\n+20 to Strength\n+15 to Dexterity");
        var pseudos = Trade.PseudoStats(resRing).ToList();
        if (pseudos.Count != 2 || pseudos[0].Id != "pseudo.pseudo_total_elemental_resistance" || pseudos[0].Minimum != 68 || pseudos[1].Id != "pseudo.pseudo_total_attributes" || pseudos[1].Minimum != 28)
            throw new Exception($"PseudoStats failed: {string.Join(", ", pseudos)}");
        var wFile = Path.Combine(Path.GetTempPath(), "ember-whisper-test.txt");
        File.WriteAllText(wFile, "2026/12/13 05:10:00 12345 1 [INFO Client 99] @From <Guild> BuyerName: Hi, I would like to buy your Prism Band listed for 15 exalted in Conquerors of Wraeclast (stash tab \"Sell\"; position: left 1, top 1)\n2026/12/13 05:12:00 12346 1 [INFO Client 99] @To SellerName: Hi, I would like to buy your Ingenuity listed for 18.5 divine in Conquerors of Wraeclast\n");
        var wLog = GameLog.Read(wFile); File.Delete(wFile);
        if (wLog.Whispers.Count != 2 || !wLog.Whispers[0].Incoming || wLog.Whispers[0].Player != "BuyerName" || wLog.Whispers[0].Item != "Prism Band" || wLog.Whispers[0].Amount != 15 || wLog.Whispers[1].Incoming || wLog.Whispers[1].Amount != 18.5m)
            throw new Exception($"Whisper parse failed: {wLog.Whispers.Count}");
        // M8: Map pace timing and offline Distilled Emotion anoint search
        var paceFile = Path.Combine(Path.GetTempPath(), "ember-pace-test.txt");
        File.WriteAllText(paceFile, "2026/12/13 05:00:00 1 1 [INFO Client 77] : You have entered Mire.\n2026/12/13 05:04:00 2 1 [INFO Client 77] : You have entered Hideout.\n2026/12/13 05:05:00 3 1 [INFO Client 77] : You have entered Steppe.\n2026/12/13 05:11:00 4 1 [INFO Client 77] : You have entered Hideout.\n");
        var paceLog = GameLog.Read(paceFile); File.Delete(paceFile);
        if (paceLog.MapsRun != 2 || (int)paceLog.AvgMapTime.TotalMinutes != 5)
            throw new Exception($"Map pace failed: {paceLog.MapsRun} maps, {paceLog.AvgMapTime}");
        // Track 12: campaign zones are not map runs; a portal out and back into the same map instance (same seed) is one run.
        var runFile = Path.Combine(Path.GetTempPath(), "ember-runs-test.txt");
        File.WriteAllText(runFile, string.Join("\n",
        [
            "2026/12/13 06:00:00 1 1 [DEBUG Client 5] Generating level 12 area \"G1_4\" with seed 11",
            "2026/12/13 06:00:01 2 1 [INFO Client 5] : You have entered The Grelwood.",
            "2026/12/13 06:06:00 3 1 [DEBUG Client 5] Generating level 13 area \"G1_5\" with seed 12",
            "2026/12/13 06:06:01 4 1 [INFO Client 5] : You have entered The Red Vale.",
            "2026/12/13 06:12:00 5 1 [DEBUG Client 5] Generating level 1 area \"HideoutFelled\" with seed 1",
            "2026/12/13 06:12:01 6 1 [INFO Client 5] : You have entered Felled Hideout.",
            "2026/12/13 06:13:00 7 1 [DEBUG Client 5] Generating level 79 area \"MapBluff\" with seed 900",
            "2026/12/13 06:13:00 8 1 [INFO Client 5] : You have entered Bluff.",
            "2026/12/13 06:16:00 9 1 [DEBUG Client 5] Generating level 1 area \"HideoutFelled\" with seed 1",
            "2026/12/13 06:16:00 10 1 [INFO Client 5] : You have entered Felled Hideout.",
            "2026/12/13 06:17:00 11 1 [DEBUG Client 5] Generating level 79 area \"MapBluff\" with seed 900",
            "2026/12/13 06:17:00 12 1 [INFO Client 5] : You have entered Bluff.",
            "2026/12/13 06:19:00 13 1 [DEBUG Client 5] Generating level 1 area \"HideoutFelled\" with seed 1",
            "2026/12/13 06:19:00 14 1 [INFO Client 5] : You have entered Felled Hideout.",
            "2026/12/13 06:20:00 15 1 [DEBUG Client 5] Generating level 80 area \"MapBluff\" with seed 901",
            "2026/12/13 06:20:00 16 1 [INFO Client 5] : You have entered Bluff.",
            "2026/12/13 06:24:00 17 1 [DEBUG Client 5] Generating level 1 area \"HideoutFelled\" with seed 1",
            "2026/12/13 06:24:00 18 1 [INFO Client 5] : You have entered Felled Hideout."
        ]));
        var runLog = GameLog.Read(runFile); File.Delete(runFile);
        if (runLog.MapsRun != 2 || runLog.MapRuns.Count != 2
            || runLog.MapRuns[0].Zone != "Bluff" || runLog.MapRuns[0].Duration != TimeSpan.FromMinutes(5) || runLog.MapRuns[0].FinishedAt != new DateTime(2026, 12, 13, 6, 19, 0)
            || runLog.MapRuns[1].AreaLevel != 80 || runLog.MapRuns[1].Duration != TimeSpan.FromMinutes(4)
            || runLog.AvgMapTime != TimeSpan.FromSeconds(270)
            || string.IsNullOrEmpty(runLog.MapRuns[0].Key) || runLog.MapRuns[0].Key == runLog.MapRuns[1].Key
            || !runLog.MapRuns[0].Key.Contains("MapBluff"))
            throw new Exception($"Map run filtering/merge failed: {runLog.MapsRun} · {string.Join(", ", runLog.MapRuns)} · avg {runLog.AvgMapTime}");
        if (MainWindow.ReleaseSources.Length < 2 || !MainWindow.ReleaseSources[0].StartsWith("https://ember.ritzcar.dev/") || MainWindow.ReleaseSources.Any(u => !u.StartsWith("https://")))
            throw new Exception("Update check must try the public site manifest first, over HTTPS");
        // Session ledger: opt-in persistence, dedupe, trade status, character filtering and recovery.
        {
            var ledgerDir = Path.Combine(Path.GetTempPath(), "ember-ledger-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(ledgerDir);
            var ledgerPath = Path.Combine(ledgerDir, "ledger.json");
            var logPath = Path.Combine(ledgerDir, "Client.txt");
            File.WriteAllText(logPath, string.Join("\n",
            [
                "2026/12/14 10:00:00 1 1 [INFO Client 9] : Kaelen (Deadeye) is now level 85",
                "2026/12/14 10:01:00 2 1 [DEBUG Client 9] Generating level 80 area \"MapLedger\" with seed 42",
                "2026/12/14 10:01:01 3 1 [INFO Client 9] : You have entered Ledger Steppe.",
                "2026/12/14 10:06:00 4 1 [INFO Client 9] : You have entered Hideout.",
                "2026/12/14 10:07:00 5 1 [INFO Client 9] @From Buyer: Hi, I'd like to buy your Storm Band listed for 5 Exalted Orbs in Standard"
            ]));
            var ledgerLog = GameLog.Read(logPath);
            var ledger = new SessionLedger(ledgerPath);
            ledger.Configure(true);
            if (!ledger.Update(ledgerLog, "Kaelen", "Standard", new DateTime(2026, 12, 14, 10, 10, 0))) throw new Exception("Ledger update did not change");
            var session = ledger.Store.Sessions.Single();
            if (session.Character != "Kaelen" || session.AreaLoads != ledgerLog.Visits || session.LevelUps != ledgerLog.Levels
                || session.Maps.Count != 1 || session.Maps[0].Zone != "Ledger Steppe" || session.Trades.Count != 1
                || session.Trades[0].State != TradeState.Pending)
                throw new Exception("Ledger first update failed: " + System.Text.Json.JsonSerializer.Serialize(session));
            var tradeId = SessionLedger.KeyFor(ledgerLog.Whispers[0].Id);
            if (ledger.Store.Sessions.Single().Trades[0].Id != tradeId) throw new Exception("Ledger did not hash the trade id");
            if (File.ReadAllText(ledgerPath).Contains("Buyer")) throw new Exception("Ledger persisted a seller name");
            if (ledger.Update(ledgerLog, "Kaelen", "Standard", new DateTime(2026, 12, 14, 10, 10, 30)))
                throw new Exception("Ledger duplicated an unchanged log");
            if (!ledger.SetTradeState(tradeId, TradeState.Completed, new DateTime(2026, 12, 14, 10, 12, 0))
                || ledger.StateOf(tradeId) != TradeState.Completed) throw new Exception("Ledger trade status failed");
            if (!ledger.SetCampaign("Kaelen", ["a1-beira"], new DateTime(2026, 12, 14, 10, 13, 0))
                || !ledger.SetAtlas("Kaelen", ["Pinnacle bosses|The Arbiter of Ash"], new DateTime(2026, 12, 14, 10, 14, 0)))
                throw new Exception("Ledger progression snapshot failed");
            var stats = SessionLedger.Stats(session, new DateTime(2026, 12, 14, 10, 15, 0));
            if (stats.Maps != 1 || stats.Completed != 1 || stats.Pending != 0 || stats.CampaignDone != 1 || stats.AtlasDone != 1
                || stats.AverageMap != TimeSpan.FromSeconds(299))
                throw new Exception("Ledger stats failed: " + stats);
            session.Trades.Add(new LedgerTrade { Id = "pending-test", Incoming = true, State = TradeState.Pending, At = new DateTime(2026, 12, 14, 10, 8, 0) });
            session.Trades.Add(new LedgerTrade { Id = "outgoing-test", Incoming = false, State = TradeState.Pending, At = new DateTime(2026, 12, 14, 10, 9, 0) });
            if (SessionLedger.Stats(session, new DateTime(2026, 12, 14, 10, 15, 0)).Pending != 1)
                throw new Exception("Ledger pending trade stats included an outgoing whisper");
            var staleClose = new LedgerSession { StartedAt = new DateTime(2026, 12, 14, 10, 0, 0), LastSeenAt = new DateTime(2026, 12, 14, 10, 15, 0), ClosedAt = new DateTime(2026, 12, 15, 6, 0, 0) };
            if (SessionLedger.EndOf(staleClose) != staleClose.LastSeenAt) throw new Exception("Ledger stale-close duration clamp failed");
            if (ledger.ForCharacter("Other").Any()) throw new Exception("Ledger character filter failed");
            var reloaded = new SessionLedger(ledgerPath); reloaded.Configure(true);
            if (reloaded.Store.Sessions.Count != 1 || reloaded.StateOf(tradeId) != TradeState.Completed)
                throw new Exception("Ledger restart persistence failed");
            reloaded.Update(ledgerLog, "Kaelen", "Standard", new DateTime(2026, 12, 14, 10, 16, 0));
            if (reloaded.Store.Sessions[0].Maps.Count != 1 || reloaded.Store.Sessions[0].Trades.Count != 1)
                throw new Exception("Ledger restart re-counted existing maps/trades");
            var missing = new SessionLedger(Path.Combine(ledgerDir, "missing.json")); missing.Configure(true);
            if (missing.Store.Sessions.Count != 0) throw new Exception("Missing ledger should load empty");
            reloaded.Clear();
            if (File.Exists(ledgerPath) || reloaded.Store.Sessions.Count != 0) throw new Exception("Ledger clear failed");
            if (!ledger.CloseCurrent("Kaelen", new DateTime(2026, 12, 14, 10, 20, 0))) throw new Exception("Ledger close failed");
            ledger.Update(ledgerLog, "Kaelen", "Standard", new DateTime(2026, 12, 14, 10, 21, 0));
            if (ledger.Store.Sessions.Count != 2 || ledger.Store.Sessions[0].ClosedAt == null)
                throw new Exception("Ledger reset did not start a new session");
            var disabledPath = Path.Combine(ledgerDir, "disabled.json");
            var disabled = new SessionLedger(disabledPath); disabled.Configure(false); disabled.Update(ledgerLog, "Kaelen", "Standard", DateTime.Now);
            if (File.Exists(disabledPath)) throw new Exception("Disabled ledger wrote a file");
            var corruptPath = Path.Combine(ledgerDir, "corrupt.json");
            var corrupt = new SessionLedger(corruptPath); corrupt.Configure(true); corrupt.Update(ledgerLog, "Kaelen", "Standard", DateTime.Now); corrupt.Save();
            corrupt.Load(); File.WriteAllText(corruptPath, "{broken");
            var recoveredLedger = new SessionLedger(corruptPath); recoveredLedger.Configure(true);
            if (recoveredLedger.Store.Sessions.Count != 1 || !recoveredLedger.LastNotice.Contains("backup"))
                throw new Exception("Ledger recovery failed: " + recoveredLedger.LastNotice);
            File.WriteAllText(corruptPath, "{broken");
            File.WriteAllText(corruptPath + ".bak", "{broken");
            var lostLedger = new SessionLedger(corruptPath); lostLedger.Configure(true);
            if (lostLedger.Store.Sessions.Count != 0 || !lostLedger.LastNotice.Contains("could not be read")
                || !Directory.EnumerateFiles(ledgerDir, "corrupt.json.corrupt-*").Any())
                throw new Exception("Ledger both-corrupt preservation failed: " + lostLedger.LastNotice);
            Directory.Delete(ledgerDir, true);
        }
        JournalCoreCheck.Run();
        var siteManifest = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "site", "version.json");
        if (File.Exists(siteManifest) && MainWindow.ParseReleaseCheck(File.ReadAllText(siteManifest), new Version(0, 9, 0)).message.Contains("unreadable"))
            throw new Exception("site/version.json is not a readable release manifest");
        var anointHits = Anoints.Search("lightning");
        if (anointHits.Count < 2 || !anointHits.Any(a => a.name == "Wild Storm"))
            throw new Exception("Anoint search failed");
        var delMap = new Dictionary<string, QuoteValue> { ["Liquid Despair"] = new(0.08m, "divine"), ["Liquid Disgust"] = new(0.04m, "divine"), ["Liquid Envy"] = new(0.02m, "divine") };
        var (aCost, aBreak) = Anoints.Price(anointHits.First(a => a.name == "Wild Storm"), delMap, 0.01m);
        if (aCost != 0.14m || !aBreak.Contains("Despair: 8 ex"))
            throw new Exception($"Anoint pricing failed: {aCost} | {aBreak}");
        // Track 1: Window bounds clamping, hotkey validation, startup registration isolation, Preferences backwards compatibility.
        {
            var primary = new Rect(0, 0, 1920, 1040);
            var secondary = new Rect(1920, 0, 1920, 1040);
            var monitors = new[] { primary, secondary };
            if (MainWindow.ClampWindowBounds(100, 100, 440, 720, 380, 460, monitors, primary) != new Rect(100, 100, 440, 720))
                throw new Exception("ClampWindowBounds in-bounds");
            if (MainWindow.ClampWindowBounds(-50, -20, 440, 720, 380, 460, monitors, primary) != new Rect(0, 0, 440, 720))
                throw new Exception("ClampWindowBounds top-left clamp");
            if (MainWindow.ClampWindowBounds(1800, 900, 440, 720, 380, 460, [primary], primary) != new Rect(1480, 320, 440, 720))
                throw new Exception("ClampWindowBounds bottom-right single clamp");
            if (MainWindow.ClampWindowBounds(2000, 100, 440, 720, 380, 460, monitors, primary) != new Rect(2000, 100, 440, 720))
                throw new Exception("ClampWindowBounds secondary monitor");
            if (MainWindow.ClampWindowBounds(1800, 100, 440, 720, 380, 460, monitors, primary) != new Rect(1920, 100, 440, 720))
                throw new Exception("ClampWindowBounds largest intersection monitor");
            if (MainWindow.ClampWindowBounds(4200, 100, 440, 720, 380, 460, [primary], primary) != new Rect(1480, 100, 440, 720))
                throw new Exception("ClampWindowBounds disconnected monitor fallback");
            var minClamped = MainWindow.ClampWindowBounds(10, 10, 200, 200, 380, 460, [primary], primary);
            if (minClamped.Width != 380 || minClamped.Height != 460)
                throw new Exception($"ClampWindowBounds min clamp: {minClamped}");
            var maxClamped = MainWindow.ClampWindowBounds(10, 10, 3000, 2000, 380, 460, [primary], primary);
            if (maxClamped.Width != 1920 || maxClamped.Height != 1040)
                throw new Exception($"ClampWindowBounds max clamp: {maxClamped}");
            var leftMonitor = new Rect(-1920, 0, 1920, 1040);
            if (MainWindow.ClampWindowBounds(-1800, 100, 440, 720, 380, 460, [leftMonitor, primary], primary) != new Rect(-1800, 100, 440, 720))
                throw new Exception("ClampWindowBounds negative left monitor");
            if (MainWindow.ClampWindowBounds(-2100, 100, 440, 720, 380, 460, [leftMonitor, primary], primary) != new Rect(-1920, 100, 440, 720))
                throw new Exception("ClampWindowBounds negative left monitor clamp");
            var zeroSize = MainWindow.ClampWindowBounds(100, 100, 0, -50, 380, 460, [primary], primary);
            if (zeroSize.Width != 380 || zeroSize.Height != 460)
                throw new Exception($"ClampWindowBounds zero/negative size: {zeroSize}");
            var tinyScreen = new Rect(0, 0, 300, 400);
            var tinyClamped = MainWindow.ClampWindowBounds(50, 50, 440, 720, 380, 460, [tinyScreen], tinyScreen);
            if (tinyClamped != new Rect(0, 0, 380, 460))
                throw new Exception($"ClampWindowBounds tiny screen: {tinyClamped}");
            if (MainWindow.ClampWindowBounds(100, 100, 440, 720, 380, 460, [], primary) != new Rect(100, 100, 440, 720))
                throw new Exception("ClampWindowBounds empty workAreas");

            var (hkOk, hkKeys, hkErr) = MainWindow.ValidateHotkeys(" q ", "s", "D", "p", "w");
            if (!hkOk || hkErr != "" || string.Join("", hkKeys) != "QSDPW")
                throw new Exception($"ValidateHotkeys valid failed: {hkOk} {hkErr}");
            var (dupOk, _, dupErr) = MainWindow.ValidateHotkeys("Q", "S", "D", "P", "Q");
            if (dupOk || !dupErr.Contains("Alt+Q") || !dupErr.Contains("Show") || !dupErr.Contains("Price"))
                throw new Exception($"ValidateHotkeys duplicate failed: {dupErr}");
            var (triOk, _, triErr) = MainWindow.ValidateHotkeys("q", "Q", " q ", "P", "W");
            if (triOk || !triErr.Contains("Alt+Q (Show, Capture, Analyze)"))
                throw new Exception($"ValidateHotkeys 3-way duplicate failed: {triErr}");
            var (badOk, _, badErr) = MainWindow.ValidateHotkeys("1", "S", "D", "P", "W");
            if (badOk || badErr == "" || MainWindow.ValidateHotkeys("", "S", "D", "P", "W").Ok || MainWindow.ValidateHotkeys("   ", "S", "D", "P", "W").Ok)
                throw new Exception("ValidateHotkeys non-alpha/empty failed");
            if (MainWindow.ValidateHotkeys("é", "S", "D", "P", "W").Ok || MainWindow.ValidateHotkeys("Ω", "S", "D", "P", "W").Ok || MainWindow.ValidateHotkeys("!", "S", "D", "P", "W").Ok)
                throw new Exception("ValidateHotkeys unicode/symbol failed");

            var noop = new NoopStartupRegistration();
            noop.SetEnabled(true);
            if (noop.IsEnabled()) throw new Exception("NoopStartupRegistration mutated state");
            noop.SetEnabled(false);
            if (noop.IsEnabled()) throw new Exception("NoopStartupRegistration disable");

            var winReg = new WindowsStartupRegistration();
            if (winReg.IsEnabled()) throw new Exception("WindowsStartupRegistration should return false under Check.exe");
            winReg.SetEnabled(true);
            winReg.SetEnabled(false);
            if (winReg.IsEnabled()) throw new Exception("WindowsStartupRegistration should no-op under Check.exe");

            var oldPrefs = System.Text.Json.JsonSerializer.Deserialize<Preferences>("{\"Research\":false,\"Compact\":true}")!;
            if (oldPrefs.Research || !oldPrefs.Compact || oldPrefs.WindowLeft != null || oldPrefs.WindowTop != null || oldPrefs.WindowWidth != null || oldPrefs.WindowHeight != null || oldPrefs.WindowCompact != null || !oldPrefs.WhisperToast)
                throw new Exception("Preferences backwards compat failed");
            if (!new Preferences().WhisperToast)
                throw new Exception("Preferences.WhisperToast should default true");
            if (oldPrefs.UpdateOnStartup || new Preferences().UpdateOnStartup || !new Preferences(UpdateOnStartup: true).UpdateOnStartup)
                throw new Exception("Preferences.UpdateOnStartup default failed");
            if (oldPrefs.SaveSessionHistory || new Preferences().SaveSessionHistory || !new Preferences(SaveSessionHistory: true).SaveSessionHistory)
                throw new Exception("Preferences.SaveSessionHistory default failed");
            var oldProfile = System.Text.Json.JsonSerializer.Deserialize<Profile>("{\"Model\":\"openrouter/free\",\"Options\":{\"Compact\":true}}")!;
            if (!oldProfile.Prefs.Compact || oldProfile.Prefs.WindowLeft != null || oldProfile.Prefs.WindowCompact != null || !oldProfile.Prefs.WhisperToast || oldProfile.RegexPresets != null)
                throw new Exception("Profile Preferences backwards compat failed");
        }
        // Track 2: Exchange item classification, category routing, Inventory.FromItem, RegexBuilder custom tokens, ProfileBundle compat.
        {
            var exalted = Gear.Read("Item Class: Stackable Currency\nRarity: Currency\nExalted Orb\n--------\nStack Size: 15/20");
            var liquid = Gear.Read("Item Class: Stackable Currency\nRarity: Currency\nLiquid Despair\n--------\nStack Size: 12/20");
            var distilled = Gear.Read("Item Class: Stackable Currency\nRarity: Currency\nDistilled Envy\n--------\nStack Size: 4/20");
            var essence = Gear.Read("Item Class: Stackable Currency\nRarity: Currency\nEssence of Ruin\n--------\nStack Size: 3/20");
            var breachSplinter = Gear.Read("Item Class: Stackable Currency\nRarity: Normal\nBreach Splinter\n--------\nStack Size: 45/300");
            var simSplinter = Gear.Read("Item Class: Stackable Currency\nRarity: Normal\nSimulacrum Splinter\n--------\nStack Size: 30/300");
            var mapFragment = Gear.Read("Item Class: Map Fragments\nRarity: Normal\nAn Audience with the King\n--------\nAccess the King in the Mists");
            var rareBreach = Gear.Read("Item Class: Rings\nRarity: Rare\nBreach Loop\nBreach Ring\n--------\n+50 to maximum Life");
            var rareEssence = Gear.Read("Item Class: Rings\nRarity: Rare\nEssence Band\nGold Ring\n--------\n+20% to Fire Resistance");
            var magicBoots = Gear.Read("Item Class: Boots\nRarity: Magic\nQuick Boots\nLeather Boots\n--------\n+15% increased Movement Speed");
            var uniqueBelt = Gear.Read("Item Class: Belts\nRarity: Unique\nIngenuity\nUtility Belt\n--------\n+70% increased bonuses gained from Equipped Rings");

            if (!Knowledge.IsExchangeItem(exalted) || !Knowledge.IsExchangeItem(liquid) || !Knowledge.IsExchangeItem(distilled)
                || !Knowledge.IsExchangeItem(essence) || !Knowledge.IsExchangeItem(breachSplinter)
                || !Knowledge.IsExchangeItem(simSplinter) || !Knowledge.IsExchangeItem(mapFragment))
                throw new Exception("IsExchangeItem failed on valid exchange item");
            if (Knowledge.IsExchangeItem(rareBreach) || Knowledge.IsExchangeItem(rareEssence)
                || Knowledge.IsExchangeItem(magicBoots) || Knowledge.IsExchangeItem(uniqueBelt))
                throw new Exception("IsExchangeItem misclassified Magic/Rare/Unique gear");

            if (Knowledge.ExchangeCategoriesFor(exalted)[0] != "Currency"
                || Knowledge.ExchangeCategoriesFor(liquid)[0] != "Delirium"
                || Knowledge.ExchangeCategoriesFor(distilled)[0] != "Delirium"
                || Knowledge.ExchangeCategoriesFor(essence)[0] != "Essences"
                || Knowledge.ExchangeCategoriesFor(breachSplinter)[0] != "Breach"
                || Knowledge.ExchangeCategoriesFor(simSplinter)[0] != "Fragments"
                || Knowledge.ExchangeCategoriesFor(mapFragment)[0] != "Fragments")
                throw new Exception("ExchangeCategoriesFor category order mismatch");

            if (Inventory.FromItem(liquid).Category != "Delirium"
                || Inventory.FromItem(essence).Category != "Essences"
                || Inventory.FromItem(breachSplinter).Category != "Breach"
                || Inventory.FromItem(simSplinter).Category != "Fragments"
                || Inventory.FromItem(mapFragment).Category != "Fragments"
                || Inventory.FromItem(exalted).Category != "Currency")
                throw new Exception("Inventory.FromItem exchange category routing failed");

            var customRx = RegexBuilder.Build(["movement speed"], ["maximum.*res"], "  \"chaos\r\n  res\"  ");
            if (customRx != "\"movement speed\" \"!maximum.*res\" \"chaos res\"" || customRx.Length > RegexBuilder.MaxLength)
                throw new Exception("RegexBuilder custom token failed: " + customRx);

            var preset = new RegexPreset("p1", "Map & Chaos", "waystone", ["maxres", "noregen"], "chaos res");
            var presetRoundTrip = System.Text.Json.JsonSerializer.Deserialize<RegexPreset>(System.Text.Json.JsonSerializer.Serialize(preset))!;
            if (presetRoundTrip.Name != "Map & Chaos" || presetRoundTrip.SelectedIds.Length != 2 || presetRoundTrip.CustomFilter != "chaos res")
                throw new Exception("RegexPreset round-trip failed");

            var legacyBundle = System.Text.Json.JsonSerializer.Deserialize<MainWindow.ProfileBundle>("{\"Version\":1}")!;
            if (legacyBundle.Version != 1 || legacyBundle.RegexPresets != null)
                throw new Exception("ProfileBundle legacy backwards compat failed");
            var bundleWithPresets = new MainWindow.ProfileBundle(1, null, null, null, null, [preset]);
            var bundleRoundTrip = System.Text.Json.JsonSerializer.Deserialize<MainWindow.ProfileBundle>(System.Text.Json.JsonSerializer.Serialize(bundleWithPresets))!;
            if (bundleRoundTrip.RegexPresets?.Single().Id != "p1")
                throw new Exception("ProfileBundle RegexPresets round-trip failed");
        }
        // Track 3: BuildImporter (snippet, PoB zlib XML, DTD rejection, HTTPS SSRF & 512KB cap) + BuildStats/BuildData compatibility.
        {
            var snippet = """
            Skills:
            - Lightning Arrow + Martial Tempo
            Equipment:
            - Death's Harp (Dualstring Bow)
            Item Class: Rings
            Rarity: Rare
            Storm Band
            Gold Ring
            --------
            +50 to maximum Life

            Passives:
            - Deadeye · Tailwind
            Goals:
            - [ ] Cap cold resistance
            - Buy Ingenuity belt
            Guide: https://mobalytics.gg/poe-2/builds/la-deadeye
            """;
            var parsed = BuildImporter.ParseSnippet(snippet);
            if (!parsed.Skills.Contains("Lightning Arrow + Martial Tempo")
                || !parsed.Equipment.Contains("Death's Harp (Dualstring Bow)")
                || !parsed.Equipment.Contains("Storm Band (Gold Ring)")
                || !parsed.Passives.Contains("Deadeye · Tailwind")
                || parsed.GuideUrl != "https://mobalytics.gg/poe-2/builds/la-deadeye"
                || parsed.SuggestedGoals.Count != 2
                || !parsed.SuggestedGoals.Contains("Cap cold resistance")
                || !parsed.SuggestedGoals.Contains("Buy Ingenuity belt"))
                throw new Exception($"BuildImporter.ParseSnippet failed: {parsed.Status}");

            string EncodePob(string xml)
            {
                using var ms = new MemoryStream();
                using (var z = new System.IO.Compression.ZLibStream(ms, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
                {
                    var bytes = System.Text.Encoding.UTF8.GetBytes(xml);
                    z.Write(bytes, 0, bytes.Length);
                }
                return Convert.ToBase64String(ms.ToArray()).Replace('+', '-').Replace('/', '_').TrimEnd('=');
            }
            var pobXml = "<PathOfBuilding><Build className=\"Ranger\" ascendClassName=\"Deadeye\" level=\"85\"/><Skills><Skill enabled=\"true\"><Gem nameSpec=\"Lightning Arrow\" enabled=\"true\"/><Gem nameSpec=\"Volt\" enabled=\"true\"/></Skill></Skills><Items><Item>Rarity: Unique\nHeadhunter\nHeavy Belt</Item></Items><Tree><Spec title=\"Crit Bow\"/></Tree><Notes>- Cap chaos resistance</Notes></PathOfBuilding>";
            var pobRes = BuildImporter.ParseSnippet(EncodePob(pobXml));
            if (pobRes.Skills != "Lightning Arrow + Volt"
                || !pobRes.Equipment.Contains("Headhunter (Heavy Belt)")
                || !pobRes.Passives.Contains("Ranger · Deadeye · Level 85")
                || !pobRes.Passives.Contains("Crit Bow")
                || !pobRes.SuggestedGoals.Contains("Cap chaos resistance"))
                throw new Exception($"BuildImporter PoB XML failed: {pobRes.Status}");

            var dtdRes = BuildImporter.ParseSnippet(EncodePob("<!DOCTYPE foo [<!ENTITY xxe SYSTEM \"file:///etc/passwd\">]><PathOfBuilding/>"));
            if (!dtdRes.Status.Contains("malformed") && !dtdRes.Status.Contains("unsafe"))
                throw new Exception($"DTD XML should be rejected safely: {dtdRes.Status}");
            var badXmlRes = BuildImporter.ParseSnippet(EncodePob("<PathOfBuilding><Broken>"));
            if (!badXmlRes.Status.Contains("malformed") && !badXmlRes.Status.Contains("unsafe"))
                throw new Exception($"Malformed XML should fall back safely: {badXmlRes.Status}");

            var importer = new BuildImporter(new HttpClient(new FakeBuildHttp()), checkDns: false);
            var fetched = importer.FetchUrlAsync("https://mobalytics.gg/poe-2/builds/test").GetAwaiter().GetResult();
            if (!fetched.Skills.Contains("Lightning Arrow + Martial Tempo")
                || !fetched.Passives.Contains("Tailwind")
                || !fetched.Goals.Contains("LA Deadeye Guide")
                || !fetched.Goals.Contains("Fast mapper")
                || !fetched.SuggestedGoals.Contains("Get 75% Chaos Res"))
                throw new Exception($"BuildImporter.FetchUrlAsync HTML extraction failed: {fetched.Status}");

            foreach (var badUrl in new[]
            {
                "http://mobalytics.gg/test",
                "https://localhost./test",
                "https://foo.local./test",
                "https://bar.internal./test",
                "https://127.0.0.1/test",
                "https://169.254.169.254/latest/meta-data",
                "https://10.0.0.1/admin",
                "https://[::ffff:127.0.0.1]/test",
                "https://[fc00::1]/test",
                "https://mobalytics.gg:8443/test",
                "https://user:pass@mobalytics.gg/test",
                "https://mobalytics.gg/redirect-local"
            })
            {
                bool blocked = false;
                try { importer.FetchUrlAsync(badUrl).GetAwaiter().GetResult(); }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { blocked = true; }
                if (!blocked) throw new Exception("SSRF URL was not blocked: " + badUrl);
            }
            var dnsImporter = new BuildImporter(new HttpClient(), checkDns: true);
            bool dnsWrapped = false;
            try { Task.Run(() => dnsImporter.FetchUrlAsync("https://nonexistent.invalid/guide")).GetAwaiter().GetResult(); }
            catch (InvalidOperationException) { dnsWrapped = true; }
            if (!dnsWrapped) throw new Exception("Unresolvable DNS SocketException was not wrapped as InvalidOperationException");

            var backToBack = """
            Item Class: Rings
            Rarity: Rare
            Ring One
            Gold Ring
            --------
            +50 to maximum Life
            Item Class: Rings
            Rarity: Rare
            Ring Two
            Amethyst Ring
            --------
            +25% to Chaos Resistance
            """;
            var b2b = BuildImporter.ParseSnippet(backToBack);
            if (!b2b.Equipment.Contains("Ring One (Gold Ring)") || !b2b.Equipment.Contains("Ring Two (Amethyst Ring)"))
                throw new Exception($"Back-to-back item block split failed: {b2b.Equipment}");

            bool capBlocked = false;
            try { importer.FetchUrlAsync("https://mobalytics.gg/huge").GetAwaiter().GetResult(); }
            catch (InvalidOperationException ex) when (ex.Message.Contains("512 KB")) { capBlocked = true; }
            if (!capBlocked) throw new Exception("Streaming > 512 KB cap was not enforced");

            if (!new BuildStats().IsEmpty || new BuildStats(FireRes: 75).IsEmpty)
                throw new Exception("BuildStats.IsEmpty failed");
            if (!new BuildData().IsEmpty || !new BuildData(Checklist: []).IsEmpty || new BuildData(Checklist: [new("g1", "Test")]).IsEmpty || new BuildData(Tracker: new BuildStats(SpiritMax: 100)).IsEmpty)
                throw new Exception("BuildData.IsEmpty failed");

            var legacyBuild = System.Text.Json.JsonSerializer.Deserialize<BuildData>("{\"Skills\":\"LA\",\"Goals\":\"Maps\"}")!;
            if (legacyBuild.Skills != "LA" || legacyBuild.Checklist != null || legacyBuild.Tracker != null)
                throw new Exception("BuildData backwards compatibility failed");

            var fullBuild = new BuildData("LA", "Bow", "Deadeye", "Maps", "https://mobalytics.gg/poe-2/builds/test", [new("g1", "Cap fire", true)], new BuildStats(75, 70, 75, 20, 60, 100));
            var buildRoundTrip = System.Text.Json.JsonSerializer.Deserialize<BuildData>(System.Text.Json.JsonSerializer.Serialize(fullBuild))!;
            if (buildRoundTrip.Checklist?.Single().Done != true || buildRoundTrip.Tracker?.FireRes != 75 || buildRoundTrip.Tracker?.SpiritMax != 100)
                throw new Exception("BuildData Checklist/Tracker JSON round-trip failed");
        }
        // Track 4: PoE 2 1.0 Campaign/Atlas/Anoints data + GameLog.SummarizeSession (maps/hr, ex/hr, PID reset, conversion).
        {
            if (Campaign.Acts.Count != 6 || Campaign.Acts.Sum(a => a.steps.Count(s => s.permanent)) < 24)
                throw new Exception($"Track 4 Campaign permanent count failed: {Campaign.Acts.Sum(a => a.steps.Count(s => s.permanent))}");
            var act4 = Campaign.Acts.First(a => a.act == 4);
            var act5 = Campaign.Acts.First(a => a.act == 5);
            var act6 = Campaign.Acts.First(a => a.act == 6);
            if (!act4.steps.Any(s => s.zone == "Eye of Hinekora" && s.reward == "+5% Max Mana")
                || !act5.steps.Any(s => s.zone == "The Blighted Crypt" && s.reward == "+40 Spirit")
                || !act5.steps.Any(s => s.zone == "The Cisterns" && s.reward == "+5% Max Life")
                || !act6.steps.Any(s => s.zone == "Oriana's Dream" && s.permanent)
                || !act6.steps.Any(s => s.title == "The Beast" && s.permanent))
                throw new Exception("Track 4 Campaign PoE 2 1.0 Act 4-6 steps missing");

            var pinnacle = Atlas.Groups.FirstOrDefault(g => g.group == "Pinnacle bosses");
            var conquerors = Atlas.Groups.FirstOrDefault(g => g.group == "Conquerors of Wraeclast");
            var mechanics = Atlas.Groups.FirstOrDefault(g => g.group == "Atlas mechanics");
            if (pinnacle == null || !pinnacle.entries.Any(e => e.name == "Vessel of Kulemak")
                || conquerors == null || !new[] { "Sevira", "Rithva", "Eldra", "Laukoto" }.All(n => conquerors.entries.Any(e => e.name.StartsWith(n)))
                || mechanics == null || mechanics.entries.Count < 4)
                throw new Exception("Track 4 Atlas groups/entries failed");

            if (Anoints.Recipes.Count < 35
                || !Anoints.Recipes.Any(r => r.emotions.Any(e => e.StartsWith("Diluted Liquid ")))
                || !Anoints.Recipes.Any(r => r.emotions.Any(e => e.StartsWith("Potent Liquid ")))
                || !Anoints.Recipes.Any(r => r.emotions.Any(e => e.StartsWith("Concentrated Liquid "))))
                throw new Exception($"Track 4 Anoints recipes incomplete: {Anoints.Recipes.Count}");
            if (!Anoints.Search("lightning").Any(a => a.name == "Wild Storm"))
                throw new Exception("Wild Storm missing from Anoints.Search");

            var multiRates = new Dictionary<string, QuoteValue>
            {
                ["Diluted Liquid Guilt"] = new(0.01m, "divine"),
                ["Potent Liquid Contempt"] = new(0.05m, "divine"),
                ["Concentrated Liquid Suffering"] = new(0.10m, "divine")
            };
            var augFlesh = Anoints.Recipes.First(r => r.name == "Augmented Flesh");
            var (mCost, mBreak) = Anoints.Price(augFlesh, multiRates, 0.01m);
            if (mCost != 0.25m || !mBreak.Contains("Contempt: 5 ex") || !mBreak.Contains("Suffering: 10 ex"))
                throw new Exception($"Multi-tier Liquid Emotion pricing failed: {mCost} | {mBreak}");

            var sessFile = Path.Combine(Path.GetTempPath(), "ember-session-test.txt");
            File.WriteAllText(sessFile, string.Join("\n",
            [
                "2026/12/13 04:00:00 1 1 [INFO Client 10] : You have entered Mire.",
                "2026/12/13 04:05:00 2 1 [INFO Client 10] : You have entered Hideout.",
                "2026/12/13 05:00:00 3 1 [INFO Client 20] : You have entered Mire.",
                "2026/12/13 05:05:00 4 1 [INFO Client 20] : You have entered Hideout.",
                "2026/12/13 05:10:00 5 1 [INFO Client 20] : You have entered Steppe.",
                "2026/12/13 05:15:00 6 1 [INFO Client 20] : You have entered Hideout.",
                "2026/12/13 05:20:00 7 1 [INFO Client 20] @From Buyer1: Hi, I would like to buy your ItemA listed for 10 exalted in Standard",
                "2026/12/13 05:22:00 8 1 [INFO Client 20] @From Buyer2: Hi, I would like to buy your ItemB listed for 1 divine in Standard",
                "2026/12/13 05:24:00 9 1 [INFO Client 20] @From Buyer3: Hi, I would like to buy your ItemC listed for 20 chaos in Standard",
                "2026/12/13 05:25:00 10 1 [INFO Client 20] @From Buyer4: Hi, I would like to buy your ItemD listed for 10 alchemy in Standard",
                "2026/12/13 05:26:00 11 1 [INFO Client 20] @From Buyer5: Hi, I would like to buy your ItemE listed for 2 annul in Standard",
                "2026/12/13 05:28:00 12 1 [INFO Client 20] @From Buyer6: Hi, I would like to buy your ItemF listed for 5 chance in Standard",
                "2026/12/13 05:30:00 13 1 [INFO Client 20] @From Buyer7: Hi, I would like to buy your ItemG listed for 3 mirror in Standard"
            ]));
            var sessLog = GameLog.Read(sessFile);
            File.Delete(sessFile);
            if (sessLog.SessionStart != new DateTime(2026, 12, 13, 5, 0, 0)
                || sessLog.SessionEnd != new DateTime(2026, 12, 13, 5, 30, 0)
                || sessLog.MapsRun != 2)
                throw new Exception($"SessionStart/End or PID reset failed: {sessLog.SessionStart}..{sessLog.SessionEnd}, maps={sessLog.MapsRun}");

            var sessRates = new Dictionary<string, QuoteValue>
            {
                ["Exalted Orb"] = new(0.01m, "divine"),
                ["Divine Orb"] = new(1m, "divine"),
                ["Chaos Orb"] = new(0.005m, "divine"),
                ["Orb of Alchemy"] = new(0.002m, "divine"),
                ["Orb of Annulment"] = new(0.05m, "divine"),
                ["Orb of Chance"] = new(0.004m, "divine")
            };
            var soldIds = sessLog.Whispers.Select(w => w.Id).ToHashSet();
            var pace = GameLog.SummarizeSession(sessLog, soldIds, sessRates);
            if (pace.MapsPerHour != 4.0
                || pace.SoldCount != 7
                || pace.SoldExalted != 134m
                || pace.ExaltedPerHour != 268m
                || pace.UnconvertedSummary != "3 mirror")
                throw new Exception($"SummarizeSession failed: {pace}");

            var whisperOnlyFile = Path.Combine(Path.GetTempPath(), "ember-whisperonly-test.txt");
            File.WriteAllText(whisperOnlyFile, "[INFO Client 30] @From NoDate: Hi, I would like to buy your Ring listed for 10 exalted in Standard\n2026/12/13 07:00:00 1 1 [INFO Client 30] @From Dated: Hi, I would like to buy your Bow listed for 1 divine in Standard\n");
            var whisperOnlyLog = GameLog.Read(whisperOnlyFile);
            File.Delete(whisperOnlyFile);
            var wPace = GameLog.SummarizeSession(whisperOnlyLog, whisperOnlyLog.Whispers.Select(w => w.Id).ToHashSet(), sessRates, new DateTime(2026, 12, 13, 7, 30, 0));
            if (wPace.SoldCount != 2 || wPace.SoldExalted != 110m || wPace.MapsPerHour != 0 || wPace.ExaltedPerHour != 220m)
                throw new Exception($"Whisper-only SummarizeSession failed: {wPace}");
        }
        // Track 5: Trade.SplitCurrency parsing, carry-over rounding, bounds/overflow & invalid input validation.
        {
            var splitCases = new (string Input, decimal Rate, string Split, int WholeDiv, int RemEx, string EquivPart)[]
            {
                ("2.4 div", 100m, "2 div + 40 ex", 2, 40, "2.4 div · 240 ex (1 div = 100 ex)"),
                ("2.4d", 100m, "2 div + 40 ex", 2, 40, "2.4 div · 240 ex"),
                ("2.4 divine", 100m, "2 div + 40 ex", 2, 40, "2.4 div · 240 ex"),
                ("240 ex", 100m, "2 div + 40 ex", 2, 40, "2.4 div · 240 ex"),
                ("240 exalted", 100m, "2 div + 40 ex", 2, 40, "2.4 div · 240 ex"),
                ("240e", 100m, "2 div + 40 ex", 2, 40, "2.4 div · 240 ex"),
                ("2 div + 40 ex", 100m, "2 div + 40 ex", 2, 40, "2.4 div · 240 ex"),
                ("2d 40e", 100m, "2 div + 40 ex", 2, 40, "2.4 div · 240 ex"),
                ("  1.5  ", 100m, "1 div + 50 ex", 1, 50, "1.5 div · 150 ex"),
                ("50 ex", 100m, "50 ex", 0, 50, "0.5 div · 50 ex"),
                ("2 div", 100m, "2 div", 2, 0, "2 div · 200 ex"),
                ("1.999 div", 100m, "2 div", 2, 0, "2 div · 199.9 ex"),
                ("1.999 div", 99.6m, "2 div", 2, 0, "2 div · 199.1 ex"),
                ("1.996 div", 99.6m, "1 div + 99 ex", 1, 99, "2 div · 198.8 ex"),
            };
            foreach (var (inp, rate, expSplit, expDiv, expEx, expEquiv) in splitCases)
            {
                var s = Trade.SplitCurrency(inp, rate);
                if (s.SplitText != expSplit || s.WholeDivines != expDiv || s.RemainderExalted != expEx || !s.EquivalentText.Contains(expEquiv))
                    throw new Exception($"SplitCurrency('{inp}', {rate}) failed: {s}");
            }

            foreach (var (badInput, badRate, label) in new (string, decimal, string)[]
            {
                (null, 100m, "null"),
                ("2.4 div", 0m, "zero rate"),
                ("2.4 div", -10m, "negative rate"),
                ("", 100m, "empty"),
                ("   ", 100m, "whitespace"),
                ("0", 100m, "zero bare"),
                ("0 div", 100m, "zero div"),
                ("0 ex", 100m, "zero ex"),
                ("-1 div", 100m, "negative div"),
                ("-5", 100m, "negative bare"),
                ("NaN", 100m, "NaN"),
                ("2 div foo", 100m, "junk suffix"),
                ("div", 100m, "unit without number"),
                ("2 div + ", 100m, "trailing plus"),
                ("2 div - 40 ex", 100m, "minus operator"),
                ("1e2 div", 100m, "scientific notation div"),
                ("1e2 ex", 100m, "scientific notation ex"),
                ("1,000 ex", 100m, "comma separator"),
                ("abc", 100m, "alphabetic junk"),
                ("100000000 ex", 0.5m, "overflow totalDiv > 100M with small rate"),
                ("100000000 div", 100m, "overflow totalEx > 100M"),
                ("999999999999999999999999999999 div", 100m, "decimal overflow"),
            })
            {
                bool threwArg = false;
                try { Trade.SplitCurrency(badInput, badRate); }
                catch (ArgumentException) { threwArg = true; }
                if (!threwArg) throw new Exception($"SplitCurrency({label}: '{badInput}', {badRate}) did not throw ArgumentException");
            }
            // Additional SplitCurrency boundary cases
            if (Trade.SplitCurrency("  2.5   div  +  10  ex ", 100m).SplitText != "2 div + 60 ex")
                throw new Exception("SplitCurrency weird whitespace failed");
            if (Trade.SplitCurrency("2 div + 3 div", 100m).SplitText != "5 div")
                throw new Exception("SplitCurrency multiple div tokens failed");
            var tinyEx = Trade.SplitCurrency("0.001 ex", 100m);
            if (tinyEx.SplitText != "0 ex" || tinyEx.WholeDivines != 0 || tinyEx.RemainderExalted != 0)
                throw new Exception($"SplitCurrency 0.001 ex failed: {tinyEx}");
            if (Trade.SplitCurrency("1 ex", 0.01m).SplitText != "100 div")
                throw new Exception("SplitCurrency exPerDivine=0.01m failed");
            if (Trade.SplitCurrency("2.4 div", 1000m).SplitText != "2 div + 400 ex")
                throw new Exception("SplitCurrency exPerDivine=1000m failed");
        }
        // Track 5 regression probes: cancellation safety, InGame(5) race, and stale filters on error card.
        {
            var probeSeed = TradeFixture.Seed();
            var probeHttp = new ProbeTradeHandler();
            var probeGame = new ProbeGameInput();
            var probeWin = new MainWindow(
                new Profile(Secret: Profile.Protect("dummy"), Options: new(League: "Standard")),
                new Journal(Path.Combine(probeSeed, "journal")),
                new Router(new HttpClient(new Check())))
            {
                Game = probeGame,
                RefreshModels = false,
                PersistBounds = false,
                Startup = new NoopStartupRegistration(),
                ShowActivated = false,
                ShowInTaskbar = false,
                Left = -5000,
                Prices = new Market(new HttpClient(probeHttp), probeSeed),
                Lookups = new Knowledge(new HttpClient(probeHttp))
            };
            Exception dispatcherCrash = null;
            void OnUnhandled(object s, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
            {
                dispatcherCrash = e.Exception;
                e.Handled = true;
            }
            app.Dispatcher.UnhandledException += OnUnhandled;
            try
            {
                probeWin.Show();
                void Pump() => probeWin.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                void CallPrivate(string name, params object[] args) =>
                    typeof(MainWindow).GetMethod(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(probeWin, args);
                T GetField<T>(string name) =>
                    (T)typeof(MainWindow).GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(probeWin);

                // 1. Async void RenderCardResult must not leak OperationCanceledException on rapid Alt+W / CloseCard while unique trend loads.
                var uniqueRaw = "Item Class: Belts\nRarity: Unique\nIngenuity\nUtility Belt\n--------\n+70(40-80)% increased bonuses gained from Equipped Rings";
                probeHttp.DelayUniqueOverview = new TaskCompletionSource<bool>();
                CallPrivate("PriceHovered", uniqueRaw);
                var waitUnique = DateTime.UtcNow.AddSeconds(3);
                while (!probeHttp.UniqueOverviewStarted && DateTime.UtcNow < waitUnique) { Pump(); Thread.Sleep(15); }
                if (!probeHttp.UniqueOverviewStarted) throw new Exception("Probe setup failed: unique overview did not start");
                CallPrivate("CloseCard");
                Pump();
                Thread.Sleep(40);
                Pump();
                if (dispatcherCrash != null)
                    throw new Exception($"Unhandled Dispatcher exception when cancelling unique price check: {dispatcherCrash.GetType().Name}: {dispatcherCrash.Message}");

                // 2. Rapid FlipCardDenomination toggling + Waystone -> normal gear -> InGame(5) error state & cancellation race.
                probeHttp.DelayUniqueOverview = null;
                probeHttp.DelaySearch = null;
                var waystoneRaw = "Item Class: Waystones\nRarity: Rare\nDoom Passage\nWaystone (Tier 15)\n--------\nPlayers have -12% to all maximum Resistances";
                CallPrivate("PriceHovered", waystoneRaw);
                var waitWs = DateTime.UtcNow.AddSeconds(3);
                while (GetField<Window>("card") == null && DateTime.UtcNow < waitWs) { Pump(); Thread.Sleep(15); }
                var cardWin = GetField<Window>("card") ?? throw new Exception("Waystone card did not open");
                cardWin.Left = -5000;
                var hazardBanner = (Border)((FrameworkElement)cardWin.Content).FindName("CardHazardBanner");
                if (hazardBanner.Visibility != Visibility.Visible) throw new Exception("Waystone hazard banner did not appear");

                var rareRing = "Item Class: Rings\nRarity: Rare\nTest Ring\nGold Ring\n--------\n+60 to maximum Life\n+20% to Fire Resistance";
                CallPrivate("PriceHovered", rareRing);
                var waitRare = DateTime.UtcNow.AddSeconds(3);
                while (GetField<object>("cardDenom") == null && DateTime.UtcNow < waitRare) { Pump(); Thread.Sleep(15); }
                if (hazardBanner.Visibility == Visibility.Visible) throw new Exception("Hazard banner stayed visible on normal gear");
                var figToggle = (Button)((FrameworkElement)cardWin.Content).FindName("CardFigureToggle");
                var figText = (TextBlock)((FrameworkElement)cardWin.Content).FindName("CardFigure");
                var unitText = (TextBlock)((FrameworkElement)cardWin.Content).FindName("CardUnit");
                for (int i = 0; i < 11; i++) figToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump();
                if (figText.Text != "0.03" || unitText.Text != "DIVINE")
                    throw new Exception($"Rapid FlipCardDenomination (11x) mismatch: {figText.Text} {unitText.Text}");
                figToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump();
                if (figText.Text != "3" || unitText.Text != "EXALTED")
                    throw new Exception($"Rapid FlipCardDenomination (12x) mismatch: {figText.Text} {unitText.Text}");

                var filtersExp = (Expander)((FrameworkElement)cardWin.Content).FindName("CardFiltersExpander");
                if (filtersExp.Visibility != Visibility.Visible) throw new Exception("Probe setup failed: rare card filters not visible");

                // Start a slow Waystone check, then immediately trigger InGame(5) copy failure before search completes.
                probeHttp.DelaySearch = new TaskCompletionSource<bool>();
                probeHttp.SearchStarted = false;
                probeGame.HoveredText = waystoneRaw + "\n+10% increased Waystone drop chance";
                CallPrivate("InGame", 5);
                var waitSearch = DateTime.UtcNow.AddSeconds(3);
                while (!probeHttp.SearchStarted && DateTime.UtcNow < waitSearch) { Pump(); Thread.Sleep(15); }
                if (!probeHttp.SearchStarted) throw new Exception("Probe setup failed: waystone search did not start");

                // Trigger InGame(5) error while waystone search is still in-flight
                probeGame.HoveredText = "";
                CallPrivate("InGame", 5);
                Pump();
                var cardTitle = (TextBlock)((FrameworkElement)cardWin.Content).FindName("CardTitle");
                if (cardTitle.Text != "PRICE CHECK") throw new Exception("InGame(5) error did not show PRICE CHECK");
                if (hazardBanner.Visibility == Visibility.Visible) throw new Exception("Hazard banner stayed visible on InGame(5) error card");
                if (filtersExp.Visibility == Visibility.Visible)
                    throw new Exception("Stale CardFiltersExpander remained visible on InGame(5) error card");

                // Release delayed waystone search response; it must NOT overwrite the PRICE CHECK error card.
                probeHttp.DelaySearch.TrySetResult(true);
                Pump();
                Thread.Sleep(50);
                Pump();
                if (cardTitle.Text != "PRICE CHECK")
                    throw new Exception($"Stale in-flight PriceHovered overwrote InGame(5) error card with '{cardTitle.Text}'");

                probeWin.Close();
            }
            finally
            {
                app.Dispatcher.UnhandledException -= OnUnhandled;
                Directory.Delete(probeSeed, true);
            }
        }
        // Track 6: Runes & Soul Cores reference + 20%-quality normalization & Gear.Delta.
        {
            if (Runes.Entries.Count < 20
                || !Runes.Entries.Any(e => e.kind == "Rune")
                || !Runes.Entries.Any(e => e.kind == "Soul Core"))
                throw new Exception($"Runes.Entries incomplete: {Runes.Entries.Count}");

            var allBlank = Runes.Search("", "All");
            var runeBlank = Runes.Search("", "Rune");
            var coreBlank = Runes.Search("", "Soul Core");
            if (allBlank.Count == 0 || allBlank.Count > 15
                || runeBlank.Count == 0 || runeBlank.Count > 15 || runeBlank.Any(e => e.kind != "Rune")
                || coreBlank.Count == 0 || coreBlank.Count > 15 || coreBlank.Any(e => e.kind != "Soul Core"))
                throw new Exception("Runes.Search blank/kind bounds failed");

            var ironPhys = Runes.Search("iron physical");
            var soulCoreQuery = Runes.Search("soul core");
            var tacatiChaos = Runes.Search("tacati chaos", "Soul Core");
            if (ironPhys.Count == 0 || ironPhys.Count > 20 || !ironPhys.Any(e => e.name == "Iron Rune")
                || soulCoreQuery.Count == 0 || soulCoreQuery.Count > 20 || soulCoreQuery.Any(e => e.kind != "Soul Core")
                || !tacatiChaos.Any(e => e.name == "Soul Core of Tacati")
                || Runes.Search("zzznomatch").Count != 0)
                throw new Exception("Runes.Search multi-term query failed");

            // 1) 0%-quality weapon with Physical + Elemental damage (scales ONLY physical component)
            var hybridWep0 = Gear.Read("Item Class: Crossbows\nRarity: Rare\nHybrid Bow\nCrossbow\n--------\nPhysical Damage: 20-40\nElemental Damage: 5-15, 10-30\nAttacks per Second: 1.50");
            if (hybridWep0.QualityPercent() != 0 || hybridWep0.IsCorrupted()
                || hybridWep0.Properties()["Listed hit DPS"] != 90m
                || hybridWep0.PropertiesAtQuality(20)["Listed hit DPS"] != 99m)
                throw new Exception($"Hybrid weapon 20% Q scaling failed: {hybridWep0.PropertiesAtQuality(20)["Listed hit DPS"]}");

            // 2) 0%-quality pure-Elemental weapon (DPS unchanged at 20% Q)
            var eleWep0 = Gear.Read("Item Class: Crossbows\nRarity: Rare\nSpark Bow\nCrossbow\n--------\nElemental Damage: 20-40\nAttacks per Second: 1.50");
            if (eleWep0.Properties()["Listed hit DPS"] != 45m || eleWep0.PropertiesAtQuality(20)["Listed hit DPS"] != 45m)
                throw new Exception($"Pure elemental weapon 20% Q should stay unchanged: {eleWep0.PropertiesAtQuality(20)["Listed hit DPS"]}");

            // 3) 0%-quality Armour/Evasion/ES piece (scales by 1.2x)
            var armour0 = Gear.Read("Item Class: Body Armours\nRarity: Rare\nIron Shell\nPlate Vest\n--------\nArmour: 100\nEvasion Rating: 150\nEnergy Shield: 50");
            var armour20 = armour0.PropertiesAtQuality(20);
            if (armour20["Armour"] != 120m || armour20["Evasion Rating"] != 180m || armour20["Energy Shield"] != 60m)
                throw new Exception($"Armour 20% Q scaling failed: {string.Join(", ", armour20)}");

            // 4) Partial-quality (+10%) gear (scales by 1.20 / 1.10)
            var armour10 = Gear.Read("Item Class: Body Armours\nRarity: Rare\nHalf Shell\nPlate Vest\n--------\nQuality: +10%\nArmour: 110\nEvasion Rating: 220");
            var armour10Proj = armour10.PropertiesAtQuality(20);
            if (armour10.QualityPercent() != 10 || armour10Proj["Armour"] != 120m || armour10Proj["Evasion Rating"] != 240m)
                throw new Exception($"Partial quality scaling failed: {string.Join(", ", armour10Proj)}");

            // 5) +20% and +24% gear (unchanged)
            var armourAt20 = Gear.Read("Item Class: Body Armours\nRarity: Rare\nFull Shell\nPlate Vest\n--------\nQuality: +20%\nArmour: 240");
            var armourAt24 = Gear.Read("Item Class: Body Armours\nRarity: Rare\nOver Shell\nPlate Vest\n--------\nQuality: +24%\nArmour: 240\nCorrupted");
            if (armourAt20.QualityPercent() != 20 || armourAt20.PropertiesAtQuality(20)["Armour"] != 240m
                || armourAt24.QualityPercent() != 24 || !armourAt24.IsCorrupted() || armourAt24.PropertiesAtQuality(20)["Armour"] != 240m)
                throw new Exception("20%/24% quality gear should not downgrade");

            // 6) Corrupted 0%-quality gear (unchanged)
            var corrupted0 = Gear.Read("Item Class: Body Armours\nRarity: Rare\nVaal Shell\nPlate Vest\n--------\nArmour: 100\nCorrupted");
            if (!corrupted0.IsCorrupted() || corrupted0.QualityPercent() != 0 || corrupted0.PropertiesAtQuality(20)["Armour"] != 100m)
                throw new Exception("Corrupted 0% quality gear must not project 20% Q");

            // 7) Ring and Waystone (unchanged)
            var plainRing = Gear.Read("Item Class: Rings\nRarity: Rare\nTest Ring\nGold Ring\n--------\n+50 to maximum Life");
            if (plainRing.PropertiesAtQuality(20).Count != plainRing.Properties().Count
                || waystone.PropertiesAtQuality(20).Count != waystone.Properties().Count)
                throw new Exception("Ring/Waystone PropertiesAtQuality should match Properties");

            // Gear.Delta(a, b, normalizeQuality: true) vs false
            var phys0 = Gear.Read("Item Class: Crossbows\nRarity: Rare\nDrop Bow\nCrossbow\n--------\nPhysical Damage: 20-40\nAttacks per Second: 1.50\n+20% to Fire Resistance");
            var phys20 = Gear.Read("Item Class: Crossbows\nRarity: Rare\nEquipped Bow\nCrossbow\n--------\nQuality: +20%\nPhysical Damage: 24-48\nAttacks per Second: 1.50\n+10% to Fire Resistance");
            var deltaRaw = Gear.Delta(phys0, phys20, normalizeQuality: false);
            var deltaNorm = Gear.Delta(phys0, phys20, normalizeQuality: true);
            if (!deltaRaw.Contains("-9 Listed hit DPS") || deltaNorm.Contains("Listed hit DPS") || !deltaNorm.Contains("+10% to fire resistance"))
                throw new Exception($"Delta normalizeQuality mismatch: raw='{deltaRaw}' norm='{deltaNorm}'");
        }
        // Track 7: Preferences backward compat, FormatMiniTimer, and PlayWhisperChime debounce/gates.
        {
            var legacyTrack7 = System.Text.Json.JsonSerializer.Deserialize<Preferences>("{\"Research\":false,\"Compact\":true}")!;
            if (!legacyTrack7.WhisperToast || legacyTrack7.WhisperSound || legacyTrack7.MiniTimer || legacyTrack7.MiniTimerLeft != null || legacyTrack7.MiniTimerTop != null)
                throw new Exception($"Track 7 Preferences backward compat failed: {legacyTrack7}");
            var defPrefs = new Preferences();
            if (!defPrefs.WhisperToast || defPrefs.WhisperSound || defPrefs.MiniTimer || defPrefs.MiniTimerLeft != null || defPrefs.MiniTimerTop != null)
                throw new Exception("Track 7 Preferences defaults failed");
            var roundPrefs = System.Text.Json.JsonSerializer.Deserialize<Preferences>(
                System.Text.Json.JsonSerializer.Serialize(new Preferences(WhisperSound: true, MiniTimer: true, MiniTimerLeft: 120, MiniTimerTop: 24)))!;
            if (!roundPrefs.WhisperSound || !roundPrefs.MiniTimer || roundPrefs.MiniTimerLeft != 120 || roundPrefs.MiniTimerTop != 24)
                throw new Exception("Track 7 Preferences JSON round-trip failed");

            // FormatMiniTimer across idle, active map (mm:ss and h:mm:ss), town, maps/hr, ex/hr
            var fmtMethod = typeof(MainWindow).GetMethod("FormatMiniTimer", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
            (string timer, bool inMap, string mapsRate, string exRate) Fmt(GameLog log, SessionPace pArg, DateTime now) =>
                ((string, bool, string, string))fmtMethod.Invoke(null, [log, pArg, now])!;
            var pace = new SessionPace(2, TimeSpan.FromMinutes(5), 12.0, 3, 170m, 85m, "");
            var idleFmt = Fmt(new GameLog(), pace, new DateTime(2026, 12, 13, 5, 0, 0));
            if (idleFmt.timer != "00:00" || idleFmt.inMap || idleFmt.mapsRate != "12.0 maps/hr" || idleFmt.exRate != "85 ex/hr")
                throw new Exception($"FormatMiniTimer idle failed: {idleFmt}");

            var mtLogFile = Path.Combine(Path.GetTempPath(), "ember-minitimer-test.txt");
            File.WriteAllText(mtLogFile, "2026/12/13 05:00:00 1 1 [INFO Client 1] : You have entered Mire.\n");
            var mapLog = GameLog.Read(mtLogFile);
            var mapFmtShort = Fmt(mapLog, pace, new DateTime(2026, 12, 13, 5, 3, 42));
            var mapFmtLong = Fmt(mapLog, pace, new DateTime(2026, 12, 13, 6, 5, 9));
            if (mapFmtShort.timer != "03:42" || !mapFmtShort.inMap || mapFmtLong.timer != "1:05:09" || !mapFmtLong.inMap)
                throw new Exception($"FormatMiniTimer active map failed: short={mapFmtShort} long={mapFmtLong}");

            File.AppendAllText(mtLogFile, "2026/12/13 05:10:00 2 1 [INFO Client 1] : You have entered Hideout.\n");
            var townLog = GameLog.Read(mtLogFile);
            File.Delete(mtLogFile);
            var townFmt = Fmt(townLog, pace, new DateTime(2026, 12, 13, 5, 11, 0));
            if (townFmt.timer != "Town" || townFmt.inMap)
                throw new Exception($"FormatMiniTimer town failed: {townFmt}");

            // Milestone 2: FormatMiniTimerSince clamps active map elapsed time to reset cutoff when AreaEntered < cutoff
            var fmtSinceMethod = typeof(MainWindow).GetMethod("FormatMiniTimerSince", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
            (string timer, bool inMap, string mapsRate, string exRate) FmtSince(GameLog log, SessionPace pArg, DateTime now, DateTime? since) =>
                ((string, bool, string, string))fmtSinceMethod.Invoke(null, [log, pArg, now, since])!;
            var clampedSince = FmtSince(mapLog, pace, new DateTime(2026, 12, 13, 5, 3, 42), new DateTime(2026, 12, 13, 5, 2, 0));
            var unclampedSince = FmtSince(mapLog, pace, new DateTime(2026, 12, 13, 5, 3, 42), new DateTime(2026, 12, 13, 4, 55, 0));
            var townSince = FmtSince(townLog, pace, new DateTime(2026, 12, 13, 5, 11, 0), new DateTime(2026, 12, 13, 5, 10, 30));
            if (clampedSince.timer != "01:42" || !clampedSince.inMap || unclampedSince.timer != "03:42" || !unclampedSince.inMap || townSince.timer != "Town" || townSince.inMap)
                throw new Exception($"FormatMiniTimerSince failed: clamped={clampedSince} unclamped={unclampedSince} town={townSince}");

            // PlayWhisperChime behavior: baseline, @To, @From with WhisperToast=false, 2s debounce, WhisperSound=false
            int chimeCount = 0;
            var chimeDir = Directory.CreateTempSubdirectory("EmberChime");
            var chimeWin = new MainWindow(
                new Profile(Secret: Profile.Protect("dummy"), Log: Path.Combine(chimeDir.FullName, "none"), Options: new(WhisperToast: false, WhisperSound: true)),
                new Journal(chimeDir.FullName),
                new Router(new HttpClient(new Check())))
            {
                RefreshModels = false,
                PersistBounds = false,
                Startup = new NoopStartupRegistration(),
                ShowActivated = false,
                ShowInTaskbar = false,
                Left = -5000,
                PlayWhisperChime = () => chimeCount++
            };
            try
            {
                chimeWin.Show();
                var procToast = typeof(MainWindow).GetMethod("ProcessWhisperToasts", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                var toastField = typeof(MainWindow).GetField("toast", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                var chimeProfField = typeof(MainWindow).GetField("profile", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                var lastChimeField = typeof(MainWindow).GetField("lastWhisperChimeUtc", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

                var wb = new TradeWhisper(DateTime.Now.AddMinutes(-5), true, "BaseBuyer", "Gold Ring", 2, "exalted", "c-base");
                procToast.Invoke(chimeWin, [new[] { wb }, false]);
                if (chimeCount != 0) throw new Exception("Baseline whisper should not chime");

                var wOut = new TradeWhisper(DateTime.Now, false, "Seller", "Ingenuity", 10, "divine", "c-out");
                procToast.Invoke(chimeWin, [new[] { wb, wOut }, false]);
                if (chimeCount != 0) throw new Exception("Outgoing @To whisper should not chime");

                var wIn1 = new TradeWhisper(DateTime.Now, true, "Buyer1", "Headhunter", 15, "divine", "c-in-1");
                procToast.Invoke(chimeWin, [new[] { wb, wOut, wIn1 }, false]);
                if (chimeCount != 1 || toastField.GetValue(chimeWin) != null)
                    throw new Exception($"Incoming @From should chime with WhisperToast=false (chimes={chimeCount})");

                var wIn2 = new TradeWhisper(DateTime.Now, true, "Buyer2", "Prism Band", 5, "exalted", "c-in-2");
                procToast.Invoke(chimeWin, [new[] { wb, wOut, wIn1, wIn2 }, false]);
                if (chimeCount != 1) throw new Exception("2-second debounce did not block rapid duplicate chime");

                lastChimeField.SetValue(chimeWin, DateTime.UtcNow.AddSeconds(-5));
                var curP = (Profile)chimeProfField.GetValue(chimeWin)!;
                chimeProfField.SetValue(chimeWin, curP with { Options = curP.Prefs with { WhisperSound = false } });
                var wIn3 = new TradeWhisper(DateTime.Now, true, "Buyer3", "Sapphire Ring", 3, "exalted", "c-in-3");
                procToast.Invoke(chimeWin, [new[] { wb, wOut, wIn1, wIn2, wIn3 }, false]);
                if (chimeCount != 1) throw new Exception("WhisperSound=false should not chime");

                lastChimeField.SetValue(chimeWin, DateTime.UtcNow.AddSeconds(-5));
                chimeProfField.SetValue(chimeWin, curP with { Options = curP.Prefs with { WhisperSound = true } });
                var wIn4 = new TradeWhisper(DateTime.Now, true, "Buyer4", "Ruby Ring", 4, "exalted", "c-in-4");
                procToast.Invoke(chimeWin, [new[] { wb, wOut, wIn1, wIn2, wIn3, wIn4 }, false]);
                if (chimeCount != 2) throw new Exception($"Expected second chime after debounce window (chimes={chimeCount})");

                // Rapid mixed @From + @To batch + 2s boundary + baseline reset on log path change
                lastChimeField.SetValue(chimeWin, DateTime.UtcNow.AddSeconds(-5));
                var wIn5 = new TradeWhisper(DateTime.Now, true, "Buyer5", "Amethyst Ring", 6, "exalted", "c-in-5");
                var wOut2 = new TradeWhisper(DateTime.Now, false, "Seller2", "Headhunter", 20, "divine", "c-out-2");
                procToast.Invoke(chimeWin, [new[] { wb, wOut, wIn1, wIn2, wIn3, wIn4, wIn5, wOut2 }, false]);
                if (chimeCount != 3) throw new Exception($"Mixed @From+@To batch should chime for @From (chimes={chimeCount})");

                lastChimeField.SetValue(chimeWin, DateTime.UtcNow.AddMilliseconds(-1800));
                var wIn6 = new TradeWhisper(DateTime.Now, true, "Buyer6", "Topaz Ring", 7, "exalted", "c-in-6");
                procToast.Invoke(chimeWin, [new[] { wb, wIn5, wOut2, wIn6 }, false]);
                if (chimeCount != 3) throw new Exception($"1.8s elapsed should still be debounced (chimes={chimeCount})");

                lastChimeField.SetValue(chimeWin, DateTime.UtcNow.AddSeconds(-2.05));
                var wIn7 = new TradeWhisper(DateTime.Now, true, "Buyer7", "Emerald Ring", 8, "exalted", "c-in-7");
                procToast.Invoke(chimeWin, [new[] { wb, wIn5, wOut2, wIn6, wIn7 }, false]);
                if (chimeCount != 4) throw new Exception($"2.05s elapsed should allow chime (chimes={chimeCount})");

                // Baseline reset when profile.Log changes
                var altLogPath = Path.Combine(chimeDir.FullName, "Client2.txt");
                File.WriteAllText(altLogPath, "2026/12/13 05:10:00 1 1 [INFO Client 1] : You have entered Mire.\n2026/12/13 05:11:00 2 1 [INFO Client 1] @From Base2: Hi, I would like to buy your Gold Ring listed for 5 exalted in Standard\n");
                chimeProfField.SetValue(chimeWin, ((Profile)chimeProfField.GetValue(chimeWin)!) with { Log = altLogPath });
                lastChimeField.SetValue(chimeWin, DateTime.UtcNow.AddSeconds(-5));
                typeof(MainWindow).GetMethod("ReadArea", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(chimeWin, null);
                if (chimeCount != 4) throw new Exception($"Log path change should reset baseline without chiming (chimes={chimeCount})");

                chimeWin.Close();
            }
            finally { chimeDir.Delete(true); }

            // FormatMiniTimer edge cases: clock skew (now < AreaEntered), >=100h, 0 rates
            var skewFmt = Fmt(mapLog, new SessionPace(0, TimeSpan.Zero, 0.0, 0, 0m, 0m, ""), new DateTime(2026, 12, 13, 4, 59, 0));
            if (skewFmt.timer != "00:00" || !skewFmt.inMap || skewFmt.mapsRate != "0.0 maps/hr" || skewFmt.exRate != "0 ex/hr")
                throw new Exception($"FormatMiniTimer clock skew / zero rates failed: {skewFmt}");
            var ultraLongFmt = Fmt(mapLog, pace, mapLog.AreaEntered.AddHours(100).AddMinutes(5).AddSeconds(9));
            if (ultraLongFmt.timer != "100:05:09" || !ultraLongFmt.inMap)
                throw new Exception($"FormatMiniTimer >=100h failed: {ultraLongFmt}");

            // MiniTimer lifecycle: off-screen/NaN/Infinity bounds, ApplyDisplay hide, Closing (!exiting vs exiting), OnClosed cleanup
            var mtDir = Directory.CreateTempSubdirectory("EmberMiniTimer");
            var mtWin = new MainWindow(
                new Profile(Secret: Profile.Protect("dummy"), Log: Path.Combine(mtDir.FullName, "none"), Options: new(MiniTimer: true, MiniTimerLeft: -99999, MiniTimerTop: -99999)),
                new Journal(mtDir.FullName),
                new Router(new HttpClient(new Check())))
            {
                RefreshModels = false,
                PersistBounds = false,
                Startup = new NoopStartupRegistration(),
                ShowActivated = false,
                ShowInTaskbar = false,
                Left = -5000
            };
            try
            {
                mtWin.Show();
                var mtShow = typeof(MainWindow).GetMethod("ShowMiniTimer", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                var mtField = typeof(MainWindow).GetField("miniTimer", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                var mtTickField = typeof(MainWindow).GetField("miniTimerTick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                var mtProfField = typeof(MainWindow).GetField("profile", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                var mtExitField = typeof(MainWindow).GetField("exiting", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                var mtApply = typeof(MainWindow).GetMethod("ApplyDisplay", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

                mtShow.Invoke(mtWin, null);
                var pill = (Window)mtField.GetValue(mtWin)!;
                var tick = (System.Windows.Threading.DispatcherTimer)mtTickField.GetValue(mtWin)!;
                var primaryWa = SystemParameters.WorkArea;
                if (!pill.IsVisible || !tick.IsEnabled || pill.Left < primaryWa.Left || pill.Top < primaryWa.Top)
                    throw new Exception($"MiniTimer -99999 bounds not clamped onto work area: ({pill.Left}, {pill.Top})");

                // NaN / Infinity saved bounds
                mtProfField.SetValue(mtWin, ((Profile)mtProfField.GetValue(mtWin)!) with { Options = new Preferences(MiniTimer: true, MiniTimerLeft: double.NaN, MiniTimerTop: double.PositiveInfinity) });
                mtShow.Invoke(mtWin, null);
                if (!double.IsFinite(pill.Left) || !double.IsFinite(pill.Top) || pill.Left < primaryWa.Left || pill.Top < primaryWa.Top)
                    throw new Exception($"MiniTimer NaN/Infinity bounds failed: ({pill.Left}, {pill.Top})");

                // Closing when exiting == false cancels and hides
                pill.Close();
                if (pill.IsVisible || tick.IsEnabled || mtField.GetValue(mtWin) == null)
                    throw new Exception("MiniTimer Closing with exiting=false should hide rather than dispose");

                // Show again, then toggle MiniTimer OFF and call ApplyDisplay -> hides pill
                mtShow.Invoke(mtWin, null);
                if (!pill.IsVisible || !tick.IsEnabled) throw new Exception("MiniTimer failed to re-show");
                mtProfField.SetValue(mtWin, ((Profile)mtProfField.GetValue(mtWin)!) with { Options = new Preferences(MiniTimer: false) });
                mtApply.Invoke(mtWin, null);
                if (pill.IsVisible || tick.IsEnabled)
                    throw new Exception("ApplyDisplay with MiniTimer=false did not hide MiniTimer");

                // Re-enable, show, then exit main window -> OnClosed closes miniTimer and clears fields
                mtProfField.SetValue(mtWin, ((Profile)mtProfField.GetValue(mtWin)!) with { Options = new Preferences(MiniTimer: true) });
                mtShow.Invoke(mtWin, null);
                mtExitField.SetValue(mtWin, true);
                mtWin.Close();
                if (mtField.GetValue(mtWin) != null || tick.IsEnabled)
                    throw new Exception("OnClosed did not close miniTimer or stop miniTimerTick");
            }
            finally { mtDir.Delete(true); }

            // PlayWhisperChime throwing must NOT crash ReadArea / ProcessWhisperToasts or wipe game/logError state
            var throwDir = Directory.CreateTempSubdirectory("EmberChimeThrow");
            var throwLog = Path.Combine(throwDir.FullName, "Client.txt");
            File.WriteAllText(throwLog, "2026/12/13 05:00:00 1 1 [INFO Client 1] : You have entered Mire.\n");
            var throwWin = new MainWindow(
                new Profile(Secret: Profile.Protect("dummy"), Log: throwLog, Options: new(WhisperToast: false, WhisperSound: true)),
                new Journal(throwDir.FullName),
                new Router(new HttpClient(new Check())))
            {
                RefreshModels = false,
                PersistBounds = false,
                Startup = new NoopStartupRegistration(),
                ShowActivated = false,
                ShowInTaskbar = false,
                Left = -5000,
                PlayWhisperChime = () => throw new InvalidOperationException("Simulated audio failure")
            };
            try
            {
                throwWin.Show();
                var readArea = typeof(MainWindow).GetMethod("ReadArea", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                var gameField = typeof(MainWindow).GetField("game", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                var logErrField = typeof(MainWindow).GetField("logError", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

                readArea.Invoke(throwWin, null);
                Thread.Sleep(25);
                File.AppendAllText(throwLog, "2026/12/13 05:01:00 2 1 [INFO Client 1] @From AudioBuyer: Hi, I would like to buy your Gold Ring listed for 5 exalted in Standard\n");
                readArea.Invoke(throwWin, null);

                var g = (GameLog)gameField.GetValue(throwWin)!;
                bool err = (bool)logErrField.GetValue(throwWin)!;
                if (err || g.Area != "Mire")
                    throw new Exception($"Throwing PlayWhisperChime corrupted ReadArea state: logError={err}, area='{g.Area}'");
                throwWin.Close();
            }
            finally { throwDir.Delete(true); }
        }
        // Track 8: Packaging scripts syntax, missing-exe shortcut failure, and portable zip verification.
        {
            string FindRepoRoot()
            {
                foreach (var seed in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
                {
                    var dir = new DirectoryInfo(seed);
                    while (dir != null)
                    {
                        if (File.Exists(Path.Combine(dir.FullName, "Ember.csproj")) && File.Exists(Path.Combine(dir.FullName, "tools", "package.ps1")))
                            return dir.FullName;
                        dir = dir.Parent;
                    }
                }
                return null;
            }
            static (int Exit, string Output) RunPs(params string[] args)
            {
                var psi = new System.Diagnostics.ProcessStartInfo("powershell.exe")
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                foreach (var a in args) psi.ArgumentList.Add(a);
                using var proc = System.Diagnostics.Process.Start(psi)!;
                string stdout = proc.StandardOutput.ReadToEnd();
                string stderr = proc.StandardError.ReadToEnd();
                proc.WaitForExit();
                return (proc.ExitCode, stdout + stderr);
            }

            var repoRoot = FindRepoRoot() ?? throw new Exception("Could not locate repo root with tools/package.ps1");
            var pkgScript = Path.Combine(repoRoot, "tools", "package.ps1");
            var shortcutScript = Path.Combine(repoRoot, "tools", "Create-Shortcut.ps1");
            if (!File.Exists(pkgScript) || !File.Exists(shortcutScript))
                throw new Exception("Packaging scripts missing from tools/");

            foreach (var script in new[] { pkgScript, shortcutScript })
            {
                var (ec, outText) = RunPs("-NoProfile", "-Command",
                    $"$errs = $null; $null = [System.Management.Automation.Language.Parser]::ParseFile('{script.Replace("'", "''")}', [ref]$null, [ref]$errs); if ($errs.Count -gt 0) {{ $errs | ForEach-Object {{ Write-Error $_.Message }}; exit 1 }}");
                if (ec != 0) throw new Exception($"PowerShell AST parse failed for {script}: {outText}");
            }

            var pkgTmp = Directory.CreateTempSubdirectory("EmberPkgTest");
            try
            {
                var emptyInner = Directory.CreateDirectory(Path.Combine(pkgTmp.FullName, "empty", "inner")).FullName;
                var (scExit, scOut) = RunPs("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", shortcutScript, "-TargetDir", emptyInner);
                if (scExit == 0)
                    throw new Exception($"Create-Shortcut.ps1 should fail cleanly when Ember.exe is missing: {scOut}");

                if (File.Exists(Path.Combine(repoRoot, "dist", "Ember.exe")))
                {
                    var tempZip = Path.Combine(pkgTmp.FullName, "ember-test.zip");
                    var (pkExit, pkOut) = RunPs("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", pkgScript, "-SkipPublish", "-OutputZip", tempZip);
                    if (pkExit != 0 || !File.Exists(tempZip))
                        throw new Exception($"package.ps1 -SkipPublish failed ({pkExit}): {pkOut}");

                    using var zip = System.IO.Compression.ZipFile.OpenRead(tempZip);
                    var names = zip.Entries.Select(e => e.FullName).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    foreach (var required in new[] { "Ember.exe", "Ember.runtimeconfig.json", "Create-Shortcut.ps1", "Create-Desktop-Shortcut.cmd", "QUICKSTART.txt" })
                        if (!names.Contains(required)) throw new Exception($"Packaged zip missing root entry: {required}");
                    if (names.Any(n => n.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase)))
                        throw new Exception("Packaged zip must not contain .pdb files");
                }
            }
            finally { pkgTmp.Delete(true); }
        }
        // Track 9: Offline Omens & Essences reference and auto zone-entry boss/trial tips.
        {
            if (Omens.Entries.Count < 25) throw new Exception($"Omens.Entries too small: {Omens.Entries.Count}");
            var whittle = Omens.Search("whittling", "Omen");
            if (whittle.Count != 1 || whittle[0].target != "Chaos Orb") throw new Exception("Omens search failed");
            var ess = Omens.Search("fire", "Essence");
            if (ess.Count < 1 || !ess.Any(x => x.name == "Essence of Flames")) throw new Exception("Essence search failed");
            var bossTip = Atlas.MatchArea("The Burning Monolith");
            if (bossTip == null || bossTip.Value.Title != "The Arbiter of Ash") throw new Exception("Atlas.MatchArea Arbiter failed");
            var sekhema = Atlas.MatchArea("Trial of the Sekhemas · Area level 62");
            if (sekhema == null || !sekhema.Value.Tip.Contains("Honour")) throw new Exception("Atlas.MatchArea Sekhemas failed");
            if (Atlas.MatchArea("Clearfell Encampment") != null) throw new Exception("Atlas.MatchArea should not match town");
        }
        // Track 10: Snap-to-edge dragging, release update parser, and custom whisper reply templates.
        {
            var m1 = new Rect(0, 0, 1920, 1040);
            var m2 = new Rect(1920, 0, 1920, 1040);
            var snapLeft = MainWindow.SnapToMonitorEdge(12, 10, 440, 720, [m1, m2], m1);
            if (snapLeft != new Point(0, 0)) throw new Exception($"SnapToMonitorEdge top-left failed: {snapLeft}");
            var snapRight = MainWindow.SnapToMonitorEdge(1470, 310, 440, 720, [m1, m2], m1);
            if (snapRight != new Point(1480, 320)) throw new Exception($"SnapToMonitorEdge bottom-right failed: {snapRight}");
            var noSnap = MainWindow.SnapToMonitorEdge(200, 200, 440, 720, [m1, m2], m1);
            if (noSnap != new Point(200, 200)) throw new Exception($"SnapToMonitorEdge should not snap mid-screen: {noSnap}");
            var (upd, msg, url) = MainWindow.ParseReleaseCheck("""{"tag_name":"v1.2.0","html_url":"https://github.com/vibinintheritzcar/ember/releases/tag/v1.2.0"}""", new Version(1, 0, 0));
            if (!upd || !msg.Contains("1.2.0") || url == null) throw new Exception($"ParseReleaseCheck newer failed: {upd} {msg}");
            var (same, sameMsg, _) = MainWindow.ParseReleaseCheck("""{"tag_name":"v1.0.0"}""", new Version(1, 0, 0));
            if (same || !sameMsg.Contains("up to date")) throw new Exception($"ParseReleaseCheck same failed: {same} {sameMsg}");
            var rp = new Preferences(ReplyBusy: "sec, finishing boss!", ReplyThanks: "tyvm!");
            var rpBack = System.Text.Json.JsonSerializer.Deserialize<Preferences>(System.Text.Json.JsonSerializer.Serialize(rp))!;
            if (rpBack.ReplyBusy != "sec, finishing boss!" || rpBack.ReplyThanks != "tyvm!") throw new Exception("Whisper reply preferences round-trip failed");
        }
        // Milestone 1: Core engine fixes, PoE 2 1.0 exchange parity, Gear/Log/Regex/Bundle hardening.
        {
            // 1. Gear.Grade: leading constant + range, negative rolls, newly inverted stats, Roll.Values negative vs range
            var rangeVals = Roll.Values("20-40");
            var negVals = Roll.Values("-10% to Chaos Resistance");
            if (rangeVals.Length != 2 || rangeVals[0] != 20m || rangeVals[1] != 40m || negVals.Length != 1 || negVals[0] != -10m)
                throw new Exception($"Roll.Values negative/range mismatch: [{string.Join(",", rangeVals)}] | [{string.Join(",", negVals)}]");

            var m1Unique = Gear.Read(string.Join("\n",
            [
                "Item Class: Body Armours",
                "Rarity: Unique",
                "Test Relic",
                "Plate Vest",
                "--------",
                "{ Unique Modifier }",
                "+10% to Fire Resistance per 100(80-120) Strength",
                "{ Unique Modifier }",
                "Triggers Level 15(12-18) Fireball on Kill",
                "{ Unique Modifier }",
                "-10(-15--5)% to Chaos Resistance",
                "{ Unique Modifier }",
                "-5(-15--5)% to Cold Resistance",
                "{ Unique Modifier }",
                "40(30-50)% slower start of Energy Shield Recharge",
                "{ Unique Modifier }",
                "10(10-30)% reduced Flask Charges gained",
                "{ Unique Modifier }",
                "20(20-40)% less Recovery Rate of Life and Energy Shield"
            ]));
            var m1Grade = m1Unique.Grade() ?? throw new Exception("M1 Unique grade missing");
            if (m1Grade.Graded != 7
                || m1Grade.Rolls[0].Percent != 50 || m1Grade.Rolls[0].Value != 100m || m1Grade.Rolls[0].Min != 80m || m1Grade.Rolls[0].Max != 120m
                || m1Grade.Rolls[1].Percent != 50 || m1Grade.Rolls[1].Value != 15m || m1Grade.Rolls[1].Min != 12m || m1Grade.Rolls[1].Max != 18m
                || m1Grade.Rolls[2].Percent != 50 || m1Grade.Rolls[2].Value != -10m || m1Grade.Rolls[2].Min != -15m || m1Grade.Rolls[2].Max != -5m
                || m1Grade.Rolls[3].Percent != 100
                || !m1Grade.Rolls[4].Inverted || m1Grade.Rolls[4].Percent != 50
                || !m1Grade.Rolls[5].Inverted || m1Grade.Rolls[5].Percent != 100
                || !m1Grade.Rolls[6].Inverted || m1Grade.Rolls[6].Percent != 100)
                throw new Exception($"M1 Gear.Grade mismatch: {string.Join(", ", m1Grade.Rolls.Select(r => $"{r.Value}[{r.Min}..{r.Max}]={r.Percent}% inv={r.Inverted}"))}");

            // 2. Gear.Delta: negative vs positive roll
            var negChaosRing = Gear.Read("Item Class: Rings\nRarity: Rare\nNeg Ring\nGold Ring\n--------\n-10% to Chaos Resistance");
            var posChaosRing = Gear.Read("Item Class: Rings\nRarity: Rare\nPos Ring\nGold Ring\n--------\n+15% to Chaos Resistance");
            var posOverNeg = Gear.Delta(posChaosRing, negChaosRing);
            var negOverPos = Gear.Delta(negChaosRing, posChaosRing);
            if (!posOverNeg.Contains("+25% to chaos resistance") || !negOverPos.Contains("-25% to chaos resistance"))
                throw new Exception($"Gear.Delta negative vs positive failed: '{posOverNeg}' | '{negOverPos}'");

            // 3. Gear.Read: Grants Skill + (desecrated), case-insensitive Block chance, DamageBreakdown(normalizeQuality)
            var skillWand = Gear.Read("Item Class: Wands\nRarity: Rare\nHex Wand\nAttuned Wand\n--------\nGrants Skill: Level 18 Chaos Bolt\n--------\n{ Prefix Modifier \"Ancient\" (Tier: 2) }\n+45 to maximum Mana (desecrated)");
            if (skillWand.Rolls.Count != 2
                || skillWand.Rolls[0].Text != "Grants Skill: Level 18 Chaos Bolt" || skillWand.Rolls[0].Side != "Implicit"
                || Roll.Plain(skillWand.Rolls[1].Text) != "+45 to maximum Mana" || Roll.Key(skillWand.Rolls[1].Text) != "+# to maximum mana")
                throw new Exception($"Grants Skill / desecrated parse failed: {string.Join(" | ", skillWand.Rolls)}");

            var blockShield = Gear.Read("Item Class: Shields\nRarity: Rare\nWard Shield\nTower Shield\n--------\nBlock Chance: 32%\nArmour: 200");
            if (blockShield.Properties()["Block chance"] != 32m)
                throw new Exception("Case-insensitive Block chance property failed");

            var wepQ0 = Gear.Read("Item Class: Crossbows\nRarity: Rare\nRaw Xbow\nCrossbow\n--------\nPhysical Damage: 20-40\nElemental Damage: 5-15, 10-30\nAttacks per Second: 1.50");
            var wepQ10 = Gear.Read("Item Class: Crossbows\nRarity: Rare\nMid Xbow\nCrossbow\n--------\nQuality: +10%\nPhysical Damage: 22-44\nElemental Damage: 10-30\nAttacks per Second: 1.50");
            var wepCorr = Gear.Read("Item Class: Crossbows\nRarity: Rare\nVaal Xbow\nCrossbow\n--------\nPhysical Damage: 20-40\nElemental Damage: 5-15, 10-30\nAttacks per Second: 1.50\nCorrupted");
            if (wepQ0.DamageBreakdown(false) != (45m, 45m) || wepQ0.DamageBreakdown(true) != (54m, 45m)
                || wepQ10.DamageBreakdown(false) != (49.5m, 30m) || wepQ10.DamageBreakdown(true) != (54m, 30m)
                || wepCorr.DamageBreakdown(true) != (45m, 45m))
                throw new Exception($"DamageBreakdown failed: q0={wepQ0.DamageBreakdown(true)} q10={wepQ10.DamageBreakdown(true)} corr={wepCorr.DamageBreakdown(true)}");

            // 4. Worth.Of: Quiver, Sceptre, and # to all attributes drivers
            var quiver = Gear.Read("Item Class: Quivers\nRarity: Rare\nWind Quiver\nBroadhead Quiver\n--------\n{ Suffix Modifier \"of Speed\" (Tier: 1) }\n+12% increased Attack Speed\n{ Suffix Modifier \"of Flight\" (Tier: 3) }\n+25% increased Projectile Speed\n{ Prefix Modifier \"Archer's\" (Tier: 3) }\n+35% increased Damage with Bow Skills\n{ Prefix Modifier \"Elemental\" (Tier: 3) }\n+30% increased Elemental Damage with Attacks");
            if (quiver.Slot != "Off hand"
                || Worth.Of(quiver, quiver.Rolls[0]) != Worth.Demand.Prized
                || Worth.Of(quiver, quiver.Rolls[1]) != Worth.Demand.Wanted
                || Worth.Of(quiver, quiver.Rolls[2]) != Worth.Demand.Wanted
                || Worth.Of(quiver, quiver.Rolls[3]) != Worth.Demand.Wanted)
                throw new Exception("Worth.Of Quiver drivers failed");

            var sceptre = Gear.Read("Item Class: Sceptres\nRarity: Rare\nSacred Sceptre\nOmen Sceptre\n--------\n{ Prefix Modifier \"Spiritual\" (Tier: 2) }\n+25% increased Spirit\n{ Prefix Modifier \"Elemental\" (Tier: 4) }\n+30% increased Elemental Damage with Attacks");
            if (sceptre.Slot != "Main hand"
                || Worth.Of(sceptre, sceptre.Rolls[0]) != Worth.Demand.Prized
                || Worth.Of(sceptre, sceptre.Rolls[1]) != Worth.Demand.Wanted)
                throw new Exception("Worth.Of Sceptre drivers failed");

            var attrRing = Gear.Read("Item Class: Rings\nRarity: Rare\nOmni Band\nGold Ring\n--------\n+14 to all Attributes");
            if (Worth.Of(attrRing, attrRing.Rolls[0]) != Worth.Demand.Wanted)
                throw new Exception("Worth.Of # to all attributes failed");

            // 5. Knowledge.IsExchangeItem, ExchangeCategoriesFor, negative Inscribed Ultimatum, and TradeFixture new categories
            foreach (var (rawItem, expectedCat) in new (string Raw, string Cat)[]
            {
                ("Item Class: Omens\nRarity: Currency\nOmen of Whittling\n--------\nStack Size: 1/10", "Ritual"),
                ("Item Class: Misc\nRarity: Normal\nOmen of Sinistral Erasure\n--------\nActive while in inventory", "Ritual"),
                ("Item Class: Socketable\nRarity: Normal\nIron Rune\n--------\nStack Size: 2/10", "Runes"),
                ("Item Class: Misc\nRarity: Normal\nLesser Rune of Alacrity\n--------\nStack Size: 1/10", "Runes"),
                ("Item Class: Soul Cores\nRarity: Normal\nSoul Core of Tacati\n--------\nStack Size: 1/10", "SoulCores"),
                ("Item Class: Idols\nRarity: Normal\nIdol of Egrin\n--------\nStack Size: 1/10", "Idols"),
                ("Item Class: Misc\nRarity: Normal\nFox Idol\n--------\nStack Size: 1/10", "Idols"),
                ("Item Class: Misc\nRarity: Normal\nPreserved Jawbone\n--------\nStack Size: 1/10", "Abyss"),
                ("Item Class: Misc\nRarity: Normal\nAbyssal Collarbone\n--------\nStack Size: 1/10", "Abyss"),
                ("Item Class: Misc\nRarity: Normal\nPreserved Cranium\n--------\nStack Size: 1/10", "Abyss"),
                ("Item Class: Misc\nRarity: Normal\nGnawed Rib\n--------\nStack Size: 1/10", "Abyss"),
                ("Item Class: Misc\nRarity: Normal\nKurgal's Gaze\n--------\nStack Size: 1/10", "Abyss"),
                ("Item Class: Expedition\nRarity: Normal\nExpedition Logbook\n--------\nArea Level: 79", "Expedition"),
                ("Item Class: Misc\nRarity: Normal\nExotic Coinage\n--------\nStack Size: 10/1000", "Expedition"),
                ("Item Class: Misc\nRarity: Normal\nBlack Scythe Artifact\n--------\nStack Size: 25/1000", "Expedition"),
                ("Item Class: Uncut Skill Gems\nRarity: Normal\nUncut Skill Gem (Level 20)\n--------\nStack Size: 1/10", "UncutGems"),
                ("Item Class: Lineage Support Gems\nRarity: Normal\nLineage Support Gem\n--------\nStack Size: 1/10", "LineageSupportGems"),
                ("Item Class: Currency\nRarity: Currency\nVerisium\n--------\nStack Size: 12/1000", "Verisium"),
            })
            {
                var g = Gear.Read(rawItem);
                if (!Knowledge.IsExchangeItem(g) || Knowledge.ExchangeCategoriesFor(g)[0] != expectedCat)
                    throw new Exception($"Exchange routing failed for '{g.Title}': isEx={Knowledge.IsExchangeItem(g)}, cat={Knowledge.ExchangeCategoriesFor(g)[0]} (expected {expectedCat})");
            }

            var ultimatum = Gear.Read("Item Class: Inscribed Ultimatums\nRarity: Normal\nInscribed Ultimatum\n--------\nArea Level: 75");
            if (ultimatum.Slot != "" || Knowledge.IsExchangeItem(ultimatum))
                throw new Exception("Inscribed Ultimatum must NOT be classified as an exchange item");
            var mergeInventory = new Inventory();
            mergeInventory.Add(new Holding("Exalted Orb", "Currency", 3, 1m));
            mergeInventory.Add(new Holding("Exalted Orb", "Currency", 2, 2.5m));
            if (mergeInventory.Stash.Count != 1 || mergeInventory.Stash[0].Count != 5 || mergeInventory.Stash[0].Manual != 2.5m)
                throw new Exception("Inventory.Add did not merge a changed manual value");

            var fxKnow = new Knowledge(new HttpClient(new TradeFixture()));
            var fxRitual = fxKnow.Table("Standard", "Ritual").GetAwaiter().GetResult();
            var fxRunes = fxKnow.Table("Standard", "Runes").GetAwaiter().GetResult();
            var fxCores = fxKnow.Table("Standard", "SoulCores").GetAwaiter().GetResult();
            var fxIdols = fxKnow.Table("Standard", "Idols").GetAwaiter().GetResult();
            var fxAbyss = fxKnow.Table("Standard", "Abyss").GetAwaiter().GetResult();
            var fxExp = fxKnow.Table("Standard", "Expedition").GetAwaiter().GetResult();
            if (fxRitual["Omen of Whittling"].Value != 1.2m || fxRitual["Omen of Whittling"].Unit != "divine"
                || fxRunes["Iron Rune"].Value != 0.01m || fxCores["Soul Core of Tacati"].Value != 0.15m
                || fxIdols["Fox Idol"].Value != 0.18m || fxAbyss["Kurgal's Gaze"].Value != 0.6m
                || fxExp["Expedition Logbook"].Value != 0.22m)
                throw new Exception("TradeFixture exchange category tables failed");

            // 6. GameLog: multi-word/apostrophe/plural currencies, MapRuns, and SummarizeSession(..., since:)
            var m1LogPath = Path.Combine(Path.GetTempPath(), "ember-m1-gamelog.txt");
            File.WriteAllText(m1LogPath, string.Join("\n",
            [
                "2026/12/13 04:00:00 1 1 [DEBUG Client 10] Generating level 70 area \"OldMap\"",
                "2026/12/13 04:00:01 2 1 [INFO Client 10] : You have entered Mire.",
                "2026/12/13 04:04:01 3 1 [INFO Client 10] : You have entered Hideout.",
                "2026/12/13 05:00:00 4 1 [DEBUG Client 20] Generating level 75 area \"MapMire\"",
                "2026/12/13 05:00:00 5 1 [INFO Client 20] : You have entered Mire.",
                "2026/12/13 05:04:00 6 1 [INFO Client 20] : You have entered Hideout.",
                "2026/12/13 05:06:00 7 1 [INFO Client 20] @From BuyerA: Hi, I would like to buy your Item1 listed for 10 Exalted Orbs in Standard",
                "2026/12/13 05:10:00 8 1 [DEBUG Client 20] Generating level 80 area \"MapSteppe\"",
                "2026/12/13 05:10:00 9 1 [INFO Client 20] : You have entered Steppe.",
                "2026/12/13 05:16:00 10 1 [INFO Client 20] : You have entered Hideout.",
                "2026/12/13 05:17:00 11 1 [INFO Client 20] @From BuyerB: Hi, I would like to buy your Item2 listed for 5 Orb of Alchemy in Standard",
                "2026/12/13 05:18:00 12 1 [INFO Client 20] @From BuyerC: Hi, I would like to buy your Item3 listed for 10 Orbs of Alchemy in Standard",
                "2026/12/13 05:19:00 13 1 [INFO Client 20] @From BuyerD: Hi, I would like to buy your Item4 listed for 2 Mirror of Kalandra in Standard",
                "2026/12/13 05:20:00 14 1 [INFO Client 20] @From BuyerE: Hi, I would like to buy your Item5 listed for 3 Gemcutter's Prism in Standard",
                "2026/12/13 05:21:00 15 1 [INFO Client 20] @From BuyerF: Hi, I would like to buy your Item6 listed for 10 Exalted Orbs in Standard"
            ]));
            var m1Log = GameLog.Read(m1LogPath);
            File.Delete(m1LogPath);

            if (m1Log.MapRuns.Count != 2
                || m1Log.MapRuns[0].Zone != "Mire" || m1Log.MapRuns[0].Zone.Contains("Area level") || m1Log.MapRuns[0].AreaLevel != 75 || m1Log.MapRuns[0].Duration != TimeSpan.FromMinutes(4)
                || m1Log.MapRuns[1].Zone != "Steppe" || m1Log.MapRuns[1].AreaLevel != 80 || m1Log.MapRuns[1].Duration != TimeSpan.FromMinutes(6))
                throw new Exception($"GameLog.MapRuns failed: {string.Join(", ", m1Log.MapRuns)}");

            if (m1Log.Whispers.Count != 6
                || m1Log.Whispers[0].Currency != "exalted"
                || m1Log.Whispers[1].Currency != "orb of alchemy"
                || m1Log.Whispers[2].Currency != "orb of alchemy"
                || m1Log.Whispers[3].Currency != "mirror of kalandra"
                || m1Log.Whispers[4].Currency != "gemcutter's prism"
                || m1Log.Whispers[5].Currency != "exalted")
                throw new Exception($"GameLog multi-word/apostrophe/plural whisper currency failed: {string.Join(", ", m1Log.Whispers.Select(w => w.Currency))}");

            var m1Rates = new Dictionary<string, QuoteValue>
            {
                ["Exalted Orb"] = new(0.01m, "divine"),
                ["Orb of Alchemy"] = new(0.002m, "divine"),
                ["Gemcutter's Prism"] = new(0.01m, "divine")
            };
            var m1Cutoff = new DateTime(2026, 12, 13, 5, 10, 0);
            var m1Now = new DateTime(2026, 12, 13, 5, 40, 0);
            var m1Pace = GameLog.SummarizeSession(m1Log, m1Log.Whispers.Select(w => w.Id).ToHashSet(), m1Rates, nowOverride: m1Now, since: m1Cutoff);
            if (m1Pace.MapsRun != 1 || m1Pace.AvgMapTime != TimeSpan.FromMinutes(6) || m1Pace.MapsPerHour != 2.0
                || m1Pace.SoldCount != 5 || m1Pace.SoldExalted != 16m || m1Pace.ExaltedPerHour != 32m
                || m1Pace.UnconvertedSummary != "2 mirror of kalandra")
                throw new Exception($"SummarizeSession(since:) failed: {m1Pace}");
            var recap = SessionRecap.Text(m1Log, m1Pace, "Kaelen · Deadeye · Level 85", "Standard", m1Now, m1Cutoff);
            if (!recap.Contains("Character: Kaelen") || !recap.Contains("Maps: 1") || !recap.Contains("Trades: 5 sold")
                || !recap.Contains("32 ex/hr") || !recap.Contains("last: Steppe") || recap.Contains("Buyer"))
                throw new Exception("Session recap failed: " + recap);
            if (!SessionRecap.Headline(m1Pace, m1Log.Visits).Contains("1 map")
                || !SessionRecap.Text(new GameLog(), new SessionPace(0, TimeSpan.Zero, 0, 0, 0, 0, ""), "", "", m1Now).Contains("No maps or sales yet."))
                throw new Exception("Session recap empty/headline state failed");

            // 7. RegexBuilder.WaystoneJuice and new WaystoneAvoid options
            var juiceIds = RegexBuilder.WaystoneJuice.Select(o => o.Id).ToHashSet();
            if (!new[] { "rarity", "quant", "pack", "rare", "waystone", "magic" }.All(juiceIds.Contains))
                throw new Exception("RegexBuilder.WaystoneJuice options incomplete");
            var juiceRx = RegexBuilder.Build(RegexBuilder.WaystoneJuice.Where(o => o.DefaultOn).Select(o => o.Token), []);
            if (juiceRx != "\"rarity of items|quantity of items\"")
                throw new Exception($"WaystoneJuice default regex failed: {juiceRx}");

            var avoidById = RegexBuilder.WaystoneAvoid.ToDictionary(o => o.Id);
            if (avoidById["reflect"].Token != "reflect" || avoidById["reflect"].DefaultOn
                || avoidById["recovery"].Token != "less recovery" || avoidById["recovery"].DefaultOn
                || avoidById["cooldown"].Token != "cooldown" || avoidById["cooldown"].DefaultOn)
                throw new Exception("RegexBuilder.WaystoneAvoid reflect/less recovery/cooldown options mismatch");
            var avoidNewRx = RegexBuilder.Build([], [avoidById["reflect"].Token, avoidById["recovery"].Token, avoidById["cooldown"].Token]);
            if (avoidNewRx != "\"!reflect|less recovery|cooldown\"")
                throw new Exception($"WaystoneAvoid new options regex failed: {avoidNewRx}");

            // 8. Settings recover from a damaged profile.json instead of silently losing builds and preferences.
            var profileDir = Directory.CreateTempSubdirectory("EmberProfileTest");
            var previousStorage = Profile.StorageFolder;
            try
            {
                Profile.StorageFolder = profileDir.FullName;
                var primaryPath = Path.Combine(profileDir.FullName, "profile.json");
                var backupPath = primaryPath + ".bak";
                new Profile(Model: "test/model", Build: "keep this build", Options: new(League: "Standard")).Save();
                var loadedProfile = Profile.Load();
                if (loadedProfile.Build != "keep this build" || loadedProfile.Model != "test/model" || !File.Exists(backupPath))
                    throw new Exception("Profile backup was not created");
                File.WriteAllText(primaryPath, "{broken");
                var recovered = Profile.Load();
                if (recovered.Build != "keep this build" || !Profile.LastLoadNotice.Contains("backup") || !File.ReadAllText(primaryPath).Contains("keep this build"))
                    throw new Exception("Profile was not recovered from backup: " + Profile.LastLoadNotice);
                File.WriteAllText(primaryPath, "{broken");
                File.WriteAllText(backupPath, "{broken");
                var fallback = Profile.Load();
                if (fallback.Build != "" || !Profile.LastLoadNotice.Contains("could not be read")
                    || !Directory.EnumerateFiles(profileDir.FullName, "profile.json.corrupt-*").Any())
                    throw new Exception("Damaged profile was not preserved: " + Profile.LastLoadNotice);
                Diagnostics.Write("test", new InvalidOperationException("diagnostic marker"));
                if (!File.Exists(Diagnostics.LogPath) || !File.ReadAllText(Diagnostics.LogPath).Contains("diagnostic marker"))
                    throw new Exception("Diagnostic log write failed");
                // Inventory keeps the same protection: one corrupt file must not erase saved gear/stash data.
                var inventoryPath = Path.Combine(profileDir.FullName, "inventory.json");
                new Inventory { Stash = [new Holding("Exalted Orb", "Currency", 3)] }.Save(inventoryPath);
                if (Inventory.Read(inventoryPath).Stash.Count != 1 || !File.Exists(inventoryPath + ".bak"))
                    throw new Exception("Inventory backup was not created");
                File.WriteAllText(inventoryPath, "{broken");
                var inventoryRecovered = Inventory.Read(inventoryPath);
                if (inventoryRecovered.Stash.Count != 1 || !Inventory.LastNotice.Contains("backup"))
                    throw new Exception("Inventory was not recovered from backup: " + Inventory.LastNotice);
                File.WriteAllText(inventoryPath, "{broken");
                File.WriteAllText(inventoryPath + ".bak", "{broken");
                var inventoryFallback = Inventory.Read(inventoryPath);
                if (inventoryFallback.Stash.Count != 0 || !Inventory.LastNotice.Contains("could not be read")
                    || !Directory.EnumerateFiles(profileDir.FullName, "inventory.json.corrupt-*").Any())
                    throw new Exception("Corrupt inventory was not preserved: " + Inventory.LastNotice);
            }
            finally
            {
                Profile.StorageFolder = previousStorage;
                Directory.Delete(profileDir.FullName, true);
            }

            // 9. ExportBundleJson / ImportBundleJson without opening Trade first + Inventory.Location isolation
            var bundleDir = Directory.CreateTempSubdirectory("EmberBundleTest");
            var prevStorage = Profile.StorageFolder;
            try
            {
                Profile.StorageFolder = bundleDir.FullName;
                var stashLoc = Inventory.Location("@stash", "BundleLeague");
                var realLocalApp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EmberPoE2", "Inventory");
                if (!stashLoc.StartsWith(bundleDir.FullName, StringComparison.OrdinalIgnoreCase) || stashLoc.StartsWith(realLocalApp, StringComparison.OrdinalIgnoreCase))
                    throw new Exception($"Inventory.Location did not isolate to Profile.StorageFolder: {stashLoc}");

                var sampleBundle = new MainWindow.ProfileBundle(
                    1,
                    new Dictionary<string, BuildData> { ["Ranger"] = new(Skills: "Lightning Arrow") },
                    [new SavedSearch("b1", "Bundle Ring", "Gold Ring", "Rare", 80, 5, "divine", true, [new("+50 to maximum Life", "explicit.stat_3299347043", 40)])],
                    ["Temporal Chains"],
                    ["a1-beira"],
                    [new RegexPreset("rp1", "Juice", "juice", ["rarity", "quant"], "")],
                    ["Pinnacle bosses|The Arbiter of Ash"]);
                var bundleJson = System.Text.Json.JsonSerializer.Serialize(sampleBundle);

                var importWin = new MainWindow(
                    new Profile(Secret: Profile.Protect("dummy"), Log: Path.Combine(bundleDir.FullName, "none.txt"), Options: new(League: "BundleLeague")),
                    new Journal(bundleDir.FullName),
                    new Router(new HttpClient(new Check())))
                { RefreshModels = false, PersistBounds = false, Startup = new NoopStartupRegistration(), ShowActivated = false, ShowInTaskbar = false, Left = -5000 };
                importWin.Show();
                int importedCount = importWin.ImportBundleJson(bundleJson);
                importWin.Close();
                if (importedCount < 4 || !File.Exists(stashLoc))
                    throw new Exception($"ImportBundleJson without opening Trade failed: count={importedCount}, exists={File.Exists(stashLoc)}");

                var exportWin = new MainWindow(
                    Profile.Load() with { Log = Path.Combine(bundleDir.FullName, "none.txt") },
                    new Journal(bundleDir.FullName),
                    new Router(new HttpClient(new Check())))
                { RefreshModels = false, PersistBounds = false, Startup = new NoopStartupRegistration(), ShowActivated = false, ShowInTaskbar = false, Left = -5000 };
                exportWin.Show();
                var exportedJson = exportWin.ExportBundleJson();
                exportWin.Close();
                var exportedBundle = System.Text.Json.JsonSerializer.Deserialize<MainWindow.ProfileBundle>(exportedJson)!;
                if (exportedBundle.Searches?.Count != 1 || exportedBundle.Searches[0].Name != "Bundle Ring"
                    || exportedBundle.RegexPresets?.Single().Name != "Juice"
                    || exportedBundle.Builds?.ContainsKey("Ranger") != true
                    || exportedBundle.CampaignDone?.Contains("a1-beira") != true
                    || exportedBundle.AtlasDone?.Contains("Pinnacle bosses|The Arbiter of Ash") != true
                    || exportedBundle.MutedHazards?.Contains("Temporal Chains") != true)
                    throw new Exception($"ExportBundleJson without opening Trade dropped data: {exportedJson}");
            }
            finally
            {
                Profile.StorageFolder = prevStorage;
                bundleDir.Delete(true);
            }
        }
        app.Shutdown();
        Console.WriteLine("PASS");
    }
    static T FindChild<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var c = VisualTreeHelper.GetChild(root, i);
            if (c is T t) return t;
            if (FindChild<T>(c) is T deep) return deep;
        }
        return null!;
    }
}
