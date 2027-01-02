using System.Xml.Linq;
using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>How an ASP.NET app on .NET Framework is served, read from its project's web settings or its solution's, and the
/// configuration IIS Express is given for it.</summary>
public sealed class WebServingTests : IDisposable
{
    private readonly string folder = PathNames.Canonical(Directory.CreateTempSubdirectory("web-serving-").FullName);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    /// <summary>A project's text with these properties, and its web settings where Visual Studio keeps them.</summary>
    private static XDocument Project(string properties, string settings = "") => XDocument.Parse($"""
        <Project ToolsVersion="15.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
          <PropertyGroup>{properties}</PropertyGroup>
          <ProjectExtensions>
            <VisualStudio>
              <FlavorProperties GUID="{WebServing.ApplicationKind}">
                <WebProjectProperties>{settings}</WebProjectProperties>
              </FlavorProperties>
            </VisualStudio>
          </ProjectExtensions>
        </Project>
        """);

    private static readonly Dictionary<string, (string Properties, string Settings, WebServing Expected)> Served = new()
    {
        { "an address with a port", ("", "<UseIIS>True</UseIIS><DevelopmentServerPort>0</DevelopmentServerPort><IISUrl>http://localhost:50110/</IISUrl>", new WebServing { Port = 50110 }) },
        { "a path below it", ("", "<IISUrl>http://localhost:50110/Shop%20One/</IISUrl>", new WebServing { Port = 50110, Path = "/Shop One" }) },
        { "Windows' own IIS, with the development server's port", ("", "<DevelopmentServerPort>50111</DevelopmentServerPort><IISUrl>http://localhost/Shop</IISUrl>", new WebServing { Port = 50111, Path = "/Shop" }) },
        { "Windows' own IIS, with no other port", ("", "<IISUrl>http://localhost/Shop</IISUrl>", new WebServing { Path = "/Shop" }) },
        { "HTTPS beside HTTP", ("<IISExpressSSLPort>44301</IISExpressSSLPort>", "<IISUrl>http://localhost:50110/</IISUrl>", new WebServing { Port = 50110, SecurePort = 44301 }) },
        { "HTTPS as its address", ("<IISExpressSSLPort>44301</IISExpressSSLPort>", "<DevelopmentServerPort>50112</DevelopmentServerPort><IISUrl>https://localhost:44301/</IISUrl>",
            new WebServing { Port = 50112, SecurePort = 44301, Secure = true }) },
        { "32 bits, classic, Windows accounts alone", ("<Use64BitIISExpress>false</Use64BitIISExpress><IISExpressUseClassicPipelineMode>true</IISExpressUseClassicPipelineMode>"
            + "<IISExpressAnonymousAuthentication>disabled</IISExpressAnonymousAuthentication><IISExpressWindowsAuthentication>enabled</IISExpressWindowsAuthentication>",
            "<IISUrl>http://localhost:50110/</IISUrl>", new WebServing { Port = 50110, Bits = 32, Classic = true, Anonymous = false, WindowsAccounts = true }) },
        { "empty properties, as Visual Studio leaves them", ("<Use64BitIISExpress /><IISExpressSSLPort /><IISExpressWindowsAuthentication />", "<IISUrl>http://localhost:50110/</IISUrl>", new WebServing { Port = 50110 }) },
        { "no settings", ("", "", new WebServing()) },
    };

    // By name, which a run can list each row by before it runs.
    public static TheoryData<string> Rows => [.. Served.Keys];

    [Theory]
    [MemberData(nameof(Rows))]
    public void A_projects_web_settings_say_how_it_is_served(string because)
    {
        (string properties, string settings, WebServing expected) = Served[because];
        WebServing said = WebServing.Of(Project(properties, settings), null);

        Assert.True(expected == said, $"{because}: {said}");
    }

    [Fact]
    public void What_the_user_file_says_goes_over_the_projects()
    {
        XDocument project = Project("<Use64BitIISExpress>true</Use64BitIISExpress>", "<IISUrl>http://localhost:50110/</IISUrl>");

        WebServing page = WebServing.Of(project, Project("<Use64BitIISExpress>false</Use64BitIISExpress>", "<StartPageUrl>Orders.aspx</StartPageUrl><StartAction>SpecificPage</StartAction>"));
        WebServing none = WebServing.Of(project, Project("", "<StartPageUrl>Orders.aspx</StartPageUrl><StartAction>NoStartPage</StartAction>"));

        Assert.Equal((50110, 32, "Orders.aspx", true), (page.Port, page.Bits, page.Page, page.Opens));
        Assert.Equal((64, "", false), (none.Bits, none.Page, none.Opens));
    }

    [Fact]
    public void A_served_apps_page_lies_below_its_address_and_a_whole_one_stands()
    {
        WebServing shop = new() { Port = 50110, SecurePort = 44301, Path = "/Shop" };

        Assert.Equal("http://localhost:50110/Shop/", ServedApp.Of("Shop", folder, shop).Page.AbsoluteUri);
        Assert.Equal("http://localhost:50110/Shop/Orders.aspx?id=1", ServedApp.Of("Shop", folder, shop with { Page = "Orders.aspx?id=1" }).Page.AbsoluteUri);
        Assert.Equal("https://localhost:44301/Shop/", ServedApp.Of("Shop", folder, shop with { Secure = true }).Page.AbsoluteUri);
        Assert.Equal("https://shop.example/", ServedApp.Of("Shop", folder, shop with { Page = "https://shop.example/" }).Page.AbsoluteUri);
    }

    [Fact]
    public void An_app_whose_settings_name_no_port_has_the_same_one_at_each_start()
    {
        ServedApp first = ServedApp.Of("Shop", folder, new WebServing());

        Assert.Equal(first.Port, ServedApp.Of("Shop", folder, new WebServing()).Port);
        Assert.InRange(first.Port, 20000, 29999);
    }

    /// <summary>What the template IIS Express carries has of what a configuration changes, written for this test.</summary>
    private const string Template = """
        <?xml version="1.0" encoding="UTF-8"?>
        <configuration>
          <system.applicationHost>
            <applicationPools><add name="Clr4IntegratedAppPool" /></applicationPools>
            <sites>
              <site name="WebSite1" id="1"><application path="/"><virtualDirectory path="/" physicalPath="%IIS_SITES_HOME%\WebSite1" /></application></site>
              <siteDefaults><logFile logFormat="W3C" directory="%IIS_USER_HOME%\Logs" /><traceFailedRequestsLogging directory="%IIS_USER_HOME%\TraceLogFiles" enabled="true" /></siteDefaults>
            </sites>
          </system.applicationHost>
        </configuration>
        """;

    [Fact]
    public void IIS_Expresss_configuration_holds_the_app_alone_and_nothing_of_the_persons()
    {
        ServedApp app = ServedApp.Of("Shop & Co", folder, new WebServing { Port = 50110, SecurePort = 44301, Path = "/Shop", Classic = true, Anonymous = false, WindowsAccounts = true });

        XElement made = XDocument.Parse(IisExpressConfiguration.Of(Template, app, "HOME", "ROOT")).Root!;

        XElement site = Assert.Single(made.Descendants("site"));
        Assert.Equal("Shop & Co", site.Attribute("name")?.Value);
        Assert.Equal([("/", "ROOT"), ("/Shop", folder)], site.Elements("application").Select(a => (a.Attribute("path")!.Value, a.Element("virtualDirectory")!.Attribute("physicalPath")!.Value)));
        Assert.All(site.Elements("application"), a => Assert.Equal("Clr4ClassicAppPool", a.Attribute("applicationPool")?.Value));
        Assert.Equal(["*:50110:localhost", "*:44301:localhost"], site.Descendants("binding").Select(b => b.Attribute("bindingInformation")!.Value));
        XElement signIns = made.Element("location")!.Element("system.webServer")!.Element("security")!.Element("authentication")!;
        Assert.Equal(["anonymousAuthentication false", "windowsAuthentication true"], signIns.Elements().Select(e => $"{e.Name} {e.Attribute("enabled")!.Value}"));
        Assert.DoesNotContain("%IIS_USER_HOME%", made.ToString(), StringComparison.Ordinal);
        Assert.Single(made.Descendants("add"));
    }

    /// <summary>A solution listing a site by its folder and one by its address, as Visual Studio writes each, and a library.</summary>
    private const string Solution = """
        Microsoft Visual Studio Solution File, Format Version 12.00
        Project("{E24C65DC-7377-472B-9ABA-BC803B73C61A}") = "Shop", "Shop\", "{11111111-1111-1111-1111-111111111111}"
        	ProjectSection(WebsiteProperties) = preProject
        		TargetFrameworkMoniker = ".NETFramework,Version%3Dv4.8"
        		Debug.AspNetCompiler.PhysicalPath = "Shop\"
        		VWDPort = "50113"
        	EndProjectSection
        EndProject
        Project("{E24C65DC-7377-472B-9ABA-BC803B73C61A}") = "Office", "http://localhost:50114", "{22222222-2222-2222-2222-222222222222}"
        	ProjectSection(WebsiteProperties) = preProject
        		UseIISExpress = "true"
        		SlnRelativePath = "Office\"
        	EndProjectSection
        EndProject
        Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "Library", "Library\Library.csproj", "{33333333-3333-3333-3333-333333333333}"
        EndProject
        """;

    [Fact]
    public void A_solutions_web_sites_are_its_sites_never_projects_missing()
    {
        string solution = Path.Combine(folder, "Shop.sln");
        File.WriteAllText(solution, Solution);

        WorkspaceModel read = WorkspaceModel.Read(folder);

        Assert.Equal([("Shop", Path.Combine(folder, "Shop"), 50113), ("Office", Path.Combine(folder, "Office"), 50114)], read.WebSites.Select(s => (s.Name, s.Folder, s.Serving.Port ?? 0)));
        Assert.Equal(["Library"], read.Projects.Select(p => p.Name));
        // .NET's MSBuild compiles no web site, so the solution's projects are built one by one.
        Assert.Null(read.BuiltSolution(read.Projects));
    }

    [Fact]
    public void A_folder_with_ASPNETs_settings_and_no_project_is_a_web_site()
    {
        File.WriteAllText(Path.Combine(folder, "Web.config"), "<configuration><system.web><compilation targetFramework=\"4.7.2\" /></system.web></configuration>");
        WebSite site = Assert.Single(WorkspaceModel.Read(folder).WebSites);
        Assert.Equal((folder, "net472"), (site.Folder, WebSite.FrameworkIn(folder)));

        // The settings of another server alone are no ASP.NET app's.
        string other = Directory.CreateDirectory(Path.Combine(folder, "Other")).FullName;
        File.WriteAllText(Path.Combine(other, "Web.config"), "<configuration><system.webServer /></configuration>");
        Assert.Empty(WorkspaceModel.Read(other).WebSites);
    }

    [Fact]
    public void A_web_application_project_is_one_that_runs_and_a_service_project_opens_its_service()
    {
        string path = Path.Combine(folder, "Shop.csproj");
        File.WriteAllText(path, Project("<Use64BitIISExpress>true</Use64BitIISExpress>", "<IISUrl>http://localhost:50110/</IISUrl>").ToString());
        ProjectModel Shop(string platform, params string[] files) => ProjectModel.From(path, new EvaluatedProject
        {
            Path = path,
            OutputType = "Library",
            TargetFrameworks = ["net48"],
            Items = [.. files.Select(file => new EvaluatedItem(MSBuildNames.Content, Path.Combine(folder, file), null, null, null, false))],
            Properties = new Dictionary<string, EvaluatedProperty>
            {
                [MSBuildNames.ProjectTypeGuids] = new($"{WebServing.ApplicationKind.ToLowerInvariant()};{{fae04ec0-301f-11d3-bf4b-00c04f79efbc}}", true),
                [MSBuildNames.PlatformTarget] = new(platform, true),
            },
        });

        Assert.True(Shop("AnyCPU") is { IsWebApplication: true, IsRunnable: true });
        Assert.Equal(ProjectKind.WebApp, ProjectKinds.Of(Shop("AnyCPU")));
        Assert.Equal((64, ""), (WebServing.OfProject(Shop("AnyCPU", "Default.aspx", "Hello.svc")).Bits, WebServing.OfProject(Shop("AnyCPU", "Default.aspx", "Hello.svc")).Page));
        Assert.Equal((32, "Hello.svc"), (WebServing.OfProject(Shop("x86", "Web.config", "Hello.svc")).Bits, WebServing.OfProject(Shop("x86", "Web.config", "Hello.svc")).Page));
    }
}
