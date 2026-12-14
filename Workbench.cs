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
        try { gearStore = Inventory.Read(gearPath); gearReady = true; if (Inventory.LastNotice != "") Warn(Inventory.LastNotice); }
        catch { gearReady = false; gearStore = new(); Warn("Cannot read saved equipment. Existing data was left intact."); }
        gearStore.AtlasDone ??= [];
        gearStore.CampaignDone ??= [];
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
                savedSlot = key; comparison = equipped; RecordCompareEvaluation(raw, equipped); return;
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
            var use = ActionButton("Use B", () => { comparison = pair.Value; savedSlot = pair.Key; RecordCompareEvaluation(item, pair.Value); DrawItems(); });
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
        leagueRates = null; deliriumRates = null; ratesLeague = ""; deliriumLeague = ""; selectedRate = ""; itemQuote = null;
        omenPrices = null; essencePrices = null; omenLeague = "";
        runePrices = null; soulCorePrices = null; runeLeague = "";
        RateRows.Children.Clear(); RateHistory.Children.Clear(); RateHistory.Visibility = Visibility.Collapsed;
        LiveRows.Children.Clear(); LiveSection.Visibility = Visibility.Collapsed;
        BaseRows.Children.Clear(); BaseBasis.Text = ""; BaseBasis.Visibility = Visibility.Collapsed;
        QuoteCard.Visibility = Visibility.Collapsed;
        vaultPath = Inventory.Location("@stash", currentLeague);
        LeagueLine.Text = currentLeague;
        try { vault = Inventory.Read(vaultPath); stashReady = true; if (Inventory.LastNotice != "") Warn(Inventory.LastNotice); }
        catch { vault = new(); stashReady = false; Warn("Could not load this league’s stash. Changes disabled."); }
        DrawEstimate(); DrawStash(); DrawSavedSearches();
        if (RatesExpander.IsExpanded) EnsureRates();
        else UpdateSplit(fetchIfMissing: false);
        if (OmensExpander.IsExpanded) EnsureOmenPrices();
        if (RunesExpander.IsExpanded) EnsureRunePrices();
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
        DrawPriceHistory();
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
        RatesExpander.IsExpanded = candidate == null;
        if (RatesExpander.IsExpanded && currentLeague != "") EnsureRates();
        if (carried is { } next && next.raw == item) Dispatcher.BeginInvoke(() => { if (item == next.raw) ShowListings(next.result, true); });
        carried = null;
        Asks.Clear(); MaxPrice.Clear(); MinLevel.Clear(); ManualValue.Clear();
        TradeHeading.Text = candidate == null ? "" : $"{candidate.Title} · {candidate.Rarity} {(candidate.Title == candidate.Base ? "" : candidate.Base)}".Trim();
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
        if (candidate != null) foreach (var pstat in Trade.PseudoStats(candidate))
        {
            var check = new CheckBox { Content = pstat.Label, IsChecked = false, Foreground = Palette.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 8, 3) };
            var value = new TextBox { Width = 72, Text = pstat.Minimum.ToString(CultureInfo.InvariantCulture), Margin = new Thickness(0, 2, 0, 2), Padding = new Thickness(5), MaxLength = 8 };
            var row = new DockPanel(); DockPanel.SetDock(value, Dock.Right); row.Children.Add(value);
            row.Children.Add(check);
            TradeRows.Children.Add(row); selectedStats.Add((check, value, pstat));
        }
        if (selectedStats.Count == 0) TradeRows.Children.Add(Line("No supported explicit stat filters. Use the base, rarity and price controls above."));
        else TradeRows.Children.Add(Line("Defaults to 80% of each roll." + (marks > 0 ? " A triangle marks modifiers that usually drive the price on this slot; bright marks are top tier." : "") + " Uncheck to broaden your search."));
        DrawEstimate(); DrawSavedSearches();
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
            if (candidate != null && stashReady) { vault.RecordBand(Inventory.Identity(candidate), result.Band); Commit(vault, vaultPath); }
            DrawPriceHistory();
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
            if (candidate != null && stashReady) { vault.RecordBand(Inventory.Identity(candidate), band); Commit(vault, vaultPath); }
            DrawPriceHistory();
        }
        catch (ArgumentException ex) { Warn(ex.Message); }
        catch { Warn("Could not convert prices. Use one currency or retry."); }
    }
    void DrawStash()
    {
        StashTitle.Text = (currentLeague == "" ? "League not loaded yet" : currentLeague) + " · Change it under Trade";
        AddStash.IsEnabled = stashReady && candidate != null; AddStacks.IsEnabled = stashReady; SnapshotButton.IsEnabled = stashReady && vault.Stash.Count > 0;
        AddStash.Content = candidate == null ? "Paste A under Compare first" : $"Add {candidate.Quantity} × {candidate.Title}";
        ManualValueHint.Visibility = Shown(ManualValue.Text == "");
        HoldingRows.Children.Clear(); Snapshots.Children.Clear(); HistoryHeading.Visibility = Shown(vault.History.Count > 0);
        var last = vault.History.LastOrDefault();
        NetWorth.Text = last == null ? "" : $"{last.Total:0.##}"; NetWorthUnit.Text = last?.Unit ?? "";
        NetWorthRow.Visibility = Shown(last != null);
        StashSparkline.Children.Clear();
        if (vault.History.Count >= 2 && last != null)
        {
            var prev = vault.History[^2];
            var pts = vault.History.TakeLast(12).Select(s => (double?)s.Total).ToArray();
            decimal pct = prev.Total > 0 ? Math.Round((last.Total - prev.Total) / prev.Total * 100m, 1) : 0m;
            var spark = Theme.Sparkline(pts, pct < 0, false, 48, 16);
            spark.Margin = new Thickness(0, 0, 8, 0);
            spark.SetResourceReference(VisibilityProperty, "RoomyVis");
            StashSparkline.Children.Add(spark);
            StashSparkline.Children.Add(Theme.Trend(pct));
        }
        StashCaption.Margin = new Thickness(0, 0, 0, last == null ? 6 : 2);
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

    Dictionary<string, QuoteValue>? leagueRates;
    string ratesLeague = "", selectedRate = "", splitResultText = "";
    bool loadingRates;
    (string raw, string league, QuoteValue quote)? itemQuote;

    async void EnsureRates()
    {
        var league = currentLeague;
        if (league == "") { RatesStatus.Text = "Choose a league above to load exchange rates."; return; }
        if (leagueRates != null && ratesLeague == league) { DrawRates(); return; }
        if (loadingRates) return;
        loadingRates = true;
        RatesStatus.Text = $"Loading {league} exchange rates…";
        RateRows.Children.Clear(); RateHistory.Children.Clear(); RateHistory.Visibility = Visibility.Collapsed;
        try
        {
            var table = await knowledge.Table(league, "Currency");
            if (league != currentLeague) return;
            leagueRates = table; ratesLeague = league;
            DrawRates();
        }
        catch
        {
            if (league == currentLeague)
            {
                RatesStatus.Text = "Exchange rates unavailable right now. Re-open to retry.";
                UpdateSplit(fetchIfMissing: false);
            }
        }
        finally { loadingRates = false; }
    }
    void FilterRates(object sender, TextChangedEventArgs e)
    {
        RateSearchHint.Visibility = Shown(RateSearch.Text == "");
        DrawRates();
    }
    void DrawRates()
    {
        RateRows.Children.Clear();
        if (leagueRates == null || leagueRates.Count == 0)
        {
            if (!loadingRates) RatesStatus.Text = currentLeague == "" ? "Choose a league above to load exchange rates." : "No exchange rates available for this league.";
            UpdateSplit(fetchIfMissing: false);
            return;
        }
        var filter = RateSearch.Text.Trim();
        var ex = leagueRates.TryGetValue("Exalted Orb", out var exQ) && exQ.Value > 0 ? exQ.Value : 0m;
        var items = leagueRates
            .Where(p => filter == "" || p.Key.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p => p.Value.Volume)
            .ThenByDescending(p => p.Value.Value)
            .Take(filter == "" ? 10 : 20)
            .ToList();
        RatesStatus.Text = items.Count == 0
            ? $"No currencies match \"{filter}\"."
            : $"poe.ninja · {ratesLeague} · {leagueRates.Count} currencies · click a row for daily history";
        foreach (var (name, q) in items)
        {
            bool active = name.Equals(selectedRate, StringComparison.OrdinalIgnoreCase);
            var row = new DockPanel { Background = Brushes.Transparent, Margin = new Thickness(0, 1, 0, 1) };
            string rateText = FormatRate(q.Value, ex, name);
            var rate = Theme.Sized(new TextBlock { Text = rateText, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right, MinWidth = 66, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) }, "SmallSize");
            System.Windows.Documents.Typography.SetNumeralAlignment(rate, FontNumeralAlignment.Tabular);
            DockPanel.SetDock(rate, Dock.Right); row.Children.Add(rate);
            if (q.Change is decimal ch)
            {
                var trendBox = new Border { Width = 56, Margin = new Thickness(6, 0, 0, 0), Child = Theme.Trend(ch) };
                DockPanel.SetDock(trendBox, Dock.Right); row.Children.Add(trendBox);
                var spark = Theme.Sparkline(q.Sparkline, ch < 0, false, 40, 14);
                spark.Margin = new Thickness(6, 0, 0, 0);
                spark.SetResourceReference(VisibilityProperty, "RoomyVis");
                DockPanel.SetDock(spark, Dock.Right); row.Children.Add(spark);
            }
            var label = Theme.Sized(new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center }, "BodySize");
            row.Children.Add(label);
            var btn = new Button
            {
                Content = row,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = active ? Palette.AmberTint : Brushes.Transparent,
                BorderBrush = active ? Palette.Amber : Palette.Seam,
                BorderThickness = active ? new Thickness(3, 0, 0, 0) : new Thickness(0, 0, 0, 1),
                Padding = new Thickness(active ? 5 : 2, 5, 2, 5),
                Margin = new Thickness(0)
            };
            btn.Click += (_, _) => SelectRate(name, q);
            RateRows.Children.Add(btn);
        }
        UpdateSplit(fetchIfMissing: false);
    }
    void UpdateSplit(bool fetchIfMissing = true)
    {
        if (SplitInput == null) return;
        SplitInputHint.Visibility = Shown(SplitInput.Text == "");
        if (leagueRates == null)
        {
            splitResultText = "";
            SplitResult.Text = "";
            SplitMeta.Foreground = Palette.Muted;
            CopySplitButton.IsEnabled = false;
            if (currentLeague != "")
            {
                SplitMeta.Text = "Loading league rates…";
                if (fetchIfMissing && !loadingRates) EnsureRates();
            }
            else
            {
                SplitMeta.Text = "Choose a league above to load exchange rates.";
            }
            return;
        }
        var exInDiv = leagueRates.TryGetValue("Exalted Orb", out var exQ) && exQ.Value > 0 ? exQ.Value : 0m;
        var divInDiv = leagueRates.TryGetValue("Divine Orb", out var divQ) && divQ.Value > 0 ? divQ.Value : 1m;
        var exPerDivine = exInDiv > 0 ? divInDiv / exInDiv : 0m;
        if (exPerDivine <= 0)
        {
            splitResultText = "";
            SplitResult.Text = "";
            SplitMeta.Text = "Live Exalted/Divine rate is unavailable.";
            SplitMeta.Foreground = Palette.Muted;
            CopySplitButton.IsEnabled = false;
            return;
        }
        if (string.IsNullOrWhiteSpace(SplitInput.Text))
        {
            splitResultText = "";
            SplitResult.Text = "";
            SplitMeta.Text = string.Create(CultureInfo.InvariantCulture, $"1 div = {exPerDivine:0.#} ex");
            SplitMeta.Foreground = Palette.Muted;
            CopySplitButton.IsEnabled = false;
            return;
        }
        try
        {
            var split = Trade.SplitCurrency(SplitInput.Text, exPerDivine);
            splitResultText = split.SplitText;
            SplitResult.Text = split.SplitText;
            SplitMeta.Text = split.EquivalentText;
            SplitMeta.Foreground = Palette.Muted;
            CopySplitButton.IsEnabled = true;
        }
        catch (ArgumentException ex)
        {
            splitResultText = "";
            SplitResult.Text = "";
            SplitMeta.Text = ex.Message;
            SplitMeta.Foreground = Palette.Muted;
            CopySplitButton.IsEnabled = false;
        }
    }
    void CopySplit(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(splitResultText)) return;
        try
        {
            Clipboard.SetText(splitResultText);
            CopySplitButton.Content = "✓";
            Dispatcher.BeginInvoke(async () => { await Task.Delay(1200); CopySplitButton.Content = "Copy"; });
        }
        catch { Warn("Could not copy to clipboard."); }
    }
    static string FormatRate(decimal divines, decimal exaltedInDivine, string currencyName = "")
    {
        if (currencyName.Equals("Divine Orb", StringComparison.OrdinalIgnoreCase) && exaltedInDivine > 0)
            return (1m / exaltedInDivine).ToString("0.#", CultureInfo.InvariantCulture) + " ex";
        if (currencyName.Equals("Exalted Orb", StringComparison.OrdinalIgnoreCase) || divines >= 1 || exaltedInDivine <= 0)
            return divines.ToString(divines < 0.1m ? "0.####" : divines < 10 ? "0.##" : "0.#", CultureInfo.InvariantCulture) + " div";
        var ex = divines / exaltedInDivine;
        return ex.ToString(ex < 10 ? "0.##" : "0.#", CultureInfo.InvariantCulture) + " ex";
    }
    async void SelectRate(string name, QuoteValue quote)
    {
        if (selectedRate.Equals(name, StringComparison.OrdinalIgnoreCase))
        {
            selectedRate = ""; RateHistory.Visibility = Visibility.Collapsed; RateHistory.Children.Clear(); DrawRates(); return;
        }
        selectedRate = name; DrawRates();
        RateHistory.Visibility = Visibility.Visible; RateHistory.Children.Clear();
        if (string.IsNullOrEmpty(quote.DetailsId))
        {
            RateHistory.Children.Add(new TextBlock { Text = $"No daily history available for {name}.", Style = (Style)FindResource("Hint") });
            return;
        }
        var league = currentLeague;
        RateHistory.Children.Add(new TextBlock { Text = $"Loading {name} daily history…", Style = (Style)FindResource("Hint") });
        try
        {
            var points = await knowledge.CurrencyHistory(league, quote.DetailsId);
            if (league != currentLeague || !selectedRate.Equals(name, StringComparison.OrdinalIgnoreCase)) return;
            RateHistory.Children.Clear();
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            if (quote.Change is decimal ch)
            {
                var trend = Theme.Trend(ch); DockPanel.SetDock(trend, Dock.Right); head.Children.Add(trend);
            }
            head.Children.Add(Theme.Sized(new TextBlock { Text = $"{name} · daily history", FontWeight = FontWeights.SemiBold }, "SmallSize"));
            RateHistory.Children.Add(head);
            if (points.Count == 0)
            {
                RateHistory.Children.Add(new TextBlock { Text = "No daily history points recorded yet.", Style = (Style)FindResource("Hint") });
                return;
            }
            var ex = leagueRates != null && leagueRates.TryGetValue("Exalted Orb", out var exQ) && exQ.Value > 0 ? exQ.Value : 0m;
            foreach (var pt in points.AsEnumerable().Reverse().Take(7))
            {
                var r = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                var val = Theme.Sized(new TextBlock { Text = FormatRate(pt.Rate, ex, name), FontWeight = FontWeights.Medium, TextAlignment = TextAlignment.Right }, "SmallSize");
                System.Windows.Documents.Typography.SetNumeralAlignment(val, FontNumeralAlignment.Tabular);
                DockPanel.SetDock(val, Dock.Right); r.Children.Add(val);
                var meta = pt.Timestamp == DateTime.MinValue ? "" : pt.Timestamp.ToString("MMM d", CultureInfo.CurrentCulture);
                if (pt.Volume > 0) meta += $" · vol {pt.Volume:0.#} div";
                r.Children.Add(Theme.Sized(new TextBlock { Text = meta, Foreground = Palette.Muted }, "SmallSize"));
                RateHistory.Children.Add(r);
            }
        }
        catch
        {
            if (league == currentLeague && selectedRate.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                RateHistory.Children.Clear();
                RateHistory.Children.Add(new TextBlock { Text = $"Could not load daily history for {name}.", Style = (Style)FindResource("Hint") });
            }
        }
    }
    void DrawPriceHistory()
    {
        PriceHistoryRows.Children.Clear();
        var history = candidate != null && vault.PriceHistory.TryGetValue(Inventory.Identity(candidate), out var list) ? list : [];
        QuoteValue? q = itemQuote is { } iq && iq.raw == item && iq.league == currentLeague ? iq.quote : null;
        if (q == null && candidate is { Rarity: "Currency" or "Stackable Currency" } && leagueRates != null && leagueRates.TryGetValue(candidate.Title, out var cr)) q = cr;
        bool hasTrend = q?.Change != null;
        bool hasLocal = history.Count > 0;
        PriceHistorySection.Visibility = Shown(hasTrend || hasLocal);
        if (!hasTrend && !hasLocal) return;
        PriceHistoryMeta.Text = hasTrend && hasLocal
            ? "7-day poe.ninja trend and your recorded checks"
            : hasTrend ? $"7-day trend on poe.ninja · {currentLeague}" : $"{history.Count} recorded {(history.Count == 1 ? "check" : "checks")} in {currentLeague}";
        if (hasTrend && q!.Change is decimal ch)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 6) };
            var trend = Theme.Trend(ch); DockPanel.SetDock(trend, Dock.Right); row.Children.Add(trend);
            var spark = Theme.Sparkline(q.Sparkline, ch < 0, false, 56, 16);
            spark.Margin = new Thickness(8, 0, 8, 0);
            DockPanel.SetDock(spark, Dock.Right); row.Children.Add(spark);
            row.Children.Add(Theme.Sized(new TextBlock { Text = "7-day movement", Foreground = Palette.Muted, VerticalAlignment = VerticalAlignment.Center }, "SmallSize"));
            PriceHistoryRows.Children.Add(row);
        }
        for (int i = history.Count - 1; i >= Math.Max(0, history.Count - 8); i--)
        {
            var b = history[i];
            var prev = i > 0 ? history[i - 1] : null;
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            var price = Theme.Sized(new TextBlock { Text = $"{b.Median:0.##} {b.Currency}", FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right }, "SmallSize");
            System.Windows.Documents.Typography.SetNumeralAlignment(price, FontNumeralAlignment.Tabular);
            DockPanel.SetDock(price, Dock.Right); row.Children.Add(price);
            if (prev != null && prev.Currency == b.Currency && prev.Median > 0 && prev.Median != b.Median)
            {
                var diffPct = Math.Round((b.Median - prev.Median) / prev.Median * 100m, 1);
                var delta = Theme.Trend(diffPct);
                delta.Margin = new Thickness(8, 0, 8, 0);
                DockPanel.SetDock(delta, Dock.Right); row.Children.Add(delta);
            }
            row.Children.Add(Theme.Sized(new TextBlock { Text = $"{Theme.Stamp(b.At)} · {b.Samples} asks", Foreground = Palette.Muted, TextTrimming = TextTrimming.CharacterEllipsis }, "SmallSize"));
            PriceHistoryRows.Children.Add(row);
        }
    }

    void DrawSavedSearches()
    {
        SavedSearchRows.Children.Clear();
        SavedSearchEmpty.Visibility = Shown(vault.Searches.Count == 0);
        foreach (var saved in vault.Searches.ToArray())
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var load = ActionButton("Load", () => ApplySavedSearch(saved, false));
            load.ToolTip = "Fill the Trade filters with this saved search";
            var run = ActionButton("Run", () => ApplySavedSearch(saved, true));
            run.ToolTip = "Load this saved search and check live listings";
            var del = DangerButton("Delete " + saved.Name, () =>
            {
                if (!stashReady) { Warn("Could not save changes to this league's store."); return; }
                vault.RemoveSearch(saved.Id);
                Commit(vault, vaultPath);
                DrawSavedSearches();
            });
            actions.Children.Add(load); actions.Children.Add(run); actions.Children.Add(del);
            DockPanel.SetDock(actions, Dock.Right); row.Children.Add(actions);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(Theme.Sized(new TextBlock { Text = saved.Name, FontWeight = FontWeights.Medium, TextTrimming = TextTrimming.CharacterEllipsis }, "BodySize"));
            text.Children.Add(Theme.Sized(new TextBlock { Text = saved.Summary(), Foreground = Palette.Muted, TextTrimming = TextTrimming.CharacterEllipsis }, "SmallSize"));
            row.Children.Add(text);
            SavedSearchRows.Children.Add(row);
        }
    }
    void SaveCurrentSearch(object sender, RoutedEventArgs e)
    {
        try
        {
            Warn();
            if (!stashReady || currentLeague == "") throw new ArgumentException("Choose a league first.");
            var level = Amount(MinLevel.Text);
            if (level > 100 || level != Math.Truncate(level)) throw new ArgumentException("Item level must be a whole number from 0 to 100.");
            var max = Amount(MaxPrice.Text);
            var stats = selectedStats.Where(s => s.check.IsChecked == true).Select(s => s.stat with { Minimum = Amount(s.min.Text) }).ToList();
            var rarity = RarityFilter.SelectedValue as string ?? "Any";
            var unit = PriceUnit.SelectedValue as string ?? "exalted";
            var baseType = TypeFilter.Text.Trim();
            var unique = rarity == "Unique" && candidate?.Rarity == "Unique" ? candidate.Title : "";
            var draft = new SavedSearch(Guid.NewGuid().ToString("N")[..8], "", baseType, rarity, (int)level, max, unit, Online.IsChecked == true, stats, unique, DateTime.Now);
            var name = SearchName.Text.Trim();
            if (name == "") name = draft.Summary();
            vault.SaveSearch(draft with { Name = name });
            Commit(vault, vaultPath);
            SearchName.Clear();
            DrawSavedSearches();
        }
        catch (ArgumentException ex) { Warn(ex.Message); }
    }
    void ApplySavedSearch(SavedSearch saved, bool run)
    {
        Warn();
        TypeFilter.Text = saved.BaseType;
        RarityFilter.SelectedValue = saved.Rarity; if (RarityFilter.SelectedIndex < 0) RarityFilter.SelectedIndex = 0;
        MinLevel.Text = saved.MinLevel > 0 ? saved.MinLevel.ToString(CultureInfo.InvariantCulture) : "";
        MaxPrice.Text = saved.MaxPrice > 0 ? saved.MaxPrice.ToString(CultureInfo.InvariantCulture) : "";
        PriceUnit.SelectedValue = saved.Unit; if (PriceUnit.SelectedIndex < 0) PriceUnit.SelectedIndex = 0;
        Online.IsChecked = saved.Online;
        selectedStats.Clear(); TradeRows.Children.Clear();
        foreach (var stat in saved.Stats)
        {
            var check = new CheckBox { Content = stat.Label, IsChecked = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 8, 3) };
            var value = new TextBox { Width = 72, Text = stat.Minimum.ToString(CultureInfo.InvariantCulture), Margin = new Thickness(0, 2, 0, 2), Padding = new Thickness(5), MaxLength = 8 };
            var row = new DockPanel(); DockPanel.SetDock(value, Dock.Right); row.Children.Add(value);
            row.Children.Add(check);
            TradeRows.Children.Add(row); selectedStats.Add((check, value, stat));
        }
        if (selectedStats.Count == 0) TradeRows.Children.Add(Line("No explicit stat filters in this saved search. Use the base, rarity and price controls above."));
        if (run) CheckLive(LiveButton, new RoutedEventArgs());
    }

    readonly List<(CheckBox box, RegexOption opt)> regexChecks = [];
    bool loadingRegexPreset;
    void DrawRegexOptions(string[]? selectedIds = null)
    {
        RegexOptions.Children.Clear(); regexChecks.Clear();
        string mode = RegexMode.SelectedValue as string ?? "waystone";
        var source = mode switch
        {
            "vendor" => RegexBuilder.VendorWant,
            "juice" => RegexBuilder.WaystoneJuice,
            _ => RegexBuilder.WaystoneAvoid
        };
        foreach (var opt in source)
        {
            bool isChecked = selectedIds != null ? selectedIds.Contains(opt.Id) : opt.DefaultOn;
            var cb = new CheckBox { Content = opt.Label, IsChecked = isChecked, Margin = new Thickness(0, 4, 0, 0) };
            cb.Checked += (_, _) => UpdateRegexOutput();
            cb.Unchecked += (_, _) => UpdateRegexOutput();
            RegexOptions.Children.Add(cb);
            regexChecks.Add((cb, opt));
        }
        UpdateRegexOutput();
    }
    void UpdateRegexOutput()
    {
        string mode = RegexMode.SelectedValue as string ?? "waystone";
        bool include = mode is "vendor" or "juice";
        var picked = regexChecks.Where(x => x.box.IsChecked == true).Select(x => x.opt.Token).ToArray();
        var result = include ? RegexBuilder.Build(picked, [], RegexCustom.Text) : RegexBuilder.Build([], picked, RegexCustom.Text);
        RegexOutput.Text = result;
        RegexCount.Text = result == ""
            ? "Select one or more modifiers above."
            : $"{result.Length} / {RegexBuilder.MaxLength} chars · paste into PoE 2 stash or vendor search" + (result.Length > RegexBuilder.MaxLength ? " (over limit)" : "");
        RegexCount.Foreground = result.Length > RegexBuilder.MaxLength ? Palette.Warn : Palette.Muted;
    }
    void CopyGeneratedRegex(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(RegexOutput.Text)) { Warn("Select at least one modifier first."); return; }
        if (RegexOutput.Text.Length > RegexBuilder.MaxLength)
        {
            Warn($"The game accepts up to {RegexBuilder.MaxLength} characters; this filter is {RegexOutput.Text.Length}. Remove an option or shorten the custom term.");
            return;
        }
        try { Clipboard.SetText(RegexOutput.Text); CopyRegex.Content = "Copied"; Dispatcher.BeginInvoke(async () => { await Task.Delay(1200); CopyRegex.Content = "Copy filter"; }); }
        catch { Warn("Could not copy to clipboard."); }
    }
    static string BuildPresetRegex(RegexPreset preset)
    {
        bool include = preset.Mode is "vendor" or "juice";
        var source = preset.Mode switch
        {
            "vendor" => RegexBuilder.VendorWant,
            "juice" => RegexBuilder.WaystoneJuice,
            _ => RegexBuilder.WaystoneAvoid
        };
        var tokens = source.Where(o => preset.SelectedIds.Contains(o.Id)).Select(o => o.Token).ToArray();
        return include
            ? RegexBuilder.Build(tokens, [], preset.CustomFilter)
            : RegexBuilder.Build([], tokens, preset.CustomFilter);
    }
    void SaveCurrentRegexPreset(object sender, RoutedEventArgs e)
    {
        Warn();
        string mode = RegexMode.SelectedValue as string ?? "waystone";
        var selectedIds = regexChecks.Where(x => x.box.IsChecked == true).Select(x => x.opt.Id).ToArray();
        string custom = RegexCustom.Text.Trim();
        if (selectedIds.Length == 0 && custom == "")
        {
            Warn("Select at least one modifier or enter a custom filter first.");
            return;
        }
        string name = RegexPresetName.Text.Trim();
        if (name == "")
            name = custom != "" ? custom : $"{(mode == "vendor" ? "Vendor" : mode == "juice" ? "Juice" : "Waystone")} preset ({selectedIds.Length})";
        var preset = new RegexPreset(Guid.NewGuid().ToString("N")[..8], name, mode, selectedIds, custom);
        var list = profile.RegexPresets == null ? new List<RegexPreset>() : new List<RegexPreset>(profile.RegexPresets);
        int idx = list.FindIndex(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0) list[idx] = preset;
        else list.Insert(0, preset);
        if (list.Count > 30) list.RemoveRange(30, list.Count - 30);
        try
        {
            var next = profile with { RegexPresets = list };
            next.Save();
            profile = next;
            RegexPresetName.Clear();
            DrawRegexPresets();
        }
        catch { Warn("Could not save regex preset."); }
    }
    void LoadRegexPreset(RegexPreset preset)
    {
        Warn();
        loadingRegexPreset = true;
        try
        {
            RegexMode.SelectedValue = preset.Mode;
            DrawRegexOptions(preset.SelectedIds);
            RegexCustom.Text = preset.CustomFilter;
            RegexCustomHint.Visibility = Shown(RegexCustom.Text == "");
        }
        finally { loadingRegexPreset = false; }
        UpdateRegexOutput();
    }
    void DrawRegexPresets()
    {
        RegexPresetRows.Children.Clear();
        var presets = profile.RegexPresets;
        if (presets == null || presets.Count == 0)
        {
            RegexPresetRows.Children.Add(new TextBlock { Text = "No saved presets yet. Pick modifiers and save a preset above.", Style = (Style)FindResource("Hint"), Margin = new Thickness(0, 2, 0, 0) });
            return;
        }
        foreach (var preset in presets.ToArray())
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var load = ActionButton("Load", () => LoadRegexPreset(preset));
            load.ToolTip = "Load this regex preset into the builder";
            Button copy = null!;
            copy = ActionButton("Copy", () =>
            {
                var filter = BuildPresetRegex(preset);
                if (string.IsNullOrWhiteSpace(filter)) { Warn("This preset has no filter terms."); return; }
                try
                {
                    Clipboard.SetText(filter);
                    copy.Content = "✓";
                    Dispatcher.BeginInvoke(async () => { await Task.Delay(1200); copy.Content = "Copy"; });
                }
                catch { Warn("Could not copy to clipboard."); }
            });
            copy.ToolTip = "Copy this preset's generated filter to clipboard";
            var del = DangerButton("Delete " + preset.Name, () =>
            {
                var list = profile.RegexPresets?.Where(p => p.Id != preset.Id).ToList() ?? [];
                try
                {
                    var next = profile with { RegexPresets = list };
                    next.Save();
                    profile = next;
                    DrawRegexPresets();
                }
                catch { Warn("Could not remove regex preset."); }
            });
            actions.Children.Add(load); actions.Children.Add(copy); actions.Children.Add(del);
            DockPanel.SetDock(actions, Dock.Right); row.Children.Add(actions);

            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            text.Children.Add(Theme.Sized(new TextBlock { Text = preset.Name, FontWeight = FontWeights.Medium, TextTrimming = TextTrimming.CharacterEllipsis }, "BodySize"));
            var filterLen = BuildPresetRegex(preset).Length;
            var meta = $"{(preset.Mode == "vendor" ? "Vendor" : preset.Mode == "juice" ? "Juice" : "Waystone")} · {filterLen} chars";
            text.Children.Add(Theme.Sized(new TextBlock { Text = meta, Foreground = Palette.Muted, TextTrimming = TextTrimming.CharacterEllipsis }, "SmallSize"));
            row.Children.Add(text);
            RegexPresetRows.Children.Add(row);
        }
    }

    Dictionary<string, QuoteValue>? deliriumRates;
    string deliriumLeague = "";
    bool loadingDelirium;
    async void EnsureAnointPrices()
    {
        var league = currentLeague;
        if (league == "") { DrawAnoints(); return; }
        if (deliriumRates != null && deliriumLeague == league && leagueRates != null && ratesLeague == league) { DrawAnoints(); return; }
        if (loadingDelirium) return;
        loadingDelirium = true;
        try
        {
            if (leagueRates == null || ratesLeague != league) { leagueRates = await knowledge.Table(league, "Currency"); ratesLeague = league; }
            deliriumRates = await knowledge.Table(league, "Delirium"); deliriumLeague = league;
            if (league == currentLeague) DrawAnoints();
        }
        catch { }
        finally { loadingDelirium = false; }
    }
    static string StripEmotionPrefix(string emotion)
    {
        foreach (var prefix in new[] { "Distilled ", "Diluted Liquid ", "Concentrated Liquid ", "Potent Liquid ", "Liquid " })
        {
            if (emotion.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return emotion[prefix.Length..];
        }
        return emotion;
    }
    void DrawAnoints()
    {
        AnointRows.Children.Clear();
        var matches = Anoints.Search(AnointSearch.Text);
        if (matches.Count == 0)
        {
            AnointRows.Children.Add(new TextBlock { Text = "No matching anoints found.", Style = (Style)FindResource("Hint") });
            return;
        }
        var ex = leagueRates != null && leagueRates.TryGetValue("Exalted Orb", out var exQ) && exQ.Value > 0 ? exQ.Value : 0m;
        foreach (var r in matches)
        {
            var (costDiv, breakdown) = Anoints.Price(r, deliriumRates, ex);
            var fullEmotions = string.Join(" + ", r.emotions);
            var tip = breakdown == "" ? fullEmotions : $"{fullEmotions}\n{breakdown}";
            var card = new Border { Background = Palette.Field, BorderBrush = Palette.Seam, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(9, 6, 9, 6), Margin = new Thickness(0, 2, 0, 2), ToolTip = tip };
            var stack = new StackPanel();
            var top = new DockPanel();
            if (costDiv is decimal cd)
            {
                var price = Theme.Sized(new TextBlock { Text = FormatRate(cd, ex), FontWeight = FontWeights.SemiBold, Foreground = Palette.Text, TextAlignment = TextAlignment.Right, Margin = new Thickness(8, 0, 0, 0) }, "SmallSize");
                System.Windows.Documents.Typography.SetNumeralAlignment(price, FontNumeralAlignment.Tabular);
                DockPanel.SetDock(price, Dock.Right); top.Children.Add(price);
            }
            top.Children.Add(Theme.Sized(new TextBlock { Text = r.name, FontWeight = FontWeights.SemiBold, Foreground = Palette.Text, TextTrimming = TextTrimming.CharacterEllipsis }, "SmallSize"));
            stack.Children.Add(top);
            stack.Children.Add(Theme.Sized(new TextBlock { Text = string.Join(" + ", r.emotions.Select(StripEmotionPrefix)), Foreground = Palette.Gain, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1) }, "SmallSize"));
            stack.Children.Add(Theme.Sized(new TextBlock { Text = r.effect, Foreground = Palette.Muted, TextWrapping = TextWrapping.Wrap }, "SmallSize"));
            card.Child = stack;
            AnointRows.Children.Add(card);
        }
    }
    void UpdateSpirit()
    {
        if (SpiritResult == null) return;
        if (!int.TryParse(SpiritMax.Text.Trim(), out int max) || max < 0)
        {
            SpiritResult.Text = "Enter a valid total Spirit number (e.g. 100).";
            SpiritResult.Foreground = Palette.Muted;
            return;
        }
        int used = 0;
        foreach (var part in SpiritCosts.Text.Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(part.Trim(), out int c) && c > 0) used += c;
        int left = max - used;
        SpiritResult.Text = left >= 0
            ? $"{left} Spirit free · {used} of {max} reserved"
            : $"{-left} Spirit over budget · {used} of {max} reserved";
        SpiritResult.Foreground = left >= 0 ? Palette.Gain : Palette.Warn;
    }
    Dictionary<string, QuoteValue>? runePrices;
    Dictionary<string, QuoteValue>? soulCorePrices;
    string runeLeague = "";
    bool loadingRunePrices;
    async void EnsureRunePrices()
    {
        var league = currentLeague == "" ? "Standard" : currentLeague;
        if (runeLeague == league && runePrices != null && soulCorePrices != null && leagueRates != null && ratesLeague == league)
        {
            if (RunesExpander.IsExpanded) DrawRunes();
            return;
        }
        if (loadingRunePrices) return;
        loadingRunePrices = true;
        try
        {
            if (runeLeague != league)
            {
                runePrices = null;
                soulCorePrices = null;
                runeLeague = league;
            }
            if (leagueRates == null || ratesLeague != league)
            {
                try
                {
                    var cur = await knowledge.Table(league, "Currency", CancellationToken.None);
                    if ((currentLeague == "" ? "Standard" : currentLeague) != league) return;
                    leagueRates = cur;
                    ratesLeague = league;
                }
                catch { }
            }
            try
            {
                if (runePrices == null)
                {
                    var runes = await knowledge.Table(league, "Runes", CancellationToken.None);
                    if ((currentLeague == "" ? "Standard" : currentLeague) != league) return;
                    runePrices = runes;
                }
            }
            catch { }
            try
            {
                if (soulCorePrices == null)
                {
                    var cores = await knowledge.Table(league, "SoulCores", CancellationToken.None);
                    if ((currentLeague == "" ? "Standard" : currentLeague) != league) return;
                    soulCorePrices = cores;
                }
            }
            catch { }
            if ((currentLeague == "" ? "Standard" : currentLeague) != league) return;
            if (RunesExpander.IsExpanded) DrawRunes();
        }
        catch { }
        finally { loadingRunePrices = false; }
    }
    void DrawRunes()
    {
        if (RuneRows == null) return;
        RuneRows.Children.Clear();
        var kind = RuneKind.SelectedValue as string ?? "All";
        var query = RuneSearch.Text.Trim();
        var matches = Runes.Search(query, kind);
        int totalInKind = string.IsNullOrEmpty(kind) || kind == "All"
            ? Runes.Entries.Count
            : Runes.Entries.Count(e => e.kind.Equals(kind, StringComparison.OrdinalIgnoreCase));
        RuneCount.Text = matches.Count == 0
            ? "No matching Runes or Soul Cores."
            : query == ""
                ? $"Showing {matches.Count} of {totalInKind} · search to filter all"
                : $"{matches.Count} {(matches.Count == 1 ? "match" : "matches")}{(matches.Count == 20 ? " (top 20 shown)" : "")}";
        System.Windows.Documents.Typography.SetNumeralAlignment(RuneCount, FontNumeralAlignment.Tabular);
        if (matches.Count == 0) return;

        var exInDiv = leagueRates != null && leagueRates.TryGetValue("Exalted Orb", out var exQ) && exQ.Value > 0 ? exQ.Value : 0m;
        foreach (var entry in matches)
        {
            var card = new Border
            {
                Background = Palette.Field,
                BorderBrush = Palette.Seam,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(9, 6, 9, 6),
                Margin = new Thickness(0, 2, 0, 2)
            };
            var stack = new StackPanel();
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 1) };
            QuoteValue? q = null;
            if (entry.kind.Equals("Soul Core", StringComparison.OrdinalIgnoreCase))
                soulCorePrices?.TryGetValue(entry.name, out q);
            else
            {
                runePrices?.TryGetValue(entry.name, out q);
                if (q == null) soulCorePrices?.TryGetValue(entry.name, out q);
            }
            if (q != null)
            {
                var price = Theme.Sized(new TextBlock
                {
                    Text = FormatRate(q.Value, exInDiv),
                    Foreground = Palette.Gain,
                    FontWeight = FontWeights.SemiBold,
                    TextAlignment = TextAlignment.Right,
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                }, "SmallSize");
                System.Windows.Documents.Typography.SetNumeralAlignment(price, FontNumeralAlignment.Tabular);
                DockPanel.SetDock(price, Dock.Right);
                top.Children.Add(price);
            }
            top.Children.Add(Theme.Sized(new TextBlock
            {
                Text = entry.name,
                FontWeight = FontWeights.SemiBold,
                Foreground = Palette.Text,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            }, "SmallSize"));
            stack.Children.Add(top);
            string subtitleText = string.IsNullOrEmpty(entry.tier) || entry.tier.Equals(entry.kind, StringComparison.OrdinalIgnoreCase)
                ? entry.kind
                : $"{entry.tier} · {entry.kind}";
            stack.Children.Add(Theme.Sized(new TextBlock
            {
                Text = subtitleText,
                Foreground = Palette.Muted,
                Margin = new Thickness(0, 0, 0, 3)
            }, "SmallSize"));

            void AddSlot(string label, string effect)
            {
                var row = new Grid { Margin = new Thickness(0, 2, 0, 0) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var lbl = Theme.Sized(new TextBlock { Text = label, Foreground = Palette.Faint }, "SmallSize");
                var val = Theme.Sized(new TextBlock
                {
                    Text = effect,
                    Foreground = effect == "—" ? Palette.Faint : Palette.Muted,
                    TextWrapping = TextWrapping.Wrap
                }, "SmallSize");
                System.Windows.Documents.Typography.SetNumeralAlignment(val, FontNumeralAlignment.Tabular);
                Grid.SetColumn(val, 1);
                row.Children.Add(lbl);
                row.Children.Add(val);
                stack.Children.Add(row);
            }
            AddSlot("Martial", entry.martial);
            AddSlot("Caster", entry.caster);
            AddSlot("Armour", entry.armour);
            if (!string.IsNullOrWhiteSpace(entry.note))
            {
                stack.Children.Add(Theme.Sized(new TextBlock
                {
                    Text = entry.note,
                    Foreground = Palette.Faint,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 3, 0, 0)
                }, "SmallSize"));
            }
            card.Child = stack;
            RuneRows.Children.Add(card);
        }
    }

    Dictionary<string, QuoteValue>? omenPrices;
    Dictionary<string, QuoteValue>? essencePrices;
    string omenLeague = "";
    bool loadingOmenPrices;
    async void EnsureOmenPrices()
    {
        var league = currentLeague == "" ? "Standard" : currentLeague;
        if (omenLeague == league && omenPrices != null && essencePrices != null && leagueRates != null && ratesLeague == league)
        {
            if (OmensExpander.IsExpanded) DrawOmens();
            return;
        }
        if (loadingOmenPrices) return;
        loadingOmenPrices = true;
        try
        {
            if (omenLeague != league)
            {
                omenPrices = null;
                essencePrices = null;
                omenLeague = league;
            }
            if (leagueRates == null || ratesLeague != league)
            {
                try
                {
                    var cur = await knowledge.Table(league, "Currency", CancellationToken.None);
                    if ((currentLeague == "" ? "Standard" : currentLeague) != league) return;
                    leagueRates = cur;
                    ratesLeague = league;
                }
                catch { }
            }
            try
            {
                if (omenPrices == null)
                {
                    var ritual = await knowledge.Table(league, "Ritual", CancellationToken.None);
                    if ((currentLeague == "" ? "Standard" : currentLeague) != league) return;
                    omenPrices = ritual;
                }
            }
            catch { }
            try
            {
                if (essencePrices == null)
                {
                    var ess = await knowledge.Table(league, "Essences", CancellationToken.None);
                    if ((currentLeague == "" ? "Standard" : currentLeague) != league) return;
                    essencePrices = ess;
                }
            }
            catch { }
            if ((currentLeague == "" ? "Standard" : currentLeague) != league) return;
            if (OmensExpander.IsExpanded) DrawOmens();
        }
        catch { }
        finally { loadingOmenPrices = false; }
    }
    void DrawOmens()
    {
        if (OmenRows == null) return;
        OmenRows.Children.Clear();
        var kind = OmenKind.SelectedValue as string ?? "All";
        var query = OmenSearch.Text.Trim();
        var matches = Omens.Search(query, kind);
        int totalInKind = string.IsNullOrEmpty(kind) || kind == "All"
            ? Omens.Entries.Count
            : Omens.Entries.Count(e => e.kind.Equals(kind, StringComparison.OrdinalIgnoreCase));
        OmenCount.Text = matches.Count == 0
            ? "No matching Omens or Essences."
            : query == ""
                ? $"Showing {matches.Count} of {totalInKind} · search to filter all"
                : $"{matches.Count} {(matches.Count == 1 ? "match" : "matches")}";
        System.Windows.Documents.Typography.SetNumeralAlignment(OmenCount, FontNumeralAlignment.Tabular);
        var exInDiv = leagueRates != null && leagueRates.TryGetValue("Exalted Orb", out var exQ) && exQ.Value > 0 ? exQ.Value : 0m;
        foreach (var entry in matches)
        {
            var card = new Border
            {
                Background = Palette.Field,
                BorderBrush = Palette.Seam,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(9, 6, 9, 6),
                Margin = new Thickness(0, 2, 0, 2)
            };
            var stack = new StackPanel();
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
            QuoteValue? q = null;
            if (entry.kind == "Omen" && omenPrices != null) omenPrices.TryGetValue(entry.name, out q);
            else if (entry.kind == "Essence" && essencePrices != null)
            {
                essencePrices.TryGetValue(entry.name, out q);
                if (q == null) essencePrices.TryGetValue("Lesser " + entry.name, out q);
            }
            string rightText = q != null ? FormatRate(q.Value, exInDiv) : entry.target;
            var badge = Theme.Sized(new TextBlock
            {
                Text = rightText,
                Foreground = q != null ? Palette.Gain : Palette.Muted,
                FontWeight = q != null ? FontWeights.SemiBold : FontWeights.Normal,
                TextAlignment = TextAlignment.Right,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            }, "SmallSize");
            System.Windows.Documents.Typography.SetNumeralAlignment(badge, FontNumeralAlignment.Tabular);
            DockPanel.SetDock(badge, Dock.Right);
            top.Children.Add(badge);
            top.Children.Add(Theme.Sized(new TextBlock
            {
                Text = entry.name,
                FontWeight = FontWeights.SemiBold,
                Foreground = Palette.Text,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            }, "SmallSize"));
            stack.Children.Add(top);
            stack.Children.Add(Theme.Sized(new TextBlock
            {
                Text = (q != null ? entry.target + " · " : "") + entry.effect,
                Foreground = Palette.Muted,
                TextWrapping = TextWrapping.Wrap
            }, "SmallSize"));
            card.Child = stack;
            OmenRows.Children.Add(card);
        }
    }

    readonly List<(string Name, int Qty, decimal? UnitEx, decimal? UnitDiv, string Category)> lootTally = [];
    async void AddTallyItems(object sender, RoutedEventArgs e)
    {
        var raw = TallyInput.Text.Trim();
        if (raw == "") { Warn("Paste currency lines (e.g. 12 Exalted Orb) or a copied item first."); return; }
        Warn();
        var added = new List<(string Name, int Qty, string[]? Categories)>();
        if (raw.Contains("Rarity:") && raw.Contains("--------"))
        {
            try
            {
                var g = Gear.Read(raw);
                string itemName = g.Rarity == "Unique" || g.Base == "" ? g.Title : g.Base;
                string[] cats = g.Rarity == "Unique"
                    ? [Knowledge.Category(raw)]
                    : Knowledge.ExchangeCategoriesFor(g);
                added.Add((itemName, Math.Max(1, g.Quantity), cats));
            }
            catch { Warn("Could not read that item text."); return; }
        }
        else
        {
            foreach (var line in raw.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                var m = Regex.Match(line, @"^(\d{1,7})\s+(?:[x×]\s+)?([^\d].{1,90})$");
                if (!m.Success || int.Parse(m.Groups[1].Value) <= 0) { Warn("Use one quantity and name per line, e.g. 12 Exalted Orb."); return; }
                added.Add((m.Groups[2].Value.Trim(), int.Parse(m.Groups[1].Value), null));
            }
        }
        var league = currentLeague == "" ? "Standard" : currentLeague;
        Dictionary<string, QuoteValue>? cur = null;
        try { cur = await knowledge.Table(league, "Currency", CancellationToken.None); } catch { }
        decimal exInDiv = cur != null && cur.TryGetValue("Exalted Orb", out var exQ) && exQ.Value > 0 ? exQ.Value : 0m;
        var tables = new Dictionary<string, Dictionary<string, QuoteValue>?>(StringComparer.OrdinalIgnoreCase) { ["Currency"] = cur };
        async Task<Dictionary<string, QuoteValue>?> GetTable(string cat)
        {
            if (tables.TryGetValue(cat, out var cached)) return cached;
            Dictionary<string, QuoteValue>? loaded = null;
            try { loaded = await knowledge.Table(league, cat, CancellationToken.None); } catch { }
            tables[cat] = loaded;
            return loaded;
        }
        foreach (var (name, qty, hintCats) in added)
        {
            decimal? unitEx = null, unitDiv = null;
            string category = hintCats is { Length: > 0 } ? hintCats[0] : "Manual";
            if (name.Equals("Exalted Orb", StringComparison.OrdinalIgnoreCase))
            {
                unitEx = 1m;
                unitDiv = exInDiv > 0 ? exInDiv : null;
                category = "Currency";
            }
            else
            {
                string[] candidates = hintCats ?? Knowledge.ExchangeCategoriesFor(new("", name, name, "Normal", "", 0, 1, []));
                QuoteValue? matchedQuote = null;
                if ((hintCats == null || candidates.Contains("Currency", StringComparer.OrdinalIgnoreCase))
                    && cur != null && cur.TryGetValue(name, out var cq))
                {
                    matchedQuote = cq;
                    category = "Currency";
                }
                else
                {
                    foreach (var cat in candidates)
                    {
                        var tbl = await GetTable(cat);
                        if (tbl != null && tbl.TryGetValue(name, out var q))
                        {
                            matchedQuote = q;
                            category = cat;
                            break;
                        }
                    }
                }
                if (matchedQuote != null)
                {
                    unitDiv = matchedQuote.Unit == "divine" ? matchedQuote.Value : null;
                    unitEx = matchedQuote.Unit == "exalted" ? matchedQuote.Value : (exInDiv > 0 ? matchedQuote.Value / exInDiv : null);
                }
            }
            int idx = lootTally.FindIndex(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0)
            {
                var prev = lootTally[idx];
                lootTally[idx] = (
                    prev.Name,
                    prev.Qty + qty,
                    unitEx ?? prev.UnitEx,
                    unitDiv ?? prev.UnitDiv,
                    category != "Manual" ? category : prev.Category);
            }
            else
            {
                lootTally.Add((name, qty, unitEx, unitDiv, category));
            }
        }
        TallyInput.Clear();
        DrawTally(cur);
    }
    void ClearTally(object sender, RoutedEventArgs e)
    {
        lootTally.Clear();
        TallyInput.Clear();
        DrawTally(null);
    }
    void CopyTally(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TallyTotal.Text)) return;
        try
        {
            Clipboard.SetText(TallyTotal.Text);
            TallyCopy.Content = "✓";
            Dispatcher.BeginInvoke(async () => { await Task.Delay(1200); TallyCopy.Content = "Copy"; });
        }
        catch { Warn("Could not copy tally to clipboard."); }
    }
    void CommitTallyToStash(object sender, RoutedEventArgs e)
    {
        if (lootTally.Count == 0) return;
        if (!stashReady) { Warn("Choose a league under Trade first."); return; }
        Warn();
        foreach (var entry in lootTally)
            vault.Add(new Holding(entry.Name, entry.Category, entry.Qty));
        lootTally.Clear();
        DrawTally(null);
        PersistVault();
    }
    void DrawTally(Dictionary<string, QuoteValue>? cur)
    {
        if (TallyRows == null) return;
        TallyRows.Children.Clear();
        if (lootTally.Count == 0)
        {
            TallyTotal.Visibility = Visibility.Collapsed;
            TallyActions.Visibility = Visibility.Collapsed;
            return;
        }
        decimal totalEx = 0, totalDivDirect = 0;
        int unpriced = 0;
        foreach (var entry in lootTally)
        {
            if (entry.UnitEx is decimal u) totalEx += u * entry.Qty;
            else if (entry.UnitDiv is decimal d) totalDivDirect += d * entry.Qty;
            else unpriced++;

            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            string valText;
            if (entry.UnitEx is decimal uv)
            {
                decimal lineEx = uv * entry.Qty;
                valText = $"{(lineEx < 10 ? lineEx.ToString("0.#", CultureInfo.InvariantCulture) : lineEx.ToString("0", CultureInfo.InvariantCulture))} ex";
            }
            else if (entry.UnitDiv is decimal dv)
            {
                decimal lineDiv = dv * entry.Qty;
                valText = $"{lineDiv.ToString("0.##", CultureInfo.InvariantCulture)} div";
            }
            else valText = "—";

            bool hasPrice = entry.UnitEx != null || entry.UnitDiv != null;
            var val = Theme.Sized(new TextBlock { Text = valText, Foreground = hasPrice ? Palette.Gain : Palette.Faint, Margin = new Thickness(8, 0, 0, 0), TextAlignment = TextAlignment.Right }, "SmallSize");
            System.Windows.Documents.Typography.SetNumeralAlignment(val, FontNumeralAlignment.Tabular);
            DockPanel.SetDock(val, Dock.Right);
            row.Children.Add(val);
            var itemLabel = Theme.Sized(new TextBlock { Text = $"{entry.Qty:N0}× {entry.Name}", Foreground = Palette.Text, TextTrimming = TextTrimming.CharacterEllipsis }, "SmallSize");
            System.Windows.Documents.Typography.SetNumeralAlignment(itemLabel, FontNumeralAlignment.Tabular);
            row.Children.Add(itemLabel);
            TallyRows.Children.Add(row);
        }
        decimal exInDiv = cur != null && cur.TryGetValue("Exalted Orb", out var exQ) && exQ.Value > 0 ? exQ.Value : 0m;
        decimal divInDiv = cur != null && cur.TryGetValue("Divine Orb", out var divQ) && divQ.Value > 0 ? divQ.Value : 1m;
        decimal divRate = exInDiv > 0 ? divInDiv / exInDiv : 0m;
        string unpricedPart = unpriced > 0 ? $" · {unpriced} unpriced" : "";
        if (exInDiv <= 0 && totalDivDirect > 0)
        {
            if (totalEx > 0)
            {
                string exStr = totalEx < 10 ? totalEx.ToString("0.#", CultureInfo.InvariantCulture) : totalEx.ToString("0", CultureInfo.InvariantCulture);
                TallyTotal.Text = string.Create(CultureInfo.InvariantCulture, $"Run total: {exStr} ex + {totalDivDirect:0.##} div{unpricedPart}");
            }
            else
            {
                TallyTotal.Text = string.Create(CultureInfo.InvariantCulture, $"Run total: {totalDivDirect:0.##} div{unpricedPart}");
            }
        }
        else
        {
            string divPart = divRate > 0 ? string.Create(CultureInfo.InvariantCulture, $" · {totalEx / divRate:0.##} div") : "";
            string exStr = totalEx < 10 ? totalEx.ToString("0.#", CultureInfo.InvariantCulture) : totalEx.ToString("0", CultureInfo.InvariantCulture);
            TallyTotal.Text = $"Run total: {exStr} ex{divPart}{unpricedPart}";
        }
        TallyTotal.Visibility = Visibility.Visible;
        TallyActions.Visibility = Visibility.Visible;
    }
}
