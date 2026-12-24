using System.Xml.Linq;

namespace Passenger.Tests;

/// <summary>Passenger's own code writes no whole file through File.WriteAll*: src/BannedFileWrites.txt fails a build of any project under
/// src/ that does, but one: Passenger.WindowsForms stands in for those very calls in somebody's own app.</summary>
public sealed class BannedFileWritesTests
{
    private const string Apart = "Passenger.WindowsForms";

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
}
