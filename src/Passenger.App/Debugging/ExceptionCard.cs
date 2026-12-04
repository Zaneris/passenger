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

/// <summary>The exception a program stopped on, in a card under the line that threw it: its message whole, wrapping; first
/// the steps back through the moments that led to the throw (<see cref="Offers"/>); then its type, as C# writes it with its
/// full name in its tip, and how it was thrown (unhandled, or where it is caught), each inner exception in turn so, and its
/// stack trace as the debugger read it, each frame's place a link as the console's are (<see cref="ConsoleLinks"/>), its
/// file named from the open folder. Placed at its line as every card is (<see cref="PopupPlacement"/>), held to the
/// editor's width and, where the room under and over the line is short, its height, the rest scrolled.</summary>
internal sealed class ExceptionCard : Border, IGivesWayInHeight, IHeardPopup
{
    private readonly StackPanel parts = new() { Spacing = Gaps.Small };
    private readonly ScrollViewer scroller;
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
            parts.Children.Add(new SelectableWords { Text = message, TextWrapping = TextWrapping.Wrap });
        }
        CopyButton copy = new(SharedWords.Copy) { Classes = { StyleClasses.Link, StyleClasses.Caption }, Text = Whole(details) };
        WrapPanel actions = new() { Orientation = Orientation.Horizontal, ItemSpacing = Gaps.Wide };
        foreach (Button offer in offers)
        {
            offer.Classes.Add(StyleClasses.Link);
            offer.Classes.Add(StyleClasses.Caption);
            actions.Children.Add(offer);
        }
        actions.Children.Add(copy);
        parts.Children.Add(actions);
        thrown = DebugController.Thrown(exception);
        ShownWords.Set(thrownRow, ToolTip.TipProperty, Words.Verbatim(DebugController.FullType(exception)));
        caughtIn = exception.CaughtIn is { } catches ? catches.MethodWords?.Said.Shown ?? catches.Method : null;
        caughtFrame = exception.CaughtIn is { Path: { } path, Line: { } line } caught ? string.Create(CultureInfo.InvariantCulture, $"   at {caught.Method}() in {path}:line {line}") : null;
        parts.Children.Add(thrownRow);
        ShowThrown();
        for (DapExceptionDetails? inner = details?.InnerException?.FirstOrDefault(); inner is not null; inner = inner.InnerException?.FirstOrDefault())
        {
            parts.Children.Add(Caption(DebuggingWords.InnerExceptionCaption));
            string full = inner.FullTypeName ?? inner.TypeName ?? string.Empty;
            string type = TypeNames.Short(full);
            SelectableWords said = new() { Text = string.IsNullOrEmpty(inner.Message) ? type : $"{type}: {inner.Message}", TextWrapping = TextWrapping.Wrap };
            ShownWords.Set(said, ToolTip.TipProperty, Words.Verbatim(full));
            parts.Children.Add(said);
        }
        if (trace.Length > 0)
        {
            parts.Children.Add(Caption(DebuggingWords.StackTraceCaption));
            parts.Children.Add(stack);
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
        scroller = PopupFrame.Scrolled(parts);
        Child = scroller;
    }

    /// <summary>The card's first actions, the steps back through the moments that led to the throw, each run as the window
    /// runs it, by its id and its link's words: shown while the stop's recording holds them (<see cref="ThrowMoments.Offers"/>).</summary>
    public static IReadOnlyList<(string Action, Words Title)> Offers => ThrowMoments.Steps;

    public AutomationControlType Role => AutomationControlType.Group;

    public Words Called { get; }

    /// <summary>A frame's place clicked, to be opened as a console's link is.</summary>
    public event EventHandler<LinkTarget>? LinkClicked;

    /// <summary>What the card says, a line a part: the message, its type and how it was thrown, each inner exception, and
    /// the stack trace's lines.</summary>
    public string Text => string.Join('\n', parts.Children.Select(part => part switch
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

    public void WithinHeight(double room) => scroller.MaxHeight = double.IsInfinity(room) ? double.PositiveInfinity : Math.Max(ListRow.Height * 4, room - Padding.Top - Padding.Bottom);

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
