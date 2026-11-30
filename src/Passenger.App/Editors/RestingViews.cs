namespace Passenger.App.Editors;

/// <summary>A view beside the editor that a program of its own draws (a XAML file's preview, a form's design): rested, its
/// program ends and its last frame stays; woken, its program starts again.</summary>
public interface IRestingView
{
    void Rest();

    Task WakeAsync();
}

/// <summary>The one keep-alive policy of the views beside the editor (<see cref="IRestingView"/>): those shown run, and the
/// last <see cref="KeptHidden"/> hidden too, so a look at the code-behind and back finds its view live; every other one
/// rests, to wake as it is shown again. A UI-thread object.</summary>
public sealed class RestingViews
{
    /// <summary>How many views not shown keep their programs, the last shown first.</summary>
    public const int KeptHidden = 1;

    /// <summary>When each view was last shown, in <see cref="followed"/>'s count.</summary>
    private readonly Dictionary<IRestingView, long> seen = [];

    /// <summary>Counts the times the views were followed, which says the view shown last.</summary>
    private long followed;

    /// <summary>The views as they stand, each kept one with whether it is shown: those shown woken, those hidden past the
    /// last <see cref="KeptHidden"/> rested, and any no longer kept forgotten.</summary>
    public void Follow(IReadOnlyList<(IRestingView View, bool Shown)> views)
    {
        UiThread.Check();
        long now = ++followed;
        foreach ((IRestingView view, bool shown) in views)
        {
            if (shown)
            {
                seen[view] = now;
                IdeErrors.Observe(view.WakeAsync());
            }
        }
        foreach (IRestingView hidden in views.Where(v => !v.Shown).Select(v => v.View).OrderByDescending(v => seen.GetValueOrDefault(v)).Skip(KeptHidden))
        {
            hidden.Rest();
        }
        foreach (IRestingView gone in seen.Keys.Where(v => !views.Any(kept => kept.View == v)).ToList())
        {
            seen.Remove(gone);
        }
    }
}
