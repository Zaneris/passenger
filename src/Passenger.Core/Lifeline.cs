using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Passenger.Core;

/// <summary>The platform seam that ends Passenger's children with it, a crash or a kill of Passenger's process included.
/// On Windows each child is in the runtime's job object (KillOnParentExit), or a person's program in one of its own, which
/// the system kills once Passenger's handle to it is gone. macOS has neither a job nor a parent-death signal: there each child leads a session and process
/// group of its own, and a watchdog shell reading a pipe only Passenger writes kills every group still alive once that
/// pipe closes, which it does however Passenger's process ends. The watchdog is no process of Passenger's tree, so a kill
/// of the tree (a test runner's of a hung host) leaves it to end what lives outside it, an app the system started for
/// Passenger among them. What a child starts apart from its group, which ends it itself, is followed for its runtime's
/// files alone (<see cref="LineageVariable"/>). Linux is treated as macOS is.</summary>
internal static partial class Lifeline
{
    private const int SigKill = 9;

    /// <summary>ESRCH, on macOS and Linux alike: no process is in the group.</summary>
    private const int NoSuchProcess = 3;

    /// <summary>How often groups with no process left are struck off the watchdog's list, so it never kills a group whose
    /// number the system has since given to another.</summary>
    private static readonly TimeSpan PruneEvery = TimeSpan.FromSeconds(10);

    /// <summary>How often a killed group is killed again while a process is left in it (<see cref="KillGroup(int)"/>).</summary>
    private static readonly TimeSpan KillAgainEvery = TimeSpan.FromMilliseconds(5);

    /// <summary>How long a killed group is killed again at most: its processes and what they forked as it was killed are
    /// gone long before, zombies their parents reap included.</summary>
    private static readonly TimeSpan KillAgainFor = TimeSpan.FromSeconds(5);

    /// <summary>The watchdog: "+N" puts group N on its list and "-N" strikes it off; "@P F" lists file F of process P's
    /// runtime and "-@P" strikes off all of P's; "^F" makes F the commands it runs first, "!C" the command it runs last. At
    /// its input's end F runs, its commands side by side, each still running 10 s on killed; every group listed is killed;
    /// each file listed goes once its process has (2 s waited), C runs, and one of a process started apart, which its own
    /// starter ends later, goes as it does, for 30 s more. It writes nothing, nor obeys a terminal's hangup or interrupt.</summary>
    private const string Watch = """
        exec >/dev/null 2>&1
        trap '' HUP INT
        nl='
        '
        groups=' '
        files=''
        first=''
        last=''
        while IFS= read -r line; do
          case $line in
            +*) groups="$groups${line#+} " ;;
            -@*) kept=''; set -f; IFS=$nl; for entry in $files; do case $entry in "${line#-@} "*) ;; *) kept="$kept$entry$nl" ;; esac; done; unset IFS; set +f; files=$kept ;;
            -*) case $groups in *" ${line#-} "*) groups="${groups%% ${line#-} *} ${groups#* ${line#-} }" ;; esac ;;
            @*) files="$files${line#@}$nl" ;;
            \^*) first="${line#?}" ;;
            !*) last="${line#!}" ;;
          esac
        done
        if [ -n "$first" ]; then
          firsts=''
          eval "$first"
          tries=0
          while [ "$tries" -lt 100 ]; do
            alive=''
            for pid in $firsts; do kill -0 "$pid" && alive="$alive $pid"; done
            [ -z "$alive" ] && break
            sleep 0.1; tries=$((tries + 1))
          done
          for pid in $alive; do kill -s KILL "$pid"; done
        fi
        for group in $groups; do kill -s KILL -- "-$group"; done
        set -f; IFS=$nl
        tries=0
        while [ -n "$files" ] && [ "$tries" -lt 20 ]; do
          alive=''
          for entry in $files; do kill -0 "${entry%% *}" && alive=1; done
          [ -z "$alive" ] && break
          sleep 0.1; tries=$((tries + 1))
        done
        kept=''
        for entry in $files; do if kill -0 "${entry%% *}"; then kept="$kept$entry$nl"; else rm -f -- "${entry#* }"; fi; done
        files=$kept
        unset IFS; set +f
        if [ -n "$last" ]; then eval "$last"; fi
        set -f; IFS=$nl
        tries=0
        while [ -n "$files" ] && [ "$tries" -lt 300 ]; do
          sleep 0.1; tries=$((tries + 1))
          kept=''
          for entry in $files; do if kill -0 "${entry%% *}"; then kept="$kept$entry$nl"; else rm -f -- "${entry#* }"; fi; done
          files=$kept
        done
        """;

    /// <summary>Starts the watchdog (<c>$1</c>, named <c>$2</c>) on this shell's input and ends at once, so the system takes
    /// the watchdog for its own: it is in no process tree of Passenger's.</summary>
    private const string Apart = """
        exec 3<&0
        /bin/sh -c "$1" "$2" 0<&3 3<&- &
        """;

    /// <summary>JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE: a job's processes end as its last handle closes.</summary>
    private const uint KillOnJobClose = 0x2000;

    /// <summary>JobObjectExtendedLimitInformation, the class of <see cref="JobLimits"/>.</summary>
    private const int ExtendedLimitInformation = 9;

    private static readonly object Gate = new();
    private static readonly HashSet<int> Groups = [];

    /// <summary>On Windows, the jobs of the children whose whole family ends with them (<see cref="HoldFamily"/>), by id.</summary>
    private static readonly Dictionary<int, SafeFileHandle> Families = [];
    private static Process? watchdog;
    private static readonly SortedDictionary<string, string> AtEnds = new(StringComparer.Ordinal);
    private static readonly SortedDictionary<string, string> BeforeEnds = new(StringComparer.Ordinal);
    private static bool unavailable;
    private static Timer? pruning;

    /// <summary>The removals of killed programs' runtime files still under way, which Passenger's own end waits for, at
    /// most <see cref="RemovalsLandFor"/>, as it may come right after its last kills (a window's project host as it closes).</summary>
    private static readonly HashSet<Task> Removals = [];

    private static readonly TimeSpan RemovalsLandFor = TimeSpan.FromSeconds(1);
    private static bool endsGroupsAtExit;

    /// <summary>The runtime files of each process the watchdog has been told of, by process: Passenger's own and those of
    /// the processes in its groups, which a crash or a kill of Passenger leaves to the watchdog's kill.</summary>
    private static readonly Dictionary<int, RuntimeFiles> Told = [];

    /// <summary>The command lines of the processes whose runtime files were followed last, by id and start, each read as it
    /// was first followed: what left files was, where a process ends otherwise than as followed (<see cref="CommandOf"/>).</summary>
    private static readonly Queue<(int Id, long Started, string Command)> Commands = new();

    /// <summary>How many processes' command lines <see cref="Commands"/> keeps.</summary>
    private const int CommandsKept = 256;

    /// <summary>How often the processes of the groups listed are looked through for what the watchdog has not been told of
    /// (a build's nodes, a debugged program): its count of those is seconds behind at most.</summary>
    private static readonly TimeSpan FollowEvery = TimeSpan.FromSeconds(1);

    private static Timer? following;

    /// <summary>The variable each child is given naming this process and its start (<see cref="Lineage"/>), which what the
    /// child starts apart from its group keeps (an orchestrator detached into a session of its own, the programs it runs):
    /// those of them that are .NET programs have their runtime files followed as a group's processes' are, never killed.</summary>
    [IdentifierHome]
    internal const string LineageVariable = "PASSENGER_LINEAGE";

    /// <summary>This process's id and start, as <see cref="LineageVariable"/> gives them.</summary>
    private static readonly Lazy<string> Lineage = new(() => string.Create(System.Globalization.CultureInfo.InvariantCulture,
        $"{Environment.ProcessId}-{DotnetProcesses.StartKey(Environment.ProcessId)}"));

    /// <summary>Whether each .NET process found outside the groups, by its id and start, is of this process's lineage:
    /// asked once each, and forgotten once its files are no longer there.</summary>
    private static readonly Dictionary<(int Id, long Started), bool> Lineages = [];

    /// <summary>Set while the runtime files are looked through, so a look that outlasts the timer's period is not run twice.</summary>
    private static int looking;

    /// <summary>Sets a child up, before it starts, to end with Passenger.</summary>
    public static void Prepare(ProcessStartInfo start)
    {
        if (OperatingSystem.IsWindows())
        {
            // The runtime's job lets no process go: a person's program begins only once in one of its own (HoldFamily).
            start.StartSuspended = ChildProcesses.IsThePersons(start);
            start.KillOnParentExit = !start.StartSuspended;
            return;
        }
        start.StartDetached = true;
        start.Environment[LineageVariable] = Lineage.Value;
        lock (Gate)
        {
            Watchdog();
        }
    }

    /// <summary>Gives a program Passenger starts in a way of its own (the terminal's shell) this process's lineage
    /// (<see cref="LineageVariable"/>) in <paramref name="environment"/>, as a child is given it, so the .NET programs it
    /// starts apart have their runtime files followed; and has them looked for. Nothing on Windows.</summary>
    public static void GiveLineage(IDictionary<string, string> environment)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        environment[LineageVariable] = Lineage.Value;
        lock (Gate)
        {
            Watchdog();
            following ??= new Timer(_ => FollowRuntimeFiles(), null, TimeSpan.Zero, FollowEvery);
        }
    }

    /// <summary>Puts a child that has started, and so its group, on the watchdog's list, with the start that made it and the
    /// command it was started as.</summary>
    public static void Adopt(Process process, ProcessStartInfo start, string command) => AdoptGroup(process.Id, start, command);

    /// <summary>Puts a process group that leads itself on the watchdog's list: a child's, or a program the terminal started
    /// in its pseudo-terminal. Its leader's runtime files are followed at once, not at the next look through the groups,
    /// so a leader killed within a second of its start leaves them no more than one killed later: where its environment can't
    /// be read yet, as on Linux partway through its exec, in the folder its <paramref name="start"/> gave it until a look
    /// reads it. Its command line is read where it is not given.</summary>
    public static void AdoptGroup(int group, ProcessStartInfo start, string? command = null)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        string temporary = start.Environment.TryGetValue("TMPDIR", out string? given) && given is { Length: > 0 } ? given : DotnetProcesses.RuntimeTemporary;
        RuntimeFiles? leader = Followable(group, temporary);
        command = leader is null ? null : command ?? DotnetProcesses.Describe(group)?.CommandLine;
        lock (Gate)
        {
            Groups.Add(group);
            Tell(string.Create(CultureInfo.InvariantCulture, $"+{group}"));
            if (leader is not null)
            {
                Follow(leader, command);
            }
            pruning ??= new Timer(_ => Prune(), null, PruneEvery, PruneEvery);
            following ??= new Timer(_ => FollowRuntimeFiles(), null, TimeSpan.Zero, FollowEvery);
            if (!endsGroupsAtExit)
            {
                endsGroupsAtExit = true;
                AppDomain.CurrentDomain.ProcessExit += (_, _) => EndGroupsAtExit();
            }
        }
    }

    /// <summary>Has the watchdog run a one-line shell command, <paramref name="key"/>'s in place of the one it gave before
    /// (none: nothing of its), once Passenger's process has ended and its children's groups are killed: for what no group
    /// holds, such as the containers an engine runs or a simulator it boots, which only a command ends. Each key's command
    /// runs in a subshell of its own, in turn. Nothing on Windows, which has no watchdog.</summary>
    public static void AtEnd(string key, string? command)
    {
        if (OperatingSystem.IsWindows() || command is not null && command.Contains('\n', StringComparison.Ordinal))
        {
            return;
        }
        lock (Gate)
        {
            if (command is { Length: > 0 })
            {
                AtEnds[key] = command;
            }
            else if (!AtEnds.Remove(key))
            {
                return;
            }
            Tell($"!{Last()}");
        }
    }

    /// <summary>The commands run last, each in a subshell, so one's exit or failure leaves the next to run. Under the gate.</summary>
    private static string Last() => string.Join("; ", AtEnds.Values.Select(command => $"( {command} )"));

    /// <summary>Has the watchdog run a one-line shell command, <paramref name="key"/>'s in place of the one it gave before
    /// (none: nothing of its), once Passenger's process has ended and before its children's groups are killed: for what a
    /// child left that takes what it made away only at an end it was asked for (an MSBuild node its temporary folder). Each
    /// key's command runs in a subshell of its own beside the others, killed where it still runs 10 s on, with the program
    /// it hands its place to by exec. Nothing on Windows, which has no watchdog.</summary>
    public static void BeforeEnd(string key, string? command)
    {
        if (OperatingSystem.IsWindows() || command is not null && command.Contains('\n', StringComparison.Ordinal))
        {
            return;
        }
        lock (Gate)
        {
            if (command is { Length: > 0 })
            {
                if (BeforeEnds.TryGetValue(key, out string? told) && told == command)
                {
                    return;
                }
                BeforeEnds[key] = command;
            }
            else if (!BeforeEnds.Remove(key))
            {
                return;
            }
            Tell($"^{First()}");
        }
    }

    /// <summary>A start as the watchdog's shell runs it (<see cref="BeforeEnd"/>): in its folder, given each variable it sets
    /// otherwise than this process has it and none it takes away (through the shell, never a command line, as one may be a
    /// secret), its program in the subshell's place, its runtime making no socket or pipes, which none takes once the
    /// watchdog has killed it; a variable no shell names is passed over. Null for arguments in one string.</summary>
    internal static string? LineOf(ProcessStartInfo start)
    {
        if (start.Arguments.Length > 0)
        {
            return null;
        }
        System.Collections.IDictionary own = Environment.GetEnvironmentVariables();
        string[] given = [.. start.Environment.Where(v => v.Value is not null && Named(v.Key) && own[v.Key] as string != v.Value).Select(v => ShellKinds.QuotedAsSh($"{v.Key}={v.Value}")),
            ShellKinds.QuotedAsSh($"{RuntimeVariables.EnableDiagnostics}=0")];
        string[] taken = [.. own.Keys.OfType<string>().Where(name => Named(name) && !start.Environment.ContainsKey(name) && name != RuntimeVariables.EnableDiagnostics)];
        StringBuilder line = new();
        if (start.WorkingDirectory.Length > 0)
        {
            line.Append($"cd -- {ShellKinds.QuotedAsSh(start.WorkingDirectory)} && ");
        }
        line.Append($"export {string.Join(' ', given)} && ");
        if (taken.Length > 0)
        {
            line.Append($"unset {string.Join(' ', taken)} && ");
        }
        return line.Append($"exec {string.Join(' ', start.ArgumentList.Prepend(start.FileName).Select(ShellKinds.QuotedAsSh))}").ToString();

        static bool Named(string name) => name.Length > 0 && !char.IsAsciiDigit(name[0]) && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
    }

    /// <summary>The commands run first, each in a subshell in the background, its process kept to wait for. Under the gate.</summary>
    private static string First() => string.Join("; ", BeforeEnds.Values.Select(command => $"( {command} ) & firsts=\"$firsts $!\""));

    /// <summary>On Windows, puts a child that has just started in a job of its own, which every process it starts from then
    /// on joins, so <see cref="KillGroup"/> ends them all, those whose own parent has gone among them (a restore's MSBuild
    /// nodes once the restore has ended), which no walk of its tree finds. Elsewhere its process group does that already.</summary>
    public static void HoldFamily(Process process)
    {
        if (OperatingSystem.IsWindows())
        {
            HoldFamily(process.Id, process.SafeHandle);
        }
    }

    /// <summary><see cref="HoldFamily(Process)"/> of a process by its id and a handle of it, as one started here rather than
    /// by .NET (<see cref="OwnDesktop"/>), which no runtime job ends with Passenger: its own job does as its handle closes.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static bool HoldFamily(int id, SafeProcessHandle process)
    {
        SafeFileHandle job = CreateJobObject(IntPtr.Zero, null);
        JobLimits limits = new() { LimitFlags = KillOnJobClose };
        if (job.IsInvalid || !SetInformationJobObject(job, ExtendedLimitInformation, ref limits, Marshal.SizeOf<JobLimits>())
            || !AssignProcessToJobObject(job, process))
        {
            // Held by nothing more than its tree, as every other child is.
            job.Dispose();
            return false;
        }
        HoldIn(id, job);
        return true;
    }

    /// <summary>Holds a child's family by the job it is in already, its handle this one's to close from now on.</summary>
    public static void HoldIn(int id, SafeFileHandle job)
    {
        lock (Gate)
        {
            Families[id] = job;
        }
    }

    /// <summary>Kills what is left of a child's group: what it started, and what it left behind once it ended (Roslyn's
    /// BuildHost after its server, a build's nodes). Only a group of Passenger's own, still listed, is ever signalled; on
    /// Windows, the job of a child whose family it holds (<see cref="HoldFamily"/>).</summary>
    public static void KillGroup(Process process)
    {
        int group;
        try
        {
            group = process.Id;
        }
        catch (InvalidOperationException)
        {
            return;
        }
        KillGroup(group);
    }

    /// <summary><see cref="KillGroup(Process)"/> of a child by its id, read before anything let go of its process. The
    /// system's kill of a group passes over a process forked into it at that moment, which then runs on; so a group that
    /// had a process to kill is killed again, off the caller's thread, until the system says none is left in it.</summary>
    public static void KillGroup(int group)
    {
        if (KilledButLeft(group))
        {
            return;
        }
        if (OperatingSystem.IsWindows())
        {
            SafeFileHandle? job;
            lock (Gate)
            {
                Families.Remove(group, out job);
            }
            // Its last handle closing ends every process still in it.
            job?.Dispose();
            return;
        }
        // Taken while they run: a killed program's runtime leaves its socket and pipes, named for its start.
        RuntimeFiles[] left = Holds(group) && Libc.Signal(-group, 0) == 0
            ? [.. DotnetProcesses.InGroup(group).Select(id => RuntimeFiles.Of(id)).OfType<RuntimeFiles>()]
            : [];
        if (Signalled(group))
        {
            UnawaitedWork.Observe(BackgroundWork.Run(() => KillAgainAsync(group)));
            if (left.Length > 0)
            {
                Removing(BackgroundWork.Run(() => RemoveOnceGoneAsync(left)));
            }
        }
    }

    /// <summary>Kills a process (once <see cref="KillGroup(Process)"/> has killed its group, where Passenger holds one), and
    /// where no group of Passenger's holds it (a program a debugger started, found by its id), takes what its runtime leaves
    /// once it has gone, as a group's are taken.</summary>
    public static void KillAlone(Process process)
    {
        RuntimeFiles? left = Holds(process.Id) ? null : RuntimeFiles.Of(process.Id);
        process.Kill();
        if (left is not null)
        {
            Removing(BackgroundWork.Run(() => RemoveOnceGoneAsync([left])));
        }
    }

    private static void Removing(Task removal)
    {
        lock (Gate)
        {
            Removals.RemoveWhere(ended => ended.IsCompleted);
            Removals.Add(removal);
        }
        UnawaitedWork.Observe(removal);
    }

    /// <summary>As Passenger's process ends of itself: every group still listed killed here, as the watchdog would kill it a
    /// moment later, so what their programs' runtimes leave is taken, and those removals waited for; unless the watchdog
    /// has a command to run before its kill (<see cref="BeforeEnd"/>), which a kill here would forestall: then it is told
    /// every runtime file now and left the rest. Synchronous, as the process's end waits for no task.</summary>
    private static void EndGroupsAtExit()
    {
        int[] listed;
        bool asking;
        lock (Gate)
        {
            listed = [.. Groups];
            asking = BeforeEnds.Count > 0;
            foreach (int kept in Kept)
            {
                Left.Remove(kept);
            }
        }
        if (asking)
        {
            FollowRuntimeFiles();
            return;
        }
        foreach (int group in listed)
        {
            KillGroup(group);
        }
        Task[] pending;
        lock (Gate)
        {
            pending = [.. Removals.Where(removal => !removal.IsCompleted)];
        }
        Blocking.Until(Task.WhenAny(Task.WhenAll(pending), Task.Delay(RemovalsLandFor)));
    }

    /// <summary>Removes each killed program's runtime files as soon as it has gone, for <see cref="KillAgainFor"/> at most.</summary>
    private static Task RemoveOnceGoneAsync(RuntimeFiles[] left) => RuntimeFiles.RemoveOnceGoneAsync(left, KillAgainFor);

    /// <summary>Whether a child's group is still listed (on Windows, its family still held): not yet found empty.</summary>
    public static bool Holds(int group)
    {
        lock (Gate)
        {
            return OperatingSystem.IsWindows() ? Families.ContainsKey(group) : Groups.Contains(group);
        }
    }

    /// <summary>Sends SIGINT to every process of a child's group still listed, as a terminal does for Ctrl+C: whether one was
    /// there to take it. False on Windows, which has no groups listed.</summary>
    public static bool Interrupt(int group)
    {
        lock (Gate)
        {
            return Groups.Contains(group) && Libc.Signal(-group, ChildProcesses.Interrupt) == 0;
        }
    }

    /// <summary>Kills every process now in a group still listed: whether the system found one to kill.</summary>
    private static bool Signalled(int group)
    {
        lock (Gate)
        {
            return Groups.Contains(group) && Libc.Signal(-group, SigKill) == 0;
        }
    }

    /// <summary>Kills a group again until it has no process left, or <see cref="KillAgainFor"/> has passed: what a kill
    /// passed over is in the group by the next.</summary>
    private static async Task KillAgainAsync(int group)
    {
        Deadline until = Deadline.In(KillAgainFor);
        while (Signalled(group) && !until.Passed)
        {
            await Task.Delay(KillAgainEvery).ConfigureAwait(false);
        }
    }

    /// <summary>Tells the watchdog the runtime files of each process of a group listed, of Passenger's own and of each of its
    /// lineage started apart (<see cref="StartedApart"/>), as they come, so a kill of Passenger leaves none of them; and
    /// takes those of each that has gone (one killed by another, or as it ended), striking it off. Read outside the gate,
    /// as a process's environment is a call into the system.</summary>
    private static void FollowRuntimeFiles()
    {
        if (Interlocked.Exchange(ref looking, 1) == 1)
        {
            return;
        }
        try
        {
            FollowRuntimeFilesNow();
        }
        finally
        {
            Volatile.Write(ref looking, 0);
        }
    }

    private static void FollowRuntimeFilesNow()
    {
        LookRoom room = Room;
        room.Clear();
        lock (Gate)
        {
            room.Groups.AddRange(Groups);
            foreach ((int id, RuntimeFiles files) in Told)
            {
                room.Told[id] = files;
            }
        }
        foreach ((int id, RuntimeFiles files) in room.Told)
        {
            // Gone, or its id another process's now.
            if (DotnetProcesses.StartKey(id) != files.Started)
            {
                room.Gone.Add(id);
            }
            // Running another program since, as a wrapper execs one, whose environment names its files: read again until read.
            else if (files.Outdated && Followable(id) is { } now)
            {
                room.Come.Add(now);
            }
        }
        room.Grouped.Add(Environment.ProcessId);
        DotnetProcesses.InGroups(CollectionsMarshal.AsSpan(room.Groups), room.Grouped);
        StartedApart(room);
        foreach (int id in room.Grouped)
        {
            Come(room, id);
        }
        foreach (int id in room.Apart)
        {
            Come(room, id);
        }
        if (room.Gone.Count == 0 && room.Come.Count == 0)
        {
            return;
        }
        foreach (RuntimeFiles files in room.Come)
        {
            room.Commands.Add(DotnetProcesses.Describe(files.Id)?.CommandLine);
        }
        lock (Gate)
        {
            foreach (int id in room.Gone)
            {
                if (Told.TryGetValue(id, out RuntimeFiles? files) && files.Started == room.Told[id].Started)
                {
                    Told.Remove(id);
                    Tell(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"-@{id}"));
                    room.Left.Add(files);
                }
            }
            for (int i = 0; i < room.Come.Count; i++)
            {
                Follow(room.Come[i], room.Commands[i]);
            }
        }
        foreach (RuntimeFiles files in room.Left)
        {
            files.Remove();
        }
    }

    /// <summary>Takes a process's runtime files into those come at a look, where it is new to the watchdog or its id is
    /// another process's now.</summary>
    private static void Come(LookRoom room, int id)
    {
        if ((!room.Told.ContainsKey(id) || room.Gone.Contains(id)) && Followable(id) is { } files)
        {
            room.Come.Add(files);
        }
    }

    /// <summary>The .NET processes with runtime files that no group listed holds but that a child started apart, told by the
    /// <see cref="LineageVariable"/> each started with, into the look's <see cref="LookRoom.Apart"/>: each asked once by its
    /// id and start, unless followed already.</summary>
    private static void StartedApart(LookRoom room)
    {
        DotnetProcesses.WithRuntimeFiles(room.Listed);
        foreach ((int id, long started) in room.Listed)
        {
            if (room.Grouped.Contains(id) || room.Told.TryGetValue(id, out RuntimeFiles? followed) && followed.Started == started)
            {
                continue;
            }
            room.Found.Add((id, started));
            if (!Lineages.TryGetValue((id, started), out bool ours))
            {
                ours = DotnetProcesses.VariableOf(id, LineageVariable) == Lineage.Value;
                Lineages[(id, started)] = ours;
            }
            if (ours)
            {
                room.Apart.Add(id);
            }
        }
        foreach ((int, long) key in Lineages.Keys)
        {
            if (!room.Found.Contains(key))
            {
                room.Forgotten.Add(key);
            }
        }
        foreach ((int, long) forgotten in room.Forgotten)
        {
            Lineages.Remove(forgotten);
        }
    }

    /// <summary>What a look fills, kept from look to look (one runs at a time, <see cref="looking"/>), so a look that finds
    /// nothing new makes nothing: it runs each second while Passenger has a child.</summary>
    private sealed class LookRoom
    {
        public readonly List<int> Groups = [];

        /// <summary>The processes told to the watchdog, by id, with the files told.</summary>
        public readonly Dictionary<int, RuntimeFiles> Told = [];
        public readonly HashSet<int> Gone = [];
        public readonly HashSet<int> Grouped = [];

        /// <summary>The processes with runtime files, as the system's listing found them.</summary>
        public readonly List<(int Id, long Started)> Listed = [];

        /// <summary>Those of them no group holds and the watchdog has not been told of.</summary>
        public readonly HashSet<(int Id, long Started)> Found = [];

        /// <summary>Those of them of this process's lineage.</summary>
        public readonly List<int> Apart = [];
        public readonly List<(int Id, long Started)> Forgotten = [];
        public readonly List<RuntimeFiles> Come = [];

        /// <summary>The command line of each of <see cref="Come"/>, in its order.</summary>
        public readonly List<string?> Commands = [];
        public readonly List<RuntimeFiles> Left = [];

        public void Clear()
        {
            Groups.Clear();
            Told.Clear();
            Gone.Clear();
            Grouped.Clear();
            Listed.Clear();
            Found.Clear();
            Apart.Clear();
            Forgotten.Clear();
            Come.Clear();
            Commands.Clear();
            Left.Clear();
        }
    }

    private static readonly LookRoom Room = new();

    /// <summary>A process's runtime files, where the watchdog can be told them, a line each; null where they cannot be read
    /// and no <paramref name="temporary"/> folder is given for them. Read outside the gate, as a process's environment is a
    /// call into the system.</summary>
    private static RuntimeFiles? Followable(int id, string? temporary = null) =>
        RuntimeFiles.Of(id, temporary) is { } files && !files.Paths.Any(path => path.Contains('\n', StringComparison.Ordinal)) ? files : null;

    /// <summary>Follows a process's runtime files, told to the watchdog, unless they are followed already: those of an
    /// earlier process of its id are struck off as it is found gone, and those it named before it exec'd the program it
    /// runs now struck off for those this program names. Under the gate.</summary>
    private static void Follow(RuntimeFiles files, string? command)
    {
        if (Told.TryGetValue(files.Id, out RuntimeFiles? told))
        {
            if (told.Started != files.Started || told.Image == files.Image)
            {
                return;
            }
            Tell(string.Create(CultureInfo.InvariantCulture, $"-@{files.Id}"));
        }
        Told[files.Id] = files;
        TellFiles(files);
        if (command is not null)
        {
            Commands.Enqueue((files.Id, files.Started, command));
            if (Commands.Count > CommandsKept)
            {
                Commands.Dequeue();
            }
        }
    }

    /// <summary>The command line of a process whose runtime files were followed, by its id and start, the latest kept;
    /// null for one never followed or no longer kept, and on Windows.</summary>
    internal static string? CommandOf(int id, long started)
    {
        lock (Gate)
        {
            string? found = null;
            foreach ((int Id, long Started, string Command) followed in Commands)
            {
                if (followed.Id == id && followed.Started == started)
                {
                    found = followed.Command;
                }
            }
            return found;
        }
    }

    /// <summary>Lists a process's runtime files with the watchdog. Under the gate.</summary>
    private static void TellFiles(RuntimeFiles files)
    {
        foreach (string path in files.Paths)
        {
            Tell(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"@{files.Id} {path}"));
        }
    }

    private static void Prune()
    {
        lock (Gate)
        {
            foreach (int group in Groups.ToList())
            {
                if (Libc.Signal(-group, 0) != 0 && Marshal.GetLastPInvokeError() == NoSuchProcess)
                {
                    Groups.Remove(group);
                    Left.Remove(group);
                    Kept.Remove(group);
                    Building.Remove(group);
                    Tell(string.Create(CultureInfo.InvariantCulture, $"-{group}"));
                }
            }
        }
    }

    /// <summary>What the watchdog of Passenger's process <paramref name="ide"/> is named, last on its command line.</summary>
    public static string NameOf(int ide) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"passenger-watchdog-{ide}");

    /// <summary>Writes a line to the watchdog. One that was ended by hand is replaced, and its successor is given every
    /// group listed, so the line need not be written again.</summary>
    private static void Tell(string line)
    {
        if (Watchdog() is not { } watching)
        {
            return;
        }
        try
        {
            watching.StandardInput.Write(line + "\n");
            watching.StandardInput.Flush();
        }
        catch (IOException)
        {
            Watchdog();
        }
    }

    /// <summary>The watchdog, started with the first child (again if it was ended by hand, with every group listed), as
    /// its input takes a line. Null where there is no shell to be it: children still run, only nothing ends them on a crash.</summary>
    private static Process? Watchdog()
    {
        if (unavailable || watchdog is { } running && Reads(running))
        {
            return watchdog;
        }
        watchdog?.Dispose();
        watchdog = null;
        try
        {
            // Its own session too, so a terminal's Ctrl+C or hangup, which ends Passenger, leaves it to do its work.
            ProcessStartInfo start = new("/bin/sh", ["-c", Apart, "sh", Watch, NameOf(Environment.ProcessId)])
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                StartDetached = true,
            };
            Process started = Process.Start(start) ?? throw new UnreachableException("The watchdog did not start");
            foreach (int group in Groups)
            {
                started.StandardInput.Write(string.Create(CultureInfo.InvariantCulture, $"+{group}\n"));
            }
            foreach (RuntimeFiles files in Told.Values)
            {
                foreach (string path in files.Paths)
                {
                    started.StandardInput.Write(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"@{files.Id} {path}\n"));
                }
            }
            if (BeforeEnds.Count > 0)
            {
                started.StandardInput.Write($"^{First()}\n");
            }
            if (AtEnds.Count > 0)
            {
                started.StandardInput.Write($"!{Last()}\n");
            }
            started.StandardInput.Flush();
            watchdog = started;
        }
        catch (Exception error) when (error is Win32Exception or IOException or InvalidOperationException)
        {
            unavailable = true;
        }
        return watchdog;
    }

    /// <summary>Whether the watchdog still reads its input: an empty line, which it passes over, is refused once it has gone.</summary>
    private static bool Reads(Process watching)
    {
        try
        {
            watching.StandardInput.Write('\n');
            watching.StandardInput.Flush();
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateJobObjectW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateJobObject(IntPtr security, string? name);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetInformationJobObject(SafeFileHandle job, int informationClass, ref JobLimits information, int length);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);

    /// <summary>JOBOBJECT_EXTENDED_LIMIT_INFORMATION, its basic limits, I/O counters and memory limits in the system's order.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct JobLimits
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize;
        public nuint MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
        public nuint ProcessMemoryLimit;
        public nuint JobMemoryLimit;
        public nuint PeakProcessMemoryUsed;
        public nuint PeakJobMemoryUsed;
    }
}
