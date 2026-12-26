using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>What a terminal's programs are called, and which of them are only a shell waiting for a command.</summary>
public sealed class TerminalProgramsTests
{
    [Fact]
    public void A_line_typed_at_a_shell_is_called_by_its_program_and_the_plain_words_after_it()
    {
        foreach ((string line, string? called) in (ReadOnlySpan<(string, string?)>)
        [
            ("vim notes.txt", "vim"), ("npm run dev", "npm run dev"), ("npm run dev -- --port 3000", "npm run dev"), ("/usr/bin/vim", "vim"), ("NODE_ENV=test PORT=1 npm test", "npm test"),
            ("dotnet watch --project Shop", "dotnet watch"), ("mysql -u root -psecret", "mysql"), ("git commit -m \"a b\"", "git commit"), ("./serve.sh", "serve.sh"), ("ssh pat@host", "ssh"),
            ("cat log | less", "cat log"), ("", null), ("A=1", null), ("one two three four", "one two three"),
        ])
        {
            Assert.Equal((line, called), (line, TerminalPrograms.CommandOf(line)));
        }
    }

    [Fact]
    public void A_program_is_named_as_it_was_started_and_a_shell_given_nothing_to_run_waits_at_its_prompt() => Cases.Each(
    [
        (new[] { "vim", "notes.txt" }, "vim", false),
        (["/usr/bin/python3", "train.py"], "python3", false),
        ([@"C:\Windows\System32\cmd.exe"], "cmd", true),
        ([@"C:\Windows\System32\PING.EXE", "-n", "600"], "ping", false),
        ([@"C:\Windows\System32\CMD.EXE"], "cmd", true),
        ([@"C:\Program Files\R\bin\R.exe"], "R", false),
        ([@"C:\Tools\WinMerge.exe"], "WinMerge", false),
        (["/opt/bin/MAKE"], "MAKE", false),
        (["-zsh"], "zsh", true),
        (["/bin/bash", "-l", "-i"], "bash", true),
        (["bash", "./build.sh"], "bash", false),
        (["sh", "-c", "sleep 100"], "sh", false),
        (["nano"], "nano", false),
        ([], null, false),
    ], row =>
    {
        (string[] arguments, string? name, bool waits) = row;
        Assert.True(TerminalPrograms.NameOf(arguments) == name, $"[{string.Join(' ', arguments)}] is called {TerminalPrograms.NameOf(arguments)}, not {name}");
        Assert.True(TerminalPrograms.IsShellAtPrompt(arguments) == waits, $"[{string.Join(' ', arguments)}] is {(waits ? "not " : string.Empty)}taken for a shell at its prompt");
    });
}
