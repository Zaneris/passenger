using Passenger.Terminal;

namespace Passenger.UnitTests.Terminal;

/// <summary>Each shell Passenger marks the commands of is given a mark of its own for its prompts, which nothing elsewhere
/// writes: zsh in its environment, which Passenger's .zshenv prints from, bash, fish, PowerShell and cmd in what marks their
/// prompts; a shell Passenger marks nothing of is given none.</summary>
public class ShellMarksTests
{
    [Fact]
    public void Each_shell_Passenger_marks_writes_its_own_mark_on_its_prompts() => Cases.Each<(string Shell, bool Marked)>(
    [
        ("/bin/zsh", !OperatingSystem.IsWindows()), ("/bin/bash", true), ("/usr/bin/fish", true), ("pwsh", true), ("cmd.exe", true), ("/bin/sh", false),
    ], row =>
    {
        string own = ShellMarks.NewOwn();
        Dictionary<string, string> environment = [];
        (_, string[] arguments) = ShellMarks.Give(row.Shell, [], environment, new Dictionary<string, string>(), "/zsh-startup", own);
        string given = string.Join('\n', arguments.Concat(environment.Values));
        bool marked = row.Shell == "/bin/zsh"
            ? environment.GetValueOrDefault(ShellMarks.OwnVariable) == own && FirstOnPath.ZshEnv.Contains("aid=$__passenger_own", StringComparison.Ordinal)
            : given.Contains($"133;A;aid={own}", StringComparison.Ordinal);
        Assert.True(marked == row.Marked, row.Marked
            ? $"{row.Shell}'s prompts carry no mark of its own, so a path printed after ssh there stays no link once it is back:\n{given}"
            : $"{row.Shell}, which Passenger marks nothing of, was given a mark:\n{given}");
    }, row => row.Shell);
}
