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
    const string Rates = """{"core":{"primary":"divine"},"items":[{"id":"exalted","name":"Exalted Orb","detailsId":"exalted-orb"},{"id":"divine","name":"Divine Orb","detailsId":"divine-orb"},{"id":"chaos","name":"Chaos Orb","detailsId":"chaos-orb"}],"lines":[{"id":"exalted","primaryValue":0.01},{"id":"divine","primaryValue":1},{"id":"chaos","primaryValue":0.005}]}""";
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
        if (url.Contains("exchange/current/overview")) return Json(Rates);
        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }
}
