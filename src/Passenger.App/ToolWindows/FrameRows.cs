using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Editor;

namespace Passenger.App.ToolWindows;

/// <summary>A row of the Debug window's frames: a frame, or a run of frames outside the person's code folded into one
/// ("8 frames of .NET"), its frames under it while it is open. An agent's answer at a stop folds its frames by the same rows.</summary>
public sealed class FrameRow : Observable, ITreeRow
{
    private bool expanded;
    private Words? pass;

    private FrameRow(DapStackFrame? frame, IReadOnlyList<DapStackFrame> folded, int depth)
    {
        Frame = frame;
        Folded = folded;
        Depth = depth;
        Below = frame is null ? [.. folded.Select(each => new FrameRow(each, [], depth + 1))] : [];
    }

    /// <summary>The frame it is; null for a run folded.</summary>
    public DapStackFrame? Frame { get; }

    /// <summary>The frames a run folded stands for, in the stack's order; none for a frame's row.</summary>
    public IReadOnlyList<DapStackFrame> Folded { get; }

    /// <summary>The rows of its frames, under it while it is open.</summary>
    internal IReadOnlyList<FrameRow> Below { get; }

    public int Depth { get; }

    public bool Expands => Frame is null;

    public bool IsExpanded
    {
        get => expanded;
        internal set => Set(ref expanded, value);
    }

    /// <summary>Which run of a Blazor component the stop at this frame is in (<see cref="Debugging.BlazorPass"/>), said after its
    /// method; null for any other.</summary>
    public Words? Pass
    {
        get => pass;
        internal set => Set(ref pass, value);
    }

    /// <summary>A stack's rows: each frame of the person's code a row, and each run of two or more frames outside it
    /// (<see cref="IsOwn"/>) one row, open where it holds the frame chosen; every frame a row where <paramref name="all"/>.</summary>
    public static List<FrameRow> Of(IReadOnlyList<DapStackFrame> stack, DapStackFrame? chosen, bool all)
    {
        List<FrameRow> rows = [];
        for (int at = 0; at < stack.Count; at++)
        {
            int end = at;
            while (!all && end < stack.Count && !IsOwn(stack[end]))
            {
                end++;
            }
            if (end - at < 2)
            {
                rows.Add(new FrameRow(stack[at], [], 0));
                continue;
            }
            FrameRow run = new(null, [.. stack.Skip(at).Take(end - at)], 0);
            run.expanded = chosen is not null && run.Folded.Contains(chosen);
            rows.Add(run);
            at = end - 1;
        }
        return rows;
    }

    /// <summary>Whether a frame is the person's own code: one the debugger reads as theirs (none it hints
    /// <see cref="FrameHints.Subtle"/>: built for debugging, or under the folders it was given as theirs) with a source to show.</summary>
    public static bool IsOwn(DapStackFrame frame) => frame.PresentationHint != FrameHints.Subtle && frame.Source?.Path is not null;

    /// <summary>A frame's method as every list of frames and every sentence names it: its type and name
    /// ("OrderBook.TotalOn"), what tells it apart from the frames beside it, in its file's language.</summary>
    public static Words NameOf(DapStackFrame frame) => frame.ShortName?.Said is { } named ? Written(frame, named) : WholeNameOf(frame);

    /// <summary>A frame's method whole, its namespace and its parameters with it, its module left out, in its file's language.</summary>
    public static Words WholeNameOf(DapStackFrame frame) =>
        frame.NameWords?.Said ?? Written(frame, Words.Verbatim(ModuleOf(frame) is { } module ? frame.Name[(module.Length + 1)..] : frame.Name));

    /// <summary>A frame as an agent and a copied stack name it: its module, then its method whole (<see cref="WholeNameOf"/>).</summary>
    public static string ModuleNameOf(DapStackFrame frame) => ModuleOf(frame) is { } module ? $"{module}!{WholeNameOf(frame).English}" : WholeNameOf(frame).English;

    /// <summary>A method's name, which the debugger writes in C#, as the language of the frame's file writes it.</summary>
    private static Words Written(DapStackFrame frame, Words named) =>
        named.IsVerbatim && VisualBasicNames.IsFile(frame.Source?.Path) ? Words.Verbatim(VisualBasicNames.Method(named.English)) : named;

    /// <summary>A frame's row as every list of frames shows it (the Debug window's Frames, a Godot error's stack): its
    /// method (<see cref="NameOf"/>), then its file and line (<paramref name="place"/>; its module where it has none) muted,
    /// a frame not of the person's code faded (<see cref="IsOwn"/>); a run folded is its chevron, opened and closed by
    /// <paramref name="toggle"/>, and what it stands for (<paramref name="folded"/>), muted. Short of room its place goes
    /// whole, never cut, before its method's name gives a letter; both stand whole in its tip.</summary>
    public static Control View(Func<DapStackFrame, string?> place, Func<FrameRow, Words> folded, Action<FrameRow> toggle)
    {
        RowExpander chevron = RowExpander.Of(toggle);
        TextBlock method = new() { VerticalAlignment = VerticalAlignment.Center };
        TextBlock pass = ListRow.BesideText();
        TextBlock where = ListRow.BesideText();
        ShrinkingRow.SetKeepsWidth(method, true);
        ShrinkingRow.SetGoesWhole(pass, true);
        ShrinkingRow.SetGoesWhole(where, true);
        ShrinkingRow row = new() { Height = ListRow.Height, Children = { chevron, method, pass, where } };
        return row.Showing<FrameRow>(shown =>
        {
            chevron.Expands = shown.Expands;
            chevron.IsOpen = shown.IsExpanded;
            row.Margin = ListRow.Indent(shown.Depth);
            method.Classes.Set(StyleClasses.Muted, shown.Frame is null);
            ShownWords.Set(pass, TextBlock.TextProperty, shown.Pass == Debugging.DebuggingWords.PassDrawingPage ? Debugging.DebuggingWords.PassDrawingPageShort : shown.Pass);
            pass.IsVisible = shown.Pass is not null;
            if (shown.Frame is not { } frame)
            {
                ShownWords.Set(method, TextBlock.TextProperty, folded(shown));
                ShownWords.Set(row, ToolTip.TipProperty, Words.Verbatim(string.Join('\n', shown.Folded.Select(ModuleNameOf))));
                ShownWords.Set(row, AutomationProperties.NameProperty, null);
                where.Tag = null;
                where.Text = string.Empty;
                ListRow.Dim(row, false);
                return;
            }
            ShownWords.Set(method, TextBlock.TextProperty, NameOf(frame));
            where.Tag = frame;
            ShowPlace(row, where, frame, place, shown.Pass);
            ListRow.Dim(row, !IsOwn(frame));
        });
    }

    /// <summary>Says again the place each row of a list of frames names, whose code an edit may have moved.</summary>
    internal static void ShowPlacesAgain(Visual list, Func<DapStackFrame, string?> place)
    {
        foreach (TextBlock where in list.GetVisualDescendants().OfType<TextBlock>())
        {
            if (where is { Tag: DapStackFrame frame, Parent: ShrinkingRow row })
            {
                ShowPlace(row, where, frame, place, (row.DataContext as FrameRow)?.Pass);
            }
        }
    }

    /// <summary>A frame's place in its row, and in its tip and what a screen reader hears of it, which hold it where the row
    /// has no room for it.</summary>
    private static void ShowPlace(ShrinkingRow row, TextBlock where, DapStackFrame frame, Func<DapStackFrame, string?> place, Words? pass)
    {
        where.Text = place(frame) ?? ModuleOf(frame) ?? string.Empty;
        Words[] at = where.Text.Length > 0 ? [Words.Verbatim(where.Text)] : [];
        Words[] about = pass is null ? [] : [pass == Debugging.DebuggingWords.PassInBrowser ? pass.Capitalized() : SharedWords.Explained(pass.Capitalized(), Debugging.DebuggingWords.PassAbout)];
        ShownWords.Set(row, ToolTip.TipProperty, Words.Joined("\n", [WholeNameOf(frame), .. at, .. about]));
        ShownWords.Set(row, AutomationProperties.NameProperty, Words.Joined(", ", [NameOf(frame), .. pass is null ? [] : new[] { pass }, .. at]));
    }

    /// <summary>What a run folded says it stands for: how many frames, and whose code they are, .NET's or each library's
    /// by its assembly, a module holding the person's own frames elsewhere in <paramref name="stack"/> named only where
    /// no other is.</summary>
    public Words Said(IReadOnlyList<DapStackFrame> stack)
    {
        HashSet<string> own = new(stack.Where(IsOwn).Select(ModuleOf).OfType<string>(), StringComparer.OrdinalIgnoreCase);
        List<string> owners = [];
        foreach (DapStackFrame frame in Folded)
        {
            string? module = ModuleOf(frame);
            string owner = module is null || IsDotnet(module) ? DotnetName : Path.GetFileNameWithoutExtension(module);
            if ((module is null || !own.Contains(module)) && !owners.Contains(owner))
            {
                owners.Add(owner);
            }
        }
        if (owners.Count == 0)
        {
            owners.AddRange(Folded.Select(ModuleOf).OfType<string>().Select(Path.GetFileNameWithoutExtension).OfType<string>().Distinct());
        }
        return RunSaid(Folded.Count, owners);
    }

    /// <summary>What a run of <paramref name="count"/> frames folded says, its owners named in their order, the first few:
    /// "8 frames of .NET", "3 frames of .NET and Xunit". A stack trace's runs say it too (<see cref="ShownStack"/>).</summary>
    internal static Words RunSaid(int count, IReadOnlyList<string> owners) =>
        ToolWindowWords.FramesOf(count, Plural.Listed([.. owners.Take(MostOwners).Select(Words.Verbatim)]));

    /// <summary>Whose code a frame a stack trace writes is, by the name of its method's type: .NET's, else the library its
    /// first name part names ("Xunit.Sdk.TestInvoker" Xunit's).</summary>
    internal static string OwnerOfType(string name) =>
        IsDotnet(name) || name.IndexOf('.', StringComparison.Ordinal) is not (> 0 and var dot) ? DotnetName : name[..dot];

    /// <summary>How many owners a run's words name, the first in the stack.</summary>
    private const int MostOwners = 3;

    /// <summary>.NET's name, as written in every language.</summary>
    private const string DotnetName = ".NET";

    /// <summary>A frame's module ("System.Private.CoreLib.dll"), as its name begins; null for one named without (a native frame).</summary>
    internal static string? ModuleOf(DapStackFrame frame) =>
        frame.Name.IndexOf('!', StringComparison.Ordinal) is int bang and > 0 ? frame.Name[..bang] : null;

    /// <summary>Whether a module is .NET's own: its runtime's, its framework's or its extensions'.</summary>
    private static bool IsDotnet(string module)
    {
        string name = Path.GetFileNameWithoutExtension(module);
        return name is "System" or "mscorlib" or "netstandard"
            || name.StartsWith("System.", StringComparison.Ordinal) || name.StartsWith("Microsoft.", StringComparison.Ordinal);
    }
}
