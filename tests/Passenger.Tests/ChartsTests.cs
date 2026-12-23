using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Charts;
using Passenger.App.Profiling;
using Passenger.App.Telemetry;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Editor;
using Passenger.Profiler;

namespace Passenger.Tests;

/// <summary>Every chart is a ValueChart on its one ValueScale: the reading under the pointer named in its tip, what it says
/// of itself (its latest, least and most) read to a screen reader and told again as it changes, and a frame drawn again
/// with what it holds, as a live chart is each second, making nothing new.</summary>
public sealed class ChartsTests
{
    /// <summary>Each chart's tip and peer, then what a live chart's frames allocate, as one flow, each step in an instance of
    /// its own.</summary>
    [AvaloniaFact]
    public void Every_chart_names_the_pointers_reading_tells_a_screen_reader_and_draws_a_second_making_nothing_new()
    {
        Flow.StepApart<ChartsTests>("every chart names the reading at the pointer and tells a screen reader its latest least and most", t => t.Every_chart_names_the_reading_at_the_pointer_and_tells_a_screen_reader_its_latest_least_and_most());
        Flow.StepApart<ChartsTests>("a chart redrawn each second allocates nothing new per frame", t => t.A_chart_redrawn_each_second_allocates_nothing_new_per_frame());
        Flow.StepApart<ChartsTests>("a panes lines share one axis column measured again as the language changes", t => t.A_panes_lines_share_one_axis_column_measured_again_as_the_language_changes());
    }

    /// <summary>A chart of each kind, shown at the window's smallest width: the pointer over a reading has the tip say that
    /// reading in the chart's words, over another the other's; the screen reader's peer is an image named as its host names
    /// it whose read-only value says the latest, least and most in the chart's unit, and a reading added (or a run read
    /// again) tells the reader the value changed. The words are compared with the resources the chart says them by.</summary>
    private void Every_chart_names_the_reading_at_the_pointer_and_tells_a_screen_reader_its_latest_least_and_most()
    {
        Panel place = new();
        Window window = new() { Width = MainWindow.SmallestWidth, Height = 400, Content = place };
        window.Show();
        try
        {
            Cases.Each(Kinds(), kind =>
            {
                (Control host, ValueChart chart, Control heard, Action more) = kind.Make();
                place.Children.Clear();
                place.Children.Add(host);
                Ui.Settle();
                Ui.Draw();

                (int first, Point firstAt) = Reading(chart, 1);
                (int other, Point otherAt) = Reading(chart, -1);
                Assert.True(first != other, $"{kind.Name}: the pointer found reading {first} at {firstAt} and {other} at {otherAt}, where they were to be two");
                Ui.Hover(chart, firstAt);
                Assert.Equal(kind.Tip(chart, first, firstAt), chart.Tip);
                Ui.Hover(chart, otherAt);
                Assert.Equal(kind.Tip(chart, other, otherAt), chart.Tip);

                AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(heard);
                Assert.IsType<ChartPeer>(peer);
                Assert.Equal(AutomationControlType.Image, peer.GetAutomationControlType());
                Assert.Equal(AutomationProperties.GetName(heard), peer.GetName());
                Assert.False(string.IsNullOrEmpty(peer.GetName()), $"{kind.Name}: its chart is heard with no name");
                IValueProvider value = Assert.IsAssignableFrom<IValueProvider>(peer.GetProvider<IValueProvider>());
                Assert.True(value.IsReadOnly, $"{kind.Name}: a reader may write its value");
                Assert.Equal(kind.Said(chart), value.Value);

                List<object?> told = [];
                peer.PropertyChanged += (_, e) =>
                {
                    if (e.Property == ValuePatternIdentifiers.ValueProperty)
                    {
                        told.Add(e.NewValue);
                    }
                };
                more();
                Ui.Settle();
                Assert.True(told.Count > 0 && Equals(told[^1], value.Value),
                    $"{kind.Name}: its readings changed and a reader was told [{string.Join(", ", told)}], where it was to hear '{value.Value}'");
                Assert.Equal(kind.Said(chart), value.Value);
            }, kind => kind.Name);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A live chart, a Stats tab's line of two minutes' readings with its scale's words, drawn into a picture of its
    /// own, so the bytes are its drawing's alone: drawn again with nothing new it allocates nothing, its line, pens and words
    /// kept from the frame before; and drawn after a reading that keeps the range, it allocates as much for a line of a
    /// hundred and twenty readings as for one of twelve, its words laid out once and its points never held in managed memory.</summary>
    private void A_chart_redrawn_each_second_allocates_nothing_new_per_frame()
    {
        AxisColumn shared = new();
        Sparkline few = Line(shared);
        Sparkline many = Line(shared);
        Window window = new() { Width = MainWindow.SmallestWidth, Height = 200, Content = new StackPanel { Children = { Framed(few), Framed(many) } } };
        window.Show();
        try
        {
            for (int i = 0; i < 120; i++)
            {
                if (i < 12)
                {
                    few.Add(Wave(i));
                }
                many.Add(Wave(i));
            }
            Ui.Settle();
            using RenderTargetBitmap picture = new(new PixelSize((int)few.Bounds.Width, (int)few.Bounds.Height), new Vector(96, 96));
            using DrawingContext context = picture.CreateDrawingContext();
            long still = Least(few, context, () => { });
            long fewReading = Least(few, context, () => few.Add(Wave(3)));
            long manyReading = Least(many, context, () => many.Add(Wave(3)));
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"A line drawn again allocated {still:N0} bytes; drawn after a reading {fewReading:N0} for 12 readings, {manyReading:N0} for 120");
            Assert.True(still < 256, $"A live chart drawn again with nothing new allocated {still:N0} bytes: it made its pens, its line or its words again");
            Assert.True(manyReading <= fewReading + 256,
                $"A live chart drawn after a reading allocated {manyReading:N0} bytes for a line of 120 readings and {fewReading:N0} for one of 12: it holds something per reading it draws");
        }
        finally
        {
            window.Close();
        }

        static Sparkline Line(AxisColumn shared) => new(120, fromZero: true, fromRight: false, TokenKeys.Link) { Least = 0, Height = 44, Unit = value => Sizes.Words((long)value), Column = shared };

        static Border Framed(Sparkline line) => new() { Classes = { StyleClasses.Framed }, Child = line };

        // Readings between 40 and 60 MB, so a reading of the wave keeps the range its first made.
        static double Wave(int i) => (50 + (10 * Math.Sin(i))) * 1024 * 1024;

        // What a drawing of the line allocates after the change, the least of six, the change's own bytes left out.
        static long Least(Sparkline line, DrawingContext context, Action change)
        {
            long least = long.MaxValue;
            for (int frame = 0; frame < 7; frame++)
            {
                change();
                long before = GC.GetAllocatedBytesForCurrentThread();
                line.Render(context);
                if (frame > 0)
                {
                    least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
                }
            }
            return least;
        }
    }

    /// <summary>A Stats tab's two lines, one in megabytes and one a count, their axis's words of different widths: their
    /// plots begin at one place across, as their pane's one column holds them; the column widens as the language in force
    /// writes the words wider (the pseudo-locale's) and narrows back as English comes again, never kept at the widest words
    /// a language once wrote.</summary>
    private void A_panes_lines_share_one_axis_column_measured_again_as_the_language_changes()
    {
        MetricsPane pane = new();
        pane.ShowFed("api", Words.Verbatim(string.Empty), Words.Verbatim(string.Empty));
        Window window = new() { Width = MainWindow.SmallestWidth, Height = 400, Content = pane };
        window.Show();
        try
        {
            for (int i = 0; i < 12; i++)
            {
                pane.Feed(
                [
                    new MetricReading("System.Runtime", "dotnet.process.memory.working_set", "By", MetricKind.Gauge, string.Empty, 140_000_000 + (i * 1_000_000), null),
                    new MetricReading("System.Runtime", "dotnet.timer.count", "{timer}", MetricKind.Gauge, string.Empty, i % 4, null),
                ]);
            }
            Drawn();
            Sparkline[] lines = [.. pane.GetVisualDescendants().OfType<Sparkline>()];
            Assert.Equal(2, lines.Length);
            double[] starts = [.. lines.Select(line => line.TranslatePoint(Reading(line, 1).At, window)!.Value.X)];
            Assert.True(Math.Abs(starts[0] - starts[1]) <= 2, $"The pane's lines begin at {starts[0]:0.#} and {starts[1]:0.#} across, where its one axis column was to begin both at one place");
            AxisColumn column = lines[0].Column!;
            double english = column.Width;

            UiLanguage.Put(UiLanguage.Of(UiLanguage.PseudoTag, Passenger.App.Settings.LanguageSetting.Carried)!);
            Drawn();
            double pseudo = column.Width;
            UiLanguage.Put(UiLanguage.English);
            Drawn();
            Assert.True(pseudo > english, $"The column is {pseudo:0.#} wide in the pseudo-locale and {english:0.#} in English, where the pseudo-locale's words are wider");
            Assert.True(Math.Abs(column.Width - english) < 0.5, $"The column is {column.Width:0.#} wide in English again, where it was {english:0.#} before the pseudo-locale's {pseudo:0.#}: "
                + "it kept the widest words a language once wrote");
        }
        finally
        {
            UiLanguage.Put(UiLanguage.English);
            window.Close();
        }

        // Drawn as the window draws a change, the column's width taken in, the charts drawn again at it.
        static void Drawn()
        {
            for (int round = 0; round < 2; round++)
            {
                Ui.Settle();
                Ui.Draw();
            }
        }
    }

    /// <summary>A reading the pointer finds on a chart, from its left edge (<paramref name="from"/> 1) or its right (-1), at
    /// the chart's middle height, a flame graph's third row (Main's two callees); and where.</summary>
    private static (int Reading, Point At) Reading(ValueChart chart, int from)
    {
        double y = chart is FlameGraph ? 50 : chart.Bounds.Height / 2;
        for (double x = from > 0 ? 1 : chart.Bounds.Width - 2; x > 0 && x < chart.Bounds.Width; x += from * 2)
        {
            if (chart.ReadingAt(new Point(x, y)) is int at and >= 0)
            {
                return (at, new Point(x, y));
            }
        }
        throw new Xunit.Sdk.XunitException($"No reading lies across {chart.GetType().Name} at {y}");
    }

    /// <summary>A chart to check: what it stands in, the chart, the control a reader meets in its place, and how its readings
    /// change; the tip a reading is to have, and what it is to say.</summary>
    private sealed record Kind(string Name, Func<(Control Host, ValueChart Chart, Control Heard, Action More)> Make, Func<ValueChart, int, Point, string> Tip, Func<ValueChart, string> Said);

    private static IEnumerable<Kind> Kinds() =>
    [
        new("a Stats tab's histogram", () =>
        {
            MetricsPane pane = new();
            pane.ShowFed("api", Words.Verbatim(string.Empty), Words.Verbatim(string.Empty));
            for (int i = 0; i < 12; i++)
            {
                pane.Feed([new MetricReading("Microsoft.AspNetCore.Hosting", "http.server.request.duration", "s", MetricKind.Histogram, string.Empty, 0.01 + (i * 0.002), 0.05 + (i % 3 * 0.01))]);
            }
            Sparkline line = pane.GetLogicalDescendants().OfType<Sparkline>().Single();
            return (pane, line, line, () => pane.Feed([new MetricReading("Microsoft.AspNetCore.Hosting", "http.server.request.duration", "s", MetricKind.Histogram, string.Empty, 0.2, 0.4)]));
        }, (chart, at, _) => Spoken((Sparkline)chart, ((Sparkline)chart).Readings[at]), chart => LineSaid((Sparkline)chart)),

        new("a value's parts in a live card", () =>
        {
            Sparkline line = new(60, fromZero: false, fromRight: true, TokenKeys.Graph_0, TokenKeys.Graph_1)
            {
                Height = 44, Wanted = 240, Names = [Words.Verbatim("x"), Words.Verbatim("y")],
            };
            ShownWords.Set(line, AutomationProperties.NameProperty, Words.Verbatim("Drifter.d"));
            for (int i = 0; i < 20; i++)
            {
                line.Add(i * 1.5, 20 - i);
            }
            return (new Border { Classes = { StyleClasses.Framed }, Child = line, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left }, line, line, () => line.Add(40, -5));
        }, (chart, at, _) => Spoken((Sparkline)chart, ((Sparkline)chart).Readings[at]), chart => LineSaid((Sparkline)chart)),

        new("the Timeline's plot", () =>
        {
            TimelineTrend trend = new();
            ShownWords.Set(trend, AutomationProperties.NameProperty, ToolWindowWords.TrendOf(Words.Verbatim("quantity")));
            trend.Show(Trend(4), null);
            return (trend, (ValueChart)trend.Axis, trend, () => trend.Show(Trend(12), null));
        }, (chart, at, _) =>
        {
            DapTrendBin bin = Bins[at];
            return (bin.Count > 1 ? ToolWindowWords.TrendStretch(chart.Scale.WordsOf(bin.Low), chart.Scale.WordsOf(bin.High), bin.Count) : chart.Scale.WordsOf(bin.High)).Shown;
        }, chart => ChartWords.Said(chart.Scale.WordsOf(Bins[^1].High), chart.Scale.WordsOf(chart.Scale.Lowest), chart.Scale.WordsOf(chart.Scale.Highest)).Shown),

        new("a Frames page's frames", () =>
        {
            FrameChart frames = new() { Frames = Frames(30) };
            return (new ScrollViewer { Content = frames }, frames, frames, () => frames.Frames = Frames(31));
        }, (chart, at, _) => ProfilingWords.FrameTip(Numbers.Words(at + 1), Durations.Words(TimeSpan.FromMilliseconds(FrameMs(at)))).Shown,
            chart => ChartWords.Said(Durations.Words(TimeSpan.FromMilliseconds(FrameMs(((FrameChart)chart).Frames.Count - 1))),
                Durations.Words(TimeSpan.FromMilliseconds(((FrameChart)chart).Frames.Select((_, i) => FrameMs(i)).Min())),
                Durations.Words(TimeSpan.FromMilliseconds(((FrameChart)chart).Frames.Select((_, i) => FrameMs(i)).Max()))).Shown),

        new("the flame graph", () =>
        {
            FlameGraph flame = new() { Root = Tree(), SampleMs = 1, Height = 120 };
            return (flame, flame, flame, () => flame.ZoomTo(flame.Root!.Ordered[0]));
        }, (chart, _, at) => ((FlameGraph)chart).WordsOf(((FlameGraph)chart).BarAt(at)!).Shown,
            chart => ((FlameGraph)chart).WordsOf(((FlameGraph)chart).Zoomed!).Shown),
    ];

    /// <summary>A line's reading as it says it: its owner's words, else its value, or its lines' named values listed.</summary>
    private static string Spoken(Sparkline line, double[] reading) => line.ReadingWords is { } said ? said(reading).Shown
        : reading.Length == 1 ? line.Unit(reading[0]).Shown
        : Plural.Listed([.. reading.Select((value, i) => ChartWords.Part(line.Names[i], line.Unit(value)))]).Shown;

    /// <summary>What a line says to a reader: its latest reading, and the least and most of all it holds.</summary>
    private static string LineSaid(Sparkline line)
    {
        double[] all = [.. line.Readings.SelectMany(reading => reading)];
        return ChartWords.Said(Words.Verbatim(Spoken(line, line.Readings[^1])), line.Unit(all.Min()), line.Unit(all.Max())).Shown;
    }

    private static readonly DapTrendBin[] Bins =
    [
        .. Enumerable.Range(0, 8).Select(i => new DapTrendBin(i, i % 2 == 0 ? 3 : 1, 1 + i, i * 4, i * 4, i % 2 == 0 ? 3.5 + i : 1 + i, (i * 4) + 2, (i * 4) + 2)),
    ];

    private static TrendResponse Trend(int greatest) => new(40, 1, Math.Max(greatest, Bins.Max(b => b.High)), Bins);

    private static double FrameMs(int at) => at == 0 ? 80 : 4 + (at % 7);

    private static List<IReadOnlyList<FramePart>> Frames(int count) =>
        [.. Enumerable.Range(0, count).Select(at => (IReadOnlyList<FramePart>)[new FramePart(FrameMs(at) / 2, TokenKeys.Graph_0), FramePart.Rest(FrameMs(at) / 2)])];

    /// <summary>A small call tree: a thread, its Main and two callees, each with its samples.</summary>
    private static CallNode Tree()
    {
        MethodInfo child = typeof(CallNode).GetMethod("Child", BindingFlags.NonPublic | BindingFlags.Instance)!;
        PropertyInfo total = typeof(CallNode).GetProperty(nameof(CallNode.Total))!;
        PropertyInfo self = typeof(CallNode).GetProperty(nameof(CallNode.Self))!;
        CallNode root = new("Main thread", string.Empty, null);
        total.SetValue(root, 100);
        CallNode main = Add(root, "Shop.Program.Main()", 100, 10);
        Add(main, "Shop.Orders.Price()", 60, 60);
        Add(main, "Shop.Orders.Save()", 30, 30);
        return root;

        CallNode Add(CallNode parent, string name, int samples, int own)
        {
            CallNode node = (CallNode)child.Invoke(parent, [name, "Shop", null])!;
            total.SetValue(node, samples);
            self.SetValue(node, own);
            return node;
        }
    }
}
