using Passenger.Languages.CSharp;

namespace Passenger.UnitTests.Languages;

/// <summary>Where Rename finds a name in C#: on what the code declares or uses, never on a keyword, <c>var</c>, a number or a
/// comment's words, which no language server renames.</summary>
public class RenamedNamesTests
{
    private const string Code = "// Twice over\n/// <summary>Sums <see cref=\"Till\"/> up.</summary>\nrecord Till(int Count)\n{\n    int Sum { get => 12; }\n"
        + "    void Add(string name)\n    {\n        var total = nameof(Add) + \"Paid\";\n        int record = 3;\n    }\n}\n";

    [Fact]
    public void A_name_to_rename_stands_on_what_the_code_names_and_on_no_keyword_number_or_comment() => Cases.Each<(string At, bool Named)>(
        [
            ("Twice", false), ("summary", false), ("Sums", false), ("Till\"/>", true), ("record Till", false), ("Till(", true), ("int Count", false), ("Count)", true),
            ("get", false), ("12", false), ("void", false), ("Add(string", true), ("var", false), ("total", true), ("Paid", true), ("record = 3", true),
        ],
        c =>
        {
            int offset = Code.IndexOf(c.At, StringComparison.Ordinal);
            Assert.True(offset >= 0 && RenamedNames.MayStandAt(CSharpParsing.Parse(Code).GetRoot(), offset) == c.Named,
                $"Rename on \"{c.At}\" (at {offset}) was {(c.Named ? "refused, though it is a name" : "to open its box, though nothing there has a name")}");
        });
}
