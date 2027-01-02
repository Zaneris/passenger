using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Passenger.App.CSharp;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages.CSharp;

namespace Passenger.App.Settings;

/// <summary>The Editor | Live Templates page: the templates down the left, each its shortcut in bold and its
/// description, sorted by name, under New Template, Clone And Edit Template and Delete Template; the chosen one's
/// editor on the right (Shortcut, Description, Options, Availability, Use in, Mnemonic, Edit variables, then its text).
/// Each row's check box turns a template off or on again. Every change goes back to the settings being edited at once,
/// kept as differences from the built-in templates.</summary>
public sealed class LiveTemplatesPane : ListPane
{
    /// <summary>The names of the places a template is offered: short in its editor's Availability, long in its
    /// Availability configuration.</summary>
    public static readonly (TemplateAvailability Place, Words Short, Words Long)[] Places =
    [
        (TemplateAvailability.Statements, SettingsWords.PlaceStatements, SettingsWords.PlaceStatementsLong),
        (TemplateAvailability.TypeMembers, SettingsWords.PlaceTypeMembers, SettingsWords.PlaceTypeMembersLong),
        (TemplateAvailability.TypesAndNamespaces, SettingsWords.PlaceTypesAndNamespaces, SettingsWords.PlaceTypesAndNamespacesLong),
        (TemplateAvailability.Expressions, SettingsWords.PlaceExpressions, SettingsWords.PlaceExpressionsLong),
        (TemplateAvailability.LineStart, SettingsWords.PlaceLineStart, SettingsWords.PlaceLineStart),
        (TemplateAvailability.Everywhere, SettingsWords.PlaceEverywhere, SettingsWords.PlaceEverywhere),
        (TemplateAvailability.XamlElements, SettingsWords.PlaceXamlElements, SettingsWords.PlaceXamlElementsLong),
        (TemplateAvailability.XamlOneElement, SettingsWords.PlaceXamlOneElement, SettingsWords.PlaceXamlOneElementLong),
        (TemplateAvailability.AvaloniaElements, SettingsWords.PlaceAvaloniaElements, SettingsWords.PlaceAvaloniaElementsLong),
    ];

    private readonly Action<IReadOnlyList<LiveTemplate>> changed;
    private readonly TemplateDefaults defaults;
    private readonly List<LiveTemplate> templates;
    private readonly RowList list = new() { Classes = { StyleClasses.Tree } };
    private readonly Control form;
    private readonly EmptyState nothing = new(SettingsWords.NoTemplateChosen);
    private readonly TextBlock mnemonicSaid = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Normal, 0, 0, 0) };
    private readonly TextBlock variablesSaid = new() { Classes = { StyleClasses.Muted }, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };

    /// <summary>Set while the fields show a template, so what they hold then is no edit of it.</summary>
    private bool showing;

    /// <param name="defaults">Whether a built-in template's kept change differs from a fresh Passenger's, and its restore,
    /// as Settings' Restore Defaults tells and restores any setting.</param>
    public LiveTemplatesPane(IReadOnlyList<LiveTemplate> templates, Action<IReadOnlyList<LiveTemplate>> changed, TemplateDefaults defaults)
    {
        FormRows.Scope(this);
        this.templates = [.. templates];
        this.changed = changed;
        this.defaults = defaults;
        NewButton = ToolButtons.Of(IconKeys.Add, SettingsWords.NewTemplate, () => New());
        CloneButton = ToolButtons.Of(IconKeys.Copy, SettingsWords.CloneTemplate, () => Clone());
        DeleteButton = ToolButtons.Of(IconKeys.Minimize, SettingsWords.DeleteTemplate, () => Delete());
        RestoreButton = ToolButtons.Of(IconKeys.Rollback, SettingsWords.RestoreTemplate, () => Restore());
        ReusedRows.Use(list, RowView);
        ListKeys.Act(list, new ListActs { Remove = Delete });
        list.SelectionChanged += (_, _) => ShowChosen();
        ShownWords.Follow(this, ShowChosen);

        ShortcutBox = new TextBox();
        DescriptionBox = new TextBox();
        TypedText.Hear(ShortcutBox, () => Edit(t => t with { Abbreviation = ShortcutBox.Text?.Trim() ?? string.Empty }, relist: true));
        TypedText.Hear(DescriptionBox, () => Edit(t => t with { Description = DescriptionBox.Text ?? string.Empty }, relist: true));
        ReformatBox = new CheckBox { [ShownWords.ContentProperty] = SettingsWords.Reformat };
        ShownWords.Set(ReformatBox, ToolTip.TipProperty, SettingsWords.ReformatTip);
        ReformatBox.IsCheckedChanged += (_, _) => Edit(t => t with { Reformat = ReformatBox.IsChecked == true });
        AvailabilityText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        AvailabilityButton = new Button { Content = "…", Padding = new Thickness(Gaps.Normal, 0), Margin = new Thickness(Gaps.Normal, 0, 0, 0) };
        ToolButtons.Tip(AvailabilityButton, SettingsWords.AvailabilityTitle);
        AvailabilityButton.Click += (_, _) => IdeErrors.Observe(ConfigureAvailability());
        GenerationButton = Use(SettingsWords.UseGeneration, TemplateUse.Generation);
        SurroundButton = Use(SettingsWords.UseSurround, TemplateUse.Surround);
        BothButton = Use(SettingsWords.UseBoth, TemplateUse.Both);
        MnemonicBox = new TextBox { Width = 44, [ShownWords.NameProperty] = SettingsWords.Mnemonic };
        TypedText.Hear(MnemonicBox, Mnemonic);
        EditVariablesButton = new Button { [ShownWords.ContentProperty] = SettingsWords.EditVariables };
        EditVariablesButton.Click += (_, _) => IdeErrors.Observe(EditVariables());
        TextBox = new TextBox
        {
            [ShownWords.NameProperty] = SettingsWords.TemplateText,
            AcceptsReturn = true,
            AcceptsTab = true,
            TextWrapping = TextWrapping.NoWrap,
            Classes = { StyleClasses.Code },
            Margin = new Thickness(0, Gaps.Wide, 0, 0),
        };
        TypedText.Hear(TextBox, () => Edit(t => WithText(t, (TextBox.Text ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal))));

        StackPanel rows = new()
        {
            Spacing = Gaps.Normal,
            Children =
            {
                Row(SettingsWords.TemplateShortcut, ShortcutBox),
                Row(SettingsWords.Description, DescriptionBox),
                Row(SettingsWords.TemplateOptions, ReformatBox),
                Row(SettingsWords.Availability, new DockPanel { Children = { Docked(AvailabilityButton, Dock.Right), AvailabilityText } }),
                Row(SettingsWords.UseIn, new WrapPanel { ItemSpacing = Gaps.Group, LineSpacing = Gaps.Tight, Children = { GenerationButton, SurroundButton, BothButton } }),
                Row(SettingsWords.Mnemonic, new StackPanel { Orientation = Orientation.Horizontal, Children = { MnemonicBox, mnemonicSaid } }),
                Row(string.Empty, new DockPanel { Children = { Docked(EditVariablesButton, Dock.Left), variablesSaid } }),
            },
        };
        variablesSaid.Margin = new Thickness(Gaps.Normal, 0, 0, 0);
        DockPanel editor = new();
        SetDock(rows, Dock.Top);
        editor.Children.Add(rows);
        editor.Children.Add(TextBox);
        form = editor;

        StackPanel tools = new() { Orientation = Orientation.Horizontal, Spacing = Gaps.Hair, Margin = new Thickness(0, 0, 0, Gaps.Tight), Children = { NewButton, CloneButton, DeleteButton, RestoreButton } };
        Border framed = new() { Classes = { StyleClasses.Framed }, Child = list };
        DockPanel left = new();
        SetDock(tools, Dock.Top);
        left.Children.Add(tools);
        left.Children.Add(framed);
        Panel chosen = new() { Children = { form, nothing } };
        Children.Add(left);
        Children.Add(chosen);
        Lay(left, chosen, 260, 560);
        List();
        list.SelectedIndex = 0;
        ShowChosen();
    }

    public Button NewButton { get; }

    public Button CloneButton { get; }

    public Button DeleteButton { get; }

    /// <summary>Puts a built-in template back as it ships.</summary>
    public Button RestoreButton { get; }

    public TextBox ShortcutBox { get; }

    public TextBox DescriptionBox { get; }

    public CheckBox ReformatBox { get; }

    /// <summary>Where the chosen template is offered, in words.</summary>
    public TextBlock AvailabilityText { get; }

    /// <summary>Opens the Availability configuration for the chosen template.</summary>
    public Button AvailabilityButton { get; }

    public RadioButton GenerationButton { get; }

    public RadioButton SurroundButton { get; }

    public RadioButton BothButton { get; }

    public TextBox MnemonicBox { get; }

    public Button EditVariablesButton { get; }

    public TextBox TextBox { get; }

    /// <summary>The templates as listed, by shortcut.</summary>
    public IReadOnlyList<LiveTemplate> Rows => list.ItemsSource as IReadOnlyList<LiveTemplate> ?? [];

    /// <summary>The template chosen in the list, as the fields show it.</summary>
    public LiveTemplate? Chosen => list.SelectedItem as LiveTemplate;

    /// <summary>Chooses a template in the list by its shortcut, scrolled into view; false when none has it.</summary>
    public bool Choose(string shortcut)
    {
        if (Rows.FirstOrDefault(t => t.Abbreviation == shortcut) is not { } row)
        {
            return false;
        }
        list.SelectedItem = row;
        list.ScrollIntoView(row);
        return true;
    }

    /// <summary>Where the list is scrolled to.</summary>
    public Vector Scrolled => list.Scroll?.Offset ?? default;

    /// <summary>The template of a key chosen, where one has it, and the list scrolled to <paramref name="scrolled"/>, as a
    /// restore that made the list again keeps both from the list before.</summary>
    public void Keep(string? key, Vector scrolled)
    {
        if (Rows.FirstOrDefault(t => t.Key == key) is { } row)
        {
            list.SelectedItem = row;
        }
        list.UpdateLayout();
        if (list.Scroll is { } scroll)
        {
            scroll.Offset = scrolled;
        }
    }

    /// <summary>A template's check box in the list, which turns it off or on again.</summary>
    public CheckBox? EnabledBox(string shortcut)
    {
        LiveTemplate? row = Rows.FirstOrDefault(t => t.Abbreviation == shortcut);
        return row is null ? null : (list.ContainerFromItem(row) as ListBoxItem)?.GetVisualDescendants().OfType<CheckBox>().FirstOrDefault();
    }

    /// <summary>The words for where a template is offered: the places' short names, the first two and a count past
    /// three, "nowhere" for none.</summary>
    public static Words Said(TemplateAvailability where)
    {
        Words[] names = [.. Places.Where(p => where.HasFlag(p.Place)).Select(p => p.Short)];
        return names.Length switch
        {
            0 => SettingsWords.Nowhere,
            <= 3 => names.Aggregate(SettingsWords.ThenAnother),
            _ => SettingsWords.PlacesAndMore(names[0], names[1], names.Length - 2),
        };
    }

    /// <summary>New Template: an empty one to fill in, typed where a statement goes, its shortcut ready to
    /// type.</summary>
    private void New()
    {
        LiveTemplate added = new(Unique("template"), string.Empty, TemplateScope.Statement, string.Empty, []) { Key = "user-" + Guid.NewGuid().ToString("N") };
        templates.Add(added);
        Changed();
        List();
        Choose(added.Abbreviation);
        Dispatcher.UIThread.Post(() =>
        {
            ShortcutBox.Focus();
            ShortcutBox.SelectAll();
        }, DispatcherPriority.Loaded);
    }

    /// <summary>Clone And Edit Template: a copy of the chosen one as one of the person's own.</summary>
    private void Clone()
    {
        if (Chosen is not { } source)
        {
            return;
        }
        LiveTemplate copy = source with { Key = "user-" + Guid.NewGuid().ToString("N"), BuiltIn = false, Abbreviation = Unique(source.Abbreviation), Mnemonic = null };
        templates.Add(copy);
        Changed();
        List();
        Choose(copy.Abbreviation);
    }

    /// <summary>Delete Template, for one of the person's own; a built-in one is turned off by its check box instead, so
    /// it can be turned on again.</summary>
    private void Delete()
    {
        if (Chosen is not { BuiltIn: false } removed)
        {
            return;
        }
        int at = list.SelectedIndex;
        templates.Remove(removed);
        Changed();
        List();
        list.SelectedIndex = Math.Min(at, Rows.Count - 1);
    }

    /// <summary>A built-in template as it ships, the person's changes to it dropped as Restore Defaults drops a setting's.</summary>
    private void Restore()
    {
        if (Chosen is not { BuiltIn: true } chosen || !defaults.Differs(chosen.Key))
        {
            return;
        }
        IReadOnlyList<LiveTemplate> now = defaults.Restore(chosen.Key);
        templates.Clear();
        templates.AddRange(now);
        List();
        if (templates.FirstOrDefault(t => t.Key == chosen.Key) is { } shipped)
        {
            Choose(shipped.Abbreviation);
        }
    }

    private string Unique(string stem)
    {
        string name = stem;
        for (int n = 1; templates.Any(t => t.Abbreviation == name); n++)
        {
            name = stem + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        return name;
    }

    /// <summary>Changes the chosen template as a field says, unless the fields are only showing it.</summary>
    private void Edit(Func<LiveTemplate, LiveTemplate> change, bool relist = false)
    {
        if (showing || Chosen is not { } chosen)
        {
            return;
        }
        LiveTemplate after = change(chosen);
        templates[templates.FindIndex(t => t.Key == chosen.Key)] = after;
        Changed();
        // The list shows the change as it is made; the fields hold what they show already.
        showing = true;
        try
        {
            if (relist)
            {
                List();
            }
            else
            {
                list.ItemsSource = (LiveTemplate[])[.. Rows.Select(t => t.Key == after.Key ? after : t)];
            }
            list.SelectedItem = Rows.FirstOrDefault(t => t.Key == after.Key);
        }
        finally
        {
            showing = false;
        }
        ShowState(after);
    }

    /// <summary>Every variable a template's text named since the page opened, by its key, in order: a name half typed, or a '$' before it
    /// that pairs the rest anew, is none of the text's for a moment.</summary>
    private readonly Dictionary<string, TemplateVariable[]> everNamed = new(StringComparer.Ordinal);

    /// <summary>A template with new text: its variables follow it, those it names keeping what they were set to, also where it named them
    /// before.</summary>
    private LiveTemplate WithText(LiveTemplate template, string text)
    {
        TemplateVariable[] before = everNamed.GetValueOrDefault(template.Key) ?? [];
        TemplateVariable[] known = [.. before.Select(b => template.Variables.FirstOrDefault(v => v.Name == b.Name) ?? b),
            .. template.Variables.Where(v => before.All(b => b.Name != v.Name))];
        everNamed[template.Key] = known;
        List<string> named = LiveTemplates.Names(text);
        return template with { Text = text, Variables = [.. known.Where(v => named.Contains(v.Name))] };
    }

    private void Changed() => changed(templates);

    private void Mnemonic()
    {
        string typed = MnemonicBox.Text?.Trim() ?? string.Empty;
        bool fits = typed.Length == 0 || typed is [char digit] && char.IsAsciiDigit(digit);
        ShownWords.Set(mnemonicSaid, TextBlock.TextProperty, fits ? null : SettingsWords.MnemonicOneDigit);
        if (fits)
        {
            Edit(t => t with { Mnemonic = typed.Length == 0 ? null : typed[0] });
        }
    }

    /// <summary>The Availability configuration, over the settings: the places the chosen template is offered.</summary>
    private async Task ConfigureAvailability()
    {
        if (Chosen is not { } chosen || TopLevel.GetTopLevel(this) is not Window owner)
        {
            return;
        }
        (TemplateAvailability where, TemplateUse use) = LiveTemplates.Availability(chosen);
        AvailabilityDialog dialog = new(where, use);
        if (await dialog.ShowDialog<bool>(owner) && Chosen is { } still && still.Key == chosen.Key)
        {
            Edit(t => LiveTemplates.Available(t, dialog.Availability, LiveTemplates.Availability(t).Use));
            ShowChosen();
        }
    }

    /// <summary>Edit variables, over the settings: what the chosen template's variables take their values from, whether
    /// Tab stops at each, and in what order.</summary>
    private async Task EditVariables()
    {
        if (Chosen is not { } chosen || TopLevel.GetTopLevel(this) is not Window owner)
        {
            return;
        }
        TemplateVariablesDialog dialog = new(chosen.VariablesInText());
        if (await dialog.ShowDialog<bool>(owner) && Chosen is { } still && still.Key == chosen.Key)
        {
            Edit(t => t with { Variables = dialog.Variables });
        }
    }

    private RadioButton Use(Words name, TemplateUse use)
    {
        RadioButton button = new() { [ShownWords.ContentProperty] = name, GroupName = "use" + GetHashCode().ToString(System.Globalization.CultureInfo.InvariantCulture) };
        button.IsCheckedChanged += (_, _) =>
        {
            if (button.IsChecked == true)
            {
                Edit(t => LiveTemplates.Available(t, LiveTemplates.Availability(t).Availability, use));
            }
        };
        return button;
    }

    /// <summary>Lists the templates again, sorted by shortcut, ordinal.</summary>
    private void List() => list.ItemsSource = (LiveTemplate[])[.. templates.OrderBy(t => t.Abbreviation.Length > 0 ? t.Abbreviation : t.Description, StringComparer.Ordinal)];

    /// <summary>Shows the chosen template in the fields, or says none is chosen.</summary>
    private void ShowChosen()
    {
        if (showing)
        {
            return;
        }
        LiveTemplate? shown = Chosen;
        form.IsVisible = shown is not null;
        nothing.IsVisible = shown is null;
        ToolButtons.Grey(CloneButton, shown is null ? Refusals.NoRowChosen : null, SettingsWords.CloneTemplate);
        if (shown is null)
        {
            ToolButtons.Grey(DeleteButton, Refusals.NoRowChosen, SettingsWords.DeleteTemplate);
            ToolButtons.Grey(RestoreButton, Refusals.NoRowChosen, SettingsWords.RestoreTemplate);
            return;
        }
        showing = true;
        try
        {
            TypedText.Set(ShortcutBox, shown.Abbreviation);
            TypedText.Set(DescriptionBox, shown.Described.Shown);
            TypedText.Set(TextBox, shown.Text);
            ReformatBox.IsChecked = shown.Reformat;
            TypedText.Set(MnemonicBox, shown.Mnemonic?.ToString() ?? string.Empty);
            ShownWords.Set(mnemonicSaid, TextBlock.TextProperty, null);
            TemplateUse use = LiveTemplates.Availability(shown).Use;
            GenerationButton.IsChecked = use == TemplateUse.Generation;
            SurroundButton.IsChecked = use == TemplateUse.Surround;
            BothButton.IsChecked = use == TemplateUse.Both;
        }
        finally
        {
            showing = false;
        }
        ShowState(shown);
    }

    /// <summary>What follows from a template as it stands: where it is offered, its variables, and which buttons apply.</summary>
    private void ShowState(LiveTemplate shown)
    {
        ShownWords.Set(AvailabilityText, TextBlock.TextProperty, Said(LiveTemplates.Availability(shown).Availability));
        IReadOnlyList<TemplateVariable> variables = shown.VariablesInText();
        ShownWords.Set(variablesSaid, TextBlock.TextProperty, variables.Count == 0 ? SettingsWords.NoVariables : Words.Verbatim(string.Join(", ", variables.Select(v => v.Name))));
        EditVariablesButton.IsEnabled = variables.Count > 0;
        MnemonicBox.IsEnabled = LiveTemplates.Availability(shown).Use != TemplateUse.Generation;
        ToolButtons.Grey(DeleteButton, shown.BuiltIn ? SettingsWords.BuiltInTurnedOff : null, SettingsWords.DeleteTemplate);
        ToolButtons.Grey(RestoreButton, shown.BuiltIn && defaults.Differs(shown.Key) ? null : SettingsWords.NothingToRestore, SettingsWords.RestoreTemplate);
    }

    /// <summary>A row for whichever template the list hands its container: its box, which turns the one it shows on or
    /// off, and its abbreviation in bold with its description after it, muted while it is off.</summary>
    private Control RowView()
    {
        CheckBox enabled = new() { VerticalAlignment = VerticalAlignment.Center };
        TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        ShrinkingRow line = new() { Spacing = Gaps.Small, Children = { enabled, name } };
        RowPeer.Ticks(line, enabled);
        bool setting = false;
        enabled.IsCheckedChanged += (_, _) =>
        {
            if (!setting && line.DataContext is LiveTemplate template)
            {
                Turn(template.Key, enabled.IsChecked == true);
            }
        };
        return line.Showing<LiveTemplate>(template =>
        {
            setting = true;
            enabled.IsChecked = template.Enabled;
            setting = false;
            ShownWords.Set(enabled, ToolTip.TipProperty, template.Enabled ? SettingsWords.TemplateOnTip : SettingsWords.TemplateOffTip);
            string title = template.Abbreviation.Length > 0 ? template.Abbreviation : template.Description.Length > 0 ? template.Described.Shown : SettingsWords.TemplateNoName.Shown;
            name.Inlines!.Clear();
            name.Inlines.Add(new Avalonia.Controls.Documents.Run(title) { FontWeight = FontWeight.Bold });
            if (template.Abbreviation.Length > 0 && template.Description.Length > 0)
            {
                name.Inlines.Add(new Avalonia.Controls.Documents.Run(" " + SettingsWords.TemplateListedDescription(template.Described).Shown));
            }
            name.Classes.Set(StyleClasses.Muted, !template.Enabled);
        });
    }

    private void Turn(string key, bool on)
    {
        int at = templates.FindIndex(t => t.Key == key);
        if (at < 0 || templates[at].Enabled == on)
        {
            return;
        }
        templates[at] = templates[at] with { Enabled = on };
        Changed();
        string? chosen = Chosen?.Key;
        showing = true;
        try
        {
            List();
            list.SelectedItem = Rows.FirstOrDefault(t => t.Key == chosen);
        }
        finally
        {
            showing = false;
        }
        if (Chosen is { } shown)
        {
            ShowState(shown);
        }
    }

    private static Control Row(Words label, Control content) => FormRows.Of(label, content);

    private static Control Docked(Control control, Dock dock)
    {
        SetDock(control, dock);
        return control;
    }
}

/// <summary>A built-in live template's tie to Restore Defaults: whether its kept change (by its key) differs from a fresh
/// Passenger's, and its restore, which answers the templates as the settings then hold them.</summary>
public sealed record TemplateDefaults(Func<string, bool> Differs, Func<string, IReadOnlyList<LiveTemplate>> Restore);
