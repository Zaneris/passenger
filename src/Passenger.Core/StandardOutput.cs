using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Passenger.Core;

/// <summary>The standard output of a process whose standard output is a protocol's: what was given, kept as a stream of
/// the process's own that nothing it loads or starts can write to (on Windows a handle no program started inherits,
/// elsewhere a descriptor closed as one starts), and in its place a pipe the process reads itself, which every other
/// writer reaches: the console's writers, the standard output the system names (a program started that inherits it, a
/// write through <see cref="Console.OpenStandardOutput"/>) and the C library's. Each line written there is handed, as it
/// comes, to what hears it, on a thread of its own.</summary>
public static partial class StandardOutput
{
    /// <summary>The C library's _O_TEXT, as its standard output is opened.</summary>
    private const int TextMode = 0x4000;

    /// <summary>The standard output given, once taken, which <see cref="GiveBack"/> makes the standard output again.</summary>
    private static SafeFileHandle? kept;

    /// <summary>The process's log once its standard output is taken: the standard error it was given, a line written whole
    /// at a time, where the process says its own words and what it heard. The console's error is no longer it, but the
    /// pipe, whose lines a write just before the process ends would never reach.</summary>
    public static TextWriter Log { get; } = TextWriter.Synchronized(new StreamWriter(OperatingSystem.IsWindows() ? Console.OpenStandardError() : new ErrorStream(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) { AutoFlush = true });

    /// <summary>How a log begins a line heard where the process cannot tell what wrote it (a program it started, native
    /// code), saying only where it was written.</summary>
    public const string Unnamed = "Standard output: ";

    /// <summary><see cref="Take(Action{string}, Action{string})"/> in a process whose log is its standard error: each line
    /// heard said in <see cref="Log"/> after <paramref name="wrote"/>, what wrote it as far as the process can tell.</summary>
    public static Stream Take(string wrote) => Take(line => Log.WriteLine(wrote + line), Log.WriteLine);

    /// <summary>The standard output given, as a stream only the caller writes to; the standard output, and the console's
    /// writers, a pipe whose lines go to <paramref name="heard"/>. A step that failed is said to <paramref name="unmade"/>:
    /// where the pipe could not take the standard output's place, the console's writers go to the standard error.</summary>
    public static Stream Take(Action<string> heard, Action<string> unmade)
    {
        AnonymousPipeServerStream pipe = new(PipeDirection.In, OperatingSystem.IsWindows() ? HandleInheritability.Inheritable : HandleInheritability.None);
        (SafeFileHandle? given, bool piped, string? said) = OperatingSystem.IsWindows() ? TakeOnWindows(pipe) : TakeOnUnix(pipe);
        kept = piped ? given : null;
        if (said is not null)
        {
            unmade(said);
        }
        if (!piped)
        {
            pipe.Dispose();
            Console.SetOut(Console.Error);
            return given is null ? Console.OpenStandardOutput() : new FileStream(given, FileAccess.Write, 1);
        }
        // The console's writers write to the pipe the standard output now names, a line at a time.
        TextWriter console = TextWriter.Synchronized(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) { AutoFlush = true });
        Console.SetOut(console);
        Console.SetError(console);
        Thread reader = new(() =>
        {
            try
            {
                using StreamReader lines = new(pipe, Encoding.UTF8);
                while (lines.ReadLine() is { } line)
                {
                    heard(line);
                }
            }
            catch (Exception error) when (error is IOException or ObjectDisposedException)
            {
                // The process is ending.
            }
        })
        { IsBackground = true, Name = "Passenger standard output" };
        reader.Start();
        return given is null ? Stream.Null : new FileStream(given, FileAccess.Write, 1);
    }

    /// <summary>The standard output given made the standard output again, as the process becomes another program that speaks
    /// the protocol there (an agent's relay following an update): false where it was never taken, or the system refused.</summary>
    public static bool GiveBack()
    {
        if (kept is null || kept.IsClosed)
        {
            return false;
        }
        const int Output = 1;
        return OperatingSystem.IsWindows() ? Kernel32.SetStdHandle(Kernel32.StdOutputHandle, kept.DangerousGetHandle())
            : Libc.DuplicateTo((int)kept.DangerousGetHandle(), Output) >= 0;
    }

    private static (SafeFileHandle? Given, bool Piped, string? Said) TakeOnUnix(AnonymousPipeServerStream pipe)
    {
        const int Output = 1;
        int kept = Libc.Duplicate(Output);
        if (kept < 0)
        {
            return (null, false, Unmade("the standard output was not copied"));
        }
        SafeFileHandle given = new(kept, ownsHandle: true);
        if (!Libc.CloseOnExec(kept))
        {
            return (given, false, Unmade("its copy would be inherited"));
        }
        // The descriptor a program started inherits as its standard output, and the C library writes to.
        if (Libc.DuplicateTo((int)pipe.ClientSafePipeHandle.DangerousGetHandle(), Output) < 0)
        {
            return (given, false, Unmade("the pipe did not take its place"));
        }
        pipe.DisposeLocalCopyOfClientHandle();
        return (given, true, null);
    }

    [SupportedOSPlatform("windows")]
    private static (SafeFileHandle? Given, bool Piped, string? Said) TakeOnWindows(AnonymousPipeServerStream pipe)
    {
        nint handle = Kernel32.GetStdHandle(Kernel32.StdOutputHandle);
        SafeFileHandle? given = null;
        if (handle is not (0 or -1))
        {
            // Copied before the C library closes the handle it took as it started (below), the copy no program started inherits.
            Kernel32.SetHandleInformation(handle, Kernel32.Inherited, 0);
            if (Kernel32.Duplicate(handle, inherited: false) is not { } copy)
            {
                return (null, false, Unmade("the standard output was not copied"));
            }
            given = new SafeFileHandle(copy, ownsHandle: true);
        }
        nint end = pipe.ClientSafePipeHandle.DangerousGetHandle();
        if (!Kernel32.SetStdHandle(Kernel32.StdOutputHandle, end))
        {
            return (given, false, Unmade("the pipe did not take its place"));
        }
        // The C library's own standard output, which printf writes to; where it can't be given the pipe, the rest still is.
        string? said = LibraryTakes(end) ? null : Unmade("the C library kept it");
        // Named again, as the C library names a copy of its own as it takes one.
        Kernel32.SetStdHandle(Kernel32.StdOutputHandle, end);
        return (given, true, said);
    }

    /// <summary>The C library's standard output made a copy of <paramref name="end"/>, closing the handle it had.</summary>
    [SupportedOSPlatform("windows")]
    private static bool LibraryTakes(nint end)
    {
        if (Kernel32.Duplicate(end, inherited: true) is not { } copy)
        {
            return false;
        }
        int opened = OpenOsHandle(copy, TextMode);
        if (opened < 0)
        {
            Kernel32.CloseHandle(copy);
            return false;
        }
        bool taken = Dup2(opened, 1) == 0;
        CloseDescriptor(opened);
        return taken;
    }

    /// <summary>The standard error written to straight. Off Windows each of the console's own streams takes the lock on
    /// <see cref="Console.Out"/> as it writes, which a thread that has filled the pipe holds until the pipe is read: the thread
    /// reading it, saying here what it read, would wait for that lock, and neither would go on.</summary>
    private sealed class ErrorStream : Stream
    {
        private const int Error = 2, Interrupted = 4;

        /// <summary>EAGAIN: a descriptor its starter made one that does not wait is full.</summary>
        private static readonly int Full = OperatingSystem.IsMacOS() ? 35 : 11;

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        /// <summary>All of it written, waiting while the descriptor is full, as a write to a pipe waits. Where it cannot be
        /// (nothing reads it any more, it is closed, its file's disk is full) the rest is let go: the log has nowhere else to
        /// say so, and the process does its work without one.</summary>
        public override unsafe void Write(ReadOnlySpan<byte> buffer)
        {
            fixed (byte* bytes = buffer)
            {
                for (int written = 0; written < buffer.Length;)
                {
                    nint wrote = Libc.Write(Error, bytes + written, (nuint)(buffer.Length - written));
                    int why = wrote < 0 ? Marshal.GetLastPInvokeError() : 0;
                    if (why == Full)
                    {
                        Thread.Sleep(1);
                    }
                    else if (why is not (0 or Interrupted))
                    {
                        return;
                    }
                    written += (int)Math.Max(0, wrote);
                }
            }
        }

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();
    }

    /// <summary>Why a step failed, and what is left as it was.</summary>
    private static string Unmade(string why) => string.Create(CultureInfo.InvariantCulture,
        $"The standard output is not the protocol's alone ({why}, error {Marshal.GetLastPInvokeError()}): what this process, or a program it starts, writes there may be read as the protocol");

    [LibraryImport("ucrtbase.dll", EntryPoint = "_open_osfhandle")]
    private static partial int OpenOsHandle(nint handle, int flags);

    [LibraryImport("ucrtbase.dll", EntryPoint = "_dup2")]
    private static partial int Dup2(int from, int to);

    [LibraryImport("ucrtbase.dll", EntryPoint = "_close")]
    private static partial int CloseDescriptor(int descriptor);
}
