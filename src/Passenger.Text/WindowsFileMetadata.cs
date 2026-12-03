using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;
using Passenger.Core;

namespace Passenger.Text;

/// <summary>What a Windows file keeps beside its bytes that a new file moved over it would not have: an attribute (Hidden,
/// System, compression, a cloud file's pin), another name (a hard link), a named stream (Zone.Identifier's among them),
/// or who may reach it where the new file was not given that (<see cref="WindowsFileAccess"/>). Read from one handle that
/// opens none of its content, so no scanner reads the file for it.</summary>
[SupportedOSPlatform("windows")]
internal static partial class WindowsFileMetadata
{
    private const uint ReadControl = 0x00020000;
    private const uint ReadAttributes = 0x0080;
    private const int FileStreamInfo = 7;

    /// <summary>"::$DATA", the stream every file has: its content.</summary>
    private const string ContentStream = "::$DATA";

    /// <summary>Whether a move of <paramref name="temporary"/> over <paramref name="target"/> keeps all the target has
    /// but its creation date, which is given to the temporary file then; false when any of it could not be read.</summary>
    public static bool MoveKeeps(string target, string temporary)
    {
        using SafeFileHandle handle = Kernel32.CreateFile(target, ReadControl | ReadAttributes, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, FileMode.Open, 0, IntPtr.Zero);
        if (handle.IsInvalid || !GetFileInformationByHandle(handle, out FileInformation information) || information.Links != 1)
        {
            return false;
        }
        const FileAttributes Anew = FileAttributes.Archive | FileAttributes.Normal;
        if ((((FileAttributes)information.Attributes ^ File.GetAttributes(temporary)) & ~Anew) != 0 || !ContentOnly(handle) || !Reached(handle, temporary))
        {
            return false;
        }
        File.SetCreationTimeUtc(temporary, DateTime.FromFileTimeUtc(information.Created));
        return true;
    }

    /// <summary>Whether the file's one stream is its content.</summary>
    private static unsafe bool ContentOnly(SafeFileHandle handle)
    {
        // FILE_STREAM_INFO: the next entry's offset, the name's length in bytes, two sizes, then the name.
        byte* streams = stackalloc byte[128];
        if (!Kernel32.GetFileInformationByHandleEx(handle, FileStreamInfo, streams, 128))
        {
            return false;
        }
        uint next = *(uint*)streams;
        int length = (int)(*(uint*)(streams + 4) / sizeof(char));
        return next == 0 && new ReadOnlySpan<char>(streams + 24, length).SequenceEqual(ContentStream);
    }

    /// <summary>Whether the file written to take the file's place is reached as the file is (<see cref="WindowsFileAccess.Keeps"/>).</summary>
    private static bool Reached(SafeFileHandle handle, string temporary)
    {
        if (WindowsFileAccess.Of(handle) is not { } kept)
        {
            return false;
        }
        using SafeFileHandle made = Kernel32.CreateFile(temporary, ReadControl, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, FileMode.Open, 0, IntPtr.Zero);
        return !made.IsInvalid && WindowsFileAccess.Of(made) is { } given && WindowsFileAccess.Keeps(kept, given);
    }

    /// <summary>BY_HANDLE_FILE_INFORMATION, its times FILETIMEs of two halves.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct FileInformation
    {
        public uint Attributes;
        public long Created;
        public long Accessed;
        public long Written;
        public uint VolumeSerialNumber;
        public uint SizeHigh;
        public uint SizeLow;
        public uint Links;
        public uint IndexHigh;
        public uint IndexLow;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandle(SafeFileHandle file, out FileInformation information);
}
