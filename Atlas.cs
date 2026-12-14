using System.IO;
using System.Reflection;
using System.Text.Json;
namespace Ember;

public record AtlasEntry(string name, string access, string tip);
public record AtlasGroup(string group, List<AtlasEntry> entries);

/// Curated offline PoE 2 1.0 Endgame & Atlas quick reference bundled as an embedded resource.
public static class Atlas
{
    static readonly Lazy<List<AtlasGroup>> Data = new(Load);
    public static List<AtlasGroup> Groups => Data.Value;

    static List<AtlasGroup> Load()
    {
        var asm = Assembly.GetExecutingAssembly();
        var name = asm.GetManifestResourceNames().First(n => n.EndsWith("atlas.json", StringComparison.OrdinalIgnoreCase));
        using var stream = asm.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return JsonSerializer.Deserialize<List<AtlasGroup>>(reader.ReadToEnd()) ?? [];
    }

    static readonly (string Keyword, string Title, string Tip)[] ZoneTips =
    [
        ("Burning Monolith", "The Arbiter of Ash", "Watch for expanding flame corridors and safe-circle slams; keep a movement skill ready for arena-wide sweeps."),
        ("Iron Citadel", "Iron Citadel Boss", "Drops an Iron Crisis Fragment for The Burning Monolith. High physical & bleed damage—bring staunching or mitigation."),
        ("Copper Citadel", "Copper Citadel Boss", "Drops a Copper Crisis Fragment for The Burning Monolith. Watch for heavy lightning/elemental telegraphs."),
        ("Stone Citadel", "Stone Citadel Boss", "Drops a Stone Crisis Fragment for The Burning Monolith. Dodge slow wind-up slams and clear adds between phases."),
        ("Twisted Domain", "Xesht, We That Are One", "Clear Breach hands quickly to extend the timer, then dodge Xesht's sweeping hand slams and overlapping projectiles."),
        ("Crux of Nothingness", "The King in the Mists", "Follow wisps during the dark maze phase and avoid standing in Ritual ground hazards."),
        ("Simulacrum", "Simulacrum Arena", "15-wave Delirium survival fight. Prioritize life/ES recovery, stun immunity, and chaos resistance."),
        ("Trial of the Sekhemas", "Trial of the Sekhemas", "Protect your Honour—avoid trap rooms and pick Honour resistance / max Honour relics at the altar."),
        ("Trial of Chaos", "Trial of Chaos", "Read every Ultimatum tribulation carefully before locking it in; avoid stacking incompatible survival penalties."),
        ("Temple of Chaos", "Trial of Chaos", "Complete all 10 rooms to earn a Fate Fragment toward The Trialmaster."),
        ("Black Cathedral", "Vessel of Kulemak", "Each empowered stage ramps boss damage and loot—only empower further if your defenses feel comfortable."),
        ("Well of Souls", "Vessel of Kulemak", "Prepare Kulemak's Invitation here before entering The Black Cathedral."),
        ("Logbook", "Expedition Logbook", "Check every Remnant for yellow immunity lines before detonating explosives, and chain toward the skull boss marker for Olroth."),
        ("Stronghold", "Conquerors of Wraeclast", "Clear faction stronghold objectives to progress toward the warlord castle siege and Bloodvial rewards."),
    ];

    public static (string Title, string Tip)? MatchArea(string area)
    {
        if (string.IsNullOrWhiteSpace(area)) return null;
        foreach (var (keyword, title, tip) in ZoneTips)
            if (area.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                return (title, tip);
        return null;
    }
}
