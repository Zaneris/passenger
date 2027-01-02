using Microsoft.CodeAnalysis.CSharp;
using Passenger.App.Migrations;

namespace Passenger.UnitTests.Migrations;

/// <summary>What a migration may lose, read from its code as dotnet ef scaffolds it: the tables and columns it drops and the
/// columns whose type it changes, by the method that runs, and what it makes itself, which holds nothing yet; and which
/// migrations an update to a target applies and takes back.</summary>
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

    /// <summary>What a migration does in short, as its row says it: what belongs to a table it makes is that table's, and a
    /// loss its row marks apart is not said twice.</summary>
    [Fact]
    public void A_migrations_row_says_in_short_what_it_does()
    {
        EfSteps steps = Read(Tidy, EfLosses.Up);
        string keys = MigrationsWords.KeysChanged("Trees").English;
        string table = MigrationsWords.NewTable("Buyers").English;
        Assert.Equal(MigrationsWords.AndMore($"{keys}, − garden.Rows", 4).English, EfStep.Summary(steps, lossesApart: false)?.English);
        Assert.Equal($"{keys}, {table}, + Trees.Age", EfStep.Summary(steps, lossesApart: true)?.English);
        EfSteps seeded = Read("class M { void Up(MigrationBuilder b) { b.CreateTable(name: \"Buyers\"); b.CreateIndex(name: \"IX\", table: \"Buyers\", column: \"Name\"); "
            + "b.InsertData(table: \"Buyers\", column: \"Id\", value: 1); b.RenameColumn(name: \"Row\", table: \"Trees\", newName: \"Line\"); } }", EfLosses.Up);
        Assert.Equal($"{table}, Trees.Row → Line", EfStep.Summary(seeded, lossesApart: false)?.English);
        Assert.Null(EfStep.Summary(EfSteps.None, lossesApart: false));
    }

    /// <summary>The list starts at what waits, newest first, then what the database has, each group counted.</summary>
    [Fact]
    public void Migrations_are_listed_newest_first_those_that_wait_before_those_applied()
    {
        MigrationRow[] rows = [.. "ABCD".Select((name, at) => new MigrationRow($"2026010100000{at}_{name}", name.ToString(), at != 1 && at < 3))];
        Assert.Equal([MigrationsWords.GroupCounted(MigrationsWords.Pending, 2).English, "D", "B", MigrationsWords.GroupCounted(MigrationsWords.Applied, 2).English, "C", "A"],
            MigrationRange.Listed(rows).Select(item => item is MigrationHeading heading ? heading.Said.English : ((MigrationRow)item).Name));
        Assert.Empty(MigrationRange.Listed([]));
    }

    /// <summary>The table a failed migration's button opens: the first its failed statement names in its database's quotes,
    /// not one a longer name holds; with no statement read, the only one its steps change; and none for a table the
    /// migration makes itself, gone with it, unless making it is what failed.</summary>
    [Theory]
    [InlineData("CREATE UNIQUE INDEX \"IX_Trees_Row\" ON \"Trees\" (\"Row\");", "Trees")]
    [InlineData("ALTER TABLE [garden].[Rows] DROP COLUMN [Trees];", "garden.Rows")]
    [InlineData("INSERT INTO `ef_temp_Trees` SELECT `Id` FROM `Trees`;", "Trees")]
    [InlineData("ALTER TABLE \"Buyers\" ADD CONSTRAINT \"FK\" CHECK (1);", null)]
    [InlineData("CREATE TABLE \"Buyers\" (\"Id\" INTEGER);", "Buyers")]
    [InlineData("SELECT RAISE(ABORT, 'no');", null)]
    [InlineData(null, null)]
    public void The_table_a_migration_failed_at_is_the_one_its_statement_names(string? statement, string? table)
    {
        EfSteps steps = Read(Tidy, EfLosses.Up);
        Assert.Equal(["Trees", "garden.Rows", "Buyers"], steps.Tables.Select(t => t.Place));
        Assert.Equal(table, steps.FailedAt(statement)?.Place);
    }

    /// <summary>With no table named in what failed, the only one the steps change is meant.</summary>
    [Fact]
    public void A_migration_of_one_table_failed_at_it()
    {
        EfSteps steps = Read("class M { void Up(MigrationBuilder b) { b.CreateIndex(name: \"IX\", table: \"Trees\", column: \"Row\", unique: true); } }", EfLosses.Up);
        Assert.Equal("Trees", steps.FailedAt(null)?.Place);
    }

    /// <summary>A column's new type loses what it cannot hold: a shorter one narrows it, one of another kind changes it, and
    /// one that holds all the old one did, whatever its name, is no loss to ask about.</summary>
    [Theory]
    [InlineData("nvarchar(max)", "nvarchar(50)", EfLossKind.Narrowed)]
    [InlineData("nvarchar(100)", "nvarchar(50)", EfLossKind.Narrowed)]
    [InlineData("nvarchar(100)", "nvarchar(200)", null)]
    [InlineData("nvarchar(100)", "nvarchar(max)", null)]
    [InlineData("varchar(50)", "nvarchar(50)", null)]
    [InlineData("varchar(100)", "nvarchar(50)", EfLossKind.Narrowed)]
    [InlineData("char(10)", "varchar(10)", null)]
    [InlineData("character varying(50)", "text", null)]
    [InlineData("nvarchar(50)", "varchar(50)", EfLossKind.Type)]
    [InlineData("text", "character varying(50)", EfLossKind.Type)]
    [InlineData("bigint", "int", EfLossKind.Type)]
    [InlineData("int", "bigint", null)]
    [InlineData("integer", "bigint", null)]
    [InlineData("nvarchar(max)", "int", EfLossKind.Type)]
    [InlineData("int", "decimal(18,2)", null)]
    [InlineData("bigint", "decimal(18,2)", EfLossKind.Type)]
    [InlineData("bigint", "numeric(20,0)", null)]
    [InlineData("decimal(18,2)", "int", EfLossKind.Type)]
    [InlineData("decimal(18,2)", "decimal(10,2)", EfLossKind.Narrowed)]
    [InlineData("decimal(18,2)", "decimal(18,4)", EfLossKind.Narrowed)]
    [InlineData("decimal(18,2)", "numeric(20,4)", null)]
    [InlineData("real", "float", null)]
    [InlineData("real", "double precision", null)]
    [InlineData("double precision", "real", EfLossKind.Type)]
    [InlineData("datetime", "datetime2", null)]
    [InlineData("datetime", "datetime2(3)", null)]
    [InlineData("datetime", "datetime2(0)", EfLossKind.Type)]
    [InlineData("date", "datetime2", null)]
    [InlineData("date", "timestamp without time zone", null)]
    [InlineData("datetime2", "date", EfLossKind.Type)]
    [InlineData("datetime2", "datetime2(3)", EfLossKind.Narrowed)]
    public void A_columns_new_type_loses_only_what_it_cannot_hold(string from, string to, EfLossKind? lost)
    {
        EfSteps steps = Read($"class M {{ void Up(MigrationBuilder b) {{ b.AlterColumn<string>(name: \"Name\", table: \"Trees\", type: \"{to}\", nullable: false, "
            + $"oldClrType: typeof(string), oldType: \"{from}\"); }} }}", EfLosses.Up);
        EfLossKind? read = steps.Losses is [var loss] ? loss.Kind : null;
        Assert.True(read == lost, $"{from} to {to} read as {read?.ToString() ?? "no loss"}, where it is {lost?.ToString() ?? "no loss"}: "
            + (lost is null ? "a question for what is harmless" : "values would go unasked, or be said to go otherwise than they do"));
    }

    /// <summary>What an update applies and takes back: a migration the database was not read to have may be taken back by an
    /// update to one before it, or to before the first, so it is asked about as one it has.</summary>
    [Theory]
    [InlineData(null, "yyn", "C", "")]
    [InlineData("A", "yyn", "", "B")]
    [InlineData("0", "yyn", "", "B A")]
    [InlineData("a", "yyy", "", "C B")]
    [InlineData("0", "???", "", "C B A")]
    [InlineData("A", "???", "A", "C B")]
    [InlineData("C", "???", "A B C", "")]
    [InlineData("Elsewhere", "yyn", "", "B A")]
    public void An_update_takes_back_every_migration_after_its_target_that_the_database_may_have(string? target, string has, string applying, string undone)
    {
        MigrationRow[] rows = [.. "ABC".Select((name, at) => new MigrationRow($"2026010100000{at}_{name}", name.ToString(), has[at] switch { 'y' => true, 'n' => false, _ => null }))];
        MigrationRange range = MigrationRange.Of(rows, target);
        Assert.Equal((applying, undone), (string.Join(' ', range.Applying.Select(m => m.Name)), string.Join(' ', range.Undone.Select(m => m.Name))));
        Assert.Equal(has.Contains('?', StringComparison.Ordinal), range.Unread);
    }

    private static EfSteps Read(string code, string method) => EfLosses.Of(CSharpSyntaxTree.ParseText(code).GetRoot(), method);
}
