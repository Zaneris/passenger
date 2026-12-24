using Microsoft.CodeAnalysis.CSharp;
using Passenger.App.Migrations;

namespace Passenger.UnitTests.Migrations;

/// <summary>What a migration may lose, read from its code as dotnet ef scaffolds it: the tables and columns it drops and the
/// columns it narrows, by the method that runs, and what it makes itself, which holds nothing yet.</summary>
public sealed class EfLossesTests
{
    private const string Tidy = """
        public partial class TidyTrees : Migration
        {
            protected override void Up(MigrationBuilder migrationBuilder)
            {
                migrationBuilder.DropForeignKey(name: "FK_Trees_Rows", table: "Trees");
                migrationBuilder.DropTable(name: "Rows", schema: "garden");
                migrationBuilder.DropColumn(name: "Height", table: "Trees");
                migrationBuilder.DropColumn("Kind", "Trees");
                migrationBuilder.CreateTable(name: "Buyers", columns: table => new { Id = table.Column<int>(type: "INTEGER", nullable: false) },
                    constraints: table => { table.PrimaryKey("PK_Buyers", x => x.Id); });
                migrationBuilder.AddColumn<int>(name: "Age", table: "Trees", type: "INTEGER", nullable: true);
            }

            protected override void Down(MigrationBuilder migrationBuilder)
            {
                migrationBuilder.DropTable(name: "Buyers");
                migrationBuilder.DropColumn(name: "Age", table: "Trees");
                migrationBuilder.AddColumn<double>(name: "Height", table: "Trees", type: "REAL", nullable: false, defaultValue: 0.0);
            }
        }
        """;

    /// <summary>Each way of a migration loses what its own method drops.</summary>
    [Fact]
    public void A_migration_loses_the_tables_and_columns_its_method_drops()
    {
        EfSteps up = Read(Tidy, EfLosses.Up);
        Assert.Equal([(EfLossKind.Table, "garden.Rows"), (EfLossKind.Column, "Trees.Height"), (EfLossKind.Column, "Trees.Kind")], up.Losses.Select(l => (l.Kind, l.Place)));
        Assert.Equal(["Buyers", "Trees.Age"], up.Makes);
        Assert.Equal(["Buyers", "Trees.Age"], Read(Tidy, EfLosses.Down).Losses.Select(l => l.Place));
        Assert.Empty(Read("public class Seeds { public void Up(Seed seed) { seed.Sow(); } }", EfLosses.Up).Losses);
    }

    /// <summary>A column's new type loses what it cannot hold: one that holds all the old one did is no loss to ask about.</summary>
    [Theory]
    [InlineData("type: \"nvarchar(50)\", maxLength: 50, nullable: false, oldClrType: typeof(string), oldType: \"nvarchar(max)\"", true)]
    [InlineData("type: \"nvarchar(50)\", maxLength: 50, nullable: false, oldClrType: typeof(string), oldType: \"nvarchar(100)\", oldMaxLength: 100", true)]
    [InlineData("type: \"nvarchar(200)\", maxLength: 200, nullable: false, oldClrType: typeof(string), oldType: \"nvarchar(100)\", oldMaxLength: 100", false)]
    [InlineData("type: \"nvarchar(max)\", nullable: false, oldClrType: typeof(string), oldType: \"nvarchar(100)\", oldMaxLength: 100", false)]
    [InlineData("type: \"int\", nullable: false, oldClrType: typeof(long), oldType: \"bigint\"", true)]
    [InlineData("type: \"bigint\", nullable: false, oldClrType: typeof(int), oldType: \"int\"", false)]
    [InlineData("type: \"int\", nullable: false, oldClrType: typeof(string), oldType: \"nvarchar(max)\"", true)]
    [InlineData("type: \"decimal(10,2)\", nullable: false, oldClrType: typeof(decimal), oldType: \"decimal(18,2)\"", true)]
    [InlineData("type: \"decimal(18,4)\", nullable: false, oldClrType: typeof(decimal), oldType: \"decimal(18,2)\"", true)]
    [InlineData("type: \"int\", nullable: false, defaultValue: 0, oldClrType: typeof(int), oldType: \"int\", oldNullable: true", false)]
    public void A_column_narrowed_may_lose_data_and_one_widened_does_not(string change, bool loses)
    {
        EfSteps steps = Read($"class M {{ void Up(MigrationBuilder b) {{ b.AlterColumn<string>(name: \"Name\", table: \"Trees\", {change}); }} }}", EfLosses.Up);
        Assert.True(steps.Losses.Count == (loses ? 1 : 0), $"AlterColumn({change}) read as {(loses ? "no loss: values would go unasked" : "a loss: a question for what is harmless")}");
    }

    private static EfSteps Read(string code, string method) => EfLosses.Of(CSharpSyntaxTree.ParseText(code).GetRoot(), method);
}
