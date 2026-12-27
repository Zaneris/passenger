using System.Globalization;
using System.Net;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Run;

/// <summary>IIS Express, or Passenger's own host where it isn't installed, which serves an ASP.NET app on .NET Framework for Run and Debug: found where its setup puts it, and
/// given a configuration of Passenger's own, made from the one it carries as a template, in Passenger's cache, so neither the
/// person's applicationhost.config nor anything under their Documents is read or written.</summary>
public static class IisExpress
{
    private const string ProgramFile = "iisexpress.exe";

    /// <summary>Whether every app is served as where IIS Express isn't installed, for a test of Passenger's own host.</summary>
    public static bool PassedOver { get; set; }

    /// <summary>The program of the bits asked for, else of the other where one alone is there; null where none is.</summary>
    public static (string Program, int Bits)? Found(int? bits)
    {
        if (!OperatingSystem.IsWindows() || PassedOver)
        {
            return null;
        }
        (string Program, int Bits)[] there = [.. ((string Program, int Bits)[])[
            (InstalledIn(Environment.SpecialFolder.ProgramFiles), 64), (InstalledIn(Environment.SpecialFolder.ProgramFilesX86), 32)]];
        return there.Where(each => File.Exists(each.Program)).OrderBy(each => each.Bits == (bits ?? 64) ? 0 : 1).Select(each => ((string, int)?)each).FirstOrDefault();
    }

    private static string InstalledIn(Environment.SpecialFolder folder) => Path.Combine(Environment.GetFolderPath(folder), "IIS Express", ProgramFile);

    /// <summary>The plan of an app's configuration: IIS Express with a configuration of the app's own that the start writes
    /// (<see cref="Ready"/>), or Passenger's own host, which says what it goes without; and the page the browser opens.</summary>
    internal static LaunchPlan Plan(RunConfiguration configuration, ServedApp app, string stateFolder, Func<string, string> expand, IReadOnlyDictionary<string, string> environment, bool unseen)
    {
        Uri page = app.Page;
        List<Words> notes = [];
        List<string> arguments;
        (string program, int bits) = Found(app.Serving.Bits) ?? (string.Empty, 0);
        if (bits == 0)
        {
            app = app with { SecurePort = null };
            program = Own(app.Serving.Bits);
            arguments = ["serve", app.Folder, app.Serving.Path, Numbered(app.Port)];
            notes.Add(LaunchWords.ServedWithoutIisExpress(configuration.Name));
        }
        else
        {
            arguments = [.. Arguments(ConfigurationIn(HomeOf(app, stateFolder)), app.Name)];
            if (app.SecurePort is { } secure && PortCertificates.BoundTo(secure) == false)
            {
                // Its setup gives ports 44300 to 44399 a certificate, and not on every machine.
                bool itsOwn = app.Serving.Secure;
                app = app with { Serving = app.Serving with { Secure = false } };
                notes.Add(itsOwn ? LaunchWords.HttpsUncertifiedOpensHttp(port: Numbered(secure), address: app.Address.AbsoluteUri) : LaunchWords.HttpsUncertified(Numbered(secure)));
            }
        }
        int leading = arguments.Count;
        // They are IIS Express's own, of which Passenger's host knows none.
        arguments.AddRange(bits == 0 ? [] : CommandLine.Split(expand(configuration.Arguments)));
        // The page its settings give moves with the address it is served at; one the person named stands.
        page = configuration.BrowserUrl.Length > 0 && BrowserLaunch.Address(expand(configuration.BrowserUrl)) is { } own && own != page ? own : app.Page;
        if (bits != 0 && app.Serving.Bits is { } asked && asked != bits)
        {
            notes.Add(LaunchWords.IisExpressOfOtherBits(name: configuration.Name, asked: Numbered(asked), bits: Numbered(bits)));
        }
        return new LaunchPlan
        {
            Name = configuration.Name,
            Program = program,
            Arguments = arguments,
            Leading = leading,
            WorkingDirectory = app.Folder,
            Environment = environment,
            Project = app.Folder,
            Console = configuration.Console,
            BrowserUrl = configuration.LaunchBrowser ? page.AbsoluteUri : null,
            Page = page,
            Served = app,
            Notes = notes,
            Unseen = unseen,
        };
    }

    /// <summary>Passenger's own host, of the bits asked for (src/Passenger.NetFramework).</summary>
    private static string Own(int? bits) => bits == 32 ? Path.Combine(NetFrameworkBuilds.Folder, "x86", "Passenger.NetFramework.X86.exe") : Path.Combine(NetFrameworkBuilds.Folder, "Passenger.NetFramework.exe");

    private static string Numbered(int number) => number.ToString(CultureInfo.InvariantCulture);

    /// <summary>Has a plan's app ready to be served: its configuration written, its ports free; else why not, by the port and
    /// what holds it.</summary>
    public static Words? Ready(LaunchPlan plan)
    {
        if (plan.Served is not { } app || !OperatingSystem.IsWindows())
        {
            return null;
        }
        foreach ((bool secure, int port) in ((bool, int)[])[(false, app.Port), .. app.SecurePort is { } own ? [(true, own)] : ((bool, int)[])[]])
        {
            // Windows' HTTP service listens beside a program that has the port on one address alone, and is never asked there.
            if (PortHolders.Of(port) is { } holder and not PortHolders.HttpService)
            {
                return LaunchWords.CannotRun(plan.Name, LaunchWords.PortTakenBy(port: Numbered(port), program: Named(holder), id: Numbered(holder)));
            }
            if (AnotherSites(secure, port, app.Serving.Path))
            {
                return LaunchWords.CannotRun(plan.Name, LaunchWords.PortTakenBySite(Numbered(port)));
            }
        }
        if (plan.Arguments[0].StartsWith(ConfigurationSwitch, StringComparison.Ordinal))
        {
            Write(app, plan.Program, Path.GetDirectoryName(plan.Arguments[0][ConfigurationSwitch.Length..])!);
        }
        return null;
    }

    /// <summary>A process's program by its file's name, or by what Windows lists it as where it won't say its file.</summary>
    [SupportedOSPlatform("windows")]
    private static string Named(int id)
    {
        try
        {
            return Kernel32.ExecutableOf(id) is { } program ? Path.GetFileName(program) : System.Diagnostics.Process.GetProcessById(id).ProcessName;
        }
        catch (ArgumentException)
        {
            return string.Empty;
        }
    }

    private const string ConfigurationSwitch = "/config:";

    /// <summary>What starts the program on an app: its configuration's file and the site in it, with no icon of its own beside
    /// the clock.</summary>
    public static IReadOnlyList<string> Arguments(string configuration, string site) => [ConfigurationSwitch + configuration, $"/site:{site}", "/systray:false"];

    /// <summary>The folder an app's configuration and logs lie in, one for each app's folder.</summary>
    public static string HomeOf(ServedApp app, string stateFolder) =>
        State.StateStore.CacheIn(stateFolder, "iis-express", Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(app.Folder)))[..16]);

    /// <summary>The configuration's file in an app's folder of them.</summary>
    public static string ConfigurationIn(string home) => Path.Combine(home, "applicationhost.config");

    /// <summary>Writes an app's configuration, from the template <paramref name="program"/> carries, for this start.</summary>
    public static void Write(ServedApp app, string program, string home)
    {
        string template = File.ReadAllText(Path.Combine(Path.GetDirectoryName(program)!, "config", "templates", "PersonalWebServer", "applicationhost.config"));
        string root = Directory.CreateDirectory(Path.Combine(home, "root")).FullName;
        AtomicFile.Write(ConfigurationIn(home), Encoding.UTF8.GetBytes(IisExpressConfiguration.Of(template, app, home, root)));
    }

    /// <summary>Whether an address on this machine is another site's already, for which Windows' HTTP service answers (another IIS
    /// Express's, IIS's). Asked by taking it for a moment.</summary>
    [SupportedOSPlatform("windows")]
    private static bool AnotherSites(bool secure, int port, string path)
    {
        const int alreadyExists = 183, sharingViolation = 32;
        using HttpListener asked = new();
        asked.Prefixes.Add(WebServing.Address(secure, port, path).AbsoluteUri);
        try
        {
            asked.Start();
            return false;
        }
        catch (HttpListenerException refused)
        {
            return refused.ErrorCode is alreadyExists or sharingViolation;
        }
    }
}
