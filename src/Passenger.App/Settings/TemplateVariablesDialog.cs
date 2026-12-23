using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.CSharp;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Settings;

/// <summary>Edit variables: the template's variables down the left in the order Tab visits them, Up and Down to move
/// one; for the one chosen, its macro (or "No macro selected"), the macro's argument when it takes one, whether it is
/// Editable, and Change macro to choose another. Done hands them back.</summary>
public sealed class TemplateVariablesDialog : IdeWindow
{
    private readonly List<TemplateVariable> variables;
    private readonly ListBox names = new() { Classes = { StyleClasses.Tree } };
    private readonly TextBlock macro = new WrappingWords();
    private readonly TextBlock parameterName;
    private readonly Grid parameterRow;

    /// <summary>Set while the fields show a variable, so what they hold then is no edit of it.</summary>
    private bool showing;

    public TemplateVariablesDialog(IReadOnlyList<TemplateVariable> variables)
    {
        this.variables = [.. variables];
        ShownWords.Set(this, TitleProperty, SettingsWords.EditVariables);
        Width = DialogWidths.Wide;
        Height = 360;
        MinWidth = 480;
        MinHeight = 260;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        Button up = ToolButtons.Of(IconKeys.ArrowUp, SettingsWords.MoveUp, () => Move(-1));
        Button down = ToolButtons.Of(IconKeys.ArrowDown, SettingsWords.MoveDown, () => Move(1));
        names.SelectionChanged += (_, _) => ShowChosen();
        ParameterBox = new TextBox();
        TypedText.Hear(ParameterBox, () => Edit(v => v with { Parameter = ParameterBox.Text ?? string.Empty }));
        EditableBox = new CheckBox { [ShownWords.ContentProperty] = SettingsWords.Editable };
        EditableBox.IsCheckedChanged += (_, _) => Edit(v => v with { Editable = EditableBox.IsChecked == true });
        ChangeMacroButton = new Button { [ShownWords.ContentProperty] = SettingsWords.ChangeMacro };
        ChangeMacroButton.Click += (_, _) => IdeErrors.Observe(ChangeMacro());
        DoneButton = DialogFooter.Default(SettingsWords.Done);
        DoneButton.Click += (_, _) => Close(true);

        parameterRow = FormRows.Of(SettingsWords.Parameter, ParameterBox, out parameterName);
        StackPanel chosen = new()
        {
            Spacing = Gaps.Wide,
            Margin = new Thickness(Gaps.Group, 0, 0, 0),
            Children = { macro, parameterRow, EditableBox, ChangeMacroButton },
        };
        FormRows.Scope(chosen);
        StackPanel moves = new() { Orientation = Orientation.Horizontal, Spacing = Gaps.Hair, Children = { up, down } };
        DockPanel left = new() { Width = 180 };
        DockPanel.SetDock(moves, Dock.Bottom);
        left.Children.Add(moves);
        Border framed = new() { Classes = { StyleClasses.Framed }, Child = names };
        left.Children.Add(framed);
        DockPanel body = new() { [DialogFooter.InsetProperty] = true };
        DockPanel.SetDock(left, Dock.Left);
        body.Children.Add(left);
        body.Children.Add(chosen);
        Content = DialogFooter.Page(body, DialogFooter.Bar(DialogFooter.Of(DoneButton, null)));
        List();
        names.SelectedIndex = 0;
        FirstKeys = names;
    }

    public TextBox ParameterBox { get; }

    public CheckBox EditableBox { get; }

    public Button ChangeMacroButton { get; }

    public Button DoneButton { get; }

    /// <summary>The variables as they stand, in their order.</summary>
    public IReadOnlyList<TemplateVariable> Variables => variables;

    /// <summary>What the chosen variable's macro says it is, as the dialog shows it.</summary>
    public string MacroText => macro.Text ?? string.Empty;

    /// <summary>Chooses a variable by name; false when there is none.</summary>
    public bool Choose(string name)
    {
        int at = variables.FindIndex(v => v.Name == name);
        names.SelectedIndex = at;
        return at >= 0;
    }

    private TemplateVariable? Chosen => names.SelectedIndex >= 0 && names.SelectedIndex < variables.Count ? variables[names.SelectedIndex] : null;

    private void Edit(Func<TemplateVariable, TemplateVariable> change)
    {
        if (!showing && Chosen is { } chosen)
        {
            variables[names.SelectedIndex] = change(chosen);
        }
    }

    private void Move(int step)
    {
        int at = names.SelectedIndex;
        int to = at + step;
        if (at < 0 || to < 0 || to >= variables.Count)
        {
            return;
        }
        (variables[at], variables[to]) = (variables[to], variables[at]);
        List();
        names.SelectedIndex = to;
    }

    private void List() => names.ItemsSource = (string[])[.. variables.Select(v => v.Name)];

    /// <summary>Choose macro, for the chosen variable: none keeps it empty, to be typed.</summary>
    private async Task ChangeMacro()
    {
        if (Chosen is not { } chosen)
        {
            return;
        }
        ChooseMacroDialog dialog = new(chosen.Macro);
        if (await dialog.ShowDialog<bool>(this) && Chosen is { } still && still.Name == chosen.Name)
        {
            Edit(v => v with { Macro = dialog.Macro?.Name ?? string.Empty, Parameter = dialog.Macro?.Name == v.Macro ? v.Parameter : string.Empty });
            ShowChosen();
        }
    }

    private void ShowChosen()
    {
        TemplateVariable? shown = Chosen;
        TemplateMacro? its = shown is null ? null : LiveTemplates.Macros.FirstOrDefault(m => m.Name == shown.Macro);
        showing = true;
        try
        {
            ShownWords.Set(macro, TextBlock.TextProperty, its is null ? SettingsWords.NoMacroSelected : its.Description);
            parameterRow.IsVisible = its?.Parameter is not null;
            ShownWords.Set(parameterName, TextBlock.TextProperty, its?.Parameter?.Capitalized());
            TypedText.Set(ParameterBox, shown?.Parameter ?? string.Empty);
            EditableBox.IsChecked = shown?.Editable ?? true;
        }
        finally
        {
            showing = false;
        }
    }

}

/// <summary>Choose macro: "(No macro)" and every macro by what it does; OK, or a double click, chooses.</summary>
public sealed class ChooseMacroDialog : IdeWindow
{

    private readonly ListBox list = new() { Classes = { StyleClasses.Tree } };

    public ChooseMacroDialog(string current)
    {
        ShownWords.Set(this, TitleProperty, SettingsWords.ChooseMacro);
        Width = DialogWidths.Question;
        Height = 380;
        MinWidth = 360;
        MinHeight = 260;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        list.ItemsSource = Rows([SettingsWords.NoMacroListed, .. LiveTemplates.Macros.Select(m => m.Description)]);
        list.SelectedIndex = LiveTemplates.Macros.ToList().FindIndex(m => m.Name == current) + 1;
        ListKeys.Act(list, new ListActs { Open = () => Close(true) });
        OkButton = DialogFooter.Default();
        OkButton.Click += (_, _) => Close(true);
        Content = DialogFooter.Page(new Border { Classes = { StyleClasses.Framed }, [DialogFooter.InsetProperty] = true, Child = list }, DialogFooter.OkCancel(OkButton, () => Close(false)));
        FirstKeys = list;
    }

    public Button OkButton { get; }

    /// <summary>The macro chosen, null for none.</summary>
    public TemplateMacro? Macro => list.SelectedIndex > 0 ? LiveTemplates.Macros[list.SelectedIndex - 1] : null;

    /// <summary>A row for each entry, its words said in the language in force.</summary>
    private static ListBoxItem[] Rows(IEnumerable<Words> entries) => [.. entries.Select(words => new ListBoxItem { [ShownWords.ContentProperty] = words })];

    /// <summary>Chooses an entry by what the list says; false when it has none.</summary>
    public bool Choose(string description)
    {
        int at = list.Items.Cast<ListBoxItem>().Select(i => i.Content as string).ToList().IndexOf(description);
        list.SelectedIndex = at;
        return at >= 0;
    }
}
