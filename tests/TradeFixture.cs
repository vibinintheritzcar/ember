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
    public bool SentCookie;
    public static string Seed()
    {
        var folder = Path.Combine(Path.GetTempPath(), "ember-trade-fixture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "trade-stats.json"), """{"result":[{"id":"explicit","label":"Explicit","entries":[{"id":"explicit.stat_3299347043","text":"# to maximum Life","type":"explicit"},{"id":"explicit.stat_3372524247","text":"#% to Fire Resistance","type":"explicit"},{"id":"explicit.stat_2250533757","text":"#% increased Movement Speed","type":"explicit"}]},{"id":"implicit","label":"Implicit","entries":[{"id":"implicit.stat_3917489142","text":"#% increased Rarity of Items found","type":"implicit"}]}]}""");
        File.WriteAllText(Path.Combine(folder, "trade-static.json"), """{"result":[{"id":"Currency","label":"Currency","entries":[{"id":"exalted","text":"Exalted Orb"},{"id":"divine","text":"Divine Orb"},{"id":"chaos","text":"Chaos Orb"}]}]}""");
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
    const string DeliriumRates = """{"core":{"primary":"divine"},"items":[{"id":"liquid-despair","name":"Liquid Despair","detailsId":"liquid-despair"},{"id":"liquid-disgust","name":"Liquid Disgust","detailsId":"liquid-disgust"},{"id":"liquid-envy","name":"Liquid Envy","detailsId":"liquid-envy"}],"lines":[{"id":"liquid-despair","primaryValue":0.08},{"id":"liquid-disgust","primaryValue":0.04},{"id":"liquid-envy","primaryValue":0.02}]}""";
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
            return Json("""{"id":"Q1","complexity":3,"result":["a","b","c"],"total":42}""", policy: "5:10:60,15:60:300,30:300:1800");
        }
        if (url.Contains("/api/trade2/fetch/a,b,c")) return Json(Listings, policy: "12:4:10,16:12:300");
        if (url.Contains("exchange/current/overview") && url.Contains("type=Delirium")) return Json(DeliriumRates);
        if (url.Contains("exchange/current/overview")) return Json(Rates);
        if (url.Contains("exchange/current/details")) return Json(ExaltedHistory);
        if (url.Contains("stash/current/item/overview") && url.Contains("UniqueAccessories")) return Json(UniqueAcc);
        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }
}
