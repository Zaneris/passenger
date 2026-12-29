using System.Net;
using System.Net.Sockets;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.Run;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>An ASP.NET app on .NET Framework and a web site of no project file, run and debugged as they are on Windows, with
/// no Visual Studio.</summary>
[AboutMacOS("greys an ASP.NET app off Windows, as on macOS")]
public sealed class WebApplicationTests
{
    /// <summary>A solution of a web application project and a site beside it, each at the port its own settings name.</summary>
    [AvaloniaFact]
    public void On_windows_a_web_application_and_a_web_site_run_and_are_debugged_at_the_address_their_settings_name()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), ".NET Framework runs only on Windows");
        Assert.SkipWhen(IisExpress.Found(null) is null, "IIS Express is not installed");
        (int shop, int site) = (WebAddress.FreeLoopbackPort(), WebAddress.FreeLoopbackPort());
        string folder = Solution(shop, site);
        MainWindow window = Ui.OpenFolder(Path.Combine(folder, "Web.sln"), languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Configurations.Count(c => c.Name is "Shop" or "Site") == 2, "a configuration for the project and one for the site");
            Flow.Step("the project is built and served at its address, where the browser opens, and what is asked shows in the console", () =>
            {
                Assert.True(window.SelectConfiguration("Shop"));
                Listens(window, () => window.RunAsync(), "Run of the web application");
                Assert.Equal("the shop started, 64", Asked(shop, "Default.aspx"));
                Assert.Equal(shop, window.Browsed[^1].Port);
                Ui.WaitFor(() => Console(window).Contains("Default.aspx", StringComparison.Ordinal), () => $"the request to show in the console: {Console(window)}");
            });
            Flow.Step("Stop ends it, and its port is free again", () => Stop(window, shop));
            Flow.Step("an HTTPS port its settings name answers beside the other, or the console says that it doesn't", () =>
            {
                // IIS Express's setup gives these ports its certificate, which some machines have lost since.
                int secure = Enumerable.Range(44300, 100).First(PortIsFree);
                Settings(folder, $"<IISExpressSSLPort>{secure}</IISExpressSSLPort>");
                Listens(window, () => window.RunAsync(), "Run of the web application with HTTPS");
                Assert.Equal("the shop started, 64", Asked(shop, "Default.aspx"));
                Task<string> asked = Waiting.Apart(() => AskAsync(secure, "Default.aspx", secure: true));
                // It fails where HTTPS doesn't answer, which the console then says.
                UnawaitedWork.Dismiss(asked);
                Ui.WaitFor(() => asked.IsCompleted, "HTTPS to answer or not");
                Assert.Equal(!asked.IsCompletedSuccessfully, Console(window).Contains(LaunchWords.HttpsUnanswered($"{secure}").Shown, StringComparison.Ordinal));
                if (asked.IsCompletedSuccessfully)
                {
                    Assert.Equal("the shop started, 64", Ui.Await(asked, "the answer over HTTPS"));
                }
                Stop(window, shop);
            });
            Flow.Step("an app whose own address is an HTTPS one with no certificate opens over HTTP, and the console says so", () =>
            {
                int bare = WebAddress.FreeLoopbackPort();
                Settings(folder, $"<IISUrl>https://localhost:{bare}/</IISUrl><DevelopmentServerPort>{shop}</DevelopmentServerPort>");
                Listens(window, () => window.RunAsync(), "Run of an app at an HTTPS address");
                Assert.Equal($"http://localhost:{shop}/", window.Browsed[^1].AbsoluteUri);
                Assert.Contains(LaunchWords.HttpsUnansweredOpensHttp(port: $"{bare}", address: $"http://localhost:{shop}/").Shown, Console(window), StringComparison.Ordinal);
                Stop(window, shop);
                File.Delete(Path.Combine(folder, "Shop", "Shop.csproj.user"));
            });
            Flow.Step("a port another program holds is said by its number and that program", () =>
            {
                using TcpListener holder = new(IPAddress.Loopback, shop);
                holder.Start();
                Words? said = Ui.Await(window.RunAsync(), "the refusal of a port that is taken", TimeSpan.FromMinutes(2));
                string here = Path.GetFileName(Environment.ProcessPath!);
                Assert.Equal(LaunchWords.CannotRun("Shop", LaunchWords.PortTakenBy(port: $"{shop}", program: here, id: $"{Environment.ProcessId}")).English, said?.English);
            });
            Flow.Step("Debug stops where the app starts, before it answers what was asked first", () =>
            {
                Task<string> asked = Stops(window, "Shop", "Shop/Global.asax.cs", "Said = started", shop, "Default.aspx");
                Assert.False(asked.IsCompleted);
                Assert.Equal("\"the shop started\"", Local(window, "started"));
                Assert.Equal(DebuggerWords.RecorderNetFramework.English, window.Debugger.Session?.RecordsNothing?.English);
                Ui.Run(window, AppActions.Resume);
                Assert.Equal("the shop started, 64", Ui.Await(asked, "the app's answer once resumed"));
                Stop(window, shop);
            });
            Flow.Step("the site runs as it stands, its page compiled as it is asked for, and stops in its code", () =>
            {
                Task<string> asked = Stops(window, "Site", "Site/Default.aspx.cs", "Said = words", site, "");
                Assert.Equal("\"no project\"", Local(window, "words"));
                Ui.Run(window, AppActions.Resume);
                Assert.Equal("no project", Ui.Await(asked, "the site's answer once resumed"));
                Stop(window, site);
            });
            Flow.Step("the C# that stands in a page stops where it stands", () =>
            {
                TestFolders.Write(folder, "Site/Inline.aspx", "<%@ Page Language=\"C#\" %>\n<p>\n<% string kept = \"in the page\"; %>\n<%= kept.Length %>\n</p>\n");
                Task<string> asked = Stops(window, "Site", "Site/Inline.aspx", "kept.Length", site, "Inline.aspx");
                Assert.Equal("\"in the page\"", Local(window, "kept"));
                Ui.Run(window, AppActions.Resume);
                Assert.Contains("11", Ui.Await(asked, "the page's answer once resumed"), StringComparison.Ordinal);
                Stop(window, site);
            });
            Flow.Step("an app that asks for 32 bits runs and is debugged in them", () =>
            {
                InBits32(folder);
                Task<string> asked = Stops(window, "Shop", "Shop/Global.asax.cs", "Said = started", shop, "Default.aspx");
                Ui.Run(window, AppActions.Resume);
                Assert.Equal("the shop started, 32", Ui.Await(asked, "the 32-bit app's answer once resumed"));
                Stop(window, shop);
            });
            Flow.Step("a 32-bit IIS Express that runs already is listed for Attach to Process, and the app stops where it is asked for a page", () =>
            {
                Listens(window, () => window.RunAsync(), "Run of the 32-bit web application");
                Assert.Equal("the shop started, 32", Asked(shop, "Default.aspx"));
                int id = Assert.IsType<int>(window.Runner.ProcessId);
                DotnetProcess? listed = null;
                Ui.WaitFor(() => (listed = Ui.Await(window.AttachableAsync(), "the programs to attach to").FirstOrDefault(p => p.Id == id)) is not null, "IIS Express to be listed for Attach to Process");
                window.Debugger.Breakpoints.Toggle(Path.Combine(folder, "Shop", "Global.asax.cs"), Line(folder, "Shop/Global.asax.cs", "Last = page"));
                Assert.Null(Ui.Await(window.AttachAsync(listed!), "the debugger to attach to IIS Express", TimeSpan.FromMinutes(2))?.English);
                Task<string> asked = Waiting.Apart(() => AskAsync(shop, "Default.aspx"));
                Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused, () => $"the app to stop: {window.Debugger.Output()}", TimeSpan.FromMinutes(2));
                Assert.Equal("\"/Default.aspx\"", Local(window, "page"));
                Ui.Await(window.Debugger.DetachAsync(), "the debugger to let IIS Express go");
                Assert.Equal("the shop started, 32", Ui.Await(asked, "the app's answer once let go"));
                Stop(window, shop);
            });
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Where IIS Express isn't installed Passenger's own host serves the app, saying what it goes without, with what IIS
    /// does beside ASP.NET made up for: a folder's default page, files' kinds, folders never served.</summary>
    [AvaloniaFact]
    public void On_windows_without_iis_express_an_app_is_served_and_debugged_by_passengers_own_host()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), ".NET Framework runs only on Windows");
        (int shop, int site) = (WebAddress.FreeLoopbackPort(), WebAddress.FreeLoopbackPort());
        string folder = Solution(shop, site);
        IisExpress.PassedOver = true;
        MainWindow window = Ui.OpenFolder(Path.Combine(folder, "Web.sln"), languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Configurations.Count(c => c.Name is "Shop" or "Site") == 2, "a configuration for the project and one for the site");
            Flow.Step("the app is served at its address, its default page at the address by itself, and the console says what needs IIS Express", () =>
            {
                Assert.True(window.SelectConfiguration("Shop"));
                Listens(window, () => window.RunAsync(), "Run of the web application");
                Assert.Equal("the shop started, 64", Asked(shop, ""));
                Assert.Contains(LaunchWords.ServedWithoutIisExpress("Shop").Shown, Console(window), StringComparison.Ordinal);
                Ui.WaitFor(() => Console(window).Contains("GET / 200", StringComparison.Ordinal), () => $"the request to show in the console: {Console(window)}");
            });
            Flow.Step("a file is answered as its kind, and nothing of the app's own folders is", () =>
            {
                Assert.Equal("application/json", Ui.Await(HeadAsync(shop, "words.json"), "the kind of a JSON file").Type);
                Assert.Equal(HttpStatusCode.NotFound, Ui.Await(HeadAsync(shop, "bin/Shop.dll"), "the answer for the app's own library").Status);
            });
            Flow.Step("a path that can be no file's is refused, and the app goes on answering", () =>
            {
                foreach (string path in (string[])["/a%22b", "/a%7Cb", "/words.json%3A%3A$DATA"])
                {
                    Assert.Equal((path, 400), (path, Ui.Await(StatusAsync(shop, path), $"the answer for {path}")));
                }
                Assert.Equal(HttpStatusCode.OK, Ui.Await(HeadAsync(shop, "words.json"), "the app's answer after the refused ones").Status);
            });
            Flow.Step("the app's own folders answer nothing however Windows lets them be named", () =>
            {
                foreach (string path in (string[])["/bin./Shop.dll", "/bin%20/Shop.dll", "/bin%5CShop.dll", "/App_Data./kept.json", "/App_Data%2Fkept.json", "/App_Data%5Ckept.json", "/..%5CSite%5CWeb.config"])
                {
                    // Windows' HTTP service refuses one that climbs out itself.
                    Assert.True(Ui.Await(StatusAsync(shop, path), $"the answer for {path}") is 403 or 404, $"{path} was answered");
                }
            });
            Flow.Step("the app is taken up again once its Web.config changed", () =>
            {
                File.AppendAllText(Path.Combine(folder, "Shop", "Web.config"), "\n");
                Ui.WaitFor(() => Ui.Await(HeadAsync(shop, "words.json"), "the app's answer once changed").Status == HttpStatusCode.OK, "the app to answer again");
                Stop(window, shop);
            });
            Flow.Step("Debug stops where the app starts", () =>
            {
                Task<string> asked = Stops(window, "Shop", "Shop/Global.asax.cs", "Said = started", shop, "");
                Assert.Equal("\"the shop started\"", Local(window, "started"));
                Ui.Run(window, AppActions.Resume);
                Assert.Equal("the shop started, 64", Ui.Await(asked, "the app's answer once resumed"));
                Stop(window, shop);
            });
            Flow.Step("an app that asks for 32 bits has them", () =>
            {
                InBits32(folder);
                Listens(window, () => window.RunAsync(), "Run of the 32-bit web application");
                Assert.Equal("the shop started, 32", Asked(shop, ""));
                Stop(window, shop);
            });
        }
        finally
        {
            IisExpress.PassedOver = false;
            window.Close();
        }
    }

    /// <summary>What an app answers of a page without its text: the kind of file it says it is, and the status; the status of
    /// one it isn't there to answer for is none.</summary>
    private static async Task<(HttpStatusCode? Status, string? Type)> HeadAsync(int port, string page)
    {
        using HttpClient http = new();
        try
        {
            using HttpResponseMessage answer = await http.GetAsync($"http://localhost:{port}/{page}", TestContext.Current.CancellationToken);
            return (answer.StatusCode, answer.Content.Headers.ContentType?.MediaType);
        }
        catch (HttpRequestException)
        {
            return (null, null);
        }
    }

    /// <summary>The status an app answers a path with, asked as written, which a client's address would tidy first.</summary>
    private static async Task<int> StatusAsync(int port, string path)
    {
        using TcpClient client = new();
        await client.ConnectAsync("localhost", port, TestContext.Current.CancellationToken);
        await using NetworkStream stream = client.GetStream();
        await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes($"GET {path} HTTP/1.1\r\nHost: localhost:{port}\r\nConnection: close\r\n\r\n"), TestContext.Current.CancellationToken);
        using StreamReader reader = new(stream);
        string? status = await reader.ReadLineAsync(TestContext.Current.CancellationToken);
        return int.Parse(status!.Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Has the project ask for 32 bits, as Visual Studio keeps the choice.</summary>
    private static void InBits32(string folder) => Settings(folder, "<Use64BitIISExpress>false</Use64BitIISExpress>");

    private static void Settings(string folder, string properties) => File.WriteAllText(Path.Combine(folder, "Shop", "Shop.csproj.user"),
        $"<Project xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\"><PropertyGroup>{properties}</PropertyGroup></Project>");

    /// <summary>A web application and a site have a configuration each on every system, at their addresses, greyed off Windows.</summary>
    [AvaloniaFact]
    public void A_web_application_and_a_site_each_have_a_configuration_that_only_windows_starts()
    {
        MainWindow window = Ui.OpenFolder(Path.Combine(Solution(50110, 50111), "Web.sln"), languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Configurations.Count(c => c.Name is "Shop" or "Site") == 2, "a configuration for the project and one for the site");
            foreach ((string name, int port) in ((string, int)[])[("Shop", 50110), ("Site", 50111)])
            {
                RunConfiguration made = window.Configurations.First(c => c.Name == name);
                Assert.Equal((true, $"http://localhost:{port}/"), (made.LaunchBrowser, made.BrowserUrl));
                Assert.Equal(OperatingSystem.IsWindows() ? null : ProjectWords.NetFrameworkOnWindowsAlone("net48").English, window.WhyNotHere(made)?.English);
            }
        }
        finally
        {
            window.Close();
        }
    }

    private static string Console(MainWindow window) => window.BottomPanel.Run.Document.Snapshot.ToString();

    /// <summary>Starts an app and waits until it listens, which the browser opening at it says.</summary>
    private static void Listens(MainWindow window, Func<Task<Words?>> start, string what)
    {
        int opened = window.Browsed.Count;
        Ui.Launched(window, start(), what, TimeSpan.FromMinutes(4));
        Ui.WaitFor(() => window.Browsed.Count > opened, () => $"the browser to open at the app: {Console(window)}{window.Debugger.Output()}", TimeSpan.FromMinutes(2));
    }

    /// <summary>What an app answers at a page.</summary>
    private static string Asked(int port, string page) => Ui.Await(AskAsync(port, page), $"the answer of {page}");

    private static async Task<string> AskAsync(int port, string page, bool secure = false)
    {
        // Nobody trusted the certificate IIS Express's setup made for this machine.
        using HttpClient http = new(new HttpClientHandler { ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator }) { Timeout = Timeout.InfiniteTimeSpan };
        return (await http.GetStringAsync($"{(secure ? "https" : "http")}://localhost:{port}/{page}", TestContext.Current.CancellationToken)).Trim();
    }

    /// <summary>Debugs a configuration with one breakpoint, asks its app for a page and waits for the stop; the answer to come.</summary>
    private static Task<string> Stops(MainWindow window, string configuration, string file, string code, int port, string page)
    {
        string path = Path.Combine(window.Folder!, file.Replace('/', Path.DirectorySeparatorChar));
        int line = Line(window.Folder!, file, code);
        if (!window.Debugger.Breakpoints.All.OfType<LineBreakpoint>().Any(b => PathNames.Same(b.Path, path) && b.Line == line))
        {
            window.Debugger.Breakpoints.Toggle(path, line);
        }
        Assert.True(window.SelectConfiguration(configuration));
        Listens(window, () => window.DebugAsync(), $"Debug of {configuration}");
        Task<string> asked = Waiting.Apart(() => AskAsync(port, page));
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused, () => $"{configuration} to stop: {window.Debugger.Output()}", TimeSpan.FromMinutes(2));
        return asked;
    }

    private static int Line(string folder, string file, string code) =>
        Array.FindIndex(File.ReadAllLines(Path.Combine(folder, file.Replace('/', Path.DirectorySeparatorChar))), l => l.Contains(code, StringComparison.Ordinal));

    private static string? Local(MainWindow window, string name)
    {
        Ui.WaitFor(() => window.BottomPanel.Debug.Tree.Rows.Any(r => r.Name == name), $"the local {name}");
        return window.BottomPanel.Debug.Tree.Rows.First(r => r.Name == name).Value;
    }

    private static void Stop(MainWindow window, int port)
    {
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Runner.IsRunning && !window.Debugger.IsDebugging, "the app to end at Stop");
        Ui.WaitFor(() => PortIsFree(port), $"port {port} to be free again");
    }

    private static bool PortIsFree(int port)
    {
        try
        {
            using TcpListener probe = new(IPAddress.Loopback, port);
            probe.Start();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    internal static string Solution(int shop, int site)
    {
        const string config = "<?xml version=\"1.0\"?>\n<configuration>\n  <system.web>\n    <compilation debug=\"true\" targetFramework=\"4.8\" />\n    <httpRuntime targetFramework=\"4.8\" />\n  </system.web>\n</configuration>\n";
        string folder = PathNames.Canonical(TestFolders.Create("web apps-"));
        TestFolders.Write(folder, "Shop/Shop.csproj", $$"""
            <?xml version="1.0" encoding="utf-8"?>
            <Project ToolsVersion="15.0" DefaultTargets="Build" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
              <Import Project="$(MSBuildExtensionsPath)\$(MSBuildToolsVersion)\Microsoft.Common.props" Condition="Exists('$(MSBuildExtensionsPath)\$(MSBuildToolsVersion)\Microsoft.Common.props')" />
              <PropertyGroup>
                <Configuration Condition=" '$(Configuration)' == '' ">Debug</Configuration>
                <Platform Condition=" '$(Platform)' == '' ">AnyCPU</Platform>
                <ProjectTypeGuids>{349c5851-65df-11da-9384-00065b846f21};{fae04ec0-301f-11d3-bf4b-00c04f79efbc}</ProjectTypeGuids>
                <OutputType>Library</OutputType>
                <RootNamespace>Shop</RootNamespace>
                <AssemblyName>Shop</AssemblyName>
                <TargetFrameworkVersion>v4.8</TargetFrameworkVersion>
                <DebugSymbols>true</DebugSymbols>
                <DebugType>full</DebugType>
                <OutputPath>bin\</OutputPath>
              </PropertyGroup>
              <ItemGroup>
                <Reference Include="System" />
                <Reference Include="System.Web" />
              </ItemGroup>
              <ItemGroup>
                <Content Include="Web.config" />
                <Content Include="Global.asax" />
                <Content Include="Default.aspx" />
                <Compile Include="Global.asax.cs" />
              </ItemGroup>
              <Import Project="$(MSBuildToolsPath)\Microsoft.CSharp.targets" />
              <PropertyGroup>
                <VSToolsPath Condition="'$(VSToolsPath)' == ''">$(MSBuildExtensionsPath32)\Microsoft\VisualStudio\v$(VisualStudioVersion)</VSToolsPath>
              </PropertyGroup>
              <Import Project="$(VSToolsPath)\WebApplications\Microsoft.WebApplication.targets" Condition="'$(VSToolsPath)' != ''" />
              <ProjectExtensions>
                <VisualStudio>
                  <FlavorProperties GUID="{349c5851-65df-11da-9384-00065b846f21}">
                    <WebProjectProperties>
                      <UseIIS>True</UseIIS>
                      <DevelopmentServerPort>0</DevelopmentServerPort>
                      <IISUrl>http://localhost:{{shop}}/</IISUrl>
                    </WebProjectProperties>
                  </FlavorProperties>
                </VisualStudio>
              </ProjectExtensions>
            </Project>

            """);
        TestFolders.Write(folder, "Shop/Web.config", config);
        TestFolders.Write(folder, "Shop/Global.asax", "<%@ Application CodeBehind=\"Global.asax.cs\" Inherits=\"Shop.Global\" Language=\"C#\" %>\n");
        TestFolders.Write(folder, "Shop/Global.asax.cs", "namespace Shop\n{\n    public class Global : System.Web.HttpApplication\n    {\n        public static string Said, Last;\n\n        protected void Application_Start()\n        {\n"
            + "            string started = \"the shop started\";\n            Said = started;\n        }\n\n        protected void Application_BeginRequest()\n        {\n"
            + "            string page = Request.Path;\n            Last = page;\n        }\n    }\n}\n");
        TestFolders.Write(folder, "Shop/Default.aspx", "<%@ Page Language=\"C#\" %><%= Shop.Global.Said + \", \" + System.IntPtr.Size * 8 %>\n");
        TestFolders.Write(folder, "Shop/words.json", "{}\n");
        TestFolders.Write(folder, "Shop/App_Data/kept.json", "{}\n");
        TestFolders.Write(folder, "Site/Web.config", config);
        TestFolders.Write(folder, "Site/Default.aspx", "<%@ Page Language=\"C#\" AutoEventWireup=\"true\" CodeFile=\"Default.aspx.cs\" Inherits=\"_Default\" %><%= Said %>\n");
        TestFolders.Write(folder, "Site/Default.aspx.cs", "public partial class _Default : System.Web.UI.Page\n{\n    protected string Said;\n\n    protected void Page_Load(object sender, System.EventArgs e)\n    {\n"
            + "        string words = \"no project\";\n        Said = words;\n    }\n}\n");
        const string shopId = "{0E7A1D55-1111-4222-8333-444455556701}", siteId = "{0E7A1D55-1111-4222-8333-444455556702}";
        TestFolders.Write(folder, "Web.sln", "\nMicrosoft Visual Studio Solution File, Format Version 12.00\n"
            + $"Project(\"{{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}}\") = \"Shop\", \"Shop\\Shop.csproj\", \"{shopId}\"\nEndProject\n"
            + $"Project(\"{{E24C65DC-7377-472B-9ABA-BC803B73C61A}}\") = \"Site\", \"Site\\\", \"{siteId}\"\n\tProjectSection(WebsiteProperties) = preProject\n\t\tDebug.AspNetCompiler.PhysicalPath = \"Site\\\"\n\t\tVWDPort = \"{site}\"\n\tEndProjectSection\nEndProject\n"
            + "Global\n\tGlobalSection(SolutionConfigurationPlatforms) = preSolution\n\t\tDebug|Any CPU = Debug|Any CPU\n\tEndGlobalSection\n\tGlobalSection(ProjectConfigurationPlatforms) = postSolution\n"
            + $"\t\t{shopId}.Debug|Any CPU.ActiveCfg = Debug|Any CPU\n\t\t{shopId}.Debug|Any CPU.Build.0 = Debug|Any CPU\n\tEndGlobalSection\nEndGlobal\n");
        return folder;
    }
}
