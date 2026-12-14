using System.Globalization;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Ember.Views;
namespace Ember;

/// The price key: copy the hovered item, check live listings, show a card at the cursor. No AI, no account.
public partial class MainWindow
{
    public Market Prices { get; init; } = new(new HttpClient { Timeout = TimeSpan.FromSeconds(15) });
    Window? card;
    PriceCardView? cardView;
    PriceResult? lastPrice;
    (string raw, PriceResult result)? carried;
    sealed record CardDenomination(decimal Exalted, decimal Divine, bool ShowingDivine);
    string cardItem = "", cardLeague = "";
    Gear? cardGear;
    CardDenomination? cardDenom;
    static string FormatCardFigure(decimal amount) => amount.ToString(amount < 0.1m ? "0.###" : amount < 10m ? "0.##" : "0.#", CultureInfo.InvariantCulture);
    readonly List<(CheckBox check, TradeStat stat)> cardFilters = [];
    CancellationTokenSource? pricing;
    readonly DispatcherTimer cardTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    DateTime cardShown, cardAway;


    /// League for live prices: the Trade tab's choice, else the saved one, else poe.ninja's featured league.
    async Task<string> PriceLeague(CancellationToken ct)
    {
        if (currentLeague != "") return currentLeague;
        if (profile.Prefs.League != "") return profile.Prefs.League;
        var leagues = await knowledge.Leagues(ct);
        return leagues.FirstOrDefault() ?? "Standard";
    }

    async void PriceHovered(string raw)
    {
        pricing?.Cancel();
        var source = pricing = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        cardItem = raw; lastPrice = null; cardUrl = null; cardDenom = null;
        ClearCardFilters();
        Gear gear;
        try { gear = Gear.Read(raw); }
        catch { cardGear = null; cardDenom = null; ClearCardFilters(); ShowCard("Unreadable item", "", "", ["Copy the item with Ctrl+Alt+C in game and paste it in the workbench."], "", []); return; }
        cardGear = gear;
        bool isExchange = Knowledge.IsExchangeItem(gear);
        string title = gear.Title == gear.Base
            ? (isExchange || gear.Rarity is "Currency" or "Stackable Currency" or "Gem" ? gear.Base : gear.Rarity + " " + gear.Base)
            : gear.Title + " · " + gear.Rarity + " " + gear.Base;
        ShowCard(title, "", "", ["Checking live listings…"], "", [], gear.Rarity);
        try
        {
            var league = cardLeague = await PriceLeague(source.Token);
            // The browser link needs no trade API call, so it stays available when the search itself cannot run.
            Dictionary<string, string>? statMap = null;
            try { if (!isExchange) { statMap = await Prices.Stats(source.Token); cardUrl = Market.Link(league, Market.Query(gear, statMap).query); } } catch (Exception ex) when (ex is not OperationCanceledException) { }
            Dictionary<string, QuoteValue>? rates = null;
            try { rates = await knowledge.Table(league, "Currency", source.Token); } catch (Exception ex) when (ex is not OperationCanceledException) { }
            if (pricing != source) return;
            if (isExchange)
            {
                await ShowExchangePriceAsync(gear, title, league, rates, source);
                return;
            }
            var result = await Prices.Check(gear, league, rates, source.Token);
            if (pricing != source) return;
            PopulateCardFilters(gear, statMap);
            await RenderCardResult(gear, title, league, result, rates, source.Token);
        }
        catch (RateLimited ex) { if (pricing == source) { cardDenom = null; ClearCardFilters(); ShowCard(title, "", "", [ex.Message], "Limits are set by the trade site and shared by every tool on this connection. The trade site link still works.", [], gear.Rarity); } }
        catch (ArgumentException ex) { if (pricing == source) { cardDenom = null; ClearCardFilters(); ShowCard(title, "", "", [ex.Message], "", [], gear.Rarity); } }
        catch (OperationCanceledException) { if (pricing == source) { cardDenom = null; ClearCardFilters(); ShowCard(title, "", "", ["The trade site did not answer in time. Try again."], "", [], gear.Rarity); } }
        catch { if (pricing == source) { cardDenom = null; ClearCardFilters(); ShowCard(title, "", "", ["Live prices are unavailable right now. Try again shortly."], "", [], gear.Rarity); } }
    }
    async Task ShowExchangePriceAsync(Gear gear, string title, string league, Dictionary<string, QuoteValue>? rates, CancellationTokenSource source)
    {
        QuoteValue? matchedQuote = null;
        string matchedCategory = "";
        foreach (var category in Knowledge.ExchangeCategoriesFor(gear))
        {
            Dictionary<string, QuoteValue>? table = category == "Currency" ? rates : null;
            if (table == null)
            {
                try { table = await knowledge.Table(league, category, source.Token); }
                catch (Exception ex) when (ex is not OperationCanceledException) { }
                if (pricing != source) return;
                if (category == "Currency" && table != null) rates = table;
            }
            if (table != null && LookupExchangeQuote(table, gear.Title) is { } found)
            {
                matchedQuote = found;
                matchedCategory = category;
                break;
            }
        }
        ClearCardFilters();
        if (matchedQuote is not { } quote)
        {
            cardDenom = null;
            ShowCard(title, "", "", [$"No exchange rate for {gear.Title} in {league}."], "poe.ninja exchange", [], gear.Rarity);
            if (cardView != null) { cardView.CardFiltersExpander.IsExpanded = false; cardView.CardFiltersExpander.Visibility = Visibility.Collapsed; }
            return;
        }
        var currencyRates = rates ?? new Dictionary<string, QuoteValue>(StringComparer.OrdinalIgnoreCase);
        int qty = Math.Max(1, gear.Quantity);
        decimal totalDiv = quote.Value * qty;
        decimal exInDiv = currencyRates.TryGetValue("Exalted Orb", out var exQ) && exQ.Value > 0 ? exQ.Value : 0m;
        decimal divInDiv = currencyRates.TryGetValue("Divine Orb", out var divQ) && divQ.Value > 0 ? divQ.Value : 1m;
        string figure, unit;
        if (exInDiv > 0)
        {
            decimal totalEx = totalDiv * divInDiv / exInDiv;
            bool showingDivine = totalDiv >= 1m;
            cardDenom = new(totalEx, totalDiv, showingDivine);
            figure = FormatCardFigure(showingDivine ? totalDiv : totalEx);
            unit = showingDivine ? "DIVINE" : "EXALTED";
        }
        else
        {
            cardDenom = null;
            figure = FormatCardFigure(totalDiv);
            unit = "DIVINE";
        }
        var (unitVal, unitCurrency) = Readable(quote.Value, currencyRates);
        string stackLine = qty == 1
            ? "Each, on poe.ninja exchange · 1 in stack"
            : $"Stack of {qty:N0} · {unitVal} {unitCurrency.ToLowerInvariant()} each";
        var lines = new List<object> { stackLine };
        if (quote.Change is decimal ch) lines.Add(TrendRow("7-day trend", ch, quote.Sparkline, onPaper: true));
        ShowCard(title, figure, unit, lines, $"poe.ninja · {matchedCategory} · {league}", [], gear.Rarity);
        if (cardView != null) { cardView.CardFiltersExpander.IsExpanded = false; cardView.CardFiltersExpander.Visibility = Visibility.Collapsed; }
    }
    internal static QuoteValue? LookupExchangeQuote(Dictionary<string, QuoteValue> table, string title)
    {
        if (table.TryGetValue(title, out var direct)) return direct;
        string trimmed = title.StartsWith("Ancient ", StringComparison.OrdinalIgnoreCase) ? title["Ancient ".Length..].Trim() : title;
        if (trimmed.StartsWith("Distilled ", StringComparison.OrdinalIgnoreCase))
        {
            var suffix = trimmed["Distilled ".Length..].Trim();
            if (table.TryGetValue("Liquid " + suffix, out var liquid)) return liquid;
            foreach (var (key, val) in table)
            {
                if (!key.StartsWith("Ancient ", StringComparison.OrdinalIgnoreCase)
                    && key.Contains("Liquid ", StringComparison.OrdinalIgnoreCase)
                    && key.EndsWith(" " + suffix, StringComparison.OrdinalIgnoreCase))
                    return val;
            }
        }
        if (trimmed.Contains("Liquid ", StringComparison.OrdinalIgnoreCase))
        {
            var word = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "";
            if (word != "" && table.TryGetValue("Liquid " + word, out var liquid)) return liquid;
            if (word != "")
            {
                foreach (var (key, val) in table)
                {
                    if (!key.StartsWith("Ancient ", StringComparison.OrdinalIgnoreCase)
                        && key.Contains("Liquid ", StringComparison.OrdinalIgnoreCase)
                        && key.EndsWith(" " + word, StringComparison.OrdinalIgnoreCase))
                        return val;
                }
            }
        }
        return null;
    }
    /// A poe.ninja value (in divines) as exalted below one divine, divine above.
    static (string value, string unit) Readable(decimal divines, Dictionary<string, QuoteValue> rates)
    {
        if (divines >= 1 || !rates.TryGetValue("Exalted Orb", out var ex) || ex.Value <= 0) return (FormatCardFigure(divines), "DIVINE");
        var exalted = divines / ex.Value;
        return (FormatCardFigure(exalted), "EXALTED");
    }

    static DockPanel TrendRow(string label, decimal change, double?[]? sparkline, bool onPaper)
    {
        var row = new DockPanel();
        var trend = Theme.Trend(change, onPaper);
        DockPanel.SetDock(trend, Dock.Right); row.Children.Add(trend);
        var spark = Theme.Sparkline(sparkline, change < 0, onPaper, 44, 14);
        spark.Margin = new Thickness(8, 0, 8, 0);
        DockPanel.SetDock(spark, Dock.Right); row.Children.Add(spark);
        row.Children.Add(new TextBlock { Text = label, Foreground = onPaper ? Palette.InkSoft : Palette.Muted, VerticalAlignment = VerticalAlignment.Center });
        return row;
    }

    /// One local Journal row per explicit price check, at the action boundary. A repeated check of the
    /// same item updates that row (the ledger dedupes by item and kind) instead of adding another one.
    void RecordPriceEvaluation(Gear gear, PriceResult result)
    {
        if (!profile.Prefs.SaveItemEvaluations) return;
        var title = Context.ItemTitle(gear.Raw);
        if (title == "") return;
        string? summary = result.Band is { } band
            ? $"{FormatCardFigure(band.Median)} {band.Currency} median of {band.Samples}"
            : result.Listings.Count > 0
                ? $"{(result.Total > 0 ? result.Total : result.Listings.Count)} listings, no median"
                : "No online listings";
        var evaluation = new LedgerEvaluation
        {
            Kind = EvaluationKind.PriceCheck,
            Item = title,
            BaseType = gear.Base == "" ? null : gear.Base,
            Slot = gear.Slot == "" ? null : gear.Slot,
            Result = summary
        };
        RecordLedger(() => ledger.RecordEvaluation(LedgerOwner(), evaluation, DateTime.Now));
    }

    async Task RenderCardResult(Gear gear, string title, string league, PriceResult result, Dictionary<string, QuoteValue>? rates, CancellationToken ct)
    {
        lastPrice = result; cardUrl = result.Url; RememberPrice(gear.Raw, league, result);
        RecordPriceEvaluation(gear, result);
        if (result.Listings.Count == 0)
        {
            cardDenom = null;
            ShowCard(title, "", "", ["No online listings match. Adjust filters below or open the workbench."], result.Basis + " · " + league, [], gear.Rarity);
            return;
        }
        var band = result.Band;
        var cardLines = new List<object> { band == null ? $"{result.Total} listed online in {league}" : $"Median ask of the {band.Samples} cheapest · {result.Total} listed in {league}" };
        if (band is { Samples: >= 5 }) cardLines.Add($"Middle half {band.Low:0.##}–{band.High:0.##} {band.Currency}");
        if (gear.Rarity == "Unique")
        {
            if (gear.Grade() is { } grade) cardLines.Add($"Roll grade {grade.Score}% · {grade.Graded} variable {(grade.Graded == 1 ? "roll" : "rolls")}");
            try
            {
                var uTable = await knowledge.Table(league, Knowledge.Category(gear.Raw), ct);
                if (!ct.IsCancellationRequested && uTable.TryGetValue(gear.Title, out var uq) && uq.Change is decimal uch)
                    cardLines.Add(TrendRow("7-day trend", uch, uq.Sparkline, onPaper: true));
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) when (ex is not OperationCanceledException) { }
        }
        if (ct.IsCancellationRequested) return;
        cardDenom = null;
        if (band != null && rates != null && rates.TryGetValue("Exalted Orb", out var exQ) && exQ.Value > 0)
        {
            decimal divInDiv = rates.TryGetValue("Divine Orb", out var dq) && dq.Value > 0 ? dq.Value : 1m;
            if (band.Currency.Equals("divine", StringComparison.OrdinalIgnoreCase))
                cardDenom = new(band.Median * divInDiv / exQ.Value, band.Median, true);
            else if (band.Currency.Equals("exalted", StringComparison.OrdinalIgnoreCase))
                cardDenom = new(band.Median, band.Median * exQ.Value / divInDiv, false);
        }
        ShowCard(title, band == null ? "" : FormatCardFigure(band.Median), band?.Currency.ToUpperInvariant() ?? "", cardLines, result.Basis, result.Listings.Take(3).ToList(), gear.Rarity);
    }
    void ClearCardFilters()
    {
        cardFilters.Clear();
        if (cardView == null) return;
        cardView.CardFilterRows.Children.Clear();
        cardView.CardFiltersExpander.IsExpanded = false;
        cardView.CardFiltersExpander.Visibility = Visibility.Collapsed;
    }
    void PopulateCardFilters(Gear gear, Dictionary<string, string>? statMap)
    {
        if (cardView == null) return;
        cardFilters.Clear(); cardView.CardFilterRows.Children.Clear();
        if (gear.Rarity is "Unique" || Knowledge.IsExchangeItem(gear)) { cardView.CardFiltersExpander.IsExpanded = false; cardView.CardFiltersExpander.Visibility = Visibility.Collapsed; return; }
        var explicitStats = Trade.Stats(gear, statMap).DistinctBy(s => s.Id).Take(6).ToList();
        var pseudoStats = Trade.PseudoStats(gear).ToList();
        foreach (var stat in explicitStats)
        {
            var cb = new CheckBox { Content = $"{stat.Label} (≥ {stat.Minimum:0.##})", IsChecked = true, Margin = new Thickness(0, 3, 0, 0), FontSize = 12 };
            cardView.CardFilterRows.Children.Add(cb); cardFilters.Add((cb, stat));
        }
        foreach (var pstat in pseudoStats)
        {
            var cb = new CheckBox { Content = $"{pstat.Label} (≥ {pstat.Minimum:0.##})", IsChecked = false, Margin = new Thickness(0, 3, 0, 0), FontSize = 12 };
            cardView.CardFilterRows.Children.Add(cb); cardFilters.Add((cb, pstat));
        }
        if (cardFilters.Count == 0) cardView.CardFiltersExpander.Visibility = Visibility.Collapsed;
        else cardView.CardFiltersExpander.SetResourceReference(UIElement.VisibilityProperty, "RoomyVis");
    }
    async void RecheckCard()
    {
        if (cardGear == null || cardView == null || cardLeague == "") return;
        pricing?.Cancel();
        cardDenom = null;
        var source = pricing = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var picked = cardFilters.Where(f => f.check.IsChecked == true).Select(f => f.stat).ToList();
        var title = cardGear.Title == cardGear.Base ? cardGear.Rarity + " " + cardGear.Base : cardGear.Title + " · " + cardGear.Rarity + " " + cardGear.Base;
        cardView.CardRecheck.IsEnabled = false; cardView.CardRecheck.Content = "Checking…";
        try
        {
            Dictionary<string, QuoteValue>? rates = null;
            try { rates = await knowledge.Table(cardLeague, "Currency", source.Token); } catch (Exception ex) when (ex is not OperationCanceledException) { }
            var query = Trade.Query(cardGear.Base, cardGear.Rarity is "Rare" or "Magic" or "Normal" ? cardGear.Rarity : "Any", true, 0, 0, "exalted", picked);
            var basis = picked.Count == 0 ? "Same base type" : $"{picked.Count} selected {(picked.Count == 1 ? "modifier" : "modifiers")}";
            var result = await Prices.Run(cardLeague, query, rates, basis, source.Token);
            if (pricing != source) return;
            await RenderCardResult(cardGear, title, cardLeague, result, rates, source.Token);
        }
        catch (RateLimited ex) { if (pricing == source) { cardDenom = null; ShowCard(title, "", "", [ex.Message], "Trade site rate limit active.", [], cardGear.Rarity); } }
        catch (OperationCanceledException) { }
        catch { if (pricing == source) { cardDenom = null; ShowCard(title, "", "", ["Could not refresh live listings. Try again shortly."], "", [], cardGear.Rarity); } }
        finally { if (cardView != null) { cardView.CardRecheck.IsEnabled = true; cardView.CardRecheck.Content = "Re-check"; } }
    }

    void UpdateCardHazardBanner(Gear? gear)
    {
        if (cardView == null) return;
        if (gear == null || !Hazards.Applies(gear))
        {
            cardView.CardHazardBanner.Visibility = Visibility.Collapsed;
            return;
        }
        EnsureGear();
        var hits = Hazards.Scan(gear, gearStore.MutedHazards);
        if (hits.Count == 0)
        {
            cardView.CardHazardBanner.Visibility = Visibility.Collapsed;
            return;
        }
        bool severe = hits.Any(h => h.Severe);
        cardView.CardHazardBanner.Background = severe ? Palette.WarnTint : Palette.Field;
        cardView.CardHazardBanner.BorderBrush = severe ? Palette.Warn : Palette.Edge;
        TextElement.SetForeground(cardView.CardHazardIcon, severe ? Palette.Warn : Palette.Muted);
        cardView.CardHazardText.Foreground = severe ? Palette.Warn : Palette.Text;
        var tags = string.Join(", ", hits.Take(3).Select(h => h.Tag)) + (hits.Count > 3 ? $" +{hits.Count - 3}" : "");
        cardView.CardHazardText.Text = $"{hits.Count} {(hits.Count == 1 ? "hazard" : "hazards")}: {tags}";
        cardView.CardHazardBanner.ToolTip = string.Join("\n", hits.Select(h => $"{h.Tag} · {h.Reason}"));
        cardView.CardHazardBanner.Visibility = Visibility.Visible;
    }

    void FlipCardDenomination()
    {
        if (cardDenom == null || cardView == null) return;
        cardDenom = cardDenom with { ShowingDivine = !cardDenom.ShowingDivine };
        cardView.CardFigure.Text = FormatCardFigure(cardDenom.ShowingDivine ? cardDenom.Divine : cardDenom.Exalted);
        cardView.CardUnit.Text = cardDenom.ShowingDivine ? "DIVINE" : "EXALTED";
        cardView.CardFigureToggle.ToolTip = cardDenom.ShowingDivine ? "Showing Divine · click for Exalted" : "Showing Exalted · click for Divine";
    }

    string? cardUrl;
    void ShowCard(string title, string figure, string unit, IEnumerable<object> lines, string basis, List<Listing> asks, string rarity = "")
    {
        if (card == null)
        {
            cardView = new PriceCardView();
            card = new Window
            {
                Content = cardView, WindowStyle = WindowStyle.None, AllowsTransparency = true, ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.WidthAndHeight,
                Topmost = true, ShowActivated = false, ShowInTaskbar = false, Background = Brushes.Transparent, Title = "Ember price check"
            };
            cardView.CardClose.Click += (_, _) => CloseCard();
            cardView.CardOpen.Click += (_, _) => OpenPriced();
            cardView.CardRecheck.Click += (_, _) => RecheckCard();
            cardView.CardFigureToggle.Click += (_, _) => FlipCardDenomination();
            cardView.CardTrade.Click += (_, _) =>
            {
                if (cardUrl == null) return;
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(cardUrl) { UseShellExecute = true }); } catch { }
            };
            card.SizeChanged += (_, _) => Fit(card);
            card.Closed += (_, _) => { card = null; cardView = null; cardTimer.Stop(); };
            cardTimer.Tick += (_, _) => WatchCard();
        }
        var v = cardView!;
        v.CardTitle.Text = title;
        v.CardTitle.Foreground = Palette.Rarity(rarity);
        UpdateCardHazardBanner(cardGear);
        v.CardFigure.Text = figure; v.CardUnit.Text = unit;
        var figVis = figure == "" ? Visibility.Collapsed : Visibility.Visible;
        v.CardFigureToggle.Visibility = figVis;
        v.CardFigureRow.Visibility = figVis;
        if (figure == "") cardDenom = null;
        v.CardFigureToggle.IsEnabled = true;
        if (cardDenom != null)
        {
            v.CardFigureToggle.IsHitTestVisible = true;
            v.CardFigureToggle.Focusable = true;
            v.CardFigureToggle.Cursor = Cursors.Hand;
            v.CardFigureToggle.ToolTip = cardDenom.ShowingDivine ? "Showing Divine · click for Exalted" : "Showing Exalted · click for Divine";
        }
        else
        {
            v.CardFigureToggle.IsHitTestVisible = false;
            v.CardFigureToggle.Focusable = false;
            v.CardFigureToggle.Cursor = Cursors.Arrow;
            v.CardFigureToggle.ToolTip = null;
        }
        v.CardLines.Children.Clear();
        foreach (var line in lines)
        {
            object content = line is FrameworkElement fe ? fe : new TextBlock { Text = line.ToString(), TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
            v.CardLines.Children.Add(new ContentControl { Style = (Style)FindResource("Line"), Content = content });
        }
        v.CardBasis.Text = basis; if (basis == "") v.CardBasis.Visibility = Visibility.Collapsed; else v.CardBasis.ClearValue(UIElement.VisibilityProperty);
        v.CardTrade.Visibility = cardUrl == null ? Visibility.Collapsed : Visibility.Visible;
        if (cardFilters.Count == 0)
        {
            v.CardFilterRows.Children.Clear();
            v.CardFiltersExpander.IsExpanded = false;
            v.CardFiltersExpander.Visibility = Visibility.Collapsed;
        }
        v.CardAsks.Children.Clear();
        foreach (var ask in asks)
        {
            var row = new DockPanel();
            var age = ask.Indexed == DateTime.MinValue ? "" : Theme.Ago(ask.Indexed);
            var price = new TextBlock { Text = ask.Price, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right };
            Typography.SetNumeralAlignment(price, FontNumeralAlignment.Tabular);
            DockPanel.SetDock(price, Dock.Right); row.Children.Add(price);
            row.Children.Add(new TextBlock { Text = age, Foreground = Palette.InkSoft });
            v.CardAsks.Children.Add(new ContentControl { Style = (Style)FindResource("Line"), Content = row });
        }
        if (!card.IsVisible) { Place(card); card.Show(); }
        cardShown = DateTime.UtcNow; cardAway = DateTime.MinValue; cardTimer.Start();
    }
    /// Beside the cursor, kept on the cursor's screen.
    void Place(Window w)
    {
        if (!GetCursorPos(out var p)) return;
        var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(p.X, p.Y)).WorkingArea;
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        w.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double width = Math.Max(w.DesiredSize.Width, 300), height = Math.Max(w.DesiredSize.Height, 260);
        double x = p.X / scale + 28, y = p.Y / scale - 40;
        if (x + width > screen.Right / scale) x = p.X / scale - width - 28;
        w.Left = Math.Max(screen.Left / scale, x);
        w.Top = Math.Clamp(y, screen.Top / scale, Math.Max(screen.Top / scale, screen.Bottom / scale - height - 8));
    }
    /// Keep the whole card on screen as it grows from "Checking…" to its result.
    void Fit(Window w)
    {
        var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)(w.Left * Scale()), (int)(w.Top * Scale()))).WorkingArea;
        double bottom = screen.Bottom / Scale() - 8;
        if (w.Top + w.ActualHeight > bottom) w.Top = Math.Max(screen.Top / Scale(), bottom - w.ActualHeight);
    }
    double Scale() => VisualTreeHelper.GetDpi(this).DpiScaleX;
    /// The card leaves when the cursor moves well away from it for a moment, or after a minute untouched.
    void WatchCard()
    {
        if (card == null || !GetCursorPos(out var p)) return;
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var bounds = new Rect(card.Left * scale, card.Top * scale, card.ActualWidth * scale, card.ActualHeight * scale);
        bounds.Inflate(320 * scale, 220 * scale);
        bool near = bounds.Contains(p.X, p.Y) || card.IsMouseOver;
        if (near) cardAway = DateTime.MinValue;
        else if (cardAway == DateTime.MinValue) cardAway = DateTime.UtcNow;
        if (cardAway != DateTime.MinValue && DateTime.UtcNow - cardAway > TimeSpan.FromSeconds(1.2) || DateTime.UtcNow - cardShown > TimeSpan.FromSeconds(60) && !card.IsMouseOver) CloseCard();
    }
    void CloseCard() { pricing?.Cancel(); pricing = null; card?.Close(); }
    /// From the card into the workbench Trade tab, with the live listings already there.
    void OpenPriced()
    {
        var raw = cardItem; var result = lastPrice;
        CloseCard();
        carried = result == null ? null : (raw, result);
        RestoreOverlay(); Cancel(this, new()); SetItem(raw); ShowTools(this, new()); SelectPage(2);
        tradeItem = "\0"; if (currentLeague != "") TradeForm();
    }
}
