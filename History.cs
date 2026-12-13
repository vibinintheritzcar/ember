using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Ember;

public partial class MainWindow
{
    readonly Journal journal = Journal.Local();
    Conversation? conversation;
    List<Conversation> archive = [];
    bool syncingHistory;
    void ShowHistory(object s, RoutedEventArgs e)
    {
        if (!Chat.IsVisible || pending != null) { Warn("Return to chat and finish the request first."); return; }
        syncingHistory = true;
        try
        {
            archive = journal.Read(active, allCharacters: false);
            bool showAll = archive.Count == 0;
            if (showAll)
            {
                var all = journal.Read(active, allCharacters: true);
                if (all.Count > 0) archive = all;
                else showAll = false;
            }
            AllCharacters.IsChecked = showAll;
        }
        catch { Warn("Could not open saved conversations."); return; }
        finally { syncingHistory = false; }
        Warn(); Chat.Visibility = Visibility.Collapsed; Library.Visibility = Visibility.Visible;
        Search.Clear(); FilterHistory(); Search.Focus();
    }
    void ReloadHistory(object sender, RoutedEventArgs e)
    {
        if (syncingHistory) return;
        try
        {
            archive = journal.Read(active, allCharacters: AllCharacters.IsChecked == true);
            Warn();
        }
        catch { Warn("Could not open saved conversations."); return; }
        FilterHistory();
    }
    void FilterHistory(object? sender = null, TextChangedEventArgs? e = null)
    {
        if (Results == null) return;
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Results.Children.Clear();
        var matches = archive.Where(c => c.Matches(Search.Text.Trim())).ToList();
        var usage = matches.SelectMany(c => c.Turns).Select(t => t.Usage).ToArray();
        Totals.Visibility = matches.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (Search.Parent is UIElement box) box.Visibility = archive.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        Totals.Text = $"{matches.Count} {(matches.Count == 1 ? "chat" : "chats")} · {usage.Sum(t => t.Tokens):N0} tokens · ${usage.Sum(t => t.Cost):0.######}" + (usage.Any(t => t.Estimate || t.Cost == null) ? " (partial or estimated)" : "");
        foreach (var entry in matches)
        {
            var turn = entry.Turns.First(t => t.Question.Contains(Search.Text.Trim(), StringComparison.OrdinalIgnoreCase) || t.Answer.Contains(Search.Text.Trim(), StringComparison.OrdinalIgnoreCase));
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var remove = new Button { Content = new Icon("trash", 16), ToolTip = "Delete chat", Style = (Style)FindResource("Danger"), VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(remove, "Delete chat");
            remove.Click += (_, _) =>
            {
                if (MessageBox.Show(this, "Delete this saved conversation?", "Delete chat", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                try { journal.Remove(entry.Id); archive.Remove(entry); if (conversation?.Id == entry.Id) ResetChat(); FilterHistory(); }
                catch { Warn("Could not delete chat."); }
            };
            DockPanel.SetDock(remove, Dock.Right); row.Children.Add(remove);
            var label = new StackPanel();
            label.Children.Add(new TextBlock { Text = turn.Question.Split('\n')[0].Trim(), TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap });
            string charLabel = string.IsNullOrWhiteSpace(entry.Character) ? "Default" : entry.Character;
            bool isActive = string.Equals(entry.Character, active, StringComparison.Ordinal);
            var badge = new Border
            {
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(5, 1, 5, 1),
                Margin = new Thickness(8, 0, 0, 0),
                Background = Palette.Field,
                BorderBrush = isActive ? Palette.Amber : Palette.Edge,
                BorderThickness = new Thickness(1),
                MaxWidth = 96,
                VerticalAlignment = VerticalAlignment.Center,
                Child = Theme.Sized(new TextBlock
                {
                    Text = charLabel,
                    Foreground = isActive ? Palette.Amber : Palette.Muted,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    TextWrapping = TextWrapping.NoWrap
                }, "SmallSize")
            };
            DockPanel.SetDock(badge, Dock.Right);
            var meta = new DockPanel { Margin = new Thickness(0, 3, 0, 0) };
            meta.Children.Add(badge);
            meta.Children.Add(Theme.Sized(new TextBlock
            {
                Text = $"{Theme.Stamp(entry.Updated)} · {entry.Turns.Count} {(entry.Turns.Count == 1 ? "reply" : "replies")}",
                Foreground = Palette.Muted,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextWrapping = TextWrapping.NoWrap,
                VerticalAlignment = VerticalAlignment.Center
            }, "SmallSize"));
            label.Children.Add(meta);
            var open = new Button { Content = label, HorizontalContentAlignment = HorizontalAlignment.Stretch, FontWeight = FontWeights.Normal, Padding = new Thickness(12, 9, 12, 9) };
            open.Click += (_, _) => { Cancel(this, new()); RestoreChat(entry); };
            row.Children.Add(open); Results.Children.Add(row);
        }
        if (matches.Count == 0) Results.Children.Add(new TextBlock { Text = archive.Count == 0 ? (AllCharacters.IsChecked == true ? "No saved chats yet. Questions you ask are saved here." : "No saved chats for this character yet. Questions you ask are saved here.") : "No matches.", Style = (Style)FindResource("Hint") });
    }
    void RestoreChat(Conversation entry)
    {
        ResetChat(); conversation = entry; Welcome.Visibility = Visibility.Collapsed;
        foreach (var turn in entry.Turns)
        {
            Bubble("You" + (turn.Screenshot ? " · Screenshot" : "") + (turn.Item == "" ? "" : " · " + turn.Item), turn.Question);
            var panel = Bubble("", ""); Finish(panel, turn);
            history.Add(new("user", turn.Question)); history.Add(new("assistant", turn.Answer));
        }
        Scroll.ScrollToEnd();
    }
    void Finish(StackPanel panel, Exchange turn)
    {
        try
        {
            var content = RichAnswer.Render(turn);
            panel.Children.RemoveAt(1);
            panel.Children.Add(content);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (panel.Children.Count > 1 && panel.Children[1] is TextBox box) box.Text = turn.Answer;
        }
    }
    void ResetChat()
    {
        conversation = null; history.Clear(); Transcript.Children.Clear(); Welcome.Visibility = Visibility.Visible; Input.Clear(); SetItem(""); ClearShot();
    }
    Usage Estimate(List<Message> messages, string answer, Usage? reported)
    {
        if (reported?.Cost != null) return reported;
        var info = ModelInfo();
        int prompt = messages.Sum(m => m.content.Length) / 4 + messages.Count * 4, output = Math.Max(1, answer.Length / 4);
        decimal? cost = info == null ? null : info.free ? 0 : shot != null || info.input <= 0 || info.output <= 0 ? null : prompt * info.input + output * info.output;
        return new(reported?.Tokens ?? prompt + output, cost, true);
    }
}
