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
    Profile profile = new();
    string character = "", area = "", item = "";
    IntPtr handle;
    DateTime stamp;

    void StartOverlay(Profile? configuration)
    {
        var screen = SystemParameters.WorkArea;
        Height = Math.Min(Height, screen.Height - 24);
        Top = screen.Top + (screen.Height - Height) / 2;
        Left = screen.Left+Math.Max(24,Math.Round(screen.Width*.045));
        var rng = new Random(41);
        for (int i = 0; i < 100; i++)
        {
            var star = new System.Windows.Shapes.Ellipse { Width = 1 + rng.NextDouble(), Height = 1.5, Fill = Brushes.Wheat, Opacity = rng.NextDouble() * .8 };
            Canvas.SetLeft(star, rng.Next(424)); Canvas.SetTop(star, rng.Next(140)); Sparks.Children.Add(star);
        }
        try { profile = configuration ?? Profile.Load(); if (profile.Log == "") profile = profile with { Log = Context.Locate() }; }
        catch { Warn("Could not load settings. Open Settings to reconfigure."); }
        InitTray();
        Refresh();
        timer.Tick += (_, _) => ReadArea();
        timer.Start();
        Loaded += (_, _) => Input.Focus();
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
        focusTimer.Stop(); timer.Stop(); reading?.Cancel(); pending?.Cancel(); for (int i = 1; i <= 4; i++) UnregisterHotKey(handle, i); exiting = true; orb?.Close(); base.OnClosed(e);
    }
    IntPtr Hook(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if(msg==0x0006 && (w.ToInt64()&0xffff)!=0)TrackFocus();
        if (msg == 0x312)
        {
            handled = true;
            if (w == 4) { if (IsVisible) PassThrough(!passing); return 0; }
            if (w == 2 || w == 3) { InGame((int)w); return 0; }
            if (IsVisible && WindowState != WindowState.Minimized) HideOverlay();
            else RestoreOverlay();
        }
        return 0;
    }
    void ReadArea()
    {
        try
        {
            if ((profile.IncludeArea || profile.IncludeCharacter) && File.Exists(profile.Log))
            {
                var time = File.GetLastWriteTimeUtc(profile.Log);
                if (time != stamp) { game = GameLog.Read(profile.Log); stamp = time; }
            }
            else { game = new(); stamp = default; }
        }
        catch { game = new(); stamp = default; }
        UpdateGame();
    }
    void Refresh()
    {
        stamp = default; ReadArea();
        Setup.Content = profile.Secret == "" ? "Add API key" : "Settings";
        ModelBadge.Text = profile.Model;
    }
    void MoveWindow(object s, MouseButtonEventArgs e) { if (e.LeftButton == MouseButtonState.Pressed) DragMove(); }
    void Minimize(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Quit(object s, RoutedEventArgs e) => Close();
    void Keys(object s, KeyEventArgs e) { if (e.Key == Key.Escape) { if (!Chat.IsVisible) Cancel(s, e); else WindowState = WindowState.Minimized; } }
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
        if (Model.SelectedValue is not string modelId) { Warn("Choose a model from the list."); return; }
        var prefs = ReadPreferences(); if (prefs == null) return;
        try
        {
            var next = profile with { Options = prefs, Model = modelId, Secret = Profile.Protect(ApiKey.Password.Trim()), Log = Log.Text.Trim(), IncludeArea = Include.IsChecked == true, IncludeCharacter = ShareCharacter.IsChecked == true };
            next.Save(); profile = next; Refresh(); Cancel(s, e); ApplyDisplay();
        }
        catch { Warn("Could not save the profile in Local AppData."); }
    }
}


