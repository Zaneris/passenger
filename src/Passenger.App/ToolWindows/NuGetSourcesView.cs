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
        else
        {
            details.Children.Add(FeedsTable.Summary(sources.Feeds));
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
        FeedsTable feeds = new();
        feeds.Set([.. file.Feeds.Select(feed => sources.Feeds.FirstOrDefault(f => f.Name.Equals(feed.Name, StringComparison.OrdinalIgnoreCase) && f.DefinedIn is { } from && Core.PathNames.Same(from, file.Path)) is { } used
                ? (feed, true, used.Enabled) : (feed, false, !feed.DisabledHere))],
            file.ReadOnly ? MachineWide : null,
            (feed, enabled) => IdeErrors.Observe(SetEnabledAsync(file, feed.Name, enabled)),
            feed => IdeErrors.Observe(EditAsync(file, feed)),
            feed => IdeErrors.Observe(DeleteAsync(file, feed)));
        details.Children.Add(feeds);
        if (file.Clears)
        {
            details.Children.Add(MutedText.Wrapped(ToolWindowWords.ClearsHere));
        }
        details.Children.Add(Title(ToolWindowWords.PropertiesTitle, new Thickness(0, Gaps.Wide, 0, Gaps.Hair)));
        // Its labels fitting their words in one column, as a question's rows of what it is about do.
        details.Children.Add(FormRows.Asked(Property(ToolWindowWords.GlobalPackagesFolder, file.GlobalPackagesFolder), Property(ToolWindowWords.RepositoryPath, file.RepositoryPath)));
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
        }, enabled ? ToolWindowWords.EnableFeedCommand(name) : ToolWindowWords.DisableFeedCommand(name));
    }

    private async Task AddAsync(ConfigFile file)
    {
        if (await AskAsync(new FeedDialog(file, null)) is { } added)
        {
            await WriteAsync([file.Path], () => NuGetConfigEditor.Add(file.Path, added), ToolWindowWords.AddFeed);
        }
    }

    private async Task EditAsync(ConfigFile file, ConfigFeed feed)
    {
        if (await AskAsync(new FeedDialog(file, feed)) is { } edited)
        {
            await WriteAsync([file.Path], () => NuGetConfigEditor.Update(file.Path, feed.Name, edited), ToolWindowWords.EditFeedCommand(feed.Name));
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
        // What becomes of the feed's packages, each a row of the patterns naming them.
        List<AskedRow> moved = [];
        if (affected.Lost.Count > 0)
        {
            moved.Add(new(ToolWindowWords.PackagesWithNoFeed, FewNames.Of(affected.Lost)));
        }
        foreach (IGrouping<string, (string Pattern, IReadOnlyList<string> Feeds)> taken in affected.Reassigned.GroupBy(r => string.Join('\n', r.Feeds), StringComparer.Ordinal))
        {
            moved.Add(new(ToolWindowWords.PackagesNowFrom(Plural.Listed(Words.Names(taken.First().Feeds))), FewNames.Of([.. taken.Select(r => r.Pattern)])));
        }
        ConfirmDialog confirm = new(ToolWindowWords.DeletingFeed, ToolWindowWords.DeleteFeedQuestion(feed.Name), ToolWindowWords.DeleteFeed,
            detail: moved.Count == 0 ? null : FormRows.Asked(moved)) { Lasting = false };
        if (await confirm.AskAsync(window))
        {
            await WriteAsync([file.Path], () => NuGetConfigEditor.Remove(file.Path, feed.Name), ToolWindowWords.DeleteFeed);
        }
    }

    private async Task<FeedEdit?> AskAsync(FeedDialog dialog) =>
        TopLevel.GetTopLevel(this) is Window window && await dialog.ShowDialog<bool>(window) ? dialog.Result : null;

    /// <summary>Writes the change to <paramref name="paths"/> off the window's thread as one command of Undo, then, once they have landed (saying
    /// meanwhile which another program holds), has the window take those open into its editors and reads the sources
    /// again; a file that will not take it says why under the tab.</summary>
    private async Task WriteAsync(IReadOnlyList<string> paths, Action change, Words undoName)
    {
        problem.IsVisible = false;
        try
        {
            if (owner.Packages.SaveFirst is { } save && await save(null, CancellationToken.None) is { } unsaved)
            {
                throw new RefusedException(unsaved);
            }
            using Editors.CommandHistory.Recording? recording = owner.Packages.Commands?.RecordWrites(undoName);
            foreach (string path in paths)
            {
                recording?.Watch(path);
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
        TextBlock folder = ListRow.BesideText(path: true);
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

    /// <summary>A setting of the file's: its value, or muted that it is not set.</summary>
    private static AskedRow Property(Words name, string? value) =>
        value is null ? new(name, ToolWindowWords.NotSet, StyleClasses.Muted) : new(name, Words.Verbatim(value));
}
