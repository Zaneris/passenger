using Passenger.App.Editors;
using Passenger.App.Workspace;

namespace Passenger.App.Vcs;

/// <summary>A diff in a tab of the editors, titled as its window would be: its document holds no text
/// (<see cref="OpenDocument.Diff"/>), so it is never its file's tab, and each group showing it makes its own view. It holds
/// open the file its right side edits, and closes with that file's last tab or once the file closes for good. Asked again,
/// it takes what the diff is now. One the Commit window opened follows the file chosen there (<see cref="Follows"/>).
/// Soft-Wrap is the tab's: every view it makes wraps as its first did, or as the person last turned it in one.</summary>
public sealed class DiffTab : IDiffHost
{
    private readonly EditorArea editors;
    private readonly Action<DiffView, IDiffHost> wire;
    private IDisposable? hold;

    /// <summary>Whether the tab's views wrap their lines, null until it has made one.</summary>
    private bool? wraps;

    /// <param name="wire">What the window hangs on each view made (Jump to Source).</param>
    /// <param name="follows">Whether it follows the file chosen in the Commit window, until it is kept.</param>
    public DiffTab(EditorArea editors, DiffContent shown, Action<DiffView, IDiffHost> wire, bool follows = false)
    {
        this.editors = editors;
        this.wire = wire;
        Shown = shown;
        Follows = follows;
        hold = shown.File is { } file ? editors.Hold(file) : null;
        Document = OpenDocument.OfDiff(this);
        editors.Closed += OnFileGone;
        editors.TabsGone += OnFileGone;
    }

    public DiffContent Shown { get; private set; }

    /// <summary>The tab's document, which every group showing the diff has a tab of.</summary>
    public OpenDocument Document { get; }

    public DiffView? View => editors.ActiveGroup.Active == Document ? editors.ActiveGroup.Diff
        : editors.Groups.FirstOrDefault(g => g.Active == Document)?.Diff;

    /// <summary>Where the next view's caret goes once its differences are found (<see cref="DiffView.ArriveAt"/>): the step
    /// that brought the tab to its file from the Commit window's last or next one.</summary>
    public int Arriving { get; set; }

    /// <summary>A view for a group that shows the tab.</summary>
    public DiffView Make()
    {
        DiffView view = Shown.Make();
        view.ArriveAt = Arriving;
        Arriving = 0;
        wire(view, this);
        view.SoftWrap = wraps ??= view.SoftWrap;
        view.SoftWrapChanged += (_, on) => Wrap(on);
        view.Right.SelectionChanged += (_, _) => Caret = view.Right.Selections.Primary.Caret;
        view.Edited += (_, _) => Keep();
        return view;
    }

    /// <summary>Soft-Wrap turned in one of the tab's views: every group showing the tab wraps alike, and the views made after.</summary>
    private void Wrap(bool on)
    {
        wraps = on;
        foreach (Editors.EditorGroup group in editors.Groups)
        {
            if (group.Active == Document && group.Diff is { } view)
            {
                view.SoftWrap = on;
            }
        }
    }

    /// <summary>Whether it follows the file chosen in the Commit window, taking that file's diff in place of its own as the
    /// choice moves, its title drawn aslant; kept (<see cref="Keep"/>) once its tab is pinned or the file edited in it,
    /// it shows its own file from then on, and the next diff the Commit window opens comes in a tab of its own.</summary>
    public bool Follows { get; private set; }

    /// <summary>Keeps it: it follows the Commit window's choice no more.</summary>
    public void Keep()
    {
        if (Follows)
        {
            Follows = false;
            Document.FollowsChanged();
        }
    }

    /// <summary>Where the file's side's caret was last, in the file's text: the tab's place, which Back comes back to.</summary>
    public int Caret { get; private set; }

    /// <summary>The diff asked for again: what it is now, which the groups showing it show afresh.</summary>
    public void Take(DiffContent shown)
    {
        IDisposable? letGo = hold;
        hold = shown.File is { } file ? editors.Hold(file) : null;
        Shown = shown;
        Document.DiffChanged();
        // Let go of once shown no more, as the file it held, closing with no tab, would close this tab.
        letGo?.Dispose();
    }

    public void Close() => editors.Close(Document);

    public void GiveWay()
    {
    }

    /// <summary>The tab closed: its file is let go, which closes once no tab has it.</summary>
    internal void LetGo()
    {
        editors.Closed -= OnFileGone;
        editors.TabsGone -= OnFileGone;
        hold?.Dispose();
        hold = null;
    }

    private void OnFileGone(object? sender, OpenDocument file)
    {
        if (file == Shown.File)
        {
            Close();
        }
    }
}
