using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.App.Migrations;
using Passenger.Workspace;

namespace Passenger.UnitTests.Migrations;

/// <summary>What the Migrations window reads of an Entity Framework 6 project: its contexts, configurations and migrations out
/// of files as its tool writes them, the projects its commands run from, the connection it opens and each migration's SQL.</summary>
public sealed class Ef6Tests
{
    private static readonly string Root = OperatingSystem.IsWindows() ? @"C:\shop" : "/shop";

    private const string Context = """
        using System.Data.Entity;

        namespace Shop.Data
        {
            public class ShopContext : DbContext
            {
                public ShopContext() : base("name=Shop")
                {
                }
            }

            public class AuditContext : DbContext
            {
            }
        }
        """;

    [Fact]
    public void A_migration_is_its_contexts_by_the_configuration_in_its_folder()
    {
        ProjectModel data = Project("Data", "Library", "net48");
        EfProjectRead read = Read(data, ("Shop.cs", Context), ("Migrations/Configuration.cs", Configuration("Shop.Data.Migrations", "ShopContext")),
            ("Migrations/202612271818339_First.Designer.cs", Designer("First", "202612271818339_First")), ("Migrations/Audit/Configuration.cs", Configuration("Shop.Data.Migrations.Audit", "Shop.Data.AuditContext")),
            ("Migrations/Audit/202612281818339_Log.Designer.cs", Designer("Log", "202612281818339_Log")), ("Old/202601011818339_Lost.Designer.cs", Designer("Lost", "202601011818339_Lost")));
        Assert.Equal(["ShopContext", "AuditContext"], read.Contexts.Select(c => c.Context));
        Assert.True(read.HoldsMigrations);
        Assert.Equal([("ShopContext", "Shop.Data.Migrations.Configuration"), ("AuditContext", "Shop.Data.Migrations.Audit.Configuration")], read.Configurations.Select(c => (c.Context, c.Type)));
        Assert.Equal([("ShopContext", "202612271818339_First"), ("AuditContext", "202612281818339_Log")], read.Migrations.Select(m => (m.Context, m.Id!)));
        Assert.Equal([("ShopContext", "Shop")], read.Connections);
    }

    [Fact]
    public void Its_commands_run_from_the_projects_of_net_framework_alone()
    {
        ProjectModel data = Project("Data", "Library", "net48");
        ProjectModel site = Project("Site", "Exe", "net48", data);
        ProjectModel newer = Project("Newer", "Exe", "net10.0", data);
        Assert.True(Ef6.Uses(data));
        Assert.False(Ef6.Uses(newer));
        Assert.Equal([site, data], EfTargets.Startups(data, [data, newer, site]));
        Assert.True(EfTargets.ReachesEf(site, [data, newer, site]));
    }

    /// <summary>The connection a constructor names, one of the context's own name, and none; told without its password.</summary>
    [Fact]
    public void A_contexts_database_is_the_one_its_configuration_file_names()
    {
        string folder = Directory.CreateTempSubdirectory("ef6-").FullName;
        try
        {
            string config = Path.Combine(folder, "Web.config");
            File.WriteAllText(Path.Combine(folder, "packages.config"), "<packages />");
            Assert.Null(Ef6.ConfigOf(folder));
            File.WriteAllText(config, """
                <configuration>
                  <connectionStrings>
                    <add name="Shop" providerName="System.Data.SqlClient" connectionString="Data Source=db.local,1444;Initial Catalog=Shop;User ID=sa;Password=hidden" />
                    <add name="AuditContext" providerName="Npgsql" connectionString="Server=other;Database=Audit" />
                  </connectionStrings>
                </configuration>
                """);
            Assert.Equal(config, Ef6.ConfigOf(folder));
            EfProjectRead read = Read(Project("Data", "Library", "net48"), ("Shop.cs", Context));
            (string Name, string Value, string Provider) shop = Ef6.ConnectionOf(config, read, "Shop.Data.ShopContext")!.Value;
            Assert.Equal("Shop", shop.Name);
            Assert.Equal("""{"providerName":"EntityFramework.SqlServer","databaseName":"Shop","dataSource":"db.local,1444"}""", Ef6.Info(shop));
            Assert.Equal("Npgsql", Ef6.ConnectionOf(config, read, "AuditContext")!.Value.Provider);
            Assert.Null(Ef6.ConnectionOf(config, read, "OtherContext"));

            // Kept in a file of their own, as .NET Framework reads them: below the configuration's folder alone.
            string kept = XDocument.Load(config).Root!.Element("connectionStrings")!.ToString();
            Directory.CreateDirectory(Path.Combine(folder, "Config"));
            File.WriteAllText(Path.Combine(folder, "Config", "connections.config"), kept);
            File.WriteAllText(config, "<configuration><connectionStrings configSource=\"Config\\connections.config\" /></configuration>");
            Assert.Equal(shop, Ef6.ConnectionOf(config, read, "Shop.Data.ShopContext"));
            File.WriteAllText(config, "<configuration><connectionStrings configSource=\"..\\connections.config\" /></configuration>");
            Assert.Null(Ef6.ConnectionOf(config, read, "Shop.Data.ShopContext"));
            File.WriteAllText(config, "<configuration><connectionStrings configSource=\"gone.config\" /></configuration>");
            Assert.Null(Ef6.ConnectionOf(config, read, "Shop.Data.ShopContext"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Each_migrations_sql_is_its_block_of_the_script_without_the_historys()
    {
        const string script = """

            DECLARE @CurrentMigration [nvarchar](max)

            IF @CurrentMigration IS NULL
                SET @CurrentMigration = '0'

            IF @CurrentMigration < '202612271818339_First'
            BEGIN
                CREATE TABLE [dbo].[Blogs] (
                    [BlogId] [int] NOT NULL IDENTITY
                )
                CREATE TABLE [dbo].[__MigrationHistory] (
                    [MigrationId] [nvarchar](150) NOT NULL
                )
                INSERT [dbo].[__MigrationHistory]([MigrationId])
                VALUES (N'202612271818339_First')
            END

            IF @CurrentMigration < '202612281818339_Second'
            BEGIN
                ALTER TABLE [dbo].[Blogs] ADD [Name] [nvarchar](max)
                INSERT [dbo].[__MigrationHistory]([MigrationId])
                VALUES (N'202612281818339_Second')
            END
            """;
        IReadOnlyDictionary<string, string> sql = Ef6.Split(script, ["202612271818339_First", "202612281818339_Second", "202612291818339_Third"]);
        Assert.Equal("CREATE TABLE [dbo].[Blogs] (\n    [BlogId] [int] NOT NULL IDENTITY\n)", sql["202612271818339_First"]);
        Assert.Equal("ALTER TABLE [dbo].[Blogs] ADD [Name] [nvarchar](max)", sql["202612281818339_Second"]);
        Assert.Equal(2, sql.Count);
    }

    /// <summary>What a migration drops, shortens or changes the type of is told before an update runs it, each way by its own method;
    /// a column made longer, or changed in nothing it holds, isn't.</summary>
    [Fact]
    public void A_migration_loses_what_its_method_drops_or_makes_smaller()
    {
        const string migration = """
            namespace Shop.Data.Migrations
            {
                using System.Data.Entity.Migrations;

                public partial class Second : DbMigration
                {
                    public override void Up()
                    {
                        DropForeignKey("dbo.Posts", "BlogId", "dbo.Blogs");
                        DropIndex("dbo.Posts", new[] { "BlogId" });
                        CreateTable("dbo.Tags", c => new { TagId = c.Int(nullable: false, identity: true) }).PrimaryKey(t => t.TagId);
                        AddColumn("dbo.Blogs", "Age", c => c.Int(nullable: false));
                        AlterColumn("dbo.Blogs", "Name", c => c.String(maxLength: 40));
                        AlterColumn("dbo.Blogs", "Views", c => c.Long(nullable: false));
                        AlterColumn("dbo.Blogs", "Url", c => c.String(nullable: false));
                        AlterColumn("dbo.Blogs", "Rate", c => c.Int());
                        DropColumn("dbo.Blogs", "Owner");
                        DropTable("dbo.Posts");
                        Sql("DELETE FROM dbo.Blogs");
                    }

                    public override void Down()
                    {
                        AlterColumn("dbo.Blogs", "Rate", c => c.Double());
                        AlterColumn("dbo.Blogs", "Url", c => c.String());
                        AlterColumn("dbo.Blogs", "Views", c => c.Int(nullable: false));
                        AlterColumn("dbo.Blogs", "Name", c => c.String());
                        DropColumn("dbo.Blogs", "Age");
                        DropTable("dbo.Tags");
                    }
                }
            }
            """;
        SyntaxNode root = CSharpSyntaxTree.ParseText(migration, cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken);
        EfSteps up = EfLosses.Of(root, EfLosses.Up);
        Assert.Equal([(EfLossKind.Narrowed, "dbo.Blogs.Name"), (EfLossKind.Type, "dbo.Blogs.Rate"), (EfLossKind.Column, "dbo.Blogs.Owner"), (EfLossKind.Table, "dbo.Posts")], up.Losses.Select(l => (l.Kind, l.Place)));
        Assert.Equal(["dbo.Tags", "dbo.Blogs.Age"], up.Makes);
        Assert.Equal([EfStepKind.ChangesKeys, EfStepKind.DropsIndex, EfStepKind.MakesTable, EfStepKind.AddsColumn, EfStepKind.ChangesColumn, EfStepKind.ChangesColumn, EfStepKind.ChangesColumn, EfStepKind.ChangesColumn,
            EfStepKind.DropsColumn, EfStepKind.DropsTable, EfStepKind.RunsSql], up.Does.Select(d => d.Kind));
        Assert.Equal([(EfLossKind.Type, "dbo.Blogs.Rate"), (EfLossKind.Type, "dbo.Blogs.Views"), (EfLossKind.Column, "dbo.Blogs.Age"), (EfLossKind.Table, "dbo.Tags")],
            EfLosses.Of(root, EfLosses.Down).Losses.Select(l => (l.Kind, l.Place)));
    }

    /// <summary>A Visual Basic project's files, as ef6 writes them, tell the same: its context where its class is named, the
    /// connection, the configuration, the migration's id and what its steps make, rename and lose.</summary>
    [Fact]
    public void Visual_basics_files_tell_the_same()
    {
        const string context = """
            Imports System.Data.Entity

            Public Class Blog ' "quoted" in a comment
                Public Property Name As String
            End Class

            <Serializable> Public Class BlogContext
                Inherits DbContext

                Public Sub New()
                    MyBase.New("name=Blogs")
                End Sub

                Public Property Blogs As DbSet(Of Blog)
            End Class

            Public MustInherit Class BaseContext
                Inherits DbContext
            End Class

            Public Class PlainContext
                Inherits BaseContext
            End Class

            Module Program
                Sub Main()
                End Sub
            End Module
            """;
        const string configuration = """
            Namespace Migrations

                Friend NotInheritable Class Configuration
                    Inherits DbMigrationsConfiguration(Of BlogContext)

                    Public Sub New()
                        AutomaticMigrationsEnabled = False
                    End Sub

                    Protected Overrides Sub Seed(context As BlogContext)
                    End Sub

                End Class

            End Namespace
            """;
        const string designer = """
            ' <auto-generated />
            Namespace Migrations
                <GeneratedCode("EntityFramework.Migrations", "6.5.1")>
                Public NotInheritable Partial Class First
                    Implements IMigrationMetadata

                    Private ReadOnly Resources As New ResourceManager(GetType(First))

                    Private ReadOnly Property IMigrationMetadata_Id() As String Implements IMigrationMetadata.Id
                        Get
                            Return "202612280113054_First"
                        End Get
                    End Property

                    Private ReadOnly Property IMigrationMetadata_Source() As String Implements IMigrationMetadata.Source
                        Get
                            Return Nothing
                        End Get
                    End Property
                End Class
            End Namespace
            """;
        EfProjectRead read = Read(Project("Data", "Library", "net48"), ("Blogs.vb", Ef6VisualBasic.AsCSharp(context)), ("Migrations/Configuration.vb", Ef6VisualBasic.AsCSharp(configuration)),
            ("Migrations/202612280113054_First.Designer.vb", Ef6VisualBasic.AsCSharp(designer)));
        Assert.Equal([("BlogContext", 6, 28), ("PlainContext", 20, 13)], read.Contexts.Select(c => (c.Context, c.Position.Line, c.Position.Column)));
        Assert.Equal([("BlogContext", "Blogs")], read.Connections);
        Assert.Equal([("BlogContext", "Migrations.Configuration")], read.Configurations.Select(c => (c.Context, c.Type)));
        EfMigrationFile migration = Assert.Single(read.Migrations);
        Assert.Equal(("BlogContext", "202612280113054_First"), (migration.Context, migration.Id));
        Assert.EndsWith("202612280113054_First.vb", EfMigrationFile.WrittenName(migration.File), StringComparison.Ordinal);
        Assert.Equal(migration.File, EfMigrationFile.DesignerName(EfMigrationFile.WrittenName(migration.File)!));
        Assert.NotNull(EfMigrationSet.MadeAt(migration.Id));

        const string second = """
            Namespace Migrations
                Public Partial Class Second
                    Inherits DbMigration

                    Public Overrides Sub Up()
                        CreateTable(
                            "dbo.Tags",
                            Function(c) New With
                                {
                                    .TagId = c.Int(nullable := False, identity := True),
                                    .Blog_BlogId = c.Int()
                                }) _
                            .PrimaryKey(Function(t) t.TagId) _
                            .ForeignKey("dbo.Blogs", Function(t) t.Blog_BlogId)

                        AddColumn("dbo.Blogs", "Age", Function(c) c.Int(nullable := False))
                        AlterColumn("dbo.Blogs", "Name", Function(c) c.String(maxLength := 40)) ' shorter, "cut"
                        DropColumn("dbo.Blogs", "Owner")
                        Sql("UPDATE dbo.Blogs SET Name = ""x"" WHERE Age = 0")
                        Sql("UPDATE dbo.Blogs
                             SET Name = 'unknown', Note = ""it's ("" WHERE Name IS NULL") ' it's said
                        Dim sql = "UPDATE dbo.Blogs
                             SET Name = 'x'"
                        DropColumn("dbo.Blogs", "Legacy")
                    End Sub

                    Public Overrides Sub Down()
                        AddColumn("dbo.Blogs", "Owner", Function(c) c.String())
                        AlterColumn("dbo.Blogs", "Name", Function(c) c.String())
                        DropColumn("dbo.Blogs", "Age")
                        DropTable("dbo.Tags")
                    End Sub
                End Class
            End Namespace
            """;
        SyntaxNode root = CSharpSyntaxTree.ParseText(Ef6VisualBasic.AsCSharp(second), cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken);
        Assert.Empty(root.GetDiagnostics());
        EfSteps up = EfLosses.Of(root, EfLosses.Up);
        Assert.Equal([(EfLossKind.Narrowed, "dbo.Blogs.Name"), (EfLossKind.Column, "dbo.Blogs.Owner"), (EfLossKind.Column, "dbo.Blogs.Legacy")], up.Losses.Select(l => (l.Kind, l.Place)));
        Assert.Equal(["dbo.Tags", "dbo.Blogs.Age"], up.Makes);
        Assert.Equal([(EfLossKind.Column, "dbo.Blogs.Age"), (EfLossKind.Table, "dbo.Tags")], EfLosses.Of(root, EfLosses.Down).Losses.Select(l => (l.Kind, l.Place)));
    }

    private static ProjectModel Project(string name, string output, string framework, params ProjectModel[] references) =>
        new(Path.Combine(Root, name, name + ".csproj"), name, output, [framework], framework == "net48" && references.Length == 0 ? [(Ef6.Package, "6.5.1")] : [], [.. references.Select(r => r.Path)], Exists: true);

    private static EfProjectRead Read(ProjectModel project, params (string File, string Text)[] files) => Assert.Single(EfTargets.Resolve([(project,
        [.. files.Select(f => (Path.Combine([project.Folder, .. f.File.Split('/')]), EfTargets.ReadOf(f.Text, CSharpSyntaxTree.ParseText(f.Text, cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken))))])]));

    private static string Configuration(string space, string context) =>
        $"namespace {space}\n{{\n    using System.Data.Entity.Migrations;\n\n    internal sealed class Configuration : DbMigrationsConfiguration<{context}>\n    {{\n    }}\n}}\n";

    /// <summary>A migration's designer file as ef6 writes it.</summary>
    private static string Designer(string name, string id) => $$"""
        namespace Shop.Data.Migrations
        {
            [GeneratedCode("EntityFramework.Migrations", "6.5.1")]
            public sealed partial class {{name}} : IMigrationMetadata
            {
                private readonly ResourceManager Resources = new ResourceManager(typeof({{name}}));

                string IMigrationMetadata.Id
                {
                    get { return "{{id}}"; }
                }

                string IMigrationMetadata.Source
                {
                    get { return null; }
                }
            }
        }
        """;
}
