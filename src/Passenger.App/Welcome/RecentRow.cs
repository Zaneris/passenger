using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.App.Welcome;

/// <summary>A recent folder, solution or project as every list shows it (the Welcome screen, the project menu, File, Recent
/// Solutions, the jump list, the Dock's menu): where it is, the words that tell it from the others, and whether the last look
/// at the disk found it gone. Made for the whole list at once and only here, its name given to nobody, so a list lays a row
/// out and words or marks none itself.</summary>
public sealed record RecentRow
{
    private readonly string name;

    private RecentRow(string path, string name, string? where, bool missing)
    {
        this.name = name;
        Path = path;
        Shown = Home(path);
        Title = where is null ? Words.Verbatim(name) : WindowWords.RecentApart(name: name, where: where);
        Missing = missing;
    }

    public string Path { get; }

    /// <summary>Its path with the home folder as ~.</summary>
    public string Shown { get; }

    /// <summary>What it is called, followed, where another shares its name, by the folder it is in, as few of the folder's
    /// last names as tell it from the other's.</summary>
    public Words Title { get; }

    public bool Missing { get; }

    /// <summary>Its line where a list has one for all of it, as a menu does: its title, marked where it is gone.</summary>
    public Words Line => Missing ? WindowWords.RecentMissing(Title) : Title;

    /// <summary>The initials its badge holds.</summary>
    public string Initials => MainWindow.Initials(name);

    /// <summary>Whether a word typed finds it: in its name (CamelHumps too) or anywhere in its path.</summary>
    public bool Matches(string word) =>
        name.Contains(word, StringComparison.OrdinalIgnoreCase) || Shown.Contains(word, StringComparison.OrdinalIgnoreCase) || Text.FuzzyMatch.Score(word, name) is not null;

    /// <summary>The recent ones, newest first, told apart over all that are kept, whatever a list then leaves out: one a menu
    /// leaves out is open in a window, so its name stands beside the menu's, and an entry reads the same in every list.
    /// <paramref name="missing"/> says which are gone (<see cref="RecentPlaces.IsMissing"/>).</summary>
    public static IReadOnlyList<RecentRow> Of(RecentSolutionsState recent, Func<string, bool> missing)
    {
        IReadOnlyList<(string Path, RecentSolution Entry)> newest = recent.Newest();
        string?[] wheres = NamesApart.OfNamed([.. newest.Select(one => (Home(one.Path), one.Entry.Name))]);
        return [.. newest.Zip(wheres, (one, where) => new RecentRow(one.Path, one.Entry.Name, where, missing(one.Path)))];
    }

    /// <summary>A path under the home folder, shown from ~.</summary>
    public static string Home(string path) => PathNames.FromHome(path, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
}
