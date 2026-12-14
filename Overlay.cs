using System.IO;
using System.Windows.Interop;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Runtime.InteropServices;
namespace Ember;

public partial class MainWindow
{
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window, int id, uint mods, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window, int id);
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(4) };
    readonly DispatcherTimer boundsTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    Profile profile = new();
    string character = "", area = "", item = "";
    IntPtr handle;
    DateTime stamp;
    public bool PersistBounds { get; init; } = true;

    void StartOverlay(Profile? configuration)
    {
        try { profile = configuration ?? Profile.Load(); if (profile.Log == "") profile = profile with { Log = Context.Locate() }; }
        catch { Warn("Could not load settings. Open Settings to reconfigure."); }

        var p = profile.Prefs;
        MinHeight = p.Compact ? 400 : 460;
        MinWidth = p.Compact ? 320 : 380;
        var primary = SystemParameters.WorkArea;
        var areas = AllWorkAreas();
        bool hasSavedSize = p.WindowCompact == p.Compact
            && p.WindowWidth is double sw && double.IsFinite(sw) && sw > 0
            && p.WindowHeight is double sh && double.IsFinite(sh) && sh > 0;
        double w = hasSavedSize ? p.WindowWidth!.Value : (p.Compact ? 360 : 440);
        double h = hasSavedSize ? p.WindowHeight!.Value : Math.Min(p.Compact ? 520 : 720, primary.Height - 24);
        double l = p.WindowLeft is double sl && double.IsFinite(sl) ? sl : primary.Left + Math.Max(24, Math.Round(primary.Width * .045));
        double t = p.WindowTop is double st && double.IsFinite(st) ? st : primary.Top + Math.Max(0, (primary.Height - h) / 2);
        var clamped = ClampWindowBounds(l, t, w, h, MinWidth, MinHeight, areas, primary);
        Left = clamped.Left;
        Top = clamped.Top;
        Width = clamped.Width;
        Height = clamped.Height;

        Closing += (_, _) => PersistWindowBounds();
        InitTray();
        Refresh();
        timer.Tick += (_, _) => ReadArea();
        timer.Start();
        boundsTimer.Tick += (_, _) => { boundsTimer.Stop(); PersistWindowBounds(); };
        LocationChanged += (_, _) => SchedulePersistBounds();
        SizeChanged += (_, _) => SchedulePersistBounds();
        Loaded += (_, _) => { Input.Focus(); if (!profile.Prefs.Onboarded && ShowActivated) StartTour(); };
    }
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        handle = new WindowInteropHelper(this).Handle;
        ApplyDisplay();
        focusTimer.Tick += (_, _) => TrackFocus(); focusTimer.Start();
        HwndSource.FromHwnd(handle).AddHook(Hook);
    }
    protected override void OnClosed(EventArgs e)
    {
        focusTimer.Stop(); timer.Stop(); boundsTimer.Stop(); toastTimer.Stop(); miniTimerTick.Stop(); reading?.Cancel(); pending?.Cancel(); for (int i = 1; i <= 5; i++) UnregisterHotKey(handle, i); exiting = true; toast?.Close(); orb?.Close(); miniTimer?.Close(); base.OnClosed(e);
    }
    IntPtr Hook(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if(msg==0x0006 && (w.ToInt64()&0xffff)!=0)TrackFocus();
        if (msg == 0x312)
        {
            handled = true;
            if (w == 4) { if (IsVisible) PassThrough(!passing); return 0; }
            if (w == 2 || w == 3 || w == 5) { InGame((int)w); return 0; }
            if (IsVisible && WindowState != WindowState.Minimized) HideOverlay();
            else RestoreOverlay();
        }
        return 0;
    }
    bool logError;
    void ReadArea()
    {
        logError = false;
        try
        {
            if (profile.IncludeArea || profile.IncludeCharacter)
            {
                if (File.Exists(profile.Log))
                {
                    if (whisperLogPath != profile.Log) { whisperLogPath = profile.Log; whisperBaselineReady = false; seenWhisperIds.Clear(); }
                    var time = File.GetLastWriteTimeUtc(profile.Log);
                    if (time != stamp) { game = GameLog.Read(profile.Log); stamp = time; ProcessWhisperToasts(game.Whispers); }
                }
                else
                {
                    game = new(); stamp = default;
                    if (!string.IsNullOrWhiteSpace(profile.Log)) logError = true;
                }
            }
            else { game = new(); stamp = default; }
        }
        catch { game = new(); stamp = default; logError = true; }
        UpdateGame();
    }
    /// "meta/muse-ember-1.1:free" reads as "muse-ember-1.1"; the router id reads as "auto (free)".
    internal static string ShortModel(string id)
    {
        if (id == "openrouter/free") return "auto · free";
        var name = id[(id.LastIndexOf('/') + 1)..];
        int colon = name.IndexOf(':'); return colon > 0 ? name[..colon] : name;
    }
    void Refresh()
    {
        stamp = default; ReadArea();
        KeyBanner.Visibility = profile.Secret == "" ? Visibility.Visible : Visibility.Collapsed;
        ModelBadge.Text = ShortModel(profile.Model); ModelBadge.ToolTip = profile.Model;
    }
    void MoveWindow(object s, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        DragMove();
        var snapped = SnapToMonitorEdge(Left, Top, ActualWidth > 0 ? ActualWidth : Width, ActualHeight > 0 ? ActualHeight : Height, AllWorkAreas(), SystemParameters.WorkArea);
        Left = snapped.X; Top = snapped.Y;
    }
    void Minimize(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void ToggleHelp(object s, RoutedEventArgs e)
    {
        if (HotkeySheet.Visibility == Visibility.Visible) { HotkeySheet.Visibility = Visibility.Collapsed; return; }
        HotkeyRows.Children.Clear();
        var p = profile.Prefs;
        var shortcuts = new (string key, string desc)[]
        {
            ($"Alt+{p.Price}", "Price check hovered item"),
            ($"Alt+{p.Analyze}", "Open hovered item in Workbench"),
            ($"Alt+{p.Capture}", "Capture game screenshot"),
            ($"Alt+{p.Toggle}", "Show or hide overlay"),
            ($"Alt+{p.Pass}", "Toggle click-through"),
            ("Ctrl+1 – 7", "Switch sidebar panels"),
            ("Escape", "Close popup or return to Chat"),
        };
        foreach (var (k, d) in shortcuts)
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            var badge = new Border { Background = Palette.Field, BorderBrush = Palette.Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(10, 0, 0, 0) };
            badge.Child = Theme.Sized(new TextBlock { Text = k, FontWeight = FontWeights.SemiBold, Foreground = Palette.Amber }, "SmallSize");
            DockPanel.SetDock(badge, Dock.Right); row.Children.Add(badge);
            row.Children.Add(Theme.Sized(new TextBlock { Text = d, Foreground = Palette.Text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center }, "SmallSize"));
            HotkeyRows.Children.Add(row);
        }
        HotkeySheet.Visibility = Visibility.Visible;
    }
    void Quit(object s, RoutedEventArgs e) => Close();
    void Keys(object s, KeyEventArgs e)
    {
        if (RailKey(e)) return;
        if (e.Key == Key.Escape)
        {
            if (TourSheet.Visibility == Visibility.Visible) { TourDismiss(s, e); return; }
            if (HotkeySheet.Visibility == Visibility.Visible) { HotkeySheet.Visibility = Visibility.Collapsed; return; }
            if (!Chat.IsVisible) Cancel(s, e); else WindowState = WindowState.Minimized;
        }
    }
    void Warn(string text = "") { Notice.Text = text; Notice.Visibility = text == "" ? Visibility.Collapsed : Visibility.Visible; }
    void Settings(object s, RoutedEventArgs e)
    {
        if (Options.IsVisible || Editor.IsVisible) return;
        reading?.Cancel(); Library.Visibility = Toolkit.Visibility = Inspector.Visibility = Visibility.Collapsed;
        if (pending != null) { Warn("Stop the current request before editing settings."); return; }
        Warn();
        try { ApiKey.Password = profile.Key(); } catch { ApiKey.Clear(); Warn("Could not decrypt key. Enter a new one."); }
        VisionOnly.IsChecked = shot != null; LoadModels(); LoadPreferences(); ShareCharacter.IsChecked = profile.IncludeCharacter; Log.Text = profile.Log; Include.IsChecked = profile.IncludeArea;
        Chat.Visibility = Visibility.Collapsed; Options.Visibility = Visibility.Visible;
        ApiKey.Focus();
    }
    void GetKey(object s, RoutedEventArgs e) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://openrouter.ai/keys") { UseShellExecute = true });
    void Browse(object s, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "PoE 2 client log|Client.txt" };
        if (dialog.ShowDialog() == true) Log.Text = dialog.FileName;
    }
    void Cancel(object s, RoutedEventArgs e)
    {
        reading?.Cancel(); ApiKey.Clear(); Warn(); Library.Visibility = Toolkit.Visibility = Inspector.Visibility = Editor.Visibility = Options.Visibility = Visibility.Collapsed; Chat.Visibility = Visibility.Visible; Input.Focus();
    }
    void Save(object s, RoutedEventArgs e)
    {
        var modelId = chosen;
        if (modelId == "") { Warn("Choose a model from the list."); return; }
        var prefs = ReadPreferences(); if (prefs == null) return;
        bool compactToggled = prefs.Compact != profile.Prefs.Compact;
        if (compactToggled)
            prefs = prefs with { WindowWidth = null, WindowHeight = null, WindowCompact = prefs.Compact };
        string startupWarning = "";
        try { Startup.SetEnabled(StartWithWindows.IsChecked == true); }
        catch { startupWarning = "Settings saved, but Windows startup could not be updated."; }
        try
        {
            var next = profile with { Options = prefs, Model = modelId, Secret = Profile.Protect(ApiKey.Password.Trim()), Log = Log.Text.Trim(), IncludeArea = Include.IsChecked == true, IncludeCharacter = ShareCharacter.IsChecked == true };
            next.Save(); profile = next; Refresh(); Cancel(s, e); ApplyDisplay();
            if (compactToggled && ShouldPersistBounds()) PersistWindowBounds();
            if (startupWarning != "") Warn(startupWarning);
        }
        catch { Warn("Could not save the profile in Local AppData."); }
    }
}


