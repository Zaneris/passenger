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
    /// <summary>A file landed, with the kept files of what it held (null for one the command made) and what it was given (null
    /// for one it took away), and whether each could be run, where the system says so of a file.</summary>
    private sealed record Landed(string Path, string? Before, string? After, UnixFileMode? ModeBefore = null, UnixFileMode? ModeAfter = null);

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

    /// <summary>Keeps what files hold before another program, Git, writes, makes or deletes them, a link passed over, as its
    /// bytes are another file's; why the first that could not be read or kept was not, null once each is.</summary>
    public Words? Hold(IReadOnlyList<string> paths)
    {
        foreach (string path in paths.Where(path => !FileLinks.Is(new FileInfo(path))))
        {
            try
            {
                Directory.CreateDirectory(kept);
                holding.Add(new Landed(path, Kept(path, $"{holding.Count.ToString(CultureInfo.InvariantCulture)}.before"), null, ModeOf(path)));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return EditorWords.CouldNotBeRead(Path.GetFileName(path), SystemFailures.Of(error));
            }
        }
        return null;
    }

    /// <summary>Takes what those files hold now, once it has: each it left as it was is none of the command's. Those that
    /// cannot be read now, with why, which Undo leaves as they are.</summary>
    public IReadOnlyList<(string Path, Exception Unread)> Took()
    {
        List<(string, Exception)> unread = [];
        foreach (Landed held in holding.Where(held => !FileLinks.Is(new FileInfo(held.Path))))
        {
            try
            {
                Take(held);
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
            Landed now = held with { After = Kept(held.Path, $"{landed.Count.ToString(CultureInfo.InvariantCulture)}.after"), ModeAfter = ModeOf(held.Path) };
            bool same = now.Before is null ? now.After is null
                : now.After is not null && now.ModeBefore == now.ModeAfter && File.ReadAllBytes(now.Before).AsSpan().SequenceEqual(File.ReadAllBytes(now.After));
            if (!same)
            {
                landed.Add(now);
            }
        }
    }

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
        string at = Path.Combine(kept, landed.Count.ToString(CultureInfo.InvariantCulture));
        string? before = had is null ? null : $"{at}.before";
        if (had is not null)
        {
            AtomicFile.Write(before!, had);
        }
        string after = $"{at}.after";
        AtomicFile.Write(after, bytes);
        FileText.Restore(path, bytes);
        landed.Add(new Landed(path, before, after));
    }

    /// <summary>Why they cannot be taken back (or made again, given true) now, naming the first file not as that needs it;
    /// null when each is.</summary>
    public Words? Unlike(bool redo)
    {
        foreach (Landed file in landed)
        {
            string name = Path.GetFileName(file.Path);
            string? held = redo ? file.Before : file.After;
            try
            {
                if (held is null)
                {
                    if (File.Exists(file.Path))
                    {
                        return EditorWords.AlreadyThere(name);
                    }
                }
                else if (!File.Exists(file.Path))
                {
                    return EditorWords.NoLongerThere(name);
                }
                else if (!FileText.Read(file.Path).AsSpan().SequenceEqual(File.ReadAllBytes(held)))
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

    /// <summary>A file given the bytes it held before the command or after it, or deleted where it was none: why the disk
    /// refused that, null once done.</summary>
    private static Words? Placed(Landed file, bool redo)
    {
        string? held = redo ? file.After : file.Before;
        try
        {
            if (held is null)
            {
                File.Delete(file.Path);
            }
            else
            {
                FileText.Restore(file.Path, File.ReadAllBytes(held));
                if (!OperatingSystem.IsWindows() && (redo ? file.ModeAfter : file.ModeBefore) is { } mode)
                {
                    File.SetUnixFileMode(file.Path, mode);
                }
            }
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return held is null ? EditorWords.CouldNotBeDeleted(Path.GetFileName(file.Path), SystemFailures.Of(error))
                : EditorWords.CouldNotBeWritten(Path.GetFileName(file.Path), SystemFailures.Of(error));
        }
    }
}
