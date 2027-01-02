using System.Diagnostics;
using System.Text;
using Passenger.Core;

namespace Passenger.App.Run;

/// <summary>A shell command's start as worked out now (<see cref="ShellCommands.StartAsync"/>), and the file its commands
/// typed in place were written to for it, which goes once it has ended (<see cref="LetGoAsync"/>); null for a script file's.</summary>
public sealed record ShellStart(ProcessStartInfo Start, string? Written)
{
    /// <summary>Takes away the file the commands were written to, once the run of it has <paramref name="ended"/>: a shell
    /// reads its script as it goes.</summary>
    public async Task LetGoAsync(Task ended)
    {
        if (Written is not { } file)
        {
            return;
        }
        await ended.Ended();
        try
        {
            File.Delete(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // It lies in this process's own temporary folder, which goes with it.
        }
    }
}

/// <summary>How a shell command configuration (<see cref="RunKind.Shell"/>) starts: its script file, or the commands typed in
/// place written to a file only the person reads, so nothing they hold stands on a command line, run by what
/// <see cref="ShellScripts"/> finds for it, with its arguments, in its folder.</summary>
public static class ShellCommands
{
    /// <summary>How much of a script is read for its first line, and to tell a program from a text.</summary>
    private const int Head = 512;

    private static int written;

    /// <summary>A configuration's start as the disk stands now, its folder and its script's path from <paramref name="top"/>, or
    /// why it cannot start; <paramref name="arguments"/> in place of its own where given. Off the window's thread, as it asks
    /// the disk and the PATH.</summary>
    public static Task<(ShellStart? Start, Words? Problem)> StartAsync(RunConfiguration chosen, string? arguments, string top, string state) => BackgroundWork.Run<(ShellStart?, Words?)>(() =>
    {
        string folder = chosen.WorkingDirectory.Length == 0 ? top : Path.GetFullPath(Environment.ExpandEnvironmentVariables(chosen.WorkingDirectory), top);
        if (!Directory.Exists(folder))
        {
            return (null, LaunchWords.FolderGone(PathNames.Shown(folder, top)));
        }
        IReadOnlyList<string> shell = CommandLine.Split(chosen.Shell);
        string file = chosen.ScriptFile;
        string shown = PathNames.Shown(file, top);
        string head = chosen.Commands;
        string? made = null;
        try
        {
            if (chosen.TypedInPlace)
            {
                if (shell.Count == 0 && ShellScripts.Named(head) is null)
                {
                    shell = [ShellScripts.DefaultShell];
                }
                (string extension, byte[] bytes) = ShellScripts.FileOf(chosen.Commands, shell.Count > 0 ? ShellKinds.Of(shell[0]) : ShellKind.Posix);
                string own = UserTemporary.OfThisProcess(UserTemporary.Own(UserTemporary.Of(state, UserTemporary.ShellCommands)));
                file = made = Path.Combine(own, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"commands-{Interlocked.Increment(ref written)}{extension}"));
                Containers.OwnFiles.Write(file, bytes);
            }
            else if (!FileLinks.LeadsToFile(file))
            {
                return (null, LaunchWords.ScriptFileGone(shown));
            }
            else
            {
                head = HeadOf(file);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return (null, RefusedException.Of(error));
        }
        (IReadOnlyList<string>? words, ShellMissing? missing) = ShellScripts.StartOf(file, head, shell, CommandLine.Split(arguments ?? chosen.Arguments), OperatingSystem.IsWindows(), ShellScripts.Find);
        if (words is null)
        {
            return (null, missing switch
            {
                { BatchAlone: true } => LaunchWords.CmdRunsBatchAlone(shown),
                { Program: "cmd.exe" } => LaunchWords.BatchOnWindowsAlone(shown),
                { Program: { } program } => LaunchWords.ShellNotFound(program),
                _ => LaunchWords.NothingRunsScript(shown),
            });
        }
        return (new ShellStart(ChildProcesses.Command(words[0], words.Skip(1), folder, chosen.Environment), made), null);
    });

    /// <summary>How a script begins, its bytes that are no UTF-8 replaced: enough for its first line.</summary>
    private static string HeadOf(string file)
    {
        using FileStream script = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        byte[] head = new byte[Head];
        return Encoding.UTF8.GetString(head, 0, script.ReadAtLeast(head, Head, throwOnEndOfStream: false));
    }
}
