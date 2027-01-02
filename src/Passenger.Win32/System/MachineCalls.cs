using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>What programs ask by hand of the system they run on: which Windows answers them, its processors, its consoles and its files as the shell names them.</summary>
[Answers]
internal static unsafe class MachineCalls
{
    /// <summary>OSVERSIONINFOEXW: the Windows whose functions these answers are like, as that is what a program asks its own functions for. What the system really is,
    /// .NET says.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Version
    {
        public uint Size, Major, Minor, Build, Platform;
        public fixed char ServicePack[128];
        public ushort ServicePackMajor, ServicePackMinor, Suites;
        public byte Product, Reserved;
    }

    public static int GetVersionExW(Version* told)
    {
        const uint Short = 276;
        if (told->Size is not (Short or Longer))
        {
            return LastError.Is(LastError.TooLittleRoom);
        }
        RtlGetVersion(told);
        return 1;
    }

    private const uint Longer = 284;

    /// <summary>The same by ntdll, which programs ask where the other may tell an app an older Windows by its manifest. It looks at the size for what comes after alone.</summary>
    public static int RtlGetVersion(Version* told)
    {
        const uint Major = 10, Build = 26100, OfNt = 2;
        const byte Workstation = 1;
        (told->Major, told->Minor, told->Build, told->Platform, told->ServicePack[0]) = (Major, 0, Build, OfNt, '\0');
        if (told->Size == Longer)
        {
            (told->ServicePackMajor, told->ServicePackMinor, told->Suites, told->Product) = (0, 0, 0, Workstation);
        }
        return 0;
    }

    /// <summary>Which common controls there are (comctl32's and the shell's own): those with visual styles.</summary>
    public static int DllGetVersion(uint* told)
    {
        const uint Major = 6, Minor = 10, OfNt = 2;
        (told[1], told[2], told[3], told[4]) = (Major, Minor, 0, OfNt);
        return Results.Ok;
    }

    /// <summary>SYSTEM_INFO.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Machinery
    {
        public ushort Processor, Reserved;
        public uint Page;
        public nint Least, Most, Which;
        public uint Count, Kind, Room;
        public ushort Level, Revision;
    }

    public static void GetNativeSystemInfo(Machinery* told)
    {
        const ushort Arm = 12, Intel = 9;
        const uint Room = 0x10000, KindOfIntel = 8664;
        int count = Environment.ProcessorCount;
        bool isArm = RuntimeInformation.OSArchitecture == Architecture.Arm64;
        *told = new Machinery
        {
            Processor = isArm ? Arm : Intel, Kind = isArm ? 0 : KindOfIntel, Page = (uint)Environment.SystemPageSize, Least = (nint)Room, Most = unchecked((nint)0x7FFFFFFEFFFF), Count = (uint)count, Room = Room,
            Which = count >= nint.Size * 8 ? -1 : ((nint)1 << count) - 1,
        };
    }

    public static void GetSystemInfo(Machinery* told) => GetNativeSystemInfo(told);

    /// <summary>For how long all processors together have been idle, in the kernel, which idle counts as, and in programs.</summary>
    public static int GetSystemTimes(long* idle, long* kernel, long* user)
    {
        Machine.Work all = Machine.Processors().Aggregate(default(Machine.Work), (sum, each) => sum + each);
        foreach ((nint into, long told) in new[] { ((nint)idle, all.Idle), ((nint)kernel, all.Kernel + all.Idle), ((nint)user, all.User) })
        {
            if (into != 0)
            {
                *(long*)into = told;
            }
        }
        return 1;
    }

    /// <summary>A program's input, output and errors, each by a handle of its own, none of them a console's.</summary>
    public static nint GetStdHandle(uint which)
    {
        const uint Input = unchecked((uint)-10);
        uint at = Input - which;
        return at < 3 ? (nint)(at * 4) + 3 : -1;
    }

    private const int NoHandle = 6;

    public static int GetConsoleMode(nint console, uint* mode) => LastError.Is(NoHandle);

    public static int SetConsoleMode(nint console, uint mode) => LastError.Is(NoHandle);

    /// <summary>SHFILEINFOW.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct FileTold
    {
        public const int NameLength = 260, KindLength = 80;

        public nint Icon;
        public int IconAt;
        public uint Attributes;
        public fixed char Name[NameLength];
        public fixed char Kind[KindLength];
    }

    /// <summary>A file's icon, name and kind as the shell shows them: of one that is there, or by its looks alone.</summary>
    public static nint SHGetFileInfoW(char* file, uint attributes, FileTold* into, uint size, uint what)
    {
        const uint AsksIcon = 0x100, AsksName = 0x200, AsksKind = 0x400, AsksAttributes = 0x800, AsksList = 0x4000, ByItem = 0x8, ByLooks = 0x10, Folder = 0x10;
        if ((what & (ByItem | AsksList)) != 0 || file == null)
        {
            Failures.Tell("SHGetFileInfo answers for a file by its path, with an icon of its own and not by its place in the system's list");
            return 0;
        }
        string path = new(file), at = Answers.PathAt(path);
        bool isByLooks = (what & ByLooks) != 0;
        if (!isByLooks && !Path.Exists(at))
        {
            return 0;
        }
        bool isFolder = isByLooks ? (attributes & Folder) != 0 : Directory.Exists(at);
        string ending = isFolder ? string.Empty : Path.GetExtension(at), name = Path.GetFileName(Path.TrimEndingDirectorySeparator(at));
        bool isText = ending.Equals(".txt", StringComparison.OrdinalIgnoreCase);
        if ((what & AsksIcon) != 0)
        {
            into->Icon = IconCalls.ExtractAssociatedIconW(0, file, null);
        }
        if ((what & AsksName) != 0)
        {
            // The ending of a kind Windows knows isn't shown.
            Strings.Put(isText ? Path.GetFileNameWithoutExtension(name) : name.Length > 0 ? name : path, into->Name, FileTold.NameLength);
        }
        if ((what & AsksKind) != 0)
        {
            Strings.Put(isFolder ? "File folder" : isText ? "Text Document" : ending.Length > 1 ? $"{ending[1..].ToUpperInvariant()} File" : "File", into->Kind, FileTold.KindLength);
        }
        if ((what & AsksAttributes) != 0)
        {
            new ShellItem(at).GetAttributes(uint.MaxValue, &into->Attributes);
        }
        return 1;
    }

    /// <summary>The icons in a file: a program's or a library's are none of this system's, so there are none.</summary>
    public static uint ExtractIconExW(char* file, int at, nint* large, nint* small, uint count)
    {
        for (int i = 0; i < count; i++)
        {
            foreach (nint* each in (nint*[])[large, small])
            {
                if (each != null)
                {
                    each[i] = 0;
                }
            }
        }
        return 0;
    }
}
