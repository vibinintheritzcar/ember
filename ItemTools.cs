using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Documents;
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
    string comparison = "", craftText = "";
    static Visibility Shown(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
    /// Craft label: caption, open affix count as the figure, verdict line. Targets become rows with the tier at the right.
    void ShowCraft(string text)
    {
        craftText = text;
        CraftHeading.Text = candidate == null ? "" : $"{candidate.Title} · {candidate.Rarity} {(candidate.Title == candidate.Base ? "" : candidate.Base)}".Trim();
        int open = -1;
        if (candidate is { Rarity: "Magic" or "Rare" } g && !g.Rolls.Any(r => r.Side == "" || r.Side is "Prefix" or "Suffix" && r.Group == ""))
        {
            int limit = g.Rarity == "Magic" ? 1 : 3;
            int Count(string side) => g.Rolls.Where(r => r.Side == side).Select(r => r.Group).Distinct().Count();
            open = Math.Max(0, limit - Count("Prefix")) + Math.Max(0, limit - Count("Suffix"));
        }
        CraftFigure.Text = open < 0 ? "" : open.ToString(); CraftUnit.Text = open == 1 ? "OPEN AFFIX" : "OPEN AFFIXES";
        CraftFigureRow.Visibility = Shown(open >= 0);
        var parts = text.Replace('—', '–').Split("\n\n");
        var verdict = new List<string>(); var rest = new List<string>();
        CraftTargets.Children.Clear();
        foreach (var part in parts)
        {
            var lines = part.Split('\n');
            var head = System.Text.RegularExpressions.Regex.Match(lines[0], @"^(Prefix|Suffix) targets at item level (\d+):$");
            if (head.Success)
            {
                CraftTargets.Children.Add(new TextBlock { Text = $"{head.Groups[1].Value} targets · item level {head.Groups[2].Value}", Style = (Style)FindResource("Section"), Margin = new Thickness(0, 14, 0, 4) });
                foreach (var line in lines.Skip(1))
                {
                    var m = System.Text.RegularExpressions.Regex.Match(line.TrimStart('•', ' '), @"^(.*?) · (T\d+)$");
                    var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                    var tier = new TextBlock { Text = m.Success ? m.Groups[2].Value : "", Foreground = Palette.Muted, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top };
                    DockPanel.SetDock(tier, Dock.Right); row.Children.Add(tier);
                    row.Children.Add(new TextBlock { Text = m.Success ? m.Groups[1].Value : line.TrimStart('•', ' '), TextWrapping = TextWrapping.Wrap });
                    CraftTargets.Children.Add(row);
                }
            }
            else if (CraftTargets.Children.Count == 0) verdict.Add(part);
            else rest.Add(part);
        }
        CraftVerdict.Text = string.Join("\n", verdict);
        CraftBody.Text = string.Join("\n\n", rest);
        CraftBody.Visibility = Shown(rest.Count > 0);
    }
    string? shot;
    async void Price(object s, RoutedEventArgs e)
    {
        var original = item;
        if (original == "") return;
        var league = currentLeague;
        Quote.Text = "Checking poe.ninja…"; QuoteCard.Visibility = Visibility.Visible; PriceButton.IsEnabled = false;
        try
        {
            var source = await knowledge.Market(Context.ItemTitle(original), league, default, Knowledge.Category(original));
            if (original != item || league != currentLeague) return;
            Quote.Text = source == null ? "No exact quote for this item and league. Check comparable listings." : source.Text + "\n";
            if (source != null) Quote.Inlines.Add(RichAnswer.Link(source.Title, source.Url));
            try
            {
                var cat = Knowledge.Category(original);
                var table = await knowledge.Table(league, cat);
                if (original == item && league == currentLeague && table.TryGetValue(Context.ItemTitle(original), out var q))
                {
                    itemQuote = (original, league, q);
                    DrawPriceHistory();
                }
            }
            catch { }
        }
        catch { if (original == item) Quote.Text = "Quote unavailable. Try again later."; }
        finally { PriceButton.IsEnabled = item != ""; }
    }
    void ShowTools(object sender, RoutedEventArgs e)
    {
        if (pending != null || !Chat.IsVisible) return;
        ReviewStatus(); Warn(); Chat.Visibility = Visibility.Collapsed; Toolkit.Visibility = Visibility.Visible; SelectPage(0); DrawItems();
    }
    static bool QualityDiffers(Gear? g)
    {
        if (g == null) return false;
        var raw = g.Properties();
        var proj = g.PropertiesAtQuality(20);
        return raw.Count != proj.Count || raw.Any(kv => !proj.TryGetValue(kv.Key, out var v) || v != kv.Value);
    }
    async void DrawItems()
    {
        int version = ++renderNumber;
        EnsureGear();
        candidate = item == "" ? null : Gear.Read(item);
        var other = comparison == "" ? null : Gear.Read(comparison);
        bool normalizeQuality = CompareQuality20.IsChecked == true;
        CompareQuality20.Visibility = Shown(candidate != null && !Hazards.Applies(candidate));
        void Panel(StackPanel target, Gear? data)
        {
            target.Children.Clear();
            if (data == null) { target.Children.Add(new TextBlock { Text = target == FirstItem ? "Paste a copied item here." : "Paste B or save your equipped gear below.", Style = (Style)FindResource("Hint") }); return; }
            var headerTitle = Line(data.Title, true);
            headerTitle.Foreground = Palette.Rarity(data.Rarity);
            target.Children.Add(headerTitle);
            target.Children.Add(new TextBlock { Text = (target == SecondItem && savedSlot != null ? "Equipped " + savedSlot.ToLowerInvariant() + " · " : "") + data.Rarity + (data.Title == data.Base ? "" : " · " + data.Base) + (data.Level > 0 ? " · iLvl " + data.Level : ""), Style = (Style)FindResource("Hint") });
            var rawProps = data.Properties();
            var normProps = normalizeQuality ? data.PropertiesAtQuality(20) : rawProps;
            foreach (var property in rawProps)
            {
                TextBlock propLine;
                if (normalizeQuality && normProps.TryGetValue(property.Key, out var proj) && proj != property.Value)
                {
                    propLine = Line($"{proj:0.##} {property.Key} (@20% Q · now {property.Value:0.##})", true);
                    propLine.Foreground = Palette.Gain;
                }
                else
                {
                    propLine = Line($"{property.Value:0.##} {property.Key}", true);
                }
                Typography.SetNumeralAlignment(propLine, FontNumeralAlignment.Tabular);
                target.Children.Add(propLine);
                if (property.Key == "Listed hit DPS")
                {
                    var (physDps, nonPhysDps) = data.DamageBreakdown(normalizeQuality);
                    if (physDps > 0 || nonPhysDps > 0)
                    {
                        var breakdownLine = Theme.Sized(new TextBlock
                        {
                            Text = $"{physDps:0.##} Phys DPS · {nonPhysDps:0.##} Ele/Chaos DPS",
                            Foreground = Palette.Muted,
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(0, -1, 0, 4)
                        }, "SmallSize");
                        Typography.SetNumeralAlignment(breakdownLine, FontNumeralAlignment.Tabular);
                        target.Children.Add(breakdownLine);
                    }
                }
            }
            bool hasQualityTarget = rawProps.ContainsKey("Armour") || rawProps.ContainsKey("Evasion Rating") || rawProps.ContainsKey("Energy Shield") || data.DamageBreakdown().PhysDps > 0;
            if (!Hazards.Applies(data) && data.QualityPercent() == 0 && !data.IsCorrupted() && hasQualityTarget)
            {
                target.Children.Add(Theme.Sized(new TextBlock
                {
                    Text = "0% quality · Whetstones/Scraps add +20% multiplicative base value",
                    Foreground = Palette.Muted,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 4)
                }, "SmallSize"));
            }
            var graded = new Dictionary<Roll, RollGrade>();
            if (data.Grade() is { } gradeResult)
                foreach (var rg in gradeResult.Rolls) graded.TryAdd(rg.Roll, rg);
            var hazards = new Dictionary<Roll, HazardHit>();
            foreach (var hit in Hazards.Scan(data, gearStore.MutedHazards)) hazards.TryAdd(hit.Roll, hit);
            foreach (var roll in data.Rolls.Take(30))
            {
                var rollLine = Line(Roll.Plain(roll.Text));
                if (target == FirstItem && ItemData.Explain(roll.Text) is { Length: > 0 } hint) rollLine.ToolTip = hint;
                if (hazards.TryGetValue(roll, out var hit))
                {
                    var row = new DockPanel();
                    var mark = Hazards.Mark(hit);
                    DockPanel.SetDock(mark, Dock.Right); row.Children.Add(mark);
                    if (hit.Severe) rollLine.Foreground = Palette.Warn;
                    row.Children.Add(rollLine);
                    target.Children.Add(row);
                }
                else if (graded != null && graded.TryGetValue(roll, out var rg))
                {
                    var row = new DockPanel();
                    var pct = Theme.Sized(new TextBlock
                    {
                        Text = rg.Percent + "%",
                        Foreground = rg.Percent >= 80 ? Palette.Gain : Palette.Muted,
                        FontWeight = rg.Percent >= 80 ? FontWeights.SemiBold : FontWeights.Normal,
                        TextAlignment = TextAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Top,
                        Margin = new Thickness(8, 2, 0, 0),
                        ToolTip = $"Rolled {rg.Value:0.##} in {rg.Min:0.##}–{rg.Max:0.##}" + (rg.Inverted ? " (lower is better)" : "")
                    }, "SmallSize");
                    Typography.SetNumeralAlignment(pct, FontNumeralAlignment.Tabular);
                    DockPanel.SetDock(pct, Dock.Right); row.Children.Add(pct);
                    row.Children.Add(rollLine);
                    target.Children.Add(row);
                }
                else if (Worth.Mark(data, roll) is { } mark) { var marked = new DockPanel(); DockPanel.SetDock(mark, Dock.Right); marked.Children.Add(mark); marked.Children.Add(rollLine); target.Children.Add(marked); }
                else target.Children.Add(rollLine);
                if (roll.Label != "") target.Children.Add(new TextBlock { Text = roll.Label.Replace("Range ", "Range\u00A0").Replace("–", "\u2060–\u2060"), Style = (Style)FindResource("Hint"), Foreground = Palette.Faint });
            }
            target.Children.Add(new Expander { Header = "Full text", Margin = new Thickness(0, 8, 0, 0), Content = new TextBlock { Text = data.Raw, Style = (Style)FindResource("Hint") } });
        }
        Panel(FirstItem, candidate); Panel(SecondItem, other);
        var delta = candidate != null && other != null ? Gear.Delta(candidate, other, normalizeQuality) : "";
        bool qualityApplied = normalizeQuality && (QualityDiffers(candidate) || QualityDiffers(other));
        DeltaHeading.Text = qualityApplied ? "A minus B · projected at 20% quality" : "A minus B · listed changes";
        Delta.Text = delta == "" ? "" : (qualityApplied ? "A versus B · projected at 20% quality\n" : "A versus B · listed changes\n") + delta;
        DrawDelta(delta);
        DrawVerdict(candidate, other, normalizeQuality);
        if (candidate is { Rarity: "Unique" } uniq && DeltaCard.Visibility != Visibility.Visible)
        {
            var g = uniq.Grade();
            GradeHeading.Text = $"{uniq.Title} · Roll grade";
            GradeFigure.Text = g == null ? "" : g.Score.ToString();
            GradeUnit.Text = g == null ? "" : "PERCENT";
            GradeFigureRow.Visibility = Shown(g != null);
            GradeSummary.Text = g == null
                ? "No roll ranges in copied text. Copy with Ctrl+Alt+C in game to grade unique rolls."
                : $"{g.Graded} of {g.Total} modifiers have variable rolls · copied with Ctrl+Alt+C";
            GradeCard.Visibility = Visibility.Visible;
        }
        else GradeCard.Visibility = Visibility.Collapsed;
        if (candidate != null && Hazards.Applies(candidate) && DeltaCard.Visibility != Visibility.Visible && GradeCard.Visibility != Visibility.Visible)
        {
            var hits = Hazards.Scan(candidate, gearStore.MutedHazards);
            HazardHeading.Text = candidate.Title;
            HazardFigure.Text = hits.Count.ToString();
            HazardUnit.Text = hits.Count == 0 ? "CLEAR" : hits.Count == 1 ? "WARNING" : "WARNINGS";
            HazardFigure.Foreground = HazardUnit.Foreground = hits.Any(h => h.Severe) ? Palette.Warn : hits.Count == 0 ? Palette.Gain : Palette.Amber;
            HazardRows.Children.Clear();
            if (hits.Count == 0)
            {
                HazardRows.Children.Add(Theme.Sized(new TextBlock { Text = "No active warnings for this character.", Foreground = Palette.Muted }, "SmallSize"));
            }
            else foreach (var hit in hits)
            {
                var pill = new Border
                {
                    Background = hit.Severe ? Palette.WarnTint : Palette.Field,
                    BorderBrush = hit.Severe ? Palette.Warn : Palette.Seam,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(9, 5, 6, 5),
                    Margin = new Thickness(0, 3, 0, 3)
                };
                var row = new DockPanel();
                var mute = new Button
                {
                    Style = (Style)FindResource("Ghost"),
                    Padding = new Thickness(4),
                    VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = $"Mute \"{hit.Tag}\" warnings for this character",
                    Content = new Icon("close", 11)
                };
                System.Windows.Automation.AutomationProperties.SetName(mute, "Mute " + hit.Tag);
                var tag = hit.Tag;
                mute.Click += (_, _) => { gearStore.MutedHazards.Add(tag); Commit(gearStore, gearPath); DrawItems(); };
                DockPanel.SetDock(mute, Dock.Right); row.Children.Add(mute);
                var icon = new Icon("alert", 13) { Margin = new Thickness(0, 1, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                TextElement.SetForeground(icon, hit.Severe ? Palette.Warn : Palette.Amber);
                DockPanel.SetDock(icon, Dock.Left); row.Children.Add(icon);
                var body = Theme.Sized(new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center }, "SmallSize");
                body.Inlines.Add(new Run(hit.Tag) { FontWeight = FontWeights.SemiBold, Foreground = hit.Severe ? Palette.Warn : Palette.Text });
                body.Inlines.Add(new Run(" · " + hit.Reason) { Foreground = Palette.Muted });
                row.Children.Add(body);
                pill.Child = row;
                HazardRows.Children.Add(pill);
            }
            int mutedCount = gearStore.MutedHazards.Count;
            HazardMutedBar.Visibility = Shown(mutedCount > 0);
            HazardMutedText.Text = $"{mutedCount} {(mutedCount == 1 ? "warning" : "warnings")} muted for this character";
            HazardCard.Visibility = Visibility.Visible;
        }
        else HazardCard.Visibility = Visibility.Collapsed;
        bool singleColumn = candidate != null && Hazards.Applies(candidate) && other == null;
        SecondColumn.Visibility = Shown(!singleColumn);
        CompareGutter.Width = singleColumn ? new GridLength(0) : new GridLength(12);
        CompareColB.Width = singleColumn ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        EquippedExpander.Visibility = Shown(!singleColumn);
        if (candidate != null) CompareHint.Visibility = Visibility.Collapsed; else CompareHint.ClearValue(VisibilityProperty);
        RollStatus.Text = ""; RollStatus.Visibility = Visibility.Collapsed;
        PasteRight.IsEnabled = item != "";
        CompareAction.IsEnabled = item != "" && comparison != "";
        CraftAction.IsEnabled = MarketAction.IsEnabled = PriceButton.IsEnabled = ModAction.IsEnabled = item != "";
        PriceButton.Visibility = Shown(candidate != null && candidate.Rarity != "Rare");
        PasteRight.Visibility = Shown(item != "");
        TradeEmpty.Visibility = Shown(candidate == null); TradeCard.Visibility = Shown(candidate != null);
        ClearSecond.IsEnabled = comparison != "";
        ClearSecond.Visibility = Shown(comparison != "");
        CompareActions.Visibility = SaveActions.Visibility = Shown(item != "");
        CraftEmpty.Visibility = Shown(candidate == null);
        if (candidate != null && candidate.Base != "" && candidate.Rarity != "Unique") { BaseType.Text = candidate.Base; BaseLevel.Text = candidate.Level > 0 ? candidate.Level.ToString() : ""; }
        CraftCard.Visibility = CraftAction.Visibility = CraftNote.Visibility = PoolLink.Visibility = Shown(candidate != null);
        BaseSearchExpander.IsExpanded = candidate == null;
        ShowCraft(candidate?.Craft([]) ?? "");
        PoolLink.Inlines.Clear();
        DrawSlots(); TradeForm();
        if (StashPage.IsVisible) DrawStash();
        if (candidate == null || candidate.Slot == "" || !profile.Prefs.Research) return;
        void RollStatusSet(string text) { RollStatus.Text = text; RollStatus.Visibility = Shown(text != ""); }
        try
        {
            RollStatusSet("Checking the modifier pool…");
            var pool = await knowledge.Affixes(candidate.Page, default);
            if (version != renderNumber || candidate == null) return;
            if (pool.Count == 0) { RollStatusSet(candidate.Rolls.Any(r=>r.Tier!=null)?"Tiers and ranges from the in-game description.":candidate.Raw.Contains("Unidentified")?"Unidentified · hidden modifiers cannot be evaluated.":"Use advanced copy to show available tiers and ranges."); return; }
            candidate = candidate.Resolve(pool);
            Panel(FirstItem, candidate);
            if (other?.Page == candidate.Page) Panel(SecondItem, other.Resolve(pool));
            ShowCraft(candidate.Craft(pool));
            PoolLink.Inlines.Add(RichAnswer.Link("Modifier pool · PoE2DB", "https://poe2db.tw/us/" + candidate.Page));
            RollStatusSet("Game tiers take priority. Matched normal tiers use T1 for the highest bracket.");
        }
        catch { if (version == renderNumber) RollStatusSet("Modifier table unavailable. Showing copied values."); }
    }
    /// The label leads with the first listed change at display size; every change gets a drawn up or down marker.
    void DrawVerdict(Gear? candidate, Gear? equipped, bool normalizeQuality)
    {
        var assessment = candidate != null && equipped != null ? Upgrade.Compare(candidate, equipped, Current.Tracker, normalizeQuality) : null;
        VerdictCard.Visibility = Shown(assessment != null);
        if (assessment == null) return;
        VerdictHeading.Text = $"{assessment.Label} · {candidate!.Title} vs {equipped!.Title}";
        VerdictFigure.Text = assessment.Score.ToString("+0;-0;0");
        VerdictFigure.Foreground = assessment.Call switch
        {
            UpgradeCall.Upgrade => Palette.Gain,
            UpgradeCall.Downgrade => Palette.Warn,
            _ => Palette.Muted
        };
        VerdictUnit.Foreground = VerdictFigure.Foreground;
        var caveat = candidate.Rarity == "Unique" || equipped.Rarity == "Unique" ? " Unique effects are not scored." : "";
        var comparedWith = savedSlot == null ? "the second item" : "your equipped " + savedSlot.ToLowerInvariant();
        VerdictSummary.Text = $"Compared with {comparedWith}.{caveat}";
        VerdictRows.Children.Clear();
        if (assessment.Reasons.Count == 0)
        {
            VerdictRows.Children.Add(Theme.Sized(new TextBlock
            {
                Text = "No meaningful difference in the listed life, resistance, defence, DPS or speed values.",
                Foreground = Palette.Muted,
                TextWrapping = TextWrapping.Wrap
            }, "SmallSize"));
            return;
        }
        foreach (var reason in assessment.Reasons)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var icon = new Icon(reason.Positive ? "up" : "down", 12)
            {
                Margin = new Thickness(0, 3, 8, 0),
                VerticalAlignment = VerticalAlignment.Top
            };
            TextElement.SetForeground(icon, reason.Positive ? Palette.Gain : Palette.Warn);
            DockPanel.SetDock(icon, Dock.Left);
            row.Children.Add(icon);
            row.Children.Add(Theme.Sized(new TextBlock
            {
                Text = reason.Text,
                Foreground = Palette.Text,
                TextWrapping = TextWrapping.Wrap
            }, "SmallSize"));
            VerdictRows.Children.Add(row);
        }
    }
    /// One local Journal row per distinct candidate B, at the action boundary (hotkey, paste or saved slot).
    /// DrawItems/DrawVerdict only render, so they never record an evaluation.
    void RecordCompareEvaluation(string candidateRaw, string equippedRaw)
    {
        if (!profile.Prefs.SaveItemEvaluations) return;
        if (candidateRaw == "" || equippedRaw == "") return;
        try
        {
            var candidateGear = Gear.Read(candidateRaw);
            var equippedGear = Gear.Read(equippedRaw);
            var assessment = Upgrade.Compare(candidateGear, equippedGear, Current.Tracker, CompareQuality20.IsChecked == true);
            var evaluation = new LedgerEvaluation
            {
                Kind = EvaluationKind.Compare,
                Item = Context.ItemTitle(candidateRaw),
                BaseType = candidateGear.Base == "" ? null : candidateGear.Base,
                Slot = candidateGear.Slot == "" ? null : candidateGear.Slot,
                Result = assessment?.Label ?? "No verdict",
                Note = "vs " + Context.ItemTitle(equippedRaw)
            };
            RecordLedger(() => ledger.RecordEvaluation(LedgerOwner(), evaluation, DateTime.Now));
        }
        catch (Exception ex) { Diagnostics.Write("Session ledger", ex); }
    }
    void DrawDelta(string delta)
    {
        DeltaRows.Children.Clear(); DeltaFigure.Text = DeltaUnit.Text = "";
        var lines = delta.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length == 0) return;
        var head = System.Text.RegularExpressions.Regex.Match(lines[0], @"^([+\-−]?[\d.,]+%?)\s+(?:to\s+)?(.*)$");
        if (head.Success)
        {
            DeltaFigure.Text = head.Groups[1].Value;
            DeltaFigure.Foreground = head.Groups[1].Value.StartsWith('-') || head.Groups[1].Value.StartsWith('−') ? Palette.Warn : Palette.Gain;
            DeltaUnit.Text = head.Groups[2].Value.Replace("maximum ", "");
        }
        foreach (var line in lines) DeltaRows.Children.Add(Marked(line, Palette.Gain, Palette.Warn));
    }
    /// A line with a drawn trend marker: up for gains, down (in the warning tone) for losses.
    public static FrameworkElement Marked(string text, Brush up, Brush down)
    {
        var trimmed = text.TrimStart();
        bool loss = trimmed.StartsWith('-') || trimmed.StartsWith('−'), gain = trimmed.StartsWith('+');
        var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
        if (gain || loss)
        {
            var mark = new Icon(loss ? "down" : "up", 12) { Margin = new Thickness(0, 4, 8, 0), VerticalAlignment = VerticalAlignment.Top };
            TextElement.SetForeground(mark, loss ? down : up);
            DockPanel.SetDock(mark, Dock.Left); row.Children.Add(mark);
        }
        row.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });
        return row;
    }
    void PasteItem(object s, RoutedEventArgs e)
    {
        try
        {
            var raw = Clipboard.GetText().Trim();
            Context.ItemTitle(raw);
            if (s == PasteLeft) SetItem(raw); else { comparison = raw; savedSlot = null; RecordCompareEvaluation(item, raw); }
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
        if (s == CraftAction && craftText != "") Input.Text += "\nLocal crafting checks:\n" + craftText;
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
    void AttachImage(Stream file, bool stayInWorkbench = false)
    {
        (shot, Thumbnail.Source) = EncodeImage(file);
        AttachmentStrip.Visibility = Visibility.Visible;
        ReviewStatus();
        if (!stayInWorkbench) Cancel(this, new());
        if (ModelInfo()?.vision != true) Warn("A Vision model is required. Open Settings to choose one.");
    }
    void ChooseImage(object sender, RoutedEventArgs e)
    {
        bool stay = sender == WorkbenchShot;
        if (!System.Windows.Input.Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift))
        {
            var target = Game.GameWindow();
            if (target == 0) target = Game.RunningGame();
            if (target != 0)
            {
                try
                {
                    using var captured = CaptureClient(target);
                    AttachImage(captured, stayInWorkbench: stay);
                    if (!stay && Input.Text == "") Input.Text = "What should I know about this screenshot?";
                    return;
                }
                catch { /* fall back to file picker if PrintWindow fails */ }
            }
        }
        var dialog = new OpenFileDialog { Filter = "Game screenshots|*.png;*.jpg;*.jpeg;*.bmp" };
        if (dialog.ShowDialog(this) != true) return;
        try { using var file = dialog.OpenFile(); if (file.Length > 30 * 1024 * 1024) { Warn("Choose an image under 30 MB."); return; } AttachImage(file, stayInWorkbench: stay); }
        catch { Warn("Unable to read this screenshot."); }
    }
    void ClearShot() { shot = null; ReviewStatus(); Thumbnail.Source = null; AttachmentStrip.Visibility = Visibility.Collapsed; }
    void RemoveShot(object s, RoutedEventArgs e) => ClearShot();
}

