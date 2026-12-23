using System.Text.Json;
using System.Xml.Linq;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Testing;

/// <summary>How a framework runs a project's explicit tests, its explicit option (<see cref="TestFramework.ExplicitOption"/>,
/// xUnit v3's): off, its default, runs one only where every test asked of the project is; on runs them beside the rest; only
/// runs them alone, the rest never.</summary>
public enum ExplicitTests
{
    Off,
    On,
    Only,
}

/// <summary>A framework's explicit option as it reads the person's configuration of it: a Testing Platform configuration's
/// text as the platform reads it, with comments and its names in any case, run settings' section of the framework as its
/// VSTest adapter reads it, and a value as an option's name, in any case.</summary>
public static class ExplicitOptions
{
    /// <summary>The option a Testing Platform configuration's text gives, its framework's section's member or the path written
    /// whole; off for text that does not read, or a framework with no such option.</summary>
    public static ExplicitTests FromConfiguration(string text, TestFramework framework)
    {
        if (framework is not { Section: { } section, ExplicitOption: { } option })
        {
            return ExplicitTests.Off;
        }
        try
        {
            using JsonDocument read = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return Read(JsonMembers.Scalar(JsonMembers.Object(read.RootElement, section, anyCase: true), option, anyCase: true)
                ?? JsonMembers.Scalar(read.RootElement, $"{section}:{option}", anyCase: true));
        }
        catch (JsonException)
        {
            return ExplicitTests.Off;
        }
    }

    /// <summary>The option run settings give in their framework's section; off for a framework with no such option.</summary>
    public static ExplicitTests FromRunSettings(XElement settings, TestFramework framework) =>
        framework is { Section: { } section, ExplicitOption: { } option } ? Read(settings.Element(section)?.Element(option)?.Value) : ExplicitTests.Off;

    /// <summary>An option's name, or its number, in any case; off for any other.</summary>
    public static ExplicitTests Read(string? said) =>
        Enum.TryParse(said, ignoreCase: true, out ExplicitTests option) && Enum.IsDefined(option) ? option : ExplicitTests.Off;
}
