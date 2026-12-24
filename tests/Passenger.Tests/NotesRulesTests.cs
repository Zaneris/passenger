using System.Text.RegularExpressions;
using Passenger.Core;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests;

/// <summary>The notes agents and people work by stay where they are found and short enough to be read: CLAUDE.md, which every
/// session loads whole, holds what every session needs and names each area's own beside its code.</summary>
[Collection(Beside.Name)]
[SameOnEverySystem]
public sealed partial class NotesRulesTests
{
    /// <summary>The most the one every session loads holds, and the most of an area's, in bytes: past it, a rule only one area
    /// meets goes to that area's, and an area's is cut or parted.</summary>
    private const int MostOfAll = 12 * 1024, MostOfOne = 20 * 1024;

    [Fact]
    public void The_notes_every_session_loads_are_short_and_name_every_areas_own()
    {
        string root = Debuggees.Root;
        string main = File.ReadAllText(Path.Combine(root, "CLAUDE.md"));
        SortedSet<string> there = new(new[] { "src", "tests", "tools" }.SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "CLAUDE.md", SearchOption.AllDirectories))
            .Select(file => PathNames.Relative(file, root)).OfType<string>(), StringComparer.Ordinal);
        SortedSet<string> named = new(Named().Matches(main).Select(m => m.Groups[1].Value), StringComparer.Ordinal);
        Assert.True(there.SetEquals(named), $"CLAUDE.md's list misses notes nobody will then read, or names some that are gone: {string.Join(", ", there.Except(named).Concat(named.Except(there)))}");
        long length = new FileInfo(Path.Combine(root, "CLAUDE.md")).Length;
        Assert.True(length <= MostOfAll, $"CLAUDE.md, which every session loads, is {length} bytes, past {MostOfAll}: move what only one area needs to that area's own");
        string[] tooLong = [.. there.Where(file => new FileInfo(Path.Combine(root, file)).Length > MostOfOne)];
        Assert.True(tooLong.Length == 0, $"Notes past {MostOfOne} bytes are read by nobody whole: cut or part {string.Join(", ", tooLong)}");
    }

    /// <summary>A path of notes as the list writes one, whole and in backticks.</summary>
    [GeneratedRegex(@"`((?:src|tests|tools)/(?:[\w.]+/)*CLAUDE\.md)`", RegexOptions.CultureInvariant)]
    private static partial Regex Named();
}
