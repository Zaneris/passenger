using System.Text;
using Passenger.Core;
using Passenger.Packages;

namespace Passenger.UnitTests.Packages;

/// <summary>Which packages a restore resolved have no native library for a system, by its project.assets.json alone: said
/// only where it is sure, as a warning over a program that runs is worse than none; and the first newer version that has it.</summary>
public class NativeLibrariesTests
{
    private const string Nest = "Passenger.Nest";

    [Fact]
    public void A_package_with_no_native_library_for_a_system_is_found_only_where_that_is_sure() => Cases.All(
        ("one for a Mac's other processor lacks this one's, and has it for a program of that other", () =>
        {
            string assets = Assets((Nest, Native("osx-x64", "linux-x64", "win-x64"), null));
            Assert.Equal([Nest], Missing(assets, "osx-arm64"));
            Assert.Equal([Nest], Missing(assets, "win-arm64"));
            Assert.Empty(Missing(assets, "osx-x64"));
        }),
        ("one for two other systems lacks this one's, one for a single other system is that system's", () =>
        {
            Assert.Equal([Nest], Missing(Assets((Nest, Native("linux-x64", "win-x64"), null)), "osx-arm64"));
            Assert.Empty(Missing(Assets((Nest, Native("win-x64", "win-arm64", "win-x86"), null)), "osx-arm64"));
            Assert.Empty(Missing(Assets((Nest, Native("linux-x64", "linux-arm64"), null)), "osx-arm64"));
        }),
        ("a library for the system whatever the processor, or for one it falls back to, is there", () => Cases.Each(
        [
            ("osx", "osx-arm64"), ("unix", "linux-x64"), ("linux-x64", "linux-musl-x64"), ("linux-musl", "linux-musl-arm64"), ("any", "win-arm64"), ("win", "win-arm64"),
            ("osx.11.0-arm64", "osx-arm64"), ("ubuntu.22.04-x64", "linux-x64"), ("win10-arm64", "win-arm64"), ("alpine-x64", "linux-musl-x64"), ("linux-x64", "ubuntu.24.04-x64"),
        ],
        row => Assert.Empty(Missing(Assets((Nest, Native(row.Item1, "osx-x86", "linux-s390x", "win-x86"), null)), row.Item2)))),
        ("glibc's library is no Alpine's processor's, and musl's none of glibc's", () =>
        {
            Assert.Equal([Nest], Missing(Assets((Nest, Native("linux-musl-x64"), null)), "linux-x64"));
            Assert.Equal([Nest], Missing(Assets((Nest, Native("linux-x64"), null)), "linux-musl-arm64"));
        }),
        ("another package's library of the same name for the system stands for it", () => Assert.Empty(Missing(
            Assets((Nest, Native("osx-x64", "linux-x64"), null), ("Passenger.Nest.Mac", """ "runtimes/osx/native/libnest.1.dylib": { "assetType": "native", "rid": "osx" }, "runtimes/osx/native/libnest.dylib": { "assetType": "native", "rid": "osx" } """, null)), "osx-arm64"))),
        ("a package with an assembly of its own may do without, under a system's folder too", () =>
        {
            Assert.Empty(Missing(Assets((Nest, Native("osx-x64"), "lib/net8.0/Passenger.Nest.dll")), "osx-arm64"));
            Assert.Empty(Missing(Assets((Nest, Native("osx-x64") + """, "runtimes/unix/lib/net8.0/Passenger.Nest.dll": { "assetType": "runtime", "rid": "unix" } """, null)), "osx-arm64"));
        }),
        ("a package named for one processor is that one's", () => Assert.Empty(Missing(Assets(("Passenger.Nest.osx-x64", Native("osx-x64"), null)), "osx-arm64"))),
        ("an empty folder says that nothing is needed, or that the project takes none of it", () =>
        {
            Assert.Empty(Missing(Assets((Nest, Native("osx-x64") + """, "runtimes/osx-arm64/native/_._": { "assetType": "native", "rid": "osx-arm64" } """, null)), "osx-arm64"));
            Assert.Empty(Missing(Assets((Nest, """ "runtimes/osx-x64/native/_._": { "assetType": "native", "rid": "osx-x64" } """, null)), "osx-arm64"));
        }),
        ("a device's or a browser's program takes none of these", () => Assert.All(["browser-wasm", "ios-arm64", "android-arm64", ""], runtime =>
            Assert.Empty(Missing(Assets((Nest, Native("osx-x64", "linux-x64"), null)), runtime)))),
        ("what brings it in is named, and a file that is no assets file says nothing", () =>
        {
            MissingNative found = Assert.Single(Read(Assets((Nest, Native("osx-x64"), null), ("Passenger.Keeper", string.Empty, "lib/net8.0/Passenger.Keeper.dll"))).WithoutNative("osx-arm64"));
            Assert.True(found is { Framework: null, Version: "1.0.0", BroughtBy: ["Passenger.Keeper"] }, $"Found {found.Id} {found.Version} for {found.Framework}, brought in by [{string.Join(", ", found.BroughtBy)}]");
            Assert.Empty(Read("{ \"targets\": ").WithoutNative("osx-arm64"));
            Assert.Empty(Read("{ \"targets\": { \"net11.0\": { \"Passenger.Nest/1.0.0\": { \"type\": \"package\", \"runtimeTargets\": { \"runtimes/osx-x64/native/a.dylib\": 3 } } } } }").WithoutNative("osx-arm64"));
        }));

    [Fact]
    public async Task The_first_newer_version_with_the_library_is_named_by_the_feeds_lists_of_files_alone()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        Feed feed = new(new()
        {
            ["1.0.0"] = ["osx-x64"], ["1.1.0"] = ["osx-x64"], ["1.2.0-beta.1"] = ["osx-x64", "osx-arm64"], ["1.2.0"] = ["osx-x64", "osx-arm64"], ["1.3.0"] = ["osx-x64", "osx-arm64"], ["2.0.0"] = ["osx"],
        });
        Assert.Equal(new NativeVersion("1.2.0", Sure: true), await NativeVersion.AfterAsync(feed, Nest, "1.0.0", "osx-arm64", cancel));
        Assert.Equal(new NativeVersion("1.2.0", Sure: true), await NativeVersion.AfterAsync(feed, Nest, "1.1.0", "osx-arm64", cancel));
        // The newest has none for it, so none is named.
        Assert.Null(await NativeVersion.AfterAsync(feed, Nest, "1.0.0", "win-arm64", cancel));
        Assert.Null(await NativeVersion.AfterAsync(feed, Nest, "2.0.0", "linux-x64", cancel));
        // A feed that lists no files leaves the newest stable version, said as no more than that.
        Assert.Equal(new NativeVersion("1.1.0", Sure: false), await NativeVersion.AfterAsync(new Feed(new() { ["1.0.0"] = null, ["1.1.0"] = null, ["1.2.0-beta.1"] = null }), Nest, "1.0.0", "osx-arm64", cancel));
    }

    private static IEnumerable<string> Missing(string assets, string runtime) => Read(assets).WithoutNative(runtime).Select(m => m.Id);

    private static RestoredVersions Read(string assets) => RestoredVersions.Read(new MemoryStream(Encoding.UTF8.GetBytes(assets)));

    /// <summary>The runtimeTargets of a package with its library for these runtime identifiers.</summary>
    private static string Native(params string[] runtimes) =>
        string.Join(", ", runtimes.Select(r => $$""" "runtimes/{{r}}/native/{{(r.StartsWith("win", StringComparison.Ordinal) ? "nest.dll" : r.StartsWith("osx", StringComparison.Ordinal) ? "libnest.dylib" : "libnest.so")}}": { "assetType": "native", "rid": "{{r}}" } """));

    /// <summary>A project's assets file as a restore writes it: each package at 1.0.0 with its runtimeTargets and its own
    /// assembly, Passenger.Keeper depending on Passenger.Nest and the project naming the rest.</summary>
    private static string Assets(params (string Id, string Targets, string? Assembly)[] packages)
    {
        bool kept = packages.Any(p => p.Id == "Passenger.Keeper");
        string targets = string.Join(", ", packages.Select(p => $$"""
            "{{p.Id}}/1.0.0": { "type": "package",{{(p.Id == "Passenger.Keeper" ? """ "dependencies": { "Passenger.Nest": "1.0.0" },""" : string.Empty)}}
              "compile": { "{{p.Assembly ?? "lib/netstandard2.0/_._"}}": {} }, "runtime": { "{{p.Assembly ?? "lib/netstandard2.0/_._"}}": {} }, "runtimeTargets": { {{p.Targets}} } }
            """));
        string named = string.Join(", ", packages.Where(p => !kept || p.Id == "Passenger.Keeper").Select(p => $$"""
            "{{p.Id}}": { "target": "Package", "version": "[1.0.0, )" }
            """));
        return $$"""{ "version": 3, "targets": { "net11.0": { {{targets}} } }, "project": { "frameworks": { "net11.0": { "dependencies": { {{named}} } } } } }""";
    }

    /// <summary>A feed of one package, each version with the runtime identifiers it has a library for, or null where the feed
    /// says nothing of its files.</summary>
    private sealed class Feed(Dictionary<string, string[]?> versions) : IPackageFeed
    {
        public string Name => "stand-in";

        public Task<IReadOnlyList<PackageSummary>> SearchAsync(string query, bool prerelease, CancellationToken cancel) => Task.FromResult<IReadOnlyList<PackageSummary>>([]);

        public Task<IReadOnlyList<string>> VersionsAsync(string id, bool prerelease, CancellationToken cancel) =>
            Task.FromResult<IReadOnlyList<string>>([.. versions.Keys.Where(v => prerelease || !VersionOrder.IsPrerelease(v)).OrderByDescending(v => v, VersionOrder.Instance)]);

        public Task<IReadOnlyList<string>?> FilesAsync(string id, string version, CancellationToken cancel) =>
            Task.FromResult<IReadOnlyList<string>?>(versions[version] is { } runtimes ? [$"{id}.nuspec", .. runtimes.Select(r => $"runtimes/{r}/native/libnest.dylib")] : null);
    }
}
