using System.Text.RegularExpressions;
using Passenger.Core;

namespace Passenger.UnitTests.Forms;

/// <summary>What the build tells of WebBrowser as Internet Explorer's alone (src/Passenger.FormsBrowser/Lacking.txt) is what nobody answers there: a line whose member has come to be
/// answered since would send an author after a fault that isn't one.</summary>
public sealed partial class WebBrowserFaceTests
{
    private static readonly string Folder = Path.Combine(FoldersUp.From(AppContext.BaseDirectory).First(folder => File.Exists(Path.Combine(folder, "Passenger.slnx"))), "src", "Passenger.FormsBrowser");

    [Fact]
    public void Every_member_told_of_is_one_nobody_answers()
    {
        Dictionary<string, string> classes = new(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(Folder, "*.cs").Where(each => !each.EndsWith(".g.cs", StringComparison.Ordinal)))
        {
            string text = File.ReadAllText(file);
            Match[] each = Class().Matches(text).ToArray();
            for (int at = 0; at < each.Length; at++)
            {
                classes[each[at].Groups["name"].Value] = text[each[at].Index..(at + 1 < each.Length ? each[at + 1].Index : text.Length)];
            }
        }
        string faces = string.Concat(Directory.EnumerateFiles(Folder, "*.g.cs").Select(File.ReadAllText)), events = classes["Browser"] + classes["PageEvents"];
        string[][] lines = [.. File.ReadAllLines(Path.Combine(Folder, "Lacking.txt")).Where(line => !line.StartsWith('#')).Select(line => line.Split(" | "))];
        Assert.All(lines, line => Assert.Null(Wrong(line[1])));
        Assert.Equal(lines.Select(line => line[0]).Order(StringComparer.Ordinal), lines.Select(line => line[0]).Distinct());

        // Why a line doesn't hold; null where it does.
        string? Wrong(string asked) => asked.Split(' ') switch
        {
            ["event", { } raised] => Regex.IsMatch(events, $@"\b(to|events\?)\.{raised}\(") ? $"{raised} is raised" : null,
            ["none", { } face] => faces.Contains($".{face}.Interface", StringComparison.Ordinal) ? $"{face} is there" : null,
            _ when asked.Split('.') is [{ } name, { } face, { } member] => !Regex.IsMatch(faces, $@"Refused\(""{face}\.((get|put)_)?{member}""\)") ? $"nothing named {face}.{member} is refused"
                : Regex.IsMatch(classes[name], $@"override HRESULT ((get|put)_)?{member}\(") ? $"{name} answers {member}" : null,
            _ => "it can't be read",
        };
    }

    [GeneratedRegex(@"(?m)^(internal|public) (sealed |static |abstract |unsafe |partial )*class (?<name>\w+)", RegexOptions.CultureInvariant)]
    private static partial Regex Class();
}
