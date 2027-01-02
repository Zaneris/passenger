using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.VisualBasic.FileIO;
using Asked = Microsoft.VisualBasic.FileIO.FileSystem;

namespace Passenger.WindowsForms;

/// <summary>Visual Basic's copying, moving and deleting with the system's questions, which .NET has on Windows alone, by its shell: what
/// Windows Forms runs on elsewhere answers the same function. Where nothing does, as in a console app, .NET's own refusal stands.</summary>
[DebuggerNonUserCode]
public static unsafe partial class VisualBasicDialogs
{
    private const uint Move = 1, Copy = 2, Delete = 3;

    [InsteadOf(typeof(Asked), nameof(Asked.CopyDirectory))]
    public static void CopyDirectory(string sourceDirectoryName, string destinationDirectoryName, UIOption showUI) => CopyDirectory(sourceDirectoryName, destinationDirectoryName, showUI, UICancelOption.ThrowException);

    [InsteadOf(typeof(Asked), nameof(Asked.CopyDirectory))]
    public static void CopyDirectory(string sourceDirectoryName, string destinationDirectoryName, UIOption showUI, UICancelOption onUserCancel) =>
        Folder(Copy, sourceDirectoryName, destinationDirectoryName, showUI, onUserCancel, Asked.CopyDirectory);

    [InsteadOf(typeof(Asked), nameof(Asked.MoveDirectory))]
    public static void MoveDirectory(string sourceDirectoryName, string destinationDirectoryName, UIOption showUI) => MoveDirectory(sourceDirectoryName, destinationDirectoryName, showUI, UICancelOption.ThrowException);

    [InsteadOf(typeof(Asked), nameof(Asked.MoveDirectory))]
    public static void MoveDirectory(string sourceDirectoryName, string destinationDirectoryName, UIOption showUI, UICancelOption onUserCancel) =>
        Folder(Move, sourceDirectoryName, destinationDirectoryName, showUI, onUserCancel, Asked.MoveDirectory);

    [InsteadOf(typeof(Asked), nameof(Asked.CopyFile))]
    public static void CopyFile(string sourceFileName, string destinationFileName, UIOption showUI) => CopyFile(sourceFileName, destinationFileName, showUI, UICancelOption.ThrowException);

    [InsteadOf(typeof(Asked), nameof(Asked.CopyFile))]
    public static void CopyFile(string sourceFileName, string destinationFileName, UIOption showUI, UICancelOption onUserCancel) =>
        FileTo(Copy, sourceFileName, destinationFileName, showUI, onUserCancel, Asked.CopyFile);

    [InsteadOf(typeof(Asked), nameof(Asked.MoveFile))]
    public static void MoveFile(string sourceFileName, string destinationFileName, UIOption showUI) => MoveFile(sourceFileName, destinationFileName, showUI, UICancelOption.ThrowException);

    [InsteadOf(typeof(Asked), nameof(Asked.MoveFile))]
    public static void MoveFile(string sourceFileName, string destinationFileName, UIOption showUI, UICancelOption onUserCancel) =>
        FileTo(Move, sourceFileName, destinationFileName, showUI, onUserCancel, Asked.MoveFile);

    [InsteadOf(typeof(Asked), nameof(Asked.DeleteDirectory))]
    public static void DeleteDirectory(string directory, UIOption showUI, RecycleOption recycle) => DeleteDirectory(directory, showUI, recycle, UICancelOption.ThrowException);

    [InsteadOf(typeof(Asked), nameof(Asked.DeleteDirectory))]
    public static void DeleteDirectory(string directory, UIOption showUI, RecycleOption recycle, UICancelOption onUserCancel)
    {
        string at = Here.At(directory);
        if (OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(at) || !Directory.Exists(at) || !Shell(Delete, at, null, showUI, recycle, onUserCancel))
        {
            Asked.DeleteDirectory(at, showUI, recycle, onUserCancel);
        }
    }

    [InsteadOf(typeof(Asked), nameof(Asked.DeleteFile))]
    public static void DeleteFile(string file, UIOption showUI, RecycleOption recycle) => DeleteFile(file, showUI, recycle, UICancelOption.ThrowException);

    [InsteadOf(typeof(Asked), nameof(Asked.DeleteFile))]
    public static void DeleteFile(string file, UIOption showUI, RecycleOption recycle, UICancelOption onUserCancel)
    {
        string at = Here.At(file);
        if (OperatingSystem.IsWindows() || !File.Exists(at) || !Shell(Delete, at, null, showUI, recycle, onUserCancel))
        {
            Asked.DeleteFile(at, showUI, recycle, onUserCancel);
        }
    }

    /// <summary>A file copied or moved to a name; what is asked wrongly is .NET's to refuse, in its words.</summary>
    private static void FileTo(uint kind, string source, string target, UIOption showUI, UICancelOption onUserCancel, Action<string, string, UIOption, UICancelOption> own)
    {
        (string from, string to) = (Here.At(source), Here.At(target));
        if (OperatingSystem.IsWindows() || !File.Exists(from) || string.IsNullOrWhiteSpace(to) || Directory.Exists(to) || !Shell(kind, from, to, showUI, RecycleOption.DeletePermanently, onUserCancel))
        {
            own(from, to, showUI, onUserCancel);
        }
    }

    /// <summary>A folder's content into another that is there, or the folder to a new name, as Visual Basic asks the shell for it.</summary>
    private static void Folder(uint kind, string source, string target, UIOption showUI, UICancelOption onUserCancel, Action<string, string, UIOption, UICancelOption> own)
    {
        (string from, string to) = (Here.At(source), Here.At(target));
        if (OperatingSystem.IsWindows() || !Directory.Exists(from) || string.IsNullOrWhiteSpace(to) || File.Exists(to)
            || !Shell(kind, Directory.Exists(to) ? Path.Combine(from, "*") : from, to, showUI, RecycleOption.DeletePermanently, onUserCancel))
        {
            own(from, to, showUI, onUserCancel);
            return;
        }
        if (kind == Move && Directory.Exists(from) && !Directory.EnumerateFileSystemEntries(from).Any())
        {
            Directory.Delete(from);
        }
    }

    /// <summary>Whether the shell's function is here; what it could not do is thrown as Visual Basic throws it.</summary>
    private static bool Shell(uint kind, string from, string? to, UIOption showUI, RecycleOption recycle, UICancelOption onUserCancel)
    {
        const ushort Silent = 0x4, NoQuestions = 0x10, ToTrash = 0x40, NoFolderQuestions = 0x200, OneByOne = 0x2000;
        const int NotFound = 2, Denied = 5;
        FileOperation asked = new()
        {
            Kind = kind, Flags = (ushort)(OneByOne | NoFolderQuestions | (showUI == UIOption.OnlyErrorDialogs ? Silent | NoQuestions : 0) | (recycle == RecycleOption.SendToRecycleBin ? ToTrash : 0)),
        };
        int result;
        fixed (char* sources = $"{Path.GetFullPath(from)}\0", targets = to is null ? null : $"{Path.GetFullPath(to)}\0")
        {
            asked.From = sources;
            asked.To = targets;
            try
            {
                result = SHFileOperationW(&asked);
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
            {
                return false;
            }
        }
        return asked.Aborted != 0 ? onUserCancel == UICancelOption.ThrowException ? throw new OperationCanceledException() : true : result switch
        {
            0 => true, NotFound => throw new FileNotFoundException(null, from), Denied => throw new UnauthorizedAccessException(new Win32Exception(result).Message), _ => throw new IOException(new Win32Exception(result).Message),
        };
    }

    /// <summary>SHFILEOPSTRUCTW.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct FileOperation
    {
        public nint Owner;
        public uint Kind;
        public char* From;
        public char* To;
        public ushort Flags;
        public int Aborted;
        public nint Names;
        public char* Title;
    }

    [LibraryImport("shell32")]
    private static partial int SHFileOperationW(FileOperation* asked);
}
