using System.Runtime.InteropServices;

namespace Microsoft.Win32.SafeHandles;

/// <summary>A token of Windows', which no system but Windows gives: there is only the one that stands for none.</summary>
public sealed class SafeAccessTokenHandle : SafeHandle
{
    public SafeAccessTokenHandle()
        : base(0, ownsHandle: true)
    {
    }

    public SafeAccessTokenHandle(IntPtr handle)
        : base(0, ownsHandle: true) => SetHandle(handle);

    public static SafeAccessTokenHandle InvalidHandle => new(0);

    public override bool IsInvalid => handle is 0 or -1;

    protected override bool ReleaseHandle() => true;
}
