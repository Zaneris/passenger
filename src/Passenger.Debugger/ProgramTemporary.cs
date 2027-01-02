using Passenger.Core;
using Passenger.Dap;

namespace Passenger.Debugger;

/// <summary>The temporary folder a program's runtime keeps its debugger's pipes in on macOS and Linux: its own TMPDIR, else /tmp.
/// .NET's debugging libraries look for them in the folder their own process names, read as each is loaded, so the debugger
/// takes on the program's before the first of them is asked anything (#3827).</summary>
internal static class ProgramTemporary
{
    private const string Variable = "TMPDIR";

    /// <summary>Takes on the folder of a program about to start with <paramref name="variables"/> over this process's own.</summary>
    public static void TakeOf(IReadOnlyDictionary<string, string>? variables, Action<string>? log)
    {
        if (variables?.TryGetValue(Variable, out string? named) == true)
        {
            Take(named is { Length: > 0 } ? named : DotnetProcesses.RuntimeTemporary, log);
        }
    }

    /// <summary>Takes on the folder of a running program; false where its environment can't be read.</summary>
    public static bool TakeOf(int processId, Action<string>? log)
    {
        if (OperatingSystem.IsWindows())
        {
            return true;
        }
        if (RuntimeFiles.Of(processId) is not { } files)
        {
            return false;
        }
        Take(Path.GetDirectoryName(files.Answers)!, log);
        return true;
    }

    private static void Take(string folder, Action<string>? log)
    {
        if (OperatingSystem.IsWindows() || Path.TrimEndingDirectorySeparator(folder) == Path.TrimEndingDirectorySeparator(Path.GetTempPath()))
        {
            return;
        }
        if (!Directory.Exists(folder))
        {
            throw new DebuggerException(DebuggerWords.TemporaryGone(folder));
        }
        log?.Invoke($"The program's temporary folder, {folder}, is taken for the debugger's own, where its runtime makes its pipes");
        OwnEnvironment.Set(Variable, folder);
    }
}
