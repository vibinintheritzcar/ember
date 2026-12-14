namespace Ember;

public enum UpgradeCall { Upgrade, Sidegrade, Downgrade }

/// One plain-language reason behind a gear verdict. Impact is a signed heuristic weight.
public record UpgradeReason(string Text, double Impact) { public bool Positive => Impact > 0; }

/// A local, explainable comparison of two items that occupy the same slot.
/// It uses the displayed values only: no DPS simulation, no hidden character data.
public record UpgradeAssessment(UpgradeCall Call, int Score, IReadOnlyList<UpgradeReason> Reasons)
{
    public string Label => Call switch
    {
        UpgradeCall.Upgrade => "Likely upgrade",
        UpgradeCall.Downgrade => "Likely downgrade",
        _ => "Sidegrade"
    };
}

/// Heuristic, but deliberately transparent: every point comes from a listed modifier or property.
/// Build resistance caps and Spirit come from the per-character tracker when the player filled it in.
public static class Upgrade
{
    static Dictionary<string, decimal> Totals(Gear g) => g.Rolls
        .Where(r => r.Side is "" or "Prefix" or "Suffix" or "Implicit" or "Fractured" or "Desecrated" or "Crafted" or "Rune" or "Enchant")
        .GroupBy(r => Roll.Key(Roll.Plain(r.Text)))
        .ToDictionary(gr => gr.Key, gr => gr.Sum(r =>
        {
            var values = Roll.Values(r.Text);
            return values.Length == 0 ? 0 : values.Average();
        }));

    static decimal Sum(Dictionary<string, decimal> totals, params string[] keys) =>
        keys.Sum(k => totals.GetValueOrDefault(k));

    static int? Resistance(BuildStats? stats, string kind) => kind switch
    {
        "fire" => stats?.FireRes,
        "cold" => stats?.ColdRes,
        "lightning" => stats?.LightningRes,
        "chaos" => stats?.ChaosRes,
        _ => null
    };

    static int Target(BuildStats? stats, string kind) => kind == "chaos" ? stats?.TargetChaosRes ?? 75 : stats?.TargetEleRes ?? 75;

    public static UpgradeAssessment? Compare(Gear candidate, Gear equipped, BuildStats? stats = null, bool normalizeQuality = false)
    {
        if (candidate.Slot == "" || candidate.Slot != equipped.Slot) return null;
        if (candidate.Slot == "Main hand" && !candidate.Class.Equals(equipped.Class, StringComparison.OrdinalIgnoreCase)) return null;

        var a = Totals(candidate);
        var b = Totals(equipped);
        var reasons = new List<UpgradeReason>();
        double score = 0;

        void Reason(double points, string text)
        {
            if (Math.Abs(points) < 0.05 || reasons.Any(r => r.Text == text)) return;
            score += points;
            reasons.Add(new(text, points));
        }

        // Life is the one stat almost every build wants; small differences are noise.
        var life = Sum(a, "+# to maximum life", "# to maximum life") - Sum(b, "+# to maximum life", "# to maximum life");
        if (Math.Abs(life) >= 5) Reason(Math.Clamp((double)life / 20, -3, 3), $"{life:+0;-0} maximum Life");

        // Resistances: use the tracker to say whether the swap fixes or breaks a cap.
        foreach (var (kind, label, keys) in new[]
        {
            ("fire", "Fire", new[] { "+#% to fire resistance", "#% to fire resistance" }),
            ("cold", "Cold", new[] { "+#% to cold resistance", "#% to cold resistance" }),
            ("lightning", "Lightning", new[] { "+#% to lightning resistance", "#% to lightning resistance" }),
            ("chaos", "Chaos", new[] { "+#% to chaos resistance", "#% to chaos resistance" })
        })
        {
            var delta = Sum(a, keys) - Sum(b, keys);
            if (delta == 0) continue;
            var before = Resistance(stats, kind);
            var target = Target(stats, kind);
            if (before is int current)
            {
                var after = current + delta;
                if (current < target && after >= target)
                    Reason(3, $"Brings {label} Resistance to the {target}% cap");
                else if (current >= target && after < target)
                    Reason(-4, $"Drops {label} Resistance below the {target}% cap");
                else if (current < target)
                    Reason(delta > 0 ? 1 : -2, delta > 0
                        ? $"Adds {delta:0.#}% {label} Resistance (still {target - after:0.#}% below cap)"
                        : $"Widens your {label} Resistance gap by {-delta:0.#}%");
                else
                    Reason(delta > 0 ? 0.25 : -0.5, delta > 0
                        ? $"Adds {delta:0.#}% {label} Resistance (over cap)"
                        : $"Loses {-delta:0.#}% {label} Resistance (still capped)");
            }
            else Reason(Math.Clamp((double)delta / 10, -2, 2), $"{delta:+0.#;-0.#}% {label} Resistance");
        }

        // "All elemental resistances" applies to three caps; report it once.
        var allEle = Sum(a, "+#% to all elemental resistances", "#% to all elemental resistances")
                   - Sum(b, "+#% to all elemental resistances", "#% to all elemental resistances");
        if (allEle != 0)
        {
            bool helps = false, hurts = false;
            if (stats != null)
                foreach (var kind in new[] { "fire", "cold", "lightning" })
                    if (Resistance(stats, kind) is int current)
                    {
                        var after = current + allEle;
                        if (current < Target(stats, kind) && after >= Target(stats, kind)) helps = true;
                        if (current >= Target(stats, kind) && after < Target(stats, kind)) hurts = true;
                    }
            Reason(hurts ? -4 : helps ? 3 : Math.Clamp((double)allEle / 10, -2, 2),
                $"{(allEle > 0 ? "Adds" : "Loses")} {Math.Abs(allEle):0.#}% to all Elemental Resistances");
        }

        // Listed defences and weapon damage, with the same 20% quality projection as Compare.
        var pa = normalizeQuality ? candidate.PropertiesAtQuality(20) : candidate.Properties();
        var pb = normalizeQuality ? equipped.PropertiesAtQuality(20) : equipped.Properties();
        decimal Defence(Dictionary<string, decimal> p) =>
            p.GetValueOrDefault("Armour") + p.GetValueOrDefault("Evasion Rating") + p.GetValueOrDefault("Energy Shield");
        var defenceA = Defence(pa); var defenceB = Defence(pb);
        if (defenceA > 0 && defenceB > 0 && defenceA != defenceB)
        {
            var relative = (double)((defenceA - defenceB) / defenceB);
            if (Math.Abs(relative) >= .03)
                Reason(Math.Clamp(relative * 5, -2, 2),
                    $"{relative:+0%;-0%} listed Armour / Evasion / Energy Shield");
        }
        var dpsA = pa.GetValueOrDefault("Listed hit DPS"); var dpsB = pb.GetValueOrDefault("Listed hit DPS");
        if (dpsA > 0 && dpsB > 0 && dpsA != dpsB)
        {
            var relative = (double)((dpsA - dpsB) / dpsB);
            if (Math.Abs(relative) >= .03)
                Reason(Math.Clamp(relative * 8, -4, 4),
                    $"{relative:+0%;-0%} listed hit DPS ({dpsA:0.#} vs {dpsB:0.#})");
        }

        var move = Sum(a, "+#% increased movement speed", "#% increased movement speed") - Sum(b, "+#% increased movement speed", "#% increased movement speed");
        if (Math.Abs(move) >= 5) Reason(Math.Clamp((double)move / 10, -2, 2), $"{move:+0.#;-0.#}% Movement Speed");

        var attributes = Sum(a, "+# to strength", "+# to dexterity", "+# to intelligence", "+# to all attributes")
                       - Sum(b, "+# to strength", "+# to dexterity", "+# to intelligence", "+# to all attributes");
        if (Math.Abs(attributes) >= 5) Reason(Math.Clamp((double)attributes / 40, -1, 1), $"{attributes:+0;-0} total Attributes");

        var skillLevels = a.Where(kv => kv.Key.Contains("to level of all", StringComparison.Ordinal)).Sum(kv => kv.Value)
                        - b.Where(kv => kv.Key.Contains("to level of all", StringComparison.Ordinal)).Sum(kv => kv.Value);
        if (skillLevels != 0) Reason(Math.Clamp((double)skillLevels * 2, -4, 4), $"{skillLevels:+0;-0} to Skill levels");

        var spirit = Sum(a, "+# to spirit") - Sum(b, "+# to spirit");
        if (spirit != 0) Reason(Math.Clamp((double)spirit / 10, -1, 1), $"{spirit:+0;-0} Spirit");
        if (stats is { SpiritUsed: int used, SpiritMax: int max } && spirit > 0 && used + spirit > max)
            Reason(-3, $"Would exceed your Spirit budget by {used + spirit - max:0}");

        // A downside roll (increased damage taken, reduced maximum life) is worse when it grows.
        foreach (var roll in candidate.Rolls.Concat(equipped.Rolls))
        {
            if (roll.Side == "Unique" || !Gear.IsDownside(roll.Text)) continue;
            var values = Roll.Values(roll.Text);
            if (values.Length == 0 || values.All(v => v == 0)) continue;
            var key = Roll.Key(Roll.Plain(roll.Text));
            var delta = a.GetValueOrDefault(key) - b.GetValueOrDefault(key);
            if (delta == 0) continue;
            var label = Roll.Plain(roll.Text).TrimStart('+', '-', ' ');
            Reason(Math.Clamp(-(double)delta / 10, -2, 2), (delta > 0 ? "Adds " : "Reduces ") + label);
        }

        var ordered = reasons.OrderByDescending(r => Math.Abs(r.Impact)).ThenByDescending(r => r.Impact).Take(4).ToList();
        var rounded = (int)Math.Round(Math.Clamp(score, -12, 12), MidpointRounding.AwayFromZero);
        return new(rounded >= 2 ? UpgradeCall.Upgrade : rounded <= -2 ? UpgradeCall.Downgrade : UpgradeCall.Sidegrade, rounded, ordered);
    }
}
