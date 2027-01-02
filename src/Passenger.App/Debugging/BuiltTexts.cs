using System.Security.Cryptography;
using System.Text;
using Passenger.App.CSharp;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Text;

namespace Passenger.App.Debugging;

/// <summary>Holds a session's built lines (<see cref="BuiltLines"/>) to files no edit was followed in: one changed while no editor
/// had it open (a branch switched, a pull) or before the session began. The hash the program's symbols record of a file's text
/// tells whether it was built from the one there is; where it wasn't, the text it was built from, if at hand (seen here before,
/// in the symbols, Local History or Git), carries its lines to now, and a file with none at hand <see cref="Differs"/>. A
/// UI-thread object.</summary>
public sealed class BuiltTexts(BuiltLines lines, EditorArea editors, Func<int> symbolsLoaded, Func<IReadOnlyList<string>, Task<IReadOnlyList<BuiltText>>> recorded,
    Func<string, IReadOnlyList<DapChecksum>, Task<byte[]?>> kept)
{
    /// <summary>The files looked at, as the disk had them then.</summary>
    private readonly Dictionary<string, FileStamp> looked = new(StringComparer.Ordinal);

    /// <summary>Those among them no module loaded by then was built from, by how many had come, asked about again once another has.</summary>
    private readonly Dictionary<string, int> unknown = new(StringComparer.Ordinal);

    /// <summary>Those whose built text is still to be looked for, each with its hashes and what the disk has.</summary>
    private readonly Dictionary<string, (IReadOnlyList<DapChecksum> Hashes, (byte[] Bytes, FileStamp Stamp) Disk)> sought = new(StringComparer.Ordinal);

    private readonly HashSet<string> differing = new(StringComparer.Ordinal);

    /// <summary>The files of the stop shown, looked for before the others.</summary>
    private IReadOnlyList<string> first = [];

    private Task? searching;

    public BuiltLines Lines => lines;

    /// <summary>A file was found to be built from a text at hand, or from none that is, its lines gone with it: as it was looked at, or
    /// as its text was <c>Searched</c> for after.</summary>
    public event Action<(string Path, bool Searched)>? Found;

    /// <summary>Whether the program was built from another text of a file than there is, its lines of it those of a text not at hand.</summary>
    public bool Differs(string path) => differing.Contains(path) && lines.Known(path) is not { Surely: true };

    /// <summary>Looks at files whose lines are shown, each only where it may have changed since it was last looked at, by what is known
    /// of it and its hash: what is to be looked for is left to <see cref="SearchAsync"/>. True where the lines of one moved.</summary>
    public async Task<bool> LookAsync(IEnumerable<string> paths)
    {
        int loaded = symbolsLoaded();
        List<string> asked = [.. paths.Distinct(StringComparer.Ordinal).Where(p => !(editors.Find(p) is not null && lines.Known(p) is { Surely: true }))];
        if (asked.Count == 0)
        {
            return false;
        }
        List<(string Path, FileStamp? Stamp)> stamps = await BackgroundWork.Run(() => asked.Where(FoundPaths.Askable).Select(p => (p, FileStamp.Of(p))).ToList());
        List<(string Path, FileStamp Stamp)> changed = [.. stamps.Where(f => f.Stamp is not null && (!looked.TryGetValue(f.Path, out FileStamp at) || at != f.Stamp)).Select(f => (f.Path, f.Stamp!.Value))];
        List<string> unsure = [.. changed.Select(f => f.Path).Concat(asked.Where(p => unknown.TryGetValue(p, out int came) && came != loaded)).Distinct(StringComparer.Ordinal)
            .Where(p => lines.Known(p) is not { Surely: true })];
        Dictionary<string, BuiltText> built = new(StringComparer.Ordinal);
        foreach ((string path, BuiltText text) in unsure.Count == 0 ? [] : unsure.Zip(await RecordedAsync(unsure)).Where(each => each.Second.Checksums.Count > 0))
        {
            built[path] = text;
        }
        // Read are those a module knows, and of the others those whose lines are followed.
        List<(string Path, Func<byte[], byte[]?>? Seen)> reads = [];
        foreach (string path in changed.Select(f => f.Path).Union(unsure, StringComparer.Ordinal))
        {
            if (built.TryGetValue(path, out BuiltText? text))
            {
                unknown.Remove(path);
                reads.Add((path, Seen(path, text)));
                continue;
            }
            if (lines.Known(path) is not { Surely: true })
            {
                unknown[path] = loaded;
            }
            if (changed.FirstOrDefault(f => f.Path == path) is { Path: not null } now)
            {
                looked[path] = now.Stamp;
                if (lines.Known(path) is not null)
                {
                    reads.Add((path, null));
                }
            }
        }
        List<(string Path, (byte[] Bytes, FileStamp Stamp) Disk, byte[]? From)> read = reads.Count == 0 ? []
            : await BackgroundWork.Run(() => reads.Select(f => (f.Path, Disk: Read(f.Path), f.Seen)).Where(f => f.Disk is not null).Select(f => (f.Path, f.Disk!.Value, f.Seen?.Invoke(f.Disk.Value.Bytes))).ToList());
        bool moved = false;
        foreach ((string path, (byte[] Bytes, FileStamp Stamp) disk, byte[]? from) in read)
        {
            looked[path] = disk.Stamp;
            if (!built.TryGetValue(path, out BuiltText? text) || lines.Known(path) is { Surely: true })
            {
                moved |= Carried(path, disk.Bytes);
            }
            else if (from is not null)
            {
                moved |= Settled(path, from, disk.Bytes, searched: false);
            }
            else
            {
                // Until its text is found, its lines go on from the one it was taken to be built from.
                moved |= Carried(path, disk.Bytes);
                sought[path] = (text.Checksums, disk);
            }
        }
        return moved;
    }

    /// <summary>What the symbols record of files, in their order.</summary>
    private async Task<IEnumerable<BuiltText>> RecordedAsync(List<string> paths)
    {
        try
        {
            return await recorded(paths);
        }
        catch (DapException)
        {
            // An engine whose symbols say nothing of files' texts.
            return [];
        }
    }

    /// <summary>Looks for the built texts that were not at hand (<see cref="Found"/> tells of each), one file after another, those of
    /// <paramref name="shown"/> first.</summary>
    public Task SearchAsync(IReadOnlyList<string> shown)
    {
        first = shown;
        return searching is { IsCompleted: false } ? searching : searching = SearchAllAsync();
    }

    /// <summary>Looks for no more of them: the session is over.</summary>
    public void LetGo() => sought.Clear();

    private async Task SearchAllAsync()
    {
        while ((first.FirstOrDefault(sought.ContainsKey) ?? sought.Keys.FirstOrDefault()) is { } path)
        {
            byte[]? from = await kept(path, sought[path].Hashes);
            // Put back as it was, or given to the program by Hot Reload, as it was looked for.
            if (sought.Remove(path, out (IReadOnlyList<DapChecksum>, (byte[] Bytes, FileStamp) Disk) file) && lines.Known(path) is not { Surely: true })
            {
                Settled(path, from, file.Disk.Bytes, searched: true);
            }
        }
    }

    private bool Settled(string path, byte[]? from, byte[] disk, bool searched)
    {
        sought.Remove(path);
        bool moved;
        if (from is null || FileText.FromBytes(from) is not { IsBinary: false } text)
        {
            moved = Carried(path, disk) | differing.Add(path);
        }
        else
        {
            lines.BuiltFrom(path, TextSnapshot.From(text.Text));
            Carried(path, disk);
            moved = differing.Remove(path) || lines.Known(path) is { } known && !BuiltLines.Same(known.Built, known.Now);
        }
        if (moved)
        {
            Found?.Invoke((path, searched));
        }
        return moved;
    }

    /// <summary>What finds, off the window's thread, the text a file was built from, given what the disk has: that, or among those seen
    /// here as a save writes them (the one its lines are taken to be of), or in the symbols.</summary>
    private Func<byte[], byte[]?> Seen(string path, BuiltText built)
    {
        OpenDocument? open = editors.Find(path) is { HoldsText: true } shown ? shown : null;
        TextSnapshot? taken = lines.Known(path)?.Built ?? open?.Text.Saved;
        (Encoding Encoding, bool Bom)? written = open is not null ? (open.Encoding, open.HasBom) : null;
        return disk =>
        {
            if (Matches(built.Checksums, disk))
            {
                return disk;
            }
            if (taken?.ToString() is { } text)
            {
                (Encoding encoding, bool bom) = written ?? (FileText.FromBytes(disk) is { } read ? (read.Encoding, read.HasBom) : (Encoding.UTF8, false));
                if (new[] { bom, !bom }.Select(with => FileText.Encoded(text, encoding, with)).FirstOrDefault(bytes => Matches(built.Checksums, bytes)) is { } saved)
                {
                    return saved;
                }
            }
            return built.Text is { } carried ? Encoding.UTF8.GetBytes(carried) : null;
        };
    }

    /// <summary>Whether bytes are a text one of the hashes is recorded of.</summary>
    public static bool Matches(IReadOnlyList<DapChecksum> recorded, byte[] bytes) =>
        recorded.Any(sum => sum.Checksum == Convert.ToHexString(sum.Algorithm == "SHA256" ? SHA256.HashData(bytes) : SHA1.HashData(bytes)));

    /// <summary>What the disk has of a file, where that is the text one of the hashes is recorded of; null where it isn't. A worker's.</summary>
    public static byte[]? OnDisk(string path, IReadOnlyList<DapChecksum> recorded) => Read(path) is { } disk && Matches(recorded, disk.Bytes) ? disk.Bytes : null;

    /// <summary>Carries a file's lines to its text as it is now: the editor's, else the disk's.</summary>
    private bool Carried(string path, byte[] disk)
    {
        TextSnapshot? now = editors.Find(path) is { HoldsText: true } open ? open.Text.Snapshot : FileText.FromBytes(disk) is { } read ? TextSnapshot.From(read.Text) : null;
        if (now is null || lines.Known(path) is not { } known || BuiltLines.Same(known.Now, now))
        {
            return false;
        }
        lines.CarryTo(path, now);
        return true;
    }

    private static (byte[] Bytes, FileStamp Stamp)? Read(string path)
    {
        try
        {
            return FoundPaths.File(path) is { } file && FileStamp.Of(file) is { } stamp ? (FileText.Read(file), stamp) : null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
