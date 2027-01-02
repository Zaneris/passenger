using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.App.Settings;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Host;
using Passenger.Workspace;
using W = Passenger.App.ProjectProperties.ProjectPropertiesWords;

namespace Passenger.App.ProjectProperties;

/// <summary>What a project's Properties gives its rows: the project, the open folder its files are named from, the frameworks
/// offered, and the ways out of a row: to a line, to the command that upgrades from .NET Framework, to the system's panel for
/// an icon.</summary>
public sealed record ProjectRowPlace(string Project, string? Folder, IReadOnlyList<string> Frameworks, Action<SetPlace> GoTo, Action Upgrade, Func<Task<string?>> PickIcon);

/// <summary>A setting's row in a project's Properties: its name, what edits it (a list, a field, a file's, a box for each
/// framework), why its value is refused, a note, and which file says what of it. A list's first choice and an empty field
/// are the project file with no line for it, showing what applies then.</summary>
public sealed class ProjectSettingRow
{
    private const string Separator = ";";

    /// <summary>The most characters a line says of a value.</summary>
    private const int LongestValue = 100;

    private readonly TextBlock label;
    private readonly TextBlock refusal = new WrappingWords { HorizontalAlignment = HorizontalAlignment.Left, IsVisible = false, Classes = { StyleClasses.Error } };
    private readonly TextBlock note = new WrappingWords { HorizontalAlignment = HorizontalAlignment.Left, IsVisible = false, Classes = { StyleClasses.Muted } };
    private readonly SaidOver said;
    private readonly ComboBox? list;
    private readonly TextBox? typedIn;
    private readonly StackPanel? boxes;

    /// <summary>What stands in the editor's place for a setting each framework has another value of.</summary>
    private readonly TextBox? each;
    private bool filling;
    private Words? why;

    private readonly ProjectRowPlace place;

    public ProjectSettingRow(ProjectRowPlace place, ProjectSettingState state)
    {
        this.place = place;
        State = state;
        label = new WrappingWords { [ShownWords.TextProperty] = Named(place.Project, state.Setting), Padding = new Avalonia.Thickness(0, 0, Gaps.Group, 0) };
        ShownWords.Set(label, ToolTip.TipProperty, Words.Verbatim(state.Setting.Name));
        said = new SaidOver(place.GoTo);
        Control editor;
        if (state.Each.Count > 0)
        {
            editor = each = new TextBox { Text = string.Join(", ", state.Each.Select(e => $"{e.Framework}: {e.Value}")), MaxWidth = OptionRow.EditorWidth, HorizontalAlignment = HorizontalAlignment.Stretch };
        }
        else if (state.Setting.Name == MSBuildNames.TargetFrameworks)
        {
            editor = boxes = new StackPanel { Spacing = Gaps.Tight };
            boxes.Children.AddRange(place.Frameworks.Select(Box));
        }
        else if (state.Setting.IsFramework || state.Setting.Choices.Count > 0)
        {
            editor = list = new FormDropDown();
            list.SelectionChanged += (_, _) => Hear();
        }
        else
        {
            typedIn = new TextBox { MaxWidth = OptionRow.EditorWidth, HorizontalAlignment = HorizontalAlignment.Stretch };
            TypedText.Hear(typedIn, Hear);
            editor = typedIn;
            if (state.Setting.Name == MSBuildNames.ApplicationIcon)
            {
                BrowseRow browse = BrowseRow.Of(typedIn, async () =>
                {
                    if (await place.PickIcon() is { } icon)
                    {
                        typedIn.Text = icon;
                    }
                });
                browse.MaxWidth = OptionRow.EditorWidth;
                browse.HorizontalAlignment = HorizontalAlignment.Stretch;
                editor = browse;
            }
        }
        FormRows.Label(editor, label);
        editor.Name = state.Setting.Name;
        Row = new OptionRow(label, editor, note, said, refusal);
        Fill();
        Lock(editor);
    }

    /// <summary>The setting as it was read.</summary>
    public ProjectSettingState State { get; private set; }

    public ProjectSetting Setting => State.Setting;

    public OptionRow Row { get; }

    /// <summary>What takes the keys as the form opens on the row.</summary>
    public Control Keys => boxes?.Children.OfType<CheckBox>().FirstOrDefault() ?? (Control?)list ?? typedIn ?? each!;

    /// <summary>The value the person has it at: null for none of the project file's own.</summary>
    public string? Chosen
    {
        get => State.Held is not null ? State.Own
            : list is not null ? (list.SelectedItem as ComboBoxItem)?.Tag as string
            : boxes is not null ? Ticked()
            : typedIn!.Text is { Length: > 0 } words && words.Trim() is { Length: > 0 } value ? value
            : State.Own is { Length: 0 } ? string.Empty : null;
        set
        {
            if (list is not null)
            {
                list.SelectedItem = list.Items.OfType<ComboBoxItem>().First(i => string.Equals(i.Tag as string, value, StringComparison.OrdinalIgnoreCase));
            }
            else if (boxes is not null)
            {
                IReadOnlyList<string> ticked = ProjectSettings.FrameworksIn(value ?? State.Value);
                foreach (CheckBox box in boxes.Children.OfType<CheckBox>())
                {
                    box.IsChecked = ticked.Contains((string)box.Tag!, StringComparer.OrdinalIgnoreCase);
                }
            }
            else
            {
                typedIn!.Text = value;
            }
        }
    }

    /// <summary>What the person changed of it; null for nothing.</summary>
    public PropertyChange? Change => State.Held is null && !string.Equals(Chosen, State.Own, StringComparison.Ordinal) ? new PropertyChange(Setting.Name, Chosen) : null;

    /// <summary>The person changed the value, or changed it back.</summary>
    public event EventHandler? Changed;

    /// <summary>Why its value is refused, under its editor while it is.</summary>
    public Words? Refusal
    {
        get => why ?? (boxes is not null && State.Held is null && Ticked() is { Length: 0 } ? W.NoFramework : null);
        set
        {
            why = value;
            SayRefusal();
        }
    }

    /// <summary>What is said of the value once it is changed; null for nothing.</summary>
    public Words? Note
    {
        get => ShownWords.Of(note, TextBlock.TextProperty);
        set
        {
            ShownWords.Set(note, TextBlock.TextProperty, value);
            note.IsVisible = value is not null;
        }
    }

    /// <summary>The lines saying which file sets what, each a link to its line.</summary>
    public SaidOver Said => said;

    /// <summary>What applies without the project's own line, asked again as another row changed.</summary>
    public void ShowDefaults(IReadOnlyList<string> defaults)
    {
        if (defaults.Count == 0 || defaults.SequenceEqual(State.Defaults))
        {
            return;
        }
        State = State with { Defaults = defaults };
        if (list?.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Tag is null) is { } first)
        {
            ShownWords.Set(first, ContentControl.ContentProperty, DefaultSaid());
            (list as DropDown)?.SayChoices();
        }
        if (typedIn is not null)
        {
            typedIn.PlaceholderText = string.Join(", ", defaults);
        }
    }

    /// <summary>A setting's name as its row says it.</summary>
    private static Words Named(string project, ProjectSetting setting) => setting.Name switch
    {
        MSBuildNames.TargetFramework => W.TargetFramework,
        MSBuildNames.TargetFrameworks => W.TargetFrameworks,
        MSBuildNames.OutputType => W.OutputType,
        MSBuildNames.AssemblyName => W.AssemblyName,
        MSBuildNames.RootNamespace => W.RootNamespace,
        MSBuildNames.ApplicationIcon => W.Icon,
        MSBuildNames.LangVersion => W.LanguageVersion(Words.Code(Path.GetExtension(project).Equals(".fsproj", StringComparison.OrdinalIgnoreCase) ? "F#" : "C#")),
        MSBuildNames.Nullable => W.Nullable,
        MSBuildNames.OptionStrict => W.OptionStrict,
        MSBuildNames.ImplicitUsings => W.ImplicitUsings,
        MSBuildNames.AllowUnsafeBlocks => W.UnsafeCode,
        MSBuildNames.TreatWarningsAsErrors => W.WarningsAsErrors,
        MSBuildNames.GenerateDocumentationFile => W.DocumentationFile,
        MSBuildNames.Version => W.Version,
        MSBuildNames.Authors => W.Authors,
        MSBuildNames.Company => W.Company,
        MSBuildNames.Description => W.Description,
        MSBuildNames.Copyright => W.Copyright,
        MSBuildNames.PackageLicenseExpression => W.License,
        MSBuildNames.PackageProjectUrl => W.ProjectAddress,
        _ => Words.Verbatim(setting.Name),
    };

    /// <summary>A value as its list says it: a choice of the setting's in words, any other as MSBuild has it.</summary>
    private Words ValueSaid(string value) =>
        !Setting.Choices.Contains(value, StringComparer.OrdinalIgnoreCase) ? Words.Verbatim(value) : value.ToLowerInvariant() switch
        {
            "library" => W.Library,
            "exe" => W.Program,
            "winexe" => W.WindowedProgram,
            "enable" or "true" or "on" => W.On,
            "disable" or "false" or "off" => W.Off,
            "warnings" => W.NullableWarnings,
            "annotations" => W.NullableAnnotations,
            "latest" => W.Latest,
            "preview" => W.Preview,
            _ => Words.Verbatim(value),
        };

    private Words DefaultSaid() => State.Defaults is [{ Length: > 0 }, ..] defaults
        ? W.Default(Words.Joined(", ", [.. defaults.Select(ValueSaid)])) : W.DefaultAlone;

    private void Fill()
    {
        filling = true;
        if (list is not null)
        {
            IReadOnlyList<string> offered = Setting.IsFramework ? place.Frameworks : Setting.Choices;
            // The project's own is offered as it writes it, whatever the list would call it.
            string[] values = [.. offered.Where(c => !string.Equals(c, State.Own, StringComparison.OrdinalIgnoreCase) || c == State.Own),
                .. State.Own is { Length: > 0 } own && !offered.Contains(own, StringComparer.Ordinal) ? [own] : Array.Empty<string>()];
            // A project needs a framework, so there is no going without a line of its own where nothing else gives it one.
            bool without = !Setting.IsFramework || State.Own is null || State.Defaults is [{ Length: > 0 }, ..];
            list.ItemsSource = (ComboBoxItem[])[.. without ? [new ComboBoxItem { [ShownWords.ContentProperty] = DefaultSaid() }] : Array.Empty<ComboBoxItem>(),
                .. values.Select(v => new ComboBoxItem { [ShownWords.ContentProperty] = ValueSaid(v), Tag = v })];
            Chosen = State.Held is null ? State.Own : null;
        }
        else if (boxes is not null)
        {
            Chosen = State.Value;
        }
        else if (typedIn is not null)
        {
            typedIn.PlaceholderText = string.Join(", ", State.Defaults);
            TypedText.Set(typedIn, State.Held is null ? State.Own : Short(State.Value));
        }
        filling = false;
    }

    /// <summary>The editor greyed, saying why, where the project's own plain line can't set the value, shown as it is.</summary>
    private void Lock(Control editor)
    {
        said.Lines = [.. Lines()];
        if (State.Held is null && !OnFramework)
        {
            return;
        }
        if (list is not null)
        {
            list.ItemsSource = (ComboBoxItem[])[new ComboBoxItem { [ShownWords.ContentProperty] = ValueSaid(State.Value), Tag = State.Own }];
            list.SelectedIndex = 0;
        }
        foreach (Control part in editor is BrowseRow browse ? [browse.Field, browse.Browse] : boxes is not null ? boxes.Children : (IEnumerable<Control>)[editor])
        {
            ToolButtons.Grey(part, said.Lines[0].Said);
        }
    }

    /// <summary>Whether it is the framework of a project on .NET Framework, which another command moves.</summary>
    public bool OnFramework => Setting.Name == MSBuildNames.TargetFramework && State.Value.Length > 0 && FrameworkNames.IsNetFramework(State.Value);

    /// <summary>Which file says what of the setting, each line leading to its place.</summary>
    private IEnumerable<SaidLine> Lines()
    {
        SaidLine Where(ProjectSettingPlace at) => new(at.Condition is { } condition ? W.SetsWhere(file: Way(at), setting: Setting.Name, value: Short(at.Value), condition: Whole(condition))
            : W.Sets(file: Way(at), setting: Setting.Name, value: Short(at.Value)), new SetPlace(at.Path, at.Line));
        if (OnFramework)
        {
            yield return new SaidLine(W.OnFramework(ActionTitles.UpgradeFramework)) { Act = place.Upgrade };
        }
        switch (State.Held)
        {
            case (ProjectSettingHeld.Computed, { } at):
                yield return at.Value.Contains("$(", StringComparison.Ordinal) || at.Value.Contains("@(", StringComparison.Ordinal)
                    ? new SaidLine(W.Writes(file: Way(at), setting: Setting.Name, value: Whole(Short(at.Value))), new SetPlace(at.Path, at.Line)) : Where(at);
                break;
            case (ProjectSettingHeld.Later, { } at):
                yield return new SaidLine(W.SetsAfter(file: Way(at), setting: Setting.Name, value: Short(at.Value)), new SetPlace(at.Path, at.Line));
                break;
            case (ProjectSettingHeld.Condition, { } at):
                yield return Where(at);
                break;
            default:
                if (State.Own is { Length: > 0 } own && !own.Equals(State.Value, StringComparison.OrdinalIgnoreCase))
                {
                    yield return new SaidLine(W.MakesIt(ValueSaid(State.Value)));
                }
                if (State.Imported is { } imported)
                {
                    yield return Where(imported);
                }
                break;
        }
        foreach (ProjectSettingPlace elsewhere in State.Elsewhere)
        {
            yield return Where(elsewhere);
        }
    }

    /// <summary>A value as a line says it: its first line, cut where it runs long.</summary>
    public static string Short(string value)
    {
        int end = value.AsSpan().IndexOfAny('\r', '\n');
        return TextCuts.To(end < 0 ? value : value[..end].TrimEnd() + "…", LongestValue);
    }

    /// <summary>A condition with each property it names ("$(Configuration)") kept on one line.</summary>
    public static string Whole(string condition) => condition.Replace("$(", "$\u2060(", StringComparison.Ordinal);

    /// <summary>A file by its way from the open folder, as the rows of Settings name an .editorconfig.</summary>
    private string Way(ProjectSettingPlace at) => place.Folder is { } folder && PathNames.Route(at.Path, folder) is var way && !way.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(way)
        ? "./" + way : PathNames.Shown(at.Path, null);

    private CheckBox Box(string framework)
    {
        CheckBox box = new() { [ShownWords.ContentProperty] = Words.Verbatim(framework), Tag = framework };
        box.IsCheckedChanged += (_, _) => Hear();
        return box;
    }

    /// <summary>The frameworks ticked, those the project has in its order and the rest after them; null where they are what
    /// applies without a line of the project's own.</summary>
    private string? Ticked()
    {
        string[] ticked = [.. boxes!.Children.OfType<CheckBox>().Where(b => b.IsChecked == true).Select(b => (string)b.Tag!)];
        bool Are(string? value) => value is { Length: > 0 } && ProjectSettings.FrameworksIn(value) is var those && those.Count == ticked.Length && ticked.All(t => those.Contains(t, StringComparer.OrdinalIgnoreCase));
        return Are(State.Own) ? State.Own : State.Defaults is [{ } alone] && Are(alone) ? null : string.Join(Separator, ticked);
    }

    private void Hear()
    {
        if (filling)
        {
            return;
        }
        why = null;
        SayRefusal();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void SayRefusal()
    {
        Words? refused = Refusal;
        ShownWords.Set(refusal, TextBlock.TextProperty, refused);
        refusal.IsVisible = refused is not null;
    }
}
