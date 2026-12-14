namespace Ember;

public enum EndedReason { Unknown, UserEnded, GameClosed, ProcessReplaced, CharacterSwitch, Inactivity }
public enum EvaluationKind { PriceCheck, Compare }
public enum LedgerPriceSource { ListedWhisper, UserEdited, UserEntered, Unknown }

public sealed class LedgerEvaluation
{
    public string Id { get; set; } = "";
    public DateTime At { get; set; }
    public EvaluationKind Kind { get; set; }
    public string Item { get; set; } = "";
    public string? BaseType { get; set; }
    public string? Slot { get; set; }
    public string? Result { get; set; }
    public string? Note { get; set; }
}

public sealed record LedgerPolicy(
    bool SaveTrades = true,
    bool SaveEvaluations = true,
    bool SaveNotes = true,
    int RetentionSessions = 100)
{
    public static LedgerPolicy From(Preferences pref) => new(
        pref.SaveTradeHistory, pref.SaveItemEvaluations, pref.SaveSessionNotes, pref.HistoryRetentionSessions);
}

public sealed record JournalImportResult(bool Ok, string Message, int Sessions, int Trades, int Evaluations);

public sealed record JournalSummary(
    int Sessions, TimeSpan Duration, int Maps, TimeSpan AverageMap, double MapsPerHour,
    int Whispers, int CompletedWhisper, int CompletedManual, int Purchases,
    int Pending, int Cancelled, int Evaluations, int DistinctItems,
    int CampaignDone, int AtlasDone, int BuildGoalsDone, int BuildGoalsTotal,
    DateTime From, DateTime To, int PricedCompleted);
