using System.Globalization;
using System.Text.RegularExpressions;
using System.Text.Json;
using System.Net;

namespace Ember;

public record Roll(string Text, string Side = "", string Name = "", int? Tier = null, string Range = "", string Group = "")
{
    static readonly Regex Interval = new(@"\((-?\d+(?:\.\d+)?)\s*[-–—]\s*(-?\d+(?:\.\d+)?)\)");
    static readonly Regex Number = new(@"(?<!\d)-?\d+(?:\.\d+)?");
    public static string Plain(string s) => Regex.Replace(Interval.Replace(s, ""), @"\s*\((implicit|enchant|rune|crafted|fractured|augmented|desecrated)\)", "", RegexOptions.IgnoreCase).Trim();
    public static string Key(string s) => Regex.Replace(Number.Replace(Plain(s), "#"), @"\s+", " ").Trim().ToLowerInvariant();
    public static decimal[] Values(string s) => Number.Matches(Plain(s)).Select(m => decimal.TryParse(m.Value, CultureInfo.InvariantCulture, out var d) ? d : 0).ToArray();
    public static string Ranges(string s) => string.Join(", ", Interval.Matches(s).Select(m => m.Groups[1].Value + "–" + m.Groups[2].Value));
    public string Label => string.Join(" · ", new[] { Side, Tier == null ? "" : "T" + Tier, Name, Range == "" ? "" : "Range " + Range }.Where(v => v != ""));
    public bool Fits(string template)
    {
        var limits = Interval.Matches(template);
        var vals = Values(Text);
        return Key(Interval.Replace(template, "0")) == Key(Text) && limits.Count > 0 && limits.Count == vals.Length && limits.Select((m, i) => decimal.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) <= vals[i] && decimal.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) >= vals[i]).All(x => x);
    }
}
public record RollGrade(Roll Roll, int Percent, decimal Value, decimal Min, decimal Max, bool Inverted);
public record ItemGrade(int Score, int Graded, int Total, List<RollGrade> Rolls);
public record Affix(string Family, string Side, string Name, int Level, string Pattern, int Tier);
public record Gear(string Raw, string Title, string Base, string Rarity, string Class, int Level, int Quantity, List<Roll> Rolls)
{
    public string Slot => Class.ToLowerInvariant() switch
    {
        "rings" or "ring" => "Ring",
        "amulets" or "amulet" => "Amulet",
        "boots" => "Boots",
        "belts" or "belt" => "Belt",
        "gloves" => "Gloves",
        "helmets" => "Helmet",
        "body armours" => "Body",
        "foci" or "shields" or "tower shields" or "crest shields" or "bucklers" or "quivers" => "Off hand",
        "staves" or "quarterstaves" or "bows" or "crossbows" or "spears" or "wands" or "sceptres" or "daggers" or "talismans" or "flails" or "claws" => "Main hand",
        var key when Regex.IsMatch(key, @"(axes|maces|swords)$") => "Main hand",
        _ => ""
    };
    public string Page => Class.Replace(' ', '_');
    public static Gear Read(string raw)
    {
        var title = Context.ItemTitle(raw);
        var parts = raw.Replace("\r", "").Split("--------", StringSplitOptions.TrimEntries);
        var header = parts[0].Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        string type = Regex.Match(header[0], @"^Item Class(?:es)?: (.+)").Groups[1].Value;
        var rarity = header.First(l => l.StartsWith("Rarity: "))[8..].Trim();
        int Int(string pattern, int fallback = 0) => int.TryParse(Regex.Match(raw, pattern).Groups[1].Value.Replace(",", ""), out var n) ? n : fallback;
        int level = Int(@"Item Level: (\d+)"), qty = Int(@"Stack Size: ([\d,]+)", 1);
        var rolls = new List<Roll>();
        foreach (var part in parts.Skip(1))
        {
            string side = "", name = "", group = ""; int? tier = null;
            foreach (string line in part.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.StartsWith('{'))
                {
                    side = Regex.Match(line, @"(?i)\b(Prefix|Suffix|Implicit|Enchant|Rune|Unique)\b").Value;
                    name = Regex.Match(line, "[\"“]([^\"”]+)[\"”]").Groups[1].Value;
                    tier = int.TryParse(Regex.Match(line, @"(?i)tier\s*:?\s*(\d+)").Groups[1].Value, out int n) ? n : null;
                    group = line;
                    continue;
                }
                bool isGrantsSkill = line.StartsWith("Grants Skill:", StringComparison.OrdinalIgnoreCase);
                if (!isGrantsSkill && (Regex.IsMatch(line, @"^(?:[A-Za-z %]+:|Note:|Corrupted$|Mirrored$|Unidentified$|Requires |Place |Right click|Shift click|Stack Size|Talisman Tier)") || line.StartsWith('('))) continue;
                if (!isGrantsSkill && !line.Any(char.IsDigit) && group == "" && !Regex.IsMatch(line, @"(?i)^(?:Players |Monsters |Area |Cannot |Patches of )")) continue;
                var kind = Regex.Match(line, @"(?i)\((implicit|enchant|rune)\)").Groups[1].Value;
                var effectiveSide = kind != "" ? kind : (isGrantsSkill && side == "" ? "Implicit" : side);
                rolls.Add(new(line, effectiveSide, name, tier, Roll.Ranges(line), group));
            }
        }
        return new(raw, title, header.Last(), rarity, type, level, qty, rolls);
    }
    public Gear Resolve(List<Affix> affixes)
    {
        Roll ResolveOne(Roll r)
        {
            if (r.Range != "" && r.Tier != null || r.Side.ToLowerInvariant() is "implicit" or "enchant" or "rune" || Rarity == "Unique") return r;
            var found = affixes.Where(a => (Level == 0 || a.Level <= Level) && (r.Name == "" || a.Name.Equals(r.Name, StringComparison.OrdinalIgnoreCase)) && r.Fits(a.Pattern)).ToArray();
            if (found.Length != 1) return r;
            var a = found[0]; return r with { Side = a.Side, Name = a.Name, Tier = r.Tier ?? a.Tier, Range = Roll.Ranges(a.Pattern), Group = r.Group == "" ? a.Family : r.Group };
        }
        return this with { Rolls = Rolls.Select(ResolveOne).ToList() };
    }
    static readonly Regex GradedRoll = new(@"(?<!\d)(-?\d+(?:\.\d+)?)\s*\((-?\d+(?:\.\d+)?)\s*[-–—]\s*(-?\d+(?:\.\d+)?)\)");
    static readonly Regex InvertedStat = new(@"(?i)(?:increased|more)\s+(?:\w+\s+){0,3}(?:damage taken|cost|cooldown|attribute requirements|mana cost|life cost|spirit reservation)|(?:reduced|less)\s+(?:maximum life|maximum mana|energy shield|armour|evasion|movement speed|attack speed|cast speed|rarity|resistances?)|slower start of energy shield recharge|reduced flask charges gained|less recovery rate");
    /// A modifier where a lower displayed value is better ("increased Damage Taken", "reduced maximum Life").
    /// Kept public so trade filters can choose the beneficial direction instead of always using a minimum.
    public static bool IsDownside(string text) => InvertedStat.IsMatch(Roll.Plain(text));
    /// Local roll grading for unique items copied with Ctrl+Alt+C (which includes exact min–max roll intervals).
    public ItemGrade? Grade()
    {
        if (Rarity != "Unique") return null;
        var graded = new List<RollGrade>();
        int total = 0;
        foreach (var r in Rolls)
        {
            if (r.Side.ToLowerInvariant() is "enchant" or "rune") continue;
            total++;
            var matches = GradedRoll.Matches(r.Text);
            if (matches.Count == 0) continue;
            var plain = Roll.Plain(r.Text);
            bool inverted = InvertedStat.IsMatch(plain);
            var scores = new List<decimal>();
            decimal firstVal = 0, firstMin = 0, firstMax = 0;
            foreach (Match m in matches)
            {
                if (!decimal.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture, out var val)) continue;
                if (!decimal.TryParse(m.Groups[2].Value, CultureInfo.InvariantCulture, out var lo)) continue;
                if (!decimal.TryParse(m.Groups[3].Value, CultureInfo.InvariantCulture, out var hi)) continue;
                var min = Math.Min(lo, hi); var max = Math.Max(lo, hi);
                if (max <= min) continue;
                var pct = Math.Clamp((val - min) / (max - min), 0m, 1m);
                if (inverted) pct = 1m - pct;
                if (scores.Count == 0) { firstVal = val; firstMin = min; firstMax = max; }
                scores.Add(pct);
            }
            if (scores.Count == 0) continue;
            int rollPct = (int)Math.Round(scores.Average() * 100m, MidpointRounding.AwayFromZero);
            graded.Add(new(r, rollPct, firstVal, firstMin, firstMax, inverted));
        }
        if (graded.Count == 0) return null;
        int overall = (int)Math.Round(graded.Average(g => (double)g.Percent), MidpointRounding.AwayFromZero);
        return new(overall, graded.Count, total, graded);
    }
    public Dictionary<string, decimal> Properties()
    {
        var result = new Dictionary<string, decimal>();
        decimal aps = 0, damage = 0;
        foreach (var line in Raw.Replace("\r", "").Split('\n'))
        {
            int colon = line.IndexOf(':');
            if (colon < 0) continue;
            var key = line[..colon];
            var values = Roll.Values(line[(colon + 1)..]);
            if (values.Length == 0) continue;
            if (key == "Attacks per Second") aps = values[0];
            var normalizedKey = key.Equals("Block chance", StringComparison.OrdinalIgnoreCase) ? "Block chance" : key;
            if (normalizedKey is "Armour" or "Energy Shield" or "Evasion Rating" or "Block chance" or "Critical Hit Chance" or "Attacks per Second") result[normalizedKey] = values[0];
            if (key is "Physical Damage" or "Elemental Damage" or "Chaos Damage" or "Fire Damage" or "Cold Damage" or "Lightning Damage")
            {
                if (values.Length % 2 == 0) damage += values.Sum() / 2;
            }
        }
        if (aps > 0 && damage > 0) result["Listed hit DPS"] = Math.Round(aps * damage, 2);
        return result;
    }
    public int QualityPercent()
    {
        var m = Regex.Match(Raw.Replace("\r", ""), @"(?m)^Quality:\s*\+(\d+)%");
        return m.Success && int.TryParse(m.Groups[1].Value, out int q) ? q : 0;
    }
    public bool IsCorrupted() => Regex.IsMatch(Raw.Replace("\r", ""), @"(?m)^Corrupted\s*$");
    public Dictionary<string, decimal> PropertiesAtQuality(int targetQuality = 20)
    {
        var result = Properties();
        int q = QualityPercent();
        if (q < 0 || q >= targetQuality || IsCorrupted()) return result;
        decimal factor = (1m + targetQuality / 100m) / (1m + q / 100m);
        decimal aps = 0, physDamage = 0, nonPhysDamage = 0;
        foreach (var line in Raw.Replace("\r", "").Split('\n'))
        {
            int colon = line.IndexOf(':');
            if (colon < 0) continue;
            var key = line[..colon];
            var values = Roll.Values(line[(colon + 1)..]);
            if (values.Length == 0) continue;
            if (key == "Attacks per Second") aps = values[0];
            if (key == "Physical Damage" && values.Length % 2 == 0) physDamage += values.Sum() / 2;
            if (key is "Elemental Damage" or "Chaos Damage" or "Fire Damage" or "Cold Damage" or "Lightning Damage" && values.Length % 2 == 0)
                nonPhysDamage += values.Sum() / 2;
        }
        if (aps > 0 && physDamage > 0)
        {
            decimal scaledPhys = physDamage * factor;
            result["Listed hit DPS"] = Math.Round(aps * (scaledPhys + nonPhysDamage), 2);
        }
        if (result.TryGetValue("Armour", out var armour)) result["Armour"] = Math.Round(armour * factor, 0, MidpointRounding.AwayFromZero);
        if (result.TryGetValue("Evasion Rating", out var evasion)) result["Evasion Rating"] = Math.Round(evasion * factor, 0, MidpointRounding.AwayFromZero);
        if (result.TryGetValue("Energy Shield", out var es)) result["Energy Shield"] = Math.Round(es * factor, 0, MidpointRounding.AwayFromZero);
        return result;
    }
    public (decimal PhysDps, decimal NonPhysDps) DamageBreakdown(bool normalizeQuality = false)
    {
        decimal aps = 0, physDamage = 0, nonPhysDamage = 0;
        foreach (var line in Raw.Replace("\r", "").Split('\n'))
        {
            int colon = line.IndexOf(':');
            if (colon < 0) continue;
            var key = line[..colon];
            var values = Roll.Values(line[(colon + 1)..]);
            if (values.Length == 0) continue;
            if (key == "Attacks per Second") aps = values[0];
            if (key == "Physical Damage" && values.Length % 2 == 0) physDamage += values.Sum() / 2;
            if (key is "Elemental Damage" or "Chaos Damage" or "Fire Damage" or "Cold Damage" or "Lightning Damage" && values.Length % 2 == 0)
                nonPhysDamage += values.Sum() / 2;
        }
        if (aps <= 0) return (0m, 0m);
        if (normalizeQuality)
        {
            int q = QualityPercent();
            if (q >= 0 && q < 20 && !IsCorrupted())
                physDamage *= (1m + 20m / 100m) / (1m + q / 100m);
        }
        return (Math.Round(aps * physDamage, 2), Math.Round(aps * nonPhysDamage, 2));
    }
    public static string Delta(Gear a, Gear b, bool normalizeQuality = false)
    {
        Dictionary<string, decimal> Totals(Gear g) => g.Rolls.Where(m => Roll.Values(m.Text).Length == 1).GroupBy(m => Roll.Key(m.Text).TrimStart('+', '-')).ToDictionary(gr => gr.Key, gr => gr.Sum(r => Roll.Values(r.Text)[0]));
        var x = Totals(a); var y = Totals(b);
        var diffs = x.Keys.Union(y.Keys).Select(k => (k, v: x.GetValueOrDefault(k) - y.GetValueOrDefault(k))).Where(d => d.v != 0).OrderByDescending(d => Math.Abs(d.v))
            .Select(d => $"{d.v:+0.##;-0.##}" + (d.k.Contains("#%") ? "%" : "") + " " + d.k.Replace("+#", "").Replace("#", "").Replace("%", "").Trim());
        var left = normalizeQuality ? a.PropertiesAtQuality(20) : a.Properties();
        var right = normalizeQuality ? b.PropertiesAtQuality(20) : b.Properties();
        var properties = left.Keys.Union(right.Keys).Select(key => (key, v: left.GetValueOrDefault(key) - right.GetValueOrDefault(key))).Where(d => d.v != 0).Select(d => $"{d.v:+0.##;-0.##} {d.key}");
        return string.Join("\n", properties.Concat(diffs));
    }
    public string Craft(List<Affix> pool)
    {
        if (Regex.IsMatch(Raw, @"(?m)^(Corrupted|Mirrored|Unmodifiable)\s*$")) return "Stop. This item is restricted. Avoid spending ordinary crafting currency on it.";
        if (Raw.Contains("Unidentified")) return "Identify the item before evaluating its modifiers.";
        if (Rarity == "Unique") return "Unique modifiers are fixed. Compare the roll ranges and replacement cost before considering a Divine Orb. A reroll can lower good values.";
        if (Slot == "") return "No ordinary equipment craft is assumed for this item class.";
        int Count(string side) => Rolls.Where(r => r.Side == side).Select(r => r.Group).Distinct().Count();
        int p = Count("Prefix"), s = Count("Suffix");
        bool unknown = Rolls.Any(r => r.Side == "" || r.Side is "Prefix" or "Suffix" && r.Group == "");
        int limit = Rarity == "Magic" ? 1 : 3;
        var result = new List<string>();
        if (Rarity == "Normal") result.Add("Start with an Orb of Transmutation for a low-cost magic base. An Orb of Alchemy goes straight to rare. Pick one route before spending.");
        else
        {
            result.Add($"{p} known {(p == 1 ? "prefix" : "prefixes")} · {s} known {(s == 1 ? "suffix" : "suffixes")}" + (unknown ? " · incomplete data. Copy with Ctrl+Alt+C before spending." : ""));
            if (Rarity == "Magic") result.Add(!unknown && p + s == 1 ? "Use an Orb of Augmentation for the other affix. If both rolls fit, use a Regal Orb to upgrade to rare." : "Keep strong rolls with a Regal Orb if the base warrants the cost.");
            if (Rarity == "Rare") result.Add(unknown ? "Verify open affixes before adding a random modifier." : p + s >= 6 ? "Full rare. Avoid an Exalted Orb. An Orb of Annulment can remove your best roll." : "An Exalted Orb adds a random modifier. Spend only if several available outcomes help your build.");
        }
        if (!unknown && Level > 0) foreach (var side in new[] { "Prefix", "Suffix" })
        {
            if (Count(side) >= limit) continue;
            var targets = pool.Where(a => a.Side == side && a.Level <= Level && !Rolls.Any(r => r.Group == a.Family || r.Name == a.Name || Roll.Key(r.Text) == Roll.Key(Regex.Replace(a.Pattern, @"\([^)]*\)", "0"))))
                .Where(a => Regex.IsMatch(a.Pattern, @"maximum Life|Resistance|Movement Speed|attack speed|Physical Damage|maximum Mana|Skill Gems", RegexOptions.IgnoreCase))
                .GroupBy(a => a.Family).Select(g => g.OrderByDescending(a => a.Level).First()).Take(3).ToList();
            if (targets.Count > 0) result.Add(side + " targets at item level " + Level + ":\n" + string.Join("\n", targets.Select(t => "• " + t.Pattern + " · T" + t.Tier)));
        }
        result.Add("Check the base and special restrictions in game. Stop if your next step costs more than a comparable upgrade.");
        return string.Join("\n\n", result);
    }
}

public partial class Knowledge
{
    public async Task<List<Affix>> Affixes(string page, CancellationToken token)
    {
        if (!Regex.IsMatch(page, @"^[a-zA-Z_]{3,36}$")) return [];
        var html = await Get(Db + page, token);
        var json = Regex.Match(html, @"new ModsView\((\{[^\n]+\})\);").Groups[1].Value;
        if (json == "") return [];
        using var doc = JsonDocument.Parse(json);
        var result = new List<Affix>();
        foreach (var mod in doc.RootElement.GetProperty("normal").EnumerateArray())
        {
            var side = mod.GetProperty("ModGenerationTypeID").ToString();
            if (side is not ("1" or "2")) continue;
            var family = string.Join("/", mod.GetProperty("ModFamilyList").EnumerateArray().Select(v => v.GetString()));
            if (family == "") continue;
            var line = Clean(Regex.Replace(mod.GetProperty("str").ToString(), @"<[^>]*>", ""));
            if (!int.TryParse(mod.GetProperty("Level").ToString(), out var level)) continue;
            result.Add(new(family, side == "1" ? "Prefix" : "Suffix", mod.GetProperty("Name").ToString(), level, line, 0));
        }
        return result.GroupBy(a => (a.Side, a.Family)).SelectMany(g => g.OrderByDescending(a => a.Level).Select((a, i) => a with { Tier = i + 1 })).ToList();
    }
}
