using System.Diagnostics.Metrics;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Telemetry;
using Passenger.Core;
using Passenger.Profiler;

namespace Passenger.Tests;

/// <summary>The Stats tabs' charts of a program whose runtime answers no session's start: one the debugger holds paused said
/// to be, with no reading begun, so nothing waits on it meanwhile, read once it runs, and said to be paused over its charts
/// while the debugger holds it again; one that takes no session said to once its start's time runs out, and left, and asked
/// nothing more once the pane lets it go as its start waits; one slow to take its first that answers at once after asked
/// again, saying so, and read; and a count its runtime tells only since the pane read it said to be. The program read is
/// this test's own process.</summary>
public sealed class MetricsPaneTests
{
    /// <summary>A program paused in the debugger is said to be and read once it runs; a runtime that takes no session
    /// is said and asked no more; a pane let go of while its start waits asks its runtime nothing more; and one slow to
    /// take its first session that answers at once after asked again, saying so, and charted; and a count there before the
    /// pane read it is said by its change.</summary>
    [AvaloniaFact]
    public void The_Stats_tab_reads_a_programs_metrics_only_while_it_can_and_asks_nothing_more_once_let_go()
    {
        Flow.StepApart<MetricsPaneTests>("a program paused in the debugger is said to be and read once it runs", t =>
        {
            t.A_program_paused_in_the_debugger_is_said_to_be_and_read_once_it_runs();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<MetricsPaneTests>("a runtime that takes no session is said to and asked no more", t =>
        {
            t.A_runtime_that_takes_no_session_is_said_to_and_asked_no_more();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<MetricsPaneTests>("a pane let go of while its start waits asks its runtime nothing more", t =>
        {
            t.A_pane_let_go_of_while_its_start_waits_asks_its_runtime_nothing_more();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<MetricsPaneTests>("a runtime slow to take its first session that answers at once after is asked again saying so and charted", t =>
        {
            t.A_runtime_slow_to_take_its_first_session_that_answers_at_once_after_is_asked_again_saying_so_and_charted();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<MetricsPaneTests>("a count there before the pane read it is said by its change and one the program tells below zero as it is", t =>
        {
            t.A_count_there_before_the_pane_read_it_is_said_by_its_change_and_one_the_program_tells_below_zero_as_it_is();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<MetricsPaneTests>("an instrument of many sets of tags shows a few and the rest as asked", t =>
        {
            t.An_instrument_of_many_sets_of_tags_shows_a_few_and_the_rest_as_asked();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<MetricsPaneTests>("a program with more histograms than are read has it said", t =>
        {
            t.A_program_with_more_histograms_than_are_read_has_it_said();
            OpenWindows.CloseAll();
        });
    }

    /// <summary>An instrument measured with sixty sets of tags shows a few, the rest in reach a page at a time, none of its
    /// rows moved as another set comes, the keys staying on what Show More brought; a set with a secret in it shows none of
    /// it; and past the most series read no more are kept, which is said.</summary>
    private void An_instrument_of_many_sets_of_tags_shows_a_few_and_the_rest_as_asked()
    {
        MetricsPane pane = new() { SeparateSeries = true };
        Window window = new() { Width = MainWindow.SmallestWidth, Height = 400, Content = pane };
        window.Show();
        try
        {
            pane.ShowFed("shop", Words.Verbatim(string.Empty), Words.Verbatim(string.Empty));
            pane.Feed([.. Enumerable.Range(1, 60).Select(order => Order($"order={order:00}")), Order("api_key=sensitive-value")]);
            Ui.Settle();
            Assert.Equal(61, pane.Charted.Count);
            Assert.DoesNotContain(pane.Charted.Keys, title => title.Contains("sensitive-value", StringComparison.Ordinal));
            Sparkline[] few = Lines();
            Assert.InRange(few.Length, 1, 20);

            Button more = More()!;
            more.BringIntoView();
            Ui.Settle();
            Ui.Click(more);
            Ui.Settle();
            Sparkline[] shown = Lines();
            Assert.InRange(shown.Length, few.Length + 1, 60);
            Assert.Equal(few, shown.Take(few.Length));
            Assert.True(More()!.Focus());
            Ui.Press(window, "Enter");
            Assert.Null(More());
            Assert.Equal(61, Lines().Length);

            // A set of tags that would sort before every other comes last, so nothing moves under the pointer.
            pane.Feed([Order("a=1")]);
            Ui.Settle();
            Assert.Equal(shown, Lines().Take(shown.Length));

            Assert.Null(pane.LeftOut);
            pane.Feed([.. Enumerable.Range(0, LiveMetrics.MaxTimeSeries + 50).Select(order => Order($"late={order}"))]);
            Ui.Settle();
            Assert.Equal(LiveMetrics.MaxTimeSeries, pane.Charted.Count);
            Assert.Equal(TelemetryWords.SeriesLimit(LiveMetrics.MaxTimeSeries), pane.LeftOut);
        }
        finally
        {
            window.Close();
        }

        Sparkline[] Lines() => [.. pane.GetVisualDescendants().OfType<Sparkline>()];
        Button? More() => pane.GetVisualDescendants().OfType<Button>().SingleOrDefault(button => button.Name == "metricsMoreSeries" && button.IsEffectivelyVisible);
        static MetricReading Order(string tags) => new("Orders", "orders.pending", string.Empty, MetricKind.Gauge, tags, 1, null);
    }

    /// <summary>A program with more histograms' series than its runtime was asked to tell of has it said that some are left
    /// out, by the runtime's own word.</summary>
    private void A_program_with_more_histograms_than_are_read_has_it_said()
    {
        using Meter shop = new("Passenger.Tests.Histograms");
        Histogram<int> sizes = shop.CreateHistogram<int>("shop.sizes");
        MetricsPane pane = new() { Paused = (_, _) => false, SeparateSeries = true };
        try
        {
            pane.Show("shop", Environment.ProcessId);
            Ui.WaitFor(() =>
            {
                for (int store = 0; store < 3 * LiveMetrics.MaxHistograms; store++)
                {
                    sizes.Record(store, new KeyValuePair<string, object?>("store", store));
                }
                return pane.LeftOut is not null;
            }, () => $"the histograms left out to be said (charting {string.Join(", ", pane.Charted.Keys)})", TimeSpan.FromMinutes(1));
            Assert.Equal(TelemetryWords.HistogramLimit(LiveMetrics.MaxHistograms), pane.LeftOut);
            pane.Stop();
            Ui.Settle();
        }
        finally
        {
            pane.Stop();
        }
    }

    private void A_program_paused_in_the_debugger_is_said_to_be_and_read_once_it_runs()
    {
        bool paused = true;
        MetricsPane pane = new() { Paused = (_, _) => paused };
        try
        {
            pane.Show("api", Environment.ProcessId);
            Ui.Settle();
            Assert.Equal(Refusals.MetricsWhilePaused("api").Shown, pane.Said);
            Assert.Empty(pane.Charted);

            paused = false;
            pane.DebuggerChanged();
            Assert.Equal("Waiting for api's first metrics…", pane.Said);
            Ui.WaitFor(() => pane.Charted.Count > 0, () => $"the program's metrics charted once it runs (the pane says {pane.Said})", TimeSpan.FromSeconds(30));

            paused = true;
            pane.DebuggerChanged();
            Assert.Equal(Refusals.MetricsWhilePaused("api").Shown, pane.Said);
            paused = false;
            pane.DebuggerChanged();
            Assert.Equal(string.Empty, pane.Said);
            // Its session stopped before the next test, which may stand a port of its own in front of this process's.
            pane.Stop();
            Ui.Settle();
        }
        finally
        {
            pane.Stop();
        }
    }

    /// <summary>A program whose runtime takes no session (a silent port in front of it) is said to, with what its port showed,
    /// once its start's time has run out, and asked no more: never left saying it waits while it asks again for minutes.
    /// What asks is counted in this test's process: another process of the machine may reach the port too.</summary>
    private void A_runtime_that_takes_no_session_is_said_to_and_asked_no_more()
    {
        MetricsPane pane = new() { Paused = (_, _) => false };
        using SilentPort port = new(Environment.ProcessId);
        try
        {
            pane.Show("api", Environment.ProcessId);
            string began = $"began at {port.Time} saying \"{pane.Said}\"";
            Ui.WaitFor(() => pane.Said.StartsWith("api: Its metrics could not be read: its runtime took no session in ", StringComparison.Ordinal),
                () => $"the pane to say api's runtime took no session (it says {pane.Said}; the port took {port.Account()})", TimeSpan.FromMinutes(1));
            string said = $"said so by {port.Time}";
            Ui.Settle();
            Assert.Contains("answered no other request either", pane.Said, StringComparison.Ordinal);
            if (port.TakenFromElsewhere)
            {
                TestContext.Current.TestOutputHelper?.WriteLine($"Other processes reached the silent port too: {port.Account()}");
            }
            Assert.True(port.TakenHere == 2, $"The pane's start and its account of the port were to be the two connections this process made to it, where it made "
                + $"{port.TakenHere}. The pane {began}, {said} and was quiet by {port.Time}; the port took {port.Account()}");
            Assert.Empty(pane.Charted);
        }
        finally
        {
            pane.Stop();
        }
    }

    /// <summary>A program whose runtime takes no session in its start's time but answers the next request at once (a port
    /// that holds the pane's first start and passes the rest to the runtime) is asked once more, the pane saying so as it
    /// asks, and charted: never said to have failed while its runtime answers.</summary>
    private void A_runtime_slow_to_take_its_first_session_that_answers_at_once_after_is_asked_again_saying_so_and_charted()
    {
        MetricsPane pane = new() { Paused = (_, _) => false };
        using SilentPort port = new(Environment.ProcessId, holding: 1);
        try
        {
            pane.Show("api", Environment.ProcessId);
            Ui.PumpUntil(() => port.AskedHere.Count > 0, "the pane's start to reach the port", TimeSpan.FromSeconds(30));
            string first = port.AskedHere[0];
            Assert.Contains("System.Diagnostics.Metrics", first, StringComparison.Ordinal);
            // The pane's account of the port once its start's time runs out: a session of no provider, started and stopped.
            port.PassOn(2);
            string asking = new Passenger.Profiler.RuntimeAskedAgain(Passenger.Profiler.SessionStarts.Limit).Saying("api", Passenger.Profiler.ProfilerWords.ReadingMetrics).Shown;
            Ui.PumpUntil(() => pane.Said == asking || pane.Said.StartsWith("api: ", StringComparison.Ordinal), "the pane to say it asks again, or why it gave up",
                TimeSpan.FromMinutes(1));
            Assert.True(pane.Said == asking, $"The pane was to say \"{asking}\" as it asked again, where it says \"{pane.Said}\"; the port took {port.Account()}");
            port.PassOn();
            Ui.WaitFor(() => pane.Charted.Count > 0, () => $"the program's metrics charted once asked again (the pane says {pane.Said}; the port took {port.Account()})",
                TimeSpan.FromMinutes(1));
            // Its session widened to the meters the program publishes is a start of its own, under another session id.
            Assert.True(port.AskedHere.Count(asked => asked == first) == 2, $"The pane was to ask for its session twice, the first held, where the port took {port.Account()}");
            // Its session's stop passed to the runtime while the port stands, so the next test's port never takes it.
            pane.Stop();
            Ui.Settle();
        }
        finally
        {
            pane.Stop();
        }
    }

    /// <summary>An order open as the pane begins to read, which its runtime then counts only as it closes, is said to be one
    /// fewer since, never a count of -1; a count the program observes, and one it makes and counts while the pane reads,
    /// are whole, so each is shown below zero as the program has it.</summary>
    private void A_count_there_before_the_pane_read_it_is_said_by_its_change_and_one_the_program_tells_below_zero_as_it_is()
    {
        using Meter shop = new("Passenger.Tests.Shop");
        UpDownCounter<int> open = shop.CreateUpDownCounter<int>("shop.orders.open", "{order}");
        shop.CreateObservableUpDownCounter("shop.balance", () => -3);
        open.Add(1);
        MetricsPane pane = new() { Paused = (_, _) => false };
        try
        {
            pane.Show("shop", Environment.ProcessId);
            Ui.WaitFor(() => pane.ValueOf("shop.balance") is not null, () => $"the shop's balance charted (the pane says {pane.Said})", TimeSpan.FromMinutes(1));
            UpDownCounter<int> stock = shop.CreateUpDownCounter<int>("shop.stock");
            stock.Add(-2);
            open.Add(-1);
            Ui.WaitFor(() => pane.ValueOf("shop.orders.open") is not null && pane.ValueOf("shop.stock") is not null,
                () => $"the shop's open orders and stock charted (charting {string.Join(", ", pane.Charted.Keys)})", TimeSpan.FromMinutes(1));

            Assert.Equal(Said(MetricKind.Change, -1), pane.ValueOf("shop.orders.open"));
            Assert.Equal(Said(MetricKind.Gauge, -3), pane.ValueOf("shop.balance"));
            Assert.Equal(Said(MetricKind.Gauge, -2), pane.ValueOf("shop.stock"));
            pane.Stop();
            Ui.Settle();
        }
        finally
        {
            pane.Stop();
        }

        static string Said(MetricKind kind, double value) => new MetricValue(string.Empty, string.Empty, string.Empty, kind, value, null, null, Idle: false).Said.Shown;
    }

    /// <summary>A pane let go of while its start waits at a runtime that takes no session gives the start up at once: it
    /// asks no account of the port that it would only throw away, and says nothing.</summary>
    private void A_pane_let_go_of_while_its_start_waits_asks_its_runtime_nothing_more()
    {
        MetricsPane pane = new() { Paused = (_, _) => false };
        using SilentPort port = new(Environment.ProcessId);
        try
        {
            pane.Show("api", Environment.ProcessId);
            Ui.PumpUntil(() => port.AskedHere.Count > 0, "the pane's start to reach the silent port", TimeSpan.FromSeconds(30));
            Assert.Contains("System.Diagnostics.Metrics", port.AskedHere[0], StringComparison.Ordinal);
            pane.Stop();
            string stopped = $"stopped at {port.Time}";
            Ui.Settle();
            Assert.Equal(string.Empty, pane.Said);
            Assert.True(port.TakenHere == 1, $"The pane's start was to be all this process asked of the port, where it made {port.TakenHere} connections. "
                + $"The pane {stopped} and was quiet by {port.Time}; the port took {port.Account()}");
        }
        finally
        {
            pane.Stop();
        }
    }
}
