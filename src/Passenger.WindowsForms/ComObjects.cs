using System.Collections;
using System.Diagnostics;
using System.Reflection;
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

    /// <summary>Lets go of an object of COM's, of which nobody else holds any more than it: Windows Forms does so as it lets go of an ActiveX control, which .NET would refuse here as the form closes.</summary>
    [InsteadOf(typeof(Marshal), "ReleaseComObject")]
    public static int ReleaseComObject(object o) => OperatingSystem.IsWindows() ? Marshal.ReleaseComObject(o) : 0;

    [InsteadOf(typeof(Marshal), "FinalReleaseComObject")]
    public static int FinalReleaseComObject(object o) => OperatingSystem.IsWindows() ? Marshal.FinalReleaseComObject(o) : 0;

    /// <summary>Whether a class is one COM may have, which .NET says of none off Windows: every public one is, but where it or its assembly says otherwise.</summary>
    [InsteadOf(typeof(Marshal), "IsTypeVisibleFromCom")]
    public static bool IsTypeVisibleFromCom(Type t) => OperatingSystem.IsWindows() ? Marshal.IsTypeVisibleFromCom(t)
        : t.IsVisible && (Said(t) ?? Said(t.Assembly) ?? true);

    private static bool? Said(ICustomAttributeProvider by) => by.GetCustomAttributes(typeof(ComVisibleAttribute), inherit: false) is [ComVisibleAttribute told, ..] ? told.Value : null;

    /// <summary>A value as COM hands it on (a VARIANT), which a page's script is given its arguments as: of the kinds .NET makes on Windows, any other an object of COM's.</summary>
    [InsteadOf(typeof(Marshal), "GetNativeVariantForObject")]
    public static unsafe void GetNativeVariantForObject(object? obj, IntPtr pDstNativeVariant)
    {
        const int Size = 24, At = 8;
        if (OperatingSystem.IsWindows())
        {
            Marshal.GetNativeVariantForObject(obj, pDstNativeVariant);
            return;
        }
        byte* into = (byte*)pDstNativeVariant, value = into + At;
        new Span<byte>(into, Size).Clear();
        *(ushort*)into = (ushort)(obj switch
        {
            null => VarEnum.VT_EMPTY,
            DBNull => VarEnum.VT_NULL,
            string text => Put(VarEnum.VT_BSTR, Marshal.StringToBSTR(text)),
            bool yes => Put(VarEnum.VT_BOOL, (short)(yes ? -1 : 0)),
            char letter => Put(VarEnum.VT_UI2, letter),
            sbyte whole => Put(VarEnum.VT_I1, whole),
            byte whole => Put(VarEnum.VT_UI1, whole),
            short whole => Put(VarEnum.VT_I2, whole),
            ushort whole => Put(VarEnum.VT_UI2, whole),
            int whole => Put(VarEnum.VT_I4, whole),
            uint whole => Put(VarEnum.VT_UI4, whole),
            long whole => Put(VarEnum.VT_I8, whole),
            ulong whole => Put(VarEnum.VT_UI8, whole),
            float number => Put(VarEnum.VT_R4, number),
            double number => Put(VarEnum.VT_R8, number),
            decimal number => Put(VarEnum.VT_R8, (double)number),
            DateTime time => Put(VarEnum.VT_DATE, time.ToOADate()),
            _ => Put(VarEnum.VT_UNKNOWN, GetIUnknownForObject(obj)),
        });

        VarEnum Put<T>(VarEnum kind, T held) where T : unmanaged
        {
            *(T*)value = held;
            return kind;
        }
    }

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
