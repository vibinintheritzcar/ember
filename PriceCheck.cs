using System.Net.Http;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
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
    string cardItem = "";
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
        cardItem = raw; lastPrice = null; cardUrl = null;
        Gear gear;
        try { gear = Gear.Read(raw); }
        catch { ShowCard("UNREADABLE ITEM", "", "", ["Copy the item with Ctrl+Alt+C in game and paste it in the workbench."], "", []); return; }
        string title = gear.Title == gear.Base ? gear.Rarity + " " + gear.Base : gear.Title + " · " + gear.Rarity + " " + gear.Base;
        ShowCard(title, "", "", ["Checking live listings…"], "", []);
        try
        {
            var league = await PriceLeague(source.Token);
            // The browser link needs no trade API call, so it stays available when the search itself cannot run.
            try { if (gear.Rarity is not ("Currency" or "Stackable Currency")) cardUrl = Market.Link(league, Market.Query(gear, await Prices.Stats(source.Token)).query); } catch (Exception ex) when (ex is not OperationCanceledException) { }
            Dictionary<string, QuoteValue>? rates = null;
            try { rates = await knowledge.Table(league, "Currency", source.Token); } catch (Exception ex) when (ex is not OperationCanceledException) { }
            if (pricing != source) return;
            if (gear.Rarity is "Currency" or "Stackable Currency" || gear.Class.Contains("Currency"))
            {
                // Currency trades on the exchange: poe.ninja's rate is the honest figure.
                if (rates == null || !rates.TryGetValue(gear.Title, out var quote)) { ShowCard(title, "", "", ["No exchange rate for this currency in " + league + "."], "poe.ninja exchange", []); return; }
                var (value, unit) = Readable(quote.Value, rates);
                var lines = new List<object> { $"Each, on the currency exchange · {gear.Quantity} in this stack" };
                if (quote.Change is decimal ch) lines.Add(TrendRow("7-day trend", ch, quote.Sparkline, onPaper: true));
                ShowCard(title, value, unit, lines, $"poe.ninja · {league}", []);
                return;
            }
            var result = await Prices.Check(gear, league, rates, source.Token);
            if (pricing != source) return;
            lastPrice = result; cardUrl = result.Url; RememberPrice(raw, league, result);
            if (result.Listings.Count == 0)
            {
                ShowCard(title, "", "", ["No online listings match. Open the workbench to widen the search."], result.Basis + " · " + league, []);
                return;
            }
            var band = result.Band;
            var cardLines = new List<object> { band == null ? $"{result.Total} listed online in {league}" : $"Median ask of the {band.Samples} cheapest · {result.Total} listed in {league}" };
            // A middle half of a handful of asks says little; the rows below show the spread instead.
            if (band is { Samples: >= 5 }) cardLines.Add($"Middle half {band.Low:0.##}–{band.High:0.##} {band.Currency}");
            if (Hazards.Applies(gear))
            {
                EnsureGear();
                var hits = Hazards.Scan(gear, gearStore.MutedHazards);
                if (hits.Count > 0)
                {
                    var warnRow = new DockPanel();
                    var alert = new Icon("alert", 13) { Margin = new Thickness(0, 2, 7, 0), VerticalAlignment = VerticalAlignment.Top };
                    TextElement.SetForeground(alert, hits.Any(h => h.Severe) ? Palette.Oxblood : Palette.Ink);
                    DockPanel.SetDock(alert, Dock.Left); warnRow.Children.Add(alert);
                    var tags = string.Join(", ", hits.Take(3).Select(h => h.Tag)) + (hits.Count > 3 ? $" +{hits.Count - 3}" : "");
                    warnRow.Children.Add(new TextBlock { Text = $"{hits.Count} {(hits.Count == 1 ? "warning" : "warnings")}: {tags}", Foreground = hits.Any(h => h.Severe) ? Palette.Oxblood : Palette.Ink, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, LineHeight = 20 });
                    cardLines.Add(warnRow);
                }
            }
            if (gear.Rarity == "Unique")
            {
                if (gear.Grade() is { } grade) cardLines.Add($"Roll grade {grade.Score}% · {grade.Graded} variable {(grade.Graded == 1 ? "roll" : "rolls")}");
                try
                {
                    var uTable = await knowledge.Table(league, Knowledge.Category(raw), source.Token);
                    if (pricing == source && uTable.TryGetValue(gear.Title, out var uq) && uq.Change is decimal uch)
                        cardLines.Add(TrendRow("7-day trend", uch, uq.Sparkline, onPaper: true));
                }
                catch (Exception ex) when (ex is not OperationCanceledException) { }
            }
            ShowCard(title, band == null ? "" : band.Median.ToString(band.Median < 10 ? "0.##" : "0.#"), band?.Currency.ToUpperInvariant() ?? "", cardLines, result.Basis, result.Listings.Take(3).ToList());
        }
        catch (RateLimited ex) { if (pricing == source) ShowCard(title, "", "", [ex.Message], "Limits are set by the trade site and shared by every tool on this connection. The trade site link still works.", []); }
        catch (ArgumentException ex) { if (pricing == source) ShowCard(title, "", "", [ex.Message], "", []); }
        catch (OperationCanceledException) { if (pricing == source) ShowCard(title, "", "", ["The trade site did not answer in time. Try again."], "", []); }
        catch { if (pricing == source) ShowCard(title, "", "", ["Live prices are unavailable right now. Try again shortly."], "", []); }
    }
    /// A poe.ninja value (in divines) as exalted below one divine, divine above.
    static (string value, string unit) Readable(decimal divines, Dictionary<string, QuoteValue> rates)
    {
        if (divines >= 1 || !rates.TryGetValue("Exalted Orb", out var ex) || ex.Value <= 0) return (divines.ToString(divines < 10 ? "0.##" : "0.#"), "DIVINE");
        var exalted = divines / ex.Value;
        return (exalted.ToString(exalted < 10 ? "0.##" : "0.#"), "EXALTED");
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

    string? cardUrl;
    void ShowCard(string title, string figure, string unit, IEnumerable<object> lines, string basis, List<Listing> asks)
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
        v.CardFigure.Text = figure; v.CardUnit.Text = unit;
        v.CardFigureRow.Visibility = figure == "" ? Visibility.Collapsed : Visibility.Visible;
        v.CardLines.Children.Clear();
        foreach (var line in lines)
        {
            object content = line is FrameworkElement fe ? fe : new TextBlock { Text = line.ToString(), TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
            v.CardLines.Children.Add(new ContentControl { Style = (Style)FindResource("Line"), Content = content });
        }
        v.CardBasis.Text = basis; if (basis == "") v.CardBasis.Visibility = Visibility.Collapsed; else v.CardBasis.ClearValue(UIElement.VisibilityProperty);
        v.CardTrade.Visibility = cardUrl == null ? Visibility.Collapsed : Visibility.Visible;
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
    void CloseCard() { pricing?.Cancel(); card?.Close(); }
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
