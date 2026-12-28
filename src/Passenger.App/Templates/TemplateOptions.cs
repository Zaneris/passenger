using System.Globalization;
using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Templates;

/// <summary>A template's options as New Project and New Item show them: each a checkbox, a list of its choices or a box
/// for text, enabled as its condition allows with the others as they are, a value the person set kept by the next
/// template with the option; with what they come to on dotnet new's command line, and why one would be refused.</summary>
public sealed class TemplateOptions
{
    private readonly Dictionary<string, string> values = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> byPerson = new(StringComparer.Ordinal);
    private readonly List<(TemplateOption Option, Control Row, Control Editor)> shown = [];

    /// <summary>The rest of a template's options where it picked some to show, opened by the person and kept open across
    /// templates.</summary>
    private readonly FormFold more = new();

    /// <summary>Set while it sets a list's choice itself, so the choice is not taken for the person's.</summary>
    private bool setting;

    /// <summary>Where the options are shown, one row each, but those under More options.</summary>
    public StackPanel Panel { get; } = new() { Spacing = FormRows.Between };

    /// <summary>More options and the rows it opens, shown where a template has some; its dialog places it last.</summary>
    public StackPanel Folded { get; }

    public TemplateOptions() => Folded = new StackPanel { Spacing = FormRows.Between, IsVisible = false, Children = { more.Opener, more.Rows } };

    /// <summary>The name of the project the options are for, which a choice's words may use.</summary>
    public string ProjectName
    {
        get;
        set
        {
            field = value;
            SayChoices();
        }
    } = string.Empty;

    /// <summary>Why an option can't be had, as the dialog says; null for none.</summary>
    private Func<TemplateOption, Words?>? refused;

    /// <summary>Under each list of choices, what the one chosen comes to.</summary>
    private readonly List<(TemplateOption Option, TextBlock Note)> chosen = [];

    /// <summary>What is said under a list of the choice it stands on, by the option's label; null for none.</summary>
    public string? Said(string label) => chosen.FirstOrDefault(c => c.Option.Label == label).Note is { IsVisible: true } note ? note.Text : null;

    private void SayChoices()
    {
        foreach ((TemplateOption option, TextBlock note) in chosen)
        {
            string value = values.GetValueOrDefault(option.Name, option.Default);
            Words? said = BlazorChoices.Of(option, value, ProjectName)
                ?? (option.Choices.FirstOrDefault(c => c.Value.Equals(value, StringComparison.OrdinalIgnoreCase))?.Description is { Length: > 0 } own ? Words.Verbatim(own) : null);
            ShownWords.Set(note, TextBlock.TextProperty, said);
            note.IsVisible = said is not null;
        }
    }

    /// <summary>A value changed, or what is enabled with it: what the options come to has changed.</summary>
    public event Action? Changed;

    /// <summary>The labels of the options shown now.</summary>
    public IReadOnlyList<string> Labels => [.. shown.Select(s => s.Option.Label)];

    /// <summary>The control that sets an option, by its label, for a click; null when none is shown.</summary>
    public Control? Editor(string label) => shown.FirstOrDefault(s => s.Option.Label == label).Editor;

    /// <summary>A template variant's options, but those named in <paramref name="asked"/>, which the dialog asks itself; and
    /// under More options, last, a row of the dialog's own (<paramref name="also"/>), held open while <paramref name="set"/>
    /// says the person changed it; one <paramref name="refuses"/> says why it can't be had greyed with that, and off.</summary>
    public void Show(TemplateVariant variant, IReadOnlySet<string>? asked = null, Control? also = null, bool set = false, Func<TemplateOption, Words?>? refuses = null)
    {
        refused = refuses;
        Panel.Children.Clear();
        more.Rows.Children.Clear();
        shown.Clear();
        chosen.Clear();
        values.Clear();
        foreach (TemplateOption option in variant.Options.Where(o => asked?.Contains(o.Name) != true))
        {
            string value = refuses?.Invoke(option) is not null ? "false" : byPerson.TryGetValue(option.Name, out string? kept) && (option.Kind != TemplateOptionKind.Choice || option.Choices.Any(c => c.Value == kept))
                ? kept : option.Default;
            values[option.Name] = value;
            // One of the rest says what it is under its field, where its switch or name alone may not.
            TextBlock[] said = refuses?.Invoke(option) is { } whyNot ? [FormRows.Note(whyNot)] : !option.Picked && option.Description is { IsEmpty: false } description ? [FormRows.Note(description)] : [];
            // A template's option says what its template says of it, in every language; Passenger's own templates word theirs.
            Words label = option.Shown;
            Control editor;
            Control row;
            switch (option.Kind)
            {
                case TemplateOptionKind.Bool:
                    CheckBox box = new() { [ShownWords.ContentProperty] = label, IsChecked = IsTrue(value) != option.Inverted };
                    box.IsCheckedChanged += (_, _) => Set(option, (box.IsChecked == true) != option.Inverted ? "true" : "false");
                    editor = box;
                    row = Row(null, box, said);
                    break;
                case TemplateOptionKind.Choice:
                    FormDropDown choices = new() { ItemsSource = DropDown.Choices(option.Choices.Select(c => c.Shown)) };
                    choices.SelectedIndex = Math.Max(0, option.Choices.ToList().FindIndex(c => c.Value.Equals(value, StringComparison.OrdinalIgnoreCase)));
                    choices.SelectionChanged += (_, _) =>
                    {
                        if (!setting && choices.SelectedIndex >= 0)
                        {
                            Set(option, option.Choices[choices.SelectedIndex].Value);
                        }
                    };
                    editor = choices;
                    if (option.Picked && option.Choices.Any(c => c.Description is { Length: > 0 } || BlazorChoices.Of(option, c.Value, ProjectName) is not null))
                    {
                        TextBlock note = FormRows.Note();
                        chosen.Add((option, note));
                        said = [.. said, note];
                    }
                    row = Row(label, choices, said);
                    break;
                default:
                    TextBox text = new() { Text = value, MaxWidth = 360, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 240 };
                    TypedText.Hear(text, () => Set(option, text.Text ?? string.Empty));
                    editor = text;
                    row = Row(label, text, said);
                    break;
            }
            if (option.Picked && option.Description is { IsEmpty: false } tip)
            {
                ShownWords.Set(row, ToolTip.TipProperty, tip);
            }
            (option.More ? more.Rows : Panel).Children.Add(row);
            shown.Add((option, row, editor));
        }
        if (also is not null)
        {
            more.Rows.Children.Add(also);
        }
        Folded.IsVisible = more.Rows.Children.Count > 0;
        more.Said = TemplateWords.MoreOptions(more.Rows.Children.Count);
        // A value the person set among them stays in sight, as it goes to the command line.
        more.IsOpen |= set || shown.Any(s => s.Option.More && !string.Equals(values[s.Option.Name], s.Option.Default, StringComparison.OrdinalIgnoreCase));
        Enable();
    }

    /// <summary>The link that opens the options waiting under More options, while a template has some.</summary>
    public Button MoreOptions => more.Opener;

    /// <summary>No options, as for a template that has none to show.</summary>
    public void Clear()
    {
        Panel.Children.Clear();
        more.Rows.Children.Clear();
        Folded.IsVisible = false;
        shown.Clear();
        chosen.Clear();
        values.Clear();
    }

    /// <summary>dotnet new's arguments for the options: each enabled and changed from its default, by the command line's
    /// name for it (or the one it takes it through, <see cref="TemplateOption.Through"/>).</summary>
    public IEnumerable<string> Arguments()
    {
        foreach ((TemplateOption each, _, Control editor) in shown.Where(s => !s.Option.Passengers))
        {
            if (editor.IsEnabled && values.TryGetValue(each.Name, out string? value) && !string.Equals(value, each.Default, StringComparison.OrdinalIgnoreCase))
            {
                if (each.Through is { } through)
                {
                    yield return $"--{through.Option}";
                    yield return through.Opposite ? (IsTrue(value) ? "false" : "true") : value;
                }
                else
                {
                    yield return $"--{each.Option}";
                    yield return value;
                }
            }
        }
    }

    /// <summary>The value of an option shown, by its name; empty for one that is not.</summary>
    public string Value(string name) => values.GetValueOrDefault(name, string.Empty);

    /// <summary>An option's value as it stands: what the person chose, else its default.</summary>
    public string ValueOf(TemplateOption option) => values.GetValueOrDefault(option.Name, option.Default);

    /// <summary>Why the options would be refused: one needed left empty, a number that does not read; null when none.</summary>
    public Words? WhyNot()
    {
        foreach ((TemplateOption option, _, _) in shown.Where(s => s.Editor.IsEnabled))
        {
            string value = values.GetValueOrDefault(option.Name, option.Default);
            if (option.Required && value.Length == 0)
            {
                return TemplateWords.OptionNeeded(option.Label);
            }
            if (option.Kind == TemplateOptionKind.Integer && value.Length > 0 && !long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
            {
                return TemplateWords.IntegerNeeded(option.Label);
            }
            if (option.Kind == TemplateOptionKind.Float && value.Length > 0 && !double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            {
                return TemplateWords.FloatNeeded(option.Label);
            }
        }
        return null;
    }

    /// <summary>A row of a dialog's form: its label (none for a checkbox, which carries its own) and what sets it, the label
    /// at the top of a field with words under it.</summary>
    public static Control Row(Words? label, Control editor, IReadOnlyList<TextBlock>? notes = null, bool top = false)
    {
        if (editor is ComboBox)
        {
            editor.HorizontalAlignment = HorizontalAlignment.Left;
        }
        return FormRows.Of(label, editor, notes ?? [], top);
    }

    /// <summary>What a project has of an option its template turns off, where that is not the option's value: VSTest for a
    /// test template's Test runner, as a test project runs on the Testing Platform only where its template sets that up.</summary>
    private static string? WhenOff(TemplateOption option) => option.Name.Equals("TestRunner", StringComparison.OrdinalIgnoreCase)
        ? option.Choices.FirstOrDefault(c => c.Value.Equals("VSTest", StringComparison.OrdinalIgnoreCase))?.Value
        : null;

    private void Set(TemplateOption option, string value)
    {
        values[option.Name] = value;
        byPerson[option.Name] = value;
        Enable();
    }

    /// <summary>Enables each option its template's condition allows with the others as they are now; a list turned off
    /// shows what the project will have (<see cref="WhenOff"/>), its value kept for when it is on again.</summary>
    private void Enable()
    {
        foreach ((TemplateOption option, Control row, Control editor) in shown)
        {
            editor.IsEnabled = refused?.Invoke(option) is null && TemplateConditions.IsEnabled(option.EnabledWhen, values);
            ListRow.Dim(row, !editor.IsEnabled);
            if (editor is ComboBox choices)
            {
                string value = (editor.IsEnabled ? null : WhenOff(option)) ?? values.GetValueOrDefault(option.Name, option.Default);
                int at = option.Choices.ToList().FindIndex(c => c.Value.Equals(value, StringComparison.OrdinalIgnoreCase));
                bool was = setting;
                setting = true;
                choices.SelectedIndex = Math.Max(0, at);
                setting = was;
            }
        }
        SayChoices();
        Changed?.Invoke();
    }

    private static bool IsTrue(string value) => value.Equals("true", StringComparison.OrdinalIgnoreCase);
}
