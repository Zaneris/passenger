using Passenger.Core;

namespace Passenger.Tests.Forms;

/// <summary>Visual Basic's files in a Windows Forms app off Windows (tests/FormsApp's Computers), by paths written for Windows.</summary>
[Collection(Beside.Name)]
public sealed class FormsComputerTests
{
    /// <summary>My.Computer.FileSystem finds, makes and moves the same files as FileIO.FileSystem, and a file is opened by its number.</summary>
    [Fact]
    public async Task My_Computers_files_are_those_of_Visual_Basics_own_calls()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "This would write on the machine's own drive");
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false, home: PathNames.Canonical(TestFolders.Create("forms-computer-")), ["computer"]))!;
        List<string> said = [];
        await app.SaysAsync("computer end", said);
        string[] differ = [.. said.Where(line => line.StartsWith("computer: ", StringComparison.Ordinal))];
        Assert.True(differ.Length == 0, string.Join('\n', differ));
        Assert.Equal(0, await app.EndsAsync());
    }
}
