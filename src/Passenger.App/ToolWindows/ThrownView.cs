using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.ToolWindows;

/// <summary>An exception as .NET writes one, wherever the IDE reads one in a program's words (a log's, a live request's, a
/// failed answer's body): its type and message in the error colour, a long name broken only at its parts, and its stack trace
/// under them as every trace is shown (<see cref="StackLines"/>), each place in the code a link.</summary>
public sealed class ThrownView : StackPanel
{
    /// <summary>The longest text read as an exception, in characters: each line of it is a control.</summary>
    private const int Longest = 64 * 1024;

    private readonly WrappingWords? lead;

    /// <param name="thrown">The exception as written.</param>
    /// <param name="links">What finds a frame's file.</param>
    /// <param name="open">What a frame's place clicked opens.</param>
    /// <param name="copies">Whether a button copies it whole, where nothing beside it does: beside its type where that shows
    /// whole there, else under it, the message always as wide as the pane.</param>
    public ThrownView(string thrown, ConsoleLinks links, Action<LinkTarget> open, bool copies = false)
    {
        Spacing = Gaps.Small;
        string[] lines = thrown.ReplaceLineEndings("\n").Split('\n');
        int first = Array.FindIndex(lines, line => ShownStack.IsStackLine(line));
        string head = string.Join('\n', first < 0 ? lines : lines[..first]).TrimEnd();
        if (copies)
        {
            int type = LengthOfType(head);
            lead = new WrappingWords { Classes = { StyleClasses.Code, StyleClasses.Error }, Text = TrimmedTip.Parted(head[..type]) };
            Children.Add(new ToolFlow { Spacing = Gaps.Normal, Children = { lead, new CopyButton(SharedWords.Copy) { Text = thrown } } });
            head = head[type..].TrimStart(':').Trim();
        }
        if (head.Length > 0)
        {
            Children.Add(DetailsTables.Words(Words.Verbatim(head), code: true, brush: TokenKeys.Error, breaksAtParts: true));
        }
        if (first >= 0)
        {
            Trace = new StackLines(links, () => links.NamedFrom());
            Trace.LinkClicked += (_, link) => open(link);
            Trace.Show(string.Join('\n', lines[first..]));
            Children.Add(Trace);
        }
    }

    /// <summary>Its stack trace; null where it carries none.</summary>
    public StackLines? Trace { get; }

    /// <summary>Its type as shown beside the button that copies it; null where nothing copies it.</summary>
    public TextBlock? Lead => lead;

    /// <summary>Whether a program's words are an exception and its stack trace, as ASP.NET Core answers a request that failed in
    /// development.</summary>
    public static bool Is(string text) => text.Length <= Longest && text.Split('\n') is var lines
        && Array.FindIndex(lines, line => ShownStack.IsStackLine(line)) is > 0 and var first && lines[first] is var frame
        && frame.StartsWith("   at ", StringComparison.Ordinal) && frame.Contains('(', StringComparison.Ordinal);

    /// <summary>How much of an exception's words its type is; its first line where that begins with none.</summary>
    private static int LengthOfType(string head)
    {
        int line = head.IndexOf('\n') is >= 0 and var end ? end : head.Length;
        int colon = head.IndexOf(':');
        return colon >= 0 && colon < line && !head.AsSpan(0, colon).Contains(' ') ? colon : line;
    }

    /// <summary>The type asks the room its longest part takes in the font in force, so the button stands beside it only where
    /// none of it is cut.</summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        if (lead is not null && ((ILogical)this).IsAttachedToLogicalTree)
        {
            lead.ApplyStyling();
            double least = lead.LeastWidth;
            if (lead.GetValue(ToolFlow.FillsProperty)?.Least != least)
            {
                ToolFlow.SetFills(lead, new ToolLayout.Fills(least));
            }
        }
        return base.MeasureOverride(availableSize);
    }
}
