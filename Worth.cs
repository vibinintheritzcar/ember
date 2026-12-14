namespace Ember;

/// Hand-curated hints for which modifiers usually move an item's trade price, by equipment slot.
/// A hint, not a valuation: live listings remain the source of truth.
public static class Worth
{
    public enum Demand { None, Wanted, Prized }
    static readonly (string pattern, string[] slots)[] Table =
    [
        ("# to maximum life", ["Ring", "Amulet", "Belt", "Boots", "Gloves", "Helmet", "Body", "Off hand"]),
        ("#% to fire resistance", ["Ring", "Amulet", "Belt", "Boots", "Gloves", "Helmet", "Body", "Off hand"]),
        ("#% to cold resistance", ["Ring", "Amulet", "Belt", "Boots", "Gloves", "Helmet", "Body", "Off hand"]),
        ("#% to lightning resistance", ["Ring", "Amulet", "Belt", "Boots", "Gloves", "Helmet", "Body", "Off hand"]),
        ("#% to chaos resistance", ["Ring", "Amulet", "Belt", "Boots", "Gloves", "Helmet", "Body", "Off hand"]),
        ("#% to all elemental resistances", ["Ring", "Amulet"]),
        ("#% increased movement speed", ["Boots"]),
        ("# to spirit", ["Amulet", "Body", "Main hand"]),
        ("#% increased spirit", ["Main hand"]),
        ("to level of all", ["Amulet", "Helmet", "Main hand", "Off hand"]),
        ("#% increased rarity of items found", ["Ring", "Amulet", "Helmet", "Boots", "Gloves"]),
        ("# to maximum energy shield", ["Ring", "Amulet", "Belt", "Helmet", "Body", "Gloves", "Boots", "Off hand"]),
        ("#% increased energy shield", ["Helmet", "Body", "Gloves", "Boots", "Off hand"]),
        ("#% increased attack speed", ["Ring", "Gloves", "Main hand", "Amulet", "Off hand"]),
        ("#% increased projectile speed", ["Off hand"]),
        ("#% increased damage with bow skills", ["Off hand"]),
        ("#% increased cast speed", ["Ring", "Amulet", "Main hand", "Off hand"]),
        ("#% increased physical damage", ["Main hand"]),
        ("#% increased elemental damage with attacks", ["Main hand", "Ring", "Belt", "Off hand"]),
        ("adds # to # physical damage", ["Main hand", "Ring", "Gloves"]),
        ("adds # to # fire damage", ["Main hand", "Ring", "Gloves"]),
        ("adds # to # cold damage", ["Main hand", "Ring", "Gloves"]),
        ("adds # to # lightning damage", ["Main hand", "Ring", "Gloves"]),
        ("#% increased critical hit chance", ["Main hand", "Amulet", "Helmet"]),
        ("#% to critical damage bonus", ["Main hand", "Amulet", "Gloves", "Ring"]),
        ("#% increased spell damage", ["Main hand", "Amulet", "Off hand"]),
        ("# to strength", ["Ring", "Amulet", "Belt", "Gloves", "Helmet"]),
        ("# to dexterity", ["Ring", "Amulet", "Belt", "Gloves", "Boots"]),
        ("# to intelligence", ["Ring", "Amulet", "Belt", "Gloves", "Helmet"]),
        ("# to all attributes", ["Ring", "Amulet", "Belt", "Gloves", "Helmet", "Boots"]),
    ];
    /// Wanted: the modifier usually matters to buyers on this slot. Prized: also rolled in its top two tiers.
    public static Demand Of(Gear g, Roll r)
    {
        if (g.Slot == "" || r.Side is not ("" or "Prefix" or "Suffix")) return Demand.None;
        var key = Market.Normal(Roll.Plain(r.Text));
        if (!Table.Any(t => key.Contains(t.pattern) && t.slots.Contains(g.Slot))) return Demand.None;
        return r.Tier is int tier && tier <= 2 ? Demand.Prized : Demand.Wanted;
    }
    public static string Label(Demand d, Gear g) => d switch
    {
        Demand.Prized => "Price driver · top tier on " + Plural(g.Slot),
        Demand.Wanted => "Buyers look for this on " + Plural(g.Slot),
        _ => ""
    };
    /// The DESIGN trend triangle: Muted when buyers look for it, Text when it is also top tier. The sentence lives in the tooltip.
    public static System.Windows.FrameworkElement? Mark(Gear g, Roll r)
    {
        var d = Of(g, r);
        if (d == Demand.None) return null;
        var mark = new System.Windows.Controls.Border { Child = new Icon("up", 12), Margin = new System.Windows.Thickness(8, 0, 0, 0), VerticalAlignment = System.Windows.VerticalAlignment.Center, ToolTip = Label(d, g), Background = System.Windows.Media.Brushes.Transparent };
        System.Windows.Documents.TextElement.SetForeground(mark, d == Demand.Prized ? Palette.Text : Palette.Muted);
        System.Windows.Automation.AutomationProperties.SetName(mark, Label(d, g));
        return mark;
    }
    static string Plural(string slot) => slot switch { "Body" => "body armour", "Main hand" => "weapons", "Off hand" => "off hands", "Boots" or "Gloves" => slot.ToLowerInvariant(), _ => slot.ToLowerInvariant() + "s" };
}
