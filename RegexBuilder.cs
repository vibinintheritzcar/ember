namespace Ember;

public record RegexOption(string Id, string Label, string Token, bool DefaultOn = false);
public record RegexPreset(string Id, string Name, string Mode, string[] SelectedIds, string CustomFilter = "");

/// Builds copy-pasteable Path of Exile 2 stash & vendor search regexes (250-character game limit).
public static class RegexBuilder
{
    public const int MaxLength = 250;

    public static readonly RegexOption[] WaystoneAvoid =
    [
        new("maxres", "-Max resistances", "maximum.*res", true),
        new("noregen", "No regen", "regenerat", true),
        new("noleech", "No leech", "leech", true),
        new("pen", "Penetration", "penetrat", false),
        new("curse", "Curses (Ele Weak / Temp Chains)", "cursed with", false),
        new("crit", "Monster crit", "critical", false),
        new("extra", "Extra elemental/chaos dmg", "as extra", false),
        new("proj", "Additional projectiles", "additional proj", false),
        new("ground", "Burning/shocked ground", "ground", false),
        new("reflect", "Reflect", "reflect", false),
        new("recovery", "Less recovery rate", "less recovery", false),
        new("cooldown", "Reduced cooldown recovery", "cooldown", false),
    ];

    public static readonly RegexOption[] WaystoneJuice =
    [
        new("rarity", "Item rarity", "rarity of items", true),
        new("quant", "Item quantity", "quantity of items", true),
        new("pack", "Pack size", "pack size", false),
        new("rare", "Rare monsters", "rare monsters", false),
        new("waystone", "Waystone drop chance", "waystone", false),
        new("magic", "Magic monsters", "magic monsters", false),
    ];

    public static readonly RegexOption[] VendorWant =
    [
        new("ms", "Movement speed", "movement speed", true),
        new("life", "Maximum life", "maximum life", true),
        new("res", "Elemental resistance", "resistance", true),
        new("skills", "+Level of skills", "level of all", false),
        new("spirit", "Spirit", "spirit", false),
        new("speed", "Attack / cast speed", "attack speed|cast speed", false),
        new("rarity", "Item rarity", "rarity of items", false),
        new("sockets", "Sockets / Rune", "sockets", false),
    ];

    public static string Build(IEnumerable<string> includeTokens, IEnumerable<string> excludeTokens, string customToken = "")
    {
        var parts = new List<string>();
        var inc = includeTokens.Where(t => !string.IsNullOrWhiteSpace(t)).Distinct().ToArray();
        var exc = excludeTokens.Where(t => !string.IsNullOrWhiteSpace(t)).Distinct().ToArray();
        if (inc.Length > 0) parts.Add("\"" + string.Join("|", inc) + "\"");
        if (exc.Length > 0) parts.Add("\"!" + string.Join("|", exc) + "\"");
        var custom = System.Text.RegularExpressions.Regex.Replace((customToken ?? "").Replace("\"", "").Replace("\r", " ").Replace("\n", " "), @"\s+", " ").Trim();
        if (custom.Length > 0) parts.Add("\"" + custom + "\"");
        return string.Join(" ", parts);
    }
}
