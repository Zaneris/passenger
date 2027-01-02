using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Passenger.App;

/// <summary>A row a person picks from, one height in every list, tree, menu and popup: Shell.axaml's list items and
/// menu items take it, and a row a view builds itself is as tall. A row takes its height from here, never a number of
/// its own.</summary>
public static class ListRow
{
    public const double Height = 24;

    /// <summary>Where a list's rows' words start inside it, past its padding and theirs (Shell.axaml's <c>ListBox.tree</c>, a
    /// tight step, and its rows', a small one): what stands over or under a list in line with its words starts here.</summary>
    public const double TextStart = Gaps.Tight + Gaps.Small;

    /// <summary>A tree's row's own room at its sides, inside the list's padding (Shell.axaml's <c>ListBox.tree ListBoxItem</c>
    /// takes it): what a row's content is narrower than its list by, beside that padding.</summary>
    public static readonly Thickness TreePadding = new(Gaps.Small, 0);

    /// <summary>A row's own room at its sides, where it lays itself out (a popup's rows, a list's laid by hand).</summary>
    public static readonly Thickness Inset = new(Gaps.Tight, 0);

    /// <summary>A row's detail at its end (a path, a kind, keys): a wide step from the words before it, a tight one from the
    /// row's end.</summary>
    public static readonly Thickness Detail = new(Gaps.Wide, 0, Gaps.Tight, 0);

    /// <summary>A detail beside a row's name, following it (a project's framework, a node's kind and uses): a normal step
    /// after the name.</summary>
    public static readonly Thickness Beside = new(Gaps.Normal, 0, 0, 0);

    /// <summary>A tree row's indent, in every tree: <see cref="Gaps.Indent"/> for each level under its top, whose rows start
    /// where a list's rows do (<see cref="TextStart"/>) with no inset of their own.</summary>
    public static Thickness Indent(int depth) => new(depth * Gaps.Indent, 0, 0, 0);

    /// <summary>A row's indent in a tree that goes deeper than its room holds at the usual step (a running app's controls,
    /// twenty levels and more): the step smaller for every row alike, so the deepest still has half the room for its words.</summary>
    public static Thickness Indent(int depth, int deepest, double room) =>
        new(depth * (deepest > 0 && room > 0 ? Math.Clamp(room / 2 / deepest, LeastStep, Gaps.Indent) : Gaps.Indent), 0, 0, 0);

    /// <summary>The least a level steps in: still seen to be one.</summary>
    private const double LeastStep = 2;

    /// <summary>A row's detail beside its name as every row shows it: muted at the caption's size, a normal step after the
    /// name (<see cref="Beside"/>), cut with an ellipsis where the row has no room for it (<see cref="CutOf"/>), or, a
    /// <paramref name="path"/> (a file's folder), to its last names (<see cref="PathTrimming"/>).</summary>
    public static TextBlock BesideText(bool path = false) => new()
    {
        Classes = { StyleClasses.Muted, StyleClasses.Caption },
        VerticalAlignment = VerticalAlignment.Center,
        Margin = Beside,
        TextTrimming = path ? PathTrimming.LastNames : CutOf(inMiddle: false),
    };

    /// <summary>Where a row's detail is cut with an ellipsis: at its end, or, <paramref name="inMiddle"/>, its first letters and
    /// its end kept (<see cref="MiddleTrimming"/>), where its end must be read (a host's tells it from a look-alike).</summary>
    public static TextTrimming CutOf(bool inMiddle) => inMiddle ? MiddleTrimming.Shared : TextTrimming.CharacterEllipsis;

    /// <summary>Has a row whose names run long and differ at their ends (the Explorer's projects) keep its name whole while it
    /// can: the detail beside it is shown whole or not at all, gone before the name gives a letter, and the name then gives
    /// its middle (<see cref="CutOf"/>). Both stay whole in the row's tip (<see cref="TrimmedTip"/>).</summary>
    public static void NameFirst(TextBlock name, TextBlock detail)
    {
        name.TextTrimming = CutOf(inMiddle: true);
        ShrinkingRow.SetKeepsWidth(name, true);
        ShrinkingRow.SetGoesWhole(detail, true);
    }

    /// <summary>A row's detail as every row shows it, last in its <see cref="ShrinkingRow"/>: muted at the caption's size, at
    /// the row's end (<see cref="Detail"/>), and the first to give way, so its name stays whole while the row has room for
    /// it, the detail cut with an ellipsis at its end, or, a <paramref name="path"/>, to its last names (<see cref="PathTrimming"/>);
    /// one that must stay whole (keys, a kind) is kept so (<see cref="ShrinkingRow.KeepsWidthProperty"/>).</summary>
    public static TextBlock DetailText(bool path = false) => new()
    {
        Classes = { StyleClasses.Muted, StyleClasses.Caption },
        VerticalAlignment = VerticalAlignment.Center,
        Margin = Detail,
        TextTrimming = path ? PathTrimming.LastNames : TextTrimming.CharacterEllipsis,
        [ShrinkingRow.AtEndProperty] = true,
    };

    /// <summary>The heading over a group of a list's rows (Recent, Other processes) as every list draws it: muted strong
    /// words at the caption's size, a small step above them and a hair below, wrapping where the list is narrow.</summary>
    public static TextBlock Heading() => new WrappingWords
    {
        Classes = { StyleClasses.Muted, StyleClasses.Caption, StyleClasses.Strong },
        Margin = new Thickness(Gaps.Tight, Gaps.Small, 0, Gaps.Hair),
    };

    /// <summary>Has a list's heading rows never chosen, by the pointer or the list's own keys: each container showing an item
    /// <paramref name="isHeading"/> takes for one is disabled, and enabled again as it shows another. Keys moving the choice
    /// from a field pass over them through <see cref="ListKeys.Move"/>.</summary>
    public static void Headings(ListBox list, Func<object?, bool> isHeading) =>
        list.ContainerPrepared += (_, e) => e.Container.IsEnabled = !isHeading(e.Container.DataContext);

    /// <summary>A heading row of a list that holds its rows itself, which neither a click nor the arrow keys choose, as
    /// <see cref="Headings"/> makes one of a list given its items.</summary>
    public static ListBoxItem HeadingItem(Control content) => new() { IsEnabled = false, Content = content };

    /// <summary>The room above and below a list's rows inside a popup of its own.</summary>
    public static readonly Thickness PopupList = new(0, Gaps.Tight);

    /// <summary>How faint a row stands that is there but off: one that can't be chosen, a feed not used, a file cut to move,
    /// a frame of no interest, an element hidden, a style that does not apply.</summary>
    public const double Dimmed = 0.55;

    /// <summary>Draws a row, or a part of one, faint while it is off (<see cref="Dimmed"/>), whole while it is not.</summary>
    public static void Dim(Visual row, bool off) => row.Opacity = off ? Dimmed : 1;
}
