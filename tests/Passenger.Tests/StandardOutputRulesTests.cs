namespace Passenger.Tests;

/// <summary>A process of Passenger's whose standard output is a protocol's (the project host, a previewer, --mcp and an
/// agent's relay, the debug adapter, the container tools, git's askpass and gpg) keeps it through Core's
/// StandardOutput.Take, so nothing else it loads or starts writes there.</summary>
[Collection(Beside.Name)]
[SameOnEverySystem]
public sealed class StandardOutputRulesTests
{
    /// <summary>The standard output is opened, or the console's writer of it handed on, in src's C# only in Core's
    /// StandardOutput.cs. Read from the code as written, comments passed over.</summary>
    [Fact]
    public void A_protocols_standard_output_is_kept_only_through_StandardOutput_Take()
    {
        List<string> found = SourceFiles.Lines(@"\bConsole\.(?:OpenStandardOutput|Out)\b", homes: ["src/Passenger.Core/StandardOutput.cs"]);
        Assert.True(found.Count == 0, "A protocol written on a standard output opened as it stands is written where whatever else the process loads or starts "
            + "writes too (a program started that inherits it, a library, the C library), and the peer reading it ends on a line it cannot read: "
            + $"keep it through StandardOutput.Take, which gives the rest to the process's log:\n{string.Join('\n', found)}");
    }
}
