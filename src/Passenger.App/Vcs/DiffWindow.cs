using Avalonia.Controls;
using Avalonia.Input;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Editor;

namespace Passenger.App.Vcs;

/// <summary>A diff in a window of its own over the IDE's; Escape closes it. It holds open the file its right side edits, so
/// what is typed there is saved, and closes once that file closes for good.</summary>
public sealed class DiffWindow : IdeWindow, IDiffHost
{
    private readonly EditorArea editors;
    private readonly Action<DiffView, IDiffHost> wire;
    private readonly Panel place = new();
    private IDisposable? hold;

    /// <summary>Its diff takes the keys as it opens, not a field.</summary>
    public override bool GivesKeysAsItOpens => false;

    /// <param name="wire">What the window hangs on each view made (Jump to Source).</param>
    public DiffWindow(EditorArea editors, DiffContent shown, Action<DiffView, IDiffHost> wire)
    {
        this.editors = editors;
        this.wire = wire;
        Shown = shown;
        Width = 1200;
        Height = 760;
        MinWidth = 600;
        MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Content = place;
        Take(shown);
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
            {
                Close();
                e.Handled = true;
            }
        };
        Opened += (_, _) => FocusShown();
        editors.Closed += OnFileGone;
        Closed += (_, _) =>
        {
            Coming = null;
            editors.Closed -= OnFileGone;
            hold?.Dispose();
            hold = null;
        };
    }

    public DiffContent Shown { get; private set; }

    public ComingDiff? Coming { get; set; }

    public DiffView? View => place.Children.OfType<DiffView>().FirstOrDefault();

    /// <summary>The layer over the diff that the code assistance's cards stand on, as over the editors.</summary>
    public Canvas Assist { get; } = new() { ClipToBounds = false };

    public void Take(DiffContent shown)
    {
        IDisposable? letGo = hold;
        hold = shown.File is { } file ? editors.Hold(file) : null;
        Shown = shown;
        if (!ReferenceEquals(shown, Coming?.Waiting))
        {
            Coming = null;
        }
        this[ShownWords.TitleProperty] = shown.Title;
        bool keys = place.IsKeyboardFocusWithin;
        Control made = shown.Make();
        place.Children.Clear();
        place.Children.AddRange([made, Assist]);
        if (made is DiffView view)
        {
            wire(view, this);
        }
        if (keys)
        {
            FocusShown();
        }
        // Let go of once shown no more, as the file it held, closing with no tab, would close this window.
        letGo?.Dispose();
    }

    public void GiveWay() => Close();

    private void FocusShown() => (View?.Keyed ?? place.Children[0]).Focus();

    private void OnFileGone(object? sender, OpenDocument closed)
    {
        if (closed == Shown.File)
        {
            Close();
        }
    }
}
