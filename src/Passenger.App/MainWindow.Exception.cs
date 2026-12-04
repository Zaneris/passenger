using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Passenger.App.Debugging;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App;

/// <summary>The exception a program stopped on, in a card under the line that threw it (<see cref="ExceptionCard"/>): placed
/// once the stop's line is shown in the editor, gone as the program goes on, another frame or file is shown, or at Escape.
/// Its first actions are the steps back through the moments that led to the throw, run as the window runs them.</summary>
public partial class MainWindow
{
    private ExceptionCard? exceptionCard;

    /// <summary>The card's steps back, by their actions, shown while the stop's recording holds them.</summary>
    private readonly List<(string Action, Button Offer)> exceptionOffers = [];

    /// <summary>The layer the card was placed in, its editor's window's.</summary>
    private Canvas? exceptionLayer;

    /// <summary>The exception card shown, null with none.</summary>
    public Border? ExceptionCardShown => exceptionCard;

    /// <summary>What the exception card shown says, a line a part (<see cref="ExceptionCard.Text"/>).</summary>
    public string? ExceptionCardText => exceptionCard?.Text;

    /// <summary>The exception card's links to its frames' places.</summary>
    public IReadOnlyList<Button> ExceptionCardLinks => exceptionCard?.FrameLinks ?? [];

    /// <summary>The exception card's rows of its stack trace's runs of others' frames, a press opening or closing one.</summary>
    public IReadOnlyList<Button> ExceptionCardRuns => exceptionCard?.FoldedRuns ?? [];

    /// <summary>The exception card's link to the catch that takes the exception, once its place is found; null without.</summary>
    public Button? ExceptionCardCatchLink => exceptionCard?.CatchLink;

    /// <summary>A session's debugger places its stop's exception in the editor while it is the window's.</summary>
    private void BindExceptionCard(ProjectSession next) =>
        next.Debug.ExceptionShown += (_, at) => WhileBound(next, () =>
        {
            CloseExceptionCard();
            if (at is not null)
            {
                // Once the editor has gone to the stop's line and laid it out.
                UiThread.Post(() => WhileBound(next, () => PlaceExceptionCard(at)), DispatcherPriority.Loaded);
            }
        });

    private void PlaceExceptionCard(ThrownAt at)
    {
        if (session.Debug.ExceptionAt != at || Editors.Active is not { } shown || !PathNames.Same(shown.Path, at.Path) || exceptionCard is not null)
        {
            return;
        }
        CodeEditor editor = Editors.CodeEditor;
        TextSnapshot text = editor.Document.Snapshot;
        if (at.Line >= text.LineCount)
        {
            return;
        }
        List<Button> offers = [];
        foreach ((string action, Words title) in ExceptionCard.Offers)
        {
            // Made with each card, so nothing the window keeps holds one gone.
            Button offer = new() { [ShownWords.ContentProperty] = title };
            ActionButtons.Mark(offer, action);
            ActionTips.Set(offer, action, title);
            offer.Click += (_, e) =>
            {
                e.Handled = true;
                Request(action);
            };
            offers.Add(offer);
            exceptionOffers.Add((action, offer));
        }
        ExceptionCard card = new(at.Exception, Bottom.Debug.Console.Links, offers, session.Folder);
        ShowExceptionOffers();
        Bottom.Debug.TimelineChanged += FollowExceptionOffers;
        card.LinkClicked += (_, target) => OpenLink(target);
        exceptionCard = card;
        exceptionLayer = Editors.AssistLayer;
        exceptionLayer.Children.Add(card);
        // Under the line's code, where it starts, the line raised where the card would not fit under it.
        int start = text.GetLineStart(at.Line);
        assist.RoomUnder(card, start);
        int code = start + TextNavigation.IndentOf(text, start).Length;
        assist.PlaceAtLine(card, new Point(editor.PointOf(code).X, editor.PointOf(start).Y), () => CloseExceptionCard());
    }

    /// <summary>Takes the exception card away; whether there was one.</summary>
    private bool CloseExceptionCard()
    {
        if (exceptionCard is null)
        {
            return false;
        }
        exceptionLayer?.Children.Remove(exceptionCard);
        Bottom.Debug.TimelineChanged -= FollowExceptionOffers;
        exceptionOffers.Clear();
        exceptionCard = null;
        exceptionLayer = null;
        return true;
    }

    private void FollowExceptionOffers(object? sender, EventArgs e) => ShowExceptionOffers();

    /// <summary>The card's steps back, each shown while the stop's moments, once read, hold where it goes (<see cref="ToolWindows.DebugModel.ThrowShown"/>).</summary>
    private void ShowExceptionOffers()
    {
        foreach ((string action, Button offer) in exceptionOffers)
        {
            offer.IsVisible = Bottom.Debug.ThrowShown?.Offers(action) == true;
        }
    }
}
