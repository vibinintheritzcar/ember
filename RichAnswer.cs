using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Diagnostics;
using Markdig;
using HtmlAgilityPack;
using System.Text.RegularExpressions;
namespace Ember;

public static class RichAnswer
{
    static readonly MarkdownPipeline Format = new MarkdownPipelineBuilder().UsePipeTables().DisableHtml().Build();
    static Brush Gold => Brushes.BurlyWood;
    public static bool Safe(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "https" && u.IsDefaultPort && u.UserInfo == "" &&
        u.Host is "www.poe2wiki.net" or "poe2db.tw" or "poe.ninja" or "pathofexile2.com" or "www.pathofexile.com";
    public static Hyperlink Link(string label, string url)
    {
        var link = new Hyperlink(new Run(label)) { Foreground = Gold, ToolTip = url };
        link.Click += (_, _) => { if (Safe(url)) try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { link.ToolTip = "Unable to open browser"; } };
        return link;
    }
    public static StackPanel Render(Exchange turn)
    {
        var root = new StackPanel();
        var doc = new HtmlDocument();
        doc.LoadHtml(Markdown.ToHtml(turn.Answer, Format));
        var names = turn.Sources.Select(s => s.Title.Split(" · ").Last()).Append(turn.Item).Where(s => s.Length > 3 && s.Length < 100).Distinct().ToList();
        var pattern = new Regex(@"(\[\d{1,2}\]|\b[A-Z][a-z]+ Orb\b" + string.Concat(names.Select(n => "|" + Regex.Escape(n))) + ")");
        TextBlock Text(HtmlNode node)
        {
            var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 5), LineHeight = 21, FontSize = 14 };
            void Inline(HtmlNode part, InlineCollection dest)
            {
                if (part.Name == "#text")
                {
                    foreach (var piece in pattern.Split(HtmlEntity.DeEntitize(part.InnerText).Replace('\n', ' ')))
                    {
                        if (piece.Length == 0) continue;
                        if (piece.StartsWith('[') && piece.EndsWith(']') && int.TryParse(piece[1..^1], out int i) && i > 0 && i <= turn.Sources.Count) dest.Add(Link(piece, turn.Sources[i - 1].Url));
                        else dest.Add(new Run(piece) { Foreground = pattern.IsMatch(piece) ? Gold : Brushes.WhiteSmoke });
                    }
                    return;
                }
                if (part.Name == "br") { dest.Add(new LineBreak()); return; }
                Span span = part.Name switch { "strong" => new Bold(), "em" => new Italic(), "code" => new Span { Foreground = Gold, FontFamily = new FontFamily("Consolas") }, _ => new Span() };
                if (part.Name is "code" or "strong") { span.Inlines.Add(new Run(HtmlEntity.DeEntitize(part.InnerText))); span.Foreground = Gold; }
                else foreach (var child in part.ChildNodes) Inline(child, span.Inlines);
                dest.Add(span);
            }
            foreach (var part in node.ChildNodes) Inline(part, tb.Inlines);
            return tb;
        }
        foreach (var node in doc.DocumentNode.ChildNodes.Where(n => n.NodeType == HtmlNodeType.Element))
        {
            if (node.Name == "table")
            {
                var grid = new Grid();
                foreach (var row in node.Descendants("tr"))
                {
                    int r = grid.RowDefinitions.Count, c = 0;
                    grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    foreach (var cell in row.ChildNodes.Where(n => n.Name is "th" or "td"))
                    {
                        if (c == grid.ColumnDefinitions.Count) grid.ColumnDefinitions.Add(new ColumnDefinition { MinWidth = 96 });
                        var label = Text(cell); label.FontSize = 13; label.LineHeight = 18;
                        if (cell.Name == "th") { label.FontWeight = FontWeights.Bold; label.Foreground = Gold; }
                        var border = new Border { Padding = new Thickness(7, 2, 7, 2), Child = label, Background = new SolidColorBrush(r % 2 == 0 ? Color.FromRgb(38, 42, 48) : Color.FromRgb(28, 33, 39)) };
                        Grid.SetRow(border, r); Grid.SetColumn(border, c++); grid.Children.Add(border);
                    }
                }
                root.Children.Add(new ScrollViewer { Content = grid, HorizontalScrollBarVisibility = grid.ColumnDefinitions.Count > 3 ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled });
            }
            else if (node.Name is "ul" or "ol")
            {
                int i = 1;
                foreach (var li in node.Elements("li"))
                {
                    var line = Text(li);
                    if (line.Inlines.FirstInline != null) line.Inlines.InsertBefore(line.Inlines.FirstInline, new Run(node.Name == "ul" ? "•  " : $"{i++}.  ") { Foreground = Gold });
                    root.Children.Add(line);
                }
            }
            else
            {
                var block = Text(node);
                if (node.Name.StartsWith("h")) { block.FontWeight = FontWeights.SemiBold; block.FontSize = 16; block.Margin = new Thickness(0, 9, 0, 5); }
                root.Children.Add(block);
            }
        }
        for (int i = 0; i < turn.Sources.Count; i++)
        {
            var src = turn.Sources[i];
            var label = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), FontSize = 12 };
            label.Inlines.Add(Link($"[{i + 1}] {src.Title}", src.Url)); root.Children.Add(label);
        }
        var usage = new TextBlock { Text = turn.Usage.Label, Foreground = Brushes.LightSlateGray, FontSize = 12, Margin = new Thickness(0, 8, 0, 0), ToolTip = turn.Model };
        root.Children.Add(usage);
        var menu = new ContextMenu();
        var copy = new MenuItem { Header = "Copy answer" };
        copy.Click += (_, _) => { try { Clipboard.SetText(turn.Answer); } catch { } };
        menu.Items.Add(copy); root.ContextMenu = menu;
        return root;
    }
}
