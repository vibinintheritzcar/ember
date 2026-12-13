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
    static TextBlock Line(string text, bool accent = false) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = accent ? Palette.Text : Palette.Muted, FontWeight = accent ? FontWeights.SemiBold : FontWeights.Normal, Margin = new Thickness(0, 3, 0, 4) };
    static Button ActionButton(string label, Action callback)
    {
        var btn = Theme.Sized(new Button { Content = label, Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(3, 2, 0, 2) }, "SmallSize");
        btn.Click += (_, _) => callback(); return btn;
    }
    /// Destructive row action: a drawn trash icon alone, named for screen readers and in its tooltip.
    Button DangerButton(string label, Action callback)
    {
        var btn = new Button { Content = new Icon("trash", 15), Style = (Style)FindResource("Danger"), Padding = new Thickness(7, 5, 7, 5), Margin = new Thickness(12, 2, 0, 2), ToolTip = label, VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(btn, label);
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
            var forget = DangerButton("Forget", () =>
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
    void SelectPage(int index)
    {
        var pages = new[] { ComparePage, CraftPage, TradePage, StashPage };
        var tabs = new[] { Tab0, Tab1, Tab2, Tab3 };
        for (int i = 0; i < pages.Length; i++)
        {
            pages[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
            tabs[i].Tag = i == index ? "on" : null;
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
        LeagueLine.Text = "League: " + currentLeague;
        try { vault = Inventory.Read(vaultPath); stashReady = true; }
        catch { vault = new(); stashReady = false; Warn("Could not load this league’s stash. Changes disabled."); }
        DrawEstimate(); DrawStash();
    }
    void DrawEstimate()
    {
        if (candidate != null && vault.Bands.TryGetValue(Inventory.Identity(candidate), out var band)) ShowBand(band);
        else EstimateLabel.Text = "";
        EstimateRow.Visibility = EstimateCard.Visibility = Shown(EstimateLabel.Text != "");
        TradePendingText.Text = EstimateLabel.Text != "" || candidate == null ? "" : candidate.Rarity == "Rare"
            ? "Not estimated yet. Search PoE 2 trade, then paste three or more comparable prices below."
            : "Not priced yet. Check poe.ninja, or paste comparable prices below.";
        TradePending.Visibility = Shown(TradePendingText.Text != "");
        QuoteCard.Visibility = Shown(Quote.Text != "");
    }
    void ShowBand(Band band, string suffix = "")
    {
        EstimateFigure.Text = $"{band.Median:0.##}";
        EstimateUnit.Text = band.Currency;
        EstimateLabel.Text = band.Describe() + suffix;
        EstimateRow.Visibility = EstimateCard.Visibility = Visibility.Visible;
        TradePendingText.Text = ""; TradePending.Visibility = Visibility.Collapsed;
    }
    void TradeForm()
    {
        if (tradeItem == item) return;
        tradeItem = item;
        LiveSection.Visibility = Visibility.Collapsed; LiveRows.Children.Clear();
        if (carried is { } next && next.raw == item) Dispatcher.BeginInvoke(() => { if (item == next.raw) ShowListings(next.result, true); });
        carried = null;
        Asks.Clear(); MaxPrice.Clear(); MinLevel.Clear(); ManualValue.Clear();
        TradeHeading.Text = candidate == null ? "" : $"{candidate.Title} · {candidate.Rarity} {(candidate.Title == candidate.Base ? "" : candidate.Base)}".Trim().ToUpperInvariant();
        TypeFilter.Text = candidate?.Rarity is "Rare" or "Unique" or "Normal" ? candidate.Base : "";
        RarityFilter.ItemsSource = new[] { "Any", "Normal", "Magic", "Rare", "Unique" }.Select(x => new Option(x, x));
        RarityFilter.SelectedValue = candidate?.Rarity ?? "Any"; if (RarityFilter.SelectedIndex < 0) RarityFilter.SelectedIndex = 0;
        PriceUnit.ItemsSource = new[] { "exalted", "divine", "chaos" }.Select(x => new Option(x, char.ToUpper(x[0]) + x[1..])); PriceUnit.SelectedIndex = 0;
        selectedStats.Clear(); TradeRows.Children.Clear();
        if (candidate != null && statIndex == null) LoadStatIndex();
        int marks = 0;
        if (candidate != null) foreach (var stat in Trade.Stats(candidate, statIndex).DistinctBy(s => s.Id))
        {
            var roll = candidate.Rolls.FirstOrDefault(r => Roll.Plain(r.Text) == stat.Label);
            var mark = roll == null ? null : Worth.Mark(candidate, roll);
            if (mark != null) { marks++; mark.Margin = new Thickness(0, 0, 10, 0); }
            var check = new CheckBox { Content = stat.Label, IsChecked = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 8, 3) };
            var value = new TextBox { Width = 72, Text = stat.Minimum.ToString(CultureInfo.InvariantCulture), Margin = new Thickness(0, 2, 0, 2), Padding = new Thickness(5), MaxLength = 8 };
            var row = new DockPanel(); DockPanel.SetDock(value, Dock.Right); row.Children.Add(value);
            if (mark != null) { DockPanel.SetDock(mark, Dock.Right); row.Children.Add(mark); }
            row.Children.Add(check);
            TradeRows.Children.Add(row); selectedStats.Add((check, value, stat));
        }
        if (selectedStats.Count == 0) TradeRows.Children.Add(Line("No supported explicit stat filters. Use the base, rarity and price controls above."));
        else TradeRows.Children.Add(Line("Defaults to 80% of each roll." + (marks > 0 ? " A triangle marks modifiers that usually drive the price on this slot; bright marks are top tier." : "") + " Uncheck to broaden your search."));
        DrawEstimate();
    }
    Dictionary<string, string>? statIndex;
    bool loadingIndex;
    /// The trade stat index arrives once (cached on disk); the form redraws with every modifier covered.
    async void LoadStatIndex()
    {
        if (loadingIndex) return; loadingIndex = true;
        try { statIndex = await Prices.Stats(); if (candidate != null) { tradeItem = "\0"; TradeForm(); } }
        catch { }
        finally { loadingIndex = false; }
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
    Dictionary<string, object> FormQuery()
    {
        var stats = selectedStats.Where(s => s.check.IsChecked == true).Select(s => s.stat with { Minimum = Amount(s.min.Text) });
        var level = Amount(MinLevel.Text);
        if (level > 100 || level != Math.Truncate(level)) throw new ArgumentException("Item level must be a whole number from 0 to 100.");
        return Trade.Query(TypeFilter.Text, (string)RarityFilter.SelectedValue, Online.IsChecked == true, (int)level, Amount(MaxPrice.Text), (string)PriceUnit.SelectedValue, stats, candidate?.Rarity == "Unique" ? candidate.Title : "");
    }
    /// Live listings for the Trade form's filters; the median becomes this item's saved estimate.
    async void CheckLive(object sender, RoutedEventArgs e)
    {
        var league = currentLeague; var original = item;
        try
        {
            Warn();
            if (league == "") throw new ArgumentException("Choose a league first.");
            var query = FormQuery();
            LiveButton.IsEnabled = false; LiveButton.Content = "Checking…";
            Dictionary<string, QuoteValue>? rates = null;
            try { rates = await knowledge.Table(league, "Currency"); } catch { }
            var result = await Prices.Run(league, query, rates, "Filters above");
            if (original != item || league != currentLeague) return;
            ShowListings(result); RememberPrice(item, league, result);
        }
        // Earlier results stay on screen; only the button says why it is waiting.
        catch (RateLimited ex) { Warn(ex.Message); Cooldown(LiveButton, ex.Seconds); }
        catch (ArgumentException ex) { Warn(ex.Message); }
        catch { Warn("Live listings are unavailable right now. Try again shortly."); }
        finally { if (!cooling.Contains(LiveButton)) { LiveButton.IsEnabled = true; LiveButton.Content = "Check live listings"; } }
    }
    /// Crafting bases: one base type at or above an item level, normal or magic, cheapest online first.
    async void FindBases(object sender, RoutedEventArgs e)
    {
        var league = currentLeague;
        try
        {
            Warn();
            if (league == "") throw new ArgumentException("Choose a league under Trade first.");
            var type = BaseType.Text.Trim();
            if (type == "") throw new ArgumentException("Enter a base type, for example Gold Ring.");
            var level = Amount(BaseLevel.Text);
            if (level > 100 || level != Math.Truncate(level)) throw new ArgumentException("Item level must be a whole number from 0 to 100.");
            var rarity = BaseRarity.SelectedValue as string ?? "Normal";
            var query = Trade.Query(type, rarity == "Either" ? "Any" : rarity, true, (int)level, 0, "exalted", []);
            if (rarity == "Either") query["filters"] = new Dictionary<string, object> { ["type_filters"] = new { filters = new { rarity = new { option = "nonunique" } } }, ["misc_filters"] = new { filters = new { ilvl = new { min = (int)level } } } };
            BaseButton.IsEnabled = false; BaseButton.Content = "Searching…";
            Dictionary<string, QuoteValue>? rates = null;
            try { rates = await knowledge.Table(league, "Currency"); } catch { }
            var result = await Prices.Run(league, query, rates, $"{rarity} {type}" + (level > 0 ? $" · item level {level}+" : ""));
            recentBases = (DateTime.Now, result.Basis, result);
            BaseRows.Children.Clear(); BaseBasis.Visibility = Visibility.Visible;
            BaseBasis.Text = result.Listings.Count == 0 ? "No online listings for this base. Check the spelling or lower the item level." : $"{result.Total} listed online · {result.Basis}" + (result.Band == null ? "" : $" · median {result.Band.Median:0.##} {result.Band.Currency}");
            foreach (var ask in result.Listings) BaseRows.Children.Add(ListingRow(ask));
        }
        catch (RateLimited ex) { Warn(ex.Message); Cooldown(BaseButton, ex.Seconds); }
        catch (ArgumentException ex) { Warn(ex.Message); }
        catch { Warn("Live listings are unavailable right now. Try again shortly."); }
        finally { if (!cooling.Contains(BaseButton)) { BaseButton.IsEnabled = true; BaseButton.Content = "Find bases"; } }
    }
    readonly HashSet<Button> cooling = [];
    /// While the trade site has us waiting, the button counts down instead of inviting another try.
    async void Cooldown(Button button, int seconds)
    {
        var label = button == LiveButton ? "Check live listings" : "Find bases";
        cooling.Add(button); button.IsEnabled = false;
        for (int left = Math.Max(1, seconds); left > 0; left--) { button.Content = $"Wait {left} s"; await Task.Delay(1000); }
        cooling.Remove(button); button.IsEnabled = true; button.Content = label;
    }
    void ShowListings(PriceResult result, bool fromCard = false)
    {
        LiveSection.Visibility = Visibility.Visible; LiveRows.Children.Clear();
        LiveBasis.Text = result.Listings.Count == 0 ? "No online listings match. Loosen the minimum rolls or the price cap." : (fromCard ? "From your price check, not the filters above · " : "") + $"{result.Total} listed online · cheapest {result.Listings.Count} shown · {result.Basis}";
        foreach (var ask in result.Listings) LiveRows.Children.Add(ListingRow(ask));
        if (result.Band != null)
        {
            ShowBand(result.Band, " · live listings");
            if (candidate != null && stashReady) { vault.Bands[Inventory.Identity(candidate)] = result.Band; Commit(vault, vaultPath); }
        }
    }
    /// One listing on glass: price, then what it is; every modifier in the tooltip.
    FrameworkElement ListingRow(Listing ask)
    {
        var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4), Background = Brushes.Transparent, ToolTip = string.Join("\n", new[] { ask.Title + (ask.Base != "" && ask.Base != ask.Title ? " · " + ask.Base : "") }.Concat(ask.Mods)) };
        var price = new TextBlock { Text = ask.Price, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(10, 0, 0, 0) };
        System.Windows.Documents.Typography.SetNumeralAlignment(price, FontNumeralAlignment.Tabular);
        DockPanel.SetDock(price, Dock.Right); row.Children.Add(price);
        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = ask.Title, TextTrimming = TextTrimming.CharacterEllipsis });
        var meta = new[] { ask.Indexed == DateTime.MinValue ? null : Theme.Ago(ask.Indexed), ask.Level > 0 ? "iLvl " + ask.Level : null, ask.Mods.Count > 0 ? ask.Mods.Count + (ask.Mods.Count == 1 ? " mod" : " mods") : null }.Where(x => x != null);
        text.Children.Add(Theme.Sized(new TextBlock { Text = string.Join(" · ", meta), Foreground = Palette.Muted, TextTrimming = TextTrimming.CharacterEllipsis }, "SmallSize"));
        row.Children.Add(text);
        return row;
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
            ShowBand(band, blocks ? $" · {skipped} skipped" : "");
            if (candidate != null && stashReady) { vault.Bands[Inventory.Identity(candidate)] = band; Commit(vault, vaultPath); }
        }
        catch (ArgumentException ex) { Warn(ex.Message); }
        catch { Warn("Could not convert prices. Use one currency or retry."); }
    }
    void DrawStash()
    {
        StashTitle.Text = (currentLeague == "" ? "League not loaded yet" : currentLeague) + " · Change it under Trade";
        AddStash.IsEnabled = stashReady && candidate != null; AddStacks.IsEnabled = stashReady; SnapshotButton.IsEnabled = stashReady && vault.Stash.Count > 0;
        AddStash.Content = candidate == null ? "Paste A under Compare first" : $"Add {candidate.Quantity} × {candidate.Title}";
        HoldingRows.Children.Clear(); Snapshots.Children.Clear(); HistoryHeading.Visibility = Shown(vault.History.Count > 0);
        var last = vault.History.LastOrDefault();
        NetWorth.Text = last == null ? "" : $"{last.Total:0.##}"; NetWorthUnit.Text = last?.Unit ?? "";
        NetWorthRow.Visibility = Shown(last != null);
        StashCaption.Margin = new Thickness(0, 4, 0, last == null ? 8 : 0);
        bool empty = candidate == null && vault.Stash.Count == 0;
        StashEmpty.Visibility = Shown(empty); AddGroup.Visibility = Shown(candidate != null);
        SnapshotButton.Visibility = Shown(vault.Stash.Count > 0 || last != null);
        Coverage.Text = last == null ? "No snapshot yet. Add items or stacks, then reprice." : $"Last snapshot {Theme.Ago(last.At)}" + (last.Missing > 0 ? $" · {last.Missing} unpriced {(last.Missing == 1 ? "line" : "lines")} excluded" : "") + (last.Contents.SequenceEqual(vault.Stash) ? "" : "\nInventory changed. Reprice to update.");
        int index = 0;
        foreach (var h in vault.Stash.ToArray())
        {
            var row = new DockPanel();
            void Change(int count)
            {
                int i = vault.Stash.IndexOf(h); if (i < 0) return;
                if (count <= 0) vault.Stash.RemoveAt(i); else vault.Stash[i] = h with { Count = count }; PersistVault();
            }
            row.Margin = new Thickness(0, 4, 0, 4);
            var minus = ActionButton("", () => Change(h.Count - 1)); var plus = ActionButton("", () => Change(Math.Min(100000000, h.Count + 1)));
            minus.Content = new Icon("minus", 14); plus.Content = new Icon("plus", 14);
            foreach (var b in new[] { minus, plus }) { b.Width = 30; b.Padding = new Thickness(0, 5, 0, 5); b.ToolTip = b == plus ? "One more" : "One fewer"; System.Windows.Automation.AutomationProperties.SetName(b, (b == plus ? "One more " : "One fewer ") + h.Name); }
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            buttons.Children.Add(minus); buttons.Children.Add(plus); buttons.Children.Add(DangerButton("Remove " + h.Name, () => Change(0)));
            DockPanel.SetDock(buttons, Dock.Right); row.Children.Add(buttons);
            var price = h.Manual != null ? $"{h.Manual:0.##} div each" : h.Category == "Manual" ? "unpriced" : "";
            if (last?.Values != null && index < last.Values.Count && index < last.Contents.Count && last.Contents[index] == h)
                price = last.Values[index] is decimal value ? $"{value:0.##} div total" : "unpriced";
            index++;
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = $"{h.Count} × {h.Name}", TextWrapping = TextWrapping.Wrap, Foreground = Palette.Text });
            if (price != "") text.Children.Add(Theme.Sized(new TextBlock { Text = price, Foreground = Palette.Muted }, "SmallSize"));
            row.Children.Add(text);
            HoldingRows.Children.Add(row);
        }
        if (vault.History.Count > 1) { var change = vault.History[^1].Total - vault.History[^2].Total; Snapshots.Children.Add(Line($"Change since previous snapshot: {change:+0.####;-0.####;0} div", true)); }
        foreach (var snap in vault.History.AsEnumerable().Reverse().Take(30))
        {
            var line = Line($"{Theme.Stamp(snap.At)} · {snap.Total:0.##} {snap.Unit}" + (snap.Missing > 0 ? $" · {snap.Missing} unpriced" : ""));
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
