using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Passenger.App.CSharp;
using Passenger.App.Debugging;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App;

/// <summary>The exception a program stopped on, in a card under the line that threw it (<see cref="ExceptionCard"/>): placed
/// once the stop's line is shown in the editor, going with its tab as another is chosen and coming back with it as the
/// person left it, gone as the program goes on or another frame is shown, and at Escape or Close. Its first actions are the
/// steps back through the moments that led to the throw, run as the window runs them.</summary>
public partial class MainWindow
{
    /// <summary>The card of the stop's exception, made as it is first shown; null with none.</summary>
    private ExceptionCard? exceptionCard;

    /// <summary>Where the stop's exception is shown in a card, while its card is to show as its file is the one shown.</summary>
    private ThrownAt? exceptionCardAt;

    /// <summary>The card's steps back, by their actions, shown while the stop's recording holds them.</summary>
    private readonly List<(string Action, Button Offer)> exceptionOffers = [];

    /// <summary>The exception card shown, null with none or while it is away with its tab.</summary>
    public Border? ExceptionCardShown => ShownExceptionCard;

    private ExceptionCard? ShownExceptionCard => exceptionCard is { Parent: not null } shown ? shown : null;

    /// <summary>What the exception card shown says, a line a part (<see cref="ExceptionCard.Text"/>).</summary>
    public string? ExceptionCardText => ShownExceptionCard?.Text;

    /// <summary>The exception card's links to its frames' places.</summary>
    public IReadOnlyList<Button> ExceptionCardLinks => ShownExceptionCard?.FrameLinks ?? [];

    /// <summary>The exception card's rows of its stack trace's runs of others' frames, a press opening or closing one.</summary>
    public IReadOnlyList<Button> ExceptionCardRuns => ShownExceptionCard?.FoldedRuns ?? [];

    /// <summary>The exception card's link to the catch that takes the exception, once its place is found; null without.</summary>
    public Button? ExceptionCardCatchLink => ShownExceptionCard?.CatchLink;

    /// <summary>The exception card's link to its whole message, or to its first lines again (<see cref="ExceptionCard.WholeMessageLink"/>).</summary>
    public Button? ExceptionCardWholeMessage => ShownExceptionCard?.WholeMessageLink;

    /// <summary>The exception card's Close.</summary>
    public Button? ExceptionCardClose => ShownExceptionCard?.CloseLink;

    /// <summary>How many lines of its message the exception card shows (<see cref="ExceptionCard.MessageLinesShown"/>).</summary>
    public int ExceptionCardMessageLines => ShownExceptionCard?.MessageLinesShown ?? 0;

    /// <summary>The card comes back as its file is shown again, once the editor has laid out the file chosen.</summary>
    private void AddExceptionCard() => Editors.ActiveChanged += (_, _) =>
    {
        if (exceptionCardAt is not null)
        {
            UiThread.Post(ShowExceptionCard, DispatcherPriority.Loaded);
        }
    };

    /// <summary>A session's debugger places its stop's exception in the editor while it is the window's.</summary>
    private void BindExceptionCard(ProjectSession next) =>
        next.Debug.ExceptionShown += (_, at) => WhileBound(next, () =>
        {
            CloseExceptionCard();
            exceptionCardAt = at;
            if (at is not null)
            {
                // Once the editor has gone to the stop's line and laid it out.
                UiThread.Post(() => WhileBound(next, ShowExceptionCard), DispatcherPriority.Loaded);
            }
        });

    /// <summary>The stop's exception in its card under its line, while its file is the one shown: the card made as it is first
    /// shown, and the same card, as it was left, as it comes back with its tab.</summary>
    private void ShowExceptionCard()
    {
        if (exceptionCardAt is not { } at)
        {
            return;
        }
        if (session.Debug.ExceptionAt != at)
        {
            CloseExceptionCard();
            return;
        }
        if (Editors.Active is not { } shown || !PathNames.Same(shown.Path, at.Path) || ShownExceptionCard is not null)
        {
            return;
        }
        CodeEditor editor = Editors.CodeEditor;
        TextSnapshot text = editor.Document.Snapshot;
        if (at.Line >= text.LineCount)
        {
            return;
        }
        ExceptionCard card = exceptionCard ??= MadeExceptionCard(at);
        Editors.AssistLayer.Children.Add(card);
        // Under the line's code, where it starts, the line raised where the card would not fit under it.
        assist.RoomUnder(card, text.GetLineStart(at.Line));
        PlaceExceptionCard(card, at);
    }

    private ExceptionCard MadeExceptionCard(ThrownAt at)
    {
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
        card.Done += (_, _) => CloseExceptionCard();
        card.Refolded += (_, _) =>
        {
            if (card == ShownExceptionCard && exceptionCardAt is { } placed)
            {
                PlaceExceptionCard(card, placed);
            }
        };
        return card;
    }

    /// <summary>The card placed under its line's code, where it starts, going with its tab as another is chosen.</summary>
    private void PlaceExceptionCard(ExceptionCard card, ThrownAt at)
    {
        CodeEditor editor = Editors.CodeEditor;
        TextSnapshot text = editor.Document.Snapshot;
        int start = text.GetLineStart(Math.Min(at.Line, text.LineCount - 1));
        int code = start + TextNavigation.IndentOf(text, start).Length;
        assist.PlaceAtLine(card, new Point(editor.PointOf(code).X, editor.PointOf(start).Y), ExceptionCardAway);
    }

    /// <summary>The card gone with its tab, kept as it is to come back with it.</summary>
    private void ExceptionCardAway()
    {
        if (ShownExceptionCard is { } card)
        {
            PopupPlacement.TakeAway(card);
        }
    }

    /// <summary>Escape in a window over which the exception card shows closes it; whether it did.</summary>
    private bool EscapeExceptionCard(TopLevel window) => ShownExceptionCard is { } card && TopLevel.GetTopLevel(card) == window && CloseExceptionCard();

    /// <summary>Takes the exception card away for good, the keys it had going back to the editor; whether it was shown.</summary>
    private bool CloseExceptionCard()
    {
        exceptionCardAt = null;
        if (exceptionCard is not { } card)
        {
            return false;
        }
        bool shown = card.Parent is not null;
        bool hadKeys = card.IsKeyboardFocusWithin;
        PopupPlacement.TakeAway(card);
        Bottom.Debug.TimelineChanged -= FollowExceptionOffers;
        exceptionOffers.Clear();
        exceptionCard = null;
        if (hadKeys)
        {
            Editors.CodeEditor.Focus();
        }
        return shown;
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
