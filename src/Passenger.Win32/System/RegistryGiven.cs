using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>The keys Windows has of itself, as far as what they tell is true here: of this machine and of its .NET, and a link's colors. No number is made up for one
/// that isn't known; what else a program asks of the machine's keys isn't there, and the log says so once.</summary>
internal static class RegistryGiven
{
    public const string Machine = "HKEY_LOCAL_MACHINE";

    private const string Processor = $@"{Machine}\HARDWARE\DESCRIPTION\System\CentralProcessor", System = $@"{Machine}\SOFTWARE\Microsoft\Windows NT\CurrentVersion",
        Zone = $@"{Machine}\SYSTEM\CurrentControlSet\Control\TimeZoneInformation", Runtimes = $@"{Machine}\SOFTWARE\dotnet\Setup\InstalledVersions";

    private static readonly Lazy<RegistryNode> Known = new(Made);

    /// <summary>A key by its whole path; null for one that isn't known.</summary>
    public static RegistryNode? Find(string root, ReadOnlySpan<string> path) => Known.Value.Below.GetValueOrDefault(root)?.Find(path);

    private static RegistryNode Made()
    {
        RegistryNode all = new(string.Empty);
        // As Windows has them from its installation.
        const string Links = $@"{RegistryFiles.Top}\Software\Microsoft\Internet Explorer\Settings";
        Put(Links, RegistryValue.Of("Anchor Color", "0,0,255"));
        Put(Links, RegistryValue.Of("Anchor Color Visited", "128,0,128"));
        KeyAt($@"{RegistryFiles.Top}\{string.Join('\\', RegistryCalls.Run)}");
        Put(System, RegistryValue.Of("ProductName", RuntimeInformation.OSDescription));
        if (ProcessorName() is { } processor)
        {
            for (int i = 0; i < Environment.ProcessorCount; i++)
            {
                Put($@"{Processor}\{i}", RegistryValue.Of("ProcessorNameString", processor));
            }
        }
        if (TimeZoneInfo.TryConvertIanaIdToWindowsId(TimeZoneInfo.Local.Id, out string? zone))
        {
            Put(Zone, RegistryValue.Of("TimeZoneKeyName", zone));
        }
        string architecture = RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant(), runtime = Environment.Version.ToString();
        Put($@"{Runtimes}\{architecture}\sharedhost", RegistryValue.Of("Version", runtime));
        Put($@"{Runtimes}\{architecture}\sharedfx\Microsoft.NETCore.App", RegistryValue.Of(runtime, 1));
        return all;

        void Put(string path, RegistryValue value) => KeyAt(path).Put(value);

        RegistryNode KeyAt(string path)
        {
            RegistryNode at = all;
            foreach (string name in path.Split('\\'))
            {
                if (!at.Below.TryGetValue(name, out RegistryNode? next))
                {
                    at.Below[name] = next = new RegistryNode(name);
                }
                at = next;
            }
            return at;
        }
    }

    /// <summary>What the processor's maker calls it, as the system knows it; null where it doesn't.</summary>
    private static unsafe string? ProcessorName()
    {
        if (OperatingSystem.IsMacOS())
        {
            byte* into = stackalloc byte[256];
            nint length = 256;
            return SystemAsks("machdep.cpu.brand_string", into, &length, 0, 0) == 0 ? Marshal.PtrToStringUTF8((nint)into) : null;
        }
        const string Told = "/proc/cpuinfo", Mark = "model name";
        return File.Exists(Told) && File.ReadLines(Told).FirstOrDefault(line => line.StartsWith(Mark, StringComparison.Ordinal))?.Split(':', 2) is [_, var name] ? name.Trim() : null;
    }

    [DllImport("libSystem.dylib", EntryPoint = "sysctlbyname")]
    private static extern unsafe int SystemAsks([MarshalAs(UnmanagedType.LPUTF8Str)] string name, void* into, nint* length, nint given, nint givenLength);
}
