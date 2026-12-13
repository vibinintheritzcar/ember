using System.IO;
using System.Reflection;
using System.Text.Json;
namespace Ember;

public record AnointRecipe(string name, string[] emotions, string effect);

/// Curated offline PoE 2 1.0 Liquid Emotion amulet anoint recipes bundled as an embedded resource.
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

    /// Computes total anoint cost in divines from poe.ninja's Delirium exchange table (matches PoE 2 1.0 Liquid & Distilled names).
    public static (decimal? divines, string breakdown) Price(AnointRecipe recipe, Dictionary<string, QuoteValue>? deliriumRates, decimal exaltedInDivine)
    {
        if (deliriumRates == null || deliriumRates.Count == 0) return (null, "");
        decimal total = 0;
        var parts = new List<string>();
        foreach (var emotion in recipe.emotions)
        {
            var word = emotion.Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? emotion;
            var match = deliriumRates.FirstOrDefault(p => p.Key.Equals(emotion, StringComparison.OrdinalIgnoreCase));
            if (match.Value == null)
                match = deliriumRates.FirstOrDefault(p => !p.Key.StartsWith("Ancient ", StringComparison.OrdinalIgnoreCase) && p.Key.EndsWith(" " + word, StringComparison.OrdinalIgnoreCase));
            if (match.Value == null) return (null, "");
            total += match.Value.Value;
            string each = match.Value.Value >= 1 || exaltedInDivine <= 0
                ? $"{match.Value.Value:0.##} div"
                : $"{match.Value.Value / exaltedInDivine:0.#} ex";
            parts.Add($"{word}: {each}");
        }
        return (total, string.Join(" · ", parts));
    }
}
