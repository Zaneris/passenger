using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>The keys Windows has of itself, as far as what they tell is true here: of this machine and of its .NET, and a link's colors. No number is made up for one
/// that isn't known; what else a program asks of the machine's keys isn't there, and the log says so once.</summary>
internal static class RegistryGiven
{
    public const string OfMachine = "HKEY_LOCAL_MACHINE";

    private const string Processor = $@"{OfMachine}\HARDWARE\DESCRIPTION\System\CentralProcessor", System = $@"{OfMachine}\SOFTWARE\Microsoft\Windows NT\CurrentVersion",
        Zone = $@"{OfMachine}\SYSTEM\CurrentControlSet\Control\TimeZoneInformation", Runtimes = $@"{OfMachine}\SOFTWARE\dotnet\Setup\InstalledVersions";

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
        KeyAt($@"{System}\Perflib\009");
        if (Machine.ProcessorName() is { } processor)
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
}
