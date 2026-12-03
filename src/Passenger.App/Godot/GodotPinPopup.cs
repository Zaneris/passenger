using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Godot;

/// <summary>A line's pinned errors, opened from its badge: each time one came, newest first, when (in the game's time) and
/// what it said, and the chosen one's stack, each frame numbered and a link to its line. Clear Pin and Clear All Pins take
/// them off by hand; Escape or Close leaves them.</summary>
public sealed class GodotPinPopup : UserControl
{
    private readonly ListBox list;
    private readonly StackPanel stack;
    private readonly Func<string, string> local;

    /// <param name="local">A frame's file (a <c>res://</c> path) as a path on this machine.</param>
    public GodotPinPopup(GodotPin pin, Func<string, string> local)
    {
        this.local = local;
        Pin = pin;
        Width = PopupFrame.Medium;
        TextBlock title = new WrappingWords { Classes = { StyleClasses.PaneTitle }, Text = pin.Last.Said };
        string place = string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(pin.Path)}:{pin.Line + 1}");
        string kind = pin.Warnings ? "warned" : "raised";
        TextBlock counted = new WrappingWords
        {
            Classes = { StyleClasses.Muted, StyleClasses.Caption },
            [ShownWords.TextProperty] = pin.Earlier > 0 ? GodotWording.PinCountedEarlier(kind, pin.Count, place, pin.Earlier) : GodotWording.PinCounted(kind, pin.Count, place),
        };
        list = new ListBox { Classes = { StyleClasses.Tree }, Height = ListRow.Height * 6, ItemsSource = pin.Occurrences.Reverse().ToList() };
        ReusedRows.Use(list, Row);
        stack = new StackPanel();
        list.SelectionChanged += (_, _) => ShowStack(list.SelectedItem as GodotOccurrence);
        Button clear = new() { [ShownWords.ContentProperty] = GodotWording.ClearPin };
        clear.Click += (_, _) => Cleared?.Invoke(this, false);
        Button all = new() { [ShownWords.ContentProperty] = GodotWording.ClearAllPins };
        all.Click += (_, _) => Cleared?.Invoke(this, true);
        Button close = DialogFooter.Default(SharedWords.Close);
        close.Click += (_, _) => Done?.Invoke(this, EventArgs.Empty);
        StackPanel answers = DialogFooter.Listed(clear, all, close);
        answers.HorizontalAlignment = HorizontalAlignment.Right;
        Content = new Border
        {
            Classes = { StyleClasses.Popup },
            Padding = PopupFrame.Inset,
            Child = new StackPanel
            {
                Spacing = Gaps.Normal,
                Children =
                {
                    title,
                    counted,
                    new Border { Classes = { StyleClasses.Framed }, Child = list },
                    new ScrollViewer { MaxHeight = ListRow.Height * 8, Content = stack },
                    answers,
                },
            },
        };
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Done?.Invoke(this, EventArgs.Empty);
            }
        }, RoutingStrategies.Tunnel);
        list.SelectedIndex = 0;
    }

    public GodotPin Pin { get; }

    /// <summary>The occurrences listed, newest first.</summary>
    public IReadOnlyList<GodotOccurrence> Listed => list.ItemsSource as IReadOnlyList<GodotOccurrence> ?? [];

    /// <summary>The chosen occurrence's frames as shown, "#0 _process  main.gd:7".</summary>
    public IReadOnlyList<string> Frames => [.. stack.Children.OfType<Button>().Select(b => (b.Content as TextBlock)?.Text ?? string.Empty)];

    /// <summary>Close pressed, or Escape.</summary>
    public event EventHandler? Done;

    /// <summary>Clear Pin (false) or Clear All Pins (true) pressed.</summary>
    public event EventHandler<bool>? Cleared;

    /// <summary>A frame's link followed: its file and line (from one).</summary>
    public event EventHandler<(string Path, int Line)>? FrameChosen;

    /// <summary>A time in the game's own clock, as minutes, seconds and milliseconds since it started.</summary>
    public static string Time(long milliseconds) =>
        string.Create(CultureInfo.InvariantCulture, $"{milliseconds / 60000}:{milliseconds / 1000 % 60:00}.{milliseconds % 1000:000}");

    private void ShowStack(GodotOccurrence? occurrence)
    {
        stack.Children.Clear();
        if (occurrence is null)
        {
            return;
        }
        if (occurrence.Frames.Count == 0)
        {
            stack.Children.Add(new TextBlock { Classes = { StyleClasses.Muted, StyleClasses.Caption }, [ShownWords.TextProperty] = GodotWording.NoStackSent });
            return;
        }
        for (int i = 0; i < occurrence.Frames.Count; i++)
        {
            GodotFrame frame = occurrence.Frames[i];
            string path = local(frame.File);
            Button link = new()
            {
                Classes = { StyleClasses.Link },
                HorizontalAlignment = HorizontalAlignment.Left,
                Content = new TextBlock { Classes = { StyleClasses.Code }, TextTrimming = TextTrimming.CharacterEllipsis, Text = string.Create(CultureInfo.InvariantCulture, $"#{i} {frame.Function}  {Path.GetFileName(frame.File)}:{frame.Line}") },
            };
            link[ShownWords.TipProperty] = GodotWording.GoToPlace(string.Create(CultureInfo.InvariantCulture, $"{path}:{frame.Line}"));
            link.Click += (_, _) => FrameChosen?.Invoke(this, (path, frame.Line));
            stack.Children.Add(link);
        }
    }

    private static Control Row()
    {
        TextBlock when = new TextBlock { Classes = { StyleClasses.Muted, StyleClasses.Code }, Width = 80, VerticalAlignment = VerticalAlignment.Center };
        TextBlock said = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        DockPanel.SetDock(when, Dock.Left);
        DockPanel line = new() { Height = ListRow.Height, Margin = ListRow.Inset, Children = { when, said } };
        return line.Showing<GodotOccurrence>(occurrence =>
        {
            when.Text = Time(occurrence.Milliseconds);
            said.Text = occurrence.Said;
        });
    }
}
