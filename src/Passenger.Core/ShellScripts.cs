using System.Text;

namespace Passenger.Core;

/// <summary>What keeps a script from starting (<see cref="ShellScripts.StartOf"/>): what runs it, <paramref name="Program"/>,
/// is not on this machine; with none named, nothing says what runs a file of its kind here, or, <paramref name="BatchAlone"/>,
/// the shell named for it is Windows' cmd, which runs a .cmd or .bat file alone.</summary>
public sealed record ShellMissing(string? Program, bool BatchAlone = false);

/// <summary>How a shell's script starts on this machine: what runs it is the shell named for it, else what its extension says
/// where that alone does (.ps1 PowerShell, .cmd and .bat Windows' cmd), else the program its first line names (#!), whether
/// or not the file may be run itself, else the shell its extension names, else sh. The script is always a file, handed to
/// that program by its path with its arguments word for word, so nothing typed is put together into a command line; commands
/// typed in place are written to one first (<see cref="FileOf"/>).</summary>
public static class ShellScripts
{
    /// <summary>The shell commands typed in place run in where none is named: on macOS and Linux sh, which every machine has
    /// and reads them alike whoever's login shell is another; on Windows PowerShell, which the Terminal opens too.</summary>
    public static string DefaultShell => OperatingSystem.IsWindows() ? PowerShell : "/bin/sh";

    /// <summary>Windows' PowerShell: PowerShell 7 where it is on the PATH, else the one every Windows has.</summary>
    public static string PowerShell => Programs.OnPath("pwsh.exe") ?? Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");

    /// <summary>A script's start: the program and its arguments, or what is missing. <paramref name="shell"/> is the shell named
    /// for it with arguments of its own, empty for none; <paramref name="head"/> how the script begins, its first line in it.</summary>
    /// <param name="find">A program by its name or path as this machine has it, or null.</param>
    public static (IReadOnlyList<string>? Words, ShellMissing? Missing) StartOf(string file, string head, IReadOnlyList<string> shell, IReadOnlyList<string> arguments, bool windows,
        Func<string, string?> find)
    {
        string extension = Path.GetExtension(file).ToLowerInvariant();
        bool batch = extension is ".cmd" or ".bat";
        if (shell.Count > 0)
        {
            return ShellKinds.Of(shell[0]) != ShellKind.Cmd ? Through(shell) : batch ? Batch() : (null, new ShellMissing(null, BatchAlone: true));
        }
        if (batch)
        {
            return Batch();
        }
        if (extension == ".ps1")
        {
            return Through([windows && find("pwsh") is null ? "powershell" : "pwsh"]);
        }
        if (Named(head) is { } named)
        {
            return Through(named);
        }
        if (head.Contains('\0', StringComparison.Ordinal))
        {
            // No text: a program itself, started as one.
            return ([file, .. arguments], null);
        }
        return extension switch
        {
            ".zsh" or ".bash" or ".fish" or ".csh" or ".nu" => Through([extension[1..]]),
            ".sh" => Through(["sh"]),
            _ => windows ? (null, new ShellMissing(null)) : Through(["sh"]),
        };

        // Windows starts a batch file through its own cmd.exe, as every start of one goes (ChildProcesses).
        (IReadOnlyList<string>?, ShellMissing?) Batch() => windows ? ([file, .. arguments], null) : (null, new ShellMissing("cmd.exe"));

        (IReadOnlyList<string>?, ShellMissing?) Through(IReadOnlyList<string> words)
        {
            if (find(words[0]) is not { } program)
            {
                return (null, new ShellMissing(words[0]));
            }
            // PowerShell reads none of the person's profile, as no shell given a script does, and runs one no policy has signed.
            string[] own = ShellKinds.Of(program) == ShellKind.PowerShell ? ["-NoLogo", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File"] : [];
            return ([program, .. words.Skip(1), .. own, file, .. arguments], null);
        }
    }

    /// <summary>The program a script's first line names and the arguments it gives it ("#!/usr/bin/env -S node --watch"), or
    /// null where it names none. Through env the program is env's own argument, found by <paramref name="head"/>'s reader as
    /// env finds it, so a machine without env runs it too.</summary>
    public static IReadOnlyList<string>? Named(string head)
    {
        string line = head.TrimStart('﻿').Split('\n')[0];
        if (!line.StartsWith("#!", StringComparison.Ordinal))
        {
            return null;
        }
        string[] words = line[2..].Split([' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return null;
        }
        if (words[0][(words[0].LastIndexOf('/') + 1)..] != "env")
        {
            return words;
        }
        string[] given = [.. words.Skip(1).SkipWhile(w => w is "-S" or "--split-string")];
        // One that has env set or unset variables needs env itself.
        return given.Length == 0 || given[0].StartsWith('-') || given[0].Contains('=', StringComparison.Ordinal) ? words : given;
    }

    /// <summary>A program a script or a person names, as this machine has it: a path where it leads to one, else its name as a
    /// terminal finds it, since a first line's /bin/bash is /usr/local/bin/bash elsewhere; on Windows sh and bash those of the
    /// Git for Windows on the PATH first, as System32's bash is WSL's, which reads no Windows path.</summary>
    public static string? Find(string named)
    {
        if (named.IndexOfAny(['/', '\\']) >= 0 && FileLinks.LeadsToFile(named))
        {
            return named;
        }
        string name = named[(named.LastIndexOfAny(['/', '\\']) + 1)..];
        if (OperatingSystem.IsWindows() && ShellKinds.Of(name) is ShellKind.Bash or ShellKind.Posix && Programs.Command("git") is { } git)
        {
            // git.exe stands in cmd\, bin\ or mingw64\bin\ under Git's folder, whose bin\ holds its shells.
            foreach (string folder in FoldersUp.From(Path.GetDirectoryName(git)!).Take(3))
            {
                if (Programs.CommandIn([Path.Combine(folder, "bin")], name) is { } own)
                {
                    return own;
                }
            }
        }
        return Programs.Command(name) is { } found && !(OperatingSystem.IsWindows() && ShellKinds.Of(name) == ShellKind.Bash && PathNames.IsUnder(found, Environment.SystemDirectory)) ? found : null;
    }

    /// <summary>Commands typed in place as the file a shell runs, the extension it takes and its bytes: PowerShell's ending as
    /// its last command did, which a script's end otherwise hides, and marked as UTF-8, as Windows' own reads it so only then;
    /// cmd's read as UTF-8 and not repeated as they run; any other's as typed.</summary>
    public static (string Extension, byte[] Bytes) FileOf(string commands, ShellKind shell)
    {
        string typed = commands.ReplaceLineEndings("\n").TrimEnd('\n') + "\n";
        return shell switch
        {
            ShellKind.PowerShell => (".ps1", [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(typed + "if ($?) { exit 0 } elseif ($LASTEXITCODE) { exit $LASTEXITCODE } else { exit 1 }\n")]),
            ShellKind.Cmd => (".cmd", Encoding.UTF8.GetBytes(("@echo off\n@chcp 65001 >nul\n" + typed).ReplaceLineEndings("\r\n"))),
            _ => (".sh", Encoding.UTF8.GetBytes(typed)),
        };
    }
}
