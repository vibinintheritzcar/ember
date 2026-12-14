using System.Globalization;

namespace Ember;

/// A Discord-ready summary of the current session. Everything here is already local:
/// map runs, area loads and marked-sold trade whispers. No seller names or whisper text is included.
public static class SessionRecap
{
    public static string FormatPace(TimeSpan span) =>
        span.TotalMinutes >= 1
            ? string.Create(CultureInfo.InvariantCulture, $"{(int)span.TotalMinutes}m {span.Seconds:00}s")
            : string.Create(CultureInfo.InvariantCulture, $"{(int)span.TotalSeconds}s");

    public static string FormatDuration(TimeSpan span) =>
        span.TotalHours >= 1
            ? string.Create(CultureInfo.InvariantCulture, $"{(int)span.TotalHours}h {span.Minutes:00}m")
            : span.TotalMinutes >= 1
                ? string.Create(CultureInfo.InvariantCulture, $"{(int)span.TotalMinutes}m {span.Seconds:00}s")
                : string.Create(CultureInfo.InvariantCulture, $"{(int)span.TotalSeconds}s");

    public static string Headline(SessionPace pace, int visits)
    {
        if (pace.MapsRun > 0)
            return string.Create(CultureInfo.InvariantCulture, $"{pace.MapsRun} {(pace.MapsRun == 1 ? "map" : "maps")} · {FormatPace(pace.AvgMapTime)} avg · {pace.MapsPerHour:0.0} maps/hr");
        return visits > 0 ? string.Create(CultureInfo.InvariantCulture, $"{visits} area {(visits == 1 ? "load" : "loads")} · no maps yet") : "No session activity yet";
    }

    public static string Detail(GameLog log, SessionPace pace, DateTime now, DateTime? since = null)
    {
        var start = log.SessionStart != default && (since is null || log.SessionStart > since) ? log.SessionStart : since;
        var end = log.SessionEnd != default && (start is null || log.SessionEnd > start) ? log.SessionEnd : now;
        var parts = new List<string>();
        if (start is DateTime from && end > from)
            parts.Add(FormatDuration(end - from));
        if (log.Visits > 0 || log.Levels > 0)
        {
            parts.Add($"{log.Visits} area {(log.Visits == 1 ? "load" : "loads")}");
            parts.Add($"{log.Levels} {(log.Levels == 1 ? "level-up" : "level-ups")}");
        }
        if (pace.SoldCount > 0)
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{pace.SoldCount} sold · {pace.SoldExalted:0.#} ex · {pace.ExaltedPerHour:0.#} ex/hr"));
        var last = (since is DateTime cutoff ? log.MapRuns.Where(r => r.FinishedAt >= cutoff) : log.MapRuns).LastOrDefault();
        if (last != null)
            parts.Add($"last: {last.Zone}" + (last.AreaLevel > 0 ? $" · Lv {last.AreaLevel}" : "") + $" · {FormatPace(last.Duration)}");
        return string.Join(" · ", parts);
    }

    public static string Text(GameLog log, SessionPace pace, string character, string league, DateTime now, DateTime? since = null)
    {
        var lines = new List<string> { "Ember · session recap" };
        if (!string.IsNullOrWhiteSpace(character)) lines.Add("Character: " + character.Trim());
        if (!string.IsNullOrWhiteSpace(league)) lines.Add("League: " + league.Trim());
        var detail = Detail(log, pace, now, since);
        if (detail != "") lines.Add(detail);
        if (pace.MapsRun > 0)
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"Maps: {pace.MapsRun} · avg {FormatPace(pace.AvgMapTime)} · {pace.MapsPerHour:0.0}/hr"));
        if (pace.SoldCount > 0)
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"Trades: {pace.SoldCount} sold · {pace.SoldExalted:0.#} ex · {pace.ExaltedPerHour:0.#} ex/hr")
                + (pace.UnconvertedSummary == "" ? "" : $" (+ {pace.UnconvertedSummary})"));
        if (lines.Count == 1) lines.Add("No maps or sales yet.");
        return string.Join("\n", lines);
    }
}
