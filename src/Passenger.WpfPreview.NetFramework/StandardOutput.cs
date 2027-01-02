using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Passenger.Core;

/// <summary>The standard output kept for the protocol alone, as every previewer's is: a handle no program started inherits, and
/// in its place a pipe whose lines, the console's writers' and such a program's, are said in the log.</summary>
internal static class StandardOutput
{
    private const int Output = -11;
    private const uint SameAccess = 2;

    /// <summary>The standard error given, where the previewer says its own words and what it heard.</summary>
    public static TextWriter Log { get; } = TextWriter.Synchronized(Writer(Console.OpenStandardError()));

    /// <summary>The standard output given, each line written to what takes its place said in the log after <paramref name="wrote"/>.</summary>
    public static Stream Take(string wrote)
    {
        nint self = GetCurrentProcess(), given = GetStdHandle(Output);
        AnonymousPipeServerStream pipe = new(PipeDirection.In, HandleInheritability.Inheritable);
        nint heard = pipe.ClientSafePipeHandle.DangerousGetHandle();
        if (!DuplicateHandle(self, given, self, out nint kept, 0, false, SameAccess) || !SetStdHandle(Output, heard))
        {
            pipe.Dispose();
            Console.SetOut(Log);
            return To(given, owned: false);
        }
        TextWriter console = TextWriter.Synchronized(Writer(To(heard, owned: false)));
        Console.SetOut(console);
        Console.SetError(console);
        Thread reader = new(() =>
        {
            using StreamReader lines = new(pipe, Encoding.UTF8);
            while (lines.ReadLine() is { } line)
            {
                Log.WriteLine(wrote + line);
            }
        })
        { IsBackground = true, Name = "Passenger standard output" };
        reader.Start();
        return To(kept, owned: true);
    }

    private static FileStream To(nint handle, bool owned) => new(new SafeFileHandle(handle, owned), FileAccess.Write, 1);

    private static StreamWriter Writer(Stream to) => new(to, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) { AutoFlush = true };

    [DllImport("kernel32")]
    private static extern nint GetCurrentProcess();

    [DllImport("kernel32")]
    private static extern nint GetStdHandle(int which);

    [DllImport("kernel32")]
    private static extern bool SetStdHandle(int which, nint handle);

    [DllImport("kernel32")]
    private static extern bool DuplicateHandle(nint from, nint handle, nint to, out nint made, uint access, bool inherit, uint options);
}
