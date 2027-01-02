using System.Globalization;
using System.Runtime.Versioning;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>The environment a person's login shell gives (<see cref="ShellEnvironment.OfAsync"/>), read with no terminal
/// from each shell here (zsh, bash, fish, and those whose words are their own) over startup files that do what a person's may: start tmux in the shell's place
/// or run it and go on, set the PATH only outside tmux, end early, run another shell, ask for a line, leave a job running,
/// or never end. tmux is a stand-in that refuses, and starts its server, as the real one does.</summary>
[Collection(Beside.Name)]
[AboutMacOS("what a Mac's own zsh and bash 3.2 give of their startup files")]
public sealed class LoginShellReadTests : IDisposable
{
    private readonly string folder = PathNames.Canonical(TestFolders.Create("login-shell-"));

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>What a read gives of the startup files' exports: all of them, those before their trouble, those of the
    /// profile read before them alone, or none.</summary>
    private enum Gives
    {
        All,
        Before,
        Profile,
        Nothing,
    }

    /// <summary>A startup file's trouble and what a shell's read is to give of it, in <see cref="Limit"/> seconds, long for
    /// a shell, so only a file that never ends runs it out.</summary>
    private sealed record Row(string Shell, string Does, string Lines, Gives Gives, int Limit = 10);

    [Fact]
    public async Task A_login_shells_environment_is_read_whatever_its_startup_files_do_with_no_terminal()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows gives a program the person's whole environment, so no login shell is read there");
            return;
        }
        string[] shells = [.. ((string[])["zsh", "bash", "fish"]).Select(Programs.Command).OfType<string>()];
        Assert.SkipWhen(shells.Length == 0, "No zsh, bash or fish is on the PATH");
        await Cases.EachAsync(shells.SelectMany(Rows), CheckAsync, row => $"{Path.GetFileName(row.Shell)} whose startup file {row.Does}");
    }

    /// <summary>A shell whose words are its own, with the startup files that export AFTER in them.</summary>
    private sealed record Other(string Shell, params (string File, string Lines)[] Startup);

    /// <summary>The environment of shells that read a line otherwise than sh: PowerShell, Nushell and tcsh where they are on
    /// the PATH, and a stand-in for the first two, whose $NAME is a variable of the shell's own, not the environment's.</summary>
    [Fact]
    public async Task A_login_shell_that_reads_names_its_own_way_gives_its_environment_too()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows gives a program the person's whole environment, so no login shell is read there");
            return;
        }
        // What stands outside single quotes is read as those shells do, and a double quote goes, as PowerShell before 7.3 loses one.
        string standIn = StandInProgram.Write(Path.Combine(folder, "own-names"), """
            #!/bin/sh
            export AFTER=1
            while [ "$1" != -c ]; do shift; done
            exec /bin/sh -c "$(printf '%s\n' "$2" | awk -F"'" -v OFS="'" '{ for (i = 1; i <= NF; i += 2) gsub(/[$][A-Za-z_]+/, "", $i); gsub(/"/, ""); print }')"
            """);
        await Cases.EachAsync((Other[])
        [
            new Other(standIn),
            .. new Other[]
            {
                new("pwsh", (".config/powershell/profile.ps1", "Write-Host 'a profile that prints'\n$env:AFTER = '1'\n")),
                new("nu", (".config/nushell/env.nu", "$env.AFTER = '1'\n"), (".config/nushell/config.nu", string.Empty)),
                new("tcsh", (".tcshrc", "setenv BEFORE 1\n"), (".login", "setenv AFTER 1\n")),
            }.Select(o => Programs.Command(o.Shell) is { } found ? o with { Shell = found } : null).OfType<Other>(),
        ], async other =>
        {
            string home = Directory.CreateDirectory(Path.Combine(folder, $"home of {Path.GetFileName(other.Shell)}")).FullName;
            foreach ((string file, string lines) in other.Startup)
            {
                TestFolders.Write(home, file, lines);
            }
            ShellRead read = await ShellEnvironment.OfAsync(other.Shell, TimeSpan.FromSeconds(20 * TestRun.TimeScale), new Dictionary<string, string>
            {
                ["HOME"] = home, ["XDG_CONFIG_HOME"] = Path.Combine(home, ".config"), ["PATH"] = "/usr/bin:/bin",
            });
            Assert.True(read.Variables?.ContainsKey("AFTER") == true && read.Why is null,
                $"What {other.Shell}'s startup files export is not had, so .NET, git and Node.js are not the ones its terminal finds: {read.Why ?? "read, without it"}; {read.Errors}");
        }, other => Path.GetFileName(other.Shell));
    }

    private static IEnumerable<Row> Rows(string shell)
    {
        string kind = Path.GetFileName(shell);
        bool fish = kind == "fish";
        string Where(string asked, string does) => fish ? $"if {asked}\n  {does}\nend" : $"if {asked}; then\n  {does}\nfi";
        string outside = fish ? "not set -q TMUX" : "[ -z \"$TMUX\" ]";
        yield return new Row(shell, "starts tmux in its place", Where(outside, "exec tmux"), Gives.All);
        yield return new Row(shell, "starts tmux in its place by TERM",
            Where(fish ? "not string match -qr 'screen|tmux' \"$TERM\"" : "case \"$TERM\" in screen*|tmux*) false;; *) true;; esac", "exec tmux"), Gives.All);
        yield return new Row(shell, "runs tmux and goes on", "tmux new-session -d", Gives.All);
        yield return new Row(shell, "exports only outside tmux", Where(outside, fish ? "set -gx OUTSIDE 1" : "export OUTSIDE=1"), Gives.All);
        yield return new Row(shell, "asks for a line", "read answer", Gives.All);
        yield return new Row(shell, "leaves a job running", $"sleep 300 &\necho {(fish ? "$last_pid" : "$!")} > ~/job", Gives.All);
        yield return new Row(shell, "ends early", "exit 3", Gives.Before);
        yield return new Row(shell, "runs another shell in its place", "exec sh", kind == "zsh" ? Gives.Profile : Gives.Nothing);
        if (fish)
        {
            yield break;
        }
        yield return new Row(shell, "runs tmux and ends with it", Where(outside, "tmux; exit"), Gives.All);
        yield return new Row(shell, "ends at a line that fails", "set -e\nfalse", kind == "zsh" ? Gives.All : Gives.Before);
        yield return new Row(shell, "goes no further on a dumb terminal", "[ \"$TERM\" = dumb ] && return", Gives.All);
        yield return new Row(shell, "never ends", "sleep 300 & echo $! > ~/job; wait", kind == "zsh" ? Gives.Profile : Gives.Nothing, Limit: 4);
    }

    [UnsupportedOSPlatform("windows")]
    private async Task CheckAsync(Row row)
    {
        string kind = Path.GetFileName(row.Shell);
        string home = Directory.CreateDirectory(Path.Combine(folder, $"{kind}-{Directory.GetDirectories(folder).Length.ToString(CultureInfo.InvariantCulture)}")).FullName;
        string tools = Directory.CreateDirectory(Path.Combine(home, "tools")).FullName;
        string server = Path.Combine(home, "tmux-server");
        // tmux makes its socket's folder under TMUX_TMPDIR, else /tmp, and reaches the server TMUX names where it is set.
        string tmux = Path.Combine(tools, "tmux");
        File.WriteAllText(tmux, $"#!/bin/sh\nif [ -z \"$TMUX\" ] && [ -d \"${{TMUX_TMPDIR:-/tmp}}\" ]; then : > '{server}'; fi\n"
            + "echo 'open terminal failed: not a terminal' >&2\nexit 1\n");
        File.SetUnixFileMode(tmux, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        string Export(string name) => kind == "fish" ? $"set -gx {name} 1\n" : $"export {name}=1\n";
        string startup = Export("BEFORE") + row.Lines + "\n" + Export("AFTER");
        if (kind == "fish")
        {
            TestFolders.Write(home, ".config/fish/config.fish", startup);
        }
        else
        {
            TestFolders.Write(home, kind == "zsh" ? ".zprofile" : ".bash_profile", Export("PROFILE") + (kind == "zsh" ? string.Empty : ". ~/.bashrc\n"));
            TestFolders.Write(home, kind == "zsh" ? ".zshrc" : ".bashrc", startup);
        }
        // As from the Dock, whatever terminal runs the tests: macOS's own bashrc puts Terminal's end over the read's.
        ShellRead read = await ShellEnvironment.OfAsync(row.Shell, TimeSpan.FromSeconds(row.Limit * TestRun.TimeScale), new Dictionary<string, string>
        {
            ["HOME"] = home, ["ZDOTDIR"] = home, ["XDG_CONFIG_HOME"] = Path.Combine(home, ".config"), ["PATH"] = $"{tools}:/usr/bin:/bin", ["TERM_PROGRAM"] = string.Empty,
        });

        IReadOnlyDictionary<string, string> had = read.Variables ?? new Dictionary<string, string>();
        Gives gave = read.Variables is null ? Gives.Nothing : had.ContainsKey("AFTER") ? Gives.All : had.ContainsKey("BEFORE") ? Gives.Before : Gives.Profile;
        Assert.True(gave == row.Gives, $"The read gave {gave}, where {row.Gives} of the startup files' exports can be had: {read.Why ?? "read at the first asking"}; {read.Errors}");
        Assert.True(had.ContainsKey("OUTSIDE") || !row.Lines.Contains("OUTSIDE", StringComparison.Ordinal), "What a startup file exports only outside tmux, as many a PATH, is not had");
        // fish goes on past a startup file that exits, so nothing tells its read from a whole one.
        Assert.True(gave == Gives.All || read.Why is not null || kind == "fish" && gave == Gives.Before, $"The read gave {gave} and says nothing of the rest, so neither the log nor the banner would");
        string[] own = [.. had.Keys.Where(k => k is "TMUX" or "TMUX_TMPDIR" or "STY" or "ZELLIJ" or "TERM" or "PASSENGER_SHELL_ENVIRONMENT")];
        Assert.True(own.Length == 0, $"What was set for the read would reach every program Passenger starts: {string.Join(", ", own)}");
        Assert.False(File.Exists(server), "The tmux the startup file ran started a server, which nothing ends");
        string job = Path.Combine(home, "job");
        if (File.Exists(job))
        {
            int id = int.Parse((await File.ReadAllTextAsync(job, TestContext.Current.CancellationToken)).Trim(), CultureInfo.InvariantCulture);
            Assert.True(await Waiting.UntilAsync(() => !DotnetProcesses.Runs(id), TimeSpan.FromSeconds(10)), $"The job the startup file began (process {id}) still runs once its environment was read");
        }
    }
}
