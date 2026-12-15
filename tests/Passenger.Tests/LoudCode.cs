namespace Passenger.Tests;

/// <summary>C# a test puts into a process of Passenger's whose standard output is a protocol's (a startup hook, a control a
/// previewer makes), which writes there far more than a pipe holds, then by each way there is: the console's writers, the
/// standard output itself, a program it starts with nothing redirected, the C library's, the console's error, and last a
/// line it never ends, which a peer reading the protocol would take as the start of its next message.</summary>
internal static class LoudCode
{
    public const string Usings = """
        using System;
        using System.Diagnostics;
        using System.IO;
        using System.Runtime.InteropServices;

        """;

    /// <summary>The C library's calls the writes make, declared in the class that makes them.</summary>
    public const string Declared = """
            [DllImport("ucrtbase.dll", EntryPoint = "puts")]
            private static extern int PutOnWindows(string line);

            [DllImport("ucrtbase.dll", EntryPoint = "fflush")]
            private static extern int FlushOnWindows(IntPtr stream);

            [DllImport("libc", EntryPoint = "puts")]
            private static extern int Put(string line);

            [DllImport("libc", EntryPoint = "fflush")]
            private static extern int Flush(IntPtr stream);

        """;

    /// <summary>The writes, statements of a method of the class that declares <see cref="Declared"/>.</summary>
    public const string Writes = """
                bool windows = OperatingSystem.IsWindows();
                for (int line = 0; line < 4000; line++)
                {
                    Console.WriteLine("Line " + line + " of the many written, far more than a pipe holds");
                }
                Console.WriteLine("Loud wrote through the console");
                Console.Out.Flush();
                using (StreamWriter output = new StreamWriter(Console.OpenStandardOutput()))
                {
                    output.WriteLine("Loud wrote to the standard output");
                }
                ProcessStartInfo start = windows ? new ProcessStartInfo("cmd.exe", "/d /c echo Loud wrote through a program it started")
                    : new ProcessStartInfo("/bin/sh", "-c \"echo Loud wrote through a program it started\"");
                start.UseShellExecute = false;
                start.CreateNoWindow = true;
                using (Process started = Process.Start(start))
                {
                    started.WaitForExit();
                }
                if (windows)
                {
                    PutOnWindows("Loud wrote through the C library");
                    FlushOnWindows(IntPtr.Zero);
                }
                else
                {
                    Put("Loud wrote through the C library");
                    Flush(IntPtr.Zero);
                }
                Console.Error.WriteLine("Loud wrote to the console's error");
                using (Stream output = Console.OpenStandardOutput())
                {
                    output.Write(System.Text.Encoding.UTF8.GetBytes("Loud began a line it never ended"));
                    output.Flush();
                }

        """;

    /// <summary>What each whole line written says after "Loud wrote ", by the way it was written.</summary>
    public static readonly (string Way, bool Console)[] Lines =
    [
        ("through the console", true), ("to the standard output", false), ("through a program it started", false),
        ("through the C library", false), ("to the console's error", true),
    ];
}
