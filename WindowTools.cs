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
    readonly HashSet<string> failedHotkeys = [];
    public GameInput Game { get; init; } = new();
    public IStartupRegistration Startup { get; init; } = new WindowsStartupRegistration();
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
        catch (ArgumentException ex) when (action == 5) { pricing?.Cancel(); pricing = null; cardGear = null; cardDenom = null; cardUrl = null; ClearCardFilters(); ShowCard("PRICE CHECK", "", "", [ex.Message], "", []); }
        catch (ArgumentException ex) { RestoreOverlay(); Warn(ex.Message); }
        catch when (action == 5) { pricing?.Cancel(); pricing = null; cardGear = null; cardDenom = null; cardUrl = null; ClearCardFilters(); ShowCard("PRICE CHECK", "", "", ["Could not copy the item. Hover it in game and press the price key again."], "", []); }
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
        KeyHint.Text = $"Alt+{p.Price} checks live trade prices for the hovered item, without AI. Alt+{p.Analyze} copies the hovered item with the game's Ctrl+Alt+C. Alt+{p.Capture} attaches a game screenshot. Alt+{p.Toggle} hides Ember. Check attachments before sending. Ctrl+1 to Ctrl+8 switch panels.";
        ToolsHint.Text = $"Alt+{p.Capture} captures the game window. Screenshots are sent once with your question.";
    }
    void ConfigureKeys()
    {
        var p = profile.Prefs;
        KeyCopy(p);
        if (handle == 0) return;
        for (int i = 1; i <= 5; i++) UnregisterHotKey(handle, i);
        failedHotkeys.Clear();
        var requested = new[] { p.Toggle, p.Capture, p.Analyze, p.Pass, p.Price }
            .Select(k => (k ?? "").Trim().ToUpperInvariant()).ToArray();
        bool valid = requested.All(k => k.Length == 1 && k[0] >= 'A' && k[0] <= 'Z') && requested.Distinct().Count() == 5;
        var keys = valid ? requested : ["Q", "S", "D", "P", "W"];
        if (!valid) Warn("Shortcut settings were invalid. Using Q/S/D/P/W until you save new letters in Settings.");
        var failed = new List<string>();
        for (int i = 0; i < 5; i++) if ((i == 0 || i == 3 || inGame) && !RegisterHotKey(handle, i + 1, 0x4001, keys[i][0]))
        {
            failedHotkeys.Add(keys[i]);
            failed.Add("Alt+" + keys[i]); if (i == 0) Shortcut.Text = "Show/hide shortcut unavailable. Change it in Settings.";
        }
        if (failed.Count > 0) Warn("Unavailable shortcuts: " + string.Join(", ", failed) + ". Change them in Settings.");
        if (Options.IsVisible) UpdateHotkeyStatus();
    }
    public static (bool Ok, string[] Keys, string Error) ValidateHotkeys(string toggle, string capture, string analyze, string pass, string price)
    {
        var actions = new[] { "Show", "Capture", "Analyze", "Pass", "Price" };
        var keys = new[] { toggle, capture, analyze, pass, price }.Select(k => (k ?? "").Trim().ToUpperInvariant()).ToArray();
        if (keys.Any(k => k.Length != 1 || k[0] < 'A' || k[0] > 'Z'))
            return (false, keys, "Choose single shortcut letters from A to Z.");

        var dupes = keys.Select((k, i) => (key: k, action: actions[i]))
            .GroupBy(x => x.key)
            .Where(g => g.Count() > 1)
            .Select(g => $"Alt+{g.Key} ({string.Join(", ", g.Select(x => x.action))})")
            .ToList();
        if (dupes.Count > 0)
            return (false, keys, $"Duplicate shortcut {string.Join("; ", dupes)}. Choose five different letters A–Z.");

        return (true, keys, "");
    }
    void UpdateHotkeyStatus()
    {
        var boxes = new[] { ToggleKey, CaptureKey, ItemKey, PassKey, PriceKey };
        var (ok, keys, error) = ValidateHotkeys(ToggleKey.Text, CaptureKey.Text, ItemKey.Text, PassKey.Text, PriceKey.Text);
        var counts = keys.Where(k => k.Length == 1 && k[0] >= 'A' && k[0] <= 'Z')
            .GroupBy(k => k)
            .ToDictionary(g => g.Key, g => g.Count());
        var failedMatches = new List<string>();
        for (int i = 0; i < boxes.Length; i++)
        {
            var k = keys[i];
            bool invalid = k.Length != 1 || k[0] < 'A' || k[0] > 'Z';
            bool dupe = !invalid && counts.GetValueOrDefault(k) > 1;
            bool failed = !invalid && failedHotkeys.Contains(k);
            if (failed) failedMatches.Add("Alt+" + k);
            if (invalid || dupe || failed) boxes[i].BorderBrush = Palette.Warn;
            else boxes[i].ClearValue(Control.BorderBrushProperty);
        }
        if (!ok)
        {
            HotkeyWarningText.Text = error;
            HotkeyWarning.Visibility = Visibility.Visible;
        }
        else if (failedMatches.Count > 0)
        {
            HotkeyWarningText.Text = $"Windows could not register: {string.Join(", ", failedMatches.Distinct())}. Another app may use it—pick a different letter.";
            HotkeyWarning.Visibility = Visibility.Visible;
        }
        else
        {
            HotkeyWarningText.Text = "";
            HotkeyWarning.Visibility = Visibility.Collapsed;
        }
    }
    /// Restores the shipped letters without saving; the player still confirms with Save settings.
    void ResetHotkeyDefaults(object s, RoutedEventArgs e)
    {
        ToggleKey.Text = "Q"; CaptureKey.Text = "S"; ItemKey.Text = "D"; PriceKey.Text = "W"; PassKey.Text = "P";
        UpdateHotkeyStatus();
        Warn("Shortcut letters reset. Save settings to apply.");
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
    public static Rect ClampWindowBounds(double left, double top, double width, double height, double minWidth, double minHeight, Rect[] workAreas, Rect primaryWorkArea)
    {
        double rawW = double.IsFinite(width) && width > 0 ? width : minWidth;
        double rawH = double.IsFinite(height) && height > 0 ? height : minHeight;
        double rawL = double.IsFinite(left) ? left : primaryWorkArea.Left;
        double rawT = double.IsFinite(top) ? top : primaryWorkArea.Top;
        var candidate = new Rect(rawL, rawT, rawW, rawH);

        Rect target = primaryWorkArea;
        if (workAreas is { Length: > 0 })
        {
            double bestArea = 0;
            foreach (var area in workAreas)
            {
                var hit = Rect.Intersect(area, candidate);
                double hitArea = hit.IsEmpty ? 0 : hit.Width * hit.Height;
                if (hitArea > bestArea)
                {
                    bestArea = hitArea;
                    target = area;
                }
            }
        }

        double w = Math.Clamp(rawW, minWidth, Math.Max(minWidth, target.Width));
        double h = Math.Clamp(rawH, minHeight, Math.Max(minHeight, target.Height));
        double x = Math.Clamp(rawL, target.Left, Math.Max(target.Left, target.Right - w));
        double y = Math.Clamp(rawT, target.Top, Math.Max(target.Top, target.Bottom - h));
        return new Rect(x, y, w, h);
    }
    Rect[] AllWorkAreas()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        double sx = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1;
        double sy = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1;
        return System.Windows.Forms.Screen.AllScreens
            .Select(s => new Rect(s.WorkingArea.Left / sx, s.WorkingArea.Top / sy, s.WorkingArea.Width / sx, s.WorkingArea.Height / sy))
            .ToArray();
    }
    bool ShouldPersistBounds() =>
        PersistBounds && IsVisible && ShowInTaskbar && WindowState == WindowState.Normal && Left > -3000 && ActualWidth >= MinWidth && ActualHeight >= MinHeight;
    void SchedulePersistBounds()
    {
        if (!IsLoaded || !ShouldPersistBounds()) return;
        boundsTimer.Stop();
        boundsTimer.Start();
    }
    void PersistWindowBounds()
    {
        boundsTimer.Stop();
        if (!ShouldPersistBounds()) return;
        try
        {
            var next = profile with
            {
                Options = profile.Prefs with
                {
                    WindowLeft = Left,
                    WindowTop = Top,
                    WindowWidth = ActualWidth,
                    WindowHeight = ActualHeight,
                    WindowCompact = profile.Prefs.Compact
                }
            };
            next.Save();
            profile = next;
        }
        catch { }
    }
    void ShowOrb()
    {
        if (!profile.Prefs.Floating || exiting) return;
        var primary = SystemParameters.WorkArea;
        var areas = AllWorkAreas();
        if (orb == null)
        {
            var img = new FrameworkElementFactory(typeof(Image));
            img.SetValue(Image.SourceProperty, new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Ember;component/Assets/ember-emblem.jpg")));
            img.SetValue(Image.StretchProperty, Stretch.UniformToFill);
            img.SetValue(RenderOptions.BitmapScalingModeProperty, BitmapScalingMode.HighQuality);
            var clip = new RectangleGeometry(new Rect(0, 0, 41, 41), 10.5, 10.5);
            clip.Freeze();
            img.SetValue(UIElement.ClipProperty, clip);

            var border = new FrameworkElementFactory(typeof(Border), "OrbBorder");
            border.SetValue(Border.WidthProperty, 44.0);
            border.SetValue(Border.HeightProperty, 44.0);
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
            border.SetValue(Border.BackgroundProperty, Palette.Rail);
            border.SetValue(Border.BorderBrushProperty, Palette.Edge);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1.5));
            border.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            border.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            border.SetValue(SnapsToDevicePixelsProperty, true);
            border.AppendChild(img);

            var hoverTrigger = new Trigger { Property = IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, Palette.Amber, "OrbBorder"));
            var pressTrigger = new Trigger { Property = System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty, Value = true };
            pressTrigger.Setters.Add(new Setter(OpacityProperty, 0.85, "OrbBorder"));

            var template = new ControlTemplate(typeof(Button)) { VisualTree = border };
            template.Triggers.Add(hoverTrigger);
            template.Triggers.Add(pressTrigger);

            var btn = new Button
            {
                Template = template,
                Cursor = Cursors.Hand,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                ToolTip = "Open Ember · drag to move"
            };
            System.Windows.Automation.AutomationProperties.SetName(btn, "Open Ember");

            double panelW = ActualWidth > 0 ? ActualWidth : Width;
            double panelH = ActualHeight > 0 ? ActualHeight : Height;
            var currentRect = new Rect(Left, Top, panelW, panelH);
            var work = primary;
            if (Left > -3000 && areas.Length > 0)
            {
                var best = areas.OrderByDescending(a => { var hit = Rect.Intersect(a, currentRect); return hit.IsEmpty ? 0 : hit.Width * hit.Height; }).FirstOrDefault();
                if (!best.IsEmpty && best.IntersectsWith(currentRect)) work = best;
            }
            double orbLeft = Math.Clamp(Left + panelW - 48, work.Left, Math.Max(work.Left, work.Right - 48));
            double orbTop = Math.Clamp(Top, work.Top, Math.Max(work.Top, work.Bottom - 48));

            orb = new Window
            {
                Width = 48,
                Height = 48,
                Background = Brushes.Transparent,
                AllowsTransparency = true,
                Left = orbLeft,
                Top = orbTop,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                ShowActivated = false,
                Topmost = true,
                Content = btn
            };
            Point start = default;
            btn.PreviewMouseLeftButtonDown += (_, e) => start = e.GetPosition(orb);
            btn.PreviewMouseMove += (_, e) => { if (e.LeftButton == MouseButtonState.Pressed && (start - e.GetPosition(orb)).Length > 6) { btn.ReleaseMouseCapture(); orb.DragMove(); } };
            btn.Click += (_, _) => RestoreOverlay();
            orb.Closing += (_, e) => { if (!exiting) { e.Cancel = true; orb.Hide(); } };
        }
        else
        {
            var clamped = ClampWindowBounds(orb.Left, orb.Top, 48, 48, 48, 48, areas, primary);
            orb.Left = clamped.Left;
            orb.Top = clamped.Top;
        }
        orb.Show();
    }
    void HideOverlay() { PersistWindowBounds(); PassThrough(false); Hide(); ShowOrb(); ShowMiniTimer(); }
    void ApplyDisplay()
    {
        var p = profile.Prefs;
        Opacity = Math.Clamp(p.Opacity, .45, 1);
        Theme.Density(p.Compact);
        MinHeight = p.Compact ? 400 : 460;
        MinWidth = p.Compact ? 320 : 380;

        var primary = SystemParameters.WorkArea;
        var areas = AllWorkAreas();
        bool hasSavedSize = p.WindowCompact == p.Compact
            && p.WindowWidth is double sw && double.IsFinite(sw) && sw > 0
            && p.WindowHeight is double sh && double.IsFinite(sh) && sh > 0;
        double targetW = hasSavedSize ? p.WindowWidth!.Value : (p.Compact ? 360 : 440);
        double targetH = hasSavedSize ? p.WindowHeight!.Value : (p.Compact ? 520 : 720);

        if (Left <= -3000)
        {
            Width = Math.Clamp(targetW, MinWidth, Math.Max(MinWidth, primary.Width));
            Height = hasSavedSize
                ? Math.Clamp(targetH, MinHeight, Math.Max(MinHeight, primary.Height))
                : Math.Min(targetH, primary.Height - 24);
            Top = Math.Clamp(Top, primary.Top, Math.Max(primary.Top, primary.Bottom - Height));
        }
        else
        {
            if (!hasSavedSize)
            {
                var probe = new Rect(Left, Top, targetW, targetH);
                var work = primary;
                if (areas.Length > 0)
                {
                    var best = areas.OrderByDescending(a => { var hit = Rect.Intersect(a, probe); return hit.IsEmpty ? 0 : hit.Width * hit.Height; }).FirstOrDefault();
                    if (!best.IsEmpty && best.IntersectsWith(probe)) work = best;
                }
                targetH = Math.Min(targetH, work.Height - 24);
            }
            var clamped = ClampWindowBounds(Left, Top, targetW, targetH, MinWidth, MinHeight, areas, primary);
            Left = clamped.Left;
            Top = clamped.Top;
            Width = clamped.Width;
            Height = clamped.Height;
        }
        ConfigureKeys();
        if (!p.MiniTimer) HideMiniTimer();
    }
    bool SafeStartupIsEnabled() { try { return Startup.IsEnabled(); } catch { return false; } }
    static readonly int[] RetentionChoices = [50, 100, 250, 500];
    record RetentionChoice(string Label, int Value);
    /// Retention is one of four documented choices; anything else is rounded down to the nearest choice.
    internal static int ClampRetention(int value) => value >= 500 ? 500 : value >= 250 ? 250 : value >= 100 ? 100 : 50;
    void LoadPreferences()
    {
        var p = profile.Prefs;
        StyleChoice.ItemsSource = new[] { "Friendly coach", "Direct analyst", "Patient teacher", "In-character guide" }.Select(x => new Option(x, x));
        DetailChoice.ItemsSource = new[] { "Brief", "Balanced", "Detailed" }.Select(x => new Option(x, x));
        StyleChoice.SelectedValue = p.Style; DetailChoice.SelectedValue = p.Length;
        SaveHistory.IsChecked = p.SaveChats; Live.IsChecked = p.Research; League.Text = p.League; ShareTools.IsChecked = p.ShareTools;
        Alpha.Value = p.Opacity; Small.IsChecked = p.Compact; Float.IsChecked = p.Floating; MiniTimer.IsChecked = p.MiniTimer; StartWithWindows.IsChecked = SafeStartupIsEnabled(); WhisperToast.IsChecked = p.WhisperToast; WhisperSound.IsChecked = p.WhisperSound;
        UpdateOnStartup.IsChecked = p.UpdateOnStartup;
        SaveSessionHistory.IsChecked = p.SaveSessionHistory;
        SaveTradeHistory.IsChecked = p.SaveTradeHistory;
        SaveItemEvaluations.IsChecked = p.SaveItemEvaluations;
        SaveSessionNotes.IsChecked = p.SaveSessionNotes;
        HistoryRetention.ItemsSource = RetentionChoices.Select(v => new RetentionChoice(v + " sessions", v)).ToList();
        HistoryRetention.SelectedValue = ClampRetention(p.HistoryRetentionSessions);
        ReplyBusy.Text = BusyReplyText(); ReplyThanks.Text = ThanksReplyText();
        ToggleKey.Text = p.Toggle; CaptureKey.Text = p.Capture; ItemKey.Text = p.Analyze; PassKey.Text = p.Pass; PriceKey.Text = p.Price;
        UpdateHotkeyStatus();
    }
    Preferences? ReadPreferences()
    {
        var (ok, keys, error) = ValidateHotkeys(ToggleKey.Text, CaptureKey.Text, ItemKey.Text, PassKey.Text, PriceKey.Text);
        if (!ok)
        {
            UpdateHotkeyStatus();
            Warn(error);
            return null;
        }
        return profile.Prefs with
        {
            Research = Live.IsChecked == true,
            SaveChats = SaveHistory.IsChecked == true,
            Style = StyleChoice.SelectedValue as string ?? "Friendly coach",
            Length = DetailChoice.SelectedValue as string ?? "Balanced",
            League = League.Text.Trim(),
            Opacity = Alpha.Value,
            Compact = Small.IsChecked == true,
            Floating = Float.IsChecked == true,
            Toggle = keys[0],
            Capture = keys[1],
            Analyze = keys[2],
            Pass = keys[3],
            Price = keys[4],
            Favorites = [.. starred],
            ShareTools = ShareTools.IsChecked == true,
            WhisperToast = WhisperToast.IsChecked == true,
            WhisperSound = WhisperSound.IsChecked == true,
            MiniTimer = MiniTimer.IsChecked == true,
            UpdateOnStartup = UpdateOnStartup.IsChecked == true,
            SaveSessionHistory = SaveSessionHistory.IsChecked == true,
            SaveTradeHistory = SaveTradeHistory.IsChecked == true,
            SaveItemEvaluations = SaveItemEvaluations.IsChecked == true,
            SaveSessionNotes = SaveSessionNotes.IsChecked == true,
            HistoryRetentionSessions = HistoryRetention.SelectedValue is int keep ? ClampRetention(keep) : ClampRetention(profile.Prefs.HistoryRetentionSessions),
            ReplyBusy = string.IsNullOrWhiteSpace(ReplyBusy.Text) ? "One moment, finishing a map!" : ReplyBusy.Text.Trim(),
            ReplyThanks = string.IsNullOrWhiteSpace(ReplyThanks.Text) ? "Thanks for the trade, gl!" : ReplyThanks.Text.Trim()
        };
    }

    string BusyReplyText() => string.IsNullOrWhiteSpace(profile.Prefs.ReplyBusy) ? "One moment, finishing a map!" : profile.Prefs.ReplyBusy.Trim();
    string ThanksReplyText() => string.IsNullOrWhiteSpace(profile.Prefs.ReplyThanks) ? "Thanks for the trade, gl!" : profile.Prefs.ReplyThanks.Trim();

    public static Point SnapToMonitorEdge(double left, double top, double width, double height, IEnumerable<Rect> monitors, Rect fallback, double threshold = 18)
    {
        var rect = new Rect(left, top, Math.Max(1, width), Math.Max(1, height));
        Rect target = fallback;
        double bestArea = -1;
        foreach (var m in monitors)
        {
            var inter = Rect.Intersect(rect, m);
            double area = inter.IsEmpty ? 0 : inter.Width * inter.Height;
            if (area > bestArea) { bestArea = area; target = m; }
        }
        double x = left, y = top;
        if (Math.Abs(left - target.Left) <= threshold) x = target.Left;
        else if (Math.Abs((left + width) - target.Right) <= threshold) x = target.Right - width;
        if (Math.Abs(top - target.Top) <= threshold) y = target.Top;
        else if (Math.Abs((top + height) - target.Bottom) <= threshold) y = target.Bottom - height;
        return new Point(x, y);
    }
}
public interface IStartupRegistration
{
    bool IsEnabled();
    void SetEnabled(bool enabled);
}
public sealed class NoopStartupRegistration : IStartupRegistration
{
    public bool IsEnabled() => false;
    public void SetEnabled(bool enabled) { }
}
public sealed class WindowsStartupRegistration : IStartupRegistration
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ValueName = "EmberPoE2";

    static bool IsCheckProcess() =>
        string.Equals(System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name, "Check", StringComparison.OrdinalIgnoreCase);

    public bool IsEnabled()
    {
        if (IsCheckProcess()) return false;
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, writable: false);
        return key?.GetValue(ValueName) is string s && !string.IsNullOrWhiteSpace(s);
    }

    public void SetEnabled(bool enabled)
    {
        if (IsCheckProcess()) return;
        using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
        if (key == null) return;
        if (enabled)
        {
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exe))
                key.SetValue(ValueName, $"\"{exe}\"");
        }
        else
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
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

