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
    public static bool Safe(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "https" && u.IsDefaultPort && u.UserInfo == "" &&
        u.Host is "www.poe2wiki.net" or "poe2db.tw" or "poe.ninja" or "pathofexile2.com" or "www.pathofexile.com";
    public static Hyperlink Link(string label, string url)
    {
        var link = new Hyperlink(new Run(label)) { Foreground = Palette.Muted, ToolTip = url };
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
            var tb = Theme.Sized(new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 5), LineHeight = 21 }, "BodySize");
            void Inline(HtmlNode part, InlineCollection dest)
            {
                if (part.Name == "#text")
                {
                    foreach (var piece in pattern.Split(HtmlEntity.DeEntitize(part.InnerText).Replace('\n', ' ')))
                    {
                        if (piece.Length == 0) continue;
                        if (piece.StartsWith('[') && piece.EndsWith(']') && int.TryParse(piece[1..^1], out int i) && i > 0 && i <= turn.Sources.Count) dest.Add(Link(piece, turn.Sources[i - 1].Url));
                        else dest.Add(new Run(piece) { Foreground = Palette.Text, FontWeight = pattern.IsMatch(piece) ? FontWeights.SemiBold : FontWeights.Normal });
                    }
                    return;
                }
                if (part.Name == "br") { dest.Add(new LineBreak()); return; }
                Span span = part.Name switch { "strong" => new Bold(), "em" => new Italic(), "code" => new Span { Background = Palette.Raised, FontFamily = Palette.Label, FontWeight = FontWeights.Medium }, _ => new Span() };
                if (part.Name is "code" or "strong") { span.Inlines.Add(new Run(HtmlEntity.DeEntitize(part.InnerText))); span.Foreground = Palette.Text; }
                else foreach (var child in part.ChildNodes) Inline(child, span.Inlines);
                dest.Add(span);
            }
            foreach (var part in node.ChildNodes) Inline(part, tb.Inlines);
            return tb;
        }
        bool labelled = false;
        foreach (var node in doc.DocumentNode.ChildNodes.Where(n => n.NodeType == HtmlNodeType.Element))
        {
            if (!labelled && node.Name is "h1" or "h2" or "h3" && Application.Current?.TryFindResource("Label") is Style paper)
            {
                labelled = true;
                var verdict = (TextBlock)Theme.Sized(new TextBlock { Text = HtmlEntity.DeEntitize(node.InnerText).Trim(), TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.Bold, Foreground = Palette.Ink, Margin = new Thickness(0, 4, 0, 4) }, "VerdictSize");
                root.Children.Add(new ContentControl { Style = paper, Content = verdict, Margin = new Thickness(0, 2, 0, 10) });
                continue;
            }
            if (node.Name == "table")
            {
                var grid = new Grid();
                var numeric = new HashSet<int>();
                var bodyRows = node.Descendants("tr").Select(tr => tr.ChildNodes.Where(n => n.Name == "td").Select(n => HtmlEntity.DeEntitize(n.InnerText).Trim()).ToList()).Where(cells => cells.Count > 0).ToList();
                for (int col = 0; bodyRows.Count > 0 && col < bodyRows.Max(cells => cells.Count); col++)
                    if (bodyRows.All(cells => col >= cells.Count || System.Text.RegularExpressions.Regex.IsMatch(cells[col], @"^[+\-−]?[\d.,]+\s*%?$|^$"))) numeric.Add(col);
                foreach (var row in node.Descendants("tr"))
                {
                    int r = grid.RowDefinitions.Count, c = 0;
                    grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    foreach (var cell in row.ChildNodes.Where(n => n.Name is "th" or "td"))
                    {
                        if (c == grid.ColumnDefinitions.Count) grid.ColumnDefinitions.Add(new ColumnDefinition { MinWidth = 96 });
                        var label = Theme.Sized(Text(cell), "CellSize"); label.LineHeight = 18;
                        if (cell.Name == "th") { label.FontWeight = FontWeights.SemiBold; label.Foreground = Palette.Muted; }
                        if (numeric.Contains(c)) { label.TextAlignment = TextAlignment.Right; Typography.SetNumeralAlignment(label, FontNumeralAlignment.Tabular); }
                        var border = new Border { Padding = new Thickness(7, 2, 7, 2), Child = label, Background = r == 0 ? Palette.Raised : Palette.Ground, BorderBrush = Palette.Seam, BorderThickness = new Thickness(0, 0, 0, 1) };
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
                    var plain = HtmlEntity.DeEntitize(li.InnerText).TrimStart();
                    if (plain.StartsWith('+') || plain.StartsWith('-') || plain.StartsWith('−'))
                    {
                        var marked = new DockPanel();
                        var mark = new Icon(plain.StartsWith('+') ? "up" : "down", 12) { Margin = new Thickness(0, 7, 9, 0), VerticalAlignment = VerticalAlignment.Top };
                        TextElement.SetForeground(mark, plain.StartsWith('+') ? Palette.Muted : Palette.Warn);
                        DockPanel.SetDock(mark, Dock.Left); marked.Children.Add(mark); marked.Children.Add(line); root.Children.Add(marked);
                        continue;
                    }
                    if (line.Inlines.FirstInline != null) line.Inlines.InsertBefore(line.Inlines.FirstInline, new Run(node.Name == "ul" ? "•  " : $"{i++}.  ") { Foreground = Palette.Muted });
                    root.Children.Add(line);
                }
            }
            else
            {
                var block = Text(node);
                if (node.Name.StartsWith("h")) { block.FontWeight = FontWeights.SemiBold; block.FontFamily = Palette.Label; block.SetResourceReference(TextBlock.FontSizeProperty, "SectionSize"); block.Margin = new Thickness(0, 9, 0, 5); }
                root.Children.Add(block);
            }
        }
        for (int i = 0; i < turn.Sources.Count; i++)
        {
            var src = turn.Sources[i];
            var label = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) }; label.SetResourceReference(TextBlock.FontSizeProperty, "SmallSize");
            label.Inlines.Add(Link($"[{i + 1}] {src.Title}", src.Url)); root.Children.Add(label);
        }
        var usage = new TextBlock { Text = turn.Usage.Label, Foreground = Palette.Faint, Margin = new Thickness(0, 8, 0, 0), ToolTip = turn.Model }; usage.SetResourceReference(TextBlock.FontSizeProperty, "SmallSize");
        root.Children.Add(usage);
        var menu = new ContextMenu();
        var copy = new MenuItem { Header = "Copy answer" };
        copy.Click += (_, _) => { try { Clipboard.SetText(turn.Answer); } catch { } };
        menu.Items.Add(copy); root.ContextMenu = menu;
        return root;
    }
}
