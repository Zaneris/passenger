using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.AgentMode.Plans;
using Passenger.App.Editors;

namespace Passenger.App.AgentMode;

/// <summary>A plan's Markdown as Agent mode shows it: Passenger's own Markdown, with each mermaid block Passenger can draw
/// (an ER diagram, a flowchart) drawn in the theme's colours in its place, and one it cannot left as code.</summary>
public static class PlanMarkdown
{
    private const string Fence = "```";

    /// <summary>Renders <paramref name="markdown"/> into <paramref name="into"/>, its links opened through <paramref name="browse"/>.</summary>
    public static void Render(string markdown, Panel into, Action<Uri> browse)
    {
        int at = 0;
        while (Next(markdown, at) is { } block)
        {
            if (block.Start > at)
            {
                Markdown.Render([.. Markdown.Parse(markdown[at..block.Start])], into, browse);
            }
            if (Diagrams.Read(block.Body) is { } diagram)
            {
                into.Children.Add(Drawn(diagram));
            }
            else
            {
                Markdown.Render([.. Markdown.Parse(markdown[block.Start..block.End])], into, browse);
            }
            at = block.End;
        }
        if (at < markdown.Length)
        {
            Markdown.Render([.. Markdown.Parse(markdown[at..])], into, browse);
        }
    }

    /// <summary>The next ```mermaid block from <paramref name="from"/>: where it starts, its text, and where it ends; null for none.</summary>
    private static (int Start, string Body, int End)? Next(string markdown, int from)
    {
        int open = markdown.IndexOf(Fence + "mermaid", from, StringComparison.Ordinal);
        if (open < 0 || (open > 0 && markdown[open - 1] != '\n'))
        {
            return null;
        }
        int bodyStart = markdown.IndexOf('\n', open);
        int close = bodyStart < 0 ? -1 : markdown.IndexOf("\n" + Fence, bodyStart, StringComparison.Ordinal);
        if (close < 0)
        {
            return null;
        }
        int end = markdown.IndexOf('\n', close + 1 + Fence.Length);
        return (open, markdown[(bodyStart + 1)..close], end < 0 ? markdown.Length : end + 1);
    }

    /// <summary>A diagram drawn: an ER diagram's tables as cards with their fields, then its relations a line each; a
    /// flowchart's nodes as boxes by level, down or across as it says, then its arrows a line each.</summary>
    public static Control Drawn(Diagram diagram)
    {
        StackPanel drawn = new() { Spacing = Gaps.Wide };
        if (diagram.IsEr)
        {
            WrapPanel tables = new() { Orientation = Orientation.Horizontal, ItemSpacing = Gaps.Wide, LineSpacing = Gaps.Wide };
            foreach (Entity entity in diagram.Entities)
            {
                StackPanel table = new() { Spacing = Gaps.Hair, Children = { new TextBlock { Classes = { StyleClasses.Strong }, Text = entity.Name } } };
                foreach (string field in entity.Fields)
                {
                    table.Children.Add(new TextBlock { Classes = { StyleClasses.Code, StyleClasses.Muted }, Text = field });
                }
                tables.Children.Add(new Border { Classes = { StyleClasses.Card }, Child = table });
            }
            drawn.Children.Add(tables);
            foreach (Relation relation in diagram.Relations)
            {
                string named = relation.Label.Length > 0 ? $" · {relation.Label}" : "";
                drawn.Children.Add(MutedText.Caption($"{relation.Left} ({relation.LeftHowMany}) ── {relation.Right} ({relation.RightHowMany}){named}"));
            }
        }
        else
        {
            StackPanel levels = new() { Orientation = diagram.Across ? Orientation.Horizontal : Orientation.Vertical, Spacing = Gaps.Normal };
            IReadOnlyList<IReadOnlyList<FlowNode>> byLevel = Diagrams.Levels(diagram);
            for (int i = 0; i < byLevel.Count; i++)
            {
                if (i > 0)
                {
                    levels.Children.Add(new TextBlock { Classes = { StyleClasses.Muted }, Text = diagram.Across ? "→" : "↓", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
                }
                StackPanel level = new() { Orientation = diagram.Across ? Orientation.Vertical : Orientation.Horizontal, Spacing = Gaps.Normal, HorizontalAlignment = HorizontalAlignment.Center };
                foreach (FlowNode node in byLevel[i])
                {
                    level.Children.Add(new Border { Classes = { StyleClasses.Card }, Child = new TextBlock { Text = node.Words, TextWrapping = TextWrapping.Wrap } });
                }
                levels.Children.Add(level);
            }
            drawn.Children.Add(new ScrollViewer { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, Content = levels });
            Dictionary<string, string> words = diagram.Nodes.ToDictionary(n => n.Id, n => n.Words);
            foreach (FlowEdge edge in diagram.Edges)
            {
                string said = edge.Words is { Length: > 0 } w ? $" ({w})" : "";
                drawn.Children.Add(MutedText.Caption($"{words.GetValueOrDefault(edge.From, edge.From)} → {words.GetValueOrDefault(edge.To, edge.To)}{said}"));
            }
        }
        return new Border { Classes = { StyleClasses.Card }, Margin = new Thickness(0, Gaps.Small), Child = drawn };
    }
}
