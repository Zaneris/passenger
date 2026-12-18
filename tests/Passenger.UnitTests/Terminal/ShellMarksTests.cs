using Passenger.Terminal;

namespace Passenger.UnitTests.Terminal;

/// <summary>Each shell Passenger marks the commands of is given a mark of its own for its prompts, which nothing elsewhere
/// writes: zsh in its environment, which Passenger's .zshenv takes out before the person's own runs and prints from, bash,
/// fish, PowerShell and cmd in what marks their prompts; a shell Passenger marks nothing of is given none. bash's
/// PROMPT_COMMAND reads what it runs first with a default, as a startup file under set -u may put its own before it (#3258).</summary>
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
        if (row.Shell == "/bin/bash")
        {
            // The folder first on the PATH given after the marks, as a terminal gives both (off Windows): each read in PROMPT_COMMAND with a default.
            new FirstOnPath("/first", "FIRST", "/first", "/zsh-startup").Give(row.Shell, environment, new Dictionary<string, string>());
            string[] variables = [.. new[] { FirstOnPath.AgainVariable, ShellMarks.BashVariable }.Where(environment.ContainsKey)];
            string[] read = [.. variables.Select(v => $"eval \"${{{v}-}}\"")];
            Assert.True(environment["PROMPT_COMMAND"] == string.Join(';', read) && variables.Zip(read).All(v => environment[v.First].Contains($"#'{v.Second}'", StringComparison.Ordinal)),
                $"bash's PROMPT_COMMAND reads a variable it unsets with no default, so under set -u, where a startup file puts its own first, every prompt says it is unbound, "
                + $"or what each runs takes out other words than it was put in by:\n{environment["PROMPT_COMMAND"]}");
        }
        if (row.Shell == "/bin/zsh")
        {
            int taken = FirstOnPath.ZshEnv.IndexOf($"unset {ShellMarks.OwnVariable}", StringComparison.Ordinal);
            Assert.True(taken >= 0 && taken < FirstOnPath.ZshEnv.IndexOf("/.zshenv\"", StringComparison.Ordinal),
                $"zsh's own mark is still in the environment as the person's .zshenv runs, so a program it starts is given it:\n{FirstOnPath.ZshEnv}");
        }
    }, row => row.Shell);
}
