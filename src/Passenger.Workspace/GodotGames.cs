using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>A new Godot 4 game's files, as Godot's editor writes a new project's: its project.godot (the main scene its game
/// starts in, the features of its Godot's version), a main scene whose root runs a script that prints as the game starts,
/// that script (C# or GDScript), and for C# its project on the Godot.NET.Sdk of the Godot found with a nuget.config that
/// takes Godot's own packages from that Godot's folder, so a new game restores with no network. Pure: each file a path
/// under the game's folder and its text.</summary>
public static partial class GodotGames
{
    /// <summary>The main scene's res:// path.</summary>
    public const string MainScene = "res://main.tscn";

    /// <summary>What the script prints as the game starts.</summary>
    public const string Greeting = "Hello from Godot!";

    /// <summary>A game's .gitignore: Godot's cache and its Android build's folder, as Godot's editor writes one.</summary>
    public const string Ignores = ".godot/\n/android/\n";

    /// <summary>Godot's download page, where both its builds come from.</summary>
    private const string Downloads = "godotengine.org/download";

    /// <summary>Why a game cannot be made on the Godot found, in words that say how to get Godot: none found
    /// (<paramref name="none"/> saying so), one not there, one that cannot run a game of GDScript alone
    /// (<paramref name="scripts"/>) or of C#, or for C# one naming no version for its project's Godot.NET.Sdk; null where it can.</summary>
    public static Words? WhyNot(GodotFound? found, bool scripts, Words none)
    {
        if (found is not { Exists: true })
        {
            return found is null ? NeedsGodot(none, Downloads) : NeedsGodotThere(found.WhyNot!, Downloads);
        }
        if (scripts)
        {
            return found.WhyNotScripts is { } old ? NeedsGodot4(old, Downloads) : null;
        }
        if (found.WhyNot is { } why)
        {
            return NeedsDotnetBuild(why, Downloads);
        }
        return found.Version is null ? NoVersion(found.Executable) : null;
    }

    /// <summary>A game's files: <paramref name="version"/> is the Godot found's ("4.7.2"), <paramref name="framework"/> the
    /// project's target framework, <paramref name="packages"/> the folder of Godot's own packages and <paramref name="solution"/>
    /// the project's id in a solution of its own beside it, where it needs one (<see cref="NeedsOwnSolution"/>), for C#.</summary>
    public static IReadOnlyList<(string Path, string Text)> Files(string name, bool csharp, string version, string? framework = null, string? packages = null,
        Guid? solution = null)
    {
        List<(string, string)> files =
        [
            (GodotProject.FileName, Project(name, csharp, version)),
            ("main.tscn", Scene(csharp)),
            (csharp ? "Main.cs" : "main.gd", csharp ? Script : GDScript),
            (".gitignore", Ignores),
        ];
        if (csharp)
        {
            files.Add(($"{name}.csproj", ProjectFile(version, framework ?? "net8.0")));
            if (packages is not null)
            {
                files.Add(("nuget.config", NuGetConfig(packages)));
            }
            if (solution is { } id)
            {
                files.Add(($"{name}.sln", Solution(name, $"{name}.csproj", id)));
            }
        }
        return files;
    }

    /// <summary>Whether a C# game made in <paramref name="folder"/> as <paramref name="name"/> needs a solution of its own
    /// beside its project for its Godot's exports to build and carry its C# (<see cref="GodotProject.SolutionTaken"/>): all
    /// but one whose solution, <paramref name="joins"/>, is in its folder and taken there by that Godot, by the project it
    /// names from Godot 4.6 (<paramref name="byProject"/>), else as the game's name's .sln.</summary>
    public static bool NeedsOwnSolution(string folder, string name, string? joins, bool byProject) =>
        joins is null || !PathNames.Same(Path.GetDirectoryName(joins)!, folder) || !byProject && !PathNames.Same(joins, Path.Combine(folder, name + ".sln"));

    /// <summary>A game's own solution, as Godot's editor writes one: a .sln naming its project (<paramref name="project"/>,
    /// from the solution's folder) as <paramref name="name"/> by <paramref name="id"/>, in Godot.NET.Sdk's configurations.</summary>
    public static string Solution(string name, string project, Guid id)
    {
        string guid = id.ToString("B").ToUpperInvariant();
        string[] configurations = ["Debug", "ExportDebug", "ExportRelease"];
        return "Microsoft Visual Studio Solution File, Format Version 12.00\n# Visual Studio 2012\n"
            + $"Project(\"{{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}}\") = \"{name}\", \"{project.Replace('/', '\\')}\", \"{guid}\"\nEndProject\n"
            + "Global\n\tGlobalSection(SolutionConfigurationPlatforms) = preSolution\n"
            + string.Concat(configurations.Select(c => $"\t\t{c}|Any CPU = {c}|Any CPU\n"))
            + "\tEndGlobalSection\n\tGlobalSection(ProjectConfigurationPlatforms) = postSolution\n"
            + string.Concat(configurations.Select(c => $"\t\t{guid}.{c}|Any CPU.ActiveCfg = {c}|Any CPU\n\t\t{guid}.{c}|Any CPU.Build.0 = {c}|Any CPU\n"))
            + "\tEndGlobalSection\nEndGlobal\n";
    }

    /// <summary>The frameworks a new game's project can target so Godot's .NET host runs it, newest first: those offered and
    /// those of the runtimes installed, from .NET <paramref name="oldest"/>, which the Godot's own plugins and packages target,
    /// to the newest runtime installed that is no preview, as the host rolls forward to a released runtime alone; all offered
    /// from the oldest where no runtime is known.</summary>
    public static IReadOnlyList<string> Runnable(IReadOnlyList<string> offered, IReadOnlyList<string> runtimes, int oldest)
    {
        List<int> released = [.. runtimes.Where(r => !VersionOrder.IsPrerelease(r)).Select(VersionOrder.Major).OfType<int>()];
        if (released.Count == 0)
        {
            return [.. offered.Where(f => FrameworkNames.Major(f) is not int major || major >= oldest)];
        }
        int newest = released.Max();
        return [.. offered.Select(FrameworkNames.Major).OfType<int>()
            .Concat(released).Where(major => major >= oldest && major <= newest).Distinct().OrderDescending()
            .Select(major => $"net{major.ToString(System.Globalization.CultureInfo.InvariantCulture)}.0")];
    }

    /// <summary>The framework a new game's project targets unless the person picks another: the newest of those it can
    /// (<see cref="Runnable"/>, newest first) no newer than .NET <paramref name="godots"/>, the newest whose game its Godot's
    /// editor builds and runs here; the newest it can where that is unknown or older than all.</summary>
    public static string? Default(IReadOnlyList<string> runnable, int? godots) =>
        runnable.FirstOrDefault(f => godots is int newest && FrameworkNames.Major(f) <= newest) ?? runnable.FirstOrDefault();

    private static string Project(string name, bool csharp, string version)
    {
        string features = string.Join('.', version.Split('.').Take(2));
        string dotnet = csharp ? $"\n[dotnet]\n\nproject/assembly_name={GodotWrites.Quoted(name)}\n" : string.Empty;
        return "; Engine configuration file.\n; It's best edited using the editor UI and not directly,\n; since the parameters that go here are not all obvious.\n"
            + ";\n; Format:\n;   [section] ; section goes between []\n;   param=value ; assign values to parameters\n\nconfig_version=5\n\n[application]\n\n"
            + $"config/name={GodotWrites.Quoted(name)}\nrun/main_scene=\"{MainScene}\"\n"
            + $"config/features=PackedStringArray(\"{features}\"{(csharp ? ", \"C#\"" : string.Empty)}, \"Forward Plus\")\n{dotnet}";
    }

    private static string Scene(bool csharp) =>
        $"[gd_scene format=3]\n\n[ext_resource type=\"Script\" path=\"res://{(csharp ? "Main.cs" : "main.gd")}\" id=\"1_main\"]\n\n"
        + "[node name=\"Main\" type=\"Node2D\"]\nscript = ExtResource(\"1_main\")\n";

    private const string Script = $$"""
        using Godot;

        public partial class Main : Node2D
        {
            public override void _Ready()
            {
                GD.Print("{{Greeting}}");
            }
        }

        """;

    private const string GDScript = $"extends Node2D\n\n\nfunc _ready() -> void:\n\tprint(\"{Greeting}\")\n";

    private static string ProjectFile(string version, string framework) =>
        $"<Project Sdk=\"Godot.NET.Sdk/{version}\">\n  <PropertyGroup>\n    <TargetFramework>{framework}</TargetFramework>\n"
        + "    <EnableDynamicLoading>true</EnableDynamicLoading>\n  </PropertyGroup>\n</Project>\n";

    /// <summary>Godot's packages from its own folder and every other from nuget.org, so a restore asks no network for Godot's;
    /// a comment says how a feed of the person's is added, as a mapping takes each package only from the feeds it names.</summary>
    private static string NuGetConfig(string packages) => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <configuration>
          <packageSources>
            <add key="Godot" value="{Passenger.Text.XmlEntities.Encode(packages, '"')}" />
            <add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3" />
          </packageSources>
          <!-- Each package comes only from the feeds whose patterns below match it, so a feed added above gives nothing
               until it is mapped too. To add one of your own:
                 under packageSources:       <add key="MyFeed" value="https://example.com/nuget/v3/index.json" />
                 under packageSourceMapping: <packageSource key="MyFeed"><package pattern="MyCompany.*" /></packageSource>
               The most specific pattern wins, so MyCompany.* comes from MyFeed while * still takes nuget.org. -->
          <packageSourceMapping>
            <packageSource key="Godot">
              <package pattern="Godot*" />
            </packageSource>
            <packageSource key="nuget.org">
              <package pattern="*" />
            </packageSource>
          </packageSourceMapping>
        </configuration>

        """;
}
