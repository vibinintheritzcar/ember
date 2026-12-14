using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
namespace Ember;

/// First-run interactive guided tour: links Client.txt, sets up character profile, saves Mobalytics/Maxroll build link, and introduces key controls.
public partial class MainWindow
{
    int tourStep;
    string tourLog = "";

    void StartTour()
    {
        HotkeySheet.Visibility = Visibility.Collapsed;
        tourStep = 0;
        tourLog = string.IsNullOrWhiteSpace(profile.Log) ? Context.Locate() : profile.Log;
        TourCharName.Text = profile.Pinned != "" ? profile.Pinned : active;
        var current = Current;
        TourGuideUrl.Text = current.GuideUrl;
        TourGoals.Text = current.Goals;
        TourSheet.Visibility = Visibility.Visible;
        DrawTourStep();
    }

    void DrawTourStep()
    {
        TourStepLabel.Text = $"Step {tourStep + 1} of 4";
        TourDots.Children.Clear();
        for (int i = 0; i < 4; i++)
            TourDots.Children.Add(new Border { Background = i <= tourStep ? Palette.Amber : Palette.Seam, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(i == 0 ? 0 : 3, 0, i == 3 ? 0 : 3, 0) });

        TourStep1.Visibility = Shown(tourStep == 0);
        TourStep2.Visibility = Shown(tourStep == 1);
        TourStep3.Visibility = Shown(tourStep == 2);
        TourStep4.Visibility = Shown(tourStep == 3);
        TourBack.Visibility = Shown(tourStep > 0);
        TourNext.Content = tourStep == 3 ? "Finish" : "Next";

        switch (tourStep)
        {
            case 0:
                TourTitle.Text = "Welcome to Ember";
                TourBody.Text = "Ember reads Path of Exile 2's Client.txt log (read-only—never touches game memory or acts in game). The header orb turns green when PoE 2 is open, orange when waiting, and red if the log path needs fixing.";
                bool found = !string.IsNullOrWhiteSpace(tourLog) && File.Exists(tourLog);
                TourLogStatus.Text = found ? "Path of Exile 2 log detected" : "Client.txt not found automatically";
                TourLogStatus.Foreground = found ? Palette.Gain : Palette.Amber;
                TourLogPath.Text = found ? tourLog : "Click Browse and select Path of Exile 2\\logs\\Client.txt";
                break;
            case 1:
                TourTitle.Text = "Link your character";
                TourBody.Text = "Ember automatically detects your character class and level whenever you level up in game. You can also enter your character name now to pin your profile right away.";
                break;
            case 2:
                TourTitle.Text = "Follow a build guide";
                TourBody.Text = "Following a Mobalytics, Maxroll, or PoE 2 build? Paste the link below along with any goals. It saves directly to My build (Ctrl+6) with a one-click Open button, and Ember's AI can reference it when you ask for gear advice.";
                break;
            case 3:
                TourTitle.Text = "Ready to play";
                TourBody.Text = "Every overlay tool works offline and without an API key. Add an OpenRouter key in Settings (Ctrl+7) anytime if you also want AI chat. Journal (Ctrl+8) keeps your local session, trade and progress history on this PC. You can replay this tour anytime from the ? button.";
                TourKeySummary.Children.Clear();
                var p = profile.Prefs;
                var tips = new (string key, string text)[]
                {
                    ($"Alt+{p.Price}", "Instant live price check card beside your cursor"),
                    ($"Alt+{p.Analyze}", "Compare gear, grade uniques, or check Waystone warnings"),
                    ($"Alt+{p.Capture}", "Auto-capture PoE 2 window into Chat or Workbench"),
                    ("Ctrl+5", "Campaign guide (Acts 1–6), Atlas bosses, & trade whispers"),
                    ("Ctrl+8", "Journal session, trade and progress history"),
                };
                foreach (var (k, t) in tips)
                {
                    var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                    var badge = new Border { Background = Palette.Field, BorderBrush = Palette.Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                    badge.Child = Theme.Sized(new TextBlock { Text = k, FontWeight = FontWeights.SemiBold, Foreground = Palette.Amber }, "SmallSize");
                    DockPanel.SetDock(badge, Dock.Right); row.Children.Add(badge);
                    row.Children.Add(Theme.Sized(new TextBlock { Text = t, Foreground = Palette.Text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center }, "SmallSize"));
                    TourKeySummary.Children.Add(row);
                }
                break;
        }
    }

    void TourBrowse(object s, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "PoE 2 client log|Client.txt" };
        if (dialog.ShowDialog(this) == true) { tourLog = dialog.FileName; DrawTourStep(); }
    }

    void TourAdvance(object s, RoutedEventArgs e)
    {
        if (tourStep < 3) { tourStep++; DrawTourStep(); return; }
        CompleteTour(applyInputs: true);
    }

    void TourPrevious(object s, RoutedEventArgs e)
    {
        if (tourStep > 0) { tourStep--; DrawTourStep(); }
    }

    void TourDismiss(object s, RoutedEventArgs e) => CompleteTour(applyInputs: false);

    void CompleteTour(bool applyInputs)
    {
        var next = profile with { Options = profile.Prefs with { Onboarded = true } };
        if (applyInputs)
        {
            if (!string.IsNullOrWhiteSpace(tourLog)) next = next with { Log = tourLog.Trim() };
            var charName = TourCharName.Text.Trim();
            var guide = TourGuideUrl.Text.Trim();
            var goals = TourGoals.Text.Trim();
            if (charName != "") next = next with { Pinned = charName };
            if (charName != "" || guide != "" || goals != "")
            {
                var key = charName != "" ? charName : (next.Pinned != "" ? next.Pinned : active);
                var builds = next.Builds == null ? new Dictionary<string, BuildData>() : new Dictionary<string, BuildData>(next.Builds);
                var existing = builds.GetValueOrDefault(key) ?? new BuildData();
                builds[key] = existing with
                {
                    GuideUrl = guide != "" ? guide : existing.GuideUrl,
                    Goals = goals != "" ? goals : existing.Goals
                };
                next = next with { Builds = builds, Build = "" };
            }
        }
        profile = next;
        try { profile.Save(); } catch { }
        TourSheet.Visibility = Visibility.Collapsed;
        Refresh();
        Input.Focus();
    }
}
