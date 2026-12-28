using System.Formats.Tar;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Avalonia.Headless.XUnit;
using Passenger.App.Editors;
using Passenger.App;
using Passenger.App.Containers;
using Passenger.App.Debugging;
using Passenger.App.Updates;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>Debugging a .NET program in a container Passenger did not start, as a person does with Attach to Process: the
/// program listed under its container, attached to by Passenger's own adapter inside the container (copied in first, over
/// docker exec), stopping at a breakpoint, evaluating and stepping, and running on after Detach, or after Stop where it is
/// the container's first process, attached to again; on Alpine (musl) too; a build whose PDB names the container's paths,
/// or a Windows machine's, or an image's build of the folder (by its Compose file's Dockerfile, or a deterministic build's
/// /_/), stopping at its breakpoint and showing in the folder's file, case as Windows names files; and the tools downloaded
/// from their release, checked against SHA256SUMS. Each skips, saying why, where no Linux engine runs. The program is built
/// here for .NET 10 and copied into images of .NET's own runtime, labelled as the run's (<see cref="Turns"/>).</summary>
[Collection(ProcessAlone.Name)]
public sealed class ContainerDebuggingTests(ContainerDebuggingTests.Turns turns) : IClassFixture<ContainerDebuggingTests.Turns>
{
    /// <summary>The line (from zero) the tests stop at, and the one a step over goes on to.</summary>
    private const int Said = 6;
    private const int Slept = 7;

    /// <summary>Debugging a program in a container Passenger did not start as one flow, every step needing a Linux
    /// container engine and the container tools, each in an instance of its own: one listed, attached to, stopped,
    /// stepped, evaluated and running on as let go, Stop on a container's first process letting it go and attaching
    /// again, the debugger on Alpine's musl, a program held at its start let go by the attach, and the tools downloaded
    /// from their release checked against its SHA256SUMS.</summary>
    [AvaloniaFact]
    public void A_program_in_a_container_is_attached_to_stopped_and_let_go_with_tools_checked_against_their_release()
    {
        Flow.StepApart("a program in a container passenger did not start is listed attached to stopped stepped evaluated and runs on after detach", () => new ContainerDebuggingTests(turns), t => t.A_program_in_a_container_passenger_did_not_start_is_listed_attached_to_stopped_stepped_evaluated_and_runs_on_after_detach());
        Flow.StepApart("stop on a containers first process lets it go ends the adapter there and it is attached to again", () => new ContainerDebuggingTests(turns), t => t.Stop_on_a_containers_first_process_lets_it_go_ends_the_adapter_there_and_it_is_attached_to_again());
        Flow.StepApart("on alpine the debugger runs in the container on musl and stops at a breakpoint and a program with diagnostics off says why", () => new ContainerDebuggingTests(turns), t => t.On_alpine_the_debugger_runs_in_the_container_on_musl_and_stops_at_a_breakpoint_and_a_program_with_diagnostics_off_says_why());
        Flow.StepApart("a program held at its start in a container is let go by the attach stops at its breakpoint and is offered hot reload", () => new ContainerDebuggingTests(turns), t => t.A_program_held_at_its_start_in_a_container_is_let_go_by_the_attach_stops_at_its_breakpoint_and_is_offered_hot_reload());
        Flow.StepApart("the container tools download from their release checked against its SHA256SUMS and a wrong checksum is refused", () => new ContainerDebuggingTests(turns), t => t.The_container_tools_download_from_their_release_checked_against_its_SHA256SUMS_and_a_wrong_checksum_is_refused());
    }

    /// <summary>Paths a container's program was built at as one flow, every step needing a Linux container engine and
    /// the container tools, each in an instance of its own: a build naming the container's paths stopping at its
    /// breakpoint by the document there and through a path map, one naming a Windows machine's paths, one built in its
    /// image by the folder's compose file, and a deterministic build run by hand stopping in the folder's file its path
    /// ends in.</summary>
    [AvaloniaFact]
    public void A_containers_breakpoints_bind_through_the_paths_its_build_named_wherever_it_was_built()
    {
        Flow.StepApart("a build naming the containers paths stops at its breakpoint by the document there and through a path map in the editor", () => new ContainerDebuggingTests(turns), t => t.A_build_naming_the_containers_paths_stops_at_its_breakpoint_by_the_document_there_and_through_a_path_map_in_the_editor());
        Flow.StepApart("a build naming a windows machines paths stops at its breakpoint in a linux container", () => new ContainerDebuggingTests(turns), t => t.A_build_naming_a_windows_machines_paths_stops_at_its_breakpoint_in_a_linux_container());
        Flow.StepApart("a program built in its image by the folders compose file stops in the folders file which its top frame opens", () => new ContainerDebuggingTests(turns), t => t.A_program_built_in_its_image_by_the_folders_compose_file_stops_in_the_folders_file_which_its_top_frame_opens());
        Flow.StepApart("a deterministic build in a container run by hand stops in the folders file its path ends in", () => new ContainerDebuggingTests(turns), t => t.A_deterministic_build_in_a_container_run_by_hand_stops_in_the_folders_file_its_path_ends_in());
    }

    private void A_program_in_a_container_passenger_did_not_start_is_listed_attached_to_stopped_stepped_evaluated_and_runs_on_after_detach()
    {
        Assert.SkipWhen(turns.WhyNot is not null, turns.WhyNot ?? string.Empty);
        string container = Start("glibc", turns.Glibc);
        MainWindow window = Open(turns.Source("host"));
        try
        {
            AttachToProcessDialog dialog = OpenAttachToProcess(window);
            DotnetProcess listed = Assert.Single(dialog.Shown, p => p.Container == container);
            Assert.Equal("Turns", listed.Program);
            Assert.Contains(dialog.Rows, r => r.Heading == Passenger.App.Debugging.DebuggingWords.ContainerCopiesTools(container, ContainerTools.Copied));
            ChooseIn(dialog, container);
            Assert.Equal(container, dialog.Chosen?.Container);
            dialog.Attach();
            StoppedAtBreakpoint(window, "the program in the container");
            ShownAt(window, Said);
            DebugSession session = window.Debugger.Session!;
            Assert.False(session.IsLocal, "A container's program was taken for one of this machine's, which Stop could kill by its id");
            Assert.Null(window.Debugger.HotReload);
            Assert.Matches("^turn [0-9]+$", Evaluate(session, "said").Trim('"'));

            Ui.Run(window, AppActions.StepOver);
            Ui.WaitFor(() => session.State == DebugState.Paused && window.EditorArea.CodeEditor.LineMarks.Contains(new LineMark(Slept, LineMarkKind.ExecutionPoint)),
                "the step over to stop on the next line");

            Assert.True(window.Perform(AppActions.Detach), "Detach could not run on the program in the container");
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the debugger to let go of the program in the container");
            Assert.Equal("running", Docker.State(container));
            Ui.WaitFor(() => !Top(container).Contains(ContainerTools.Executable, StringComparison.Ordinal), "the adapter in the container to end with Detach");
            int seen = Turned(container);
            Ui.WaitFor(() => Turned(container) > seen, "the program let go of to count on");

            Ui.Run(window, AppActions.ReattachToProcess);
            Ui.WaitFor(() => window.Debugger.Session is { State: DebugState.Paused or DebugState.Running } again && again != session, "Reattach to Process to attach again");
            DebugSession reattached = window.Debugger.Session!;
            OwnProcess.Of(reattached.AdapterProcessId).Kill();
            Ui.WaitFor(() => reattached.State == DebugState.Ended, "the session to end with its docker exec");
            Ui.WaitFor(() => !Top(container).Contains(ContainerTools.Executable, StringComparison.Ordinal), "the adapter in the container to end once docker exec's CLI was killed");
            Assert.Equal("running", Docker.State(container));
            seen = Turned(container);
            Ui.WaitFor(() => Turned(container) > seen, "the program to count on after its debugger went");
        }
        finally
        {
            window.Close();
            Docker.Remove(container);
        }
    }

    /// <summary>Stop on the program a container runs as its first process, which nothing inside the container can end: the
    /// debugger lets go of it, saying why, the adapter there ends, and the same process is attached to again and let go
    /// again, nothing of Passenger's left running in the container. Terminated, the program lived on held by an adapter
    /// that never ended, and every attach after timed out (#1521).</summary>
    private void Stop_on_a_containers_first_process_lets_it_go_ends_the_adapter_there_and_it_is_attached_to_again()
    {
        Assert.SkipWhen(turns.WhyNot is not null, turns.WhyNot ?? string.Empty);
        string container = Start("stop", turns.Glibc);
        MainWindow window = Open(turns.Source("host"));
        try
        {
            foreach (string what in (string[])["the program in the container", "the program attached to again after Stop"])
            {
                AttachToProcessDialog dialog = OpenAttachToProcess(window);
                ChooseIn(dialog, container);
                dialog.Attach();
                StoppedAtBreakpoint(window, what);
                ShownAt(window, Said);
                Assert.Equal(1, Ui.Await(window.Debugger.Session!.ProcessStarted, $"the id of {what}"));
                Ui.Run(window, AppActions.Stop);
                Ui.WaitFor(() => !window.Debugger.IsDebugging, $"Stop to end the session of {what}");
                Assert.Contains("nothing inside the container can end: the debugger let go of it", window.BottomPanel.Debug.Console.Document.Snapshot.ToString(), StringComparison.Ordinal);
                Ui.WaitFor(() => !Top(container).Contains(ContainerTools.Executable, StringComparison.Ordinal), $"the adapter in the container to end with Stop, debugging {what}");
                Assert.Equal("running", Docker.State(container));
                int seen = Turned(container);
                Ui.WaitFor(() => Turned(container) > seen, $"{what} to count on once let go");
            }
        }
        finally
        {
            window.Close();
            Docker.Remove(container);
        }
    }

    private void On_alpine_the_debugger_runs_in_the_container_on_musl_and_stops_at_a_breakpoint_and_a_program_with_diagnostics_off_says_why()
    {
        Assert.SkipWhen(turns.WhyNot is not null, turns.WhyNot ?? string.Empty);
        string container = Start("alpine", turns.Alpine);
        MainWindow window = Open(turns.Source("host"));
        try
        {
            AttachToProcessDialog dialog = OpenAttachToProcess(window);
            ChooseIn(dialog, container);
            dialog.Attach();
            StoppedAtBreakpoint(window, "the program in the Alpine container");
            ShownAt(window, Said);
            Assert.Matches("^[0-9]+$", Evaluate(window.Debugger.Session!, "turn"));
            Assert.True(window.Perform(AppActions.Detach), "Detach could not run on the program in the Alpine container");
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the debugger to let go of the program in the Alpine container");
            Assert.Equal("running", Docker.State(container));

            string off = Start("alpineoff", turns.Alpine, "-e", "DOTNET_EnableDiagnostics=0");
            dialog = OpenAttachToProcess(window);
            ChooseIn(dialog, off);
            dialog.Attach();
            Ui.WaitFor(() => window.Status?.Contains("DOTNET_EnableDiagnostics=0", StringComparison.Ordinal) == true, "the status bar to say why the program cannot be attached to");
            Assert.False(window.Debugger.IsDebugging, "A session started on a program whose runtime has its debugger off");
        }
        finally
        {
            window.Close();
            Docker.Remove(container, Named("alpineoff"));
        }
    }

    /// <summary>What holds a program at its start until a debugger lets it go, as a container run's Debug starts it.</summary>
    private const string Held = "DOTNET_DefaultDiagnosticPortSuspend=1";

    /// <summary>A program held at its start with DOTNET_MODIFIABLE_ASSEMBLIES=debug, as Debug of a container run will start
    /// each service: listed, attached to, let go by the attach so its first turn stops at the breakpoint, and offered Hot
    /// Reload, which a program not started so is not.</summary>
    private void A_program_held_at_its_start_in_a_container_is_let_go_by_the_attach_stops_at_its_breakpoint_and_is_offered_hot_reload()
    {
        Assert.SkipWhen(turns.WhyNot is not null, turns.WhyNot ?? string.Empty);
        string container = Start("held", turns.Glibc, "-e", Held, "-e", "DOTNET_MODIFIABLE_ASSEMBLIES=debug");
        MainWindow window = Open(turns.Source("host"));
        try
        {
            Assert.Equal(0, Turned(container));
            AttachToProcessDialog dialog = OpenAttachToProcess(window);
            ChooseIn(dialog, container);
            dialog.Attach();
            StoppedAtBreakpoint(window, "the program held at its start");
            Assert.Equal("turn 1", Evaluate(window.Debugger.Session!, "said").Trim('"'));
            Assert.NotNull(window.Debugger.HotReload);
            Assert.True(window.Perform(AppActions.Detach), "Detach could not run on the held program");
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the debugger to let go of the held program");
            Ui.WaitFor(() => Turned(container) > 1, "the program let go of to count on");
        }
        finally
        {
            window.Close();
            Docker.Remove(container);
        }
    }

    /// <summary>A build whose PDB names the container's own paths (/src/Turns, its sources there too): attached to with no
    /// map, its breakpoint binds by the document in the container; through a path map at the protocol's edge (what a container
    /// run configuration gives), its stop shows in the editor's file.</summary>
    private void A_build_naming_the_containers_paths_stops_at_its_breakpoint_by_the_document_there_and_through_a_path_map_in_the_editor()
    {
        Assert.SkipWhen(turns.WhyNot is not null, turns.WhyNot ?? string.Empty);
        string container = Start("mapped", turns.Mapped);
        string folder = turns.Folder("mapped");
        MainWindow window = Open(turns.Source("mapped"));
        try
        {
            AttachToProcessDialog dialog = OpenAttachToProcess(window);
            ChooseIn(dialog, container);
            dialog.Attach();
            StoppedAtBreakpoint(window, "the program whose PDB names the container's paths");
            Assert.True(window.Perform(AppActions.Detach), "Detach could not run");
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the debugger to let go");

            ContainerPaths map = new([("/src/Turns/", folder)]);
            AttachThrough(window, container, map);
            StoppedAtBreakpoint(window, "the program attached to through a path map");
            ShownAt(window, Said);
            Assert.True(window.Perform(AppActions.Detach), "Detach could not run");
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the debugger to let go");
        }
        finally
        {
            window.Close();
            Docker.Remove(container);
        }
    }

    /// <summary>A build whose PDB names a Windows machine's paths (C:\work\Turns), debugged in a Linux container: the
    /// breakpoint's path, given in another letter case as Windows may (c:\WORK\turns), binds there as Windows names files.</summary>
    private void A_build_naming_a_windows_machines_paths_stops_at_its_breakpoint_in_a_linux_container()
    {
        Assert.SkipWhen(turns.WhyNot is not null, turns.WhyNot ?? string.Empty);
        string container = Start("windows", turns.Windows);
        string folder = turns.Folder("windows");
        MainWindow window = Open(turns.Source("windows"));
        try
        {
            // The breakpoint's path goes in by the first pair, another letter case than the PDB's; the stop's comes back by the second.
            ContainerPaths map = new([("c:/WORK/turns/", folder), ("C:/work/Turns/", folder)]);
            AttachThrough(window, container, map);
            StoppedAtBreakpoint(window, "the program whose PDB names a Windows machine's paths");
            ShownAt(window, Said);
            Assert.True(window.Perform(AppActions.Detach), "Detach could not run");
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the debugger to let go");
        }
        finally
        {
            window.Close();
            Docker.Remove(container);
        }
    }

    /// <summary>A program whose image the folder's own Compose file built from its Dockerfile, which copies the folder into
    /// /src where the PDB names its sources, the folder holding another Program.cs of that name under samples/: attached
    /// to, its stop opens the folder's own file at its line, as the top frame names it, the image's paths read from the
    /// Dockerfile of the service Compose's labels on the container name. With no map, the stop showed nowhere (#1523).</summary>
    private void A_program_built_in_its_image_by_the_folders_compose_file_stops_in_the_folders_file_which_its_top_frame_opens()
    {
        Assert.SkipWhen(turns.WhyNot is not null, turns.WhyNot ?? string.Empty);
        string project = $"ptest{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}turnscomposed";
        string label = Docker.RunLabel.Replace("=", ": \"", StringComparison.Ordinal) + "\"";
        string compose = Path.Combine(turns.Composed, "compose.yaml");
        File.WriteAllText(compose, $"name: {project}\nservices:\n  turns:\n    build:\n      context: .\n      labels: {{ {label} }}\n    labels: {{ {label} }}\n"
            + $"networks:\n  default:\n    labels: {{ {label} }}\n");
        Docker.Run("compose", "-f", compose, "up", "-d", "--build", "--wait");
        string container = $"{project}-turns-1";
        Ui.WaitFor(() => Turned(container) > 0, "the program Compose started to start counting");
        StopsInTheFoldersFile(turns.Composed, container);
    }

    /// <summary>A deterministic build's program (its PDB naming <c>/_/Turns/Program.cs</c>) in an image of the build alone,
    /// run by hand, of which the folder says nothing: attached to, its stop opens the one file of the folder its path ends
    /// in, as a breakpoint there bound to it (#1523).</summary>
    private void A_deterministic_build_in_a_container_run_by_hand_stops_in_the_folders_file_its_path_ends_in()
    {
        Assert.SkipWhen(turns.WhyNot is not null, turns.WhyNot ?? string.Empty);
        string container = Start("deterministic", turns.DeterministicImage);
        StopsInTheFoldersFile(turns.Deterministic, container);
    }

    /// <summary>Attaches to the program in a container from a window on a folder, the breakpoint set in its Turns/Program.cs
    /// and the file closed: the stop opens that file at its line, the top frame naming it; the container removed at the end.</summary>
    private static void StopsInTheFoldersFile(string folder, string container)
    {
        string source = Path.Combine(folder, "Turns", "Program.cs");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.OpenFile(source);
            Ui.Settle();
            window.EditorArea.CodeEditor.GoTo(new TextPosition(Said, 4));
            Ui.Run(window, AppActions.ToggleBreakpoint);
            Ui.Run(window, AppActions.CloseTab);
            Assert.NotEqual(source, window.EditorArea.Active?.Path);
            AttachToProcessDialog dialog = OpenAttachToProcess(window);
            ChooseIn(dialog, container);
            dialog.Attach();
            StoppedAtBreakpoint(window, $"the program in {container}");
            ShownAt(window, Said);
            Assert.Equal(source, window.EditorArea.Active?.Path);
            DebugSession session = window.Debugger.Session!;
            IReadOnlyList<Passenger.Dap.DapStackFrame> frames = Ui.Await(session.StackTraceAsync(session.StoppedThread ?? 0), "the stop's frames");
            Assert.Equal(source, frames[0].Source?.Path);
            Assert.True(window.Perform(AppActions.Detach), "Detach could not run");
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the debugger to let go");
        }
        finally
        {
            window.Close();
            Docker.Remove(container);
        }
    }

    /// <summary>With no copy of the tools here, attaching downloads the release's of this version from its feed (a stand-in
    /// on loopback), checked against the release's SHA256SUMS, and caches them; a SHA256SUMS that names other bytes is
    /// refused, the status bar saying so, and nothing is copied into the container.</summary>
    private void The_container_tools_download_from_their_release_checked_against_its_SHA256SUMS_and_a_wrong_checksum_is_refused()
    {
        Assert.SkipWhen(turns.WhyNot is not null, turns.WhyNot ?? string.Empty);
        using UpdatesTests.StandIn github = new();
        string tag = $"v{Product.Version}";
        string asset = ContainerTools.Asset(turns.Rid);
        byte[] archive = turns.Archive(turns.Rid);
        github.Serve(tag, asset, archive);

        github.Serve(tag, "SHA256SUMS", Encoding.UTF8.GetBytes($"{Convert.ToHexStringLower(SHA256.HashData((byte[])[1, 2, 3]))}  {asset}\n"));
        string refusing = Start("refused", turns.Glibc);
        string badCache = TestFolders.Create("tools-bad-");
        MainWindow refused = Open(turns.Source("host"), new ContainerToolsSource([], new ReleaseFeed(github.Listing, TimeSpan.FromSeconds(5)), badCache));
        try
        {
            AttachToProcessDialog dialog = OpenAttachToProcess(refused);
            ChooseIn(dialog, refusing);
            dialog.Attach();
            Ui.WaitFor(() => refused.Status is { } said && (said.Contains("SHA256SUMS", StringComparison.Ordinal) || said.StartsWith("Could not", StringComparison.Ordinal)),
                "the status bar to say the download was refused");
            Assert.Contains($"downloaded from the {tag} release did not match its SHA256SUMS", refused.Status, StringComparison.Ordinal);
            Assert.False(refused.Debugger.IsDebugging, "A session started with tools whose checksum did not match");
            Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(badCache, Product.Version)));
            Assert.Contains("No such file", Docker.Ask(["exec", refusing, "ls", ContainerTools.Copied]), StringComparison.Ordinal);
        }
        finally
        {
            refused.Close();
            Docker.Remove(refusing);
        }

        github.Serve(tag, "SHA256SUMS", Encoding.UTF8.GetBytes($"{Convert.ToHexStringLower(SHA256.HashData(archive))}  {asset}\n"));
        string container = Start("download", turns.Glibc);
        string cache = TestFolders.Create("tools-cache-");
        MainWindow window = Open(turns.Source("host"), new ContainerToolsSource([], new ReleaseFeed(github.Listing, TimeSpan.FromSeconds(5)), cache));
        try
        {
            AttachToProcessDialog dialog = OpenAttachToProcess(window);
            ChooseIn(dialog, container);
            dialog.Attach();
            StoppedAtBreakpoint(window, "the program attached to with downloaded tools");
            Assert.True(File.Exists(Path.Combine(cache, Product.Version, turns.Rid, ContainerTools.Executable)), "The downloaded tools were not kept in the cache");
            Assert.Equal(2, github.RequestsFor(asset).Length);
            Assert.True(window.Perform(AppActions.Detach), "Detach could not run");
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the debugger to let go");
        }
        finally
        {
            window.Close();
            Docker.Remove(container);
        }
    }

    /// <summary>The name of the container <see cref="Start"/> starts.</summary>
    private static string Named(string name) => $"ptest{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}turns{name}";

    /// <summary>A container of the image, started as a person would start one (not by Passenger), labelled as the run's.</summary>
    private static string Start(string name, string image, params string[] options)
    {
        string named = Named(name);
        Docker.Run(["run", "-d", .. Docker.AnyPids, "--name", named, "--label", Docker.RunLabel, .. options, image]);
        if (!options.Contains(Held))
        {
            Ui.WaitFor(() => Turned(named) > 0, "the program in the container to start counting");
        }
        return named;
    }

    /// <summary>The last turn the program in a container wrote.</summary>
    private static int Turned(string container)
    {
        string said = Docker.Ask(["logs", "--tail", "1", container]).Trim();
        return said.StartsWith("turn ", StringComparison.Ordinal) && int.TryParse(said[5..], CultureInfo.InvariantCulture, out int turn) ? turn : 0;
    }

    /// <summary>A container's processes as docker top shows them.</summary>
    private static string Top(string container) => Docker.Ask(["top", container]);

    /// <summary>A window on the program's source, its breakpoint set on the line the tests stop at.</summary>
    private static MainWindow Open(string source, ContainerToolsSource? tools = null)
    {
        MainWindow window = new() { Width = 1200, Height = 800, ContainerToolsFrom = tools };
        window.Show();
        window.OpenFile(source);
        Ui.Settle();
        window.EditorArea.CodeEditor.GoTo(new TextPosition(Said, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        return window;
    }

    /// <summary>Chooses the program in a container, as a click on its row does, failing with the rows listed when it has none.</summary>
    private static void ChooseIn(AttachToProcessDialog dialog, string container)
    {
        dialog.Choose(container, "Turns.dll");
        Assert.True(dialog.Chosen?.Container == container,
            $"Attach to Process listed no program in {container}: {string.Join(", ", dialog.Rows.Select(r => r.Heading ?? $"{r.Process?.Container}/{r.Process?.CommandLine}"))}");
    }

    private static AttachToProcessDialog OpenAttachToProcess(MainWindow window)
    {
        Ui.Run(window, AppActions.AttachToProcess);
        AttachToProcessDialog dialog = Assert.Single(window.OwnedWindows.OfType<AttachToProcessDialog>());
        Ui.WaitFor(() => dialog.Listed.IsCompleted, "Attach to Process to list the .NET programs");
        return dialog;
    }

    /// <summary>Attaches to the program in a container through a path map, as a container run configuration's Debug does: the
    /// tools put in, the program found by its id there, the adapter started there over docker exec.</summary>
    private static void AttachThrough(MainWindow window, string container, ContainerPaths map)
    {
        (string tools, int id) = Ui.AwaitPumped(Waiting.Apart(async () =>
        {
            string executable = await ContainerTools.InContainerAsync(window.Engine, container, CancellationToken.None)
                ?? await ContainerTools.CopyIntoAsync(window.Engine, container, ContainerToolsSource.Default(window.Releases).Local
                    .Select(l => Path.Combine(l, "linux-" + Turns.Processor)).First(Directory.Exists), CancellationToken.None);
            IReadOnlyList<DotnetProcess> there = await ContainerTools.ProcessesAsync(window.Engine, container, executable, CancellationToken.None);
            return (executable, there.Single(p => p.CommandLine.Contains("Turns.dll", StringComparison.Ordinal)).Id);
        }), $"the tools in {container} and the program's id there");
        AdapterPlace place = new(arguments => window.Engine.Command(ContainerTools.AdapterCommand(container, tools, arguments)), ContainerTools.SymbolCache, map, container);
        Assert.Null(Ui.Await(window.Debugger.AttachAsync(id, $"Turns in {container}", place: place), "the debugger to attach through the path map"));
    }

    /// <summary>Waits for the program to stop at its breakpoint, failing with what the status bar said when the attach failed.</summary>
    private static void StoppedAtBreakpoint(MainWindow window, string what)
    {
        Ui.WaitFor(() => window.Debugger.Session is { State: DebugState.Paused, StopReason: Passenger.Dap.StopReasons.Breakpoint }
            || window.Status is { } said && (said.StartsWith("Could not", StringComparison.Ordinal) || said.StartsWith("Cannot", StringComparison.Ordinal)),
            $"{what} to stop at its breakpoint");
        Assert.True(window.Debugger.Session is { State: DebugState.Paused }, $"{what} did not stop at its breakpoint: {window.Status}");
    }

    /// <summary>Waits for the stop to show in the editor's file, failing with where the frames said it was.</summary>
    private static void ShownAt(MainWindow window, int line)
    {
        DebugSession session = window.Debugger.Session!;
        try
        {
            Ui.WaitFor(() => window.EditorArea.CodeEditor.LineMarks.Contains(new LineMark(line, LineMarkKind.ExecutionPoint)), "the stop to show in the editor");
        }
        catch (TimeoutException)
        {
            IReadOnlyList<Passenger.Dap.DapStackFrame> frames = Ui.Await(session.StackTraceAsync(session.StoppedThread ?? 0), "the stop's frames");
            Assert.Fail("The stop did not show in the editor; its frames: "
                + string.Join(", ", frames.Take(3).Select(f => $"{f.Name} at {f.Source?.Path}:{f.Line}")));
        }
    }

    private static string Evaluate(DebugSession session, string expression)
    {
        IReadOnlyList<Passenger.App.Debugging.LiveFrame> frames = Ui.Await(session.StackTraceAsync(session.StoppedThread ?? 0), "the stop's frames");
        return Ui.Await(session.EvaluateAsync(expression, frames[0], Dap.EvaluateContexts.Watch), $"{expression} to be evaluated").Result;
    }

    /// <summary>The program the tests debug, built here in Debug for .NET 10 several ways (as it is, naming the container's
    /// paths, naming a Windows machine's, in two checkouts as their images' builds name them), each copied into an image of
    /// .NET's runtime (Debian's, and Alpine's for musl),
    /// and Passenger's container tools for the engine's processor made where a dev build finds them
    /// (artifacts/container-tools), as <c>just container-tools</c> makes them: a publish of each system, some seconds when
    /// they are up to date. The images carry the run's label and go with the run's containers as it ends (Docker.RemoveEverything).</summary>
    public sealed class Turns : IAsyncLifetime
    {
        private const string Program = """
            // A program that counts its turns until it is ended, for the debugger to attach to in a container.
            int turn = 0;
            while (true)
            {
                turn++;
                string said = $"turn {turn}";
                Console.WriteLine(said);
                Thread.Sleep(100);
            }

            """;

        private const string Project = $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>{TestProjects.Framework}</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
                <AssemblyName>Turns</AssemblyName>
              </PropertyGroup>
            </Project>

            """;

        private readonly string root;

        public Turns() => root = TestFolders.Unowned("turns-");

        public async ValueTask InitializeAsync()
        {
            WhyNot = await Docker.WhyNotAsync();
            if (WhyNot is not null)
            {
                return;
            }
            Processor = await ContainerPrograms.ProcessorAsync();
            Rid = $"linux-{Processor}";
            await Task.WhenAll(ContainerPrograms.PublishAsync(Rid), ContainerPrograms.PublishAsync($"linux-musl-{Processor}"));
            await Task.WhenAll(
                BuildHostAsync(),
                BuildMappedAsync(),
                BuildWindowsAsync(),
                BuildComposedAsync(),
                BuildDeterministicAsync());

            async Task BuildHostAsync()
            {
                string host = await Build("host", null);
                Task<string> glibc = Image("glibc", SupportedVersions.Images.Containers.DotnetRuntime, host, null);
                Task<string> alpine = Image("alpine", SupportedVersions.Images.Containers.DotnetRuntimeAlpine, host, null);
                await Task.WhenAll(glibc, alpine);
                Glibc = await glibc;
                Alpine = await alpine;
            }

            async Task BuildMappedAsync()
            {
                string mapped = await Build("mapped", "/src/Turns/");
                Mapped = await Image("mapped", SupportedVersions.Images.Containers.DotnetRuntime, mapped, Folder("mapped"));
            }

            async Task BuildWindowsAsync()
            {
                string windows = await Build("windows", @"C:\work\Turns\");
                Windows = await Image("windows", SupportedVersions.Images.Containers.DotnetRuntime, windows, null);
            }

            async Task BuildComposedAsync()
            {
                Composed = await Checkout("composed", "/src/");
                // A copy of the program elsewhere in the folder, whose Program.cs ends as the image's does: only the Dockerfile tells them apart.
                await File.WriteAllTextAsync(Path.Combine(Directory.CreateDirectory(Path.Combine(Composed, "samples", "Turns")).FullName, "Program.cs"), Program);
                await File.WriteAllTextAsync(Path.Combine(Composed, "Dockerfile"), $"""
                    FROM {SupportedVersions.Images.Containers.DotnetRuntime} AS build
                    WORKDIR /src
                    COPY . .

                    FROM {SupportedVersions.Images.Containers.DotnetRuntime}
                    COPY --from=build /src/out/ /app/
                    ENTRYPOINT ["dotnet", "/app/Turns.dll"]

                    """);
            }

            async Task BuildDeterministicAsync()
            {
                Deterministic = await Checkout("deterministic", "/_/");
                await File.WriteAllTextAsync(Path.Combine(Deterministic, "Dockerfile"), $"""
                    FROM {SupportedVersions.Images.Containers.DotnetRuntime}
                    COPY out/ /app/
                    ENTRYPOINT ["dotnet", "/app/Turns.dll"]

                    """);
                DeterministicImage = $"ptest{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}-turns:deterministic";
                await Docker.RunAsync(["build", "-q", .. await Docker.LoadAsync(), "--label", Docker.RunLabel, "-t", DeterministicImage, Deterministic]);
            }
        }

        /// <summary>A person's checkout of the program, Turns/ in a folder of its own, its Dockerfile's build copying the
        /// folder in at <paramref name="copiedTo"/>, where the PDB names its sources: built here into its out/ so.</summary>
        private async Task<string> Checkout(string variant, string copiedTo)
        {
            string folder = PathNames.Canonical(Directory.CreateDirectory(Path.Combine(root, "checkout-" + variant)).FullName);
            await ContainerPrograms.BuildAsync(Path.Combine(folder, "Turns"), Project, Program, Path.Combine(folder, "out"), copiedTo + "Turns/");
            return folder;
        }

        /// <summary>A checkout whose Dockerfile copies it into /src, which its PDB names, holding a copy of the program under
        /// samples/ too, for its own Compose file to build and run.</summary>
        public string Composed { get; private set; } = string.Empty;

        /// <summary>A checkout built deterministically, its PDB naming <c>/_/Turns/Program.cs</c>.</summary>
        public string Deterministic { get; private set; } = string.Empty;

        /// <summary>The deterministic build's image, which holds the build alone.</summary>
        public string DeterministicImage { get; private set; } = string.Empty;

        /// <summary>Why no container runs here, or null.</summary>
        public string? WhyNot { get; private set; }

        /// <summary>The engine's processor, as .NET names it (x64, arm64).</summary>
        public static string Processor { get; private set; } = "x64";

        /// <summary>The tools' glibc system for the engine.</summary>
        public string Rid { get; private set; } = "linux-x64";

        public string Glibc { get; private set; } = string.Empty;

        public string Alpine { get; private set; } = string.Empty;

        public string Mapped { get; private set; } = string.Empty;

        public string Windows { get; private set; } = string.Empty;

        /// <summary>A build's project folder, canonical, as the IDE names it.</summary>
        public string Folder(string variant) => PathNames.Canonical(Path.Combine(root, variant, "Turns"));

        public string Source(string variant) => Path.Combine(Folder(variant), "Program.cs");

        /// <summary>The tools for a system as the release carries them: their folder's files in a gzipped tar.</summary>
        public byte[] Archive(string rid)
        {
            using MemoryStream packed = new();
            using (GZipStream zipped = new(packed, CompressionLevel.Fastest, leaveOpen: true))
            {
                TarFile.CreateFromDirectory(Path.Combine(Debugging.Helpers.Debuggees.Root, "artifacts", "container-tools", rid), zipped, includeBaseDirectory: false);
            }
            return packed.ToArray();
        }

        /// <summary>The program's project in a folder of its own, built in Debug with its paths mapped to <paramref name="mapped"/>
        /// (the PDB naming them so) or not; its output folder.</summary>
        private async Task<string> Build(string variant, string? mapped)
        {
            string output = Path.Combine(root, "out", variant);
            await ContainerPrograms.BuildAsync(Path.Combine(root, variant, "Turns"), Project, Program, output, mapped);
            return output;
        }

        /// <summary>An image of the build on a runtime image, with its sources at /src/Turns when given; its tag.</summary>
        private Task<string> Image(string variant, string from, string build, string? sources) =>
            ContainerPrograms.ImageAsync(Path.Combine(root, "image-" + variant), variant, from, build, "Turns", sources, sources is null ? null : "/src/Turns/");

        public ValueTask DisposeAsync()
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
            return ValueTask.CompletedTask;
        }
    }
}
