using Avalonia.Controls;
using Passenger.App.Editors;
using Passenger.App.Workspace;

namespace Passenger.App.Vcs;

/// <summary>A diff in a tab of the editors, titled as its window would be: its document holds no text
/// (<see cref="OpenDocument.Diff"/>), so it is never its file's tab, and each group showing it makes its own view. It holds
/// open the file its right side edits, and closes with that file's last tab or once the file closes for good. Asked again,
/// it takes what the diff is now. One the Commit window opened follows the file chosen there (<see cref="Follows"/>).
/// Soft-Wrap and Show Whitespaces are the tab's: every view it makes has them as its first did, or as the person last turned them in one.</summary>
public sealed class DiffTab : IDiffHost
{
    private readonly EditorArea editors;
    private readonly Action<DiffView, IDiffHost> wire;
    private IDisposable? hold;

    /// <summary>Whether the tab's views wrap their lines and show whitespace, null until it has made one.</summary>
    private PaneLook? look;

    /// <summary>Where the last view to leave its group stood, and the diff it showed, which a view made of that diff again stands at.</summary>
    private (DiffContent Of, SidesAt At)? stood;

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

    public ComingDiff? Coming { get; set; }

    /// <summary>The tab's document, which every group showing the diff has a tab of.</summary>
    public OpenDocument Document { get; }

    public DiffView? View => editors.ActiveGroup.Active == Document ? editors.ActiveGroup.Diff
        : editors.Groups.FirstOrDefault(g => g.Active == Document)?.Diff;

    /// <summary>Whether a group shows the tab in front.</summary>
    public bool IsInFront => editors.Groups.Any(g => g.Active == Document);

    /// <summary>Where the next view of a diff new to the tab arrives (<see cref="DiffView.Arrive"/>): the step that brought
    /// the tab to its file from the Commit window's last or next one; 0 for the first change, as every diff opens.</summary>
    public int Arriving { get; set; }

    /// <summary>A view for a group that shows the tab: where the tab's last view of the same diff stood, so coming back to
    /// the tab finds its place, else at the diff's first change, or the end a step came in by.</summary>
    public Control Make()
    {
        DiffContent made = Shown;
        Control shown = made.Make();
        if (shown is not DiffView view)
        {
            return shown;
        }
        wire(view, this);
        view.Looks.Now = look ??= view.Looks.Now;
        view.Looks.Changed += (_, turned) => Wear(turned);
        view.Right.SelectionChanged += (_, _) => Caret = view.Right.Selections.Primary.Caret;
        if (stood is { } left && ReferenceEquals(left.Of, made))
        {
            view.StandAt(left.At);
        }
        else
        {
            view.Arrive(Arriving);
        }
        Arriving = 0;
        Caret = view.Right.Selections.Primary.Caret;
        view.DetachedFromVisualTree += (_, _) => stood = (made, view.Stood);
        view.Edited += (_, _) => Keep();
        return view;
    }

    /// <summary>The look turned in one of the tab's views: every group showing the tab has it alike, and the views made after.</summary>
    private void Wear(PaneLook turned)
    {
        look = turned;
        foreach (Editors.EditorGroup group in editors.Groups)
        {
            if (group.Active == Document && group.Diff is { } view)
            {
                view.Looks.Now = turned;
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
            // It keeps the file it shows, not the one it was about to follow to.
            if (Coming is { } coming && coming.Waiting.Key != Shown.Key)
            {
                Coming = null;
            }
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
        if (!ReferenceEquals(shown, Coming?.Waiting))
        {
            Coming = null;
        }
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
        Coming = null;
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
