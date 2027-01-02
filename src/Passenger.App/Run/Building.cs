using System.Buffers;
using System.Globalization;
using System.Text.RegularExpressions;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Run;

/// <summary>A problem a build or the language server reported: where it is and what it says.</summary>
public sealed partial record Problem(ProblemSeverity Severity, string Message, string? Code, string? Path, TextPosition Position, string? Project)
{
    /// <summary>Where it is as its row says it: its file's name and its line and column counted from 1, its file's name alone
    /// where nothing named a line of it (<see cref="Unplaced"/>), or its project's name where it names no file.</summary>
    public string Where => Path is null ? Project ?? string.Empty
        : Unplaced ? System.IO.Path.GetFileName(Path)
        : string.Create(CultureInfo.InvariantCulture, $"{System.IO.Path.GetFileName(Path)}:{Position.Line + 1}:{Position.Column + 1}");

    /// <summary>Whether what found it named its file alone, no line of it (a project's load problem MSBuild placed nowhere in
    /// its file): it is gone to at the file's start.</summary>
    public bool Unplaced { get; init; }

    /// <summary>Whether Show Fixes at its place offers one, of a tab whose problems have none of their own.</summary>
    public bool Fixable { get; init; }

    /// <summary>The page the message points to for more (a vulnerable package's advisory), which Problems links.</summary>
    public Uri? Link { get; init; }

    /// <summary>The words of the message the link is drawn on (an ESLint rule's name), or null for its address, which the
    /// message then has in it.</summary>
    public string? LinkText { get; init; }

    /// <summary>The target framework of the multi-targeted project's inner build that found it (net9.0); null for a build
    /// of one framework, or a problem no build found.</summary>
    public string? Framework { get; init; }

    /// <summary>What it says in each reader's language, where Passenger's own check said it (a mark's words, its code before
    /// them); <see cref="Message"/> is then its English. Null for a tool's own words.</summary>
    public Words? Worded { get; init; }

    /// <summary>What it says in the person's language, as Problems shows it.</summary>
    public string Shown => Worded?.Shown ?? Message;

    /// <summary>What a copy of it takes: a tool's own words whole, where it is shown with them shorter; Passenger's as shown.</summary>
    public string Copied => Worded is { IsVerbatim: true } ? Message : Shown;

    /// <summary>Whether another problem is this one, wherever in its file each is.</summary>
    public bool SaysWhat(Problem other) => ReferenceEquals(this, other)
        || (Severity == other.Severity && Message == other.Message && Code == other.Code && Path == other.Path && Project == other.Project
            && Link == other.Link && LinkText == other.LinkText && Framework == other.Framework && Unplaced == other.Unplaced);

    /// <summary>The first web address in a message, less the punctuation ending its sentence; null without one.</summary>
    public static Uri? LinkIn(string message) =>
        Address().Match(message) is { Success: true } found
            && Uri.TryCreate(found.Value.TrimEnd('.', ',', ';', ':', ')', ']'), UriKind.Absolute, out Uri? link) ? link : null;

    [GeneratedRegex(@"https?://[^\s""'<>]+")]
    private static partial Regex Address();
}

public enum ProblemSeverity
{
    Error,
    Warning,

    /// <summary>What a language server says of the code that is neither (a suggestion), listed after warnings.</summary>
    Message,
}

/// <summary>How a build ended, as each caller hears it.</summary>
public enum BuildStatus
{
    Succeeded,
    Failed,
    Stopped,

    /// <summary>Not begun: another build was under way, or there was nothing to build.</summary>
    Refused,

    /// <summary>The .NET command line could not be started (no SDK, a folder gone).</summary>
    NotStarted,
}

/// <summary>A build's end and what to tell the person about it, with what it found and its last words: the build's own,
/// whatever the Problems and Build windows show by the time a caller reads them.</summary>
public sealed record BuildOutcome(BuildStatus Status, Words Message)
{
    /// <summary>What a publish said as it began that nobody could be asked about, for an agent's answer (<see cref="PublishRequest.Told"/>).</summary>
    public IReadOnlyList<Words> Told { get; init; } = [];

    public bool Succeeded => Status == BuildStatus.Succeeded;

    /// <summary>The errors and warnings the build reported, each once, as Problems lists them.</summary>
    public IReadOnlyList<Problem> Problems { get; init; } = [];

    /// <summary>The last lines the build wrote.</summary>
    public IReadOnlyList<string> Output { get; init; } = [];

    /// <summary>The folder a publish that succeeded put the app in.</summary>
    public string? Published { get; init; }

    /// <summary>The image a container publish that succeeded made, with its registry where it pushed it.</summary>
    public string? Image { get; init; }
}

/// <summary>What a build does: Build, Rebuild (everything again, nothing taken from the last build) and Clean, and
/// Publish, dotnet publish of one project (<see cref="PublishRequest"/>).</summary>
public enum BuildKind
{
    Build,
    Rebuild,
    Clean,
    Publish,
}

/// <summary>What started a build, which decides whether the Build window opens as it begins.</summary>
public enum BuildCause
{
    /// <summary>Asked for: the Build menu's, the Solution view's, the Build window's Rerun, an agent's.</summary>
    Explicit,

    /// <summary>A run configuration's build before Run, Debug or Profile launches it.</summary>
    BeforeLaunch,

    /// <summary>A test run's, which opens no Build window whatever the settings say.</summary>
    Tests,

    /// <summary>A solution's first, begun as New Solution made it: nobody asked for it, so it opens no Build window either.</summary>
    NewSolution,
}

/// <summary>A build's lines read one after another into its problems, each once it is whole: MSBuild writes every line of a
/// message as a line of its own (<see cref="BuildOutput.Next"/>), and one that begins with empty ones begins at its first
/// words here, as every list of problems shows it.</summary>
public sealed class ProblemReader
{
    /// <summary>Each file the lines named, made canonical once.</summary>
    private readonly Dictionary<string, string> canonical = new(StringComparer.Ordinal);

    /// <summary>The problem the lines read so far may go on with.</summary>
    private Problem? reading;

    /// <summary>Reads a line; the problem the lines before it named, where this one shows it whole.</summary>
    public Problem? Read(string line)
    {
        (Problem? next, bool continued) = BuildOutput.Next(reading, line, canonical);
        Problem? whole = continued ? null : End();
        reading = next;
        return whole;
    }

    /// <summary>The problem the last lines named, no more of it to come, or null.</summary>
    public Problem? End()
    {
        Problem? whole = reading is { } read ? read with { Message = read.Message.Trim() } : null;
        reading = null;
        return whole;
    }

    /// <summary>Every problem lines name, in their order.</summary>
    public static IEnumerable<Problem> All(IEnumerable<string> lines)
    {
        ProblemReader reader = new();
        foreach (string line in lines)
        {
            if (reader.Read(line) is { } problem)
            {
                yield return problem;
            }
        }
        if (reader.End() is { } last)
        {
            yield return last;
        }
    }
}

/// <summary>Reads MSBuild's error and warning lines ("File.cs(12,5): error CS0103: ... [Project.csproj]")
/// out of a build's output.</summary>
public static partial class BuildOutput
{
    /// <summary>The arguments a build, rebuild or clean runs with, ending in <see cref="Tail"/>. A framework given builds a
    /// project for that one alone; <paramref name="configured"/> is what the build configuration chosen gives the target
    /// (<see cref="WorkspaceModel.BuildArgumentsFor"/>).</summary>
    public static IReadOnlyList<string> Arguments(string target, BuildKind kind = BuildKind.Build, string? framework = null, bool windowsTargeting = false,
        string? output = null, IReadOnlyList<string>? configured = null)
    {
        List<string> arguments = kind switch
        {
            BuildKind.Clean => ["clean", target],
            BuildKind.Rebuild => ["build", target, "--no-incremental"],
            _ => ["build", target],
        };
        if (framework is not null)
        {
            arguments.AddRange(["--framework", framework]);
        }
        if (output is not null)
        {
            arguments.AddRange(["--output", output]);
        }
        arguments.AddRange(configured ?? []);
        arguments.AddRange(Tail(windowsTargeting));
        return arguments;
    }

    /// <summary>What ends a build's and a publish's command line: Windows targeting, which builds a WPF or Windows Forms
    /// project off Windows (<see cref="WindowsTargeting(string, IReadOnlyList{ProjectModel})"/>), then no terminal logger
    /// animation, no repeated summary and lines not wrapped, so every problem is one line read once; each left out where the
    /// folder's SDK does not take it (<see cref="TakenBy"/>).</summary>
    public static IReadOnlyList<string> Tail(bool windowsTargeting) =>
        windowsTargeting ? [PropertySwitch.Of(MSBuildNames.EnableWindowsTargeting, "true"), .. LoggerSwitches] : LoggerSwitches;

    /// <summary>The switch of <see cref="MSBuildSwitches"/> that turns MSBuild's terminal logger off.</summary>
    private const string NoTerminalLogger = "-tl:off";

    /// <summary>The switches of <see cref="LoggerSwitches"/> that are MSBuild's own, which the .NET command line passes on.</summary>
    private static readonly string[] MSBuildSwitches = [NoTerminalLogger, "-clp:NoSummary;ForceNoAlign"];

    private static readonly string[] LoggerSwitches = ["--nologo", .. MSBuildSwitches];

    /// <summary>A build's, publish's or clean's command line as the SDK the folder's dotnet runs takes it: a file-based
    /// program's without MSBuild's own switches where that SDK would read its C# file as a project file beside them
    /// (<see cref="Dotnet.ProgramsTakeMSBuildSwitches"/>), so its output has MSBuild's summary; any other without the
    /// terminal logger's switch where that SDK's MSBuild refuses it (<see cref="Dotnet.TakesTerminalLoggerSwitch"/>), else
    /// as it is.</summary>
    public static IReadOnlyList<string> TakenBy(IReadOnlyList<string> arguments, string? sdk)
    {
        string[] untaken = arguments.Count > 1 && Passenger.Host.ProgramFiles.IsProgram(arguments[1]) && !Dotnet.ProgramsTakeMSBuildSwitches(sdk) ? MSBuildSwitches
            : Dotnet.TakesTerminalLoggerSwitch(sdk) ? [] : [NoTerminalLogger];
        return untaken.Length == 0 ? arguments : [.. arguments.Where(argument => !untaken.Contains(argument, StringComparer.Ordinal))];
    }

    /// <summary>Whether a build of a target (the solution, the folder, or one project) needs EnableWindowsTargeting: a
    /// project it builds (the one named and those it references, or every one) is one the project host evaluated with it,
    /// or one not evaluated yet whose file targets Windows off it (<see cref="TargetsWindowsUnread"/>). A global property,
    /// so every project the build reaches has it, which changes nothing for those that need no Windows framework.</summary>
    public static bool WindowsTargeting(string target, IReadOnlyList<ProjectModel> projects)
    {
        Dictionary<string, ProjectModel> byPath = new(PathNames.Comparer);
        foreach (ProjectModel each in projects)
        {
            byPath.TryAdd(each.Path, each);
        }
        if (!byPath.ContainsKey(target))
        {
            return projects.Any(p => p.WindowsTargeting || TargetsWindowsUnread(p));
        }
        HashSet<string> seen = new(PathNames.Comparer);
        Queue<string> next = new([target]);
        while (next.TryDequeue(out string? path))
        {
            if (!seen.Add(path) || !byPath.TryGetValue(path, out ProjectModel? project))
            {
                continue;
            }
            if (project.WindowsTargeting || TargetsWindowsUnread(project))
            {
                return true;
            }
            foreach (string reference in project.ProjectReferences)
            {
                next.Enqueue(reference);
            }
        }
        return false;
    }

    /// <summary>Off Windows, whether a project MSBuild has not evaluated yet (one New Solution made a moment ago) names a
    /// Windows target framework in its file ("net10.0-windows"), as the host would evaluate it with EnableWindowsTargeting.</summary>
    private static bool TargetsWindowsUnread(ProjectModel project)
    {
        if (OperatingSystem.IsWindows() || project.Evaluated is not null)
        {
            return false;
        }
        try
        {
            return WindowsTarget().IsMatch(File.ReadAllText(project.Path));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Unread, it is built as it is: its build says what it lacks.
            return false;
        }
    }

    [GeneratedRegex(@"<TargetFrameworks?>[^<]*-windows", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WindowsTarget();

    /// <summary>The project and assembly a build's line says it made ("  Lib -> /src/Lib/bin/Debug/net10.0/Lib.dll"), or null.</summary>
    public static (string Project, string Path)? Made(string line)
    {
        int arrow = line.IndexOf(" -> ", StringComparison.Ordinal);
        if (arrow < 0)
        {
            return null;
        }
        string project = line[..arrow].Trim();
        string path = line[(arrow + " -> ".Length)..].Trim();
        return project.Length > 0 && System.IO.Path.IsPathFullyQualified(path) ? (project, path) : null;
    }

    /// <summary>The words one of which every line naming a problem has (<see cref="Diagnostic"/>'s severity): any other
    /// line is passed over before the expression reads it.</summary>
    private static readonly SearchValues<string> Severities = SearchValues.Create(["error", "warning"], StringComparison.Ordinal);

    /// <summary>The problem a build's line names, or null.</summary>
    public static Problem? Parse(string line) => Matched(line) is { } match ? Read(match, null) : null;

    /// <summary>A build's line read after the problem the line before it began (null for none): that problem with this
    /// line's text added when the line goes on with its message (<see cref="Continued"/>), else the problem the line
    /// names, or null; each file a problem names made canonical once in <paramref name="canonical"/>, a build's.</summary>
    public static (Problem? Problem, bool Continued) Next(Problem? before, string line, Dictionary<string, string> canonical)
    {
        if (Matched(line) is not { } match)
        {
            return (null, false);
        }
        Problem problem = Read(match, canonical);
        return before is not null && Continued(before, match, problem) is { } longer ? (longer, true) : (problem, false);
    }

    /// <summary>The expression's match of a line naming a problem, or null.</summary>
    private static Match? Matched(string line) =>
        line.AsSpan().ContainsAny(Severities) && Diagnostic().Match(line) is { Success: true } match ? match : null;

    /// <summary>The problem a line's match names, its file made canonical (through <paramref name="canonical"/>, once a
    /// build, when given).</summary>
    private static Problem Read(Match match, Dictionary<string, string>? canonical)
    {
        ProblemSeverity severity = match.Groups["severity"].Value == "error" ? ProblemSeverity.Error : ProblemSeverity.Warning;
        string? path = match.Groups["file"].Value.Trim() is { Length: > 0 } file && NamesFile(file, match) ? file : null;
        // MSBuild names a file as the project or solution it came through spelled it, which may not be the disk's case.
        if (path is not null && System.IO.Path.IsPathFullyQualified(path))
        {
            if (canonical is null)
            {
                path = FoundPaths.Canonical(path);
            }
            else if (canonical.TryGetValue(path, out string? known))
            {
                path = known;
            }
            else
            {
                path = canonical[path] = FoundPaths.Canonical(path);
            }
        }
        int lineNumber = int.TryParse(match.Groups["line"].Value, out int l) ? l - 1 : 0;
        int column = int.TryParse(match.Groups["column"].Value, out int c) ? c - 1 : 0;
        (string? project, string? framework) = match.Groups["project"].Success ? ProjectOf(match.Groups["project"].Value) : (null, null);
        string message = match.Groups["message"].Value.Trim();
        return new Problem(severity, message, match.Groups["code"].Value, path, new TextPosition(lineNumber, column), project)
        {
            Link = Problem.LinkIn(message),
            Framework = framework,
        };
    }

    /// <summary>The project a problem's line names after it, and the framework of the inner build of a multi-targeted one,
    /// as MSBuild writes it (<c>/src/App/App.csproj::TargetFramework=net9.0</c>); no framework for a build of one.</summary>
    private static (string Project, string? Framework) ProjectOf(string named)
    {
        const string Inner = "::TargetFramework=";
        int at = named.IndexOf(Inner, StringComparison.Ordinal);
        return at < 0 ? (System.IO.Path.GetFileNameWithoutExtension(named), null)
            : (System.IO.Path.GetFileNameWithoutExtension(named[..at]), named[(at + Inner.Length)..].Trim() is { Length: > 0 } framework ? framework : null);
    }

    /// <summary>A compiler's message from a build inside an image, as BuildKit writes it ("#12 3.456 /src/Web/Program.cs(3,1):
    /// error CS1002: ..."), its file the workspace's through the image's paths; null for any other line.</summary>
    public static Problem? Parse(string line, Containers.ContainerPaths paths)
    {
        if (Parse(BuildKitStep().Replace(line, string.Empty)) is not { } problem)
        {
            return null;
        }
        return problem.Path is { } path && path.StartsWith('/') && paths.ToHost(path) is { } host ? problem with { Path = FoundPaths.Canonical(host) } : problem;
    }

    [GeneratedRegex(@"^#\d+\s+\d+(?:\.\d+)?\s+")]
    private static partial Regex BuildKitStep();

    /// <summary>The severity of the problem a console's line names (an image's build's with BuildKit's step before it too),
    /// or null; a line holding neither severity's word is passed over without a string made of it.</summary>
    public static ProblemSeverity? SeverityOf(ReadOnlySpan<char> line) =>
        !line.ContainsAny(Severities) ? null
        : Matched(line.ToString()) is not { } match ? null
        : match.Groups["severity"].Value == "error" ? ProblemSeverity.Error : ProblemSeverity.Warning;

    /// <summary>Whether a console's line names an error and says something of it, as the first line of a message that begins with
    /// empty ones does not.</summary>
    public static bool SaysError(ReadOnlySpan<char> line) =>
        line.ContainsAny(Severities) && Matched(line.ToString()) is { } match && match.Groups["severity"].Value == "error" && !string.IsNullOrWhiteSpace(match.Groups["message"].Value);

    /// <summary>Whether a line's origin is a file: one with a place in it, a folder or an extension. A tool's origin
    /// ("CSC", "EXEC", "MSBUILD") is none, its problem the project's.</summary>
    private static bool NamesFile(string origin, Match match) =>
        match.Groups["line"].Success || origin.AsSpan().ContainsAny('/', '\\') || System.IO.Path.HasExtension(origin);

    /// <summary>A XAML compiler's message with the place it repeats at its end (Avalonia's "Line 8, position 6.", WPF's
    /// MarkupCompile's "Line 8 Position 6.") said at another, as the editor counts the file's lines; as it was when it
    /// repeats no such place, or another than <paramref name="was"/> (both from zero).</summary>
    public static string Moved(string message, TextPosition was, TextPosition now) =>
        RepeatedPlace().Replace(message, place =>
            int.TryParse(place.Groups["line"].ValueSpan, out int line) && line == was.Line + 1
                && int.TryParse(place.Groups["column"].ValueSpan, out int column) && column == was.Column + 1
                ? string.Create(CultureInfo.InvariantCulture, $"{place.Groups["word"].Value} {now.Line + 1}{place.Groups["between"].Value}{now.Column + 1}")
                : place.Value);

    /// <summary>An XML reader's or XAML compiler's message without the place it repeats at its end (an XML reader's and
    /// Avalonia's "Line 8, position 6.", WPF's MarkupCompile's "Line 8 Position 6."), which the problem carries.</summary>
    public static string Unplaced(string message)
    {
        int at = message.LastIndexOf(" Line ", StringComparison.Ordinal);
        return at > 0 && message.IndexOf(" position ", at, StringComparison.OrdinalIgnoreCase) > at ? message[..at].TrimEnd() : message;
    }

    [GeneratedRegex(@"\b(?<word>Line) (?<line>\d{1,9})(?<between>,? [Pp]osition )(?<column>\d{1,9})\b")]
    private static partial Regex RepeatedPlace();

    /// <summary>The problem before with this line's text added, when the line goes on with its message: MSBuild writes
    /// each further line of one with the same place, code and project, its text indented past the code (an XAML compiler's
    /// stack trace, NuGet's dependency chains), or whatever it is once the message has an empty line (Aspire's ASPIRE009,
    /// which begins with four): two problems of one code may stand one after the other (NuGet's of two packages), but
    /// neither with an empty line. Null when the line is a problem of its own.</summary>
    private static Problem? Continued(Problem before, Match match, Problem more)
    {
        if (more with { Message = before.Message, Link = before.Link } != before || (match.Groups["gap"].Length < 2 && more.Message.Length > 0 && !HasEmptyLine(before.Message)))
        {
            return null;
        }
        string gap = match.Groups["gap"].Value;
        string message = $"{before.Message}\n{(gap.Length > 1 ? gap[1..] : string.Empty)}{match.Groups["message"].Value.TrimEnd()}";
        return before with { Message = message, Link = Problem.LinkIn(message) };
    }

    /// <summary>Whether a message read so far has a line with nothing on it, its first where it is empty.</summary>
    private static bool HasEmptyLine(string message) => message.Length == 0 || message[0] == '\n' || message[^1] == '\n' || message.Contains("\n\n", StringComparison.Ordinal);

    /// <summary>The location is the parenthesis just before ": error", so the path may hold parentheses of its own
    /// ("Shop (copy)", "C:\Program Files (x86)"); MSBuild's subcategory may stand before the category (Avalonia's XAML
    /// compiler's "Avalonia error AVLN2000"). A line of a message with nothing on it has its project after the
    /// code. An error may have no code (a task's own failure, NuGet's): then the project after it is what tells it from prose.</summary>
    [GeneratedRegex(@"^\s*(?<file>.*?)(?:\((?<line>\d+)(?:,(?<column>\d+))?(?:[-,]\d+)*\))?\s*:\s*(?:[A-Za-z][\w.]*\s+)?(?<severity>error|warning)(?:\s+(?<code>[A-Za-z]+\d+))?\s*:(?<gap>\s*)(?<message>(?!\[[^\]]*[\\/.][^\]]*\]\s*$).*?)(?(code)(?:\s+\[(?<project>[^\]]+)\])?|\s+\[(?<project>[^\]]*[\\/.][^\]]*)\])\s*$")]
    private static partial Regex Diagnostic();
}
