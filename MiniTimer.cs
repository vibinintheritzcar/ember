using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Ember.Views;

namespace Ember;

/// Non-activating always-on-top mini-timer pill shown while the main overlay is hidden.
public partial class MainWindow
{
    internal Window? miniTimer;
    MiniTimerView? miniTimerView;
    readonly DispatcherTimer miniTimerTick = new() { Interval = TimeSpan.FromSeconds(1) };
    bool miniTimerTickHooked;
    Point? miniTimerDragStart;

    internal static (string timer, bool inMap, string mapsRate, string exRate) FormatMiniTimer(GameLog log, SessionPace pace, DateTime now) =>
        FormatMiniTimerSince(log, pace, now, null);

    internal static (string timer, bool inMap, string mapsRate, string exRate) FormatMiniTimerSince(GameLog log, SessionPace pace, DateTime now, DateTime? since)
    {
        string timer;
        bool inMap;
        if (log.AreaEntered != default && !log.InTown && log.Area != "")
        {
            var start = since is DateTime cutoff && log.AreaEntered < cutoff ? cutoff : log.AreaEntered;
            var elapsed = now > start ? now - start : TimeSpan.Zero;
            timer = elapsed.TotalHours >= 1
                ? $"{(int)elapsed.TotalHours}:{elapsed.Minutes:00}:{elapsed.Seconds:00}"
                : $"{(int)elapsed.TotalMinutes:00}:{elapsed.Seconds:00}";
            inMap = true;
        }
        else if (log.InTown && log.Area != "")
        {
            timer = "Town";
            inMap = false;
        }
        else
        {
            timer = "00:00";
            inMap = false;
        }

        string mapsRate = $"{pace.MapsPerHour.ToString("0.0", CultureInfo.InvariantCulture)} maps/hr";
        string exRate = $"{pace.ExaltedPerHour.ToString("0.#", CultureInfo.InvariantCulture)} ex/hr";
        return (timer, inMap, mapsRate, exRate);
    }

    internal void ShowMiniTimer()
    {
        if (!profile.Prefs.MiniTimer || exiting) return;

        if (miniTimer == null)
        {
            miniTimerView = new MiniTimerView();
            miniTimer = new Window
            {
                Content = miniTimerView,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Topmost = true,
                ShowActivated = false,
                ShowInTaskbar = false,
                ResizeMode = ResizeMode.NoResize,
                SizeToContent = SizeToContent.WidthAndHeight,
                Background = Brushes.Transparent,
                Title = "Ember mini timer"
            };
            miniTimer.SourceInitialized += (_, _) =>
            {
                var hwnd = new WindowInteropHelper(miniTimer).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    int style = GetWindowLongW(hwnd, -20);
                    SetWindowLongW(hwnd, -20, style | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
                }
            };

            miniTimerView.PillRestore.Click += (_, _) => RestoreOverlay();
            miniTimerView.PillRoot.PreviewMouseLeftButtonDown += (_, e) =>
            {
                if (IsInsideElement(e.OriginalSource as DependencyObject, miniTimerView.PillRestore))
                {
                    miniTimerDragStart = null;
                    return;
                }
                miniTimerDragStart = e.GetPosition(miniTimer);
            };
            miniTimerView.PillRoot.PreviewMouseMove += (_, e) =>
            {
                if (e.LeftButton != MouseButtonState.Pressed || miniTimerDragStart is not Point start) return;
                if ((start - e.GetPosition(miniTimer)).Length <= 6) return;
                miniTimerDragStart = null;
                if (IsInsideElement(e.OriginalSource as DependencyObject, miniTimerView.PillRestore)) return;
                miniTimerView.PillRoot.ReleaseMouseCapture();
                try { miniTimer.DragMove(); } catch { }
                var snapped = SnapToMonitorEdge(miniTimer.Left, miniTimer.Top, Math.Max(miniTimer.ActualWidth, 210), Math.Max(miniTimer.ActualHeight, 32), AllWorkAreas(), SystemParameters.WorkArea);
                miniTimer.Left = snapped.X; miniTimer.Top = snapped.Y;
                PersistMiniTimerBounds();
            };
            miniTimerView.PillRoot.PreviewMouseLeftButtonUp += (_, _) => miniTimerDragStart = null;

            miniTimer.Closing += (_, e) =>
            {
                if (!exiting)
                {
                    e.Cancel = true;
                    HideMiniTimer();
                }
            };
            miniTimer.Closed += (_, _) =>
            {
                miniTimerTick.Stop();
                miniTimer = null;
                miniTimerView = null;
            };
            if (!miniTimerTickHooked)
            {
                miniTimerTickHooked = true;
                miniTimerTick.Tick += (_, _) =>
                {
                    if (miniTimer?.IsVisible == true) UpdateMiniTimer();
                    else miniTimerTick.Stop();
                };
            }
        }

        UpdateMiniTimer();

        var primary = SystemParameters.WorkArea;
        var areas = AllWorkAreas();
        miniTimer.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double pillW = Math.Max(miniTimer.ActualWidth > 0 ? miniTimer.ActualWidth : miniTimer.DesiredSize.Width, 210);
        double pillH = Math.Max(miniTimer.ActualHeight > 0 ? miniTimer.ActualHeight : miniTimer.DesiredSize.Height, 32);

        var p = profile.Prefs;
        double l, t;
        if (p.MiniTimerLeft is double ml && double.IsFinite(ml) && p.MiniTimerTop is double mt && double.IsFinite(mt))
        {
            l = ml;
            t = mt;
        }
        else
        {
            var work = primary;
            if (Left > -3000 && areas.Length > 0)
            {
                double panelW = ActualWidth > 0 ? ActualWidth : Width;
                double panelH = ActualHeight > 0 ? ActualHeight : Height;
                var currentRect = new Rect(Left, Top, panelW, panelH);
                var best = areas.OrderByDescending(a => { var hit = Rect.Intersect(a, currentRect); return hit.IsEmpty ? 0 : hit.Width * hit.Height; }).FirstOrDefault();
                if (!best.IsEmpty && best.IntersectsWith(currentRect)) work = best;
            }
            l = work.Left + Math.Max(16, Math.Round((work.Width - pillW) / 2));
            t = work.Top + 12;
        }
        var clamped = ClampWindowBounds(l, t, pillW, pillH, pillW, pillH, areas, primary);
        miniTimer.Left = clamped.Left;
        miniTimer.Top = clamped.Top;

        if (!miniTimer.IsVisible) miniTimer.Show();
        miniTimerTick.Start();
    }

    internal void HideMiniTimer()
    {
        miniTimerTick.Stop();
        miniTimer?.Hide();
    }

    internal void UpdateMiniTimer()
    {
        if (miniTimerView == null) return;
        if (soldWhispers.Count > 0 && game.Whispers.Any(w => w.Incoming && soldWhispers.Contains(w.Id) && !IsExaltedCurrency(w.Currency)))
            MaybeEnsureWhisperRates();
        var pace = GameLog.SummarizeSession(game, soldWhispers, whisperCurrencyRates, since: sessionResetAt);
        var (timer, inMap, mapsRate, exRate) = FormatMiniTimerSince(game, pace, DateTime.Now, sessionResetAt);
        miniTimerView.PillMapTimer.Text = timer;
        miniTimerView.PillMapsPerHour.Text = mapsRate;
        miniTimerView.PillExPerHour.Text = exRate;
        miniTimerView.PillStatusDot.Fill = inMap ? Palette.Gain : Palette.Amber;
        miniTimerView.PillStatusDot.ToolTip = inMap
            ? $"In map: {game.Area}"
            : (game.InTown && game.Area != "" ? $"In town: {game.Area}" : "Idle / waiting for area");
    }

    void PersistMiniTimerBounds()
    {
        if (miniTimer == null || !PersistBounds || !ShowInTaskbar || miniTimer.Left <= -3000) return;
        try
        {
            var next = profile with
            {
                Options = profile.Prefs with
                {
                    MiniTimerLeft = miniTimer.Left,
                    MiniTimerTop = miniTimer.Top
                }
            };
            next.Save();
            profile = next;
        }
        catch { }
    }

    static bool IsInsideElement(DependencyObject? source, DependencyObject ancestor)
    {
        while (source != null)
        {
            if (ReferenceEquals(source, ancestor)) return true;
            source = source is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(source)
                : LogicalTreeHelper.GetParent(source);
        }
        return false;
    }
}
