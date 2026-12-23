using Passenger.App.Migrations;
using Passenger.Core;
using Passenger.Packages;

namespace Passenger.UnitTests.Migrations;

/// <summary>The version of another maker's provider offered beside an update of EF Core.</summary>
public sealed class EfProvidersTests
{
    private const string Provider = "Passenger.EntityFrameworkCore.Store";

    [Fact]
    public async Task A_provider_at_a_prerelease_is_offered_its_prerelease_that_supports_a_stable_ef_core_and_a_stable_one_none()
    {
        Feed feed = new(new() { ["9.0.0-preview.3"] = "[9.0.0, 9.1.0)", ["9.0.0-preview.2"] = "[9.0.0-rc.2, 9.0.0)", ["8.0.2"] = "[8.0.2, 9.0.0)" });
        CancellationToken cancel = TestContext.Current.CancellationToken;
        Assert.Equal("9.0.0-preview.3", (await EfProviders.OfferAsync(feed, new EfProvider(Provider, "9.0.0-preview.2", "[9.0.0-rc.2, 9.0.0)", false), "9.0.0", "9.0.0-rc.2", null, cancel)).Up);
        Assert.Null((await EfProviders.OfferAsync(feed, new EfProvider(Provider, "8.0.2", "[8.0.2, 9.0.0)", false), "9.0.0", "8.0.2", null, cancel)).Up);
    }

    /// <summary>A feed of the provider alone, each version with the range of EF Core it supports.</summary>
    private sealed class Feed(Dictionary<string, string> ranges) : IPackageFeed
    {
        public string Name => "stand-in";

        public Task<IReadOnlyList<PackageSummary>> SearchAsync(string query, bool prerelease, CancellationToken cancel) => Task.FromResult<IReadOnlyList<PackageSummary>>([]);

        public Task<IReadOnlyList<string>> VersionsAsync(string id, bool prerelease, CancellationToken cancel) => Task.FromResult<IReadOnlyList<string>>(id != Provider ? []
            : prerelease ? [.. ranges.Keys.OrderByDescending(v => v, VersionOrder.Instance)] : [.. ranges.Keys.Where(v => !VersionOrder.IsPrerelease(v))]);

        public Task<PackageDependencies?> DependenciesAsync(string id, string version, CancellationToken cancel) =>
            Task.FromResult<PackageDependencies?>(new PackageDependencies([new DependencyGroup(null, [("Microsoft.EntityFrameworkCore.Relational", ranges[version])])]));
    }
}
