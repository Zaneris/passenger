using Passenger.Packages;

namespace Passenger.UnitTests.Packages;

public class BroughtVulnerabilitiesTests
{
    private const string Lib = "/src/Lib/Lib.csproj";
    private const string Api = "/src/Api/Api.csproj";

    [Fact]
    public void A_referenced_package_is_named_for_the_vulnerable_one_it_brings_in_and_a_project_reference_is_not() => Cases.All(
        ("the package a project references is named, and the project that also reaches it is not", () =>
        {
            IReadOnlyDictionary<string, IReadOnlyList<BroughtVulnerability>> found = Attribute(
                transitive: One("System.Text.Json", Lib, new TransitiveUse(null, "8.0.0", ["Microsoft.Extensions.Configuration.Json", "Lib"])),
                packages: ["Microsoft.Extensions.Configuration.Json", "Passenger.Safe"],
                offered: Versions("System.Text.Json", "8.0.0", "8.0.4"),
                read: ["System.Text.Json"]);
            BroughtVulnerability finding = Assert.Single(Assert.Single(found).Value);
            Assert.Equal("Microsoft.Extensions.Configuration.Json", Assert.Single(found).Key);
            Assert.True(finding is { Dependency: "System.Text.Json", Version: "8.0.0", Fixed: "8.0.4", VersionsRead: true }, $"{finding}");
            TransitiveFix fix = Assert.Single(finding.ByProject).Value;
            Assert.Equal((Lib, "System.Text.Json", "8.0.4"), (Assert.Single(finding.ByProject).Key, fix.Id, fix.Version));
        }),
        ("one dependency at one version and fix, brought in for two projects, is one finding with a fix for each", () =>
        {
            Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>> transitive = new(StringComparer.OrdinalIgnoreCase)
            {
                ["Passenger.Shared"] = new(PathNames())
                {
                    [Lib] = [new TransitiveUse(null, "1.0.0", ["Passenger.Left"])],
                    [Api] = [new TransitiveUse(null, "1.0.0", ["Passenger.Left"])],
                },
            };
            BroughtVulnerability finding = Assert.Single(Assert.Single(Attribute(transitive, ["Passenger.Left"], Versions("Passenger.Shared", "1.0.0", "1.0.1"), ["Passenger.Shared"])).Value);
            Assert.Equal([Api, Lib], finding.ByProject.Keys.Order(StringComparer.Ordinal));
            Assert.Equal("1.0.1", finding.Fixed);
        }),
        ("two packages that bring in the same dependency are each marked, and a safe reference is not", () =>
        {
            IReadOnlyDictionary<string, IReadOnlyList<BroughtVulnerability>> found = Attribute(
                One("Passenger.Shared", Lib, new TransitiveUse(null, "1.0.0", ["Passenger.Left", "Passenger.Right"])),
                ["Passenger.Left", "Passenger.Right", "Passenger.Safe"],
                Versions("Passenger.Shared", "1.0.0", "1.0.1"),
                ["Passenger.Shared"]);
            Assert.Equal(["Passenger.Left", "Passenger.Right"], found.Keys.Order(StringComparer.OrdinalIgnoreCase));
            Assert.All(found.Values, findings => Assert.Equal(("Passenger.Shared", "1.0.1"), (Assert.Single(findings).Dependency, Assert.Single(findings).Fixed)));
        }),
        ("a different version stays its own finding, and the project fixes both with one reference", () =>
        {
            Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>> transitive = new(StringComparer.OrdinalIgnoreCase)
            {
                ["Passenger.Shared"] = new(PathNames())
                {
                    [Lib] = [new TransitiveUse("net10.0", "1.0.0", ["Passenger.Left"]), new TransitiveUse("net11.0", "1.2.0", ["Passenger.Left"])],
                    [Api] = [new TransitiveUse(null, "1.0.0", ["Passenger.Left"])],
                },
            };
            IReadOnlyList<BroughtVulnerability> findings = Assert.Single(Attribute(transitive, ["Passenger.Left"], Versions("Passenger.Shared", "1.0.0", "1.0.1", "1.2.0", "1.2.1"), ["Passenger.Shared"],
                Frameworks(Lib, "net10.0", "net11.0"), Advise("Passenger.Shared", "[1.0.0, 1.0.1)", "Passenger.Shared", "[1.2.0, 1.2.1)"))).Value;
            Assert.Equal([("1.0.0", "1.0.1"), ("1.2.0", "1.2.1")], findings.Select(f => (f.Version, f.Fixed)));
            TransitiveFix fix = findings[0].ByProject[Lib];
            Assert.True(fix is { Version: "1.2.1", Frameworks.Count: 0 } && ReferenceEquals(fix, findings[1].ByProject[Lib]),
                $"Lib, which gets 1.0.0 and 1.2.0, fixes them with {fix.Version}{fix.Where} and {findings[1].ByProject[Lib].Version}{findings[1].ByProject[Lib].Where}, not 1.2.1 once for the whole project");
            Assert.Equal("1.0.1", findings[0].ByProject[Api].Version);
            Assert.Equal([Lib], findings[1].ByProject.Keys);
        }),
        ("a framework that already references the dependency is not attributed, and one that does not keeps its fix", () =>
        {
            Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>> transitive = new(StringComparer.OrdinalIgnoreCase)
            {
                ["Passenger.Vulnerable"] = new(PathNames())
                {
                    [Lib] = [new TransitiveUse("net10.0", "1.0.0", ["Passenger.Charts"]), new TransitiveUse("net11.0", "1.0.0", ["Passenger.Charts"])],
                },
            };
            Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> installed = Installed(["Passenger.Charts"]);
            installed["Passenger.Vulnerable"] = new() { [Lib] = [new InstalledVersion("net11.0", "1.1.0")] };
            BroughtVulnerability finding = Assert.Single(Assert.Single(BroughtVulnerabilities.Of(transitive, installed, Frameworks(Lib, "net10.0", "net11.0"),
                Advise("Passenger.Vulnerable", "[1.0.0, 1.0.1)"), Versions("Passenger.Vulnerable", "1.0.0", "1.0.1", "1.1.0"))).Value);
            Assert.Equal(("1.0.0", "1.0.1"), (finding.Version, finding.Fixed));
            Assert.Equal(["net10.0"], finding.ByProject[Lib].Frameworks);
        }),
        ("no offered version that resolves the advisory leaves the finding with no fix, and unread versions do not claim that", () =>
        {
            BroughtVulnerability unread = Assert.Single(Assert.Single(Attribute(One("Passenger.Doomed", Lib, new TransitiveUse(null, "1.0.0", ["Passenger.DoomedParent"])),
                ["Passenger.DoomedParent"], new Dictionary<string, OfferedVersions>(), [])).Value);
            Assert.True(unread is { Fixed: null, VersionsRead: false } && unread.ByProject.Count == 0, $"{unread}");
            BroughtVulnerability doomed = Assert.Single(Assert.Single(Attribute(One("Passenger.Doomed", Lib, new TransitiveUse(null, "1.0.0", ["Passenger.DoomedParent"])),
                ["Passenger.DoomedParent"], Versions("Passenger.Doomed", "1.0.0"), ["Passenger.Doomed"], frameworks: null, Advise("Passenger.Doomed", "[0.0.0, 2.0.0)"))).Value);
            Assert.True(doomed is { Fixed: null, VersionsRead: true } && doomed.ByProject.Count == 0, $"{doomed}");
        }));

    /// <summary>What the packages named bring in, each referenced by Lib, among the versions offered of those read.</summary>
    private static IReadOnlyDictionary<string, IReadOnlyList<BroughtVulnerability>> Attribute(
        Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>> transitive,
        string[] packages, IReadOnlyDictionary<string, OfferedVersions> offered, string[] read,
        Dictionary<string, IReadOnlyList<string>>? frameworks = null, VulnerabilityData? known = null) =>
        BroughtVulnerabilities.Of(transitive, Installed(packages), frameworks ?? new Dictionary<string, IReadOnlyList<string>>(PathNames()),
            known ?? Advise("System.Text.Json", "[8.0.0, 8.0.4)", "Passenger.Shared", "[1.0.0, 1.0.1)", "Passenger.Doomed", "[0.0.0, 2.0.0)", "Passenger.Vulnerable", "[1.0.0, 1.0.1)"),
            offered.Where(o => read.Contains(o.Key, StringComparer.OrdinalIgnoreCase)).ToDictionary(o => o.Key, o => o.Value, StringComparer.OrdinalIgnoreCase));

    private static Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>> One(string dependency, string project, TransitiveUse use) =>
        new(StringComparer.OrdinalIgnoreCase) { [dependency] = new(PathNames()) { [project] = [use] } };

    private static Dictionary<string, OfferedVersions> Versions(string id, params string[] versions) =>
        new(StringComparer.OrdinalIgnoreCase) { [id] = new OfferedVersions(versions, Prereleases: false) };

    private static Dictionary<string, IReadOnlyList<string>> Frameworks(string project, params string[] frameworks) =>
        new(PathNames()) { [project] = frameworks };

    private static Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> Installed(params string[] packages)
    {
        Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> installed = new(StringComparer.OrdinalIgnoreCase);
        foreach (string package in packages)
        {
            installed[package] = new() { [Lib] = [new InstalledVersion(null, "1.0.0")] };
        }
        return installed;
    }

    private static VulnerabilityData Advise(params string[] idThenRange)
    {
        Dictionary<string, IReadOnlyList<Advisory>> byPackage = new(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < idThenRange.Length; i += 2)
        {
            Advisory advisory = new(AdvisorySeverity.Moderate, "https://github.com/advisories/GHSA-pass", idThenRange[i + 1]);
            byPackage[idThenRange[i]] = byPackage.TryGetValue(idThenRange[i], out IReadOnlyList<Advisory>? known) ? [.. known, advisory] : [advisory];
        }
        return new VulnerabilityData(byPackage, []);
    }

    private static StringComparer PathNames() => Passenger.Core.PathNames.Comparer;
}
