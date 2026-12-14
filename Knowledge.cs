using HtmlAgilityPack;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Collections.Concurrent;

namespace Ember;

public record Source(string Title, string Url, string Text);
public sealed partial class Knowledge(HttpClient http)
{
    private const string Db = "https://poe2db.tw/us/";
    private const string Wiki = "https://www.poe2wiki.net/";
    private const string Ninja = "https://poe.ninja/poe2/";
    private readonly ConcurrentDictionary<string, (DateTime time, string data)> cache = new();
    public record Entry(string label, string value, string desc);
    private async Task<string> Get(string url, CancellationToken ct)
    {
        if (cache.TryGetValue(url, out var found) && found.time > DateTime.UtcNow) return found.data;
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.UserAgent.ParseAdd(Ember.Market.Agent);
        using var response = await http.SendAsync(req, ct);
        response.EnsureSuccessStatusCode();
        string data = await response.Content.ReadAsStringAsync(ct);
        if (cache.Count > 36) cache.Clear();
        cache[url] = (DateTime.UtcNow.AddMinutes(url.StartsWith(Ninja) ? 5 : 30), data);
        return data;
    }
    static string Clean(string s) => Regex.Replace(HtmlEntity.DeEntitize(s), @"\s+", " ").Trim();
    static string Cut(string s, int n) => s.Length > n ? s[..n] : s;
    static HtmlDocument Parse(string s) { var doc = new HtmlDocument(); doc.LoadHtml(s); return doc; }
    public static string WikiSearch(string topic) => Wiki + "wiki/Special:Search?search=" + Uri.EscapeDataString(topic);
    public async Task<Source?> WikiPage(string title, CancellationToken ct)
    {
        var data = await Get(Wiki + "api.php?action=query&prop=extracts&exintro=1&explaintext=1&redirects=1&format=json&formatversion=2&titles=" + Uri.EscapeDataString(title), ct);
        if (!data.TrimStart().StartsWith('{')) return null;
        using var doc = JsonDocument.Parse(data);
        var page = doc.RootElement.GetProperty("query").GetProperty("pages")[0];
        if (!page.TryGetProperty("extract", out var extract) || string.IsNullOrWhiteSpace(extract.GetString())) return null;
        var name = page.GetProperty("title").GetString()!;
        return new("PoE 2 Wiki · " + name, Wiki + "wiki/" + Uri.EscapeDataString(name.Replace(' ', '_')), Cut(Clean(extract.GetString()!), 1300));
    }
    public async Task<List<Entry>> Catalog(CancellationToken ct)
    {
        var home = await Get(Db, ct);
        var script = Regex.Match(home, @"https://cdn\.poe2db\.tw/js/poedb_header\.[a-z0-9]+\.js").Value;
        if (script == "") return [];
        var index = Regex.Match(await Get(script, ct), @"autocompletecb_us\.[a-z0-9]+\.json").Value;
        if (index == "") return [];
        return JsonSerializer.Deserialize<List<Entry>>(await Get("https://cdn.poe2db.tw/json/" + index, ct)) ?? [];
    }
    public static List<Entry> Match(List<Entry> entries, string question, string context)
    {
        var query = " " + Regex.Replace(question.ToLowerInvariant(), @"[^\p{L}\d]+", " ") + " ";
        var extra = " " + Regex.Replace(context.ToLowerInvariant(), @"[^\p{L}\d]+", " ") + " ";
        var result = new List<(Entry entry, int score)>();
        foreach (var e in entries)
        {
            if (string.IsNullOrWhiteSpace(e.label) || e.label.Trim().Length < 4 || e.label.Length > 80 || !Regex.IsMatch(e.value, @"^[a-zA-Z0-9_%'.-]+$")) continue;
            var key = Regex.Replace(e.label.ToLowerInvariant(), @"[^\p{L}\d]+", " ").Trim();
            if (key.Length < 4 || key is "skill" or "support" or "level" or "attack" or "damage" or "boss" or "quest" or "area" or "item" or "with" or "what") continue;
            int score = query.Contains(" " + key + " ") ? 300 : extra.Contains(" " + key + " ") ? 120 : 0;
            if (score == 0 && key.StartsWith("the ") && query.Contains(" " + key[4..] + " ")) score = 305;
            if (score == 0 && e.desc == "Monster" && key.Split(' ')[0].Length >= 5 && query.Contains(" " + key.Split(' ')[0] + " ")) score = 300;
            if (score > 0) result.Add((e, score + key.Length));
        }
        var best = new List<Entry>();
        foreach (var pair in result.OrderByDescending(e => e.score))
            if (!best.Any(b => b.label.Contains(pair.entry.label, StringComparison.OrdinalIgnoreCase)) && best.Count < 3) best.Add(pair.entry);
        return best;
    }
    public async Task<Source?> DbPage(Entry e, CancellationToken ct)
    {
        if (!Regex.IsMatch(e.value, @"^[a-zA-Z0-9_%'.-]+$")) return null;
        var doc = Parse(await Get(Db + e.value, ct));
        var root = doc.DocumentNode.SelectSingleNode("//*[contains(@class,'tab-pane') and contains(@class,'active')]") ?? doc.DocumentNode.SelectSingleNode("//*[contains(@class,'card mb-2')]/..");
        if (root == null) return null;
        var body = Clean(string.Join(' ', root.Descendants("#text").Where(n => n.ParentNode?.Name is not ("script" or "style")).Select(n => n.InnerText)));
        if (body.Length < 30) return null;
        return new("PoE2DB · " + e.label, Db + e.value, Cut(body, 1600));
    }
    public async Task<Source?> Skills(string tag, CancellationToken ct)
    {
        var doc = Parse(await Get(Db + "Skill_Gems", ct));
        var rows = doc.DocumentNode.Descendants("tr").Where(n => n.GetAttributeValue("data-filters", "").Contains(tag, StringComparison.OrdinalIgnoreCase))
            .Select(n => Clean(string.Join(" ", n.Descendants("#text").Select(t => t.InnerText)))).Where(t => t.Length > 10)
            .OrderBy(t => int.TryParse(Regex.Match(t, @"\((\d+)\)").Groups[1].Value, out int tier) ? tier : 99).Take(10).Select(t => Cut(t, 200));
        var summary = string.Join("\n", rows);
        return summary.Length == 0 ? null : new("Skill gems · " + tag, Db + "Skill_Gems", "Numbers in parentheses indicate gem tiers, not character levels.\n" + summary);
    }
    public async Task<Source?> Patch(string terms, CancellationToken ct)
    {
        var home = await Get(Db, ct);
        string version = Regex.Match(home, @"href=""(?:/us/)?(Version_\d+\.\d+\.\d+[a-z]?)""").Groups[1].Value;
        if (version == "") return null;
        var root = Parse(await Get(Db + version, ct)).DocumentNode.SelectSingleNode("//*[contains(@class,'markContent') or @id='markContent']");
        if (root == null) return null;
        var words = Regex.Matches(terms.ToLowerInvariant(), @"[a-z]{4,}").Select(m => m.Value).Where(w => w is not ("what" or "this" or "that" or "with" or "patch" or "from" or "should" or "which" or "have" or "does" or "level" or "about")).Distinct().Take(18).ToArray();
        var lines = root.Descendants().Where(n => n.Name is "li" or "p").Select(n => Clean(n.InnerText)).Where(t => t.Length > 25 && t.Length < 900).ToList();
        var best = lines.OrderByDescending(s => words.Count(w => s.Contains(w, StringComparison.OrdinalIgnoreCase))).Take(6);
        return lines.Count == 0 ? null : new("Patch " + version[8..] + " · PoE2DB", Db + version, Cut(string.Join("\n", best), 2000));
    }
    public static bool IsExchangeItem(Gear gear)
    {
        if (gear.Rarity is "Magic" or "Rare" or "Unique") return false;
        if (gear.Rarity is "Currency" or "Stackable Currency") return true;
        var cls = gear.Class;
        if (cls.Contains("Currency", StringComparison.OrdinalIgnoreCase)
            || cls.Contains("Map Fragment", StringComparison.OrdinalIgnoreCase)
            || cls.Contains("Splinter", StringComparison.OrdinalIgnoreCase)
            || cls.Contains("Vault Key", StringComparison.OrdinalIgnoreCase)
            || cls.Contains("Omen", StringComparison.OrdinalIgnoreCase)
            || cls.Contains("Rune", StringComparison.OrdinalIgnoreCase)
            || cls.Contains("Soul Core", StringComparison.OrdinalIgnoreCase)
            || cls.Contains("Socketable", StringComparison.OrdinalIgnoreCase)
            || cls.Contains("Idol", StringComparison.OrdinalIgnoreCase)
            || cls.Contains("Expedition", StringComparison.OrdinalIgnoreCase)
            || cls.Contains("Uncut", StringComparison.OrdinalIgnoreCase)
            || cls.Contains("Lineage", StringComparison.OrdinalIgnoreCase)
            || cls.Contains("Verisium", StringComparison.OrdinalIgnoreCase)
            || cls.Contains("Forgemark", StringComparison.OrdinalIgnoreCase))
            return true;
        if (gear.Rarity == "Normal" && gear.Slot == "")
        {
            var t = gear.Title;
            if (t.EndsWith(" Splinter", StringComparison.OrdinalIgnoreCase)
                || t.StartsWith("Liquid ", StringComparison.OrdinalIgnoreCase)
                || t.Contains(" Liquid ", StringComparison.OrdinalIgnoreCase)
                || t.StartsWith("Distilled ", StringComparison.OrdinalIgnoreCase)
                || t.Contains("Essence of ", StringComparison.OrdinalIgnoreCase)
                || t.EndsWith(" Catalyst", StringComparison.OrdinalIgnoreCase)
                || t.EndsWith(" Fragment", StringComparison.OrdinalIgnoreCase)
                || t.StartsWith("Omen of ", StringComparison.OrdinalIgnoreCase)
                || t.Contains("Soul Core", StringComparison.OrdinalIgnoreCase)
                || t.EndsWith(" Rune", StringComparison.OrdinalIgnoreCase)
                || t.Contains(" Rune of ", StringComparison.OrdinalIgnoreCase)
                || t.EndsWith(" Idol", StringComparison.OrdinalIgnoreCase)
                || t.StartsWith("Idol of ", StringComparison.OrdinalIgnoreCase)
                || t.Contains("Jawbone", StringComparison.OrdinalIgnoreCase)
                || t.Contains("Collarbone", StringComparison.OrdinalIgnoreCase)
                || t.Contains("Cranium", StringComparison.OrdinalIgnoreCase)
                || t.EndsWith(" Rib", StringComparison.OrdinalIgnoreCase)
                || t.EndsWith("'s Gaze", StringComparison.OrdinalIgnoreCase)
                || t.EndsWith(" Flux", StringComparison.OrdinalIgnoreCase)
                || t.Equals("Expedition Logbook", StringComparison.OrdinalIgnoreCase)
                || t.Equals("Exotic Coinage", StringComparison.OrdinalIgnoreCase)
                || t.StartsWith("Uncut ", StringComparison.OrdinalIgnoreCase)
                || t.Contains("Lineage", StringComparison.OrdinalIgnoreCase)
                || t.Contains("Verisium", StringComparison.OrdinalIgnoreCase)
                || t.Contains("Forgemark", StringComparison.OrdinalIgnoreCase)
                || t.EndsWith(" Artifact", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
    public static string[] ExchangeCategoriesFor(Gear gear)
    {
        var t = gear.Title;
        var cls = gear.Class;
        if (t.StartsWith("Liquid ", StringComparison.OrdinalIgnoreCase)
            || t.Contains(" Liquid ", StringComparison.OrdinalIgnoreCase)
            || t.StartsWith("Distilled ", StringComparison.OrdinalIgnoreCase))
            return ["Delirium", "Currency"];
        if (t.Contains("Essence of ", StringComparison.OrdinalIgnoreCase))
            return ["Essences", "Currency"];
        if (t.StartsWith("Omen of ", StringComparison.OrdinalIgnoreCase)
            || cls.Contains("Omen", StringComparison.OrdinalIgnoreCase))
            return ["Ritual", "Currency"];
        if (t.StartsWith("Uncut ", StringComparison.OrdinalIgnoreCase)
            || cls.Contains("Uncut", StringComparison.OrdinalIgnoreCase))
            return ["UncutGems", "Currency"];
        if (t.Contains("Lineage", StringComparison.OrdinalIgnoreCase)
            || cls.Contains("Lineage", StringComparison.OrdinalIgnoreCase))
            return ["LineageSupportGems", "UncutGems", "Currency"];
        if (t.Contains("Verisium", StringComparison.OrdinalIgnoreCase)
            || cls.Contains("Verisium", StringComparison.OrdinalIgnoreCase))
            return ["Verisium", "Currency"];
        if (t.Contains("Soul Core", StringComparison.OrdinalIgnoreCase)
            || cls.Contains("Soul Core", StringComparison.OrdinalIgnoreCase))
            return ["SoulCores", "Runes", "Currency"];
        if (t.EndsWith(" Rune", StringComparison.OrdinalIgnoreCase)
            || t.Contains(" Rune of ", StringComparison.OrdinalIgnoreCase)
            || cls.Contains("Rune", StringComparison.OrdinalIgnoreCase)
            || cls.Contains("Socketable", StringComparison.OrdinalIgnoreCase))
            return ["Runes", "SoulCores", "Currency"];
        if (t.EndsWith(" Idol", StringComparison.OrdinalIgnoreCase)
            || t.StartsWith("Idol of ", StringComparison.OrdinalIgnoreCase)
            || cls.Contains("Idol", StringComparison.OrdinalIgnoreCase))
            return ["Idols", "Currency"];
        if (t.Contains("Jawbone", StringComparison.OrdinalIgnoreCase)
            || t.Contains("Collarbone", StringComparison.OrdinalIgnoreCase)
            || t.Contains("Cranium", StringComparison.OrdinalIgnoreCase)
            || t.EndsWith(" Rib", StringComparison.OrdinalIgnoreCase)
            || t.EndsWith("'s Gaze", StringComparison.OrdinalIgnoreCase))
            return ["Abyss", "Currency"];
        if (t.EndsWith(" Flux", StringComparison.OrdinalIgnoreCase)
            || t.Equals("Expedition Logbook", StringComparison.OrdinalIgnoreCase)
            || t.Equals("Exotic Coinage", StringComparison.OrdinalIgnoreCase)
            || t.EndsWith(" Artifact", StringComparison.OrdinalIgnoreCase)
            || cls.Contains("Expedition", StringComparison.OrdinalIgnoreCase))
            return ["Expedition", "Currency"];
        if (t.Contains("Breach", StringComparison.OrdinalIgnoreCase) || t.Contains("Catalyst", StringComparison.OrdinalIgnoreCase))
            return ["Breach", "Fragments", "Currency"];
        if (t.Contains("Simulacrum", StringComparison.OrdinalIgnoreCase)
            || t.Contains("Splinter", StringComparison.OrdinalIgnoreCase)
            || t.Contains("Fragment", StringComparison.OrdinalIgnoreCase)
            || cls.Contains("Map Fragment", StringComparison.OrdinalIgnoreCase))
            return ["Fragments", "Breach", "Delirium", "Currency"];
        return ["Currency", "Delirium", "Essences", "Breach", "Fragments", "Ritual", "Expedition", "Runes", "SoulCores", "Idols", "Abyss", "Verisium", "Forgemarks", "UncutGems", "LineageSupportGems"];
    }
    public static string Category(string raw)
    {
        if (!raw.Contains("Rarity: Unique")) return "Currency";
        var type = raw.Split('\n')[0].ToLowerInvariant();
        if (Regex.IsMatch(type, "amulet|ring|belt")) return "UniqueAccessories";
        if (Regex.IsMatch(type, "helmet|armour|boot|glove|shield|focus|foci|buckler")) return "UniqueArmours";
        if (type.Contains("jewel")) return "UniqueJewels";
        if (type.Contains("flask")) return "UniqueFlasks";
        if (type.Contains("charm")) return "UniqueCharms";
        if (type.Contains("relic")) return "UniqueSanctumRelics";
        if (type.Contains("tablet")) return "UniqueTablets";
        return "UniqueWeapons";
    }
    public async Task<Source?> Market(string name, string league, CancellationToken ct, string category = "Currency")
    {
        using var state = JsonDocument.Parse(await Get(Ninja + "api/data/index-state", ct));
        var leagues = state.RootElement.GetProperty("economyLeagues").EnumerateArray();
        var chosen = leagues.FirstOrDefault(l => league == "" || l.GetProperty("name").GetString() == league);
        if (chosen.ValueKind != JsonValueKind.Object) return null;
        string slug = chosen.GetProperty("url").GetString()!;
        league = chosen.GetProperty("name").GetString()!;
        if (category != "Currency")
        {
            using var uniques = JsonDocument.Parse(await Get(Ninja + "api/economy/stash/current/item/overview?league=" + Uri.EscapeDataString(league) + "&type=" + Uri.EscapeDataString(category), ct));
            var data = uniques.RootElement;
            var matches = data.GetProperty("lines").EnumerateArray().Where(l => string.Equals(l.GetProperty("name").GetString(), name, StringComparison.OrdinalIgnoreCase)).Take(6).ToList();
            if (matches.Count == 0) return null;
            var primary = data.GetProperty("core").GetProperty("primary").GetString();
            var quotes = matches.Select(l => $"{l.GetProperty("detailsId")}: {l.GetProperty("primaryValue")} {primary} ({l.GetProperty("listingCount")} listings)");
            var section = category switch { "UniqueAccessories" => "unique-accessories", "UniqueArmours" => "unique-armours", "UniqueJewels" => "unique-jewels", "UniqueCharms" => "unique-charms", "UniqueFlasks" => "unique-flasks", "UniqueTablets" => "unique-tablets", "UniqueSanctumRelics" => "unique-relics", _ => "unique-weapons" };
            return new("poe.ninja · " + league, Ninja + "economy/" + slug + "/" + section + "/" + matches[0].GetProperty("detailsId").GetString(),
                $"{name} · {league}\n" + string.Join("\n", quotes) + "\nListing estimates only. Verify rolls and variants.");
        }
        using var doc = JsonDocument.Parse(await Get(Ninja + "api/economy/exchange/current/overview?league=" + Uri.EscapeDataString(league) + "&type=Currency", ct));
        var root = doc.RootElement;
        var item = root.GetProperty("items").EnumerateArray().FirstOrDefault(i => string.Equals(i.GetProperty("name").GetString(), name, StringComparison.OrdinalIgnoreCase));
        if (item.ValueKind != JsonValueKind.Object) return null;
        var id = item.GetProperty("id").GetString();
        var unit = root.GetProperty("core").GetProperty("primary").GetString();
        var line = root.GetProperty("lines").EnumerateArray().FirstOrDefault(l => l.GetProperty("id").GetString() == id);
        if (line.ValueKind != JsonValueKind.Object) return null;
        return new("poe.ninja · " + league, Ninja + "economy/" + slug + "/currency/" + item.GetProperty("detailsId").GetString(), $"Exchange estimate for 1 {name}: {line.GetProperty("primaryValue")} {unit} in {league}. Quote fetched within five minutes. No guaranteed sale price.");
    }
    static async Task<T?> Try<T>(Task<T> work, CancellationToken ct) where T : class?
    {
        try { return await work; } catch (Exception ex) when (ex is not OutOfMemoryException) { ct.ThrowIfCancellationRequested(); return null; }
    }
    public async Task<List<Source>> Lookup(string q, string context, string area, string item, string league, CancellationToken ct, string category = "Currency")
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        var token = timeout.Token;
        var patch = Try(Patch(q + " " + context, token), ct);
        var entries = await Try(Catalog(token), ct) ?? [];
        var topics = Match(entries, q, item + " " + context);
        if (item != "" && !topics.Any(t => t.label == item) && item.Length < 80 && !item.Contains('\n'))
        {
            var match = entries.FirstOrDefault(t => t.label.Equals(item, StringComparison.OrdinalIgnoreCase));
            if (match != null) topics.Insert(0, match);
        }
        if (area != "" && Regex.IsMatch(area, @"^[\p{L} '’-]+$") && !topics.Any(t => t.label == area))
            topics.Add(new(area, Uri.EscapeDataString(area.Replace(' ', '_')), "Area"));
        if (topics.Count == 0 && q.Contains("crossbow", StringComparison.OrdinalIgnoreCase)) topics.Add(new("Crossbows", "Crossbows", "Weapons"));
        if (q.Contains("craft", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var reagent in entries.Where(e => e.label is "Exalted Orb" or "Regal Orb" or "Orb of Alchemy"))
                if (topics.Count < 5 && !topics.Contains(reagent)) topics.Add(reagent);
        }
        var tasks = topics.Take(5).Select(t => Try(DbPage(t, token), ct)).ToList();
        foreach (var topic in topics.Take(2)) tasks.Add(Try(WikiPage(topic.label, token), ct));
        string currency = item != "" ? item : topics.FirstOrDefault(t => t.desc.Contains("Currency") && q.Contains(t.label, StringComparison.OrdinalIgnoreCase))?.label ?? "";
        if (currency != "")
            tasks.Add(Try(Market(currency, league, token, category), ct));
        var tag = Regex.Match(q, @"\b(Crossbow|Bow|Mace|Quarterstaff|Wand|Spear|Grenade|Minion|Spell|Lightning|Fire|Cold|Chaos|Poison)s?\b", RegexOptions.IgnoreCase);
        if (tag.Success) tasks.Add(Try(Skills(tag.Groups[1].Value, token), ct));
        tasks.Add(patch);
        var found = await Task.WhenAll(tasks);
        ct.ThrowIfCancellationRequested();
        return found.OfType<Source>().ToList();
    }
}


