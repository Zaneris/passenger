using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace Passenger.Win32;

/// <summary>What the person's apps keep in the registry (HKEY_CURRENT_USER), one for them all as on Windows: a file for each key below Software, which is a
/// maker's, and one for the rest (<see cref="RegistryText"/>). A file is written whole beside where it goes and put there, by one program at a time, and read
/// again once another program wrote it. One that can't be read is put aside and said, never written over.</summary>
internal sealed class RegistryFiles(string folder, Action<string> says)
{
    public const string Top = "HKEY_CURRENT_USER";

    /// <summary>The names below which each key has a file of its own.</summary>
    private const string Software = "Software", Ending = ".reg", Aside = ".unread";

    private readonly Lock one = new();
    private readonly Dictionary<string, Held> files = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What was last read of a file: its key, null where there is none, and what tells whether it is still as it was read.</summary>
    private sealed class Held
    {
        public RegistryNode? Key { get; set; }

        public (long Length, DateTime Written) Stamp { get; set; }

        /// <summary>Whether it was read long enough after it was written that a later writing has another time.</summary>
        public bool IsRested { get; set; }
    }

    private static bool IsSoftware(string name) => string.Equals(name, Software, StringComparison.OrdinalIgnoreCase);

    /// <summary>Asks something of a key as it is now, null where it isn't there. The person's own and Software always are.</summary>
    /// <exception cref="IOException">Its file can't be read.</exception>
    public T Read<T>(string[] path, Func<RegistryNode?, T> asks)
    {
        lock (one)
        {
            (string file, string above, string[] names) = PlaceOf(path);
            RegistryNode? key = Load(file, above, isAlone: false).Key?.Find(names.AsSpan(1));
            if (path.Length > 1 || (path.Length == 1 && !IsSoftware(path[0])))
            {
                return asks(key);
            }
            RegistryNode shown = new(names[^1]);
            shown.Values.AddRange(key?.Values ?? []);
            foreach (RegistryNode below in path.Length == 1 ? Makers() : (key?.Below.Values.Where(each => !IsSoftware(each.Name)) ?? []).Append(new RegistryNode(Software)))
            {
                shown.Below[below.Name] = below;
            }
            return asks(shown);
        }
    }

    /// <summary>Makes a key and those above it that aren't there; whether it made any.</summary>
    /// <param name="isPassing">Whether what it makes is kept in no file.</param>
    /// <exception cref="InvalidOperationException">A lasting key is asked for below one kept in no file.</exception>
    public bool Make(string[] path, bool isPassing)
    {
        lock (one)
        {
            using FileStream alone = Hold();
            (string file, string above, string[] names) = PlaceOf(path);
            Held held = Load(file, above, isAlone: true);
            bool made = held.Key is null;
            RegistryNode at = held.Key ??= new RegistryNode(names[0]) { IsPassing = isPassing && names.Length < path.Length };
            foreach (string name in names.Skip(1))
            {
                if (!at.Below.TryGetValue(name, out RegistryNode? next))
                {
                    if (at.IsPassing && !isPassing)
                    {
                        throw new InvalidOperationException(name);
                    }
                    at.Below[name] = next = new RegistryNode(name) { IsPassing = isPassing };
                    made = true;
                }
                at = next;
            }
            if (made && !at.IsPassing)
            {
                Save(file, above, held);
            }
            return made;
        }
    }

    /// <summary>Changes a key that is there; false where it isn't, or where the change says it made none.</summary>
    public bool Change(string[] path, Func<RegistryNode, bool> change)
    {
        lock (one)
        {
            using FileStream alone = Hold();
            (string file, string above, string[] names) = PlaceOf(path);
            Held held = Load(file, above, isAlone: true);
            if (held.Key?.Find(names.AsSpan(1)) is not { } key || !change(key))
            {
                return false;
            }
            if (!key.IsPassing)
            {
                Save(file, above, held);
            }
            return true;
        }
    }

    /// <summary>Takes a key away with all below it; false where it isn't there.</summary>
    public bool Remove(string[] path)
    {
        if (path is not [string first, _] || !IsSoftware(first))
        {
            return Change(path[..^1], above => above.Below.Remove(path[^1]));
        }
        lock (one)
        {
            using FileStream alone = Hold();
            (string file, string above, _) = PlaceOf(path);
            bool there = Load(file, above, isAlone: true).Key is not null;
            File.Delete(file);
            files.Remove(file);
            return there;
        }
    }

    /// <summary>The file a key is in, what stands before the path of the file's own key, and the names from that one on.</summary>
    private (string File, string Above, string[] Names) PlaceOf(string[] path) => path is [string first, string maker, ..] && IsSoftware(first)
        ? (FileOf(maker), $@"{Top}\{Software}\", path[1..]) : (Path.Combine(folder, Top + Ending), string.Empty, [Top, .. path]);

    /// <summary>The file of a key below Software: the one there is whatever the case of its letters, or where a new one goes.</summary>
    private string FileOf(string maker)
    {
        string inside = Path.Combine(folder, Software), name = FileNameOf(maker) + Ending, file = Path.Combine(inside, name);
        return File.Exists(file) || !Directory.Exists(inside) ? file
            : Directory.EnumerateFiles(inside, "*" + Ending).FirstOrDefault(each => string.Equals(Path.GetFileName(each), name, StringComparison.OrdinalIgnoreCase)) ?? file;
    }

    /// <summary>A key's name as a file may have it: what a disk takes otherwise is written by its bytes, and a name too long for one by its hash. The key's own
    /// name stands in the file.</summary>
    internal static string FileNameOf(string maker)
    {
        const int Longest = 180, OfHash = 32;
        bool isOne = maker.IsNormalized();
        StringBuilder name = new();
        Span<byte> bytes = stackalloc byte[4];
        foreach (Rune each in maker.EnumerateRunes())
        {
            bool atEdge = name.Length == 0 ? each.Value == '.' : each.Value is '.' or ' ' && name.Length == maker.Length - 1;
            if (atEdge || (each.IsAscii ? "%/:\"*?<>|".Contains((char)each.Value, StringComparison.Ordinal) : !isOne))
            {
                foreach (byte part in bytes[..each.EncodeToUtf8(bytes)])
                {
                    name.Append('%').Append(Convert.ToHexString([part]));
                }
            }
            else
            {
                name.Append(each.ToString());
            }
        }
        return Encoding.UTF8.GetByteCount(name.ToString()) <= Longest ? name.ToString() : "%" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(maker.ToUpperInvariant())))[..OfHash];
    }

    /// <summary>The keys below Software: those with a file, but for one that can't be read now, and those kept in none.</summary>
    private IEnumerable<RegistryNode> Makers()
    {
        string inside = Path.Combine(folder, Software);
        foreach (string file in Directory.Exists(inside) ? Directory.GetFiles(inside, "*" + Ending) : [])
        {
            RegistryNode? key = null;
            try
            {
                key = Load(file, $@"{Top}\{Software}\", isAlone: false).Key;
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
            {
                says($"{file} can't be read: {unread.Message}");
            }
            if (key is not null)
            {
                yield return key;
            }
        }
        foreach (Held held in files.Values.Where(held => held.Key is { IsPassing: true }).ToArray())
        {
            yield return held.Key!;
        }
    }

    /// <summary>What a file holds now, read again only where it is another than it was.</summary>
    /// <param name="isAlone">Whether this program holds the files, so none other writes them meanwhile.</param>
    private Held Load(string file, string above, bool isAlone)
    {
        const int Rest = 50;
        if (!files.TryGetValue(file, out Held? held))
        {
            files[file] = held = new Held();
        }
        FileInfo at = new(End(file));
        if (!at.Exists)
        {
            (held.Key, held.Stamp) = (held.Key is { IsPassing: true } passing ? passing : null, default);
            return held;
        }
        (long, DateTime) stamp = (at.Length, at.LastWriteTimeUtc);
        if (held.Stamp == stamp && held.IsRested)
        {
            return held;
        }
        bool isRested = (DateTime.UtcNow - at.LastWriteTimeUtc).Duration() > TimeSpan.FromMilliseconds(Rest);
        RegistryNode read;
        try
        {
            read = RegistryText.Read(File.ReadAllText(at.FullName), above);
        }
        catch (FormatException wrong)
        {
            if (!isAlone)
            {
                using FileStream alone = Hold();
                return Load(file, above, isAlone: true);
            }
            if (!isRested)
            {
                // A person's editor may be in the midst of writing it.
                Thread.Sleep(Rest * 2);
                return Load(file, above, isAlone);
            }
            PutAside(at.FullName, wrong);
            (held.Key, held.Stamp) = (null, default);
            return held;
        }
        if (held.Key is { } before)
        {
            read.TakePassing(before);
        }
        (held.Key, held.Stamp, held.IsRested) = (read, stamp, isRested);
        return held;
    }

    /// <summary>The file itself where one is kept elsewhere and linked to, as with a person's dotfiles.</summary>
    private static string End(string file) => new FileInfo(file) is { LinkTarget: not null } link ? link.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? file : file;

    private void PutAside(string file, FormatException wrong)
    {
        string aside = file + Aside;
        for (int number = 2; Path.Exists(aside); number++)
        {
            aside = $"{file}{Aside}{number}";
        }
        File.Move(file, aside);
        says($"{file} can't be read, as {wrong.Message}: it is {aside} now, and what it held isn't there for the program until it is mended and has its name again");
    }

    /// <summary>Holds the files against every other program of the person's, for as long as what it gives is open.</summary>
    /// <exception cref="IOException">Another holds them for too long.</exception>
    private FileStream Hold()
    {
        const int Most = 5;
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(Path.Combine(folder, Software));
        }
        else
        {
            const UnixFileMode Persons = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            Directory.CreateDirectory(folder, Persons);
            Directory.CreateDirectory(Path.Combine(folder, Software), Persons);
        }
        long from = Stopwatch.GetTimestamp();
        while (true)
        {
            try
            {
                return new FileStream(Path.Combine(folder, "lock"), Persons(FileMode.OpenOrCreate));
            }
            catch (IOException) when (Stopwatch.GetElapsedTime(from).TotalSeconds < Most)
            {
                Thread.Sleep(2);
            }
        }
    }

    /// <summary>How a file only the person may read is opened to write, by this program alone.</summary>
    private static FileStreamOptions Persons(FileMode mode)
    {
        FileStreamOptions options = new() { Mode = mode, Access = FileAccess.ReadWrite, Share = FileShare.None };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }
        return options;
    }

    private static void Save(string file, string above, Held held)
    {
        // Read again whatever comes of it, as a change that wasn't written isn't one.
        held.Stamp = default;
        string end = End(file), written = $"{end}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (StreamWriter writes = new(new FileStream(written, Persons(FileMode.CreateNew))))
            {
                writes.Write(RegistryText.Written(above + held.Key!.Name, held.Key));
            }
            File.Move(written, end, overwrite: true);
        }
        finally
        {
            File.Delete(written);
        }
    }
}
