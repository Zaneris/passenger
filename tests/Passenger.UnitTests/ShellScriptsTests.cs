using System.Text;
using Passenger.Core;

namespace Passenger.UnitTests;

/// <summary>What runs a shell's script, by the shell named for it, its extension and its first line, on a machine that has
/// the programs a row gives it; and commands typed in place as the file a shell runs.</summary>
public sealed class ShellScriptsTests
{
    [Fact]
    public void A_script_is_run_by_the_shell_named_else_what_it_says_itself()
    {
        string[] unix = ["sh", "bash", "zsh", "node", "pwsh", "python3", "env"];
        string[] windows = ["powershell", "bash", "cmd"];
        (string What, string File, string Head, string[] Shell, bool Windows, string[]? Runs)[] rows =
        [
            ("a first line's program with its arguments", "/a b/ö.sh", "#!/bin/bash -e\necho", [], false, ["bash", "-e", "/a b/ö.sh", "1", "two words"]),
            ("a first line ended as Windows ends one", "/a/x", "#!/bin/sh\r\necho", [], false, ["sh", "/a/x", "1", "two words"]),
            ("a program env finds", "/a/x", "#!/usr/bin/env node\n", [], false, ["node", "/a/x", "1", "two words"]),
            ("a program env finds with arguments", "/a/x", "#!/usr/bin/env -S node --watch\n", [], false, ["node", "--watch", "/a/x", "1", "two words"]),
            ("a variable only env sets", "/a/x", "#!/usr/bin/env A=1 node\n", [], false, ["env", "A=1", "node", "/a/x", "1", "two words"]),
            ("no first line but an extension", "/a/x.zsh", "echo", [], false, ["zsh", "/a/x.zsh", "1", "two words"]),
            ("nothing said", "/a/x", "echo", [], false, ["sh", "/a/x", "1", "two words"]),
            ("a program itself", "/a/x", "\u007fELF\0", [], false, ["/a/x", "1", "two words"]),
            ("the shell named over the first line", "/a/x", "#!/bin/sh\n", ["zsh", "-f"], false, ["zsh", "-f", "/a/x", "1", "two words"]),
            ("PowerShell", "/a/x.ps1", "", [], false, ["pwsh", "-NoLogo", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", "/a/x.ps1", "1", "two words"]),
            ("a batch file off Windows", "/a/x.cmd", "echo", [], false, null),
            ("a shell not here", "/a/x", "echo", ["fish"], false, null),
            ("a batch file", @"C:\a b\x.bat", "echo", [], true, [@"C:\a b\x.bat", "1", "two words"]),
            ("a batch file with cmd named", @"C:\x.cmd", "echo", ["cmd"], true, [@"C:\x.cmd", "1", "two words"]),
            ("another file with cmd named", @"C:\x.sh", "echo", ["cmd"], true, null),
            ("Windows' own PowerShell without the newer", @"C:\x.ps1", "", [], true, ["powershell", "-NoLogo", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", @"C:\x.ps1", "1", "two words"]),
            ("a first line on Windows", @"C:\x.sh", "#!/bin/bash\n", [], true, ["bash", @"C:\x.sh", "1", "two words"]),
            ("nothing said on Windows", @"C:\x.txt", "echo", [], true, null),
        ];
        Cases.Each(rows, row =>
        {
            string[] here = row.Windows ? windows : unix;
            (IReadOnlyList<string>? words, ShellMissing? missing) = ShellScripts.StartOf(row.File, row.Head, row.Shell, ["1", "two words"], row.Windows,
                named => named[(named.LastIndexOf('/') + 1)..] is var name && here.Contains(name) ? name : null);
            Assert.Equal(row.Runs, words);
            Assert.True(words is null == missing is not null, "A script that cannot start says nothing of why, or one that can is refused");
        }, row => row.What);
    }

    [Fact]
    public void Commands_typed_in_place_are_a_file_their_shell_reads_whole()
    {
        (string extension, byte[] bytes) = ShellScripts.FileOf("echo ö\r\nfalse\n\n", ShellKind.Posix);
        Assert.Equal((".sh", "echo ö\nfalse\n"), (extension, Encoding.UTF8.GetString(bytes)));
        (extension, bytes) = ShellScripts.FileOf("echo ö\nver", ShellKind.Cmd);
        Assert.True(extension == ".cmd" && Encoding.UTF8.GetString(bytes) is var batch && batch.EndsWith("\r\necho ö\r\nver\r\n", StringComparison.Ordinal) && !batch.Replace("\r\n", string.Empty, StringComparison.Ordinal).Contains('\n'),
            "cmd is given lines it does not end as its own");
        (extension, bytes) = ShellScripts.FileOf("Write-Output ö", ShellKind.PowerShell);
        Assert.True(extension == ".ps1" && bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble), "Windows PowerShell reads a script with no mark as the system's code page, so an ö in it is lost");
    }
}
