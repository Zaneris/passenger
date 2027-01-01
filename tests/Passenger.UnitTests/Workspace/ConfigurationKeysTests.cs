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

    /// <summary>A .env file's variables are read as its loaders read them, each where its name stands, and a repository's
    /// example of one is none; a section set as an object is laid out in the settings file, under those there already.</summary>
    [Fact]
    public void A_env_files_variables_are_read_and_a_section_is_laid_out_in_settings() => Cases.All(
        ("a line gives a variable, exported or not, its value in quotes or up to a comment", () =>
        {
            const string Text = "# kept by hand\nexport SEED__NAME='amy b'\r\nEMPTY=\n  Port = 5 # tcp\nnothing\n1BAD=2\n";
            FileKey[] read = [.. DotEnvFiles.Of(Text)];
            Assert.Equal(["SEED__NAME=amy b", "EMPTY=", "Port=5"], read.Select(k => $"{k.Key}={k.Value}"));
            Assert.All(read, k => Assert.Equal(k.Key, Text[k.Start..k.End]));
        }),
        ("a quoted value ends at its closing quote, whatever follows it", () => Cases.Each<(string Written, string Read)>(
        [
            ("\"blue # green\"", "blue # green"), ("\"blue\" # kept", "blue"), ("'blue' # kept", "blue"), ("\"blue\" # \"green\"", "blue"),
            ("\"a\\\"b\\\\\" # kept", "a\"b\\"), ("'a\\' # kept", "a\\"), ("\"\" # kept", string.Empty), ("\"blue", "\"blue"), ("\"", "\""),
        ], row => Assert.Equal(row.Read, Assert.Single(DotEnvFiles.Of($"NAME={row.Written}\n")).Value))),
        // What docker compose config (v5.6.1) answers for each, $$ being its way to write one $.
        ("a value is read as Compose reads it, over several lines and with the escapes it knows", () => Cases.Each<(string Written, string Read)>(
        [
            ("\"a\\qb\"", "a\\qb"), ("\"a\\\\qb\"", "a\\qb"), ("\"a\\nb\\tc\\vd\"", "a\nb\tc\vd"), ("\"a\\$b\"", "a$b"), ("\"a\\x41\"", "a\\x41"), ("'a\\nb'", "a\\nb"), ("'a\\'b'", "a'b"),
            ("\"l1\n\nl3\" # kept", "l1\n\nl3"), ("'l1\r\nl2'", "l1\r\nl2"), ("\"a\nNAME=2\nb\"", "a\nNAME=2\nb"), ("a\\nb", "a\\nb"), ("a#b", "a#b"),
        ], row => Assert.Equal([row.Read, "last"], DotEnvFiles.Of($"NAME={row.Written}\nLAST=last\n").Select(k => k.Value)))),
        ("what masks a value knows each way a loader may read it, and each of its lines", () =>
        {
            string[] readings = [.. DotEnvFiles.Readings("KEY=\"begin\\qone\n  second line\n\"\n").Select(r => r.Value)];
            Assert.All((string[])["begin\\qone\n  second line\n", "begin\\qone", "beginqone", "second line"], known => Assert.Contains(known, readings));
        }),
        ("one a tool makes anew keeps what was filled in, and takes the tool's word for the rest", () => Cases.Each<(string There, string Made, string? Before, string Filled)>(
        [
            ("PW=\n", "PW=\n", null, "PW=\n"),
            ("# mine\nPW=\"a # b\" # kept\n", "# Parameter pw\nPW=\n", "PW=\n", "# mine\nPW=\"a # b\" # kept\n"),
            ("IMAGE=api:1\nPORT=80\n", "IMAGE=api:2\nPORT=90\n", "IMAGE=api:1\nPORT=70\n", "IMAGE=api:2\nPORT=80\n"),
            ("IMAGE=api:1\n", "IMAGE=api:2\n", null, "IMAGE=api:1\n"),
            ("PW=", "PW=\n\n# The key,\n# long\nKEY=k\nTAG=\n", null, "PW=\n# The key,\n# long\nKEY=k\nTAG=\n"),
            ("PW=\nOWN=1\n", "PW=given\n", null, "PW=given\nOWN=1\n"),
        ], row => Assert.Equal(row.Filled, DotEnvFiles.Filled(row.There, row.Made, row.Before)))),
        ("a file is one by its name", () => Cases.Each<(string Name, bool Is)>(
        [
            (".env", true), (".env.local", true), (".env.example", false), (".env.sample", false), (".environment", false), ("shop.env", false),
        ], row => Assert.Equal(row.Is, DotEnvFiles.Is(row.Name)))),
        ("a section given as an object is laid out where it goes", () => Cases.Each<(string Text, string Expected)>(
        [
            ("{\n}\n", "{\n  \"Seed\": {\n    \"Admin\": {\n      \"Name\": \"\"\n    }\n  }\n}\n"),
            ("{\n  \"seed\": {\n    \"Wait\": 1\n  }\n}\n", "{\n  \"seed\": {\n    \"Wait\": 1,\n    \"Admin\": {\n      \"Name\": \"\"\n    }\n  }\n}\n"),
            ("{\n  \"Seed\": {\n    \"Admin\": {}\n  }\n}\n", "{\n  \"Seed\": {\n    \"Admin\": {\n      \"Name\": \"\"\n    }\n  }\n}\n"),
        ], row => Assert.Equal(row.Expected, JsonText.SetKey(row.Text, ["Seed", "Admin"], new System.Text.Json.Nodes.JsonObject { ["Name"] = string.Empty }).Text))));
}
