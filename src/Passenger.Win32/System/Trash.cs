using System.Globalization;
using Passenger.App;

namespace Passenger.Win32;

/// <summary>The person's Trash, as Windows' Recycle Bin is asked for: macOS's by its own file manager, on Linux freedesktop.org's home
/// Trash, which file managers put things back from. What neither takes stays where it is, and says why.</summary>
internal static class Trash
{
    public static void Put(string path)
    {
        if (OperatingSystem.IsMacOS())
        {
            PutOnMac(path);
        }
        else
        {
            PutIn(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "Trash"), path);
        }
    }

    private static void PutOnMac(string path)
    {
        nint pool = MacObjC.PoolPush();
        try
        {
            nint text = MacObjC.Send(MacObjC.Class("NSString"), MacObjC.Selector("stringWithUTF8String:"), path);
            nint address = MacObjC.Send(MacObjC.Class("NSURL"), MacObjC.Selector("fileURLWithPath:"), text), manager = MacObjC.Send(MacObjC.Class("NSFileManager"), MacObjC.Selector("defaultManager"));
            (nint went, nint error) = (0, 0);
            if (!MacObjC.Send(manager, MacObjC.Selector("trashItemAtURL:resultingItemURL:error:"), address, ref went, ref error))
            {
                throw new IOException(path);
            }
        }
        finally
        {
            MacObjC.PoolPop(pool);
        }
    }

    /// <summary>Moves an item into a Trash by its specification: a record of where it was and when it went first, whose name no other has,
    /// then the item by its name alone. One on another disk is refused, as only a copy could take it there.</summary>
    internal static void PutIn(string trash, string path)
    {
        const UnixFileMode Own = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        (string files, string records) = (Path.Combine(trash, "files"), Path.Combine(trash, "info"));
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(files, Own);
            Directory.CreateDirectory(records, Own);
        }
        string was = string.Join('/', path.Split('/').Select(Uri.EscapeDataString)), went = DateTime.Now.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);
        for (int number = 1; ; number++)
        {
            string name = number == 1 ? Path.GetFileName(path) : $"{Path.GetFileName(path)}.{number}", record = Path.Combine(records, name + ".trashinfo");
            if (Path.Exists(Path.Combine(files, name)) || File.Exists(record))
            {
                continue;
            }
            using (StreamWriter writes = new(new FileStream(record, FileMode.CreateNew)))
            {
                writes.Write($"[Trash Info]\nPath={was}\nDeletionDate={went}\n");
            }
            try
            {
                Directory.Move(path, Path.Combine(files, name));
                return;
            }
            catch
            {
                File.Delete(record);
                throw;
            }
        }
    }
}
