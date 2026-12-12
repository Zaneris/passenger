using Passenger.App.Settings;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Run;

/// <summary>A Godot project's game and editor as a launch starts them: on the Godot Settings names (its command line's
/// program, its arguments given every start), else the one found (<see cref="GodotExecutables"/>), with <c>--path</c>
/// naming the project's folder, and <c>--editor</c> for its editor; a launch profile running Godot on the project
/// (%GODOT%) runs its game so too, its own arguments after. Godot loads the project's C# itself, from the assembly its
/// build makes there.</summary>
public static class GodotLaunch
{
    /// <summary>The Godot to run, as the setting's command line names it or as found without it; null when none is.</summary>
    public static GodotFound? Found(string? setting) => Chosen(setting) is ({ } program, _)
        ? GodotExecutables.At(program, SettingsDialog.PlaceOf(SettingsDialog.GodotPage), OperatingSystem.IsWindows())
        : GodotExecutables.Find(null);

    /// <summary>What Hot Reload is to Godot's editor, which loads the project's C# (its tool scripts) into a context it can
    /// unload, and loads it again from each new build by itself (its assembly watcher): a build applies an edit there.</summary>
    public static Words EditorReloads => LaunchWords.EditorReloads;

    /// <summary>What a setting's line runs, as Settings says it under the box: the Godot found (or chosen) with its version as
    /// it answers, and that it is a .NET build, which runs C#; or why none would run a C# game.</summary>
    public static async Task<Words> DescribedAsync(string? setting)
    {
        GodotFound? found = await BackgroundWork.Run(() => Found(setting));
        if (found is null)
        {
            return NoGodot.Capitalized();
        }
        if (found.WhyNot is { } why)
        {
            return why.Capitalized();
        }
        Words version = await GodotExecutables.VersionAsync(found) is { } said ? LaunchWords.GodotVersion(said) : LaunchWords.GodotVersionUnsaid;
        return setting is null ? LaunchWords.GodotFoundFrom(version, found.From, found.Executable) : LaunchWords.GodotFound(version, found.Executable);
    }

    /// <summary>The configuration whose build Godot's editor and a game it runs load, whatever another build made: ExportDebug
    /// and ExportRelease are an export's.</summary>
    public const string RunsConfiguration = "Debug";

    /// <summary>Why no Godot runs a Godot project's game, in words for the person.</summary>
    public static string NotFound => NoGodot.English;

    /// <summary>Why no Godot runs a Godot project's game, in each reader's language.</summary>
    public static Words NoGodot => LaunchWords.NoGodotFound(SettingsDialog.PlaceOf(SettingsDialog.GodotPage), GodotExecutables.Variable);

    /// <summary>The program and the arguments a setting's command line gives: the whole line when it is a path that is there
    /// (one with spaces needs no quotes), else its first word and those after it; null for none.</summary>
    internal static (string Program, IReadOnlyList<string> Arguments)? Chosen(string? setting)
    {
        if (string.IsNullOrWhiteSpace(setting))
        {
            return null;
        }
        string line = setting.Trim();
        if (File.Exists(line) || Directory.Exists(line))
        {
            return (line, []);
        }
        IReadOnlyList<string> words = CommandLine.Split(line);
        return words is [{ Length: > 0 } program, ..] ? (program, [.. words.Skip(1)]) : null;
    }

    /// <summary>The plan of a Godot project's configuration that names no program of its own, or Godot: its game, or its editor
    /// on the scene at hand (<see cref="GodotProject.SceneOf"/>) given the .NET its builds of <paramref name="builtFor"/> need
    /// (<see cref="GodotEditorDotnet"/>), on the Godot found, its own arguments last, in its working folder or the project's,
    /// headless where nobody sees it (<paramref name="unseen"/>); of GDScript alone (no <paramref name="target"/>) on any Godot 4.
    /// A <see cref="LaunchException"/> says why not: no project.godot or Godot, an SDK (<paramref name="sdk"/>) newer, no scene.</summary>
    internal static async Task<LaunchPlan> PlanAsync(RunConfiguration configuration, ProjectModel project, string folder, string? target, string? framework,
        Func<string, string> expand, IReadOnlyDictionary<string, string> environment, string? setting, string? sdk, bool unseen, CancellationToken cancel, string? atHand = null, string? builtFor = null)
    {
        GodotProject game = GodotProject.Read(folder)
            ?? throw new LaunchException(LaunchWords.CannotRun(configuration.Name, LaunchWords.NoGodotProjectFile(folder, GodotProject.FileName)));
        GodotFound found = Found(setting) ?? throw new LaunchException(Refusals.Mended(LaunchWords.CannotRun(configuration.Name, NoGodot), AppActions.InstallGodot));
        if ((project.IsScriptGame ? found.WhyNotScripts : found.WhyNot) is { } why)
        {
            throw new LaunchException(Refusals.Mended(LaunchWords.CannotRun(configuration.Name, why), AppActions.InstallGodot));
        }
        string? version = await GodotExecutables.VersionAsync(found, cancel);
        if (sdk is { Length: > 0 } && version is not null && GodotExecutables.Mismatch(sdk, version) is { } mismatch)
        {
            throw new LaunchException(LaunchWords.CannotRun(configuration.Name, mismatch));
        }
        if (target is not null && game.AssemblyName is { Length: > 0 } loaded && !string.Equals(loaded, Path.GetFileNameWithoutExtension(target), StringComparison.OrdinalIgnoreCase))
        {
            throw new LaunchException(LaunchWords.CannotRun(configuration.Name, LaunchWords.GodotLoadsOtherAssembly(loaded, GodotProject.FileName, project.Name, Path.GetFileName(target))));
        }
        string working = configuration.WorkingDirectory is { Length: > 0 } given
            ? Path.TrimEndingDirectorySeparator(PathNames.Canonical(Path.Combine(project.Folder, expand(given))))
            : folder;
        IReadOnlyList<string> own = CommandLine.Split(expand(configuration.Arguments));
        if (configuration.NamesGodot)
        {
            // A launch profile running Godot names the project itself, which the launch names once below.
            own = GodotExecutables.WithoutPath(own, working, folder) ?? throw new LaunchException(LaunchWords.CannotRun(configuration.Name,
                LaunchWords.OtherGodotPath(project.Name, folder)));
            own = configuration.GodotEditor ? GodotExecutables.WithoutEditorFlags(own) : own;
            string variable = GodotExecutables.VariableNamed(configuration.Program, OperatingSystem.IsWindows()) ?? GodotExecutables.Variable;
            if (string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable(variable))
                && !environment.Keys.Any(k => string.Equals(k, variable, StringComparison.OrdinalIgnoreCase)))
            {
                // What the profile named, for the game and the tools it starts.
                environment = new Dictionary<string, string>(environment, StringComparer.Ordinal) { [variable] = found.Executable };
            }
        }
        string? starts = configuration.GodotEditor ? null : configuration.GodotScene;
        if (starts == RunConfiguration.CurrentScene)
        {
            // The scene at hand, or one its script is attached in, as the editor's configuration opens it.
            starts = atHand is not null && await BackgroundWork.Run(() => GodotProject.SceneOf(folder, atHand, game.MainScene)) is { } open
                && GodotResPaths.Of(folder, open) is { } res
                ? res
                : throw new LaunchException(LaunchWords.CannotRun(configuration.Name, LaunchWords.NoSceneOfGameOpen(game.Name ?? project.Name)));
        }
        if (!configuration.GodotEditor && starts is null && string.IsNullOrEmpty(game.MainScene) && !NamesScene(own))
        {
            throw new LaunchException(LaunchWords.CannotRun(configuration.Name, LaunchWords.NoMainScene(GodotProject.FileName, Godot.GodotEditorPlaces.MainScene)));
        }
        if (!configuration.GodotEditor && await Godot.GodotScripts.ImportIfNeededAsync(found.Executable, Chosen(setting)?.Arguments ?? [], folder, environment, cancel) is { } unimported)
        {
            throw new LaunchException(LaunchWords.CannotRun(configuration.Name, unimported));
        }
        List<string> arguments = [.. Chosen(setting)?.Arguments ?? []];
        bool ownDesktop = false;
        // Nobody would see its window: Godot runs headless, but an agent's own game draws where the system can with none, for its frames.
        if (unseen && !GodotExecutables.RunsHeadless([.. arguments, .. own]))
        {
            // Windows' desktop of its own takes a start of Passenger's own, which the terminal's (its console, its copies) is not.
            bool drawn = PassengerApp.ForAgent && !configuration.GodotEditor && GodotExecutables.DrawsWithoutWindow(version)
                && (!OperatingSystem.IsWindows() || (configuration.Console == ConsoleKind.Internal && configuration.GodotCopies <= 1));
            string? display = drawn && OperatingSystem.IsLinux() ? await Godot.VirtualDisplays.OpenAsync(cancel) : null;
            drawn &= !OperatingSystem.IsLinux() || display is not null;
            arguments.AddRange(drawn ? GodotExecutables.UnseenArguments(game.WindowSize.Width, game.WindowSize.Height) : [GodotExecutables.Headless]);
            ownDesktop = drawn && OperatingSystem.IsWindows();
            if (display is not null && drawn)
            {
                environment = new Dictionary<string, string>(environment, StringComparer.Ordinal) { [Godot.VirtualDisplays.Variable] = display };
            }
        }
        arguments.AddRange(["--path", folder]);
        if (configuration.GodotEditor)
        {
            arguments.Add("--editor");
            // The scene at hand, or one its script is attached in, opens in the editor, unless the configuration names one.
            if (atHand is not null && !NamesScene(own) && await BackgroundWork.Run(() => GodotProject.SceneOf(folder, atHand, game.MainScene)) is { } scene
                && GodotResPaths.Of(folder, scene) is { } res)
            {
                arguments.Add(res);
            }
        }
        if (starts is not null)
        {
            arguments.Add(starts);
        }
        int leading = arguments.Count;
        arguments.AddRange(own);
        // An editor builds the game's C# itself, with a dotnet the .NET it runs on may not suit.
        GodotEditorDotnet.Given builds = target is not null && GodotExecutables.OpensEditor(arguments)
            ? await BackgroundWork.Run(() => GodotEditorDotnet.For(found, environment, working, framework ?? builtFor, runsGame: true))
            : GodotEditorDotnet.Given.AsItStands;
        if (builds.Variables.Count > 0)
        {
            Dictionary<string, string> merged = new(environment, StringComparer.Ordinal);
            foreach ((string name, string value) in builds.Variables)
            {
                merged[name] = value;
            }
            environment = merged;
        }
        return new LaunchPlan
        {
            Name = configuration.Name,
            Program = found.Executable,
            Arguments = arguments,
            Leading = leading,
            WorkingDirectory = working,
            Environment = GodotExecutables.EnvironmentOf(arguments, environment),
            Project = project.Path,
            Framework = framework,
            Build = configuration.BuildBeforeLaunch && target is not null ? new BuildStep(project.Path, framework) : null,
            Built = target,
            Console = configuration.Console,
            Godot = folder,
            GodotVersion = version,
            GodotScene = starts,
            GodotUnseen = unseen,
            OwnDesktop = ownDesktop,
            GodotInPane = configuration.GodotInPane && !configuration.GodotEditor && !configuration.GodotInEditor,
            GodotSize = game.WindowSize,
            GodotStretches = game.Stretches,
            ScriptsAlone = project.IsScriptGame,
            GameName = project.IsScriptGame ? project.Name : null,
            Notes = builds.WhyNot is { } unbuilt ? [unbuilt] : [],
        };
    }

    /// <summary>Whether arguments name a scene for Godot to start in: one of Godot's own, never one the game is given.</summary>
    private static bool NamesScene(IReadOnlyList<string> arguments) => GodotExecutables.EngineArguments(arguments).Any(GodotFileKinds.IsScene);
}
