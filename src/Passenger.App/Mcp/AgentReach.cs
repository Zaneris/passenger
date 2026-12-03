using System.Collections.Concurrent;
using Passenger.App.CSharp;
using Passenger.App.MSBuild;
using Passenger.App.Packages;
using Passenger.App.Web;
using Passenger.App.Workspace;
using Passenger.App.Xaml;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.App.Mcp;

/// <summary>What of the disk an agent's tools reach, every path a tool takes asked here: the folder open in the window and
/// the folders its trusted solution and AppHosts reach beside it (<see cref="ProjectSession.Reached"/>), to read and change; and only
/// to read, what Go to Declaration leads to outside them, each read-only in the editor: a package's file in a folder an
/// evaluation names, an MSBuild file the .NET SDK installed, and the copies made to be read (a source generator's code, a
/// library's code the C# language server or Passenger decompiled or took from its symbols, a stylesheet a page links). A
/// path is canonical (<see cref="PathNames.Canonical"/>), so one through a link out of the folder is where it leads.</summary>
public static class AgentReach
{
    /// <summary>The files Passenger wrote for an agent's call, by canonical path, each with the text it held before the first
    /// of them (empty where it held none, or more than <see cref="MostHeld"/>), until written again outside one (the person's
    /// save) or opened by the person: what a solution or an AppHost's source names beside the folder reaches no further than
    /// before (<see cref="ProjectSession.Reached"/>), nor does an agent connect what it wrote into a file DB Deck finds
    /// connections in (<see cref="WroteAnew"/>).</summary>
    private static readonly ConcurrentDictionary<string, string> Written = new(PathNames.Comparer);

    /// <summary>The longest file whose text before an agent's first write is kept, a settings file's many times over.</summary>
    private const long MostHeld = 1024 * 1024;

    static AgentReach() => FileText.Writing += path =>
    {
        if (AgentCall.Current is null && Written.IsEmpty)
        {
            return;
        }
        string canonical = PathNames.Canonical(path);
        if (AgentCall.Current is not null)
        {
            Written.GetOrAdd(canonical, Held);
        }
        else
        {
            Written.TryRemove(canonical, out _);
        }
    };

    /// <summary>A file's text as it is before an agent's call writes it; empty where there is none or too much.</summary>
    private static string Held(string path)
    {
        try
        {
            return FileKinds.Of(path) is null or FileKind.File && new FileInfo(path) is { Exists: true, Length: <= MostHeld } && FileText.Load(path) is { } held ? held.Text : string.Empty;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }

    /// <summary>Whether an agent's call wrote a file (a canonical path) since the person last wrote or opened it.</summary>
    public static bool WroteFor(string path) => Written.ContainsKey(path);

    /// <summary>Whether an agent's call wrote <paramref name="value"/> anew into any of <paramref name="places"/> (canonical
    /// paths), or a file in one that is a folder, since the person last wrote it: the file holds it no longer as it held it
    /// before, as written or as JSON writes it.</summary>
    public static bool WroteAnew(string value, IReadOnlyList<string> places) => places.Count > 0
        && Written.Any(written => places.Any(place => PathNames.Within(written.Key, place)) && !(value.Length > 0 && (written.Value.Contains(value, StringComparison.Ordinal)
            || written.Value.Contains(System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping.Encode(value), StringComparison.Ordinal))));

    /// <summary>A solution or filter the person opened (a canonical path): what it names is theirs to reach from now on, as
    /// it would be in a Passenger started anew.</summary>
    public static void Opened(string path) => Written.TryRemove(path, out _);

    /// <summary>Whether a file or folder (a canonical path) is what a C# language server wrote for Go to Declaration of a
    /// library's symbol (its metadata as code, decompiled, or its source from its PDB or Source Link): under its MetadataAsSource
    /// in its own temporary folder (<see cref="RoslynServerFolder.TemporaryOf"/>), else in Passenger's own, made the person's
    /// own (<see cref="UserTemporary.Own"/>); never where that is not theirs (a link, another user's folder on a shared /tmp).</summary>
    public static bool IsServerStub(string path) => Stubs.Value switch
    {
        (string temporaries, true) => PathNames.Relative(path, temporaries)?.Split('/') is [_, ServerStubs, _, ..],
        (string stubs, false) => PathNames.IsUnder(path, stubs),
        _ => false,
    };

    /// <summary>The folder a server writes its library code in, in its temporary folder.</summary>
    private const string ServerStubs = MetadataAsSource.Folder;

    /// <summary>The folder of the servers' own temporary folders, or where there is none, Passenger's own temporary folder's
    /// MetadataAsSource; null where it is not the person's own.</summary>
    private static readonly Lazy<(string Folder, bool EachServer)?> Stubs = new(() =>
    {
        try
        {
            return RoslynServerFolder.Temporaries(CSharpService.ServerCache) is { } temporaries
                ? (PathNames.Canonical(temporaries), true)
                : (PathNames.Canonical(UserTemporary.Own(Path.Combine(Path.GetTempPath(), ServerStubs))), false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    });

    /// <summary>Whether an agent may change a file or folder (a canonical path): only the open folder's, and those of the
    /// folders its trusted solution and AppHosts reach (<paramref name="reached"/>), but one read-only by where it lies (a
    /// package folder's inside them, <see cref="ReadOnlyFiles"/>).</summary>
    public static bool Changes(string path, string? folder, IReadOnlyList<string> reached) => Within(path, folder, reached) && !ReadOnlyFiles.Holds(path);

    /// <summary>Whether an agent may read a file or folder (a canonical path): those of the folders it may change, and the
    /// files outside them made or installed to be read.</summary>
    public static bool Reads(string path, string? folder, IReadOnlyList<string> reached) => Within(path, folder, reached) || PackageFolders.Holds(path) || MSBuildFiles.IsInstalled(path)
        || GeneratedCode.IsCopy(path) || RemoteStylesheets.IsCopy(path) || LibrarySources.Holds(path)
        || IsServerStub(path);

    /// <summary>Whether a file or folder (a canonical path) is the open folder's or of the folders its trusted solution and
    /// AppHosts reach.</summary>
    private static bool Within(string path, string? folder, IReadOnlyList<string> reached) =>
        folder is not null && PathNames.Within(path, folder) || reached.Any(r => PathNames.Within(path, r));
}
