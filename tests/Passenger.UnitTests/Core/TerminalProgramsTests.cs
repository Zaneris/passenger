using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>What a terminal's programs are called, and which of them are only a shell waiting for a command.</summary>
public sealed class TerminalProgramsTests
{
    [Fact]
    public void A_program_is_named_as_it_was_started_and_a_shell_given_nothing_to_run_waits_at_its_prompt() => Cases.Each(
    [
        (new[] { "vim", "notes.txt" }, "vim", false),
        (["/usr/bin/python3", "train.py"], "python3", false),
        ([@"C:\Windows\System32\cmd.exe"], "cmd", true),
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
