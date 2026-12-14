using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;

/// A stand-in for the PoE 2 trade API and poe.ninja's exchange: canned answers, request log, optional rate-limit refusal.
class TradeFixture : HttpMessageHandler
{
    public readonly List<string> Requests = [];
    public string LastSearch = "";
    public bool Refuse;
    public bool EmptySearch;
    public bool ChaosNonFlippable;
    public bool FailReference;
    public bool SentCookie;
    public const string StatsBody = """{"result":[{"id":"explicit","label":"Explicit","entries":[{"id":"explicit.stat_3299347043","text":"# to maximum Life","type":"explicit"},{"id":"explicit.stat_3372524247","text":"#% to Fire Resistance","type":"explicit"},{"id":"explicit.stat_2250533757","text":"#% increased Movement Speed","type":"explicit"},{"id":"explicit.stat_2991437133","text":"#% increased Damage Taken","type":"explicit"}]},{"id":"implicit","label":"Implicit","entries":[{"id":"implicit.stat_3917489142","text":"#% increased Rarity of Items found","type":"implicit"}]}]}""";
    public const string StaticBody = """{"result":[{"id":"Currency","label":"Currency","entries":[{"id":"exalted","text":"Exalted Orb"},{"id":"divine","text":"Divine Orb"},{"id":"chaos","text":"Chaos Orb"}]}]}""";
    public static string Seed()
    {
        var folder = Path.Combine(Path.GetTempPath(), "ember-trade-fixture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "trade-stats.json"), StatsBody);
        File.WriteAllText(Path.Combine(folder, "trade-static.json"), StaticBody);
        return folder;
    }
    public const string Listings = """
    {"result":[
     {"id":"a","listing":{"indexed":"2026-12-13T01:00:00Z","account":{"name":"Seller#1"},"price":{"type":"~price","amount":2,"currency":"exalted"}},"item":{"name":"Doom Loop","typeLine":"Gold Ring","baseType":"Gold Ring","ilvl":70,"explicitMods":[{"description":"+60 to maximum Life"},{"description":"+20% to [Resistances|Fire Resistance]"}]}},
     {"id":"b","listing":{"indexed":"2026-12-12T22:00:00Z","account":{"name":"Seller#2"},"price":{"type":"~price","amount":3,"currency":"exalted"}},"item":{"name":"","typeLine":"Gold Ring of the Hearth","baseType":"Gold Ring","ilvl":55,"explicitMods":["+52 to maximum Life"]}},
     {"id":"c","listing":{"indexed":"2026-12-12T10:00:00Z","account":{"name":"Seller#3"},"price":{"type":"~price","amount":1,"currency":"divine"}},"item":{"name":"Grim Coil","typeLine":"Gold Ring","baseType":"Gold Ring","ilvl":80,"explicitMods":[]}},
     null
    ]}
    """;
    const string Rates = """{"core":{"primary":"divine"},"items":[{"id":"exalted","name":"Exalted Orb","detailsId":"exalted-orb"},{"id":"divine","name":"Divine Orb","detailsId":"divine-orb"},{"id":"chaos","name":"Chaos Orb","detailsId":"chaos-orb"},{"id":"alch","name":"Orb of Alchemy","detailsId":"orb-of-alchemy"}],"lines":[{"id":"exalted","primaryValue":0.01,"volumePrimaryValue":8600,"sparkline":{"totalChange":-12.5,"data":[null,0,-3.2,-6.1,-8.4,-10.0,-12.5]}},{"id":"divine","primaryValue":1,"volumePrimaryValue":12400,"sparkline":{"totalChange":4.2,"data":[0,0.5,1.2,2.0,2.8,3.6,4.2]}},{"id":"chaos","primaryValue":0.005,"volumePrimaryValue":1500,"sparkline":{"totalChange":8.6,"data":[0,1.1,2.4,3.8,5.1,7.0,8.6]}},{"id":"alch","primaryValue":0.002,"volumePrimaryValue":420,"sparkline":{"totalChange":0,"data":[null,null,null,null,null,0,0]}}]}""";
    const string DeliriumRates = """{"core":{"primary":"divine"},"items":[{"id":"liquid-despair","name":"Liquid Despair","detailsId":"liquid-despair"},{"id":"liquid-disgust","name":"Liquid Disgust","detailsId":"liquid-disgust"},{"id":"liquid-envy","name":"Liquid Envy","detailsId":"liquid-envy"}],"lines":[{"id":"liquid-despair","primaryValue":0.08,"sparkline":{"totalChange":6.4,"data":[0,1.2,2.4,3.1,4.8,5.5,6.4]}},{"id":"liquid-disgust","primaryValue":0.04,"sparkline":{"totalChange":-2.0,"data":[0,-0.5,-1.0,-1.2,-1.5,-1.8,-2.0]}},{"id":"liquid-envy","primaryValue":0.02}]}""";
    const string EssenceRates = """{"core":{"primary":"divine"},"items":[{"id":"essence-of-ruin","name":"Essence of Ruin","detailsId":"essence-of-ruin"},{"id":"greater-essence-of-haste","name":"Greater Essence of Haste","detailsId":"greater-essence-of-haste"}],"lines":[{"id":"essence-of-ruin","primaryValue":0.03,"sparkline":{"totalChange":3.5,"data":[0,0.5,1.0,1.8,2.4,3.0,3.5]}},{"id":"greater-essence-of-haste","primaryValue":0.25}]}""";
    const string BreachRates = """{"core":{"primary":"divine"},"items":[{"id":"breach-splinter","name":"Breach Splinter","detailsId":"breach-splinter"},{"id":"chayula-catalyst","name":"Chayula's Catalyst","detailsId":"chayula-catalyst"}],"lines":[{"id":"breach-splinter","primaryValue":0.005,"sparkline":{"totalChange":1.5,"data":[0,0.2,0.5,0.8,1.0,1.2,1.5]}},{"id":"chayula-catalyst","primaryValue":0.06}]}""";
    const string FragmentRates = """{"core":{"primary":"divine"},"items":[{"id":"simulacrum-splinter","name":"Simulacrum Splinter","detailsId":"simulacrum-splinter"},{"id":"audience-with-the-king","name":"An Audience with the King","detailsId":"audience-with-the-king"}],"lines":[{"id":"simulacrum-splinter","primaryValue":0.004,"sparkline":{"totalChange":-3.1,"data":[0,-0.4,-0.9,-1.5,-2.1,-2.6,-3.1]}},{"id":"audience-with-the-king","primaryValue":1.4}]}""";
    const string RitualRates = """{"core":{"primary":"divine"},"items":[{"id":"omen-of-whittling","name":"Omen of Whittling","detailsId":"omen-of-whittling"},{"id":"omen-of-sinistral-erasure","name":"Omen of Sinistral Erasure","detailsId":"omen-of-sinistral-erasure"}],"lines":[{"id":"omen-of-whittling","primaryValue":1.2,"sparkline":{"totalChange":4.0,"data":[0,1,2,3,4]}},{"id":"omen-of-sinistral-erasure","primaryValue":0.45}]}""";
    const string RunesRates = """{"core":{"primary":"divine"},"items":[{"id":"iron-rune","name":"Iron Rune","detailsId":"iron-rune"},{"id":"greater-iron-rune","name":"Greater Iron Rune","detailsId":"greater-iron-rune"},{"id":"lesser-rune-of-alacrity","name":"Lesser Rune of Alacrity","detailsId":"lesser-rune-of-alacrity"}],"lines":[{"id":"iron-rune","primaryValue":0.01,"sparkline":{"totalChange":2.0,"data":[0,0.5,1.0,1.5,2.0]}},{"id":"greater-iron-rune","primaryValue":0.08},{"id":"lesser-rune-of-alacrity","primaryValue":0.02}]}""";
    const string SoulCoresRates = """{"core":{"primary":"divine"},"items":[{"id":"soul-core-of-tacati","name":"Soul Core of Tacati","detailsId":"soul-core-of-tacati"},{"id":"soul-core-of-azcapa","name":"Soul Core of Azcapa","detailsId":"soul-core-of-azcapa"}],"lines":[{"id":"soul-core-of-tacati","primaryValue":0.15,"sparkline":{"totalChange":5.2,"data":[0,1.1,2.5,4.0,5.2]}},{"id":"soul-core-of-azcapa","primaryValue":0.35}]}""";
    const string IdolsRates = """{"core":{"primary":"divine"},"items":[{"id":"idol-of-egrin","name":"Idol of Egrin","detailsId":"idol-of-egrin"},{"id":"fox-idol","name":"Fox Idol","detailsId":"fox-idol"}],"lines":[{"id":"idol-of-egrin","primaryValue":0.07},{"id":"fox-idol","primaryValue":0.18}]}""";
    const string AbyssRates = """{"core":{"primary":"divine"},"items":[{"id":"preserved-jawbone","name":"Preserved Jawbone","detailsId":"preserved-jawbone"},{"id":"abyssal-collarbone","name":"Abyssal Collarbone","detailsId":"abyssal-collarbone"},{"id":"gnawed-rib","name":"Gnawed Rib","detailsId":"gnawed-rib"},{"id":"kurgals-gaze","name":"Kurgal's Gaze","detailsId":"kurgals-gaze"}],"lines":[{"id":"preserved-jawbone","primaryValue":0.12},{"id":"abyssal-collarbone","primaryValue":0.09},{"id":"gnawed-rib","primaryValue":0.04},{"id":"kurgals-gaze","primaryValue":0.6}]}""";
    const string ExpeditionRates = """{"core":{"primary":"divine"},"items":[{"id":"exotic-coinage","name":"Exotic Coinage","detailsId":"exotic-coinage"},{"id":"expedition-logbook","name":"Expedition Logbook","detailsId":"expedition-logbook"},{"id":"black-scythe-artifact","name":"Black Scythe Artifact","detailsId":"black-scythe-artifact"}],"lines":[{"id":"exotic-coinage","primaryValue":0.03},{"id":"expedition-logbook","primaryValue":0.22},{"id":"black-scythe-artifact","primaryValue":0.006}]}""";
    const string ExaltedHistory = """{"core":{"primary":"divine"},"pairs":[{"id":"divine","rate":0.01,"volumePrimaryValue":8600,"history":[{"timestamp":"2026-12-10T00:00:00Z","rate":0.012,"volumePrimaryValue":4200},{"timestamp":"2026-12-11T00:00:00Z","rate":0.0115,"volumePrimaryValue":5100},{"timestamp":"2026-12-12T00:00:00Z","rate":0.0108,"volumePrimaryValue":6900},{"timestamp":"2026-12-13T00:00:00Z","rate":0.01,"volumePrimaryValue":8600}]}]}""";
    const string UniqueAcc = """{"core":{"primary":"divine"},"lines":[{"name":"Ingenuity","baseType":"Utility Belt","primaryValue":18.5,"listingCount":64,"corrupted":false,"detailsId":"ingenuity-utility-belt","sparkLine":{"totalChange":14.2,"data":[0,2.1,5.0,7.5,9.8,12.1,14.2]}}]}""";
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
    {
        var url = req.RequestUri!.ToString();
        Requests.Add(req.Method + " " + url);
        if (req.Headers.Contains("Cookie")) SentCookie = true;
        HttpResponseMessage Json(string body, HttpStatusCode code = HttpStatusCode.OK, string policy = "") 
        {
            var r = new HttpResponseMessage(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            if (policy != "") { r.Headers.Add("X-Rate-Limit-Ip", policy); r.Headers.Add("X-Rate-Limit-Ip-State", "1:10:0"); }
            return r;
        }
        if (url.Contains("api/data/index-state"))
            return Json("""{"economyLeagues":[{"name":"Standard"},{"name":"Hardcore"}]}""");
        if (url.Contains("/api/trade2/data/stats") && !FailReference) return Json(StatsBody);
        if (url.Contains("/api/trade2/data/static") && !FailReference) return Json(StaticBody);
        if (url.Contains("/api/trade2/search/"))
        {
            if (Refuse)
            {
                var refused = Json("{}", HttpStatusCode.TooManyRequests, "5:10:60");
                refused.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(45));
                return refused;
            }
            LastSearch = await req.Content!.ReadAsStringAsync(token);
            if (LastSearch.Contains("Not A Base")) return Json("""{"error":{"code":2,"message":"Unknown item base type: Not A Base"}}""", HttpStatusCode.BadRequest);
            if (EmptySearch) return Json("""{"id":"Q0","complexity":1,"result":[],"total":0}""", policy: "5:10:60,15:60:300,30:300:1800");
            return Json("""{"id":"Q1","complexity":3,"result":["a","b","c"],"total":42}""", policy: "5:10:60,15:60:300,30:300:1800");
        }
        if (url.Contains("/api/trade2/fetch/a,b,c"))
        {
            if (ChaosNonFlippable)
                return Json("""{"result":[{"id":"a","listing":{"indexed":"2026-12-13T01:00:00Z","account":{"name":"Seller#1"},"price":{"type":"~price","amount":5,"currency":"chaos"}},"item":{"name":"Chaos Band","typeLine":"Amethyst Ring","baseType":"Amethyst Ring","ilvl":70,"explicitMods":[]}},{"id":"b","listing":{"indexed":"2026-12-12T22:00:00Z","account":{"name":"Seller#2"},"price":{"type":"~price","amount":5,"currency":"chaos"}},"item":{"name":"","typeLine":"Amethyst Ring","baseType":"Amethyst Ring","ilvl":70,"explicitMods":[]}},{"id":"c","listing":{"indexed":"2026-12-12T10:00:00Z","account":{"name":"Seller#3"},"price":{"type":"~price","amount":1,"currency":"vaal"}},"item":{"name":"","typeLine":"Amethyst Ring","baseType":"Amethyst Ring","ilvl":70,"explicitMods":[]}}]}""", policy: "12:4:10,16:12:300");
            return Json(Listings, policy: "12:4:10,16:12:300");
        }
        if (url.Contains("exchange/current/overview") && url.Contains("type=Delirium")) return Json(DeliriumRates);
        if (url.Contains("exchange/current/overview") && url.Contains("type=Essences")) return Json(EssenceRates);
        if (url.Contains("exchange/current/overview") && url.Contains("type=Breach")) return Json(BreachRates);
        if (url.Contains("exchange/current/overview") && url.Contains("type=Fragments")) return Json(FragmentRates);
        if (url.Contains("exchange/current/overview") && url.Contains("type=Ritual")) return Json(RitualRates);
        if (url.Contains("exchange/current/overview") && url.Contains("type=Runes")) return Json(RunesRates);
        if (url.Contains("exchange/current/overview") && url.Contains("type=SoulCores")) return Json(SoulCoresRates);
        if (url.Contains("exchange/current/overview") && url.Contains("type=Idols")) return Json(IdolsRates);
        if (url.Contains("exchange/current/overview") && url.Contains("type=Abyss")) return Json(AbyssRates);
        if (url.Contains("exchange/current/overview") && url.Contains("type=Expedition")) return Json(ExpeditionRates);
        if (url.Contains("exchange/current/overview")) return Json(Rates);
        if (url.Contains("exchange/current/details")) return Json(ExaltedHistory);
        if (url.Contains("stash/current/item/overview") && url.Contains("UniqueAccessories")) return Json(UniqueAcc);
        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }
}
