using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace Ember;

/// One trade listing, reduced to what the overlay shows.
public record Listing(decimal Amount, string Currency, string Seller, DateTime Indexed, string Title, string Base, int Level, List<string> Mods)
{
    public string Price => $"{Amount.ToString("0.##", CultureInfo.InvariantCulture)} {Market.Word(Currency)}";
}
/// A finished live price check: what was searched, how many matched, the cheapest listings and a band in one currency.
public record PriceResult(string Url, int Total, List<Listing> Listings, Band? Band, string Basis);
public class RateLimited(int seconds) : Exception($"The trade site asks Ember to wait {seconds} s before searching again.") { public int Seconds { get; } = seconds; }

/// Official PoE 2 trade API, used anonymously: no account, no session cookie.
/// Requests are budgeted against the limits the site returns in X-Rate-Limit headers, so Ember never trips a lockout.
public sealed class Market(HttpClient http, string? cacheFolder = null)
{
    const string Api = "https://www.pathofexile.com/api/trade2/";
    const string Site = "https://www.pathofexile.com/trade2/search/poe2/";
    internal const string Agent = "EmberPoE2/1.0.1 (contact: ember@ritzcar.dev)";
    readonly string folder = cacheFolder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EmberPoE2", "Cache");
    readonly Dictionary<string, Budget> budgets = new() { ["search"] = new([(5, 10), (15, 60), (30, 300)]), ["fetch"] = new([(12, 4), (16, 12), (50, 300)]) };
    readonly Dictionary<string, (DateTime until, PriceResult result)> recent = [];
    Dictionary<string, string>? stats;
    Dictionary<string, string>? currencies;

    /// Sliding-window request budget per policy. Rules start from the documented limits and follow the server's headers.
    sealed class Budget((int max, int period)[] rules)
    {
        (int max, int period)[] limits = rules;
        readonly List<DateTime> sent = [];
        DateTime blocked;
        public int Wait()
        {
            var now = DateTime.UtcNow;
            if (blocked > now) return (int)Math.Ceiling((blocked - now).TotalSeconds);
            int wait = 0;
            foreach (var (max, period) in limits)
            {
                var inside = sent.Where(t => t > now.AddSeconds(-period)).OrderBy(t => t).ToList();
                // Keep one request of headroom in every window: other tools on the same IP share it.
                if (inside.Count >= Math.Max(1, max - 1)) wait = Math.Max(wait, (int)Math.Ceiling((inside[0].AddSeconds(period) - now).TotalSeconds));
            }
            return wait;
        }
        public void Sent() { sent.Add(DateTime.UtcNow); sent.RemoveAll(t => t < DateTime.UtcNow.AddHours(-1)); }
        public void Learn(HttpResponseMessage response)
        {
            if (response.Headers.TryGetValues("X-Rate-Limit-Ip", out var rule))
            {
                var parsed = rule.First().Split(',').Select(r => r.Split(':')).Where(p => p.Length == 3 && int.TryParse(p[0], out _) && int.TryParse(p[1], out _))
                    .Select(p => (int.Parse(p[0]), int.Parse(p[1]))).Where(r => r.Item2 <= 3600).ToArray();
                if (parsed.Length > 0) limits = parsed;
            }
            int timeout = 0;
            if (response.Headers.TryGetValues("X-Rate-Limit-Ip-State", out var state))
                timeout = state.First().Split(',').Select(s => s.Split(':')).Where(p => p.Length == 3).Select(p => int.TryParse(p[2], out var t) ? t : 0).DefaultIfEmpty(0).Max();
            if (response.StatusCode == HttpStatusCode.TooManyRequests && response.Headers.RetryAfter?.Delta is TimeSpan after) timeout = Math.Max(timeout, (int)after.TotalSeconds);
            if (response.StatusCode == HttpStatusCode.TooManyRequests) timeout = Math.Max(timeout, 60);
            if (timeout > 0) blocked = DateTime.UtcNow.AddSeconds(timeout);
        }
    }

    async Task<string> Send(string policy, HttpRequestMessage request, CancellationToken ct)
    {
        var budget = budgets[policy];
        int wait = budget.Wait();
        if (wait > 4) throw new RateLimited(wait);
        if (wait > 0) await Task.Delay(wait * 1000, ct);
        request.Headers.UserAgent.ParseAdd(Agent);
        budget.Sent();
        using var response = await http.SendAsync(request, ct);
        budget.Learn(response);
        if (response.StatusCode == HttpStatusCode.TooManyRequests) throw new RateLimited(budget.Wait());
        if (response.StatusCode == HttpStatusCode.BadRequest)
        {
            var problem = await response.Content.ReadAsStringAsync(ct);
            var message = Regex.Match(problem, "\"message\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value;
            throw new ArgumentException(message == "" ? "The trade site rejected this search." : "Trade site: " + message);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(ct);
    }

    /// Reference data (stat ids, currency names) changes only with patches: cached on disk for three days.
    /// A partial download or hand-edited file must never disable price checks until the TTL expires.
    static bool Readable(string data)
    {
        try { using var _ = JsonDocument.Parse(data); return true; }
        catch (JsonException) { return false; }
    }
    async Task<string> Reference(string name, CancellationToken ct)
    {
        var path = Path.Combine(folder, "trade-" + name + ".json");
        if (File.Exists(path) && File.GetLastWriteTimeUtc(path) > DateTime.UtcNow.AddDays(-3))
        {
            var cached = await File.ReadAllTextAsync(path, ct);
            if (Readable(cached)) return cached;
            try { File.Delete(path); } catch { /* fetch a fresh copy below */ }
        }
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Api + "data/" + name);
            request.Headers.UserAgent.ParseAdd(Agent);
            using var response = await http.SendAsync(request, ct);
            response.EnsureSuccessStatusCode();
            var data = await response.Content.ReadAsStringAsync(ct);
            if (!Readable(data)) throw new InvalidOperationException("The trade site returned unreadable reference data.");
            Directory.CreateDirectory(folder); await File.WriteAllTextAsync(path, data, ct);
            return data;
        }
        catch when (File.Exists(path))
        {
            // Network failed: an older cache is still better than no price check at all.
            var stale = await File.ReadAllTextAsync(path, ct);
            if (Readable(stale)) return stale;
            throw;
        }
    }
    /// Normalized modifier text ("#% to fire resistance") to trade stat id, explicit and implicit.
    public async Task<Dictionary<string, string>> Stats(CancellationToken ct = default)
    {
        if (stats != null) return stats;
        using var doc = JsonDocument.Parse(await Reference("stats", ct));
        var map = new Dictionary<string, string>();
        foreach (var group in doc.RootElement.GetProperty("result").EnumerateArray())
        {
            var kind = group.GetProperty("id").GetString();
            if (kind is not ("explicit" or "implicit" or "pseudo")) continue;
            foreach (var e in group.GetProperty("entries").EnumerateArray())
                map.TryAdd(kind + ":" + Normal(e.GetProperty("text").GetString()!), e.GetProperty("id").GetString()!);
        }
        return stats = map;
    }
    /// Trade currency id ("exalted") to its item name ("Exalted Orb").
    public async Task<Dictionary<string, string>> Currencies(CancellationToken ct = default)
    {
        if (currencies != null) return currencies;
        using var doc = JsonDocument.Parse(await Reference("static", ct));
        var map = new Dictionary<string, string>();
        foreach (var group in doc.RootElement.GetProperty("result").EnumerateArray())
            foreach (var e in group.GetProperty("entries").EnumerateArray())
                if (e.TryGetProperty("id", out var id) && e.TryGetProperty("text", out var text)) map.TryAdd(id.GetString()!, text.GetString()!);
        return currencies = map;
    }
    public static string Normal(string text) => Regex.Replace(Regex.Replace(Regex.Replace(text, @"\[([^\]|]+\|)?([^\]]+)\]", "$2"), @"[+-]?\d+(?:\.\d+)?", "#"), @"\s+", " ").Replace("+#", "#").Trim().ToLowerInvariant();
    /// Same spelling as the figure unit: "exalted", "divine", "chaos"; rarer ids stay as the site names them.
    public static string Word(string currency) => currency switch { "exalted" or "divine" or "chaos" => currency, "alch" => "alchemy", "regal" => "regal", _ => currency };
    public static string Short(string currency) => currency switch { "exalted" => "ex", "divine" => "div", "chaos" => "c", _ => currency };

    /// Filters for one item. Uniques search by name; other gear by base plus its explicit modifiers at a share of their rolled values.
    public static (Dictionary<string, object> query, int mods) Query(Gear g, Dictionary<string, string> index, decimal share = .85m, int need = 0)
    {
        var query = new Dictionary<string, object> { ["status"] = new { option = "online" } };
        var filters = new Dictionary<string, object>();
        if (g.Rarity == "Unique")
        {
            query["name"] = g.Title; query["type"] = g.Base;
            query["filters"] = filters; query["stats"] = new[] { new { type = "and", filters = Array.Empty<object>() } };
            return (query, 0);
        }
        query["type"] = g.Base;
        if (g.Rarity is "Rare" or "Magic" or "Normal") filters["type_filters"] = new { filters = new { rarity = new { option = g.Rarity == "Rare" ? "rare" : "nonunique" } } };
        if (g.Rarity is "Normal" or "Magic" && g.Level > 0) filters["misc_filters"] = new { filters = new { ilvl = new { min = g.Level } } };
        var picked = new List<object>();
        foreach (var r in g.Rolls.Where(r => r.Side is "" or "Prefix" or "Suffix"))
        {
            if (!index.TryGetValue("explicit:" + Normal(Roll.Plain(r.Text)), out var id) || picked.Count >= 6) continue;
            var values = Roll.Values(r.Text);
            if (values.Length == 0) { picked.Add(new { id }); continue; }
            var average = values.Average();
            var threshold = decimal.Floor(average * share);
            // Higher is better for almost every modifier. Downside modifiers ("increased Damage Taken")
            // are the exception: a buyer wants the smallest value, so filter downwards from the roll.
            picked.Add(Gear.IsDownside(r.Text) && average > 0
                ? new { id, value = new { max = threshold } }
                : new { id, value = new { min = threshold } });
        }
        query["filters"] = filters;
        int count = need <= 0 || need >= picked.Count ? 0 : need;
        query["stats"] = count == 0 ? new object[] { new { type = "and", filters = picked } } : new object[] { new { type = "count", value = new { min = count }, filters = picked } };
        return (query, picked.Count);
    }
    public static string Link(string league, Dictionary<string, object> query) =>
        Site + Uri.EscapeDataString(league) + "?q=" + Uri.EscapeDataString(JsonSerializer.Serialize(new { query, sort = new { price = "asc" } }));

    /// Search, then fetch the ten cheapest. Rare gear that finds fewer than five listings tries once more needing one modifier fewer.
    public async Task<PriceResult> Check(Gear g, string league, Dictionary<string, QuoteValue>? rates, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(league)) throw new ArgumentException("Choose a league under Trade first.");
        var key = league + "\0" + g.Raw;
        if (recent.TryGetValue(key, out var hit) && hit.until > DateTime.UtcNow) return hit.result;
        bool indexUnavailable = false;
        Dictionary<string, string> index;
        if (g.Rarity == "Unique") index = new();
        else
        {
            try { index = await Stats(ct); }
            catch (Exception ex) when (ex is not OperationCanceledException) { index = new(); indexUnavailable = true; }
        }
        var (query, mods) = Query(g, index);
        var (id, total, ids) = await Search(league, query, ct);
        string direction = g.Rolls.Any(r => Gear.IsDownside(r.Text)) ? " in the beneficial direction" : " at 85% of their values or more";
        string basis = g.Rarity == "Unique" ? "Same unique, any rolls" : mods == 0 ? (indexUnavailable ? "Same base type · modifier index unavailable" : "Same base type") : (mods == 1 ? "Its modifier" : mods == 2 ? "Both modifiers" : $"All {mods} modifiers") + direction;
        if (total < 5 && mods >= 3 && g.Rarity != "Unique")
        {
            (query, _) = Query(g, index, .85m, mods - 1);
            (id, total, ids) = await Search(league, query, ct);
            basis = $"Any {mods - 1} of {mods} modifiers" + direction;
        }
        var listings = ids.Length == 0 ? [] : await Fetch(id, ids.Take(10).ToArray(), ct);
        Dictionary<string, string> names;
        try { names = await Currencies(ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { names = new() { ["exalted"] = "Exalted Orb", ["divine"] = "Divine Orb", ["chaos"] = "Chaos Orb" }; }
        var result = new PriceResult(Link(league, query), total, listings, Band(listings, rates, names), basis);
        recent[key] = (DateTime.UtcNow.AddMinutes(3), result);
        if (recent.Count > 20) foreach (var old in recent.Where(r => r.Value.until < DateTime.UtcNow).Select(r => r.Key).ToList()) recent.Remove(old);
        return result;
    }
    /// Live listings for a hand-built query (workbench filters, base search).
    public async Task<PriceResult> Run(string league, Dictionary<string, object> query, Dictionary<string, QuoteValue>? rates, string basis, CancellationToken ct = default)
    {
        var (id, total, ids) = await Search(league, query, ct);
        var listings = ids.Length == 0 ? [] : await Fetch(id, ids.Take(10).ToArray(), ct);
        Dictionary<string, string> names;
        try { names = await Currencies(ct); }
        catch { names = new() { ["exalted"] = "Exalted Orb", ["divine"] = "Divine Orb", ["chaos"] = "Chaos Orb" }; }
        return new(Link(league, query), total, listings, Band(listings, rates, names), basis);
    }
    async Task<(string id, int total, string[] ids)> Search(string league, Dictionary<string, object> query, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Api + "search/poe2/" + Uri.EscapeDataString(league))
        {
            Content = new StringContent(JsonSerializer.Serialize(new { query, sort = new { price = "asc" } }), Encoding.UTF8, "application/json")
        };
        using var doc = JsonDocument.Parse(await Send("search", request, ct));
        var root = doc.RootElement;
        return (root.GetProperty("id").GetString()!, root.TryGetProperty("total", out var t) ? t.GetInt32() : 0, root.GetProperty("result").EnumerateArray().Select(e => e.GetString()!).ToArray());
    }
    async Task<List<Listing>> Fetch(string id, string[] ids, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Api + "fetch/" + string.Join(",", ids) + "?query=" + Uri.EscapeDataString(id) + "&realm=poe2");
        return Listings(await Send("fetch", request, ct));
    }
    public static List<Listing> Listings(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var result = new List<Listing>();
        foreach (var row in doc.RootElement.GetProperty("result").EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("listing", out var listing) || !listing.TryGetProperty("price", out var price) || price.ValueKind != JsonValueKind.Object) continue;
            if (!price.TryGetProperty("amount", out var amount) || !amount.TryGetDecimal(out var value) || value <= 0) continue;
            var item = row.GetProperty("item");
            string Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
            var mods = new List<string>();
            foreach (var kind in new[] { "implicitMods", "explicitMods" })
                if (item.TryGetProperty(kind, out var list))
                    foreach (var m in list.EnumerateArray())
                        mods.Add(Regex.Replace(m.ValueKind == JsonValueKind.String ? m.GetString()! : Text(m, "description"), @"\[([^\]|]+\|)?([^\]]+)\]", "$2"));
            var indexed = DateTime.TryParse(Text(listing, "indexed"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var at) ? at.ToLocalTime() : DateTime.MinValue;
            var seller = listing.TryGetProperty("account", out var account) ? Text(account, "name") : "";
            var title = Text(item, "name") is { Length: > 0 } n ? n : Text(item, "typeLine");
            result.Add(new(value, Text(price, "currency"), seller, indexed, title, Text(item, "baseType"), item.TryGetProperty("ilvl", out var lvl) && lvl.TryGetInt32(out var l) ? l : 0, mods));
        }
        return result;
    }
    /// Converts asks through poe.ninja exchange rates, then reports in exalted or divine, whichever reads better.
    public static Band? Band(List<Listing> listings, Dictionary<string, QuoteValue>? rates, Dictionary<string, string> names)
    {
        if (listings.Count == 0) return null;
        decimal? Rate(string currency) => rates != null && names.TryGetValue(currency, out var name) && rates.TryGetValue(name, out var q) ? q.Value : null;
        var common = listings.GroupBy(l => l.Currency).OrderByDescending(g => g.Count()).First().Key;
        if (rates == null || listings.Any(l => Rate(l.Currency) == null))
        {
            // Without rates, only listings in the most common currency can be compared honestly.
            var same = listings.Where(l => l.Currency == common).Select(l => l.Amount).Order().ToArray();
            return same.Length == 0 ? null : Spread(same, names.GetValueOrDefault(common, common));
        }
        var inBase = listings.Select(l => l.Amount * Rate(l.Currency)!.Value).Order().ToArray();
        var divine = Rate("divine"); var exalted = Rate("exalted");
        string unit = divine != null && inBase[inBase.Length / 2] >= divine ? "divine" : exalted != null ? "exalted" : common;
        var scale = Rate(unit) ?? 1;
        return Spread(inBase.Select(v => v / scale).ToArray(), names.GetValueOrDefault(unit, unit));
    }
    static Band Spread(decimal[] values, string unit)
    {
        decimal At(decimal p) { decimal i = (values.Length - 1) * p; int lo = (int)i; return values[lo] + (values[(int)decimal.Ceiling(i)] - values[lo]) * (i - lo); }
        string label = unit.EndsWith(" Orb") ? unit[..^4].ToLowerInvariant() : unit.ToLowerInvariant();
        return new(At(.25m), At(.5m), At(.75m), values.Length, label);
    }
}
