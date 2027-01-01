namespace Passenger.Win32;

/// <summary>kernel32's, advapi32's and winspool's functions that hand a text over, of one byte a letter; those for files of settings are with theirs
/// (<see cref="ProfileCalls"/>), those for the registry with theirs (<see cref="OneByteRegistryCalls"/>).</summary>
[Answers]
internal static unsafe class OneByteSystemCalls
{
    private delegate int FillsWithRoom(char* into, uint* room);

    /// <summary>A name given where the program says how much room there is, or how much it takes.</summary>
    private static int Named(byte* into, uint* room, FillsWithRoom asks) => OneByte.Fill(into, (int)Math.Min(*room, int.MaxValue), (made, _) => asks(made, room));

    public static int GetComputerNameA([GivesText] byte* into, int* room) => Named(into, (uint*)room, (made, most) => KernelCalls.GetComputerNameW(made, (int*)most));

    public static int GetUserNameA([GivesText] byte* into, uint* room) => Named(into, room, ByHandCalls.GetUserNameW);

    public static int GetDefaultPrinterA([GivesText] byte* into, uint* room) => Named(into, room, SpoolCalls.GetDefaultPrinterW);

    public static uint GetModuleFileNameA(nint module, [GivesText] byte* into, uint most) => (uint)OneByte.Fill(into, (int)Math.Min(most, int.MaxValue), (made, room) => (int)KernelCalls.GetModuleFileNameW(module, made, (uint)room));

    public static nint GetModuleHandleA(byte* name)
    {
        using Lent named = Lent.Of(name);
        return KernelCalls.GetModuleHandleW(named.At);
    }

    public static nint LoadLibraryA(byte* name) => LoadLibraryExA(name, 0, 0);

    public static nint LoadLibraryExA(byte* name, nint file, uint flags)
    {
        using Lent named = Lent.Of(name);
        return KernelCalls.LoadLibraryExW(named.At, file, flags);
    }

    [Same]
    public static int SetDllDirectoryA(byte* folder) => ByHandCalls.SetDllDirectoryW(null);

    [Same]
    public static uint FormatMessageA(uint flags, nint source, uint number, uint language, byte* into, uint room, nint given) => KernelCalls.FormatMessageW(flags, source, number, language, null, room, given);

    public static uint GetDriveTypeA(byte* root)
    {
        using Lent named = Lent.Of(root);
        return ByHandCalls.GetDriveTypeW(named.At);
    }

    public static int lstrlenA(byte* text) => text == null ? 0 : System.Runtime.InteropServices.MemoryMarshal.CreateReadOnlySpanFromNullTerminated(text).Length;

    public static int GetVersionExA(MachineCalls.Version* told)
    {
        // OSVERSIONINFOA, and OSVERSIONINFOEXA with more behind it.
        const uint Short = 148, Long = 156, WideShort = 276;
        if (told->Size is not (Short or Long))
        {
            return LastError.Is(LastError.TooLittleRoom);
        }
        MachineCalls.Version wide = new() { Size = told->Size == Long ? (uint)sizeof(MachineCalls.Version) : WideShort };
        int answered = MachineCalls.GetVersionExW(&wide);
        wide.Size = told->Size;
        LetteredShapes.Narrow(&wide, sizeof(MachineCalls.Version), LetteredShapes.System, told, (int)told->Size);
        return answered;
    }

    public static int OpenPrinterA(byte* name, nint* printer, void* defaults)
    {
        using Lent named = Lent.Of(name);
        return SpoolCalls.OpenPrinterW(named.At, printer, null);
    }

    /// <summary>The printers, each text in the memory given turned to one byte a letter where it lies: it takes less there, so as much is asked for as Windows asks.</summary>
    public static int EnumPrintersA(uint kinds, byte* server, uint level, [HasText] byte* into, uint room, uint* needed, uint* count)
    {
        int answered = SpoolCalls.EnumPrintersW(kinds, null, level, into, room, needed, count);
        for (uint i = 0; answered != 0 && i < *count; i++)
        {
            foreach (nint text in SpoolCalls.TextsOf(level, into, i).Distinct())
            {
                string read = new((char*)text);
                OneByte.Put(read, (byte*)text, read.Length + 1);
            }
        }
        return answered;
    }

    public static int DeviceCapabilitiesA(byte* device, byte* port, ushort what, [HasText] void* into, PrintMode* mode)
    {
        const ushort PaperNames = 16, ModeSize = 8;
        const int PaperNameLength = 64;
        using Lent named = Lent.Of(device);
        if (what == ModeSize)
        {
            return SpoolCalls.DeviceCapabilitiesW(named.At, null, what, null, null) < 0 ? -1 : LetteredShapes.Narrowed(sizeof(PrintMode), LetteredShapes.Mode);
        }
        if (what != PaperNames || into == null)
        {
            return SpoolCalls.DeviceCapabilitiesW(named.At, null, what, into, null);
        }
        char[] names = new char[Math.Max(1, SpoolCalls.DeviceCapabilitiesW(named.At, null, what, null, null)) * PaperNameLength];
        fixed (char* made = names)
        {
            int told = SpoolCalls.DeviceCapabilitiesW(named.At, null, what, made, null);
            OneByte.Write(names.AsSpan(0, Math.Max(0, told) * PaperNameLength), new Span<byte>(into, names.Length));
            return told;
        }
    }

    public static int DocumentPropertiesA(nint owner, nint opened, byte* device, [GivesText] PrintMode* into, PrintMode* given, uint asks)
    {
        const uint Gives = 0x2;
        using Lent named = Lent.Of(device);
        PrintMode wide = given == null ? default : LetteredShapes.ModeOf(given), made = default;
        int told = SpoolCalls.DocumentPropertiesW(owner, opened, named.At, into == null ? null : &made, given == null ? null : &wide, asks);
        if (told >= 0 && asks == 0)
        {
            return LetteredShapes.Narrowed(sizeof(PrintMode), LetteredShapes.Mode);
        }
        if (told >= 0 && (asks & Gives) != 0 && into != null)
        {
            LetteredShapes.Give(made, into);
        }
        return told;
    }
}
