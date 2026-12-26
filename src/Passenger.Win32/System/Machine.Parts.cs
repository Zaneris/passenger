using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace Passenger.Win32;

/// <summary>What the machine is made of, as its maker wrote it and the system tells anybody: a Mac's by its kernel and its registry of parts, on Linux what the
/// firmware told the kernel (/sys/class/dmi).</summary>
internal static unsafe partial class Machine
{
    /// <summary>A file's first line without what surrounds it; null where it is not there, not to be read, or empty.</summary>
    public static string? TextOf(string path)
    {
        try
        {
            return File.Exists(path) && File.ReadLines(path).FirstOrDefault()?.Trim('\0', ' ', '\t') is { Length: > 0 } text ? text : null;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? WordsOf(string name)
    {
        Span<byte> into = stackalloc byte[256];
        return Fill(name, into) && into.IndexOf((byte)0) is > 0 and int ends ? Encoding.UTF8.GetString(into[..ends]) : null;
    }

    /// <summary>What the firmware told of the board, the case or itself, by Linux' names for it; null elsewhere.</summary>
    public static string? Board(string name) => OperatingSystem.IsMacOS() ? null : TextOf("/sys/class/dmi/id/" + name);

    public static string? Build() => OperatingSystem.IsMacOS() ? WordsOf("kern.osversion") : null;

    public static string? Maker() => OperatingSystem.IsMacOS() ? "Apple Inc." : Board("sys_vendor");

    /// <summary>Who made the system: on Linux who gives it out, by its own word for itself.</summary>
    public static string? SystemMaker()
    {
        const string Told = "/etc/os-release";
        return OperatingSystem.IsMacOS() ? "Apple Inc." : Of("VENDOR_NAME=") ?? Of("NAME=");

        static string? Of(string mark) => File.Exists(Told) && File.ReadLines(Told).FirstOrDefault(line => line.StartsWith(mark, StringComparison.Ordinal))?[mark.Length..].Trim('"') is { Length: > 0 } name ? name : null;
    }

    public static string? Model() => OperatingSystem.IsMacOS() ? WordsOf("hw.model") : Board("product_name") ?? TextOf("/proc/device-tree/model");

    /// <summary>How many processors are in the machine as parts of their own, and how many cores they have together.</summary>
    public static int? Packages() => OperatingSystem.IsMacOS() ? (int?)AskedOf("hw.packages") : Topology().Select(each => each.Package).Distinct().Count() is > 0 and int packages ? packages : null;

    public static int? Cores() => OperatingSystem.IsMacOS() ? (int?)AskedOf("hw.physicalcpu") : Topology().Distinct().Count() is > 0 and int cores ? cores : null;

    private static IEnumerable<(string Package, string Core)> Topology()
    {
        const string All = "/sys/devices/system/cpu";
        foreach (string processor in Directory.Exists(All) ? Directory.GetDirectories(All, "cpu*") : [])
        {
            if (TextOf(Path.Combine(processor, "topology", "physical_package_id")) is { } package && TextOf(Path.Combine(processor, "topology", "core_id")) is { } core)
            {
                yield return (package, core);
            }
        }
    }

    /// <summary>How fast the first processor may run; null where no system tells, as on a Mac of Apple's own processors.</summary>
    public static int? FastestInMegahertz()
    {
        const int Hertz = 1_000_000, Kilohertz = 1000;
        return OperatingSystem.IsMacOS() ? (int?)(AskedOf("hw.cpufrequency_max") / Hertz)
            : TextOf("/sys/devices/system/cpu/cpu0/cpufreq/cpuinfo_max_freq") is { } told ? (int)(Number(told) / Kilohertz) : null;
    }

    /// <summary>A Mac's serial number, which it tells every program; null on Linux, where only an administrator reads one.</summary>
    public static string? Serial() => OfPlatform("IOPlatformSerialNumber");

    public static string? Identity() => OfPlatform("IOPlatformUUID");

    private static string? OfPlatform(string name)
    {
        const uint Utf8 = 0x08000100;
        if (!OperatingSystem.IsMacOS() || PartOf(0, PartsNamed("IOPlatformExpertDevice")) is not (not 0 and var part))
        {
            return null;
        }
        nint key = TextMade(0, name, Utf8), told = PropertyOf(part, key, 0, 0);
        _ = LetGoOfPart(part);
        LetGoOf(key);
        if (told == 0)
        {
            return null;
        }
        byte* into = stackalloc byte[256];
        bool isText = TextOf(told, into, 256, Utf8) != 0;
        LetGoOf(told);
        return isText ? Marshal.PtrToStringUTF8((nint)into) : null;
    }

    /// <summary>What draws: a Mac's by its own name, on Linux by the list of parts' numbers the system carries, where it does.</summary>
    public static string[] GraphicsNames()
    {
        if (OperatingSystem.IsMacOS())
        {
            nint device = Graphics();
            nint words = device == 0 ? 0 : Send(Send(device, Selector("name")), Selector("UTF8String"));
            return words == 0 ? [] : [Marshal.PtrToStringUTF8(words)!];
        }
        const string All = "/sys/class/drm";
        string? list = new[] { "/usr/share/misc/pci.ids", "/usr/share/hwdata/pci.ids" }.FirstOrDefault(File.Exists);
        return list is null || !Directory.Exists(All) ? []
            : [.. Directory.GetDirectories(All, "card*").Where(card => !Path.GetFileName(card).Contains('-', StringComparison.Ordinal)).Order(StringComparer.Ordinal).Select(card => NameIn(list, card)).OfType<string>()];

        // A maker by its number at a line's start, and its parts below, a tab further in.
        static string? NameIn(string list, string card)
        {
            if (TextOf(Path.Combine(card, "device", "vendor")) is not ['0', 'x', .. string maker] || TextOf(Path.Combine(card, "device", "device")) is not ['0', 'x', .. string part])
            {
                return null;
            }
            string? known = null;
            foreach (string line in File.ReadLines(list))
            {
                if (known is null)
                {
                    known = line.StartsWith(maker + " ", StringComparison.OrdinalIgnoreCase) ? line[maker.Length..].Trim() : null;
                }
                else if (!line.StartsWith('\t'))
                {
                    return known;
                }
                else if (line.StartsWith("\t" + part + " ", StringComparison.OrdinalIgnoreCase))
                {
                    return $"{known} {line[(part.Length + 1)..].Trim()}";
                }
            }
            return known;
        }
    }

    private const string Parts = "/System/Library/Frameworks/IOKit.framework/IOKit", Texts = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation", Messages = "/usr/lib/libobjc.A.dylib";

    [DllImport(Parts, EntryPoint = "IOServiceMatching")]
    private static extern nint PartsNamed([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(Parts, EntryPoint = "IOServiceGetMatchingService")]
    private static extern uint PartOf(uint port, nint named);

    [DllImport(Parts, EntryPoint = "IORegistryEntryCreateCFProperty")]
    private static extern nint PropertyOf(uint part, nint key, nint allocator, uint options);

    [DllImport(Parts, EntryPoint = "IOObjectRelease")]
    private static extern int LetGoOfPart(uint part);

    [DllImport(Texts, EntryPoint = "CFStringCreateWithCString")]
    private static extern nint TextMade(nint allocator, [MarshalAs(UnmanagedType.LPUTF8Str)] string text, uint encoding);

    [DllImport(Texts, EntryPoint = "CFStringGetCString")]
    private static extern byte TextOf(nint text, byte* into, nint room, uint encoding);

    [DllImport(Texts, EntryPoint = "CFRelease")]
    private static extern void LetGoOf(nint held);

    [DllImport("/System/Library/Frameworks/Metal.framework/Metal", EntryPoint = "MTLCreateSystemDefaultDevice")]
    private static extern nint Graphics();

    [DllImport(Messages, EntryPoint = "sel_registerName")]
    private static extern nint Selector([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(Messages, EntryPoint = "objc_msgSend")]
    private static extern nint Send(nint to, nint selector);
}
