using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ember;

/// Recorded fixtures for the Continuity Journal QA suite (W4). Nothing here touches the real
/// profile folder: callers write these strings into their own temporary storage.
public static class JournalFixtures
{
    public const string Character = "Kaelen";
    public const string ClassName = "Deadeye";
    public const string Mira = "Mira";
    public const string MiraClass = "Invoker";
    public const int Level = 80;
    public const int Pid = 4242;
    public const string MapZone = "MapFixture";
    public const string Seller = "BuyerAlpha";
    public const string Item = "Storm Band";
    public const decimal Amount = 15m;
    public const string Currency = "exalted";
    public const string MiraMapZone = "MapMiraFixture";
    public const string MiraSeller = "SellerMira";
    public const string MiraItem = "Mira Band";
    public const decimal MiraAmount = 3m;
    public const string MiraCurrency = "divine";

    static readonly JsonSerializerOptions Format = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    /// A session that is recent enough that the two-hour inactivity inference does not close it
    /// while a restart check is running. Fixed once per process so repeated reads agree.
    public static readonly DateTime SessionStart = Truncate(DateTime.Now.AddMinutes(-50));
    public static DateTime WhisperAt => SessionStart.AddMinutes(12);
    public static DateTime CloseAt => SessionStart.AddMinutes(20);

    static DateTime Truncate(DateTime value) => new(value.Ticks - value.Ticks % TimeSpan.TicksPerSecond, value.Kind);

    static string Stamp(DateTime at) => at.ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture);
    static string JsonDate(DateTime at) => at.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
    static string Lines(params string[] lines) => string.Join("\r\n", lines) + "\r\n";
    static string Line(DateTime at, string body) => $"{Stamp(at)} 1 1 {body}";

    /// A realistic CRLF Client.txt tail: level-up, one endgame map generation/entry/exit,
    /// hideout, one incoming trade whisper, and the exact `Closing game gracefully` line.
    public static string ClientSession(bool gracefulClose = true) => ClientSession(SessionStart, gracefulClose);

    public static string ClientSession(DateTime start, bool gracefulClose = true)
    {
        var at = Truncate(start);
        var lines = new List<string>
        {
            Line(at, "[INFO Client " + Pid + "] : " + Character + " (" + ClassName + ") is now level " + Level),
            Line(at, "[DEBUG Client " + Pid + "] Generating level " + Level + " area \"" + MapZone + "\" with seed 42"),
            Line(at, "[INFO Client " + Pid + "] : You have entered " + MapZone + "."),
            Line(at.AddMinutes(5), "[INFO Client " + Pid + "] : You have entered Hideout."),
            Line(at.AddMinutes(12), "[INFO Client " + Pid + "] @From " + Seller + ": Hi, I would like to buy your " + Item + " listed for " + Amount.ToString(CultureInfo.InvariantCulture) + " " + Currency + " in Standard")
        };
        if (gracefulClose)
            lines.Add(Line(at.AddMinutes(20), "[INFO Client " + Pid + "] Closing game gracefully"));
        return Lines([.. lines]);
    }

    /// The exact shutdown line for the default fixture, for appending after a running-session read.
    public static string GracefulCloseLine() =>
        Line(CloseAt, "[INFO Client " + Pid + "] Closing game gracefully") + "\r\n";

    /// The same recorded tail, but the log names Mira instead of the pinned Kaelen. Pinning is a
    /// display/build choice, so the map and whisper here must be attributed to the character the
    /// log names, not to the pinned character.
    public static string MiraClientSession(bool gracefulClose = false)
    {
        var at = Truncate(SessionStart);
        var lines = new List<string>
        {
            Line(at, "[INFO Client " + Pid + "] : " + Mira + " (" + MiraClass + ") is now level " + Level),
            Line(at, "[DEBUG Client " + Pid + "] Generating level " + Level + " area \"" + MiraMapZone + "\" with seed 77"),
            Line(at, "[INFO Client " + Pid + "] : You have entered " + MiraMapZone + "."),
            Line(at.AddMinutes(5), "[INFO Client " + Pid + "] : You have entered Hideout."),
            Line(at.AddMinutes(12), "[INFO Client " + Pid + "] @From " + MiraSeller + ": Hi, I would like to buy your " + MiraItem + " listed for "
                + MiraAmount.ToString(CultureInfo.InvariantCulture) + " " + MiraCurrency + " in Standard")
        };
        if (gracefulClose)
            lines.Add(Line(at.AddMinutes(20), "[INFO Client " + Pid + "] Closing game gracefully"));
        return Lines([.. lines]);
    }

    /// A display-ready session for UI and render fixtures. Maps are five minutes apart so the
    /// average pace is meaningful; callers add trades, evaluations and progress snapshots.
    public static LedgerSession Session(string character = Character, string league = "Standard",
        DateTime? started = null, DateTime? lastSeen = null, DateTime? closed = null, int maps = 0)
    {
        var start = Truncate(started ?? DateTime.Now.AddHours(-2));
        var seen = Truncate(lastSeen ?? (closed is DateTime close ? close.AddMinutes(-5) : DateTime.Now.AddMinutes(-1)));
        var session = new LedgerSession
        {
            Id = "fixture-" + Guid.NewGuid().ToString("N")[..10],
            Character = character,
            Class = character == Mira ? MiraClass : ClassName,
            Level = Level,
            League = league,
            LogSessionStart = start,
            StartedAt = start,
            LastSeenAt = seen,
            ClosedAt = closed is DateTime ended ? Truncate(ended) : null,
            EndedReason = closed == null ? EndedReason.Unknown : EndedReason.GameClosed
        };
        for (int i = 0; i < maps; i++)
        {
            session.Maps.Add(new LedgerMapRun
            {
                Key = session.Id + "-map-" + i.ToString(CultureInfo.InvariantCulture),
                Zone = MapZone + i.ToString(CultureInfo.InvariantCulture),
                AreaLevel = Level,
                DurationSeconds = 300 + i % 5 * 15,
                FinishedAt = start.AddMinutes(5 * (i + 1))
            });
        }
        return session;
    }

    public static string StoreJson(SessionStore store) => JsonSerializer.Serialize(store, Format);

    /// One closed session with two pending detected whispers and one completed sale. The History
    /// card must keep "detected" and "completed" separate: `Stats.Whispers` counts every incoming
    /// non-manual row, so using it alone conflates the two findings.
    public static string TradeSplitHistoryJson()
    {
        var now = DateTime.Now;
        var at = Truncate(now.AddHours(-2));
        var session = new LedgerSession
        {
            Id = "split-01",
            Character = Character,
            Class = ClassName,
            Level = Level,
            League = "Standard",
            LogSessionStart = at,
            StartedAt = at,
            LastSeenAt = at.AddMinutes(40),
            ClosedAt = at.AddMinutes(45),
            EndedReason = EndedReason.GameClosed
        };
        session.Trades.Add(SplitTrade("split-pending-1", at.AddMinutes(5), TradeState.Pending, "Pending Band One", 1m, "Exalted Orb"));
        session.Trades.Add(SplitTrade("split-pending-2", at.AddMinutes(10), TradeState.Pending, "Pending Band Two", 2m, "Divine Orb"));
        session.Trades.Add(SplitTrade("split-completed-1", at.AddMinutes(15), TradeState.Completed, "Completed Band", 5m, "Divine Orb"));
        var store = new SessionStore { SchemaVersion = 2, UpdatedAt = now };
        store.Sessions.Add(session);
        return JsonSerializer.Serialize(store, Format);
    }

    /// A hand-edited ledger from a broken build: one session has a null Character and one map has
    /// a DurationSeconds of double.MaxValue (TimeSpan.FromSeconds overflow); the other session is
    /// normal so a sanitized Journal still has a readable row.
    public static string MalformedLedgerJson()
    {
        var now = DateTime.Now;
        var good = Session(closed: now.AddHours(-1), maps: 1);
        var bad = new LedgerSession
        {
            Id = "malformed-01",
            Character = null!,
            Class = "",
            Level = 0,
            League = "Standard",
            LogSessionStart = now.AddHours(-3),
            StartedAt = now.AddHours(-3),
            LastSeenAt = now.AddHours(-2),
            ClosedAt = now.AddHours(-1),
            EndedReason = EndedReason.GameClosed
        };
        bad.Maps.Add(new LedgerMapRun
        {
            Key = "malformed-map",
            Zone = "Malformed Map",
            AreaLevel = 80,
            DurationSeconds = double.MaxValue,
            FinishedAt = now.AddHours(-2)
        });
        bad.Trades.Add(SplitTrade("malformed-trade", now.AddHours(-2), TradeState.Pending, "Malformed Band", 1m, "Exalted Orb"));
        var store = new SessionStore { SchemaVersion = 2, UpdatedAt = now };
        store.Sessions.Add(good);
        store.Sessions.Add(bad);
        return JsonSerializer.Serialize(store, Format);
    }

    static LedgerTrade SplitTrade(string id, DateTime at, TradeState state, string item, decimal amount, string currency) => new()
    {
        Id = id,
        At = at,
        Incoming = true,
        Item = item,
        Amount = amount,
        Currency = currency,
        State = state,
        PriceSource = LedgerPriceSource.ListedWhisper,
        UpdatedAt = at.AddMinutes(1)
    };

    /// The same shape but old enough that the clear marker must ignore it.
    public static string OldClientSession() =>
        ClientSession(Truncate(DateTime.Now.AddDays(-2).Date.AddHours(4)));

    /// A single post-clear activity line. Used only as a positive control: the clear marker must
    /// suppress old events but must not block a genuinely new log event forever.
    public static string FreshActivity(DateTime? at = null) =>
        Lines(Line(Truncate(at ?? DateTime.Now.AddSeconds(2)),
            "[INFO Client " + Pid + "] : " + Character + " (" + ClassName + ") is now level " + (Level + 1)));

    /// A 4 MiB tail-window fixture: ONE log-backed session with 120 maps and 120 whisper lines
    /// from distinct sellers. GameLog keeps only the last 20 whispers, so the ledger should ingest
    /// 120 maps and exactly 20 trades (Seller100..Seller119). This is not the 120-session paging
    /// fixture; use <see cref="LongStore"/> / <see cref="LongStoreJson"/> for that.
    public static string TailWindowClient(int maps = 120, DateTime? start = null, int pid = 4343)
    {
        var at = Truncate(start ?? DateTime.Today.AddDays(-1).AddHours(6));
        var lines = new List<string>
        {
            Line(at, "[INFO Client " + pid + "] : " + Character + " (" + ClassName + ") is now level 90")
        };
        for (int i = 0; i < maps; i++)
        {
            string zone = "MapLong" + i.ToString("000", CultureInfo.InvariantCulture);
            string seed = (1000 + i).ToString(CultureInfo.InvariantCulture);
            lines.Add(Line(at, "[DEBUG Client " + pid + "] Generating level 82 area \"" + zone + "\" with seed " + seed));
            lines.Add(Line(at, "[INFO Client " + pid + "] : You have entered " + zone + "."));
            at = at.AddMinutes(5);
            lines.Add(Line(at, "[INFO Client " + pid + "] : You have entered Hideout."));
            lines.Add(Line(at.AddSeconds(30), "[INFO Client " + pid + "] @From Seller" + i.ToString("000", CultureInfo.InvariantCulture)
                + ": Hi, I would like to buy your Long Item " + i.ToString("000", CultureInfo.InvariantCulture) + " listed for " + (i + 1) + " exalted in Standard"));
        }
        return Lines([.. lines]);
    }

    /// A recorded schema-v1 ledger: one closed session with a map, a completed whisper trade and
    /// campaign/Atlas snapshots. v2 fields are absent and must default on read.
    public static string V1LedgerJson() => """
    {
      "SchemaVersion": 1,
      "UpdatedAt": "2026-12-10T20:15:00",
      "Sessions": [
        {
          "Id": "v1-kaelen-01",
          "Character": "Kaelen",
          "Class": "Deadeye",
          "Level": 78,
          "League": "Standard",
          "LogSessionStart": "2026-12-10T18:00:00",
          "StartedAt": "2026-12-10T18:00:00",
          "LastSeenAt": "2026-12-10T20:10:00",
          "ClosedAt": "2026-12-10T20:15:00",
          "BaseVisits": 4,
          "BaseLevels": 0,
          "AreaLoads": 9,
          "LevelUps": 2,
          "Notes": "Old v1 session: farmed maps and sold a ring.",
          "Maps": [
            {
              "Key": "MapMire|900|638000000000000000",
              "Zone": "Mire",
              "AreaLevel": 75,
              "DurationSeconds": 420,
              "FinishedAt": "2026-12-10T18:07:00"
            }
          ],
          "Trades": [
            {
              "Id": "v1-trade-01",
              "At": "2026-12-10T19:00:00",
              "Incoming": true,
              "Item": "Storm Band",
              "Amount": 15,
              "Currency": "Exalted Orb",
              "State": "Completed",
              "UpdatedAt": "2026-12-10T19:05:00"
            }
          ],
          "CampaignDone": [ "a1-beira", "a1-crowbell" ],
          "AtlasDone": [ "Pinnacle bosses|The Arbiter of Ash" ]
        }
      ]
    }
    """;

    /// 120 closed sessions with one map, one trade and occasional evaluations each. The trade mix
    /// is deliberately varied: incoming whisper-priced/manual/edited sales, incoming pending and
    /// cancelled rows, and outgoing completed purchases. Used by the paging and aggregate checks;
    /// write it directly so save-time retention does not prune it.
    public static SessionStore LongStore(int sessions = 120)
    {
        var store = new SessionStore { SchemaVersion = 2, UpdatedAt = DateTime.Today.AddHours(-1) };
        var baseAt = DateTime.Today.AddDays(-1).AddHours(18);
        for (int i = 0; i < sessions; i++)
        {
            var started = baseAt.AddDays(-i);
            var closed = started.AddHours(2);
            var session = new LedgerSession
            {
                Id = "long-" + i.ToString("000", CultureInfo.InvariantCulture),
                Character = i % 3 == 2 ? "Mira" : Character,
                Class = i % 3 == 2 ? "Monk" : ClassName,
                Level = 90,
                League = "Standard",
                LogSessionStart = started,
                StartedAt = started,
                LastSeenAt = closed.AddMinutes(-5),
                ClosedAt = closed,
                EndedReason = i % 2 == 0 ? EndedReason.GameClosed : EndedReason.UserEnded,
                BaseVisits = 0,
                BaseLevels = 0,
                AreaLoads = 3,
                LevelUps = 1,
                Notes = i % 10 == 0 ? "Long fixture session " + i.ToString(CultureInfo.InvariantCulture) : "",
                CampaignDone = i % 2 == 0 ? ["a1-beira", "a1-crowbell"] : ["a1-beira"],
                AtlasDone = i % 4 == 0 ? ["Pinnacle bosses|The Arbiter of Ash", "Atlas mechanics|Waystones"] : ["Atlas mechanics|Waystones"],
                BuildGoalsDone = i % 5,
                BuildGoalsTotal = 5
            };
            session.Maps.Add(new LedgerMapRun
            {
                Key = session.Id + "-map",
                Zone = "Long Map " + i.ToString("000", CultureInfo.InvariantCulture),
                AreaLevel = 80,
                DurationSeconds = 360 + i % 7 * 15,
                FinishedAt = started.AddMinutes(7)
            });
            var trade = new LedgerTrade
            {
                Id = session.Id + "-trade",
                At = started.AddMinutes(20),
                Incoming = i % 8 != 3,
                Item = "Long Trade Item " + i.ToString("000", CultureInfo.InvariantCulture),
                Amount = 1 + i % 12,
                Currency = i % 2 == 0 ? "Exalted Orb" : "Divine Orb",
                State = i % 8 == 3 ? TradeState.Completed
                    : i % 8 == 7 ? TradeState.Cancelled
                    : i % 4 == 1 ? TradeState.Pending
                    : TradeState.Completed,
                UpdatedAt = started.AddMinutes(21),
                PriceSource = LedgerPriceSource.ListedWhisper
            };
            if (trade.State == TradeState.Completed && i % 8 == 0)
            {
                trade.ActualAmount = trade.Amount;
                trade.ActualCurrency = trade.Currency;
                trade.PriceSource = LedgerPriceSource.UserEdited;
                trade.UserEdited = true;
            }
            if (i % 20 == 0)
            {
                trade.Incoming = true;
                trade.Manual = true;
                trade.PriceSource = LedgerPriceSource.UserEntered;
                trade.UserEdited = true;
                trade.State = TradeState.Completed;
                trade.Item = "Manual Long Item " + i.ToString(CultureInfo.InvariantCulture);
            }
            session.Trades.Add(trade);
            if (i % 3 == 0)
                session.Evaluations.Add(new LedgerEvaluation
                {
                    Id = session.Id + "-eval",
                    At = started.AddMinutes(30),
                    Kind = i % 2 == 0 ? EvaluationKind.PriceCheck : EvaluationKind.Compare,
                    Item = "Evaluated Long Item " + i.ToString("000", CultureInfo.InvariantCulture),
                    BaseType = "Gold Ring",
                    Result = i % 2 == 0 ? "2 divine median of 12 listings" : "upgrade"
                });
            store.Sessions.Add(session);
        }
        return store;
    }

    public static string LongStoreJson(int sessions = 120) => JsonSerializer.Serialize(LongStore(sessions), Format);

    /// A future-schema ledger with an unknown root/session field. A reader must keep this file
    /// byte-identical, ignore the unknown fields and show what it understands read-only.
    public static string FutureLedgerJson() => """
    {
      "SchemaVersion": 99,
      "UpdatedAt": "2026-12-12T20:00:00",
      "FutureOnly": { "why": "a newer Ember wrote this" },
      "Sessions": [
        {
          "Id": "future-01",
          "Character": "Kaelen",
          "Class": "Deadeye",
          "Level": 92,
          "League": "Standard",
          "LogSessionStart": "2026-12-12T18:00:00",
          "StartedAt": "2026-12-12T18:00:00",
          "LastSeenAt": "2026-12-12T19:40:00",
          "ClosedAt": "2026-12-12T19:45:00",
          "EndedReason": "GameClosed",
          "Notes": "Written by a newer Ember.",
          "Maps": [
            {
              "Key": "MapFuture|77|638000000000000001",
              "Zone": "Future Map",
              "AreaLevel": 82,
              "DurationSeconds": 400,
              "FinishedAt": "2026-12-12T18:07:00"
            }
          ],
          "Trades": [
            {
              "Id": "future-trade-01",
              "At": "2026-12-12T19:00:00",
              "Incoming": true,
              "Item": "Future Ring",
              "Amount": 3,
              "Currency": "Divine Orb",
              "State": "Completed",
              "PriceSource": "UserEntered",
              "Manual": true,
              "UserEdited": true,
              "UpdatedAt": "2026-12-12T19:01:00"
            }
          ],
          "CampaignDone": [ "a1-beira" ],
          "AtlasDone": [ "Atlas mechanics|Waystones" ],
          "BuildGoalsDone": 4,
          "BuildGoalsTotal": 6,
          "FutureOnly": "unknown to this version"
        }
      ]
    }
    """;

    public sealed record CorruptLedgerFixture(string Ledger, string Backup, string Marker);

    /// Broken primary/backup/marker payloads. Every one must be refused as unreadable, and a
    /// valid backup beside a corrupt primary must still recover.
    public static CorruptLedgerFixture CorruptFiles() => new(
        Ledger: "{\"SchemaVersion\":2,\"UpdatedAt\":\"2026-12-13T00:00:00\",\"Sessions\":[{\"Id\":\"cut-off\"",
        Backup: "this is not session history",
        Marker: "{\"ClearedAt\":\"not-a-date\",\"Characters\":{\"Kaelen\":\"also-not-a-date\"}}");

    /// Product-shaped export envelope for import checks.
    public static string ExportJson(SessionStore store, DateTime? at = null) =>
        JsonSerializer.Serialize(new
        {
            app = "EmberJournal",
            schema = 2,
            exportedAt = at ?? DateTime.Now,
            store
        }, Format);
}
