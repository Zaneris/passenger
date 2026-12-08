using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.CSharp;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Editor;

namespace Passenger.App.Debugging;

/// <summary>The exception a program stopped on, in a card under the line that threw it: its message's first lines, wrapping,
/// the rest a click away (<see cref="WholeMessageLink"/>); first the steps back through the moments that led to the throw
/// (<see cref="Offers"/>), and Close last; then its type, as C# writes it with its full name in its tip, and how it was
/// thrown (unhandled, or where it is caught), each inner exception in turn so, and its stack trace as the debugger read it,
/// each frame's place a link as the console's are (<see cref="ConsoleLinks"/>), its file named from the open folder. Placed
/// at its line as every card is (<see cref="PopupPlacement"/>), held to the editor's width and, where the room under and
/// over the line is short, its height: what follows its actions scrolled first, then its message, its actions in sight.</summary>
internal sealed class ExceptionCard : Border, IGivesWayInHeight, IHeardPopup
{
    /// <summary>How many lines of its message the card shows until the whole message is asked for.</summary>
    private const int FirstLines = 5;

    /// <summary>The least the message and what follows its actions are each lowered to: a few lines to read and scroll.</summary>
    private const double LeastScrolled = ListRow.Height * 3;

    /// <summary>What follows its actions: how it was thrown, its inner exceptions and its stack trace.</summary>
    private readonly StackPanel rest = new() { Spacing = Gaps.Small };

    /// <summary>What scrolls the message, and what scrolls what follows the actions, as the card gives way in height.</summary>
    private readonly ScrollViewer messageScroller;
    private readonly ScrollViewer restScroller;
    private readonly StackPanel stack = new();
    private readonly ConsoleLinks links;
    private readonly string trace;

    /// <summary>The exception's type and how it was thrown, said under its actions (<see cref="DebugController.Thrown"/>).</summary>
    private readonly Words thrown;

    /// <summary>The method whose catch takes the exception, null where none does or none is known.</summary>
    private readonly string? caughtIn;

    /// <summary>The catch's place as a stack frame of it reads, found as a frame's is (<see cref="ConsoleLinks"/>), so the
    /// method named a link to it; null where the debugger could not place the catch.</summary>
    private readonly string? caughtFrame;

    private readonly StackPanel thrownRow = new();

    /// <summary>The open folder, from which a frame's file is named (<see cref="PathNames.Shown"/>).</summary>
    private readonly string? folder;

    /// <summary>The exception's message, its first lines until the whole is asked for; null where it has none.</summary>
    private readonly SelectableWords? message;

    /// <summary>Whether the whole message is shown.</summary>
    private bool messageWhole;

    public ExceptionCard(ExceptionInfoResponse exception, ConsoleLinks links, IReadOnlyList<Button> offers, string? folder)
    {
        this.links = links;
        this.folder = folder;
        Classes.Add(StyleClasses.Popup);
        Padding = PopupFrame.CardInset;
        MaxWidth = PopupFrame.Wide;
        DapExceptionDetails? details = exception.Details;
        string? message = details?.Message ?? exception.Description;
        trace = details?.StackTrace ?? string.Empty;
        Called = DebuggingWords.ThrownCardName;

        // The message first, as what the person stopped to read, then what may be done with it.
        if (!string.IsNullOrEmpty(message))
        {
            this.message = new SelectableWords { Text = message, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = FirstLines };
            // Its rest is a click away, never a tip as long as the message.
            ToolTip.SetServiceEnabled(this.message, false);
        }
        messageScroller = PopupFrame.Scrolled(this.message);
        CopyButton copy = new(SharedWords.Copy) { Classes = { StyleClasses.Link, StyleClasses.Caption }, Text = Whole(details) };
        WrapPanel actions = new() { Orientation = Orientation.Horizontal, ItemSpacing = Gaps.Wide };
        foreach (Button offer in offers)
        {
            offer.Classes.Add(StyleClasses.Link);
            offer.Classes.Add(StyleClasses.Caption);
            actions.Children.Add(offer);
        }
        WholeMessageLink = PopupFrame.Action(DebuggingWords.ShowWholeMessage, () => ShowWholeMessage(!messageWhole));
        WholeMessageLink.IsVisible = false;
        CloseLink = PopupFrame.Action(SharedWords.Close, () => Done?.Invoke(this, EventArgs.Empty));
        actions.Children.Add(WholeMessageLink);
        actions.Children.Add(copy);
        actions.Children.Add(CloseLink);
        thrown = DebugController.Thrown(exception);
        ShownWords.Set(thrownRow, ToolTip.TipProperty, Words.Verbatim(DebugController.FullType(exception)));
        caughtIn = exception.CaughtIn is { } catches ? catches.MethodWords?.Said.Shown ?? catches.Method : null;
        caughtFrame = exception.CaughtIn is { Path: { } path, Line: { } line } caught ? string.Create(CultureInfo.InvariantCulture, $"   at {caught.Method}() in {path}:line {line}") : null;
        rest.Children.Add(thrownRow);
        ShowThrown();
        for (DapExceptionDetails? inner = details?.InnerException?.FirstOrDefault(); inner is not null; inner = inner.InnerException?.FirstOrDefault())
        {
            rest.Children.Add(Caption(DebuggingWords.InnerExceptionCaption));
            string full = inner.FullTypeName ?? inner.TypeName ?? string.Empty;
            string type = TypeNames.Short(full);
            SelectableWords said = new() { Text = string.IsNullOrEmpty(inner.Message) ? type : $"{type}: {inner.Message}", TextWrapping = TextWrapping.Wrap };
            ShownWords.Set(said, ToolTip.TipProperty, Words.Verbatim(full));
            rest.Children.Add(said);
        }
        if (trace.Length > 0)
        {
            rest.Children.Add(Caption(DebuggingWords.StackTraceCaption));
            rest.Children.Add(stack);
            ShowStack();
        }
        if (trace.Length > 0 || caughtFrame is not null)
        {
            // The links the console finds once the disk answers, while the card is shown.
            AttachedToVisualTree += (_, _) =>
            {
                links.Changed += OnLinksChanged;
                ShowStack();
                ShowThrown();
            };
            DetachedFromVisualTree += (_, _) => links.Changed -= OnLinksChanged;
        }
        restScroller = PopupFrame.Scrolled(rest);
        Child = new StackPanel { Spacing = Gaps.Small, Children = { messageScroller, actions, restScroller } };
        messageScroller.IsVisible = this.message is not null;
    }

    /// <summary>The card's first actions, the steps back through the moments that led to the throw, each run as the window
    /// runs it, by its id and its link's words: shown while the stop's recording holds them (<see cref="ThrowMoments.Offers"/>).</summary>
    public static IReadOnlyList<(string Action, Words Title)> Offers => ThrowMoments.Steps;

    public AutomationControlType Role => AutomationControlType.Group;

    public Words Called { get; }

    /// <summary>A frame's place clicked, to be opened as a console's link is.</summary>
    public event EventHandler<LinkTarget>? LinkClicked;

    /// <summary>Close pressed.</summary>
    public event EventHandler? Done;

    /// <summary>The whole message shown or cut to its first lines again, or a run of the stack trace opened or closed: the
    /// card is placed at its line again, so it gives way in height there.</summary>
    public event EventHandler? Refolded;

    /// <summary>The link showing the whole message, or its first lines again; shown while the message has more lines than
    /// those.</summary>
    public Button WholeMessageLink { get; }

    /// <summary>The link closing the card.</summary>
    public Button CloseLink { get; }

    /// <summary>How many lines of the message are shown, as it was last laid out.</summary>
    public int MessageLinesShown => message?.TextLayout.TextLines.Count ?? 0;

    /// <summary>What the card says, a line a part: the message, its type and how it was thrown, each inner exception, and
    /// the stack trace's lines.</summary>
    public string Text => string.Join('\n', new Control?[] { message }.Concat(rest.Children).Select(part => part switch
    {
        TextBlock words => words.Text,
        StackPanel lines => string.Join('\n', lines.Children.Select(Said)),
        _ => null,
    }).OfType<string>());

    /// <summary>The rows of the stack trace's runs of others' frames, each folded or open, in order.</summary>
    public IReadOnlyList<Button> FoldedRuns => [.. stack.Children.OfType<Button>()];

    /// <summary>The links to the frames' places, in the stack trace's order.</summary>
    public IReadOnlyList<Button> FrameLinks => [.. stack.Children.OfType<WrapPanel>().SelectMany(row => row.Children.OfType<Button>())];

    /// <summary>A line of the stack trace as it reads, a run folded as what it stands for.</summary>
    private static string Said(Control line) => line switch
    {
        TextBlock words => words.Text ?? string.Empty,
        Button { Content: ShrinkingRow { Children: [_, TextBlock run] } } => run.Text ?? string.Empty,
        Panel row => string.Concat(row.Children.Select(part => part is Button { Content: TextBlock link } ? link.Text : Said(part))),
        _ => string.Empty,
    };

    /// <summary>What the card shows of the stack trace, a line a frame, each place a link once the disk has said it is there.</summary>
    public IReadOnlyList<string> Frames => [.. trace.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.Length > 0)];

    public void Within(double room) => MaxWidth = Math.Min(PopupFrame.Wide, Math.Max(0, room));

    /// <summary>Held to a room lower than it would be, what follows its actions scrolled first, then its message, each down
    /// to <see cref="LeastScrolled"/>, so its actions stay in sight; as tall as it is of itself in a taller one.</summary>
    public void WithinHeight(double room)
    {
        messageScroller.MaxHeight = double.PositiveInfinity;
        restScroller.MaxHeight = double.PositiveInfinity;
        if (!double.IsFinite(room))
        {
            return;
        }
        Measure(Size.Infinity);
        double lacking = Math.Ceiling(DesiredSize.Height - room);
        foreach (ScrollViewer giving in (ScrollViewer[])[restScroller, messageScroller])
        {
            double tall = giving.DesiredSize.Height;
            double given = Math.Min(Math.Max(0, lacking), Math.Max(0, tall - LeastScrolled));
            if (given > 0)
            {
                giving.MaxHeight = tall - given;
                lacking -= given;
            }
        }
    }

    /// <summary>The link to the whole message offered only while the message is cut short at its first lines, or shown whole.</summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        Size size = base.MeasureOverride(availableSize);
        bool offered = messageWhole || MessageCut;
        if (WholeMessageLink.IsVisible != offered)
        {
            WholeMessageLink.IsVisible = offered;
            size = base.MeasureOverride(availableSize);
        }
        return size;
    }

    /// <summary>Whether the message was cut short at its first lines as it was last laid out: its last line shown ends before
    /// the message does, at a line break or with an ellipsis.</summary>
    private bool MessageCut => message is { Text: { } text } && message.TextLayout.TextLines is { Count: > 0 } lines
        && (lines[^1].HasCollapsed || lines[^1].FirstTextSourceIndex + lines[^1].Length < text.Length);

    /// <summary>The whole message shown, or its first lines again.</summary>
    private void ShowWholeMessage(bool whole)
    {
        messageWhole = whole;
        message!.MaxLines = whole ? 0 : FirstLines;
        messageScroller.Offset = default;
        ShownWords.SetContent(WholeMessageLink, whole ? DebuggingWords.ShowFirstLines : DebuggingWords.ShowWholeMessage);
        Refolded?.Invoke(this, EventArgs.Empty);
    }

    private void OnLinksChanged(object? sender, EventArgs e)
    {
        ShowStack();
        ShowThrown();
    }

    /// <summary>The exception's type and how it was thrown, in the error colour, the method whose catch takes it a link to
    /// the catch once the console finds its place.</summary>
    private void ShowThrown()
    {
        thrownRow.Children.Clear();
        string said = thrown.Shown;
        int at = caughtIn is { Length: > 0 } method ? said.IndexOf(method, StringComparison.Ordinal) : -1;
        if (at < 0 || caughtFrame is null || links.In(caughtFrame).FirstOrDefault(l => l.Target is FileLink) is not { Target: FileLink file } place)
        {
            TextBlock words = new WrappingWords { Classes = { StyleClasses.Error } };
            ShownWords.Set(words, TextBlock.TextProperty, thrown);
            thrownRow.Children.Add(words);
            return;
        }
        Button link = new()
        {
            Classes = { StyleClasses.Link },
            Content = new WrappingWords { Text = caughtIn },
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        ShownWords.Set(link, ToolTip.TipProperty, Words.Verbatim(caughtFrame.Substring(place.Start, place.Length)));
        link.Click += (_, e) =>
        {
            e.Handled = true;
            LinkClicked?.Invoke(this, file);
        };
        thrownRow.Children.Add(new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { Thrown(said[..at]), link, Thrown(said[(at + caughtIn!.Length)..]) },
        });
    }

    /// <summary>Part of how the exception was thrown, in the error colour.</summary>
    private static TextBlock Thrown(string part) => new WrappingWords { Text = part, Classes = { StyleClasses.Error } };

    /// <summary>The link to the catch's place, once the console has found it.</summary>
    public Button? CatchLink => thrownRow.Children.OfType<WrapPanel>().SelectMany(row => row.Children.OfType<Button>()).FirstOrDefault();

    /// <summary>The stack trace's lines as every stack trace is shown (<see cref="ShownStack"/>), in the code's font: each
    /// frame's file named from the open folder, its file and line a link where the console finds one in the line as written,
    /// the place as written whole in its tip, the lines of no code of the person's dimmed, and each run of others' frames
    /// folded into one row, which opens in place, its lines under it, and stays open as the trace is shown again.</summary>
    private void ShowStack()
    {
        stack.Children.Clear();
        IReadOnlyList<string> written = Frames;
        string[] lines = [.. written.Select(line => ShownStack.Named(line, folder))];
        IReadOnlyList<StackRun> runs = ShownStack.Runs(written, line => ShownStack.IsDimmed(line, links));
        int next = 0;
        for (int at = 0; at < lines.Length; at++)
        {
            if (next < runs.Count && runs[next].First == at)
            {
                StackRun run = runs[next++];
                bool open = opened.Contains(at);
                stack.Children.Add(RunRow(run, open, lines));
                if (!open)
                {
                    at += run.Count - 1;
                    continue;
                }
            }
            stack.Children.Add(Line(written[at], lines[at]));
        }
    }

    /// <summary>The runs of the trace opened, by their first line.</summary>
    private readonly HashSet<int> opened = [];

    /// <summary>A run of others' frames folded: its chevron and what it stands for, its lines in its tip; a press opens or
    /// closes it in place.</summary>
    private Button RunRow(StackRun run, bool open, string[] lines)
    {
        void Toggle()
        {
            if (!opened.Remove(run.First))
            {
                opened.Add(run.First);
            }
            ShowStack();
            Refolded?.Invoke(this, EventArgs.Empty);
        }
        RowExpander chevron = new(Toggle) { Expands = true, IsOpen = open };
        TextBlock words = Code(string.Empty);
        ShownWords.Set(words, TextBlock.TextProperty, run.Said);
        Button row = new()
        {
            Classes = { StyleClasses.Link, StyleClasses.Code },
            Content = new ShrinkingRow { Children = { chevron, words } },
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        ShownWords.Set(row, AutomationProperties.NameProperty, run.Said);
        ShownWords.Set(row, ToolTip.TipProperty, Words.Verbatim(string.Join('\n', lines.Skip(run.First).Take(run.Count).Select(line => line.Trim()))));
        row.Click += (_, e) =>
        {
            e.Handled = true;
            Toggle();
        };
        return row;
    }

    /// <summary>A line of the trace as shown: a frame's place a link where the console finds its file in the line as
    /// written, whose path the folder's name of it stands for, else its words, dimmed where it is of no code of the person's.</summary>
    private Control Line(string written, string line)
    {
        if (links.In(written).FirstOrDefault(l => l.Target is FileLink) is not { Target: FileLink file } found)
        {
            TextBlock words = Code(line);
            ListRow.Dim(words, ShownStack.IsStackLine(line));
            return words;
        }
        FoundLink place = ShownStack.Moved(found, written, line);
        Button link = new()
        {
            Classes = { StyleClasses.Link, StyleClasses.Code },
            Content = new WrappingWords { Text = line.Substring(place.Start, place.Length) },
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        ShownWords.Set(link, ToolTip.TipProperty, Words.Verbatim(ConsoleLinks.FramePath(written) is (int at, int length) ? written[at..] : written.Trim()));
        link.Click += (_, e) =>
        {
            e.Handled = true;
            LinkClicked?.Invoke(this, file);
        };
        WrapPanel row = new() { Orientation = Orientation.Horizontal, Children = { Code(line[..place.Start]), link } };
        if (place.Start + place.Length < line.Length)
        {
            row.Children.Add(Code(line[(place.Start + place.Length)..]));
        }
        return row;
    }

    private static TextBlock Code(string text) => new WrappingWords { Text = text, Classes = { StyleClasses.Code } };

    private static TextBlock Caption(Words words)
    {
        TextBlock caption = new() { Classes = { StyleClasses.Caption, StyleClasses.Muted } };
        ShownWords.Set(caption, TextBlock.TextProperty, words);
        return caption;
    }

    /// <summary>The exception as .NET's ToString writes it, its inner exceptions within it, to copy.</summary>
    private static string Whole(DapExceptionDetails? details)
    {
        if (details is null)
        {
            return string.Empty;
        }
        string text = string.IsNullOrEmpty(details.Message) ? details.FullTypeName ?? string.Empty : $"{details.FullTypeName}: {details.Message}";
        if (details.InnerException?.FirstOrDefault() is { } inner)
        {
            text += $"\n ---> {Whole(inner)}\n   --- End of inner exception stack trace ---";
        }
        return string.IsNullOrEmpty(details.StackTrace) ? text : $"{text}\n{details.StackTrace}";
    }
}
