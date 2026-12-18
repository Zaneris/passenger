using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>An app's settings files by their names alone: which files are settings, the environment each is of, those an app
/// reads in its environments, the base first, and those its code adds by the paths it writes.</summary>
public sealed class AppSettingsFilesTests
{
    /// <summary>An app's settings files are its appsettings.json and its environments', read base first.</summary>
    [Fact]
    public void An_apps_settings_files_are_named_and_read_as_the_app_reads_them() => Cases.All(
        (nameof(A_settings_file_is_appsettings_json_or_an_environments_and_names_its_environment),
            A_settings_file_is_appsettings_json_or_an_environments_and_names_its_environment),
        (nameof(An_app_reads_the_base_settings_then_each_environments), An_app_reads_the_base_settings_then_each_environments),
        (nameof(A_file_the_code_adds_by_the_path_it_writes_is_a_settings_file), A_file_the_code_adds_by_the_path_it_writes_is_a_settings_file));

    private void A_settings_file_is_appsettings_json_or_an_environments_and_names_its_environment() => Cases.Each<(string Path, bool Settings, string? Environment)>(
    [
        ("appsettings.json", true, null),
        ("/shop/appsettings.Development.json", true, "Development"),
        ("appsettings.Development.local.json", true, "Development.local"),
        ("appsettings-old.json", false, null),
        ("appsettings.json.bak", false, null),
        ("launchSettings.json", false, null),
    ], row => A_settings_file_is_appsettings_json_or_an_environments_and_names_its_environment(row.Path, row.Settings, row.Environment));

    private void A_settings_file_is_appsettings_json_or_an_environments_and_names_its_environment(string path, bool settings, string? environment)
    {
        Assert.Equal(settings, AppSettingsFiles.Is(path));
        Assert.Equal(environment, AppSettingsFiles.EnvironmentOf(path));
    }

    /// <summary>A file AddJsonFile names, under the project's folder, its name's filled-in parts standing for any; one whose
    /// folder the code fills in names none.</summary>
    private void A_file_the_code_adds_by_the_path_it_writes_is_a_settings_file()
    {
        string project = Path.GetFullPath(Path.Combine("shop", "Shop.csproj"));
        string folder = Path.GetDirectoryName(project)!;
        Assert.Null(AppSettingsFiles.Loaded(project, "*/data.json"));
        IReadOnlyList<string> loaded = [AppSettingsFiles.Loaded(project, "_configurations/logger.json")!, AppSettingsFiles.Loaded(project, "mail.*.json")!];
        Cases.Each<(string Path, bool Settings)>(
        [
            (Path.Combine(folder, "_configurations", "logger.json"), true),
            (Path.Combine(folder, "mail.Development.json"), true),
            (Path.Combine(folder, "appsettings.json"), true),
            (Path.Combine(folder, "logger.json"), false),
            (Path.Combine(folder, "mail.json"), false),
            (Path.Combine(folder, "data.json"), false),
        ], row => Assert.True(AppSettingsFiles.Is(row.Path, loaded) == row.Settings,
            $"{row.Path} is {(row.Settings ? "not " : "")}taken as a settings file where the code adds {string.Join(" and ", loaded)}"), row => row.Path);
    }

    private void An_app_reads_the_base_settings_then_each_environments()
    {
        Assert.Equal(["appsettings.json", "appsettings.Development.json", "appsettings.Staging.json"], AppSettingsFiles.Read(["Development", "Staging"]));
        Assert.Equal(["appsettings.json"], AppSettingsFiles.Read([]));
        Assert.Equal("appsettings.Production.json", AppSettingsFiles.Of("Production"));
    }
}
