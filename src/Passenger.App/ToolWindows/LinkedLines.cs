using System.Globalization;
using System.Text.RegularExpressions;
using Passenger.Text;

namespace Passenger.App.ToolWindows;

/// <summary>The lines a link names beside its file, counted from zero: the place it goes to, and the last line of a range
/// (File.cs:240-263, file:///src/File.cs#L240-L263), null for one line.</summary>
public readonly partial record struct LinkedLines(TextPosition From, int? Last)
{
    /// <summary>The lines an address' fragment names ("#L240", "#L240C5", "#L240-L263"); null for any other (a heading).</summary>
    public static LinkedLines? OfFragment(string fragment) => Anchor().Match(fragment) is { Success: true } named ? Of(named) : null;

    /// <summary>A path without the lines written after it (":240", ":240:5", ":240-263", "#L240-L263"), and those; the path as it is
    /// with none. A file may be named so itself, so the disk is asked of the whole name first.</summary>
    public static (string Path, LinkedLines? Lines) After(string path) =>
        Ending().Match(path) is { Success: true } named ? (path[..named.Index], Of(named)) : (path, null);

    /// <summary>What a match's groups line, column and last name, the last line never before the first.</summary>
    internal static LinkedLines Of(Match named)
    {
        int line = Counted(named.Groups["line"]);
        int? last = named.Groups["last"].Success ? Counted(named.Groups["last"]) : null;
        return new LinkedLines(new TextPosition(line, named.Groups["column"].Success ? Counted(named.Groups["column"]) : 0), last > line ? last : null);
    }

    private static int Counted(Group written) => Math.Max(0, int.Parse(written.Value, CultureInfo.InvariantCulture) - 1);

    [GeneratedRegex(@"^#?L(?<line>\d{1,9})(?:C(?<column>\d{1,9}))?(?:-L?(?<last>\d{1,9})(?:C\d{1,9})?)?$")]
    private static partial Regex Anchor();

    [GeneratedRegex(@"(?:#L(?<line>\d{1,9})(?:C(?<column>\d{1,9}))?(?:-L?(?<last>\d{1,9})(?:C\d{1,9})?)?|:(?<line>\d{1,9})(?::(?<column>\d{1,9}))?(?:-(?<last>\d{1,9}))?)$")]
    private static partial Regex Ending();
}
