using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>A pipe another program writes as it would a file named to it, so what it writes is read as it comes and never
/// lies on the disk.</summary>
internal sealed class WrittenPipe : IDisposable
{
    /// <summary>Holds the pipe for writing until the program does, so opening it to read waits for nobody.</summary>
    private readonly FileStream? holding;
    private readonly Stream read;

    /// <param name="folder">Where the pipe lies, but on Windows, where all lie in one place.</param>
    public WrittenPipe(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            string name = $"passenger-{Guid.NewGuid():N}";
            Path = $@"\\.\pipe\{name}";
            // A program that asks to read what it writes too, as a new file's stream does of .NET's, is refused a pipe of one way.
            read = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, 1 << 20, 0);
            return;
        }
        Path = System.IO.Path.Combine(folder, "written");
        File.Delete(Path);
        if (Libc.MakePipe(Path, 0x180) != 0)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
        holding = new FileStream(Path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite, 0);
        read = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 0);
    }

    /// <summary>What the program is told to write to.</summary>
    public string Path { get; }

    /// <summary>The pipe's end to read, once the program opens its own.</summary>
    public async Task<Stream> OpenedAsync(CancellationToken cancel)
    {
        if (read is NamedPipeServerStream server)
        {
            await server.WaitForConnectionAsync(cancel).ConfigureAwait(false);
        }
        return read;
    }

    /// <summary>The program has begun to write, or is over: the pipe ends with what it writes.</summary>
    public void LetGo() => holding?.Dispose();

    public void Dispose()
    {
        holding?.Dispose();
        read.Dispose();
        if (!OperatingSystem.IsWindows())
        {
            File.Delete(Path);
        }
    }
}
