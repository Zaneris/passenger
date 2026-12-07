using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>A JSON configuration file's keys and connection strings, read as .NET's configuration reads them.</summary>
public sealed class ConfigurationKeysTests
{
    /// <summary>A connection string is read nested under ConnectionStrings or named whole at the root as user secrets keep
    /// it, its string's escapes read, a null, another section and a file that is no JSON giving none, and named by a variable
    /// with either separator; an array's items are keys by their index.</summary>
    [Fact]
    public void A_files_connection_strings_are_read_nested_or_named_whole_as_configuration_reads_them() => Cases.All(
        ("a connection string is read nested or named whole, and nothing else is one", () => Cases.Each<(string Text, string Expected)>(
        [
            ("{\"ConnectionStrings\":{\"Shop\":\"Data Source=shop.db\",\"Orders\":\"Host=db\"}}", "Shop=Data Source=shop.db|Orders=Host=db"),
            ("{\"ConnectionStrings:Shop\":\"Host=db;Password=a\\\"b\\\\c\"}", "Shop=Host=db;Password=a\"b\\c"),
            ("{\n  // kept by hand\n  \"Logging\": {\"Level\": \"Debug\"},\n  \"connectionStrings\": {\"A\": \"x\", \"B\": null,},\n}", "A=x"),
            ("{\"ConnectionStrings\": ", string.Empty),
        ], row => Assert.Equal(row.Expected, string.Join('|', ConfigurationKeys.ConnectionStrings(row.Text).Select(c => $"{c.Name}={c.Value}"))))),
        ("an arrays items are keys by their index", () =>
            Assert.Equal(["Hosts:0=a", "Hosts:1=2"], ConfigurationKeys.Of("{\"Hosts\":[\"a\",2]}").Select(k => $"{k.Key}={k.Value}"))),
        ("a key or variable names a connection string under its section alone, either separator, its letter case aside", () => Cases.Each<(string Key, string? Name)>(
        [
            ("ConnectionStrings__Shop", "Shop"),
            ("connectionstrings:Shop", "Shop"),
            ("ConnectionStrings__", null),
            ("ConnectionStringsShop", null),
            ("Logging__LogLevel__Default", null),
        ], row => Assert.Equal(row.Name, ConfigurationKeys.ConnectionStringOf(row.Key)))));
}
