using System.Globalization;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App.Editors;

/// <summary>Files a command wrote whole, byte for byte, whatever they hold (an AppHost's publishers' output: a certificate, an
/// archive, an executable), or Git did (a rollback), never read as text: the bytes each held and was given are kept in a
/// folder of their own, which Undo and Redo put back only while each file is as the command left it. Every method reads or
/// writes the disk, so each runs off the window's thread.</summary>
public sealed class LandedFiles(string kept)
{
    /// <summary>What a path held: the kept copy of its file's bytes, or what the link it was names, neither where nothing was
    /// there; and whether the file could be run, where the system says so of one.</summary>
    private sealed record Held(string? Kept, string? Link = null, UnixFileMode? Mode = null)
    {
        public bool IsNothing => Kept is null && Link is null;
    }

    /// <summary>A path landed, with what it held and what it was given.</summary>
    private sealed record Landed(string Path, Held Before, Held After)
    {
        /// <summary>Whether it was written through the path's links, as any save, where Git puts a file or a link in place of
        /// either.</summary>
        public bool ThroughLinks { get; init; }

        /// <summary>Whether only its mode is put back, its text being an open file's, with an undo of its own.</summary>
        public bool ModeAlone { get; init; }

        /// <summary>The folders made for it, the highest first, which taking it away takes away where it leaves them empty.</summary>
        public IReadOnlyList<string> Folders { get; init; } = [];
    }

    /// <summary>How many copies were kept so far, which names the next.</summary>
    private int copies;

    private readonly List<Landed> landed = [];

    /// <summary>What files held before Git changes them, until it has (<see cref="Took"/>).</summary>
    private readonly List<Landed> holding = [];

    /// <summary>The files landed that Undo puts back, in order.</summary>
    public IReadOnlyList<string> Paths => [.. landed.Select(file => file.Path)];

    /// <summary>Gives each file the bytes of the one it comes from, in order, passing over one that holds them already:
    /// those in <paramref name="undoneElsewhere"/> (an open file's text, with an undo of its own) are written with nothing
    /// kept. <paramref name="wrote"/> told of each. Why the first the disk refused was, null once each is; those before it
    /// stay landed, for Undo's put to take back.</summary>
    public Words? Land(IReadOnlyList<(string From, string To)> files, IReadOnlySet<string> undoneElsewhere, Action<string> wrote)
    {
        foreach ((string from, string to) in files)
        {
            try
            {
                Land(to, File.ReadAllBytes(from), !undoneElsewhere.Contains(to));
                wrote(to);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return error is IWordedFailure worded ? worded.Why : SystemFailures.Of(error);
            }
        }
        return null;
    }

    /// <summary>Keeps what paths hold before another program, Git, writes, makes or deletes them, a link as what it names, as
    /// its bytes are another file's, but <paramref name="throughLinks"/> as the file it leads to, which a save writes; why the
    /// first that could not be read or kept was not, null once each is.</summary>
    public Words? Hold(IReadOnlyList<string> paths, bool throughLinks = false)
    {
        foreach (string path in paths)
        {
            try
            {
                Directory.CreateDirectory(kept);
                Held holds = HeldAt(path, Copy("before"), throughLinks);
                holding.Add(new Landed(path, holds, holds) { ThroughLinks = throughLinks, Folders = holds.IsNothing ? FoldersLacking(path) : [] });
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return EditorWords.CouldNotBeRead(Path.GetFileName(path), SystemFailures.Of(error));
            }
        }
        return null;
    }

    /// <summary>The folders over a path that are not there, the highest first, which whatever makes the file makes.</summary>
    private static IReadOnlyList<string> FoldersLacking(string path)
    {
        List<string> lacking = [];
        for (string? over = Path.GetDirectoryName(path); over is not null && !Directory.Exists(over); over = Path.GetDirectoryName(over))
        {
            lacking.Insert(0, over);
        }
        return lacking;
    }

    /// <summary>Lets go of what some of those files held: what becomes of them is kept elsewhere (the Trash).</summary>
    public void Drop(Func<string, bool> which) => holding.RemoveAll(held => which(held.Path));

    /// <summary>Takes a file that was made where nothing was, in <paramref name="folders"/> made for it, as it is now.</summary>
    public void Made(string path, IReadOnlyList<string> folders)
    {
        Directory.CreateDirectory(kept);
        landed.Add(new Landed(path, new Held(null), HeldAt(path, Copy("after"), throughLinks: true)) { ThroughLinks = true, Folders = folders });
    }

    /// <summary>Takes a file as it is now that held <paramref name="before"/>.</summary>
    public void Replaced(string path, byte[] before)
    {
        Directory.CreateDirectory(kept);
        string was = Path.Combine(kept, Copy("before"));
        AtomicFile.Write(was, before);
        landed.Add(new Landed(path, new Held(was), HeldAt(path, Copy("after"), throughLinks: true)) { ThroughLinks = true });
    }

    private string Copy(string of) => $"{(copies++).ToString(CultureInfo.InvariantCulture)}.{of}";

    /// <summary>Takes what those files hold now, once it has: each it left as it was is none of the command's, and of
    /// <paramref name="open"/>, whose text has an undo of its own, the mode alone. Those that cannot be read now, with why, which
    /// Undo leaves as they are.</summary>
    public IReadOnlyList<(string Path, Exception Unread)> Took(IReadOnlyCollection<string> open)
    {
        List<(string, Exception)> unread = [];
        foreach (Landed held in holding)
        {
            try
            {
                Take(open.Contains(held.Path) ? held with { Before = new Held(null, null, held.Before.Mode), ModeAlone = true } : held);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                unread.Add((held.Path, error));
            }
        }
        holding.Clear();
        return unread;

        void Take(Landed held)
        {
            (Held was, Held now) = (held.Before, held.ModeAlone ? new Held(null, null, ModeOf(held.Path))
                : HeldAt(held.Path, Copy("after"), held.ThroughLinks));
            bool same = was.Link == now.Link && was.Mode == now.Mode && (was.Kept is null) == (now.Kept is null)
                && (was.Kept is null || File.ReadAllBytes(was.Kept).AsSpan().SequenceEqual(File.ReadAllBytes(now.Kept!)));
            if (!same)
            {
                landed.Add(held with { After = now });
            }
        }
    }

    private Held HeldAt(string path, string name, bool throughLinks) => !throughLinks && LinkAt(path) is { } link ? new Held(null, link) : new Held(Kept(path, name), null, ModeOf(path));

    /// <summary>What the link at a path names, as it is written; null where no link is there.</summary>
    private static string? LinkAt(string path) => new FileInfo(path) is var file && FileLinks.Is(file) ? file.LinkTarget : null;

    /// <summary>A copy of a file's bytes kept under a name; null for one not there.</summary>
    private string? Kept(string path, string name)
    {
        if (!File.Exists(path))
        {
            return null;
        }
        string at = Path.Combine(kept, name);
        AtomicFile.Write(at, FileText.Read(path));
        return at;
    }

    private static UnixFileMode? ModeOf(string path) => OperatingSystem.IsWindows() || !File.Exists(path) ? null : File.GetUnixFileMode(path);

    private void Land(string path, byte[] bytes, bool keep)
    {
        byte[]? had = File.Exists(path) ? FileText.Read(path) : null;
        if (had is not null && had.AsSpan().SequenceEqual(bytes))
        {
            return;
        }
        if (!keep)
        {
            FileText.Restore(path, bytes);
            return;
        }
        Directory.CreateDirectory(kept);
        string at = Path.Combine(kept, Copy("landed"));
        string? before = had is null ? null : $"{at}.before";
        if (had is not null)
        {
            AtomicFile.Write(before!, had);
        }
        string after = $"{at}.after";
        AtomicFile.Write(after, bytes);
        FileText.Restore(path, bytes);
        landed.Add(new Landed(path, new Held(before), new Held(after)) { ThroughLinks = true });
    }

    /// <summary>What goes from its place before these are put there again (to the Trash), and so is not in their way.</summary>
    public IReadOnlyList<string> GoneFirst { get; set; } = [];

    /// <summary>Why they cannot be taken back (or made again, given true) now, naming the first file not as that needs it;
    /// null when each is.</summary>
    public Words? Unlike(bool redo)
    {
        foreach (Landed file in landed)
        {
            string name = Path.GetFileName(file.Path);
            Held held = redo ? file.Before : file.After;
            try
            {
                string? link = file.ThroughLinks ? null : LinkAt(file.Path);
                if (held.IsNothing && !file.ModeAlone)
                {
                    if ((link is not null || File.Exists(file.Path)) && !(redo && GoneFirst.Contains(file.Path, PathNames.Comparer)))
                    {
                        return EditorWords.AlreadyThere(name);
                    }
                }
                else if (link is null && !File.Exists(file.Path))
                {
                    return EditorWords.NoLongerThere(name);
                }
                else if (link != held.Link || (held.Kept is { } bytes && !FileText.Read(file.Path).AsSpan().SequenceEqual(File.ReadAllBytes(bytes))))
                {
                    return EditorWords.ChangedSince(name);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return EditorWords.CouldNotBeRead(name, SystemFailures.Of(error));
            }
        }
        return null;
    }

    /// <summary>Puts each file as it was before the command (or after it, given true), <paramref name="wrote"/> told of each.
    /// Why the disk refused one, those put before it put back first; null once each is.</summary>
    public Words? Put(bool redo, Action<string> wrote)
    {
        List<Landed> put = [];
        foreach (Landed file in redo ? landed : Enumerable.Reverse(landed))
        {
            if (Placed(file, redo) is { } refused)
            {
                List<Words> left = [refused];
                foreach (Landed back in Enumerable.Reverse(put))
                {
                    if (Placed(back, !redo) is { } unput)
                    {
                        left.Add(unput);
                    }
                }
                return left.Skip(1).Aggregate(left[0], EditorWords.ThenAlso);
            }
            put.Add(file);
            wrote(file.Path);
        }
        return null;
    }

    /// <summary>A path given what it held before the command or after it, a link itself and never the file it leads to, or
    /// deleted where nothing was there: why the disk refused that, null once done.</summary>
    private static Words? Placed(Landed file, bool redo)
    {
        Held held = redo ? file.After : file.Before;
        try
        {
            if (held.IsNothing && !file.ModeAlone)
            {
                File.Delete(file.Path);
                TakeAwayEmpty(file.Folders);
            }
            else if (held.Link is { } link)
            {
                InPlace(file.Path, beside => File.CreateSymbolicLink(beside, link));
            }
            else if (held.Kept is { } bytes && !file.ThroughLinks && LinkAt(file.Path) is not null)
            {
                InPlace(file.Path, beside => AtomicFile.Write(beside, File.ReadAllBytes(bytes)));
            }
            else if (held.Kept is { } written)
            {
                FileText.Restore(file.Path, File.ReadAllBytes(written));
            }
            if (!OperatingSystem.IsWindows() && held.Mode is { } mode)
            {
                File.SetUnixFileMode(file.Path, mode);
            }
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return held.IsNothing && !file.ModeAlone ? EditorWords.CouldNotBeDeleted(Path.GetFileName(file.Path), SystemFailures.Of(error))
                : EditorWords.CouldNotBeWritten(Path.GetFileName(file.Path), SystemFailures.Of(error));
        }
    }

    /// <summary>The folders a command made for a file it made, the highest first, taken away from the deepest up while each is
    /// empty: one something else was put in since, and those over it, stay.</summary>
    public static void TakeAwayEmpty(IReadOnlyList<string> folders)
    {
        for (int i = folders.Count - 1; i >= 0; i--)
        {
            try
            {
                if (Directory.Exists(folders[i]) && Directory.EnumerateFileSystemEntries(folders[i]).Any())
                {
                    return;
                }
                Directory.Delete(folders[i]);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return;
            }
        }
    }

    /// <summary>Puts a file or a link made beside a path in place of what is there, so nothing is lost where that is refused.</summary>
    private static void InPlace(string path, Action<string> make)
    {
        string beside = $"{path}.{Guid.NewGuid():N}{FileText.SaveSuffix}";
        try
        {
            make(beside);
            AtomicFile.Move(beside, path);
        }
        catch
        {
            File.Delete(beside);
            throw;
        }
    }
}
