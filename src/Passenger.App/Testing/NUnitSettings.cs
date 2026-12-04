using System.Xml.Linq;

namespace Passenger.App.Testing;

/// <summary>NUnit's adapter's part of the run settings every test run Passenger starts is given, its <c>NUnit</c> element.
/// From adapter 6.4 its agent mode, on wherever a variable an AI coding agent sets is in the test host's environment,
/// leaves the words a passing test said out of its result and frames out of a failure's stack: Passenger turns it off, so
/// a run's results are the same whatever environment Passenger was started in.</summary>
public static class NUnitSettings
{
    /// <summary>Has NUnit's agent mode off, unless the settings choose a mode themselves.</summary>
    public static void Given(XElement settings)
    {
        if (settings.Element("NUnit") is not { } nunit)
        {
            settings.Add(nunit = new XElement("NUnit"));
        }
        if (nunit.Element("AgentMode") is null)
        {
            nunit.Add(new XElement("AgentMode", "Off"));
        }
    }
}
