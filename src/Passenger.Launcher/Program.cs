using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Passenger.Launcher;

/// <summary><c>passenger-ide [folder, solution or file] [flags]</c> on Windows: starts the Passenger.exe beside its
/// assembly with the arguments it was given, each as written, in the folder it was started in, so a relative path is read
/// from there, then ends as soon as Passenger accepted them, leaving it running (<see cref="CommandWait"/>). Of a Passenger
/// that answers and ends (<c>--version</c>, a flag it refuses) it gives the words and the exit code, which a program of no
/// console has nowhere to put. Run from the install's root, its apphost names the assembly in current\, so the Passenger it
/// starts is the version in force.</summary>
public static partial class Program
{
    /// <summary>How long the last words of a Passenger that ended have to come: a program it left running may hold them open.</summary>
    private static readonly TimeSpan LastWords = TimeSpan.FromSeconds(2);

    public static int Main(string[] args)
    {
        string name = $"passenger-ide-{Guid.NewGuid():N}";
        // Passenger writes UTF-8 whatever the terminal's own encoding is, which it gets back.
        Encoding terminals = Console.OutputEncoding;
        UTF8Encoding utf8 = new(encoderShouldEmitUTF8Identifier: false);
        using EventWaitHandle accepted = new(initialState: false, EventResetMode.ManualReset, name);
        ProcessStartInfo start = new(Path.Combine(AppContext.BaseDirectory, "Passenger.exe"))
        {
            UseShellExecute = false,
            WorkingDirectory = Environment.CurrentDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = utf8,
            StandardErrorEncoding = utf8,
            // Not the command's own output, which a script reading it would wait on for as long as Passenger ran.
            InheritedHandles = [],
        };
        foreach (string argument in args)
        {
            start.ArgumentList.Add(argument);
        }
        start.Environment[CommandWait.Variable] = name;
        Console.OutputEncoding = utf8;
        try
        {
            using Process started = Process.Start(start) ?? throw new Win32Exception($"{start.FileName} did not start");
            // Started by the program in front (a terminal), this passes its leave to come forward on to Passenger.
            AllowSetForegroundWindow(started.Id);
            Thread[] words = [HandedOn(started.StandardOutput, Console.Write), HandedOn(started.StandardError, Console.Error.Write)];
            using ManualResetEvent ended = new(initialState: false) { SafeWaitHandle = new SafeWaitHandle(started.SafeHandle.DangerousGetHandle(), ownsHandle: false) };
            if (WaitHandle.WaitAny([ended, accepted]) != 0)
            {
                return 0;
            }
            foreach (Thread each in words)
            {
                each.Join(LastWords);
            }
            return started.ExitCode;
        }
        catch (Win32Exception failed)
        {
            Console.Error.WriteLine($"passenger-ide: Passenger did not start from {start.FileName}: {failed.Message}");
            return 1;
        }
        finally
        {
            Console.OutputEncoding = terminals;
        }
    }

    /// <summary>Writes what Passenger writes as it comes, until its output ends.</summary>
    private static Thread HandedOn(StreamReader words, Action<char[], int, int> write)
    {
        Thread hands = new(() =>
        {
            try
            {
                char[] read = new char[4096];
                while (words.Read(read, 0, read.Length) is > 0 and int count)
                {
                    write(read, 0, count);
                }
            }
            catch (Exception gone) when (gone is IOException or ObjectDisposedException)
            {
                // Whoever read the command's output stopped (more, head), or the command ends.
            }
        }) { IsBackground = true };
        hands.Start();
        return hands;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AllowSetForegroundWindow(int processId);
}
