using System.Management;

namespace FormsApp;

/// <summary>Windows Management asked as programs ask it, by Passenger's System.Management: the names, the types and what fails, in the words tests/Win32Asks/Managed.ps1
/// has them of Windows' own classes. No value of the machine's is told, but whether there is one.</summary>
internal static class Managed
{
    private static readonly string[] Classes =
    [
        "Win32_OperatingSystem", "Win32_ComputerSystem", "Win32_Processor", "Win32_PhysicalMemory", "Win32_LogicalDisk", "Win32_DiskDrive", "Win32_Process", "Win32_VideoController", "Win32_NetworkAdapterConfiguration", "Win32_NetworkAdapter",
        "Win32_PerfFormattedData_PerfOS_Processor", "Win32_BIOS", "Win32_BaseBoard", "Win32_ComputerSystemProduct",
    ];

    private static readonly List<string> Told = [];

    /// <summary>Which properties of all there is have no value, by class and name; a class nothing answers here says so by itself.</summary>
    public static void Empties()
    {
        foreach (string name in Classes)
        {
            try
            {
                foreach (ManagementObject each in new ManagementObjectSearcher($"SELECT * FROM {name}").Get().Cast<ManagementObject>())
                {
                    Array.ForEach([.. each.Properties.Cast<PropertyData>().Where(IsEmpty)], property => Program.Say($"empty {name} {property.Name}"));
                }
            }
            catch (ManagementException none) when (none.ErrorCode is ManagementStatus.InvalidClass or ManagementStatus.AccessDenied)
            {
                Program.Say($"refused {name}");
            }
        }
        Program.Say("all asked");
    }

    private static bool IsEmpty(PropertyData property)
    {
        try
        {
            return property.Value is null;
        }
        catch (ManagementException kept) when (kept.ErrorCode == ManagementStatus.AccessDenied)
        {
            return false;
        }
    }

    /// <summary>Asks it all, and writes what it was told to a file, a line each.</summary>
    public static void Ask(string file)
    {
        foreach (string name in Classes)
        {
            Tell($"{name}'s properties", () => string.Join(", ", new ManagementClass(name).Properties.Cast<PropertyData>().Select(each => $"{each.Name} {each.Type}{(each.IsArray ? "[]" : string.Empty)}")));
        }
        Tell("a class that is not there", () => Count("SELECT * FROM Win32_Nothing"));
        Tell("a question that is none", () => Count("SELEKT * FROM Win32_Processor"));
        Tell("a property that is not there", () => Count("SELECT Nothing FROM Win32_Processor"));
        Tell("another namespace", () => Count("SELECT * FROM Win32_Processor", @"root\nothing"));
        Tell("the namespace written out", () => Count("SELECT * FROM Win32_OperatingSystem", @"root\CIMV2"));
        Tell("the namespace with the machine", () => Count("SELECT * FROM Win32_OperatingSystem", @"\\.\root\cimv2"));
        Tell("other letters", () => Count("select caption from win32_operatingsystem"));
        Tell("named properties alone", () => string.Join(" ", First("SELECT Name, caption FROM Win32_LogicalDisk").Properties.Cast<PropertyData>().Select(each => each.Name)));
        Tell("where a number", () => Count("SELECT * FROM Win32_LogicalDisk WHERE DriveType=3"));
        Tell("where a text", () => Count("SELECT * FROM Win32_LogicalDisk WHERE DeviceID = 'c:'"));
        Tell("where a text in the other quotes", () => Count("SELECT * FROM Win32_LogicalDisk WHERE DeviceID = \"C:\""));
        Tell("where like", () => Count("SELECT * FROM Win32_LogicalDisk WHERE DeviceID LIKE 'C%'"));
        Tell("where two", () => Count("SELECT * FROM Win32_LogicalDisk WHERE DriveType=3 AND DeviceID='C:'"));
        Tell("where one or the other", () => Count("SELECT * FROM Win32_LogicalDisk WHERE DeviceID='C:' OR DeviceID='Q:'"));
        Tell("where not", () => Count("SELECT * FROM Win32_LogicalDisk WHERE NOT DeviceID='C:'"));
        Tell("where true", () => Count("SELECT * FROM Win32_NetworkAdapterConfiguration WHERE IPEnabled=TRUE") > 0);
        Tell("where none", () => Count("SELECT * FROM Win32_LogicalDisk WHERE DeviceID='Q:'"));
        Tell("where a property that is not there", () => Count("SELECT * FROM Win32_LogicalDisk WHERE Nothing='Q:'"));
        Tell("a value that is not there", () => First("SELECT * FROM Win32_OperatingSystem")["Nothing"]);
        Tell("a value not asked for", () => First("SELECT Caption FROM Win32_OperatingSystem")["Version"]);
        Tell("one by its path", () => new ManagementObject("win32_logicaldisk.deviceid='c:'")["DeviceID"]);
        Tell("one by its path that is not there", () => new ManagementObject("Win32_LogicalDisk.DeviceID='Q:'")["DeviceID"]);
        Tell("one by its path in quotes", () => new ManagementObject("Win32_LogicalDisk.DeviceID=\"C:\"").Path.RelativePath);
        Tell("a class by its name", () => new ManagementClass("Win32_LogicalDisk").GetInstances().Count > 0);
        Tell("a class of none", () => new ManagementClass("Win32_Nothing").GetInstances().Count);
        Tell("a moment written", () => System.Text.RegularExpressions.Regex.IsMatch($"{First("SELECT LastBootUpTime FROM Win32_OperatingSystem")["LastBootUpTime"]}", @"^\d{14}\.\d{6}[+-]\d{3}$"));
        Holds("how much memory there is", "SELECT TotalVisibleMemorySize, FreePhysicalMemory FROM Win32_OperatingSystem", one => (ulong)one["TotalVisibleMemorySize"] > 1_000_000 && (ulong)one["FreePhysicalMemory"] <= (ulong)one["TotalVisibleMemorySize"]);
        Holds("the memory in bytes", "SELECT TotalPhysicalMemory FROM Win32_ComputerSystem", one => (ulong)one["TotalPhysicalMemory"] > 1_000_000_000);
        Holds("a processor's name and its load", "SELECT * FROM Win32_Processor", one => ((string)one["Name"]).Length > 0 && one["LoadPercentage"] is null or ushort and <= 100 && (uint)one["NumberOfLogicalProcessors"] > 0);
        Holds("a drive's room", "SELECT * FROM Win32_LogicalDisk WHERE DeviceID='C:'", one => (ulong)one["Size"] > 0 && (ulong)one["FreeSpace"] <= (ulong)one["Size"] && ((string)one["FileSystem"]).Length > 0);
        Holds("this program among all", $"SELECT * FROM Win32_Process WHERE ProcessId={Environment.ProcessId}", one => ((string)one["Name"]).Length > 0 && (uint)one["ParentProcessId"] > 0 && (ulong)one["WorkingSetSize"] > 0 && File.Exists((string)one["ExecutablePath"]));
        Holds("a connection's addresses", "SELECT * FROM Win32_NetworkAdapterConfiguration WHERE IPEnabled=TRUE", one => ((string[])one["IPAddress"]).Length == ((string[])one["IPSubnet"]).Length);
        Holds("when it began", "SELECT * FROM Win32_OperatingSystem", one => ManagementDateTimeConverter.ToDateTime((string)one["LastBootUpTime"]) < DateTime.Now);
        Holds("all processors together", "SELECT * FROM Win32_PerfFormattedData_PerfOS_Processor WHERE Name='_Total'", one => (ulong)one["PercentProcessorTime"] <= 100 && (ulong)one["PercentIdleTime"] <= 100);
        Holds("the machine's name", "SELECT * FROM Win32_ComputerSystem", one => (string)one["Name"] == Environment.MachineName);
        File.WriteAllLines(file, Told);
    }

    private static void Holds(string asked, string query, Func<ManagementObject, bool> holds) => Tell(asked, () => holds(First(query)));

    private static ManagementObject First(string query) => new ManagementObjectSearcher(query).Get().Cast<ManagementObject>().First();

    private static int Count(string query, string? scope = null) => (scope is null ? new ManagementObjectSearcher(query) : new ManagementObjectSearcher(scope, query)).Get().Count;

    private static void Tell(string asked, Func<object?> asks)
    {
        string told;
        try
        {
            told = $"{asks()}";
        }
        catch (ManagementException refused)
        {
            told = $"ManagementException {refused.ErrorCode}";
        }
        Told.Add($"{asked} = {told}");
    }
}
