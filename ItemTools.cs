using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using System.IO;
namespace Ember;

public record ItemData(string Title, string Rarity, string Base, string[] Mods)
{
    public static ItemData Parse(string raw)
    {
        var title = Context.ItemTitle(raw);
        var parts = raw.Replace("\r", "").Split("--------", StringSplitOptions.TrimEntries);
        var header = parts[0].Split('\n', StringSplitOptions.TrimEntries);
        var rarity = header.First(s => s.StartsWith("Rarity: "))[8..];
        var mods = parts.Skip(1).SelectMany(p => p.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(s => !Regex.IsMatch(s, @"^(?:Requirements|Level|Str|Dex|Int|Item Level|Sockets|Stack Size|Note|Quality|Tier|Armour|Evasion Rating|Energy Shield|Physical Damage|Critical Hit Chance|Attacks per Second):") && Regex.IsMatch(s, @"\d|implicit|explicit|corrupted|unidentified", RegexOptions.IgnoreCase)).Take(30).ToArray();
        return new(title, rarity, header.Last(), mods);
    }
    public static string Explain(string mod)
    {
        var text = mod.ToLowerInvariant();
        if (text.Contains("resistance") && !text.Contains("penetrat")) return "Helps mitigate matching damage. Check your current cap.";
        if (text.Contains("maximum life")) return "Increases your life pool.";
        if (text.Contains("movement speed")) return "Helps with repositioning and avoiding attacks.";
        if (text.Contains("attack speed")) return "Speeds up attacks and may increase resource use.";
        if (text.Contains("critical")) return "Check your critical chance and damage bonus together.";
        if (text.Contains("mana")) return "Check skill costs and resource sustain.";
        if (text.Contains("damage")) return "Check whether this applies to your main skill and damage type.";
        if (text.Contains("corrupted")) return "Crafting options may be restricted.";
        return "";
    }
}
public partial class MainWindow
{
    string comparison = "";
    string? shot;
    async void Price(object s, RoutedEventArgs e)
    {
        var original = item;
        if (original == "") return;
        var league = currentLeague;
        if (candidate?.Rarity == "Rare") { Asks.Focus(); Warn("Use Search PoE 2 trade and paste comparable prices below."); return; }
        Quote.Text = "Checking poe.ninja…"; PriceButton.IsEnabled = false;
        try
        {
            var source = await knowledge.Market(Context.ItemTitle(original), league, default, Knowledge.Category(original));
            if (original != item || league != currentLeague) return;
            Quote.Text = source == null ? "No exact quote for this item and league. Check comparable listings." : source.Text + "\n";
            if (source != null) Quote.Inlines.Add(RichAnswer.Link(source.Title, source.Url));
        }
        catch { if (original == item) Quote.Text = "Quote unavailable. Try again later."; }
        finally { PriceButton.IsEnabled = item != ""; }
    }
    void ShowTools(object sender, RoutedEventArgs e)
    {
        if (pending != null || !Chat.IsVisible) return;
        ToolsHint.Text = $"In game, Alt+{profile.Prefs.Capture} captures the game window and Alt+{profile.Prefs.Analyze} copies a hovered item. Screenshots are sent once with your question.";
        ReviewStatus(); Warn(); Chat.Visibility = Visibility.Collapsed; Toolkit.Visibility = Visibility.Visible; SelectPage(0); DrawItems();
    }
    async void DrawItems()
    {
        int version = ++renderNumber;
        EnsureGear();
        candidate = item == "" ? null : Gear.Read(item);
        var other = comparison == "" ? null : Gear.Read(comparison);
        void Panel(StackPanel target, Gear? data)
        {
            target.Children.Clear();
            if (data == null) { target.Children.Add(new TextBlock { Text = target == FirstItem ? "Paste a copied item here." : "Paste B or save your equipped gear below.", Style = (Style)Resources["Hint"] }); return; }
            if (target == SecondItem && savedSlot != null) target.Children.Add(Line("Equipped · " + savedSlot, true));
            target.Children.Add(Line(data.Title, true));
            target.Children.Add(new TextBlock { Text = data.Rarity + (data.Title == data.Base ? "" : " · " + data.Base) + (data.Level > 0 ? " · iLvl " + data.Level : ""), Style = (Style)Resources["Hint"] });
            foreach (var property in data.Properties()) target.Children.Add(Line($"{property.Value:0.##} {property.Key}", true));
            foreach (var roll in data.Rolls.Take(30))
            {
                target.Children.Add(Line(Roll.Plain(roll.Text)));
                if (roll.Label != "") target.Children.Add(new TextBlock { Text = roll.Label, Style = (Style)Resources["Hint"], Foreground = Brushes.BurlyWood });
                if (ItemData.Explain(roll.Text) is { Length: > 0 } hint) target.Children.Add(new TextBlock { Text = hint, Style = (Style)Resources["Hint"] });
            }
            target.Children.Add(new Expander { Header = "Full text", Foreground = Brushes.BurlyWood, Margin = new Thickness(0, 8, 0, 0), Content = new TextBlock { Text = data.Raw, Style = (Style)Resources["Hint"] } });
        }
        Panel(FirstItem, candidate); Panel(SecondItem, other);
        var delta = candidate != null && other != null ? Gear.Delta(candidate, other) : "";
        Delta.Text = delta == "" ? "" : "A versus B · listed changes\n" + delta;
        RollStatus.Text = "";
        PasteRight.IsEnabled = item != "";
        CompareAction.IsEnabled = item != "" && comparison != "";
        CraftAction.IsEnabled = MarketAction.IsEnabled = PriceButton.IsEnabled = ModAction.IsEnabled = item != "";
        PriceButton.Content = candidate?.Rarity == "Rare" ? "Estimate with comparable listings" : "Check price on poe.ninja";
        ClearSecond.IsEnabled = comparison != "";
        CraftHeading.Text = candidate?.Title ?? "Choose an item under Compare";
        CraftBody.Text = candidate?.Craft([]) ?? "";
        PoolLink.Inlines.Clear();
        DrawSlots(); TradeForm();
        if (StashPage.IsVisible) DrawStash();
        if (candidate == null || candidate.Slot == "" || !profile.Prefs.Research) return;
        try
        {
            RollStatus.Text = "Checking the modifier pool…";
            var pool = await knowledge.Affixes(candidate.Page, default);
            if (version != renderNumber || candidate == null) return;
            if (pool.Count == 0) { RollStatus.Text = candidate.Rolls.Any(r=>r.Tier!=null)?"Tiers and ranges from the in-game description.":candidate.Raw.Contains("Unidentified")?"Unidentified · hidden modifiers cannot be evaluated.":"Use advanced copy to show available tiers and ranges."; return; }
            candidate = candidate.Resolve(pool);
            Panel(FirstItem, candidate);
            if (other?.Page == candidate.Page) Panel(SecondItem, other.Resolve(pool));
            CraftBody.Text = candidate.Craft(pool);
            PoolLink.Inlines.Add(RichAnswer.Link("Modifier pool · PoE2DB", "https://poe2db.tw/us/" + candidate.Page));
            RollStatus.Text = "Game tiers take priority. Matched normal tiers use T1 for the highest bracket.";
        }
        catch { if (version == renderNumber) RollStatus.Text = "Modifier table unavailable. Showing copied values."; }
    }
    void PasteItem(object s, RoutedEventArgs e)
    {
        try
        {
            var raw = Clipboard.GetText().Trim();
            Context.ItemTitle(raw);
            if (s == PasteLeft) SetItem(raw); else { comparison = raw; savedSlot = null; }
            Warn(); DrawItems();
        }
        catch (ArgumentException ex) { Warn(ex.Message); }
        catch { Warn("Copy an item first."); }
    }
    void RemoveSecond(object s, RoutedEventArgs e) { comparison = ""; savedSlot = null; DrawItems(); }
    void Prepare(object s, RoutedEventArgs e)
    {
        Input.Text = s == CompareAction ? "Compare the two items side by side for my build. Show gains, losses and a recommendation." :
            s == CraftAction ? "Which crafting steps make sense for this item? Check rarity, modifier limits, risks and stop conditions before suggesting currency." :
            s == MarketAction ? "What makes this item valuable? Use only sourced prices for the selected league. If no direct quote exists, explain how to check comparable listings." :
            "Explain each modifier and highlight the strongest ones for my build.";
        if (s == CompareAction && Delta.Text != "") Input.Text += "\n" + Delta.Text;
        if (s == CraftAction && CraftBody.Text != "") Input.Text += "\nLocal crafting checks:\n" + CraftBody.Text;
        if (s == MarketAction && EstimateLabel.Text != "") Input.Text += "\nComparable listing estimate in " + currentLeague + ": " + EstimateLabel.Text;
        Cancel(s, e); Input.CaretIndex = Input.Text.Length;
    }
    public static (string Url, BitmapImage Preview) EncodeImage(Stream source)
    {
        var image = new BitmapImage();
        image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.StreamSource = source;
        image.EndInit(); image.Freeze();
        BitmapSource bitmap = image;
        var ratio = Math.Min(1, 1920d / Math.Max(image.PixelWidth, image.PixelHeight));
        if (ratio < 1) bitmap = new TransformedBitmap(image, new ScaleTransform(ratio, ratio));
        var encoder = new JpegBitmapEncoder { QualityLevel = 90 };
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = new MemoryStream(); encoder.Save(output);
        return ("data:image/jpeg;base64," + Convert.ToBase64String(output.ToArray()), image);
    }
    void AttachImage(Stream file)
    {
        (shot, Thumbnail.Source) = EncodeImage(file);
        AttachmentStrip.Visibility = Visibility.Visible;
        Cancel(this, new());
        if (ModelInfo()?.vision != true) Warn("A Vision model is required. Open Settings to choose one.");
    }
    void ChooseImage(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Game screenshots|*.png;*.jpg;*.jpeg;*.bmp" };
        if (dialog.ShowDialog(this) != true) return;
        try { using var file = dialog.OpenFile(); if (file.Length > 30 * 1024 * 1024) { Warn("Choose an image under 30 MB."); return; } AttachImage(file); }
        catch { Warn("Unable to read this screenshot."); }
    }
    void ClearShot() { shot = null; ReviewStatus(); Thumbnail.Source = null; AttachmentStrip.Visibility = Visibility.Collapsed; }
    void RemoveShot(object s, RoutedEventArgs e) => ClearShot();
}

