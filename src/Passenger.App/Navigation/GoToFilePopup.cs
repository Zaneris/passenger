using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Explorer;
using Passenger.App.Workspace;
using Passenger.Editor;

namespace Passenger.App.Navigation;

/// <summary>Go to File: a query over every file in the folder, and those its projects hold that its walk passes over (a
/// linked file from elsewhere, a package's), ranked as it is typed, the recent files when it is empty. Up and Down move
/// through the results, Enter opens one, Escape leaves.</summary>
public sealed partial class GoToFilePopup : SearchPopup<FileHit>
{
    private readonly FileIndex index;
    private readonly RecentFiles recent;
    private readonly string? shown;
    private readonly IReadOnlyList<string> beside;

    /// <summary>The popup over a folder's index and its recent files, but the one <paramref name="shown"/>, <paramref name="beside"/> the files its walk passes over that its projects
    /// hold, as <see cref="FileIndex.Search"/> takes them.</summary>
    public GoToFilePopup(FileIndex index, RecentFiles recent, string? shown, IReadOnlyList<string> beside, string? initialQuery = null)
        : base(NavigationWords.GoToFile, NavigationWords.FilePlaceholder, PopupFrame.Wide, initialQuery)
    {
        this.index = index;
        this.recent = recent;
        this.shown = shown;
        this.beside = beside;
        QueryChanged();
        AttachedToVisualTree += (_, _) => index.Walked += OnWalked;
        DetachedFromVisualTree += (_, _) => index.Walked -= OnWalked;
    }

    /// <summary>The folder's files listed, or listed again: the query finds among them what it did not before, the row chosen staying chosen.</summary>
    private void OnWalked(object? sender, EventArgs e)
    {
        FileHit? chosen = Selected;
        QueryChanged();
        if (chosen is not null && Rows.Contains(chosen))
        {
            Selected = chosen;
        }
    }

    /// <summary>The place a line after the file's name asked for ("Foo.cs:20", "Foo.cs:20:4", counted from one, as a
    /// stack trace writes it), from the start of its line when no column is given; null for the file alone.</summary>
    public Passenger.Text.TextPosition? At { get; private set; }

    /// <summary>A query's name and the line and column after it: "name:line[:column]".</summary>
    [System.Text.RegularExpressions.GeneratedRegex(@"^(?<name>.*?):(?<line>\d+)(?::(?<column>\d+))?\s*$")]
    private static partial System.Text.RegularExpressions.Regex Place();

    /// <summary>A query's file name and the place after it (<see cref="At"/>), which Go to Everything's files take too.</summary>
    public static (string Name, Passenger.Text.TextPosition? At) PlaceIn(string query)
    {
        if (Place().Match(query) is { Success: true } place && place.Groups["name"].Value.Trim().Length > 0
            && int.TryParse(place.Groups["line"].Value, System.Globalization.CultureInfo.InvariantCulture, out int line) && line > 0)
        {
            int column = int.TryParse(place.Groups["column"].Value, System.Globalization.CultureInfo.InvariantCulture, out int given) && given > 0 ? given : 1;
            return (place.Groups["name"].Value, new Passenger.Text.TextPosition(line - 1, column - 1));
        }
        return (query, null);
    }

    protected override string Named => PlaceIn(Query).Name;

    protected override void QueryChanged()
    {
        (string query, At) = PlaceIn(Query);
        string root = index.Root ?? string.Empty;
        IEnumerable<string> found = query.Trim().Length == 0 ? [] : index.Search(query, beside: beside).Select(p => Path.Combine(root, p));
        // The recent ones the folder's files don't hold, or known by another name (a query console by its connection), after those.
        IEnumerable<string> paths = found.Concat(recent.Listed(query, shown, root)).Distinct(Core.PathNames.Comparer);
        Show([.. paths.Select(p => new FileHit(p, recent.PlaceOf(p, root)))], query.Trim().Length == 0 ? NavigationWords.NoRecentFiles : index.NotYetListed ?? SharedWords.NothingMatches);
        NoteUnder(query.Trim().Length > 0 && Rows.Count > 0 ? index.NotYetListed : null);
    }

    /// <summary>A file's row: its icon, its name and its folder at the row's end, as every popup row's detail.</summary>
    protected override Control Row() => Editors.HiddenTabsPopup.NamedRow<FileHit>((hit, icon, name, folder) =>
    {
        icon.DataKey = hit.IconKey;
        icon.ForegroundKey = hit.IconBrushKey;
        name.Text = hit.Migration?.Name ?? hit.Name;
        ShownWords.Set(folder, TextBlock.TextProperty, hit.Migration?.Placed(hit.Folder) ?? Core.Words.Verbatim(hit.Folder));
    });
}

/// <summary>One result: the file's name, where it is said to lie (<see cref="RecentFiles.PlaceOf"/>), and its icon.</summary>
public sealed record FileHit(string FullPath, string Folder) : INamesFile
{
    public string? NamedFile => FullPath;

    public string Name => Path.GetFileName(FullPath);

    /// <summary>The migration it is the file of, which it is listed by; null for any other file.</summary>
    public Migrations.MigrationFile? Migration { get; } = Migrations.MigrationFile.Of(FullPath);

    public string IconKey => FileIcons.FileKey(FullPath);
    public string IconBrushKey => FileIcons.FileBrushKey(FullPath);
}
