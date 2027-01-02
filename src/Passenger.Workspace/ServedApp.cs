using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace Passenger.Workspace;

/// <summary>An ASP.NET app on .NET Framework as a start serves it: its name and folder, how it is served, and the ports it has
/// this time, its settings' own, else ones Passenger keeps for its folder.</summary>
public sealed record ServedApp(string Name, string Folder, WebServing Serving, int Port, int? SecurePort)
{
    /// <summary>The address it answers at, below which its pages lie.</summary>
    public Uri Address => WebServing.Address(Serving.Secure && SecurePort is not null, Serving.Secure && SecurePort is { } secure ? secure : Port, Serving.Path);

    /// <summary>The page a start opens: its settings' own, below its address or whole.</summary>
    public Uri Page => Uri.TryCreate(Serving.Page, UriKind.Absolute, out Uri? whole) && whole.Scheme is "http" or "https" ? whole : new Uri(Address, Serving.Page.TrimStart('/', '~'));

    /// <summary>The first port of those kept for apps whose settings name none, and how many there are.</summary>
    private const int FirstOwnPort = 20000, OwnPorts = 10000;

    /// <summary>An app served as its settings say, on the port kept for its folder where they name none.</summary>
    public static ServedApp Of(string name, string folder, WebServing serving) => new(name, folder, serving, serving.Port ?? OwnPort(folder), serving.SecurePort);

    /// <summary>The port a folder's app is served on where nothing names one: the same at each start, so its address, cookies and
    /// bookmarks hold.</summary>
    private static int OwnPort(string folder) => FirstOwnPort + (int)(BitConverter.ToUInt32(SHA256.HashData(Encoding.UTF8.GetBytes(folder))) % OwnPorts);
}

/// <summary>The configuration IIS Express is given for one app, made from the template its own setup carries.</summary>
public static class IisExpressConfiguration
{
    private const string Integrated = "Clr4IntegratedAppPool", ClassicPool = "Clr4ClassicAppPool";

    /// <summary>A template with the app as its one site: its address on this machine alone, its pipeline and sign-ins as its
    /// settings say, its logs below <paramref name="home"/>; one served below a path has <paramref name="root"/>, an empty
    /// folder, above it.</summary>
    public static string Of(string template, ServedApp app, string home, string root)
    {
        XDocument configuration = XDocument.Parse(template, LoadOptions.PreserveWhitespace);
        XElement host = configuration.Root!.Element("system.applicationHost")!;
        XElement sites = host.Element("sites")!;
        sites.Elements("site").Remove();
        foreach (XAttribute directory in sites.Descendants().Attributes("directory"))
        {
            directory.Value = Path.Combine(home, "logs");
        }
        string pool = app.Serving.Classic ? ClassicPool : Integrated;
        XElement Application(string path, string folder) =>
            new("application", new XAttribute("path", path), new XAttribute("applicationPool", pool),
                new XElement("virtualDirectory", new XAttribute("path", "/"), new XAttribute("physicalPath", folder)));
        List<XElement> applications = app.Serving.Path == "/" ? [Application("/", app.Folder)] : [Application("/", root), Application(app.Serving.Path, app.Folder)];
        XElement Binding(string protocol, int port) =>
            new("binding", new XAttribute("protocol", protocol), new XAttribute("bindingInformation", string.Create(CultureInfo.InvariantCulture, $"*:{port}:localhost")));
        List<XElement> bindings = [Binding("http", app.Port)];
        if (app.SecurePort is { } secure)
        {
            bindings.Add(Binding("https", secure));
        }
        sites.AddFirst(new XElement("site", new XAttribute("name", app.Name), new XAttribute("id", "1"), new XAttribute("serverAutoStart", "true"), applications, new XElement("bindings", bindings)));
        List<XElement> signIns = [];
        if (app.Serving.Anonymous is { } anonymous)
        {
            signIns.Add(new XElement("anonymousAuthentication", new XAttribute("enabled", anonymous ? "true" : "false")));
        }
        if (app.Serving.WindowsAccounts is { } windows)
        {
            signIns.Add(new XElement("windowsAuthentication", new XAttribute("enabled", windows ? "true" : "false")));
        }
        if (signIns.Count > 0)
        {
            configuration.Root.Add(new XElement("location", new XAttribute("path", app.Name),
                new XElement("system.webServer", new XElement("security", new XElement("authentication", signIns)))));
        }
        return configuration.Declaration + configuration.ToString(SaveOptions.DisableFormatting);
    }
}
