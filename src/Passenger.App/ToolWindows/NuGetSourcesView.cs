using System.Xml;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Packages;
using Passenger.App.Welcome;
using Passenger.Core;
using Passenger.Editor;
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
    /// <summary>The column the properties' names share.</summary>
    private const string PropertyNames = "NuGetPropertyName";

    private readonly StackPanel details = new() { Spacing = Gaps.Small, Margin = new Thickness(ListRow.TextStart, Gaps.Wide), [Grid.IsSharedSizeScopeProperty] = true };
    private readonly TextBlock problem = new WrappingWords { IsVisible = false };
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
            details.Children.Add(Error(ToolWindowWords.ConfigUnread(Words.Verbatim(unread))));
        }
        if (Chosen is { } file)
        {
            DrawFile(file);
        }
        details.Children.Add(Title(ToolWindowWords.SummaryTitle, new Thickness(0, Gaps.Wide, 0, Gaps.Hair)));
        if (!sources.Feeds.Any())
        {
            details.Children.Add(MutedText.Wrapped(ToolWindowWords.NoFeedsAtAll));
        }
        foreach (FeedSource feed in sources.Feeds)
        {
            details.Children.Add(SummaryRow(feed));
        }
        if (sources.Mapped)
        {
            details.Children.Add(MutedText.Wrapped(ToolWindowWords.SourceMapping));
            foreach ((string feed, IReadOnlyList<string> patterns) in sources.MappingPatterns)
            {
                details.Children.Add(MutedText.Wrapped(ToolWindowWords.MappingLine(Words.Verbatim(feed), Words.Verbatim(string.Join(", ", patterns)))));
            }
        }
    }

    /// <summary>Why a machine-wide file's feeds are shown but never changed.</summary>
    public static Words MachineWide => ToolWindowWords.MachineWide;

    private void DrawFile(ConfigFile file)
    {
        Button add = ToolButtons.Of(IconKeys.Add, ToolWindowWords.AddFeed, () => IdeErrors.Observe(AddAsync(file)));
        ToolButtons.Grey(add, file.ReadOnly ? MachineWide : file.Problem is null ? null : ToolWindowWords.FileDoesNotRead);
        add.Name = "AddFeed";
        DockPanel header = new() { Children = { add, Title(ToolWindowWords.FeedsTitle, default) } };
        DockPanel.SetDock(add, Dock.Right);
        details.Children.Add(header);
        if (file.Problem is { } broken)
        {
            details.Children.Add(Error(ToolWindowWords.FileDoesNotReadWhy(Words.Verbatim(broken))));
            return;
        }
        if (file.ReadOnly)
        {
            details.Children.Add(MutedText.Wrapped(MachineWide));
        }
        if (file.Feeds.Count == 0)
        {
            details.Children.Add(MutedText.Wrapped(ToolWindowWords.NoFeedsInFile));
        }
        foreach (ConfigFeed feed in file.Feeds)
        {
            details.Children.Add(FeedRow(file, feed));
        }
        if (file.Clears)
        {
            details.Children.Add(MutedText.Wrapped(ToolWindowWords.ClearsHere));
        }
        details.Children.Add(Title(ToolWindowWords.PropertiesTitle, new Thickness(0, Gaps.Wide, 0, Gaps.Hair)));
        details.Children.Add(Property(ToolWindowWords.GlobalPackagesFolder, file.GlobalPackagesFolder));
        details.Children.Add(Property(ToolWindowWords.RepositoryPath, file.RepositoryPath));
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
        ToolButtons.Grey(ToolButtons.Tip(toggle, ToolWindowWords.FeedEnabledBox), file.ReadOnly ? MachineWide : null);
        toggle.IsCheckedChanged += (_, _) => IdeErrors.Observe(SetEnabledAsync(file, feed.Name, toggle.IsChecked == true));
        TextBlock name = new() { Classes = { StyleClasses.Strong }, Text = feed.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        TextBlock url = new() { Classes = { StyleClasses.Muted }, Text = feed.Value, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(Gaps.Normal, 0) };
        Grid row = new() { ColumnDefinitions = new ColumnDefinitions("Auto,150,*,Auto,Auto,Auto"), Height = ListRow.Height, Tag = feed.Name };
        Add(row, toggle, 0);
        Add(row, name, 1);
        Add(row, url, 2);
        if (feed.Username is not null || feed.HasPassword)
        {
            PathIcon locked = new() { Classes = { StyleClasses.Small }, Margin = new Thickness(0, 0, Gaps.Small, 0), VerticalAlignment = VerticalAlignment.Center };
            locked.Bind(PathIcon.DataProperty, locked.GetResourceObservable(IconKeys.Lock));
            ShownWords.Set(locked, ToolTip.TipProperty, feed.Username is { } user ? ToolWindowWords.CredentialsFor(Words.Verbatim(user)) : ToolWindowWords.CredentialsHere);
            Add(row, locked, 3);
        }
        Button edit = ToolButtons.Of(IconKeys.Edit, ToolWindowWords.EditFeed, () => IdeErrors.Observe(EditAsync(file, feed)));
        Button delete = ToolButtons.Of(IconKeys.Clear, ToolWindowWords.DeleteFeed, () => IdeErrors.Observe(DeleteAsync(file, feed)));
        ToolButtons.Grey(edit, file.ReadOnly ? MachineWide : null);
        ToolButtons.Grey(delete, file.ReadOnly ? MachineWide : null);
        Add(row, edit, 4);
        Add(row, delete, 5);
        if (effective is null)
        {
            ListRow.Dim(row, true);
            ShownWords.Set(row, ToolTip.TipProperty, ToolWindowWords.FeedNotUsed);
        }
        return row;
    }

    private Control SummaryRow(FeedSource feed)
    {
        Words from = feed.DefinedIn is { } file ? Words.Verbatim(RecentRow.Home(file)) : ToolWindowWords.FromEnvironment;
        Grid line = new() { ColumnDefinitions = new ColumnDefinitions("170,*,Auto") };
        ListRow.Dim(line, !feed.Enabled);
        Add(line, new TextBlock { Text = feed.Name, TextTrimming = TextTrimming.CharacterEllipsis }, 0);
        Add(line, new TextBlock { Classes = { StyleClasses.Muted }, Text = feed.Source, TextTrimming = TextTrimming.PathSegmentEllipsis }, 1);
        Add(line, new TextBlock { Classes = { StyleClasses.Muted }, [ShownWords.TextProperty] = feed.Enabled ? null : ToolWindowWords.FeedDisabled, Margin = new Thickness(Gaps.Wide, 0, 0, 0) }, 2);
        string enabled = feed.Enabled ? "true" : "false";
        Words said = feed.Credentials is { } held ? ToolWindowWords.FeedFromWith(enabled, from, Words.Verbatim(held.Username)) : ToolWindowWords.FeedFrom(enabled, from);
        ShownWords.Set(line, ToolTip.TipProperty, feed.Withheld is { } withheld ? ToolWindowWords.FeedWithheld(said, withheld) : said);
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
        (IReadOnlyList<string> Lost, IReadOnlyList<(string Pattern, IReadOnlyList<string> Feeds)> Reassigned) affected;
        try
        {
            PackageSourceSet loaded = sources;
            affected = await BackgroundWork.Run(() => loaded.PatternsLosingFeed(file.Path, feed.Name));
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException or XmlException or InvalidOperationException or NuGet.Configuration.NuGetConfigurationException)
        {
            ShowWriteProblem(failed);
            return;
        }
        StackPanel moved = new() { Spacing = Gaps.Tight };
        FormRows.Scope(moved);
        if (affected.Lost.Count > 0)
        {
            moved.Children.Add(Row(ToolWindowWords.PackagesWithNoFeed, affected.Lost));
        }
        foreach (IGrouping<string, (string Pattern, IReadOnlyList<string> Feeds)> taken in affected.Reassigned.GroupBy(r => string.Join('\n', r.Feeds), StringComparer.Ordinal))
        {
            moved.Children.Add(Row(ToolWindowWords.PackagesNowFrom(Plural.Listed(Words.Names(taken.First().Feeds))), [.. taken.Select(r => r.Pattern)]));
        }
        ConfirmDialog confirm = new(ToolWindowWords.DeletingFeed, ToolWindowWords.DeleteFeedQuestion(feed.Name), ToolWindowWords.DeleteFeed,
            detail: moved.Children.Count == 0 ? null : moved);
        if (await confirm.ShowDialog<bool>(window))
        {
            await WriteAsync([file.Path], () => NuGetConfigEditor.Remove(file.Path, feed.Name), ToolWindowWords.DeleteFeed);
        }
    }

    /// <summary>A row of the delete question: what becomes of some packages, and the patterns naming them, the label at
    /// their first line where they wrap.</summary>
    private static Grid Row(Words label, IReadOnlyList<string> patterns)
    {
        Grid row = FormRows.Of(label, DialogFooter.Paragraph(FewNames.Of(patterns)), out TextBlock name);
        name.VerticalAlignment = VerticalAlignment.Top;
        return row;
    }

    private async Task<FeedEdit?> AskAsync(FeedDialog dialog) =>
        TopLevel.GetTopLevel(this) is Window window && await dialog.ShowDialog<bool>(window) ? dialog.Result : null;

    /// <summary>Writes the change to <paramref name="paths"/> off the window's thread, then, once they have landed (saying
    /// meanwhile which another program holds), has the window take those open into its editors and reads the sources
    /// again; a file that will not take it says why under the tab.</summary>
    private async Task WriteAsync(IReadOnlyList<string> paths, Action change, Words? undoName = null)
    {
        problem.IsVisible = false;
        try
        {
            if (owner.Packages.SaveFirst is { } save && await save(null, CancellationToken.None) is { } unsaved)
            {
                throw new RefusedException(unsaved);
            }
            using Editors.CommandHistory.Recording? recording = undoName is null ? null : owner.Packages.Commands?.RecordWrites(undoName);
            if (recording is not null)
            {
                foreach (string path in paths)
                {
                    recording.Watch(path);
                }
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
            ShowWriteProblem(failed);
        }
        owner.Packages.Wrote(paths);
        await owner.ReloadSourcesAsync();

        void Waiting(Words said)
        {
            ShownWords.Set(problem, TextBlock.TextProperty, said);
            problem.IsVisible = true;
        }
    }

    private void ShowWriteProblem(Exception failed)
    {
        ShownWords.Set(problem, TextBlock.TextProperty, ToolWindowWords.ChangeNotWritten(RefusedException.Of(failed)));
        problem.IsVisible = true;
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
        TextBlock folder = ListRow.BesideText();
        ShrinkingRow path = new() { Children = { name, folder } };
        Grid line = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Height = ListRow.Height };
        Add(line, icon, 0);
        Add(line, path, 1);
        Add(line, place, 2);
        return line.Showing<ConfigFile>(file =>
        {
            ShownWords.Set(place, TextBlock.TextProperty, file.Place switch
            {
                ConfigPlace.Solution => ToolWindowWords.PlaceSolution,
                ConfigPlace.Folder => ToolWindowWords.PlaceFolder,
                ConfigPlace.User => ToolWindowWords.PlaceUser,
                _ => ToolWindowWords.PlaceMachine,
            });
            name.Text = Path.GetFileName(file.Path);
            folder.Text = RecentRow.Home(Path.GetDirectoryName(file.Path) ?? string.Empty);
            ShownWords.Set(line, ToolTip.TipProperty, Words.Verbatim(file.Path));
        });
    }

    private static void Add(Grid grid, Control control, int column)
    {
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
    }

    private static TextBlock Title(Words text, Thickness margin) => new() { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = text, Margin = margin, VerticalAlignment = VerticalAlignment.Center };


    private static TextBlock Error(Words text)
    {
        TextBlock error = new WrappingWords { [ShownWords.TextProperty] = text };
        error.Classes.Add(StyleClasses.Error);
        return error;
    }

    /// <summary>A property's line: its name in a column as wide as the widest name of the file's properties in the language in
    /// force (at least as wide as before), its value after it.</summary>
    private static Control Property(Words name, string? value)
    {
        Grid row = new() { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = PropertyNames, MinWidth = 170 }, new ColumnDefinition(GridLength.Star) } };
        Add(row, new TextBlock { [ShownWords.TextProperty] = name, Margin = new Thickness(0, 0, Gaps.Wide, 0) }, 0);
        Add(row, value is null ? MutedText.Wrapped(ToolWindowWords.NotSet) : new TextBlock { Text = value, TextTrimming = TextTrimming.CharacterEllipsis }, 1);
        return row;
    }
}
