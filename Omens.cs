using System.IO;
using System.Reflection;
using System.Text.Json;

namespace Ember;

public record CraftingAid(string name, string kind, string target, string effect);

/// Curated offline PoE 2 1.0 Omens and Essences quick reference bundled as an embedded resource.
public static class Omens
{
    static readonly Lazy<List<CraftingAid>> Data = new(Load);
    public static List<CraftingAid> Entries => Data.Value;

    static List<CraftingAid> Load()
    {
        var asm = Assembly.GetExecutingAssembly();
        var name = asm.GetManifestResourceNames().First(n => n.EndsWith("omens.json", StringComparison.OrdinalIgnoreCase));
        using var stream = asm.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return JsonSerializer.Deserialize<List<CraftingAid>>(reader.ReadToEnd()) ?? [];
    }

    public static List<CraftingAid> Search(string query, string kindFilter = "All")
    {
        var kind = (kindFilter ?? "All").Trim();
        IEnumerable<CraftingAid> pool = string.IsNullOrEmpty(kind) || kind.Equals("All", StringComparison.OrdinalIgnoreCase)
            ? Entries
            : Entries.Where(e => e.kind.Equals(kind, StringComparison.OrdinalIgnoreCase));

        var terms = (query ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (terms.Length == 0) return pool.Take(15).ToList();

        return pool.Where(e => terms.All(t =>
            e.name.Contains(t, StringComparison.OrdinalIgnoreCase)
            || e.kind.Contains(t, StringComparison.OrdinalIgnoreCase)
            || e.target.Contains(t, StringComparison.OrdinalIgnoreCase)
            || e.effect.Contains(t, StringComparison.OrdinalIgnoreCase)))
            .Take(20).ToList();
    }
}
