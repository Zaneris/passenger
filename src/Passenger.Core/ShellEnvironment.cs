using System.Diagnostics;

namespace Passenger.Core;

/// <summary>The login shell's environment, read once at startup: an app opened from the Finder gets launchd's bare PATH
/// and no DOTNET_ROOT, so dotnet, git and what they run would not be the ones a terminal finds. What the shell sets goes
/// into this process's environment, which every program it starts inherits.</summary>
public static class ShellEnvironment
{
    /// <summary>The longest a slow shell profile holds up the programs started, counted from the read's start, so it is
    /// waited out once; past it, the environment stays as given.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    /// <summary>The variable naming the file the shell writes its environment to.</summary>
    [IdentifierHome]
    private const string Written = "PASSENGER_SHELL_ENVIRONMENT";

    /// <summary>What profiles look for to know their environment is being read with no terminal, and skip what needs one
    /// (an rc's <c>exec tmux</c>, oh-my-zsh's tmux autostart, a prompt's set-up): VSCODE_RESOLVING_ENVIRONMENT and
    /// INTELLIJ_ENVIRONMENT_READER, each set to 1 for the read alone.</summary>
    private static readonly string[] Reading = ["VSCODE_RESOLVING_ENVIRONMENT", "INTELLIJ_ENVIRONMENT_READER"];

    /// <summary>What a shell sets for itself, never for the programs an IDE starts, and what the read sets for it.</summary>
    private static readonly HashSet<string> Own = ["_", "SHLVL", "PWD", "OLDPWD", "TERM", "TERM_PROGRAM", "TERM_PROGRAM_VERSION", "TERM_SESSION_ID", "PS1", "PS2", Written, .. Reading];

    /// <summary>The most of the shell's error output a failed read's log line quotes, from its end.</summary>
    private const int QuotedErrors = 2048;

    /// <summary>Set once the read has ended, however it ended; null while nothing reads it.</summary>
    private static ManualResetEventSlim? readEnded;

    private static long began;

    /// <summary>Starts reading it, unless the IDE was started from a terminal (whose environment is the shell's already);
    /// on Windows, where there is no login shell, the PATH takes in what the person's own Path has that it lacks
    /// (<see cref="Programs.TakeInPersonsPath"/>), for every program the IDE starts.</summary>
    public static void Load()
    {
        if (OperatingSystem.IsWindows())
        {
            Programs.TakeInPersonsPath();
            return;
        }
        if (Environment.GetEnvironmentVariable("TERM") is not null || readEnded is not null)
        {
            return;
        }
        began = Stopwatch.GetTimestamp();
        ManualResetEventSlim reading = readEnded = new();
        // Not held: what needs the environment waits on its gate.
        UnawaitedWork.Observe(BackgroundWork.Unheld(() => ReadAsync(reading)));
    }

    /// <summary>Waits for the shell's environment, if it is being read, before a program is looked for or started: until the
    /// limit from the read's start at most, so a profile that never finishes costs one wait, once.</summary>
    public static void Ready()
    {
        if (readEnded is { IsSet: false } reading)
        {
            TimeSpan left = Limit - Stopwatch.GetElapsedTime(began);
            reading.Wait(left > TimeSpan.Zero ? left : TimeSpan.Zero);
        }
    }

    /// <summary>The person's login shell on macOS and Linux, which this environment is read from and the terminal runs.</summary>
    public static string LoginShell() => LoginShell(Environment.GetEnvironmentVariable("SHELL"), Programs.Runs, OperatingSystem.IsMacOS());

    /// <summary>The login shell where SHELL is <paramref name="named"/> and <paramref name="exists"/> says which files are
    /// there: SHELL where it names a file, else zsh on macOS, else bash where it is installed, else sh.</summary>
    internal static string LoginShell(string? named, Func<string, bool> exists, bool macOS) =>
        named is { Length: > 0 } && exists(named) ? named
            : macOS ? "/bin/zsh"
            : exists("/bin/bash") ? "/bin/bash" : "/bin/sh";

    /// <summary>Whether the login shell's environment could not be read, or perhaps only in part: what is not found may stand
    /// where its startup files name it. Set by the read, or by a test.</summary>
    public static bool Unread { get; set; }

    private static async Task ReadAsync(ManualResetEventSlim reading)
    {
        try
        {
            string shell = LoginShell();
            ShellRead read = await OfAsync(shell, Limit - Margin);
            foreach ((string name, string value) in read.Variables ?? new Dictionary<string, string>())
            {
                Environment.SetEnvironmentVariable(name, value);
            }
            if (read.Variables is not null)
            {
                NoDisplay.Again();
            }
            if (read.Why is { } why)
            {
                Unread = true;
                Log(shell, read.Variables is not null, why, read.Errors);
            }
        }
        finally
        {
            reading.Set();
        }
    }

    /// <summary>How long before the limit a read is ended, so what it gave is in place once those waiting go on.</summary>
    private static readonly TimeSpan Margin = TimeSpan.FromMilliseconds(500);

    /// <summary>A shell's environment as a terminal window's has it; or, where asking for that gives none (an rc that ends
    /// early, or starts tmux in the shell's place) or has not by half the <paramref name="limit"/>, as its startup files
    /// make it in a tmux, and why. <paramref name="given"/> goes over this process's environment for the shell.</summary>
    public static async Task<ShellRead> OfAsync(string shell, TimeSpan limit, IReadOnlyDictionary<string, string>? given = null)
    {
        long asked = Stopwatch.GetTimestamp();
        (IReadOnlyList<string> flags, string script) = AsLogin(shell);
        Task<ShellRead> window = AskAsync(shell, flags, script, inTmux: false, limit, given);
        if (await Task.WhenAny(window, Task.Delay(limit / 2)) == window && (await window).Variables is not null)
        {
            return await window;
        }
        (flags, script) = ToItsEnd(shell);
        ShellRead tmux = await AskAsync(shell, flags, script, inTmux: true, limit - Stopwatch.GetElapsedTime(asked), given);
        ShellRead read = await window;
        return read.Variables is not null ? read : read with { Variables = tmux.Variables };
    }

    /// <summary>What a shell asked is told of its terminal, over <paramref name="file"/>, which is no folder: a tmux it runs
    /// can make no socket under it, so it starts no server and reaches none of the person's. Within a multiplexer by its own
    /// variable only when asked again, as an rc may set the PATH only outside one.</summary>
    private static Dictionary<string, string> Terminal(string file, bool inTmux) => inTmux
        ? new() { ["TMUX_TMPDIR"] = file, ["TERM"] = "screen", ["TMUX"] = $"{file}/none,0,0", ["STY"] = "0.none", ["ZELLIJ"] = "0" }
        : new() { ["TMUX_TMPDIR"] = file, ["TERM"] = "xterm-256color" };

    /// <summary>What a shell is asked to run, one line every shell reads alike: sh on a script in single quotes, whose $ no
    /// shell takes for a variable of its own (PowerShell and Nushell have theirs apart from the environment's), and with no
    /// double quote in it, which PowerShell before 7.3 loses. The file's name is taken whole, spaces and all.</summary>
    private const string Write = "/bin/sh -c 'set -f; IFS=; /usr/bin/env -0 >$" + Written + "'";

    /// <summary>How a shell is asked for what a terminal window's has. csh is a login shell only where that is all it is
    /// told, so it is given the files one reads after its own.</summary>
    private static (IReadOnlyList<string> Flags, string Script) AsLogin(string shell) => ShellKinds.Of(shell) == ShellKind.Csh
        ? (["-i"], "if (-r /etc/csh.login) source /etc/csh.login; if (-r ~/.login) source ~/.login; " + Write)
        : (["-l", "-i"], Write);

    /// <summary>How a shell is asked again: its environment written as it ends too, so startup files that end it give what
    /// they exported before. The hook stands before they are read, so bash is given its profile by the script and zsh its
    /// .zshrc, with no prompt; bash with no job control, which would put what they run out of reach of its end.</summary>
    private static (IReadOnlyList<string> Flags, string Script) ToItsEnd(string shell)
    {
        const string Function = "passenger_environment() { " + Write + "; }; ";
        return ShellKinds.Of(shell) switch
        {
            ShellKind.Zsh => (["-l"], Function + "passenger_environment; zshexit_functions+=(passenger_environment); "
                + "[ -r \"${ZDOTDIR:-$HOME}/.zshrc\" ] && . \"${ZDOTDIR:-$HOME}/.zshrc\"; passenger_environment"),
            ShellKind.Bash => (["--norc", "-i"], "set +m; " + Function + "trap passenger_environment EXIT; [ -r /etc/profile ] && . /etc/profile; "
                + "for profile in ~/.bash_profile ~/.bash_login ~/.profile; do if [ -r \"$profile\" ]; then . \"$profile\"; break; fi; done; passenger_environment"),
            _ => AsLogin(shell),
        };
    }

    /// <summary>A shell run with <paramref name="flags"/> on a script that writes its environment to a file, so no job its
    /// startup files leave holds a pipe; what it wrote counts however it ended, whole as its last byte is a NUL. What it
    /// left running goes with it, but a daemon in a session of its own, which its environment may name (ssh-agent).</summary>
    private static async Task<ShellRead> AskAsync(string shell, IReadOnlyList<string> flags, string script, bool inTmux, TimeSpan limit, IReadOnlyDictionary<string, string>? given)
    {
        string? file = null;
        string? errors = null;
        int? process = null;
        string why;
        try
        {
            file = Path.GetTempFileName();
            errors = Path.GetTempFileName();
            ProcessStartInfo start = ChildProcesses.Command("/bin/sh",
                ["-c", "errors=$1; shift; exec \"$@\" >/dev/null 2>\"$errors\"", "sh", errors, shell, .. flags, "-c", script]);
            start.Environment[Written] = file;
            Dictionary<string, string> terminal = Terminal(file, inTmux);
            foreach ((string name, string value) in (given ?? new Dictionary<string, string>()).Concat(terminal).Concat(Reading.Select(marker => KeyValuePair.Create(marker, "1"))))
            {
                start.Environment[name] = value;
            }
            using CancellationTokenSource ending = new(limit > TimeSpan.Zero ? limit : TimeSpan.Zero);
            try
            {
                ChildRead<bool> ended = await ChildProcesses.RunAsync(start, _ => Task.FromResult(true), cancel: ending.Token, started: p => process = p.Id);
                why = ended.ExitCode == 0 ? "it ended without giving it" : $"it ended with {ExitCodes.Said(ended.ExitCode)}";
            }
            catch (OperationCanceledException)
            {
                why = $"it had not ended after {Durations.Said(limit)}";
            }
            IReadOnlyDictionary<string, string>? variables = Variables(await File.ReadAllTextAsync(file), terminal);
            return new ShellRead(variables, variables is null ? why : null, Said(errors));
        }
        catch (Exception error) when (error is UnauthorizedAccessException || ChildFailures.Of(error))
        {
            return new ShellRead(null, error.Message, string.Empty);
        }
        finally
        {
            if (process is { } left)
            {
                ChildProcesses.KillLeft(left);
            }
            foreach (string written in ((string?[])[file, errors]).OfType<string>())
            {
                try
                {
                    File.Delete(written);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    // The system's temporary folder is cleared in time.
                }
            }
        }
    }

    /// <summary>The variables a shell wrote, each ending in a NUL, without its own (<see cref="Own"/>) and those still as
    /// they were <paramref name="given"/> for the read; null where it wrote none, or was stopped as it wrote.</summary>
    private static IReadOnlyDictionary<string, string>? Variables(string written, Dictionary<string, string> given)
    {
        if (!written.EndsWith('\0'))
        {
            return null;
        }
        Dictionary<string, string> variables = new(StringComparer.Ordinal);
        foreach (string pair in written.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            int equals = pair.IndexOf('=', StringComparison.Ordinal);
            if (equals > 0 && !Own.Contains(pair[..equals]) && given.GetValueOrDefault(pair[..equals]) != pair[(equals + 1)..])
            {
                variables[pair[..equals]] = pair[(equals + 1)..];
            }
        }
        return variables;
    }

    /// <summary>The log's word on a read that did not give what the shell's prompt has: the shell, why, the PATH programs are
    /// then looked for on, read <paramref name="inPart"/> or as given, and the end of what the shell wrote to its errors on
    /// one line after ": ", each of its lines masked first, since a profile may print its exports (traced, or echoed).</summary>
    private static void Log(string shell, bool inPart, string why, string errors)
    {
        string path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        PassengerLog.WriteMasked(mask =>
        {
            string line = string.Join(' ', mask(errors).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
            return $"The login shell's environment was {(inPart ? "read only once asked again, perhaps in part" : "not read")}, so programs are looked for on "
                + $"the PATH {(inPart ? "they give" : "Passenger was given")} ({path}): {shell} {string.Join(' ', AsLogin(shell).Flags)}: {why}{(line.Length == 0 ? string.Empty : $": {line}")}";
        });
    }

    /// <summary>The end of what the shell wrote to its errors, as it wrote it, from a line's start (a line cut short could
    /// not be told a secret's); nothing when it wrote none.</summary>
    private static string Said(string errors)
    {
        try
        {
            using FileStream read = new(errors, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            bool cut = read.Length > QuotedErrors;
            read.Seek(Math.Max(0, read.Length - QuotedErrors), SeekOrigin.Begin);
            using StreamReader text = new(read);
            string said = text.ReadToEnd();
            int first = said.IndexOf('\n', StringComparison.Ordinal);
            return !cut ? said : first < 0 ? string.Empty : said[(first + 1)..];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }
}

/// <summary>What a login shell asked for its environment gave (<see cref="ShellEnvironment.OfAsync"/>): the variables its
/// startup files leave a program, null for none; why they are not the ones its prompt has, null where they are; and the end
/// of what the shell wrote to its errors.</summary>
public sealed record ShellRead(IReadOnlyDictionary<string, string>? Variables, string? Why, string Errors);
