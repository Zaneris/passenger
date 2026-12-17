using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.App.Settings;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.App.Run;

/// <summary>What an export of a Unity project takes, read off the window's thread as its dialog opens: the editor of the
/// project's version and what it builds of each platform (<see cref="UnityPlatforms.Of"/>), the scenes of the project's build
/// list; or why no export can run (no editor of the project's version).</summary>
public sealed record UnityExportRead(string? Version, string? Editor, IReadOnlyList<UnityPlatformSupport> Platforms, IReadOnlyList<UnityBuildScene> Scenes, Words? Problem);

/// <summary>Publish of a Unity project: the platform (each Unity builds a player for, one whose player runs on no CoreCLR or
/// whose build support is not installed refused in words as the dialog opens), the scenes of the project's build list in
/// their order (Up and Down move the one chosen, each checked to build), a development build or not, the output folder (from
/// the project's), and what starts once it is built where the player runs on this machine: nothing, Run or Debug, as the
/// project's Unity Player configuration runs or debugs it (Debug a development build's alone). Export closes with the export
/// to run, greyed with why while it cannot.</summary>
public sealed class UnityExportDialog : IdeWindow
{
    private readonly string project;
    private readonly string name;
    private readonly Func<Task<UnityExportRead>> read;
    private readonly ComboBox platformBox = new FormDropDown { ItemsSource = UnityPlatforms.All.Select(p => p.Name).ToArray() };
    private readonly TextBlock platformNote = FormRows.Note();
    private readonly ObservableCollection<CheckChoice> scenes = [];
    private readonly ListBox sceneList;
    private readonly CheckBox developmentBox = new() { [ShownWords.ContentProperty] = LaunchWords.DevelopmentBuild };
    private readonly TextBox folderBox = new();
    private readonly TextBlock destination = FormRows.Note(path: true);
    private readonly ComboBox onceBox = new FormDropDown { ItemsSource = DropDown.Choices([LaunchWords.OnceNothing, LaunchWords.OnceRun, LaunchWords.OnceDebug]) };
    private readonly TextBlock editorNote = FormRows.Note(path: true);
    private readonly TextBlock problem = new WrappingWords { VerticalAlignment = VerticalAlignment.Center };
    private readonly Button export = DialogFooter.Default(LaunchWords.ExportButton);
    private UnityExportRead? found;

    /// <summary>The scenes the last export took, in its order, which the list opens on; null for the build's own list.</summary>
    private readonly IReadOnlyList<string>? kept;

    /// <summary>The folder as the platform's default put it, which a change of platform moves while nobody typed another.</summary>
    private string? defaulted;

    /// <summary>What the person chose to start once built, which a platform of another system greys at Nothing and its
    /// own platform gives back.</summary>
    private UnityAfterExport wanted;

    /// <param name="last">The export this project's dialog closed with last, whose choices it opens on; null for the
    /// platform of this machine, a development build to the platform's folder under Builds, nothing started once built.</param>
    /// <param name="read">What the export takes, read as the dialog opens.</param>
    public UnityExportDialog(string project, UnityExportRequest? last, Func<Task<UnityExportRead>> read)
    {
        FormRows.Scope(this);
        this.project = project;
        name = Path.GetFileName(project);
        this.read = read;
        ShownWords.Set(this, TitleProperty, LaunchWords.ExportTitle(name));
        DialogWidths.Fix(this, DialogWidths.Form);
        problem.Classes.Add(StyleClasses.Error);
        UnityPlatform first = last?.Platform ?? UnityPlatforms.All.First(p => p.RunsHere);
        platformBox.SelectedIndex = UnityPlatforms.All.ToList().IndexOf(first);
        developmentBox.IsChecked = last?.Development ?? true;
        wanted = last?.Then ?? UnityAfterExport.Nothing;
        onceBox.SelectedIndex = (int)wanted;
        kept = last?.Scenes;
        string folder = last is null ? PathNames.Relative(UnityPlatforms.DefaultFolder(project, first), project) ?? string.Empty
            : PathNames.Relative(last.Folder, project) ?? last.Folder;
        defaulted = last is null ? folder : null;
        folderBox.Text = folder;
        sceneList = CheckRows.List(scenes, () => Chosen());
        Button up = ToolButtons.Of(IconKeys.ArrowUp, SettingsWords.MoveUp, () => Move(-1));
        Button down = ToolButtons.Of(IconKeys.ArrowDown, SettingsWords.MoveDown, () => Move(1));
        DockPanel sceneRows = new() { Children = { new StackPanel { Orientation = Orientation.Vertical, Spacing = Gaps.Hair, Margin = new Avalonia.Thickness(Gaps.Normal, 0, 0, 0), Children = { up, down } }, new Border { Classes = { StyleClasses.Framed }, ClipToBounds = true, MaxHeight = 200, Child = sceneList } } };
        DockPanel.SetDock(sceneRows.Children[0], Dock.Right);
        export.Click += (_, _) => Chosen();
        platformBox.SelectionChanged += (_, _) =>
        {
            if (Platform is { } chosen && defaulted is not null && folderBox.Text == defaulted)
            {
                defaulted = PathNames.Relative(UnityPlatforms.DefaultFolder(project, chosen), project) ?? string.Empty;
                TypedText.Set(folderBox, defaulted);
            }
            Paint();
        };
        TypedText.Hear(folderBox, Paint);
        developmentBox.IsCheckedChanged += (_, _) => Paint();
        onceBox.SelectionChanged += (_, _) =>
        {
            if (onceBox.IsEnabled)
            {
                wanted = Then;
            }
            Paint();
        };
        StackPanel fields = new()
        {
            Spacing = FormRows.Between,
            Children =
            {
                FormRows.Of(LaunchWords.PlatformLabel, platformBox, [platformNote]),
                FormRows.Of(LaunchWords.ScenesLabel, sceneRows, top: true),
                FormRows.Of(null, developmentBox),
                FormRows.Of(LaunchWords.OutputFolderLabel, BrowseRow.Of(folderBox, BrowseAsync), [destination]),
                FormRows.Of(LaunchWords.OnceBuiltLabel, onceBox),
            },
        };
        Content = DialogFooter.Headed(LaunchWords.ExportWithUnity(name), editorNote, fields, DialogFooter.OkCancel(export, () => Close(null), problem));
        Opened += (_, _) => IdeErrors.Observe(ReadAsync());
        Paint();
    }

    /// <summary>The platform chosen.</summary>
    public UnityPlatform? Platform => platformBox.SelectedIndex is int index and >= 0 && index < UnityPlatforms.All.Count ? UnityPlatforms.All[index] : null;

    /// <summary>Chooses a platform by its name; false where none is so named.</summary>
    public bool Choose(string platform)
    {
        int at = UnityPlatforms.All.ToList().FindIndex(p => p.Name == platform);
        platformBox.SelectedIndex = at;
        return at >= 0;
    }

    /// <summary>The scenes listed, in their order, each with whether it is checked.</summary>
    public IReadOnlyList<(string Scene, bool Chosen)> Scenes => [.. scenes.Select(s => (s.Name, s.IsChosen))];

    /// <summary>The scene list, whose rows a person checks and orders.</summary>
    public ListBox SceneList => sceneList;

    public CheckBox DevelopmentBox => developmentBox;

    public TextBox FolderBox => folderBox;

    /// <summary>What starts once the player is built: nothing, Run or Debug.</summary>
    public ComboBox OnceBox => onceBox;

    /// <summary>What starts once the player is built: as chosen, Nothing where the player runs on another system.</summary>
    public UnityAfterExport Then => onceBox.SelectedIndex is int index and >= 0 and <= (int)UnityAfterExport.Debug ? (UnityAfterExport)index : UnityAfterExport.Nothing;

    /// <summary>Why Export is greyed, null while it is not.</summary>
    public string? Problem => problem.Text is { Length: > 0 } said ? said : null;

    /// <summary>What it says under the platform of the player Unity builds.</summary>
    public string PlatformSaid => platformNote.Text ?? string.Empty;

    /// <summary>What the export takes has been read, each platform judged.</summary>
    public bool IsRead => found is not null;

    private async Task ReadAsync()
    {
        found = await read();
        // The scenes the last export took first, in its order and checked, then the rest of the build's list unchecked.
        IEnumerable<(string Path, bool Chosen)> listed = kept is null ? found.Scenes.Select(s => (s.Path, s.Enabled))
            : kept.Where(k => found.Scenes.Any(s => s.Path == k)).Select(k => (k, true)).Concat(found.Scenes.Where(s => !kept.Contains(s.Path, StringComparer.Ordinal)).Select(s => (s.Path, false)));
        foreach ((string path, bool chosen) in listed)
        {
            CheckChoice choice = new(path, Words.Verbatim(string.Empty), chosen, path);
            choice.PropertyChanged += (_, _) => Paint();
            scenes.Add(choice);
        }
        sceneList.SelectedIndex = scenes.Count > 0 ? 0 : -1;
        ShownWords.Set(editorNote, TextBlock.TextProperty, found.Editor is { } editor ? Words.Verbatim(PathNames.Shown(editor, null)) : null);
        Paint();
    }

    private void Move(int step)
    {
        int at = sceneList.SelectedIndex;
        int to = at + step;
        if (at < 0 || to < 0 || to >= scenes.Count)
        {
            return;
        }
        scenes.Move(at, to);
        sceneList.SelectedIndex = to;
    }

    private async Task BrowseAsync()
    {
        if (await Pickers.FolderAsync(this, LaunchWords.OutputFolderLabel, Path.Combine(project, folderBox.Text ?? string.Empty)) is { } picked)
        {
            TypedText.Set(folderBox, PathNames.IsUnder(picked, project) ? PathNames.Relative(picked, project) ?? picked : picked);
        }
    }

    /// <summary>The output folder, whole, from the project's folder; null while none is given.</summary>
    private string? Folder => folderBox.Text?.Trim() is { Length: > 0 } typed ? PathNames.Canonical(Path.GetFullPath(typed, project)) : null;

    private void Chosen()
    {
        if (Platform is { } platform && Problem is null && found is not null && Folder is { } folder)
        {
            Close(new UnityExportRequest(project, platform, [.. scenes.Where(s => s.IsChosen).Select(s => s.Name)], developmentBox.IsChecked == true, folder, Then));
        }
    }

    private void Paint()
    {
        UnityPlatform? platform = Platform;
        UnityPlatformSupport? support = platform is null ? null : found?.Platforms.FirstOrDefault(p => p.Platform == platform);
        Words? refused = support is null || found?.Version is not { } version ? null : Refusals.UnityPlayerRefused(support, version);
        ShownWords.Set(platformNote, TextBlock.TextProperty, found is null ? LaunchWords.ReadingUnityPlatforms
            : support is { Support: UnityPlayerSupport.Builds } && platform is not null ? LaunchWords.UnityBuildsPlayer(version: found.Version ?? string.Empty, platform: platform.Name)
            : null);
        ToolButtons.Grey(onceBox, platform is { RunsHere: false } elsewhere ? LaunchWords.RunsElsewhere(elsewhere.Name) : null);
        // Greyed, the box shows what is in force there; its own platform's choice comes back.
        int shown = (int)(onceBox.IsEnabled ? wanted : UnityAfterExport.Nothing);
        if (onceBox.SelectedIndex != shown)
        {
            onceBox.SelectedIndex = shown;
        }
        ShownWords.Set(destination, TextBlock.TextProperty, Folder is { } folder && platform is not null
            ? LaunchWords.ExportsTo(PathNames.Shown(UnityPlatforms.OutputIn(folder, platform, name), null)) : null);
        Words? unexported = found?.Problem
            ?? refused
            ?? (found is not null && !scenes.Any(s => s.IsChosen) ? LaunchWords.ChooseScene : null)
            ?? (Folder is null ? LaunchWords.GiveExportFolder : null)
            ?? (Then == UnityAfterExport.Debug && developmentBox.IsChecked != true ? LaunchWords.DebugNeedsDevelopment : null);
        ShownWords.Set(problem, TextBlock.TextProperty, unexported);
        ToolButtons.Grey(export, unexported ?? (found is null ? LaunchWords.ReadingUnityPlatforms : null));
    }
}
