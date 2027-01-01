using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Lsp;

namespace Passenger.App.CSharp;

/// <summary>Where the code assistance's popups sit: on the layer over the active editor's window, placed at a line of
/// the editor and kept inside it however their size changes after (<see cref="Follow"/>), and the one list of choices,
/// search of places (Show Usages') or rename box open at a time, which a press in its window outside it dismisses and
/// whose answer is carried out as background work. Each is what a screen reader meets it as (<see cref="IHeardPopup"/>),
/// keeps the keys it has (<see cref="PopupFrame.HoldKeys"/>), and what it says reaches the reader through the window's
/// <see cref="Announcer"/> (<see cref="Tell"/>).</summary>
internal sealed class PopupPlacement
{
    private readonly AssistContext context;
    private readonly List<Control> cards = [];
    private Canvas layer;
    private Control? modal;

    /// <summary>What undoes what the open modal showed in the editor, run as it closes however it closes.</summary>
    private Action? modalClosed;

    /// <summary>The open modal answered as dismissed, its answer null; null with none open.</summary>
    private Action? dismissed;

    /// <summary>The open modal's window's presses, heard while it is open.</summary>
    private IDisposable? presses;

    /// <summary>Cancelled as the open modal closes, however it closes; null with none open.</summary>
    private CancellationTokenSource? modalOpen;

    public PopupPlacement(AssistContext context, Canvas layer)
    {
        this.context = context;
        this.layer = layer;
    }

    private Passenger.Editor.CodeEditor Editor => context.Editor;

    /// <summary>Where a popup placed at a line of the active editor is held, in its layer's coordinates (<see cref="HeldIn"/>).</summary>
    public Rect Held => HeldIn(Editor, layer);

    /// <summary>The widest a popup placed at a line is shown whole in the editor (<see cref="Place(Control, Point, bool)"/>).</summary>
    public double Widest => Math.Max(0, layer.Bounds.Width - RightEdge);

    /// <summary>The list of choices or the rename box open, null with none.</summary>
    public Control? Modal => modal;

    /// <summary>What a modal's own questions are asked while: until it closes, however it closes, whichever layer it is
    /// moved to meanwhile (<see cref="Place(Control, Point, bool)"/>); cancelled already for one not open.</summary>
    public CancellationToken WhileOpen(Control popup) => modal == popup && modalOpen is { } open ? open.Token : new CancellationToken(canceled: true);

    /// <summary>What the open list of choices (fixes, refactorings, definitions) offers, by its words; empty with none open.</summary>
    public IReadOnlyList<string> Offered => layer.Children.OfType<ChoicePopup>().LastOrDefault()?.Titles ?? [];

    /// <summary>What the list of choices shown says beside each of <see cref="Offered"/>.</summary>
    public IReadOnlyList<string> OfferedDetails => layer.Children.OfType<ChoicePopup>().LastOrDefault()?.Details ?? [];

    /// <summary>What the open list of choices is titled ("Select expression to parenthesize"); null with none open.</summary>
    public string? OfferedTitle => layer.Children.OfType<ChoicePopup>().LastOrDefault()?.Title.Shown;

    /// <summary>A card or list that stays on the layer, hidden until it is shown, and goes with it to another window's; a
    /// card the person moved into goes at Escape there (<paramref name="escaped"/>, as Escape in the editor takes it), and
    /// hidden while it has the keys, it gives them back to the editor.</summary>
    public void Add(Control popup, Action? escaped = null)
    {
        popup.IsVisible = false;
        Heard(popup);
        cards.Add(popup);
        layer.Children.Add(popup);
        // Keys lost while it is hidden were lost by its going, once the focus has settled nowhere.
        popup.PropertyChanged += (_, e) =>
        {
            if (e.Property == Visual.IsVisibleProperty && e.NewValue is false && givers.Contains(popup))
            {
                BesidesFollowGivers();
            }
            else if (e.Property == Visual.IsVisibleProperty && e.NewValue is false && !besideCards.Contains(popup))
            {
                PlaceGivers(popup);
            }
            if (e.Property == InputElement.IsKeyboardFocusWithinProperty && e.NewValue is false && !popup.IsVisible)
            {
                UiThread.Post(() =>
                {
                    if (!popup.IsVisible && TopLevel.GetTopLevel(popup)?.FocusManager?.GetFocusedElement() is null)
                    {
                        Editor.Focus();
                    }
                });
            }
        };
        if (escaped is not null)
        {
            popup.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
                {
                    escaped();
                    e.Handled = true;
                }
            };
        }
    }

    /// <summary>A popup as a screen reader meets it: the role and name it gives (<see cref="IHeardPopup"/>), set only where
    /// they differ, so placing it again costs nothing.</summary>
    private static void Heard(Control popup)
    {
        if (popup is not IHeardPopup heard)
        {
            return;
        }
        if (AutomationProperties.GetControlTypeOverride(popup) != heard.Role)
        {
            AutomationProperties.SetControlTypeOverride(popup, heard.Role);
        }
        if (ShownWords.Of(popup, AutomationProperties.NameProperty) != heard.Called)
        {
            ShownWords.Set(popup, AutomationProperties.NameProperty, heard.Called);
        }
    }

    /// <summary>Tells a screen reader what a popup says (<see cref="Announcer.Tell"/>), words about one thing that changes
    /// (<paramref name="about"/>: a list's choice) in place of those it told before and not yet heard.</summary>
    public void Tell(Words words, Urgency urgency, object about) => Announcer.Of(TopLevel.GetTopLevel(layer))?.Tell(words, urgency, about);

    /// <summary>Whether what a popup last said is yet to be heard (<see cref="Announcer.Gathers"/>).</summary>
    public bool Telling(object about) => Announcer.Of(TopLevel.GetTopLevel(layer))?.Gathers(about) == true;

    /// <summary>Tells a screen reader what changed by itself in a popup, once it has stood (<see cref="Announcer.TellOnceStood"/>).</summary>
    public void TellOnceStood(Func<Words?> words, object about) => Announcer.Of(TopLevel.GetTopLevel(layer))?.TellOnceStood(words, about);

    /// <summary>A list's choice as it is said: its words, its kind where it has one, and where it stands in the list.</summary>
    public static Words Chosen(Words words, Words? kind, int at, int count) =>
        kind is null || kind.IsEmpty ? AssistWords.ChosenItem(words, at + 1, count) : AssistWords.ChosenItemOfKind(words, kind, at + 1, count);

    /// <summary>Whether the modal last asked for was refused to an agent's action, answered as dismissed without showing.</summary>
    private bool refused;

    /// <summary>What runs as the open modal closes, however it closes: what lets go of what it showed or followed; at once
    /// for one refused.</summary>
    public void WhenClosed(Action closed)
    {
        if (refused)
        {
            closed();
            return;
        }
        modalClosed = closed;
    }

    /// <summary>A point of the editor's in the layer's coordinates, the layer spanning every split.</summary>
    public Point InLayer(Point at) => Editor.TranslatePoint(at, layer) ?? at;

    public void Place(Control popup, int offset, bool above) => Place(popup, Editor.PointOf(offset), above);

    /// <summary>Puts a popup under the line at <paramref name="at"/> (its top), or over it when asked or with no room below, inside the
    /// editor, below the bars over it (<see cref="HeldIn"/>). A card, a list of choices, Rename's box or the colour picker (<see
    /// cref="IHeldToEditor"/>) is held to the editor's width (<see cref="Widest"/>); one fitting neither under nor over its line goes where
    /// there is more room, lowered to it where it gives way in height (<see cref="IGivesWayInHeight"/>), and where even lowered it cannot show
    /// whole, over the tool windows around the editor (the window's <c>LineOverflow</c>); else moved in, hiding some of the line.</summary>
    public void Place(Control popup, Point at, bool above)
    {
        MainWindow? window = TopLevel.GetTopLevel(layer) as MainWindow;
        if (cards.Contains(popup) || (window is not null && popup.Parent == window.LineOverflow))
        {
            OnLayer(popup);
        }
        Passenger.Editor.CodeEditor editor = Editor;
        if (!PlaceOn(popup, editor, layer, at, above) && popup is IGivesWayInHeight
            && window?.LineOverflow is { } overflow && layer.TranslatePoint(default, overflow) is { } origin)
        {
            OnLayer(popup, overflow);
            PlaceOn(popup, editor, overflow, at, above, OverWindow(window).Intersect(new Rect(origin.X, 0, layer.Bounds.Width, overflow.Bounds.Height)));
        }
        Follow(popup, () =>
        {
            if (Editor == editor)
            {
                Place(popup, at, above);
            }
        });
        PlaceBesides(popup);
        if (givers.Contains(popup))
        {
            BesidesFollowGivers();
        }
        else
        {
            PlaceGivers(popup);
        }
    }

    /// <summary>Scrolls the active editor up so a popup about to be placed under the line starting at <paramref name="start"/>
    /// fits there whole, the line rising at most to the top of what is in sight, rather than standing over the code above it.</summary>
    public void RoomUnder(Control popup, int start)
    {
        Passenger.Editor.CodeEditor editor = Editor;
        (popup as IHeldToEditor)?.Within(Math.Max(0, HeldIn(editor, layer).Width - RightEdge));
        (popup as IGivesWayInHeight)?.WithinHeight(double.PositiveInfinity);
        double lacking = editor.PointOf(start).Y + editor.LineHeight + LineGap + Measured(popup).Height - editor.Bounds.Height;
        if (lacking > 0)
        {
            editor.ScrollDownKeeping(start, lacking);
        }
    }

    /// <summary>Puts a card under a line of an editor no group shows, a diff's side, as at the active editor's
    /// (<see cref="Place(Control, Point, bool)"/>): on <paramref name="onto"/>, the layer over a diff's own window, else
    /// over the editors.</summary>
    public void Place(Control popup, Passenger.Editor.CodeEditor editor, Canvas? onto, Point at, bool above)
    {
        onto ??= layer;
        OnLayer(popup, onto);
        PlaceOn(popup, editor, onto, at, above);
        Follow(popup, () => Place(popup, editor, onto, at, above));
    }

    /// <summary>Takes a popup away from whichever layer it stands on: the one it was put on, another window's, or the
    /// window's overflow, where it was placed past the editor (<see cref="Place(Control, Point, bool)"/>).</summary>
    public static void TakeAway(Control popup) => (popup.Parent as Panel)?.Children.Remove(popup);

    /// <summary>A card put back on the layer over the editors (<paramref name="onto"/> null), or onto another window's, from
    /// the one it stands on: a card shown over a diff window's side comes back for the editors'. Where it stood placed is
    /// forgotten, as whoever moves it places it anew.</summary>
    public void OnLayer(Control popup, Canvas? onto = null)
    {
        if (placings.TryGetValue(popup, out Placing? placed))
        {
            placed.Again = null;
        }
        onto ??= layer;
        if (popup.Parent != onto)
        {
            TakeAway(popup);
            onto.Children.Add(popup);
        }
    }

    /// <summary>Places a popup at a line on <paramref name="onto"/>, held to <paramref name="held"/> (the editor's rows by
    /// default, <see cref="HeldIn"/>); whether it shows whole there, under or over the line.</summary>
    private bool PlaceOn(Control popup, Passenger.Editor.CodeEditor editor, Canvas onto, Point at, bool above, Rect? held = null)
    {
        Heard(popup);
        PopupFrame.HoldKeys(popup);
        at = editor.TranslatePoint(at, onto) ?? at;
        Rect room = held ?? HeldIn(editor, onto);
        (popup as IHeldToEditor)?.Within(Math.Max(0, room.Width - RightEdge));
        (popup as IGivesWayInHeight)?.WithinHeight(double.PositiveInfinity);
        Size size = Measured(popup);
        double lineHeight = editor.LineHeight;
        double below = at.Y + lineHeight + LineGap;
        double over = at.Y - size.Height - LineGap;
        if (popup is IGivesWayInHeight lowered && over < room.Top && below + size.Height > room.Bottom)
        {
            lowered.WithinHeight(Math.Max(room.Bottom - below, at.Y - LineGap - room.Top));
            size = Measured(popup);
            over = at.Y - size.Height - LineGap;
        }
        // A card more is coming to takes the side it will show whole on, while there is one.
        double coming = (popup as InfoCard)?.Coming ?? 0;
        if (over - coming < room.Top && below + size.Height + coming > room.Bottom)
        {
            coming = 0;
        }
        bool fitsOver = over - coming >= room.Top;
        bool fitsUnder = below + size.Height + coming <= room.Bottom;
        double x = Math.Clamp(at.X - 4, room.Left, Math.Max(room.Left, room.Right - size.Width - RightEdge));
        double y = above ? (fitsOver ? over : below) : (fitsUnder || !fitsOver ? below : over);
        if (popup is IHeldToEditor && !fitsOver && !fitsUnder)
        {
            y = Math.Clamp(room.Bottom - below >= at.Y - room.Top ? below : over, room.Top, Math.Max(room.Top, room.Bottom - size.Height));
        }
        if (givers.Contains(popup))
        {
            y = ClearOfOthers(popup, onto, (at.Y, at.Y + lineHeight), room, new Rect(x, y, size.Width, size.Height));
        }
        Canvas.SetLeft(popup, x);
        Canvas.SetTop(popup, y);
        lines.AddOrUpdate(popup, new StrongBox<(double Y, Rect Room)>((at.Y, room)));
        return fitsOver || fitsUnder;
    }

    /// <summary>More put in a card just placed at a line, away from the line: at its foot under it, at its head over it, its side
    /// and its left kept, so nothing it shows moves. Where it has no room there, one already read (<paramref name="read"/>)
    /// keeps its height, what is added at its foot scrolled to, or is given no more where it is too low to scroll.</summary>
    public void Grow(InfoCard card, bool read, Action<bool> add)
    {
        if (card.Parent is not Visual onto || !lines.TryGetValue(card, out StrongBox<(double Y, Rect Room)>? placed))
        {
            add(false);
            return;
        }
        Rect room = placed.Value.Room;
        (Rect stands, double lineTop, double lineBottom) = StandsAt(card, onto);
        bool over = stands.Y < lineTop;
        double most = over ? lineTop - LineGap - room.Top : room.Bottom - lineBottom - LineGap;
        bool atHead = over && (!read || stands.Height + card.Coming <= most);
        if (over && !atHead && !card.Holds)
        {
            return;
        }
        card.Within(read ? room.Right - RightEdge - stands.X : room.Width - RightEdge);
        add(atHead);
        double height = Measured(card).Height;
        double held = atHead ? most : over ? stands.Height : Math.Max(most, stands.Height);
        if (height > held)
        {
            card.WithinHeight(held);
            height = Measured(card).Height;
        }
        if (atHead)
        {
            Canvas.SetTop(card, Math.Max(room.Top, lineTop - LineGap - height));
        }
        if (!read)
        {
            Canvas.SetLeft(card, Math.Max(room.Left, Math.Min(stands.X, room.Right - RightEdge - card.DesiredSize.Width)));
        }
        if (placings.TryGetValue(card, out Placing? followed))
        {
            followed.Size = card.DesiredSize;
        }
    }

    /// <summary>Where a popup placed at a line of an editor is held, in the coordinates of the layer it is placed on: across
    /// the layer, and down only the editor's own rows, never over the bars above it (its group's tabs, the navigation bar,
    /// a banner, Find) nor below it; the whole layer where the editor is not under it.</summary>
    private static Rect HeldIn(Passenger.Editor.CodeEditor editor, Canvas onto)
    {
        Rect whole = new(onto.Bounds.Size);
        if (editor.TranslatePoint(default, onto) is not { } top)
        {
            return whole;
        }
        double from = Math.Clamp(top.Y, 0, whole.Height);
        double to = Math.Clamp(top.Y + editor.Bounds.Height, from, whole.Height);
        if (TopLevel.GetTopLevel(onto) is MainWindow window && window.LineOverflow.TranslatePoint(default, onto) is { } origin)
        {
            Rect over = OverWindow(window);
            from = Math.Clamp(Math.Max(from, origin.Y + over.Top), 0, whole.Height);
            to = Math.Clamp(Math.Min(to, origin.Y + over.Bottom), from, whole.Height);
        }
        return new Rect(0, from, whole.Width, to - from);
    }

    /// <summary>The popups that give way at their line to every other placed there (<see cref="GivesWayAtLine"/>), and those
    /// of them standing elsewhere than they would alone, moved off another or hidden under it.</summary>
    private readonly HashSet<Control> givers = [];
    private readonly HashSet<Control> moved = [];
    private readonly HashSet<Control> gaveWay = [];

    /// <summary>A popup placed at a line that gives way to the others at it (Parameter Info's card to the completion list):
    /// it takes the other side of its line from them where it shows there whole or given way to its head
    /// (<see cref="IGivesWayToItsHead"/>), ahead of a card beside them (<see cref="PlaceBeside"/>), else waits unseen while
    /// they show, and comes back where it would stand alone as they go.</summary>
    public void GivesWayAtLine(Control popup) => givers.Add(popup);

    /// <summary>Whether a popup that gives way at its line (<see cref="GivesWayAtLine"/>) waits unseen under another.</summary>
    public bool GivesWay(Control popup) => gaveWay.Contains(popup);

    /// <summary>Where a popup that gives way at its line stands, from <paramref name="alone"/>, where it would alone in
    /// <paramref name="room"/>: there where it covers none of the others shown at its line (its top and foot
    /// <paramref name="line"/>), else on the other side of its line, whole where it fits there, else given way to its head
    /// (<see cref="IGivesWayToItsHead"/>), covering none; else there, unseen while they show.</summary>
    private double ClearOfOthers(Control popup, Canvas onto, (double Top, double Bottom) line, Rect room, Rect alone)
    {
        List<Rect> taken = Taken(popup, onto, line.Top);
        bool Clear(Rect at) => !taken.Exists(t => t.Intersects(at));
        bool underLine = alone.Y >= line.Top;
        // The other side of its line, from the line to the room's edge there, and where a popup of a height stands in it.
        double free = underLine ? line.Top - LineGap - room.Top : room.Bottom - line.Bottom - LineGap;
        double TopThere(double height) => underLine ? line.Top - LineGap - height : line.Bottom + LineGap;
        double y = alone.Y;
        bool hidden = false;
        if (!Clear(alone))
        {
            if (alone.Height <= free && Clear(alone.WithY(TopThere(alone.Height))))
            {
                y = TopThere(alone.Height);
            }
            else if (popup is IGivesWayToItsHead head && free > 0)
            {
                head.WithinHeightToHead(free);
                Size lowered = Measured(popup);
                Rect there = new(alone.X, TopThere(lowered.Height), lowered.Width, lowered.Height);
                hidden = lowered.Height > free + 0.5 || !Clear(there);
                y = hidden ? y : there.Y;
            }
            else
            {
                hidden = true;
            }
        }
        if (hidden || y != alone.Y)
        {
            moved.Add(popup);
        }
        else
        {
            moved.Remove(popup);
        }
        if (hidden ? gaveWay.Add(popup) : gaveWay.Remove(popup))
        {
            popup.Opacity = hidden ? 0 : 1;
            popup.IsHitTestVisible = !hidden;
            // A screen reader passes over it while unseen, as over one gone.
            AutomationProperties.SetIsOffscreenBehavior(popup, hidden ? IsOffscreenBehavior.Offscreen : IsOffscreenBehavior.Default);
        }
        return y;
    }

    /// <summary>Where every other popup shown at the line whose top is <paramref name="line"/> stands, in
    /// <paramref name="onto"/>'s coordinates, whichever layer it is on; none that gives way itself, nor a card beside one,
    /// which gives way in its turn (<see cref="PlaceBeside"/>).</summary>
    private List<Rect> Taken(Control popup, Canvas onto, double line)
    {
        List<Rect> taken = [];
        IEnumerable<Control> shown = layer.Children;
        if (TopLevel.GetTopLevel(layer) is MainWindow window && window.LineOverflow != layer)
        {
            shown = shown.Concat(window.LineOverflow.Children);
        }
        foreach (Control other in shown)
        {
            if (other != popup && !givers.Contains(other) && !besideCards.Contains(other) && At(other, onto, line) is { } at)
            {
                taken.Add(at);
            }
        }
        return taken;
    }

    /// <summary>Where a popup shown at the line whose top is <paramref name="line"/> stands, in <paramref name="onto"/>'s
    /// coordinates, whichever layer it is on; null for one hidden, placed at no line or at another.</summary>
    private Rect? At(Control popup, Visual onto, double line)
    {
        if (!popup.IsVisible || popup.Parent is not Visual on || !lines.TryGetValue(popup, out StrongBox<(double Y, Rect Room)>? placed)
            || Math.Abs((on == onto ? placed.Value.Y : on.TranslatePoint(new Point(0, placed.Value.Y), onto)?.Y ?? placed.Value.Y) - line) > 0.5)
        {
            return null;
        }
        Point from = new(Canvas.GetLeft(popup), Canvas.GetTop(popup));
        Point at = on == onto ? from : on.TranslatePoint(from, onto) ?? from;
        return double.IsNaN(at.X) || double.IsNaN(at.Y) ? null : new Rect(at, popup.DesiredSize);
    }

    /// <summary>The popups that give way at their line placed again where <paramref name="by"/>, just placed or gone, now
    /// stands over them, or where they stood elsewhere for another (<see cref="GivesWayAtLine"/>).</summary>
    private void PlaceGivers(Control by)
    {
        foreach (Control giver in givers)
        {
            if (giver.IsVisible && giver.Parent is not null && placings.TryGetValue(giver, out Placing? placed) && placed.Again is { } again
                && (moved.Contains(giver) || (by.IsVisible && StandsOver(by, giver))))
            {
                again();
            }
        }
    }

    /// <summary>Whether one popup stands over another, whichever layers they are on.</summary>
    private static bool StandsOver(Control one, Control other)
    {
        if (one.Parent is not Visual on || other.Parent is not Visual onto)
        {
            return false;
        }
        Point from = new(Canvas.GetLeft(one), Canvas.GetTop(one));
        Point at = on == onto ? from : on.TranslatePoint(from, onto) ?? from;
        return !double.IsNaN(at.X) && !double.IsNaN(at.Y) && new Rect(at, one.DesiredSize)
            .Intersects(new Rect(Canvas.GetLeft(other), Canvas.GetTop(other), other.DesiredSize.Width, other.DesiredSize.Height));
    }

    /// <summary>The size a popup takes as it is now held, laid out again, which every placement reads: a popup on the
    /// layer measured alone keeps the size it was last laid out at where only a part of it changed (a list's rows, a
    /// card's words held to another height), and one placed by that size is laid out at another, so placed again
    /// without end.</summary>
    private static Size Measured(Control popup)
    {
        if (popup.IsAttachedToVisualTree())
        {
            popup.UpdateLayout();
        }
        else
        {
            popup.Measure(Size.Infinity);
        }
        return popup.DesiredSize;
    }

    /// <summary>How each popup placed at a line, or beside another, was placed, to place it so again once its size changes
    /// after (<see cref="Resized"/>): its words landing (an exception's stack trace linked, a card's documentation read) or
    /// a list's rows coming. Kept no longer than the popup, and forgotten as it is moved otherwise (<see cref="OnLayer"/>).</summary>
    private readonly ConditionalWeakTable<Control, Placing> placings = [];

    /// <summary>How a popup was last placed and the size it was placed at, and whether it waits to be placed again.</summary>
    private sealed class Placing
    {
        public Action? Again { get; set; }

        public Size Size { get; set; }

        public bool Waiting { get; set; }

        /// <summary>Whether a popup so placed and laid out at <paramref name="size"/> is to be placed again.</summary>
        public bool Differs(Size size) => Again is not null && (Math.Abs(size.Width - Size.Width) >= 0.5 || Math.Abs(size.Height - Size.Height) >= 0.5);
    }

    /// <summary>A popup just placed by <paramref name="again"/> at the size it measured, followed as its size changes.</summary>
    private void Follow(Control popup, Action again)
    {
        if (!placings.TryGetValue(popup, out Placing? placed))
        {
            placed = new Placing();
            placings.Add(popup, placed);
            popup.SizeChanged += Resized;
        }
        placed.Again = again;
        placed.Size = popup.DesiredSize;
    }

    /// <summary>A popup laid out at another size than it was placed at, placed again as it was once the layout that changed
    /// it is done: under or over its line, moved in and held to the editor as its new size needs.</summary>
    private void Resized(object? sender, SizeChangedEventArgs e)
    {
        if (sender is not Control popup || !placings.TryGetValue(popup, out Placing? placed) || placed.Waiting || !placed.Differs(e.NewSize))
        {
            return;
        }
        placed.Waiting = true;
        UiThread.Post(() =>
        {
            placed.Waiting = false;
            if (placed.Again is { } again && popup.IsVisible && popup.Parent is not null && placed.Differs(popup.Bounds.Size))
            {
                again();
            }
        });
    }

    /// <summary>A card shown beside a popup at its top, on its side of the line it was placed at: inside the editor's rows
    /// over the editors, or over the window (<c>LineOverflow</c>, <see cref="OverWindow"/>), wherever it shows more of
    /// itself, the editor where that is as much and where the popup stands in it. Never over the popup or its line, nor
    /// over a popup giving way at the line that shows (<see cref="GivesWayAtLine"/>), so where even at its least it has no
    /// room on either, hidden until the popup is placed where it has, or that one goes (<see cref="BesideCard"/>).</summary>
    public void PlaceBeside(InfoCard card, Control beside)
    {
        besides.RemoveAll(b => b.Card == card && b.Popup != beside);
        if (besides.Find(b => b.Card == card) is not { } standing)
        {
            standing = new BesideCard(card, beside);
            besides.Add(standing);
        }
        besideCards.Add(card);
        card.IsVisible = true;
        MainWindow? window = TopLevel.GetTopLevel(layer) as MainWindow;
        // Its edge kept from the editor's sides; above and below, the rows whole, as a popup placed at a line has.
        Rect rows = HeldIn(Editor, layer).Deflate(new Thickness(Edge, 0));
        Spot? inEditor = beside.Parent != window?.LineOverflow ? SpotOn(card, beside, layer, rows) : null;
        Spot? overWindow = inEditor is not { ReadsWhole: true } && window is not null ? SpotOn(card, beside, window.LineOverflow, OverWindow(window)) : null;
        Spot? spot = Spot.Better(inEditor, overWindow);
        bool placed = spot is not null;
        if (spot is not null)
        {
            Put(card, spot);
        }
        standing.By = Standing(beside);
        standing.Waiting = !placed;
        standing.GaveWay = givers.Any(Shown);
        if (!placed)
        {
            card.IsVisible = false;
            return;
        }
        Follow(card, () =>
        {
            if (beside.IsVisible && beside.Parent is not null)
            {
                PlaceBeside(card, beside);
            }
        });
    }

    /// <summary>The cards ever placed beside a popup (<see cref="PlaceBeside"/>), which no popup giving way at its line
    /// gives way to.</summary>
    private readonly HashSet<Control> besideCards = [];

    /// <summary>Whether a popup that gives way at its line shows, neither hidden nor waiting unseen.</summary>
    private bool Shown(Control giver) => giver.IsVisible && giver.Parent is not null && !gaveWay.Contains(giver);

    /// <summary>Whether the cards beside popups are being placed again for a popup that gives way at its line.</summary>
    private bool following;

    /// <summary>The cards beside popups placed again as a popup that gives way at its line is placed or goes: one it now
    /// stands over, and one that waits for room or stood where it gave way to one, which may now have more.</summary>
    private void BesidesFollowGivers()
    {
        if (following)
        {
            return;
        }
        following = true;
        try
        {
            foreach (BesideCard standing in besides.ToList())
            {
                if (besides.Contains(standing) && standing.Popup.IsVisible && standing.Popup.Parent is not null
                    && (standing.Waiting || standing.GaveWay || givers.Any(giver => Shown(giver) && StandsOver(giver, standing.Card))))
                {
                    PlaceBeside(standing.Card, standing.Popup);
                }
            }
        }
        finally
        {
            following = false;
        }
    }

    /// <summary>Where a card would stand beside a popup: on which canvas, held to what width and height, how much of itself
    /// it shows there (<see cref="Tried"/>), how many more parts of its code it breaks there than at its own width
    /// (<see cref="InfoCard.CodeLinesBroken"/>), and its place there by the size it is laid out at.</summary>
    private sealed record Spot(Canvas Onto, double Wide, double High, double Shown, int Cut, Func<Size, Point> At)
    {
        /// <summary>Whether the card shows all of itself there, its code as it reads at its own width.</summary>
        public bool ReadsWhole => Shown >= 1 && Cut <= 0;

        /// <summary>The better of two places, the first where they are alike: one the card reads whole at, else the one that
        /// shows more of it, else the one that breaks fewer parts of its code.</summary>
        public static Spot? Better(Spot? first, Spot? second) => first is null ? second
            : second is not null && (second.ReadsWhole, second.Shown, -second.Cut).CompareTo((first.ReadsWhole, first.Shown, -first.Cut)) > 0 ? second : first;
    }

    /// <summary>A card put where <paramref name="spot"/> says, laid out there once.</summary>
    private void Put(InfoCard card, Spot spot)
    {
        OnLayer(card, spot.Onto);
        Fits(card, spot.Wide, spot.High);
        Point at = spot.At(card.DesiredSize);
        Canvas.SetLeft(card, at.X);
        Canvas.SetTop(card, at.Y);
    }

    /// <summary>Where a card would stand beside a popup on <paramref name="onto"/>, held to <paramref name="held"/>: to the
    /// popup's right where it fits whole, else to the side with more room, narrowed so its words wrap and its code breaks; or
    /// over or under the popup and its line, as wide as the room allows, where that is the better of the two
    /// (<see cref="Spot.Better"/>); lowered where taller than its room, its words scrolling. Tried by measure alone, so the card
    /// is laid out only where it is put; null where it has no room.</summary>
    private Spot? SpotOn(InfoCard card, Control beside, Canvas onto, Rect held)
    {
        card.Within(double.PositiveInfinity);
        card.WithinHeight(double.PositiveInfinity);
        double width = Remeasured(card).Width;
        int broken = card.CodeLinesBroken;
        Rect room = held;
        (Rect popup, double lineTop, double lineBottom) = StandsAt(beside, onto);
        (double left, double top) = (popup.X, popup.Y);
        bool belowLine = top >= lineTop;
        double toRight = room.Right - (left + popup.Width + Gap);
        double toLeft = left - Gap - room.X;
        bool right = width <= toRight || (width > toLeft && toRight >= toLeft);
        double side = right ? toRight : toLeft;
        // Beside the popup, on its side of the line: from the line down where the popup stands under it, else up from it.
        double fromTop = belowLine ? lineBottom + LineGap : room.Y;
        double toBottom = belowLine ? room.Bottom : lineTop - LineGap;
        // Over or under the popup and its line together, a popup's gap from the popup and a line's from the line.
        double bandTop = Math.Min(top, lineTop);
        double bandBottom = Math.Max(top + popup.Height, lineBottom);
        double under = room.Bottom - bandBottom - (belowLine ? Gap : LineGap);
        double over = bandTop - room.Y - (belowLine ? LineGap : Gap);
        // Where a popup giving way at the line shows (Parameter Info, on the line's other side), the card does not.
        List<Rect> giving = [.. givers.Where(Shown).Select(giver => At(giver, onto, lineTop)).OfType<Rect>()];
        bool Open(double x, double y, double wide, double high) => !giving.Exists(g => g.Intersects(new Rect(x, y, Math.Max(0, wide), Math.Max(0, high))));
        under = Open(room.X, room.Bottom - under, room.Width, under) ? under : 0;
        over = Open(room.X, room.Y, room.Width, over) ? over : 0;
        bool besideOpen = Open(right ? left + popup.Width + Gap : room.X, fromTop, side, toBottom - fromTop);
        Spot? atSide = besideOpen && (width <= side || side >= LeastBeside) && Tried(card, side, toBottom - fromTop) is { } shown
            ? new Spot(onto, side, toBottom - fromTop, shown, card.CodeLinesBroken - broken, size =>
                new Point(right ? left + popup.Width + Gap : left - Gap - size.Width, Math.Max(fromTop, Math.Min(top, toBottom - size.Height))))
            : null;
        Spot? band = atSide is not { ReadsWhole: true } && Math.Max(under, over) > 0 && Tried(card, room.Width, Math.Max(under, over)) is { } banded
            ? new Spot(onto, room.Width, Math.Max(under, over), banded, card.CodeLinesBroken - broken, size =>
                new Point(Math.Clamp(left, room.X, Math.Max(room.X, room.Right - size.Width)), size.Height <= under ? room.Bottom - under : room.Y + over - size.Height))
            : null;
        return Spot.Better(atSide, band);
    }

    /// <summary>How much of itself a card held to <paramref name="wide"/> would show in <paramref name="high"/>, lowered to it
    /// as far as it gives way, by measure alone: its height there over its whole height at that width; null where it would
    /// not fit.</summary>
    private static double? Tried(InfoCard card, double wide, double high)
    {
        card.Within(wide);
        card.WithinHeight(double.PositiveInfinity);
        double whole = Remeasured(card).Height;
        if (whole > high)
        {
            card.WithinHeight(high);
            Remeasured(card);
        }
        return card.DesiredSize.Height <= high + 0.5 ? Math.Min(1, card.DesiredSize.Height / Math.Max(1, whole)) : null;
    }

    /// <summary>A card measured afresh, every part of it, without being laid out, so trying it at a size moves nothing.</summary>
    private static Size Remeasured(Control card)
    {
        foreach (Layoutable part in card.GetVisualDescendants().OfType<Layoutable>())
        {
            part.InvalidateMeasure();
        }
        card.InvalidateMeasure();
        card.Measure(Size.Infinity);
        return card.DesiredSize;
    }

    /// <summary>The room a popup placed at a line, or beside one, stands in, in its window's coordinates: over the window
    /// where it stands there (<see cref="OverWindow"/>), else the editor's rows (<see cref="HeldIn"/>).</summary>
    public Rect? RoomOf(Control popup)
    {
        if (TopLevel.GetTopLevel(layer) is not MainWindow window)
        {
            return null;
        }
        (Visual on, Rect room) = popup.Parent == window.LineOverflow ? (window.LineOverflow, OverWindow(window)) : ((Visual)layer, HeldIn(Editor, layer));
        return on.TranslatePoint(room.Position, window) is { } at ? new Rect(at, room.Size) : null;
    }

    /// <summary>Where a popup stands over the window (its <c>LineOverflow</c>): between the tool windows' stripes and the
    /// title and status bars, kept <see cref="WindowGap"/> from each.</summary>
    private static Rect OverWindow(MainWindow window)
    {
        Canvas overflow = window.LineOverflow;
        Docking.DockHost dock = window.DockHost;
        double left = dock.TranslatePoint(new Point(dock.LeftStripeWidth, 0), overflow)?.X ?? 0;
        double right = dock.TranslatePoint(new Point(dock.Bounds.Width - dock.RightStripeWidth, 0), overflow)?.X ?? overflow.Bounds.Width;
        return new Rect(left, 0, Math.Max(0, right - left), overflow.Bounds.Height).Deflate(WindowGap);
    }

    /// <summary>Where a popup placed at a line stands on <paramref name="onto"/>, and its line's top and foot there, from
    /// the layer the popup is on; one placed at no line is taken to stand under one just above it.</summary>
    private (Rect Popup, double LineTop, double LineBottom) StandsAt(Control popup, Visual onto)
    {
        Visual? on = popup.Parent as Visual;
        Point Moved(Point at) => on is not null && on != onto && on.TranslatePoint(at, onto) is { } here ? here : at;
        Rect stands = new(Moved(new Point(Canvas.GetLeft(popup), Canvas.GetTop(popup))), popup.Bounds.Width > 0 ? popup.Bounds.Size : Measured(popup));
        double lineTop = lines.TryGetValue(popup, out StrongBox<(double Y, Rect Room)>? line) ? Moved(new Point(0, line.Value.Y)).Y : stands.Y - LineGap;
        return (stands, lineTop, line is null ? lineTop : lineTop + Editor.LineHeight);
    }

    /// <summary>A card shown beside a popup (<see cref="PlaceBeside"/>) hidden, and no longer placed with it.</summary>
    public void HideBeside(InfoCard card)
    {
        card.IsVisible = false;
        besides.RemoveAll(b => b.Card == card);
    }

    /// <summary>Whether a card shown beside a popup waits hidden for room there (<see cref="PlaceBeside"/>).</summary>
    public bool WaitsBeside(InfoCard card) => besides.Exists(b => b.Card == card && b.Waiting);

    /// <summary>Each card shown beside a popup, from <see cref="PlaceBeside"/> until <see cref="HideBeside"/>: placed again
    /// as the popup, placed again, comes over it or its line, and where it has no room, waiting hidden until the popup
    /// stands elsewhere or at another size (<see cref="PlaceBesides"/>).</summary>
    private readonly List<BesideCard> besides = [];

    private sealed class BesideCard(InfoCard card, Control popup)
    {
        public InfoCard Card { get; } = card;

        public Control Popup { get; } = popup;

        /// <summary>Where the popup stood as the card was last placed beside it.</summary>
        public (Visual? On, Rect At) By { get; set; }

        /// <summary>Whether it waits hidden for room beside the popup.</summary>
        public bool Waiting { get; set; }

        /// <summary>Whether a popup giving way at the line showed as it was last placed, so it stood clear of it.</summary>
        public bool GaveWay { get; set; }
    }

    /// <summary>Where a popup stands: the layer it is on, its place there and the size it is laid out at.</summary>
    private static (Visual? On, Rect At) Standing(Control popup) =>
        (popup.Parent as Visual, new Rect(new Point(Canvas.GetLeft(popup), Canvas.GetTop(popup)), popup.DesiredSize));

    /// <summary>The card beside a popup just placed, placed again where the popup or its line now stands under it, or
    /// where it waits for room and the popup stands otherwise than it did.</summary>
    private void PlaceBesides(Control popup)
    {
        for (int i = besides.Count - 1; i >= 0; i--)
        {
            if (i < besides.Count && besides[i] is { } standing && standing.Popup == popup
                && (standing.Waiting ? standing.By != Standing(popup) : Covers(standing.Card, popup)))
            {
                PlaceBeside(standing.Card, popup);
            }
        }
    }

    /// <summary>Whether a card stands over a popup or across its line.</summary>
    private bool Covers(InfoCard card, Control popup)
    {
        (Rect stands, double lineTop, double lineBottom) = StandsAt(popup, card.Parent as Visual ?? layer);
        Rect shown = new(new Point(Canvas.GetLeft(card), Canvas.GetTop(card)), card.Bounds.Size);
        return shown.Intersects(stands) || (shown.Top < lineBottom && shown.Bottom > lineTop);
    }

    /// <summary>A card held to <paramref name="wide"/> and lowered to <paramref name="high"/> as far as it gives way, laid out so.</summary>
    private static void Fits(InfoCard card, double wide, double high)
    {
        card.Within(wide);
        card.WithinHeight(double.PositiveInfinity);
        if (Measured(card).Height > high)
        {
            card.WithinHeight(high);
            Measured(card);
        }
    }

    /// <summary>How far a popup placed at a line keeps from the editor's right edge.</summary>
    private const double RightEdge = 8;

    /// <summary>How far a popup placed at a line, and a card beside it, keeps from the line.</summary>
    private const double LineGap = Gaps.Hair;

    /// <summary>How far a card sits from the popup it describes, and from the editor's edge.</summary>
    private const double Gap = Gaps.Tight;

    /// <summary>How far a popup standing over the window keeps from its edges and bars (<see cref="OverWindow"/>).</summary>
    private const double WindowGap = Gaps.Normal;
    private const double Edge = 4;

    /// <summary>The narrowest a card beside a popup is made, its words a few to a line; narrower, it goes over or under it.</summary>
    private const double LeastBeside = 200;

    /// <summary>The room a card beside a popup against the editor's edge takes on the popup's other side, at its narrowest:
    /// the card, its gap from the popup and its own from the editor's edge.</summary>
    public const double BesideRoom = LeastBeside + Gap + Edge;

    /// <summary>The top of the line each popup placed at a line was placed at, in the layer's coordinates, kept no longer
    /// than the popup.</summary>
    private readonly ConditionalWeakTable<Control, StrongBox<(double Y, Rect Room)>> lines = [];

    /// <summary>The popups go to the layer over the active editor's window, an editor window's when it has the active
    /// group, since a popup is placed in its layer's coordinates and one window's cannot reach another's.</summary>
    public void FollowLayer()
    {
        if (context.Editors.AssistLayer == layer)
        {
            return;
        }
        layer = context.Editors.AssistLayer;
        foreach (Control popup in cards)
        {
            OnLayer(popup);
        }
    }

    public void ShowModal(ChoicePopup popup, int offset, Words what, Func<Choice?, Task> done) => ShowModal(popup, Editor.PointOf(offset), what, done);

    /// <summary>A list of choices opened under the line whose top is at a point of the editor, at the point's left.</summary>
    public void ShowModal(ChoicePopup popup, Point at, Words what, Func<Choice?, Task> done)
    {
        if (!OpenedModal(popup, at, above: false, what, done))
        {
            return;
        }
        popup.Done += (_, choice) => IdeErrors.Observe(Carried(what, () => done(choice)));
        // Its choice is said as completion's is: by its title as it opens, and at once as the keys move it.
        ListHearing own = hearing = new ListHearing(this, popup, () => modal == popup ? popup.Titles.Count : 0);
        TellTitled(popup);
        if (popup.Note is { } note)
        {
            Tell(note, Urgency.Polite, note);
        }
        popup.Moved += (_, _) =>
        {
            if (popup.ChosenAt >= 0)
            {
                own.Tell(() => ChoiceSaid(popup), Urgency.Assertive);
            }
        };
        popup.Narrowing += (_, _) =>
        {
            if (popup.Parent is Visual onto && StandsAt(popup, onto) is var (stands, lineTop, _) && stands.Y < lineTop)
            {
                popup.KeepHeight();
            }
        };
        popup.Narrowed += (_, _) =>
        {
            own.Typed();
            if (popup.ChosenAt < 0)
            {
                Tell(popup.FoundSaid, Urgency.Assertive, popup);
            }
        };
    }

    /// <summary>What a screen reader hears of the list of choices last opened.</summary>
    private ListHearing? hearing;

    /// <summary>More choices added at the end of a list while it is the modal open, where it stands: under its line it grows
    /// down as far as the editor's rows go, over its line it keeps its height.</summary>
    public void Join(ChoicePopup popup, IReadOnlyList<Choice> more)
    {
        if (modal != popup || popup.Parent is not Visual onto || !lines.TryGetValue(popup, out StrongBox<(double Y, Rect Room)>? placed))
        {
            return;
        }
        (Rect stands, double lineTop, _) = StandsAt(popup, onto);
        Choice? chosen = popup.Chosen;
        popup.Add(more, stands.Y < lineTop ? stands.Height : placed.Value.Room.Bottom - stands.Y);
        TellChanged(popup, chosen);
    }

    /// <summary>Choices taken out of a list while it is the modal open.</summary>
    public void TakeOut(ChoicePopup popup, IReadOnlyCollection<object> gone)
    {
        if (modal != popup)
        {
            return;
        }
        Choice? chosen = popup.Chosen;
        popup.Remove(gone);
        TellChanged(popup, chosen);
    }

    /// <summary>A list whose rows came or went by themselves: another choice than <paramref name="before"/> is said under its
    /// title as it opens is, the same one left as heard (<see cref="ListHearing.Changed"/>).</summary>
    private void TellChanged(ChoicePopup popup, Choice? before)
    {
        if (before is not null && ReferenceEquals(popup.Chosen, before))
        {
            hearing?.Changed();
            return;
        }
        TellTitled(popup);
    }

    /// <summary>A list's title and the choice it has selected, said when the reader is free.</summary>
    private void TellTitled(ChoicePopup popup)
    {
        if (popup.ChosenAt >= 0)
        {
            hearing?.Tell(() => Clauses.Beside(popup.Title, ChoiceSaid(popup)), Urgency.Polite);
        }
    }

    private static Words ChoiceSaid(ChoicePopup popup) =>
        Chosen(Words.Verbatim(popup.Titles[popup.ChosenAt]), Words.Verbatim(popup.Details[popup.ChosenAt]), popup.ChosenAt, popup.Titles.Count);

    /// <summary>A search popup of places opened under the line whose top is at a point of the editor (Show Usages'), as a
    /// list of choices opens there: the row chosen handed on, or null where it was given up.</summary>
    public void ShowModal<T>(SearchPopup<T> popup, Point at, Words what, Action<T?> done) where T : class
    {
        if (!OpenedModal<T>(popup, at, above: false, what, Answered))
        {
            return;
        }
        popup.Done += (_, chosen) => IdeErrors.Observe(Carried(what, () => Answered(chosen)));

        Task Answered(T? chosen)
        {
            done(chosen);
            return Task.CompletedTask;
        }
    }

    public void ShowModal(RenameBox box, int offset, Func<string?, Task> done)
    {
        Words renaming = ActionTitles.Rename.TrimmedEnd('…');
        if (!OpenedModal(box, Editor.PointOf(offset), above: true, renaming, done))
        {
            return;
        }
        box.Done += (_, name) => IdeErrors.Observe(Carried(renaming, () => done(name)));
    }

    /// <summary>A modal popup opened and placed at a line, its dismissal carried to <paramref name="done"/> as no answer;
    /// false where it is refused (<see cref="Refused"/>), so no more is made of it.</summary>
    private bool OpenedModal<T>(Control popup, Point at, bool above, Words what, Func<T?, Task> done) where T : class
    {
        if (Refused(what, () => done(null)))
        {
            return false;
        }
        Open(popup, () => IdeErrors.Observe(Carried(what, () => done(null))));
        Place(popup, at, above);
        return true;
    }

    /// <summary>Whether a modal an agent's action asks for, which would take the person's keys, is refused
    /// (<see cref="AgentAsks.Refused"/>): answered at once as dismissed, as Escape answers it, any modal open left open.</summary>
    private bool Refused(Words what, Func<Task> dismissed)
    {
        refused = AgentAsks.Refused();
        if (refused)
        {
            IdeErrors.Observe(Carried(what, dismissed, closeModal: false));
        }
        return refused;
    }

    /// <summary>A modal on the layer in place of any open, its window's presses heard.</summary>
    private void Open(Control popup, Action dismiss)
    {
        CloseModal();
        modal = popup;
        modalOpen = new CancellationTokenSource();
        dismissed = dismiss;
        layer.Children.Add(popup);
        presses = TopLevel.GetTopLevel(layer)?.AddDisposableHandler(InputElement.PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    /// <summary>Answers the modal open in a window as dismissed, as Escape there does, wherever the keys are in it, the letters
    /// typed on a list of choices taken back first; false with none open there.</summary>
    public bool Dismiss(TopLevel window)
    {
        if (modal is null || dismissed is not { } dismiss || TopLevel.GetTopLevel(modal) != window)
        {
            return false;
        }
        if (modal is ChoicePopup { } list && list.Widen())
        {
            return true;
        }
        dismiss();
        return true;
    }

    /// <summary>A press in the modal's window outside it dismisses it, then goes on to what it was made on: the caret
    /// placed, a tool window's row chosen. A press over the modal is its own, though a menu's layer over the window takes it.</summary>
    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (modal is { } open && !(e.Source is Visual pressed && (pressed == open || open.IsVisualAncestorOf(pressed)))
            && !new Rect(open.Bounds.Size).Contains(e.GetPosition(open)))
        {
            dismissed?.Invoke();
        }
    }

    /// <summary>What a modal's answer does (a fix chosen, a new name), carried out as background work. A failure of the
    /// server's, or an edit the disk refused, is said in the status bar, should the work not say it itself; anything else
    /// is the IDE's own bug, reported as an IDE error rather than lost in the event's handler.</summary>
    public async Task Carried(Words what, Func<Task> done, bool closeModal = true)
    {
        if (closeModal)
        {
            CloseModal();
        }
        using IDisposable held = BackgroundWork.Scope();
        try
        {
            await done();
        }
        catch (LanguageServerFailed failed)
        {
            context.Failed(what, failed);
        }
        catch (WorkspaceEditFailed failed)
        {
            context.Say(SharedWords.Failed(what, failed.Why));
        }
        catch (Exception error)
        {
            IdeErrors.Report(error);
        }
    }

    public void CloseModal()
    {
        if (modal is not null)
        {
            bool keysElsewhere = KeysElsewhere(modal);
            TakeAway(modal);
            modal = null;
            if (!keysElsewhere)
            {
                Editor.Focus();
            }
        }
        dismissed = null;
        presses?.Dispose();
        presses = null;
        Action? closed = modalClosed;
        modalClosed = null;
        closed?.Invoke();
        CancellationTokenSource? asking = modalOpen;
        modalOpen = null;
        asking?.Cancel();
    }

    /// <summary>Whether an element of the modal's window other than the modal has the keys, which keep them as it closes;
    /// those the modal had go back to the editor.</summary>
    private static bool KeysElsewhere(Control open) =>
        TopLevel.GetTopLevel(open) is { } window && window.FocusManager?.GetFocusedElement() is Visual focused
        && focused != window && focused != open && !open.IsVisualAncestorOf(focused);
}

/// <summary>A popup placed at a line as a screen reader meets it, given it as it is put on the layer or placed
/// (<see cref="PopupPlacement.Place(Control, Point, bool)"/>): what kind of thing it is, and what it is called.</summary>
internal interface IHeardPopup
{
    AutomationControlType Role { get; }

    Words Called { get; }
}

/// <summary>A popup placed at a line that is held to the editor (<see cref="PopupPlacement.Place(Control, Point, bool)"/>):
/// narrowed to its width, and moved in to show whole where it fits neither under nor over its line.</summary>
internal interface IHeldToEditor
{
    /// <summary>Held to a room narrower than it would be; as wide as it is of itself in a wider one.</summary>
    void Within(double room);
}

/// <summary>A popup held to the editor that gives way in height too where it fits neither under nor over its line
/// (<see cref="PopupPlacement.Place(Control, Point, bool)"/>): lowered to the room on the side with more, so it shows
/// there whole and covers none of the line.</summary>
internal interface IGivesWayInHeight : IHeldToEditor
{
    /// <summary>Held to a room lower than it would be, as far as it can give way; as tall as it is of itself in a taller
    /// one.</summary>
    void WithinHeight(double room);
}

/// <summary>A popup giving way at its line (<see cref="PopupPlacement.GivesWayAtLine"/>) that, on the other side of its line
/// from the others there, gives way further than in height alone where it would not show whole: down to its head (Parameter
/// Info's signature chosen), so it stays in sight wherever that fits.</summary>
internal interface IGivesWayToItsHead : IGivesWayInHeight
{
    /// <summary>Held to a room lower than <see cref="IGivesWayInHeight.WithinHeight"/> holds it in, what lies under its head
    /// left out as far as it takes; as that holds it in a taller one.</summary>
    void WithinHeightToHead(double room);
}
