using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Passenger.Core;

namespace Passenger.App;

/// <summary>The platform's Trash (the Recycle Bin on Windows), where a deleted file can still be found: an item moved there
/// is told where it went (<see cref="Trashed"/>), from where <see cref="PutBack"/> moves it back as it was, links, modes
/// and empty folders too, as Undo of a delete does.</summary>
public static partial class Trash
{
    /// <summary>A folder to use as the Trash instead of the platform's. The process's, as the system's Trash is every
    /// window's.</summary>
    public static string? Folder { get; set; }

    /// <summary>Moves a file or folder to the Trash: where it went there, or null where the Trash keeps it nowhere Passenger
    /// can find (a Recycle Bin that deleted it outright, as one does an item too large for it). What the system refuses is
    /// an IOException or UnauthorizedAccessException, nothing moved.</summary>
    public static Trashed? Move(string path)
    {
        if (OperatingSystem.IsWindows() && Folder is null)
        {
            return MoveToRecycleBin(path);
        }
        if (OperatingSystem.IsLinux() && Folder is null)
        {
            return FreedesktopTrash.Move(path);
        }
        if (OperatingSystem.IsMacOS() && Folder is null)
        {
            return MoveToMacTrash(path);
        }
        Trashed claimed = Claimed(path);
        MoveTo(path, claimed.At);
        return claimed;
    }

    /// <summary>Moves a file or folder to the Trash as <see cref="Move"/> does, but a folder only carrying takes there (to
    /// another drive's Trash) is carried off the window's thread under the work <paramref name="carrying"/> begins, whose
    /// Stop leaves it where it was, as an OperationCanceledException says.</summary>
    public static async Task<Trashed?> MoveAsync(string path, Func<Working?> carrying)
    {
        if (!Carries(path))
        {
            return Move(path);
        }
        Trashed claimed = OperatingSystem.IsLinux() && Folder is null ? FreedesktopTrash.Claimed(path) : Claimed(path);
        try
        {
            await Editors.MadeFolders.MoveAsync(claimed.From, claimed.At, carrying);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            ForgetRecord(claimed);
            throw;
        }
        return claimed with { From = path };
    }

    /// <summary>Where the folder of <see cref="Folder"/> takes an item: by its own name, or, where the Trash holds one of
    /// that name already, by the time beside it.</summary>
    private static Trashed Claimed(string path)
    {
        string bin = Folder ?? throw new UnreachableException("Passenger knows no Trash on this system");
        Directory.CreateDirectory(bin);
        string name = Path.GetFileName(path);
        string target = Path.Combine(bin, name);
        if (Stands(target))
        {
            target = Path.Combine(bin, string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileNameWithoutExtension(name)} {DateTime.Now:HH-mm-ss-fff}{Path.GetExtension(name)}"));
        }
        return new Trashed(path, target, null);
    }

    /// <summary>Whether an item goes to the Trash by Passenger's own move, which carries a folder to another drive where its
    /// own takes none: a folder, never a link, where the Trash is freedesktop.org's or <see cref="Folder"/>.</summary>
    private static bool Carries(string path) =>
        (Folder is not null || OperatingSystem.IsLinux()) && new DirectoryInfo(path) is { Exists: true, LinkTarget: null };

    /// <summary>Moves an item the Trash took back where it was, renamed as it is, its folder made again where it is gone,
    /// and lets go of the record the Trash kept of it. An IOException or UnauthorizedAccessException says why not, nothing
    /// moved: something is there now, or the item is no longer in the Trash.</summary>
    public static void PutBack(Trashed trashed)
    {
        Returnable(trashed);
        MoveTo(trashed.At, trashed.From);
        ForgetRecord(trashed);
    }

    /// <summary>Moves an item the Trash took back as <see cref="PutBack"/> does, but a folder only carrying brings back (from
    /// another drive's Trash) is carried off the window's thread under the work <paramref name="carrying"/> begins, whose
    /// Stop leaves it in the Trash, as an OperationCanceledException says.</summary>
    public static async Task PutBackAsync(Trashed trashed, Func<Working?> carrying)
    {
        if (!Carries(trashed.At))
        {
            PutBack(trashed);
            return;
        }
        Returnable(trashed);
        await Editors.MadeFolders.MoveAsync(trashed.At, trashed.From, carrying);
        ForgetRecord(trashed);
    }

    /// <summary>Throws why an item cannot go back where it was (something is there now, or it is no longer in the Trash),
    /// else makes its folder again where it is gone.</summary>
    private static void Returnable(Trashed trashed)
    {
        string name = Path.GetFileName(trashed.From);
        if (Stands(trashed.From))
        {
            throw new DiskRefusedException(AlreadyThere(Words.Verbatim(name)));
        }
        if (!Stands(trashed.At))
        {
            throw new DiskRefusedException(NoLongerInTrash(Words.Verbatim(name)));
        }
        Directory.CreateDirectory(Path.GetDirectoryName(trashed.From)!);
    }

    /// <summary>Lets go of the record the Trash kept of an item apart from it, if any: the item is back, or never went.</summary>
    private static void ForgetRecord(Trashed trashed)
    {
        if (trashed.Record is not { } record)
        {
            return;
        }
        try
        {
            File.Delete(record);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A record left names only what the Trash does not hold.
            IdeLog.Write(IdeLog.Ide, $"The Trash's record of {trashed.From} could not be deleted, {record}: {error.Message}");
        }
    }

    /// <summary>Whether an item is in the Trash where it went.</summary>
    public static bool Holds(Trashed trashed) => Stands(trashed.At);

    /// <summary>The Recycle Bin, through the shell's own delete, which says nothing of where it put the item: that is found
    /// among the records it made meanwhile (<see cref="RecycleBin.Find"/>). The shell shows nothing, asks nothing and
    /// tells its refusal only here, as no person may be there to answer it (an agent's change, a window nobody sees).</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static unsafe Trashed? MoveToRecycleBin(string path)
    {
        string full = Path.GetFullPath(path);
        if (!Stands(full))
        {
            throw new DiskRefusedException(NotThere(Words.Verbatim(Path.GetFileName(full))));
        }
        HashSet<string> before = RecycleBin.Records(full);
        // The shell takes a list of paths, each ended by a NUL and the list by another.
        fixed (char* from = full + "\0\0")
        {
            ShellFileOperation operation = new()
            {
                Function = Delete,
                From = from,
                Flags = AllowUndo | NoConnectedElements | Silent | NoConfirmation | NoErrorUi | NoConfirmMakeFolder,
            };
            int failed = SHFileOperationW(ref operation);
            if (failed != 0 || operation.AnyOperationsAborted != 0)
            {
                string why = $"{Path.GetFileName(full)} did not go to the Recycle Bin: the shell refused it (error 0x{failed:X})";
                throw failed == 5 ? new UnauthorizedAccessException(why) : new IOException(why);
            }
        }
        return RecycleBin.Find(full, before) is { } found ? new Trashed(path, found.Item, found.Record) : null;
    }

    private const uint Delete = 0x0003;
    private const ushort Silent = 0x0004;
    private const ushort NoConfirmation = 0x0010;
    private const ushort AllowUndo = 0x0040;
    private const ushort NoConfirmMakeFolder = 0x0200;
    private const ushort NoErrorUi = 0x0400;
    private const ushort NoConnectedElements = 0x2000;

    /// <summary>SHFILEOPSTRUCTW, as a 64-bit Windows lays it out.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct ShellFileOperation
    {
        public nint Window;
        public uint Function;
        public char* From;
        public char* To;
        public ushort Flags;
        public int AnyOperationsAborted;
        public nint NameMappings;
        public char* ProgressTitle;
    }

    [LibraryImport("shell32.dll")]
    private static partial int SHFileOperationW(ref ShellFileOperation operation);

    /// <summary>Foundation, where NSFileManager is: the runtime's own native library loads it today, which nothing promises.</summary>
    private static readonly Lazy<nint> Foundation = new(() => NativeLibrary.Load("/System/Library/Frameworks/Foundation.framework/Foundation"));

    /// <summary>The Trash as Finder fills it, through NSFileManager: it records where the item was, so Finder's Put Back
    /// returns it, and an item on another volume goes to that volume's own Trash rather than across, under the name it
    /// answers. What the system refuses is an IOException in its own words.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("macos")]
    private static Trashed? MoveToMacTrash(string path)
    {
        _ = Foundation.Value;
        // Its own pool, so what the calls autorelease goes now on any thread, with or without AppKit's run loop.
        nint pool = MacObjC.Send(MacObjC.Class("NSAutoreleasePool"), MacObjC.Selector("new"));
        try
        {
            nint named = MacObjC.Send(MacObjC.Class("NSString"), MacObjC.Selector("stringWithUTF8String:"), path);
            nint url = MacObjC.Send(MacObjC.Class("NSURL"), MacObjC.Selector("fileURLWithPath:"), named);
            nint manager = MacObjC.Send(MacObjC.Class("NSFileManager"), MacObjC.Selector("defaultManager"));
            nint went = 0;
            nint error = 0;
            if (!MacObjC.Send(manager, MacObjC.Selector("trashItemAtURL:resultingItemURL:error:"), url, ref went, ref error))
            {
                string? said = error == 0 ? null : Utf8(MacObjC.Send(error, MacObjC.Selector("localizedDescription")));
                throw new IOException(said ?? $"The Trash refused {Path.GetFileName(path)}");
            }
            return went != 0 && Utf8(MacObjC.Send(went, MacObjC.Selector("path"))) is { Length: > 0 } at ? new Trashed(path, at, null) : null;
        }
        finally
        {
            MacObjC.Send(pool, MacObjC.Selector("drain"));
        }
    }

    /// <summary>An NSString's text, copied out before its pool drains.</summary>
    private static string? Utf8(nint text) => text == 0 ? null : Marshal.PtrToStringUTF8(MacObjC.Send(text, MacObjC.Selector("UTF8String")));

    /// <summary>Renames an item, a link as itself, never what it leads to; one that lies on another volume than it goes to is
    /// carried there whole, then deleted where it was (<see cref="FolderMoves.Move"/>). Refused, it is where it was.</summary>
    internal static void MoveTo(string path, string target)
    {
        if (OperatingSystem.IsWindows() && !Directory.Exists(path))
        {
            File.Move(path, target);
        }
        else
        {
            FolderMoves.Move(path, target);
        }
    }

    /// <summary>Whether an item is there, a link to nothing too.</summary>
    internal static bool Stands(string path) => File.Exists(path) || Directory.Exists(path) || new FileInfo(path).LinkTarget is not null;
}

/// <summary>An item the Trash took: where it was, where it is in the Trash, and the record the Trash keeps of it apart
/// from it (freedesktop.org's info file, the Recycle Bin's $I file), null where there is none.</summary>
public sealed record Trashed(string From, string At, string? Record);
