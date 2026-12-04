using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Debugging;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Editor;

namespace Passenger.App.Godot;

/// <summary>A line's pinned errors in a card under the line, opened from its badge: what the last said, how often they came,
/// then Clear Pin, Clear All Pins and Close; each time one came, newest first, when (in the game's time) and what it said;
/// and the chosen one's stack as the debugger's frames are shown (<see cref="FrameRow.View"/>), a frame of the project's
/// own gone to by Enter, a double click or F4, as a time's Enter gives its stack the keys (<see cref="ListKeys.Act"/>).
/// Placed at its line as every card is (<see cref="CSharp.PopupPlacement"/>), heard by a screen reader as the errors at
/// its place, held to the editor's width and, where the room under and over the line is short, its lists lowered.</summary>
public sealed class GodotPinCard : Border, CSharp.IGivesWayInHeight, CSharp.IHeardPopup
{
    /// <summary>How many times its list shows of itself, and how many of a stack's frames.</summary>
    private const int TimesShown = 6;

    private const int FramesShown = 8;

    /// <summary>The fewest rows each list is lowered to.</summary>
    private const int LeastShown = 2;

    /// <summary>The column the times' rows share, as wide as the widest time.</summary>
    private const string TimeColumn = "PinTime";

    private readonly ListBox times;
    private readonly ListBox frames;
    private readonly TextBlock noStack;
    private readonly Func<string, string?> own;

    /// <param name="own">A frame's file (a path, or a <c>res://</c> one) as a file of the project's own, null for any other.</param>
    public GodotPinCard(GodotPin pin, Func<string, string?> own)
    {
        this.own = own;
        Pin = pin;
        Classes.Add(StyleClasses.Popup);
        Padding = PopupFrame.CardInset;
        Width = PopupFrame.Medium;
        string place = string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(pin.Path)}:{pin.Line + 1}");
        string kind = pin.Warnings ? "warned" : "raised";
        Called = GodotWording.PinCardName(kind, place);
        TextBlock title = new WrappingWords { Classes = { StyleClasses.PaneTitle }, Text = pin.Last.Said };
        TextBlock counted = new WrappingWords
        {
            Classes = { StyleClasses.Muted, StyleClasses.Caption },
            [ShownWords.TextProperty] = pin.Earlier > 0 ? GodotWording.PinCountedEarlier(kind, pin.Count, place, pin.Earlier) : GodotWording.PinCounted(kind, pin.Count, place),
        };
        WrapPanel actions = new() { Orientation = Orientation.Horizontal, ItemSpacing = Gaps.Wide };
        actions.Children.Add(Action(GodotWording.ClearPin, () => Cleared?.Invoke(this, false)));
        actions.Children.Add(Action(GodotWording.ClearAllPins, () => Cleared?.Invoke(this, true)));
        actions.Children.Add(Action(SharedWords.Close, () => Done?.Invoke(this, EventArgs.Empty)));
        times = new ListBox { Classes = { StyleClasses.Tree }, Height = ListRow.Height * TimesShown, ItemsSource = pin.Occurrences.Reverse().ToList() };
        Grid.SetIsSharedSizeScope(times, true);
        AutomationProperties.SetLabeledBy(times, counted);
        ReusedRows.Use(times, TimeRow);
        TextBlock stackCaption = new() { Classes = { StyleClasses.Caption, StyleClasses.Muted }, [ShownWords.TextProperty] = DebuggingWords.StackTraceCaption };
        frames = new ListBox { Classes = { StyleClasses.Tree }, MaxHeight = ListRow.Height * FramesShown };
        AutomationProperties.SetLabeledBy(frames, stackCaption);
        ReusedRows.Use(frames, () => FrameRow.View(PlaceOf, _ => Words.Verbatim(string.Empty), _ => { }));
        noStack = new WrappingWords { Classes = { StyleClasses.Muted, StyleClasses.Caption }, [ShownWords.TextProperty] = GodotWording.NoStackSent, IsVisible = false };
        times.SelectionChanged += (_, _) => ShowStack(times.SelectedItem as GodotOccurrence);
        // A time's Enter takes the keys into its stack, at its first frame of the project's; F4 goes there at once.
        ListKeys.Act(times, new ListActs { Open = IntoStack, Source = () => GoTo(FirstOwn(Chosen?.Frames ?? [])) });
        ListKeys.Act(frames, new ListActs { Open = GoToChosen, Source = GoToChosen });
        Child = new StackPanel
        {
            Spacing = Gaps.Small,
            Children =
            {
                title,
                counted,
                actions,
                new Border { Classes = { StyleClasses.Framed }, Child = times },
                stackCaption,
                new Border { Classes = { StyleClasses.Framed }, Child = new Panel { Children = { frames, noStack } } },
            },
        };
        times.SelectedIndex = 0;
    }

    public GodotPin Pin { get; }

    AutomationControlType CSharp.IHeardPopup.Role => AutomationControlType.Group;

    /// <summary>What a screen reader calls it: the errors, or warnings, at its file and line.</summary>
    public Words Called { get; }

    /// <summary>The list of times the errors came, newest first, whose chosen time's stack it shows.</summary>
    public ListBox Times => times;

    /// <summary>The chosen time's stack, a frame a row.</summary>
    public ListBox Stack => frames;

    /// <summary>The times listed, newest first.</summary>
    public IReadOnlyList<GodotOccurrence> Listed => times.ItemsSource as IReadOnlyList<GodotOccurrence> ?? [];

    /// <summary>The chosen time's frames as shown, each its function and its file and line ("_process main.gd:7").</summary>
    public IReadOnlyList<string> Frames => [.. (frames.ItemsSource as IEnumerable<FrameRow> ?? []).Select(row => row.Frame).OfType<DapStackFrame>()
        .Select(frame => $"{frame.Name} {PlaceOf(frame)}")];

    /// <summary>Close pressed.</summary>
    public event EventHandler? Done;

    /// <summary>Clear Pin (false) or Clear All Pins (true) pressed.</summary>
    public event EventHandler<bool>? Cleared;

    /// <summary>A frame of the project's own gone to: its file and line (from one).</summary>
    public event EventHandler<(string Path, int Line)>? FrameChosen;

    /// <summary>A time in the game's own clock, as minutes, seconds and milliseconds since it started.</summary>
    public static string Time(long milliseconds) =>
        string.Create(CultureInfo.InvariantCulture, $"{milliseconds / 60000}:{milliseconds / 1000 % 60:00}.{milliseconds % 1000:000}");

    /// <summary>Held to a room narrower than its own width, its words wrapping and its rows cut shorter; its own width in a
    /// wider one.</summary>
    public void Within(double room) => Width = Math.Min(PopupFrame.Medium, Math.Max(0, room));

    /// <summary>Held to a room lower than it is of itself, its stack giving way first, then its times, each down to
    /// <see cref="LeastShown"/> rows; its own height in a taller one.</summary>
    public void WithinHeight(double room)
    {
        times.Height = ListRow.Height * TimesShown;
        frames.MaxHeight = ListRow.Height * FramesShown;
        if (double.IsPositiveInfinity(room))
        {
            return;
        }
        Measure(Size.Infinity);
        double lacking = DesiredSize.Height - room;
        double least = ListRow.Height * LeastShown;
        double stack = Math.Min(lacking, Math.Max(0, frames.DesiredSize.Height - least));
        frames.MaxHeight = frames.DesiredSize.Height - Math.Max(0, stack);
        times.Height = Math.Max(least, times.Height - Math.Max(0, lacking - stack));
    }

    private GodotOccurrence? Chosen => times.SelectedItem as GodotOccurrence;

    /// <summary>One of the card's actions, a link in its words' size, as an exception card's are.</summary>
    private static Button Action(Words words, Action act)
    {
        Button action = new() { Classes = { StyleClasses.Link, StyleClasses.Caption }, [ShownWords.ContentProperty] = words };
        action.Click += (_, e) =>
        {
            e.Handled = true;
            act();
        };
        return action;
    }

    /// <summary>A frame's file and line as its row shows them.</summary>
    private static string? PlaceOf(DapStackFrame frame) =>
        frame.Source?.Name is { Length: > 0 } file ? string.Create(CultureInfo.InvariantCulture, $"{file}:{frame.Line}") : null;

    /// <summary>A time's stack as the debugger's frames, every frame a row, those of no file of the project's faded.</summary>
    private void ShowStack(GodotOccurrence? occurrence)
    {
        IReadOnlyList<DapStackFrame> stack = [.. (occurrence?.Frames ?? []).Select(f => GodotFrame.DebuggerFrame(f.File, f.Function, f.Line, own(f.File)))];
        frames.ItemsSource = FrameRow.Of(stack, null, all: true);
        frames.IsVisible = stack.Count > 0;
        noStack.IsVisible = occurrence is not null && stack.Count == 0;
    }

    /// <summary>The first frame of the project's own among a time's, where it was raised in the person's code.</summary>
    private (string Path, int Line)? FirstOwn(IReadOnlyList<GodotFrame> stack) =>
        stack.Select(f => (Path: own(f.File), f.Line)).FirstOrDefault(f => f.Path is not null && f.Line > 0) is { Path: { } path } first ? (path, first.Line) : null;

    /// <summary>The chosen time's stack given the keys, its first frame of the project's chosen, else its first.</summary>
    private void IntoStack()
    {
        if (frames.ItemsSource is not IReadOnlyList<FrameRow> rows || rows.Count == 0)
        {
            return;
        }
        int first = rows.ToList().FindIndex(row => row.Frame is { } frame && FrameRow.IsOwn(frame));
        frames.SelectedIndex = Math.Max(0, first);
        ListKeys.Hold(frames);
    }

    private void GoToChosen()
    {
        if (frames.SelectedItem is FrameRow { Frame: { Source.Path: { } path } frame } && frame.Line > 0)
        {
            GoTo((path, frame.Line));
        }
    }

    private void GoTo((string Path, int Line)? place)
    {
        if (place is { } chosen)
        {
            FrameChosen?.Invoke(this, chosen);
        }
    }

    /// <summary>A time's row: when it came, in a column as wide as the widest time, then what it said, cut where the row
    /// is short; a screen reader names it by both.</summary>
    private static Control TimeRow()
    {
        TextBlock when = new() { Classes = { StyleClasses.Muted, StyleClasses.Code }, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        TextBlock said = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = ListRow.Beside };
        Grid.SetColumn(said, 1);
        Grid line = new()
        {
            Height = ListRow.Height,
            Margin = ListRow.Inset,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = TimeColumn }, new ColumnDefinition(GridLength.Star) },
            Children = { when, said },
        };
        return line.Showing<GodotOccurrence>(occurrence =>
        {
            when.Text = Time(occurrence.Milliseconds);
            said.Text = occurrence.Said;
            ShownWords.Set(line, AutomationProperties.NameProperty, Words.Verbatim($"{when.Text} {occurrence.Said}"));
        });
    }
}
