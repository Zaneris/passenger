using Passenger.Core;

namespace Passenger.App.Tables;

/// <summary>A column of a <see cref="ListedTable{T}"/> or a tree's (<see cref="ToolWindows.MeasuredTree{TNode}"/>): its title, a
/// row's words in it, whether they are a number (drawn in the code's face at the column's right), when they are muted,
/// when they are strong, how many of their first characters are muted before the rest (a method's type and namespace
/// before its own name), the width a tree's number column is laid at, the number it sorts by (its words where none), and
/// what its title's tip says of it.</summary>
public sealed record TableColumn<T>(Words Title, Func<T, string> Text, bool Number = false, Func<T, bool>? Muted = null, Func<T, bool>? Strong = null,
    Func<T, int>? MutedBefore = null, double Width = 0, Func<T, double?>? Value = null, Words? Tip = null);

/// <summary>A tool window's rows as a table a grid shows under its titles (<see cref="CellGrid.Under"/>): an item a row, its
/// cells its columns' words read as they are drawn, its tip, what it stands for, so the row chosen stays chosen as the
/// items are listed again, and whether its words are strong.</summary>
public sealed class ListedTable<T>(IReadOnlyList<TableColumn<T>> columns, IReadOnlyList<T> items, Func<T, Words?>? tip = null, Func<T, object?>? key = null,
    Func<T, bool>? strong = null) : Table
{
    /// <summary>The items in the rows' order.</summary>
    public IReadOnlyList<T> Items => items;

    public override int RowCount => items.Count;

    public override int ColumnCount => columns.Count;

    public override string Cell(int row, int column) => columns[column].Text(items[row]);

    public override bool IsNumber(int row, int column) => columns[column].Number;

    public override string Header(int column) => columns[column].Title.Shown;

    public override CellValue ValueOf(int row, int column) => new(Cell(row, column).Length == 0 ? CellKind.Empty : CellKind.Text);

    public override bool IsMuted(int row, int column) => columns[column].Muted?.Invoke(items[row]) == true;

    public override bool IsStrong(int row, int column) => strong?.Invoke(items[row]) == true || columns[column].Strong?.Invoke(items[row]) == true;

    public override int MutedBefore(int row, int column) => columns[column].MutedBefore?.Invoke(items[row]) ?? 0;

    public override Words? RowTip(int row) => tip?.Invoke(items[row]);

    public override object? StandsFor(int row) => key?.Invoke(items[row]);
}
