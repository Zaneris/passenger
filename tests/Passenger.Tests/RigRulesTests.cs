using System.Diagnostics;
using System.Reflection;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Passenger.App;
using Passenger.Core;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests;

/// <summary>How a test points at the window, has a stand-in record its calls and names the .NET its projects target, each
/// the one way the rig gives (Rig.cs, tests/FrameworkGraphs), read from the tests' code as written; and a test's own time
/// within the run's limit on one.</summary>
[Collection(Beside.Name)]
[SameOnEverySystem]
public sealed class RigRulesTests
{
    /// <summary>A test rests the pointer on an editor's text only through Ui.RestOn, which brings the text into view and aims
    /// at it: a point worked out from the editor's PointOf and moved to by hand rests on whatever lies there, past the
    /// editor's foot once rows above lines push the text down, so the card it waits for never comes. A drag (a button
    /// held) and a terminal's cell (PointOf of a line and a column) are passed over.</summary>
    [Fact]
    public void A_test_rests_the_pointer_on_an_editors_text_only_through_Ui_RestOn()
    {
        Regex placed = new(@"(?:Point|var)\s+(\w+)\s*=");
        Regex moved = new(@"MouseMove\(\s*(\w+)\s*[,)]");
        List<string> found = [];
        int read = 0;
        foreach ((string relative, string text) in TestsCode().Where(file => !file.Relative.EndsWith("/Rig.cs", StringComparison.Ordinal)))
        {
            read++;
            Dictionary<string, int> fromText = [];
            int at = 0;
            foreach (string statement in text.Split(';'))
            {
                int line = text.AsSpan(0, at).Count('\n') + 1;
                at += statement.Length + 1;
                if (statement.Contains("Button", StringComparison.Ordinal))
                {
                    continue;
                }
                bool ofText = OfText(statement);
                if (ofText && (statement.Contains("MouseMove(", StringComparison.Ordinal) || statement.Contains("Ui.Hover(", StringComparison.Ordinal)))
                {
                    found.Add($"{relative}:{line + Leading(statement)}");
                }
                else if (placed.Match(statement) is { Success: true } point)
                {
                    // A point worked out from the text is followed to a move; one worked out otherwise ends that.
                    if (ofText)
                    {
                        fromText[point.Groups[1].Value] = line;
                    }
                    else
                    {
                        fromText.Remove(point.Groups[1].Value);
                    }
                }
                else if (moved.Match(statement) is { Success: true } move && fromText.Remove(move.Groups[1].Value))
                {
                    found.Add($"{relative}:{line + Leading(statement)}");
                }
            }
        }
        Assert.True(read > 300, $"Only {read} files of the tests were read: the rule no longer finds them");
        Assert.True(found.Count == 0, "A test rests the pointer on an editor's text at a point it worked out by hand, which rests on whatever lies "
            + $"there once the text is out of view: rest on it through Ui.RestOn(editor, offset):\n{string.Join('\n', found)}");

        // An editor's PointOf of one offset (a terminal's takes a line and a column).
        static bool OfText(string statement)
        {
            int call = statement.IndexOf(".PointOf(", StringComparison.Ordinal);
            if (call < 0)
            {
                return false;
            }
            int depth = 0;
            for (int i = call + ".PointOf(".Length; i < statement.Length; i++)
            {
                switch (statement[i])
                {
                    case '(':
                        depth++;
                        break;
                    case ')' when depth == 0:
                        return true;
                    case ')':
                        depth--;
                        break;
                    case ',' when depth == 0:
                        return false;
                }
            }
            return false;
        }

        // The lines of white space and comments a statement begins with, before its code.
        static int Leading(string statement) => statement.AsSpan(0, statement.Length - statement.TrimStart().Length).Count('\n');
    }

    /// <summary>A test of minutes (Limits.BeginHang) runs out of its own time a minute and a half before its test host is
    /// ended as hung, on every system: blame ends the host at the run's limit, and on macOS the host ends itself a minute
    /// sooner, once its report is written, so a wait that stalls fails there naming itself, its windows closed and what they
    /// started ended (a simulator's shutdown among them), and the class's other tests still run.</summary>
    [Fact]
    public void A_tests_own_time_runs_out_before_its_test_host_is_ended_as_hung()
    {
        foreach (bool onMacOS in (bool[])[true, false])
        {
            TimeSpan own = Limits.TestsTimeOn(onMacOS);
            TimeSpan ended = HangReportsAttribute.HostEnds(onMacOS);
            Assert.True(own > TimeSpan.Zero && ended - own >= TimeSpan.FromSeconds(90),
                $"{(onMacOS ? "Where the test host ends itself once its hang report is written" : "Where blame ends the test host")}, a test of minutes has "
                + $"{Durations.Said(own)}, its test host ended as hung after {Durations.Said(ended)}: a wait that stalls leaves no time to close its windows "
                + "and end what they started, a simulator's shutdown among them, before the host goes, so its failure is never told and its class's other tests go unreached");
        }
    }

    /// <summary>A stand-in's .cmd adds a line to a file only through TestFolders.RecordsCmd: cmd's own append refuses a file
    /// another call of the stand-in holds open and goes on without the line, so a record written with it loses a call made
    /// at the same moment as another, and its test waits for a call that was made.</summary>
    [Fact]
    public void A_stand_ins_cmd_adds_to_a_record_only_through_TestFolders_RecordsCmd()
    {
        Regex ofCmd = new(@"@echo off|\.(?:cmd|bat)\\?""|%\*|%~|%%[A-Za-z]");
        Regex appended = new(@">>\s*(?:\\?""|'|%|\{)");
        Assert.True(Appends("File.WriteAllText(batch, $\"@echo off\\r\\necho %* >> \\\"{asked}\\\"\\r\\n\")"), "The rule no longer knows a .cmd's own append when it reads one");
        List<string> found = [];
        int read = 0;
        foreach ((string relative, string text) in TestsCode())
        {
            read++;
            int at = 0;
            foreach (string statement in text.Split(';'))
            {
                // The rig's own writer of the line is the one place that holds it.
                if (Appends(statement) && !statement.Contains("string RecordsCmd(", StringComparison.Ordinal))
                {
                    found.Add($"{relative}:{text.AsSpan(0, at + appended.Match(statement).Index).Count('\n') + 1}");
                }
                at += statement.Length + 1;
            }
        }
        Assert.True(read > 300, $"Only {read} files of the tests were read: the rule no longer finds them");
        Assert.True(found.Count == 0, "A stand-in's .cmd adds to a file with cmd's own >>, which cmd refuses while another call of it holds the file, "
            + $"so a call made beside another is never recorded: write the line with TestFolders.RecordsCmd(record):\n{string.Join('\n', found)}");

        bool Appends(string statement) => ofCmd.IsMatch(statement) && appended.IsMatch(statement);
    }

    /// <summary>Every .NET a test's code names is the SDK's own, whose packs the SDK carries, or one FrameworkGraphs.Programs
    /// targets, whose packs the solution's restore downloads: a test folder's restore names no feed, so a project of any
    /// other .NET restores only where an earlier restore left its packs in the package cache, and fails on a machine whose
    /// cache is new. A package's folder of a framework's name (lib/net8.0) is no project's target.</summary>
    [Fact]
    public void Every_dotnet_a_tests_code_names_is_the_SDKs_own_or_one_whose_packs_a_graph_restores()
    {
        string graph = Path.Combine(Debuggees.Root, "tests", "FrameworkGraphs", "Programs", "FrameworkGraphs.Programs.csproj");
        string program = File.ReadAllText(graph);
        string[] restored = Regex.Match(program, "<TargetFrameworks>([^<]+)</TargetFrameworks>").Groups[1].Value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.True(restored.Length > 0, $"{graph} names no TargetFrameworks, so the rule no longer reads what it restores");
        // What a project of a .NET takes of it: its reference pack, ASP.NET Core's where it is a web project, and this machine's apphost where it is a program.
        Assert.True(program.Contains("Sdk=\"Microsoft.NET.Sdk.Web\"", StringComparison.Ordinal),
            $"{graph} is no web project, so Microsoft.AspNetCore.App.Ref of {string.Join(", ", restored)} is restored by no graph, and a web project a test writes for one restores only where the package cache holds it");
        Assert.True(program.Contains("<OutputType>Exe</OutputType>", StringComparison.Ordinal),
            $"{graph} is no program, so the apphost (Microsoft.NETCore.App.Host) of {string.Join(", ", restored)} is restored by no graph, and a program a test writes for one restores only where the package cache holds it");
        string own = typeof(RigRulesTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(value => value.Key == "TargetFramework").Value!;
        Assert.True(restored.Contains(TestProjects.Framework), $"{TestProjects.Framework}, which every project a test writes targets, is none of those {graph} restores the packs of ({string.Join(", ", restored)})");
        Regex named = new(@"(?<![\w./\\])net(?:coreapp)?\d+\.\d+(?![\w.])");
        Dictionary<string, List<string>> found = new(StringComparer.Ordinal);
        int read = 0;
        foreach ((string relative, string text) in TestsCode())
        {
            read++;
            foreach (Match framework in named.Matches(text))
            {
                if (framework.Value != own && !restored.Contains(framework.Value))
                {
                    found.TryAdd(framework.Value, []);
                    found[framework.Value].Add($"{relative}:{text.AsSpan(0, framework.Index).Count('\n') + 1}");
                }
            }
        }
        Assert.True(read > 300, $"Only {read} files of the tests were read: the rule no longer finds them");
        Assert.True(found.Count == 0, $"A test's code names a .NET that is neither the SDK's own ({own}) nor one tests/FrameworkGraphs restores the packs of "
            + $"({string.Join(", ", restored)}): its reference packs and apphost are named by no graph, so a project of it restores only from a package cache "
            + "that already holds them. Target TestProjects.Framework, or add it to FrameworkGraphs.Programs' TargetFrameworks and its lock file:\n"
            + string.Join('\n', found.OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => $"  {f.Key}: {string.Join(", ", f.Value)}")));
    }

    /// <summary>The tests' own C# but this file, whose rules name what they refuse, each by its path from the repository's root.</summary>
    private static IEnumerable<(string Relative, string Text)> TestsCode()
    {
        string folder = Path.Combine(Debuggees.Root, "tests", "Passenger.Tests");
        foreach (string file in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string relative = Path.GetRelativePath(Debuggees.Root, file).Replace('\\', '/');
            if (!relative.Contains("/obj/", StringComparison.Ordinal) && !relative.Contains("/bin/", StringComparison.Ordinal) && !relative.EndsWith("/RigRulesTests.cs", StringComparison.Ordinal))
            {
                yield return (relative, File.ReadAllText(file));
            }
        }
    }
}

/// <summary>Dispatcher pumping with wake tasks and hidden popup-layer sizing after window resize.</summary>
public sealed class RigPumpTests
{
    /// <summary>Once <see cref="Ui.Pumped"/>'s wake task completes while its condition is still false, ordinary
    /// dispatcher frames resume so a later dispatcher timer fires promptly without busy-spinning.</summary>
    [AvaloniaFact]
    public void Pumped_resumes_dispatcher_frames_for_timers_after_its_wake_task_completes()
    {
        TaskCompletionSource wake = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool ready = false;
        int checks = 0;
        DispatcherTimer first = new() { Interval = TimeSpan.FromMilliseconds(20) };
        DispatcherTimer second = new() { Interval = TimeSpan.FromMilliseconds(100) };
        first.Tick += (_, _) =>
        {
            first.Stop();
            wake.TrySetResult();
        };
        second.Tick += (_, _) =>
        {
            second.Stop();
            ready = true;
        };
        first.Start();
        second.Start();
        try
        {
            long began = Stopwatch.GetTimestamp();
            bool met = Ui.Pumped(() =>
            {
                checks++;
                return ready;
            }, TimeSpan.FromSeconds(5), scaled: false, wakeOn: wake.Task);
            TimeSpan took = Stopwatch.GetElapsedTime(began);
            Assert.True(met, $"Ui.Pumped timed out after {took.TotalMilliseconds:0} ms and {checks} checks once wakeOn completed");
            Assert.True(checks < 500, $"Ui.Pumped spun {checks} times in {took.TotalMilliseconds:0} ms instead of pumping dispatcher frames");
        }
        finally
        {
            first.Stop();
            second.Stop();
        }
    }

    /// <summary>A popup opened after its window narrows while the popup layer was hidden fits the window's new width
    /// rather than the stale bounds cached on the hidden layer.</summary>
    [AvaloniaFact]
    public void Popup_opened_after_window_narrows_while_overlay_was_hidden_fits_inside_new_width()
    {
        double narrow = MainWindow.SmallestWidth;
        MainWindow window = new() { Width = narrow + 400, Height = 800, StartsLanguageServer = false, Unseen = false };
        window.Show();
        try
        {
            Ui.Settle();
            window.Popups.Show(new Border { Width = 300, Height = 120 }, new Point(narrow + 300, 100));
            Ui.Settle();
            window.Popups.Close();
            Ui.Settle();

            window.Width = narrow;
            Ui.Settle();

            Border popup = new() { Width = 300, Height = 120 };
            window.Popups.Show(popup, new Point(narrow - 50, 100));
            Ui.Settle();

            Point? rightEdge = popup.TranslatePoint(new Point(popup.Bounds.Width, 0), window);
            Assert.True(rightEdge is { } edge && edge.X > 0 && edge.X <= narrow + 0.5,
                $"Popup right edge landed at {rightEdge?.X:0.0} outside the {narrow:0}-wide window");
            window.Popups.Close();
        }
        finally
        {
            window.Close();
        }
    }
}
