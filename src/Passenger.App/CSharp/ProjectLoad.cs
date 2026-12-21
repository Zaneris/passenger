using System.Text.RegularExpressions;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Workspace;

namespace Passenger.App.CSharp;

/// <summary>What the language server says to the person, or the IDE says of its load, for the status bar: its words,
/// whether they are an error or a warning (null for neither), and the project load problem they name, which Problems'
/// Toolset, Environment lists.</summary>
public sealed record ServerSaid(Words Text, ProblemSeverity? Severity, ProjectLoadProblem? Problem = null);

/// <summary>A warning or error the language server met loading a project (a package with a known vulnerability, an SDK
/// that cannot be found): the project file, canonical, and what MSBuild or NuGet said, less its repeat of the
/// file.</summary>
public sealed record ProjectLoadProblem(string Project, ProblemSeverity Severity, string Message)
{
    /// <summary>Whether it was met restoring the project's packages, once a load had taken the project in, or is an error of
    /// the project's last restore its load read again; else met loading it.</summary>
    public bool Restoring { get; init; }

    /// <summary>Whether the load it was met in took in nothing of the project, as the server takes nothing of a load that
    /// met an error: an error met loading, not restoring.</summary>
    public bool FailedLoad => Severity == ProblemSeverity.Error && !Restoring;

    /// <summary>Whether it is a package the project's last restore brought that is in no package folder any more, met by a load
    /// no restore is to follow: one that ran has not brought it again.</summary>
    public bool PackagesGone { get; init; }

    /// <summary>What it says in each reader's language where Passenger said it (a restore that failed, a folder MSBuild
    /// cannot write), the server's or MSBuild's words inside; <see cref="Message"/> is then its English. Null for the
    /// server's own words.</summary>
    public Words? Worded { get; init; }

    /// <summary>What it says, in each reader's language where Passenger said it.</summary>
    public Words Said => Worded ?? Words.Verbatim(Message);

    /// <summary>The code MSBuild or NuGet gives it (NU1101, MSB4025), else null.</summary>
    public string? Code { get; init; }

    /// <summary>Where MSBuild placed it in the file of the project it is listed under, or in <see cref="File"/>, its line and
    /// column counted from 1; 0 where it named none.</summary>
    public int Line { get; init; }

    public int Column { get; init; }

    /// <summary>Another file its words name, where MSBuild placed it (a .feature a generator read, a referenced project's
    /// file), canonical; null where it is in the project's own file.</summary>
    public string? File { get; init; }

    /// <summary>What MSBuild or NuGet said of it, in their words, without Passenger's own about it ("Last restore failed: "),
    /// a line apiece for each error a restore said with the same code: by which one restore's failure said twice is listed once.</summary>
    public string? Told { get; init; }

    /// <summary>The project file its words name, where that is another than <see cref="Project"/> (a restore of the solution
    /// failing for one of its projects), canonical; null where it is that one.</summary>
    public string? Under { get; init; }

    /// <summary>The project it is listed under: the one its words name, else the one whose load or restore met it.</summary>
    public string Listed => Under ?? Project;

    /// <summary>Whether the language server's own restore said it as that failed (<see cref="RestoreReports"/>), where a
    /// load met the rest.</summary>
    public bool RestoreSaid { get; init; }
}

/// <summary>The project Roslyn's server makes for the C# files no project of the folder holds (one opened before its project
/// loads, or outside every project): <c>Canonical.csproj</c> in a folder of its own under the temp folder's
/// <c>roslyn-canonical-misc</c>, restored as it is made. The server's own detail, never shown or logged as the person's.</summary>
internal static class CanonicalProject
{
    private const string FileName = "Canonical.csproj";

    private const string Folder = "roslyn-canonical-misc";

    /// <summary>Whether what the server logged names it, by its path.</summary>
    public static bool IsAbout(string logged) =>
        logged.Contains(Folder, StringComparison.Ordinal) && logged.Contains(FileName, StringComparison.Ordinal);

    /// <summary>Whether the server's words name it: by its path, or by its file name alone (a restore's progress) unless a
    /// project of the folder has that name.</summary>
    public static bool IsNamedIn(string text, IEnumerable<string> projects) =>
        IsAbout(text) || (text.Contains(FileName, StringComparison.Ordinal) && !projects.Contains(FileName, StringComparer.OrdinalIgnoreCase));
}

/// <summary>What a line of the server's project system says of a load.</summary>
internal enum LoadReportKind
{
    /// <summary>A warning or error of a project's load.</summary>
    Problem,

    /// <summary>A project loaded with neither.</summary>
    Loaded,

    /// <summary>A project loaded without its packages, gone from the package folders since its last restore: the server
    /// restores it once the batch has ended and loads it again, which says what it then loads with; until then it counts as
    /// loading still.</summary>
    ToRestore,

    /// <summary>The server finished loading (or reloading) every project it was loading.</summary>
    BatchEnded,

    /// <summary>A restore's failure (<see cref="RestoreReports"/>), its project's errors: the server restores once the batch
    /// that loaded the project has ended, so no batch's end follows to say it.</summary>
    RestoreFailed,

    /// <summary>A restore of the person's projects the server runs once a batch ended began (not of its own project), of the
    /// project or solution it names.</summary>
    Restoring,

    /// <summary>A restore the server ran once a batch ended finished: the projects it restored load again once the files it
    /// wrote are heard, a batch whose end follows.</summary>
    Restored,
}

/// <summary>A line Roslyn's project system logs as it loads projects: "Warning while loading P: message" and "Error while
/// loading P: message" (its kind and path its own, the message MSBuild's or NuGet's), "Successfully completed load of P"
/// when there were none, "Completed (re)load of N project(s) in T" at a batch's end, and a restore's start and end. All
/// but the first are the server's resources, in the language it speaks, read through its loader's <see cref="LoaderWords"/>
/// (English without them).</summary>
internal sealed partial record LoadReport(LoadReportKind Kind, ProjectLoadProblem? Problem, string? Project)
{
    /// <summary>The report a logged line is, its path canonical (read on the server's thread, where the file system may be
    /// asked), a project's load, a batch's end and a restore's start and end in the server's <paramref name="words"/> where
    /// its loader says them, else in English; null for any other line, and for one of the server's own project (<see
    /// cref="CanonicalProject"/>).</summary>
    public static LoadReport? Read(string logged, LoaderWords? words = null)
    {
        if (CanonicalProject.IsAbout(logged))
        {
            return null;
        }
        if (ProblemLine().Match(logged) is { Success: true } problem)
        {
            string given = problem.Groups["path"].Value;
            string message = problem.Groups["message"].Value.Trim();
            // MSBuild ends an error with the project it came from, which the line has named already.
            if (message.EndsWith(given, StringComparison.Ordinal))
            {
                message = message[..^given.Length].TrimEnd();
            }
            message = Spaces().Replace(message, " ");
            if (message.StartsWith(ProjectDiagnostic.ToRestore, StringComparison.Ordinal))
            {
                return new LoadReport(LoadReportKind.ToRestore, null, PathNames.Canonical(given));
            }
            bool lastRestore = message.StartsWith(ProjectDiagnostic.LastRestoreFailed, StringComparison.Ordinal);
            bool gone = message.StartsWith(ProjectDiagnostic.PackagesGone, StringComparison.Ordinal);
            (string? code, int line, int column, string? file, string said) = ProjectDiagnostic.Read(lastRestore ? message[ProjectDiagnostic.LastRestoreFailed.Length..]
                : gone ? message[ProjectDiagnostic.PackagesGone.Length..] : message);
            if (lastRestore || gone)
            {
                // An error of the project's last restore, or a package it left gone, given the server as a warning so it loads the project.
                Words failed = AssistWords.LastRestoreFailed(Words.Verbatim(said));
                return new LoadReport(LoadReportKind.Problem, new ProjectLoadProblem(PathNames.Canonical(given), ProblemSeverity.Error, failed.English)
                {
                    Restoring = true, PackagesGone = gone, Worded = failed, Code = code, Line = line, Column = column, File = file, Told = said,
                }, null);
            }
            ProblemSeverity severity = problem.Groups["kind"].Value == "Error" ? ProblemSeverity.Error : ProblemSeverity.Warning;
            return new LoadReport(LoadReportKind.Problem, new ProjectLoadProblem(PathNames.Canonical(given), severity, said)
            {
                Code = code, Line = line, Column = column, File = file, Told = said,
            }, null);
        }
        if (words?.Loaded(logged) is { } project)
        {
            return new LoadReport(LoadReportKind.Loaded, null, PathNames.Canonical(project.Trim()));
        }
        if (LoadedLine().Match(logged) is { Success: true } loaded)
        {
            return new LoadReport(LoadReportKind.Loaded, null, PathNames.Canonical(loaded.Groups["path"].Value.Trim()));
        }
        if ((words?.Restoring(logged) is { } staged ? words.RestoreBegun(staged.Said) : null) is { } begun)
        {
            return new LoadReport(LoadReportKind.Restoring, null, PathNames.Canonical(begun.Trim()));
        }
        if (RestoringLine().Match(logged) is { Success: true } restoring)
        {
            return new LoadReport(LoadReportKind.Restoring, null, PathNames.Canonical(restoring.Groups["path"].Value.Trim()));
        }
        if (words?.EndsRestore(logged) == true || RestoredLine().IsMatch(logged))
        {
            return new LoadReport(LoadReportKind.Restored, null, null);
        }
        return words?.EndsBatch(logged) == true || BatchLine().IsMatch(logged) ? new LoadReport(LoadReportKind.BatchEnded, null, null) : null;
    }

    [GeneratedRegex(@"^\s*(?:\[[^\]]*\]\s*)*(?<kind>Warning|Error) while loading (?<path>.+?\.(?:[A-Za-z]+proj|cs)): (?<message>[\s\S]*)$")]
    private static partial Regex ProblemLine();

    [GeneratedRegex(@"^\s*(?:\[[^\]]*\]\s*)*Successfully completed load of (?<path>.+?\.(?:[A-Za-z]+proj|cs))\s*$")]
    private static partial Regex LoadedLine();

    [GeneratedRegex(@"^\s*(?:\[[^\]]*\]\s*)*Completed \(re\)load of \d+ project\(s\)")]
    private static partial Regex BatchLine();

    [GeneratedRegex(@"^\s*(?:\[[^\]]*\]\s*)*Restoring .+?: Running dotnet restore on (?<path>.+)$")]
    private static partial Regex RestoringLine();

    [GeneratedRegex(@"^\s*(?:\[[^\]]*\]\s*)*Restore complete\s*$")]
    private static partial Regex RestoredLine();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}

/// <summary>What Roslyn's server logs of a restore it runs as it loads, each line said under "Restoring App.csproj: ": the
/// start ("Running dotnet restore on PATH"), dotnet restore's output, and "Failed to run restore on PATH" when it failed. A
/// restore that fails before it writes a project's assets (a nuget.config that does not read) leaves no load to report
/// its errors, so they are read here: MSBuild's and NuGet's errors, each with its code, by the project each names, else
/// the path restored, each a report naming that path, listed under the project file its line begins with where that is
/// another (<see cref="ProjectLoadProblem.Under"/>), those with the same code joined. The server's resources in the language it
/// speaks, as <see cref="LoadReport"/>'s; heard on the server's thread.</summary>
internal sealed partial class RestoreReports
{
    private readonly Lock gate = new();

    /// <summary>The errors each restore under way has said, by the name its lines are said under, under <see cref="gate"/>.</summary>
    private readonly Dictionary<string, List<RestoreError>> errors = new(StringComparer.Ordinal);

    /// <summary>An error line of a restore: the project or solution its bracket names, the project file it begins with and its
    /// place there, its code and its words.</summary>
    private sealed record RestoreError(string? Project, string? Origin, int Line, int Column, string? Code, string Message);

    /// <summary>The reports a logged line ends a failed restore with, one per project and code, each naming the path restored, the
    /// errors' words as <paramref name="shown"/> shows them in what the person reads; none for any other line, and none of the
    /// server's own project (<see cref="CanonicalProject"/>).</summary>
    public IReadOnlyList<LoadReport> Hear(string logged, Func<string, string> shown, LoaderWords? words = null)
    {
        (string Restoring, string Said)? heard = words?.Restoring(logged)
            ?? (StageLine().Match(logged) is { Success: true } line ? (line.Groups["name"].Value, line.Groups["output"].Value) : null);
        if (heard is not { } staged)
        {
            return [];
        }
        string stage = staged.Restoring;
        string output = staged.Said;
        lock (gate)
        {
            if (words?.RestoreBegun(output) is not null || BeganLine().IsMatch(output))
            {
                errors.Remove(stage);
                return [];
            }
            if (ErrorLine().Match(output) is { Success: true } error)
            {
                if (!errors.TryGetValue(stage, out List<RestoreError>? said))
                {
                    errors[stage] = said = [];
                }
                string? project = error.Groups["project"].Success ? error.Groups["project"].Value.Trim() : null;
                Match origin = Origin().Match(error.Groups["origin"].Value.Trim());
                string? named = origin.Success && Path.IsPathRooted(origin.Groups["file"].Value) ? origin.Groups["file"].Value : null;
                RestoreError read = new(project, named, origin.Groups["line"].Success ? int.Parse(origin.Groups["line"].Value, System.Globalization.CultureInfo.InvariantCulture) : 0,
                    origin.Groups["column"].Success ? int.Parse(origin.Groups["column"].Value, System.Globalization.CultureInfo.InvariantCulture) : 0,
                    error.Groups["code"].Value is { Length: > 0 } code ? code : null, Spaces().Replace(error.Groups["message"].Value, " ").Trim());
                if (!said.Contains(read))
                {
                    said.Add(read);
                }
                return [];
            }
            if ((words?.RestoreFailed(output) ?? (FailedLine().Match(output) is { Success: true } failed ? failed.Groups["path"].Value : null))?.Trim() is not { } restored)
            {
                return [];
            }
            errors.Remove(stage, out List<RestoreError>? gone);
            List<RestoreError> each = gone is { Count: > 0 } ? gone : [new RestoreError(restored, null, 0, 0, null, string.Empty)];
            // MSBuild writes a message of several lines a line apiece, each after the same origin and code: one error, joined.
            return [.. each.Where(e => !CanonicalProject.IsAbout(e.Project ?? restored)).GroupBy(e => (e.Project, e.Origin, e.Line, e.Column, e.Code)).Select(e =>
            {
                RestoreError first = e.First();
                string[] lines = [.. e.Select(l => l.Message).Where(m => m.Length > 0)];
                string? said = lines.Length == 0 ? null : string.Join(" ", lines);
                string blamed = PathNames.Canonical(first.Project ?? restored);
                string? under = first.Origin is { } origin && !PathNames.Same(origin, blamed) && !CanonicalProject.IsAbout(origin) ? PathNames.Canonical(origin) : null;
                return new LoadReport(LoadReportKind.RestoreFailed, new ProjectLoadProblem(blamed, ProblemSeverity.Error, Failed(said).English)
                {
                    Restoring = true, RestoreSaid = true, Worded = Failed(said is null ? null : shown(said)), Code = first.Code, Told = lines.Length == 0 ? null : string.Join('\n', lines),
                    Under = under, Line = first.Origin is not null ? first.Line : 0, Column = first.Origin is not null ? first.Column : 0,
                }, PathNames.Canonical(restored));
            })];

            // What NuGet or MSBuild said of it, else that nothing was.
            static Words Failed(string? said) => AssistWords.RestoreFailed(said is null ? AssistWords.RestoreEndedUnsaid : Words.Verbatim(said));
        }
    }

    [GeneratedRegex(@"^\s*(?:\[[^\]]*\]\s*)*Restoring (?<name>.+?): (?<output>.*)$", RegexOptions.Singleline)]
    private static partial Regex StageLine();

    [GeneratedRegex(@"^Running dotnet restore on ")]
    private static partial Regex BeganLine();

    [GeneratedRegex(@"^Failed to run restore on (?<path>.+)$", RegexOptions.Singleline)]
    private static partial Regex FailedLine();

    /// <summary>MSBuild's error line: "ORIGIN: error CODE: MESSAGE [PROJECT]", its code and project each left out at times; the
    /// project a project's or solution's file (and the framework built), never brackets of NuGet's own message ("[ Nearest
    /// version: 1.1.0 ]").</summary>
    [GeneratedRegex(@"^(?<origin>.*?):\s*error\s*(?<code>[A-Za-z]*\d*)\s*:\s*(?<message>.*?)(?:\s*\[(?<project>[^\[\]]+?\.(?:[A-Za-z]+proj|slnx?|slnf|cs))(?:::[^\[\]]*)?\])?\s*$", RegexOptions.Singleline)]
    private static partial Regex ErrorLine();

    /// <summary>An error line's origin where it is a project's file, with the place in it MSBuild names ("Web.csproj(12,5)").</summary>
    [GeneratedRegex(@"^(?<file>.+?\.[A-Za-z]+proj)(?:\((?<line>\d+)(?:,(?<column>\d+))?(?:,\d+,\d+)?\))?$")]
    private static partial Regex Origin();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}

/// <summary>The folder a project's load or restore error blames that this user cannot write
/// (<see cref="UnwritableFolders"/>), asked of the system by the folder's mode on macOS and Linux, on the server's thread;
/// Windows, whose folders' read-only mark keeps no one from writing, is not asked.</summary>
internal static class FolderAccess
{
    /// <summary>The folder a project's error blames, canonical, or null for none; a folder under the open one counts as the
    /// project's own.</summary>
    public static string? Unwritable(ProjectLoadProblem problem, string? folder) =>
        !OperatingSystem.IsWindows() && UnwritableFolders.Of(problem.Message, problem.Project, folder, Directory.Exists, at => Libc.Access(at, Libc.MayWrite) == 0) is { } found
            ? PathNames.Canonical(found)
            : null;
}
