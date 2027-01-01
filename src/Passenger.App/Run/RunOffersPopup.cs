using Avalonia.Controls;
using Avalonia.Input;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Run;

/// <summary>One thing Run Anything or a configuration chooser offers: a run configuration, a command line for a Terminal tab
/// of the open folder, or an action of the window's (Edit Configurations), with what it says beside its name.</summary>
public sealed record RunOffer(Words Label, Words Detail, RunConfiguration? Configuration = null, string? Command = null,
    [IdentifierOf(typeof(AppActions))] string? Action = null)
{
    /// <summary>Whether it is a command line run before, kept with the folder, which Delete forgets.</summary>
    public bool Recent { get; init; }

    /// <summary>Whether it is the run configuration chosen in the toolbar.</summary>
    public bool IsChosen { get; init; }

    /// <summary>Whether it cannot run here, which greys it.</summary>
    public bool IsRefused { get; init; }

    /// <summary>What it says beside its name whole, as its row's tip and to a screen reader; null for nothing more.</summary>
    public Words? Tip { get; init; }
}

/// <summary>Run Anything and Choose and Run or Debug: a search box over what can be run, narrowed as every choice popup
/// narrows (<see cref="Vcs.ChoicePopup.Narrowed"/>); Enter or a double-click takes the one chosen, Shift+Enter takes it the
/// other way (<see cref="Otherwise"/>), Escape gives up, and Delete, with nothing typed, forgets a command line run before.
/// Run Anything also offers what is typed as a command line of its own, after what it found. With nothing typed the
/// configuration chosen in the toolbar is the row Enter takes. Enter and Shift+Enter are its own (<see cref="IOwnKeys"/>),
/// so no keymap runs them while it has the keys.</summary>
public sealed class RunOffersPopup : SearchPopup<RunOffer>
{
    private readonly List<RunOffer> choices;
    private readonly bool commands;
    private readonly Words nothing;

    /// <param name="commands">Whether what is typed is offered as a command line for the Terminal.</param>
    public RunOffersPopup(Words title, Words placeholder, IReadOnlyList<RunOffer> choices, bool commands, Words nothing)
        : base(title, placeholder, PopupFrame.Medium)
    {
        this.choices = [.. choices];
        this.commands = commands;
        this.nothing = nothing;
        QueryChanged();
    }

    /// <summary>Whether the choice was taken the other way: a configuration debugged where Enter runs it, or run where
    /// Enter debugs it.</summary>
    public bool Otherwise { get; private set; }

    /// <summary>A command line run before forgotten by Delete, which the folder lets go of too.</summary>
    public event EventHandler<string>? Forgot;

    /// <summary>What is typed, as the command line it offers: the query without the spaces around it.</summary>
    private string Typed => Query.Trim();

    protected override void QueryChanged()
    {
        List<RunOffer> found = [.. Vcs.ChoicePopup.Narrowed(choices, Query, c => c.Label, c => c.Detail)];
        if (commands && Typed.Length > 0 && !found.Any(c => c.Command == Typed))
        {
            found.Add(new RunOffer(Words.Verbatim(Typed), RunWords.InTerminal, Command: Typed));
        }
        Show(found, nothing, chosen: Typed.Length > 0 ? 0 : found.FindIndex(c => c.IsChosen));
    }

    /// <summary>A command line run before forgotten, the row that came into its place chosen; a configuration or an action
    /// stays.</summary>
    protected override void Remove(RunOffer chosen)
    {
        if (chosen is not { Recent: true, Command: { } command })
        {
            return;
        }
        int at = Rows.ToList().IndexOf(chosen);
        choices.Remove(chosen);
        QueryChanged();
        ChooseAt(Math.Min(at, Rows.Count - 1));
        Forgot?.Invoke(this, command);
    }

    protected override bool TakesKey(KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.Shift)
        {
            return false;
        }
        // With no row to take the popup stays, and the next Enter is a plain one.
        Otherwise = Selected is not null;
        Choose();
        return true;
    }

    protected override bool OwnsKey(KeyEventArgs e) => e.Key == Key.Enter;

    /// <summary>A choice's row: its name, greyed where it cannot run here, and what it says beside that (why not, for such a
    /// one) at the right, muted, whole in its tip.</summary>
    protected override Control Row() => Vcs.ChoicePopup.RowOf<RunOffer>(c => c.Label, c => c.Detail, c => c.Tip, greyed: c => c.IsRefused);
}
