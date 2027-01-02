using System.Buffers;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Passenger.Core;

/// <summary>Every program Passenger starts is started here, one way: no shell and no window, an input of its own (never
/// the IDE's), UTF-8 streams (on Windows the IDE's console too, in UTF-8: <see cref="SharedConsole"/>; a line of output
/// that is no UTF-8 read in the system's code page: <see cref="ChildEncoding"/>), none of a git hook's repository
/// variables, its folder's PWD as the disk names it, and a line in the log when it fails or takes a while, or for every
/// one with the debug log on (<see cref="Started"/>, <see cref="Ended"/>): one the IDE ended itself (<see cref="Kill"/>,
/// <see cref="Ending"/>) did not fail, nor did a question whose exit code is its answer. None outlives the IDE, however
/// the IDE ends (<see cref="Lifeline"/>), but what a person's program left (<see cref="Leave"/>) and one started apart
/// (<see cref="StartApart"/>). A program run in the terminal is taken on (<see cref="Adopt"/>).</summary>
public static partial class ChildProcesses
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>What a git hook exports to point git at its own repository: a child (git, or tests run from a hook) would
    /// otherwise take it for its folder's.</summary>
    private static readonly string[] HookVariables =
    [
        GitVariables.Dir, GitVariables.WorkTree, GitVariables.IndexFile, GitVariables.ObjectDirectory, GitVariables.AlternateObjectDirectories,
        GitVariables.CommonDir, GitVariables.Prefix, GitVariables.Namespace, GitVariables.QuarantinePath,
    ];

    /// <summary>A child started; raised on the thread that started it, for the IDE's log.</summary>
    public static event EventHandler<ChildStart>? Started;

    /// <summary>A child ended; raised on any thread, for the IDE's log.</summary>
    public static event EventHandler<ChildEnd>? Ended;

    /// <summary>The children the IDE is ending, by process id, until their end is told.</summary>
    private static readonly ConcurrentDictionary<int, byte> EndedHere = new();

    /// <summary>How long a child that has exited has its output read before what it left holding it is ended: what is in the
    /// pipes is read at once, and only a job it left running, which holds them for as long as it lives, takes longer.</summary>
    private static readonly TimeSpan OutputGrace = TimeSpan.FromSeconds(2);

    /// <summary>How a command line is said wherever Passenger logs or shows one: <see cref="Display"/> until the IDE gives
    /// its mask for secrets as it starts, so no program's secret reaches the log or a window.</summary>
    public static Func<ProcessStartInfo, string> Shown { get; set; } = Display;

    /// <summary>A program and its arguments, to run in a folder (the IDE's own when none is given), its PWD that folder as
    /// the disk names it (<see cref="NameFolder"/>). A headless Godot goes without its HID gamepads
    /// (<see cref="GodotExecutables.HidGamepads"/>), here so that none is started with them.</summary>
    public static ProcessStartInfo Command(string program, IEnumerable<string> arguments, string? folder = null)
    {
        ProcessStartInfo start = new(program, arguments);
        if (folder is not null)
        {
            start.WorkingDirectory = folder;
        }
        foreach (string variable in HookVariables)
        {
            start.Environment.Remove(variable);
        }
        NameFolder(start, folder);
        if (GodotExecutables.RunsHeadless(start.ArgumentList))
        {
            start.Environment.TryAdd(GodotExecutables.HidGamepads, GodotExecutables.HidGamepadsOff);
        }
        return start;
    }

    /// <summary><see cref="Command(string, IEnumerable{string}, string?)"/> given these variables (<see cref="WithVariables"/>).</summary>
    public static ProcessStartInfo Command(string program, IEnumerable<string> arguments, string? folder, IEnumerable<KeyValuePair<string, string>>? variables) =>
        WithVariables(Command(program, arguments, folder), variables);

    /// <summary>A start given these variables over what it has, each in turn, so a later one of a name stands; none for null.</summary>
    public static ProcessStartInfo WithVariables(ProcessStartInfo start, IEnumerable<KeyValuePair<string, string>>? variables)
    {
        foreach ((string name, string value) in variables ?? [])
        {
            start.Environment[name] = value;
        }
        return start;
    }

    /// <summary>Gives a child the PWD of its folder as <see cref="PathNames.Canonical"/> names it, never the one the IDE's
    /// own start inherited, which may name that folder through a link or in other letter case (<c>cd ~/documents/app</c>):
    /// a program taking its PWD as its folder's name, as a shell or a build does, would name every path it makes so.</summary>
    private static void NameFolder(ProcessStartInfo start, string? folder)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        try
        {
            start.Environment["PWD"] = PathNames.Canonical(folder ?? Environment.CurrentDirectory);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The IDE's own folder is gone or shut: no name the child could check against its folder.
            start.Environment.Remove("PWD");
        }
    }

    /// <summary>The .NET command line (<see cref="Dotnet.Host"/>, the folder's projects') with these arguments, in English (the
    /// IDE reads it), no first-run banner; an SDK's command (<see cref="RunsSdk"/>) sending no telemetry unasked
    /// (<see cref="SendingNoTelemetry(ProcessStartInfo)"/>), in Passenger's own temporary folder where it builds nothing of
    /// the person's (<see cref="SdkTemporary"/>). It builds in its own process and nodes, never MSBuild's server; a node left
    /// is the IDE's alone, ending with it (<see cref="Lifeline"/>). A <see cref="FileNotFoundException"/> where none is.</summary>
    public static ProcessStartInfo DotnetCommand(IEnumerable<string> arguments, string? folder = null)
    {
        string[] given = [.. arguments];
        return TakingDotnet(InOwnTemporary(AsDotnet(Command(Dotnet.Host(folder), given, DotnetFolder(given, folder)), RunsSdk(given)), given), folder);
    }

    /// <summary><see cref="DotnetCommand(IEnumerable{string}, string?)"/> of the dotnet at <paramref name="host"/>, an
    /// installation's own, in place of the folder's.</summary>
    public static ProcessStartInfo DotnetCommand(string host, IEnumerable<string> arguments, string? folder)
    {
        string[] given = [.. arguments];
        return InOwnTemporary(AsDotnet(Command(host, given, DotnetFolder(given, folder)), RunsSdk(given)), given);
    }

    /// <summary>A start of dotnet given Passenger's own temporary folder where its command builds nothing of the person's
    /// (<see cref="SdkTemporary.Takes"/>).</summary>
    private static ProcessStartInfo InOwnTemporary(ProcessStartInfo start, IReadOnlyList<string> arguments) =>
        SdkTemporary.Takes(arguments) ? SdkTemporary.Give(start) : start;

    /// <summary>A start of a .NET or Avalonia tool run for a folder's code given each of <see cref="TelemetryOptOuts.All"/>
    /// its environment lacks: a value the person set stands, whatever it says. Never a program's own run, nor the terminal's
    /// shell, whose environment is the person's.</summary>
    public static ProcessStartInfo SendingNoTelemetry(ProcessStartInfo start)
    {
        foreach (string variable in TelemetryOptOuts.All)
        {
            start.Environment.TryAdd(variable, TelemetryOptOuts.On);
        }
        return start;
    }

    /// <summary>The variables a tool is started with over an environment it inherits, with each of
    /// <see cref="TelemetryOptOuts.All"/> that neither they nor <paramref name="inherited"/> (this process's own environment
    /// where null) set, as <see cref="SendingNoTelemetry(ProcessStartInfo)"/> gives a start.</summary>
    public static Dictionary<string, string> SendingNoTelemetry(IReadOnlyDictionary<string, string>? variables, Func<string, string?>? inherited = null)
    {
        inherited ??= Environment.GetEnvironmentVariable;
        Dictionary<string, string> sent = new(variables ?? new Dictionary<string, string>(), OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (string variable in TelemetryOptOuts.All)
        {
            if (!sent.ContainsKey(variable) && inherited(variable) is null)
            {
                sent[variable] = TelemetryOptOuts.On;
            }
        }
        return sent;
    }

    /// <summary>Where a dotnet run for <paramref name="folder"/> works: there, but where the command runs an SDK (anything but
    /// a program's own, <see cref="RunsSdk"/>), which the dotnet takes from the global.json over the folder it works in, whose
    /// sdk.paths may name the folder's own, and the folder or that global.json's is not trusted (<see cref="Dotnet.TakesOnlyTrusted"/>):
    /// there the person's home (above it, the disk's root, where the folder holds the home folder), the folder named in the
    /// arguments where the command needs it.</summary>
    private static string? DotnetFolder(IReadOnlyList<string> arguments, string? folder)
    {
        if (folder is null || !RunsSdk(arguments) || Dotnet.TakesOnlyTrusted(folder))
        {
            return folder;
        }
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return home.Length > 0 && !PathNames.Within(PathNames.Canonical(home), PathNames.Canonical(folder)) ? home : Path.GetPathRoot(Path.GetFullPath(folder));
    }

    /// <summary>Whether dotnet runs an SDK for these arguments: every command but a program's own, named by its path (an
    /// assembly, an app) or after <c>exec</c>.</summary>
    internal static bool RunsSdk(IReadOnlyList<string> arguments) => arguments is not [var first, ..]
        || !(first == "exec" || first.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || first.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));

    /// <summary>A start for a folder whose projects take an installation of their own (<see cref="Dotnet.Apart"/>) given it as
    /// DOTNET_ROOT, so what it starts finds that installation's runtimes, and MSBuild's locator its SDKs, before any other.</summary>
    private static ProcessStartInfo TakingDotnet(ProcessStartInfo start, string? folder)
    {
        if (Dotnet.Apart(folder) is { } root)
        {
            start.Environment[RuntimeVariables.Root] = root;
        }
        return start;
    }

    /// <summary>The variable naming the .NET installation an apphost of this process's processor takes its runtime from.</summary>
    public static string OwnRootVariable { get; } = RuntimeVariables.RootFor(RuntimeInformation.ProcessArchitecture.ToString());

    /// <summary>The variables of a test host of <paramref name="folder"/> with the installation it runs on named (<see
    /// cref="OwnRootVariable"/>), the folder's or <paramref name="runs"/>, for the programs its tests start in turn: an apphost
    /// looks for .NET there, else only where the system keeps one. As given where they name one themselves, or this process's
    /// environment (<paramref name="inherited"/>, a test's stand-in for it) does and the host runs on no other
    /// (<see cref="Dotnet.Apart"/>), or where there is no .NET.</summary>
    public static Dictionary<string, string> NamingRuntime(Dictionary<string, string> variables, string folder, Func<string, string?>? inherited = null, DotnetFound? runs = null)
    {
        inherited ??= Environment.GetEnvironmentVariable;
        bool Named(Func<string, string?> variable) => variable(OwnRootVariable) is { Length: > 0 } || variable(RuntimeVariables.Root) is { Length: > 0 };
        if (Named(variables.GetValueOrDefault) || Dotnet.Find(folder) is not { } building)
        {
            return variables;
        }
        DotnetFound taken = runs ?? building;
        if (!PathNames.Same(taken.Root, building.Root) || Dotnet.Apart(folder) is not null || !Named(inherited))
        {
            variables[OwnRootVariable] = taken.Root;
        }
        return variables;
    }

    /// <summary>The helper host carried beside the app (src/Passenger.Helper), by its name.</summary>
    public const string HelperHost = "passenger-helper";

    /// <summary>What runs a Windows Forms program where there is no Windows, carried beside the app (src/Passenger.FormsHost).</summary>
    public const string FormsHost = "passenger-forms";

    /// <summary>One of Passenger's own helper programs (an assembly the app carries: Roslyn's server, the project host, the
    /// debug adapter) with these arguments, never on the person's dotnet: by the helper host's apphost beside the app, on
    /// its runtime, else the muxer of the runtime this build runs on, with the .NET command line's environment; or by the
    /// self-contained host in <paramref name="host"/> on its own (the debugger's x86 one). A
    /// <see cref="FileNotFoundException"/> when the host is missing.</summary>
    public static ProcessStartInfo HelperCommand(string assembly, IEnumerable<string> arguments, string? folder = null, string? host = null) => Through(HelperHost, assembly, arguments, folder, host);

    /// <summary>A Windows Forms program of Passenger's own (its designer) started where there is no Windows, as
    /// <see cref="HelperCommand"/> starts a helper, through the forms host beside the app.</summary>
    public static ProcessStartInfo FormsCommand(string assembly, IEnumerable<string> arguments, string? folder = null) => Through(FormsHost, assembly, arguments, folder, host: null);

    private static ProcessStartInfo Through(string name, string assembly, IEnumerable<string> arguments, string? folder, string? host)
    {
        string runtime = Path.TrimEndingDirectorySeparator(RuntimeEnvironment.GetRuntimeDirectory());
        string beside = host ?? AppContext.BaseDirectory;
        string helper = Path.Combine(beside, name + ".dll");
        string program = Path.Combine(beside, name + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));
        string muxer = Path.GetFullPath(Path.Combine(runtime, "..", "..", "..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));
        List<string> words = [];
        // A runtime with no muxer of its own (one found through DOTNET_ROOT) is found again by the apphost, as the app's was.
        if (host is null && !PathNames.Same(runtime, Path.TrimEndingDirectorySeparator(beside)) && File.Exists(muxer))
        {
            program = muxer;
            words.AddRange(["exec", "--fx-version", Path.GetFileName(runtime), helper]);
        }
        if (!File.Exists(program) || !File.Exists(helper))
        {
            throw new HelperMissingException(HelperHostMissing(beside), program);
        }
        return AsDotnet(Command(program, [.. words, assembly, .. arguments], folder), sdk: false);
    }

    /// <summary>A helper of the solution's (Roslyn's server, the project host) started with the runtime compacting its heap,
    /// which a solution's growing and shrinking leaves fragmented and no person waits on: in Passenger's own solution it
    /// took Roslyn's server from about 2,500 MB to 1,950 and the project host from 350–480 to 270 (#1153). A setting of
    /// the person's own stands; never a helper whose programs inherit it, as the debug adapter's debuggee would.</summary>
    public static ProcessStartInfo ConservingMemory(ProcessStartInfo start)
    {
        start.Environment.TryAdd(RuntimeVariables.ConserveMemory, HelperConservesMemory);
        return start;
    }

    /// <summary>The <see cref="RuntimeVariables.ConserveMemory"/> of <see cref="ConservingMemory"/>.</summary>
    public const string HelperConservesMemory = "7";

    /// <summary>A helper's start (<see cref="HelperCommand"/>) naming the person's .NET command line (<see cref="Dotnet.Host"/>,
    /// the one the folder's projects take) as the one MSBuild, its SDK resolvers and its tools take for the installation, as
    /// the command line names itself to the builds it runs: the helper's own host is none of the person's. Where there is
    /// none, none is named. What it runs of the person's sends no telemetry they have not asked for
    /// (<see cref="SendingNoTelemetry(ProcessStartInfo)"/>), and what it builds takes .NET Framework's files (<see cref="NetFrameworkBuilds"/>).</summary>
    public static ProcessStartInfo NamingDotnet(ProcessStartInfo start, string? folder = null)
    {
        NetFrameworkBuilds.Give(SendingNoTelemetry(start));
        try
        {
            start.Environment[RuntimeVariables.HostPath] = Dotnet.Host(folder);
        }
        catch (FileNotFoundException)
        {
            start.Environment.Remove(RuntimeVariables.HostPath);
        }
        return TakingDotnet(start, folder);
    }

    /// <summary>A helper's start that runs the .NET command line it finds on its PATH alone, never DOTNET_HOST_PATH's (Roslyn's
    /// server, for its restores and the programs it runs), given the folder's (<see cref="Dotnet.Host"/>) first on its PATH
    /// through <see cref="Dotnet.PathFolder"/>, whatever this process's PATH names yet; as it was where there is none, or no
    /// folder of the user's own lends it. Off the window's thread.</summary>
    public static ProcessStartInfo FindingDotnet(ProcessStartInfo start, string? folder, string state)
    {
        try
        {
            string first = Dotnet.PathFolder(Dotnet.HostFolder(folder), state);
            start.Environment["PATH"] = Programs.FirstOnPath(start.Environment.TryGetValue("PATH", out string? path) ? path ?? string.Empty : string.Empty, first);
        }
        catch (Exception unlent) when (unlent is IOException or UnauthorizedAccessException)
        {
            // No .NET command line, or no folder of the user's own: the PATH finds what it finds.
        }
        return start;
    }

    /// <summary>A start given the .NET command line's environment (<see cref="DotnetCommand(IEnumerable{string}, string?)"/>),
    /// sending no telemetry and given .NET Framework's build files (<see cref="NetFrameworkBuilds"/>) where it runs an <paramref name="sdk"/>.</summary>
    private static ProcessStartInfo AsDotnet(ProcessStartInfo start, bool sdk)
    {
        if (sdk)
        {
            NetFrameworkBuilds.Give(SendingNoTelemetry(start));
        }
        start.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
        start.Environment["DOTNET_NOLOGO"] = "1";
        // MSBuild writes UTF-8, which is how its output is read, on every Windows: by itself it does only from 10 1909 on.
        start.Environment["DOTNET_CLI_FORCE_UTF8_ENCODING"] = "true";
        // The SDK's switch for MSBuild's server, and MSBuild's own, which a person's environment may set over the SDK's.
        start.Environment[MSBuildNames.CliUseServer] = "0";
        start.Environment[MSBuildNames.UseServer] = "0";
        // No other build takes up a node of the IDE's, to have it ended under it when the IDE ends.
        start.Environment.TryGetValue(MSBuildNames.NodeHandshakeSalt, out string? salt);
        start.Environment[MSBuildNames.NodeHandshakeSalt] = string.Create(CultureInfo.InvariantCulture, $"{salt}passenger-{Environment.ProcessId}");
        // Set by dotnet test for what it runs: each node would hold the command's output open as its own.
        start.Environment.Remove(MSBuildNames.EnsureStdOutForTaskProcesses);
        // An SDK's own, from a Passenger started under one (dotnet run, dotnet test): the command finds the SDK its folder picks.
        foreach (string variable in (string[])[MSBuildNames.ExePath, MSBuildNames.ExtensionsPath, MSBuildNames.SdksPath, MSBuildNames.LoadMicrosoftTargetsReadOnly])
        {
            start.Environment.Remove(variable);
        }
        return start;
    }

    /// <summary>The IDE's own question of the .NET command line, asked in a folder of the person's and taken as its answer
    /// comes (<see cref="AnswerAsync"/>): <see cref="DotnetCommand(IEnumerable{string}, string?)"/> with the command line's telemetry off, so it ends
    /// with its answer, where it would send its telemetry for seconds after it, its folder held meanwhile on Windows (no
    /// one could delete or rename it).</summary>
    public static ProcessStartInfo DotnetQuestion(IEnumerable<string> arguments, string folder) => Asked(DotnetCommand(arguments, folder));

    /// <summary><see cref="DotnetQuestion(IEnumerable{string}, string)"/> of the dotnet at <paramref name="host"/>, an
    /// installation's own, in place of <see cref="Dotnet.Host"/>.</summary>
    public static ProcessStartInfo DotnetQuestion(string host, IEnumerable<string> arguments, string folder) => Asked(DotnetCommand(host, arguments, folder));

    private static ProcessStartInfo Asked(ProcessStartInfo start)
    {
        start.Environment[TelemetryOptOuts.DotnetCli] = TelemetryOptOuts.On;
        return start;
    }

    /// <summary>Starts a child that ends with the IDE. Its input is the caller's to write when it asked for it, and is
    /// otherwise closed at once, so the child reads nothing of the IDE's. The start is the child's from then on (another
    /// run needs another); what <see cref="Process.Start()"/> throws when it cannot start, this throws.</summary>
    public static Process Start(ProcessStartInfo start) => Start(start, answers: null);

    /// <summary><see cref="Start(ProcessStartInfo)"/> off the caller's thread when it has a context of its own (the UI
    /// thread's), on it otherwise: the fork costs a large process tens of milliseconds, which the window would wait
    /// out. The child is started, its id known, once the task is done; what the start throws, the task throws.</summary>
    public static Task<Process> StartAsync(ProcessStartInfo start) => StartOffAsync(start, answers: null);

    /// <summary>The fork, unheld: what started the child holds its own wait for it, and the window's end may wait for a
    /// start with no UI thread to come back to. What the start throws (its folder gone) is the caller's as it comes back,
    /// and seen as it is thrown, so a caller whose thread never runs again leaves it to no finalizer.</summary>
    private static async Task<Process> StartOffAsync(ProcessStartInfo start, IReadOnlyCollection<int>? answers)
    {
        if (SynchronizationContext.Current is null)
        {
            return Start(start, answers);
        }
        Task<Process> starting = BackgroundWork.Unheld(() => Start(start, answers));
        UnawaitedWork.Dismiss(starting);
        return await starting;
    }

    /// <summary><see cref="Start(ProcessStartInfo)"/>, with the exit codes that are the child's answer, not its failure.</summary>
    private static Process Start(ProcessStartInfo start, IReadOnlyCollection<int>? answers)
    {
        start.UseShellExecute = false;
        // On Windows, a console of its own, with no window, only where it cannot share the IDE's.
        start.CreateNoWindow = !OperatingSystem.IsWindows() || !SharedConsole.Ready();
        bool closeInput = !start.RedirectStandardInput;
        start.RedirectStandardInput = true;
        start.StandardInputEncoding ??= Utf8;
        if (start.RedirectStandardOutput)
        {
            start.StandardOutputEncoding ??= ChildEncoding.OfSystem;
        }
        if (start.RedirectStandardError)
        {
            start.StandardErrorEncoding ??= ChildEncoding.OfSystem;
        }
        Lifeline.Prepare(start);
        string command = Display(start);
        long began = Stopwatch.GetTimestamp();
        Process process;
        Action? givenBack = ThroughCmdWhereBatch(start);
        try
        {
            if (OperatingSystem.IsWindows() && OnOwnDesktops.TryGetValue(start, out string? why))
            {
                PipedProcess started = OwnDesktop.Start(start, suspended: false);
                process = started.Process;
                OwnStreams.AddOrUpdate(process, started);
                process.EnableRaisingEvents = true;
                process.Exited += (_, _) => OnExited(process, start, command, began, answers);
                PassengerLog.Write(string.Create(CultureInfo.InvariantCulture, $"Started {Path.GetFileName(start.FileName)} (process {process.Id}) on a desktop of its own: {why}"));
            }
            else
            {
                process = new() { StartInfo = start, EnableRaisingEvents = true };
                process.Exited += (_, _) => OnExited(process, start, command, began, answers);
                try
                {
                    process.Start();
                }
                catch (Win32Exception failed)
                {
                    process.Dispose();
                    throw new ProgramNotStartedException(failed, start.FileName, start.WorkingDirectory);
                }
                catch
                {
                    process.Dispose();
                    throw;
                }
                if (OperatingSystem.IsWindows() && start.StartSuspended)
                {
                    HeldThenRun(process);
                }
            }
        }
        finally
        {
            givenBack?.Invoke();
        }
        Lifeline.Adopt(process, start, command);
        TakePersons(process.Id, start);
        // An id the IDE ended before, whose end went untold (its process disposed first), is another child's now.
        EndedHere.TryRemove(process.Id, out _);
        Started?.Invoke(null, new ChildStart(process.Id, command, start.WorkingDirectory) { Start = start });
        if (closeInput)
        {
            Input(process).Close();
        }
        return process;
    }

    /// <summary>A person's program just started suspended put in a job of its own, which ends it and all it starts with
    /// Passenger until what it leaves is let go of (<see cref="Leave"/>), then let run.</summary>
    [SupportedOSPlatform("windows")]
    private static void HeldThenRun(Process process)
    {
        if (!Lifeline.HoldFamily(process.Id, process.SafeHandle))
        {
            PassengerLog.Write(string.Create(CultureInfo.InvariantCulture, $"Process {process.Id} is in no job, so a crash of Passenger would leave it running: {Shown(process.StartInfo)}"));
        }
        process.SafeHandle.Resume();
    }

    /// <summary>A batch file's start on Windows made cmd.exe's, which alone runs one, its words given as cmd reads them
    /// (<see cref="WindowsCommandLine.ThroughCmd"/>), so none is taken for an operator or a variable of cmd's; what gives the
    /// start back its own program and words once the child is started, so it still says what was asked. Null for another
    /// start, or one whose arguments are one string; a word cmd cannot carry refuses the start.</summary>
    private static Action? ThroughCmdWhereBatch(ProcessStartInfo start)
    {
        if (!OperatingSystem.IsWindows() || !WindowsCommandLine.IsBatch(start.FileName) || (start.ArgumentList.Count == 0 && start.Arguments.Length > 0))
        {
            return null;
        }
        string program = start.FileName;
        string[] words = [.. start.ArgumentList];
        try
        {
            start.Arguments = WindowsCommandLine.ThroughCmd(program, words);
        }
        catch (ArgumentException uncarried)
        {
            throw new InvalidOperationException(uncarried.Message, uncarried);
        }
        start.ArgumentList.Clear();
        start.FileName = WindowsCommandLine.Cmd;
        return () =>
        {
            start.FileName = program;
            start.Arguments = string.Empty;
            foreach (string word in words)
            {
                start.ArgumentList.Add(word);
            }
        };
    }

    /// <summary>The starts to be made on a desktop of their own (<see cref="OnDesktopOfItsOwn"/>), each with why.</summary>
    private static readonly ConditionalWeakTable<ProcessStartInfo, string> OnOwnDesktops = new();

    /// <summary>The streams of each child started on a desktop of its own, which its process, not .NET's start, has none of.</summary>
    private static readonly ConditionalWeakTable<Process, PipedProcess> OwnStreams = new();

    /// <summary>Has a start on Windows make its program on a desktop of its own, never switched to and closed once it has
    /// ended (<see cref="OwnDesktop"/>), so no window it makes reaches the person's screen or takes the keys from them;
    /// <paramref name="why"/> goes to the log with its start. Elsewhere the start is as it was.</summary>
    public static ProcessStartInfo OnDesktopOfItsOwn(ProcessStartInfo start, string why)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(why);
        if (OperatingSystem.IsWindows())
        {
            OnOwnDesktops.AddOrUpdate(start, why);
        }
        return start;
    }

    /// <summary>A child's standard input, which every child's start redirects: its own writer where it runs on a desktop of
    /// its own, else its process's.</summary>
    public static StreamWriter Input(Process process) => OwnStreams.TryGetValue(process, out PipedProcess? own) ? own.Input : process.StandardInput;

    /// <summary>Takes on a program started in the terminal's pseudo-terminal from <paramref name="start"/>, so it ends
    /// with the IDE and is logged as a child is: on macOS and Linux its own session and process group go on the
    /// watchdog's list (<see cref="Lifeline"/>); on Windows the pseudo-terminal's <paramref name="job"/> holds it already.
    /// <see cref="Kill"/> then ends it with all it started; <see cref="Exited"/> logs its end.</summary>
    public static void Adopt(int processId, ProcessStartInfo start, SafeFileHandle? job = null)
    {
        Lifeline.AdoptGroup(processId, start);
        if (job is not null)
        {
            Lifeline.HoldIn(processId, job);
        }
        TakePersons(processId, start);
        EndedHere.TryRemove(processId, out _);
        Started?.Invoke(null, new ChildStart(processId, Display(start), start.WorkingDirectory) { Start = start });
    }

    /// <summary>An adopted program's end, for the IDE's log as a child's is told.</summary>
    public static void Exited(int processId, ProcessStartInfo start, int exitCode, TimeSpan time) =>
        Ended?.Invoke(null, new ChildEnd(processId, Display(start), exitCode, time, EndedHere.TryRemove(processId, out _)) { Start = start });

    /// <summary>Says the IDE is ending a child by asking it to (an exit request, its input closed): however it then exits,
    /// a pipe it still writes to closed under it included (SIGPIPE's 141), it did not fail. <see cref="Kill"/> says it too.</summary>
    public static void Ending(Process process)
    {
        if (DotnetProcesses.Runs(process))
        {
            EndedHere[process.Id] = 0;
        }
    }

    /// <summary>Asks a child to end by closing its input, which it takes for its end (a tool's session, a host's requests):
    /// however it then exits, it did not fail (<see cref="Ending"/>). An input closed already, or a child gone, is no fault.</summary>
    public static void CloseInput(Process process)
    {
        Ending(process);
        try
        {
            Input(process).Close();
        }
        catch (Exception gone) when (gone is IOException or InvalidOperationException or ObjectDisposedException)
        {
            // It ended, or its input was closed, already.
        }
    }

    /// <summary>Ends a child through its input (<see cref="CloseInput"/>), giving it <paramref name="limit"/> to end, then
    /// ending it with all it started (<see cref="Kill"/>) should it still run: true where it ended by itself. The caller
    /// disposes of it.</summary>
    public static async Task<bool> EndThroughInputAsync(Process process, TimeSpan limit)
    {
        CloseInput(process);
        if (limit > TimeSpan.Zero)
        {
            using CancellationTokenSource waited = new(limit);
            try
            {
                await process.WaitForExitAsync(waited.Token).ConfigureAwait(false);
                return true;
            }
            catch (Exception error) when (error is OperationCanceledException or InvalidOperationException)
            {
                // Still running at its limit, or no process of ours to wait for.
            }
        }
        if (!DotnetProcesses.Runs(process))
        {
            return true;
        }
        Kill(process);
        return false;
    }

    /// <summary>A one-line shell command run on macOS and Linux once the IDE's process has ended, however it ended, after
    /// its children are: for what lives outside any child (the containers an engine runs, a simulator it booted), which only
    /// a command ends. It takes the place of the one <paramref name="key"/> gave before, null of none; on Windows nothing
    /// runs it, and the next start ends what is left.</summary>
    public static void AtIdeEnd(string key, string? command) => Lifeline.AtEnd(key, command);

    /// <summary>A program run on macOS and Linux once the IDE's process has ended, however it ended, before its children's
    /// groups are killed, as <paramref name="start"/> would start it: for what a child left that ends well only when asked
    /// (an MSBuild node, which a kill leaves its temporary folder). It takes the place of the one <paramref name="key"/> gave
    /// before, null of none, and is killed where it still runs 10 s on; on Windows nothing runs it.</summary>
    public static void BeforeIdeEnd(string key, ProcessStartInfo? start)
    {
        if (!OperatingSystem.IsWindows())
        {
            Lifeline.BeforeEnd(key, start is null ? null : Lifeline.LineOf(start));
        }
    }

    /// <summary>Gives a program the IDE starts outside these (the terminal's shell, through its pseudo-terminal) the lineage
    /// a child is given, in <paramref name="environment"/>, so the .NET programs it starts apart from it (a detached
    /// orchestrator and what that runs) have their runtime files taken once they have gone, wherever their TMPDIR puts
    /// them, on macOS and Linux.</summary>
    public static void GiveLineage(IDictionary<string, string> environment) => Lifeline.GiveLineage(environment);

    /// <summary>What ends the command line of the watchdog of the IDE's process <paramref name="ide"/> (<see cref="Lifeline"/>)
    /// on macOS and Linux, which is in no process tree of the IDE's.</summary>
    public static string WatchdogOf(int ide) => Lifeline.NameOf(ide);

    /// <summary>Runs a child to its end, its output and errors read whole, <paramref name="input"/> written to it first; an
    /// exit code among <paramref name="answers"/> is its answer (git's "no such file"), not a failure to log. Canceled, or
    /// still running after <paramref name="limit"/>, it is killed with all it started, its output let go, and the task is
    /// canceled or fails with a <see cref="TimeoutException"/>. Once it has exited it is done, whatever the limit: a job it
    /// left holding its output open (a hook's <c>daemon &amp;</c>) is given <see cref="OutputGrace"/>, then ended with its group.</summary>
    public static async Task<ChildResult> RunAsync(ProcessStartInfo start, string? input = null, TimeSpan? limit = null, CancellationToken cancel = default,
        IReadOnlyCollection<int>? answers = null, int? mostOutput = null)
    {
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        using Process process = await StartOffAsync(start, answers);
        using CancellationTokenSource ending = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        // Output past what the caller reads of it ends the child as an overrun limit does, said by the size it went past.
        Reading output = new(Output(process), mostOutput, ending);
        Reading errors = new(Errors(process), mostOutput, ending);
        if (limit is { } most)
        {
            ending.CancelAfter(most);
        }
        bool ran = await RunToEndAsync(process, Task.WhenAll(output.Done, errors.Done), input is null ? default : process.StandardInput.Encoding.GetBytes(input),
            ending, cancel);
        if (output.Overran || errors.Overran)
        {
            throw new ChildOutputException(ran ? WroteMore(Shown(start), mostOutput ?? 0) : WroteMoreEnded(Shown(start), mostOutput ?? 0));
        }
        if (!ran)
        {
            throw new ChildTimeoutException(NotEnded(Shown(start), Durations.Words(limit.GetValueOrDefault())));
        }
        return new ChildResult(process.ExitCode, output.Text, errors.Text);
    }

    /// <summary><see cref="RunAsync(ProcessStartInfo, string, TimeSpan?, CancellationToken, IReadOnlyCollection{int}, int?)"/>
    /// for a child whose output is bytes: <paramref name="input"/> written to it as they are, what it writes handed to
    /// <paramref name="read"/> on the thread pool as it comes and the rest passed over, its errors read whole, the child handed to
    /// <paramref name="started"/> as it starts. A read that fails ends the child, and the task fails with what the read
    /// threw; so it does, with an <see cref="IOException"/>, where what the child left running holds its output open.</summary>
    public static async Task<ChildRead<T>> RunAsync<T>(ProcessStartInfo start, Func<Stream, Task<T>> read, ReadOnlyMemory<byte> input = default,
        IReadOnlyCollection<int>? answers = null, CancellationToken cancel = default, Action<Process>? started = null)
    {
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        using Process process = await StartOffAsync(start, answers);
        started?.Invoke(process);
        using CancellationTokenSource ending = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        Reading errors = new(Errors(process));
        Stream written = OutputStream(process);
        // Unheld, as Reading's: whoever waits for the run holds it.
        Task<T> output = BackgroundWork.Unheld(() => ReadThroughAsync(process, written, read));
        await RunToEndAsync(process, Task.WhenAll(output, errors.Done), input, ending, cancel);
        if (!output.IsCompleted)
        {
            throw new ChildOutputException(HeldOutput(Shown(start)));
        }
        return new ChildRead<T>(process.ExitCode, await output, errors.Text);
    }

    /// <summary>A child's output handed to <paramref name="read"/>, and what it leaves passed over to the output's end. A
    /// read that fails ends the child, whose writes to a pipe nobody reads would wait for good, and passes on what it threw.</summary>
    private static async Task<T> ReadThroughAsync<T>(Process process, Stream output, Func<Stream, Task<T>> read)
    {
        try
        {
            T answer = await read(output);
            await output.CopyToAsync(Stream.Null);
            return answer;
        }
        catch
        {
            Kill(process);
            throw;
        }
    }

    /// <summary>A started child, its reads under way, run to its end: <paramref name="input"/> given, its exit waited for, and
    /// its reads given the grace a job it left holding them gets (<see cref="OutputEndsAsync"/>), then let go. False where
    /// <paramref name="ending"/> ended it first (its limit, its output overrun), the child given up; canceled, the task is.</summary>
    private static async Task<bool> RunToEndAsync(Process process, Task read, ReadOnlyMemory<byte> input, CancellationTokenSource ending,
        CancellationToken cancel)
    {
        try
        {
            await GiveInputAsync(process, input, ending.Token);
            await process.WaitForExitAsync(ending.Token);
            await OutputEndsAsync(process, read, cancel);
        }
        catch (OperationCanceledException) when (ending.IsCancellationRequested)
        {
            GiveUp(process, cancel);
            // The kill ends the reads at their pipes' end; their ends are nobody's to report.
            UnawaitedWork.Dismiss(read);
            cancel.ThrowIfCancellationRequested();
            return false;
        }
        // What a job out of the kill's reach still holds (on Windows, which ends a tree, one whose parent has gone) is let go.
        UnawaitedWork.Dismiss(read);
        return true;
    }

    /// <summary>Runs a child until a line of its output is its answer (<paramref name="isAnswer"/>), and gives that line as
    /// it comes: whatever the child does after answering (the .NET SDK sending what its telemetry stored, a job left holding
    /// its output) is never waited for, the child ending as
    /// <see cref="RunAsync(ProcessStartInfo, string, TimeSpan?, CancellationToken, IReadOnlyCollection{int}, int?)"/> ends one, at its limit or
    /// with the IDE. One whose output ends with no answer is run to its end, saying why; canceled or unanswered at the limit, as RunAsync.</summary>
    public static async Task<ChildAnswer> AnswerAsync(ProcessStartInfo start, Func<string, bool> isAnswer, string? input = null,
        TimeSpan? limit = null, CancellationToken cancel = default)
    {
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        Process process = await StartOffAsync(start, answers: null);
        CancellationTokenSource ending = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        Reading output = new(Output(process), isAnswer: isAnswer);
        Reading errors = new(Errors(process));
        Task read = Task.WhenAll(output.Done, errors.Done);
        if (limit is { } most)
        {
            ending.CancelAfter(most);
        }
        Task exited = process.WaitForExitAsync(ending.Token);
        Task<bool>? ends = null;
        try
        {
            await GiveInputAsync(process, input, ending.Token);
            await Task.WhenAny(output.Answer, exited);
            if (!output.Answer.IsCompleted || await output.Answer is null)
            {
                await exited;
                ends = OutputEndsAsync(process, read, cancel);
                await Task.WhenAny(output.Answer, ends);
            }
            if (output.Answer.IsCompleted && await output.Answer is { } answer)
            {
                UnawaitedWork.Observe(AnsweredAsync(process, exited, ends, read, ending, cancel));
                return new ChildAnswer(answer, null);
            }
            await ends!;
        }
        catch (OperationCanceledException) when (ending.IsCancellationRequested)
        {
            GiveUp(process, cancel);
            UnawaitedWork.Dismiss(read);
            process.Dispose();
            ending.Dispose();
            cancel.ThrowIfCancellationRequested();
            throw new ChildTimeoutException(NotAnswered(Shown(start), Durations.Words(limit.GetValueOrDefault())));
        }
        UnawaitedWork.Dismiss(read);
        using (process)
        using (ending)
        {
            return new ChildAnswer(null, new ChildResult(process.ExitCode, output.Text, errors.Text));
        }
    }

    /// <summary>The rest of a child's run once it has answered, as
    /// <see cref="RunAsync(ProcessStartInfo, string, TimeSpan?, CancellationToken, IReadOnlyCollection{int}, int?)"/> runs one to its end: its
    /// exit waited for within its limit, then its reads' end, given the grace a job it left holding them gets.</summary>
    private static async Task AnsweredAsync(Process process, Task exited, Task<bool>? ends, Task read, CancellationTokenSource ending,
        CancellationToken cancel)
    {
        using (process)
        using (ending)
        {
            try
            {
                await exited;
                await (ends ?? OutputEndsAsync(process, read, cancel));
            }
            catch (OperationCanceledException) when (ending.IsCancellationRequested)
            {
                GiveUp(process, cancel);
            }
            UnawaitedWork.Dismiss(read);
        }
    }

    /// <summary>Writes a child's input, when it is given one, and closes it.</summary>
    private static Task GiveInputAsync(Process process, string? input, CancellationToken cancel) =>
        GiveInputAsync(process, input is null ? default : process.StandardInput.Encoding.GetBytes(input), cancel);

    /// <summary>Writes a child's input as bytes, when it is given any, and closes it.</summary>
    private static async Task GiveInputAsync(Process process, ReadOnlyMemory<byte> input, CancellationToken cancel)
    {
        try
        {
            if (!input.IsEmpty)
            {
                await process.StandardInput.BaseStream.WriteAsync(input, cancel);
            }
            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // It ended, or closed its input, before reading all it was given: its exit says how it went.
        }
    }

    /// <summary>Ends a child given up on: one canceled was ended, not failed; one that outran its limit hung, and its end says so.</summary>
    private static void GiveUp(Process process, CancellationToken cancel)
    {
        if (cancel.IsCancellationRequested)
        {
            Kill(process);
        }
        else
        {
            KillTree(process);
        }
    }

    /// <summary>Whether the reads of a child that has exited end: what is in the pipes is read at once, and a job it left
    /// holding them open (a hook's <c>daemon &amp;</c>, a program's helper) is given <see cref="OutputGrace"/>, then ended with
    /// the child's group, and given it again. False when something out of the kill's reach (on Windows, which ends a tree,
    /// one whose parent has gone) still holds them: its output is the caller's to let go.</summary>
    public static async Task<bool> OutputEndsAsync(Process process, Task read, CancellationToken cancel = default)
    {
        if (await EndsWithin(read, cancel))
        {
            return true;
        }
        KillTree(process);
        return await EndsWithin(read, cancel);
    }

    /// <summary>Whether a child's reads, the child exited, end within <see cref="OutputGrace"/>.</summary>
    private static async Task<bool> EndsWithin(Task read, CancellationToken cancel)
    {
        try
        {
            await read.WaitAsync(OutputGrace, cancel);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    /// <summary>A child's output or errors read to their end, on the thread pool, and what was read so far once the reading is
    /// let go; with a most, the reading stops past it, <see cref="Overran"/>, and the run is ended through its <c>ending</c>;
    /// with a question, its <see cref="Answer"/> is the first whole line that answers it.</summary>
    private sealed class Reading
    {
        private readonly StringBuilder text = new();
        private readonly int? most;
        private readonly CancellationTokenSource? ending;
        private readonly Func<string, bool>? isAnswer;
        private readonly TaskCompletionSource<string?> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Where the line being read begins, and how far the text has been looked through for its end.</summary>
        private int lineStart;
        private int looked;

        public Reading(TextReader reader, int? most = null, CancellationTokenSource? ending = null, Func<string, bool>? isAnswer = null)
        {
            this.most = most;
            this.ending = ending;
            this.isAnswer = isAnswer;
            // Unheld: whoever waits for the run holds it. Never on the thread that asked, a window's, which would buffer the text.
            Done = BackgroundWork.Unheld(() => ReadAsync(reader));
        }

        public Task Done { get; }

        /// <summary>The first line the question takes, once read (its line end left off); null once the reading ends with none.</summary>
        public Task<string?> Answer => answer.Task;

        /// <summary>The child wrote more than the most read of it.</summary>
        public bool Overran { get; private set; }

        public string Text
        {
            get
            {
                lock (text)
                {
                    return text.ToString();
                }
            }
        }

        /// <summary>Reads through a buffer of the pool's, given back once the reading ends however it ends.</summary>
        private async Task ReadAsync(TextReader reader)
        {
            char[] buffer = ArrayPool<char>.Shared.Rent(16 * 1024);
            try
            {
                int read;
                while ((read = await reader.ReadAsync(buffer.AsMemory(), CancellationToken.None)) > 0)
                {
                    lock (text)
                    {
                        if (text.Length + read > most)
                        {
                            Overran = true;
                        }
                        else
                        {
                            text.Append(buffer, 0, read);
                            LookForAnswer(ended: false);
                        }
                    }
                    if (Overran)
                    {
                        try
                        {
                            ending?.Cancel();
                        }
                        catch (ObjectDisposedException)
                        {
                            // The run was over already.
                        }
                        return;
                    }
                }
            }
            finally
            {
                ArrayPool<char>.Shared.Return(buffer);
                lock (text)
                {
                    LookForAnswer(ended: true);
                }
            }
        }

        /// <summary>Looks through the lines read whole since it last looked, the last one too once the reading has ended,
        /// for the answer; with none by the end, the answer is null. Under the text's lock.</summary>
        private void LookForAnswer(bool ended)
        {
            if (isAnswer is null || answer.Task.IsCompleted)
            {
                answer.TrySetResult(null);
                return;
            }
            for (; looked < text.Length; looked++)
            {
                if (text[looked] == '\n')
                {
                    if (Answers(looked))
                    {
                        return;
                    }
                    lineStart = looked + 1;
                }
            }
            if (ended && (lineStart == text.Length || !Answers(text.Length)))
            {
                answer.TrySetResult(null);
            }
        }

        /// <summary>Whether the line from <see cref="lineStart"/> to <paramref name="end"/> answers, made the answer if so.</summary>
        private bool Answers(int end)
        {
            string line = text.ToString(lineStart, end - lineStart).TrimEnd('\r');
            return isAnswer!(line) && answer.TrySetResult(line);
        }
    }

    /// <summary>Hears what a child writes to its output and its errors (each redirected), a line at a time as it comes, its
    /// end ("\n", "\r\n" or "\r") left off, on the thread pool: each stream given a hearer is read to its end, the child's
    /// letting go of its pipe, then closed here. Its process may be killed and disposed at any moment meanwhile, which
    /// never closes a stream read here under its read. The task ends once both reads have; a hearer's fault faults it. With
    /// <paramref name="longest"/>, each line is cut there, the rest of it passed over: for a child whose lines nothing bounds.</summary>
    public static Task Hear(Process process, Action<string>? output = null, Action<string>? errors = null, int? longest = null) =>
        Task.WhenAll(output is null ? Task.CompletedTask : HearAsync(Output(process), new ChildLines(output, longest)),
            errors is null ? Task.CompletedTask : HearAsync(Errors(process), new ChildLines(errors, longest)));

    /// <summary>One stream heard to its end, through the reader taken from the process (<see cref="Output"/>), which the
    /// process's disposal leaves open for whoever took it: closed under a read, the read would fault.</summary>
    private static Task HearAsync(TextReader stream, ChildLines lines) =>
        // Unheld: it reads for as long as the child keeps its pipe open, which no wait for the IDE to be quiet may wait out.
        BackgroundWork.Unheld(async () =>
        {
            using (stream)
            {
                char[] buffer = ArrayPool<char>.Shared.Rent(4096);
                try
                {
                    while (true)
                    {
                        int read;
                        try
                        {
                            read = await stream.ReadAsync(buffer.AsMemory(), CancellationToken.None).ConfigureAwait(false);
                        }
                        catch (IOException)
                        {
                            // A pipe broken as its child was killed: the stream has ended all the same.
                            read = 0;
                        }
                        if (read == 0)
                        {
                            break;
                        }
                        lines.Read(buffer.AsSpan(0, read));
                    }
                }
                finally
                {
                    ArrayPool<char>.Shared.Return(buffer);
                }
                lines.End();
            }
        });

    /// <summary>A child's output, redirected, as text read as it comes: on macOS and Linux from its pipe, a read of a
    /// buffer that waits for the child allocating nothing (<see cref="ChildPipe"/>, <see cref="ChildText"/>), so a
    /// program that writes a line at a time costs no more than its lines; on Windows the process's own reader. Taken from
    /// the process before anything reads it, the same reader each time it is asked for, which the process's disposal
    /// leaves open and whose disposal ends a read under way.</summary>
    [VerbatimWords("a process's standard streams asked of one started without them, which only a bug reaches, said as .NET's Process says it")]
    public static TextReader Output(Process process) => OwnStreams.TryGetValue(process, out PipedProcess? own)
        ? own.Output ?? throw new InvalidOperationException("StandardOut has not been redirected")
        : Taken(process.StandardOutput);

    /// <summary>A child's errors, redirected, as <see cref="Output"/> reads its output.</summary>
    [VerbatimWords("a process's standard streams asked of one started without them, which only a bug reaches, said as .NET's Process says it")]
    public static TextReader Errors(Process process) => OwnStreams.TryGetValue(process, out PipedProcess? own)
        ? own.Error ?? throw new InvalidOperationException("StandardError has not been redirected")
        : Taken(process.StandardError);

    /// <summary>A child's output, redirected, as the bytes it writes (a protocol's frames, a file it copies out), for a caller
    /// that reads no text of it: its own pipe where it runs on a desktop of its own, else its process's.</summary>
    [VerbatimWords("a process's standard streams asked of one started without them, which only a bug reaches, said as .NET's Process says it")]
    public static Stream OutputStream(Process process) => OwnStreams.TryGetValue(process, out PipedProcess? own)
        ? own.Output?.BaseStream ?? throw new InvalidOperationException("StandardOut has not been redirected")
        : process.StandardOutput.BaseStream;

    /// <summary>A child's errors, redirected, as bytes, as <see cref="OutputStream"/> gives its output.</summary>
    [VerbatimWords("a process's standard streams asked of one started without them, which only a bug reaches, said as .NET's Process says it")]
    public static Stream ErrorStream(Process process) => OwnStreams.TryGetValue(process, out PipedProcess? own)
        ? own.Error?.BaseStream ?? throw new InvalidOperationException("StandardError has not been redirected")
        : process.StandardError.BaseStream;

    /// <summary>Each of a child's streams' readers, by the process's own reader it was taken from.</summary>
    private static readonly ConditionalWeakTable<StreamReader, TextReader> Readers = new();

    private static TextReader Taken(StreamReader reader) =>
        OperatingSystem.IsWindows() || reader.BaseStream is not PipeStream ? reader
        : Readers.GetValue(reader, static taken => new ChildText(new ChildPipe((PipeStream)taken.BaseStream), taken.CurrentEncoding));

    /// <summary>Has <see cref="Kill"/> end what a child that has just started starts from now on, even once the process that
    /// started it has gone (a restore's MSBuild nodes after the restore), which on Windows no walk of its tree finds;
    /// elsewhere its process group already holds them.</summary>
    public static void HoldFamily(Process process) => Lifeline.HoldFamily(process);

    /// <summary>Ends what is left of a child, by its id, as <see cref="Kill"/> ends it: on macOS and Linux its process
    /// group, which holds what it started after it has ended (MSBuild's nodes a build left for the next, and what they run
    /// for a later build); on Windows its held family (<see cref="HoldFamily"/>).</summary>
    public static void KillLeft(int id) => Lifeline.KillGroup(id);

    /// <summary>Whether something of a child, by its id, may still be left for <see cref="KillLeft"/> to end: its process
    /// group still has a process, or its family is still held.</summary>
    public static bool Leaves(int id) => Lifeline.Holds(id);

    /// <summary>The command line of a process whose runtime files were followed (<see cref="RuntimeFiles"/>), by its id and
    /// start, read as it was first followed; null for one never followed or no longer kept, and on Windows.</summary>
    public static string? FollowedAs(int id, long started) => Lifeline.CommandOf(id, started);

    /// <summary>Ends a child and everything it started, now, passing over what has ended: its tree on Windows
    /// (<see cref="ProcessTree"/>), whatever another thread does with the process meanwhile, and the whole of a family held
    /// (<see cref="HoldFamily"/>); on macOS and Linux its process group, which holds what it started and what it left
    /// behind, whether or not it has ended itself. Never the runtime's tree kill there, which stops each process before
    /// killing it and can then hang for good on macOS.</summary>
    public static void Kill(Process process)
    {
        Ending(process);
        KillTree(process);
    }

    /// <summary><see cref="Kill"/>, its end told as the child's own: one that hung past its limit.</summary>
    private static void KillTree(Process process)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                KillTreeOnWindows(process);
                return;
            }
            Lifeline.KillGroup(process);
            Lifeline.KillAlone(process);
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception)
        {
            // It had ended, or was ending, or was let go before it was ended.
        }
    }

    /// <summary>A child's tree ended from a hold on its handle taken before anything ends, so a Dispose of the process on
    /// another thread as it goes (its reader's, once the child's output ends with it) leaves the walk whole; then its
    /// family held, by an id the hold keeps the child's. A child let go before it is held has nothing left to end by.</summary>
    [SupportedOSPlatform("windows")]
    private static void KillTreeOnWindows(Process process)
    {
        int id = process.Id;
        // Null, or closed (thrown as it is held), only as it is let go at this moment.
        SafeProcessHandle? handle = process.SafeHandle;
        if (handle is null)
        {
            return;
        }
        bool held = false;
        try
        {
            handle.DangerousAddRef(ref held);
            try
            {
                ProcessTree.End(id, handle);
            }
            finally
            {
                Lifeline.KillGroup(id);
            }
        }
        finally
        {
            if (held)
            {
                handle.DangerousRelease();
            }
        }
    }

    /// <summary>Starts a program of the person's own that outlives whatever started it (the person's Passenger): a session
    /// of its own, never on the watchdog's list nor in a job, its input and output none of the starter's.</summary>
    public static void StartApart(ProcessStartInfo start)
    {
        start.UseShellExecute = false;
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        if (!OperatingSystem.IsWindows())
        {
            start.StartDetached = true;
        }
        string command = Display(start);
        Action? givenBack = ThroughCmdWhereBatch(start);
        Process? started;
        try
        {
            started = Process.Start(start);
        }
        catch (Win32Exception failed)
        {
            throw new ProgramNotStartedException(failed, start.FileName, start.WorkingDirectory);
        }
        finally
        {
            givenBack?.Invoke();
        }
        using Process process = started ?? throw new ChildNotStartedException(DidNotStart(start.FileName));
        Started?.Invoke(null, new ChildStart(process.Id, command, start.WorkingDirectory) { Start = start });
        // What it writes is nobody's: its pipes closed here, its writes to them fail, which .NET's console passes over.
        process.StandardInput.Close();
        process.StandardOutput.Close();
        process.StandardError.Close();
    }

    /// <summary>A command as a person would type it, each word quoted that needs to be, as it runs (the log and a console
    /// say it through <see cref="Shown"/>).</summary>
    public static string Display(ProcessStartInfo start) => Display(start, (word, _) => word);

    /// <summary><see cref="Display(ProcessStartInfo)"/> with each word (the program, each argument, or the arguments whole when
    /// given as one string) as <paramref name="said"/> says it from itself and the word before it (null for the program),
    /// before it is quoted.</summary>
    public static string Display(ProcessStartInfo start, Func<string, string?, string> said) =>
        string.Join(' ', start.ArgumentList.Count > 0 || start.Arguments.Length == 0
            ? [Quote(said(start.FileName, null)), .. start.ArgumentList.Select((a, i) => Quote(said(a, i == 0 ? start.FileName : start.ArgumentList[i - 1])))]
            : [Quote(said(start.FileName, null)), said(start.Arguments, start.FileName)]);

    /// <summary>A word of a command line as it is shown: in double quotes, its own escaped, when it is empty or holds a
    /// space or a quote, else as it is.</summary>
    public static string Quote(string word) =>
        word.Length > 0 && !word.Any(c => char.IsWhiteSpace(c) || c is '"' or '\'') ? word : $"\"{word.Replace("\"", "\\\"", StringComparison.Ordinal)}\"";

    private static void OnExited(Process process, ProcessStartInfo start, string command, long began, IReadOnlyCollection<int>? answers)
    {
        try
        {
            int id = process.Id;
            bool ended = EndedHere.TryRemove(id, out _);
            int code = process.ExitCode;
            Ended?.Invoke(null, new ChildEnd(id, command, code, Stopwatch.GetElapsedTime(began), ended, answers?.Contains(code) == true) { Start = start });
        }
        catch (InvalidOperationException)
        {
            // Disposed by its owner as it ended: there is no exit code to tell.
        }
    }
}

/// <summary>A child whose output was not read to its end: it wrote more than its caller reads of it, ended for it, or what it
/// left running held its output open.</summary>
public sealed class ChildOutputException(Words why) : IOException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>A child still running, or still unanswered, at its limit, ended for it.</summary>
public sealed class ChildTimeoutException(Words why) : TimeoutException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>A program the system refused to start, said with its path in each reader's language
/// (<see cref="SystemFailures.NotStarted"/>), the system's own number for why its <see cref="Win32Exception.NativeErrorCode"/>.</summary>
public sealed class ProgramNotStartedException : Win32Exception, IWordedFailure
{
    internal ProgramNotStartedException(Win32Exception failed, string program, string folder)
        : this(failed.NativeErrorCode, SystemFailures.NotStarted(failed, program, folder))
    {
    }

    private ProgramNotStartedException(int code, Words why)
        : base(code, why.English) => Why = why;

    public Words Why { get; }
}

/// <summary>A child the system did not start, said by its program.</summary>
public sealed class ChildNotStartedException(Words why) : InvalidOperationException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>One of Passenger's helper programs that cannot start: the helper host is missing from the app's folder.</summary>
public sealed class HelperMissingException(Words why, string program) : FileNotFoundException(why.English, program), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>How a child run to its end went: its exit code, and what it wrote to its output and errors.</summary>
public sealed record ChildResult(int ExitCode, string Output, string Error)
{
    public bool Succeeded => ExitCode == 0;

    /// <summary>The first line of its output that says anything (<see cref="FirstLineOf"/>).</summary>
    public string FirstLine => FirstLineOf(Output);

    /// <summary>The first line of a program's words that says anything, trimmed; empty where none does.</summary>
    public static string FirstLineOf(string words)
    {
        foreach (ReadOnlySpan<char> line in words.AsSpan().EnumerateLines())
        {
            if (!line.IsWhiteSpace())
            {
                return line.Trim().ToString();
            }
        }
        return string.Empty;
    }

    /// <summary>The most lines of a child's words <see cref="Said"/> joins: a tool's own words whole, with every link
    /// they give; a log's beginning.</summary>
    private const int SaidLines = 40;

    /// <summary>What a failed child said, in each reader's language: its errors, else its output, their lines joined as
    /// written (the rest counted past <see cref="SaidLines"/>), else its exit code as <see cref="ExitCodes"/> says it.</summary>
    public Words Worded
    {
        get
        {
            string[] lines = Spoken.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            return lines.Length == 0 ? ExitCodes.Words(ExitCode)
                : lines.Length <= SaidLines ? Words.Verbatim(string.Join(' ', lines))
                : ChildProcesses.SaidAndMore(string.Join(' ', lines.Take(SaidLines)), lines.Length - SaidLines);
        }
    }

    /// <summary>What a failed child said (<see cref="Worded"/>) in English, as a log and an agent read it.</summary>
    public string Said => Worded.English;

    /// <summary>How a failed child ended, for a sentence that names it: its exit code as <see cref="ExitCodes"/> says it, then
    /// the first line of its errors, else of its output, where one says anything ("exit code 139 (SIGSEGV): …").</summary>
    public string Ended => Ending.English;

    /// <summary>How a failed child ended (<see cref="Ended"/>), in each reader's language.</summary>
    public Words Ending => FirstLineOf(Spoken) is { Length: > 0 } first ? ChildProcesses.EndedSaying(ExitCodes.Words(ExitCode), first) : ExitCodes.Words(ExitCode);

    /// <summary><see cref="Said"/> of its output and errors as <paramref name="shown"/> gives them (its secrets masked), each
    /// passed whole before its lines are joined, so a secret of several lines (a PEM key) is found as it was written.</summary>
    public string SaidAs(Func<string, string> shown) => (this with { Output = shown(Output), Error = shown(Error) }).Said;

    /// <summary>Its errors where they say anything, else its output.</summary>
    private string Spoken => Error.AsSpan().IsWhiteSpace() ? Output : Error;
}

/// <summary>How a child run to its end went, its output read as it came (<see cref="ChildProcesses.RunAsync{T}"/>): its exit
/// code, what the reader made of its output, and its errors.</summary>
public sealed record ChildRead<T>(int ExitCode, T Output, string Error);

/// <summary>What a child run for an answer gave (<see cref="ChildProcesses.AnswerAsync"/>): the line it answered with, else
/// null and how it went instead.</summary>
public sealed record ChildAnswer(string? Answer, ChildResult? Unanswered)
{
    /// <summary>What it said in place of an answer, as <see cref="ChildResult.Said"/> says it; empty for an answer.</summary>
    public string Said => Unanswered?.Said ?? string.Empty;

    /// <summary>What it said in place of an answer in each reader's language, as <see cref="ChildResult.Worded"/> says it;
    /// null for an answer.</summary>
    public Words? Worded => Unanswered?.Worded;

    /// <summary>How it ended in place of an answer, for a sentence that names it, as <see cref="ChildResult.Ended"/> says it:
    /// its exit code, then the first line it said; empty for an answer.</summary>
    public string Ended => Unanswered?.Ended ?? string.Empty;

    /// <summary>How it ended in place of an answer (<see cref="Ended"/>) in each reader's language; nothing said for an answer.</summary>
    public Words Ending => Unanswered?.Ending ?? Words.Verbatim(string.Empty);
}

/// <summary>A child's start: its process, the command as it ran, and the folder it runs in (the IDE's own when empty); its
/// line for the log says the command as <see cref="ChildProcesses.Shown"/> does, its secrets masked.</summary>
public sealed record ChildStart(int ProcessId, string Command, string Folder)
{
    /// <summary>What it was started from, for the words of its command line.</summary>
    public ProcessStartInfo? Start { get; init; }

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"Process {ProcessId} started{(Folder.Length > 0 ? $" in {Folder}" : string.Empty)}: {(Start is { } start ? ChildProcesses.Shown(start) : Command)}");
}

/// <summary>A child's end: its process, the command as it ran, its exit code and how long it ran, whether the IDE ended it,
/// and whether its exit code is its answer to the question it was asked; its line for the log says the command as
/// <see cref="ChildProcesses.Shown"/> does, its secrets masked.</summary>
public sealed record ChildEnd(int ProcessId, string Command, int ExitCode, TimeSpan Time, bool EndedByIde = false, bool Answered = false)
{
    /// <summary>What it was started from, for the words of its command line.</summary>
    public ProcessStartInfo? Start { get; init; }

    /// <summary>Worth a line in the IDE's log: the IDE did not end it, and it failed or ran long enough for a person to wait
    /// on it. Git's quick reads run on every save, and would bury the rest.</summary>
    public bool Notable => !EndedByIde && ((ExitCode != 0 && !Answered) || Time >= TimeSpan.FromSeconds(1));

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"Process {ProcessId} {(EndedByIde ? "ended by the IDE, " : string.Empty)}exited with code {ExitCode} after {Durations.Said(Time)}: {(Start is { } start ? ChildProcesses.Shown(start) : Command)}");
}
