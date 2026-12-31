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
    private readonly IReadOnlyList<string> recent;
    private readonly IReadOnlyList<string> beside;

    /// <summary>The popup over a folder's index, <paramref name="beside"/> the files its walk passes over that its projects
    /// hold, as <see cref="FileIndex.Search"/> takes them.</summary>
    public GoToFilePopup(FileIndex index, IReadOnlyList<string> recent, IReadOnlyList<string> beside, string? initialQuery = null)
        : base(NavigationWords.GoToFile, NavigationWords.FilePlaceholder, PopupFrame.Wide, initialQuery)
    {
        this.index = index;
        this.recent = recent;
        this.beside = beside;
        QueryChanged();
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
        IEnumerable<string> paths = query.Trim().Length == 0
            ? recent.Select(full => Core.PathNames.Shown(full, root))
            : index.Search(query, beside: beside);
        Show([.. paths.Select(p => new FileHit(Path.Combine(root, p), p))], query.Trim().Length == 0 ? NavigationWords.NoRecentFiles : SharedWords.NothingMatches);
    }

    /// <summary>A file's row: its icon, its name and its folder at the row's end, as every popup row's detail.</summary>
    protected override Control Row() => Editors.HiddenTabsPopup.TabRow<FileHit>((hit, icon, name, folder) =>
    {
        icon.DataKey = hit.IconKey;
        icon.ForegroundKey = hit.IconBrushKey;
        name.Text = hit.Migration?.Name ?? hit.Name;
        ShownWords.Set(folder, TextBlock.TextProperty, hit.Migration?.Placed(hit.Folder) ?? Core.Words.Verbatim(hit.Folder));
    });
}

/// <summary>One result: the file's name, the folder it is in, and its icon.</summary>
public sealed record FileHit(string FullPath, string RelativePath) : INamesFile
{
    public string? NamedFile => FullPath;

    public string Name => Path.GetFileName(RelativePath);
    public string Folder => Path.GetDirectoryName(RelativePath) is { Length: > 0 } folder ? folder : string.Empty;

    /// <summary>The migration it is the file of, which it is listed by; null for any other file.</summary>
    public Migrations.MigrationFile? Migration { get; } = Migrations.MigrationFile.Of(FullPath);

    public string IconKey => FileIcons.FileKey(FullPath);
    public string IconBrushKey => FileIcons.FileBrushKey(FullPath);
}
