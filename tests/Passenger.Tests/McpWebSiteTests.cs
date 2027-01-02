using ModelContextProtocol.Client;
using Passenger.App;
using Passenger.App.Mcp;
using Passenger.App.State;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>The code of a web site of no project file answers as ASP.NET compiles it, an assembly for App_Code, for each folder of it that is
/// compiled first and for each folder's pages: seen by an agent's tools, which ask what the editor does.</summary>
public sealed class McpWebSiteTests : McpRig
{
    private const string Config = """
        <configuration>
          <system.web>
            <compilation debug="true" targetFramework="4.8">
              <codeSubDirectories><add directoryName="First" /></codeSubDirectories>
            </compilation>
          </system.web>
        </configuration>

        """;

    [Fact]
    public async Task A_sites_code_is_checked_named_and_renamed_with_its_pages()
    {
        string folder = PathNames.Canonical(TestFolders.Create("web-site-mcp-"));
        try
        {
            WriteSite(folder);
            await using McpClient client = await Start(["--mcp", folder]);

            // What the agent is told of the folder: no project, whatever the C# service is given.
            Assert.Contains("\"projects\":[]", Text(await Call(client, McpTools.IdeWorkspace, new())), StringComparison.Ordinal);

            // C# 5, which .NET Framework's compiler is, and an assembly that keeps its own internals.
            await Marks("App_Code/Shop.cs", "CS8026", "CS0122");
            // Two pages of one class name, each with its own controls, whose fields ASP.NET writes, and a master page and a user control that name one another's folders.
            await Marks("Default.aspx.cs");
            await Marks("Admin/Default.aspx.cs");
            await Marks("Controls/Menu.ascx.cs");
            await Marks("Default.aspx");
            // The page's own C#, which App_Code's internals aren't given to either.
            await Marks("Inline.aspx", "CS0122", "CS0103");

            string used = Text(await Call(client, McpTools.CodeUsages, At("App_Code/Shop.cs", "Total(")));
            Assert.All(["Default.aspx\"", "Default.aspx.cs\"", "Inline.aspx\""], page => Assert.Contains(page, used, StringComparison.Ordinal));
            string classes = Text(await Call(client, McpTools.CodeUsages, At("Default.aspx.cs", "_Default")));
            Assert.False(classes.Contains("Admin", StringComparison.Ordinal), $"The other folder's page has a class of its own: {classes}");

            // A control leads to its tag, and is renamed from the code and from the page alike.
            string declared = Text(await Call(client, McpTools.CodeDefinition, At("Default.aspx.cs", "Said")));
            Assert.Contains("\"path\":\"Default.aspx\"", declared, StringComparison.Ordinal);
            await Call(client, McpTools.CodeRename, new(At("Default.aspx.cs", "Said")) { ["newName"] = "Told" });
            Assert.Contains("ID=\"Told\"", Read("Default.aspx"), StringComparison.Ordinal);
            await Marks("Default.aspx.cs");
            await Call(client, McpTools.CodeRename, new(At("Default.aspx", "Told")) { ["newName"] = "Heard" });
            Assert.Contains("Heard.Text", Read("Default.aspx.cs"), StringComparison.Ordinal);
            await Marks("Default.aspx.cs");
            Assert.Contains("ID=\"Said\"", Read("Admin/Default.aspx"), StringComparison.Ordinal);

            // ASP.NET calls a private Page_Load by its name, so it is no unused member, whose fix would delete it.
            TestFolders.Write(folder, "Called.aspx", "<%@ Page Language=\"C#\" CodeFile=\"Called.aspx.cs\" Inherits=\"Called\" %>\n");
            TestFolders.Write(folder, "Called.aspx.cs", "public partial class Called : System.Web.UI.Page\n{\n    private void Page_Load() { }\n    private void Page_Other() { }\n}\n");
            string unused = Text(await Call(client, McpTools.CodeProblems, new() { ["path"] = "Called.aspx.cs" }));
            Assert.Contains("Page_Other", unused, StringComparison.Ordinal);
            Assert.DoesNotContain("Page_Load", unused, StringComparison.Ordinal);

            // A class moved to another namespace takes its page with it, and the half ASP.NET writes of it is written anew of that.
            TestFolders.Write(folder, "Moved.aspx", "<%@ Page Language=\"C#\" CodeFile=\"Moved.aspx.cs\" Inherits=\"Old.Moved\" %>\n<form id=\"main\" runat=\"server\"><asp:Label ID=\"Here\" runat=\"server\" /></form>\n");
            TestFolders.Write(folder, "Moved.aspx.cs", "namespace Old\n{\n    public partial class Moved : System.Web.UI.Page\n    {\n        protected void Page_Load(object sender, System.EventArgs e) { Here.Text = \"1\"; }\n    }\n}\n");
            await Marks("Moved.aspx.cs");
            await Call(client, McpTools.CodeRefactor, new(At("Moved.aspx.cs", "Moved :")) { ["kind"] = "move", ["options"] = new { @namespace = "New.Place" } });
            Assert.Contains("Inherits=\"New.Place.Moved\"", Read("Moved.aspx"), StringComparison.Ordinal);
            Assert.Contains("namespace New.Place", Read("Moved.aspx.cs"), StringComparison.Ordinal);
            await Marks("Moved.aspx.cs");

            // Files come and go, and so does what a class is known by.
            TestFolders.Write(folder, "App_Code/Uses.cs", "public class Uses\n{\n    public int A() { return new Later().Days; }\n}\n");
            await Marks("App_Code/Uses.cs", "CS0246");
            TestFolders.Write(folder, "App_Code/Later.cs", "public class Later { public int Days; }\n");
            await Marks("App_Code/Uses.cs");
            File.Delete(Path.Combine(folder, "App_Code", "Later.cs"));
            await Marks("App_Code/Uses.cs", "CS0246");
            // ASP.NET writes code of its own for these, so a name not found may be there.
            TestFolders.Write(folder, "App_GlobalResources/Words.resx", "<root></root>\n");
            await Marks("App_Code/Uses.cs");
            await Marks("App_Code/Shop.cs", "CS8026", "CS0122");

            async Task Marks(string path, params string[] codes)
            {
                string found = Text(await Call(client, McpTools.CodeProblems, new() { ["path"] = path, ["severity"] = "error" }));
                string[] told = [.. System.Text.RegularExpressions.Regex.Matches(found, "\"code\":\"([A-Z]+[0-9]+)\"").Select(m => m.Groups[1].Value).Order(StringComparer.Ordinal)];
                Assert.True(told.SequenceEqual(codes.Order(StringComparer.Ordinal)), $"{path} was to be told of [{string.Join(", ", codes)}]: {found}");
            }

            Dictionary<string, object?> At(string path, string name) => PlaceOf(folder, path, name);

            string Read(string path) => File.ReadAllText(Path.Combine(folder, path));
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }

    /// <summary>A solution's site is given what the projects it references make, and renames with them.</summary>
    [Fact]
    public async Task A_site_in_a_solution_knows_the_projects_it_references_and_Visual_Basic_its_imports()
    {
        string folder = PathNames.Canonical(TestFolders.Create("web-site-solution-"));
        try
        {
            WriteSolution(folder);
            await using McpClient client = await Start(["--mcp", folder]);

            // Asked of the library first, so that the server has loaded what its restore brought.
            string used = Text(await Call(client, McpTools.CodeUsages, PlaceOf(folder, "Lib/Words.cs", "Said")));
            Assert.Contains("Shop.vb\"", used, StringComparison.Ordinal);
            foreach (string path in (string[])["Web/App_Code/Shop.vb", "Web/Default.aspx.vb"])
            {
                Assert.Equal("[]", Text(await Call(client, McpTools.CodeProblems, new() { ["path"] = path, ["severity"] = "error" })));
            }
            await Call(client, McpTools.CodeRename, new(PlaceOf(folder, "Web/Default.aspx.vb", "Said")) { ["newName"] = "Told" });
            Assert.Contains("ID=\"Told\"", File.ReadAllText(Path.Combine(folder, "Web", "Default.aspx")), StringComparison.Ordinal);
            await Call(client, McpTools.CodeRename, new(PlaceOf(folder, "Web/Default.aspx", "Told")) { ["newName"] = "Heard" });
            Assert.Contains("Heard.Text", File.ReadAllText(Path.Combine(folder, "Web", "Default.aspx.vb")), StringComparison.Ordinal);
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }

    /// <summary>A site that can't be read, its place in the cache taken by a file, is left out alone: the library and the other site beside it have
    /// their help, where the server was once given no project at all.</summary>
    [Fact]
    public async Task A_site_that_cant_be_read_takes_no_help_from_the_library_and_the_site_beside_it()
    {
        string folder = PathNames.Canonical(TestFolders.Create("web-site-unread-")), state = TestFolders.Create("web-site-state-");
        try
        {
            WriteSolution(folder);
            string solution = Path.Combine(folder, "All.sln");
            File.WriteAllText(solution, File.ReadAllText(solution).Replace("\nGlobal\n",
                "\nProject(\"{E24C65DC-7377-472B-9ABA-BC803B73C61A}\") = \"Other\", \"Other\\\", \"{33333333-3333-3333-3333-333333333333}\"\nEndProject\nGlobal\n", StringComparison.Ordinal));
            TestFolders.Write(folder, "Lib/Wrong.cs", "public class Wrong\n{\n    public int A() { return Gone; }\n}\n");
            TestFolders.Write(folder, "Other/Web.config", "<configuration><system.web><compilation targetFramework=\"4.8\" /></system.web></configuration>\n");
            TestFolders.Write(folder, "Other/App_Code/Till.cs", "public class Till\n{\n    public int A() { return Gone; }\n}\n");
            string place;
            await using (McpClient first = await Start(["--mcp", folder]))
            {
                Assert.Contains("Shop.vb\"", Text(await Call(first, McpTools.CodeUsages, PlaceOf(folder, "Lib/Words.cs", "Said"))), StringComparison.Ordinal);
                // The site in Visual Basic, by what is written for its page.
                place = Path.GetFileName(Assert.Single(Directory.GetDirectories(StateStore.CacheIn(OwnState, "siteCode")), site => Directory.GetFiles(site, "*.vb").Length > 0));
            }
            Directory.CreateDirectory(StateStore.CacheIn(state, "siteCode"));
            File.WriteAllText(StateStore.CacheIn(state, "siteCode", place), string.Empty);

            await using McpClient client = await Start(["--mcp", folder], environment: new() { [StateStore.Variable] = state });
            foreach (string path in (string[])["Lib/Wrong.cs", "Other/App_Code/Till.cs"])
            {
                string marked = Text(await Call(client, McpTools.CodeProblems, new() { ["path"] = path, ["severity"] = "error" }));
                Assert.True(marked.Contains("CS0103", StringComparison.Ordinal), $"{path} lost its help with the site that can't be read: {marked}");
            }
            // The site uses it, so its uses aren't told as if they were all.
            string used = Text(await Call(client, McpTools.CodeUsages, PlaceOf(folder, "Lib/Words.cs", "Said")));
            string without = Refusals.WithoutUnloaded("Web", Words.Verbatim("|")).English;
            Assert.Contains(without[..without.IndexOf('|', StringComparison.Ordinal)], used, StringComparison.Ordinal);
        }
        finally
        {
            TestFolders.Delete(folder);
            TestFolders.Delete(state);
        }
    }

    /// <summary>A place in a name of a file as it stands on the disk.</summary>
    private static Dictionary<string, object?> PlaceOf(string folder, string path, string name)
    {
        string[] lines = File.ReadAllLines(Path.Combine(folder, path));
        int line = Array.FindIndex(lines, l => l.Contains(name, StringComparison.Ordinal));
        return new() { ["path"] = path, ["line"] = line + 1, ["column"] = lines[line].IndexOf(name, StringComparison.Ordinal) + 2 };
    }

    /// <summary>A solution of a library and a site in Visual Basic that references it.</summary>
    internal static void WriteSolution(string folder)
    {
        const string Lib = "{11111111-1111-1111-1111-111111111111}", Web = "{22222222-2222-2222-2222-222222222222}";
        TestFolders.Write(folder, "All.sln", "Microsoft Visual Studio Solution File, Format Version 12.00\n"
            + $"Project(\"{{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}}\") = \"Lib\", \"Lib\\Lib.csproj\", \"{Lib}\"\nEndProject\n"
            + $"Project(\"{{E24C65DC-7377-472B-9ABA-BC803B73C61A}}\") = \"Web\", \"Web\\\", \"{Web}\"\n\tProjectSection(WebsiteProperties) = preProject\n\t\tProjectReferences = \"{Lib}|Lib.dll;\"\n\tEndProjectSection\nEndProject\n"
            + "Global\n\tGlobalSection(SolutionConfigurationPlatforms) = preSolution\n\t\tDebug|Any CPU = Debug|Any CPU\n\tEndGlobalSection\n\tGlobalSection(ProjectConfigurationPlatforms) = postSolution\n"
            + $"\t\t{Lib}.Debug|Any CPU.ActiveCfg = Debug|Any CPU\n\t\t{Lib}.Debug|Any CPU.Build.0 = Debug|Any CPU\n\tEndGlobalSection\nEndGlobal\n");
        TestFolders.Write(folder, "Lib/Lib.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net48</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
        TestFolders.Write(folder, "Lib/Words.cs", "namespace Books\n{\n    public class Words\n    {\n        public string Said() { return null; }\n    }\n}\n");
        TestFolders.Write(folder, "Web/Web.config", "<configuration><system.web><compilation targetFramework=\"4.8\" /></system.web></configuration>\n");
        TestFolders.Write(folder, "Web/App_Code/Shop.vb", "Public Class Shop\n    Public Shared Function Total(days As Integer) As String\n        Return New Books.Words().Said()\n    End Function\nEnd Class\n");
        TestFolders.Write(folder, "Web/Default.aspx", "<%@ Page Language=\"VB\" CodeFile=\"Default.aspx.vb\" Inherits=\"_Default\" %>\n<form id=\"main\" runat=\"server\"><asp:Label ID=\"Said\" runat=\"server\" /></form>\n");
        TestFolders.Write(folder, "Web/Default.aspx.vb", "Partial Class _Default\n    Inherits Page\n\n    Protected Sub Page_Load(sender As Object, e As EventArgs) Handles Me.Load\n        Said.Text = Shop.Total(3)\n    End Sub\nEnd Class\n");
    }

    private static void WriteSite(string folder)
    {
        TestFolders.Write(folder, "Web.config", Config);
        TestFolders.Write(folder, "App_Code/First/Order.cs", "public class Order\n{\n    public int Days { get; set; }\n    internal int Kept { get; set; }\n}\n");
        TestFolders.Write(folder, "App_Code/Shop.cs", "public class Shop\n{\n    public static int Total(Order order) { return order.Days; }\n    public string New() { return $\"{1}\"; }\n    public int Old(Order order) { return order.Kept; }\n}\n");
        TestFolders.Write(folder, "Site.master", "<%@ Master Language=\"C#\" CodeFile=\"Site.master.cs\" Inherits=\"SiteMaster\" %>\n<%@ Register Src=\"~/Controls/Menu.ascx\" TagPrefix=\"shop\" TagName=\"Menu\" %>\n"
            + "<form id=\"form\" runat=\"server\"><shop:Menu ID=\"Top\" runat=\"server\" /><asp:ContentPlaceHolder ID=\"Body\" runat=\"server\" /></form>\n");
        TestFolders.Write(folder, "Site.master.cs", "public partial class SiteMaster : System.Web.UI.MasterPage\n{\n    public string Chosen { get { return Top.Chosen; } }\n}\n");
        TestFolders.Write(folder, "Controls/Menu.ascx", "<%@ Control Language=\"C#\" CodeFile=\"Menu.ascx.cs\" Inherits=\"Controls_Menu\" %>\n<%@ Reference Page=\"~/Default.aspx\" %>\n<asp:Literal ID=\"Text\" runat=\"server\" />\n");
        TestFolders.Write(folder, "Controls/Menu.ascx.cs", "public partial class Controls_Menu : System.Web.UI.UserControl\n{\n    public string Chosen { get { return Text.Text + ((_Default)Page).Mine; } }\n}\n");
        TestFolders.Write(folder, "Default.aspx", "<%@ Page Language=\"C#\" MasterPageFile=\"~/Site.master\" CodeFile=\"Default.aspx.cs\" Inherits=\"_Default\" %>\n<%@ MasterType VirtualPath=\"~/Site.master\" %>\n"
            + "<asp:Content ContentPlaceHolderID=\"Body\" runat=\"server\"><asp:Label ID=\"Said\" runat=\"server\" /><%= Shop.Total(new Order()) %></asp:Content>\n");
        TestFolders.Write(folder, "Default.aspx.cs", "public partial class _Default : System.Web.UI.Page\n{\n    public string Mine { get { return Master.Chosen + Profile.UserName; } }\n    protected void Page_Load(object sender, System.EventArgs e) { Said.Text = Shop.Total(new Order()).ToString(); }\n}\n");
        TestFolders.Write(folder, "Admin/Default.aspx", "<%@ Page Language=\"C#\" CodeFile=\"Default.aspx.cs\" Inherits=\"_Default\" %>\n<form id=\"main\" runat=\"server\"><asp:TextBox ID=\"Said\" runat=\"server\" /></form>\n");
        TestFolders.Write(folder, "Admin/Default.aspx.cs", "public partial class _Default : System.Web.UI.Page\n{\n    protected void Page_Load(object sender, System.EventArgs e) { Said.ReadOnly = true; }\n}\n");
        TestFolders.Write(folder, "Inline.aspx", "<%@ Page Language=\"C#\" %>\n<%= Shop.Total(new Order()) %> <%= new Order().Kept %> <%= Gone %>\n");
    }
}
