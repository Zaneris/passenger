using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Debugging;

/// <summary>Unity 7 runs C# on CoreCLRs of its own, the editor's and its players', each started by Unity's program through
/// its libcoreclr's coreclr_initialize: the debugger launches a program on the editor's and attaches to one held at its
/// start on the player's, each through the debugger's libraries beside that runtime, and stops at a breakpoint, steps and
/// evaluates there. A small C host built here starts the runtime on a debuggee, so none of Unity's own code runs; the tests
/// run where Unity 7 is installed as its Hub lays it out on macOS, with a C compiler, and skip elsewhere saying why.</summary>
[Collection(DebugSession.Collection)]
[AboutMacOS("Unity 7's runtimes as its macOS installation lays them out")]
public class UnityRuntimeTests(ITestOutputHelper testOutputHelper)
{
    /// <summary>A program that starts the CoreCLR in a folder through its own coreclr_initialize, as an embedding program
    /// does, and runs one assembly's Main on it: host RUNTIME_NATIVE_DIR RUNTIME_LIB_DIR APP.dll [ARGS...].</summary>
    private const string HostSource = """
        #include <dirent.h>
        #include <dlfcn.h>
        #include <limits.h>
        #include <stdio.h>
        #include <stdlib.h>
        #include <string.h>

        typedef int (*initialize_fn)(const char*, const char*, int, const char**, const char**, void**, unsigned int*);
        typedef int (*execute_fn)(void*, unsigned int, int, const char**, const char*, unsigned int*);
        typedef int (*shutdown_fn)(void*, unsigned int, int*);

        static char* append(char* list, const char* folder, const char* name)
        {
            size_t length = list ? strlen(list) : 0;
            size_t more = strlen(folder) + strlen(name) + 3;
            char* grown = realloc(list, length + more);
            snprintf(grown + length, more, "%s%s/%s", length ? ":" : "", folder, name);
            return grown;
        }

        int main(int argc, const char** argv)
        {
            char app[PATH_MAX], appFolder[PATH_MAX], coreclrPath[PATH_MAX];
            if (argc < 4 || !realpath(argv[3], app))
            {
                fprintf(stderr, "usage: host RUNTIME_NATIVE_DIR RUNTIME_LIB_DIR APP.dll [ARGS...]\n");
                return 2;
            }
            strcpy(appFolder, app);
            *strrchr(appFolder, '/') = 0;
            snprintf(coreclrPath, sizeof coreclrPath, "%s/libcoreclr.dylib", argv[1]);
            void* coreclr = dlopen(coreclrPath, RTLD_NOW | RTLD_LOCAL);
            if (!coreclr)
            {
                fprintf(stderr, "dlopen: %s\n", dlerror());
                return 3;
            }
            char* tpa = NULL;
            DIR* lib = opendir(argv[2]);
            for (struct dirent* entry; lib && (entry = readdir(lib));)
            {
                size_t length = strlen(entry->d_name);
                if (length > 4 && strcmp(entry->d_name + length - 4, ".dll") == 0)
                {
                    tpa = append(tpa, argv[2], entry->d_name);
                }
            }
            tpa = append(tpa, appFolder, strrchr(app, '/') + 1);
            const char* keys[] = { "TRUSTED_PLATFORM_ASSEMBLIES", "APP_PATHS", "NATIVE_DLL_SEARCH_DIRECTORIES" };
            const char* values[] = { tpa, appFolder, argv[1] };
            void* handle = NULL;
            unsigned int domain = 0, exitCode = 0;
            int hr = ((initialize_fn)dlsym(coreclr, "coreclr_initialize"))(argv[0], "host", 3, keys, values, &handle, &domain);
            if (hr < 0)
            {
                fprintf(stderr, "coreclr_initialize: 0x%08x\n", hr);
                return 4;
            }
            hr = ((execute_fn)dlsym(coreclr, "coreclr_execute_assembly"))(handle, domain, argc - 4, argv + 4, app, &exitCode);
            int latched = 0;
            ((shutdown_fn)dlsym(coreclr, "coreclr_shutdown_2"))(handle, domain, &latched);
            return hr < 0 ? 5 : (int)exitCode;
        }

        """;

    private static readonly string MyClass = Debuggees.Source("DebuggableConsoleApp", "MyClass.cs");

    /// <summary>MyClass.MyMethod's call of AnotherClass.MyStaticMethod, its locals all set by then.</summary>
    private static readonly int CallsAnother = Debuggees.Line("DebuggableConsoleApp", "MyClass.cs", "AnotherClass.MyStaticMethod();");

    /// <summary>The host, built once for the flow's steps into a folder of its test's; null with why where it cannot be.</summary>
    private static readonly Lazy<Task<(string? Host, string? Why)>> Host = new(BuildHostAsync);

    [Fact]
    public async Task The_debugger_follows_programs_on_Unity_7s_editor_and_player_runtimes_as_one_flow()
    {
        await Flow.StepApartAsync("a program launched on unity 7s editor runtime stops at a breakpoint steps and evaluates", () => new UnityRuntimeTests(testOutputHelper),
            t => t.A_program_launched_on_Unity_7s_editor_runtime_stops_at_a_breakpoint_steps_and_evaluates());
        await Flow.StepApartAsync("a program held at its start on unity 7s player runtime is attached to stopped stepped and evaluated", () => new UnityRuntimeTests(testOutputHelper),
            t => t.A_program_held_at_its_start_on_Unity_7s_player_runtime_is_attached_to_stopped_stepped_and_evaluated());
        await Flow.StepApartAsync("a unity editor is named for its project and only the projects own code is the users", () => new UnityRuntimeTests(testOutputHelper),
            t => t.A_Unity_editor_is_named_for_its_project_and_only_the_projects_own_code_is_the_users());
    }

    /// <summary>The host run as a Unity editor is laid out (Unity.app's executable) on a project, its runtime Unity's editor's,
    /// held at its start: Attach to Process names it for its project, and attached as Passenger attaches to a Unity editor,
    /// only code under the project's Assets and Packages is the user's, so the program's own module, unoptimized but no part
    /// of the project, is not.</summary>
    private async Task A_Unity_editor_is_named_for_its_project_and_only_the_projects_own_code_is_the_users()
    {
        (string host, string runtime) = await Ready(editor: true);
        string folder = TestFolders.Create("unity-editor-");
        string editor = Path.Combine(folder, "Hub", "Unity.app", "Contents", "MacOS", UnityPrograms.EditorExecutable);
        Directory.CreateDirectory(Path.GetDirectoryName(editor)!);
        File.Copy(host, editor);
        string project = Path.Combine(folder, "Probe");
        TestFolders.Write(project, Passenger.Workspace.UnityProject.VersionFile, "m_EditorVersion: 7000.0.0a22\n");
        Directory.CreateDirectory(Path.Combine(project, Passenger.Workspace.UnityProject.Assets));
        ProcessStartInfo start = ChildProcesses.Command(editor, [Path.Combine(runtime, "native"), Path.Combine(runtime, "lib"), Debuggees.Program("DebuggableConsoleApp"),
            UnityPrograms.ProjectFlag, project]);
        foreach ((string name, string value) in HeldStart.Variables(changeable: false))
        {
            start.Environment[name] = value;
        }
        using Process program = ChildProcesses.Start(start);
        try
        {
            DotnetProcess listed = Passenger.App.Unity.UnityDebugging.Known(DotnetProcesses.Describe(program.Id)
                ?? throw new Xunit.Sdk.XunitException($"The program run as a Unity editor, process {program.Id}, could not be described"));
            Assert.True(listed.Program == "Probe (Unity Editor)", $"Attach to Process names a Unity editor on Probe {listed.Program}, not for its project");
            Passenger.App.Debugging.OwnCode own = Passenger.App.Unity.UnityDebugging.OwnIn(listed, [folder])
                ?? throw new Xunit.Sdk.XunitException("A Unity editor's user code was not told apart from others'");
            Assert.True(own.Alone && own.Folders.SequenceEqual(Passenger.Workspace.UnityProject.OwnFolders(PathNames.Canonical(project))),
                $"A Unity editor on {project} opened from {folder} takes [{string.Join(", ", own.Folders)}] as the user's code{(own.Alone ? string.Empty : " beside every unoptimized module")}, not the project's own folders alone");
            ConcurrentQueue<DapModule> modules = new();
            await using DebugSession session = DebugSession.ForAttach(testOutputHelper, program);
            session.Connection.EventReceived += (name, body) =>
            {
                if (name == DapEvents.Module && body.Deserialize<ModuleEvent>(DapConnection.Options) is { } loaded)
                {
                    modules.Enqueue(loaded.Module);
                }
            };
            await session
                .InitializeAsync()
                .AttachAsync(program.Id, own: own.Folders, ownAlone: own.Alone)
                .WaitForInitializedEvent();
            await session.BreakpointsAsync(CallsAnother, MyClass).ConfigurationDoneAsync();
            await session.WaitForStoppedEvent();
            DapModule? app = modules.LastOrDefault(m => m.Name.StartsWith("DebuggableConsoleApp", StringComparison.Ordinal));
            Assert.True(app is { IsUserCode: false }, $"Attached as to a Unity editor, the program's own module, built unoptimized outside the project, "
                + $"{(app is null ? "never loaded" : "was the user's code")}, so Just My Code steps into a Unity editor's own assemblies");
        }
        finally
        {
            ChildProcesses.Kill(program);
        }
    }

    private async Task A_program_launched_on_Unity_7s_editor_runtime_stops_at_a_breakpoint_steps_and_evaluates()
    {
        (string host, string runtime) = await Ready(editor: true);
        await using DebugSession session = DebugSession.ForLaunch(testOutputHelper);
        await session
            .InitializeAsync()
            .LaunchAsync(host, stopAtEntry: false, justMyCode: true, arguments: [Path.Combine(runtime, "native"), Path.Combine(runtime, "lib"), Debuggees.Program("DebuggableConsoleApp")])
            .WaitForInitializedEvent();
        await session.BreakpointsAsync(CallsAnother, MyClass).ConfigurationDoneAsync();
        await StopsStepsAndEvaluates(session, runtime, "launched on Unity 7's editor runtime");
    }

    private async Task A_program_held_at_its_start_on_Unity_7s_player_runtime_is_attached_to_stopped_stepped_and_evaluated()
    {
        (string host, string runtime) = await Ready(editor: false);
        ProcessStartInfo start = ChildProcesses.Command(host, [Path.Combine(runtime, "native"), Path.Combine(runtime, "lib"), Debuggees.Program("DebuggableConsoleApp")]);
        foreach ((string name, string value) in HeldStart.Variables(changeable: false))
        {
            start.Environment[name] = value;
        }
        using Process program = ChildProcesses.Start(start);
        try
        {
            await using DebugSession session = DebugSession.ForAttach(testOutputHelper, program);
            await session
                .InitializeAsync()
                .AttachAsync(program.Id)
                .WaitForInitializedEvent();
            // The attach lets the held program go once the debugger has hold of its runtime.
            await session.BreakpointsAsync(CallsAnother, MyClass).ConfigurationDoneAsync();
            await StopsStepsAndEvaluates(session, runtime, "held at its start on Unity 7's player runtime and attached to");
        }
        finally
        {
            ChildProcesses.Kill(program);
        }
    }

    /// <summary>From the breakpoint before MyMethod's call of AnotherClass.MyStaticMethod: the locals as they are, a step into
    /// the call and out of it, and an evaluation calling a method of the program and reading where its runtime lies.</summary>
    private static async Task StopsStepsAndEvaluates(DebugSession session, string runtime, string what)
    {
        StoppedEvent stopped = await session.WaitForStoppedEvent();
        Assert.True(stopped.Line == CallsAnother && Path.GetFileName(stopped.Source?.Path) == "MyClass.cs",
            $"The program {what} stopped at {stopped.Source?.Path}:{stopped.Line}, not its breakpoint at MyClass.cs:{CallsAnother}");
        int thread = stopped.ThreadId!.Value;
        List<DapVariable> locals = await session.LocalsAsync(stopped);
        Assert.True(locals.FirstOrDefault(l => l.Name == "myInt")?.Value == "4",
            $"The program {what} showed its local myInt as {locals.FirstOrDefault(l => l.Name == "myInt")?.Value ?? "nothing"} at its breakpoint, not 4");

        await session.StepInAsync(thread);
        DapStackFrame inside = (await session.StackTraceAsync((await session.WaitForStoppedEvent()).ThreadId!.Value)).StackFrames.First();
        Assert.True(inside.Name.Contains("AnotherClass.MyStaticMethod", StringComparison.Ordinal), $"Step Into in the program {what} stopped in {inside.Name}, not AnotherClass.MyStaticMethod");
        await session.StepOutAsync(thread);
        StoppedEvent back = await session.WaitForStoppedEvent();
        Assert.True(back.Line == CallsAnother, $"Step Out in the program {what} stopped on line {back.Line}, not back on the call at line {CallsAnother}");

        int frame = (await session.TopFrameAsync(thread)).Id;
        EvaluateResponse called = await session.EvaluateAsync(frame, "myInt + DoubleNumber(myIntParam)");
        Assert.True(called.Result == "16", $"In the program {what}, myInt + DoubleNumber(myIntParam) evaluated to {called.Result}, not 16");
        EvaluateResponse folder = await session.EvaluateAsync(frame, "System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory()");
        string lib = Path.Combine(runtime, "lib") + Path.DirectorySeparatorChar;
        Assert.True(folder.Result == $"\"{lib}\"", $"The program {what} evaluated its runtime's folder as {folder.Result}, not Unity's {lib}");
    }

    /// <summary>The host and the Unity 7 runtime a step runs on, the editor's or the player's; the step is skipped saying why
    /// where either is missing.</summary>
    private static async Task<(string Host, string Runtime)> Ready(bool editor)
    {
        if (!OperatingSystem.IsMacOS())
        {
            Assert.Skip("Unity 7's alpha is installed and its runtimes' layout known on macOS alone");
        }
        string? unity = Installations().FirstOrDefault();
        if (unity is null)
        {
            Assert.Skip($"No Unity 7 editor is installed in {string.Join(" or ", EditorFolders)}");
        }
        string runtime = editor ? Path.Combine(unity, "Unity.app", "Contents", "Resources", "Scripting", "CoreCLR")
            : Path.Combine(unity, "PlaybackEngines", "MacStandaloneSupport", "Variations", "CoreCLRShared", "arm64", "CoreCLR");
        if (!File.Exists(Path.Combine(runtime, "native", "libcoreclr.dylib")))
        {
            Assert.Skip($"Unity 7 at {unity} carries no {(editor ? "editor" : "Mac CoreCLR player")} runtime at {runtime}");
        }
        (string? host, string? why) = await Host.Value;
        if (host is null)
        {
            Assert.Skip(why!);
        }
        return (host, runtime);
    }

    /// <summary>Where Unity's Hub installs editors on macOS: the machine's Applications and the person's own.</summary>
    private static string[] EditorFolders =>
        ["/Applications/Unity/Hub/Editor", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Applications", "Unity", "Hub", "Editor")];

    /// <summary>Each Unity 7 editor installed (its versions are 7000's), newest name first.</summary>
    private static IEnumerable<string> Installations() => EditorFolders.Where(Directory.Exists)
        .SelectMany(folder => Directory.EnumerateDirectories(folder, "7000.*"))
        .OrderByDescending(folder => Path.GetFileName(folder), StringComparer.Ordinal);

    /// <summary>The host built by the developer folder's clang into a folder of the test's; none where no developer folder is
    /// chosen, so no compiler is asked for and the system offers no install.</summary>
    private static async Task<(string? Host, string? Why)> BuildHostAsync()
    {
        TimeSpan limit = TimeSpan.FromMinutes(2).Scaled();
        ChildResult chosen = await ChildProcesses.RunAsync(ChildProcesses.Command("/usr/bin/xcode-select", ["--print-path"]), limit: limit);
        if (!chosen.Succeeded || !Directory.Exists(chosen.Output.Trim()))
        {
            return (null, "No developer folder is chosen (xcode-select --print-path), so no C compiler builds the host that starts Unity's runtime");
        }
        ChildResult found = await ChildProcesses.RunAsync(ChildProcesses.Command("/usr/bin/xcrun", ["--find", "clang"]), limit: limit);
        if (!found.Succeeded)
        {
            return (null, $"The developer folder {chosen.Output.Trim()} has no clang to build the host that starts Unity's runtime: {found.Error.Trim()}");
        }
        string folder = TestFolders.Create("unity-host-");
        string source = TestFolders.Write(folder, "host.c", HostSource);
        string host = Path.Combine(folder, "host");
        // Through xcrun, which gives clang the SDK its system headers are in.
        ChildResult built = await ChildProcesses.RunAsync(ChildProcesses.Command("/usr/bin/xcrun", ["clang", "-O0", "-g", "-o", host, source]), limit: limit);
        Assert.True(built.Succeeded, $"clang could not build the host that starts Unity's runtime:\n{built.Output}{built.Error}");
        return (host, null);
    }
}
