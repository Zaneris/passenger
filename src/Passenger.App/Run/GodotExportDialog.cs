using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.App.Run;

/// <summary>The Godot found as an export takes it, read off the window's thread: its templates' version ("4.7.2.stable.mono")
/// and their folder, or why no export can run (no Godot, one that cannot run the project).</summary>
public sealed record GodotExportGodot(string? Version, string? Templates, Words? Problem)
{
    /// <summary>Why its export would build and carry no C# of the project; null where it would, or the project is GDScript
    /// alone (<see cref="GodotExportPlan.UnbuiltOf"/>).</summary>
    public Words? Unbuilt { get; init; }
}

/// <summary>Publish of a Godot project: its export_presets.cfg's presets, the one chosen exported as a release or a debug
/// build to its path (the preset's own, or another typed), with the command line Godot runs; whether the Godot found has the
/// templates the export takes, with Install Templates… from a .tpz the person picks and the link to Godot's download of
/// them, or Install Godot… where no Godot found can export (<see cref="Refusals.Mended"/>). Export closes with the export to run, greyed with why while the templates are missing or Godot's export would build
/// no C# of the game.</summary>
public sealed class GodotExportDialog : IdeWindow
{
    /// <summary>The words of a release export, the first kind offered.</summary>
    public const string Release = "Release";

    /// <summary>The words of a debug export.</summary>
    public const string Debug = "Debug";

    /// <summary>The words of the button that installs the templates from an archive.</summary>
    public const string InstallWords = "Install Templates…";

    private readonly string folder;
    private readonly IReadOnlyList<GodotPreset> presets;
    private readonly Func<Task<GodotExportGodot>> read;
    private readonly Func<IReadOnlyList<GodotPreset>, Task<bool>> install;
    private readonly Func<Task<bool>> installGodot;
    private readonly Action<Uri> browse;
    private readonly ComboBox presetBox = new FormDropDown();
    private readonly ComboBox kindBox = new FormDropDown { ItemsSource = new[] { Release, Debug }, SelectedIndex = 0 };
    private readonly TextBox pathBox = new();
    private readonly TextBlock destination = FormRows.Note(path: true);
    private readonly TextBlock platform = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock templates = new WrappingWords { VerticalAlignment = VerticalAlignment.Center };
    private readonly Button installButton = new() { Content = InstallWords };
    private readonly Button installGodotButton = new() { [ShownWords.ContentProperty] = ActionTitles.InstallGodot };
    private readonly Button download = new() { Classes = { StyleClasses.Link }, [ShownWords.ContentProperty] = LaunchWords.GodotTemplatesDownload, Margin = new Thickness(Gaps.Wide, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock command = FormRows.Note();
    private readonly TextBlock problem = new WrappingWords { VerticalAlignment = VerticalAlignment.Center };
    private readonly Button export = DialogFooter.Default(LaunchWords.ExportButton);
    private GodotExportGodot? godot;
    private bool installing;

    /// <param name="read">The Godot found, read again after an install.</param>
    /// <param name="install">The templates the presets take installed from an archive the person picks; true once installed.</param>
    /// <param name="installGodot">Install Godot run as the person asks for it; true once installed.</param>
    public GodotExportDialog(string folder, string name, IReadOnlyList<GodotPreset> presets, string? chosen, Func<Task<GodotExportGodot>> read,
        Func<IReadOnlyList<GodotPreset>, Task<bool>> install, Func<Task<bool>> installGodot, Action<Uri> browse)
    {
        FormRows.Scope(this);
        this.folder = folder;
        this.presets = presets;
        this.read = read;
        this.install = install;
        this.installGodot = installGodot;
        this.browse = browse;
        ShownWords.Set(this, TitleProperty, LaunchWords.ExportTitle(name));
        DialogWidths.Fix(this, DialogWidths.Form);
        problem.Classes.Add(StyleClasses.Error);
        presetBox.ItemsSource = presets.Select(p => p.Name).ToArray();
        presetBox.SelectedIndex = Math.Max(0, presets.ToList().FindIndex(p => p.Name == chosen));
        export.Click += (_, _) => Chosen();
        installButton.Click += (_, _) => IdeErrors.Observe(InstallAsync(() => install(presets)));
        installGodotButton.Click += (_, _) => IdeErrors.Observe(InstallAsync(installGodot));
        download.Click += (_, _) => browse(DownloadPage);
        presetBox.SelectionChanged += (_, _) =>
        {
            TypedText.Set(pathBox, Preset?.ExportPath ?? string.Empty);
            Paint();
        };
        kindBox.SelectionChanged += (_, _) => Paint();
        pathBox.Text = Preset?.ExportPath ?? string.Empty;
        TypedText.Hear(pathBox, Paint);
        StackPanel fields = new()
        {
            Spacing = FormRows.Between,
            Children =
            {
                FormRows.Of(LaunchWords.PresetLabel, presetBox),
                FormRows.Of(LaunchWords.PlatformLabel, platform),
                FormRows.Of(LaunchWords.ExportKindLabel, kindBox),
                FormRows.Of(LaunchWords.PathLabel, pathBox, [destination]),
                FormRows.Of(LaunchWords.TemplatesLabel, templates),
                FormRows.Of(null, new StackPanel { Orientation = Orientation.Horizontal, Children = { installButton, installGodotButton, download } }),
            },
        };
        Content = DialogFooter.Headed(LaunchWords.ExportWithGodot(name), command, fields, DialogFooter.OkCancel(export, () => Close(null), problem));
        Opened += (_, _) => IdeErrors.Observe(ReadAsync());
        Paint();
    }

    /// <summary>The preset chosen; null while the project has none.</summary>
    public GodotPreset? Preset => presetBox.SelectedIndex is int index and >= 0 && index < presets.Count ? presets[index] : null;

    /// <summary>Whether a debug export is chosen.</summary>
    public bool IsDebug => kindBox.SelectedIndex == 1;

    /// <summary>Why Export is greyed, null while it is not.</summary>
    public string? Problem => problem.Text is { Length: > 0 } said ? said : null;

    /// <summary>What it says of the templates.</summary>
    public string TemplatesSaid => templates.Text ?? string.Empty;

    /// <summary>The Godot found has been read, the templates said.</summary>
    public bool IsRead => godot is not null && !installing;

    /// <summary>Where Godot offers its export templates for download, its archive of releases.</summary>
    private Uri DownloadPage
    {
        get
        {
            string[] words = (godot?.Version ?? string.Empty).Split('.');
            words = words is [.., "mono"] ? words[..^1] : words;
            return new Uri(words.Length >= 3 ? $"https://godotengine.org/download/archive/{string.Join('.', words[..^1])}-{words[^1]}/" : "https://godotengine.org/download/archive/");
        }
    }

    private async Task ReadAsync()
    {
        godot = await read();
        Paint();
    }

    /// <summary>The templates or Godot installed, then the Godot found read again.</summary>
    private async Task InstallAsync(Func<Task<bool>> installed)
    {
        installing = true;
        Paint();
        try
        {
            if (await installed())
            {
                godot = await read();
            }
        }
        finally
        {
            installing = false;
            Paint();
        }
    }

    private void Chosen()
    {
        if (Preset is { } preset && Problem is null && !installing)
        {
            string path = pathBox.Text?.Trim() ?? string.Empty;
            Close(new GodotExportRequest(folder, preset.Name, IsDebug, path == preset.ExportPath ? null : path));
        }
    }

    private void Paint()
    {
        GodotPreset? preset = Preset;
        platform.Text = preset?.Platform ?? string.Empty;
        string path = pathBox.Text?.Trim() ?? string.Empty;
        string? output = path.Length == 0 ? null : GodotResPaths.Globalized(folder, path);
        ShownWords.Set(destination, TextBlock.TextProperty, output is null ? null : LaunchWords.ExportsTo(PathNames.Shown(output, null)));
        ShownWords.Set(command, TextBlock.TextProperty, preset is null ? null
            : Words.Verbatim($"godot {GodotExecutables.Headless} --path {Word(folder)} {(IsDebug ? "--export-debug" : "--export-release")} {Word(preset.Name)} {Word(output ?? path)}"));
        IReadOnlyList<string> missing = preset is not null && godot is { Problem: null } found ? GodotExports.Missing(preset, IsDebug, found.Templates, File.Exists, folder) : [];
        ShownWords.Set(templates, TextBlock.TextProperty, installing ? LaunchWords.Installing
            : godot is null ? LaunchWords.LookingForTemplates
            : godot.Problem is { } none ? none
            : missing.Count == 0 ? godot.Templates is { } at ? LaunchWords.TemplatesInstalledIn(godot.Version ?? string.Empty, PathNames.Shown(at, null)) : LaunchWords.TemplatesInstalled(godot.Version ?? string.Empty)
            : godot.Templates is { } where ? LaunchWords.TemplatesMissingIn(godot.Version ?? string.Empty, Plural.Listed(Words.Names(missing)), PathNames.Shown(where, null))
            : LaunchWords.TemplatesMissing(godot.Version ?? string.Empty, Plural.Listed(Words.Names(missing))));
        ToolButtons.Grey(installButton, installing ? Refusals.UnderWay : godot is null ? LaunchWords.LookingForTemplates : godot.Problem);
        bool noGodot = godot?.Problem is { } lacking && Refusals.MendedBy(lacking) == AppActions.InstallGodot;
        installGodotButton.IsVisible = noGodot;
        installButton.IsVisible = !noGodot;
        ToolButtons.Grey(installGodotButton, installing ? Refusals.UnderWay : null);
        download.IsVisible = godot is { Problem: null } && missing.Count > 0;
        Words? unexported = presets.Count == 0 ? LaunchWords.NoExportPresets(GodotExports.FileName, Godot.GodotEditorPlaces.Export)
            : path.Length == 0 ? LaunchWords.GiveExportFile
            : godot is { Problem: { } cannot } ? cannot
            : godot is { Unbuilt: { } unbuilt } && preset is not null ? BuildWords.CannotExport(preset.Name, unbuilt)
            : missing.Count > 0 ? LaunchWords.InstallTemplatesFirst(preset!.Name)
            : null;
        ShownWords.Set(problem, TextBlock.TextProperty, unexported);
        ToolButtons.Grey(export, unexported ?? (installing ? Refusals.UnderWay : godot is null ? LaunchWords.LookingForTemplates : null));

        // A word as a command line shows it, in quotes where it holds a space.
        static string Word(string word) => word.Contains(' ', StringComparison.Ordinal) ? $"\"{word}\"" : word;
    }
}
