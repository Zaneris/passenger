using System.Globalization;
using System.Text.Json.Serialization;

namespace Passenger.Roslyn.Extension;

// How Passenger gives Roslyn's server its projects, compiled into both: the server loads the projects Passenger names,
// each from what Passenger's project host built of it at design time (Roslyn's own ProjectFileInfo, one a target
// framework), rather than building them itself. A project Passenger names without them, or one the server finds changed
// later, the server asks Passenger for.

public static class ProjectMethods
{
    /// <summary>A notification: <see cref="LoadProjectsParams"/>, the projects to load, after which the server says the
    /// load is complete (workspace/projectInitializationComplete).</summary>
    public const string Load = "passenger/loadProjects";

    /// <summary>A request: <see cref="UnloadProjectsParams"/>, the projects to let go of, answered once it has: true if it
    /// held any of them.</summary>
    public const string Unload = "passenger/unloadProjects";

    /// <summary>A request the server makes of Passenger: <see cref="ProjectInfoParams"/> to <see cref="ProjectInfoResult"/>.</summary>
    public const string Info = "passenger/projectInfo";

    /// <summary>A request the server makes of Passenger before each restore, answered once nothing of Passenger's restores:
    /// <see cref="ServerRestore"/>.</summary>
    public const string Restore = "passenger/restore";

    /// <summary>A notification that a restore asked for (<see cref="Restore"/>) has ended, however it did.</summary>
    public const string RestoreEnded = "passenger/restoreEnded";

    /// <summary>A request a server that has Passenger's loader answers (<see cref="LoaderReady"/>), which a server without
    /// it refuses.</summary>
    public const string Ready = "passenger/projectLoader";

    /// <summary>A notification of files gone from disk, as workspace/didChangeWatchedFiles gives them, which the server takes
    /// as that once the projects holding them as documents have loaded again without them: so it never reads a document's
    /// file that is gone, each such read waiting a second before it gives up.</summary>
    public const string Deleted = "passenger/filesDeleted";

    /// <summary>A notification: <see cref="LooseFilesParams"/>, the files the server may load by itself as file-based programs,
    /// in place of those named before. One is built with the MSBuild files of its own folder, so Passenger names a file only
    /// where that folder is trusted; the server takes any other for a plain file, and every one until it is told.</summary>
    public const string LooseFiles = "passenger/looseFiles";

    /// <summary>The variable naming the folder where the server keeps its copies of the analyzers a project of the
    /// solution builds (Passenger's extension's AnalyzerCopies); unset, it gives each analyzer as built.</summary>
    [IdentifierHome]
    public const string AnalyzerCopiesVariable = "PASSENGER_ANALYZER_COPIES";
}

/// <summary>What Passenger's extension says in the server's log, which a reader of the log finds by these words.</summary>
public static class ServerNotes
{
    /// <summary>The start of the line saying the server's heap was collected and given back once its work stopped.</summary>
    public const string Collected = "Collected once its work stopped";
}

/// <summary>The projects to load (or load again), in order, the solution they are of, and the global properties a restore
/// the server runs from then on is given (the folder's build configuration: none for the one MSBuild takes given none;
/// null leaving them as they were).</summary>
public sealed record LoadProjectsParams(
    [property: JsonPropertyName("projects")] IReadOnlyList<ProjectToOpen> Projects,
    [property: JsonPropertyName("solution")] string? Solution,
    [property: JsonPropertyName("restore")] IReadOnlyDictionary<string, string>? Restore = null);

/// <summary>A restore of the server's own, by the number it gives each, and the projects due; none as it says one has ended.</summary>
public sealed record ServerRestore([property: JsonPropertyName("number")] int Number, [property: JsonPropertyName("due")] IReadOnlyList<string>? Due = null);

/// <summary>Passenger's answer to it: what stands for the solution in its restore, null for the solution itself; the solution's projects
/// that its configuration doesn't build, as MSBuild reads it, which that restore passes over; and what restores those of them
/// due, null where each is restored alone; whether a feed can't be reached now, and whether NuGet's look for known vulnerabilities is
/// left out as none that it asks can be (<see cref="Unreached"/>).</summary>
public sealed record RestoreTurn([property: JsonPropertyName("solution")] string? Solution, [property: JsonPropertyName("leftOut")] IReadOnlyList<string> LeftOut,
    [property: JsonPropertyName("together")] string? Together, [property: JsonPropertyName("away")] bool Away = false, [property: JsonPropertyName("unchecked")] bool Unchecked = false)
{
    /// <summary>What a restore's environment holds while a feed can't be reached: each request tried once, where NuGet tries six times with a
    /// second between; and, <paramref name="unaudited"/>, no look for known vulnerabilities, which asks feeds that can't answer though
    /// every package is there. Passenger's restores and the server's take the same, as NuGet restores anew what was restored
    /// under other settings.</summary>
    public static IReadOnlyDictionary<string, string> Unreached(bool unaudited)
    {
        Dictionary<string, string> holds = new() { ["NUGET_ENHANCED_MAX_NETWORK_TRY_COUNT"] = "1" };
        if (unaudited)
        {
            holds["NuGetAudit"] = "false";
        }
        return holds;
    }
}

/// <summary>The projects the server is to hold no longer; one it does not hold is nothing to do.</summary>
public sealed record UnloadProjectsParams([property: JsonPropertyName("projects")] IReadOnlyList<string> Projects);

/// <summary>Every file the server may load by itself, whole paths (<see cref="ProjectMethods.LooseFiles"/>).</summary>
public sealed record LooseFilesParams([property: JsonPropertyName("files")] IReadOnlyList<string> Files);

/// <summary>A project and, when Passenger has them, its design-time builds (a JSON array of Roslyn's ProjectFileInfo) and
/// what they logged.</summary>
public sealed record ProjectToOpen(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("infos")] string? Infos,
    [property: JsonPropertyName("diagnostics")] IReadOnlyList<ProjectDiagnostic>? Diagnostics = null);

public sealed record ProjectInfoParams([property: JsonPropertyName("path")] string Path);

/// <summary>A project's design-time builds and what they logged, or why there are none.</summary>
public sealed record ProjectInfoResult(
    [property: JsonPropertyName("infos")] string? Infos,
    [property: JsonPropertyName("problem")] string? Problem,
    [property: JsonPropertyName("diagnostics")] IReadOnlyList<ProjectDiagnostic>? Diagnostics = null);

/// <summary>An error or warning a project's design-time build logged: an error leaves the project unloaded, but one the
/// project's last restore logged (<see cref="Restored"/>), which the server takes as a warning, its message begun with
/// <see cref="LastRestoreFailed"/>, so it loads the project and restores it as it does any other. Its code (NU1101,
/// MSB4025) and its line and column, counted from 1, where MSBuild gave them (0 for none), in the project's file or in
/// <paramref name="File"/>, another its words name. One of a package gone since the last restore
/// (<see cref="PackageGone"/>) the server takes as a warning too: it has the project restored again, and says which of
/// the two it is (<see cref="ToRestore"/>, <see cref="PackagesGone"/>).</summary>
public sealed record ProjectDiagnostic(
    [property: JsonPropertyName("error")] bool Error,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("project")] string Project,
    [property: JsonPropertyName("restored")] bool Restored = false,
    [property: JsonPropertyName("code")] string? Code = null,
    [property: JsonPropertyName("line")] int Line = 0,
    [property: JsonPropertyName("column")] int Column = 0,
    [property: JsonPropertyName("file")] string? File = null,
    [property: JsonPropertyName("packageGone")] bool PackageGone = false)
{
    /// <summary>What begins the part of <see cref="Logged"/>'s brackets naming another file, its path escaped as a URI's
    /// data is, so it holds no space.</summary>
    private const string FilePart = "file:";

    /// <summary>What begins the warning the server logs for an error of the project's last restore, by which the client
    /// reads it as that error.</summary>
    public const string LastRestoreFailed = "The project's last restore failed: ";

    /// <summary>What begins the one warning the server logs for a project whose packages are gone that it restores once the
    /// batch loading it ends, then loads again: the error after it is none yet.</summary>
    public const string ToRestore = "The project's packages are to be restored: ";

    /// <summary>What begins the warning the server logs for a package gone that no restore is to bring: one that ran has not,
    /// or the server restores nothing.</summary>
    public const string PackagesGone = "The project's packages are gone: ";

    /// <summary>What the server logs of it: its message after its code, place and other file in brackets where it has any
    /// ("[NU1101 12,5] ", "[2,1 file:%2Fs%2FA.feature] "), which <see cref="Read"/> takes back, an error of the last restore
    /// begun with <see cref="LastRestoreFailed"/> and one of a package gone with <see cref="PackagesGone"/>.</summary>
    public string Logged
    {
        get
        {
            string[] parts = [.. (Code is { Length: > 0 } code ? [code] : Array.Empty<string>()),
                .. (Line > 0 ? [string.Create(CultureInfo.InvariantCulture, $"{Line},{Math.Max(Column, 1)}")] : Array.Empty<string>()),
                .. (File is { Length: > 0 } file ? [FilePart + Uri.EscapeDataString(file)] : Array.Empty<string>())];
            return (Error && Restored ? LastRestoreFailed : Error && PackageGone ? PackagesGone : string.Empty) + (parts.Length == 0 ? string.Empty : $"[{string.Join(' ', parts)}] ") + Message;
        }
    }

    /// <summary>The code, place and other file a logged message begins with (<see cref="Logged"/>, less its
    /// <see cref="LastRestoreFailed"/> or <see cref="PackagesGone"/>) and its words after them; none for a message that begins with none.</summary>
    public static (string? Code, int Line, int Column, string? File, string Message) Read(string logged)
    {
        int end = logged.StartsWith('[') ? logged.IndexOf("] ", StringComparison.Ordinal) : -1;
        string[] parts = end < 0 ? [] : logged[1..end].Split(' ');
        string? code = null;
        int line = 0;
        int column = 0;
        string? file = null;
        foreach (string part in parts)
        {
            int comma = part.IndexOf(',');
            if (file is null && part.StartsWith(FilePart, StringComparison.Ordinal) && part.Length > FilePart.Length)
            {
                file = Uri.UnescapeDataString(part[FilePart.Length..]);
            }
            else if (file is null && line == 0 && comma > 0 && int.TryParse(part.AsSpan(0, comma), NumberStyles.None, CultureInfo.InvariantCulture, out int at) && at > 0
                && int.TryParse(part.AsSpan(comma + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int on) && on > 0)
            {
                (line, column) = (at, on);
            }
            else if (file is null && code is null && line == 0 && part.Length > 1 && char.IsAsciiLetter(part[0]) && char.IsAsciiDigit(part[^1]) && part.All(char.IsAsciiLetterOrDigit))
            {
                code = part;
            }
            else
            {
                return (null, 0, 0, null, logged);
            }
        }
        return parts.Length == 0 ? (null, 0, 0, null, logged) : (code, line, column, file, logged[(end + 2)..]);
    }
}

/// <summary>A server's answer that it has Passenger's loader: the words its log says a project's load ended in when the load
/// met no problem, with <c>{0}</c> where the project's path goes, and a batch of loads ended in, with <c>{0}</c> its count
/// and <c>{1}</c> its time, each in its own language; those of a restore it runs (<see cref="RestoreWords"/>); and its title for a
/// load's work, with <c>{0}</c> how many projects it was asked for.</summary>
public sealed record LoaderReady([property: JsonPropertyName("loaded")] string Loaded, [property: JsonPropertyName("batch")] string? Batch = null)
{
    [JsonPropertyName("restore")]
    public RestoreWords? Restore { get; init; }

    [JsonPropertyName("loading")]
    public string? Loading { get; init; }
}

/// <summary>The words a server's log and progress say a restore in, in its own language: its work's title; the stage each
/// path's restore is said under (<c>{0}</c> the file's name), before ": " and each line of it; its start and its failure,
/// each with <c>{0}</c> the path restored; and its end.</summary>
public sealed record RestoreWords(
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("stage")] string Stage,
    [property: JsonPropertyName("running")] string Running,
    [property: JsonPropertyName("failed")] string Failed,
    [property: JsonPropertyName("complete")] string Complete);
