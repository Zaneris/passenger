using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Run;

/// <summary>The configurations another runs before its program, or after it, in their order (<see cref="RunSteps"/>): a table
/// edited in place, each a row with its place moved up or down and a × taking it out, and Add after it, whose menu lists the
/// folder's configurations, those that can't be one greyed with why. <see cref="Changed"/> is raised for a person's edit.</summary>
public sealed class RunStepsEditor : StackPanel
{
    private readonly StepTable table;
    private readonly Words nothing;

    /// <param name="nothing">What stands in place of rows while it has none.</param>
    /// <param name="note">What is said under it of when they run; null for nothing.</param>
    public RunStepsEditor(Words nothing, Words? note = null)
    {
        this.nothing = nothing;
        Spacing = Gaps.Small;
        table = new StepTable();
        table.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
        AddButton = new Button { [ShownWords.ContentProperty] = LaunchWords.AddStep, HorizontalAlignment = HorizontalAlignment.Left };
        AddButton.Click += (_, _) => Choose();
        Children.Add(table);
        if (note is not null)
        {
            Children.Add(new WrappingWords { Classes = { StyleClasses.Muted }, [ShownWords.TextProperty] = note });
        }
        Children.Add(AddButton);
    }

    /// <summary>One was added, moved or taken out.</summary>
    public event EventHandler? Changed;

    public Button AddButton { get; }

    /// <summary>Add's menu, while it is open.</summary>
    public ContextMenu? AddMenu { get; private set; }

    /// <summary>The configurations that may be added, by their names, each with why it can't be, or null.</summary>
    public Func<IReadOnlyList<(string Name, Words? WhyNot)>> Offered { get; set; } = () => [];

    /// <summary>The configurations' names in their order.</summary>
    public IReadOnlyList<string> Names => table.Names;

    /// <summary>The rows' Move Up, Move Down and ×, in the rows' order.</summary>
    public IReadOnlyList<(Button Up, Button Down, Button Remove)> Rows => table.Rows;

    /// <summary>Shows these, without raising <see cref="Changed"/>.</summary>
    public void Set(IReadOnlyList<string> names) => table.Show(names, nothing);

    private void Choose()
    {
        ContextMenu menu = new();
        foreach ((string name, Words? whyNot) in Offered())
        {
            menu.Items.Add(ListMenus.Item(Words.Verbatim(name), () =>
            {
                menu.Close();
                table.Show([.. table.Names, name], nothing);
                Changed?.Invoke(this, EventArgs.Empty);
            }, whyNot));
        }
        if (menu.Items.Count == 0)
        {
            menu.Items.Add(ListMenus.Notice(LaunchWords.NoOtherConfigurations));
        }
        menu.Closed += (_, _) => AddMenu = AddMenu == menu ? null : AddMenu;
        AddMenu = menu;
        menu.Open(AddButton);
    }

    private sealed class StepTable() : EditableTable("*,108", [LaunchWords.StepColumn, Words.Verbatim(string.Empty)])
    {
        private readonly List<string> names = [];
        private readonly List<(Button Up, Button Down, Button Remove)> rows = [];

        public IReadOnlyList<string> Names => names;

        public IReadOnlyList<(Button Up, Button Down, Button Remove)> Rows => rows;

        public void Show(IReadOnlyList<string> shown, Words nothing) => Setting(() =>
        {
            string[] now = [.. shown];
            names.Clear();
            rows.Clear();
            Table.Children.Clear();
            names.AddRange(now);
            for (int i = 0; i < now.Length; i++)
            {
                Add(i, nothing);
            }
            SayInstead(now.Length == 0 ? nothing : null);
        });

        private void Add(int at, Words nothing)
        {
            TextBlock name = new() { [ShownWords.TextProperty] = Words.Verbatim(names[at]), VerticalAlignment = VerticalAlignment.Center, TextTrimming = ListRow.CutOf(inMiddle: false),
                Margin = new Avalonia.Thickness(Gaps.Normal, 0) };
            Button up = ToolButtons.Of(IconKeys.ArrowUp, LaunchWords.StartEarlier, () => Move(at, -1, nothing));
            Button down = ToolButtons.Of(IconKeys.ArrowDown, LaunchWords.StartLater, () => Move(at, 1, nothing));
            up.IsEnabled = at > 0;
            down.IsEnabled = at < names.Count - 1;
            Button remove = Remover(LaunchWords.RemoveStep);
            remove.Click += (_, _) =>
            {
                Show([.. names.Where((_, i) => i != at)], nothing);
                Tell();
                FocusRow(Math.Min(at, rows.Count - 1), r => r.Remove);
            };
            rows.Add((up, down, remove));
            Table.Children.Add(Ruled(name, new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gaps.Hair, Margin = new Avalonia.Thickness(Gaps.Tight, 0), Children = { up, down, remove } }));
        }

        /// <summary>A row changed places with the one beside it, the keys staying on it.</summary>
        private void Move(int at, int by, Words nothing)
        {
            string[] moved = [.. names];
            (moved[at], moved[at + by]) = (moved[at + by], moved[at]);
            Show(moved, nothing);
            Tell();
            FocusRow(at + by, r => by < 0 && r.Up.IsEnabled || !r.Down.IsEnabled ? r.Up : r.Down);
        }

        private void FocusRow(int at, Func<(Button Up, Button Down, Button Remove), Button> which)
        {
            if (at >= 0 && at < rows.Count)
            {
                which(rows[at]).Focus();
            }
        }
    }
}
