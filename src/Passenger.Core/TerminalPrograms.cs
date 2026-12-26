namespace Passenger.Core;

/// <summary>The programs that end with a terminal as it closes, by the names a person knows them by: the one in front of its
/// shell, those it holds stopped (vim after Ctrl+Z), and on Windows, whose consoles have neither, each it started. A shell
/// waiting at its prompt is none, one started inside another either, nor what a shell runs in the background, as a prompt's
/// own helpers do.</summary>
public static class TerminalPrograms
{
    /// <summary>The console's own programs, which Windows starts beside what runs in one.</summary>
    private static readonly string[] Consoles = ["conhost", "OpenConsole"];

    /// <summary>The names of the programs a terminal's shell runs now, each once; none for one gone.</summary>
    public static IReadOnlyList<string> Of(int shell)
    {
        List<string> names = [];
        Add(shell, names, depth: 0);
        return names;
    }

    private static void Add(int shell, List<string> names, int depth)
    {
        foreach (int program in DotnetProcesses.InTerminalOf(shell))
        {
            // Another user's (sudo's) keeps its arguments to itself on macOS, never its program.
            IReadOnlyList<string> arguments = DotnetProcesses.ArgumentsOf(program) is { Count: > 0 } said ? said
                : !OperatingSystem.IsWindows() && Libc.ExecutableOf(program) is { } executable ? [executable] : [];
            if (NameOf(arguments) is not { } name || Consoles.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }
            if (IsShellAtPrompt(arguments))
            {
                // A shell in a shell runs what is in front of it, a few deep.
                if (depth < 4)
                {
                    Add(program, names, depth + 1);
                }
            }
            else if (!names.Contains(name))
            {
                names.Add(name);
            }
        }
    }

    /// <summary>What a line typed at a shell runs, as a person would say it: its program and up to two plain words after it, what
    /// tells one run of it from another ("npm run dev", "dotnet watch", "vim"), never an option, a path or a value; null for a
    /// line that names none.</summary>
    public static string? CommandOf(string line)
    {
        string[] words = [.. line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).SkipWhile(IsAssignment)];
        if (words.Length == 0 || NameOf([words[0].Trim('"', '\'')]) is not { } program)
        {
            return null;
        }
        return string.Join(' ', [program, .. words.Skip(1).TakeWhile(IsPlain).Take(2)]);

        static bool IsAssignment(string word) => word.IndexOf('=') is > 0 and int at && word.AsSpan(0, at).IndexOfAnyExcept(NameLetters) < 0;

        static bool IsPlain(string word) => char.IsAsciiLetter(word[0]) && word.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or ':');
    }

    /// <summary>The characters of a variable's name set before a command.</summary>
    private const string NameLetters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_";

    /// <summary>A program's name as it was started: without its folder, a login shell's '-' and Windows' .exe, one whose file
    /// Windows names in capitals alone (PING.EXE) in small letters, as it is typed; null for one that says none.</summary>
    internal static string? NameOf(IReadOnlyList<string> arguments)
    {
        if (arguments.Count == 0)
        {
            return null;
        }
        string name = arguments[0][(arguments[0].LastIndexOfAny(['/', '\\']) + 1)..].TrimStart('-');
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^".exe".Length];
            // One letter is a name of its own: R's program is R.exe.
            name = name.Length > 1 && !name.Any(char.IsLower) ? name.ToLowerInvariant() : name;
        }
        return name.Length > 0 ? name : null;
    }

    /// <summary>Whether a program is a shell given nothing to run, which reads what is typed: one given a script or a command
    /// is that script running.</summary>
    internal static bool IsShellAtPrompt(IReadOnlyList<string> arguments) =>
        NameOf(arguments) is { } name && (ShellKinds.Of(name) != ShellKind.Posix || name is "sh" or "dash" or "ksh") && arguments.Skip(1).All(a => a.StartsWith('-'));
}
