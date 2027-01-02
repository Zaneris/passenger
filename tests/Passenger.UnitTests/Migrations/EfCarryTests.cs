using Microsoft.CodeAnalysis.CSharp;
using Passenger.App.Migrations;

namespace Passenger.UnitTests.Migrations;

/// <summary>Whether a migration's file from before, with what was written by hand in it, stands for the one dotnet ef writes
/// as the migration is added again.</summary>
public sealed class EfCarryTests
{
    private const string AddColour = "migrationBuilder.AddColumn<int>(\n    name: \"Colour\",\n    table: \"Trees\",\n    nullable: true);";
    private const string AddAge = "migrationBuilder.AddColumn<int>(name: \"Age\", table: \"Trees\", nullable: true);";
    private const string Fill = "migrationBuilder.Sql(\"UPDATE Trees SET Colour = 1\");";
    private const string DropColour = "migrationBuilder.DropColumn(name: \"Colour\", table: \"Trees\");";

    [Fact]
    public void A_file_with_code_written_by_hand_stands_for_the_new_one_where_it_does_all_of_it_and_no_other_change_of_the_schema() => Cases.All(
        ("the same file", () => Holds(true, File(AddColour, DropColour), File(AddColour, DropColour))),
        ("SQL after a step", () => Holds(true, File(AddColour + Fill, DropColour), File(AddColour, DropColour))),
        ("SQL before, laid out otherwise and commented", () => Holds(true, File("// First.\n" + Fill + AddColour.Replace("\n    ", " ", StringComparison.Ordinal), DropColour), File(AddColour, DropColour))),
        ("rows written by hand", () => Holds(true, File(AddColour + "migrationBuilder.InsertData(\"Kinds\", \"Name\", \"Oak\");", DropColour), File(AddColour, DropColour))),
        ("a loop over a list of its own", () => Holds(true, File(AddColour + "foreach (string s in Kinds) { made.Add(s); migrationBuilder.Sql(s); }", DropColour), File(AddColour, DropColour))),
        ("a helper beside Up", () => Holds(true, File(AddColour, DropColour, "private static string Kinds => \"\";"), File(AddColour, DropColour))),
        ("a step changed by hand", () => Holds(false, File(AddColour.Replace("true", "false", StringComparison.Ordinal) + Fill, DropColour), File(AddColour, DropColour))),
        ("a step the model no longer needs, as the other branch made it", () => Holds(false, File(AddAge + AddColour + Fill, DropColour), File(AddColour, DropColour))),
        ("a new step the old file lacks", () => Holds(false, File(AddColour + Fill, DropColour), File(AddColour + AddAge, DropColour))),
        ("the steps in another order", () => Holds(false, File(AddColour + AddAge, DropColour), File(AddAge + AddColour, DropColour))),
        ("Down emptied by hand", () => Holds(false, File(AddColour, string.Empty), File(AddColour, DropColour))),
        ("another namespace, whose designer file is no part of it", () => Holds(false, File(AddColour, DropColour).Replace("Grove", "Garden", StringComparison.Ordinal), File(AddColour, DropColour))),
        ("no migration", () => Holds(false, string.Empty, File(AddColour, DropColour))));

    private static void Holds(bool stands, string before, string anew) =>
        Assert.Equal(stands, EfCarry.StandsFor(CSharpSyntaxTree.ParseText(before).GetRoot(), CSharpSyntaxTree.ParseText(anew).GetRoot()));

    private static string File(string up, string down, string beside = "") => $$"""
        namespace Grove.Migrations
        {
            public partial class AddColour : Migration
            {
                {{beside}}
                protected override void Up(MigrationBuilder migrationBuilder)
                {
                    {{up}}
                }

                protected override void Down(MigrationBuilder migrationBuilder)
                {
                    {{down}}
                }
            }
        }
        """;
}
