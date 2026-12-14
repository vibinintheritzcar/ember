using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.IO;
using System.Security.Cryptography;
using System.Text;
namespace Ember;

public record QuoteValue(decimal Value, string Unit, int Count = 0, decimal? Change = null, double?[]? Sparkline = null, decimal Volume = 0, string DetailsId = "");
public record RatePoint(DateTime Timestamp, decimal Rate, decimal Volume = 0);
public sealed partial class Knowledge
{
    public async Task<string[]> Leagues(CancellationToken ct = default)
    {
        using var state = JsonDocument.Parse(await Get(Ninja + "api/data/index-state", ct));
        return state.RootElement.GetProperty("economyLeagues").EnumerateArray().Select(l => l.GetProperty("name").GetString()!).ToArray();
    }
    static (decimal? change, double?[]? points) ReadSparkline(JsonElement line)
    {
        if (!line.TryGetProperty("sparkline", out var spark) && !line.TryGetProperty("sparkLine", out spark) || spark.ValueKind != JsonValueKind.Object) return (null, null);
        decimal? change = spark.TryGetProperty("totalChange", out var tc) && tc.ValueKind == JsonValueKind.Number && tc.TryGetDecimal(out var c) ? c : null;
        double?[]? points = null;
        if (spark.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
            points = data.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.Number && e.TryGetDouble(out var d) ? (double?)d : null).ToArray();
        return (change, points);
    }
    public async Task<Dictionary<string, QuoteValue>> Table(string league, string category, CancellationToken ct = default)
    {
        bool exchange = category is "Currency" or "Delirium" or "Essences" or "Breach" or "Fragments" or "Ritual" or "Expedition" or "Runes" or "SoulCores" or "Idols" or "Abyss" or "Verisium" or "Forgemarks" or "UncutGems" or "LineageSupportGems";
        var path = exchange ? "exchange/current" : "stash/current/item";
        var url = Ninja + "api/economy/" + path + "/overview?league=" + Uri.EscapeDataString(league) + "&type=" + Uri.EscapeDataString(category);
        using var doc = JsonDocument.Parse(await Get(url, ct));
        var root = doc.RootElement;
        var unit = root.GetProperty("core").GetProperty("primary").GetString()!;
        var result = new Dictionary<string, QuoteValue>(StringComparer.OrdinalIgnoreCase);
        var names = new Dictionary<string, string>();
        var details = new Dictionary<string, string>();
        if (exchange) foreach (var i in root.GetProperty("items").EnumerateArray())
        {
            var id = i.GetProperty("id").ToString();
            names[id] = i.GetProperty("name").ToString();
            if (i.TryGetProperty("detailsId", out var did) && did.ValueKind == JsonValueKind.String) details[id] = did.GetString()!;
        }
        foreach (var line in root.GetProperty("lines").EnumerateArray())
        {
            if (!line.TryGetProperty("primaryValue", out var price) || price.ValueKind != JsonValueKind.Number || !price.TryGetDecimal(out var amount) || amount <= 0) continue;
            var rawId = line.TryGetProperty("id", out var idEl) ? idEl.ToString() : "";
            var name = exchange ? names.GetValueOrDefault(rawId) : line.GetProperty("name").GetString();
            if (string.IsNullOrEmpty(name)) continue;
            if (line.TryGetProperty("corrupted", out var corrupted) && corrupted.ValueKind == JsonValueKind.True) continue;
            var listings = line.TryGetProperty("listingCount", out var count) && count.TryGetInt32(out var lc) ? lc : 0;
            var volume = line.TryGetProperty("volumePrimaryValue", out var vol) && vol.ValueKind == JsonValueKind.Number && vol.TryGetDecimal(out var v) ? v : 0m;
            var detailsId = exchange ? details.GetValueOrDefault(rawId, "") : (line.TryGetProperty("detailsId", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString()! : "");
            var (change, spark) = ReadSparkline(line);
            if (!result.TryGetValue(name, out var previous) || previous.Count < listings) result[name] = new(amount, unit, listings, change, spark, volume, detailsId);
        }
        return result;
    }
    /// Daily rate history for one currency on poe.ninja's exchange, cached for five minutes.
    public async Task<List<RatePoint>> CurrencyHistory(string league, string detailsId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(league) || string.IsNullOrWhiteSpace(detailsId)) return [];
        var url = Ninja + "api/economy/exchange/current/details?league=" + Uri.EscapeDataString(league) + "&type=Currency&id=" + Uri.EscapeDataString(detailsId);
        using var doc = JsonDocument.Parse(await Get(url, ct));
        var root = doc.RootElement;
        if (!root.TryGetProperty("pairs", out var pairs) || pairs.ValueKind != JsonValueKind.Array) return [];
        var primary = root.TryGetProperty("core", out var core) && core.TryGetProperty("primary", out var pr) ? pr.GetString() ?? "divine" : "divine";
        JsonElement? chosen = null;
        foreach (var pair in pairs.EnumerateArray())
        {
            if (pair.TryGetProperty("id", out var pid) && pid.GetString() == primary) { chosen = pair; break; }
            chosen ??= pair;
        }
        if (chosen is not { } target || !target.TryGetProperty("history", out var history) || history.ValueKind != JsonValueKind.Array) return [];
        var points = new List<RatePoint>();
        foreach (var h in history.EnumerateArray())
        {
            if (!h.TryGetProperty("rate", out var r) || r.ValueKind != JsonValueKind.Number || !r.TryGetDecimal(out var rate) || rate <= 0) continue;
            var ts = h.TryGetProperty("timestamp", out var t) && DateTime.TryParse(t.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var dt) ? dt.ToLocalTime() : DateTime.MinValue;
            var vol = h.TryGetProperty("volumePrimaryValue", out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var dv) ? dv : 0m;
            points.Add(new(ts, rate, vol));
        }
        points.Sort((a, b) => a.Timestamp.CompareTo(b.Timestamp));
        return points;
    }
}

public record TradeStat(string Label, string Id, decimal Minimum);
public record Comparable(decimal Amount, string Unit);
public record Band(decimal Low, decimal Median, decimal High, int Samples, string Currency)
{
    public DateTime At { get; init; } = DateTime.Now;
    public string Describe() => $"{Median:0.####} {Currency} median · {Samples} asks\nMiddle 50%: {Low:0.####}–{High:0.####} {Currency}" + (Samples < 6 ? "\nSmall sample. Check more listings." : "") + $"\nRecorded {At:MMM d, h:mm tt}";
}
public static class Trade
{
    public record CurrencySplit(decimal TotalDivines, decimal TotalExalted, int WholeDivines, int RemainderExalted, decimal ExPerDivine, string SplitText, string EquivalentText);
    public static CurrencySplit SplitCurrency(string input, decimal exPerDivine)
    {
        if (exPerDivine <= 0) throw new ArgumentException("Live Exalted/Divine rate is unavailable.");
        var trimmed = (input ?? "").Trim();
        if (trimmed == "") throw new ArgumentException("Enter an amount, e.g. 2.4 div or 240 ex.");

        decimal divSum = 0m, exSum = 0m;
        bool hasDiv = false, hasEx = false;
        if (Regex.IsMatch(trimmed, @"^\d+(?:\.\d+)?$"))
        {
            if (!decimal.TryParse(trimmed, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d) || d < 0 || d > 100_000_000m)
                throw new ArgumentException("Enter an amount up to 100,000,000, e.g. 2.4 div or 240 ex.");
            divSum = d;
            hasDiv = true;
        }
        else
        {
            if (!Regex.IsMatch(trimmed, @"^\s*\d+(?:\.\d+)?\s*(?:divine|div|d|exalted|ex|e)(?:(?:\s*\+\s*|\s+)\d+(?:\.\d+)?\s*(?:divine|div|d|exalted|ex|e))*\s*$", RegexOptions.IgnoreCase))
                throw new ArgumentException("Use formats like 2.4 div, 240 ex, or 2 div + 40 ex.");
            foreach (Match m in Regex.Matches(trimmed, @"(\d+(?:\.\d+)?)\s*(divine|div|d|exalted|ex|e)\b", RegexOptions.IgnoreCase))
            {
                if (!decimal.TryParse(m.Groups[1].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var val) || val < 0 || val > 100_000_000m)
                    throw new ArgumentException("Enter an amount up to 100,000,000.");
                var unit = char.ToLowerInvariant(m.Groups[2].Value[0]);
                if (unit == 'd') { divSum += val; hasDiv = true; }
                else { exSum += val; hasEx = true; }
                if (divSum > 100_000_000m || exSum > 100_000_000m)
                    throw new ArgumentException("Amount must be 100,000,000 or less.");
            }
        }

        try
        {
            decimal totalDiv = hasDiv && hasEx ? divSum + exSum / exPerDivine : hasDiv ? divSum : exSum / exPerDivine;
            decimal totalEx = hasDiv && hasEx ? divSum * exPerDivine + exSum : hasDiv ? divSum * exPerDivine : exSum;
            if (totalDiv <= 0 || totalEx <= 0) throw new ArgumentException("Enter a positive amount, e.g. 2.4 div or 240 ex.");
            if (totalDiv > 100_000_000m || totalEx > 100_000_000m) throw new ArgumentException("Amount must be 100,000,000 or less.");

            decimal wholeDivDec = Math.Floor(totalDiv);
            decimal remExDec = Math.Round((totalDiv - wholeDivDec) * exPerDivine, MidpointRounding.AwayFromZero);
            decimal roundedRate = Math.Round(exPerDivine, MidpointRounding.AwayFromZero);
            if (roundedRate >= 1m && remExDec >= roundedRate)
            {
                wholeDivDec += Math.Floor(remExDec / roundedRate);
                remExDec %= roundedRate;
            }
            if (wholeDivDec > int.MaxValue || remExDec > int.MaxValue) throw new ArgumentException("Amount is too large.");
            int wholeDiv = (int)wholeDivDec;
            int remEx = (int)remExDec;
            string splitText = wholeDiv > 0 && remEx > 0 ? $"{wholeDiv} div + {remEx} ex" : wholeDiv > 0 ? $"{wholeDiv} div" : $"{remEx} ex";
            string equivalentText = string.Create(CultureInfo.InvariantCulture, $"{totalDiv:0.##} div · {totalEx:0.#} ex (1 div = {exPerDivine:0.#} ex)");
            return new CurrencySplit(totalDiv, totalEx, wholeDiv, remEx, exPerDivine, splitText, equivalentText);
        }
        catch (OverflowException)
        {
            throw new ArgumentException("Amount is too large.");
        }
    }
    static readonly Dictionary<string, string> Ids = new()
    {
        ["# to maximum life"] = "3299347043",
        ["# to maximum mana"] = "1050105434",
        ["#% to cold resistance"] = "4220027924",
        ["#% to fire resistance"] = "3372524247",
        ["#% to lightning resistance"] = "1671376347",
        ["#% to chaos resistance"] = "2923486259",
        ["# to strength"] = "4080418644",
        ["# to intelligence"] = "328541901",
        ["# to dexterity"] = "3261801346",
        ["#% increased movement speed"] = "2250533757",
        ["#% increased attack speed"] = "681332047",
        ["#% increased cast speed"] = "2891184298",
        ["#% increased spell damage"] = "2974417149",
        ["#% increased physical damage"] = "1509134228",
        ["#% increased rarity of items found"] = "3917489142",
        ["#% to all elemental resistances"] = "2901986750"
    };
    /// Explicit modifiers as trade filters at 80% of their rolled value. The live stat index covers every modifier; the built-in table works offline.
    public static IEnumerable<TradeStat> Stats(Gear g, Dictionary<string, string>? index = null)
    {
        foreach (var r in g.Rolls.Where(r => r.Side is "" or "Prefix" or "Suffix"))
        {
            var k = Roll.Key(r.Text).TrimStart('+');
            var values = Roll.Values(r.Text);
            if (values.Length == 0) continue;
            string? id = Ids.TryGetValue(k, out var known) ? "explicit.stat_" + known : index?.GetValueOrDefault("explicit:" + Market.Normal(Roll.Plain(r.Text)));
            if (id != null) yield return new(Roll.Plain(r.Text), id, decimal.Floor(values.Average() * 0.8m));
        }
    }
    /// Computed PoE 2 trade pseudo-stats (total Elemental Resistance, total Attributes) across implicit and explicit rolls.
    public static IEnumerable<TradeStat> PseudoStats(Gear g)
    {
        decimal eleRes = 0, attrs = 0;
        int eleSources = 0, attrSources = 0;
        foreach (var r in g.Rolls)
        {
            var k = Roll.Key(r.Text).TrimStart('+');
            var vals = Roll.Values(r.Text);
            if (vals.Length == 0) continue;
            if (k is "#% to fire resistance" or "#% to cold resistance" or "#% to lightning resistance") { eleRes += vals[0]; eleSources++; }
            else if (k == "#% to all elemental resistances") { eleRes += vals[0] * 3; eleSources += 3; }
            else if (k is "# to strength" or "# to dexterity" or "# to intelligence") { attrs += vals[0]; attrSources++; }
            else if (k == "# to all attributes") { attrs += vals[0] * 3; attrSources += 3; }
        }
        if (eleRes >= 20 || eleSources >= 2) yield return new($"+{eleRes:0.##}% total Elemental Resistance (pseudo)", "pseudo.pseudo_total_elemental_resistance", decimal.Floor(eleRes * 0.8m));
        if (attrs >= 25 || attrSources >= 2) yield return new($"+{attrs:0.##} total to Attributes (pseudo)", "pseudo.pseudo_total_attributes", decimal.Floor(attrs * 0.8m));
    }
    public static string Link(string league, string baseType, string rarity, bool online, int minLevel, decimal maxPrice, string unit, IEnumerable<TradeStat> stats, string unique = "")
    {
        if (string.IsNullOrWhiteSpace(league)) throw new ArgumentException("Choose a league first.");
        var json = JsonSerializer.Serialize(new { query = Query(baseType, rarity, online, minLevel, maxPrice, unit, stats, unique), sort = new { price = "asc" } });
        return "https://www.pathofexile.com/trade2/search/poe2/" + Uri.EscapeDataString(league.Trim()) + "?q=" + Uri.EscapeDataString(json);
    }
    /// The workbench form as a trade query: shared by the browser link and the live search.
    public static Dictionary<string, object> Query(string baseType, string rarity, bool online, int minLevel, decimal maxPrice, string unit, IEnumerable<TradeStat> stats, string unique = "")
    {
        var filters = new Dictionary<string, object>();
        if (rarity != "Any") filters["type_filters"] = new { filters = new { rarity = new { option = rarity.ToLowerInvariant() } } };
        if (minLevel > 0) filters["misc_filters"] = new { filters = new { ilvl = new { min = minLevel } } };
        if (maxPrice > 0) filters["trade_filters"] = new { filters = new { price = new { option = unit, max = maxPrice } } };
        var selected = stats.DistinctBy(s => s.Id).Select(s => new { id = s.Id, value = new { min = s.Minimum } });
        var query = new Dictionary<string, object> { { "status", new { option = online ? "online" : "any" } }, { "filters", filters }, { "stats", new[] { new { type = "and", filters = selected } } } };
        if (!string.IsNullOrWhiteSpace(baseType)) query["type"] = baseType.Trim();
        if (rarity == "Unique" && unique != "") query["name"] = unique;
        return query;
    }
    public static List<Comparable> Parse(string text, string fallback)
    {
        var result = new List<Comparable>();
        var pattern = @"(?i)(?<![\d.+%\-])(\d+(?:\.\d+)?)\s*(?:x\s*)?(divine|exalted|chaos|div|ex|c|d)(?:\s+orbs?)?\b";
        foreach (Match m in Regex.Matches(text, pattern))
        {
            var unit = m.Groups[2].Value.ToLowerInvariant()[0] switch { 'd' => "divine", 'e' => "exalted", _ => "chaos" };
            if (decimal.TryParse(m.Groups[1].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) && v > 0 && v <= 100000000) result.Add(new(v, unit));
        }
        if (result.Count == 0) foreach (var v in Regex.Split(text.Trim(), @"[,;\s]+"))
        {
            if (!decimal.TryParse(v, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) || n <= 0 || n > 100000000) throw new ArgumentException("Paste prices like 5 ex, 8 ex, 10 ex or numbers in the selected currency.");
            result.Add(new(n, fallback));
        }
        return result;
    }
    public static (List<Comparable> prices, int skipped) ListingPrices(string text, string unit, string type, string rarity, int minLevel, IEnumerable<TradeStat> minimums, decimal cap, Dictionary<string, QuoteValue> rates)
    {
        // Repeated English item blocks with a seller note can be copied from listings.
        var rows = Regex.Split(text.Trim(), @"(?m)(?=^Item Class(?:es)?: )").Where(s => s.StartsWith("Item Class")).ToArray();
        if (rows.Length == 0) return (Parse(text, unit), 0);
        var result = new List<Comparable>();
        foreach (var row in rows)
        {
            Gear gear;
            try { gear = Gear.Read(row.Trim()); } catch (ArgumentException) { continue; }
            if (type != "" && !gear.Base.Equals(type, StringComparison.OrdinalIgnoreCase) || rarity != "Any" && gear.Rarity != rarity || gear.Level < minLevel) continue;
            var mods = Stats(gear).ToList();
            if (minimums.Any(s => !mods.Any(m => m.Id == s.Id && Roll.Values(m.Label)[0] >= s.Minimum))) continue;
            var price = Regex.Match(row, @"(?im)^(?:Note:\s*)?~(?:b/o|price)\s+(\d+(?:\.\d+)?)\s+(divine|chaos|exalted|div|ex|c)\b");
            if (!price.Success) continue;
            var parsed = Parse(price.Groups[1].Value + " " + price.Groups[2].Value, unit).Single();
            if (cap > 0 && ConvertPrice(parsed, unit, rates) > cap) continue;
            result.Add(parsed);
        }
        return (result, rows.Length - result.Count);
    }
    static decimal ConvertPrice(Comparable sample, string target, Dictionary<string, QuoteValue> rates)
    {
        decimal Rate(string u) => rates.TryGetValue(char.ToUpperInvariant(u[0]) + u[1..] + " Orb", out var q) ? q.Value : throw new ArgumentException("Live conversion unavailable. Use prices in a single currency.");
        return sample.Unit == target ? sample.Amount : sample.Amount * Rate(sample.Unit) / Rate(target);
    }
    public static Band Estimate(List<Comparable> samples, string target, Dictionary<string, QuoteValue> rates)
    {
        var values = samples.Select(s => ConvertPrice(s, target, rates)).Order().ToArray();
        if (values.Length < 3) throw new ArgumentException("Use at least three comparable asking prices.");
        decimal Percent(decimal p)
        {
            decimal at = (values.Length - 1) * p; int lo = (int)at;
            return values[lo] + (values[(int)decimal.Ceiling(at)] - values[lo]) * (at - lo);
        }
        return new(Percent(.25m), Percent(.50m), Percent(.75m), values.Length, target);
    }
}

public record Holding(string Name, string Category, int Count, decimal? Manual = null);
public record Snapshot(DateTime At, decimal Total, string Unit, int Missing, List<Holding> Contents, List<decimal?>? Values = null);
public record SavedSearch(string Id, string Name, string BaseType, string Rarity, int MinLevel, decimal MaxPrice, string Unit, bool Online, List<TradeStat> Stats, string Unique = "", DateTime? SavedAt = null)
{
    public string Summary()
    {
        var parts = new List<string>();
        if (BaseType != "") parts.Add(BaseType);
        if (Rarity != "" && Rarity != "Any") parts.Add(Rarity);
        if (MinLevel > 0) parts.Add($"iLvl {MinLevel}+");
        if (MaxPrice > 0) parts.Add($"≤ {MaxPrice:0.##} {Market.Short(Unit)}");
        if (Stats.Count > 0) parts.Add(Stats.Count == 1 ? "1 mod" : $"{Stats.Count} mods");
        return parts.Count == 0 ? "Any item" : string.Join(" · ", parts);
    }
}
public class Inventory
{
    public Dictionary<string, string> Equipped { get; set; } = [];
    public List<Holding> Stash { get; set; } = [];
    public List<Snapshot> History { get; set; } = [];
    public Dictionary<string, Band> Bands { get; set; } = [];
    public Dictionary<string, List<Band>> PriceHistory { get; set; } = [];
    public List<SavedSearch> Searches { get; set; } = [];
    public HashSet<string> CampaignDone { get; set; } = [];
    public HashSet<string> AtlasDone { get; set; } = [];
    public HashSet<string> MutedHazards { get; set; } = [];
    public void SaveSearch(SavedSearch search)
    {
        int i = Searches.FindIndex(s => s.Name.Equals(search.Name, StringComparison.OrdinalIgnoreCase));
        if (i >= 0) Searches[i] = search;
        else Searches.Insert(0, search);
        if (Searches.Count > 30) Searches.RemoveRange(30, Searches.Count - 30);
    }
    public bool RemoveSearch(string id) => Searches.RemoveAll(s => s.Id == id) > 0;
    public void RecordBand(string identity, Band band)
    {
        Bands[identity] = band;
        if (!PriceHistory.TryGetValue(identity, out var list)) PriceHistory[identity] = list = [];
        var last = list.LastOrDefault();
        if (last != null && last.Median == band.Median && last.Currency == band.Currency && last.Samples == band.Samples && (band.At - last.At).TotalMinutes < 10)
            list[^1] = band;
        else list.Add(band);
        if (list.Count > 20) list.RemoveRange(0, list.Count - 20);
    }
    public static string Location(string character, string league)
    {
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(character + "\0" + league)));
        return Path.Combine(Profile.StorageFolder, "Inventory", key + ".json");
    }
    /// Set when a corrupt inventory was recovered or preserved. The workbench shows it once.
    public static string LastNotice { get; private set; } = "";
    static Inventory? TryRead(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var text = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(text)) return null;
            var inventory = JsonSerializer.Deserialize<Inventory>(text);
            if (inventory == null) return null;
            inventory.Equipped ??= [];
            inventory.Stash ??= [];
            inventory.History ??= [];
            inventory.Bands ??= [];
            inventory.PriceHistory ??= [];
            inventory.Searches ??= [];
            inventory.CampaignDone ??= [];
            inventory.AtlasDone ??= [];
            inventory.MutedHazards ??= [];
            return inventory;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }
    static void TryCopy(string from, string to)
    {
        try { File.Copy(from, to, true); } catch { /* a backup must never block trading */ }
    }
    public static Inventory Read(string path)
    {
        LastNotice = "";
        var primary = TryRead(path);
        if (primary != null)
        {
            TryCopy(path, path + ".bak");
            return primary;
        }
        var backup = TryRead(path + ".bak");
        if (backup != null)
        {
            LastNotice = "Saved inventory was recovered from the last good backup.";
            TryCopy(path + ".bak", path);
            return backup;
        }
        if (File.Exists(path) || File.Exists(path + ".bak"))
        {
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            try { if (File.Exists(path)) File.Move(path, path + ".corrupt-" + stamp, true); } catch { }
            try { if (File.Exists(path + ".bak")) File.Move(path + ".bak", path + ".corrupt-" + stamp + ".bak", true); } catch { }
            LastNotice = "Saved inventory could not be read. A copy was kept beside it.";
        }
        return new();
    }
    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (File.Exists(path)) TryCopy(path, path + ".bak");
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(this));
        File.Move(path + ".tmp", path, true);
    }
    public static string Identity(Gear g) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(g.Raw)));
    public void Add(Holding row)
    {
        int i = Stash.FindIndex(h => h.Name.Equals(row.Name, StringComparison.OrdinalIgnoreCase) && h.Category == row.Category);
        if (i < 0) Stash.Add(row); else Stash[i] = Stash[i] with { Count = checked(Stash[i].Count + row.Count), Manual = row.Manual ?? Stash[i].Manual };
    }
    public static Holding FromItem(Gear gear, decimal? manual = null) => new(gear.Title, gear.Rarity == "Unique" ? Knowledge.Category(gear.Raw) : Knowledge.IsExchangeItem(gear) ? Knowledge.ExchangeCategoriesFor(gear)[0] : "Manual", gear.Quantity, manual);
    public Snapshot Value(Dictionary<string, Dictionary<string, QuoteValue>> tables, string unit)
    {
        decimal sum = 0; int missing = 0; var amounts = new List<decimal?>();
        foreach (var h in Stash)
        {
            var q = tables.GetValueOrDefault(h.Category)?.GetValueOrDefault(h.Name);
            decimal? value = h.Manual ?? (q != null && q.Unit == unit ? q.Value : null);
            amounts.Add(value * h.Count);
            if (value != null) sum += value.Value * h.Count;
            else missing++;
        }
        return new(DateTime.Now, sum, unit, missing, [.. Stash], amounts);
    }
}
