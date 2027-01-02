using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Database;

/// <summary>That a connection is no longer marked read-only or production, as the folder's shared connections took it off,
/// said in a line where the connection is worked with (DB Deck's tree, a console, a table), with a way to mark it again:
/// one notice, closed or answered in any of its places for all (<see cref="DatabaseController.MarkGone"/>).</summary>
public sealed class MarkNotice
{
    private readonly DatabaseController controller;
    private DatabaseSource? shown;

    public MarkNotice(DatabaseController controller, string name)
    {
        this.controller = controller;
        Banner = Banner.Wrapping();
        Banner.Name = name;
        Banner.Link(WindowWords.HideBanner, () => Act(controller.CloseMarkGone));
        ShownWords.SetTip(Banner.Link(DatabaseWords.MarkAgain, () => Act(controller.MarkAgain)), DatabaseWords.MarkAgainTip);
    }

    /// <summary>The line itself, hidden while no mark is gone.</summary>
    public Banner Banner { get; }

    /// <summary>Says it of a connection as it stands, hidden for null and for one whose mark is not gone.</summary>
    public void Show(DatabaseSource? source)
    {
        shown = source;
        Words? gone = source is null ? null : controller.MarkGone(source) switch
        {
            DatabaseMark.ReadOnly => DatabaseWords.NoLongerReadOnly(source.Named),
            DatabaseMark.Production => DatabaseWords.NoLongerProduction(source.Named),
            _ => null,
        };
        Banner.Say(gone, DatabaseWords.MarkGoneWhy, () => source is not null && controller.TellsGone(source));
    }

    private void Act(Action<DatabaseSource> act)
    {
        if (shown is { } source)
        {
            act(source);
        }
    }
}
