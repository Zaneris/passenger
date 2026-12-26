using System.Collections;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Passenger.WindowsForms;

/// <summary>An object of .NET's handed over as one of COM's (Marshal's calls for it), which .NET does by itself on Windows alone: elsewhere it is known again by whoever
/// takes it back out, and says of itself no more than that it is one.</summary>
[DebuggerNonUserCode]
public static class ComObjects
{
    private static readonly Wrapping Wraps = new();

    [InsteadOf(typeof(Marshal), "GetIUnknownForObject")]
    public static IntPtr GetIUnknownForObject(object o) => OperatingSystem.IsWindows() ? Marshal.GetIUnknownForObject(o) : Wraps.GetOrCreateComInterfaceForObject(o, CreateComInterfaceFlags.None);

    [InsteadOf(typeof(Marshal), "FinalReleaseComObject")]
    public static int FinalReleaseComObject(object o) => OperatingSystem.IsWindows() ? Marshal.FinalReleaseComObject(o) : 0;

    /// <summary>COM's own part of an object, and the one face a control in a window is asked for by whom it holds: nobody calls it, as it is taken back out.</summary>
    private sealed unsafe class Wrapping : ComWrappers
    {
        private const int Slots = 9;

        private static readonly ComInterfaceEntry* Faces = Made();

        private static ComInterfaceEntry* Made()
        {
            Guid ofClientSite = new("00000118-0000-0000-C000-000000000046");
            nint* table = (nint*)NativeMemory.Alloc((nuint)(Slots * sizeof(nint)));
            GetIUnknownImpl(out table[0], out table[1], out table[2]);
            for (int i = 3; i < Slots; i++)
            {
                table[i] = (nint)(delegate* unmanaged<nint, int>)&NotHere;
            }
            ComInterfaceEntry* made = (ComInterfaceEntry*)NativeMemory.Alloc((nuint)sizeof(ComInterfaceEntry));
            *made = new ComInterfaceEntry { IID = ofClientSite, Vtable = (nint)table };
            return made;
        }

        [UnmanagedCallersOnly]
        private static int NotHere(nint self) => unchecked((int)0x80004001);

        protected override ComInterfaceEntry* ComputeVtables(object obj, CreateComInterfaceFlags flags, out int count)
        {
            count = 1;
            return Faces;
        }

        protected override object? CreateObject(nint externalComObject, CreateObjectFlags flags) => null;

        protected override void ReleaseObjects(IEnumerable objects)
        {
        }
    }
}
