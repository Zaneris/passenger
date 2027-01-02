using System.Globalization;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App;

/// <summary>A place in code as Copy Reference and Copy Path with Line write it: a file's path from the open folder, '/'
/// between its parts (whole outside it), or a version's as git writes it (a1b2c3d:src/App/Program.cs), then the line the
/// caret is on or the lines a selection spans, counted from 1 (:14, :10-20).</summary>
public static class LinePlaces
{
    /// <summary>A file on disk as the place's path.</summary>
    public static string OfFile(string path, string? folder) => folder is not null && PathNames.Relative(path, folder) is { } relative ? relative : path;

    /// <summary>A version of a file as git names it, <paramref name="named"/> its path from the repository's top as git writes it.</summary>
    public static string OfVersion(string revision, string named) => $"{revision}:{named}";

    /// <summary>A place and a line of <paramref name="text"/>.</summary>
    public static string WithLine(string place, TextSnapshot text, int offset) =>
        WithLine(place, text.GetLineFromOffset(Math.Min(offset, text.Length)));

    /// <summary>A place and a line, counted from 0.</summary>
    public static string WithLine(string place, int line) => string.Create(CultureInfo.InvariantCulture, $"{place}:{line + 1}");

    /// <summary>A place and the lines a selection spans: one line, its own; several, the first to the last, a selection that
    /// ends at a line's start ending on the line before it.</summary>
    public static string WithLines(string place, TextSnapshot text, Selection selection)
    {
        int end = Math.Min(selection.End, text.Length);
        int first = text.GetLineFromOffset(Math.Min(selection.Start, end));
        int last = text.GetLineFromOffset(end);
        if (last > first && text.GetLineStart(last) == end)
        {
            last--;
        }
        return first == last ? WithLine(place, text, selection.Start) : string.Create(CultureInfo.InvariantCulture, $"{place}:{first + 1}-{last + 1}");
    }
}
