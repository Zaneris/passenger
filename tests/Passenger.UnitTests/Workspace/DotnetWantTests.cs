using System.Buffers.Binary;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>What .NET the banner says the machine or the folder lacks, worst first: no dotnet, a runtime alone, for a
/// translated Passenger an SDK of its processor, global.json's SDK, an SDK older than a project's framework; and, lacking
/// nothing, an SDK found where no PATH names it.</summary>
public class DotnetWantTests
{
    private static readonly string Root = OperatingSystem.IsWindows() ? @"C:\dotnet" : "/usr/local/share/dotnet";

    private static DotnetMachine Machine(DotnetPlace place, params string[] sdks) =>
        new(new DotnetFound(Path.Combine(Root, "dotnet"), place), new DotnetInstallation(Root, sdks, ["10.0.14"]));

    private static readonly (string, IReadOnlyList<string>)[] TenOnly = [("App", ["net10.0"])];

    [Fact]
    public void A_folder_wants_the_SDK_its_projects_need_and_lacks_nothing_it_has() => Cases.All(
        ("no dotnet lacks an SDK and refuses what needs one", No_dotnet_lacks_an_SDK_and_refuses_what_needs_one),
        ("nothing read yet lacks nothing", Nothing_read_yet_lacks_nothing),
        ("a runtime alone lacks an SDK and names its folder", A_runtime_alone_lacks_an_SDK_and_names_its_folder),
        ("a project targeting a newer dotnet than the folders SDK names that dotnet without refusing its build", A_project_targeting_a_newer_dotnet_than_the_folders_SDK_names_that_dotnet_without_refusing_its_build),
        ("frameworks the SDK builds and those not of dotnet lack nothing", Frameworks_the_SDK_builds_and_those_not_of_dotnet_lack_nothing),
        ("projects evaluated anew move the want only where they target a newer dotnet or are the project it names", Projects_evaluated_anew_move_the_want_only_where_they_target_a_newer_dotnet_or_are_the_project_it_names));

    private void No_dotnet_lacks_an_SDK_and_refuses_what_needs_one()
    {
        DotnetWant want = DotnetWant.Of(new DotnetMachine(null, null), null, null, TenOnly);
        Assert.Equal((DotnetLack.NoDotnet, true), (want.Lack, want.NoSdkAtAll));
    }

    private void Nothing_read_yet_lacks_nothing()
    {
        Assert.Equal(DotnetLack.None, DotnetWant.Of(null, null, null, TenOnly).Lack);
    }

    private void A_runtime_alone_lacks_an_SDK_and_names_its_folder()
    {
        DotnetWant want = DotnetWant.Of(Machine(DotnetPlace.Path), null, null, TenOnly);
        Assert.Equal((DotnetLack.RuntimeOnly, Root), (want.Lack, want.Root));
    }

    [Fact]
    public void A_global_json_decides_the_SDK_a_folder_wants() => Cases.All(
        ("the SDK global json asks for is the one missing", The_SDK_global_json_asks_for_is_the_one_missing),
        ("an SDK global json chose that does not build a project names it and the installed SDKs that do", An_SDK_global_json_chose_that_does_not_build_a_project_names_it_and_the_installed_SDKs_that_do),
        ("a global json says whether it allows prereleases", A_global_json_says_whether_it_allows_prereleases),
        ("dotnets words name the places a global jsons paths name and the runtime an SDK found there lacks", Dotnets_words_name_the_places_a_global_jsons_paths_name_and_the_runtime_an_SDK_found_there_lacks));

    private void The_SDK_global_json_asks_for_is_the_one_missing()
    {
        MissingSdk missing = MissingSdk.From("A compatible .NET SDK was not found.\n\nRequested SDK version: 9.0.100\nglobal.json file: /work/global.json\n");
        DotnetWant want = DotnetWant.Of(Machine(DotnetPlace.Path, "10.0.403"), missing, null, TenOnly);
        Assert.Equal((DotnetLack.GlobalJsonSdk, "9.0.100", (string?)"/work/global.json", true), (want.Lack, want.Missing?.Asked, want.GlobalJson, want.NoSdkAtAll));
    }

    private void Dotnets_words_name_the_places_a_global_jsons_paths_name_and_the_runtime_an_SDK_found_there_lacks()
    {
        MissingSdk unfound = MissingSdk.From("A compatible .NET SDK was not found.\n\nRequested SDK version: 12.0.100\nglobal.json file: /work/global.json\n"
            + "  Search paths:\n    ./local\n    $host$\n\nInstalled SDKs:\n\nInstall the [12.0.100] .NET SDK or update [/work/global.json] to match an installed SDK.\n");
        Assert.Equal(("12.0.100", (string?)"/work/global.json", "./local, $host$", (string?)null), (unfound.Asked, unfound.GlobalJson, string.Join(", ", unfound.SearchPaths), unfound.CannotRunIn));

        MissingSdk unrunnable = MissingSdk.From("You must install or update .NET to run this application.\n\nApp: /work/local/sdk/10.0.405/dotnet.dll\nArchitecture: arm64\n"
            + "Framework: 'Microsoft.NETCore.App', version '10.0.16' (arm64)\n.NET location: /work/local/\n\nNo frameworks were found.\n");
        Assert.Equal(((string?)null, (string?)"/work/local", (string?)"Microsoft.NETCore.App 10.0.16", 0), (unrunnable.Asked, unrunnable.CannotRunIn, unrunnable.RuntimeLacked, unrunnable.SearchPaths.Count));
        Assert.Equal(DotnetLack.NoSdk, DotnetWant.Of(Machine(DotnetPlace.Path, "10.0.403"), unrunnable, null, TenOnly).Lack);
    }

    private void A_project_targeting_a_newer_dotnet_than_the_folders_SDK_names_that_dotnet_without_refusing_its_build()
    {
        DotnetWant want = DotnetWant.Of(Machine(DotnetPlace.Path, "10.0.403"), null, "10.0.403", [("Lib", ["net8.0"]), ("App", ["net10.0", "net11.0-windows"])]);
        Assert.Equal((DotnetLack.OlderThanProject, ("App", "11.0"), false), (want.Lack, want.Newer, want.NoSdkAtAll));
    }

    private void An_SDK_global_json_chose_that_does_not_build_a_project_names_it_and_the_installed_SDKs_that_do()
    {
        GlobalJsonSdk asked = new("/work/global.json", "8.0.100", "major", 2);
        DotnetWant want = DotnetWant.Of(Machine(DotnetPlace.Path, "11.0.100-rc.3.26522.148", "11.0.100-rc.2.26504.105", "10.0.403", "10.0.113", "9.0.319"), null, "9.0.319",
            TenOnly, asked);
        Assert.Equal((DotnetLack.OlderThanProject, asked, (string?)"/work/global.json"), (want.Lack, want.ChosenBy, want.GlobalJson));
        Assert.Equal(["11.0.100-rc.3.26522.148", "10.0.403"], want.Builders);
    }

    private void A_global_json_says_whether_it_allows_prereleases()
    {
        GlobalJsonSdk? read = GlobalJsonSdk.Of("/work/global.json", """{ "sdk": { "version": "10.0.500", "rollForward": "latestMajor", "allowPrerelease": true } }""");
        Assert.True(read?.AllowPrerelease, "global.json's allowPrerelease was not read");
        Assert.False(GlobalJsonSdk.Of("/work/global.json", """{ "sdk": { "allowPrerelease": false } }""")?.AllowPrerelease);
        Assert.Null(GlobalJsonSdk.Of("/work/global.json", """{ "sdk": { "version": "10.0.500" } }""")?.AllowPrerelease);
        Assert.Null(GlobalJsonSdk.Of("/work/global.json", """{ "sdk": { "allowPrerelease": "yes" } }""")?.AllowPrerelease);
    }

    /// <summary>The window asks the want again only where a batch of evaluations may move it (#3397): asked as every batch
    /// lands, it read every project of a large solution's again each time.</summary>
    private void Projects_evaluated_anew_move_the_want_only_where_they_target_a_newer_dotnet_or_are_the_project_it_names()
    {
        DotnetWant built = DotnetWant.Of(Machine(DotnetPlace.Path, "10.0.403"), null, "10.0.403", TenOnly);
        DotnetWant older = DotnetWant.Of(Machine(DotnetPlace.Path, "10.0.403"), null, "10.0.403", [("App", ["net11.0"])]);
        DotnetWant none = DotnetWant.Of(Machine(DotnetPlace.Path), null, null, [("App", ["net11.0"])]);
        Assert.Equal((false, true, true, false, false),
            (built.MovedBy([("Lib", ["net8.0", "net10.0"])]), built.MovedBy([("Lib", ["net11.0"])]), older.MovedBy([("App", ["net10.0"])]),
                older.MovedBy([("Lib", ["net10.0"])]), none.MovedBy([("App", ["net12.0"])])));
    }

    private void Frameworks_the_SDK_builds_and_those_not_of_dotnet_lack_nothing()
    {
        DotnetWant want = DotnetWant.Of(Machine(DotnetPlace.Path, "11.0.100-rc.3.26522.148", "10.0.403"), null, "11.0.100-rc.3.26522.148",
            [("Old", ["net48", "netstandard2.0"]), ("App", ["net11.0", "net10.0-android"])]);
        Assert.Equal((DotnetLack.None, (string?)"11.0.100-rc.3.26522.148"), (want.Lack, want.Sdk));
    }

    [Fact]
    public void A_translated_Passenger_wants_an_SDK_of_its_own_processor() => Cases.All(
        ("a translated Passenger whose x64 installation holds a runtime alone beside the systems own SDK lacks an SDK of its processor", A_translated_Passenger_whose_x64_installation_holds_a_runtime_alone_beside_the_systems_own_SDK_lacks_an_SDK_of_its_processor),
        ("a translated Passenger with no SDK at all lacks an SDK of its processor", A_translated_Passenger_with_no_SDK_at_all_lacks_an_SDK_of_its_processor));

    /// <summary>An x64 Passenger the system translates (Windows' emulation on an Arm64 PC, Rosetta on a Mac) finds the x64
    /// installation beside the system's own first; holding a runtime alone, where the system's own holds an SDK, what lacks
    /// is an SDK of this Passenger's processor, never the SDK the system's runtime-only installation would want installed.</summary>
    private void A_translated_Passenger_whose_x64_installation_holds_a_runtime_alone_beside_the_systems_own_SDK_lacks_an_SDK_of_its_processor()
    {
        string root = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-unit-").FullName);
        try
        {
            DotnetFound x64 = Installation(Path.Join(root, "x64"), 0x01000007);
            DotnetFound systems = Installation(Path.Join(root, "arm64"), 0x0100000C, "11.0.100");
            DotnetMachine Translated(bool translated) => DotnetMachine.Of(x64, translated, () => [x64, systems], DotnetInstallation.Read);

            DotnetWant want = DotnetWant.Of(Translated(true), null, null, TenOnly);
            Assert.Equal((DotnetLack.OtherProcessor, true, (string?)systems.Root, (string?)"11.0.100"),
                (want.Lack, want.NoSdkAtAll, want.SystemsOwn, want.Sdk));
            DotnetWant untranslated = DotnetWant.Of(Translated(false), null, null, TenOnly);
            Assert.Equal((DotnetLack.RuntimeOnly, (string?)x64.Root), (untranslated.Lack, untranslated.Root));

            // The x64 SDK installed beside it is what a translated Passenger loads: nothing lacks.
            Sdk(x64.Root, "11.0.100");
            Assert.Equal(DotnetLack.None, DotnetWant.Of(Translated(true), null, null, TenOnly).Lack);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>An x64 Passenger the system translates with no .NET SDK at all, no .NET or a runtime alone, lacks an SDK of
    /// its processor as it does beside the system's own SDK. Not translated, the same machine lacks an SDK.</summary>
    private void A_translated_Passenger_with_no_SDK_at_all_lacks_an_SDK_of_its_processor()
    {
        DotnetWant none = DotnetWant.Of(new DotnetMachine(null, null) { Translated = true }, null, null, TenOnly);
        Assert.Equal((DotnetLack.OtherProcessor, true, (string?)null, (string?)null), (none.Lack, none.NoSdkAtAll, none.Root, none.SystemsOwn));
        DotnetWant runtime = DotnetWant.Of(Machine(DotnetPlace.Path) with { Translated = true }, null, null, TenOnly);
        Assert.Equal((DotnetLack.OtherProcessor, true, (string?)Root, (string?)null), (runtime.Lack, runtime.NoSdkAtAll, runtime.Root, runtime.SystemsOwn));

        Assert.Equal(DotnetLack.NoDotnet, DotnetWant.Of(new DotnetMachine(null, null), null, null, TenOnly).Lack);
        Assert.Equal(DotnetLack.RuntimeOnly, DotnetWant.Of(Machine(DotnetPlace.Path), null, null, TenOnly).Lack);
    }

    /// <summary>An installation in <paramref name="folder"/> whose dotnet is a Mach-O program of <paramref name="cpu"/>,
    /// holding the runtime 11.0.0 and these SDKs.</summary>
    private static DotnetFound Installation(string folder, int cpu, params string[] sdks)
    {
        byte[] program = new byte[64];
        BinaryPrimitives.WriteUInt32LittleEndian(program, 0xFEEDFACF);
        BinaryPrimitives.WriteInt32LittleEndian(program.AsSpan(4), cpu);
        Directory.CreateDirectory(Path.Join(folder, "shared", "Microsoft.NETCore.App", "11.0.0"));
        File.WriteAllBytes(Path.Join(folder, Dotnet.HostName), program);
        foreach (string sdk in sdks)
        {
            Sdk(folder, sdk);
        }
        return new DotnetFound(Path.Join(folder, Dotnet.HostName), DotnetPlace.Path);
    }

    private static void Sdk(string folder, string version)
    {
        string sdk = Directory.CreateDirectory(Path.Join(folder, "sdk", version)).FullName;
        File.WriteAllText(Path.Join(sdk, "dotnet.dll"), "cli\n");
        File.WriteAllText(Path.Join(sdk, "dotnet.runtimeconfig.json"), """{ "runtimeOptions": { "framework": { "name": "Microsoft.NETCore.App", "version": "11.0.0" } } }""");
    }
}
