using System.ComponentModel;
using Avalonia.Threading;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App.History;

/// <summary>Has Local History keep the text of a window's changed files while no save has taken it, so that the end of the
/// system's session, a crash, a kill or a power cut loses at most what was typed since the last time: once a pause after a
/// change, never at a key, and never again for a text that has not changed since. A key costs a look at whether a pause is
/// under way; at its end the text is taken as a snapshot, all else done off the window's thread. Saved, or its typing undone,
/// what was kept of a file goes; a text whose save is still landing (a share's) is kept at once, until the disk has it.</summary>
public sealed class UnsavedTexts
{
    /// <summary>The pause in place of <see cref="PauseFor"/>'s, in milliseconds, for a test.</summary>
    [IdentifierHome]
    public const string Variable = "PASSENGER_UNSAVED_PAUSE_MS";

    /// <summary>The longest text kept after the shortest pause: past it the pause grows with the text, to the longest.</summary>
    private const int Ordinary = 256 * 1024;

    private static readonly TimeSpan Shortest = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Longest = TimeSpan.FromMinutes(1);

    /// <summary>How long a close waits for the last texts to be on the disk: they were kept a pause ago but for what was
    /// typed since, and a system's end leaves a window a few seconds.</summary>
    public static readonly TimeSpan CloseLimit = TimeSpan.FromSeconds(1.5);

    private readonly Func<LocalHistory?> history;
    private readonly Dictionary<OpenDocument, Typed> files = [];
    private bool stopped;

    public UnsavedTexts(EditorArea editors, Func<LocalHistory?> history)
    {
        this.history = history;
        editors.Opened += (_, document) => Follow(document);
        editors.Closed += (_, document) => Leave(document);
    }

    /// <summary>Whether texts are kept: a window that only looks (a screenshot's) keeps none.</summary>
    public Func<bool> Keeps { get; set; } = () => true;

    /// <summary>How long after a change a text of so many characters is kept: 5 s up to 256 K, then in step with it (10 s for
    /// 512 K) to a minute, so a large file costs the disk and a laptop's battery no more a second than an ordinary one's.</summary>
    public static TimeSpan PauseFor(int length)
    {
        TimeSpan own = Shortest * Math.Max(1, (double)length / Ordinary);
        return EnvironmentValues.Milliseconds(Variable, own < Longest ? own : Longest);
    }

    private void Follow(OpenDocument document)
    {
        if (!stopped && document.HoldsText && !document.OfNoFile && !files.ContainsKey(document))
        {
            files[document] = new Typed(this, document);
        }
    }

    /// <summary>A file closed: with changes no save took, the person let them go, so they are asked about no more.</summary>
    private void Leave(OpenDocument document)
    {
        if (files.Remove(document, out Typed? file))
        {
            if (document.IsModified && !stopped)
            {
                LetGo(file);
            }
            file.Dispose();
        }
    }

    /// <summary>Keeps the texts of changed files as they stand now, those whose save is still landing too: the files whose
    /// text is not kept.</summary>
    public async Task<IReadOnlyList<OpenDocument>> KeepNowAsync(IEnumerable<OpenDocument> documents)
    {
        UiThread.Check();
        List<(OpenDocument Document, Task<bool> Kept)> keeping = [.. documents.Select(d => (d, files.TryGetValue(d, out Typed? file) ? file.KeepAsync() : Task.FromResult(false)))];
        List<OpenDocument> left = [];
        foreach ((OpenDocument document, Task<bool> kept) in keeping)
        {
            // Off the window's thread from here, which may wait for this as it closes.
            if (!await kept.ConfigureAwait(false))
            {
                left.Add(document);
            }
        }
        return left;
    }

    /// <summary>The person let go of files' changes unsaved: kept as they stand, among each file's versions, and asked about no
    /// more.</summary>
    public void LetGo(IEnumerable<OpenDocument> documents)
    {
        UiThread.Check();
        foreach (OpenDocument document in documents)
        {
            if (files.TryGetValue(document, out Typed? file))
            {
                LetGo(file);
            }
        }
    }

    private static void LetGo(Typed file)
    {
        IdeErrors.Observe(file.KeepAsync());
        file.Answered();
    }

    /// <summary>What was kept of the open files goes, as the person has Local History keep nothing new.</summary>
    public void Forget()
    {
        UiThread.Check();
        foreach (Typed file in files.Values)
        {
            file.Gone();
        }
    }

    /// <summary>Files left open by a folder gone are kept from now on, until they close, in the history <paramref name="open"/>
    /// opens, that of the folder where it is now or was last, under the path <paramref name="place"/> gives each there.</summary>
    public void HoldFor(IEnumerable<OpenDocument> documents, Func<LocalHistory> open, Func<string, string> place)
    {
        UiThread.Check();
        foreach (OpenDocument document in documents)
        {
            if (files.TryGetValue(document, out Typed? file))
            {
                file.Hold(open(), place(document.Path));
            }
        }
    }

    /// <summary>The window closes: nothing more is kept or taken away, what was kept left for the next start.</summary>
    public void Stop()
    {
        UiThread.Check();
        stopped = true;
        foreach (Typed file in files.Values)
        {
            file.Dispose();
        }
        files.Clear();
    }

    /// <summary>An open file and what was kept of its text.</summary>
    private sealed class Typed : IDisposable
    {
        private readonly UnsavedTexts owner;
        private readonly OpenDocument document;
        private readonly DispatcherTimer pause = new();

        /// <summary>The history of a folder gone and the file's path in it, in place of the open folder's.</summary>
        private (LocalHistory History, string Path)? held;

        /// <summary>The text last kept, and the history that has it; null while none is.</summary>
        private (TextSnapshot Text, LocalHistory In)? kept;
        private Task<bool> keeping = Task.FromResult(true);

        /// <summary>Whether the file has closed, or its window.</summary>
        private bool left;

        public Typed(UnsavedTexts owner, OpenDocument document)
        {
            this.owner = owner;
            this.document = document;
            pause.Tick += OnPaused;
            document.Text.Changed += OnChanged;
            document.PropertyChanged += OnPropertyChanged;
            if (document.IsModified)
            {
                Wait();
            }
        }

        private LocalHistory? In => held?.History ?? owner.history();

        private string Path => held?.Path ?? document.Path;

        public void Hold(LocalHistory history, string path)
        {
            if (kept is { } last && (last.In != history || !PathNames.Same(path, Path)))
            {
                // Taken away where nobody will look for it, and kept where the file is found.
                Gone();
            }
            held?.History.Release();
            held = (history, path);
            if (document.IsModified && owner.Keeps())
            {
                IdeErrors.Observe(KeepAsync());
            }
        }

        private void OnChanged(object? sender, DocumentChangedEventArgs change) => Wait();

        private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(OpenDocument.IsModified))
            {
                return;
            }
            if (document.IsModified)
            {
                Wait();
            }
            else if (document.Landing is { IsCompleted: false })
            {
                if (owner.Keeps())
                {
                    IdeErrors.Observe(KeepAsync());
                }
                IdeErrors.Observe(SavedAsync());
            }
            else if (kept is not null)
            {
                IdeErrors.Observe(SavedAsync());
            }
        }

        private void Wait()
        {
            if (!pause.IsEnabled)
            {
                pause.Interval = PauseFor(document.Text.Snapshot.Length);
                pause.Start();
            }
        }

        private void OnPaused(object? sender, EventArgs e)
        {
            pause.Stop();
            if (document.IsModified && owner.Keeps())
            {
                IdeErrors.Observe(KeepAsync());
            }
        }

        /// <summary>Keeps the text as it stands: whether the history has it on the disk.</summary>
        public Task<bool> KeepAsync()
        {
            TextSnapshot text = document.Text.Snapshot;
            if (In is not { } history || !owner.Keeps())
            {
                return Task.FromResult(false);
            }
            if (kept is { } last && ReferenceEquals(last.Text, text) && last.In == history && !keeping.IsCompleted)
            {
                return keeping;
            }
            // One kept already is found so by the history, off this thread, which writes nothing.
            kept = (text, history);
            return keeping = history.KeepUnsaved(Path, document.AsTyped);
        }

        /// <summary>No change is left to save: what was kept goes, once the save that took it is on the disk.</summary>
        private async Task SavedAsync()
        {
            // The file's own word of its landing, which takes its text for unsaved again before this goes on.
            if (document.Landing is { IsCompleted: false } landing)
            {
                await landing.Ended();
            }
            if (!document.IsModified && !left)
            {
                Gone();
            }
        }

        public void Gone()
        {
            if (kept is { } last)
            {
                kept = null;
                last.In.UnsavedGone(Path);
            }
        }

        public void Answered()
        {
            if (kept is { } last)
            {
                kept = null;
                last.In.AnswerUnsaved(Path);
            }
        }

        /// <summary>Follows the save still landing of a file that closes: what was kept of its text goes once it lands, and is the
        /// next start's or the folder's next opening's to offer where it never does.</summary>
        private static async Task FollowLandingAsync(Task<Exception?> landing, LocalHistory history, string path)
        {
            if (await landing.ConfigureAwait(false) is null)
            {
                history.UnsavedGone(path);
            }
            else
            {
                history.LeftUnsaved(path);
            }
        }

        public void Dispose()
        {
            left = true;
            if (kept is { } last && FileText.Landed(document.Path) is { IsCompleted: false } landing)
            {
                IdeErrors.Observe(FollowLandingAsync(landing, last.In, Path));
            }
            pause.Stop();
            pause.Tick -= OnPaused;
            document.Text.Changed -= OnChanged;
            document.PropertyChanged -= OnPropertyChanged;
            held?.History.Release();
            held = null;
        }
    }
}
