using System.Globalization;
using System.Runtime.Versioning;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>freedesktop.org's Trash (its Trash Specification, 1.0) as Linux's file managers keep it, each drive its own, so
/// an item is renamed into one at once however much it holds: the home Trash in the person's data folder takes what lies on
/// the same mount, and any other mount keeps one at its top, in the .Trash an administrator made there or else the person's
/// own .Trash-UID. Where a mount takes neither (its top not the person's to write in, a share), the item is carried to the
/// home Trash. It goes in files/ under a name of its own, beside a record in info/ of where it was and when it went, from
/// which a file manager puts it back.</summary>
[SupportedOSPlatform("linux")]
public static class FreedesktopTrash
{
    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    /// <summary>The home Trash in place of the person's, for a test. The process's, as the home Trash is every window's.</summary>
    public static string? Home { get; set; }

    /// <summary>Moves an item to the Trash of the mount it lies on, else to the home Trash: where it went. What the system
    /// refuses is an IOException or UnauthorizedAccessException, nothing moved.</summary>
    public static Trashed Move(string path)
    {
        Trashed claimed = Claimed(path);
        try
        {
            Trash.MoveTo(claimed.From, claimed.At);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            File.Delete(claimed.Record!);
            throw;
        }
        return claimed with { From = path };
    }

    /// <summary>Where an item goes in the Trash of the mount it lies on, else in the home Trash, its record written there:
    /// the item by its own name in its folder as the disk names it, which is what moves.</summary>
    public static Trashed Claimed(string path)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        string home = Home ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Trash");
        string[] mounts = Environment.GetLogicalDrives();
        // The item by its own name in its folder as the disk names it: a link goes as itself, from the mount it lies on.
        string item = Path.Join(PathNames.Canonical(Path.GetDirectoryName(full)!), Path.GetFileName(full));
        string top = TopOf(Path.GetDirectoryName(item)!, mounts);
        (string Target, string Record)? claimed = null;
        if (!PathNames.Same(top, TopOf(PathNames.Canonical(home), mounts)) && OwnOf(top) is { } own)
        {
            try
            {
                claimed = Claimed(own, Path.GetFileName(full), PathNames.Relative(item, top)!);
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
            {
                IdeLog.Write(IdeLog.Ide, $"{full} goes to the home Trash, as {own} takes nothing: {refused.Message}");
            }
        }
        (string target, string record) = claimed ?? Claimed(Make(home), Path.GetFileName(full), full);
        return new Trashed(item, target, record);
    }

    /// <summary>The top folder of the mount a folder lies on: the deepest mounted over it. A rename is refused between two
    /// mounts even of one disk (a Btrfs subvolume, a folder bound elsewhere), so the disk alone would not tell.</summary>
    private static string TopOf(string folder, string[] mounts) =>
        mounts.Where(mount => PathNames.Within(folder, mount)).MaxBy(mount => mount.Length) ?? "/";

    /// <summary>The person's Trash at the top of a mount, made if need be; null where there can be none: the administrator's
    /// .Trash taken only as a folder, no link, whose sticky bit keeps each user to their own, and either only where nobody
    /// else could have made the folder in it.</summary>
    private static string? OwnOf(string top)
    {
        string shared = Path.Join(top, IgnoredFolders.SharedTrash);
        DirectoryInfo made = new(shared);
        if (made.Exists && made.LinkTarget is null && made.UnixFileMode.HasFlag(UnixFileMode.StickyBit)
            && Persons(shared, Libc.EffectiveUserId().ToString(CultureInfo.InvariantCulture)) is { } within)
        {
            return within;
        }
        return Persons(top, IgnoredFolders.OwnTrash!);
    }

    /// <summary>The person's Trash by a name in a folder, made if need be; null where it can't be made, is a link or is
    /// another user's, who would read what goes there.</summary>
    private static string? Persons(string folder, string name)
    {
        string trash = Path.Join(folder, name);
        try
        {
            Make(trash);
            return new DirectoryInfo(trash).LinkTarget is null && FoldersUp.Found(folder, name) is not null ? trash : null;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            IdeLog.Write(IdeLog.Ide, $"No Trash can be made at {trash}: {refused.Message}");
            return null;
        }
    }

    /// <summary>A folder of the Trash, the person's alone where it is made.</summary>
    private static string Make(string folder) => Directory.CreateDirectory(folder, Private).FullName;

    /// <summary>A name in a Trash no other item has, its record written: <paramref name="where"/> is the item's path, below the
    /// mount's top in its own Trash and whole in the home one. The record is made only where none has the name, so two
    /// programs trashing at once never share one.</summary>
    private static (string Target, string Record) Claimed(string trash, string name, string where)
    {
        string files = Make(Path.Join(trash, "files"));
        string info = Make(Path.Join(trash, "info"));
        for (int copy = 1; ; copy++)
        {
            string kept = copy == 1 ? name : string.Create(CultureInfo.InvariantCulture, $"{name}.{copy}");
            string target = Path.Join(files, kept);
            string record = Path.Join(info, kept + ".trashinfo");
            if (!Trash.Stands(target) && Written(record, where))
            {
                return (target, record);
            }
        }
    }

    /// <summary>Writes an item's record, or false where another item has it; one that can't be written whole is deleted.</summary>
    private static bool Written(string record, string where)
    {
        FileStream claimed;
        try
        {
            claimed = new FileStream(record, FileMode.CreateNew, FileAccess.Write);
        }
        catch (IOException) when (File.Exists(record))
        {
            return false;
        }
        try
        {
            string escaped = string.Join('/', where.Split('/').Select(Uri.EscapeDataString));
            using StreamWriter writer = new(claimed);
            writer.Write(string.Create(CultureInfo.InvariantCulture, $"[Trash Info]\nPath={escaped}\nDeletionDate={DateTime.Now:yyyy-MM-ddTHH:mm:ss}\n"));
        }
        catch (IOException)
        {
            File.Delete(record);
            throw;
        }
        return true;
    }
}
