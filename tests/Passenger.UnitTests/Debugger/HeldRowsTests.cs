using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.App.Debugging;
using Passenger.Dap;

namespace Passenger.UnitTests.Debugger;

/// <summary>An expression read at a past stop is a row that stop holds, or nothing: never a member taken for a local of its
/// name, nor one of two members of one name.</summary>
public sealed class HeldRowsTests
{
    private static readonly DapVariable[] Rows =
    [
        new() { Name = "this", Value = "{Shop}", VariablesReference = 1 },
        new() { Name = "order", Value = "{Order}", VariablesReference = 2 },
        new() { Name = "counts", Value = "int[250]", VariablesReference = 4 },
        new() { Name = "deep", Value = "{Deep}", VariablesReference = 7 },
    ];

    private static readonly Dictionary<int, IReadOnlyList<DapVariable>> Members = new()
    {
        [1] = [new() { Name = "_total", Value = "12" }, new() { Name = "Owner", Value = "\"Ada\"" }, new() { Name = "Twice", Value = "1" }, new() { Name = "Twice", Value = "2" }],
        [2] = [new() { Name = "Lines", Value = "Line[2]", VariablesReference = 3 }, new() { Name = "_total", Value = "7" }],
        [3] = [new() { Name = "[0]", Value = "{Line}" }, new() { Name = "[1]", Value = "null" }],
        [4] = [Group("[0..99]", 5), Group("[100..199]", 6)],
        [5] = [new() { Name = "[3]", Value = "33" }],
        [6] = [new() { Name = "[103]", Value = "1033" }],
        [7] = [new() { NameWords = DapMessage.Of(DebuggerWords.NotReadRow), ValueWords = DapMessage.Of(DebuggerWords.SnapshotLevels(3)) }],
    };

    [Fact]
    public void A_name_is_read_where_one_row_surely_is_it_and_nowhere_else()
    {
        Cases.Each(
        [
            ("order", (string?)"{Order}"), ("this", "{Shop}"), ("this._total", "12"), ("order._total", "7"), ("order!.Lines", "Line[2]"), ("(order).Lines[1]", "null"),
            ("counts[3]", "33"), ("counts[103]", "1033"), ("counts[7]", null),
            // This's member by its bare name, but one the method declares, which no row holds.
            ("Owner", "\"Ada\""), ("_total", null),
            // Two members of one name, a base type's hidden one among them, and a member of none.
            ("this.Twice", null), ("order.Missing", null), ("missing.Lines", null), ("Order", null), ("deep.Inner", null),
        ], row =>
        {
            (string expression, string? value) = row;
            Assert.Equal(value, Find(expression, new HashSet<string> { "_total" }).Row?.Value);
        });
        Assert.Null(Find("Owner", null).Row);
        Assert.Equal("12", Find("me._TOTAL", null, visualBasic: true).Row?.Value);
        Assert.Equal(DebuggerWords.SnapshotLevels(3).English, Find("deep.Inner", null).Unread?.English);
    }

    [Fact]
    public void What_code_would_work_out_is_no_row()
    {
        foreach (string worked in (string[])["order.Lines.Count()", "a + b", "order.Lines[i]", "order?.Lines", "(int)order", "new Order()", "order.", "x = 1", "order order", ""])
        {
            Assert.False(HeldRows.Takes(worked, out _), $"{worked} was taken for a row's name, where code gives its value");
        }
    }

    private static (DapVariable? Row, Passenger.Core.Words? Unread) Find(string expression, IReadOnlySet<string>? declared, bool visualBasic = false)
    {
        Assert.True(HeldRows.Takes(expression, out ExpressionSyntax parsed), $"{expression} was not taken for names alone");
        HeldRows held = new(Rows, reference => Members[reference], declared, visualBasic);
        return (held.Find(parsed), held.Unread);
    }

    private static DapVariable Group(string name, int reference) =>
        new() { Name = name, VariablesReference = reference, PresentationHint = new DapPresentationHint { Kind = PresentationHintKinds.Virtual } };
}
