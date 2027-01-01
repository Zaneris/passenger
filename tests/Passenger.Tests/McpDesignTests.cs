using System.Text.Json.Nodes;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App.Mcp;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>An agent changing a Windows Forms form by its controls' names (ui_design): several changes written at once as the
/// designer writes them, answered with how the form then looks, one step of Undo, and none of them where one can't be made.</summary>
[Collection(ProcessAlone.Name)]
public sealed class McpDesignTests : McpRig
{
    private const string Form = """
        namespace Till;

        partial class PayForm
        {
            private void InitializeComponent()
            {
                PayButton = new System.Windows.Forms.Button();
                SuspendLayout();
                PayButton.Location = new System.Drawing.Point(250, 62);
                PayButton.Name = "PayButton";
                PayButton.Size = new System.Drawing.Size(120, 30);
                PayButton.Text = "Pay now";
                ClientSize = new System.Drawing.Size(320, 110);
                Controls.Add(PayButton);
                Name = "PayForm";
                Text = "Pay";
                ResumeLayout(false);
            }

            private System.Windows.Forms.Button PayButton;
        }
        """;

    [Fact]
    public async Task A_form_is_changed_by_its_controls_names_all_at_once_or_not_at_all()
    {
        string folder = Plain("design");
        string code = Path.Combine(folder, "PayForm.cs");
        string designer = Path.Combine(folder, "PayForm.Designer.cs");
        File.WriteAllText(Path.Combine(folder, "Till.csproj"),
            """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net11.0-windows</TargetFramework><UseWindowsForms>true</UseWindowsForms><EnableWindowsTargeting>true</EnableWindowsTargeting></PropertyGroup></Project>""");
        File.WriteAllText(code, "namespace Till;\n\npublic partial class PayForm : System.Windows.Forms.Form\n{\n    public PayForm()\n    {\n        InitializeComponent();\n    }\n}\n");
        File.WriteAllText(designer, Form);
        string before = File.ReadAllText(code);
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);

        CallToolResult changed = await Changed("""
            [{"control": "PayButton", "move": [-60, 0], "set": {"Text": "Pay"}},
             {"add": "Button", "name": "CancelIt", "at": [10, 40], "size": [80, 30], "set": {"Text": "Cancel"}, "on": {"Click": ""}},
             {"control": ["CancelIt", "PayButton"], "arrange": "tops"}]
            """);
        string said = Text(changed);
        Assert.True(changed.IsError != true, $"Three changes of a form were refused: {said}");
        Assert.Matches(@"\bPayButton Button ""Pay"" 190,62 120x30\b", said);
        // Lined up by the last named, which the change before it had moved.
        Assert.Matches(@"\bCancelIt Button ""Cancel"" 10,62 80x30\b", said);
        Assert.Single(changed.Content.OfType<ImageContentBlock>());
        string written = File.ReadAllText(designer);
        Assert.True(written.Contains("Point(190, 62)", StringComparison.Ordinal) && written.Contains("Controls.Add(CancelIt)", StringComparison.Ordinal) && !written.Contains("button1", StringComparison.Ordinal),
            $"The designer file says: {written}");
        Assert.Contains("CancelIt_Click(object", File.ReadAllText(code), StringComparison.Ordinal);

        // One that can't be made keeps the one before it from being written, saying which and why.
        foreach ((string refused, string names) in ((string, string)[])
        [
            ("""[{"control": "PayButton", "set": {"Text": "Lost"}}, {"control": "Nobody", "remove": true}]""", "CancelIt"),
            ("""[{"control": "PayButton", "set": {"Text": "Lost"}}, {"control": "PayButton", "set": {"Width": "wide"}}]""", "wide"),
            ("""[{"control": "PayButton", "set": {"Text": "Lost"}}, {"add": "Buton"}]""", "Button"),
            ("""[{"control": "PayButton", "text": "Lost"}]""", "set"),
        ])
        {
            CallToolResult none = await Changed(refused);
            Assert.True(none.IsError == true && Text(none).Contains(names, StringComparison.Ordinal), $"{refused} is answered: {Text(none)}");
            Assert.Equal(written, File.ReadAllText(designer));
        }

        // A page is no form: how it is changed is said.
        File.WriteAllText(Path.Combine(folder, "Order.axaml"), "<UserControl xmlns=\"https://github.com/avaloniaui\" />");
        CallToolResult page = await Result(client, McpTools.UiDesign, new() { ["path"] = "Order.axaml", ["changes"] = new JsonArray(new JsonObject { ["remove"] = true }) });
        Assert.True(page.IsError == true && Text(page).Contains(McpTools.Edit, StringComparison.Ordinal), $"A page asked to be designed is answered: {Text(page)}");

        await Call(client, McpTools.IdeAction, new() { ["action"] = EditorActions.Undo });
        Assert.True(await Waiting.UntilAsync(() => Task.FromResult(File.ReadAllText(designer) == Form && File.ReadAllText(code) == before), TimeSpan.FromMinutes(1), Cancel, TimeSpan.FromMilliseconds(100)),
            $"One Undo did not take the three changes back: {File.ReadAllText(designer)}");

        // A panel hides what it lies over, so that is pointed out.
        string covered = Text(await Changed("""[{"add": "Panel", "name": "Over", "at": [240, 50], "size": [60, 60]}]"""));
        Assert.True(covered.Split('\n').Any(line => line.StartsWith("- ", StringComparison.Ordinal) && line.Contains("Over", StringComparison.Ordinal) && line.Contains("PayButton", StringComparison.Ordinal)),
            $"A panel over a button is told as: {covered}");

        Task<CallToolResult> Changed(string changes) => Result(client, McpTools.UiDesign, new() { ["path"] = "PayForm.cs", ["changes"] = JsonNode.Parse(changes) });
    }
}
