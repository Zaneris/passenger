using System.Text.Json;
using System.Xml.Linq;
using Passenger.Core;

namespace Passenger.App.Testing;

/// <summary>How xUnit v3 runs a project's explicit tests, its explicit option: off, its default, runs one only where every
/// test asked of the project is; on runs them beside the rest; only runs them alone, the rest never.</summary>
public enum ExplicitTests
{
    Off,
    On,
    Only,
}

/// <summary>xUnit v3's explicit option as xUnit reads the person's configuration of it: a Testing Platform configuration's
/// text as the platform reads it, with comments and its names in any case, run settings' xUnit section as VSTest's adapter
/// reads it, and a value as xUnit takes an option's name, in any case.</summary>
public static class XunitExplicit
{
    /// <summary>The option a Testing Platform configuration's text gives, its section's member or the path written whole;
    /// off for text that does not read.</summary>
    public static ExplicitTests FromConfiguration(string text)
    {
        try
        {
            using JsonDocument read = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return Read(JsonMembers.Scalar(JsonMembers.Object(read.RootElement, "xUnit", anyCase: true), "explicit", anyCase: true)
                ?? JsonMembers.Scalar(read.RootElement, "xUnit:explicit", anyCase: true));
        }
        catch (JsonException)
        {
            return ExplicitTests.Off;
        }
    }

    /// <summary>The option run settings give, their xUnit section's Explicit.</summary>
    public static ExplicitTests FromRunSettings(XElement settings) => Read(settings.Element("xUnit")?.Element("Explicit")?.Value);

    /// <summary>An option's name, or its number, in any case; off for any other.</summary>
    public static ExplicitTests Read(string? said) =>
        Enum.TryParse(said, ignoreCase: true, out ExplicitTests option) && Enum.IsDefined(option) ? option : ExplicitTests.Off;
}
