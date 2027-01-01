using ModelContextProtocol.Client;
using Passenger.App.Mcp;
using Passenger.Core;
using Passenger.Xaml.Pages;

namespace Passenger.Tests;

/// <summary>An agent's tools asked at a place in a Web Forms page answer as its editor does: an event's method and a name in the page's C#
/// are found, used and renamed as their code's, and a method the code lacks is made by the fix offered.</summary>
public sealed class McpWebFormsTests : McpRig
{
    private const string Page = "<%@ Page Language=\"C#\" CodeBehind=\"Orders.aspx.cs\" Inherits=\"Shop.Orders\" %>\n<form id=\"main\" runat=\"server\">\n  <asp:Button ID=\"Pay\" OnClick=\"Pay_Click\" runat=\"server\" />\n  <asp:Button ID=\"Send\" OnClick=\"SendAll\" runat=\"server\" />\n  <%= Total() %>\n</form>\n";

    private const string Code = "using System;\n\nnamespace Shop\n{\n    public partial class Orders : System.Web.UI.Page\n    {\n        protected void Pay_Click(object sender, EventArgs e)\n        {\n        }\n\n        protected int Total() { return 4; }\n    }\n}\n";

    private const string Late = """
        <%@ Page Language="C#" CodeBehind="Late.aspx.cs" Inherits="Shop.LatePage" %>
        <form id="main" runat="server">
          <asp:PlaceHolder ID="Holder" runat="server" />
          <asp:Repeater ID="Rows" runat="server">
            <ItemTemplate>
              <asp:Label Text='<%# Eval("Name") %>' Visible='<%# (bool)Eval("On") %>' runat="server" />
              <%# Eval("Price", "{0:c}") %> <%# DataBinder.Eval(Container.DataItem, "Days") %> <%# ((System.Data.DataRowView)Container.DataItem)["Id"] %> <%# Container.ItemIndex + 1 %>
            </ItemTemplate>
          </asp:Repeater>
          <asp:TextBox Text='<%# Bind("Said") %>' runat="server" />
          <%= ((System.Web.UI.WebControls.Label)FindControl("Made")).Text %> <%= Made.Text %> <%= Gone.Text %>
        </form>

        """;

    [Fact]
    public async Task An_agent_works_from_inside_a_web_forms_page()
    {
        string folder = PathNames.Canonical(TestFolders.Create("web-forms-mcp-")), page = Path.Combine(folder, "Orders.aspx"), code = page + ".cs";
        try
        {
            // It names a file that nobody wrote, as an old project may, which no question waits for.
            TestFolders.Write(folder, "Shop.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net48</TargetFramework>\n  </PropertyGroup>\n  <ItemGroup>\n    <Reference Include=\"System.Web\" />\n    <Compile Include=\"Unwritten.cs\" />\n  </ItemGroup>\n</Project>\n");
            TestFolders.Write(folder, "Web.config", "<configuration><system.web><compilation targetFramework=\"4.8\" /></system.web></configuration>\n");
            TestFolders.Write(folder, "Orders.aspx", Page);
            TestFolders.Write(folder, "Orders.aspx.cs", Code);
            await using McpClient client = await Start(["--mcp", folder]);

            string declared = Text(await Call(client, McpTools.CodeDefinition, At("Pay_Click")));
            Assert.True(declared.Contains("Orders.aspx.cs", StringComparison.Ordinal) && declared.Contains("\"line\":7", StringComparison.Ordinal), $"The event's method was to be found in the code: {declared}");
            declared = Text(await Call(client, McpTools.CodeDefinition, At("Total")));
            Assert.True(declared.Contains("Orders.aspx.cs", StringComparison.Ordinal) && declared.Contains("\"line\":11", StringComparison.Ordinal), $"The page's C# was to lead to the code: {declared}");

            string used = Text(await Call(client, McpTools.CodeUsages, At("Pay_Click")));
            Assert.True(used.Contains("Orders.aspx\"", StringComparison.Ordinal), $"The event was to be among its method's uses: {used}");

            string title = PageWords.CreateHandlerFix(name: "SendAll", file: "Orders.aspx.cs").English;
            Assert.Contains("SendAll", Text(await Call(client, McpTools.CodeFixes, At("SendAll"))), StringComparison.Ordinal);
            await Call(client, McpTools.CodeApplyFix, new(At("SendAll")) { ["title"] = title });
            Assert.Contains("protected void SendAll(object sender, EventArgs e)", File.ReadAllText(code), StringComparison.Ordinal);

            // C#'s own fix, whose namespace a page imports in its own way.
            TestFolders.Write(folder, "Made.aspx", "<%@ Page Language=\"C#\" %>\n<%= new MemoryStream().Length %>\n");
            Dictionary<string, object?> made = new() { ["path"] = "Made.aspx", ["line"] = 2, ["column"] = 10 };
            string offered = Text(await Call(client, McpTools.CodeFixes, made));
            Assert.Contains("using System.IO;", offered, StringComparison.Ordinal);
            await Call(client, McpTools.CodeApplyFix, new(made) { ["title"] = "using System.IO;" });
            Assert.StartsWith("<%@ Page Language=\"C#\" %>\n<%@ Import Namespace=\"System.IO\" %>\n<%= new", File.ReadAllText(Path.Combine(folder, "Made.aspx")), StringComparison.Ordinal);

            await Call(client, McpTools.CodeRename, new(At("Total")) { ["newName"] = "Sum" });
            Assert.Contains("<%= Sum() %>", File.ReadAllText(page), StringComparison.Ordinal);
            Assert.Contains("protected int Sum()", File.ReadAllText(code), StringComparison.Ordinal);

            // What can't be known isn't marked: a data item's names and a control the code makes. The one mistake says that the page was checked.
            TestFolders.Write(folder, "Late.aspx", Late);
            TestFolders.Write(folder, "Late.aspx.cs", "using System.Web.UI.WebControls;\n\nnamespace Shop\n{\n    public partial class LatePage : System.Web.UI.Page\n    {\n        protected Label Made;\n        protected PlaceHolder Holder;\n\n"
                + "        protected void Page_Init() { Made = new Label { ID = \"Made\" }; Holder.Controls.Add(Made); }\n    }\n}\n");
            string marked = Text(await Call(client, McpTools.CodeProblems, new() { ["path"] = "Late.aspx" }));
            Assert.True(marked.Contains("'Gone'", StringComparison.Ordinal) && marked.Split("\"severity\"").Length == 2, $"Only Gone, which nothing declares, is a mistake in the page: {marked}");
        }
        finally
        {
            TestFolders.Delete(folder);
        }

        static Dictionary<string, object?> At(string name)
        {
            string[] lines = Page.Split('\n');
            int line = Array.FindIndex(lines, l => l.Contains(name, StringComparison.Ordinal));
            return new() { ["path"] = "Orders.aspx", ["line"] = line + 1, ["column"] = lines[line].IndexOf(name, StringComparison.Ordinal) + 2 };
        }
    }
}
