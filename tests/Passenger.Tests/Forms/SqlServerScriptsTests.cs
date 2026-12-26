using System.Data.Common;
using System.Text;
using Passenger.WindowsForms.SqlServer;
using Passenger.WindowsForms.SqlServer.Language;

namespace Passenger.Tests.Forms;

/// <summary>The .sql script a person on Windows runs by hand to make an app's database, run off Windows as the app first asks for that: the one
/// that makes it, once, and whole or not at all.</summary>
[Collection(Beside.Name)]
public sealed class SqlServerScriptsTests
{
    /// <summary>As a person writes one and as SQL Server's own tools do: parts between lines of GO, one of them in a comment and one in a text.</summary>
    private const string Shop = """
        /* Run this first.
        GO
        */
        IF NOT EXISTS (SELECT name FROM sys.databases WHERE name = 'Shop')
        BEGIN
            CREATE DATABASE [Shop] CONTAINMENT = NONE ON PRIMARY (NAME = N'Shop', FILENAME = N'C:\Program Files\Microsoft SQL Server\MSSQL16.SQLEXPRESS\MSSQL\DATA\Shop.mdf', SIZE = 8192KB) LOG ON (NAME = N'Shop_log', FILENAME = N'C:\Program Files\Microsoft SQL Server\MSSQL16.SQLEXPRESS\MSSQL\DATA\Shop_log.ldf')
        END
        go
        ALTER DATABASE [Shop] SET RECOVERY SIMPLE
        GO
        USE [Shop]
        GO -- into it
        SET ANSI_NULLS ON
        GO
        CREATE TABLE [dbo].[goods]([id] [int] IDENTITY(1,1) NOT NULL, [name] [nvarchar](50) NULL, CONSTRAINT [PK_goods] PRIMARY KEY CLUSTERED ([id] ASC)) ON [PRIMARY]
        GO
        INSERT INTO goods(name) VALUES (N'žluťoučký
        GO
        kůň')
        GO
        INSERT INTO goods(name) VALUES (N'twice')
        GO 2
        SET ANSI_PADDING OFF
        GO
        EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'what is sold', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'goods'
        GO
        /****** Object:  StoredProcedure [dbo].[Sold] ******/
        CREATE PROCEDURE [dbo].[Sold]
            @most int = 10
        AS
        BEGIN
            SET NOCOUNT ON;
            SELECT TOP (@most) name FROM goods ORDER BY id
        END
        """;

    private static SqlServerRig Rig(params (string File, string Text)[] scripts)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), SqlServerRig.OnWindows);
        SqlServerRig rig = new();
        foreach ((string file, string text) in scripts)
        {
            string path = Path.Combine(rig.Folder, "app", Scripts.FolderName, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text, file.StartsWith("wide", StringComparison.Ordinal) ? Encoding.Unicode : new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        return rig;
    }

    private static string[] Left(SqlServerRig rig) => [.. Directory.EnumerateFileSystemEntries(Path.Combine(rig.Folder, "data")).Select(each => Path.GetFileName(each)!).Where(each => !each.StartsWith("master.", StringComparison.Ordinal) && each != "scripts.lock").Order(StringComparer.Ordinal)];

    [Theory]
    [InlineData("System.Data.SqlClient", "shop.sql")]
    [InlineData("Microsoft.Data.SqlClient", "wide shop.sql")]
    public void A_database_nobody_made_is_made_by_the_script_that_says_so(string client, string file)
    {
        SqlServerRig rig = Rig((file, Shop), ("other.sql", "CREATE DATABASE Other; -- CREATE DATABASE Shop"), ("Tables/more.sql", "USE Shop\nGO\nDROP TABLE goods"));
        DbProviderFactory by = client == "System.Data.SqlClient" ? SqlServerRig.Older : SqlServerRig.Newer;
        using (DbConnection first = rig.Again(by, "Shop"))
        {
            Assert.Equal((3, "žluťoučký\nGO\nkůň"), ((int)SqlServerRig.Ask(first, "SELECT COUNT(*) FROM goods")!, ((string)SqlServerRig.Ask(first, "SELECT name FROM goods WHERE id = 1")!).ReplaceLineEndings("\n")));
            SqlServerRig.Do(first, "DELETE FROM goods WHERE id = 1");
            Assert.Equal("twice", SqlServerRig.Ask(first, "EXEC Sold"));
        }
        // Once: what an app has done to it since stays, whoever asks again and by whichever name of the server.
        using DbConnection again = rig.Open(by, @"Server=(localdb)\v11.0;Database=shop;Trusted_Connection=yes;Pooling=False");
        Assert.Equal(2, SqlServerRig.Ask(again, "SELECT COUNT(*) FROM goods"));
        Assert.Equal(0, SqlServerRig.Ask(again, "SELECT COUNT(*) FROM sys.databases WHERE name = 'Other'"));
        Assert.All(Left(rig), each => Assert.StartsWith("Shop.mdf", each, StringComparison.Ordinal));
    }

    [Fact]
    public void A_script_with_a_part_that_is_refused_leaves_nothing_and_names_its_line()
    {
        const string Part = "CREATE TRIGGER told ON goods AFTER INSERT AS PRINT 'x'";
        SqlServerRig rig = Rig(("shop.sql", $"{Shop}\nGO\n\n\n{Part}"));
        Microsoft.Data.SqlClient.SqlException refused = Assert.Throws<Microsoft.Data.SqlClient.SqlException>(() => rig.Again(SqlServerRig.Newer, "Shop"));
        Assert.Equal(4060, refused.Number);
        string line = ($"{Shop}\nGO\n\n\n".Count(each => each == '\n') + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains("shop.sql", refused.Message, StringComparison.Ordinal);
        Assert.Contains(line, refused.Message, StringComparison.Ordinal);
        Assert.Empty(Left(rig));
    }

    [Fact]
    public void What_a_server_refuses_too_is_passed_over()
    {
        SqlServerRig rig = Rig(("shop.sql", "CREATE DATABASE Shop\nGO\nUSE Shop\nGO\nCREATE TABLE a (id int PRIMARY KEY)\nGO\nINSERT INTO nowhere VALUES (1)\nGO\nINSERT INTO a VALUES (1), (1)\nGO\nselect from\nGO\nINSERT INTO a VALUES (2)"));
        using DbConnection connection = rig.Again(SqlServerRig.Newer, "Shop");
        Assert.Equal(2, SqlServerRig.Ask(connection, "SELECT SUM(id) FROM a"));
    }

    /// <summary>An app may end at any moment, between a database's being noted and its file's being there too: its next start goes on from there, by
    /// its script as by its own CREATE DATABASE.</summary>
    [Fact]
    public void An_app_that_ends_as_its_database_is_made_finds_a_way_on_at_its_next_start()
    {
        SqlServerRig rig = Rig(("shop.sql", "CREATE DATABASE Shop\nGO\nUSE Shop\nCREATE TABLE goods (id int)"));
        rig.Instance.Between = static () => throw new IOException("ended");
        Assert.ThrowsAny<DbException>(() => rig.Again(SqlServerRig.Newer, "Shop"));
        using (DbConnection master = rig.Open(SqlServerRig.Newer, SqlServerRig.LocalServer))
        {
            Assert.ThrowsAny<DbException>(() => SqlServerRig.Do(master, "CREATE DATABASE Own"));
        }

        SqlServerRig next = new(rig.Folder);
        using DbConnection own = next.Made(SqlServerRig.Newer, "Own"), shop = next.Again(SqlServerRig.Newer, "Shop");
        Assert.Equal("goods", SqlServerRig.Ask(shop, "SELECT name FROM sys.tables"));
        Assert.Empty(Directory.GetDirectories(next.Data));
    }

    [Fact]
    public void Of_two_scripts_that_make_a_database_neither_is_run()
    {
        SqlServerRig rig = Rig(("a.sql", "CREATE DATABASE Shop"), ("b.sql", "create /* it */ database [shop]"));
        Assert.Equal(4060, SqlServerRig.Refused(() => rig.Again(SqlServerRig.Newer, "Shop")));
        Assert.Empty(Left(rig));
    }

    /// <summary>What a publish says beside the app of a script it left out: which database an app's user lacks, and why.</summary>
    [Fact]
    public void A_published_app_names_the_script_its_publish_left_out()
    {
        SqlServerRig rig = Rig(("other.sql", "CREATE DATABASE Other"));
        File.WriteAllText(Path.Combine(rig.Folder, "app", Scripts.LeftName), "Shop\tshop.sql\n");
        Microsoft.Data.SqlClient.SqlException refused = Assert.Throws<Microsoft.Data.SqlClient.SqlException>(() => rig.Again(SqlServerRig.Newer, "shop"));
        Assert.Equal(4060, refused.Number);
        Assert.Contains(Refusals.With(Refusals.ScriptLeftKey, ("{name}", "shop"), ("{file}", "shop.sql")), refused.Message, StringComparison.Ordinal);
        rig.Made(SqlServerRig.Newer, "Shop").Dispose();
        // Made some other way, it is one as any.
        rig.Again(SqlServerRig.Newer, "Shop").Dispose();
    }

    [Fact]
    public void A_script_changes_no_database_that_is_there()
    {
        SqlServerRig rig = Rig(("shop.sql", "IF DB_ID('Kept') IS NOT NULL DROP DATABASE Kept\nGO\nCREATE DATABASE Kept\nGO\nUSE Kept\nCREATE TABLE of_script (a int)\nGO\nCREATE DATABASE Shop"));
        using DbConnection kept = rig.Made(SqlServerRig.Newer, "Kept");
        SqlServerRig.Do(kept, "CREATE TABLE of_app (a int)");
        rig.Again(SqlServerRig.Newer, "Shop").Dispose();
        Assert.Equal("of_app", SqlServerRig.Ask(kept, "SELECT name FROM sys.tables"));
    }
}
