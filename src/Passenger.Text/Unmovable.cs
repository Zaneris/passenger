using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Passenger.Core;

namespace Passenger.Text;

/// <summary>Why a file cannot be renamed in its folder now, found without renaming it, so a change that renames one (a
/// type's rename with its file) is refused before it changes anything: on Windows another program holding it open without
/// letting it be renamed, which a save's replace of it needs too; elsewhere a folder this process may not write in.</summary>
public static class Unmovable
{
    private const uint DeleteAccess = 0x00010000;
    private const uint BackupSemantics = 0x02000000;
    private const int SharingViolation = 32;
    private const int AccessDenied = 5;
    private const int PermissionDenied = 13;
    private const int ReadOnlyVolume = 30;

    /// <summary>Why the file at a path cannot be renamed now, naming it; null when nothing stands in the way that can be
    /// told beforehand (one not there is left for the rename itself to say).</summary>
    public static Words? Why(string path)
    {
        string name = Path.GetFileName(path);
        if (OperatingSystem.IsWindows())
        {
            using SafeFileHandle handle = Kernel32.CreateFile(path, DeleteAccess, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, FileMode.Open, BackupSemantics, IntPtr.Zero);
            return handle.IsInvalid ? Marshal.GetLastPInvokeError() switch
            {
                SharingViolation => TextWords.HeldByAnotherProgram(name),
                AccessDenied => TextWords.RenameDenied(name),
                _ => null,
            } : null;
        }
        string folder = Path.GetDirectoryName(path)!;
        return Libc.Access(folder, Libc.MayWrite | Libc.MaySearch) == 0 ? null : Marshal.GetLastPInvokeError() switch
        {
            PermissionDenied or ReadOnlyVolume => TextWords.FolderNotWritable(name, Path.GetFileName(folder)),
            _ => null,
        };
    }
}
