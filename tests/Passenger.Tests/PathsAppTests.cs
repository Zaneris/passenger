using Passenger.Core;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests;

/// <summary>A program that writes its paths as one made for Windows does (tests/Debuggees/PathsConsoleApp), changed by its build as a
/// Windows Forms app's is so that it runs off Windows: it finds and makes the same files, and says the same of them, on every
/// system, and what it puts on a drive is in a folder of its own among the person's app data.</summary>
[Collection(Beside.Name)]
public sealed class PathsAppTests
{
    [Fact]
    public async Task An_app_that_writes_Windows_paths_finds_its_files_on_every_system()
    {
        string folder = PathNames.Canonical(TestFolders.Create("windows-paths-"));
        string home = Path.Combine(folder, "home");
        Directory.CreateDirectory(Path.Combine(folder, "person"));
        if (!OperatingSystem.IsWindows())
        {
            // As some systems have it: the folder worked in is then told by another name than the app data's.
            Directory.CreateSymbolicLink(home, Path.Combine(folder, "person"));
        }
        string works = Directory.CreateDirectory(Path.Combine(folder, "works")).FullName;
        string drive = OperatingSystem.IsWindows() ? Path.Combine(folder, "drive") : @"C:\Shop";
        ChildResult ran = await ChildProcesses.RunAsync(ChildProcesses.WithVariables(ChildProcesses.DotnetCommand([Debuggees.Program("PathsConsoleApp"), works, drive]),
            // macOS says where a person's app data is itself, and not by HOME.
            new Dictionary<string, string> { ["HOME"] = home, ["CFFIXED_USER_HOME"] = home, ["XDG_DATA_HOME"] = Path.Combine(home, "data") }), cancel: TestContext.Current.CancellationToken);
        string[] said = ran.Output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        string[] expected =
        [
            "beside it: the logo", "there: False", "two: True 3", @"a text that looks like a path: C:\Not\A\File", @"found: Deep\two.TXT, one.txt", "on the drive: True", "shown as it was given: True True True",
            "its name: list.csv", "names: b, c", @"together: C:\Data\list.csv",
            "in letter case alone: Inner, One.txt; Inner, ONE.txt; INNER, ONE.txt; ONE.txt, inner", "a drive with nothing on it: False False",
            .. OperatingSystem.IsWindows() ? (string[])[] : ["a file put on it: refused", "once a folder was: True True", "a new person's folders: True True 0 True True", "nothing read there: refused", "a file kept there: 1 kept"],
            "one after another: First.TXT, Third.txt, True", "none: 0", @"Visual Basic found: \Old\First.TXT, \Old\Third.txt", "left: False 8 First.TXT True", "killed by a pattern: C.txt, ONE.txt, inner; refused", "a name that is taken: refused",
        ];
        Assert.True(ran.ExitCode == 0 && said.SequenceEqual(expected), $"It ended with {ran.ExitCode}, saying\n{ran.Output}{ran.Error}\nwhere on Windows it says\n{string.Join('\n', expected)}");
        Assert.Equal(["Made/Deep/two.TXT", "Made/one.txt", "settings.xml"], Under(works).Order(StringComparer.Ordinal));
        if (!OperatingSystem.IsWindows())
        {
            Assert.True(Under(home).Any(file => file.EndsWith("PathsConsoleApp/Drive C/Shop/Data/list.csv", StringComparison.Ordinal)),
                $"What the app put on C: is not in a folder of its own: {string.Join(", ", Under(home))}");
            string[] drives = [.. Directory.GetDirectories(home, "Drive *", SearchOption.AllDirectories).Select(each => Path.GetFileName(each)).Order(StringComparer.Ordinal)];
            Assert.Equal(["Drive C", "Drive Q"], drives);
            Assert.True(File.Exists(Path.Combine(home, "Documents", "kept.txt")) && !Directory.Exists(Path.Combine(home, "Desktop")),
                $"What the app kept in Documents is not there, or a folder it only asked of was made: {string.Join(", ", Directory.GetDirectories(home).Select(Path.GetFileName))}");
        }
    }

    private static IEnumerable<string> Under(string folder) => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(file => PathNames.Relative(file, folder)).OfType<string>();
}
