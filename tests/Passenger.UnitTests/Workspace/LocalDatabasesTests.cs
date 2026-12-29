using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>The databases an app keeps without a server, as its connection strings name them.</summary>
public sealed class LocalDatabasesTests
{
    private const string Attaching = "class Shop\n{\n    string at = @\"Data Source=(LocalDB)\\MSSQLLocalDB;AttachDbFilename=C:\\Users\\Ann\\Documents\\shop.mdf;Integrated Security=True\";\n}\n";

    [Fact]
    public void A_file_that_is_attached_and_not_there_is_told_at_its_line() => Cases.All(
        ("one of somebody's own folder", () => Assert.Equal([(@"C:\Users\Ann\Documents\shop.mdf", "Shop.cs", 3)], In(Attaching)!.Missing)),
        ("one that is in the project", () => Assert.Empty(In(Attaching, "SHOP.MDF")!.Missing)),
        ("one the app makes", () => Assert.Empty(In(Attaching + "// later\nclass Making { string sql = \"CREATE DATABASE shop\"; }\n")!.Missing)),
        ("one of the app's data folder, with its text escaped", () => Assert.Equal(@"|DataDirectory|\shop.mdf", Assert.Single(In("var at = \"Server=(localdb)\\\\v11.0;AttachDbFileName=|DataDirectory|\\\\shop.mdf;\";")!.Missing).File)),
        ("of a settings file, once however often it is named", () => Assert.Equal("shop.mdf", Assert.Single(In("<add connectionString=\"AttachDbFilename=shop.mdf;User Instance=True\" />\n<add connectionString=\"AttachDbFilename=shop.mdf\" />")!.Missing).File)));

    [Fact]
    public void Only_databases_without_a_server_are_told_of() => Cases.All(
        ("LocalDB's by name alone", () => Assert.Equal(("Shop.cs", 1), In("var at = \"Server=(localdb)\\\\MSSQLLocalDB;Database=shop\";")!.First)),
        ("a server's", () => Assert.Null(In("var at = \"Server=sql.example.com;Database=shop\";"))),
        ("a line that is a comment", () => Assert.Null(In("// Server=(localdb)\\MSSQLLocalDB"))));

    private static LocalDatabases? In(string text, params string[] held) => LocalDatabases.In(["Shop.cs"], _ => text, name => held.Contains(name, StringComparer.OrdinalIgnoreCase));
}
