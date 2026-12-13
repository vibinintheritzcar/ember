using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Drawing = System.Drawing;

namespace Ember;

public partial class MainWindow
{
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();

    [DllImport("user32.dll")] static extern bool GetClientRect(nint h, out RectNative rect);
    [DllImport("user32.dll")] static extern bool PrintWindow(nint h, nint dc, uint flags);

    [DllImport("user32.dll")] static extern int GetWindowLongW(nint h, int index);
    [DllImport("user32.dll")] static extern int SetWindowLongW(nint h, int index, int style);
    [StructLayout(LayoutKind.Sequential)] struct RectNative { public int X, Y, Right, Bottom; }
    Window? orb;
    bool passing;
    int previousStyle;
    public GameInput Game { get; init; } = new();
    public static MemoryStream CaptureClient(nint h)
    {
        if (!GetClientRect(h, out var r) || r.Right < 2 || r.Bottom < 2 || r.Right > 10000 || r.Bottom > 10000) throw new IOException();
        using var bmp = new Drawing.Bitmap(r.Right, r.Bottom, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        {
            using (var g = Drawing.Graphics.FromImage(bmp))
            {
                var dc = g.GetHdc();
                try { if (!PrintWindow(h, dc, 3)) throw new IOException("Could not capture the game window."); } finally { g.ReleaseHdc(dc); }
            }
            bool varied = false;
            for (int y = 0; y < r.Bottom; y += Math.Max(1, r.Bottom / 40))
                for (int x = 0; x < r.Right; x += Math.Max(1, r.Right / 40))
                    if (bmp.GetPixel(0, 0) != bmp.GetPixel(x, y)) varied = true;
            if (!varied) throw new IOException("Game window returned a blank frame.");
            var stream = new MemoryStream(); bmp.Save(stream, System.Drawing.Imaging.ImageFormat.Png); stream.Position = 0; return stream;
        }
    }

    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint hwnd,out RectNative rect);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out System.Drawing.Point point);
    bool capturing;
    void MakeRoom(nint game){
        if(!GetWindowRect(game,out var bounds)||!GetCursorPos(out var pointer)||!GetWindowRect(handle,out var panel))return;
        if(pointer.X<bounds.X||pointer.X>bounds.Right||pointer.Y<bounds.Y||pointer.Y>bounds.Bottom)return;
        if(panel.Right<bounds.X||panel.X>bounds.Right)return;
        var width=bounds.Right-bounds.X;
        if(pointer.X>bounds.X+width*.57 && panel.Right>bounds.X+width*.62){
            double scale=VisualTreeHelper.GetDpi(this).DpiScaleX;
            Left=(bounds.X+Math.Round(width*.045))/scale;
        }
    }
    async void InGame(int action)
    {
        if(capturing)return;
        if (action != 5 && (pending != null || reading!=null || Editor.Visibility == Visibility.Visible || Options.Visibility == Visibility.Visible)){
            RestoreOverlay();Warn("Finish the current edit or request before capturing.");return;
        }
        capturing=true;
        var target = Game.GameWindow();
        try
        {
            if(target==0 && GetForegroundWindow()==handle){
                var game=GameInput.FindRunningGame();
                if(game!=0){
                    MakeRoom(game);
                    SetForegroundWindow(game);
                    await Task.Delay(195);
                    target=Game.GameWindow();
                    if(target!=game)target=0;
                }
            }
            if (target == 0) throw new ArgumentException("Focus Path of Exile first, or use Tools to attach a file or copied item.");
            if (action == 2)
            {
                using var image = CaptureClient(target);
                bool stay = Toolkit.IsVisible;
                RestoreOverlay(); AttachImage(image, stayInWorkbench: stay);
                if (!stay && Input.Text == "") Input.Text = "What should I know about this screenshot?";
            }
            else
            {
                var raw = await Game.CopyHovered(target);
                if(raw=="")throw new ArgumentException("Release the shortcut while hovering an item in PoE 2.");
                if (action == 5) { PriceHovered(raw); return; }
                if(pending!=null)return;
                MakeRoom(target);
                Context.ItemTitle(raw);
                RestoreOverlay(); Cancel(this, new()); SetItem(raw); ShowTools(this, new());
            }
        }
        catch (ArgumentException ex) when (action == 5) { ShowCard("PRICE CHECK", "", "", [ex.Message], "", []); }
        catch (ArgumentException ex) { RestoreOverlay(); Warn(ex.Message); }
        catch when (action == 5) { ShowCard("PRICE CHECK", "", "", ["Could not copy the item. Hover it in game and press the price key again."], "", []); }
        catch { RestoreOverlay(); Warn(action == 2 ? "Game capture unavailable. Use Screenshot under the chat box to choose a saved image." : "Could not copy an item. Use Ctrl+Alt+C in game, then Attach item."); }
        finally{capturing=false;}
    }
    readonly System.Windows.Threading.DispatcherTimer focusTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    nint lastFocus = -1;
    bool inGame;
    void TrackFocus()
    {
        var current = GetForegroundWindow();
        if (current == lastFocus) return;
        lastFocus = current;
        bool activeGame = current==handle || Game.GameWindow() != 0;
        if (activeGame == inGame) return;
        inGame = activeGame;
        ConfigureKeys();
    }
    /// Every on-screen hotkey mention comes from the saved letters. Ctrl+Alt+C is the game's own copy and never changes.
    void KeyCopy(Preferences p)
    {
        Shortcut.Text = $"Alt+{p.Price} price · Alt+{p.Analyze} item · Alt+{p.Capture} screenshot · Alt+{p.Toggle} hide";
        StepAnalyze.Text = $"Press Alt+{p.Analyze}";
        CompareHint.Text = $"Press Alt+{p.Analyze} over an item in game, or copy it with Ctrl+Alt+C and paste it here. A compares with your saved slot unless you paste a second item.";
        CraftEmptyText.Text = $"Crafting checks need an item. Press Alt+{p.Analyze} over one in game, or paste one under Compare.";
        KeyHint.Text = $"Alt+{p.Price} checks live trade prices for the hovered item, without AI. Alt+{p.Analyze} copies the hovered item with the game's Ctrl+Alt+C. Alt+{p.Capture} attaches a game screenshot. Alt+{p.Toggle} hides Ember. Check attachments before sending. Ctrl+1 to Ctrl+7 switch panels.";
        ToolsHint.Text = $"Alt+{p.Capture} captures the game window. Screenshots are sent once with your question.";
    }
    void ConfigureKeys()
    {
        var p = profile.Prefs;
        KeyCopy(p);
        if (handle == 0) return;
        for (int i = 1; i <= 5; i++) UnregisterHotKey(handle, i);
        var keys = new[] { p.Toggle, p.Capture, p.Analyze, p.Pass, p.Price };
        var failed = new List<string>();
        for (int i = 0; i < 5; i++) if ((i == 0 || i == 3 || inGame) && !RegisterHotKey(handle, i + 1, 0x4001, keys[i][0]))
        {
            failed.Add("Alt+" + keys[i]); if (i == 0) Shortcut.Text = "Show/hide shortcut unavailable. Change it in Settings.";
        }
        if (failed.Count > 0) Warn("Unavailable shortcuts: " + string.Join(", ", failed) + ". Change them in Settings.");
    }
    void PassThrough(bool enable)
    {
        if (handle == 0 || passing == enable) return;
        if (enable) previousStyle = GetWindowLongW(handle, -20);
        SetWindowLongW(handle, -20, enable ? previousStyle | 0x80020 : previousStyle);
        passing = enable;
        if (enable) Warn("Click-through enabled. Alt+" + profile.Prefs.Pass + " to interact.");
        else Warn();
    }
    void ShowOrb()
    {
        if (!profile.Prefs.Floating || exiting) return;
        if (orb == null)
        {
            var btn = new Button { Content = "E", FontFamily = Palette.Label, FontWeight = FontWeights.Bold, FontSize = 24, Padding = new Thickness(0), Foreground = Palette.Paper, Background = Palette.Rail, BorderBrush = Palette.Paper, BorderThickness = new Thickness(1.5), ToolTip = "Open Ember · drag to move", HorizontalContentAlignment = HorizontalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(btn, "Open Ember");
            orb = new Window { Width = 48, Height = 48, Background = Palette.Rail, AllowsTransparency = false, Left = Math.Min(Left + ActualWidth - 48, SystemParameters.WorkArea.Right - 50), Top = Top, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = true, Content = btn };
            Point start = default;
            btn.PreviewMouseLeftButtonDown += (_, e) => start = e.GetPosition(orb);
            btn.PreviewMouseMove += (_, e) => { if (e.LeftButton == MouseButtonState.Pressed && (start - e.GetPosition(orb)).Length > 6) { btn.ReleaseMouseCapture(); orb.DragMove(); } };
            btn.Click += (_, _) => RestoreOverlay();
            orb.Closing += (_, e) => { if (!exiting) { e.Cancel = true; orb.Hide(); } };
        }
        orb.Show();
    }
    void HideOverlay() { PassThrough(false); Hide(); ShowOrb(); }
    void ApplyDisplay()
    {
        Opacity = Math.Clamp(profile.Prefs.Opacity, .45, 1);
        Theme.Density(profile.Prefs.Compact);
        if (profile.Prefs.Compact)
        {
            MinHeight = 400; MinWidth = 320; Height = Math.Min(520, SystemParameters.WorkArea.Height - 24); Width = 360;
        }
        else
        {
            MinHeight = 460; MinWidth = 380; Height = Math.Min(720, SystemParameters.WorkArea.Height - 24); Width = 440;
        }
        Top = Math.Clamp(Top, SystemParameters.WorkArea.Top, Math.Max(SystemParameters.WorkArea.Top, SystemParameters.WorkArea.Bottom - Height));
        ConfigureKeys();
    }
    void LoadPreferences()
    {
        var p = profile.Prefs;
        StyleChoice.ItemsSource = new[] { "Friendly coach", "Direct analyst", "Patient teacher", "In-character guide" }.Select(x => new Option(x, x));
        DetailChoice.ItemsSource = new[] { "Brief", "Balanced", "Detailed" }.Select(x => new Option(x, x));
        StyleChoice.SelectedValue = p.Style; DetailChoice.SelectedValue = p.Length;
        SaveHistory.IsChecked = p.SaveChats; Live.IsChecked = p.Research; League.Text = p.League; ShareTools.IsChecked = p.ShareTools;
        Alpha.Value = p.Opacity; Small.IsChecked = p.Compact; Float.IsChecked = p.Floating;
        ToggleKey.Text = p.Toggle; CaptureKey.Text = p.Capture; ItemKey.Text = p.Analyze; PassKey.Text = p.Pass; PriceKey.Text = p.Price;
    }
    Preferences? ReadPreferences()
    {
        var keys = new[] { ToggleKey.Text, CaptureKey.Text, ItemKey.Text, PassKey.Text, PriceKey.Text }.Select(k => k.Trim().ToUpperInvariant()).ToArray();
        if (keys.Distinct().Count() != 5 || keys.Any(k => k.Length != 1 || k[0] < 'A' || k[0] > 'Z'))
        {
            Warn("Choose five different shortcut letters from A to Z."); return null;
        }
        return new(Live.IsChecked == true, SaveHistory.IsChecked == true, StyleChoice.SelectedValue as string ?? "Friendly coach", DetailChoice.SelectedValue as string ?? "Balanced", League.Text.Trim(), Alpha.Value, Small.IsChecked == true, Float.IsChecked == true, keys[0], keys[1], keys[2], keys[3], keys[4], [.. starred], ShareTools.IsChecked == true, profile.Prefs.Onboarded);
    }
}
public class GameInput
{
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint h, out int pid);
    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
    static readonly System.Text.RegularExpressions.Regex ClientName=new(@"^PathOfExile(?:2)?(?:_x64)?(?:Steam|_EGS|_Kakao)?$",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    public static nint FindRunningGame(){
        foreach(var p in Process.GetProcesses()){
            using(p){
                try{if(ClientName.IsMatch(p.ProcessName)&&p.MainWindowTitle=="Path of Exile 2"&&p.MainWindowHandle!=0)return p.MainWindowHandle;}catch(InvalidOperationException){}
            }
        }
        return 0;
    }
    public virtual nint RunningGame() => FindRunningGame();
    public virtual nint GameWindow()
    {
        nint h = GetForegroundWindow();
        if (h == 0) return 0;
        GetWindowThreadProcessId(h, out int pid);
        try { using var proc = Process.GetProcessById(pid); return ClientName.IsMatch(proc.ProcessName) && proc.MainWindowTitle=="Path of Exile 2" && proc.MainWindowHandle == h ? h : 0; }
        catch { return 0; }
    }
    public virtual async Task<string> CopyHovered(nint target)
    {
        for (int n = 0; n < 120 && Keyboard.Modifiers != ModifierKeys.None; n++) await Task.Delay(25);
        if (Keyboard.Modifiers != ModifierKeys.None || GameWindow() != target) return "";
        uint seq = GetClipboardSequenceNumber();
        System.Windows.Forms.SendKeys.SendWait("^%c");
        for (int n = 0; n < 25 && seq == GetClipboardSequenceNumber(); n++) await Task.Delay(40);
        if (seq == GetClipboardSequenceNumber() || GameWindow() != target) throw new ArgumentException("Hover an item in PoE 2 and retry.");
        return Clipboard.GetText().Trim();
    }
}

