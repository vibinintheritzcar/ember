using Ember;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Globalization;
static class Live
{
    public static void Run(string mode = "")
    {
        var saved = Profile.Load();
        if (saved.Model != "meta/muse-ember-1.1:free" || saved.Secret == "") throw new Exception("Expected selected free model");
        var p = new Profile(saved.Model, saved.Secret);
        var visual = new DrawingVisual();
        using (var g = visual.RenderOpen())
        {
            g.DrawRectangle(Brushes.Black, null, new Rect(0, 0, 600, 200));
            g.DrawText(new FormattedText(mode switch { "prices" => "5 Exalted Orbs\n8 Exalted Orbs\n10 Exalted Orbs", "stacks" => "12 Exalted Orb\n3 Divine Orb", _ => "TEST INVENTORY\n27 × Orb of Alchemy" }, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 38, Brushes.Gold, 1), new Point(30, 25));
        }
        var bitmap = new RenderTargetBitmap(600, 200, 96, 96, PixelFormats.Pbgra32); bitmap.Render(visual);
        using var ms = new MemoryStream();
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bitmap)); enc.Save(ms); ms.Position = 0;
        var image = MainWindow.EncodeImage(ms);
        using var http = new HttpClient();
        var router = new Router(http);
        if (mode != "")
        {
            var stash = mode == "stacks";
            var response = router.Ask(p, [new Message("user", Review.Prompt(stash))], default, null, u => Console.WriteLine(u.Label), image.Url).GetAwaiter().GetResult();
            var output = Review.Parse(response, stash, ["Divine Orb", "Exalted Orb"]);
            Console.WriteLine(output);
            if (stash ? (!output.Contains("12 Exalted Orb") || !output.Contains("3 Divine Orb")) : Trade.Estimate(Trade.Parse(output, "exalted"), "exalted", new()).Median != 8) throw new Exception("Incorrect OCR");
            return;
        }
        var sources = new Knowledge(http).Lookup("Orb of Alchemy", "", "", "Orb of Alchemy", "", default).GetAwaiter().GetResult();
        var reference = sources.First(s => s.Title.Contains("Wiki") || s.Title.Contains("PoE2DB"));
        var q = "Read the attached synthetic inventory. State the exact number and item name, then briefly explain what the item does citing [1]. Reply in under 45 words.\n[1] " + reference.Text;
        var messages = Router.Messages(p, "", "", [], q);
        int pieces = 0; Usage usage = null;
        var answer = router.Ask(p, messages, default, _ => pieces++, u => { usage = u; Console.WriteLine(u.Label); }, image.Url).GetAwaiter().GetResult();
        Console.WriteLine($"Model {p.Model}, chunks {pieces}, {usage?.Label}\n{answer}");
        if (!answer.Contains("27") || !answer.Contains("Alchemy") || pieces == 0 || usage == null) throw new Exception("Vision or metering incomplete");
    }
}
