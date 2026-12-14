using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Ember;

/// Obsidian Ember design tokens: sleek neutral obsidian surfaces, warm ember accent, emerald gains, coral warnings.
public static class Palette
{
    static SolidColorBrush B(uint rgb) { var b = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)); b.Freeze(); return b; }
    // Surfaces
    public static readonly SolidColorBrush Rail = B(0x0B0D10);
    public static readonly SolidColorBrush Ground = B(0x0F1216);
    public static readonly SolidColorBrush Raised = B(0x161B22);
    public static readonly SolidColorBrush Hover = B(0x1E2530);
    public static readonly SolidColorBrush Field = B(0x12161C);
    public static readonly SolidColorBrush Seam = B(0x1F2630);
    public static readonly SolidColorBrush Edge = B(0x2B3442);
    // Typography
    public static readonly SolidColorBrush Text = B(0xF2F4F8);
    public static readonly SolidColorBrush Muted = B(0x96A0B0);
    public static readonly SolidColorBrush Faint = B(0x636E7E);
    // Card aliases (unified dark surface, zero clashing light blocks)
    public static readonly SolidColorBrush Paper = B(0x161B22);
    public static readonly SolidColorBrush Ink = B(0xF2F4F8);
    public static readonly SolidColorBrush InkSoft = B(0x96A0B0);
    public static readonly SolidColorBrush InkRule = B(0x232B36);
    // Accents & semantic signals
    public static readonly SolidColorBrush Amber = B(0xE88B38);
    public static readonly SolidColorBrush AmberTint = B(0x281D13);
    public static readonly SolidColorBrush Gain = B(0x4CC38A);
    public static readonly SolidColorBrush Oxblood = B(0xF06A6A);
    public static readonly SolidColorBrush Warn = B(0xF06A6A);
    public static readonly SolidColorBrush WarnTint = B(0x261518);
    public static readonly SolidColorBrush RarityMagic = B(0x6E9BF2);
    public static readonly SolidColorBrush RarityRare = B(0xE6C46A);
    public static readonly SolidColorBrush RarityUnique = B(0xD97C3A);
    public static readonly SolidColorBrush RarityCurrency = B(0xB8A88A);
    public static readonly SolidColorBrush Clear = Brushes.Transparent;
    public static SolidColorBrush Rarity(string rarity) => rarity switch
    {
        "Magic" => RarityMagic,
        "Rare" => RarityRare,
        "Unique" => RarityUnique,
        "Currency" or "Stackable Currency" => RarityCurrency,
        _ => Text
    };

    static readonly Uri Base = new("pack://application:,,,/Ember;component/");
    public static readonly FontFamily Body = new(Base, "./Fonts/#Barlow");
    public static readonly FontFamily Label = new(Base, "./Fonts/#Barlow Condensed");
}

/// Line icons drawn on a 24-unit grid in one stroke weight (outlines after Lucide, ISC licence).
public class Icon : Viewbox
{
    public static readonly Dictionary<string, string> Paths = new()
    {
        ["chat"] = "M21,15 A2,2 0 0 1 19,17 L7,17 L3,21 L3,5 A2,2 0 0 1 5,3 L19,3 A2,2 0 0 1 21,5 Z",
        ["tools"] = "M14.7,6.3 A1,1 0 0 0 14.7,7.7 L16.3,9.3 A1,1 0 0 0 17.7,9.3 L21.47,5.53 A6,6 0 0 1 13.53,13.47 L6.62,20.38 A2.12,2.12 0 0 1 3.62,17.38 L10.53,10.47 A6,6 0 0 1 18.47,2.53 L14.71,6.29 Z",
        ["stash"] = "M3,3 L21,3 A1,1 0 0 1 22,4 L22,7 A1,1 0 0 1 21,8 L3,8 A1,1 0 0 1 2,7 L2,4 A1,1 0 0 1 3,3 Z M4,8 L4,19 A2,2 0 0 0 6,21 L18,21 A2,2 0 0 0 20,19 L20,8 M10,12 L14,12",
        ["history"] = "M3,12 A9,9 0 1 0 12,3 A9.75,9.75 0 0 0 5.26,5.74 L3,8 M3,3 L3,8 L8,8 M12,7 L12,12 L16,14",
        ["context"] = "M20,10 C20,14.99 14.46,20.19 12.6,21.8 A1,1 0 0 1 11.4,21.8 C9.54,20.19 4,14.99 4,10 A8,8 0 0 1 20,10 Z M15,10 A3,3 0 1 1 9,10 A3,3 0 1 1 15,10 Z",
        ["build"] = "M19,21 L19,19 A4,4 0 0 0 15,15 L9,15 A4,4 0 0 0 5,19 L5,21 M16,7 A4,4 0 1 1 8,7 A4,4 0 1 1 16,7 Z",
        ["settings"] = "M12.22,2 L11.78,2 A2,2 0 0 0 9.78,4 L9.78,4.18 A2,2 0 0 1 8.78,5.91 L8.35,6.16 A2,2 0 0 1 6.35,6.16 L6.2,6.08 A2,2 0 0 0 3.47,6.81 L3.25,7.19 A2,2 0 0 0 3.98,9.92 L4.13,10.02 A2,2 0 0 1 5.13,11.74 L5.13,12.25 A2,2 0 0 1 4.13,13.99 L3.98,14.08 A2,2 0 0 0 3.25,16.81 L3.47,17.19 A2,2 0 0 0 6.2,17.92 L6.35,17.84 A2,2 0 0 1 8.35,17.84 L8.78,18.09 A2,2 0 0 1 9.78,19.82 L9.78,20 A2,2 0 0 0 11.78,22 L12.22,22 A2,2 0 0 0 14.22,20 L14.22,19.82 A2,2 0 0 1 15.22,18.09 L15.65,17.84 A2,2 0 0 1 17.65,17.84 L17.8,17.92 A2,2 0 0 0 20.53,17.19 L20.75,16.8 A2,2 0 0 0 20.02,14.07 L19.87,13.99 A2,2 0 0 1 18.87,12.25 L18.87,11.75 A2,2 0 0 1 19.87,10.01 L20.02,9.92 A2,2 0 0 0 20.75,7.19 L20.53,6.81 A2,2 0 0 0 17.8,6.08 L17.65,6.16 A2,2 0 0 1 15.65,6.16 L15.22,5.91 A2,2 0 0 1 14.22,4.18 L14.22,4 A2,2 0 0 0 12.22,2 Z M15,12 A3,3 0 1 1 9,12 A3,3 0 1 1 15,12 Z",
        ["journal"] = "M2,3 L8,3 A4,4 0 0 1 12,7 L12,21 A3,3 0 0 0 9,18 L2,18 Z M22,3 L16,3 A4,4 0 0 0 12,7 L12,21 A3,3 0 0 1 15,18 L22,18 Z",
        ["plus"] = "M5,12 L19,12 M12,5 L12,19",
        ["minus"] = "M5,12 L19,12",
        ["close"] = "M18,6 L6,18 M6,6 L18,18",
        ["send"] = "M5,12 L12,5 L19,12 M12,19 L12,5",
        ["stop"] = "M7,6 L17,6 A1,1 0 0 1 18,7 L18,17 A1,1 0 0 1 17,18 L7,18 A1,1 0 0 1 6,17 L6,7 A1,1 0 0 1 7,6 Z",
        ["item"] = "M12.59,2.59 A2,2 0 0 0 11.17,2 L4,2 A2,2 0 0 0 2,4 L2,11.17 A2,2 0 0 0 2.59,12.59 L11.29,21.29 A2.43,2.43 0 0 0 14.71,21.29 L21.29,14.71 A2.43,2.43 0 0 0 21.29,11.29 Z M8,7.5 A0.5,0.5 0 1 1 7,7.5 A0.5,0.5 0 1 1 8,7.5 Z",
        ["image"] = "M5,3 L19,3 A2,2 0 0 1 21,5 L21,19 A2,2 0 0 1 19,21 L5,21 A2,2 0 0 1 3,19 L3,5 A2,2 0 0 1 5,3 Z M11,9 A2,2 0 1 1 7,9 A2,2 0 1 1 11,9 Z M21,15 L17.91,11.91 A2,2 0 0 0 15.09,11.91 L6,21",
        ["search"] = "M19,11 A8,8 0 1 1 3,11 A8,8 0 1 1 19,11 Z M21,21 L16.65,16.65",
        ["external"] = "M15,3 L21,3 L21,9 M10,14 L21,3 M18,13 L18,19 A2,2 0 0 1 16,21 L5,21 A2,2 0 0 1 3,19 L3,8 A2,2 0 0 1 5,6 L11,6",
        ["alert"] = "M10.29,3.86 L1.82,18 A2,2 0 0 0 3.53,21 L20.47,21 A2,2 0 0 0 22.18,18 L13.71,3.86 A2,2 0 0 0 10.29,3.86 Z M12,9 L12,13 M12,17 L12.01,17",
        ["up"] = "M12,5 L20,18 L4,18 Z",
        ["down"] = "M12,19 L20,6 L4,6 Z",
        ["trash"] = "M3,6 L21,6 M19,6 L19,20 A2,2 0 0 1 17,22 L7,22 A2,2 0 0 1 5,20 L5,6 M8,6 L8,4 A2,2 0 0 1 10,2 L14,2 A2,2 0 0 1 16,4 L16,6",
        ["help"] = "M12,22 A10,10 0 1 1 12,2 A10,10 0 1 1 12,22 Z M9.09,9 A3,3 0 0 1 14.92,10 C14.92,12 12,13 12,13 M12,17 L12.01,17",
    };
    static readonly Dictionary<string, Geometry> Cache = [];
    public static Geometry Shape(string kind)
    {
        if (!Cache.TryGetValue(kind, out var g)) { g = Geometry.Parse(Paths[kind]); g.Freeze(); Cache[kind] = g; }
        return g;
    }
    public Icon() { Width = Height = 17; Stretch = Stretch.Uniform; SnapsToDevicePixels = true; }
    public Icon(string kind, double size = 17) : this() { Kind = kind; Width = Height = size; }
    string kind = "";
    public string Kind
    {
        get => kind;
        set
        {
            kind = value;
            var path = new Path { Data = Shape(value), StrokeThickness = 1.75, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            path.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new Binding("(TextElement.Foreground)") { RelativeSource = new RelativeSource(RelativeSourceMode.Self) });
            Child = new Canvas { Width = 24, Height = 24, Children = { path } };
        }
    }
}

public static class Theme
{
    public static void Install()
    {
        var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var uri = new Uri("pack://application:,,,/Ember;component/Theme/Theme.xaml");
        if (app.Resources.MergedDictionaries.Any(d => d.Source == uri)) return;
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = uri });
    }
    public static string Stamp(DateTime at) => at.ToString("MMM d, h:mm tt", System.Globalization.CultureInfo.CurrentCulture);
    public static string Ago(DateTime at)
    {
        var span = DateTime.Now - at;
        return span.TotalSeconds < 60 ? "just now" : span.TotalMinutes < 60 ? $"{(int)span.TotalMinutes} min ago" : span.TotalHours < 24 ? $"{(int)span.TotalHours} h ago" : Stamp(at);
    }
    public static T Sized<T>(T element, string key) where T : FrameworkElement { element.SetResourceReference(TextBlock.FontSizeProperty, key); return element; }
    public static Canvas Sparkline(double?[]? values, bool down, bool onPaper = false, double width = 46, double height = 16)
    {
        var canvas = new Canvas { Width = width, Height = height, VerticalAlignment = VerticalAlignment.Center, SnapsToDevicePixels = true };
        var stroke = down ? Palette.Warn : Palette.Gain;
        var valid = values == null ? [] : values.Select((v, i) => (v, i)).Where(x => x.v.HasValue).Select(x => (v: x.v!.Value, x.i)).ToList();
        if (valid.Count < 2)
        {
            canvas.Children.Add(new Line { X1 = 2, X2 = width - 2, Y1 = height / 2, Y2 = height / 2, Stroke = Palette.Edge, StrokeThickness = 1, StrokeDashArray = [2, 2] });
            return canvas;
        }
        double min = valid.Min(x => x.v), max = valid.Max(x => x.v), span = max - min;
        int first = valid[0].i, last = valid[^1].i, xSpan = Math.Max(1, last - first);
        var pts = new PointCollection();
        foreach (var (v, i) in valid)
        {
            double x = 2 + (i - first) / (double)xSpan * (width - 4);
            double y = span < 1e-6 ? height / 2 : height - 2 - (v - min) / span * (height - 4);
            pts.Add(new Point(x, y));
        }
        canvas.Children.Add(new Polyline { Points = pts, Stroke = stroke, StrokeThickness = 1.6, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        return canvas;
    }
    public static StackPanel Trend(decimal change, bool onPaper = false)
    {
        bool down = change < 0;
        bool flat = Math.Abs(change) < 0.05m;
        var color = flat ? Palette.Faint : down ? Palette.Warn : Palette.Gain;
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        if (!flat)
        {
            var arrow = new Icon(down ? "down" : "up", 9) { Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Documents.TextElement.SetForeground(arrow, color);
            panel.Children.Add(arrow);
        }
        var text = Sized(new TextBlock { Text = flat ? "0%" : $"{change:+0.#;-0.#;0}%", Foreground = color, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right }, "SmallSize");
        System.Windows.Documents.Typography.SetNumeralAlignment(text, FontNumeralAlignment.Tabular);
        panel.Children.Add(text);
        return panel;
    }
    public static void Density(bool compact)
    {
        var r = Application.Current.Resources;
        r["BodySize"] = compact ? 13.0 : 14.0;
        r["SmallSize"] = compact ? 11.5 : 12.0;
        r["HeadSize"] = compact ? 17.0 : 19.0;
        r["VerdictSize"] = compact ? 16.0 : 18.0;
        r["SectionSize"] = compact ? 13.5 : 14.5;
        r["CellSize"] = compact ? 12.0 : 13.0;
        r["CardWidth"] = compact ? 268.0 : 304.0;
        r["FigureSize"] = compact ? 28.0 : 36.0;
        r["RailSize"] = compact ? 42.0 : 50.0;
        r["PanelPad"] = compact ? new Thickness(12, 10, 12, 10) : new Thickness(18, 14, 18, 16);
        r["LabelPad"] = compact ? new Thickness(12, 10, 12, 10) : new Thickness(14, 12, 14, 12);
        r["RoomyVis"] = compact ? Visibility.Collapsed : Visibility.Visible;
    }
}
