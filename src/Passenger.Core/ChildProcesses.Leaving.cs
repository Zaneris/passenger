using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Passenger.Core;

/// <summary>A program another left running as it ended: its process, and its file's name.</summary>
public sealed record LeftProgram(int Id, string Name);

public static partial class ChildProcesses
{
    /// <summary>The starts whose programs are the person's, each as <see cref="ThePersons"/> was given it.</summary>
    private static readonly ConditionalWeakTable<ProcessStartInfo, Persons> OfPersons = new();

    private sealed record Persons(bool Unseen, bool Builds);

    /// <summary>The programs the system, a runtime or an app starts beside another, which no person knows by name.</summary>
    private static readonly string[] Unknown =
    [
        "conhost.exe", "OpenConsole.exe", "WerFault.exe", "WerFaultSecure.exe", "createdump", "createdump.exe",
        "crashpad_handler", "crashpad_handler.exe", "chrome_crashpad_handler",
    ];

    /// <summary>Has a start make a program of the person's own, or what runs one (dotnet watch, a debug adapter): once the
    /// program has ended by itself, what it started runs on (<see cref="Leave"/>), as from a terminal; <see cref="Kill"/>, and
    /// Passenger's end while it runs, still end it with all it started. Started where nobody sees Passenger
    /// (<paramref name="unseen"/>), what it leaves ends with Passenger, as no one could reach it; what the builds of one that
    /// <paramref name="builds"/> leave (MSBuild's nodes, a compiler server) ends with it.</summary>
    public static ProcessStartInfo ThePersons(ProcessStartInfo start, bool unseen, bool builds = false)
    {
        OfPersons.AddOrUpdate(start, new Persons(unseen, builds));
        return start;
    }

    /// <summary>Whether a start makes a program of the person's (<see cref="ThePersons"/>).</summary>
    public static bool IsThePersons(ProcessStartInfo start) => OfPersons.TryGetValue(start, out _);

    /// <summary>A child just started from a start that may be of a person's program.</summary>
    private static void TakePersons(int id, ProcessStartInfo start)
    {
        if (OfPersons.TryGetValue(start, out Persons? persons))
        {
            Lifeline.TakePersons(id, kept: persons.Unseen, persons.Builds);
        }
    }

    /// <summary>Lets go of what a person's program that ended by itself left running, by the id of the child that was the
    /// program, or that ran it and may <paramref name="runsOn"/>: neither the child's <see cref="Kill"/> nor Passenger's end
    /// ends it from now on. Gives the programs a person would know, not those they started in turn. The caller says whether
    /// the child runs, as Windows may refuse to say so of one just ended. Off the window's thread.</summary>
    public static IReadOnlyList<LeftProgram> Leave(int id, bool runsOn = false)
    {
        IReadOnlyList<int> left = Lifeline.Leave(id, runsOn);
        List<LeftProgram> known = [];
        foreach (int each in left)
        {
            if (DotnetProcesses.Runs(each) && (DotnetProcesses.ParentOf(each) is not int parent || !left.Contains(parent))
                && (OperatingSystem.IsWindows() ? Kernel32.ExecutableOf(each) : Libc.ExecutableOf(each)) is { } program
                && Path.GetFileName(program) is { Length: > 0 } name && !Unknown.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                known.Add(new LeftProgram(each, name));
            }
        }
        return known;
    }

    /// <summary>Whether a child's reads end within the grace what it left holding its output is given (<see cref="OutputGrace"/>),
    /// nothing ended where they do not.</summary>
    public static Task<bool> OutputEndsByItselfAsync(Task read) => EndsWithin(read, CancellationToken.None);

    /// <summary>Drops from here on what comes on the streams of a child that has ended (<see cref="Output"/>,
    /// <see cref="Errors"/>), whose reads are over: what it left running writes on, unread, never waiting on a full pipe nor
    /// ended by a broken one. On macOS and Linux cat reads each, for as long as anything holds it, Passenger gone or not;
    /// elsewhere Passenger does.</summary>
    public static void DropOutput(params IEnumerable<TextReader> streams)
    {
        foreach (TextReader reader in streams)
        {
            if (reader is ChildText { Descriptor: { } descriptor } && ReadByCat(descriptor))
            {
                reader.Dispose();
                continue;
            }
            // Unheld: it lasts as long as what the program left, which nothing waits for.
            UnawaitedWork.Dismiss(BackgroundWork.Unheld(async () =>
            {
                char[] unread = new char[4096];
                try
                {
                    while (await reader.ReadAsync(unread.AsMemory()).ConfigureAwait(false) > 0)
                    {
                    }
                }
                catch (Exception ended) when (ended is IOException or ObjectDisposedException)
                {
                    // The stream has ended all the same.
                }
            }));
        }
    }

    /// <summary>Has cat read a pipe's end, by its descriptor, to its end into nothing, in a session of its own; false on
    /// Windows, or where cat could not start, the pipe then still its caller's to read.</summary>
    public static bool ReadByCat(nint descriptor)
    {
        if (OperatingSystem.IsWindows() || Programs.OnPath("cat") is not { } cat)
        {
            return false;
        }
        // cat takes a read that would wait for a failure.
        _ = NeverWaits(descriptor, 0);
        using SafeFileHandle pipe = new(descriptor, ownsHandle: false);
        using SafeFileHandle nothing = File.OpenHandle("/dev/null", FileMode.Open, FileAccess.Write);
        try
        {
            using Process? reading = Process.Start(new ProcessStartInfo(cat)
            {
                UseShellExecute = false,
                StartDetached = true,
                WorkingDirectory = "/",
                StandardInputHandle = pipe,
                StandardOutputHandle = nothing,
                StandardErrorHandle = nothing,
            });
            return reading is not null;
        }
        catch (Exception unstarted) when (ChildFailures.Of(unstarted))
        {
            return false;
        }
    }

    [LibraryImport("libSystem.Native", EntryPoint = "SystemNative_FcntlSetIsNonBlocking")]
    private static partial int NeverWaits(nint descriptor, int nonBlocking);
}
