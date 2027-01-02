using System.Collections.Concurrent;
using System.Text;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Vcs;

public sealed partial class Git
{
    /// <summary>The longest file whose lines a list counts: a longer one's would hold several times its length in memory.</summary>
    internal const long LongestCounted = 16 * 1024 * 1024;

    /// <summary>How long after its last write a file's stamp tells it from one written since: a clock may stamp two writes
    /// alike within a tick.</summary>
    private static readonly TimeSpan Rested = TimeSpan.FromSeconds(2);

    /// <summary>Counts the lines each file's change adds and removes between its two versions, as a diff of the two shows
    /// them, into <paramref name="known"/>, one counted of the same contents before left as it is and one git could not read
    /// uncounted; <paramref name="open"/> stands for what the disk holds, <paramref name="head"/> is HEAD's commit (null for
    /// none) and <paramref name="landed"/> is told, on any thread, as twice as many are counted as when last told. One git
    /// writes out every version, each pair compared as it comes, so no more than one file's texts are held.</summary>
    public Task CountLinesAsync(string? head, IReadOnlyList<FileVersions> files, ConcurrentDictionary<FileVersions, LinesCounted> known,
        IReadOnlyDictionary<string, OpenText> open, Action landed, CancellationToken cancel = default) => BackgroundWork.Run(async () =>
    {
        List<Counting> left = await WithBlobsAsync(await LeftToCountAsync(head, files, known, open), known);
        await MarkAttributesAsync(left);
        int told = 8;
        int counted = 0;
        foreach (Counting file in left.Where(f => f.IsLineless || f.Converted || f.IsUnchanged || f.Blobs.Count == 0))
        {
            cancel.ThrowIfCancellationRequested();
            // Converted, its bytes in git are not its text here: each version is read as checking it out would write it.
            Count(file, await WrittenAsync(file, file.BeforeBlob), await WrittenAsync(file, file.AfterBlob));
        }
        (Counting File, string Blob)[] asked = [.. left.Where(f => !f.IsCounted).SelectMany(file => file.Blobs.Select(blob => (file, blob)))];
        if (asked.Length == 0)
        {
            return;
        }
        byte[]? before = null;
        // A clone that has yet to fetch a version is not made to for a count.
        (GitResult ran, _) = await RunAsync(Root, ["cat-file", "--batch"], async output =>
        {
            await BlobProbe.EachTextAsync(output, asked.Length, LongestCounted, (at, bytes) =>
            {
                Counting file = asked[at].File;
                if (at + 1 < asked.Length && asked[at + 1].File == file)
                {
                    before = bytes;
                    return;
                }
                Count(file, file.AfterBlob.Length == 0 ? bytes : before, file.AfterBlob.Length == 0 ? null : bytes);
                before = null;
            });
            return true;
        }, Encoding.ASCII.GetBytes(string.Concat(asked.Select(a => a.Blob + "\n"))), new Dictionary<string, string> { [GitVariables.NoLazyFetch] = "1" }, cancel: cancel);
        Sure(ran);

        async Task<byte[]?> WrittenAsync(Counting file, string blob) =>
            blob.Length == 0 || file.IsLineless || file.IsUnchanged ? null : (await BlobReadAsync(blob, Relative(file.Of.Path), StoredRead.ReadAsync)).Text;

        void Count(Counting file, byte[]? was, byte[]? now)
        {
            known[file.Of] = file.Counted(file.IsLineless ? null : file.IsUnchanged ? default(LinesChanged) : file.Between(was, now));
            if (++counted >= told)
            {
                told *= 2;
                landed();
            }
        }
    }, cancel);

    /// <summary>The files not counted yet of the contents they have now; one whose place holds a link, a folder or nothing
    /// counted as having no lines.</summary>
    private async Task<List<Counting>> LeftToCountAsync(string? head, IReadOnlyList<FileVersions> files, ConcurrentDictionary<FileVersions, LinesCounted> known,
        IReadOnlyDictionary<string, OpenText> open)
    {
        Dictionary<string, string?> commits = new(StringComparer.Ordinal) { [FileVersions.Head] = head };
        List<Counting> left = [];
        foreach (FileVersions file in files)
        {
            Counting counting = new(file) { BeforeAt = await CommitAsync(file.Before) };
            if (file.After is FileVersions.Index)
            {
                counting.AfterAt = StampOf(System.IO.Path.Combine(GitDir, "index"))?.Rested;
            }
            else if (file.After is not FileVersions.WorkingTree)
            {
                counting.AfterAt = await CommitAsync(file.After) ?? string.Empty;
            }
            else if (open.TryGetValue(file.Path, out OpenText? text))
            {
                counting.Open = text;
                counting.AfterAt = text.Text;
            }
            else if (FileLinks.Is(new FileInfo(file.Path)) || StampOf(file.Path) is not { } disk)
            {
                known[file] = counting.Counted(null);
                continue;
            }
            else
            {
                counting.IsLong = disk.Now.Length > LongestCounted;
                counting.AfterAt = disk.Rested;
            }
            if (!known.TryGetValue(file, out LinesCounted? last) || last.BeforeAt != counting.BeforeAt || !counting.IsAfterAsIn(last))
            {
                left.Add(counting);
            }
        }
        return left;

        async Task<string?> CommitAsync(string? revision)
        {
            if (revision is null || GitHashes.IsWhole(revision))
            {
                return revision;
            }
            if (!commits.TryGetValue(revision, out string? commit))
            {
                commits[revision] = commit = await CommitOfAsync(revision);
            }
            return commit;
        }

        static (FileStamp Now, object? Rested)? StampOf(string path) =>
            FileStamp.Of(path) is { } stamp ? (stamp, DateTime.UtcNow - stamp.Written > Rested ? stamp : null) : null;
    }

    /// <summary>The files with the blobs git has of their versions, but those counted of the same blobs before, taken as
    /// counted, those that are links, and those git could not say of, left uncounted.</summary>
    private async Task<List<Counting>> WithBlobsAsync(List<Counting> files, ConcurrentDictionary<FileVersions, LinesCounted> known)
    {
        Dictionary<Counting, (string Mode, string Blob)?> was = await HeldAtAsync(files.Where(f => f.BeforeAt is not null), f => f.BeforeAt!, f => f.Of.From);
        Dictionary<Counting, (string Mode, string Blob)?> now = await HeldAtAsync(files.Where(f => f.AfterAt is string { Length: > 0 }), f => (string)f.AfterAt!, f => f.Of.Path);
        Counting[] staged = [.. files.Where(f => f.Of.After is FileVersions.Index)];
        if (staged.Length > 0)
        {
            IReadOnlyList<(string, string)?> entries = await IndexEntriesAsync([.. staged.Select(f => f.Of.Path)]);
            for (int at = 0; at < staged.Length; at++)
            {
                now[staged[at]] = entries[at] ?? NotHeld;
            }
        }
        List<Counting> found = [];
        foreach (Counting file in files)
        {
            if (was.GetValueOrDefault(file, NotHeld) is not { } before || now.GetValueOrDefault(file, NotHeld) is not { } after)
            {
                continue;
            }
            file.BeforeBlob = before.Blob;
            file.AfterBlob = after.Blob;
            if (before.Mode is Link || after.Mode is Link)
            {
                known[file.Of] = file.Counted(null);
            }
            else if (known.TryGetValue(file.Of, out LinesCounted? last) && last.BeforeBlob == file.BeforeBlob && last.AfterBlob == file.AfterBlob
                && (file.Of.After is not FileVersions.WorkingTree || file.IsAfterAsIn(last)))
            {
                known[file.Of] = file.Counted(last.Lines);
            }
            else
            {
                found.Add(file);
            }
        }
        return found;
    }

    /// <summary>The mode of a symbolic link's entry.</summary>
    private const string Link = "120000";

    /// <summary>A version with no file at the path.</summary>
    private static readonly (string Mode, string Blob)? NotHeld = (string.Empty, string.Empty);

    /// <summary>The mode and blob of each file at its commit (<see cref="NotHeld"/> where it has none there), null where git
    /// could not say: one git for each commit.</summary>
    private async Task<Dictionary<Counting, (string Mode, string Blob)?>> HeldAtAsync(IEnumerable<Counting> files, Func<Counting, string> commit, Func<Counting, string> path)
    {
        Dictionary<Counting, (string, string)?> held = [];
        foreach (IGrouping<string, Counting> at in files.GroupBy(commit, StringComparer.Ordinal))
        {
            (Counting File, string Name)[] named = [.. at.Select(f => (f, Relative(path(f))))];
            bool composed = await KnownComposesAsync(string.Concat(named.Select(f => f.Name)));
            (Dictionary<string, (string, string)> found, HashSet<string> unread, _) =
                await EntriesAtAsync(at.Key, [.. named.Select(f => GitForm(f.Name, composed)).Where(OnALine).Distinct(StringComparer.Ordinal)]);
            foreach ((Counting file, string name) in named)
            {
                string given = GitForm(name, composed);
                held[file] = unread.Contains(given) || !OnALine(given) ? null : found.TryGetValue(given, out (string, string) entry) ? entry : NotHeld;
            }
        }
        return held;

        // The batch takes a name a line.
        static bool OnALine(string name) => name.AsSpan().IndexOfAny('\n', '\r') < 0;
    }

    /// <summary>Marks the files .gitattributes says git has no lines of: those told not to be text (-diff, binary) and those
    /// stored through a filter (LFS, git-crypt), whose bytes in git are not the file's; and those git stores as other bytes
    /// than it checks out (another encoding, an expanded $Id$).</summary>
    private async Task MarkAttributesAsync(List<Counting> files)
    {
        if (files.Count == 0)
        {
            return;
        }
        string[] asked = [GitAttributeNames.Diff, GitAttributeNames.Filter, "working-tree-encoding", "ident"];
        bool composed = await KnownComposesAsync(string.Concat(files.Select(f => Relative(f.Of.Path))));
        GitResult said = Sure(await RunAsync(Root, ["check-attr", "-z", "--stdin", .. asked], string.Concat(files.Select(f => GitForm(Relative(f.Of.Path), composed) + "\0"))));
        // Each file's path, attribute and value, in the order asked.
        string[] fields = said.Output.Split('\0');
        for (int at = 0; at < files.Count && (at + 1) * asked.Length * 3 <= fields.Length; at++)
        {
            string[] values = [.. Enumerable.Range(0, asked.Length).Select(i => fields[(((at * asked.Length) + i) * 3) + 2])];
            files[at].IsLineless = values[0] is "unset" || values[1] is not ("unspecified" or "unset" or "set");
            files[at].Converted = values[2] is not ("unspecified" or "unset" or "set") || values[3] is "set";
        }
    }

    /// <summary>A file being counted: its versions, and what is known of each as they are looked for.</summary>
    private sealed class Counting(FileVersions of)
    {
        public FileVersions Of => of;

        public string? BeforeAt { get; init; }

        public object? AfterAt { get; set; }

        /// <summary>The blob of its earlier version, empty where that is none of git's.</summary>
        public string BeforeBlob { get; set; } = string.Empty;

        public string AfterBlob { get; set; } = string.Empty;

        public OpenText? Open { get; set; }

        /// <summary>Whether the file on disk is longer than any counted.</summary>
        public bool IsLong { get; set; }

        /// <summary>Whether git is told it has no lines, or keeps others in its place.</summary>
        public bool IsLineless { get; set; }

        /// <summary>Whether git stores it as other bytes than it checks out.</summary>
        public bool Converted { get; set; }

        public bool IsCounted { get; private set; }

        /// <summary>Whether both versions are one blob: a file moved alone, or its mode changed.</summary>
        public bool IsUnchanged => BeforeBlob.Length > 0 && BeforeBlob == AfterBlob;

        /// <summary>The blobs its versions are, the earlier one's first.</summary>
        public IReadOnlyList<string> Blobs => [.. new[] { BeforeBlob, AfterBlob }.Where(b => b.Length > 0)];

        /// <summary>Whether its later version is the one <paramref name="last"/> was counted of, as far as its place says.</summary>
        public bool IsAfterAsIn(LinesCounted last) => AfterAt is not null && AfterAt.Equals(last.AfterAt);

        public LinesCounted Counted(LinesChanged? lines)
        {
            IsCounted = true;
            return new(lines) { BeforeAt = BeforeAt, BeforeBlob = BeforeBlob, AfterAt = AfterAt, AfterBlob = AfterBlob };
        }

        /// <summary>The lines between its versions, given what git has of each; none where either is not text here, or longer
        /// than any counted.</summary>
        public LinesChanged? Between(byte[]? before, byte[]? after)
        {
            if (BeforeBlob.Length > 0 && before is null || AfterBlob.Length > 0 && after is null || IsLong)
            {
                return null;
            }
            string? was = before is null ? string.Empty : FileVersion.Read(before, Open?.Encoding, of.Path).Text;
            string? now = after is not null ? FileVersion.Read(after, null, of.Path).Text
                : of.After is not FileVersions.WorkingTree ? string.Empty
                : Open is { } open ? open.Text.ToString() : OnDisk(of.Path);
            return was is null || now is null ? null : LinesChanged.Between(was, now);
        }

        private static string? OnDisk(string path)
        {
            try
            {
                return FileText.Load(path)?.Text;
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }
}
