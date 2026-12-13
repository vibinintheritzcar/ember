using System.IO;
using System.Reflection;
using System.Text.Json;
namespace Ember;

public record AnointRecipe(string name, string[] emotions, string effect);

/// Curated offline PoE 2 1.0 Distilled Emotion amulet anoint recipes bundled as an embedded resource.
public static class Anoints
{
    static readonly Lazy<List<AnointRecipe>> Data = new(Load);
    public static List<AnointRecipe> Recipes => Data.Value;

    static List<AnointRecipe> Load()
    {
        var asm = Assembly.GetExecutingAssembly();
        var name = asm.GetManifestResourceNames().First(n => n.EndsWith("anoints.json", StringComparison.OrdinalIgnoreCase));
        using var stream = asm.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return JsonSerializer.Deserialize<List<AnointRecipe>>(reader.ReadToEnd()) ?? [];
    }

    public static List<AnointRecipe> Search(string query)
    {
        var q = (query ?? "").Trim();
        if (q == "") return Recipes.Take(8).ToList();
        return Recipes.Where(r =>
            r.name.Contains(q, StringComparison.OrdinalIgnoreCase)
            || r.effect.Contains(q, StringComparison.OrdinalIgnoreCase)
            || r.emotions.Any(e => e.Contains(q, StringComparison.OrdinalIgnoreCase)))
            .Take(10).ToList();
    }
}
