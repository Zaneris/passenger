using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Run;

/// <summary>A program's environment variables edited in place, one look wherever a run's variables are given (a
/// configuration's, a part's of a run of several): a table edited in place as every such table is (<see cref="EditableTable"/>),
/// each variable a row of its name and its value with a × taking it out, under their titles, and Add variable after it.
/// <see cref="Changed"/> is raised for each edit a person makes, never for rows the code sets.</summary>
public sealed class VariablesEditor : StackPanel
{
    private readonly VariableTable table = new();

    public VariablesEditor()
    {
        Spacing = Gaps.Small;
        AddButton = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = Gaps.Small,
                Children = { Glyph(IconKeys.Add), new TextBlock { [ShownWords.TextProperty] = LaunchWords.AddVariable } },
            },
        };
        AddButton.Click += (_, _) => table.Add(string.Empty, string.Empty, focus: true);
        table.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
        Children.Add(table);
        Children.Add(AddButton);
    }

    /// <summary>A variable was added, typed in or taken out.</summary>
    public event EventHandler? Changed;

    public Button AddButton { get; }

    /// <summary>What the table says in place of rows while it has none, or empty.</summary>
    public string Said => table.Said;

    /// <summary>The rows as they stand: each variable's name and value boxes.</summary>
    public IReadOnlyList<(TextBox Name, TextBox Value)> Rows => table.Rows;

    /// <summary>The variables the rows give, each named row's value by its name, the last of a name taken.</summary>
    public Dictionary<string, string> Values
    {
        get
        {
            Dictionary<string, string> environment = [];
            foreach ((TextBox name, TextBox value) in Rows)
            {
                if (name.Text?.Trim() is { Length: > 0 } named)
                {
                    environment[named] = value.Text ?? string.Empty;
                }
            }
            return environment;
        }
    }

    /// <summary>Whether the rows give these variables already.</summary>
    public bool Gives(IReadOnlyDictionary<string, string> environment)
    {
        Dictionary<string, string> given = Values;
        return given.Count == environment.Count && given.All(v => environment.TryGetValue(v.Key, out string? value) && value == v.Value);
    }

    /// <summary>The rows of these variables, without raising <see cref="Changed"/>.</summary>
    public void Set(IReadOnlyDictionary<string, string> environment) => table.Set(environment);

    private static PathIcon Glyph(string key)
    {
        PathIcon icon = new();
        icon.Bind(PathIcon.DataProperty, icon.GetResourceObservable(key));
        return icon;
    }

    /// <summary>The variables' rows: a name, its value taking more of what the row leaves, and its ×.</summary>
    private sealed class VariableTable : EditableTable
    {
        private readonly List<(TextBox Name, TextBox Value)> rows = [];

        public VariableTable()
            : base("2*,3*,36", [LaunchWords.VariableName, LaunchWords.VariableValue, Words.Verbatim(string.Empty)]) => SayInstead(LaunchWords.NoVariables);

        public IReadOnlyList<(TextBox Name, TextBox Value)> Rows => rows;

        public void Set(IReadOnlyDictionary<string, string> environment) => Setting(() =>
        {
            rows.Clear();
            Table.Children.Clear();
            foreach ((string name, string value) in environment)
            {
                Add(name, value, focus: false);
            }
            SayInstead(rows.Count == 0 ? LaunchWords.NoVariables : null);
        });

        public void Add(string name, string value, bool focus)
        {
            TextBox nameBox = new() { Classes = { StyleClasses.Cell, StyleClasses.Code }, [ShownWords.PlaceholderTextProperty] = LaunchWords.VariableName, Text = name };
            TextBox valueBox = new() { Classes = { StyleClasses.Cell, StyleClasses.Code }, [ShownWords.PlaceholderTextProperty] = LaunchWords.VariableValue, Text = value };
            Button remove = Remover(LaunchWords.RemoveVariable);
            Border view = Ruled(nameBox, valueBox, remove);
            rows.Add((nameBox, valueBox));
            Table.Children.Add(view);
            SayInstead(null);
            TypedText.Hear(nameBox, Tell);
            TypedText.Hear(valueBox, Tell);
            remove.Click += (_, _) =>
            {
                rows.Remove((nameBox, valueBox));
                Table.Children.Remove(view);
                SayInstead(rows.Count == 0 ? LaunchWords.NoVariables : null);
                Tell();
            };
            if (focus)
            {
                Dispatcher.UIThread.Post(() => nameBox.Focus(), DispatcherPriority.Loaded);
            }
        }
    }
}
