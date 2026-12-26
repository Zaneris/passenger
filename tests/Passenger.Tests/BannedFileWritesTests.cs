using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Passenger.Tests;

/// <summary>Passenger's own code writes no whole file through File.WriteAll*: src/BannedFileWrites.txt fails a build of any project under
/// src/ that does, but one: Passenger.WindowsForms stands in for those very calls in somebody's own app.</summary>
public sealed partial class BannedFileWritesTests
{
    private const string Apart = "Passenger.WindowsForms", Writes = "FileWrites.cs";

    [Fact]
    public void Only_the_project_that_stands_in_for_them_goes_without_the_ban_on_whole_file_writes()
    {
        XElement[] lists = [.. XDocument.Load(Path.Combine(Debugging.Helpers.Debuggees.Root, "Directory.Build.props")).Descendants("AdditionalFiles")];
        XElement writes = Assert.Single(lists, each => ((string)each.Attribute("Include")!).EndsWith("src/BannedFileWrites.txt", StringComparison.Ordinal));
        XElement rest = Assert.Single(lists, each => ((string)each.Attribute("Include")!).EndsWith("src/BannedSymbols.txt", StringComparison.Ordinal));
        Assert.Equal($"'$(MSBuildProjectName)' != '{Apart}'", (string?)writes.Attribute("Condition"));
        Assert.True(rest.Attribute("Condition") is null && writes.Parent == rest.Parent, "a project goes without the rest of what is banned, or the two lists hold different projects");

        string[] banned = [.. File.ReadLines(Path.Combine(Debugging.Helpers.Debuggees.Root, "src", "BannedFileWrites.txt")).Where(line => line.Length > 0)];
        Assert.All(banned, line => Assert.StartsWith("M:System.IO.File.WriteAll", line, StringComparison.Ordinal));
        Assert.DoesNotContain(File.ReadLines(Path.Combine(Debugging.Helpers.Debuggees.Root, "src", "BannedSymbols.txt")), line => line.Contains("File.WriteAll", StringComparison.Ordinal));
        string[] missing = [.. typeof(File).GetMethods().Where(method => method.Name.StartsWith("WriteAll", StringComparison.Ordinal)).GroupBy(method => method.Name)
            .Where(overloads => banned.Count(line => line.StartsWith($"M:System.IO.File.{overloads.Key}(", StringComparison.Ordinal)) < overloads.Count()).Select(overloads => overloads.Key)];
        Assert.True(missing.Length == 0, $"src/BannedFileWrites.txt lets an overload of {string.Join(", ", missing)} through");
    }

    /// <summary>In that project a write is made in one file, inside the method marked to stand in for the same one, and of the path put right.</summary>
    [Fact]
    public void Each_whole_file_write_there_is_the_call_it_stands_in_for()
    {
        string project = Path.Combine(Debugging.Helpers.Debuggees.Root, "src", Apart);
        foreach (string file in Directory.EnumerateFiles(project, "*.cs"))
        {
            string text = File.ReadAllText(file);
            int calls = Call().Count(text);
            if (Path.GetFileName(file) != Writes)
            {
                Assert.True(calls == 0, $"{Path.GetFileName(file)} writes a whole file, which in {Apart} only {Writes} may");
                continue;
            }
            Match[] helpers = [.. Helper().Matches(text).Cast<Match>()];
            Assert.True(calls > 0 && helpers.Length == calls, $"{calls - helpers.Length} of the {calls} writes in {Writes} are not made by a method that stands in for that very call");
            Assert.All(helpers, helper => Assert.True(helper.Groups["marked"].Value == helper.Groups["called"].Value, $"the helper for File.{helper.Groups["marked"].Value} calls File.{helper.Groups["called"].Value}"));
        }
    }

    [GeneratedRegex(@"\bFile\.WriteAll\w+\s*\(")]
    private static partial Regex Call();

    [GeneratedRegex(@"\[InsteadOf\(typeof\(File\), ""(?<marked>WriteAll\w+)""\)\]\s+public static \w+ \w+\([^\n]*\) => File\.(?<called>WriteAll\w+)\(Here\.Into\(path\)")]
    private static partial Regex Helper();
}
