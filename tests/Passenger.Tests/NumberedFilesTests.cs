using Passenger.Core;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests;

/// <summary>Files opened by Visual Basic's numbers (tests/Debuggees/NumberedFilesApp), by paths written for Windows, in an app changed by its build as a Windows
/// Forms app's is so that it runs off Windows: its numbers and its library's are apart, and every call by one says what Windows says.</summary>
[Collection(Beside.Name)]
[AboutMacOS]
public sealed class NumberedFilesTests
{
    [Fact]
    public async Task An_app_and_its_library_each_open_files_by_numbers_of_their_own_on_every_system()
    {
        string folder = PathNames.Canonical(TestFolders.Create("numbered-files-"));
        string home = Directory.CreateDirectory(Path.Combine(folder, "home")).FullName;
        string drive = OperatingSystem.IsWindows() ? Path.Combine(folder, "drive") : @"C:\Shop";
        ChildResult ran = await ChildProcesses.RunAsync(ChildProcesses.WithVariables(ChildProcesses.DotnetCommand([Debuggees.Program("NumberedFilesApp"), drive]),
            // macOS says where a person's app data is itself, and not by HOME.
            new Dictionary<string, string> { ["HOME"] = home, ["CFFIXED_USER_HOME"] = home, ["XDG_DATA_HOME"] = Path.Combine(home, "data") }), cancel: TestContext.Current.CancellationToken);
        string[] said = [.. ran.Output.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.Length > 0)];
        Assert.True(ran.ExitCode == 0 && said.SequenceEqual(Expected), $"It ended with {ran.ExitCode}, saying\n{ran.Output}{ran.Error}\nwhere it says\n{string.Join('\n', Expected)}");
    }

    /// <summary>What it said on Windows as it was compiled, its calls all going to .NET (11.0, 2026-12-25).</summary>
    private static readonly string[] Expected =
    [
        "numbers: 1 1 2",
        "where: 40 41 Output",
        "open twice: IOException 57",
        "its file by another number: IOException 57",
        "its file by the library: IOException 75",
        "written: first|\"a, b\",7,#TRUE#,1.5|x  y     z|",
        "theirs: theirs|still open|",
        "a number closed: IOException 57",
        "a line: first theirs",
        "values: a, b 7 True True",
        "some letters: x  y|False|     z|True|1",
        "closed by Reset: IOException 57 still open",
        "added: last",
        "records: one 42 36 3 4",
        // .NET locks no record on macOS, and says so.
        OperatingSystem.IsMacOS() ? "locked: PlatformNotSupportedException 5" : "locked: done",
        "a byte: o Binary",
        "the whole of it: first|\"a, b\",7,#TRUE#,1.5|x  y     z|last|",
        "from the folder worked in: first",
        "as a value: done",
        "then: done",
        "no file: FileNotFoundException 53",
        "no folder: DirectoryNotFoundException 76",
        "no name: IOException 57",
        "no such number: IOException 57",
        "numbers after all: 1 done False",
        "opened last: IOException 57 done",
        "closed last: IOException 57",
        "on another thread: 1 IOException 57",
    ];
}
