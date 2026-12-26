using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Passenger.Win32;
using Told = System.Collections.Generic.Dictionary<string, object?>;

namespace System.Management;

/// <summary>What is known of this machine for each question, by the names Windows has for it. All of it is what the system tells a person who is no
/// administrator; what it doesn't is left out, but for what it keeps to itself, which is said (<see cref="Question.Secret"/>).</summary>
internal static class Facts
{
    private const int Kilo = 1024;

    public static Func<IEnumerable<Told>> Of(string name) => name switch
    {
        "Win32_OperatingSystem" => OperatingSystemNow, "Win32_ComputerSystem" => Computer, "Win32_Processor" => Processor, "Win32_PhysicalMemory" => MemoryModules, "Win32_LogicalDisk" => Drives, "Win32_DiskDrive" => Disks, "Win32_Process" => Processes,
        "Win32_VideoController" => Graphics, "Win32_NetworkAdapterConfiguration" => Connections, "Win32_NetworkAdapter" => Adapters, "Win32_PerfFormattedData_PerfOS_Processor" => ProcessorsBusy, "Win32_BIOS" => Firmware, "Win32_BaseBoard" => Board,
        "Win32_ComputerSystemProduct" => Product, _ => throw new InvalidOperationException($"Questions.txt has {name}, which nothing answers"),
    };

    /// <summary>What holds of a thing of any kind, asked only of what Windows always tells: which kind it is and which machine it is of, and the words for it, one for another
    /// where the system has but one.</summary>
    public static object? OfAny(string kind, string property, Told known) => property switch
    {
        "CreationClassName" => kind, "SystemCreationClassName" or "CSCreationClassName" => "Win32_ComputerSystem", "OSCreationClassName" => "Win32_OperatingSystem", "SystemName" or "CSName" => Environment.MachineName,
        "Caption" or "Description" or "Name" => known.GetValueOrDefault("Caption") ?? known.GetValueOrDefault("Name") ?? known.GetValueOrDefault("Description"), _ => null,
    };

    private static bool IsArm => RuntimeInformation.OSArchitecture == Architecture.Arm64;

    /// <summary>Of what the program is running on this moment.</summary>
    private const string Works = "OK";

    private static IEnumerable<Told> OperatingSystemNow()
    {
        const int MacOS = 2, Linux = 36, Workstation = 1;
        Told told = new()
        {
            ["Caption"] = RuntimeInformation.OSDescription, ["Name"] = RuntimeInformation.OSDescription, ["Version"] = Environment.OSVersion.Version.ToString(), ["BuildNumber"] = Machine.Build() ?? Environment.OSVersion.Version.Build.ToString(CultureInfo.InvariantCulture), ["OSArchitecture"] = IsArm ? "ARM 64-bit Processor" : "64-bit",
            ["CSName"] = Environment.MachineName, ["CurrentTimeZone"] = (short)TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).TotalMinutes, ["LocalDateTime"] = Moment(DateTime.Now), ["LastBootUpTime"] = Machine.Began() is { } began ? Moment(began.ToLocalTime()) : null,
            ["NumberOfProcesses"] = (uint)Process.GetProcesses().Length, ["Primary"] = true, ["Status"] = Works, ["Description"] = string.Empty, ["Debug"] = false, ["Distributed"] = false, ["Manufacturer"] = Machine.SystemMaker(),
            ["OSType"] = OperatingSystem.IsMacOS() ? MacOS : Linux, ["ProductType"] = Workstation, ["ServicePackMajorVersion"] = 0, ["ServicePackMinorVersion"] = 0, ["RegisteredUser"] = Environment.UserName, ["SystemDrive"] = "C:",
            ["OSLanguage"] = CultureInfo.InstalledUICulture.LCID, ["Locale"] = CultureInfo.InstalledUICulture.LCID.ToString("x4", CultureInfo.InvariantCulture), ["MUILanguages"] = new[] { CultureInfo.InstalledUICulture.Name },
            ["CodeSet"] = CultureInfo.CurrentCulture.TextInfo.ANSICodePage.ToString(CultureInfo.InvariantCulture),
        };
        if (Machine.MemoryNow() is { } now)
        {
            (told["TotalVisibleMemorySize"], told["FreePhysicalMemory"]) = ((ulong)now.Total / Kilo, (ulong)now.Available / Kilo);
            (told["TotalVirtualMemorySize"], told["FreeVirtualMemory"], told["SizeStoredInPagingFiles"], told["FreeSpaceInPagingFiles"]) =
                ((ulong)(now.Total + now.Swap) / Kilo, (ulong)(now.Available + now.Swap - now.SwapUsed) / Kilo, (ulong)now.Swap / Kilo, (ulong)(now.Swap - now.SwapUsed) / Kilo);
        }
        return [told];
    }

    private static string Moment(DateTime moment) => ManagementDateTimeConverter.ToDmtfDateTime(moment);

    private static IEnumerable<Told> Computer() =>
    [
        new()
        {
            ["Name"] = Environment.MachineName, ["Caption"] = Environment.MachineName, ["DNSHostName"] = Dns.GetHostName(), ["Manufacturer"] = Machine.Maker(), ["Model"] = Machine.Model(), ["UserName"] = $@"{Environment.MachineName}\{Environment.UserName}",
            ["SystemType"] = IsArm ? "ARM64-based PC" : "x64-based PC", ["TotalPhysicalMemory"] = Machine.MemoryNow() is { } now ? (ulong)now.Total : null, ["NumberOfLogicalProcessors"] = (uint)Environment.ProcessorCount, ["NumberOfProcessors"] = Machine.Packages() ?? 1,
            ["Status"] = Works, ["CurrentTimeZone"] = (short)TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).TotalMinutes, ["EnableDaylightSavingsTime"] = TimeZoneInfo.Local.SupportsDaylightSavingTime, ["PrimaryOwnerName"] = Environment.UserName,
            ["SystemFamily"] = OperatingSystem.IsMacOS() ? "Mac" : Machine.Board("product_family"), ["SystemSKUNumber"] = Machine.Board("product_sku"),
        },
    ];

    private static IEnumerable<Told> Processor()
    {
        for (int i = 0; i < (Machine.Packages() ?? 1); i++)
        {
            const ushort X64 = 9, Arm64 = 12, Bits = 64, Running = 3, Enabled = 3, InUse = 1;
            int packages = Machine.Packages() ?? 1;
            yield return new Told
            {
                ["DeviceID"] = $"CPU{i}", ["Name"] = Machine.ProcessorName(), ["Architecture"] = IsArm ? Arm64 : X64, ["AddressWidth"] = Bits, ["DataWidth"] = Bits, ["NumberOfLogicalProcessors"] = (uint)(Environment.ProcessorCount / packages),
                ["NumberOfCores"] = Machine.Cores() is { } cores ? (uint)(cores / packages) : null, ["MaxClockSpeed"] = Machine.FastestInMegahertz() is { } fastest ? (uint)fastest : null, ["SystemName"] = Environment.MachineName,
                ["LoadPercentage"] = (Func<object?>)(() => Busy() is [.., var (_, all, _, _, _)] ? (ushort)all : null), ["ProcessorId"] = Question.Secret,
                ["Manufacturer"] = Machine.ProcessorMaker(), ["Role"] = "CPU", ["Status"] = Works, ["StatusInfo"] = Enabled, ["CpuStatus"] = InUse, ["Availability"] = Running,
            };
        }
    }

    /// <summary>A Mac's memory is in one piece, of a size the system tells; how it is made up on another machine only an administrator is told.</summary>
    private static IEnumerable<Told> MemoryModules() => OperatingSystem.IsMacOS() && Machine.MemoryNow() is { } now
        ? [new() { ["Tag"] = "Physical Memory 0", ["Name"] = "Physical Memory", ["Capacity"] = (ulong)now.Total, ["SerialNumber"] = Question.Secret }] : throw Refusals.OfSecret("the memory's modules (Win32_PhysicalMemory)");

    /// <summary>The app's drive, which is where the person's files are.</summary>
    private static IEnumerable<Told> Drives()
    {
        const string Name = "C:";
        const uint Fixed = 3, FixedMedium = 12;
        DriveInfo drive = Machine.DriveOf(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify) is { Length: > 0 } folder ? folder : "/");
        return
        [
            new()
            {
                ["DeviceID"] = Name, ["Name"] = Name, ["Caption"] = Name, ["Description"] = "Local Fixed Disk", ["DriveType"] = Fixed, ["MediaType"] = FixedMedium, ["Size"] = (ulong)drive.TotalSize, ["FreeSpace"] = (ulong)drive.AvailableFreeSpace, ["FileSystem"] = drive.DriveFormat.ToUpperInvariant(),
                ["SystemName"] = Environment.MachineName, ["VolumeSerialNumber"] = Question.Secret,
            },
        ];
    }

    /// <summary>Linux' disks as its kernel names them.</summary>
    private static IEnumerable<Told> Disks()
    {
        const string All = "/sys/block";
        const int Sector = 512;
        if (!Directory.Exists(All))
        {
            throw Refusals.OfClass("Win32_DiskDrive");
        }
        uint index = 0;
        foreach (string disk in Directory.GetDirectories(All).Where(disk => Directory.Exists(Path.Combine(disk, "device"))).Order(StringComparer.Ordinal))
        {
            string? model = Machine.TextOf(Path.Combine(disk, "device", "model"));
            yield return new Told
            {
                ["DeviceID"] = $@"\\.\PHYSICALDRIVE{index}", ["Name"] = $@"\\.\PHYSICALDRIVE{index}", ["Index"] = index, ["Model"] = model, ["Caption"] = model, ["Size"] = ulong.TryParse(Machine.TextOf(Path.Combine(disk, "size")), CultureInfo.InvariantCulture, out ulong sectors) ? sectors * Sector : null,
                ["SystemName"] = Environment.MachineName, ["SerialNumber"] = Question.Secret,
                ["Manufacturer"] = Machine.TextOf(Path.Combine(disk, "device", "vendor")), ["FirmwareRevision"] = Machine.TextOf(Path.Combine(disk, "device", "rev")) ?? Machine.TextOf(Path.Combine(disk, "device", "firmware_rev")),
                ["BytesPerSector"] = uint.TryParse(Machine.TextOf(Path.Combine(disk, "queue", "logical_block_size")), CultureInfo.InvariantCulture, out uint bytes) ? bytes : null, ["Partitions"] = Directory.GetDirectories(disk).Count(part => File.Exists(Path.Combine(part, "partition"))),
                ["MediaType"] = Machine.TextOf(Path.Combine(disk, "removable")) == "0" ? "Fixed hard disk media" : "Removable Media", ["MediaLoaded"] = sectors > 0,
            };
            index++;
        }
    }

    private static IEnumerable<Told> Processes()
    {
        foreach (Process each in Process.GetProcesses())
        {
            using Process process = each;
            Told told = new() { ["ProcessId"] = (uint)process.Id, ["Handle"] = process.Id.ToString(CultureInfo.InvariantCulture), ["CSName"] = Environment.MachineName };
            try
            {
                (told["Name"], told["Caption"], told["Description"]) = (process.ProcessName, process.ProcessName, process.ProcessName);
                (told["UserModeTime"], told["KernelModeTime"]) = ((ulong)process.UserProcessorTime.Ticks, (ulong)process.PrivilegedProcessorTime.Ticks);
                (told["WorkingSetSize"], told["VirtualSize"], told["ThreadCount"], told["CreationDate"]) = ((ulong)process.WorkingSet64, (ulong)process.VirtualMemorySize64, (uint)process.Threads.Count, Moment(process.StartTime));
                (told["SessionId"], told["WindowsVersion"], told["OSName"]) = (process.SessionId, Environment.OSVersion.Version.ToString(), RuntimeInformation.OSDescription);
                // .NET says 0 where the system has no such number, which is none.
                (told["PeakWorkingSetSize"], told["PeakVirtualSize"], told["PrivatePageCount"], told["HandleCount"]) = (Counted(process.PeakWorkingSet64 / Kilo), Counted(process.PeakVirtualMemorySize64), Counted(process.PrivateMemorySize64), HandlesOf(process));
                (told["ExecutablePath"], told["ParentProcessId"]) = (Machine.ProgramOf(process.Id), (uint)Machine.ParentOf(process.Id));
            }
            catch (Exception unseen) when (unseen is Win32Exception or InvalidOperationException or NotSupportedException)
            {
                // Another person's: it is there, and no more is told of it. One gone meanwhile has no name.
            }
            if (told.ContainsKey("Name"))
            {
                yield return told;
            }
        }
    }

    /// <summary>How many a process has open, which Linux tells of the person's own alone.</summary>
    private static object? HandlesOf(Process process)
    {
        try
        {
            return Counted(process.HandleCount);
        }
        catch (Exception kept) when (kept is UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    private static object? Counted(long number) => number > 0 ? number : null;

    private static IEnumerable<Told> Graphics()
    {
        string[] names = Machine.GraphicsNames();
        return names.Length == 0 ? throw Refusals.OfClass("Win32_VideoController") : names.Select((name, i) => new Told { ["DeviceID"] = $"VideoController{i + 1}", ["Name"] = name, ["Caption"] = name, ["Description"] = name, ["SystemName"] = Environment.MachineName });
    }

    private static NetworkInterface[] Networks() => [.. NetworkInterface.GetAllNetworkInterfaces().Where(each => each.NetworkInterfaceType != NetworkInterfaceType.Loopback)];

    private static string? AddressOf(NetworkInterface network) => network.GetPhysicalAddress().GetAddressBytes() is { Length: > 0 } bytes ? string.Join(':', bytes.Select(each => each.ToString("X2", CultureInfo.InvariantCulture))) : null;

    /// <summary>The system's own number of a connection; null for one that speaks neither kind of address.</summary>
    private static object? IndexOf(NetworkInterface network) => network.Supports(NetworkInterfaceComponent.IPv4) ? network.GetIPProperties().GetIPv4Properties().Index
        : network.Supports(NetworkInterfaceComponent.IPv6) ? network.GetIPProperties().GetIPv6Properties().Index : null;

    private static IEnumerable<Told> Connections() => Networks().Select((each, i) =>
    {
        IPInterfaceProperties of = each.GetIPProperties();
        UnicastIPAddressInformation[] own = [.. of.UnicastAddresses];
        bool isOn = each.OperationalStatus == OperationalStatus.Up && own.Length > 0;
        return new Told
        {
            ["Index"] = (uint)i, ["Caption"] = each.Description, ["Description"] = each.Description, ["SettingID"] = each.Id, ["InterfaceIndex"] = IndexOf(each), ["MACAddress"] = AddressOf(each), ["IPEnabled"] = isOn, ["DNSHostName"] = isOn ? Dns.GetHostName() : null, ["IPAddress"] = isOn ? Texts(own.Select(one => one.Address)) : null,
            ["IPSubnet"] = isOn ? own.Select(one => one.Address.AddressFamily == AddressFamily.InterNetwork ? one.IPv4Mask.ToString() : one.PrefixLength.ToString(CultureInfo.InvariantCulture)).ToArray() : null,
            ["DefaultIPGateway"] = Texts(of.GatewayAddresses.Select(one => one.Address)), ["DNSServerSearchOrder"] = isOn ? Texts(of.DnsAddresses) : null,
        };

        static string[]? Texts(IEnumerable<IPAddress> addresses) => addresses.Select(one => one.ToString()).ToArray() is { Length: > 0 } texts ? texts : null;
    });

    private static IEnumerable<Told> Adapters() => Networks().Select((each, i) =>
    {
        const ushort Connected = 2, Disconnected = 7;
        bool isUp = each.OperationalStatus == OperationalStatus.Up;
        return new Told
        {
            ["DeviceID"] = $"{i}", ["Index"] = (uint)i, ["Name"] = each.Description, ["Caption"] = each.Description, ["Description"] = each.Description, ["NetConnectionID"] = each.Name, ["MACAddress"] = AddressOf(each), ["NetEnabled"] = isUp,
            ["NetConnectionStatus"] = isUp ? Connected : Disconnected, ["Speed"] = isUp && each.Speed > 0 ? (ulong)each.Speed : null, ["GUID"] = each.Id, ["ProductName"] = each.Description, ["Installed"] = true, ["InterfaceIndex"] = IndexOf(each), ["SystemName"] = Environment.MachineName,
        };
    });

    /// <summary>For how much of a while each processor worked, and all of them, in a hundred: of programs, of the system, and idle.</summary>
    private static List<(string Name, long All, long User, long Kernel, long Idle)> Busy()
    {
        const int While = 200;
        IReadOnlyList<Machine.Work> before = Machine.Processors();
        Thread.Sleep(While);
        IReadOnlyList<Machine.Work> after = Machine.Processors();
        List<(string, long, long, long, long)> told = [];
        Machine.Work sum = default;
        for (int i = 0; i < Math.Min(before.Count, after.Count); i++)
        {
            Machine.Work done = new(after[i].User - before[i].User, after[i].Kernel - before[i].Kernel, after[i].Idle - before[i].Idle);
            sum += done;
            told.Add(Of(i.ToString(CultureInfo.InvariantCulture), done));
        }
        return told.Count == 0 ? told : [.. told, Of("_Total", sum)];

        static (string, long, long, long, long) Of(string name, Machine.Work done)
        {
            long whole = Math.Max(1, done.User + done.Kernel + done.Idle);
            return (name, 100 * (done.User + done.Kernel) / whole, 100 * done.User / whole, 100 * done.Kernel / whole, 100 * done.Idle / whole);
        }
    }

    private static IEnumerable<Told> ProcessorsBusy() => Busy().Select(each => new Told { ["Name"] = each.Name, ["PercentProcessorTime"] = (ulong)each.All, ["PercentUserTime"] = (ulong)each.User, ["PercentPrivilegedTime"] = (ulong)each.Kernel, ["PercentIdleTime"] = (ulong)each.Idle });

    private static IEnumerable<Told> Firmware() =>
    [
        new()
        {
            ["Manufacturer"] = OperatingSystem.IsMacOS() ? Machine.Maker() : Machine.Board("bios_vendor"), ["Version"] = Machine.Board("bios_version"), ["Name"] = Machine.Board("bios_version"), ["Caption"] = Machine.Board("bios_version"), ["SMBIOSBIOSVersion"] = Machine.Board("bios_version"),
            ["BIOSVersion"] = Machine.Board("bios_version") is { } version ? new[] { version } : null, ["PrimaryBIOS"] = true, ["SerialNumber"] = Machine.Serial() ?? Question.Secret,
        },
    ];

    private static IEnumerable<Told> Board() => [new() { ["Tag"] = "Base Board", ["Name"] = "Base Board", ["HostingBoard"] = true, ["PoweredOn"] = true, ["Manufacturer"] = OperatingSystem.IsMacOS() ? Machine.Maker() : Machine.Board("board_vendor"), ["Product"] = Machine.Board("board_name"), ["Version"] = Machine.Board("board_version"), ["SerialNumber"] = Question.Secret }];

    private static IEnumerable<Told> Product() => [new() { ["Name"] = Machine.Model(), ["Vendor"] = Machine.Maker(), ["Version"] = Machine.Board("product_version"), ["IdentifyingNumber"] = Machine.Serial() ?? Question.Secret, ["UUID"] = Machine.Identity() ?? Question.Secret }];
}
