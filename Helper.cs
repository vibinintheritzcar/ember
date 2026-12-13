namespace Ember;

/// What the helper sees of the tools: compact results the player produced, never raw listings or account data.
public partial class MainWindow
{
    /// The latest live price result (price key or Trade tab), with the item it was for.
    (DateTime at, string title, string league, PriceResult result)? recentPrice;
    (DateTime at, string basis, PriceResult result)? recentBases;

    void RememberPrice(string raw, string league, PriceResult result)
    {
        string title;
        try { var g = Gear.Read(raw); title = g.Title == g.Base ? g.Title : g.Title + " (" + g.Base + ")"; } catch { title = "item"; }
        recentPrice = (DateTime.Now, title, league, result);
    }

    static object Price(Band b) => new { median = $"{b.Median:0.##} {b.Currency}", middleHalf = $"{b.Low:0.##}–{b.High:0.##} {b.Currency}", samples = b.Samples };

    object? ToolContext()
    {
        var now = DateTime.Now;
        string Age(DateTime at) => (int)(now - at).TotalMinutes + " min ago";
        object? price = recentPrice is { } p && now - p.at < TimeSpan.FromHours(3) ? new
        {
            item = p.title, p.league, checkedAt = Age(p.at), listedOnline = p.result.Total, filters = p.result.Basis,
            band = p.result.Band == null ? null : Price(p.result.Band),
            cheapestAsks = p.result.Listings.Take(5).Select(l => l.Price)
        } : null;
        object? bases = recentBases is { } b && now - b.at < TimeSpan.FromHours(3) ? new
        {
            search = b.basis, checkedAt = Age(b.at), listedOnline = b.result.Total,
            cheapestAsks = b.result.Listings.Take(5).Select(l => $"{l.Price} · iLvl {l.Level}")
        } : null;
        object? attached = null;
        if (item != "" && candidate != null && candidate.Raw == item)
        {
            var id = Inventory.Identity(candidate);
            vault.Bands.TryGetValue(id, out var saved);
            var drivers = candidate.Rolls.Select(r => (r, d: Worth.Of(candidate, r))).Where(x => x.d != Worth.Demand.None)
                .Select(x => Roll.Plain(x.r.Text) + (x.r.Tier is int t ? $" (T{t})" : "") + (x.d == Worth.Demand.Prized ? " · top tier" : ""));
            var grade = candidate.Grade();
            var hazards = Hazards.Scan(candidate, gearStore.MutedHazards);
            var history = vault.PriceHistory.TryGetValue(id, out var hist) && hist.Count > 1
                ? hist.TakeLast(5).Select(b => $"{Theme.Stamp(b.At)}: {b.Median:0.##} {b.Currency} ({b.Samples} asks)").ToArray()
                : null;
            attached = new
            {
                slot = candidate.Slot,
                savedEstimate = saved == null ? null : Price(saved),
                rollGrade = grade == null ? null : $"{grade.Score}% ({grade.Graded} variable rolls)",
                mapWarnings = hazards.Count == 0 ? null : hazards.Select(h => $"{h.Tag}: {Roll.Plain(h.Roll.Text)}").ToArray(),
                priceHistory = history,
                priceDrivers = drivers
            };
        }
        var last = stashReady ? vault.History.LastOrDefault() : null;
        object? stash = last == null ? null : new { total = $"{last.Total:0.##} {last.Unit}", recorded = Theme.Stamp(last.At), unpriced = last.Missing, kinds = last.Contents.Count };
        if (price == null && bases == null && attached == null && stash == null) return null;
        return new { priceCheck = price, baseSearch = bases, attachedItem = attached, stash };
    }
}
