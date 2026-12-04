using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Editor;

namespace Passenger.App.ToolWindows;

/// <summary>A row of the Debug window's frames: a frame, or a run of frames outside the person's code folded into one
/// ("8 frames of .NET"), its frames under it while it is open. An agent's answer at a stop folds its frames by the same rows.</summary>
public sealed class FrameRow : Observable, ITreeRow
{
    private bool expanded;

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

    /// <summary>A frame's row as every list of frames shows it (the Debug window's Frames, a Godot error's stack): its
    /// method, then its file and line (<paramref name="place"/>; its module where it has none) muted, a frame not of the
    /// person's code faded (<see cref="IsOwn"/>); a run folded is its chevron, opened and closed by <paramref name="toggle"/>,
    /// and what it stands for (<paramref name="folded"/>), muted. Its place gives way first, then its method's name.</summary>
    public static Control View(Func<DapStackFrame, string?> place, Func<FrameRow, Words> folded, Action<FrameRow> toggle)
    {
        RowExpander chevron = RowExpander.Of(toggle);
        TextBlock method = new() { VerticalAlignment = VerticalAlignment.Center };
        TextBlock where = ListRow.BesideText();
        ShrinkingRow row = new() { Height = ListRow.Height, Children = { chevron, method, where } };
        return row.Showing<FrameRow>(shown =>
        {
            chevron.Expands = shown.Expands;
            chevron.IsOpen = shown.IsExpanded;
            row.Margin = ListRow.Indent(shown.Depth);
            method.Classes.Set(StyleClasses.Muted, shown.Frame is null);
            if (shown.Frame is not { } frame)
            {
                ShownWords.Set(method, TextBlock.TextProperty, folded(shown));
                ShownWords.Set(row, ToolTip.TipProperty, Words.Verbatim(string.Join('\n', shown.Folded.Select(f => f.Name))));
                where.Tag = null;
                where.Text = string.Empty;
                ListRow.Dim(row, false);
                return;
            }
            ShownWords.Set(row, ToolTip.TipProperty, null);
            // A frame shows as its method, its module after: the module tells user code from the framework's.
            string name = frame.Name;
            string module = ModuleOf(frame) ?? string.Empty;
            if (module.Length > 0)
            {
                name = name[(module.Length + 1)..];
            }
            ShownWords.Set(method, TextBlock.TextProperty, frame.NameWords?.Said ?? Words.Verbatim(name));
            where.Tag = frame;
            where.Text = place(frame) ?? module;
            ListRow.Dim(row, !IsOwn(frame));
        });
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
