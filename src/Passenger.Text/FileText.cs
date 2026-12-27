using System.Text;
using Passenger.Core;

namespace Passenger.Text;

/// <summary>A file's text and how it was stored, so saving writes it back the same way: the same encoding (or UTF-8,
/// when that cannot hold what was typed), a byte-order mark only if it had one, and its own line endings (kept by the
/// document, but for a CR file's lone carriage returns, held as '\n' and written back as they were). A binary file's is only
/// its bytes to look at (<see cref="Bytes"/>), never written back.</summary>
public sealed record FileText(string Text, Encoding Encoding, bool HasBom, bool CrBreaks = false, bool IsBinary = false)
{
    /// <summary>How much of a file is checked for a NUL byte before it is called binary.</summary>
    public const int BinaryProbe = 8000;

    /// <summary>Windows' ERROR_SHARING_VIOLATION and ERROR_LOCK_VIOLATION as an IOException's HResult.</summary>
    private const int SharingViolation = unchecked((int)0x80070020);
    private const int LockViolation = unchecked((int)0x80070021);

    /// <summary>How many times a write another program holds the file against is made, <see cref="HeldPause"/> apart: two
    /// seconds.</summary>
    private const int HeldAttempts = 40;

    /// <summary>How long a save another program holds its file against waits before it tries again.</summary>
    private static readonly TimeSpan HeldPause = TimeSpan.FromMilliseconds(50);

    /// <summary>Saves still landing, by the file each writes (a link's target): one whose file another program held
    /// (Windows), then each save of that file made meanwhile, which lands after it. Each has the last one's task, how many
    /// are left, and the bytes the last one lands, which a read of the file gets meanwhile.</summary>
    private static readonly Dictionary<string, (Task<Exception?> Last, int Count, byte[] Bytes)> Landing = new(PathNames.Comparer);

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public string EncodingName => FileEncoding.Of(Encoding, HasBom).Name;

    /// <summary>Reads a file as text, or returns null for one that looks binary. A BOM says its encoding; without one
    /// it is read in <paramref name="chosen"/> (one the person chose for it) when that reads every byte, else as UTF-8
    /// if it decodes as UTF-8, and otherwise in the 8-bit encoding its .editorconfig's <c>charset</c> names (latin1),
    /// else the system's (<see cref="FileEncoding.EightBit"/>).</summary>
    public static FileText? Load(string path, Encoding? chosen = null) => FromBytes(Read(path), chosen, () => EditorConfig.For(path).Charset);

    /// <summary>A file's bytes as text, as <see cref="Load"/> reads them (Local History's versions of a file):
    /// <paramref name="configured"/> is the encoding its .editorconfig names, asked only of bytes that are not UTF-8.</summary>
    public static FileText? FromBytes(ReadOnlySpan<byte> bytes, Encoding? chosen = null, Func<FileEncoding?>? configured = null) =>
        FromBytes(bytes, chosen, configured, FileEncoding.EightBit);

    /// <summary>A file's bytes as text on a system that reads bytes not UTF-8 in <paramref name="system"/>.</summary>
    internal static FileText? FromBytes(ReadOnlySpan<byte> bytes, Encoding? chosen, Func<FileEncoding?>? configured, FileEncoding system)
    {
        if (Bom(bytes) is { } bom)
        {
            return Decode(bytes, bom);
        }
        if (LooksBinary(bytes))
        {
            return null;
        }
        if (chosen is not null and not UnicodeEncoding && Strict(chosen, bytes) is { } read)
        {
            return Held(read, chosen, false);
        }
        try
        {
            return Held(StrictUtf8.GetString(bytes), new UTF8Encoding(false), false);
        }
        catch (DecoderFallbackException)
        {
            Encoding eightBit = configured?.Invoke() is { IsUnicode: false } named ? named.Encoding : system.Encoding;
            // Latin-1 reads every byte, for one the 8-bit encoding has no character for.
            return Strict(eightBit, bytes) is { } text ? Held(text, eightBit, false) : Held(Encoding.Latin1.GetString(bytes), Encoding.Latin1, false);
        }
    }

    /// <summary>A binary file's bytes as text to look at: each byte its Latin-1 character, and a C0 control but tab and
    /// line feed its Control Pictures sign (NUL as ␀, DEL as ␡) and a C1 control a middle dot, so every byte shows and
    /// only a line feed breaks a line.</summary>
    public static FileText Bytes(string path)
    {
        byte[] bytes = Read(path);
        string text = string.Create(bytes.Length, bytes, static (chars, bytes) =>
        {
            for (int i = 0; i < bytes.Length; i++)
            {
                byte b = bytes[i];
                chars[i] = b switch
                {
                    (byte)'\t' or (byte)'\n' => (char)b,
                    < 0x20 => (char)(0x2400 + b),
                    0x7F => '\u2421',
                    >= 0x80 and < 0xA0 => '\u00B7',
                    _ => (char)b,
                };
            }
        });
        return new FileText(text, Encoding.Latin1, false, IsBinary: true);
    }

    /// <summary>Whether a file's bytes are binary, the one rule every reader of the folder's files keeps (the editor,
    /// Find in Files, Find Usages, Local History): no BOM, and a NUL byte in the first few kilobytes. A UTF-16 file's
    /// BOM makes it text, NULs and all.</summary>
    public static bool LooksBinary(ReadOnlySpan<byte> bytes) =>
        Bom(bytes) is null && bytes[..Math.Min(bytes.Length, BinaryProbe)].Contains((byte)0);

    /// <summary>The encoding a byte-order mark at the start of the bytes is, or null without one. UTF-32 LE's mark begins
    /// with UTF-16 LE's, so it is asked first.</summary>
    public static Encoding? Bom(ReadOnlySpan<byte> bytes) =>
        bytes.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? new UTF8Encoding(true)
        : bytes.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE, 0x00, 0x00]) ? new UTF32Encoding(bigEndian: false, byteOrderMark: true)
        : bytes.StartsWith((ReadOnlySpan<byte>)[0x00, 0x00, 0xFE, 0xFF]) ? new UTF32Encoding(bigEndian: true, byteOrderMark: true)
        : bytes.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]) ? Encoding.Unicode
        : bytes.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]) ? Encoding.BigEndianUnicode
        : null;

    /// <summary>A file's bytes as text in the encoding the BOM they start with says, left out, or else as UTF-8, a byte it
    /// does not read becoming its replacement character, as a reader that looks for a BOM reads them: decoded at their
    /// length into one string, with no buffer grown on the way.</summary>
    public static string Decoded(ReadOnlySpan<byte> bytes) =>
        Bom(bytes) is { } marked ? marked.GetString(bytes[Preamble(marked).Length..]) : Encoding.UTF8.GetString(bytes);

    /// <summary>A file's bytes read in an encoding, leaving out the BOM they start with when it is that encoding's; a
    /// byte it does not read becomes its replacement character.</summary>
    public static FileText Decode(ReadOnlySpan<byte> bytes, Encoding encoding)
    {
        byte[] preamble = Preamble(encoding);
        bool bom = preamble.Length > 0 && bytes.StartsWith(preamble);
        return Held(encoding.GetString(bytes[(bom ? preamble.Length : 0)..]), encoding, bom);
    }

    /// <summary>The bytes of an encoding's BOM, whether or not it writes one itself.</summary>
    public static byte[] Preamble(Encoding encoding) => encoding.CodePage switch
    {
        65001 => [0xEF, 0xBB, 0xBF],
        1200 => [0xFF, 0xFE],
        1201 => [0xFE, 0xFF],
        12000 => [0xFF, 0xFE, 0x00, 0x00],
        12001 => [0x00, 0x00, 0xFE, 0xFF],
        _ => encoding.GetPreamble(),
    };

    /// <summary>A text as the editor holds it: a CR file's (lone carriage returns, and no '\n') with each as '\n', since
    /// the editor's lines end only there.</summary>
    private static FileText Held(string text, Encoding encoding, bool bom) =>
        text.Contains('\r', StringComparison.Ordinal) && !text.Contains('\n', StringComparison.Ordinal)
            ? new FileText(text.Replace('\r', '\n'), encoding, bom, CrBreaks: true)
            : new FileText(text, encoding, bom);

    /// <summary>Bytes read in an encoding that reads every one of them, or null when one is not in it.</summary>
    private static string? Strict(Encoding encoding, ReadOnlySpan<byte> bytes)
    {
        Encoding strict = (Encoding)encoding.Clone();
        strict.DecoderFallback = DecoderFallback.ExceptionFallback;
        try
        {
            return strict.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    /// <summary>A file's bytes, read sharing writes and deletes, so the read is never in another program's way (a
    /// checkout that deletes the file first); while a save of it is still landing, the bytes it lands, which the file is
    /// about to hold (<see cref="Landed(string)"/>).</summary>
    public static byte[] Read(string path) => LandingBytes(path) ?? FromDisk(path);

    /// <summary>A file's bytes to read as they come rather than whole, as <see cref="Read"/> gives them.</summary>
    public static Stream OpenRead(string path) => LandingBytes(path) is { } landing
        ? new MemoryStream(landing, writable: false)
        : new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 0);

    /// <summary>The bytes the last save of a file still landing lands, or null when none is.</summary>
    private static byte[]? LandingBytes(string path) => LandingOf(path)?.Bytes;

    /// <summary>The save of a file still landing last, which ends once it has, with what kept it from landing (or null);
    /// null when none is. A save Windows refuses while another program holds the file lands off the caller's thread, the
    /// saves of that file made meanwhile after it, in order.</summary>
    public static Task<Exception?>? Landed(string path) => LandingOf(path)?.Last;

    /// <summary>A file's save still landing, by the file a link names; null when none is, asked without the file's target
    /// where no save is landing at all.</summary>
    private static (Task<Exception?> Last, int Count, byte[] Bytes)? LandingOf(string path)
    {
        lock (Landing)
        {
            if (Landing.Count == 0)
            {
                return null;
            }
        }
        // A share's is kept by its path as written: where a link there leads is its host's to say.
        string target = Path.GetFullPath(FoundPaths.IsRemote(path) ? path : AtomicFile.Target(path));
        lock (Landing)
        {
            return Landing.TryGetValue(target, out (Task<Exception?> Last, int Count, byte[] Bytes) landing) ? landing : null;
        }
    }

    /// <summary>Each file with a save still landing (a link's target), and the last of its saves (<see cref="Landed(string)"/>).</summary>
    public static IReadOnlyList<(string Path, Task<Exception?> Last)> Landings()
    {
        lock (Landing)
        {
            return [.. Landing.Select(l => (l.Key, l.Value.Last))];
        }
    }

    /// <summary>Every save still landing, ended: the process's last wait, so none is cut short.</summary>
    public static Task AllLanded()
    {
        lock (Landing)
        {
            return Task.WhenAll(Landing.Values.Select(l => l.Last));
        }
    }

    private static byte[] FromDisk(string path)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 0);
        return ReadRest(stream, []);
    }

    /// <summary>A file's bytes: <paramref name="begun"/>, what was read of <paramref name="stream"/> first, and the rest, in
    /// one array of the length the stream has, read on to its end where it has grown since (another program writing it),
    /// short where it has shrunk; a stream of no length (a pipe) read as it comes.</summary>
    public static byte[] ReadRest(Stream stream, ReadOnlySpan<byte> begun)
    {
        if (!stream.CanSeek || stream.Length > Array.MaxLength)
        {
            using MemoryStream all = new();
            all.Write(begun);
            stream.CopyTo(all);
            return all.ToArray();
        }
        byte[] bytes = new byte[Math.Max(stream.Length, begun.Length)];
        begun.CopyTo(bytes);
        int read = begun.Length + stream.ReadAtLeast(bytes.AsSpan(begun.Length), bytes.Length - begun.Length, throwOnEndOfStream: false);
        if (read < bytes.Length)
        {
            return bytes[..read];
        }
        int more = stream.ReadByte();
        if (more < 0)
        {
            return bytes;
        }
        using MemoryStream grown = new();
        grown.Write(bytes);
        grown.WriteByte((byte)more);
        stream.CopyTo(grown);
        return grown.ToArray();
    }

    /// <summary>A file about to be written by a save, so a folder watcher takes it for the change it is rather than a
    /// new file (a save writes a temporary file beside it and moves it over). The process's, as saves come from any
    /// window: each window's watcher and each folder's Local History tell their own by its path.</summary>
    public static event Action<string>? Writing;

    /// <summary>A file a save wrote, once it holds the bytes written: its path as given, what it held before (null when
    /// there was no file, or it was too large to keep or could not be read) and the bytes (null for a file written as it
    /// was made, <see cref="WriteAsync"/>, too large to keep). Local History keeps both. Raised on the saving thread, or the
    /// pool's for a save that landed later (<see cref="Landed(string)"/>).</summary>
    public static event Action<string, byte[]?, byte[]?>? Wrote;

    /// <summary>A save's temporary file, holding the save's bytes, about to take its file's place: raised on the saving
    /// thread, for a test of what hears the temporary file while a slow disk keeps it there.</summary>
    public static event Action<string>? Placing;

    /// <summary>Whether a path lies in a store of secrets a tool keeps (.NET's user secrets, Aspire's), as the App names them:
    /// on macOS and Linux each folder a write makes there is only its owner's to enter, and each file written there, new or
    /// not, only its owner's to read, as those tools make each. None where unset.</summary>
    public static Func<string, bool>? Secret { get; set; }

    /// <summary>How large a file's content Local History keeps, and so reads before a save writes over it.</summary>
    public const int KeptLimit = 20 * 1024 * 1024;

    /// <summary>The end of the name of the temporary file a save writes first, and of the old file a replace sets aside,
    /// which nothing but the save should see: a '.user' file, which a .NET project's items leave out (the SDK's
    /// DefaultItemExcludes), so dotnet watch never takes one for a file added to the project and loads the projects again,
    /// however long the save keeps it there.</summary>
    public const string SaveSuffix = ".passenger-save.user";

    /// <summary>Whether a path is a save's temporary file, there beside its file for the moment the save writes: what
    /// reads the folder meanwhile (the folder watcher, Git's status, Go to File's index, the Explorer) passes it over
    /// rather than take it for a new file.</summary>
    public static bool IsSaving(string path) => IsSaving(path.AsSpan());

    /// <inheritdoc cref="IsSaving(string)"/>
    public static bool IsSaving(ReadOnlySpan<char> path) => path.EndsWith(SaveSuffix, StringComparison.Ordinal);

    /// <summary>Writes through a temporary file beside the target, so a failed write never leaves a half-written one; a
    /// symlink is written through to its target, the file keeps what it was (<see cref="Over"/>) or is made only its owner's
    /// (<paramref name="ownersAlone"/>, <see cref="ModeOf"/>), one new or deleted since it was opened is made, a read-only one
    /// refused. A text the encoding cannot hold is written as UTF-8, the result saying so; a CR file (<paramref name="crBreaks"/>)
    /// has each break written as '\r'. A folder gone is made again only given <paramref name="makeFolder"/> (<see cref="FolderGoneException"/>).</summary>
    public static (FileText Written, Words? Converted) Save(string path, string text, Encoding encoding, bool bom, bool crBreaks = false, bool makeFolder = true,
        bool ownersAlone = false)
    {
        HoldToShare(path);
        string? unheld = Unheld(encoding, text);
        FileText written = unheld is null ? new FileText(text, encoding, bom, crBreaks) : new FileText(text, new UTF8Encoding(false), false, crBreaks);
        Writing?.Invoke(path);
        Write(path, Encoded(text, written.Encoding, written.HasBom, crBreaks), written.Encoding, makeFolder, ownersAlone);
        return (written, Converted(path, encoding, bom, unheld));
    }

    /// <summary>Refuses a write on the window's thread to a share that isn't answering, which would keep it waiting.</summary>
    private static void HoldToShare(string path)
    {
        if (!RemoteVolume.Reaches(path))
        {
            throw new ShareAwayException(RemoteVolume.Of(path)!.Name);
        }
    }

    /// <summary>Writes a file on a share as <see cref="Save"/> does, all of it off the caller's thread: its host, when away,
    /// keeps who asks waiting for as long as the system tries it. The save lands after the file's last still landing, as any
    /// (<see cref="Landed(string)"/>), once <paramref name="first"/> has seen the bytes the disk holds, null for none, what it
    /// throws refusing it.</summary>
    public static (FileText Written, Words? Converted, Task<Exception?> Landing) SaveOnShare(string path, string text, Encoding encoding, bool bom, bool crBreaks,
        bool makeFolder, Action<byte[]?> first)
    {
        string? unheld = Unheld(encoding, text);
        FileText written = unheld is null ? new FileText(text, encoding, bom, crBreaks) : new FileText(text, new UTF8Encoding(false), false, crBreaks);
        byte[] bytes = Encoded(text, written.Encoding, written.HasBom, crBreaks);
        string key = Path.GetFullPath(path);
        Task<Exception?> landing;
        lock (Landing)
        {
            (Task<Exception?> Last, int Count, byte[] Bytes)? earlier = Landing.TryGetValue(key, out (Task<Exception?> Last, int Count, byte[] Bytes) under) ? under : null;
            landing = LandOnShareAsync(path, key, bytes, written.Encoding, makeFolder, first, earlier?.Last);
            Landing[key] = (landing, (earlier?.Count ?? 0) + 1, bytes);
        }
        return (written, Converted(path, encoding, bom, unheld), landing);
    }

    /// <summary>What a save says of a text its encoding could not hold, written as UTF-8; null where it held it all.</summary>
    private static Words? Converted(string path, Encoding encoding, bool bom, string? unheld) =>
        unheld is null ? null : TextWords.SavedAsUtf8(Path.GetFileName(path), FileEncoding.Of(encoding, bom).Name, unheld);

    /// <summary>Writes a file the IDE makes as its .editorconfig asks, as <see cref="Save"/> writes: each of the text's breaks
    /// as <c>end_of_line</c> says (else '\n'), in the encoding <c>charset</c> names (else UTF-8 without a BOM).</summary>
    /// <param name="ownersAlone">As <see cref="Save"/>'s.</param>
    public static (FileText Written, Words? Converted) SaveNew(string path, string text, bool ownersAlone = false)
    {
        (string conventional, FileEncoding charset, bool crBreaks) = Conventional(path, text);
        return Save(path, conventional, charset.Encoding, charset.Bom, crBreaks, ownersAlone: ownersAlone);
    }

    /// <summary>Writes a file the IDE makes, as <see cref="SaveNew"/> does, only where no file is there yet: one there
    /// already, or made by another program while this one is written, is left as it is. What was written, or null where a
    /// file was there.</summary>
    public static (FileText Written, Words? Converted)? SaveNewOnly(string path, string text)
    {
        HoldToShare(path);
        if (File.Exists(path) || new FileInfo(path).LinkTarget is not null)
        {
            return null;
        }
        (string conventional, FileEncoding charset, bool crBreaks) = Conventional(path, text);
        string? unheld = Unheld(charset.Encoding, conventional);
        FileText written = unheld is null ? new FileText(conventional, charset.Encoding, charset.Bom, crBreaks) : new FileText(conventional, new UTF8Encoding(false), false, crBreaks);
        byte[] bytes = Encoded(conventional, written.Encoding, written.HasBom, crBreaks);
        string full = Path.GetFullPath(path);
        MadeFolder(Path.GetDirectoryName(full)!);
        bool placed = false;
        Writing?.Invoke(path);
        AtomicFile.Write(path, bytes, ModeOf(full), SaveSuffix, (temporary, at) => placed = AtomicFile.MoveNew(temporary, at));
        if (!placed)
        {
            return null;
        }
        Wrote?.Invoke(path, null, bytes);
        return (written, Converted(path, charset.Encoding, charset.Bom, unheld));
    }

    /// <summary>A new file's text, encoding and breaks as its .editorconfig asks: each break as <c>end_of_line</c> says (else
    /// '\n'), in the encoding <c>charset</c> names (else UTF-8 without a BOM).</summary>
    private static (string Text, FileEncoding Charset, bool CrBreaks) Conventional(string path, string text)
    {
        EditorConfig conventions = EditorConfig.For(path);
        LineSeparator separator = conventions.EndOfLine ?? LineSeparator.LF;
        return (LineEndings.In(text, separator.Held()), conventions.Charset ?? FileEncoding.Utf8, separator == LineSeparator.CR);
    }

    /// <summary>Writes a file whole as <paramref name="fill"/> makes its bytes in <paramref name="encoding"/> (an export's rows),
    /// never held whole, as <see cref="Save"/> writes, through a temporary file put in its place where <paramref name="placing"/>,
    /// told the bytes written, runs the put it is given (in a command of Undo), told where the file it replaces went if set
    /// aside first (the Trash): a read-only file refused, its metadata kept, Local History told what it held and holds (<see
    /// cref="KeptLimit"/>). A failure or a stop of the fill's is thrown, the file left as it was, as where the put never runs.</summary>
    public static Task WriteAsync(string path, Encoding? encoding, Func<Stream, Task> fill, Func<long, Action<string?>, Task> placing)
    {
        string target = Path.GetFullPath(AtomicFile.Target(path));
        bool moved = false;
        string? aside = null;
        return AtomicFile.WriteAsync(target, fill, ModeOf(target), SaveSuffix, (temporary, at) =>
        {
            moved = true;
            if (OperatingSystem.IsMacOS() && (aside ?? at) is var had && File.Exists(had))
            {
                MacFileMetadata.Copy(had, temporary, encoding);
            }
            Placing?.Invoke(temporary);
            Over(temporary, at);
        }, (written, put) => placing(written, setAside =>
        {
            aside = setAside;
            Writing?.Invoke(path);
            if (new FileInfo(target) is { Exists: true, IsReadOnly: true })
            {
                throw new ReadOnlyFileException(path);
            }
            byte[]? before = Wrote is not null && File.Exists(aside ?? target) ? Before(aside ?? target) : null;
            put();
            if (!moved && OperatingSystem.IsMacOS())
            {
                MacFileMetadata.Encoded(target, encoding);
            }
            Wrote?.Invoke(path, before, Wrote is not null ? Before(target) : null);
        }));
    }

    /// <summary>A text's bytes and their encoding as the IDE writes a file whole with it (an export, <see cref="WriteAsync"/>):
    /// over the file there as it was stored (<see cref="SaveOver"/>), else as its .editorconfig asks a new one
    /// (<see cref="SaveNew"/>); a text the encoding cannot hold as UTF-8.</summary>
    public static (byte[] Bytes, Encoding Encoding) Whole(string path, string text)
    {
        string written = text;
        Encoding encoding;
        bool bom;
        bool crBreaks;
        if (File.Exists(path) && Load(path) is { } had)
        {
            (encoding, bom, crBreaks) = (had.Encoding, had.HasBom, had.CrBreaks);
        }
        else
        {
            (string conventional, FileEncoding charset, bool breaks) = Conventional(path, text);
            (written, encoding, bom, crBreaks) = (conventional, charset.Encoding, charset.Bom, breaks);
        }
        if (Unheld(encoding, written) is not null)
        {
            (encoding, bom) = (new UTF8Encoding(false), false);
        }
        return (Encoded(written, encoding, bom, crBreaks), encoding);
    }

    /// <summary>Writes a file's new text as the file was stored (<paramref name="had"/>), as <see cref="Save"/> writes: its
    /// encoding and byte order mark, and a CR file's breaks as '\r'.</summary>
    /// <param name="ownersAlone">As <see cref="Save"/>'s.</param>
    public static (FileText Written, Words? Converted) SaveOver(string path, FileText had, string text, bool ownersAlone = false) =>
        Save(path, text, had.Encoding, had.HasBom, had.CrBreaks, ownersAlone: ownersAlone);

    /// <summary>The line break its text holds, which what is added to it takes: "\r\n" where its first line ends so, else
    /// '\n' (a CR file's, held so).</summary>
    public string Break => TextDocument.DetectLineEnding(Text);

    /// <summary>A text's bytes as a save writes them: in the encoding, after its BOM when it has one, a CR file's breaks
    /// as '\r'.</summary>
    public static byte[] Encoded(string text, Encoding encoding, bool bom, bool crBreaks = false)
    {
        byte[] body = encoding.GetBytes(crBreaks ? LineEndings.In(text, "\r") : text);
        return bom ? [.. Preamble(encoding), .. body] : body;
    }

    /// <summary>Writes a file's bytes as they were, as a save writes: Local History's revert of a file not open, or of one
    /// deleted since, a file landed whole, and a copy's bytes made again.</summary>
    public static void Restore(string path, byte[] bytes)
    {
        HoldToShare(path);
        Writing?.Invoke(path);
        Write(path, bytes, null, makeFolder: true, ownersAlone: false);
    }

    /// <summary>Whether a file (through a symlink, its target) is there and marked read-only, as Perforce and TFVC mark a
    /// file not checked out: by its read-only attribute on Windows, by its write permission for this user elsewhere. No
    /// write of Passenger's replaces one (<see cref="ReadOnlyFileException"/>).</summary>
    public static bool IsReadOnly(string path)
    {
        try
        {
            return new FileInfo(AtomicFile.Target(path)) is { Exists: true, IsReadOnly: true };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Clear Read-Only Status using the file system: the attribute cleared on Windows, and elsewhere the owner
    /// given write permission.</summary>
    public static void MakeWritable(string path)
    {
        string target = AtomicFile.Target(path);
        File.SetAttributes(target, File.GetAttributes(target) & ~FileAttributes.ReadOnly);
    }

    private const UnixFileMode OwnersFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    private const UnixFileMode OwnersFolder = OwnersFile | UnixFileMode.UserExecute;

    private const UnixFileMode Others = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
        | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

    /// <summary>The mode a write gives a file (a full path) on macOS and Linux: only its owner's to read and write where it lies
    /// in a store of secrets (<see cref="Secret"/>), its writer asks so (<paramref name="ownersAlone"/>), or it is new in a
    /// folder only its owner may enter, so it is as private as its folder from its making; else the mode it had, or none, the
    /// system's default, for a new one. None on Windows, where a new file takes its folder's access and one written over keeps its own.</summary>
    private static UnixFileMode? ModeOf(string target, bool ownersAlone = false)
    {
        if (OperatingSystem.IsWindows())
        {
            return null;
        }
        if (ownersAlone || Secret?.Invoke(target) == true)
        {
            return OwnersFile;
        }
        return File.Exists(target) ? File.GetUnixFileMode(target)
            : (File.GetUnixFileMode(Path.GetDirectoryName(target)!) & Others) == 0 ? OwnersFile : null;
    }

    /// <summary>Makes the folder a new file goes in, with each above it not there: in a store of secrets (<see cref="Secret"/>)
    /// only its owner's to enter on macOS and Linux, as the tools that keep them make theirs.</summary>
    private static void MadeFolder(string folder)
    {
        if (!OperatingSystem.IsWindows() && Secret?.Invoke(folder) == true)
        {
            Directory.CreateDirectory(folder, OwnersFolder);
        }
        else
        {
            Directory.CreateDirectory(folder);
        }
    }

    /// <summary>What a write of a file goes by: whether it is there, where its link leads and the mode it takes, its folder made
    /// where it may be; a read-only file, or a folder gone that may not be, refused.</summary>
    private static (bool There, string Target, UnixFileMode? Mode) Ready(string path, bool makeFolder, bool ownersAlone)
    {
        bool there = File.Exists(path) || new FileInfo(path).LinkTarget is not null;
        string target = AtomicFile.Target(path);
        if (!there)
        {
            string folder = Path.GetDirectoryName(target)!;
            if (!makeFolder && !Directory.Exists(folder))
            {
                throw new FolderGoneException(folder);
            }
            MadeFolder(folder);
        }
        else if (new FileInfo(target) is { Exists: true, IsReadOnly: true })
        {
            // A move over it would replace it on macOS and Linux, where only its folder's permissions are asked.
            throw new ReadOnlyFileException(path);
        }
        target = Path.GetFullPath(target);
        return (there, target, ModeOf(target, ownersAlone));
    }

    /// <summary>Whether a share's file is there, as its host says: one that is not reached throws, where <see cref="File.Exists"/>
    /// answers for it as for a file gone.</summary>
    private static bool IsThere(string path)
    {
        try
        {
            File.GetAttributes(path);
            return true;
        }
        catch (Exception missing) when (missing is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
    }

    private static async Task<Exception?> LandOnShareAsync(string path, string key, byte[] bytes, Encoding encoding, bool makeFolder, Action<byte[]?> first,
        Task<Exception?>? earlier)
    {
        // Its end takes it out of those landing, where its caller has yet to put it.
        await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        try
        {
            if (earlier is not null)
            {
                await earlier.ConfigureAwait(false);
            }
            (string target, byte[]? before, string? held) = await WhileAwayAsync(path, () =>
            {
                first(IsThere(path) ? FromDisk(path) : null);
                Writing?.Invoke(path);
                (bool there, string at, UnixFileMode? mode) = Ready(path, makeFolder, ownersAlone: false);
                byte[]? old = Wrote is not null && there ? Before(at) : null;
                return (at, old, Put(at, bytes, mode, encoding));
            }).ConfigureAwait(false);
            if (held is not null)
            {
                await PlaceHeldAsync(held, target, bytes).ConfigureAwait(false);
            }
            Wrote?.Invoke(path, before, bytes);
            return null;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            PassengerLog.Write($"A save of {path} did not land: {refused.Message}");
            return refused;
        }
        finally
        {
            LetGoOfLanding(key);
        }
    }

    /// <summary>Does a save's work on a share off the caller's thread. While the share a folder is open from is away the save waits,
    /// and one the share went under is tried again: each lands by itself once it is back, and fails where the folder is closed first.</summary>
    private static async Task<T> WhileAwayAsync<T>(string path, Func<T> put)
    {
        RemoteVolume? volume = RemoteVolume.Of(path);
        bool triedThere = false;
        while (true)
        {
            if (volume is { IsAway: true, IsWorkedOn: true })
            {
                await volume.WaitBackAsync().ConfigureAwait(false);
                if (volume.IsAway)
                {
                    throw new ShareAwayException(volume.Name);
                }
            }
            try
            {
                return await BackgroundWork.UnheldThread(put).ConfigureAwait(false);
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
            {
                if (volume is null || !volume.IsWorkedOn)
                {
                    throw;
                }
                if (await volume.AnswersAsync().ConfigureAwait(false))
                {
                    if (triedThere)
                    {
                        throw;
                    }
                    // It may have been said as the share was away, and heard only now that it is back: asked again of one that answers.
                    triedThere = true;
                }
            }
        }
    }

    /// <param name="encoding">What the text was written in; null for bytes put back as a file had them.</param>
    private static void Write(string path, byte[] bytes, Encoding? encoding, bool makeFolder, bool ownersAlone)
    {
        (bool there, string target, UnixFileMode? mode) = Ready(path, makeFolder, ownersAlone);
        lock (Landing)
        {
            if (Landing.TryGetValue(target, out (Task<Exception?> Last, int Count, byte[] Bytes) earlier))
            {
                // After the save still landing, so the file takes them in order and Local History each one's old bytes.
                Task<Exception?> after = BackgroundWork.Run(() => LandAsync(path, target, bytes, mode, encoding, earlier.Last, null));
                Landing[target] = (after, earlier.Count + 1, bytes);
                return;
            }
        }
        byte[]? before = Wrote is not null && there ? Before(target) : null;
        if (Put(target, bytes, mode, encoding) is { } held)
        {
            lock (Landing)
            {
                int racing = Landing.TryGetValue(target, out (Task<Exception?> Last, int Count, byte[] Bytes) other) ? other.Count : 0;
                Landing[target] = (BackgroundWork.Run(() => LandAsync(path, target, bytes, mode, encoding, null, (held, before))), racing + 1, bytes);
            }
            return;
        }
        Wrote?.Invoke(path, before, bytes);
    }

    /// <summary>Writes the temporary file and puts it in the target's place: null once it is there, else the temporary
    /// file, left for a later try, Windows having refused it while another program holds the target (a virus scanner, a
    /// build reading it). A failed write leaves the old file as it was, and nothing of its own beside it. A target another
    /// hard link names is written in place on macOS and Linux (<see cref="AtomicFile"/>), keeping all it had.</summary>
    private static string? Put(string target, byte[] bytes, UnixFileMode? mode, Encoding? encoding)
    {
        string? held = null;
        bool moved = false;
        AtomicFile.Write(target, bytes, mode, SaveSuffix, (temporary, at) =>
        {
            moved = true;
            if (OperatingSystem.IsMacOS() && File.Exists(at))
            {
                MacFileMetadata.Copy(at, temporary, encoding);
            }
            Placing?.Invoke(temporary);
            held = Placed(temporary, at) ? null : temporary;
        });
        if (!moved && OperatingSystem.IsMacOS())
        {
            MacFileMetadata.Encoded(target, encoding);
        }
        return held;
    }

    /// <summary>A save landing off the caller's thread: after the <paramref name="earlier"/> one, written whole (its old
    /// bytes read then), or one whose temporary file is <paramref name="held"/>. The move is tried again for a moment,
    /// then the target written in place, which a program holding it without sharing its deletion allows; one sharing no
    /// writes either is waited out (<see cref="WhileHeldAsync"/>). What kept it from landing, or null.</summary>
    private static async Task<Exception?> LandAsync(string path, string target, byte[] bytes, UnixFileMode? mode, Encoding? encoding,
        Task<Exception?>? earlier, (string Temporary, byte[]? Before)? held)
    {
        string? temporary = held?.Temporary;
        try
        {
            byte[]? before = held?.Before;
            if (earlier is not null)
            {
                await earlier;
                Writing?.Invoke(path);
                before = Wrote is not null && File.Exists(target) ? Before(target) : null;
                temporary = Put(target, bytes, mode, encoding);
            }
            if (temporary is { } waiting)
            {
                temporary = null;
                await PlaceHeldAsync(waiting, target, bytes);
            }
            Wrote?.Invoke(path, before, bytes);
            return null;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            if (temporary is not null)
            {
                Forget(temporary);
            }
            PassengerLog.Write($"A save of {target} did not land: {refused.Message}");
            return refused;
        }
        finally
        {
            LetGoOfLanding(target);
        }
    }

    /// <summary>Puts a save's written file in the place Windows refused it at first: the move tried again for a moment, then the
    /// target written in place, one sharing no writes waited out. The written file goes however it ends.</summary>
    private static async Task PlaceHeldAsync(string temporary, string target, byte[] bytes)
    {
        try
        {
            for (int attempt = 2; attempt <= 3; attempt++)
            {
                await Task.Delay(HeldPause).ConfigureAwait(false);
                if (Placed(temporary, target))
                {
                    return;
                }
            }
            await WhileHeldAsync(() =>
            {
                using FileStream stream = new(target, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                stream.Write(bytes);
                stream.SetLength(stream.Position);
                stream.Flush(flushToDisk: true);
            }).ConfigureAwait(false);
        }
        finally
        {
            Forget(temporary);
        }
    }

    /// <summary>A save no longer landing, whichever way it ended; those of its file after it are.</summary>
    private static void LetGoOfLanding(string key)
    {
        lock (Landing)
        {
            if (Landing.TryGetValue(key, out (Task<Exception?> Last, int Count, byte[] Bytes) left))
            {
                if (left.Count == 1)
                {
                    Landing.Remove(key);
                }
                else
                {
                    Landing[key] = left with { Count = left.Count - 1 };
                }
            }
        }
    }

    /// <summary>What a file about to be written over holds, when Local History would keep it.</summary>
    private static byte[]? Before(string target)
    {
        try
        {
            return new FileInfo(target).Length <= KeptLimit ? FromDisk(target) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Moves the written file over the target, once; false when Windows refuses that while another program
    /// holds the target without sharing its deletion, the written file left where it is.</summary>
    private static bool Placed(string temporary, string target)
    {
        try
        {
            Over(temporary, target);
            return true;
        }
        catch (Exception refused) when (OperatingSystem.IsWindows() && refused is IOException or UnauthorizedAccessException && File.Exists(target))
        {
            return false;
        }
    }

    /// <summary>Puts the written file in the target's place: a move (<see cref="AtomicFile.Move"/>), but on Windows over a
    /// target with what a move would lose (<see cref="WindowsFileMetadata.MoveKeeps"/>: its attributes, its streams,
    /// Zone.Identifier's too, an owner or ACL of its own the written file could not be given), where ReplaceFile keeps them. The old file it sets aside meanwhile is named as a
    /// save's own (<see cref="IsSaving(string)"/>), never as a file come and gone, and deleted once the new one has its place.</summary>
    private static void Over(string temporary, string target)
    {
        if (!OperatingSystem.IsWindows() || !File.Exists(target) || WindowsFileMetadata.MoveKeeps(target, temporary))
        {
            AtomicFile.Move(temporary, target);
            return;
        }
        string setAside = Path.Join(Path.GetDirectoryName(target), Guid.NewGuid().ToString("N") + SaveSuffix);
        try
        {
            File.Replace(temporary, target, setAside, ignoreMetadataErrors: true);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException && !File.Exists(target) && File.Exists(temporary))
        {
            // ERROR_UNABLE_TO_MOVE_REPLACEMENT_2: the old file is set aside but the new one could not take its name; the move gives it.
            AtomicFile.Move(temporary, target);
        }
        finally
        {
            // Kept while it is the only copy left.
            if (File.Exists(target))
            {
                Forget(setAside);
            }
        }
    }

    /// <summary>Deletes the file a replace set aside; one held a moment (Windows) is left beside the file.</summary>
    private static void Forget(string setAside)
    {
        try
        {
            File.Delete(setAside);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>A write or a delete made again while Windows refuses it because another program has the file open sharing
    /// neither, as a build, a project load or a scan of a file just made does for a moment; any other failure, or that one
    /// past two seconds, is thrown. Off the caller's thread, which never waits for it.</summary>
    public static async Task WhileHeldAsync(Action write)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                write();
                return;
            }
            catch (IOException held) when (OperatingSystem.IsWindows() && attempt < HeldAttempts && held.HResult is SharingViolation or LockViolation)
            {
            }
            await Task.Delay(HeldPause);
        }
    }

    /// <summary>The first character of a text that an encoding cannot hold (Latin-1 has no € and no emoji), which its
    /// encoder would write as a question mark; null when it holds them all, as every Unicode encoding does.</summary>
    public static string? Unheld(Encoding encoding, string text)
    {
        if (encoding is UTF8Encoding or UnicodeEncoding or UTF32Encoding)
        {
            return null;
        }
        Encoding strict = (Encoding)encoding.Clone();
        strict.EncoderFallback = EncoderFallback.ExceptionFallback;
        try
        {
            strict.GetByteCount(text);
            return null;
        }
        catch (EncoderFallbackException unheld)
        {
            return unheld.IsUnknownSurrogate() ? new string([unheld.CharUnknownHigh, unheld.CharUnknownLow]) : unheld.CharUnknown.ToString();
        }
    }

    /// <summary>Whether writing this text in that encoding, with a BOM or without, makes the bytes this file has. ASCII
    /// is the same bytes in UTF-8 and Latin-1, so a Latin-1 file left with only ASCII (read as UTF-8) has not changed.</summary>
    public bool IsStoredAs(Encoding encoding, bool bom) =>
        (bom == HasBom && encoding.CodePage == Encoding.CodePage) || Bytes(encoding, bom).AsSpan().SequenceEqual(Bytes(Encoding, HasBom));

    /// <summary>How the file stored as <paramref name="encoding"/>, with a BOM or without, differs from how this text is
    /// stored, in words: "Byte order mark added" or "removed", or "Encoding changed from UTF-8 to UTF-16 LE"; null where
    /// both store these characters as the same bytes.</summary>
    public Words? StoredChange(Encoding encoding, bool bom) =>
        IsStoredAs(encoding, bom) ? null
        : encoding.CodePage == Encoding.CodePage ? (bom ? TextWords.ByteOrderMarkAdded : TextWords.ByteOrderMarkRemoved)
        : TextWords.EncodingChanged(EncodingName, FileEncoding.Of(encoding, bom).Name);

    private byte[] Bytes(Encoding encoding, bool bom) => [.. bom ? Preamble(encoding) : [], .. encoding.GetBytes(Text)];
}

/// <summary>A save refused because the file's folder is no longer there (moved, renamed or deleted by another program),
/// which only a save the person asked for makes again, so an autosave never brings back a folder moved away: an
/// IOException, so every writer's failure says it, its words kept (<see cref="Why"/>).</summary>
public sealed class FolderGoneException(string folder) : IOException(TextWords.FolderGone(Path.GetFileName(folder)).English), IWordedFailure
{
    public Words Why { get; } = TextWords.FolderGone(Path.GetFileName(folder));
}

/// <summary>A write refused because the file is read-only (<see cref="FileText.IsReadOnly"/>), which only the person's
/// Clear Read-Only Status makes writable: an IOException, so every writer's failure says it, its words kept
/// (<see cref="Why"/>).</summary>
public sealed class ReadOnlyFileException(string path) : IOException(TextWords.FileReadOnly(Path.GetFileName(path)).English), IWordedFailure
{
    public Words Why { get; } = TextWords.FileReadOnly(Path.GetFileName(path));
}

/// <summary>A file Passenger was to read or change as text that does not read as text: an IOException, so every reader's
/// failure says it, its words kept (<see cref="Why"/>).</summary>
public sealed class NotTextFileException(string path) : IOException(TextWords.NotTextFile(Path.GetFileName(path)).English), IWordedFailure
{
    public Words Why { get; } = TextWords.NotTextFile(Path.GetFileName(path));
}
