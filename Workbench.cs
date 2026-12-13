using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Ember;

public partial class MainWindow
{
    Inventory gearStore = new(), vault = new();
    string gearPath = "", vaultPath = "", loadedCharacter = "\0", loadedLeague = "\0";
    string currentLeague => loadedLeague == profile.Prefs.League ? TradeLeague.SelectedValue as string ?? profile.Prefs.League : profile.Prefs.League;
    string? savedSlot;
    bool gearReady, stashReady;
    Gear? candidate;
    int renderNumber;
    string tradeItem = "\0";
    readonly List<(CheckBox check, TextBox min, TradeStat stat)> selectedStats = [];
    static TextBlock Line(string text, bool accent = false) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = accent ? Brushes.BurlyWood : Brushes.LightGray, FontSize = 13, Margin = new Thickness(0, 3, 0, 4) };
    static Button ActionButton(string label, Action callback)
    {
        var btn = new Button { Content = label, Padding = new Thickness(9, 5, 9, 5), FontSize = 12, Margin = new Thickness(3, 2, 0, 2) };
        btn.Click += (_, _) => callback(); return btn;
    }
    void EnsureGear()
    {
        if (loadedCharacter == active) return;
        loadedCharacter = active;
        gearPath = Inventory.Location(active, "@equipped");
        try { gearStore = Inventory.Read(gearPath); gearReady = true; }
        catch { gearReady = false; gearStore = new(); Warn("Cannot read saved equipment. Existing data was left intact."); }
    }
    bool Commit(Inventory state, string path)
    {
        try { state.Save(path); return true; } catch { Warn("Could not save changes to local storage."); return false; }
    }
    void AutoCompare(string raw)
    {
        EnsureGear(); savedSlot = null; comparison = "";
        if (raw == "") return;
        var slot = Gear.Read(raw).Slot;
        if (slot == "") return;
        foreach (var key in slot == "Ring" ? new[] { "Ring", "Ring 2" } : new[] { slot })
        {
            if (gearStore.Equipped.TryGetValue(key, out var equipped) && equipped != raw)
            {
                savedSlot = key; comparison = equipped; return;
            }
        }
    }
    void SaveSlot(object sender, RoutedEventArgs e)
    {
        if (candidate == null || !gearReady) return;
        var slot = sender == SaveRing ? "Ring 2" : candidate.Slot;
        if (slot == "") return;
        gearStore.Equipped[slot] = item;
        if (!Commit(gearStore, gearPath)) { loadedCharacter = "\0"; EnsureGear(); }
        AutoCompare(item); DrawItems();
    }
    void DrawSlots()
    {
        EquippedList.Children.Clear();
        SlotInfo.Text = (active == "" ? "Default" : active) + " · Save an equipped item once. New items automatically compare with the matching saved slot. Update it after changing gear.";
        SaveA.IsEnabled = gearReady && candidate?.Slot.Length > 0;
        SaveRing.IsEnabled = gearReady && candidate?.Slot == "Ring";
        foreach (var pair in gearStore.Equipped.OrderBy(p => p.Key))
        {
            var row = new DockPanel();
            var forget = ActionButton("×", () =>
            {
                gearStore.Equipped.Remove(pair.Key);
                if (!Commit(gearStore, gearPath)) { loadedCharacter = "\0"; EnsureGear(); }
                if (savedSlot == pair.Key) AutoCompare(item); DrawItems();
            });
            forget.ToolTip = "Forget this equipped item"; DockPanel.SetDock(forget, Dock.Right); row.Children.Add(forget);
            var use = ActionButton("Use B", () => { comparison = pair.Value; savedSlot = pair.Key; DrawItems(); });
            use.IsEnabled = item != ""; DockPanel.SetDock(use, Dock.Right); row.Children.Add(use);
            row.Children.Add(Line(pair.Key + " · " + Context.ItemTitle(pair.Value), pair.Key == savedSlot)); EquippedList.Children.Add(row);
        }
    }
    void ToolTab(object sender, RoutedEventArgs e) => SelectPage(int.Parse((string)((Button)sender).Tag));
    void SelectPage(int index)
    {
        var pages = new[] { ComparePage, CraftPage, TradePage, StashPage };
        var tabs = new[] { Tab0, Tab1, Tab2, Tab3 };
        for (int i = 0; i < pages.Length; i++)
        {
            pages[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
            tabs[i].Foreground = i == index ? Brushes.BurlyWood : Brushes.LightGray;
            tabs[i].Background = new SolidColorBrush(i == index ? Color.FromRgb(53, 43, 33) : Color.FromRgb(28, 33, 39));
        }
        ToolScroll.ScrollToHome();
        if (index >= 2) LoadLeagues();
        if (index == 3) DrawStash();
    }
    async void LoadLeagues()
    {
        if (TradeLeague.Items.Count != 0 && loadedLeague == profile.Prefs.League) return;
        stashReady = false;
        loadedLeague = profile.Prefs.League;
        var preferred = loadedLeague;
        try
        {
            var leagues = await knowledge.Leagues();
            if (loadedLeague != preferred) return;
            if (preferred != "" && !leagues.Contains(preferred)) leagues = [preferred, .. leagues];
            TradeLeague.ItemsSource = leagues.Select(l => new Option(l, l));
            TradeLeague.SelectedValue = preferred == "" ? leagues[0] : preferred;
        }
        catch
        {
            TradeLeague.ItemsSource = new[] { new Option(preferred == "" ? "Standard" : preferred, preferred == "" ? "Standard" : preferred) };
            TradeLeague.SelectedIndex = 0; Warn("Could not load leagues. Check your selection before trading.");
            loadedLeague = preferred;
        }
    }
    void TradeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TradeLeague.SelectedValue == null) return;
        Quote.Text = ""; Asks.Clear(); ManualValue.Clear(); StackInput.Clear();
        vaultPath = Inventory.Location("@stash", currentLeague);
        try { vault = Inventory.Read(vaultPath); stashReady = true; }
        catch { vault = new(); stashReady = false; Warn("Could not load this league’s stash. Changes disabled."); }
        DrawEstimate(); DrawStash();
    }
    void DrawEstimate()
    {
        EstimateLabel.Text = candidate != null && vault.Bands.TryGetValue(Inventory.Identity(candidate), out var band) ? band.Describe() : "";
    }
    void TradeForm()
    {
        if (tradeItem == item) return;
        tradeItem = item;
        Asks.Clear(); MaxPrice.Clear(); MinLevel.Clear(); ManualValue.Clear();
        TradeHeading.Text = candidate?.Title ?? "Find equipment";
        TypeFilter.Text = candidate?.Rarity is "Rare" or "Unique" or "Normal" ? candidate.Base : "";
        RarityFilter.ItemsSource = new[] { "Any", "Normal", "Magic", "Rare", "Unique" }.Select(x => new Option(x, x));
        RarityFilter.SelectedValue = candidate?.Rarity ?? "Any"; if (RarityFilter.SelectedIndex < 0) RarityFilter.SelectedIndex = 0;
        PriceUnit.ItemsSource = new[] { "exalted", "divine", "chaos" }.Select(x => new Option(x, x)); PriceUnit.SelectedIndex = 0;
        selectedStats.Clear(); TradeRows.Children.Clear();
        if (candidate != null) foreach (var stat in Trade.Stats(candidate).DistinctBy(s => s.Id))
        {
            var check = new CheckBox { Content = stat.Label, IsChecked = true, Foreground = Brushes.WhiteSmoke, VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
            var value = new TextBox { Width = 72, Text = stat.Minimum.ToString(CultureInfo.InvariantCulture), Margin = new Thickness(0, 2, 0, 2), Padding = new Thickness(5), MaxLength = 8 };
            var row = new DockPanel(); DockPanel.SetDock(value, Dock.Right); row.Children.Add(value); row.Children.Add(check);
            TradeRows.Children.Add(row); selectedStats.Add((check, value, stat));
        }
        if (selectedStats.Count == 0) TradeRows.Children.Add(Line("No supported explicit stat filters. Use the base, rarity and price controls above."));
        else TradeRows.Children.Add(Line("Defaults to 80% of supported rolls. Uncheck to broaden your search."));
        DrawEstimate();
    }
    static decimal Amount(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        if (!decimal.TryParse(text.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) || amount > 100000000) throw new ArgumentException("Use a non-negative number, e.g. 12.5.");
        return amount;
    }
    string SearchUrl()
    {
        var stats = selectedStats.Where(s => s.check.IsChecked == true).Select(s => s.stat with { Minimum = Amount(s.min.Text) });
        var level = Amount(MinLevel.Text);
        if (level > 100 || level != Math.Truncate(level)) throw new ArgumentException("Item level must be a whole number from 0 to 100.");
        return Trade.Link(currentLeague, TypeFilter.Text, (string)RarityFilter.SelectedValue, Online.IsChecked == true, (int)level, Amount(MaxPrice.Text), (string)PriceUnit.SelectedValue, stats, candidate?.Rarity == "Unique" ? candidate.Title : "");
    }
    void OpenTrade(object sender, RoutedEventArgs e)
    {
        try { Warn(); System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(SearchUrl()) { UseShellExecute = true }); }
        catch (ArgumentException ex) { Warn(ex.Message); }
        catch { Warn("Could not open trade in your browser."); }
    }
    async void EstimateRare(object sender, RoutedEventArgs e)
    {
        var league = currentLeague; var original = item;
        try
        {
            Warn(); string unit = (string)PriceUnit.SelectedValue;
            var raw = Asks.Text;
            bool blocks = raw.TrimStart().StartsWith("Item Class");
            var prices = Trade.Parse(raw, unit);
            var table = prices.Any(p => p.Unit != unit) ? await knowledge.Table(league, "Currency") : new();
            if (league != currentLeague || original != item || Asks.Text != raw || unit != PriceUnit.SelectedValue as string) return;
            var skipped = 0;
            if (blocks)
            {
                var thresholds = selectedStats.Where(s => s.check.IsChecked == true).Select(s => s.stat with { Minimum = Amount(s.min.Text) }).ToArray();
                (prices, skipped) = Trade.ListingPrices(raw, unit, TypeFilter.Text.Trim(), (string)RarityFilter.SelectedValue, (int)Amount(MinLevel.Text), thresholds, Amount(MaxPrice.Text), table);
            }
            if (prices.Count < 3) throw new ArgumentException($"Matched {prices.Count} offers, skipped {skipped}. At least three matches are needed.");
            var band = Trade.Estimate(prices, unit, table);
            EstimateLabel.Text = band.Describe() + (blocks ? $" · {skipped} skipped" : "");
            if (candidate != null && stashReady) { vault.Bands[Inventory.Identity(candidate)] = band; Commit(vault, vaultPath); }
        }
        catch (ArgumentException ex) { Warn(ex.Message); }
        catch { Warn("Could not convert prices. Use one currency or retry."); }
    }
    void DrawStash()
    {
        StashTitle.Text = (currentLeague == "" ? "Loading league…" : currentLeague) + "  ·  Change league under Trade";
        AddStash.IsEnabled = stashReady && candidate != null; AddStacks.IsEnabled = stashReady; SnapshotButton.IsEnabled = stashReady && vault.Stash.Count > 0;
        AddStash.Content = candidate == null ? "Paste A under Compare first" : $"Add {candidate.Quantity} × {candidate.Title}";
        HoldingRows.Children.Clear(); Snapshots.Children.Clear();
        var last = vault.History.LastOrDefault();
        NetWorth.Text = last == null ? "No snapshot yet" : $"{last.Total:0.####} {last.Unit}";
        Coverage.Text = last == null ? "Track copied items and imported stacks in this league." : $"Last snapshot · {last.At:g} · {last.Missing} unpriced lines excluded" + (last.Contents.SequenceEqual(vault.Stash) ? "" : "\nInventory changed. Reprice to update.");
        int index = 0;
        foreach (var h in vault.Stash.ToArray())
        {
            var row = new DockPanel();
            void Change(int count)
            {
                int i = vault.Stash.IndexOf(h); if (i < 0) return;
                if (count <= 0) vault.Stash.RemoveAt(i); else vault.Stash[i] = h with { Count = count }; PersistVault();
            }
            foreach (var b in new[] { ActionButton("×", () => Change(0)), ActionButton("+", () => Change(Math.Min(100000000, h.Count + 1))), ActionButton("−", () => Change(h.Count - 1)) })
            {
                DockPanel.SetDock(b, Dock.Right); row.Children.Add(b);
            }
            var price = h.Manual != null ? $" · {h.Manual:0.####} div each" : h.Category == "Manual" ? " · unpriced" : "";
            if (last?.Values != null && index < last.Values.Count && index < last.Contents.Count && last.Contents[index] == h)
                price = last.Values[index] is decimal value ? $" · {value:0.####} div total" : " · unpriced";
            index++;
            row.Children.Add(Line($"{h.Count} × {h.Name}" + price));
            HoldingRows.Children.Add(row);
        }
        if (vault.History.Count > 1) { var change = vault.History[^1].Total - vault.History[^2].Total; Snapshots.Children.Add(Line($"Change since previous snapshot: {change:+0.####;-0.####;0} div", true)); }
        foreach (var snap in vault.History.AsEnumerable().Reverse().Take(30))
        {
            var line = Line($"{snap.At:g}   ·   {snap.Total:0.####} {snap.Unit}   ·   {snap.Missing} unpriced");
            line.ToolTip = string.Join("\n", snap.Contents.Select(h => $"{h.Count} × {h.Name}")); Snapshots.Children.Add(line);
        }
    }
    void PersistVault() { if (!Commit(vault, vaultPath)) stashReady = false; DrawStash(); }
    void BulkStacks(object sender, RoutedEventArgs e)
    {
        try
        {
            var additions = new List<Holding>();
            foreach (var line in StackInput.Text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                var m = Regex.Match(line, @"^(\d{1,7})\s+(?:[x×]\s+)?([^\d].{1,90})$");
                if (!m.Success || int.Parse(m.Groups[1].Value) == 0) throw new ArgumentException("Use one quantity and name per line, e.g. 5 Divine Orb.");
                additions.Add(new(m.Groups[2].Value, "Currency", int.Parse(m.Groups[1].Value)));
            }
            Warn(); var update = new Inventory { Stash = [.. vault.Stash] };
            foreach (var h in additions) update.Add(h); vault.Stash = update.Stash; StackInput.Clear(); PersistVault();
        }
        catch (ArgumentException ex) { Warn(ex.Message); }
        catch (OverflowException) { Warn("Quantity too large."); }
    }
    async void AddHolding(object sender, RoutedEventArgs e)
    {
        var g = candidate; var store = vault;
        if (g == null || !stashReady) return;
        try
        {
            Warn(); decimal? manual = string.IsNullOrWhiteSpace(ManualValue.Text) ? null : Amount(ManualValue.Text);
            if (manual == null && g.Rarity == "Rare" && store.Bands.TryGetValue(Inventory.Identity(g), out var band))
            {
                var rates = await knowledge.Table(currentLeague, "Currency");
                if (vault != store || item != g.Raw) return;
                if (rates.TryGetValue(char.ToUpperInvariant(band.Currency[0]) + band.Currency[1..] + " Orb", out var rate) && rate.Unit == "divine") manual = band.Median * rate.Value;
            }
            store.Add(Inventory.FromItem(g, manual)); ManualValue.Clear(); PersistVault();
        }
        catch (ArgumentException ex) { Warn(ex.Message); }
        catch { Warn("Could not add this item. Check the quantity or enter a manual value."); }
    }
    async void Reprice(object sender, RoutedEventArgs e)
    {
        var store = vault; var league = currentLeague; var rows = store.Stash.ToArray();
        SnapshotButton.IsEnabled = false;
        try
        {
            var tables = new Dictionary<string, Dictionary<string, QuoteValue>>();
            foreach (var category in rows.Where(h => h.Manual == null && h.Category != "Manual").Select(h => h.Category).Distinct())
            {
                tables[category] = await knowledge.Table(league, category);
            }
            if (store != vault || !rows.SequenceEqual(store.Stash)) { Warn("Stash changed. Reprice again."); return; }
            var snap = store.Value(tables, "divine");
            if (snap.Missing == rows.Length) { Warn("No prices matched. Check league and item names or add a manual value."); return; }
            Warn(); store.History.Add(snap); PersistVault();
        }
        catch { Warn("Market unavailable. The last snapshot is unchanged."); }
        finally { SnapshotButton.IsEnabled = stashReady && vault.Stash.Count > 0; }
    }
}
