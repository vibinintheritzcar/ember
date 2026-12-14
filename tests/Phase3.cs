using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Ember;
class Phase3
{
    const string Rare = "Item Class: Rings\nRarity: Rare\nAsh Band\nGold Ring\n--------\nRequires Level 30\n--------\nItem Level: 64\n--------\n{ Prefix Modifier \"Stalwart\" (Tier: 5) — Life }\n+50(40-59) to maximum Life\n{ Suffix Modifier \"of the Hearth\" (Tier: 4) — Elemental, Fire }\n+21(20-24)% to Fire Resistance";
    const string Simple = "Item Class: Rings\nRarity: Rare\nMoon Loop\nGold Ring\n--------\nItem Level: 64\n--------\n+88 to maximum Life\n+28% to Fire Resistance";
    const string Currency = "Item Class: Stackable Currency\nRarity: Currency\nExalted Orb\n--------\nStack Size: 12/20\n--------\nAdds a modifier";
    public static void Run()
    {
        void Check(bool test, string label) { if (!test) throw new Exception(label); Console.WriteLine("PASS " + label); }
        var know = new Knowledge(new HttpClient());
        var raw = Gear.Read(Rare); var normal = Gear.Read(Simple);
        Check(raw.Slot == "Ring" && raw.Level == 64 && raw.Rolls.Count == 2 && raw.Rolls.First().Range == "40–59" && raw.Rolls.First().Tier == 5, "advanced copy");
        var pool = know.Affixes("Rings", default).GetAwaiter().GetResult();
        Console.WriteLine($"Loaded {pool.Count} entries");
        var solved = normal.Resolve(pool);
        foreach (var r in solved.Rolls) Console.WriteLine(r.Text + " " + r.Label);
        Check(solved.Rolls.First().Name == "Robust" && solved.Rolls.First().Range == "80–99", "normal roll inference");
        Check(raw.Resolve(pool).Rolls.First().Tier == 5, "game tier precedence");
        Check(raw.Craft(pool).Contains("Exalted Orb") && raw.Craft(pool).Contains("targets"), "craft pool");
        Check(Gear.Read(Rare + "\n--------\nCorrupted").Craft(pool).StartsWith("Stop"), "restricted crafting");
        Check(Gear.Delta(normal, raw).Contains("+38") && Gear.Delta(normal, raw).Contains("+7%"), "equipment changes");
        var stats = Trade.Stats(raw).ToList(); Check(stats.Count == 2 && stats[0].Minimum == 40, "trade stats");
        var link = Trade.Link("Test League", raw.Base, raw.Rarity, true, 25, 5, "divine", stats, raw.Title);
        File.WriteAllText("obj/trade-link.txt", link.Replace("Test%20League", "Standard")); using var json = JsonDocument.Parse(Uri.UnescapeDataString(new Uri(link).Query[3..]));
        var q = json.RootElement.GetProperty("query"); var filters = q.GetProperty("filters");
        Check(link.Contains("Test%20League") && q.GetProperty("type").GetString() == "Gold Ring" && q.GetProperty("stats")[0].GetProperty("filters").GetArrayLength() == 2 && filters.GetProperty("trade_filters").GetProperty("filters").GetProperty("price").GetProperty("max").GetInt32() == 5, "browser query");
        string league = know.Leagues().GetAwaiter().GetResult().First();
        var rates = know.Table(league, "Currency").GetAwaiter().GetResult();
        var uniques = know.Table(league, "UniqueAccessories").GetAwaiter().GetResult();
        Check(rates["Divine Orb"].Value == 1 && rates["Exalted Orb"].Value > 0 && uniques["Headhunter"].Value > 0, "live markets");
        Check(rates["Exalted Orb"].DetailsId != "" && rates["Exalted Orb"].Change != null, "live currency trend");
        var exHistory = know.CurrencyHistory(league, rates["Exalted Orb"].DetailsId).GetAwaiter().GetResult();
        Check(exHistory.Count > 0 && exHistory[0].Rate > 0, "live currency daily history");
        var delRates = know.Table(league, "Delirium").GetAwaiter().GetResult();
        Check(delRates.Count > 0 && Anoints.Price(Anoints.Search("Wild Storm")[0], delRates, rates["Exalted Orb"].Value).divines > 0, "live anoint pricing");
        var multiTierAnoints = Anoints.Recipes.Where(r => r.emotions.Any(e => e.StartsWith("Diluted ") || e.StartsWith("Potent ") || e.StartsWith("Concentrated "))).ToList();
        Check(multiTierAnoints.Count >= 10 && multiTierAnoints.Any(r => Anoints.Price(r, delRates, rates["Exalted Orb"].Value).divines > 0), "live multi-tier anoint pricing");
        foreach (var exCat in new[] { "Essences", "Breach", "Fragments", "Verisium", "Forgemarks", "UncutGems", "LineageSupportGems" })
            Check(know.Table(league, exCat).GetAwaiter().GetResult().Count > 0, $"live {exCat.ToLowerInvariant()} exchange");
        // Live trade API: anonymous search + fetch of the cheapest listings, converted through poe.ninja rates.
        var market = new Market(new HttpClient(), Path.Combine(Path.GetTempPath(), "ember-trade-test"));
        var index = market.Stats().GetAwaiter().GetResult();
        var (built, mods) = Market.Query(normal, index);
        Check(mods == 2 && index.ContainsKey("explicit:# to maximum life") && JsonSerializer.Serialize(built).Contains("explicit.stat_3299347043"), "trade stat index");
        var priced = market.Check(normal, league, rates).GetAwaiter().GetResult();
        Console.WriteLine($"{priced.Total} listed · {priced.Listings.Count} fetched · {priced.Band?.Median:0.##} {priced.Band?.Currency} · {priced.Basis}");
        Check(priced.Total > 0 && priced.Listings.Count > 0 && priced.Band != null && priced.Url.Contains("trade2/search/poe2"), "live price check");
        Check(market.Check(normal, league, rates).GetAwaiter().GetResult() == priced, "price check cache");
        var text = string.Join("\n", new[] { Simple + "\nNote: ~price 10 exalted", Simple + "\nNote: ~price 15 exalted", Simple + "\nNote: ~price 20 exalted", Rare + "\nNote: ~price 1 exalted", Simple + "\nNote: ~price 999 exalted" });
        var offers = Trade.ListingPrices(text, "exalted", "Gold Ring", "Rare", 25, Trade.Stats(normal), 25, rates);
        Check(offers.prices.Count == 3 && offers.skipped == 2 && Trade.Estimate(offers.prices, "exalted", rates).Median == 15, "filter pasted listings by stats and cap");
        var weapon = Gear.Read("Item Class: Crossbows\nRarity: Rare\nMock\nCrossbow\n--------\nPhysical Damage: 20-40\nElemental Damage: 5-15, 10-30\nAttacks per Second: 1.50");
        Check(weapon.Properties()["Listed hit DPS"] == 90, "listed DPS");
        var band = Trade.Estimate(Trade.Parse("5 ex, 10 ex, 15 ex, 20 ex, 999 ex", "divine"), "exalted", rates);
        Check(band.Median == 15 && band.Low == 10 && band.High == 20 && band.Samples == 5, "robust rare estimate");
        Check(Trade.Estimate(Trade.Parse("1 div\n1 Divine Orb\n10 exalted", "divine"), "divine", rates).Median == 1, "conversion");
        Check(Review.Parse("12 Exalted Orb\n3 Divine Orb\n1 BAD", true, rates.Keys) == "12 Exalted Orb" + Environment.NewLine + "3 Divine Orb", "review currency whitelist");
        Check(Review.Parse("5 ex\n1 divine\n3 exalted\n~invalid", false, []) == "1 divine" + Environment.NewLine + "3 exalted", "review strict prices");
        var inv = new Inventory();
        inv.Add(Inventory.FromItem(Gear.Read(Currency))); inv.Add(new("Exalted Orb", "Currency", 3));
        inv.Add(new("Headhunter", "UniqueAccessories", 1)); inv.Add(new("Unknown", "Manual", 1)); inv.Add(Inventory.FromItem(raw, 3));
        var snap = inv.Value(new() { { "Currency", rates }, { "UniqueAccessories", uniques } }, "divine");
        Check(snap.Total == 3 + 15 * rates["Exalted Orb"].Value + uniques["Headhunter"].Value && snap.Missing == 1, "stack value and missing coverage");
        var tmp = Directory.CreateTempSubdirectory("EmberPhase3");
        var path = Path.Combine(tmp.FullName, "vault.json"); inv.Equipped.Add("Ring", Rare); inv.History.Add(snap); inv.Save(path);
        var copy = Inventory.Read(path);
        Check(copy.Equipped["Ring"] == Rare && copy.History.Single().Total == snap.Total, "local persistence");
        var app = new Application(); var win = new MainWindow(new Profile(Log: path, Pinned: "Demo", Options: new(League: league, Toggle: "U", Pass: "K")), null, null) { RefreshModels = false, PersistBounds = false, Startup = new NoopStartupRegistration(), ShowActivated = false, ShowInTaskbar = false, Left = -4000 };
        win.Show();
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        void Invoke(string method, params object[] args) => typeof(MainWindow).GetMethod(method, flags).Invoke(win, args);
        void Set(string field, object value) => typeof(MainWindow).GetField(field, flags).SetValue(win, value);
        object Read(string field) => typeof(MainWindow).GetField(field, flags).GetValue(win);
        T Control<T>(string name) => (T)win.FindName(name);
        void Click(string name) => Control<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Wait(Func<bool> predicate)
        {
            var limit = DateTime.UtcNow.AddSeconds(24);
            do { win.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle); Thread.Sleep(25); } while (!predicate() && DateTime.UtcNow < limit);
            if (!predicate()) throw new Exception("Timeout");
        }
        void Render(string name)
        {
            win.UpdateLayout(); var bmp = new RenderTargetBitmap((int)win.ActualWidth, (int)win.ActualHeight, 96, 96, PixelFormats.Pbgra32); bmp.Render(win);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp)); using var stream = File.Create("obj/" + name + ".png"); png.Save(stream);
        }
        Invoke("SetItem", Rare); Set("gearPath", path); Set("gearStore", new Inventory()); Click("ToolsButton"); Click("SaveA");
        Invoke("SetItem", Simple); Invoke("DrawItems");
        Wait(() => Control<TextBlock>("RollStatus").Text.StartsWith("Game"));
        Check(Control<TextBlock>("RollStatus").Visibility == Visibility.Visible, "modifier status visible");
        Check((string)Read("comparison") == Rare && Control<TextBlock>("Delta").Text.Contains("+38"), "automatic equipped comparison");
        Render("compare3"); Click("Tab1"); Render("craft3");
        Click("Tab2"); Wait(() => Control<ComboBox>("TradeLeague").SelectedValue != null);
        var temp = Path.Combine(tmp.FullName, "test.json"); Set("vaultPath", temp); Set("vault", new Inventory());
        Control<TextBox>("Asks").Text = "7 ex, 9 ex, 10 ex, 12 ex, 20 ex"; Click("EstimateButton");
        Check(Control<TextBlock>("EstimateLabel").Text.Contains("10 exalted"), "rare estimate panel");
        Render("trade3");
        var rows = Control<StackPanel>("TradeRows");
        ((DockPanel)rows.Children[0]).Children.OfType<CheckBox>().Single().IsChecked = false;
        ((TextBox)((DockPanel)rows.Children[1]).Children[0]).Text = "17";
        Control<TextBox>("MaxPrice").Text = "20";
        var url = (string)typeof(MainWindow).GetMethod("SearchUrl", flags).Invoke(win, []);
        var decoded = Uri.UnescapeDataString(url);
        Check(!decoded.Contains("3299347043") && decoded.Contains("3372524247") && decoded.Contains("\"min\":17") && decoded.Contains("\"max\":20"), "applied UI trade controls");
        Click("Tab3");
        Control<TextBox>("StackInput").Text = "12 Exalted Orb\n2 Divine Orb"; Click("AddStacks"); Click("AddStash");
        Wait(() => ((Inventory)Read("vault")).Stash.Count == 3); Click("SnapshotButton");
        Wait(() => ((Inventory)Read("vault")).History.Count > 0);
        Check(Inventory.Read(temp).History[0].Total > 2, "saved live snapshot"); Render("stash3");
        var stored = Inventory.Read(temp); Check(stored.History[0].Values.Count == 3, "snapshot per-item totals");
        Click("SnapshotButton"); Wait(() => ((Inventory)Read("vault")).History.Count == 2);
        Check(Inventory.Read(temp).History.Count == 2, "repeat snapshot persistence");
        app.Shutdown();
        try { Directory.Delete(tmp.FullName, true); } catch { }
    }
}

