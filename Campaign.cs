using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace Ember;

public record CampaignStep(string id, string zone, string title, string reward, string note, bool permanent);
public record CampaignAct(int act, string town, List<CampaignStep> steps);

/// Curated offline PoE 2 1.0 campaign route (Acts 1–6) bundled as an embedded resource.
public static class Campaign
{
    static readonly Lazy<List<CampaignAct>> Data = new(Load);
    public static List<CampaignAct> Acts => Data.Value;

    static List<CampaignAct> Load()
    {
        var asm = Assembly.GetExecutingAssembly();
        var name = asm.GetManifestResourceNames().First(n => n.EndsWith("campaign.json", StringComparison.OrdinalIgnoreCase));
        using var stream = asm.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return JsonSerializer.Deserialize<List<CampaignAct>>(reader.ReadToEnd()) ?? [];
    }

    /// Infer the active act (1–6) from Client.txt's logged act or matching zone name; defaults to Act 1.
    public static int MatchAct(GameLog log)
    {
        var m = Regex.Match(log.Act, @"Act\s+(\d+)");
        if (m.Success && int.TryParse(m.Groups[1].Value, out int act) && act >= 1 && act <= Acts.Count) return act;
        if (!string.IsNullOrWhiteSpace(log.Area))
        {
            foreach (var a in Acts)
                if (log.Area.Contains(a.town, StringComparison.OrdinalIgnoreCase) || a.steps.Any(s => log.Area.Contains(s.zone, StringComparison.OrdinalIgnoreCase)))
                    return a.act;
        }
        return 1;
    }

    public static bool ZoneVisited(CampaignStep step, GameLog log) =>
        log.Area.Contains(step.zone, StringComparison.OrdinalIgnoreCase)
        || log.Trail.Any(z => z.Contains(step.zone, StringComparison.OrdinalIgnoreCase));

    public static (int done, int total) Progress(int act, HashSet<string> completed, bool permanentOnly = false)
    {
        var steps = Acts.FirstOrDefault(a => a.act == act)?.steps ?? [];
        var list = permanentOnly ? steps.Where(s => s.permanent).ToList() : steps;
        return (list.Count(s => completed.Contains(s.id)), list.Count);
    }

    /// The next unchecked step in an act. A step whose zone matches the current area or recent
    /// trail is preferred, so the suggestion stays relevant without claiming the game's state.
    public static CampaignStep? NextStep(int act, HashSet<string> completed, GameLog? log = null, bool permanentOnly = false)
    {
        completed ??= [];
        var steps = Acts.FirstOrDefault(a => a.act == act)?.steps ?? [];
        var list = permanentOnly ? steps.Where(s => s.permanent).ToList() : steps;
        var remaining = list.Where(s => !completed.Contains(s.id)).ToList();
        if (remaining.Count == 0) return null;
        if (log != null && !string.IsNullOrWhiteSpace(log.Area))
        {
            var matching = remaining.FirstOrDefault(s => ZoneVisited(s, log));
            if (matching != null) return matching;
        }
        return remaining[0];
    }
}
