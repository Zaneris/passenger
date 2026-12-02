using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>A macOS app bundle found from a path alone: a folder whose name ends in .app in any letter case, a program its
/// Contents/MacOS folder's, and anything under its Contents inside its seal; a built bundle's Info.plist and programs where
/// it keeps them, under Contents for a Mac app and at its top for an iOS one.</summary>
public class MacBundlesTests
{
    private static readonly string Applications = Path.Combine(Path.GetTempPath(), "Applications");

    [Fact]
    public void A_mac_app_bundle_is_found_from_a_path_alone() => Cases.All(
        ("A program in a bundles MacOS folder is that bundles and any other file is none", A_program_in_a_bundles_MacOS_folder_is_that_bundles_and_any_other_file_is_none),
        ("A path under a bundles Contents is held by it and one beside it is not", A_path_under_a_bundles_Contents_is_held_by_it_and_one_beside_it_is_not),
        ("A bundles programs are in its Contents MacOS folder", A_bundles_programs_are_in_its_Contents_MacOS_folder),
        ("A built bundle keeps its Info plist and programs under Contents for a Mac app and at its top for an iOS one",
            A_built_bundle_keeps_its_Info_plist_and_programs_under_Contents_for_a_Mac_app_and_at_its_top_for_an_iOS_one));

    private void A_program_in_a_bundles_MacOS_folder_is_that_bundles_and_any_other_file_is_none()
    {
        string bundle = Path.Combine(Applications, "Godot_mono.APP");
        Assert.True(MacBundles.Of(Path.Combine(bundle, "Contents", "MacOS", "Godot")) == bundle,
            $"A program inside {bundle} was found in no bundle, so its Resources beside it would be missed");
        Assert.Null(MacBundles.Of(Path.Combine(bundle, "Contents", "Resources", "Godot")));
        Assert.Null(MacBundles.Of(Path.Combine(Applications, "Tools", "Contents", "MacOS", "Godot")));
        Assert.Null(MacBundles.Of(Path.Combine(bundle, "Contents", "MacOS", "Helpers", "godot-helper")));
        Assert.Null(MacBundles.Of(null));
    }

    private void A_path_under_a_bundles_Contents_is_held_by_it_and_one_beside_it_is_not()
    {
        string bundle = Path.Combine(Applications, "Passenger.app");
        Assert.True(MacBundles.Holds(Path.Combine(bundle, "Contents", "MonoBundle", "roslyn")),
            "A folder inside the app was taken to be outside it, so a server writing its caches there would break the app's seal");
        Assert.True(MacBundles.Holds(Path.Combine(bundle, "Contents")));
        Assert.False(MacBundles.Holds(bundle));
        Assert.False(MacBundles.Holds(Path.Combine(Applications, "Passenger", "Contents", "roslyn")));
    }

    private void A_bundles_programs_are_in_its_Contents_MacOS_folder()
    {
        string bundle = Path.Combine(Applications, "Passenger.app");
        Assert.Equal(bundle, MacBundles.Of(Path.Combine(MacBundles.Programs(bundle), "Passenger")));
        Assert.True(MacBundles.Named(bundle + Path.DirectorySeparatorChar) && !MacBundles.Named(Path.Combine(Applications, "Passenger.apps")));
    }

    private void A_built_bundle_keeps_its_Info_plist_and_programs_under_Contents_for_a_Mac_app_and_at_its_top_for_an_iOS_one()
    {
        string root = Directory.CreateTempSubdirectory("passenger-unit-").FullName;
        try
        {
            string ios = Directory.CreateDirectory(Path.Combine(root, "Shop.iOS.app")).FullName;
            Assert.True(MacBundles.Info(ios) == Path.Combine(ios, "Info.plist") && MacBundles.Program(ios, "Shop.iOS") == Path.Combine(ios, "Shop.iOS"),
                $"An iOS app's bundle was read as a Mac app's ({MacBundles.Info(ios)}), so a simulator start looks for its Info.plist and program under a Contents folder it lacks");
            string mac = Path.Combine(root, "Shop.app");
            Directory.CreateDirectory(Path.Combine(mac, "Contents", "MacOS"));
            Assert.Equal(Path.Combine(mac, "Contents", "Info.plist"), MacBundles.Info(mac));
            Assert.Equal(Path.Combine(mac, "Contents", "MacOS", "Shop"), MacBundles.Program(mac, "Shop"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
