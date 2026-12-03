using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace Passenger.Core;

/// <summary>Who may reach a Windows file: its owner, its access control list and its integrity label, read from a handle
/// that opens none of its content. A file written to take another's place (<see cref="AtomicFile"/>) is given what that
/// one has of its own before any byte is in it, so a list set on the file itself (inheritance turned off, an entry its
/// folder gives no new file) stays through the write; a list its folder alone gives is left to the folder, which the new
/// file beside it inherits from as the old one did.</summary>
[SupportedOSPlatform("windows")]
public static partial class WindowsFileAccess
{
    private const uint ReadControl = 0x00020000;
    private const uint WriteDac = 0x00040000;
    private const uint WriteOwner = 0x00080000;
    private const uint OwnerInformation = 0x1;
    private const uint DaclInformation = 0x4;
    private const uint LabelInformation = 0x10;
    private const uint ProtectedList = 0x80000000;
    private const uint UnprotectedList = 0x20000000;
    private const int FileObject = 1;
    private const int InsufficientBuffer = 122;

    /// <summary>The list's marks that a file keeps beside its entries: inheritance turned off, and entries marked by where they came from.</summary>
    private const ControlFlags ListMarks = ControlFlags.DiscretionaryAclProtected | ControlFlags.DiscretionaryAclAutoInherited;

    /// <summary>Who owns a file this process makes.</summary>
    private static readonly Lazy<SecurityIdentifier?> NewOwner = new(() =>
    {
        using WindowsIdentity process = WindowsIdentity.GetCurrent();
        return process.Owner;
    });

    /// <summary>What the file at a path has, null where it is not there or could not be read.</summary>
    public static RawSecurityDescriptor? Of(string path)
    {
        using SafeFileHandle handle = Open(path, ReadControl);
        return handle.IsInvalid ? null : Of(handle);
    }

    /// <summary>What the file open as <paramref name="handle"/> (with READ_CONTROL) has, null where it could not be read.</summary>
    public static RawSecurityDescriptor? Of(SafeFileHandle handle)
    {
        const uint Asked = OwnerInformation | DaclInformation | LabelInformation;
        byte[] descriptor = new byte[256];
        uint needed;
        while (!GetKernelObjectSecurity(handle, Asked, descriptor, (uint)descriptor.Length, out needed))
        {
            if (Marshal.GetLastPInvokeError() != InsufficientBuffer || needed <= descriptor.Length)
            {
                return null;
            }
            descriptor = new byte[needed];
        }
        return new RawSecurityDescriptor(descriptor, 0);
    }

    /// <summary>Whether a file of <paramref name="kept"/> has nothing of its own a new file beside it lacks: its list only
    /// inherited, owned as this process's new files are, and no label.</summary>
    public static bool Plain(RawSecurityDescriptor kept) => InheritedOnly(kept) && kept.Owner == NewOwner.Value && !Labelled(kept);

    /// <summary>Gives the file just made at <paramref name="written"/> what <paramref name="kept"/> has of its own that it
    /// lacks: the list as it stands, entries and marks, where it is no list its folder alone gives; the label; the owner.
    /// Whatever the system refuses (another user as owner, a label above the writer's) is left as the new file has it.</summary>
    public static void Give(RawSecurityDescriptor kept, string written)
    {
        if (Plain(kept))
        {
            return;
        }
        // Access to a file's list and owner is checked apart from its content's sharing, so the writer's open stream holds none of this off.
        using SafeFileHandle listing = Open(written, ReadControl | WriteDac);
        if (listing.IsInvalid || Of(listing) is not { } made)
        {
            return;
        }
        byte[] given = Binary(kept);
        bool labelled = !SameLabel(kept, made);
        if (labelled || kept.Owner != made.Owner)
        {
            using SafeFileHandle owning = Open(written, WriteOwner);
            if (!owning.IsInvalid)
            {
                if (labelled)
                {
                    _ = SetKernelObjectSecurity(owning, LabelInformation, given);
                }
                if (kept.Owner != made.Owner)
                {
                    _ = SetKernelObjectSecurity(owning, OwnerInformation, given);
                }
            }
        }
        if (!InheritedOnly(kept) && !SameList(kept, made))
        {
            List(listing, kept, given);
        }
    }

    /// <summary>Sets a list as <paramref name="kept"/> has it: one marked by where its entries came from through the
    /// system's inheritance, which marks it so and takes the folder's entries afresh; one unmarked (an older tool's) as it
    /// stands, which that would mark.</summary>
    private static void List(SafeFileHandle handle, RawSecurityDescriptor kept, byte[] given)
    {
        if (!kept.ControlFlags.HasFlag(ControlFlags.DiscretionaryAclAutoInherited))
        {
            _ = SetKernelObjectSecurity(handle, DaclInformation, given);
            return;
        }
        uint protection = kept.ControlFlags.HasFlag(ControlFlags.DiscretionaryAclProtected) ? ProtectedList : UnprotectedList;
        _ = SetSecurityInfo(handle, FileObject, DaclInformation | protection, IntPtr.Zero, IntPtr.Zero, kept.DiscretionaryAcl is { } list ? Binary(list) : null, IntPtr.Zero);
    }

    /// <summary>Whether a file of <paramref name="made"/> put in the place of one of <paramref name="kept"/> loses nothing of
    /// who may reach it: the same owner and label, and the same list, marks and all, or the old one only inherited.</summary>
    public static bool Keeps(RawSecurityDescriptor kept, RawSecurityDescriptor made) =>
        kept.Owner is { } owner && owner == made.Owner && SameLabel(kept, made) && (InheritedOnly(kept) || SameList(kept, made));

    /// <summary>Whether a list is all its folder gives: present, inheritance on, and every entry marked inherited.</summary>
    private static bool InheritedOnly(RawSecurityDescriptor security) =>
        !security.ControlFlags.HasFlag(ControlFlags.DiscretionaryAclProtected) && security.DiscretionaryAcl is { } list && list.Cast<GenericAce>().All(e => e.IsInherited);

    private static bool SameList(RawSecurityDescriptor kept, RawSecurityDescriptor made) =>
        (kept.ControlFlags & ListMarks) == (made.ControlFlags & ListMarks) && Binary(kept.DiscretionaryAcl).AsSpan().SequenceEqual(Binary(made.DiscretionaryAcl));

    private static bool Labelled(RawSecurityDescriptor security) => security.SystemAcl is { Count: > 0 };

    private static bool SameLabel(RawSecurityDescriptor kept, RawSecurityDescriptor made) =>
        Labelled(kept) ? Labelled(made) && Binary(kept.SystemAcl).AsSpan().SequenceEqual(Binary(made.SystemAcl)) : !Labelled(made);

    private static byte[] Binary(RawAcl? list)
    {
        if (list is null)
        {
            return [];
        }
        byte[] bytes = new byte[list.BinaryLength];
        list.GetBinaryForm(bytes, 0);
        return bytes;
    }

    private static byte[] Binary(RawSecurityDescriptor security)
    {
        byte[] bytes = new byte[security.BinaryLength];
        security.GetBinaryForm(bytes, 0);
        return bytes;
    }

    private static SafeFileHandle Open(string path, uint access) =>
        Kernel32.CreateFile(PathNames.Openable(Path.GetFullPath(path)), access, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, FileMode.Open, 0, IntPtr.Zero);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetKernelObjectSecurity(SafeFileHandle handle, uint asked, byte[] descriptor, uint length, out uint needed);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetKernelObjectSecurity(SafeFileHandle handle, uint given, byte[] descriptor);

    /// <summary>The system's inheritance's set: its answer is the error, 0 when it took the list.</summary>
    [LibraryImport("advapi32.dll")]
    private static partial uint SetSecurityInfo(SafeFileHandle handle, int kind, uint given, IntPtr owner, IntPtr group, byte[]? list, IntPtr systemList);
}
