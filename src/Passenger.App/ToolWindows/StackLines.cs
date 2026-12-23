using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.ToolWindows;

/// <summary>A stack trace's lines as every stack trace is shown (<see cref="ShownStack"/>), in the code's font, one view
/// wherever a trace is read (an exception's card, a log's exception): each frame's file named from the open folder, its file
/// and line a link where the console finds one in the line as written, the place as written whole in its tip, the lines of
/// no code of the person's dimmed, and each run of others' frames folded into one row, which opens in place, its lines
/// under it, and stays open as the trace is shown again. Its links are found again as the disk answers while it is shown.</summary>
public sealed class StackLines : StackPanel
{
    private readonly ConsoleLinks links;
    private readonly Func<string?> folder;

    /// <summary>The runs of the trace opened, by their first line.</summary>
    private readonly HashSet<int> opened = [];

    private IReadOnlyList<string> written = [];

    /// <param name="links">What finds a frame's file, the console's own where the trace came through one.</param>
    /// <param name="folder">The open folder, from which a frame's file is named (<see cref="PathNames.Shown"/>).</param>
    public StackLines(ConsoleLinks links, Func<string?> folder)
    {
        this.links = links;
        this.folder = folder;
        AttachedToVisualTree += (_, _) =>
        {
            links.Changed += OnLinksChanged;
            Show();
        };
        DetachedFromVisualTree += (_, _) => links.Changed -= OnLinksChanged;
    }

    /// <summary>A frame's place clicked, to be opened as a console's link is.</summary>
    public event EventHandler<LinkTarget>? LinkClicked;

    /// <summary>A run of the trace opened or closed, so what holds it is laid out again.</summary>
    public event EventHandler? Refolded;

    /// <summary>The trace's lines as written, a line a frame, the empty ones left out.</summary>
    public IReadOnlyList<string> Written => written;

    /// <summary>The rows of the trace's runs of others' frames, each folded or open, in order.</summary>
    public IReadOnlyList<Button> FoldedRuns => [.. Children.OfType<Button>()];

    /// <summary>The links to the frames' places, in the trace's order.</summary>
    public IReadOnlyList<Button> FrameLinks => [.. Children.OfType<WrapPanel>().SelectMany(row => row.Children.OfType<Button>())];

    /// <summary>What it shows, a line a row, a run folded as what it stands for.</summary>
    public string Text => string.Join('\n', Children.Select(Said));

    /// <summary>Shows the trace <paramref name="trace"/> writes, its runs folded again.</summary>
    public void Show(string trace)
    {
        written = [.. trace.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.Length > 0)];
        opened.Clear();
        Show();
    }

    private void OnLinksChanged(object? sender, EventArgs e) => Show();

    private void Show()
    {
        Children.Clear();
        string[] lines = [.. written.Select(line => ShownStack.Named(line, folder()))];
        IReadOnlyList<StackRun> runs = ShownStack.Runs(written, line => ShownStack.IsDimmed(line, links));
        int next = 0;
        for (int at = 0; at < lines.Length; at++)
        {
            if (next < runs.Count && runs[next].First == at)
            {
                StackRun run = runs[next++];
                bool open = opened.Contains(at);
                Children.Add(RunRow(run, open, lines));
                if (!open)
                {
                    at += run.Count - 1;
                    continue;
                }
            }
            Children.Add(Line(written[at], lines[at]));
        }
    }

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
            Show();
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

    /// <summary>A line of the trace as it reads, a run folded as what it stands for.</summary>
    public static string Said(Control line) => line switch
    {
        TextBlock words => words.Text ?? string.Empty,
        Button { Content: ShrinkingRow { Children: [_, TextBlock run] } } => run.Text ?? string.Empty,
        Panel row => string.Concat(row.Children.Select(part => part is Button { Content: TextBlock link } ? link.Text : Said(part))),
        _ => string.Empty,
    };

    private static TextBlock Code(string text) => new WrappingWords { Text = text, Classes = { StyleClasses.Code } };
}
