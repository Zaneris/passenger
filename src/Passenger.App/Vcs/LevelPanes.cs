using Avalonia;
using Avalonia.Controls;
using Passenger.Editor;

namespace Passenger.App.Vcs;

/// <summary>A diff's or a merge's panes kept level as one of them scrolls, and as far across: a line stands beside the line
/// it maps to through the changes above it, every pane at its top where the one scrolled is, and none past where it has
/// shown its last line. A pane scrolls on past its own end only as far as takes the others to theirs, so a short side leads
/// a long one to its end wherever the added lines are.</summary>
internal sealed class LevelPanes
{
    private readonly IReadOnlyList<CodeEditor> panes;
    private readonly Func<CodeEditor, CodeEditor, double, double> map;
    private readonly Action scrolled;

    /// <summary>The pane the others are levelled with: the one last scrolled.</summary>
    private CodeEditor leader;
    private bool following;

    /// <param name="leads">The pane the others are levelled with until one is scrolled.</param>
    /// <param name="map">Where a line of the first pane (fractional, from zero) stands on the second.</param>
    /// <param name="scrolled">Called as any pane scrolled, before the others follow it.</param>
    public LevelPanes(IReadOnlyList<CodeEditor> panes, CodeEditor leads, Func<CodeEditor, CodeEditor, double, double> map, Action scrolled)
    {
        this.panes = panes;
        this.map = map;
        this.scrolled = scrolled;
        leader = leads;
        foreach (CodeEditor pane in panes)
        {
            pane.ScrollsDownTo = () => EndOf(pane);
            pane.ScrollChanged += (_, _) => Follow(pane);
            pane.SizeChanged += (_, _) => EndsMoved();
        }
    }

    /// <summary>How far a pane scrolls down: until its last line stands at its foot, and on to where every other's does.</summary>
    private double EndOf(CodeEditor pane)
    {
        double end = pane.LastAtFoot;
        bool leads = false;
        foreach (CodeEditor other in panes)
        {
            if (other != pane && other.LastAtFoot is > 0 and var foot)
            {
                leads = true;
                end = Math.Max(end, pane.HeightOf(map(other, pane, other.LineAtHeight(foot))));
            }
        }
        // Every line of its own fits, with all that the others scroll through above its first: a row's room to lead them by.
        return leads && end <= 0 ? pane.LineHeight : end;
    }

    /// <summary>How far the panes scroll has changed with their sizes or the changes between them: none is left past its end.</summary>
    public void EndsMoved()
    {
        if (following)
        {
            return;
        }
        following = true;
        foreach (CodeEditor pane in panes)
        {
            pane.ScrollEndMoved();
        }
        following = false;
    }

    /// <summary>Levels the others with a pane that scrolled, or with the one leading where only the rows of
    /// <paramref name="from"/> moved under it (wraps landed, a new width), so rows landing in one pane never pull the others.</summary>
    private void Follow(CodeEditor from)
    {
        scrolled();
        if (following)
        {
            return;
        }
        following = true;
        leader = from.RowsMoved ? leader : from;
        Vector at = leader.ScrollOffset;
        double top = DiffLines.Top(leader);
        foreach (CodeEditor pane in panes)
        {
            if (pane != leader)
            {
                pane.ScrollTo(new Vector(at.X, at.Y <= 0 ? 0 : pane.HeightOf(map(leader, pane, top))));
            }
        }
        foreach (CodeEditor pane in panes)
        {
            pane.ScrollEndMoved();
        }
        following = false;
    }
}
