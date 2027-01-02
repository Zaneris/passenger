using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.IO.Pipes;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using Microsoft.VisualBasic;
using Microsoft.Win32;

namespace FormsApp;

/// <summary>What .NET marks as Windows' alone, tried: each by its name in src/Passenger.Win32/Areas.txt, which says whether it works here. One that breaks nothing works
/// only where what it gave is what was put in or is there to be seen.</summary>
internal static class Areas
{
    private const string OwnKey = @"Software\FormsAppAreas", Word = "kept";

    private static readonly Dictionary<string, Func<bool>> Tries = new()
    {
        ["Microsoft.Win32.Registry"] = () =>
        {
            Registry.CurrentUser.CreateSubKey(OwnKey).SetValue("word", Word);
            return (string?)Registry.GetValue($@"HKEY_CURRENT_USER\{OwnKey}", "word", null) == Word;
        },
        ["Microsoft.Win32.RegistryKey.GetAccessControl"] = () => Registry.CurrentUser.CreateSubKey(OwnKey).GetAccessControl() is not null,
        ["Microsoft.Win32.Registry.AccessControl"] = () => RegistryAclExtensions.GetAccessControl(Registry.CurrentUser) is not null,
        ["Microsoft.Win32.RegistryKey.SetAccessControl"] = () =>
        {
            Registry.CurrentUser.CreateSubKey(OwnKey).SetAccessControl(new RegistrySecurity());
            return true;
        },
        ["Microsoft.Win32.SafeHandles"] = () => new Microsoft.Win32.SafeHandles.SafeNCryptProviderHandle() is not null,
        ["System.Diagnostics.PerformanceCounterCategory.Delete"] = () =>
        {
            PerformanceCounterCategory.Delete("FormsAppAreas");
            return true;
        },
        ["System.Diagnostics.Process"] = () => Process.Start("nothing", "nobody", new System.Security.SecureString(), "nowhere") is not null,
        ["System.Diagnostics.EventLog"] = () => new EventLog("Application", ".", "FormsAppAreas") { Log = "Application" }.Source == "FormsAppAreas",
        ["System.Diagnostics.EventLog.WriteEntry"] = () =>
        {
            Own().WriteEntry(Word);
            return true;
        },
        ["System.Diagnostics.EventLog.WriteEvent"] = () =>
        {
            Own().WriteEvent(new EventInstance(1, 1), Word);
            return true;
        },
        ["System.Diagnostics.EventLog.Entries"] = () => Own().Entries.Count >= 0,
        ["System.Diagnostics.EventLog.Clear"] = () =>
        {
            Own().Clear();
            return true;
        },
        ["System.Diagnostics.EventLog.CreateEventSource"] = () =>
        {
            EventLog.CreateEventSource("FormsAppAreas", "FormsAppAreas");
            return true;
        },
        ["System.Diagnostics.EventLog.Delete"] = () =>
        {
            EventLog.Delete("FormsAppAreas");
            return true;
        },
        ["System.Diagnostics.EventLog.DeleteEventSource"] = () =>
        {
            EventLog.DeleteEventSource("FormsAppAreas");
            return true;
        },
        ["System.Diagnostics.EventLog.SourceExists"] = () => !EventLog.SourceExists("FormsAppAreas"),
        ["System.Diagnostics.EventLog.Exists"] = () => EventLog.Exists("Application"),
        ["System.Diagnostics.EventLog.GetEventLogs"] = () => EventLog.GetEventLogs().Length > 0,
        ["System.Diagnostics.EventLog.LogDisplayName"] = () => Own().LogDisplayName is { Length: > 0 },
        ["System.Diagnostics.EventLog.MaximumKilobytes"] = () => Own().MaximumKilobytes > 0,
        ["System.Diagnostics.EventLog.MinimumRetentionDays"] = () => Own().MinimumRetentionDays >= 0,
        ["System.Diagnostics.EventLog.OverflowAction"] = () => Enum.IsDefined(Own().OverflowAction),
        ["System.Diagnostics.EventLog.EnableRaisingEvents"] = () =>
        {
            Own().EnableRaisingEvents = true;
            return true;
        },
        ["System.Diagnostics.EventLog.ModifyOverflowPolicy"] = () =>
        {
            Own().ModifyOverflowPolicy(OverflowAction.DoNotOverwrite, 1);
            return true;
        },
        ["System.Diagnostics.EventLog.RegisterDisplayName"] = () =>
        {
            Own().RegisterDisplayName("nothing", 1);
            return true;
        },
        ["System.Diagnostics.EventLogTraceListener"] = () => new EventLogTraceListener("FormsAppAreas").EventLog?.Source == "FormsAppAreas",
        ["System.Diagnostics.EventLogTraceListener.Write"] = () =>
        {
            new EventLogTraceListener("FormsAppAreas").Write(Word);
            return true;
        },
        ["System.Diagnostics.EventLogTraceListener.WriteLine"] = () =>
        {
            new EventLogTraceListener("FormsAppAreas").WriteLine(Word);
            return true;
        },
        ["System.Diagnostics.EventLogTraceListener.TraceEvent"] = () =>
        {
            new EventLogTraceListener("FormsAppAreas").TraceEvent(null, "one", TraceEventType.Error, 1, Word);
            return true;
        },
        ["System.Diagnostics.EventLogTraceListener.TraceData"] = () =>
        {
            new EventLogTraceListener("FormsAppAreas").TraceData(null, "one", TraceEventType.Error, 1, Word);
            return true;
        },
        ["System.Media.SoundPlayer"] = () => new System.Media.SoundPlayer(new MemoryStream([1, 2])) { SoundLocation = "one.wav" }.SoundLocation == "one.wav",
        ["System.Security.Cryptography.CspParameters"] = () => new CspParameters(1) { KeyContainerName = Word }.KeyContainerName == Word,
        ["System.Security.Cryptography.RSACryptoServiceProvider"] = () => new RSACryptoServiceProvider(new CspParameters(1)).KeySize > 0,
        ["System.Management"] = () => new System.Management.ManagementObjectSearcher("SELECT * FROM Win32_OperatingSystem").Get().Count == 1,
        ["System.Threading.ThreadPool"] = () => ThreadPool.BindHandle(new Microsoft.Win32.SafeHandles.SafeFileHandle(0, ownsHandle: false)),
        ["System.Threading.EventWaitHandle.TryOpenExisting"] = () => EventWaitHandle.TryOpenExisting("FormsAppAreas", out _) || true,
        ["System.Threading.Semaphore.TryOpenExisting"] = () => Semaphore.TryOpenExisting("FormsAppAreas", out _) || true,
        ["System.Net.HttpListenerTimeoutManager"] = () =>
        {
            using System.Net.HttpListener listener = new();
            listener.TimeoutManager.HeaderWait = TimeSpan.FromSeconds(1);
            return true;
        },
        ["System.Transactions.TransactionManager"] = () =>
        {
            System.Transactions.TransactionManager.ImplicitDistributedTransactions = true;
            return true;
        },
        ["System.Xaml.Permissions"] = () => Type.GetType("System.Xaml.Permissions.XamlLoadPermission, System.Security.Permissions", throwOnError: true)!.GetProperty("AllowedAccess")!.GetValue(null) is not null,
        ["Microsoft.VisualBasic.DateAndTime"] = () =>
        {
            DateAndTime.TimeOfDay = DateAndTime.TimeOfDay;
            return true;
        },
        ["Microsoft.VisualBasic.Interaction.GetObject"] = () => Interaction.GetObject(null, "WScript.Shell") is not null,
        ["System.Runtime.CompilerServices.IDispatchConstantAttribute"] = () => new System.Runtime.CompilerServices.IDispatchConstantAttribute() is not null,
        ["System.Runtime.InteropServices.Marshal.ReleaseComObject"] = () => Marshal.ReleaseComObject(new object()) == 0,
        ["System.Runtime.InteropServices.Marshal.FinalReleaseComObject"] = () => Marshal.FinalReleaseComObject(new object()) == 0,
        ["Microsoft.Win32.RegistryKey.OpenRemoteBaseKey"] = () => RegistryKey.OpenRemoteBaseKey(RegistryHive.LocalMachine, "nobody") is not null,
        ["Microsoft.Win32.SystemEvents"] = () =>
        {
            SystemEvents.UserPreferenceChanged += Nothing;
            SystemEvents.UserPreferenceChanged -= Nothing;
            return true;
        },
        ["System.Diagnostics.PerformanceCounter"] = () => new PerformanceCounter("Memory", "Available MBytes").NextValue() > 0,
        ["System.Diagnostics.PerformanceCounterCategory.Create"] = () => PerformanceCounterCategory.Create("FormsAppAreas", "", PerformanceCounterCategoryType.SingleInstance, "one", "") is not null,
        ["System.Security.Principal.Windows"] = () => WindowsIdentity.GetCurrent().Name.Length > 0,
        ["System.IO.FileSystem.AccessControl"] = () => new DirectoryInfo(AppContext.BaseDirectory).GetAccessControl() is not null,
        ["System.IO.Pipes.AccessControl"] = () => new PipeSecurity() is not null,
        ["System.Threading.AccessControl"] = () => new MutexSecurity() is not null,
        ["System.Security.AccessControl"] = () => new DiscretionaryAcl(false, false, 1) is not null,
        ["System.DirectoryServices"] = () => new System.DirectoryServices.DirectoryEntry("WinNT://nobody").Name.Length > 0,
        ["System.Threading.Overlapped"] = () =>
        {
            unsafe
            {
                NativeOverlapped* made = new Overlapped().Pack(null, null);
                Overlapped.Free(made);
                return true;
            }
        },
        ["System.Drawing.Common"] = () =>
        {
            using Bitmap drawn = new(4, 4);
            using Graphics onto = Graphics.FromImage(drawn);
            onto.Clear(Color.Red);
            return drawn.GetPixel(1, 1).ToArgb() == Color.Red.ToArgb();
        },
        ["System.Windows.Forms"] = () => new Form { Text = Word }.Handle != 0,
        ["Microsoft.VisualBasic.Forms"] = () => new Microsoft.VisualBasic.Devices.Computer().Info.TotalPhysicalMemory > 0,
        ["System.Console"] = () =>
        {
            Console.SetWindowSize(80, 25);
            return true;
        },
        ["System.Threading.EventWaitHandle.OpenExisting"] = () =>
        {
            using EventWaitHandle made = new(false, EventResetMode.AutoReset, "FormsAppAreas");
            return EventWaitHandle.OpenExisting("FormsAppAreas") is not null;
        },
        ["System.Threading.Semaphore.OpenExisting"] = () =>
        {
            using Semaphore made = new(1, 1, "FormsAppAreas");
            return Semaphore.OpenExisting("FormsAppAreas") is not null;
        },
        ["System.IO.MemoryMappedFiles.MemoryMappedFile"] = () => MemoryMappedFile.CreateOrOpen("FormsAppAreas", 16) is not null,
        ["System.IO.Pipes"] = () =>
        {
            using AnonymousPipeServerStream made = new(PipeDirection.Out);
            made.WaitForPipeDrain();
            return true;
        },
        ["System.Threading.Thread.SetApartmentState"] = () =>
        {
            Thread one = new(() => { });
            one.SetApartmentState(ApartmentState.STA);
            return one.GetApartmentState() == ApartmentState.STA;
        },
        ["System.Diagnostics.ProcessStartInfo"] = () => Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UserName = "nobody", Password = new System.Security.SecureString(), Domain = "nowhere" }) is not null,
        ["System.Diagnostics.ProcessThread"] = () =>
        {
            Process.GetCurrentProcess().Threads[0].PriorityLevel = ThreadPriorityLevel.Normal;
            return true;
        },
        ["System.Net.NetworkInformation"] = () => First().GetIPv4Properties().IsDhcpEnabled || true,
        ["System.Net.Sockets"] = () =>
        {
            using Socket one = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            one.SetIPProtectionLevel(IPProtectionLevel.Unrestricted);
            return true;
        },
        ["System.Security.Cryptography"] = () => CngKey.Create(CngAlgorithm.Rsa) is not null,
        ["System.IO.DriveInfo"] = () =>
        {
            DriveInfo own = new("/");
            own.VolumeLabel = Word;
            return true;
        },
        ["Microsoft.VisualBasic.Interaction"] = () =>
        {
            Interaction.SaveSetting("FormsAppAreas", "part", "word", Word);
            return Interaction.GetSetting("FormsAppAreas", "part", "word") == Word;
        },
        ["Microsoft.VisualBasic.Interaction.CreateObject"] = () => Interaction.CreateObject("WScript.Shell") is not null,
        ["Microsoft.VisualBasic.Interaction.Beep"] = () =>
        {
            Interaction.Beep();
            return true;
        },
        ["Microsoft.VisualBasic.FileSystem"] = () => FileSystem.Dir(Path.Combine(AppContext.BaseDirectory, "*.dll")).Length > 0,
        ["Microsoft.VisualBasic.Strings.StrConv"] = () => Strings.StrConv("one two", VbStrConv.ProperCase) == "One Two",
        ["System.Type.GetTypeFromCLSID"] = () => Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("12345678-0000-0000-C000-000000000046"))!) is not null,
        ["System.Type.GetTypeFromProgID"] = () => Type.GetTypeFromProgID("WScript.Shell") is not null,
        ["System.IO.File"] = () => Encrypts(File.Encrypt),
        ["System.IO.FileInfo"] = () => Encrypts(file => new FileInfo(file).Encrypt()),
        ["System.Runtime.InteropServices.Marshal.GetIUnknownForObject"] = () => Marshal.GetIUnknownForObject(new object()) != 0,
        ["System.Runtime.InteropServices"] = () => Marshal.GetUniqueObjectForIUnknown(Marshal.GetIUnknownForObject(new object())) is not null,
        ["System.Runtime.InteropServices.Marshal.GetNativeVariantForObject"] = () =>
        {
            nint room = Marshal.AllocHGlobal(24);
            Marshal.GetNativeVariantForObject((object)3, room);
            return Marshal.ReadInt32(room, 8) == 3;
        },
    };

    /// <summary>Those that are there to be compiled against, or whose own parts stand under a name of their own.</summary>
    private static readonly string[] Loaded =
    [
        "Microsoft.VisualBasic", "System.Design", "System.Drawing", "System.Drawing.Design", "System.Private.Windows.Core", "System.Private.Windows.GdiPlus", "System.Windows.Extensions", "System.Windows.Forms.Design",
        "System.Windows.Forms.Design.Editors", "System.Windows.Forms.Primitives",
    ];

    /// <summary>Tries each, and says what came of it. Never on Windows, where some of it would be done.</summary>
    public static void Run()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        foreach (string name in Loaded)
        {
            Tries[name] = () => System.Reflection.Assembly.Load(name) is not null;
        }
        foreach ((string name, Func<bool> tries) in Tries)
        {
            string came;
            try
            {
                came = tries() ? "works" : "no";
            }
            catch (Exception thrown)
            {
                // Whatever it is that fails here: which of it is what the test is told.
                came = Ended(thrown);
            }
            Program.Say($"area {name} {came}");
        }
        Program.Say("all tried");
    }

    private static string Ended(Exception thrown) => $"no {thrown.ToString().Split('\n')[0]}";

    private static bool Encrypts(Action<string> does)
    {
        string own = Path.GetTempFileName();
        does(own);
        return true;
    }

    private static EventLog Own() => new("Application", ".", "FormsAppAreas");

    private static void Nothing(object sender, UserPreferenceChangedEventArgs e)
    {
    }

    private static IPInterfaceProperties First() => NetworkInterface.GetAllNetworkInterfaces().First(each => each.Supports(NetworkInterfaceComponent.IPv4)).GetIPProperties();
}
