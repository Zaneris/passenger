using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Godot;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>Publish of a Godot project of GDScript alone, as a person exports it: the Export dialog lists its preset
/// for this system; with the archive <see cref="TemplatesVariable"/> names, Install Templates… installs those the
/// preset takes from it, through the dialog, into a Godot user folder of the test's own (deleted after), and Export
/// writes the game where the preset says, Godot's output in the Run window; a C# game's export publishes its .NET
/// project for the preset's runtimes, their packs from a feed of the test's own, never nuget.org, and one Godot would
/// carry none of the C# of is refused first. Godot runs headless; without a Godot 4's .NET build, or without the archive,
/// each step skips saying why. Godot runs, so alone.</summary>
[Collection(Alone.Name)]
[AboutMacOS]
public sealed class GodotExportTests
{
    /// <summary>The variable naming a .tpz of Godot's export templates of the Godot found, its version's, which the export
    /// test installs from.</summary>
    public const string TemplatesVariable = "PASSENGER_TEST_GODOT_TEMPLATES";

    internal const string Preset = "Here";

    private static readonly GodotFound? Godot = GodotExecutables.Find(null);

    /// <summary>This system's architecture as Godot's presets name it.</summary>
    private static string Arch => RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x86_64";

    /// <summary>The file the preset exports the game to, from the project's folder.</summary>
    private static string Output => OperatingSystem.IsMacOS() ? "build/Ticker.zip" : OperatingSystem.IsWindows() ? "build/Ticker.exe" : $"build/Ticker.{Arch}";

    /// <summary>The template the preset's release export takes.</summary>
    internal static string Template => OperatingSystem.IsMacOS() ? "macos.zip" : OperatingSystem.IsWindows() ? $"windows_release_{Arch}.exe" : $"linux_release.{Arch}";

    /// <summary>The template the preset's debug export takes: on macOS one archive holds both.</summary>
    internal static string DebugTemplate => OperatingSystem.IsMacOS() ? "macos.zip" : OperatingSystem.IsWindows() ? $"windows_debug_{Arch}.exe" : $"linux_debug.{Arch}";

    /// <summary>Export installs the templates its preset takes from an archive, writes the game where the preset says
    /// and publishes a C# game, refusing one whose export would build or carry none of its C#.</summary>
    [AvaloniaFact]
    public void A_games_export_takes_its_templates_and_publishes_as_godot_would()
    {
        Flow.Step(nameof(A_csharp_games_export_with_no_solution_godot_takes_its_csharp_from_is_refused_in_the_dialog_as_it_opens),
            A_csharp_games_export_with_no_solution_godot_takes_its_csharp_from_is_refused_in_the_dialog_as_it_opens);
        OpenWindows.CloseAll();
        Flow.Step(nameof(Templates_installed_from_an_archive_through_the_dialog_let_Export_write_the_game_where_the_preset_says),
            Templates_installed_from_an_archive_through_the_dialog_let_Export_write_the_game_where_the_preset_says);
        OpenWindows.CloseAll();
        Flow.Step(nameof(A_csharp_games_export_publishes_its_project_with_the_runtime_pack_from_a_local_feed),
            A_csharp_games_export_publishes_its_project_with_the_runtime_pack_from_a_local_feed);
        OpenWindows.CloseAll();
        Flow.Step(nameof(A_csharp_games_export_godots_editor_would_build_none_of_is_refused_in_the_dialog_as_it_opens),
            A_csharp_games_export_godots_editor_would_build_none_of_is_refused_in_the_dialog_as_it_opens);
    }

    /// <summary>The Export dialog of a game where Settings names a Godot that is not there says why it cannot export and offers
    /// Install Godot… in place of Install Templates…, which asks Install Godot's question; answered Cancel, the dialog reads
    /// the Godot again and says why as before. Needs no Godot.</summary>
    [AvaloniaFact]
    public async Task Export_with_no_godot_there_offers_install_godot_in_the_dialog()
    {
        (OSPlatform system, Architecture processor) = GodotInstall.ThisSystem();
        string name = $"Godot_v4.8-stable{GodotInstall.ArchiveEndings(system, processor)[0]}";
        await using StandInHttp feed = new(async exchange =>
        {
            await (exchange.Path == "/latest/download/SHA512-SUMS.txt" ? exchange.ReplyAsync(200, "text/plain", $"{new string('a', 128)}  {name}\n")
                : exchange.ReplyAsync(404, "text/plain", "not here"));
        });
        Environment.SetEnvironmentVariable(GodotInstall.Variable, feed.Root + "/");
        (string folder, IReadOnlyDictionary<string, string> homes) = Game();
        MainWindow window = Open(folder, homes);
        try
        {
            string missing = Path.Combine(TestFolders.Create("godot-missing-"), "Godot");
            window.ApplySettings(window.Settings with { GodotExecutable = missing });
            List<string> asked = [];
            window.Confirm = (title, text, yes) =>
            {
                asked.Add($"{title}: {text} [{yes}]");
                return Task.FromResult(false);
            };
            Assert.Null(window.Actions.Run(AppActions.Publish)?.Shown);
            GodotExportDialog dialog = Asked(window);
            string? why = dialog.Problem;
            Assert.True(why?.Contains(missing, StringComparison.Ordinal) == true, $"The Export dialog was to say no Godot is at {missing}: {why}");
            Button[] buttons = [.. dialog.GetVisualDescendants().OfType<Button>().Where(b => b.IsVisible)];
            Assert.DoesNotContain(buttons, b => b.Content as string == GodotExportDialog.InstallWords);
            Ui.ClickButton(dialog, "Install Godot…");
            Ui.WaitFor(() => asked.Count > 0 && dialog.IsRead, () => $"Install Godot's question, then the dialog reading the Godot again ({window.Status})", TimeSpan.FromMinutes(1));
            Assert.True(asked is [{ } question] && question.StartsWith("Install Godot 4.8?: ", StringComparison.Ordinal),
                $"Install Godot… was to ask Install Godot's question; asked: {string.Join(" | ", asked)}");
            Assert.Equal(why, dialog.Problem);
            Assert.Equal(missing, window.Settings.GodotExecutable);
            dialog.Close();
        }
        finally
        {
            window.Close();
            Environment.SetEnvironmentVariable(GodotInstall.Variable, "http://127.0.0.1:9/");
            string home = Path.Combine(folder, "..", Path.GetFileName(folder) + "-home");
            if (Directory.Exists(home))
            {
                Directory.Delete(home, recursive: true);
            }
        }
    }

    private void Templates_installed_from_an_archive_through_the_dialog_let_Export_write_the_game_where_the_preset_says()
    {
        Assert.SkipWhen(Godot is null || Godot.WhyNotScripts is not null, Skipped);
        string? archive = Environment.GetEnvironmentVariable(TemplatesVariable);
        Assert.SkipWhen(archive is null || !File.Exists(archive),
            $"Exports with Godot's export templates of the Godot found, from the .tpz {TemplatesVariable} names (Godot's download page offers it): {archive ?? "unset"}");
        (string folder, IReadOnlyDictionary<string, string> homes) = Game();
        MainWindow window = Open(folder, homes);
        try
        {
            window.PickFiles = (_, _, _) => Task.FromResult<IReadOnlyList<string>>([archive!]);
            Assert.Null(window.Actions.Run(AppActions.Publish)?.Shown);
            GodotExportDialog dialog = Asked(window);
            Ui.ClickButton(dialog, GodotExportDialog.InstallWords);
            Ui.WaitFor(() => window.OwnedWindows.OfType<ConfirmDialog>().Any(), "the question before the templates are installed");
            ConfirmDialog asked = DialogButtonsTests.Check(window.OwnedWindows.OfType<ConfirmDialog>().Single());
            Ui.ClickButton(asked, "Install");
            Ui.WaitFor(() => dialog.IsRead && dialog.TemplatesSaid.StartsWith("Installed for Godot", StringComparison.Ordinal),
                () => $"the templates installed ({dialog.TemplatesSaid}; {window.Status})", TimeSpan.FromMinutes(3));

            Ui.ClickButton(dialog, "Export");
            Ui.WaitFor(() => window.LastPublish is not null, () => $"the export to start ({window.Status})");
            BuildOutcome exported = Ui.Await(window.LastPublish!, "the export", TimeSpan.FromMinutes(5));
            string game = Path.Combine(PathNames.Canonical(folder), Output.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(exported.Succeeded && File.Exists(game), $"The export ended {exported.Status} ({exported.Message}), the game {(File.Exists(game) ? "there" : "not there")}: {Run(window)}");
            Assert.Contains($"Exported {Preset} to", Run(window), StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
            // The templates are large: the run's copy goes with the test.
            Directory.Delete(Path.Combine(folder, "..", Path.GetFileName(folder) + "-home"), recursive: true);
        }
    }

    /// <summary>A C# game, its project on the SDK's own framework, exports through the dialog once its templates are
    /// installed: Godot publishes it self-contained for each runtime of the preset, their packs from a feed of the test's own
    /// that holds those the test project downloaded, and the game's assembly is among what the export writes.</summary>
    private void A_csharp_games_export_publishes_its_project_with_the_runtime_pack_from_a_local_feed()
    {
        Assert.SkipWhen(Godot is not { WhyNot: null, Version: not null, Packages: not null },
            Godot is null ? "No Godot was found (GODOT, the PATH, Applications): install Godot 4's .NET build to run this test" : $"The Godot found cannot export C#: {Godot.WhyNot}");
        string? archive = Environment.GetEnvironmentVariable(TemplatesVariable);
        Assert.SkipWhen(archive is null || !File.Exists(archive),
            $"Exports with Godot's export templates of the Godot found, from the .tpz {TemplatesVariable} names (Godot's download page offers it): {archive ?? "unset"}");
        (string folder, IReadOnlyDictionary<string, string> homes) = CSharpGame();
        Restore.Run(Path.Combine(folder, "Spinner.csproj"));
        MainWindow window = Open(folder, homes);
        try
        {
            window.PickFiles = (_, _, _) => Task.FromResult<IReadOnlyList<string>>([archive!]);
            Assert.Null(window.Actions.Run(AppActions.Publish)?.Shown);
            GodotExportDialog dialog = Asked(window);
            Ui.ClickButton(dialog, GodotExportDialog.InstallWords);
            Ui.WaitFor(() => window.OwnedWindows.OfType<ConfirmDialog>().Any(), "the question before the templates are installed");
            Ui.ClickButton(DialogButtonsTests.Check(window.OwnedWindows.OfType<ConfirmDialog>().Single()), "Install");
            Ui.WaitFor(() => dialog.IsRead && dialog.TemplatesSaid.StartsWith("Installed for Godot", StringComparison.Ordinal),
                () => $"the templates installed ({dialog.TemplatesSaid}; {window.Status})", TimeSpan.FromMinutes(3));
            Ui.ClickButton(dialog, "Export");
            Ui.WaitFor(() => window.LastPublish is not null, () => $"the export to start ({window.Status})");
            BuildOutcome exported = Ui.Await(window.LastPublish!, "the C# game's export", TimeSpan.FromMinutes(8));
            string game = Path.Combine(PathNames.Canonical(folder), CSharpOutput.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(exported.Succeeded && File.Exists(game), $"The export ended {exported.Status} ({exported.Message}), the game {(File.Exists(game) ? "there" : "not there")}: {Run(window)}");
            bool carries = game.EndsWith(".zip", StringComparison.Ordinal)
                ? System.IO.Compression.ZipFile.OpenRead(game) is var zip && zip.Entries.Any(e => e.Name == "Spinner.dll") | Disposed(zip)
                : Directory.EnumerateFiles(Path.GetDirectoryName(game)!, "Spinner.dll", SearchOption.AllDirectories).Any();
            Assert.True(carries, $"The export carries no Spinner.dll: {Run(window)}");
        }
        finally
        {
            window.Close();
            Directory.Delete(Path.Combine(folder, "..", Path.GetFileName(folder) + "-home"), recursive: true);
        }

        static bool Disposed(IDisposable read)
        {
            read.Dispose();
            return false;
        }
    }

    /// <summary>A C# game whose export Godot's editor would build none of here (on macOS, DOTNET_ROOT among the window's Godot
    /// variables naming a .NET whose released SDK the installer's dotnet lacks, which Passenger then keeps): the Export dialog
    /// says why as it opens and greys Export, before any template is installed, in the words an export asked for anyway is
    /// refused with (#1727).</summary>
    private void A_csharp_games_export_godots_editor_would_build_none_of_is_refused_in_the_dialog_as_it_opens()
    {
        Assert.SkipWhen(Godot is not { WhyNot: null, Version: not null, Packages: not null },
            Godot is null ? "No Godot was found (GODOT, the PATH, Applications): install Godot 4's .NET build to run this test" : $"The Godot found cannot export C#: {Godot.WhyNot}");
        (string folder, IReadOnlyDictionary<string, string> homes) = CSharpGame();
        string? root = Environment.GetEnvironmentVariable(RuntimeVariables.Root);
        Dictionary<string, string> godots = new(homes) { [RuntimeVariables.Root] = root ?? string.Empty };
        string? why = GodotExportPlan.BuildsOf(Godot!, PathNames.Canonical(folder), scripts: false, godots).WhyNot?.English;
        Assert.SkipWhen(why is null, $"Godot's editor builds a C# game here on the .NET DOTNET_ROOT names ({root ?? "unset"}): only on macOS, where it builds with the "
            + "installer's dotnet, does a .NET whose released SDK that lacks break its builds");
        MainWindow window = Open(folder, godots);
        try
        {
            Assert.Null(window.Actions.Run(AppActions.Publish)?.Shown);
            GodotExportDialog dialog = Asked(window);
            Assert.Equal($"{Preset} cannot be exported: {why}", dialog.Problem);
            Assert.False(dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Export").IsEnabled, "Export is enabled for an export Godot would build none of");
            dialog.Close();

            BuildOutcome refused = Ui.Await(window.Builds.ExportGodotAsync(new GodotExportRequest(PathNames.Canonical(folder), Preset)), "the export refused");
            Assert.True(refused.Status == BuildStatus.Refused && refused.Message.English == dialog.Problem, $"An export Godot would build none of ended {refused.Status}: {refused.Message}");
        }
        finally
        {
            window.Close();
            Directory.Delete(Path.Combine(folder, "..", Path.GetFileName(folder) + "-home"), recursive: true);
        }
    }

    /// <summary>A C# game with no solution Godot takes its C# from (none in its folder), which Godot would export without
    /// the game's C# and end well: the Export dialog says why and what to do as it opens and greys Export, with no template
    /// installed, in the words an export asked for anyway is refused with, whatever .NET Godot's editor builds with; once
    /// Make Godot's Solution has made the game's own beside it, which it then leaves as it is, the dialog asks only for the
    /// templates where that editor builds here.</summary>
    private void A_csharp_games_export_with_no_solution_godot_takes_its_csharp_from_is_refused_in_the_dialog_as_it_opens()
    {
        Assert.SkipWhen(Godot is not { WhyNot: null, Version: not null, Packages: not null },
            Godot is null ? "No Godot was found (GODOT, the PATH, Applications): install Godot 4's .NET build to run this test" : $"The Godot found cannot export C#: {Godot.WhyNot}");
        (string folder, IReadOnlyDictionary<string, string> homes) = CSharpGame();
        File.Delete(Path.Combine(folder, "Spinner.sln"));
        string game = PathNames.Canonical(folder);
        MainWindow window = Open(folder, homes);
        try
        {
            Assert.Null(window.Actions.Run(AppActions.Publish)?.Shown);
            GodotExportDialog dialog = Asked(window);
            Words why = GodotExecutables.FindsSolutionByProject(Godot!.Version) ? Refusals.GodotSolutionNamesNone(PathNames.Shown(game, null), "Spinner.csproj")
                : Refusals.GodotSolutionNotIn(Godot.Version!, PathNames.Shown(game, null), "Spinner");
            Assert.Equal(BuildWords.CannotExport(Preset, why).English, dialog.Problem);
            Assert.False(dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Export").IsEnabled, "Export is enabled for an export Godot would carry no C# in");
            dialog.Close();

            BuildOutcome refused = Ui.Await(window.Builds.ExportGodotAsync(new GodotExportRequest(game, Preset)), "the export refused");
            Assert.True(refused.Status == BuildStatus.Refused && refused.Message.English == dialog.Problem, $"An export Godot would carry no C# in ended {refused.Status}: {refused.Message}");

            Assert.Null(window.Actions.Run(AppActions.GodotSolution)?.Shown);
            Ui.WaitFor(() => window.Status == "Made Spinner.sln, which Godot's exports of Spinner take its C# from", () => $"Make Godot's Solution to make Spinner.sln ({window.Status})");
            Assert.True(PathNames.Same(Path.Combine(game, "Spinner.sln"), GodotProject.Read(game)?.SolutionTaken(GodotExecutables.FindsSolutionByProject(Godot.Version)) ?? string.Empty),
                $"Godot {Godot.Version} takes the game's C# from no solution Make Godot's Solution made: {string.Join(", ", Directory.EnumerateFiles(game).Select(Path.GetFileName))}");
            Assert.Null(window.Actions.Run(AppActions.GodotSolution)?.Shown);
            Ui.WaitFor(() => window.Status == "Godot exports Spinner's C# from Spinner.sln already", () => $"Make Godot's Solution to leave Spinner.sln as it is ({window.Status})");
            Assert.Null(window.Actions.Run(AppActions.Publish)?.Shown);
            Assert.Equal(GodotExportPlan.BuildsOf(Godot, game, scripts: false, homes).WhyNot is { } unbuilt ? BuildWords.CannotExport(Preset, unbuilt).English
                : $"Install the templates {Preset} takes first", Asked(window).Problem);
        }
        finally
        {
            window.Close();
            Directory.Delete(Path.Combine(folder, "..", Path.GetFileName(folder) + "-home"), recursive: true);
        }
    }

    /// <summary>The file the C# game's preset exports it to, from the project's folder.</summary>
    private static string CSharpOutput => OperatingSystem.IsMacOS() ? "build/Spinner.zip" : OperatingSystem.IsWindows() ? "build/Spinner.exe" : $"build/Spinner.{Arch}";

    /// <summary>A Godot 4 C# game on the SDK's own framework, with one export preset for this system (universal on macOS, as
    /// Godot's templates hold a Mac's game, else this machine's architecture alone), its own solution as New Project makes it,
    /// whose nuget.config names the Godot's own packages and a feed of the test's holding the runtime packs the test project
    /// downloaded for the preset, and no other; with user folders of its own.</summary>
    private static (string Folder, IReadOnlyDictionary<string, string> Homes) CSharpGame()
    {
        string folder = TestFolders.Create("godot-export-cs-");
        GodotTests.Game.Make(folder, Godot!.Version!, Godot.Packages!, "using Godot;\n\npublic partial class Main : Node\n{\n}\n",
            "[gd_scene load_steps=2 format=3]\n\n[ext_resource type=\"Script\" path=\"res://Main.cs\" id=\"1\"]\n\n[node name=\"Main\" type=\"Node\"]\nscript = ExtResource(\"1\")\n");
        File.AppendAllText(Path.Combine(folder, GodotProject.FileName), "\n[rendering]\n\ntextures/vram_compression/import_etc2_astc=true\n");
        File.WriteAllText(Path.Combine(folder, "Spinner.sln"), GodotGames.Solution("Spinner", "Spinner.csproj", Guid.NewGuid()));
        string version = AvaloniaApp.Metadata("RuntimePackVersion");
        string project = Path.Combine(folder, "Spinner.csproj");
        File.WriteAllText(project, System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(project), "<TargetFramework>[^<]*</TargetFramework>",
            $"<TargetFramework>net{version.Split('.')[0]}.0</TargetFramework>"));
        string feed = Directory.CreateDirectory(Path.Combine(folder, "..", Path.GetFileName(folder) + "-feed")).FullName;
        // A Mac's universal export publishes for both of its processors.
        string[] packs = OperatingSystem.IsMacOS() ? ["Microsoft.NETCore.App.Runtime.osx-arm64", "Microsoft.NETCore.App.Runtime.osx-x64"] : [AvaloniaApp.Metadata("RuntimePack")];
        foreach (string pack in packs)
        {
            string downloaded = Path.Combine(AvaloniaApp.Metadata("NuGetPackageRoot"), pack.ToLowerInvariant(), version.ToLowerInvariant(), $"{pack.ToLowerInvariant()}.{version.ToLowerInvariant()}.nupkg");
            Assert.True(File.Exists(downloaded), $"{pack} {version} is not in the package cache at {downloaded}: restore the tests first");
            File.Copy(downloaded, Path.Combine(feed, Path.GetFileName(downloaded)), overwrite: true);
        }
        File.WriteAllText(Path.Combine(folder, "nuget.config"), $"""
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <packageSources>
                <clear />
                <add key="godot" value="{System.Security.SecurityElement.Escape(Godot.Packages)}" />
                <add key="runtime" value="{System.Security.SecurityElement.Escape(feed)}" />
              </packageSources>
            </configuration>
            """);
        string options = OperatingSystem.IsMacOS() ? "binary_format/architecture=\"universal\"\napplication/bundle_identifier=\"net.passenger-ide.spinner\"\ncodesign/codesign=0\nnotarization/notarization=0\n"
            : OperatingSystem.IsWindows() ? $"binary_format/architecture=\"{Arch}\"\napplication/modify_resources=false\ncodesign/enable=false\n"
            : $"binary_format/architecture=\"{Arch}\"\n";
        string platform = OperatingSystem.IsMacOS() ? "macOS" : OperatingSystem.IsWindows() ? "Windows Desktop" : "Linux";
        TestFolders.Write(folder, GodotExports.FileName, $"[preset.0]\n\nname=\"{Preset}\"\nplatform=\"{platform}\"\nrunnable=true\nexport_filter=\"all_resources\"\n"
            + $"include_filter=\"\"\nexclude_filter=\"\"\nexport_path=\"{CSharpOutput}\"\n\n[preset.0.options]\n\n{options}dotnet/include_scripts_content=false\ndotnet/include_debug_symbols=false\ndotnet/embed_build_outputs=false\n");
        return (folder, GodotUserFolders.Under(Path.Combine(folder, "..", Path.GetFileName(folder) + "-home")));
    }

    private static string Skipped => Godot is null ? "No Godot was found (GODOT, the PATH, Applications): install Godot 4 to run these tests"
        : $"The Godot found cannot run a Godot 4 project: {Godot.WhyNotScripts}";

    /// <summary>A Godot 4 project of GDScript alone with one export preset for this system, and user folders of its own.</summary>
    internal static (string Folder, IReadOnlyDictionary<string, string> Homes) Game()
    {
        string folder = TestFolders.Create("godot-export-");
        TestFolders.Write(folder, GodotProject.FileName, "; Engine configuration file.\nconfig_version=5\n\n[application]\n\nconfig/name=\"Ticker\"\n"
            + "run/main_scene=\"res://main.tscn\"\nconfig/features=PackedStringArray(\"4.7\")\n\n[rendering]\n\ntextures/vram_compression/import_etc2_astc=true\n");
        TestFolders.Write(folder, "main.tscn", "[gd_scene load_steps=2 format=3]\n\n[ext_resource type=\"Script\" path=\"res://ticker.gd\" id=\"1\"]\n\n"
            + "[node name=\"Main\" type=\"Node\"]\nscript = ExtResource(\"1\")\n");
        TestFolders.Write(folder, "ticker.gd", "extends Node\n\nfunc _ready() -> void:\n\tprint(\"ready\")\n");
        string options = OperatingSystem.IsMacOS() ? "application/bundle_identifier=\"net.passenger-ide.ticker\"\ncodesign/codesign=0\nnotarization/notarization=0\n"
            : OperatingSystem.IsWindows() ? $"binary_format/architecture=\"{Arch}\"\napplication/modify_resources=false\ncodesign/enable=false\n"
            : $"binary_format/architecture=\"{Arch}\"\n";
        string platform = OperatingSystem.IsMacOS() ? "macOS" : OperatingSystem.IsWindows() ? "Windows Desktop" : "Linux";
        TestFolders.Write(folder, GodotExports.FileName, $"[preset.0]\n\nname=\"{Preset}\"\nplatform=\"{platform}\"\nrunnable=true\nexport_filter=\"all_resources\"\n"
            + $"include_filter=\"\"\nexclude_filter=\"\"\nexport_path=\"{Output}\"\n\n[preset.0.options]\n\n{options}");
        return (folder, GodotUserFolders.Under(Path.Combine(folder, "..", Path.GetFileName(folder) + "-home")));
    }

    private static MainWindow Open(string folder, IReadOnlyDictionary<string, string> homes)
    {
        MainWindow window = new() { Width = 1200, Height = 800, Autosaves = false, StartsLanguageServer = false, GodotEnvironment = homes };
        window.Show();
        window.OpenFolder(folder);
        Ui.Settle();
        return window;
    }

    private static GodotExportDialog Asked(MainWindow window)
    {
        Ui.WaitFor(() => window.GodotExportDialog is { IsRead: true }, "the Export dialog, the Godot found read", TimeSpan.FromMinutes(1));
        return DialogButtonsTests.Check(window.GodotExportDialog!);
    }

    private static string Run(MainWindow window)
    {
        window.BottomPanel.Run.Flush();
        return window.BottomPanel.Run.Document.Snapshot.ToString();
    }
}
