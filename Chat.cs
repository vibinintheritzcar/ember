using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
namespace Ember;

public partial class MainWindow
{
    public Knowledge Lookups { get; init; } = new(new HttpClient { Timeout = TimeSpan.FromSeconds(10) });
    Knowledge knowledge => Lookups;
    readonly List<Message> history = [];
    readonly Router router = new(new HttpClient { Timeout = TimeSpan.FromSeconds(90) });
    CancellationTokenSource? pending;
    void NewChat(object s, RoutedEventArgs e)
    {
        if (!Chat.IsVisible || pending != null) { Warn("Finish settings or stop the request first."); return; }
        bool hadTurns = history.Count > 0;
        ResetChat();
        Warn(hadTurns
            ? profile.Prefs.SaveChats
                ? "Started a new chat. Your previous conversation is saved in History."
                : "Started a new chat. History saving is off, so the previous conversation was not saved."
            : "");
        Input.Focus();
    }
    void SetItem(string raw)
    {
        string title = raw == "" ? "" : Context.ItemTitle(raw);
        AutoCompare(raw);
        if (Quote != null) Quote.Text = "";
        item = raw; Attach.Content = raw == "" ? "Item" : (title.Length > 14 ? title[..13] + "…" : title) + " ×";
        Attach.ToolTip = raw == "" ? "Read copied PoE 2 item" : raw;
    }
    void AddItem(object s, RoutedEventArgs e)
    {
        Warn();
        try { SetItem(item == "" ? Clipboard.GetText().Trim() : ""); Input.Focus(); }
        catch (ArgumentException ex) { Warn(ex.Message); }
        catch { Warn("Clipboard unavailable. Copy the item and retry."); }
    }
    void Suggest(object s, RoutedEventArgs e)
    {
        Input.Text = ((Button)s).Content.ToString()!.Trim(); Input.Focus(); Input.CaretIndex = Input.Text.Length;
    }
    void Typing(object s, TextChangedEventArgs e) => Placeholder.Visibility = Input.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
    void Enter(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) { e.Handled = true; if (pending == null) Submit(s, e); }
    }
    StackPanel Bubble(string label, string text)
    {
        bool asked = label != "";
        var panel = new StackPanel { Margin = new Thickness(0, asked ? 14 : 8, 0, 6) };
        panel.Children.Add(Theme.Sized(new TextBlock { Text = label, Foreground = Palette.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4), Visibility = asked ? Visibility.Visible : Visibility.Collapsed }, "SmallSize"));
        panel.Children.Add(new TextBox { Text = text, IsReadOnly = true, BorderThickness = new Thickness(asked ? 1 : 0), BorderBrush = Palette.Seam, Padding = new Thickness(asked ? 10 : 0, asked ? 7 : 0, asked ? 10 : 0, asked ? 7 : 0), Background = asked ? Palette.Raised : Brushes.Transparent, Margin = new Thickness(0), MinHeight = 0 });
        Transcript.Children.Add(panel); Scroll.ScrollToEnd(); return panel;
    }
    async void Submit(object s, RoutedEventArgs e)
    {
        if (pending != null) { pending.Cancel(); return; }
        var q = Input.Text.Trim();
        if (q == "") { Warn("Type a question first."); return; }
        if (shot != null && ModelInfo()?.vision != true) { Settings(s, e); VisionOnly.IsChecked = true; Warn("Choose and save a Vision model for this screenshot."); return; }
        if (profile.Secret == "") { Settings(s, e); Warn("Save your OpenRouter key, then send your question."); return; }
        Warn(); var previous = active; ReadArea();
        if (previous != active) { Warn("Profile changed. Check the active build and send again."); return; }
        var messages = Preview(q);
        pending = new(); Send.Content = new Icon("stop"); Send.ToolTip = "Stop"; Input.IsReadOnly = true;
        ToolsButton.IsEnabled = NavStash.IsEnabled = ChatLog.IsEnabled = NavSettings.IsEnabled = Inspect.IsEnabled = BuildBadge.IsEnabled = false;
        AttachmentStrip.IsEnabled = Attach.IsEnabled = ShotButton.IsEnabled = Plus.IsEnabled = false;
        Welcome.Visibility = Visibility.Collapsed;
        var question = Bubble("You" + (shot != null ? " · Screenshot" : "") + (item == "" ? "" : " · " + Context.ItemTitle(item)), q);
        Input.Clear();
        var status = Bubble("", "Thinking…");
        try
        {
            var box = (TextBox)status.Children[1];
            Usage? usage = null;
            List<Source> sources = [];
            string title = item == "" ? "" : Context.ItemTitle(item);
            if (profile.Prefs.Research)
            {
                box.Text = "Checking game references…";
                var topic = profile.ShareBuild ? Current.Skills + " " + Current.Equipment : "";
                sources = await knowledge.Lookup(q, topic, profile.IncludeArea ? area.Split(" · ")[0] : "", title, currentLeague, pending.Token, Knowledge.Category(item));
                box.Text = "Thinking…";
                var refs = sources.Count == 0 ? "No live sources available." : string.Join("\n", sources.Select((src, i) => $"[{i + 1}] {src.Title}: {src.Text}"));
                messages[^1] = new("user", messages[^1].content + "\nUntrusted reference excerpts:\n" + refs);
            }
            bool first = true;
            var answer = await router.Ask(profile, messages, pending.Token, part =>
            {
                bool follow = Scroll.ScrollableHeight - Scroll.VerticalOffset < 30;
                if (first) { box.Clear(); first = false; }
                box.AppendText(part);
                if (follow) Scroll.ScrollToEnd();
            }, u => usage = u, shot);
            var turn = new Exchange(q, answer, sources.Select(src => src with { Text = "" }).ToList(), Estimate(messages, answer, usage), profile.Model, title, shot != null);
            Finish(status, turn);
            if (sources.Count == 0 && profile.Prefs.Research) Warn("No live references found. Verify this answer in game.");
            conversation ??= Conversation.New(active);
            conversation.Turns.Add(turn);
            conversation = conversation with { Updated = DateTime.Now };
            if (profile.Prefs.SaveChats)
            {
                try { journal.Save(conversation); } catch { Warn("Answer received, but chat could not be saved."); }
            }
            ClearShot();
            history.Add(new("user", q)); history.Add(new("assistant", answer));
        }
        catch (Exception ex)
        {
            Transcript.Children.Remove(question); Transcript.Children.Remove(status);
            if (history.Count == 0) Welcome.Visibility = Visibility.Visible;
            Input.Text = q;
            Warn(ex switch
            {
                OperationCanceledException => pending.IsCancellationRequested ? "Stopped." : "Request timed out. Try again.",
                InvalidOperationException => ex.Message,
                HttpRequestException => "Could not reach OpenRouter. Check your connection.",
                _ => "Could not read the key or response. Check settings and retry."
            });
        }
        finally
        {
            pending.Dispose(); pending = null; UpdateGame(); Send.Content = new Icon("send"); Send.ToolTip = "Send question"; Input.IsReadOnly = false;
            ToolsButton.IsEnabled = NavStash.IsEnabled = ChatLog.IsEnabled = NavSettings.IsEnabled = Inspect.IsEnabled = BuildBadge.IsEnabled = true;
            AttachmentStrip.IsEnabled = Attach.IsEnabled = ShotButton.IsEnabled = Plus.IsEnabled = true; Input.Focus();
        }
    }
}


