using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.App.Godot;

/// <summary>An editor group's Godot project page: a bar over the editor of a project.godot (its Project and Text) and the
/// page laid over the editor while it shows: the Godot found, the main scene, the autoloads, the input map, the export
/// presets and their templates, the plugins, Godot's script editor and the layers, each row leading to its line or its file;
/// a plugin enabled or disabled from its box, and the main scene, the input map's actions and events, an autoload's kind
/// and the layers' names changed from their rows (<see cref="GodotPageEdits"/>).</summary>
public sealed class GodotPageViewer
{
    /// <summary>The page or the text, the page's key true.</summary>
    private readonly Segments<bool> shows = new();
    private readonly TextBlock said = new() { Classes = { StyleClasses.Muted, StyleClasses.Caption }, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly StackPanel content = new() { Classes = { StyleClasses.NotesPage } };
    private GodotPageFile? file;
    private GodotPageFacts? painted;

    public GodotPageViewer()
    {
        shows.Add(true, GodotWording.PageChoice, "ShowGodotPage");
        shows.Add(false, GodotWording.TextChoice, "ShowGodotText");
        Bar = ToolWindows.ToolBars.OverEditor(new DockPanel
        {
            Margin = new Thickness(Gaps.Normal, 0),
            Children =
            {
                new Border { [DockPanel.DockProperty] = Dock.Right, Child = said, Margin = new Thickness(Gaps.Wide, 0, 0, 0) },
                shows,
            },
        });
        Bar.IsVisible = false;
        shows.Chosen += (_, page) => Choose(page);
        Body = new ScrollViewer
        {
            Classes = { StyleClasses.Notes },
            Focusable = true,
            IsVisible = false,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = content,
        };
    }

    /// <summary>The bar over the editor, shown for a project.godot whether its page or its text shows.</summary>
    public Border Bar { get; }

    /// <summary>The page, laid over the editor while it shows.</summary>
    public ScrollViewer Body { get; }

    /// <summary>The file shown, null while the group shows no project.godot.</summary>
    public GodotPageFile? File => file;

    /// <summary>Whether the page, not the editor under it, is what the group shows.</summary>
    public bool ShowsPage => file is { ShowsPage: true };

    /// <summary>Raised as the page or the text is chosen from the bar, for the group to move the focus.</summary>
    public event EventHandler? Switched;

    public void Show(GodotPageFile shown)
    {
        if (shown != file)
        {
            Hide();
            file = shown;
            file.Changed += OnChanged;
        }
        Paint();
        file.Follow();
    }

    /// <summary>Shows no page: the bar and the page hidden.</summary>
    public void Hide()
    {
        if (file is null)
        {
            return;
        }
        file.Changed -= OnChanged;
        file = null;
        Bar.IsVisible = false;
        Body.IsVisible = false;
    }

    /// <summary>The text's caret taken to a place in it: the text shows, as the place asked for is a line of it.</summary>
    public void Reveal()
    {
        if (file is { ShowsPage: true } shown)
        {
            shown.Show(false);
            Switched?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnChanged(object? sender, EventArgs e) => Paint();

    private void Choose(bool showPage)
    {
        file?.Show(showPage);
        Paint();
        Switched?.Invoke(this, EventArgs.Empty);
    }

    private void Paint()
    {
        if (file is null)
        {
            return;
        }
        Bar.IsVisible = true;
        Body.IsVisible = file.ShowsPage;
        shows.Choice = file.ShowsPage;
        ShownWords.Set(said, TextBlock.TextProperty, file.IsReading ? GodotWording.Reading : null);
        if (file.Facts is { } facts && !ReferenceEquals(facts, painted))
        {
            painted = facts;
            Render(facts);
        }
        else if (file.Facts is null && painted is not null)
        {
            painted = null;
            content.Children.Clear();
        }
    }

    private void Render(GodotPageFacts facts)
    {
        GodotProjectPages pages = file!.Pages;
        string project = Path.Combine(facts.Folder, GodotProject.FileName);
        string presets = Path.Combine(facts.Folder, GodotExports.FileName);
        Vector scrolled = Body.Offset;
        // A row's box or link taken away with the rows leaves the keys on the page, not on nothing.
        bool keys = Body.IsKeyboardFocusWithin;
        content.Children.Clear();
        content.Children.Add(new StackPanel
        {
            Children =
            {
                new WrappingWords { Classes = { StyleClasses.NotesTitle }, Text = facts.Name ?? Path.GetFileName(facts.Folder) },
                new WrappingWords { Classes = { StyleClasses.NotesSubtitle }, [ShownWords.TextProperty] = GodotWording.ProjectIn(PathNames.Shown(facts.Folder, null)) },
            },
        });

        Section(GodotWording.GodotSection, [Row(Said(facts.Godot), null, null)]);

        // A main scene project.godot names by its uid is shown by its res:// path.
        Section(GodotWording.MainSceneSection, [facts.MainScene is ({ } res, int line, { } scene)
            ? Row(Link(facts.Scenes.FirstOrDefault(s => s.Uid == res)?.Res ?? res, () => pages.Open(scene)),
                Link(Core.Words.Verbatim(string.Create(CultureInfo.InvariantCulture, $"{GodotProject.FileName}:{line + 1}")), () => pages.GoTo(project, line)), null)
            : facts.MainScene is ({ } missing, int at, null)
                ? Row(Said(missing), Link(GodotWording.NotThere(string.Create(CultureInfo.InvariantCulture, $"{GodotProject.FileName}:{at + 1}")), () => pages.GoTo(project, at)), null)
                : Empty(GodotWording.NamesNoMainScene(GodotProject.FileName)), .. MainSceneChoice(facts)]);

        Section(GodotWording.AutoloadsSection, facts.Autoloads.Count == 0 ? [Empty(GodotWording.NoAutoloads)]
            : [.. facts.Autoloads.Select(a => Row(Link(a.Name, () => pages.GoTo(project, a.Line)), Autoload(a, pages),
                Link(a.Global ? MakeNodeWords : MakeGlobalWords, () => Ask(facts.Folder, GodotPageEdits.Autoload(a, !a.Global)))))]);

        Section(GodotWording.InputMapSection, [.. facts.Actions.Count == 0 ? [Empty(GodotWording.NoInputActions)] : facts.Actions.SelectMany(a => Action(facts.Folder, project, a)),
            .. ActionMaking(facts)]);

        Section(GodotWording.ExportPresetsSection, facts.Presets.Count == 0 ? [Empty(GodotWording.NoExportPresets(GodotExports.FileName, GodotEditorPlaces.Export))]
            : [.. facts.Presets.Select(p => Row(Link(p.Preset.Name, () => pages.GoTo(presets, p.Preset.Line)),
                Muted(p.Preset.ExportPath is { } path ? GodotWording.PresetAt(p.Preset.Platform, path, Templates(p)) : GodotWording.Preset(p.Preset.Platform, Templates(p))),
                Link(ExportWords, () => pages.Export(facts.Folder, p.Preset.Name))))]);

        Section(GodotWording.PluginsSection, facts.Plugins.Count == 0 ? [Empty(GodotWording.NoPlugins)]
            : [.. facts.Plugins.Select(p => Row(Plugin(facts.Folder, p), Muted(Core.Words.Verbatim(string.Join(" · ", new[] { p.Version, p.Author }.OfType<string>()))),
                Link(GodotPlugins.ConfigName, () => pages.Open(p.File))))]);

        Section(GodotWording.ScriptEditorSection, [Row(Said(facts.HandOff), null, facts.HandedOff ? null : Link(pages.TitleOf(AppActions.GodotScriptEditor), () => pages.Run(AppActions.GodotScriptEditor)))]);

        Section(GodotWording.LayersSection, [.. facts.Layers.Count == 0 ? [Empty(GodotWording.NamesNoLayers(GodotProject.FileName))]
            : facts.Layers.Select(l => Row(Link(l.Name, () => pages.GoTo(project, l.Line)), Muted(GodotWording.Layer(l.Kind, l.Number)),
                Link(ClearLayerWords, () => Ask(facts.Folder, GodotPageEdits.NameLayer(l.Written, l.Number, string.Empty))))),
            LayerNaming(facts)]);
        Body.Offset = scrolled;
        if (keys)
        {
            Body.Focus();
        }
    }

    /// <summary>The words of a preset's link to its export.</summary>
    public static Words ExportWords => GodotWording.ExportLink;

    /// <summary>Whether a preset's templates are there, in words: those of each kind it lacks named.</summary>
    private static Words Templates(GodotPagePreset preset) => !preset.Checked ? GodotWording.TemplatesNotLookedFor : (preset.MissingRelease, preset.MissingDebug) switch
    {
        ([], []) => GodotWording.TemplatesInstalled,
        ([], var debug) => GodotWording.DebugTemplatesMissing(Plural.Listed(Core.Words.Names(debug))),
        (var release, []) => GodotWording.ReleaseTemplatesMissing(Plural.Listed(Core.Words.Names(release))),
        (var release, var debug) => GodotWording.TemplatesMissing(Plural.Listed(Core.Words.Names(release.Union(debug)))),
    };

    private void Section(Words title, IReadOnlyList<Control> rows)
    {
        StackPanel list = new();
        list.Children.AddRange(rows);
        content.Children.Add(new StackPanel
        {
            Spacing = Gaps.Small,
            Margin = new Thickness(0, Gaps.Normal, 0, 0),
            Children = { new TextBlock { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = title }, new Border { Classes = { StyleClasses.Framed }, Child = list } },
        });
    }

    /// <summary>A row: what it is (a link to its line or file, or words), what it says beside (a place in it a link), and
    /// what it does at its end, every row's action in that one place.</summary>
    private static Control Row(Control name, Control? detail, Control? end)
    {
        Grid row = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), MinHeight = ListRow.Height, Margin = new Thickness(Gaps.Normal, 0) };
        name.MinWidth = 180;
        name.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(name);
        if (detail is not null)
        {
            detail[Grid.ColumnProperty] = 1;
            detail.Margin = new Thickness(Gaps.Wide, 0, 0, 0);
            detail.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(detail);
        }
        if (end is not null)
        {
            end[Grid.ColumnProperty] = 2;
            end.Margin = new Thickness(Gaps.Wide, 0, 0, 0);
            end.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(end);
        }
        return row;
    }

    private static Button Link(Words words, Action follow)
    {
        Button link = new() { Classes = { StyleClasses.Link }, [ShownWords.ContentProperty] = words };
        link.Click += (_, _) => follow();
        return link;
    }

    private static TextBlock Said(Words words) => new WrappingWords { [ShownWords.TextProperty] = words };

    private static TextBlock Muted(Words words)
    {
        TextBlock muted = new() { Classes = { StyleClasses.Muted }, [ShownWords.TextProperty] = words, TextTrimming = TextTrimming.CharacterEllipsis };
        // Words cut short at the row's end are read whole over it.
        muted[ShownWords.TipProperty] = words;
        return muted;
    }

    private static Control Empty(Words words) => new EmptyState(words);

    /// <summary>What an autoload is (a global the scripts name, or a node) and what it loads, a link to the file there is.</summary>
    private static Control Autoload(GodotPageAutoload autoload, GodotProjectPages pages)
    {
        StackPanel said = new() { Orientation = Orientation.Horizontal, Spacing = Gaps.Wide };
        said.Children.Add(Muted(autoload.Global ? GodotWording.AutoloadGlobal : GodotWording.AutoloadNode));
        said.Children.Add(autoload.File is { } loaded ? Link(autoload.Res!, () => pages.Open(loaded)) : Muted(autoload.Res ?? string.Empty));
        return said;
    }

    /// <summary>A change of project.godot asked of the window for the project shown.</summary>
    private void Ask(string folder, GodotPageEdit edit)
    {
        if (file is { } shown)
        {
            IdeErrors.Observe(shown.Pages.Edit(folder, edit));
        }
    }

    /// <summary>The row that makes a scene chosen among the project's the main scene: none where the project has no scene.</summary>
    private IEnumerable<Control> MainSceneChoice(GodotPageFacts facts)
    {
        if (facts.Scenes.Count == 0)
        {
            yield break;
        }
        string? main = facts.MainScene?.Res;
        ComboBox scenes = Choice(MainSceneName, facts.Scenes, facts.Scenes.FirstOrDefault(s => s.Res == main || s.Uid == main), s => Core.Words.Verbatim(s.Res));
        bool byUid = main?.StartsWith(GodotUids.Scheme, StringComparison.Ordinal) == true;
        yield return Row(scenes, Muted(GodotWording.SceneGameStartsIn), Link(MakeMainWords, () =>
        {
            if (scenes.SelectedItem is GodotPageScene scene)
            {
                Ask(facts.Folder, GodotPageEdits.MainScene(scene, byUid));
            }
        }));
    }

    /// <summary>An input action's row, leading to its line and taking it out, and a row for each of its events taking it out.</summary>
    private IEnumerable<Control> Action(string folder, string project, GodotPageAction action)
    {
        GodotProjectPages pages = file!.Pages;
        yield return Row(Link(action.Name, () => pages.GoTo(project, action.Line)), Muted(GodotWording.Events(action.Events.Count)),
            Link(RemoveActionWords, () => Ask(folder, GodotPageEdits.RemoveAction(action))));
        for (int i = 0; i < action.Events.Count; i++)
        {
            int at = i;
            yield return Row(new TextBlock { Text = action.Events[i], Margin = new Thickness(Gaps.Group, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis }, null,
                Link(RemoveEventWords, () => Ask(folder, GodotPageEdits.RemoveEvent(action, at))));
        }
    }

    /// <summary>The rows that add an action by the name typed, and an event chosen to an action chosen.</summary>
    private IEnumerable<Control> ActionMaking(GodotPageFacts facts)
    {
        TextBox named = new() { Name = NewActionName, [ShownWords.PlaceholderTextProperty] = GodotWording.NewActionsName, [ShownWords.NameProperty] = GodotWording.NewActionsName };
        yield return Row(named, null, Link(AddActionWords, () => Ask(facts.Folder, GodotPageEdits.AddAction(named.Text ?? string.Empty))));
        if (facts.Actions.Count == 0)
        {
            yield break;
        }
        ComboBox actions = Choice(EventActionName, facts.Actions, null, a => Core.Words.Verbatim(a.Name));
        ComboBox events = Choice(NewEventName, GodotInputEvents.Givable, null, e => Core.Words.Verbatim(e));
        events.MinWidth = 180;
        yield return Row(actions, events, Link(AddEventWords, () =>
        {
            if (actions.SelectedItem is GodotPageAction action && events.SelectedItem is string given)
            {
                Ask(facts.Folder, GodotPageEdits.AddEvent(action, given));
            }
        }));
    }

    /// <summary>The row that names a layer chosen by kind and number, its numbers as many as the kind has.</summary>
    private Control LayerNaming(GodotPageFacts facts)
    {
        ComboBox kinds = Choice(LayerKindName, GodotDefinitions.LayerKinds, null, GodotChecks.LayersOf);
        ComboBox numbers = Choice(LayerNumberName, Numbers(GodotDefinitions.LayerKinds[0]), null, n => Core.Words.Verbatim(n));
        kinds.SelectionChanged += (_, _) =>
        {
            if (kinds.SelectedItem is string kind && (numbers.ItemsSource as IReadOnlyList<string>)?.Count != GodotDefinitions.LayerCount(kind))
            {
                numbers.ItemsSource = Numbers(kind);
                numbers.SelectedIndex = 0;
            }
        };
        TextBox named = new() { Name = LayerNameName, [ShownWords.PlaceholderTextProperty] = GodotWording.LayersName, MinWidth = 180, [ShownWords.NameProperty] = GodotWording.LayersName };
        return Row(kinds, new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gaps.Normal, Children = { numbers, named } }, Link(NameLayerWords, () =>
        {
            if (kinds.SelectedItem is string kind && numbers.SelectedItem is string number)
            {
                Ask(facts.Folder, GodotPageEdits.NameLayer(kind, int.Parse(number, System.Globalization.CultureInfo.InvariantCulture), named.Text ?? string.Empty));
            }
        }));

        static IReadOnlyList<string> Numbers(string kind) => [.. Enumerable.Range(1, GodotDefinitions.LayerCount(kind)).Select(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture))];
    }

    /// <summary>A list to choose from, of rows made once, the item given (else the first) chosen.</summary>
    private static ComboBox Choice<T>(string name, IReadOnlyList<T> items, T? chosen, Func<T, Words> shown)
        where T : class
    {
        ComboBox box = new ToolDropDown { Name = name, MaxDropDownHeight = 320 };
        ReusedRows.Use(box, () =>
        {
            TextBlock row = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            return row.Showing<T>(item => ShownWords.Set(row, TextBlock.TextProperty, shown(item)));
        });
        box.ItemsSource = items;
        box.SelectedItem = chosen ?? items.FirstOrDefault();
        return box;
    }

    /// <summary>The names of the page's lists and boxes that choose and name what a change writes.</summary>
    public const string MainSceneName = "GodotMainScene", NewActionName = "GodotNewAction", EventActionName = "GodotEventAction", NewEventName = "GodotNewEvent",
        LayerKindName = "GodotLayerKind", LayerNumberName = "GodotLayerNumber", LayerNameName = "GodotLayerName";

    /// <summary>The words of the main scene's link that makes the scene chosen the main scene.</summary>
    public static Words MakeMainWords => GodotWording.MakeMainSceneLink;

    /// <summary>The words of the links that add an input action and an event to one, and take each out.</summary>
    public static Words AddActionWords => GodotWording.AddActionLink;

    public static Words RemoveActionWords => GodotWording.RemoveActionLink;

    public static Words AddEventWords => GodotWording.AddEventLink;

    public static Words RemoveEventWords => GodotWording.RemoveEventLink;

    /// <summary>The words of the links that name a layer and take a layer's name out.</summary>
    public static Words NameLayerWords => GodotWording.NameLayerLink;

    public static Words ClearLayerWords => GodotWording.ClearNameLink;

    /// <summary>The words of an autoload's link that makes it a global the project's scripts name.</summary>
    public static Words MakeGlobalWords => GodotWording.MakeGlobalLink;

    /// <summary>The words of an autoload's link that makes it a node alone.</summary>
    public static Words MakeNodeWords => GodotWording.MakeNodeLink;

    /// <summary>A plugin's box, checked while the project enables it; a click asks to enable or disable it, the box left as
    /// the file says until it is written.</summary>
    private Control Plugin(string folder, GodotPlugin plugin)
    {
        CheckBox box = new() { Content = plugin.Name, IsChecked = plugin.Enabled };
        box.Click += (_, _) =>
        {
            box.IsChecked = plugin.Enabled;
            if (file is { } shown)
            {
                IdeErrors.Observe(shown.Pages.SetPlugin(folder, plugin, !plugin.Enabled));
            }
        };
        return box;
    }
}
