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
    /// <summary>The files Passenger wrote for an agent's call, and those an agent's terminal command changed (<see cref="Heard"/>),
    /// by canonical path, each with the text it held before (empty where none, more than <see cref="MostHeld"/>, or not read
    /// before the command), until written outside one (the person's save) or opened by the person: what a solution or an
    /// AppHost's source names beside the folder reaches no further than before (<see cref="ProjectSession.Reached"/>), nor
    /// does an agent connect what it wrote into a file DB Deck finds connections in (<see cref="WroteAnew"/>).</summary>
    private static readonly ConcurrentDictionary<string, string> Written = new(PathNames.Comparer);

    /// <summary>The agents' terminal commands running, or ended within <see cref="WatchedTree.DropReach"/>, whose folder's
    /// changes heard meanwhile are theirs; under <see cref="CommandsGate"/>.</summary>
    private static readonly List<TerminalCommand> Commands = [];

    /// <summary>The files the person saved while a command ran, whose change the watcher hears as theirs once; under <see cref="CommandsGate"/>.</summary>
    private static readonly HashSet<string> PersonsSaves = new(PathNames.Comparer);

    private static readonly Lock CommandsGate = new();

    /// <summary>How many of <see cref="Commands"/> there are, read without the gate.</summary>
    private static int commanding;

    /// <summary>The longest file whose text before an agent's first write is kept, a settings file's many times over.</summary>
    private const long MostHeld = 1024 * 1024;

    static AgentReach() => FileText.Writing += path =>
    {
        if (AgentCall.Current is null && Written.IsEmpty && Volatile.Read(ref commanding) == 0)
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
            PersonSaved(canonical);
        }
    };

    /// <summary>An agent's command typed into a terminal in <paramref name="folder"/> (a canonical path), the text and stamp of
    /// each file <paramref name="held"/> names (those DB Deck finds connections in) read first, off the window's thread: what
    /// the folder's watcher hears changed from now until a moment after it is ended (disposed) is the agent's, and as it
    /// ends, each of those files it changed, however late the watcher hears it.</summary>
    public static async Task<IAsyncDisposable> CommandAsync(string folder, Func<IEnumerable<string>> held, CancellationToken cancel)
    {
        Dictionary<string, (string Text, FileStamp? Stamp)> before = await BackgroundWork.Run(
            () => held().Distinct(PathNames.Comparer).ToDictionary(file => file, file => (Held(file), FileStamp.Of(file)), PathNames.Comparer), cancel);
        TerminalCommand command = new(folder, before);
        lock (CommandsGate)
        {
            Commands.Add(command);
            commanding = Commands.Count;
        }
        return command;
    }

    /// <summary>What the open folder's watcher heard changed, canonical paths under <paramref name="folder"/>: each is written
    /// for an agent where an agent's command ran there meanwhile (<see cref="CommandAsync"/>), as far as the watcher can tell,
    /// but a save of the person's own heard.</summary>
    public static void Heard(string folder, IEnumerable<string> paths)
    {
        TerminalCommand[] running;
        lock (CommandsGate)
        {
            Commands.RemoveAll(c => c.Over);
            commanding = Commands.Count;
            if (Commands.Count == 0)
            {
                PersonsSaves.Clear();
                return;
            }
            running = [.. Commands.Where(c => PathNames.Same(c.Folder, folder))];
        }
        foreach (string path in paths)
        {
            bool persons;
            lock (CommandsGate)
            {
                persons = PersonsSaves.Remove(path);
            }
            if (!persons && running.Length > 0)
            {
                Written.GetOrAdd(path, file => running.Select(c => c.Before.TryGetValue(file, out (string Text, FileStamp? Stamp) held) ? held.Text : null).OfType<string>().FirstOrDefault()
                    ?? string.Empty);
            }
        }
    }

    /// <summary>A save of the person's own while commands run: neither the watcher's word of it nor its stamp is theirs.</summary>
    private static void PersonSaved(string canonical)
    {
        lock (CommandsGate)
        {
            Commands.RemoveAll(c => c.Over);
            commanding = Commands.Count;
            if (Commands.Count == 0)
            {
                PersonsSaves.Clear();
                return;
            }
            PersonsSaves.Add(canonical);
            foreach (TerminalCommand command in Commands)
            {
                command.Saved.Add(canonical);
            }
        }
    }

    /// <summary>An agent's terminal command, ended a moment after it is disposed, so what the watcher hears late of it is its own.</summary>
    private sealed class TerminalCommand(string folder, IReadOnlyDictionary<string, (string Text, FileStamp? Stamp)> before) : IAsyncDisposable
    {
        private Deadline? ends;

        public string Folder { get; } = folder;

        /// <summary>The text and stamp of each file DB Deck finds connections in as it began, by canonical path.</summary>
        public IReadOnlyDictionary<string, (string Text, FileStamp? Stamp)> Before { get; } = before;

        /// <summary>The files the person saved while it ran, under <see cref="CommandsGate"/>.</summary>
        public HashSet<string> Saved { get; } = new(PathNames.Comparer);

        /// <summary>Whether it ended longer ago than the watcher may hear late of it; read under <see cref="CommandsGate"/>.</summary>
        public bool Over => ends is { Passed: true };

        public async ValueTask DisposeAsync()
        {
            string[] changed = await BackgroundWork.Run(() => Before.Where(file => FileStamp.Of(file.Key) != file.Value.Stamp).Select(file => file.Key).ToArray());
            lock (CommandsGate)
            {
                foreach (string file in changed.Where(f => !Saved.Contains(f)))
                {
                    Written.GetOrAdd(file, Before[file].Text);
                }
                ends ??= Deadline.In(WatchedTree.DropReach);
            }
        }
    }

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
