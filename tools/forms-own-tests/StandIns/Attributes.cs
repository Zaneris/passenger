using System.Runtime.CompilerServices;
using Passenger.FormsOwnTests;
using Xunit.v3;

namespace Xunit
{
    /// <summary>In the place of Xunit.StaFact's, by its names.</summary>
    [XunitTestCaseDiscoverer(typeof(UiFactDiscoverer))]
    [AttributeUsage(AttributeTargets.Method)]
    public class WinFormsFactAttribute([CallerFilePath] string? file = null, [CallerLineNumber] int line = -1) : FactAttribute(file, line);

    [XunitTestCaseDiscoverer(typeof(UiTheoryDiscoverer))]
    [AttributeUsage(AttributeTargets.Method)]
    public class WinFormsTheoryAttribute([CallerFilePath] string? file = null, [CallerLineNumber] int line = -1) : TheoryAttribute(file, line);

    [XunitTestCaseDiscoverer(typeof(UiFactDiscoverer))]
    [AttributeUsage(AttributeTargets.Method)]
    public class StaFactAttribute([CallerFilePath] string? file = null, [CallerLineNumber] int line = -1) : FactAttribute(file, line);

    [XunitTestCaseDiscoverer(typeof(UiTheoryDiscoverer))]
    [AttributeUsage(AttributeTargets.Method)]
    public class StaTheoryAttribute([CallerFilePath] string? file = null, [CallerLineNumber] int line = -1) : TheoryAttribute(file, line);

    /// <summary>How often Microsoft's build tries one again: here each is run once.</summary>
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class | AttributeTargets.Assembly)]
    public sealed class UISettingsAttribute : Attribute
    {
        public int MaxAttempts { get; set; }
    }

    /// <summary>One that Microsoft's own build leaves out for an issue of theirs, as this does by its trait (Microsoft.DotNet.XUnitV3Extensions).</summary>
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class | AttributeTargets.Assembly, AllowMultiple = true)]
    public sealed class ActiveIssueAttribute(string issue) : Attribute, ITraitAttribute
    {
        public string Issue { get; } = issue;

        public IReadOnlyCollection<KeyValuePair<string, string>> GetTraits() => [new(Microsoft.DotNet.XUnitExtensions.XunitConstants.Category, Microsoft.DotNet.XUnitExtensions.XunitConstants.Failing)];
    }
}

namespace Microsoft.DotNet.XUnitExtensions
{
    /// <summary>The trait that leaves a test out, by Microsoft.DotNet.XUnitV3Extensions' names.</summary>
    internal static class XunitConstants
    {
        public const string Category = "category", Failing = "failing", IgnoreForCI = "ignoreforci";
    }
}
