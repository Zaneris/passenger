using System.Collections.Immutable;
using Passenger.App.Containers;
using Passenger.App.Database;
using Passenger.App.Tables;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>A database's rows shown with their secrets masked, a cell at a time and in one pass over many alike.</summary>
public sealed class CellMaskingTests
{
    [Fact]
    public void One_pass_over_many_cells_masks_what_each_cell_masks_and_knows_the_secrets_marked_before_it()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        string known = $"orchard{Guid.NewGuid():N}";
        string later = $"harvest{Guid.NewGuid():N}";
        ContainerSecrets.Mark(known);
        DatabaseRows set = new([known, "note"],
        [
            [$"the key is {known}", "Password=winter-apples;Server=db"],
            ["Elm", null],
            [later, new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Unspecified)],
            [42, new byte[] { 1, 2 }],
        ]);
        PendingTable written = new(set, new PendingEdits { Added = [new AddedRow(1, ImmutableDictionary<int, string?>.Empty.Add(0, $"typed {known}").Add(1, null))] }, true);
        foreach (Table table in (Table[])[set, TableSort.By(set, 0, descending: true), written])
        {
            Func<int, int, string> cells = table.Cells();
            for (int column = 0; column < table.ColumnCount; column++)
            {
                Assert.Equal(table.Header(column), cells(-1, column));
                for (int row = 0; row < table.RowCount; row++)
                {
                    Assert.Equal(table.Cell(row, column), cells(row, column));
                    Assert.DoesNotContain(known, cells(row, column), StringComparison.Ordinal);
                }
            }
        }

        // What is masked isn't found by its text, which would tell that it is there.
        Assert.Equal(0, set.Holding(known, cancel).RowCount);
        Assert.Equal(0, set.Holding("winter-apples", cancel).RowCount);
        Assert.Empty(TableSearch.Find(set, new SearchQuery(known), cancel).Matches);
        Assert.Equal(["Elm"], set.Holding("ELM", cancel).Rows.Select(r => r[0]));

        // Each pass begins with the secrets as they are then.
        Assert.Equal(1, set.Holding(later, cancel).RowCount);
        ContainerSecrets.Mark(later);
        Assert.Equal(0, set.Holding(later, cancel).RowCount);
        Assert.Equal(ContainerSecrets.Masked, set.Cells()(2, 0));
    }
}
