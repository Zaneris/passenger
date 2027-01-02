using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App.Templates;

/// <summary>Where New Item makes what it makes: the folder, as the window shows it, its project's language (C#, F#, VB;
/// null for a database's, or outside a project), how the folder's code is written (its namespace among it), the short names of the items the
/// project's kind puts first, the project dotnet new finds there, which a template's constraints ask of, the folder the
/// window has open, which a file made is named from (none for no folder), and the Unity project it is in, whose scripts it
/// takes (null for none).</summary>
public sealed record ItemTarget(string Folder, string Shown, string? Language, OwnStyle Style, IReadOnlyList<string> First, FoundProject Project, string? Open = null, string? Unity = null)
{
    /// <summary>A file it makes as the window names it, from the folder open.</summary>
    public string ShownOf(string path) => PathNames.Shown(path, Open);

    /// <summary>The namespace the folder's code takes.</summary>
    public string Namespace => Style.Namespace;

    /// <summary>Whether the folder's code runs in the browser, where nothing a server answers with can be made.</summary>
    public bool InBrowser { get; init; }

    /// <summary>The render modes a Razor component made there may give itself (<see cref="BlazorChoices.ModesOf"/>).</summary>
    public IReadOnlyList<string> RenderModes { get; init; } = [];
}

/// <summary>What New Item made, by the name given and its template's name as shown (<see cref="ProjectTemplate.Titled"/>): the
/// files dotnet new wrote and the folders it made whole, or the files of one of Passenger's own templates to write, each
/// with its text, the first its own (<see cref="Companions"/> beside it).</summary>
public sealed record MadeItem(string Name, Words Template, IReadOnlyList<string> Files, IReadOnlyList<string> Folders, IReadOnlyList<(string Path, string Text)> Own)
{
    /// <summary>The folders made for the files dotnet new wrote, which were not there, the highest first.</summary>
    public IReadOnlyList<string> Under { get; init; } = [];

    /// <summary>What a game engine keeps beside its own file, written with it and never opened (<see cref="OwnTemplate.Companions"/>).</summary>
    public IReadOnlyList<(string Path, string Text)> Companions { get; init; } = [];

    /// <summary>Where the caret stands in its own file as it opens (<see cref="OwnTemplate.CaretIn"/>); null for its start.</summary>
    public TextPosition? Caret { get; init; }
}

/// <summary>The New Item dialog: the item templates for the folder's project's language and those of none, dotnet new's
/// beside Passenger's own (<see cref="OwnTemplates"/>), down the left under a search, the project's kind's own first; on
/// the right the family's Type, the name, the namespace for a template that takes one, the template's options as New
/// Project shows them (<see cref="TemplateOptions"/>) and the command line. Create runs dotnet new into the folder and
/// closes with what it made (<see cref="Made"/>), or for one of Passenger's own, with the file to write; else says why,
/// nothing left made.</summary>
public sealed class NewItemDialog : IdeWindow
{
    /// <summary>What the dialog asks itself of a template.</summary>
    private static readonly HashSet<string> Asked = new(StringComparer.OrdinalIgnoreCase) { ItemKinds.NamespaceOption };

    private readonly ItemTarget target;
    private readonly TextBox search = SearchBox.Of(TemplateWords.SearchTemplates);
    private readonly ListBox list;
    private readonly TextBlock loading = new WrappingWords { Classes = { StyleClasses.Muted }, [ShownWords.TextProperty] = TemplateWords.LoadingTemplates, Margin = new Thickness(Gaps.Wide) };
    private readonly TextBlock heading = new() { Classes = { StyleClasses.PageTitle } };
    private readonly TextBlock description = new WrappingWords { Classes = { StyleClasses.Muted }, Margin = new Thickness(0, Gaps.Tight, 0, 0) };
    private readonly TextBox itemName = new();
    private readonly TextBox space = new();
    private readonly Control nameRow;
    private readonly Control spaceRow;
    private readonly TemplateOptions options = new();
    private readonly TextBlock command = new SelectableWords { Classes = { StyleClasses.Code, StyleClasses.Muted }, TextWrapping = TextWrapping.Wrap };

    /// <summary>What Create makes: its files, a tab each of Passenger's own beside the first, the code of the one chosen of
    /// Passenger's own, and dotnet new's command line for its.</summary>
    private readonly TextBlock makes = new WrappingWords();
    private readonly Segments<int> fileTabs = new();
    private readonly Border code = new();

    /// <summary>What shows in the code's place for a file that starts empty, which a framed box would read as a field.</summary>
    private readonly TextBlock empty = new WrappingWords { Classes = { StyleClasses.Muted }, [ShownWords.TextProperty] = TemplateWords.EmptyFile };
    private readonly Control made;

    /// <summary>What dotnet new's dry run says its template makes, for the arguments it was asked with; its asking put off
    /// while the name and options are typed.</summary>
    private (string Arguments, IReadOnlyList<string>? Files, Words? Refused, string? Details)? dryRun;

    /// <summary>All dotnet new said of the failure the footer says in a sentence, behind its Details link.</summary>
    private readonly Button detailsLink = new() { Classes = { StyleClasses.Link }, [ShownWords.ContentProperty] = TemplateWords.FailureDetails, IsVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Normal, 0, 0, 0) };
    private readonly SelectableWords saidWhole = new() { Classes = { StyleClasses.Code, StyleClasses.Muted }, TextWrapping = TextWrapping.Wrap };
    private readonly Border detailsShown;
    private readonly Debounce asking;

    /// <summary>The dry run under way, one at a time, cancelled, its dotnet ended, once the choice or the name moves on.</summary>
    private CancellationTokenSource? dryRunning;
    private readonly Control details;
    private readonly TextBlock progress;
    private readonly ShrinkingRow working;
    private readonly TextBlock problem = new WrappingWords { IsVisible = false, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button create = DialogFooter.Default(TemplateWords.Create);
    private readonly ComboBox typeChooser;
    private readonly Control typeRow;
    private readonly ComboBox madeBy = new FormDropDown { ItemsSource = DropDown.Choices([Words.Verbatim("Passenger"), Words.Code("dotnet new")]), SelectedIndex = 0 };
    private readonly Control madeByRow;

    private IReadOnlyList<ItemGroup> groups = [];
    private IReadOnlyList<TemplateRow> rows = [];

    /// <summary>The forms of each row a search found by a form's words rather than the row's (Interface of Class).</summary>
    private readonly Dictionary<TemplateFamily, IReadOnlyList<ProjectTemplate>> named = [];

    /// <summary>The row chosen, the form of it chosen in the Type row, and what Create makes: that form, or its twin of
    /// dotnet new's where More options says dotnet new makes it (<see cref="ProjectTemplate.Twin"/>).</summary>
    private TemplateFamily? family;
    private ProjectTemplate? form;
    private ProjectTemplate? template;

    /// <summary>Set while the dialog sets a choice itself, so it is not taken for the person's.</summary>
    private bool setting;

    /// <summary>The template made from last there, which the dialog opens on once its read lists it; let go once chosen.</summary>
    private string? last;
    private TemplateCatalog? catalog;

    /// <summary>Whether the template chosen is the first of Passenger's own, shown while dotnet new's are read: the first of all,
    /// the project's own kind's, takes its place once they are, unless the person chose or named something by then.</summary>
    private bool standsIn;
    private CancellationTokenSource? creating;

    /// <summary>The name the dialog gave last: one that differs is the person's, which a template chosen later keeps.</summary>
    private string nameGiven = string.Empty;

    /// <summary>Why dotnet new refuses the template chosen, as its footer says it; null while it says nothing of one.</summary>
    private Words? refusalShown;

    /// <param name="read">The folder whose SDK's templates are read: the solution's, else the open folder.</param>
    /// <param name="last">The template made from last there (<see cref="ItemKinds.KeyOf"/>), which the dialog opens on; none to open on the first.</param>
    public NewItemDialog(ItemTarget target, string read, string? last = null)
    {
        this.target = target;
        this.last = last;
        FormRows.Scope(this);
        this[ShownWords.TitleProperty] = TemplateWords.NewItem;
        Width = DialogWidths.Workspace;
        Height = 600;
        MinWidth = 680;
        MinHeight = 440;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ToolButtons.Grey(create, TemplateWords.ChooseTemplate);

        list = new RowList { Classes = { StyleClasses.Tree }, Padding = new Thickness(Gaps.Normal, 0) };
        ReusedRows.Use(list, Item);
        ListRow.Headings(list, item => item is TemplateRow { Heading: not null });
        list.SelectionChanged += (_, _) =>
        {
            if (!setting)
            {
                last = null;
                standsIn = false;
                ChooseFamily((list.SelectedItem as TemplateRow)?.Family);
            }
        };
        TypedText.Hear(search, Filter);
        ListKeys.Search(search, list, ToName, choosable: i => rows[i].Heading is null);
        itemName.AddHandler(KeyDownEvent, MoveFromName, RoutingStrategies.Tunnel);
        // Before the search as Tab goes, so Shift+Tab from the name comes to the search, whose arrows move the list too.
        list.TabIndex = 0;
        ListKeys.Act(list, new ListActs { Open = ToName });
        Border left = TemplateList.Pane(search, list, loading);

        (typeChooser, typeRow) = TemplateList.TypeRow(Unmade, _ => null);
        typeChooser.SelectionChanged += (_, _) =>
        {
            if (!setting && typeChooser.SelectedItem is ProjectTemplate chosen)
            {
                standsIn = false;
                ChooseForm(chosen);
            }
        };
        madeByRow = TemplateOptions.Row(TemplateWords.MadeBy, madeBy);
        madeBy.SelectionChanged += (_, _) =>
        {
            if (!setting && form is not null)
            {
                ChooseForm(form);
            }
        };
        nameRow = TemplateOptions.Row(TemplateWords.NameLabel, itemName);
        spaceRow = TemplateOptions.Row(TemplateWords.NamespaceLabel, space);
        TypedText.Hear(itemName, ShowCommand);
        TypedText.Hear(space, ShowCommand);
        TypedText.Set(space, target.Namespace);
        options.Changed += ShowCommand;
        asking = new Debounce(Editors.TypingPauses.ItemFiles, DryRunAsync);
        fileTabs.Chosen += (_, _) => ShowCommand();
        // The code is framed as code shows, so the block around it is not framed again.
        made = new StackPanel { Spacing = Gaps.Normal, Children = { makes, fileTabs, code, empty, command } };
        detailsShown = new Border { Classes = { StyleClasses.Framed }, Padding = new Thickness(Gaps.Normal), Child = saidWhole, IsVisible = false };
        detailsLink.Click += (_, _) => detailsShown.IsVisible = !detailsShown.IsVisible;
        details = new StackPanel { Spacing = FormRows.Between, Children = { typeRow, nameRow, spaceRow, options.Panel, options.Folded, made, detailsShown } };
        StackPanel right = new()
        {
            [DialogFooter.InsetProperty] = true,
            Spacing = FormRows.Between,
            Children = { new StackPanel { Children = { heading, description }, Margin = new Thickness(0, 0, 0, Gaps.Normal) }, details },
        };
        problem.Classes.Add(StyleClasses.Error);
        working = TemplateList.Working(out progress);
        create.Click += (_, _) => IdeErrors.Observe(CreateAsync());
        Closing += (_, _) =>
        {
            creating?.Cancel();
            StopAsking();
        };
        Action changed = () => IdeErrors.Observe(RefreshAsync(read));
        ProjectTemplates.Changed += changed;
        Activated += (_, _) => ProjectTemplates.LookAgain();
        Closed += (_, _) => ProjectTemplates.Changed -= changed;
        DockPanel.SetDock(left, Dock.Left);
        Content = DialogFooter.Page(new DockPanel { Children = { left, new Border { Child = new ScrollViewer { Content = right } } } },
            DialogFooter.OkCancel(create, Cancel, new Panel { Children = { new DockPanel { Children = { detailsLink, problem } }, working } }));
        DockPanel.SetDock(detailsLink, Dock.Right);
        Choose(null);
        if (ProjectTemplates.Ready(read) is { } ready)
        {
            Show(ready);
        }
        else
        {
            // Passenger's own stand at once, so a name typed as the dialog opens is not lost while dotnet new's are read.
            groups = ItemKinds.Groups(target, null);
            Filter();
            standsIn = true;
        }
        TemplatesRead = RefreshAsync(read);
    }

    /// <summary>Up, Down, Page Up and Page Down in the name move the list's choice, the name offered still chosen whole; the
    /// list has the keys where they come to a template that takes no name.</summary>
    private void MoveFromName(object? sender, KeyEventArgs e)
    {
        if (!ListKeys.Move(list, e, i => rows[i].Heading is null))
        {
            return;
        }
        e.Handled = true;
        if (template is { TakesName: false })
        {
            ListKeys.Hold(list, method: NavigationMethod.Tab);
        }
    }

    /// <summary>The read of the templates, done once they are listed or the dialog says why they could not be.</summary>
    public Task TemplatesRead { get; }

    /// <summary>The templates listed, those the search finds, in their order, each row's in turn.</summary>
    public IReadOnlyList<ProjectTemplate> Listed => [.. rows.SelectMany(r => r.Family?.Types ?? [])];

    /// <summary>The list's headings shown, in their order.</summary>
    public IReadOnlyList<string> Headings => [.. rows.Where(r => r.Heading is not null).Select(r => r.Heading!.Shown)];

    /// <summary>The templates listed under a heading shown, by its place among them.</summary>
    public IReadOnlyList<ProjectTemplate> Under(int heading) =>
        [.. rows.Select((r, at) => (r, Heading: rows.Take(at + 1).Count(h => h.Heading is not null) - 1)).Where(x => x.Heading == heading).SelectMany(x => x.r.Family?.Types ?? [])];

    /// <summary>The template Create makes.</summary>
    public ProjectTemplate? Chosen => template;

    /// <summary>The Type row's chooser of the chosen row's forms, shown where it has more than one.</summary>
    public ComboBox TypeChooser => typeChooser;

    /// <summary>The forms the Type row offers now; none while it shows none.</summary>
    public IReadOnlyList<string> TypeNames => typeRow.IsVisible && family is not null ? [.. family.Types.Select(t => t.TypeName)] : [];

    /// <summary>Who makes a form dotnet new makes too, under More options: Passenger, or dotnet new.</summary>
    public ComboBox MadeBy => madeBy;

    /// <summary>The search over the templates.</summary>
    public string Query
    {
        get => search.Text ?? string.Empty;
        set => search.Text = value;
    }

    public string ItemName
    {
        get => itemName.Text?.Trim() ?? string.Empty;
        set => itemName.Text = value;
    }

    /// <summary>The namespace the template is given, where it takes one.</summary>
    public string Namespace
    {
        get => space.Text?.Trim() ?? string.Empty;
        set => space.Text = value;
    }

    /// <summary>Whether a name is asked, and a namespace: not of a template that takes none.</summary>
    public bool AsksName => nameRow.IsVisible;

    public bool AsksNamespace => spaceRow.IsVisible;

    /// <summary>The labels of the template's options shown now.</summary>
    public IReadOnlyList<string> OptionLabels => options.Labels;

    /// <summary>The control that sets an option, by its label, for a click; null when none is shown.</summary>
    public Control? OptionEditor(string label) => options.Editor(label);

    /// <summary>The link that opens the template's options waiting under More options.</summary>
    public Button MoreOptions => options.MoreOptions;

    /// <summary>The template's options, as they are shown.</summary>
    public TemplateOptions Options => options;

    /// <summary>The list's row holding a template by its short name, for a click on it; null when it is not listed.</summary>
    public Control? Row(string shortName)
    {
        int at = rows.ToList().FindIndex(r => r.Family?.Types.Any(t => t.ShortNames.Contains(shortName, StringComparer.OrdinalIgnoreCase)) == true);
        if (at < 0)
        {
            return null;
        }
        list.ScrollIntoView(at);
        list.UpdateLayout();
        return list.ContainerFromIndex(at);
    }

    /// <summary>What Create runs, as the dialog shows it.</summary>
    public string Command => command.Text ?? string.Empty;

    /// <summary>The files Create makes, as the dialog says them; empty while it knows them not.</summary>
    public string Makes => makes.IsVisible ? makes.Text ?? string.Empty : string.Empty;

    /// <summary>The code shown of Passenger's own file chosen; null for dotnet new's.</summary>
    public string? CodeShown => code.IsVisible ? (code.Child as ColouredCode)?.Code : null;

    /// <summary>Whether it says the file chosen of Passenger's own starts empty, in the code's place.</summary>
    public bool SaysEmpty => empty.IsVisible;

    /// <summary>The tabs of the files of Passenger's own shown, by name; none for one file.</summary>
    public IReadOnlyList<string> FileTabs => fileTabs.IsVisible ? [.. fileTabs.Toggles.Select(NameOf)] : [];

    /// <summary>A file tab's name.</summary>
    private static string NameOf(ToggleButton tab) => ShownWords.Of(tab, ContentControl.ContentProperty)?.Shown ?? string.Empty;

    public Button CreateButton => create;

    /// <summary>Why the last Create was refused or failed, or why the templates could not be read; null when none.</summary>
    public string? Problem => problem.IsVisible ? problem.Text : null;

    /// <summary>What Create made, once it closed the dialog; null until then, and when given up.</summary>
    public MadeItem? Made { get; private set; }

    /// <summary>Create, as its button does: dotnet new run into the folder (or Passenger's own file planned), the dialog
    /// closing with what it made, else saying why, anything dotnet new left taken away.</summary>
    public async Task CreateAsync()
    {
        if (creating is not null || template is null)
        {
            return;
        }
        if (WhyNot() is { } refused)
        {
            Fail(refused);
            return;
        }
        string name = template.TakesName ? ItemName : template.Name;
        if (Own is { } own)
        {
            name = own.Bare(name);
            string into = own.PlacedIn(target.Folder);
            IReadOnlyList<(string Path, string Text)> files = own.Files(into, name, target.Style with { Namespace = Namespace });
            Made = new MadeItem(name, template.Titled, [], [], files) { Companions = own.Companions(files[0].Path), Caret = own.CaretIn(files[0].Text) };
            Close(Made);
            return;
        }
        using CancellationTokenSource cancel = new();
        creating = cancel;
        Fail(null);
        Busy(true);
        ShownWords.Set(progress, TextBlock.TextProperty, TemplateWords.CreatingFrom(name, template.Name, template.ShortName));
        try
        {
            (MadeItem? made, Words? whyNot, string? details) = await ItemKinds.RunAsync(template, target.Folder, name, Arguments(output: true), cancel.Token);
            if (made is null)
            {
                Fail(whyNot, details);
                return;
            }
            creating = null;
            Made = made;
            Close(Made);
        }
        catch (OperationCanceledException)
        {
            // Stopped: what dotnet new wrote meanwhile is gone.
        }
        finally
        {
            creating = null;
            Busy(false);
        }
    }

    public void Cancel()
    {
        creating?.Cancel();
        Close(null);
    }

    /// <summary>Why Create would make nothing, or null: a template dotnet new refuses in the folder (<see cref="Refused"/>); a
    /// name a file cannot take, or (for C#) no type's name; a namespace that is none; a file of Passenger's own already there;
    /// an option refused.</summary>
    private Words? WhyNot()
    {
        if (template is null || Refused is { })
        {
            return Refused;
        }
        if (template.TakesName)
        {
            if (ProjectNames.Problem(ItemName, "Item", namesCode: false) is { } named)
            {
                return named;
            }
            if (template.Own is { DeclaresType: true } or { NamesType: true } && template.Own is { } type && !Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsValidIdentifier(type.Bare(ItemName)))
            {
                return TemplateWords.NotCSharpName(type.Bare(ItemName));
            }
        }
        if (spaceRow.IsVisible && (Namespace.Length == 0 || Namespace.Split('.').Any(p => !Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsValidIdentifier(p))))
        {
            return TemplateWords.NotNamespace(Namespace);
        }
        if (Own is { } own && own.Files(own.PlacedIn(target.Folder), own.Bare(ItemName), target.Style).FirstOrDefault(f => Path.Exists(f.Path)) is { Path: { } there })
        {
            return TemplateWords.AlreadyThere(Path.GetFileName(there));
        }
        return options.WhyNot();
    }

    /// <summary>dotnet new's arguments (<see cref="ItemKinds.Arguments"/>): where it goes only in what Create runs, not in the
    /// line the dialog shows; the namespace where it takes one; the options changed.</summary>
    private List<string> Arguments(bool output) =>
        ItemKinds.Arguments(template!, Variant(), ItemName, output ? target.Folder : null, spaceRow.IsVisible ? Namespace : null, options.Arguments());

    private TemplateVariant Variant() => template!.Variant(target.Language, null);

    /// <summary>What Passenger's own template chosen makes, with its options as they stand; null for one of dotnet new's.</summary>
    private OwnTemplate? Own => template?.Own is { Chosen: { } chosen } ? chosen(options.Value) : template?.Own;

    /// <summary>Why Create is greyed for the template chosen: none chosen, one dotnet new refuses in the folder
    /// (<see cref="ItemKinds.WhyNot"/>), one of dotnet new's in a folder not trusted (<see cref="ItemKinds.Untrusted"/>), or
    /// one its dry run refuses with the name and options as they stand; null where it makes it.</summary>
    private Words? Refused => template is null ? TemplateWords.ChooseTemplate
        : Unmade(template) ?? (template.Own is null && dryRun is { } ran && ran.Arguments == string.Join('\n', Arguments(output: true)) ? ran.Refused : null);

    /// <summary>Reads the folder's templates and lists what the read brings, the template chosen kept.</summary>
    private async Task RefreshAsync(string read)
    {
        try
        {
            Show(await BackgroundWork.Run(() => ProjectTemplates.LoadAsync(read)));
        }
        catch (Exception error) when (ProjectTemplates.Unreadable(error))
        {
            if (catalog is null)
            {
                Show(null);
            }
            Fail(TemplateList.Unread(error));
        }
    }

    /// <summary>The templates of a read for the folder (none given null, Passenger's own alone), as <see cref="ItemKinds.Groups"/>
    /// groups them.</summary>
    private void Show(TemplateCatalog? read)
    {
        if (read is not null && (ReferenceEquals(read, catalog) || catalog?.Shape == read.Shape) || creating is not null)
        {
            return;
        }
        catalog = read;
        groups = ItemKinds.Groups(target, read);
        ShownWords.Set(loading, TextBlock.TextProperty, SharedWords.NothingMatches);
        if (standsIn && Query.Length == 0 && ItemName == nameGiven)
        {
            form = null;
        }
        standsIn = false;
        Filter();
    }

    /// <summary>Lists the templates the search finds under their headings: a row whose name holds every word, or whose forms
    /// hold them, by which it is known, or as shown, a short name or a tag (those forms <see cref="named"/>); the row chosen
    /// kept where it is still listed, else the first; a heading with nothing found under it goes.</summary>
    private void Filter()
    {
        string[] words = Query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        named.Clear();
        List<TemplateRow> shown = [];
        foreach (ItemGroup group in groups)
        {
            List<TemplateFamily> found = [];
            foreach (TemplateFamily each in group.Families)
            {
                if (words.All(w => WordsMatch.Finds(each.Said.Shown, w)))
                {
                    found.Add(each);
                }
                else if (each.Types.Where(t => Found(t, words)).ToList() is { Count: > 0 } forms)
                {
                    found.Add(each);
                    named[each] = forms;
                }
            }
            if (found.Count > 0)
            {
                shown.Add(new TemplateRow(group.Heading));
                shown.AddRange(found.Select(f => new TemplateRow(null, f)));
            }
        }
        rows = shown;
        // Not once a name was typed: it is for the template shown.
        if (last is not null && words.Length == 0 && ItemName == nameGiven && shown.FirstOrDefault(r => r.Family?.Types.Any(t => ItemKinds.KeyOf(t) == last || t.Twin is { } twin && ItemKinds.KeyOf(twin) == last) == true) is { Family: { } made })
        {
            form = made.Types.First(t => ItemKinds.KeyOf(t) == last || t.Twin is { } twin && ItemKinds.KeyOf(twin) == last);
            setting = true;
            madeBy.SelectedIndex = ItemKinds.KeyOf(form) == last ? 0 : 1;
            setting = false;
            last = null;
        }
        int kept = form is null ? -1 : shown.FindIndex(r => r.Family?.Types.Any(t => Same(t, form)) == true);
        setting = true;
        list.ItemsSource = shown;
        list.SelectedIndex = kept >= 0 && words.Length == 0 ? kept : shown.FindIndex(r => r.Family is not null);
        setting = false;
        loading.IsVisible = shown.Count == 0 && (catalog is not null || words.Length > 0);
        ChooseFamily((list.SelectedItem as TemplateRow)?.Family);

        static bool Found(ProjectTemplate template, string[] words) => words.All(w => Has(template.Name, w) || Has(template.TypeName, w)
            || WordsMatch.Finds(template.Titled.Shown, w) || template.ShortNames.Any(s => Has(s, w)) || template.Classifications.Any(c => Has(c, w)));

        static bool Has(string text, string word) => text.Contains(word, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Enter in the search or the list, and a double click on a row: on to the name, chosen whole so what is typed
    /// replaces it, for a template that takes one; Create for one that takes none (.gitignore).</summary>
    private void ToName()
    {
        if (template is { TakesName: true })
        {
            itemName.Focus(NavigationMethod.Tab);
            itemName.SelectAll();
        }
        else
        {
            IdeErrors.Observe(CreateAsync());
        }
    }

    /// <summary>Whether two templates are one as the list holds them, whichever read listed them.</summary>
    private static bool Same(ProjectTemplate a, ProjectTemplate b) => a.Name == b.Name && a.ShortName == b.ShortName && (a.Own is null) == (b.Own is null);

    /// <summary>A row chosen, on a form: the one a search found by its words, else the one chosen in it before, else its
    /// first; the Type row shown where it has more than one.</summary>
    private void ChooseFamily(TemplateFamily? chosen)
    {
        family = chosen;
        if (chosen is null)
        {
            typeRow.IsVisible = false;
            ChooseForm(null);
            return;
        }
        ProjectTemplate pick = named.GetValueOrDefault(chosen)?[0] ?? chosen.Types.FirstOrDefault(t => form is not null && Same(t, form)) ?? chosen.Types[0];
        setting = true;
        typeChooser.ItemsSource = chosen.Types;
        typeChooser.SelectedItem = pick;
        setting = false;
        typeRow.IsVisible = chosen.Types.Count > 1;
        ChooseForm(pick);
    }

    /// <summary>A form chosen: it, or its twin where More options says dotnet new makes it, which only a form with a twin offers.</summary>
    private void ChooseForm(ProjectTemplate? chosen)
    {
        form = chosen;
        Choose(chosen?.Twin is { } twin && madeBy.SelectedIndex == 1 ? twin : chosen);
    }

    /// <summary>A template chosen: its name and description, the name it offers (unless the person typed one), whether it
    /// takes a namespace, and its options; Create greyed where dotnet new refuses it in the folder, the footer saying why.</summary>
    private void Choose(ProjectTemplate? chosen)
    {
        if (chosen is not null && ReferenceEquals(chosen, template))
        {
            return;
        }
        template = chosen;
        details.IsVisible = chosen is not null;
        ToolButtons.Grey(create, creating is not null ? Refusals.UnderWay : Refused);
        refusalShown = TemplateList.SayRefused(problem, refusalShown, chosen is null ? null : Refused, why => Fail(why));
        if (chosen is null)
        {
            ShownWords.Set(heading, TextBlock.TextProperty, TemplateWords.NewItem);
            ShownWords.Set(description, TextBlock.TextProperty, null);
            options.Clear();
            ShownWords.Set(command, TextBlock.TextProperty, null);
            return;
        }
        TemplateVariant variant = Variant();
        ShownWords.Set(heading, TextBlock.TextProperty, chosen.Titled);
        ShownWords.Set(description, TextBlock.TextProperty, variant.Description);
        nameRow.IsVisible = chosen.TakesName;
        spaceRow.IsVisible = chosen.Own is { } own ? own.DeclaresType && own.NamespaceIn is null : ItemKinds.TakesNamespace(variant);
        if (chosen.TakesName && (ItemName.Length == 0 || ItemName == nameGiven))
        {
            nameGiven = Free(chosen.DefaultName);
            TypedText.Set(itemName, nameGiven);
            if (itemName.IsFocused)
            {
                itemName.SelectAll();
            }
        }
        FirstKeys = chosen.TakesName ? itemName : list;
        options.Show(variant, Asked, form?.Twin is null ? null : madeByRow, set: madeBy.SelectedIndex == 1);
        ShowCommand();
    }

    /// <summary>A name no file in the folder has before its extension: the template's own, else the next number its own
    /// counts to (Form2 after Form1, Class1 after Class), as a person's next one is numbered.</summary>
    private string Free(string name)
    {
        HashSet<string> taken;
        try
        {
            taken = new(Directory.EnumerateFileSystemEntries(target.Folder).Select(e => Path.GetFileName(e).Split('.')[0]), StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            taken = [];
        }
        if (!taken.Contains(name))
        {
            return name;
        }
        string stem = name.TrimEnd("0123456789".ToCharArray());
        int n = stem.Length < name.Length && int.TryParse(name.AsSpan(stem.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int own) ? own + 1 : 1;
        while (taken.Contains(string.Create(CultureInfo.InvariantCulture, $"{stem}{n}")))
        {
            n++;
        }
        return string.Create(CultureInfo.InvariantCulture, $"{stem}{n}");
    }

    /// <summary>Says what Create makes: of Passenger's own its files, a tab each where there are several, and the code of
    /// the one chosen as the name and the folder's style write it; of dotnet new's the command line, and its files once its
    /// dry run says them, asked again as the name and options rest.</summary>
    private void ShowCommand()
    {
        made.IsVisible = template is not null;
        if (template is null)
        {
            StopAsking();
            return;
        }
        if (Own is { } own)
        {
            StopAsking();
            IReadOnlyList<(string Path, string Text)> files = own.Files(own.PlacedIn(target.Folder), own.Bare(template.TakesName ? ItemName : template.Name), target.Style with { Namespace = Namespace });
            Said(files.Select(f => f.Path));
            int chosen = Math.Clamp(fileTabs.Choice, 0, files.Count - 1);
            if (fileTabs.Keys.Count != files.Count || !fileTabs.Toggles.Select(NameOf).SequenceEqual(files.Select(f => Path.GetFileName(f.Path))))
            {
                fileTabs.Clear();
                for (int at = 0; at < files.Count; at++)
                {
                    fileTabs.Add(at, Words.Verbatim(Path.GetFileName(files[at].Path)));
                }
                fileTabs.Choice = chosen;
            }
            fileTabs.IsVisible = files.Count > 1;
            code.Child = ColouredCode.Of(files[chosen].Text, Languages.Language.ForPath(files[chosen].Path));
            code.IsVisible = files[chosen].Text.Length > 0;
            empty.IsVisible = !code.IsVisible;
            command.IsVisible = false;
            return;
        }
        fileTabs.IsVisible = false;
        code.IsVisible = false;
        empty.IsVisible = false;
        command.IsVisible = true;
        ShownWords.Set(command, TextBlock.TextProperty, Words.Code("dotnet new " + string.Join(' ', Arguments(output: false).Select(ChildProcesses.Quote))));
        string asked = string.Join('\n', Arguments(output: true));
        if (Unmade(template) is not null)
        {
            StopAsking();
            Said(null);
            return;
        }
        if (dryRun?.Arguments == asked)
        {
            StopAsking();
            Said(dryRun.Value.Files);
            return;
        }
        Said(null);
        StopAsking();
        asking.Restart();
    }

    /// <summary>Why New Item makes nothing of a template here, whatever its name and options: dotnet new refuses it in the
    /// folder (<see cref="ItemKinds.WhyNot"/>), or the folder is not trusted (<see cref="ItemKinds.Untrusted"/>); its row is
    /// greyed saying so, and no dry run of it is asked, which could only fail.</summary>
    private Words? Unmade(ProjectTemplate template) => ItemKinds.WhyNot(target, template) ?? ItemKinds.Untrusted(target, template);

    /// <summary>Asks no dry run for the choice before: its wait dropped, the one under way cancelled.</summary>
    private void StopAsking()
    {
        asking.Stop();
        dryRunning?.Cancel();
        dryRunning = null;
    }

    /// <summary>Says the files Create makes, by path from the folder open; nothing while they are not known.</summary>
    private void Said(IEnumerable<string>? files)
    {
        ShownWords.Set(makes, TextBlock.TextProperty, files is null ? null : TemplateWords.Makes(Plural.Listed(Words.Names(files.Select(target.ShownOf)))));
        makes.IsVisible = files is not null;
    }

    /// <summary>dotnet new's dry run of the template chosen with the name and options as they stand, off the window's thread:
    /// the files it would make, or why it would make none, which greys Create; dropped where they changed meanwhile.</summary>
    private async Task DryRunAsync()
    {
        if (template is not { Own: null } asked || creating is not null || Unmade(asked) is not null)
        {
            return;
        }
        List<string> arguments = Arguments(output: true);
        string key = string.Join('\n', arguments);
        dryRunning?.Cancel();
        CancellationTokenSource cancel = new();
        dryRunning = cancel;
        Task<ChildResult> run = ChildProcesses.RunAsync(ProjectTemplates.NewCommand([.. arguments, "--dry-run"], target.Folder), limit: TimeSpan.FromMinutes(1), cancel: cancel.Token);
        BackgroundWork.Track(run);
        ChildResult ran;
        try
        {
            ran = await run;
        }
        catch (Exception unasked) when (unasked is TimeoutException or OperationCanceledException)
        {
            return;
        }
        finally
        {
            if (ReferenceEquals(dryRunning, cancel))
            {
                dryRunning = null;
            }
        }
        if (!ReferenceEquals(asked, template) || string.Join('\n', Arguments(output: true)) != key)
        {
            return;
        }
        IReadOnlyList<string>? files = ran.Succeeded ? ItemKinds.DryRunFiles(ran.Output, target.Folder) : null;
        (Words Why, string Details)? refused = ran.Succeeded ? null : ItemKinds.NotCreated(ItemName, ran);
        dryRun = (key, files, refused?.Why, refused?.Details);
        ToolButtons.Grey(create, Refused);
        refusalShown = TemplateList.SayRefused(problem, refusalShown, Refused, why => Fail(why, why is not null && ReferenceEquals(why, dryRun?.Refused) ? dryRun?.Details : null));
        Said(files);
    }

    /// <summary>Says why Create was refused or failed in a sentence, all dotnet new said behind its Details link where it
    /// said more; nothing for none.</summary>
    private void Fail(Words? why, string? said = null)
    {
        TemplateList.Fail(problem, why);
        ShownWords.Set(saidWhole, TextBlock.TextProperty, said is null ? null : Words.Verbatim(said));
        detailsLink.IsVisible = why is not null && said is { Length: > 0 };
        detailsShown.IsVisible &= detailsLink.IsVisible;
    }

    /// <summary>All dotnet new said of the failure the footer says, while it shows it; null for none.</summary>
    public string? Details => detailsLink.IsVisible ? saidWhole.Text : null;

    /// <summary>The link that shows all dotnet new said of the failure the footer says.</summary>
    public Button DetailsLink => detailsLink;

    private void Busy(bool busy)
    {
        TemplateList.Busy(problem, working, busy);
        ToolButtons.Grey(create, busy ? Refusals.UnderWay : Refused);
        foreach (Control field in (Control[])[search, list, typeChooser, itemName, space, options.Panel, options.Folded])
        {
            field.IsEnabled = !busy;
        }
    }

    /// <summary>A row for whichever row the list hands its container: a heading, or a template's name as its heading leaves
    /// it, the row's whole room its, at its right only a fold's forms; where it comes from in its tip (dotnet new's short
    /// name, or Passenger for its own), or for one it makes nothing of here, greyed, why (<see cref="Unmade"/>: dotnet new
    /// refuses it, or the folder is not trusted), which the footer says too once it is chosen.</summary>
    private Control Item()
    {
        (ShrinkingRow both, TextBlock name, TextBlock from) = TemplateList.Named();
        Border item = TemplateList.Row(both);
        TextBlock heading = ListRow.Heading();
        Panel shown = new() { Children = { heading, item } };
        return shown.Showing<TemplateRow>(each =>
        {
            heading.IsVisible = each.Heading is not null;
            item.IsVisible = each.Family is not null;
            ShownWords.Set(heading, TextBlock.TextProperty, each.Heading);
            if (each.Family is not { Types: [{ } row, ..] } family)
            {
                return;
            }
            Words? refused = Unmade(row);
            ShownWords.Set(name, TextBlock.TextProperty, family.Said);
            name.Classes.Set(StyleClasses.Muted, refused is not null);
            ProjectTemplate[] forms = [.. (named.GetValueOrDefault(family) ?? family.Types).Where(t => !ReferenceEquals(t, family.NamedFor))];
            ShownWords.Set(from, TextBlock.TextProperty, family.Types.Count > 1 && forms.Length > 0 ? Words.Joined(", ", [.. forms.Select(t => Words.Verbatim(t.TypeName))]) : null);
            item[ShownWords.TipProperty] = refused ?? (row.Own is not null ? TemplateWords.OwnTip(row.Titled) : TemplateWords.DotnetNewTip(row.Name, row.ShortName));
        });
    }
}
