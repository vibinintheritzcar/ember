using System.IO;
using System.Text.RegularExpressions;

namespace Ember;

public record BuildGoal(string Id, string Text, bool Done = false);
public record BuildStats(int? FireRes = null, int? ColdRes = null, int? LightningRes = null, int? ChaosRes = null, int? SpiritUsed = null, int? SpiritMax = null, int TargetEleRes = 75, int TargetChaosRes = 75)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsEmpty => FireRes == null && ColdRes == null && LightningRes == null && ChaosRes == null && SpiritUsed == null && SpiritMax == null;
}
public record BuildData(string Skills = "", string Equipment = "", string Passives = "", string Goals = "", string GuideUrl = "", List<BuildGoal>? Checklist = null, BuildStats? Tracker = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsEmpty => Skills == "" && Equipment == "" && Passives == "" && Goals == "" && GuideUrl == "" && (Checklist == null || Checklist.Count == 0) && (Tracker == null || Tracker.IsEmpty);
}
public record TradeWhisper(DateTime At, bool Incoming, string Player, string Item, decimal Amount, string Currency, string Id);
public record MapRun(string Zone, int AreaLevel, TimeSpan Duration, DateTime FinishedAt, string Key = "");
public record SessionPace(int MapsRun, TimeSpan AvgMapTime, double MapsPerHour, int SoldCount, decimal SoldExalted, decimal ExaltedPerHour, string UnconvertedSummary);
public record GameCharacter(string Class, int Level)
{
    public override string ToString() => $"{Class} · Level {Level}";
}

public class GameLog
{
    public Dictionary<string, GameCharacter> Characters { get; } = new();
    public string Latest { get; private set; } = "";
    public string Area { get; private set; } = "";
    public string Act { get; private set; } = "";
    public List<string> Trail { get; } = [];
    public List<TradeWhisper> Whispers { get; } = [];
    public List<MapRun> MapRuns { get; } = [];
    public int Visits { get; private set; }
    public int Levels { get; private set; }
    public int MapsRun { get; private set; }
    public TimeSpan AvgMapTime { get; private set; }
    public DateTime SessionStart { get; private set; }
    public DateTime SessionEnd { get; private set; }
    /// The parsed client process id for the current log session; changes only on a PID change.
    public string Client { get; private set; } = "";
    /// Timestamp of the last `Closing game gracefully` line for the current client process.
    public DateTime SessionClosedAt { get; private set; }
    /// True when the current client process logged a graceful shutdown.
    public bool SessionClosed { get; private set; }
    public DateTime AreaEntered { get; private set; }
    public bool InTown { get; private set; }
    public string LastEvent { get; private set; } = "";
    string session = "", level = "", chapter = "", zoneName = "", areaId = "", seed = "", zoneId = "", zoneSeed = "", lastRunKey = "";
    int zoneLevel;
    readonly List<TimeSpan> mapDurations = [];
    static readonly Dictionary<string, string> CurrencyAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["alch"] = "Orb of Alchemy",
        ["alchemy"] = "Orb of Alchemy",
        ["annul"] = "Orb of Annulment",
        ["c"] = "Chaos Orb",
        ["chance"] = "Orb of Chance",
        ["chaos"] = "Chaos Orb",
        ["div"] = "Divine Orb",
        ["ex"] = "Exalted Orb",
        ["mirror"] = "Mirror of Kalandra",
        ["regal"] = "Regal Orb",
        ["vaal"] = "Vaal Orb"
    };
    static bool IsSafeZone(string name) => Regex.IsMatch(name, @"(?i)Hideout|Encampment|Caravan|Kingsmarch|The Hideaway|All That Remains|Ziggurat Refuge|The Ardura");
    static readonly Regex Event = new(@"^(?:(?<date>\d{4}/\d\d/\d\d \d\d:\d\d:\d\d) \d+ [\da-fA-F]+ )?\[(?:DEBUG|INFO) Client (?<pid>\d+)\] (?<body>.+)$");
    static readonly Regex Ding = new(@"^: ([\p{L}\p{M}\d_]{1,64}) \(([\p{L} '-]{1,48})\) is now level (\d{1,3})$");
    static readonly Regex Generate = new("^Generating level (\\d+) area \"([^\"]+)\"(?: with seed (\\d+))?");
    static readonly Regex Scene = new(@"^(?:\[SCENE\] Set Source \[([^\[\]()]{1,90})\]|: You have entered (.{1,90})\.)$");
    static readonly Regex Whisper = new(@"^@(From|To)\s+(?:<[^>]+>\s+)?([^:]{1,64}):\s+Hi,\s+I(?:\s+would|'d)\s+like\s+to\s+buy\s+your\s+(.+?)\s+listed\s+for\s+(\d+(?:\.\d+)?)\s+([A-Za-z'][A-Za-z' ]{0,40}?)(?=\s+in\s+|\s*\(|$)", RegexOptions.IgnoreCase);

    public static GameLog Read(string path)
    {
        using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        file.Position = Math.Max(0, file.Length - 4 * 1024 * 1024);
        using var reader = new StreamReader(file);
        var state = new GameLog();
        while (reader.ReadLine() is string line)
        {
            if (line.Contains("Generating level ") || line.Contains(" is now level ") || line.Contains("Set Source [") || line.Contains("You have entered ") || line.Contains("to buy your ") || line.Contains("Closing game gracefully")) state.Parse(line);
        }
        return state;
    }
    void ResetSessionIfChanged(string pid)
    {
        if (session == pid) return;
        Visits = Levels = MapsRun = 0;
        mapDurations.Clear(); MapRuns.Clear(); AvgMapTime = TimeSpan.Zero; AreaEntered = default; InTown = false;
        SessionStart = default; SessionEnd = default; SessionClosedAt = default; SessionClosed = false;
        session = pid;
        Client = pid;
        level = chapter = zoneName = areaId = seed = zoneId = zoneSeed = lastRunKey = "";
        zoneLevel = 0;
    }
    void TouchSessionTime(DateTime? ts)
    {
        if (ts is not DateTime dt) return;
        if (SessionStart == default || dt < SessionStart) SessionStart = dt;
        if (SessionEnd == default || dt > SessionEnd) SessionEnd = dt;
    }
    void Parse(string line)
    {
        var entry = Event.Match(line);
        if (!entry.Success) return;
        string body = entry.Groups["body"].Value;
        var pid = entry.Groups["pid"].Value;
        var dateText = entry.Groups["date"].Value;
        DateTime? lineAt = DateTime.TryParse(dateText, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsedDt) ? parsedDt : null;
        if (body.Trim() == "Closing game gracefully")
        {
            ResetSessionIfChanged(pid);
            var closedAt = lineAt ?? DateTime.Now;
            SessionClosedAt = closedAt;
            // The close line ends the session but is not a session start; a tail that only
            // contains it must not invent a session.
            if (SessionEnd == default || closedAt > SessionEnd) SessionEnd = closedAt;
            SessionClosed = true;
            LastEvent = dateText;
            return;
        }
        var whisper = Whisper.Match(body);
        if (whisper.Success)
        {
            ResetSessionIfChanged(pid);
            TouchSessionTime(lineAt);
            var at = lineAt ?? DateTime.Now;
            if (decimal.TryParse(whisper.Groups[4].Value, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var amount))
            {
                var cur = whisper.Groups[5].Value.Trim().ToLowerInvariant()
                    .Replace("orbs of ", "orb of ")
                    .Replace("mirrors of ", "mirror of ");
                if (cur.EndsWith(" orbs")) cur = cur[..^5];
                else if (cur.EndsWith(" orb")) cur = cur[..^4];
                var id = $"{dateText}|{whisper.Groups[1].Value}|{whisper.Groups[2].Value}|{whisper.Groups[3].Value}";
                Whispers.Add(new(at, whisper.Groups[1].Value.Equals("From", StringComparison.OrdinalIgnoreCase), whisper.Groups[2].Value.Trim(), whisper.Groups[3].Value.Trim(), amount, cur, id));
                if (Whispers.Count > 20) Whispers.RemoveAt(0);
            }
            return;
        }
        var ding = Ding.Match(body);
        var gen = Generate.Match(body);
        var scene = Scene.Match(body);
        if (!ding.Success && !gen.Success && !scene.Success) return;
        ResetSessionIfChanged(pid);
        TouchSessionTime(lineAt);
        LastEvent = dateText;
        if (ding.Success)
        {
            Latest = ding.Groups[1].Value;
            Characters[Latest] = new(ding.Groups[2].Value, int.Parse(ding.Groups[3].Value));
            Levels++;
        }
        else if (gen.Success)
        {
            level = gen.Groups[1].Value;
            areaId = gen.Groups[2].Value;
            seed = gen.Groups[3].Value;
            var act = Regex.Match(gen.Groups[2].Value, @"^G([1-9]\d?)_");
            chapter = act.Success ? "Act " + act.Groups[1].Value : "";
            Visits++;
        }
        else
        {
            string name = scene.Groups[1].Value + scene.Groups[2].Value;
            if (Regex.IsMatch(name, @"^Act \d+$")) return;
            var entered = lineAt ?? default;
            if (AreaEntered != default && entered > AreaEntered && !InTown && Area != "")
            {
                var dur = entered - AreaEntered;
                // Only endgame map areas ("Map…") count as runs; campaign zones (G1_…) don't. Logs without an area id keep the old behaviour.
                bool isMap = zoneId == "" || zoneId.StartsWith("Map", StringComparison.Ordinal);
                // Same area id and seed means the same instance: a portal out and back continues the run instead of starting a new one.
                var key = zoneSeed == "" ? "" : zoneId + "|" + zoneSeed;
                if (isMap && dur.TotalHours < 2 && key != "" && key == lastRunKey && MapRuns.Count > 0)
                {
                    var merged = mapDurations[^1] + dur;
                    mapDurations[^1] = merged;
                    MapRuns[^1] = MapRuns[^1] with { Duration = merged, FinishedAt = entered };
                    AvgMapTime = TimeSpan.FromSeconds(mapDurations.Average(d => d.TotalSeconds));
                }
                else if (isMap && dur.TotalSeconds >= 20 && dur.TotalHours < 2)
                {
                    mapDurations.Add(dur);
                    MapRuns.Add(new MapRun(zoneName != "" ? zoneName : Area, zoneLevel, dur, entered, zoneId + "|" + zoneSeed + "|" + AreaEntered.Ticks));
                    MapsRun = mapDurations.Count;
                    AvgMapTime = TimeSpan.FromSeconds(mapDurations.Average(d => d.TotalSeconds));
                    lastRunKey = key;
                }
            }
            InTown = IsSafeZone(name);
            AreaEntered = entered;
            zoneName = name;
            zoneLevel = int.TryParse(level, out var zl) ? zl : 0;
            zoneId = areaId; zoneSeed = seed;
            Area = name + (level == "" ? "" : " · Area level " + level);
            Act = chapter;
            if (Trail.LastOrDefault() != name) Trail.Add(name);
        }
    }

    public static SessionPace SummarizeSession(GameLog log, ISet<string> soldIds, Dictionary<string, QuoteValue>? currencyRates = null, DateTime? nowOverride = null, DateTime? since = null)
    {
        int mapsRun;
        TimeSpan avgMapTime;
        if (since is DateTime cutoffRuns)
        {
            var runs = log.MapRuns.Where(r => r.FinishedAt >= cutoffRuns).ToList();
            mapsRun = runs.Count;
            avgMapTime = mapsRun > 0 ? TimeSpan.FromSeconds(runs.Average(r => r.Duration.TotalSeconds)) : TimeSpan.Zero;
        }
        else
        {
            mapsRun = log.MapsRun;
            avgMapTime = log.AvgMapTime;
        }

        double rawHours;
        if (since is DateTime cutoff)
        {
            var start = log.SessionStart != default && log.SessionStart > cutoff ? log.SessionStart : cutoff;
            var end = nowOverride ?? (log.SessionEnd >= cutoff ? log.SessionEnd : DateTime.Now);
            rawHours = Math.Max(0, (end - start).TotalHours);
        }
        else if (log.SessionStart != default)
        {
            var end = nowOverride ?? (log.SessionEnd != default ? log.SessionEnd : DateTime.Now);
            rawHours = (end - log.SessionStart).TotalHours;
        }
        else if (log.mapDurations.Count > 0)
        {
            rawHours = log.mapDurations.Sum(d => d.TotalHours);
        }
        else if (log.Whispers.Count >= 2)
        {
            rawHours = (log.Whispers.Max(w => w.At) - log.Whispers.Min(w => w.At)).TotalHours;
        }
        else if (log.Whispers.Count == 1 && nowOverride != null)
        {
            rawHours = (nowOverride.Value - log.Whispers[0].At).TotalHours;
        }
        else
        {
            rawHours = 0;
        }
        double hours = Math.Max(1.0 / 60.0, rawHours);
        double mapsPerHour = mapsRun > 0 ? Math.Round(mapsRun / hours, 1) : 0;

        var sold = log.Whispers.Where(w => w.Incoming && soldIds.Contains(w.Id) && (since == null || w.At >= since.Value)).ToList();
        decimal exInDiv = currencyRates != null && TryLookupRate(currencyRates, "Exalted Orb", out var exQ) && exQ.Value > 0 ? exQ.Value : 0m;
        decimal soldExalted = 0m;
        var unconverted = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);

        foreach (var w in sold)
        {
            var cur = (w.Currency ?? "").Trim().ToLowerInvariant()
                .Replace("orbs of ", "orb of ")
                .Replace("mirrors of ", "mirror of ");
            if (cur.EndsWith(" orbs")) cur = cur[..^5].Trim();
            else if (cur.EndsWith(" orb")) cur = cur[..^4].Trim();
            if (cur is "exalted" or "ex")
            {
                soldExalted += w.Amount;
                continue;
            }
            if (cur is "divine" or "div")
            {
                if (exInDiv > 0) soldExalted += w.Amount / exInDiv;
                else AddUnconverted(unconverted, cur, w.Amount);
                continue;
            }
            string mapped = CurrencyAliases.TryGetValue(cur, out var alias)
                ? alias
                : cur == "" ? "" : System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(cur) + " Orb";
            if (currencyRates != null && exInDiv > 0
                && ((mapped != "" && TryLookupRate(currencyRates, mapped, out var rate))
                    || (!string.IsNullOrEmpty(w.Currency) && TryLookupRate(currencyRates, w.Currency, out rate))
                    || (cur != "" && TryLookupRate(currencyRates, cur, out rate)))
                && rate.Value > 0)
            {
                soldExalted += w.Amount * (rate.Value / exInDiv);
            }
            else
            {
                AddUnconverted(unconverted, cur == "" ? (w.Currency ?? "unknown") : cur, w.Amount);
            }
        }

        decimal roundedSold = Math.Round(soldExalted, 2);
        decimal exPerHour = soldExalted > 0 ? Math.Round(soldExalted / (decimal)hours, 1) : 0m;
        string unconvertedSummary = unconverted.Count == 0
            ? ""
            : string.Join(", ", unconverted.Select(p => $"{p.Value:0.##} {p.Key}"));

        return new SessionPace(mapsRun, avgMapTime, mapsPerHour, sold.Count, roundedSold, exPerHour, unconvertedSummary);
    }

    static bool TryLookupRate(Dictionary<string, QuoteValue> rates, string key, out QuoteValue quote)
    {
        if (rates.TryGetValue(key, out quote!)) return true;
        foreach (var pair in rates)
        {
            if (pair.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                quote = pair.Value;
                return true;
            }
        }
        quote = null!;
        return false;
    }

    static void AddUnconverted(Dictionary<string, decimal> map, string key, decimal amount)
    {
        map[key] = map.TryGetValue(key, out var prev) ? prev + amount : amount;
    }
}
