using Microsoft.CodeAnalysis.VisualBasic;
using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>What the debugger writes in C#, a type, a frame's method and a value, as a Visual Basic file's code writes it.</summary>
public class VisualBasicNamesTests
{
    /// <summary>Every word the compiler takes for no name bare is written in brackets, which it then takes, and no other word is.</summary>
    [Fact]
    public void A_name_is_written_as_the_compiler_takes_it()
    {
        string[] words = [.. SyntaxFacts.GetKeywordKinds().Select(SyntaxFacts.GetText).Where(w => w.Length > 0 && char.IsAsciiLetter(w[0])).Distinct(StringComparer.OrdinalIgnoreCase)];
        string[] wrong = [.. words.Where(w => (VisualBasicNames.Written(w) == w) != Takes(w) || !Takes(VisualBasicNames.Written(w.ToUpperInvariant())))];
        Assert.True(words.Length > 150 && wrong.Length == 0, $"Of {words.Length} words these are written otherwise than the compiler takes them, so code written with one fails to build: {string.Join(", ", wrong)}");

        static bool Takes(string name) => !VisualBasicSyntaxTree.ParseText($"Class A\n    Protected WithEvents {name} As Object\nEnd Class\n", cancellationToken: TestContext.Current.CancellationToken)
            .GetDiagnostics(TestContext.Current.CancellationToken).Any();
    }

    [Fact]
    public void A_debugged_Visual_Basic_programs_types_methods_and_values_are_written_as_its_code_writes_them() => Cases.All(
        ("a type", () => Cases.Each(
        [
            ("int", "Integer"), ("System.Int32", "System.Int32"), ("Shop.Item", "Shop.Item"), ("DateTime?", "Date?"), ("System.DateTime", "System.DateTime"),
            ("List<int>", "List(Of Integer)"), ("Dictionary<string, List<Item>>", "Dictionary(Of String, List(Of Item))"),
            ("string[]", "String()"), ("double[,]", "Double(,)"), ("(int, string)", "(Integer, String)"), ("Int32Reader", "Int32Reader"),
        ], row => Assert.Equal(row.Item2, VisualBasicNames.Type(row.Item1)), row => row.Item1)),
        ("a frame's method", () => Cases.Each(
        [
            ("Shop.Form1.AddLine(int amount)", "Shop.Form1.AddLine(amount As Integer)"),
            ("Program.Main(string[] args)", "Program.Main(args As String())"),
            ("Form1.AddLine", "Form1.AddLine"),
            ("Shop.Box<int>.Read(ref int count, (int, string) pair, Dictionary<int, Item> items)", "Shop.Box(Of Integer).Read(ByRef count As Integer, pair As (Integer, String), items As Dictionary(Of Integer, Item))"),
            ("Shop.Form1..ctor()", "Shop.Form1.New()"),
            ("Shop.Money.operator ==(Money a, Money b)", "Shop.Money.Operator =(a As Money, b As Money)"),
        ], row => Assert.Equal(row.Item2, VisualBasicNames.Method(row.Item1)), row => row.Item1)),
        ("a value", () => Cases.Each<(string Value, string? Type, string Written)>(
        [
            ("null", "string", "Nothing"), ("null", null, "Nothing"), ("true", null, "True"), ("\"true\"", null, "\"true\""), ("true", "bool", "True"), ("\"true\"", "string", "\"true\""), ("'a'", "char", "\"a\"c"), ("42", "int", "42"),
            ("{Form1}", "Shop.Form1", "{Form1}"), ("{List<int>}", "System.Collections.Generic.List<int>", "{List(Of Integer)}"),
            ("{int[3]}", "int[]", "{Integer(2)}"), ("int[3]", "int[]", "Integer(2)"), ("{Name = [int]}", "Shop.Item", "{Name = [int]}"), ("Count = 3", "System.Collections.Generic.List<int>", "Count = 3"),
        ], row => Assert.Equal(row.Written, VisualBasicNames.Value(row.Value, row.Type)), row => row.Value)));
}
