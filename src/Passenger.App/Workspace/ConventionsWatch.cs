using System.ComponentModel;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App.Workspace;

/// <summary>The .editorconfig files each open file's conventions were read from (<see cref="EditorConfig.Places"/>), and
/// those Settings' lines of the open folder were read from (<see cref="Settings.FolderEditorConfigs"/>), followed as they
/// change, so the file takes what they say now (<see cref="OpenDocument.ReadConventions"/>), the lines are read again, and
/// none is read again at a key: one in the open folder as its watcher hears it (<see cref="Heard"/>), each outside it
/// watched alone (<see cref="WatchedFile"/>), and every place a read looked, one holding none too, looked at again as the
/// window comes in front (<see cref="LookAgainAsync"/>). A UI-thread object of its window.</summary>
public sealed class ConventionsWatch : IDisposable
{
    /// <summary>The conventions each open file follows, as it last read them.</summary>
    private readonly Dictionary<OpenDocument, EditorConfig> read = [];

    private readonly Dictionary<string, WatchedFile> watched = new(PathNames.Comparer);
    private string? folder;
    private Settings.FolderEditorConfigs? lines;
    private bool disposed;

    /// <summary>The open folder (canonical), whose own watcher hears the .editorconfig files in it; null for none.</summary>
    public string? Folder
    {
        get => folder;
        set
        {
            folder = value;
            Follow();
        }
    }

    /// <summary>What the open folder's .editorconfig files set over Settings' rows: told of each .editorconfig the folder's
    /// watcher hears, and of each place above the folder its last read looked that moves; null for none.</summary>
    public Settings.FolderEditorConfigs? Lines
    {
        get => lines;
        set
        {
            UiThread.Check();
            if (lines is not null)
            {
                lines.Landed -= OnLinesLanded;
            }
            lines = disposed ? null : value;
            if (lines is not null)
            {
                lines.Landed += OnLinesLanded;
            }
            Follow();
        }
    }

    /// <summary>Has each file watched alone now pass over all the system says of it until let go of, as a change the system
    /// dropped without a word: for a test of what finds it otherwise.</summary>
    public IDisposable Deaf() => new Holds([.. watched.Values.Select(w => w.Deaf())]);

    /// <summary>A file opened: what its conventions were read from is followed from now on.</summary>
    public void Open(OpenDocument document)
    {
        UiThread.Check();
        if (!disposed && read.TryAdd(document, document.Conventions))
        {
            document.PropertyChanged += OnChanged;
            Follow();
        }
    }

    /// <summary>A file closed: what only it read is let go of.</summary>
    public void Close(OpenDocument document)
    {
        UiThread.Check();
        if (read.Remove(document))
        {
            document.PropertyChanged -= OnChanged;
            Follow();
        }
    }

    /// <summary>Files the open folder's watcher heard written, made or deleted: each open file whose conventions were read
    /// from an .editorconfig among them reads them again; where the watcher lost what changed (<paramref name="every"/>),
    /// every place is looked at again.</summary>
    public void Heard(IReadOnlySet<string> paths, bool every)
    {
        UiThread.Check();
        if (every)
        {
            lines?.Moved();
            IdeErrors.Observe(LookAgainAsync());
            return;
        }
        HashSet<string> heard = new(paths.Where(p => Path.GetFileName(p) == EditorConfig.FileName), PathNames.Comparer);
        if (heard.Count == 0)
        {
            return;
        }
        lines?.Moved();
        foreach ((OpenDocument document, EditorConfig conventions) in read.ToList())
        {
            if (conventions.Places.Any(p => heard.Contains(p.File)))
            {
                document.ReadConventions();
            }
        }
    }

    /// <summary>Every place the open files' conventions and the folder's lines were looked for, looked at again off the
    /// window's thread for what no watcher heard (one made where none was outside the folder, a change the system dropped):
    /// each file one of whose places moved reads them again, as do the lines. Done once they have.</summary>
    public async Task LookAgainAsync()
    {
        UiThread.Check();
        KeyValuePair<OpenDocument, EditorConfig>[] open = [.. read];
        Settings.FolderEditorConfigs? asked = lines;
        IReadOnlyList<EditorConfig.Place> above = asked?.Above ?? [];
        if (disposed || (open.Length == 0 && above.Count == 0))
        {
            return;
        }
        (IReadOnlySet<EditorConfig> moved, bool aboveMoved) = await BackgroundWork.Run(() =>
            (EditorConfig.Moved(open.Select(o => o.Value)), EditorConfig.Moved(new[] { above }, places => places).Count > 0));
        // Read again meanwhile, the lines follow what they read.
        if (aboveMoved && asked == lines && ReferenceEquals(above, asked!.Above))
        {
            asked.Moved();
        }
        foreach ((OpenDocument document, EditorConfig conventions) in open)
        {
            // One read again meanwhile follows what it read.
            if (moved.Contains(conventions) && read.TryGetValue(document, out EditorConfig? now) && ReferenceEquals(now, conventions))
            {
                document.ReadConventions();
            }
        }
    }

    public void Dispose()
    {
        disposed = true;
        if (lines is not null)
        {
            lines.Landed -= OnLinesLanded;
            lines = null;
        }
        foreach (OpenDocument document in read.Keys)
        {
            document.PropertyChanged -= OnChanged;
        }
        read.Clear();
        foreach (WatchedFile watch in watched.Values)
        {
            watch.Dispose();
        }
        watched.Clear();
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OpenDocument.Conventions) && sender is OpenDocument document && read.ContainsKey(document))
        {
            read[document] = document.Conventions;
            Follow();
        }
    }

    private void OnLinesLanded(object? sender, EventArgs e) => Follow();

    /// <summary>Each .editorconfig outside the open folder an open file or the folder's lines read is watched alone, from
    /// then on while a read looks there, so one deleted and written again is heard coming back; one no read looks for is let
    /// go of.</summary>
    private void Follow()
    {
        UiThread.Check();
        if (disposed)
        {
            return;
        }
        HashSet<string> files = new(PathNames.Comparer);
        foreach (IReadOnlyList<EditorConfig.Place> places in read.Values.Select(conventions => conventions.Places).Append(lines?.Above ?? []))
        {
            files.UnionWith(places.Where(p => (p.Stamp is not null || watched.ContainsKey(p.File)) && (folder is null || !PathNames.IsUnder(p.File, folder)))
                .Select(p => p.File));
        }
        foreach (string gone in watched.Keys.Where(f => !files.Contains(f)).ToList())
        {
            watched.Remove(gone, out WatchedFile? watch);
            watch!.Dispose();
        }
        foreach (string file in files.Where(f => !watched.ContainsKey(f)).ToList())
        {
            WatchedFile watch = new(file, "The open files' conventions", now =>
            {
                UiThread.Post(() => Moved(file, now));
                return true;
            }, makesFolder: false);
            watched[file] = watch;
            // Its first look tells, which each file weighs against what it read: a change since then is followed.
            watch.LookAgain();
        }
    }

    /// <summary>Holds let go of together.</summary>
    private sealed class Holds(IReadOnlyList<IDisposable> holds) : IDisposable
    {
        public void Dispose()
        {
            foreach (IDisposable hold in holds)
            {
                hold.Dispose();
            }
        }
    }

    /// <summary>A file watched alone found moved: each open file that read it otherwise reads its conventions again, as do
    /// the folder's lines.</summary>
    private void Moved(string file, FileStamp? now)
    {
        if (disposed || !watched.ContainsKey(file))
        {
            return;
        }
        if (lines is { } folderLines && folderLines.Above.Any(p => PathNames.Same(p.File, file) && p.Stamp != now))
        {
            folderLines.Moved();
        }
        foreach ((OpenDocument document, EditorConfig conventions) in read.ToList())
        {
            if (conventions.Places.Any(p => PathNames.Same(p.File, file) && p.Stamp != now))
            {
                document.ReadConventions();
            }
        }
    }
}
