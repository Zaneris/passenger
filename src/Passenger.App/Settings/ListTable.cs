using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Settings;

/// <summary>A Settings list a person takes names off (the theme sources, the folders agents join unasked, the tools agents
/// use unasked), edited in place as every such table is (<see cref="EditableTable"/>): a row a name, cut in its middle where
/// it is long, or the words that name it, and a × that takes it off; a name the list keeps whatever is done (Passenger's
/// own themes) first, its × greyed saying why; and where it lists none, a muted line saying so in place of rows.</summary>
public sealed class ListTable : EditableTable
{
    /// <summary>One name's row: the name, its ×, whether the list keeps it whatever is done, and the row as shown.</summary>
    public sealed record Row(string Name, Button Remove, bool Kept, Border View);

    private readonly List<Row> rows = [];
    private readonly Words removeTip;
    private readonly Words? none;

    /// <param name="column">The title of its column of names.</param>
    /// <param name="removeTip">The tip and name of a row's ×.</param>
    /// <param name="none">What it says while it lists no name; null for a list that always has one.</param>
    public ListTable(Words column, Words removeTip, Words? none = null)
        : base("*,36", [column, Words.Verbatim(string.Empty)])
    {
        this.removeTip = removeTip;
        this.none = none;
    }

    public IReadOnlyList<Row> Rows => rows;

    /// <summary>The names a person may take off, as the rows have them.</summary>
    public IReadOnlyList<string> Names => [.. rows.Where(r => !r.Kept).Select(r => r.Name)];

    /// <summary>The row of a name, or null where it has none.</summary>
    public Row? Of(string name) => rows.FirstOrDefault(r => r.Name == name);

    /// <summary>The rows of the names kept whatever is done, each with why its × is greyed, then of those a person may take
    /// off, each shown as itself or as the words <paramref name="naming"/> gives it, without raising
    /// <see cref="EditableTable.Changed"/>.</summary>
    public void Set(IReadOnlyList<(string Name, Words Why)> kept, IReadOnlyList<string> names, Func<string, Words?>? naming = null) => Setting(() =>
    {
        rows.Clear();
        Table.Children.Clear();
        foreach ((string name, Words why) in kept)
        {
            Add(name, why, naming?.Invoke(name));
        }
        foreach (string name in names)
        {
            Add(name, null, naming?.Invoke(name));
        }
        SayInstead(rows.Count == 0 ? none : null);
    });

    /// <summary>A name's row, kept with its × greyed where <paramref name="keptWhy"/> says why, shown as
    /// <paramref name="named"/> where given.</summary>
    private void Add(string name, Words? keptWhy, Words? named)
    {
        TextBlock said = new() { [ShownWords.TextProperty] = named ?? Words.Verbatim(name), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Normal, 0), TextTrimming = PathTrimming.LastNames };
        Button remove = Remover(removeTip);
        if (keptWhy is not null)
        {
            ToolButtons.Grey(remove, keptWhy);
        }
        Border view = Ruled(said, remove);
        Row row = new(name, remove, keptWhy is not null, view);
        rows.Add(row);
        Table.Children.Add(view);
        if (row.Kept)
        {
            return;
        }
        remove.Click += (_, _) =>
        {
            rows.Remove(row);
            TakeOut(view);
            SayInstead(rows.Count == 0 ? none : null);
            Tell();
        };
    }
}
