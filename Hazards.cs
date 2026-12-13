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
        (Rx(@"(?:-\d+%|minus \d+%|reduced) (?:to )?(?:all )?(?:player )?maximum (?:elemental )?resistances?"), "-Max res", "Lowers maximum resistances—major incoming damage spike.", true),
        (Rx(@"cannot regenerate|no life or mana regeneration"), "No regen", "Disables life, mana, or energy shield regeneration.", true),
        (Rx(@"less recovery rate of life|reduced recovery rate"), "Less recovery", "Cuts life, mana, and energy shield recovery.", true),
        (Rx(@"cannot be leeched from|cannot leech"), "No leech", "Disables life and mana leech.", true),
        (Rx(@"penetrates? \d+% (?:of )?(?:elemental|fire|cold|lightning|chaos)?\s*resistances?"), "Penetration", "Monster hits bypass a portion of your resistances.", true),
        (Rx(@"reflect\w* \d+% of"), "Reflect", "Reflected damage can instantly kill matching builds.", true),
        (Rx(@"cursed with elemental weakness"), "Elemental Weakness", "Lowers all elemental resistances.", true),
        (Rx(@"cursed with temporal chains"), "Temporal Chains", "Slows action speed and extends debuffs.", true),
        (Rx(@"cursed with (?:enfeeble|vulnerability)"), "Map curse", "Weakens your damage or increases physical damage taken.", true),
        (Rx(@"(?:less|reduced) (?:armour|evasion|block chance|energy shield)"), "Less defence", "Reduces core defensive layers.", true),
        (Rx(@"less cooldown recovery"), "Less cooldown", "Slows guard, movement, and trigger cooldowns.", true),
        // Caution / high-rippy damage & build counters
        (Rx(@"gain \d+% of (?:physical )?damage as extra (?:fire|cold|lightning|chaos)"), "Extra damage", "Adds heavy extra elemental or chaos damage to hits.", false),
        (Rx(@"increased critical (?:hit )?chance|critical damage bonus"), "Monster crit", "Spikes incoming burst damage from critical hits.", false),
        (Rx(@"fire \d+ additional projectiles"), "Extra projectiles", "Higher shotgunning risk from overlapping projectiles.", false),
        (Rx(@"increased monster (?:attack|cast|movement).*speed"), "Monster speed", "Faster monster attacks, casts, and movement.", false),
        (Rx(@"increased monster damage"), "Monster damage", "Increases all monster hit damage.", false),
        (Rx(@"increased (?:monster )?area of effect"), "Monster AoE", "Larger slam and ground-effect danger zones.", false),
        (Rx(@"monsters (?:poison|bleed|ignite|shock|chill|freeze) on hit|chance to (?:poison|bleed|ignite)"), "Ailments on hit", "Monsters apply damaging or control ailments on hit.", false),
        (Rx(@"(?:burning|shocked|chilled|desecrated|caustic) ground"), "Dangerous ground", "Ground hazards deal damage over time or debuff you.", false),
        (Rx(@"hexproof|chance to avoid elemental ailments|reduced extra damage from critical"), "Build counter", "Monsters resist curses, ailments, or critical strikes.", false),
        (Rx(@"reduced flask charges gained"), "Less flasks", "Slows life and mana flask refill rate.", false),
        (Rx(@"cannot be stunned|cannot be slowed"), "CC immune", "Monsters resist stun or slow effects.", false),
    ];

    static Regex Rx(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool Applies(Gear g) =>
        g.Class.Contains("Waystone", StringComparison.OrdinalIgnoreCase)
        || g.Class.Contains("Tablet", StringComparison.OrdinalIgnoreCase)
        || g.Base.Contains("Waystone", StringComparison.OrdinalIgnoreCase)
        || g.Base.Contains("Tablet", StringComparison.OrdinalIgnoreCase);

    public static List<HazardHit> Scan(Gear g)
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
                    hits.Add(new(r, tag, reason, severe));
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
