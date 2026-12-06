namespace Passenger.Tests;

/// <summary>A configuration file's keys and a connection string's name are read one way, as .NET reads them, through
/// Passenger.Workspace's ConfigurationKeys. Read from the code as written, comments passed over.</summary>
[Collection(Beside.Name)]
[SameOnEverySystem]
public sealed class ConfigurationRulesTests
{
    /// <summary>No code of the App or of Passenger.Workspace but ConfigurationKeys.cs names the ConnectionStrings section in a
    /// string of its own, as a settings file's member or a key's or variable's start (a variable written for a name, an
    /// interpolation, is no read; EfTemplates.cs writes the person's code): one that does reads part of what .NET reads, so
    /// DB Deck, Migrations, the configuration warnings and Aspire's checks find different connection strings.</summary>
    [Fact]
    public void A_connection_strings_section_is_read_only_through_ConfigurationKeys()
    {
        List<string> found = DesignRulesTests.Named(@"(?<!\$)""ConnectionStrings(?:""|:""|__"")", ["src/Passenger.App/", "src/Passenger.Workspace/"],
            ["src/Passenger.Workspace/ConfigurationKeys.cs", "src/Passenger.App/Migrations/EfTemplates.cs"]);
        Assert.True(found.Count == 0, "A connection string is read by a rule of its own, so one place finds a connection string another passes over: read "
            + $"a configuration file's keys through ConfigurationKeys.Of or ConnectionStrings, a key's or variable's name through ConnectionStringOf:\n{string.Join('\n', found)}");
    }
}
