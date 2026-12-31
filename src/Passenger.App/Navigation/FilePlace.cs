using System.Globalization;
using Passenger.Core;

namespace Passenger.App.Navigation;

/// <summary>Where a line is, as every list of places shows it: its file's name and line ("Program.cs:4"), and in a list
/// holding two files of that name what tells this one apart ("Program.cs:4 (Shop.Web)", <see cref="NamesApart"/>).</summary>
public static class FilePlace
{
    /// <param name="line">The line, counted from 0.</param>
    public static Words Of(string path, int line) =>
        Words.Verbatim(string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(path)}:{line + 1}"));

    /// <summary>A file by its name, told apart from the list's others of it ("Program.cs (Shop.Web)").</summary>
    public static Words Name(string path, IReadOnlyDictionary<string, string> apart) => Told(Words.Verbatim(Path.GetFileName(path)), path, apart);

    /// <summary>What a list calls something in a file by its name, told apart from what is in another file of that name.</summary>
    public static Words Told(Words named, string path, IReadOnlyDictionary<string, string> apart) =>
        apart.TryGetValue(path, out string? told) ? Editors.EditorWords.FileToldApart(named, Words.Verbatim(told)) : named;

    /// <param name="line">The line, counted from 0.</param>
    /// <param name="apart">What tells each of the list's files apart from another of its name, by its path.</param>
    public static Words Of(string path, int line, IReadOnlyDictionary<string, string> apart) =>
        Told(Of(path, line), path, apart);
}
