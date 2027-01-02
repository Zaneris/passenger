using Microsoft.CodeAnalysis.CSharp;
using Passenger.App.Migrations;

namespace Passenger.UnitTests.Migrations;

/// <summary>What the window reads of a migration beside its row: its own SQL out of a script of them all, whatever database
/// it is written for, and the entity or property a table or column its file names is mapped to.</summary>
public sealed class EfScriptTests
{
    private static readonly string[] Ids = ["20260101000000_Initial", "20260102000000_Nothing", "20260103000000_AddAge"];

    /// <summary>SQLite's and SQL Server's scripts, as dotnet ef writes them, each with the history's table made first.</summary>
    [Theory]
    [InlineData("""
        CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
            "MigrationId" TEXT NOT NULL
        );

        CREATE TABLE "Trees" (
            "Id" INTEGER NOT NULL
        );

        INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
        VALUES ('20260101000000_Initial', '10.0.16');

        INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
        VALUES ('20260102000000_Nothing', '10.0.16');

        ALTER TABLE "Trees" ADD "Age" INTEGER NULL;

        INSERT INTO "Trees" ("Age")
        VALUES (1);

        INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
        VALUES ('20260103000000_AddAge', '10.0.16');


        """, "CREATE TABLE \"Trees\" (\n    \"Id\" INTEGER NOT NULL\n);", "ALTER TABLE \"Trees\" ADD \"Age\" INTEGER NULL;\n\nINSERT INTO \"Trees\" (\"Age\")\nVALUES (1);")]
    [InlineData("""
        IF OBJECT_ID(N'[shop].[__History]') IS NULL
        BEGIN
            CREATE TABLE [shop].[__History] (
                [MigrationId] nvarchar(150) NOT NULL
            );
        END;
        GO

        CREATE TABLE [Trees] (
            [Id] int NOT NULL
        );
        GO

        INSERT INTO [shop].[__History] ([MigrationId], [ProductVersion])
        VALUES (N'20260101000000_Initial', N'10.0.16');
        GO

        INSERT INTO [shop].[__History] ([MigrationId], [ProductVersion])
        VALUES (N'20260102000000_Nothing', N'10.0.16');
        GO

        ALTER TABLE [Trees] ADD [Age] int NULL;
        GO

        INSERT INTO [shop].[__History] ([MigrationId], [ProductVersion])
        VALUES (N'20260103000000_AddAge', N'10.0.16');
        GO

        """, "CREATE TABLE [Trees] (\n    [Id] int NOT NULL\n);\nGO", "ALTER TABLE [Trees] ADD [Age] int NULL;\nGO")]
    public void Each_migrations_own_sql_is_read_out_of_a_script_of_them_all(string script, string first, string last)
    {
        IReadOnlyDictionary<string, string> split = EfScript.Split(script, Ids);
        Assert.Equal([first, string.Empty, last], Ids.Select(id => split[id]));
        Assert.False(EfScript.Split(script, [.. Ids, "20260104000000_Unbuilt"]).ContainsKey("20260104000000_Unbuilt"), "A migration the script does not hold was given SQL");
        Assert.Empty(EfScript.Split(string.Empty, Ids));
    }

    private const string Migration = """
        public partial class AddAge : Migration
        {
            protected override void Up(MigrationBuilder migrationBuilder)
            {
                migrationBuilder.AddColumn<int>(name: "years", table: "Trees", type: "INTEGER", nullable: true);
                migrationBuilder.DropColumn(name: "Height", table: "Trees");
                migrationBuilder.CreateIndex(name: "IX_Trees_Row", table: "Trees", column: "Row");
                migrationBuilder.DropTable(name: "Rows");
                migrationBuilder.Sql("SELECT 1");
            }
        }
        """;

    private const string Model = """
        partial class AddAge
        {
            protected override void BuildTargetModel(ModelBuilder modelBuilder)
            {
                modelBuilder.Entity("Grove.Buyer", b => { b.Property<int>("Row"); b.ToTable("Buyers"); });
                modelBuilder.Entity("Grove.Tree", b =>
                    {
                        b.Property<int?>("Age")
                            .HasColumnType("INTEGER")
                            .HasColumnName("years");

                        b.Property<int>("Row")
                            .HasColumnType("INTEGER");

                        b.ToTable("Trees", "garden");
                    });
            }
        }
        """;

    /// <summary>A snapshot holds the last migration's own model, whichever EF Core wrote each, until a merge line by line gives
    /// it another branch's change too.</summary>
    [Fact]
    public void A_snapshot_merged_from_two_branches_is_told_from_the_last_migrations_model()
    {
        string snapshot = Model.Replace("BuildTargetModel", "BuildModel", StringComparison.Ordinal);
        const string First = "modelBuilder.Entity(\"Grove.Buyer\"";
        bool Same(string one, string other) => EfEntities.SameModel(Root(one), Root(other));
        Assert.True(Same(snapshot, Model));
        Assert.True(Same(snapshot.Replace(First, "modelBuilder.HasAnnotation(\"ProductVersion\", \"10.0.16\"); " + First, StringComparison.Ordinal),
            Model.Replace(First, "modelBuilder.HasAnnotation(\"ProductVersion\", \"10.0.9\"); " + First, StringComparison.Ordinal)));
        Assert.False(Same(snapshot.Replace("b.Property<int>(\"Row\"); b", "b.Property<int>(\"Row\"); b.Property<string>(\"Name\"); b", StringComparison.Ordinal), Model));
        Assert.False(Same("class Empty { }", "class Empty { }"), "Two files that build no model were taken for the same one");
    }

    /// <summary>A column leads to its property, by the column's own name where it has one; a table, a column gone since and
    /// any other text of a step to the entity; a table the model has no more, and SQL, nowhere.</summary>
    [Theory]
    [InlineData("\"years\"", "Grove.Tree", "Age")]
    [InlineData("\"Trees\"", "Grove.Tree", null)]
    [InlineData("\"Height\"", "Grove.Tree", null)]
    [InlineData("\"IX_Trees_Row\"", "Grove.Tree", null)]
    [InlineData("\"Row\"", "Grove.Tree", "Row")]
    [InlineData("\"Rows\"", null, null)]
    [InlineData("\"SELECT 1\"", null, null)]
    [InlineData("AddColumn", null, null)]
    public void A_table_or_column_a_migration_names_leads_to_its_entity_or_property(string at, string? entity, string? property)
    {
        (EfTable Table, string? Column)? named = EfEntities.NamedAt(Root(Migration), Migration.IndexOf(at, StringComparison.Ordinal) + 1);
        (string Entity, string? Property)? mapped = named is (EfTable table, var column) ? EfEntities.Mapped(Root(Model), table, column) : null;
        Assert.Equal((entity, property), (mapped?.Entity, mapped?.Property));
    }

    private static Microsoft.CodeAnalysis.SyntaxNode Root(string code) => CSharpSyntaxTree.ParseText(code).GetRoot();
}
