using System.IO;
using System.Reflection;
using System.Text.Json;

namespace Ember;

public record AugmentEntry(string name, string kind, string tier, string martial, string caster, string armour, string note = "");

/// Curated offline PoE 2 1.0 Runes and Soul Cores reference bundled as an embedded resource.
public static class Runes
{
    static readonly Lazy<List<AugmentEntry>> Data = new(Load);
    public static List<AugmentEntry> Entries => Data.Value;

    static List<AugmentEntry> Load()
    {
        var asm = Assembly.GetExecutingAssembly();
        var name = asm.GetManifestResourceNames().First(n => n.EndsWith("runes.json", StringComparison.OrdinalIgnoreCase));
        using var stream = asm.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return JsonSerializer.Deserialize<List<AugmentEntry>>(reader.ReadToEnd()) ?? [];
    }

    public static List<AugmentEntry> Search(string query, string kindFilter = "All")
    {
        var kind = (kindFilter ?? "All").Trim();
        IEnumerable<AugmentEntry> pool = string.IsNullOrEmpty(kind) || kind.Equals("All", StringComparison.OrdinalIgnoreCase)
            ? Entries
            : Entries.Where(e => e.kind.Equals(kind, StringComparison.OrdinalIgnoreCase));

        var terms = (query ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (terms.Length == 0) return pool.Take(15).ToList();

        return pool.Where(e => terms.All(t =>
            e.name.Contains(t, StringComparison.OrdinalIgnoreCase)
            || e.tier.Contains(t, StringComparison.OrdinalIgnoreCase)
            || e.kind.Contains(t, StringComparison.OrdinalIgnoreCase)
            || e.martial.Contains(t, StringComparison.OrdinalIgnoreCase)
            || e.caster.Contains(t, StringComparison.OrdinalIgnoreCase)
            || e.armour.Contains(t, StringComparison.OrdinalIgnoreCase)
            || e.note.Contains(t, StringComparison.OrdinalIgnoreCase)))
            .Take(20).ToList();
    }
}
