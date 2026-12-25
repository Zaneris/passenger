using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Roslyn.Extension;

namespace Passenger.App.CSharp;

/// <summary>Change Signature: the method's name and return type, its parameters in a table of their modifier, type,
/// name and default value, which Add, Remove, Move Up and Move Down change, and the signature as it will read. A new
/// parameter's default value is what every call passes for it; a kept one's is its declaration's. A parameter written whole
/// where its type goes ("string note") fills its name too. A GDScript function's (<see cref="GDScriptKind"/>) has no
/// modifiers, and a type left empty is none.</summary>
public sealed class ChangeSignatureDialog : RefactoringDialog
{
    private const string Columns = "110,*,*,*";

    /// <summary>The parameters' columns' titles, which name their cells for a screen reader too.</summary>
    private static readonly Words[] Titles = [AssistWords.ModifierColumn, AssistWords.TypeColumn, AssistWords.NameColumn, AssistWords.DefaultValueColumn];

    /// <summary>The signature's kind for a GDScript function.</summary>
    public const string GDScriptKind = "gdscript";

    /// <summary>The signature's kind for a GDScript signal, which returns nothing and whose parameters take no defaults.</summary>
    public const string GDScriptSignalKind = "gdscript signal";
    private static readonly string[] ModifierChoices = ["", "ref", "out", "in", "params"];

    private readonly Signature signature;
    private readonly Func<string, string, IReadOnlyList<ParameterChange>, Task<Words?>> make;
    private readonly StackPanel table = new();
    private readonly List<ParameterRow> rows = [];
    private readonly TextBlock preview = new TextBlock { Classes = { StyleClasses.Code }, TextWrapping = TextWrapping.Wrap };
    private ParameterRow? chosen;

    /// <summary>The parameter just added while the keys have yet to leave its row: what it lacks is not said till then.</summary>
    private ParameterRow? writing;

    public ChangeSignatureDialog(Signature signature, Func<string, string, IReadOnlyList<ParameterChange>, Task<Words?>> make)
        : base(ActionTitles.ChangeSignature.TrimmedEnd('…'), AssistWords.ChangeSignatureAbout, DialogWidths.Wide)
    {
        this.signature = signature;
        this.make = make;
        bool method = signature.Kind is "method" or GDScriptKind or GDScriptSignalKind;
        NameBox = Field(signature.Name);
        NameBox.IsEnabled = method;
        ReturnTypeBox = Field(method ? signature.ReturnType : string.Empty);
        ReturnTypeBox.IsEnabled = method && signature.Kind != GDScriptSignalKind;
        TypedText.Hear(NameBox, Update);
        TypedText.Hear(ReturnTypeBox, Update);

        AddButton = ToolButtons.Of(IconKeys.Add, AssistWords.AddParameter, () => Add());
        RemoveButton = ToolButtons.Of(IconKeys.Minimize, AssistWords.RemoveParameter, () => Remove());
        UpButton = ToolButtons.Of(IconKeys.ArrowUp, AssistWords.MoveParameterUp, () => Shift(-1));
        DownButton = ToolButtons.Of(IconKeys.ArrowDown, AssistWords.MoveParameterDown, () => Shift(1));

        Border tableFrame = new()
        {
            Classes = { StyleClasses.Framed },
            ClipToBounds = true,
            Child = new DockPanel
            {
                Children = { ColumnTitles.Of(Columns, Titles), new ScrollViewer { Content = table, MaxHeight = 220, MinHeight = 120 } },
            },
        };

        Border previewFrame = new() { Classes = { StyleClasses.Framed }, Padding = new Thickness(Gaps.Wide, Gaps.Normal), Child = preview };
        previewFrame.Bind(Border.BackgroundProperty, previewFrame.GetResourceObservable(TokenKeys.Editor_Background));

        for (int i = 0; i < signature.Parameters.Count; i++)
        {
            Parameter parameter = signature.Parameters[i];
            rows.Add(MakeRow(i, parameter.Modifier, parameter.Type, parameter.Name, parameter.DefaultValue));
        }
        Options = new StackPanel
        {
            Spacing = FormRows.Between,
            Children =
            {
                Row(AssistWords.NameLabel, NameBox),
                Row(AssistWords.ReturnType, ReturnTypeBox),
                Row(AssistWords.Parameters, new StackPanel
                {
                    Spacing = Gaps.Tight,
                    Children =
                    {
                        new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gaps.Hair, HorizontalAlignment = HorizontalAlignment.Right, Children = { AddButton, RemoveButton, UpButton, DownButton } },
                        tableFrame,
                    },
                }, top: true),
                Row(AssistWords.SignaturePreview, previewFrame, top: true),
            },
        };
        AddHandler(GotFocusEvent, (_, e) =>
        {
            // A drop-down's list open over the row is the row's still.
            if (writing is { } row && !((e.Source as ILogical)?.GetSelfAndLogicalAncestors().Contains(row.View) ?? false))
            {
                Leave();
            }
        }, handledEventsToo: true);
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Leave();
            }
        }, RoutingStrategies.Tunnel);
        Lay();
        Choose(rows.FirstOrDefault());
        FirstKeys = method ? NameBox : (Control?)rows.FirstOrDefault()?.TypeBox ?? AddButton;
    }

    public TextBox NameBox { get; }

    public TextBox ReturnTypeBox { get; }

    public Button AddButton { get; }

    public Button RemoveButton { get; }

    public Button UpButton { get; }

    public Button DownButton { get; }

    /// <summary>The table's rows, in order.</summary>
    public IReadOnlyList<ParameterRow> Parameters => rows;

    /// <summary>The row the buttons act on.</summary>
    public ParameterRow? Chosen => chosen;

    /// <summary>The signature as it will read.</summary>
    public string Preview => preview.Text ?? string.Empty;

    /// <summary>Makes a row the one the buttons act on, as a click or the keys in one of its cells do.</summary>
    public void Choose(ParameterRow? row)
    {
        chosen = row;
        foreach (ParameterRow each in rows)
        {
            each.View.Classes.Set(StyleClasses.Chosen, each == row);
        }
        Update();
    }

    protected override Words? Check() => Check(rows);

    protected override Words? CheckWritten() => Check([.. rows.Where(row => row != writing)]);

    private Words? Check(IReadOnlyList<ParameterRow> parameters)
    {
        if (!GDScript)
        {
            return Checked(RefactoringChecks.WhyNotSignature(signature, Written(NameBox), Written(ReturnTypeBox), Asked(parameters)));
        }
        if (!IsGDScriptName(NameBox.Text))
        {
            return string.IsNullOrWhiteSpace(NameBox.Text) ? AssistWords.MethodNameEmpty : AssistWords.NotMethodName(Words.Verbatim(NameBox.Text));
        }
        if (Written(ReturnTypeBox) != "void" && !IsGDScriptType(ReturnTypeBox.Text) && !string.IsNullOrWhiteSpace(ReturnTypeBox.Text))
        {
            return AssistWords.ReturnTypeInvalid;
        }
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (ParameterRow row in parameters)
        {
            string name = Written(row.NameBox);
            if (!IsGDScriptType(row.TypeBox.Text) && !string.IsNullOrWhiteSpace(row.TypeBox.Text))
            {
                return AssistWords.ParameterTypeInvalid;
            }
            if (name.Length == 0)
            {
                return AssistWords.ParameterNameEmpty;
            }
            if (!IsGDScriptName(name))
            {
                return AssistWords.ParameterNameInvalid;
            }
            if (!names.Add(name))
            {
                return AssistWords.ParameterNamesSame;
            }
        }
        return null;
    }

    protected override Task<Words?> MakeAsync() => make(Written(NameBox), Written(ReturnTypeBox), Asked(rows));

    private bool GDScript => signature.Kind is GDScriptKind or GDScriptSignalKind;

    /// <summary>The parameters as the table asks for them: a kept one's value its declaration's default, a new one's what
    /// every call passes.</summary>
    private IReadOnlyList<ParameterChange> Asked(IReadOnlyList<ParameterRow> parameters) => [.. parameters.Select(r =>
    {
        (string modifier, string type, string name) = Read(r);
        return new ParameterChange(r.From, modifier, type, name, r.From >= 0 ? Written(r.DefaultBox) : string.Empty, r.From < 0 ? Written(r.DefaultBox) : string.Empty);
    })];

    /// <summary>A row's modifier, type and name as its cells say them, or as its type's does alone where the parameter is
    /// written whole there.</summary>
    private (string Modifier, string Type, string Name) Read(ParameterRow row) =>
        !GDScript && Written(row.NameBox).Length == 0 && RefactoringChecks.WrittenWhole(Written(row.TypeBox)) is { } whole
            && (whole.Modifier.Length == 0 || (row.Modifier.Length == 0 && ModifierChoices.Contains(whole.Modifier)))
            ? (whole.Modifier.Length > 0 ? whole.Modifier : row.Modifier, whole.Type, whole.Name)
            : (row.Modifier, Written(row.TypeBox), Written(row.NameBox));

    /// <summary>A parameter written whole where its type goes put into its cells, as the keys leave that cell.</summary>
    private void Spread(ParameterRow row)
    {
        (string modifier, string type, string name) = Read(row);
        if (name == Written(row.NameBox))
        {
            return;
        }
        row.ModifierBox.SelectedItem = modifier;
        TypedText.Set(row.TypeBox, type);
        TypedText.Set(row.NameBox, name);
        Update();
    }

    /// <summary>The parameter just added taken as written: what it lacks is said from now on.</summary>
    private void Leave()
    {
        if (writing is not null)
        {
            writing = null;
            Update();
        }
    }

    private static string Written(TextBox box) => box.Text?.Trim() ?? string.Empty;

    private static bool IsGDScriptName(string? text) => text is { } name && Passenger.Workspace.GDScript.GDScriptRefactorings.WhyNotName(name.Trim()) is null;

    private static bool IsGDScriptType(string? text) => !string.IsNullOrWhiteSpace(text) && Passenger.Workspace.GDScript.GDScriptRefactorings.IsType(text.Trim());

    /// <summary>A new parameter, its type to type first: the last, but for those that stand after one every call passes (those with
    /// a default value, and params).</summary>
    private void Add()
    {
        int at = rows.Count;
        while (at > 0 && !IsReceiver(rows[at - 1]) && (rows[at - 1].Modifier == "params" || (rows[at - 1].From >= 0 && Written(rows[at - 1].DefaultBox).Length > 0)))
        {
            at--;
        }
        ParameterRow row = MakeRow(-1, string.Empty, string.Empty, string.Empty, string.Empty);
        rows.Insert(at, row);
        writing = row;
        Lay();
        Choose(row);
        row.TypeBox.Focus();
    }

    private void Remove()
    {
        if (chosen is not { } row || IsReceiver(row))
        {
            return;
        }
        int at = rows.IndexOf(row);
        rows.Remove(row);
        Lay();
        Choose(rows.Count == 0 ? null : rows[Math.Min(at, rows.Count - 1)]);
    }

    private void Shift(int by)
    {
        if (chosen is not { } row)
        {
            return;
        }
        int at = rows.IndexOf(row);
        int to = at + by;
        if (to < 0 || to >= rows.Count || IsReceiver(row) || IsReceiver(rows[to]))
        {
            return;
        }
        rows.RemoveAt(at);
        rows.Insert(to, row);
        Lay();
        Choose(row);
    }

    /// <summary>An extension method's first parameter, the type it extends, which stays first.</summary>
    private bool IsReceiver(ParameterRow row) => signature.IsExtension && row.From == 0;

    private void Lay()
    {
        table.Children.Clear();
        foreach (ParameterRow row in rows)
        {
            table.Children.Add(row.View);
        }
    }

    private void Update()
    {
        int at = chosen is null ? -1 : rows.IndexOf(chosen);
        RemoveButton.IsEnabled = chosen is not null && !IsReceiver(chosen);
        UpButton.IsEnabled = at > 0 && !IsReceiver(chosen!) && !IsReceiver(rows[at - 1]);
        DownButton.IsEnabled = at >= 0 && at < rows.Count - 1 && !IsReceiver(chosen!);
        IEnumerable<string> parameters = rows.Select(r =>
        {
            (string modifier, string type, string name) = Read(r);
            string text = GDScript ? name + (type.Length > 0 ? $": {type}" : string.Empty) : $"{modifier} {type} {name}".Trim();
            return r.From >= 0 && r.DefaultBox.Text?.Trim() is { Length: > 0 } value ? $"{text} = {value}" : text;
        });
        if (GDScript)
        {
            string returned = ReturnTypeBox.Text?.Trim() is { Length: > 0 } written ? $" -> {written}" : string.Empty;
            // GDScript's own keywords, the same in every language.
            ShownWords.Set(preview, TextBlock.TextProperty, Words.Verbatim(signature.Kind == GDScriptSignalKind ? $"signal {NameBox.Text?.Trim()}({string.Join(", ", parameters)})"
                : $"func {NameBox.Text?.Trim()}({string.Join(", ", parameters)}){returned}"));
            Changed();
            return;
        }
        string head = signature.Kind == "method"
            ? $"{signature.Modifiers} {ReturnTypeBox.Text?.Trim()} {NameBox.Text?.Trim()}"
            : $"{signature.Modifiers} {signature.Container}";
        ShownWords.Set(preview, TextBlock.TextProperty, Words.Verbatim($"{head.Trim()}({string.Join(", ", parameters)})"));
        Changed();
    }

    private ParameterRow MakeRow(int from, string modifier, string type, string name, string defaultValue)
    {
        ComboBox modifiers = new CellDropDown { HorizontalAlignment = HorizontalAlignment.Stretch };
        bool receiver = signature.IsExtension && from == 0;
        foreach (string choice in receiver ? [modifier] : ModifierChoices.Contains(modifier) ? ModifierChoices : [.. ModifierChoices, modifier])
        {
            modifiers.Items.Add(choice);
        }
        modifiers.SelectedItem = modifier;
        ToolButtons.Grey(modifiers, GDScript ? AssistWords.NoGDScriptModifiers : receiver ? AssistWords.ReceiverKeepsThis : null);
        TextBox typeBox = Cell(type);
        TextBox nameBox = Cell(name);
        TextBox defaultBox = Cell(defaultValue);
        defaultBox[ShownWords.PlaceholderTextProperty] = from < 0 ? AssistWords.ValuePassedByEveryCall : null;
        Grid cells = new() { ColumnDefinitions = new ColumnDefinitions(Columns) };
        Control[] parts = [modifiers, typeBox, nameBox, defaultBox];
        for (int i = 0; i < parts.Length; i++)
        {
            // A cell is heard by its column's title, the words a person sees over it.
            ShownWords.Set(parts[i], AutomationProperties.NameProperty, Titles[i]);
            Grid.SetColumn(parts[i], i);
            cells.Children.Add(parts[i]);
        }
        Border view = new();
        ChosenMark.Hold(view, cells);
        ParameterRow row = new(from, modifiers, typeBox, nameBox, defaultBox, view);
        view.AddHandler(GotFocusEvent, (_, _) =>
        {
            if (chosen != row)
            {
                Choose(row);
            }
        }, handledEventsToo: true);
        view.AddHandler(PointerPressedEvent, (_, _) => Choose(row), handledEventsToo: true);
        modifiers.SelectionChanged += (_, _) => Update();
        typeBox.LostFocus += (_, _) => Spread(row);
        foreach (TextBox box in new[] { typeBox, nameBox, defaultBox })
        {
            TypedText.Hear(box, Update);
        }
        return row;
    }

    private static TextBox Cell(string text) => new() { Classes = { StyleClasses.Cell }, Text = text };

    /// <summary>A parameter's row: the one it was in the old signature (-1 for a new one) and its cells.</summary>
    public sealed class ParameterRow(int from, ComboBox modifierBox, TextBox typeBox, TextBox nameBox, TextBox defaultBox, Border view)
    {
        public int From { get; } = from;

        public ComboBox ModifierBox { get; } = modifierBox;

        public TextBox TypeBox { get; } = typeBox;

        public TextBox NameBox { get; } = nameBox;

        /// <summary>A kept parameter's default value in its declaration; a new one's value at every call.</summary>
        public TextBox DefaultBox { get; } = defaultBox;

        public Border View { get; } = view;

        public string Modifier => ModifierBox.SelectedItem as string ?? string.Empty;
    }
}
