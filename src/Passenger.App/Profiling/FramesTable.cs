using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Tables;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Profiling;

/// <summary>What the two Frames pages (an Avalonia app's, a Godot game's) are built of: the frames' chart in its strip under a
/// legend of its colours, the columns of times and counts of the tree under them (<see cref="MeasuredTree{TNode}"/>), muted
/// where they are nothing, and what the page says in the table's place while it shows no frames.</summary>
internal static class FramesTable
{
    /// <summary>The chart, scrolled sideways where its frames are wider than the page.</summary>
    public static ScrollViewer Strip(FrameChart chart) => new()
    {
        Content = chart,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
    };

    /// <summary>The chart's colours named, each a swatch of its token's brush; the muted one, what the rest leave, faint.</summary>
    public static StackPanel Legend(IEnumerable<(Words Label, string Brush)> parts)
    {
        StackPanel legend = new() { [DockPanel.DockProperty] = Dock.Left, Orientation = Orientation.Horizontal, Spacing = Gaps.Wide, Margin = new Thickness(Gaps.Wide, Gaps.Hair, Gaps.Wide, 0) };
        foreach ((Words label, string brush) in parts)
        {
            Border swatch = new() { Width = 9, Height = 9, VerticalAlignment = VerticalAlignment.Center, Opacity = brush == TokenKeys.TextMuted ? FramePart.Faint : 1 };
            swatch.Bind(Border.BackgroundProperty, swatch.GetResourceObservable(brush));
            legend.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gaps.Small, Children = { swatch, Muted(label) } });
        }
        return legend;
    }

    /// <summary>What the page says in its table's place while it shows no frames.</summary>
    public static EmptyState Placeholder(Words text) => new(text);

    /// <summary>A column of times to a tenth of a millisecond, each muted where it rounds to nothing, empty where there is none.</summary>
    public static TableColumn<T> Ms<T>(Words title, Func<T, double?> ms, double width) =>
        new(title, row => ms(row) is { } time ? ProfilingWords.Milliseconds(Numbers.Column(time, 1)).Shown : string.Empty, Number: true,
            Muted: row => ms(row) is { } some && Math.Round(some, 1) == 0, Width: width, Value: ms);

    /// <summary>A column of counts, each muted where it is nothing, empty where there is none.</summary>
    public static TableColumn<T> Count<T>(Words title, Func<T, long?> count, double width) =>
        new(title, row => count(row) is { } some ? Numbers.Words(some).Shown : string.Empty, Number: true, Muted: row => count(row) == 0, Width: width,
            Value: row => count(row));

    /// <summary>The pages' small muted words.</summary>
    public static TextBlock Muted(Words text) => MutedText.Caption(text);
}
