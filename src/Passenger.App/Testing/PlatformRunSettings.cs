using System.Xml;
using System.Xml.Linq;
using Passenger.Workspace;

namespace Passenger.App.Testing;

/// <summary>Run settings as a Testing Platform test host is given them. Its command line's --settings is known only to
/// frameworks on the platform's bridge to VSTest's adapters, and a host of any other refuses it, so they go by the
/// variable the bridge reads where none is named, which the rest pass over; their environment variables, which reach a
/// test however it is run, go straight into the host's environment.</summary>
public static class PlatformRunSettings
{
    /// <summary>The run settings a bridge reads from a test host's environment, in place of a file another variable names;
    /// without them it says no test's file or line.</summary>
    private const string Variable = "TESTINGPLATFORM_EXPERIMENTAL_VSTEST_RUNSETTINGS";

    private const string FileVariable = "TESTINGPLATFORM_VSTESTBRIDGE_RUNSETTINGS_FILE";

    /// <summary>What a test host is started with: the run's environment, the variables of its project's run settings (none
    /// with null) where that sets none of their names, and the rest for a bridge with each framework's part (<see cref="TestFrameworks.Give"/>),
    /// each test asked to say where it is unless they say otherwise when a host is <paramref name="looking"/> for tests. A
    /// bridge's run settings the run's environment or the one a host inherits names, as written or in a file
    /// (<paramref name="read"/>, null where it can't be), stand in the place of the project's, the frameworks' parts alone added.</summary>
    public static IReadOnlyDictionary<string, string>? Given(XElement? settings, bool looking, IReadOnlyDictionary<string, string>? environment, Func<string, string?> inherited,
        Func<string, XElement?> read)
    {
        if (Named(Variable, environment, inherited) is { } written)
        {
            return Theirs(Parsed(written), environment);
        }
        if (Named(FileVariable, environment, inherited) is { } file)
        {
            return Theirs(read(file), environment);
        }
        Dictionary<string, string> given = Copied(environment);
        XElement root = settings is null ? new XElement("RunSettings") : new XElement(settings);
        if (root.Element("RunConfiguration") is not { } configuration)
        {
            root.Add(configuration = new XElement("RunConfiguration"));
        }
        if (configuration.Element("EnvironmentVariables") is { } variables)
        {
            foreach (XElement variable in variables.Elements())
            {
                given.TryAdd(variable.Name.LocalName, variable.Value);
            }
            // Left in, a bridge starts the tests in a process of its own to set them, out of a debugger's sight.
            variables.Remove();
        }
        if (looking && configuration.Element("CollectSourceInformation") is null)
        {
            configuration.Add(new XElement("CollectSourceInformation", true));
        }
        TestFrameworks.Give(root);
        given[Variable] = root.ToString(SaveOptions.DisableFormatting);
        return given;
    }

    /// <summary>The person's own run settings as a bridge is given them, in the variable it reads before the file's, with
    /// each framework's part where they say none (<see cref="TestFrameworks.Give"/>): the environment as it is where they can't be read or
    /// already say it.</summary>
    private static IReadOnlyDictionary<string, string>? Theirs(XElement? theirs, IReadOnlyDictionary<string, string>? environment)
    {
        if (theirs is not { Name.LocalName: "RunSettings" })
        {
            return environment;
        }
        XElement given = new(theirs);
        TestFrameworks.Give(given);
        if (XNode.DeepEquals(given, theirs))
        {
            return environment;
        }
        Dictionary<string, string> with = Copied(environment);
        with[Variable] = given.ToString(SaveOptions.DisableFormatting);
        return with;
    }

    private static Dictionary<string, string> Copied(IReadOnlyDictionary<string, string>? environment)
    {
        Dictionary<string, string> copied = new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach ((string name, string value) in environment ?? new Dictionary<string, string>())
        {
            copied[name] = value;
        }
        return copied;
    }

    private static XElement? Parsed(string written)
    {
        try
        {
            return XElement.Parse(written);
        }
        catch (XmlException)
        {
            return null;
        }
    }

    /// <summary>What the run's environment, else the one a host inherits, sets a variable to; null where neither sets it to anything.</summary>
    private static string? Named(string variable, IReadOnlyDictionary<string, string>? environment, Func<string, string?> inherited) =>
        (environment?.GetValueOrDefault(variable) ?? inherited(variable)) is { Length: > 0 } value ? value : null;
}
