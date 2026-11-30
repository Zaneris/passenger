using System.Xml;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Packages;
using Passenger.App.Welcome;
using Passenger.Core;
using Passenger.Packages;

namespace Passenger.App.ToolWindows;

/// <summary>The Sources tab of the NuGet window: the nuget.config files in effect for the folder, NuGet's order (the
/// solution's, the folders' above it, the user's, the machine's), and for the one chosen its Feeds, each enabled or not,
/// added, edited and deleted in that file; its Properties; and the Summary, the feeds a restore uses. A feed disabled is
/// disabled in the file that names it; one enabled is enabled wherever a file had disabled it, as dotnet nuget enables it.
/// The machine's files NuGet never writes, and neither does the tab.</summary>
public sealed class NuGetSourcesView : Panel
{
    private readonly NuGetView owner;
    private readonly ListBox files;
    private readonly StackPanel details = new() { Spacing = Gaps.Small, Margin = new Thickness(ListRow.TextStart, Gaps.Wide) };
    private readonly TextBlock problem = new() { TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private PackageSourceSet sources = PackageSourceSet.None;
    private bool drawing;

    public NuGetSourcesView(NuGetView owner)
    {
        this.owner = owner;
        files = new ListBox { Classes = { StyleClasses.Tree } };
        ReusedRows.Use(files, FileRow);
        files.SelectionChanged += (_, _) =>
        {
            if (!drawing)
            {
                Draw();
            }
        };
        problem.Classes.Add(StyleClasses.Error);
        DockPanel right = new();
        DockPanel.SetDock(problem, Dock.Bottom);
        problem.Margin = new Thickness(ListRow.TextStart, 0, ListRow.TextStart, Gaps.Normal);
        right.Children.Add(problem);
        right.Children.Add(new ScrollViewer { Content = details });
        Children.Add(new PaneSplit(files, right, "2*,1,5*"));
    }

    /// <summary>The files in effect, as listed.</summary>
    public IReadOnlyList<ConfigFile> Files => sources.Files;

    /// <summary>The file whose feeds are shown.</summary>
    public ConfigFile? Chosen => files.SelectedItem as ConfigFile;

    /// <summary>Why the last change could not be written, or null.</summary>
    public string? Problem => problem.IsVisible ? problem.Text : null;

    /// <summary>Shows a file's feeds, by its path.</summary>
    public void Choose(string path) => files.SelectedItem = Files.FirstOrDefault(f => Core.PathNames.Same(f.Path, path))
        ?? throw new ArgumentException($"{path} is not among the nuget.config files in effect: {string.Join(", ", Files.Select(f => f.Path))}");

    /// <summary>Takes the sources just read, keeping the file chosen while it is still in effect; at first the folder's
    /// own, else the first that can be written.</summary>
    internal void Show(PackageSourceSet loaded)
    {
        string? was = Chosen?.Path;
        sources = loaded;
        drawing = true;
        try
        {
            files.ItemsSource = loaded.Files;
            files.SelectedItem = loaded.Files.FirstOrDefault(f => was is not null && Core.PathNames.Same(f.Path, was))
                ?? loaded.Files.FirstOrDefault(f => !f.ReadOnly);
        }
        finally
        {
            drawing = false;
        }
        Draw();
    }

    private void Draw()
    {
        details.Children.Clear();
        if (sources.Problem is { } unread)
        {
            details.Children.Add(Error($"NuGet could not read the configuration: {unread}"));
        }
        if (Chosen is { } file)
        {
            DrawFile(file);
        }
        details.Children.Add(Title("Summary", new Thickness(0, Gaps.Wide, 0, Gaps.Hair)));
        if (!sources.Feeds.Any())
        {
            details.Children.Add(MutedText.Wrapped("No feeds: a restore finds no packages"));
        }
        foreach (FeedSource feed in sources.Feeds)
        {
            details.Children.Add(SummaryRow(feed));
        }
        if (sources.Mapped)
        {
            details.Children.Add(MutedText.Wrapped("Package source mapping:"));
            foreach ((string feed, IReadOnlyList<string> patterns) in sources.MappingPatterns)
            {
                details.Children.Add(MutedText.Wrapped($"    {feed}: {string.Join(", ", patterns)}"));
            }
        }
    }

    /// <summary>Why a machine-wide file's feeds are shown but never changed.</summary>
    public const string MachineWide = "A machine-wide file: NuGet reads it and never writes it";

    private const string DoesNotRead = "The file does not read";

    private void DrawFile(ConfigFile file)
    {
        Button add = ToolButtons.Of(IconKeys.Add, "Add Feed", () => IdeErrors.Observe(AddAsync(file)));
        ToolButtons.Grey(add, file.ReadOnly ? MachineWide : file.Problem is null ? null : DoesNotRead);
        add.Name = "AddFeed";
        DockPanel header = new() { Children = { add, Title("Feeds", default) } };
        DockPanel.SetDock(add, Dock.Right);
        details.Children.Add(header);
        if (file.Problem is { } broken)
        {
            details.Children.Add(Error($"{DoesNotRead}: {broken}"));
            return;
        }
        if (file.ReadOnly)
        {
            details.Children.Add(MutedText.Wrapped(MachineWide));
        }
        if (file.Feeds.Count == 0)
        {
            details.Children.Add(MutedText.Wrapped("No feeds in this file"));
        }
        foreach (ConfigFeed feed in file.Feeds)
        {
            details.Children.Add(FeedRow(file, feed));
        }
        if (file.Clears)
        {
            details.Children.Add(MutedText.Wrapped("<clear /> here: the feeds of the files after this one are not used"));
        }
        details.Children.Add(Title("Properties", new Thickness(0, Gaps.Wide, 0, Gaps.Hair)));
        details.Children.Add(Property("Global packages folder", file.GlobalPackagesFolder));
        details.Children.Add(Property("Repository path", file.RepositoryPath));
    }

    /// <summary>A feed of the file: whether it is enabled, its name and URL, a lock when the file holds credentials for
    /// it, and Edit and Delete Feed. One the file names that a restore does not use is greyed.</summary>
    private Control FeedRow(ConfigFile file, ConfigFeed feed)
    {
        FeedSource? effective = sources.Feeds.FirstOrDefault(f => f.Name.Equals(feed.Name, StringComparison.OrdinalIgnoreCase) && f.DefinedIn is { } from && Core.PathNames.Same(from, file.Path));
        bool enabled = effective?.Enabled ?? !feed.DisabledHere;
        CheckBox toggle = CheckRows.Box();
        toggle.IsChecked = enabled;
        toggle.Margin = new Thickness(0, 0, Gaps.Tight, 0);
        // A box with no words of its own: named, so its tip says what it is before why it is greyed.
        ToolButtons.Grey(ToolButtons.Tip(toggle, "Enabled"), file.ReadOnly ? MachineWide : null);
        toggle.IsCheckedChanged += (_, _) => IdeErrors.Observe(SetEnabledAsync(file, feed.Name, toggle.IsChecked == true));
        TextBlock name = new() { Classes = { StyleClasses.Strong }, Text = feed.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        TextBlock url = new() { Classes = { StyleClasses.Muted }, Text = feed.Value, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(Gaps.Normal, 0) };
        ToolTip.SetTip(url, feed.Value);
        Grid row = new() { ColumnDefinitions = new ColumnDefinitions("Auto,150,*,Auto,Auto,Auto"), Height = ListRow.Height, Tag = feed.Name };
        Add(row, toggle, 0);
        Add(row, name, 1);
        Add(row, url, 2);
        if (feed.Username is not null || feed.HasPassword)
        {
            PathIcon locked = new() { Classes = { StyleClasses.Small }, Margin = new Thickness(0, 0, Gaps.Small, 0), VerticalAlignment = VerticalAlignment.Center };
            locked.Bind(PathIcon.DataProperty, locked.GetResourceObservable(IconKeys.Lock));
            ToolTip.SetTip(locked, feed.Username is { } user ? $"Credentials for {user} in this file" : "Credentials in this file");
            Add(row, locked, 3);
        }
        Button edit = ToolButtons.Of(IconKeys.Edit, "Edit", () => IdeErrors.Observe(EditAsync(file, feed)));
        Button delete = ToolButtons.Of(IconKeys.Clear, "Delete Feed", () => IdeErrors.Observe(DeleteAsync(file, feed)));
        ToolButtons.Grey(edit, file.ReadOnly ? MachineWide : null);
        ToolButtons.Grey(delete, file.ReadOnly ? MachineWide : null);
        Add(row, edit, 4);
        Add(row, delete, 5);
        if (effective is null)
        {
            ListRow.Dim(row, true);
            ToolTip.SetTip(row, "Not used: a nuget.config before this one clears packageSources, or names a feed of this name itself");
        }
        return row;
    }

    private Control SummaryRow(FeedSource feed)
    {
        string from = feed.DefinedIn is { } file ? RecentRow.Home(file) : "the environment";
        Grid line = new() { ColumnDefinitions = new ColumnDefinitions("170,*,Auto") };
        ListRow.Dim(line, !feed.Enabled);
        Add(line, new TextBlock { Text = feed.Name, TextTrimming = TextTrimming.CharacterEllipsis }, 0);
        Add(line, new TextBlock { Classes = { StyleClasses.Muted }, Text = feed.Source, TextTrimming = TextTrimming.PathSegmentEllipsis }, 1);
        Add(line, new TextBlock { Classes = { StyleClasses.Muted }, Text = feed.Enabled ? string.Empty : "disabled", Margin = new Thickness(Gaps.Wide, 0, 0, 0) }, 2);
        ToolTip.SetTip(line, $"{(feed.Enabled ? "Enabled" : "Disabled")}, from {from}{(feed.Credentials is { } held ? $", with {held}" : string.Empty)}"
            + (feed.Withheld is { } withheld ? $". {withheld.English}" : string.Empty));
        return line;
    }

    private async Task SetEnabledAsync(ConfigFile file, string name, bool enabled)
    {
        if (drawing)
        {
            return;
        }
        // Enabling takes away every writable file's disabling, as dotnet nuget enable does; disabling writes into this file.
        string[] targets = enabled
            ? [.. sources.Files.Where(f => !f.ReadOnly && f.Disables(name)).Select(f => f.Path)]
            : [file.Path];
        await WriteAsync(targets, () =>
        {
            foreach (string target in targets)
            {
                NuGetConfigEditor.SetEnabled(target, name, enabled);
            }
        });
    }

    private async Task AddAsync(ConfigFile file)
    {
        if (await AskAsync(new FeedDialog(file, null)) is { } added)
        {
            await WriteAsync([file.Path], () => NuGetConfigEditor.Add(file.Path, added));
        }
    }

    private async Task EditAsync(ConfigFile file, ConfigFeed feed)
    {
        if (await AskAsync(new FeedDialog(file, feed)) is { } edited)
        {
            await WriteAsync([file.Path], () => NuGetConfigEditor.Update(file.Path, feed.Name, edited));
        }
    }

    private async Task DeleteAsync(ConfigFile file, ConfigFeed feed)
    {
        if (TopLevel.GetTopLevel(this) is not Window window)
        {
            return;
        }
        ConfirmDialog confirm = new("Deleting Feed", $"Are you sure you want to delete feed {feed.Name}?", "Delete Feed");
        if (await confirm.ShowDialog<bool>(window))
        {
            await WriteAsync([file.Path], () => NuGetConfigEditor.Remove(file.Path, feed.Name));
        }
    }

    private async Task<FeedEdit?> AskAsync(FeedDialog dialog) =>
        TopLevel.GetTopLevel(this) is Window window && await dialog.ShowDialog<bool>(window) ? dialog.Result : null;

    /// <summary>Writes the change to <paramref name="paths"/> off the window's thread, then, once they have landed (saying
    /// meanwhile which another program holds), has the window take those open into its editors and reads the sources
    /// again; a file that will not take it says why under the tab.</summary>
    private async Task WriteAsync(IReadOnlyList<string> paths, Action change)
    {
        problem.IsVisible = false;
        try
        {
            if (owner.Packages.SaveFirst is { } save && await save(null, CancellationToken.None) is { } unsaved)
            {
                throw new RefusedException(unsaved);
            }
            await BackgroundWork.Run(change);
            if (await Editors.EditorArea.LandedAsync(paths, Waiting) is [(_, Exception unlanded), ..])
            {
                throw unlanded;
            }
            problem.IsVisible = false;
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException or XmlException or InvalidOperationException)
        {
            problem.Text = $"The change could not be written: {failed.Message}";
            problem.IsVisible = true;
        }
        owner.Packages.Wrote(paths);
        await owner.ReloadSourcesAsync();

        void Waiting(Words said)
        {
            problem.Text = said.Shown;
            problem.IsVisible = true;
        }
    }

    /// <summary>A row for whichever file the list hands its container: its icon, its name and folder, and where it
    /// applies (the solution, the folder, the user or the machine), its path in its tip.</summary>
    private static Control FileRow()
    {
        RowIcon icon = new() { Margin = new Thickness(Gaps.Small, 0, Gaps.Small, 0) };
        icon.DataKey = IconKeys.DocumentText;
        TextBlock place = new() { Classes = { StyleClasses.Muted, StyleClasses.Caption }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Normal, 0, Gaps.Normal, 0) };
        // Its name, then its folder, which gives way first in a narrow pane so the name stays whole.
        TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center };
        TextBlock folder = new() { Classes = { StyleClasses.Muted, StyleClasses.Caption }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Small, 0, 0, 0) };
        ShrinkingRow path = new() { Children = { name, folder } };
        Grid line = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Height = ListRow.Height };
        Add(line, icon, 0);
        Add(line, path, 1);
        Add(line, place, 2);
        return line.Showing<ConfigFile>(file =>
        {
            place.Text = file.Place switch { ConfigPlace.Solution => "solution", ConfigPlace.Folder => "folder", ConfigPlace.User => "user", _ => "machine" };
            name.Text = Path.GetFileName(file.Path);
            folder.Text = RecentRow.Home(Path.GetDirectoryName(file.Path) ?? string.Empty);
            ToolTip.SetTip(line, file.Path);
        });
    }

    private static void Add(Grid grid, Control control, int column)
    {
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
    }

    private static TextBlock Title(string text, Thickness margin) => new() { Classes = { StyleClasses.PaneTitle }, Text = text, Margin = margin, VerticalAlignment = VerticalAlignment.Center };


    private static TextBlock Error(string text)
    {
        TextBlock error = new() { Text = text, TextWrapping = TextWrapping.Wrap };
        error.Classes.Add(StyleClasses.Error);
        return error;
    }

    private static Control Property(string name, string? value)
    {
        Grid row = new() { ColumnDefinitions = new ColumnDefinitions("170,*") };
        Add(row, new TextBlock { Text = name }, 0);
        Add(row, value is null ? MutedText.Wrapped("not set") : new TextBlock { Text = value, TextTrimming = TextTrimming.CharacterEllipsis }, 1);
        return row;
    }
}
