using System.Text.Json;
using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>A Unity project's player for this machine as Passenger has it built to run and debug: by the project's editor
/// through Passenger's package, into the project's Builds/Passenger (Unity refuses a build into its Library), a macOS app
/// bundle, a Windows .exe or a Linux executable named for the project; and what the package answers once it is built.</summary>
public static class UnityPlayers
{
    /// <summary>The folder below a project the player is built into.</summary>
    public const string Folder = "Builds/Passenger";

    /// <summary>The package's method a batch-mode editor runs to build the player (<c>-executeMethod</c>).</summary>
    public const string BatchMethod = "Passenger.Unity.PassengerPlayers.BuildFromCommandLine";

    /// <summary>The package's method a batch-mode editor runs to export a platform's player (<c>-executeMethod</c>).</summary>
    public const string ExportMethod = "Passenger.Unity.PassengerPlayers.ExportFromCommandLine";

    /// <summary>The package's flag naming where a batch-mode build puts the player.</summary>
    public const string OutputFlag = "-passengerPlayer";

    /// <summary>What a batch-mode build's line begins with once the player is built, its answer after.</summary>
    public const string BuiltLine = "Passenger's player: ";

    /// <summary>The scripting backend a .NET debugger reaches a player through.</summary>
    public const string CoreClr = "CoreCLR";

    /// <summary>Where the project's player is built on this system.</summary>
    public static string OutputIn(string project)
    {
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(project));
        string file = OperatingSystem.IsMacOS() ? $"{name}.app" : OperatingSystem.IsWindows() ? $"{name}.exe" : $"{name}.x86_64";
        return Path.Combine(project, Folder, file);
    }

    /// <summary>The program a player built at <paramref name="output"/> is expected to start: a macOS bundle's executable
    /// named for the bundle, else the output itself.</summary>
    public static string ProgramIn(string output) =>
        output.EndsWith(".app", StringComparison.OrdinalIgnoreCase) ? Path.Combine(output, "Contents", "MacOS", Path.GetFileNameWithoutExtension(output)) : output;

    /// <summary>The arguments of a batch-mode editor building the project's player into <paramref name="output"/>, showing
    /// nothing, its log on its standard output.</summary>
    public static IReadOnlyList<string> BatchArguments(string project, string output) =>
        [.. UnityPrograms.Windowless, UnityPrograms.ProjectFlag, project, "-executeMethod", BatchMethod, OutputFlag, output, "-logFile", "-"];

    /// <summary>The arguments of a batch-mode editor exporting the project's player as <paramref name="ask"/> says, showing
    /// nothing, its log on its standard output: its build target, a dedicated server's, each scene in order, and whether it is
    /// a development build, as the package's export reads them.</summary>
    public static IReadOnlyList<string> ExportArguments(string project, UnityPlayerAsk ask)
    {
        if (ask.Platform is not { } platform)
        {
            return BatchArguments(project, ask.Output);
        }
        List<string> arguments = [.. UnityPrograms.Windowless, UnityPrograms.ProjectFlag, project, "-executeMethod", ExportMethod, OutputFlag, ask.Output, "-passengerTarget", platform.Target];
        if (platform.Server)
        {
            arguments.Add("-passengerServer");
        }
        foreach (string scene in ask.Scenes ?? [])
        {
            arguments.AddRange(["-passengerScene", scene]);
        }
        if (!ask.Development)
        {
            arguments.Add("-passengerRelease");
        }
        arguments.AddRange([UnityEditors.LogFlag, "-"]);
        return arguments;
    }

    /// <summary>A player as the package answers once it is built (an answer's object, or a batch-mode line's after
    /// <see cref="BuiltLine"/>): its program and its scripting backend; null where it names no program.</summary>
    public static UnityPlayerBuilt? Read(JsonElement answer) =>
        JsonMembers.Text(answer, "program") is { Length: > 0 } program ? new UnityPlayerBuilt(program, JsonMembers.Text(answer, "backend") ?? string.Empty) : null;

    /// <summary>What a batch-mode build's line begins with where the package refused the player, why after.</summary>
    public const string UnbuiltLine = "Passenger's player was not built: ";

    /// <summary>Why the package says a batch-mode build built no player, in its words and Unity's, or null for any other line.</summary>
    [VerbatimWords("the package's own words and Unity's, as the editor's log writes them")]
    public static Words? RefusalIn(string line)
    {
        int at = line.IndexOf(UnbuiltLine, StringComparison.Ordinal);
        return at >= 0 && line[(at + UnbuiltLine.Length)..].Trim() is { Length: > 0 } why ? Words.Verbatim(TextCuts.To(why, 400)) : null;
    }

    /// <summary>The player a batch-mode build's line says it built, or null for any other line.</summary>
    public static UnityPlayerBuilt? ReadLine(string line)
    {
        int at = line.IndexOf(BuiltLine, StringComparison.Ordinal);
        if (at < 0)
        {
            return null;
        }
        try
        {
            using JsonDocument read = JsonDocument.Parse(line[(at + BuiltLine.Length)..]);
            return read.RootElement.ValueKind == JsonValueKind.Object ? Read(read.RootElement) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>A player asked of the project's editor: where it goes, and for an export the platform (this machine's for null,
/// as a start of the Unity Player configuration asks), its scenes in order (the build's list for null) and whether it is a
/// development build, as every start's is.</summary>
public sealed record UnityPlayerAsk(string Output, UnityPlatform? Platform = null, IReadOnlyList<string>? Scenes = null, bool Development = true);

/// <summary>A player built: the program it starts, and the scripting backend it runs on (CoreCLR, IL2CPP).</summary>
public sealed record UnityPlayerBuilt(string Program, string Backend)
{
    /// <summary>Whether a .NET debugger reaches it: CoreCLR's alone.</summary>
    public bool Debuggable => Backend.Equals(UnityPlayers.CoreClr, StringComparison.OrdinalIgnoreCase);
}
