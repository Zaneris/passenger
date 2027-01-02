using Passenger.Core;

namespace Passenger.Terminal;

/// <summary>The shells this machine has, as Settings offers them for the terminal's shell, each a command line: on macOS and
/// Linux those the system's /etc/shells names that are there, in its order; on Windows PowerShell 7, Windows PowerShell,
/// cmd and each of WSL's distributions (wsl.exe -d and its name). Read off the window's thread, WSL's list asked of wsl.exe.</summary>
public static class InstalledShells
{
    /// <summary>The system's list of shells on macOS and Linux.</summary>
    public const string ShellsFile = "/etc/shells";

    /// <summary>The shells found, each once, in the order the system names them.</summary>
    public static async Task<IReadOnlyList<string>> FindAsync(CancellationToken cancel = default)
    {
        if (!OperatingSystem.IsWindows())
        {
            return File.Exists(ShellsFile) ? Listed(await File.ReadAllTextAsync(ShellsFile, cancel), Programs.Runs) : [];
        }
        string system = Environment.SystemDirectory;
        List<string> found = [];
        string? powershell7 = Programs.OnPath("pwsh.exe")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PowerShell", "7", "pwsh.exe");
        foreach (string shell in (string[])[powershell7, Path.Combine(system, "WindowsPowerShell", "v1.0", "powershell.exe"),
            Environment.GetEnvironmentVariable("ComSpec") ?? WindowsCommandLine.Cmd])
        {
            // A command line, so a path with spaces (Program Files) is quoted.
            if (Programs.Runs(shell) && WindowsCommandLine.Of([shell]) is var line && !found.Contains(line, StringComparer.OrdinalIgnoreCase))
            {
                found.Add(line);
            }
        }
        string wsl = Path.Combine(system, "wsl.exe");
        if (Programs.Runs(wsl))
        {
            found.AddRange((await DistributionsAsync(wsl, cancel)).Select(name => WindowsCommandLine.Of([wsl, "-d", name])));
        }
        return found;
    }

    /// <summary>The shells an /etc/shells text names that <paramref name="runs"/> says may run: its lines but blank ones and
    /// comments, each once, in its order.</summary>
    public static IReadOnlyList<string> Listed(string text, Func<string, bool> runs) =>
        [.. text.Split('\n').Select(line => line.Split('#')[0].Trim()).Where(line => line.Length > 0 && runs(line)).Distinct(StringComparer.Ordinal)];

    /// <summary>WSL's distributions as wsl.exe -l -q writes them, a name a line (in UTF-16 where WSL_UTF8 is not taken, its
    /// NULs left out), Docker Desktop's own left out, as no shell is run in them.</summary>
    public static IReadOnlyList<string> Distributions(string listed) =>
        [.. listed.Replace("\0", string.Empty, StringComparison.Ordinal).Split('\n').Select(line => line.Trim().TrimStart('﻿'))
            .Where(name => name.Length > 0 && !name.StartsWith("docker-desktop", StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.Ordinal)];

    private static async Task<IReadOnlyList<string>> DistributionsAsync(string wsl, CancellationToken cancel)
    {
        try
        {
            ChildResult listed = await ChildProcesses.RunAsync(ChildProcesses.Command(wsl, ["-l", "-q"], null, [new("WSL_UTF8", "1")]),
                limit: TimeSpan.FromSeconds(10), cancel: cancel);
            return listed.Succeeded ? Distributions(listed.Output) : [];
        }
        catch (Exception error) when (ChildFailures.Of(error))
        {
            PassengerLog.Write($"Terminal: WSL's distributions could not be listed, so none is offered as a shell: {error.Message}");
            return [];
        }
    }
}
