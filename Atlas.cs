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
}
