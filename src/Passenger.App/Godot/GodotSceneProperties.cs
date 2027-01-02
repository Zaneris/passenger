using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Passenger.App.LiveTree;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Inspector;

namespace Passenger.App.Godot;

/// <summary>The properties of the node chosen in a scene's outline, in the Properties window: the property list every list of
/// properties is (<see cref="PropertyList{T}"/>), titled with its name and class, a row for each property, what the scene
/// sets first, then its script's exports and its class's properties at their defaults, each with where its value comes from
/// and a link to the line that sets it. A value is edited with the Live Visual Tree's own editors (<see cref="GodotValueCells"/>)
/// and written into the scene once it settles (<see cref="GodotSceneValues"/>); one they cannot edit shows its text.</summary>
public sealed class GodotSceneProperties : Panel, IGodotTuner
{
    private readonly PropertyList<GodotSceneProperty> properties;
    private readonly ListBox list = new();
    private readonly Action<Control, Control> showPopup;
    private readonly Action closePopup;
    private readonly Action<Words> refuse;
    private readonly Action<string, int> goTo;
    private GodotValueCells? cells;
    private event Action? Refreshed;

    /// <param name="goTo">Puts the caret on a line of a scene's file, from 1.</param>
    /// <param name="refuse">Says why a value was not set, as the window says any refusal.</param>
    public GodotSceneProperties(Action<Control, Control> showPopup, Action closePopup, Action<Words> refuse, Action<string, int> goTo)
    {
        this.showPopup = showPopup;
        this.closePopup = closePopup;
        this.refuse = refuse;
        this.goTo = goTo;
        properties = new PropertyList<GodotSceneProperty>(list, r => r.Property.Name, r => !r.Set && !r.Beneath, _ => 0, row => new PropertyActs
        {
            Value = row.Text,
            GoToSource = row.Line > 0 && Shown is { } values ? () => goTo(values.File, row.Line) : null,
            Edit = EditText,
            Reset = () => IdeErrors.Observe(ResetAsync(row.Property.Name)),
            WhyNotReset = row.Set ? null : GodotWording.SceneSetsNothing,
        })
        {
            Open = () => typing,
            // A scene's node is designed: every property it can be given shows until the person hides the defaults.
            ShowsDefaults = true,
        };
        ReusedRows.Use(list, Row);
        Children.Add(properties);
    }

    /// <summary>The list the properties show in, with its filter and menu.</summary>
    public PropertyList<GodotSceneProperty> List => properties;

    /// <summary>The node shown, or null for none.</summary>
    public GodotSceneValues? Shown { get; private set; }

    /// <summary>The property whose value is being typed as text, or null.</summary>
    private string? typing;

    /// <summary>The chosen row's value opened as text to type (an array's, a dictionary's, a resource's, any value), Enter
    /// writing it as Godot's variant text and Escape leaving it.</summary>
    public void EditText()
    {
        if (list.SelectedItem is GodotSceneProperty row && Shown is not null)
        {
            typing = row.Property.Name;
            Refreshed?.Invoke();
        }
    }

    /// <summary>No value is typed any more: its row shows what the scene says of it now.</summary>
    private void StopTyping()
    {
        typing = null;
        properties.LetGo();
        Refreshed?.Invoke();
    }

    /// <summary>Chooses a property's row, scrolled into view.</summary>
    public void Choose(string name)
    {
        if (Rows.FirstOrDefault(r => r.Property.Name == name) is { } row)
        {
            list.SelectedItem = row;
            list.ScrollIntoView(row);
        }
    }

    /// <summary>The box a row's value is typed in, while one is: the row's own, not a value editor's.</summary>
    public TextBox? Typing => list.GetLogicalDescendants().OfType<TextBox>()
        .FirstOrDefault(t => t.Tag == TypingBox && t.IsEffectivelyVisible && (t.DataContext as GodotSceneProperty)?.Property.Name == typing);

    /// <summary>What marks a row's box a value is typed in.</summary>
    private static readonly object TypingBox = new();

    /// <summary>The row chosen, or null.</summary>
    public GodotSceneProperty? Chosen => list.SelectedItem as GodotSceneProperty;

    private async Task ResetAsync(string property)
    {
        if (Shown is not { } values)
        {
            return;
        }
        try
        {
            await values.ResetAsync(property);
        }
        catch (LiveAppException refused)
        {
            refuse(GodotWording.NotSetBecause(property, refused.Why));
        }
    }

    private async Task TypedAsync(string property, string written)
    {
        StopTyping();
        if (Shown is not { } values)
        {
            return;
        }
        try
        {
            await values.SetTextAsync(property, written);
        }
        catch (LiveAppException refused)
        {
            refuse(GodotWording.NotSetBecause(property, refused.Why));
        }
    }

    /// <summary>The rows shown, as the filter and the Defaults toggle leave them.</summary>
    public ObservableCollection<GodotSceneProperty> Rows => properties.Rows;

    /// <summary>Shows a node's properties, or none.</summary>
    public void Show(GodotSceneValues? values)
    {
        if (Shown is { } before)
        {
            before.Changed -= ValuesChanged;
        }
        if (values is null || Shown is null || values.File != Shown.File || values.Node != Shown.Node)
        {
            typing = null;
        }
        Shown = values;
        cells = values is null ? null : new GodotValueCells(values, this);
        if (values is not null)
        {
            values.Changed += ValuesChanged;
        }
        properties.Title(values is null ? null : values.Type is { } type ? $"{values.Name}: {type}" : values.Name);
        Fill();
    }

    /// <summary>The scene's text changed elsewhere (typed, an Undo): the rows show what it says now.</summary>
    public void ReadAgain() => Shown?.ReadAgain();

    /// <summary>The editor a property's row shows, scrolled into view, for a test to drive; null where its row shows only text.</summary>
    public Control? EditorOf(string name)
    {
        int at = Rows.ToList().FindIndex(r => r.Property.Name == name);
        if (at < 0)
        {
            return null;
        }
        list.ScrollIntoView(at);
        list.UpdateLayout();
        return list.GetLogicalDescendants().OfType<Grid>().FirstOrDefault(g => g.DataContext is GodotSceneProperty row && row.Property.Name == name)?.Tag is GodotValueCell cell
            && cell.Editor.IsVisible ? cell.ShownEditor : null;
    }

    private void ValuesChanged(object? sender, EventArgs e) => Fill();

    private void Fill()
    {
        // A row replaced is made again, closing what it had open: only a row that shows something else is.
        if (properties.Show(Shown?.Properties ?? [], Alike))
        {
            Refreshed?.Invoke();
        }
    }

    /// <summary>Whether two rows of a property show the same: its value's text, where it comes from, and how it is edited.</summary>
    private static bool Alike(GodotSceneProperty one, GodotSceneProperty other) =>
        one.Text == other.Text && one.Source == other.Source && one.Set == other.Set && one.Base == other.Base && one.Rank == other.Rank
        && one.Line == other.Line && one.Property with { Value = null } == other.Property with { Value = null };

    /// <summary>A property's row: its name, its value's editor where one fits it (else its text), and where it comes from.</summary>
    private Control Row()
    {
        PropertyRow grid = new() { Columns = properties.Columns };
        TextBlock label = grid.Label;
        TextBlock text = grid.Value;
        TextBox box = grid.Box;
        box.Tag = TypingBox;
        box.KeyDown += (_, e) =>
        {
            if (grid.DataContext is not GodotSceneProperty shown || e.Key is not (Avalonia.Input.Key.Enter or Avalonia.Input.Key.Escape))
            {
                return;
            }
            e.Handled = true;
            if (e.Key == Avalonia.Input.Key.Enter)
            {
                IdeErrors.Observe(TypedAsync(shown.Property.Name, box.Text ?? string.Empty));
            }
            else
            {
                StopTyping();
            }
            ListKeys.Hold(list);
        };
        (GodotValueCells From, LiveValueCell Cell)? made = null;
        Refreshed += () =>
        {
            if (grid.DataContext is GodotSceneProperty shown)
            {
                Show(shown);
            }
        };
        return grid.Showing<GodotSceneProperty>(Show);

        void Show(GodotSceneProperty row)
        {
            label.Text = row.Property.Name;
            label[ShownWords.TipProperty] = Words.Verbatim($"{row.Property.Name} ({GodotVariant.TypeName(row.Property.Type)}, {row.Property.Category})");
            text.Text = row.Text;
            grid.ShowSource(row.Source, row.Line > 0 && Shown is { } values ? PropertyPlace.Named(values.File, row.Line, () => goTo(values.File, row.Line)) : null);
            label.Classes.Set(StyleClasses.Strong, row.Set);
            bool edits = false;
            if (cells is { } given && Shown is not null)
            {
                if (made is not { } kept || kept.From != given)
                {
                    if (made is { } old)
                    {
                        grid.Children.Remove(old.Cell.Editor);
                    }
                    LiveValueCell cell = given.Make();
                    grid.InValue(cell.Editor);
                    grid.Tag = cell;
                    made = (given, cell);
                }
                (edits, _) = made.Value.Cell.Show(0, new PropertyValue(row.Property.Name, row.Property.Category, false, GodotVariant.TypeName(row.Property.Type), row.Text, InspectorSaid.Of(row.Source), null, null));
            }
            grid.SplitFor(editor: made is not null);
            bool typed = typing == row.Property.Name;
            if (typed && !box.IsVisible)
            {
                box.Text = row.Text;
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    box.Focus();
                    box.SelectAll();
                });
            }
            box.IsVisible = typed;
            if (made is { } shownCell)
            {
                shownCell.Cell.Editor.IsVisible = edits && !typed;
            }
            text.IsVisible = !edits && !typed;
        }
    }

    void IGodotTuner.Settled(long element) => Shown?.ReadAgain();

    void IGodotTuner.Keep(GodotTuned tuned, Control from)
    {
    }

    void IGodotTuner.ShowPopup(Control popup, Control from) => showPopup(popup, from);

    void IGodotTuner.ClosePopup() => closePopup();

    void IGodotTuner.Refuse(Words why) => refuse(why);
}
