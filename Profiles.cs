using System.Windows;
using System.Windows.Controls;
namespace Ember;

public partial class MainWindow
{
    GameLog game = new();
    string active = "", draftKey = "", autoKey = "";
    Dictionary<string, BuildData> drafts = [];
    record Option(string id, string Label);
    BuildData Current => profile.Builds?.GetValueOrDefault(active) ?? new BuildData(Goals: profile.Build);
    List<Message> Preview(string q) => Router.Messages(profile, area, comparison == "" ? item : item + "\nComparison item:\n" + comparison, history, q, character, Current, game, ToolContext());

    void UpdateGame()
    {
        if (pending != null) return;
        var key = profile.Pinned != "" ? profile.Pinned : game.Latest;
        if (profile.Build != "" && profile.Builds == null)
            profile = profile with { Builds = new() { { key, new BuildData(Goals: profile.Build) } }, Build = "" };
        if (key != active)
        {
            if (history.Count > 0 || item != "" || shot != null)
            {
                ResetChat();
                Warn("Profile changed. Started a fresh chat and detached the previous item.");
            }
            active = key;
            conversation = null;
            if (Library.IsVisible) { Library.Visibility = Visibility.Collapsed; Chat.Visibility = Visibility.Visible; }
            if (Toolkit.IsVisible) DrawItems();
        }
        character = game.Characters.GetValueOrDefault(active)?.ToString() ?? "";
        area = game.Area;
        Player.Text = !profile.IncludeCharacter ? "Character sharing off" : character == "" ? (active == "" ? "No level-up recorded" : active + " · Manual") : character + (profile.Pinned == "" ? "" : " · Pinned");
        LeagueLine.Text = currentLeague == "" ? "" : "League: " + currentLeague;
        Player.ToolTip = active == "" ? "Choose a character in My build" : active + " • Last known level";
        Zone.Text = !profile.IncludeArea ? "Area sharing off" : area == "" ? "No logged area" : area;
        Zone.ToolTip = game.Act + "  " + Zone.Text;
        BuildBadge.ToolTip = active == "" ? "Character profiles" : active;
        if (Inspector.IsVisible) RenderInspector();
    }
    void InspectContext(object s, RoutedEventArgs e)
    {
        if (pending != null) { Warn("Wait for the answer or stop it to inspect the next request."); return; }
        Warn(); ReadArea(); Chat.Visibility = Visibility.Collapsed; Inspector.Visibility = Visibility.Visible;
        Payload.Visibility = Visibility.Collapsed; RenderInspector();
    }
    void RenderInspector()
    {
        var known = game.Characters.GetValueOrDefault(active);
        Identity.Text = ((active == "" ? "Default character" : active) + (known == null ? "" : " · " + known.Class)).ToUpperInvariant();
        LevelFigure.Text = known?.Level.ToString() ?? "—"; LevelUnit.Text = known == null ? "NO LEVEL-UP LOGGED" : "LEVEL";
        LocationLine.Text = (game.Act == "" ? "" : game.Act + " · ") + (area == "" ? "No logged area" : area.Replace("Area level ", "Area\u00A0level\u00A0"));
        EventTime.Text = (profile.Pinned == "" ? "Auto · last level-up" : "Pinned profile") + (game.LastEvent == "" ? "" : "\nLast game event  " + (DateTime.TryParse(game.LastEvent, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var when) ? Theme.Ago(when) : game.LastEvent));
        Stats.Text = $"{game.Visits} area {(game.Visits == 1 ? "load" : "loads")} · {game.Levels} {(game.Levels == 1 ? "level-up" : "level-ups")}";
        Route.Text = game.Trail.Count == 0 ? "No visits recorded" : string.Join("\n", game.Trail.TakeLast(6).Reverse());
        var fields = new List<string>();
        if (profile.IncludeCharacter && character != "") fields.Add("Class and level");
        if (profile.IncludeArea && (area != "" || game.Visits > 0)) fields.Add("Area and campaign context");
        if (profile.ShareBuild && Current != new BuildData()) fields.Add("Build details");
        if (item != "") fields.Add(Context.ItemTitle(item));
        if (comparison != "") fields.Add("Comparison: " + Context.ItemTitle(comparison));
        if (shot != null) fields.Add("Screenshot (one message)");
        if (profile.Prefs.Research) fields.Add("Live references added on send");
        fields.Add($"{Math.Min(12, history.Count)} prior messages");
        Shared.Text = string.Join(" · ", fields);
        TogglePayload.Content = Payload.IsVisible ? "Hide message preview" : "Preview base messages";
        if (Payload.IsVisible) Payload.Text = string.Join("\n\n", Preview(Input.Text.Trim()).Select(m => m.role.ToUpperInvariant() + "\n" + m.content));
    }
    void ShowPayload(object s, RoutedEventArgs e)
    {
        Payload.Visibility = Payload.IsVisible ? Visibility.Collapsed : Visibility.Visible;
        RenderInspector(); if (Payload.IsVisible) Payload.BringIntoView();
    }
    void EditBuild(object s, RoutedEventArgs e)
    {
        if (pending != null) { Warn("Stop the request before editing your build."); return; }
        Warn(); ReadArea(); Inspector.Visibility = Chat.Visibility = Visibility.Collapsed; Editor.Visibility = Visibility.Visible;
        drafts = profile.Builds == null ? new() : new(profile.Builds);
        autoKey = game.Latest;
        drafts.TryAdd(active, Current);
        foreach (var name in game.Characters.Keys) drafts.TryAdd(name, new());
        NewName.Clear(); SendBuild.IsChecked = profile.ShareBuild;
        Profiles.SelectedIndex = -1; draftKey = active;
        FillProfiles(profile.Pinned);
    }
    void FillProfiles(string selected)
    {
        var choices = new List<Option> { new("", autoKey == "" ? "Auto · Default profile" : "Auto · " + autoKey) };
        choices.AddRange(drafts.Keys.Where(k => k != "").Order().Select(k => new Option(k, k + (game.Characters.TryGetValue(k, out var c) ? " · " + c : ""))));
        Profiles.ItemsSource = choices; Profiles.SelectedValue = selected;
    }
    void StoreDraft() => drafts[draftKey] = new(Skills.Text.Trim(), Equipment.Text.Trim(), Passives.Text.Trim(), Build.Text.Trim());
    void SwitchDraft(object sender, SelectionChangedEventArgs e)
    {
        if (Profiles.SelectedItem is not Option option) return;
        if (e.RemovedItems.Count > 0) StoreDraft();
        draftKey = option.id == "" ? autoKey : option.id;
        var d = drafts.GetValueOrDefault(draftKey) ?? new();
        Skills.Text = d.Skills; Equipment.Text = d.Equipment; Passives.Text = d.Passives; Build.Text = d.Goals;
        ProfileHint.Text = (option.id == "" ? "Auto follows the last level-up." : "Pinned until you select Auto.");
    }
    void AddProfile(object s, RoutedEventArgs e)
    {
        var name = NewName.Text.Trim();
        if (name == "") { Warn("Enter a character name to add a profile."); return; }
        Warn(); StoreDraft(); drafts.TryAdd(name, new()); FillProfiles(name); NewName.Clear();
    }
    void SaveBuild(object s, RoutedEventArgs e)
    {
        if (NewName.Text.Trim() != "") { Warn("Click Add character or clear the name first."); return; }
        StoreDraft();
        var next = profile with { Build = "", Builds = new(drafts), Pinned = Profiles.SelectedValue as string ?? "", ShareBuild = SendBuild.IsChecked == true };
        try { next.Save(); } catch { Warn("Unable to save build profiles."); return; }
        profile = next; Cancel(s, e); Refresh();
    }
}

