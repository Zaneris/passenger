extern alias FormsBuild;
using FormsBuild::Passenger.WindowsForms.Build;

namespace Passenger.UnitTests.Forms;

/// <summary>What a build reads out of the .sql scripts an app's databases are made by, and what a publish says of those it leaves out.</summary>
public sealed class DatabaseScriptsTests
{
    [Theory]
    [InlineData("CREATE DATABASE Shop", "Shop", 0, false, false)]
    [InlineData("create\n  database [My ]] shop];GO\nCREATE DATABASE \"other\"", "My ] shop,other", 0, false, false)]
    [InlineData("-- CREATE DATABASE No\n/* CREATE DATABASE /* No */ No2 */ PRINT 'CREATE DATABASE No3; it''s'", "", 0, false, false)]
    [InlineData("CREATE DATABASE SCOPED CREDENTIAL c WITH SECRET = 'x'", "", 0, false, false)]
    [InlineData("INSERT INTO a VALUES (1, 'x (y)'), (2, LEN('(')), -- (3)\n (4, 5); INSERT a(b) VALUES(6) SELECT (1)", "", 4, false, false)]
    [InlineData("CREATE LOGIN shop WITH PASSWORD = 'x'", "", 0, true, true)]
    [InlineData("CREATE TABLE users (name int, UserPassword int)", "", 0, true, false)]
    [InlineData("CREATE DATABASE Shop /* unended", "Shop", 0, false, false)]
    [InlineData("CREATE DATABASE [Bob's Bakery]\nGO\nCREATE DATABASE\"Ann's -- \"\"/*\" GO CREATE DATABASE Shop", "Bob's Bakery,Ann's -- \"/*,Shop", 0, false, false)]
    [InlineData("CREATE TABLE [Driver's licence] ([a(b] int); INSERT [Driver's licence] ([a(b]) VALUES (1), ([x)].f(2)); PRINT '[it''s'; INSERT b VALUES (3)", "", 3, false, false)]
    [InlineData("SELECT [create database No], [values], (1) FROM [create login]; SELECT [User Password]", "", 0, true, false)]
    [InlineData("PRINT 'unended CREATE DATABASE Shop", "", 0, false, false)]
    public void What_a_script_makes_and_holds_is_read_past_its_comments_and_texts(string script, string made, int rows, bool hasPassword, bool hasLogin)
    {
        ScriptText read = ScriptText.Of(script);
        Assert.Equal((made, rows, hasPassword, hasLogin), (string.Join(',', read.Made), read.Rows, read.HasPassword, read.HasLogin));
    }

    [Fact]
    public void A_mirror_has_the_repositorys_scripts_and_follows_what_comes_and_goes()
    {
        string repository = Directory.CreateTempSubdirectory("scripts-").FullName, project = Path.Combine(repository, "src", "App"), mirror = Path.Combine(project, "obj", "scripts"), beside = Path.Combine(project, "bin", "scripts");
        Directory.CreateDirectory(Path.Combine(repository, ".git"));
        Write("db/shop.sql", "CREATE DATABASE Shop");
        Write("db/old/shop.sql", "CREATE DATABASE Old");
        Write("db/rows.sql", "INSERT INTO a VALUES (1)");
        Write("src/App/bin/Debug/shop.sql", "CREATE DATABASE Built");
        Write("src/App/a.cs", string.Empty);
        Assert.Equal(["db/old/shop.sql", "db/shop.sql"], Mirrored());
        Assert.Empty(ScriptFiles.Mirror(project, string.Empty, mirror, beside).New);

        File.Delete(Path.Combine(repository, "db", "old", "shop.sql"));
        Write("db/shop.sql", "-- none any more");
        Write("db/rows.sql", "CREATE DATABASE Rows");
        Assert.Equal(["db/rows.sql"], Mirrored());

        // Read-only, as source control may leave every file: what comes of it is the build's to write over and to take away, one of a build before it too.
        Write("db/shop.sql", "CREATE DATABASE Shop");
        FileInfo script = new(Path.Combine(repository, "db", "shop.sql")) { IsReadOnly = true }, copy = new(Path.Combine(mirror, "db", "shop.sql")), left = new(Path.Combine(beside, "db", "shop.sql"));
        Assert.Equal(["db/rows.sql", "db/shop.sql"], Mirrored());
        Assert.False(copy.IsReadOnly, "the build's copy of a read-only script is read-only");
        copy.IsReadOnly = true;
        Directory.CreateDirectory(left.DirectoryName!);
        script.CopyTo(left.FullName);
        script.IsReadOnly = false;
        Write("db/shop.sql", "CREATE DATABASE Shop2");
        script.IsReadOnly = true;
        Assert.Equal(["db/rows.sql", "db/shop.sql"], Mirrored());
        left.Refresh();
        Assert.Equal(("CREATE DATABASE Shop2", false), (File.ReadAllText(copy.FullName), left.IsReadOnly));
        script.IsReadOnly = false;
        script.Delete();
        Assert.Equal(["db/rows.sql"], Mirrored());

        // One too long to be looked into is told of at every build, not only at the first.
        using (FileStream dump = File.Create(Path.Combine(repository, "db", "dump.sql")))
        {
            dump.SetLength(ScriptText.Longest + 1);
        }
        Assert.Equal([Path.Combine("db", "dump.sql")], ScriptFiles.Mirror(project, string.Empty, mirror, beside).Unread);
        Assert.Equal([Path.Combine("db", "dump.sql")], ScriptFiles.Mirror(project, string.Empty, mirror, beside).Unread);

        void Write(string name, string text)
        {
            string path = Path.Combine(repository, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }

        string[] Mirrored()
        {
            ScriptFiles.Mirror(project, string.Empty, mirror, beside);
            return [.. Directory.EnumerateFiles(mirror, "*", SearchOption.AllDirectories).Select(each => Path.GetRelativePath(mirror, each).Replace('\\', '/')).Order(StringComparer.Ordinal)];
        }
    }

    /// <summary>With no repository a solution's folder is looked in, and never one the project isn't in.</summary>
    [Fact]
    public void Without_a_repository_the_solutions_folder_is_looked_in()
    {
        string solution = Directory.CreateTempSubdirectory("scripts-").FullName, project = Directory.CreateDirectory(Path.Combine(solution, "App")).FullName;
        Assert.SkipWhen(Above(solution).Any(each => Path.Exists(Path.Combine(each, ".git"))), "the temporary folder is in a repository");
        Assert.Equal((solution, project, project), (ScriptFiles.Root(project, solution), ScriptFiles.Root(project, string.Empty), ScriptFiles.Root(project, solution + "x")));
        Assert.Equal(project, ScriptFiles.Root(project, Path.GetPathRoot(project)!));

        static IEnumerable<string> Above(string folder)
        {
            for (DirectoryInfo? at = new(folder); at is not null; at = at.Parent)
            {
                yield return at.FullName;
            }
        }
    }

    [Theory]
    [InlineData("Data Source=.;Initial Catalog=Shop;Integrated Security=True", "", true)]
    [InlineData("server=.; DATABASE = 'shop'", "", true)]
    [InlineData("Data Source=.;Initial Catalog=Shopping", "", false)]
    [InlineData("the Shop is open", "", false)]
    [InlineData("Data Source=.;Initial Catalog=Shop", "shop.sql", false)]
    public void A_publish_names_the_script_of_a_database_the_app_asks_for(string text, string carried, bool isNamed)
    {
        string project = Directory.CreateTempSubdirectory("scripts-").FullName, mirror = Directory.CreateDirectory(Path.Combine(project, "mirror")).FullName, config = Path.Combine(project, "App.config");
        File.WriteAllText(Path.Combine(project, "shop.sql"), "CREATE DATABASE Shop\nGO\nINSERT INTO a VALUES (1), (2)");
        File.Copy(Path.Combine(project, "shop.sql"), Path.Combine(mirror, "shop.sql"));
        File.WriteAllText(Path.Combine(mirror, "other.sql"), "CREATE DATABASE Other");
        File.WriteAllText(config, $"<add connectionString=\"{text}\"/>");
        (IReadOnlyList<(bool IsWarning, string Text)> said, IReadOnlyList<(string, string)> lacks) = PublishedScripts.Of(mirror, (project, string.Empty), carried.Length == 0 ? [] : [carried], [config]);
        Assert.Equal(isNamed ? [("Shop", "shop.sql")] : [], lacks);
        Assert.Equal(isNamed ? [true] : carried.Length > 0 ? [false] : [], said.Select(each => each.IsWarning));
        Assert.All(said, each => Assert.Contains("2", each.Text, StringComparison.Ordinal));
    }

    [Fact]
    public void A_script_to_be_carried_that_is_not_there_stops_a_publish()
    {
        string project = Directory.CreateTempSubdirectory("scripts-").FullName;
        Assert.Throws<EditException>(() => PublishedScripts.Of(Path.Combine(project, "mirror"), (project, string.Empty), ["none.sql"], []));
    }
}
