using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
namespace Ember;

public record HazardHit(Roll Roll, string Tag, string Reason, bool Severe);

/// Curated dangerous modifier checks for PoE 2 1.0 Waystones and Precursor Tablets.
/// Runs 100% locally on copied item text; never acts in game.
public static class Hazards
{
    static readonly (Regex pattern, string tag, string reason, bool severe)[] Rules =
    [
        // Severe / build-breaking
        (Rx(@"(?:-\d+%|minus \d+%|reduced) (?:to )?(?:all )?(?:player )?maximum (?:elemental )?resistances?"), "-Max res", "Lowers max resistances", true),
        (Rx(@"cannot regenerate|no life or mana regeneration"), "No regen", "No life, mana, or ES regen", true),
        (Rx(@"less recovery rate of life|reduced recovery rate"), "Less recovery", "Reduced life, mana, and ES recovery", true),
        (Rx(@"cannot be leeched from|cannot leech"), "No leech", "Life and mana leech disabled", true),
        (Rx(@"penetrates? \d+% (?:of )?(?:elemental|fire|cold|lightning|chaos)?\s*resistances?"), "Penetration", "Monster hits bypass resistances", true),
        (Rx(@"reflect\w* \d+% of"), "Reflect", "Reflected damage spike", true),
        (Rx(@"cursed with elemental weakness"), "Elemental Weakness", "Lowers all elemental resistances", true),
        (Rx(@"cursed with temporal chains"), "Temporal Chains", "Slows action speed", true),
        (Rx(@"cursed with (?:enfeeble|vulnerability)"), "Map curse", "Enfeeble or Vulnerability curse", true),
        (Rx(@"(?:less|reduced) (?:armour|evasion|block chance|energy shield)"), "Less defence", "Cuts core defensive layers", true),
        (Rx(@"less cooldown recovery"), "Less cooldown", "Slower guard and movement skills", true),
        // Caution / high-rippy damage & build counters
        (Rx(@"gain \d+% of (?:physical )?damage as extra (?:fire|cold|lightning|chaos)"), "Extra damage", "Bonus elemental or chaos hit damage", false),
        (Rx(@"increased critical (?:hit )?chance|critical damage bonus"), "Monster crit", "High crit burst damage", false),
        (Rx(@"fire \d+ additional projectiles"), "Extra projectiles", "Projectile shotgunning risk", false),
        (Rx(@"increased monster (?:attack|cast|movement).*speed"), "Monster speed", "Faster monster attacks and movement", false),
        (Rx(@"increased monster damage"), "Monster damage", "Higher overall monster hit damage", false),
        (Rx(@"increased (?:monster )?area of effect"), "Monster AoE", "Larger slam and ground zones", false),
        (Rx(@"monsters (?:poison|bleed|ignite|shock|chill|freeze) on hit|chance to (?:poison|bleed|ignite)"), "Ailments on hit", "Applies damaging or control ailments", false),
        (Rx(@"(?:burning|shocked|chilled|desecrated|caustic) ground"), "Dangerous ground", "Continuous ground hazard", false),
        (Rx(@"hexproof|chance to avoid elemental ailments|reduced extra damage from critical"), "Build counter", "Resists curses, ailments, or crits", false),
        (Rx(@"reduced flask charges gained"), "Less flasks", "Slower flask refill rate", false),
        (Rx(@"cannot be stunned|cannot be slowed"), "CC immune", "Monsters resist stun or slow", false),
    ];

    static Regex Rx(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool Applies(Gear g) =>
        g.Class.Contains("Waystone", StringComparison.OrdinalIgnoreCase)
        || g.Class.Contains("Tablet", StringComparison.OrdinalIgnoreCase)
        || g.Base.Contains("Waystone", StringComparison.OrdinalIgnoreCase)
        || g.Base.Contains("Tablet", StringComparison.OrdinalIgnoreCase);

    public static List<HazardHit> Scan(Gear g, ISet<string>? muted = null)
    {
        if (!Applies(g)) return [];
        var hits = new List<HazardHit>();
        foreach (var r in g.Rolls)
        {
            var plain = Roll.Plain(r.Text);
            foreach (var (pattern, tag, reason, severe) in Rules)
            {
                if (pattern.IsMatch(plain))
                {
                    if (muted == null || !muted.Contains(tag)) hits.Add(new(r, tag, reason, severe));
                    break;
                }
            }
        }
        return hits.OrderByDescending(h => h.Severe).ToList();
    }

    /// Drawn alert icon in Warn (Marked Loss rule: Warn always paired with a drawn icon).
    public static FrameworkElement Mark(HazardHit hit)
    {
        var icon = new Icon("alert", 13)
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 2, 0, 0),
            ToolTip = $"{hit.Tag} · {hit.Reason}"
        };
        TextElement.SetForeground(icon, hit.Severe ? Palette.Warn : Palette.Muted);
        return icon;
    }
}
