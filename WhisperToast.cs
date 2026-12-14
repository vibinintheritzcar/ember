using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Ember.Views;

namespace Ember;

/// Non-activating corner toast for incoming trade whispers in Client.txt. Read-only; buttons only copy replies to the clipboard.
public partial class MainWindow
{
    const int WS_EX_NOACTIVATE = 0x08000000;
    const int WS_EX_TOOLWINDOW = 0x00000080;

    Window? toast;
    WhisperToastView? toastView;
    TradeWhisper? currentToastWhisper;
    readonly HashSet<string> seenWhisperIds = [];
    bool whisperBaselineReady;
    string whisperLogPath = "";
    readonly DispatcherTimer toastTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    DateTime toastTickAt;
    TimeSpan toastElapsed;
    int toastGeneration;
    DateTime lastWhisperChimeUtc;
    public Action PlayWhisperChime { get; init; } = DefaultWhisperChime;

    static void DefaultWhisperChime()
    {
        try { System.Media.SystemSounds.Asterisk.Play(); }
        catch { }
    }

    void TriggerWhisperChime()
    {
        var now = DateTime.UtcNow;
        if (now - lastWhisperChimeUtc < TimeSpan.FromSeconds(2)) return;
        lastWhisperChimeUtc = now;
        try { PlayWhisperChime?.Invoke(); }
        catch { }
    }

    internal void ProcessWhisperToasts(IReadOnlyList<TradeWhisper> whispers, bool forceShow = false)
    {
        if (forceShow)
        {
            foreach (var w in whispers) seenWhisperIds.Add(w.Id);
            whisperBaselineReady = true;
            var latestIncoming = whispers.LastOrDefault(w => w.Incoming);
            if (latestIncoming != null) ShowWhisperToast(latestIncoming);
            return;
        }

        if (!whisperBaselineReady)
        {
            foreach (var w in whispers) seenWhisperIds.Add(w.Id);
            whisperBaselineReady = true;
            return;
        }

        TradeWhisper? latestNew = null;
        foreach (var w in whispers)
        {
            if (seenWhisperIds.Add(w.Id) && w.Incoming)
                latestNew = w;
        }

        if (seenWhisperIds.Count > 200)
        {
            seenWhisperIds.Clear();
            foreach (var w in whispers) seenWhisperIds.Add(w.Id);
        }

        if (latestNew != null)
        {
            if (profile.Prefs.WhisperToast) ShowWhisperToast(latestNew);
            if (profile.Prefs.WhisperSound) TriggerWhisperChime();
        }
    }

    void ShowWhisperToast(TradeWhisper whisper)
    {
        currentToastWhisper = whisper;
        toastGeneration++;

        if (toast == null)
        {
            toastView = new WhisperToastView();
            toast = new Window
            {
                Content = toastView,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Topmost = true,
                ShowActivated = false,
                ShowInTaskbar = false,
                ResizeMode = ResizeMode.NoResize,
                SizeToContent = SizeToContent.WidthAndHeight,
                Background = Brushes.Transparent,
                Title = "Ember trade whisper"
            };
            toast.SourceInitialized += (_, _) =>
            {
                var hwnd = new WindowInteropHelper(toast).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    int style = GetWindowLongW(hwnd, -20);
                    SetWindowLongW(hwnd, -20, style | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
                }
            };
            toastView.ToastClose.Click += (_, _) => CloseWhisperToast();
            toastView.ToastInvite.Click += (_, _) => CopyToastReply(toastView.ToastInvite, "Invite", "/invite " + (currentToastWhisper?.Player ?? ""));
            toastView.ToastWait.Click += (_, _) => CopyToastReply(toastView.ToastWait, "1m", $"@{currentToastWhisper?.Player ?? ""} {BusyReplyText()}");
            toastView.ToastThanks.Click += (_, _) => CopyToastReply(toastView.ToastThanks, "TY", $"@{currentToastWhisper?.Player ?? ""} {ThanksReplyText()}");
            toast.SizeChanged += (_, _) => PlaceToast(toast);
            toast.Closed += (_, _) => { toast = null; toastView = null; currentToastWhisper = null; toastTimer.Stop(); };
            toastTimer.Tick += (_, _) => WatchToast();
        }

        var v = toastView!;
        v.ToastPlayer.Text = whisper.Player;
        v.ToastItem.Text = whisper.Item;
        v.ToastPrice.Text = $"{whisper.Amount.ToString("0.##", CultureInfo.InvariantCulture)} {whisper.Currency}";
        v.ToastInvite.Content = "Invite";
        v.ToastWait.Content = "1m";
        v.ToastThanks.Content = "TY";
        v.ToastWait.ToolTip = $"Copy '@{whisper.Player} {BusyReplyText()}' to clipboard";
        v.ToastThanks.ToolTip = $"Copy '@{whisper.Player} {ThanksReplyText()}' to clipboard";

        toastElapsed = TimeSpan.Zero;
        toastTickAt = DateTime.UtcNow;
        PlaceToast(toast);
        if (!toast.IsVisible) toast.Show();
        toastTimer.Start();
    }

    void CopyToastReply(Button button, string label, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        try
        {
            Clipboard.SetText(text);
            button.Content = "✓";
            int currentGen = toastGeneration;
            Dispatcher.BeginInvoke(async () =>
            {
                await Task.Delay(1000);
                if (toastView != null && toastGeneration == currentGen)
                    button.Content = label;
            });
        }
        catch { }
    }

    void PlaceToast(Window w)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        double sx = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1;
        double sy = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1;
        System.Drawing.Rectangle screen;
        if (Left > -3000)
            screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)(Left * sx), (int)(Top * sy))).WorkingArea;
        else if (GetCursorPos(out var p))
            screen = System.Windows.Forms.Screen.FromPoint(p).WorkingArea;
        else
            screen = System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea ?? new System.Drawing.Rectangle(0, 0, 1920, 1040);

        w.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double width = Math.Max(w.ActualWidth > 0 ? w.ActualWidth : w.DesiredSize.Width, 260);
        double height = Math.Max(w.ActualHeight > 0 ? w.ActualHeight : w.DesiredSize.Height, 110);
        const double margin = 16;
        w.Left = Math.Max(screen.Left / sx, screen.Right / sx - width - margin);
        w.Top = Math.Max(screen.Top / sy, screen.Bottom / sy - height - margin);
    }

    void WatchToast()
    {
        if (toast == null) { toastTimer.Stop(); return; }
        var now = DateTime.UtcNow;
        if (!toast.IsMouseOver) toastElapsed += now - toastTickAt;
        toastTickAt = now;
        if (toastElapsed >= TimeSpan.FromSeconds(15)) CloseWhisperToast();
    }

    void CloseWhisperToast()
    {
        toastTimer.Stop();
        toast?.Close();
    }
}
