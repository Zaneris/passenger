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

    [Fact]
    public async Task An_agent_works_from_inside_a_web_forms_page()
    {
        string folder = PathNames.Canonical(TestFolders.Create("web-forms-mcp-")), page = Path.Combine(folder, "Orders.aspx"), code = page + ".cs";
        try
        {
            TestFolders.Write(folder, "Shop.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net48</TargetFramework>\n  </PropertyGroup>\n  <ItemGroup>\n    <Reference Include=\"System.Web\" />\n  </ItemGroup>\n</Project>\n");
            TestFolders.Write(folder, "Web.config", "<configuration><system.web><compilation targetFramework=\"4.8\" /></system.web></configuration>\n");
            TestFolders.Write(folder, "Orders.aspx", Page);
            TestFolders.Write(folder, "Orders.aspx.cs", Code);
            await using McpClient client = await Start(["--mcp", folder]);

            string declared = Text(await Call(client, McpTools.Definition, At("Pay_Click")));
            Assert.True(declared.Contains("Orders.aspx.cs", StringComparison.Ordinal) && declared.Contains("\"line\":7", StringComparison.Ordinal), $"The event's method was to be found in the code: {declared}");
            declared = Text(await Call(client, McpTools.Definition, At("Total")));
            Assert.True(declared.Contains("Orders.aspx.cs", StringComparison.Ordinal) && declared.Contains("\"line\":11", StringComparison.Ordinal), $"The page's C# was to lead to the code: {declared}");

            string used = Text(await Call(client, McpTools.Usages, At("Pay_Click")));
            Assert.True(used.Contains("Orders.aspx\"", StringComparison.Ordinal), $"The event was to be among its method's uses: {used}");

            string title = PageWords.CreateHandlerFix(name: "SendAll", file: "Orders.aspx.cs").English;
            Assert.Contains("SendAll", Text(await Call(client, McpTools.CodeActions, At("SendAll"))), StringComparison.Ordinal);
            await Call(client, McpTools.ApplyCodeAction, new(At("SendAll")) { ["title"] = title });
            Assert.Contains("protected void SendAll(object sender, EventArgs e)", File.ReadAllText(code), StringComparison.Ordinal);

            // C#'s own fix, whose namespace a page imports in its own way.
            TestFolders.Write(folder, "Made.aspx", "<%@ Page Language=\"C#\" %>\n<%= new MemoryStream().Length %>\n");
            Dictionary<string, object?> made = new() { ["path"] = "Made.aspx", ["line"] = 2, ["column"] = 10 };
            string offered = Text(await Call(client, McpTools.CodeActions, made));
            Assert.Contains("using System.IO;", offered, StringComparison.Ordinal);
            await Call(client, McpTools.ApplyCodeAction, new(made) { ["title"] = "using System.IO;" });
            Assert.StartsWith("<%@ Page Language=\"C#\" %>\n<%@ Import Namespace=\"System.IO\" %>\n<%= new", File.ReadAllText(Path.Combine(folder, "Made.aspx")), StringComparison.Ordinal);

            await Call(client, McpTools.Rename, new(At("Total")) { ["newName"] = "Sum" });
            Assert.Contains("<%= Sum() %>", File.ReadAllText(page), StringComparison.Ordinal);
            Assert.Contains("protected int Sum()", File.ReadAllText(code), StringComparison.Ordinal);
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
