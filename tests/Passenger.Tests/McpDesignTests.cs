using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Avalonia.Headless.XUnit;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App;
using Passenger.App.Editors;
using Passenger.App.Mcp;
using Passenger.App.State;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>An agent changing a Windows Forms form by its controls' names (ui_design): several changes written at once as the
/// designer writes them, answered with how the form then looks, one step of Undo, and none of them where one can't be made: in C#, in Visual Basic,
/// in a localizable form, and on a machine whose language writes numbers and lists of them another way.</summary>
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

    private const string BasicForm = """
        Partial Class PayForm
            Inherits System.Windows.Forms.Form

            Private Sub InitializeComponent()
                Me.PayButton = New System.Windows.Forms.Button()
                Me.SuspendLayout()
                Me.PayButton.Location = New System.Drawing.Point(250, 62)
                Me.PayButton.Name = "PayButton"
                Me.PayButton.Size = New System.Drawing.Size(120, 30)
                Me.PayButton.Text = "Pay now"
                Me.ClientSize = New System.Drawing.Size(320, 110)
                Me.Controls.Add(Me.PayButton)
                Me.Name = "PayForm"
                Me.Text = "Pay"
                Me.ResumeLayout(False)
            End Sub

            Friend WithEvents PayButton As System.Windows.Forms.Button
        End Class
        """;

    /// <summary>Beside a person who types in the form's code all the while a call is under way: not a letter of it goes, and the
    /// call, made of the code as it was, is refused whole or comes before or after it, never over it.</summary>
    [AvaloniaFact]
    public void What_a_person_types_into_the_forms_code_while_it_is_changed_stays()
    {
        string folder = Plain("typed");
        string code = Path.Combine(folder, "PayForm.cs"), designer = Path.Combine(folder, "PayForm.Designer.cs");
        File.WriteAllText(Path.Combine(folder, "Till.csproj"),
            """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net11.0-windows</TargetFramework><UseWindowsForms>true</UseWindowsForms><EnableWindowsTargeting>true</EnableWindowsTargeting></PropertyGroup></Project>""");
        File.WriteAllText(code, "namespace Till;\n\npublic partial class PayForm : System.Windows.Forms.Form\n{\n    public PayForm()\n    {\n        InitializeComponent();\n    }\n}\n// ");
        File.WriteAllText(designer, Form);
        MainWindow window = AgentsWindow(folder, languageServer: false);
        McpClient? client = null;
        try
        {
            window.EditorArea.SetLayout(PaneKind.Form, new PaneLayout(PaneView.Editor));
            window.OpenFile(code);
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            editor.Focus();
            Ui.Run(window, EditorActions.TextEnd);
            client = Ui.Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
            McpClient agent = client;
            Task<CallToolResult> changing = Waiting.Apart(() => Result(agent, McpTools.UiDesign, new()
            {
                ["path"] = "PayForm.cs",
                ["changes"] = JsonNode.Parse("""
                    [{"control": "PayButton", "on": {"Click": ""}}, {"add": "Button"}, {"add": "Button"}, {"add": "Button"}, {"add": "Button"}, {"add": "Button"}]
                    """),
            }));
            Press(Question(window, "the question for ui_design"), McpWords.AllowOnce.English);
            window.Activate();
            editor.Focus();
            int typed = 0;
            while (!changing.IsCompleted)
            {
                Ui.Type(window, "x", "x", settle: false);
                typed++;
                Ui.Hold(TimeSpan.FromMilliseconds(20), "a person types at a person's pace");
            }
            CallToolResult done = Ui.Await(changing, "the form's change");
            string now = window.EditorArea.TextOf(code)!.ToString();
            Assert.True(typed > 10 && now.Contains("// " + new string('x', typed), StringComparison.Ordinal), $"Of {typed} letters typed while the form was changed the code has: {now}");
            bool changed = File.ReadAllText(designer) != Form;
            Assert.True(changed != (done.IsError == true) && changed == now.Contains("PayButton_Click(", StringComparison.Ordinal), $"The form is {(changed ? "changed" : "as it was")}, where the call said: {Text(done)}");
        }
        finally
        {
            if (client is not null)
            {
                Gone(client);
            }
            window.Close();
        }
    }

    /// <summary>The form changed by one list of changes, whatever it is written in and whatever the machine's language: an
    /// agent's numbers are the same everywhere. Windows takes a program's language from its person's settings alone, so
    /// there German is not tried.</summary>
    [Theory]
    [InlineData("cs", false, null)]
    [InlineData("cs", false, "de_DE.UTF-8")]
    [InlineData("vb", false, null)]
    [InlineData("cs", true, null)]
    public async Task A_form_is_changed_by_its_controls_names_all_at_once_or_not_at_all(string language, bool localizable, string? spoken)
    {
        Assert.SkipWhen(spoken is not null && OperatingSystem.IsWindows(), "Windows takes no program's language from its environment");
        bool basic = language == "vb";
        string folder = Plain("design");
        string code = Path.Combine(folder, $"PayForm.{language}"), designer = Path.Combine(folder, $"PayForm.Designer.{language}"), resx = Path.Combine(folder, "PayForm.resx");
        File.WriteAllText(Path.Combine(folder, $"Till.{language}proj"),
            """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net11.0-windows</TargetFramework><UseWindowsForms>true</UseWindowsForms><EnableWindowsTargeting>true</EnableWindowsTargeting></PropertyGroup></Project>""");
        File.WriteAllText(code, basic ? "Public Class PayForm\n    Private Sub PaidAt()\n    End Sub\nEnd Class\n"
            : "namespace Till;\n\npublic partial class PayForm : System.Windows.Forms.Form\n{\n    public PayForm()\n    {\n        InitializeComponent();\n    }\n\n    private void PaidAt()\n    {\n    }\n}\n");
        File.WriteAllText(designer, basic ? BasicForm : Form);
        await using McpClient client = await Start(["--mcp", folder], languageServer: false,
            environment: spoken is null ? null : new() { ["LC_ALL"] = spoken, ["LANG"] = spoken });
        if (localizable)
        {
            string made = Text(await Changed("""[{"set": {"Localizable": true}}]"""));
            Assert.True(File.Exists(resx), $"The form asked to be localizable keeps nothing in a .resx: {made}");
        }
        string before = Files();

        CallToolResult changed = await Changed("""
            [{"control": "PayButton", "move": [-60, 0], "set": {"Text": "Pay", "Font": "Segoe UI, 8.25pt", "Padding": "1, 2, 3, 4"}},
             {"add": "Label", "name": "Hint", "at": [10, 5], "set": {"Text": "Press button1"}},
             {"add": "Button", "name": "CancelIt", "at": [10, 40], "set": {"Text": "Cancel", "Size": "80, 30"}, "on": {"Click": ""}},
             {"control": ["CancelIt", "PayButton"], "arrange": "tops"}]
            """);
        string said = Text(changed);
        Assert.True(changed.IsError != true, $"Three changes of a form were refused: {said}");
        Assert.Matches(@"\bPayButton Button ""Pay"" 190,62 120x30\b", said);
        // Lined up by the last named, which the change before it had moved.
        Assert.Matches(@"\bCancelIt Button ""Cancel"" 10,62 80x30\b", said);
        Assert.Single(changed.Content.OfType<ImageContentBlock>());
        // What a localizable form reads from its .resx is written there, in any case the same numbers.
        string written = File.ReadAllText(localizable ? resx : designer);
        Assert.All(localizable ? (string[])["190, 62", "8.25pt", "1, 2, 3, 4", "10, 62", "80, 30"] : ["Point(190, 62)", basic ? "8.25!" : "8.25F", "Padding(1, 2, 3, 4)", "Point(10, 62)", "Size(80, 30)"],
            value => Assert.Contains(value, written, StringComparison.Ordinal));
        Assert.Matches(@"Controls\.Add\((Me\.)?CancelIt\)", File.ReadAllText(designer));
        // Named from the start, so a text that says the designer's own name for it is left as it is.
        Assert.Equal("Press button1", Regex.Match(Files(), "Press \\w+").Value);
        Assert.Single(Regex.Matches(Files(), "button1", RegexOptions.IgnoreCase));
        Assert.Contains(basic ? "Handles CancelIt.Click" : "CancelIt_Click(object", File.ReadAllText(code), StringComparison.Ordinal);

        // One that can't be made keeps the one before it from being written, saying which and why.
        string stands = Files();
        foreach ((string refused, string names) in ((string, string)[])
        [
            ("""[{"control": "PayButton", "set": {"Text": "Lost"}}, {"control": "Nobody", "remove": true}]""", "CancelIt"),
            ("""[{"control": "PayButton", "set": {"Text": "Lost"}}, {"control": "PayButton", "set": {"Width": "wide"}}]""", "wide"),
            ("""[{"control": "PayButton", "set": {"Text": "Lost"}}, {"add": "Buton"}]""", "Button"),
            ("""[{"control": "PayButton", "text": "Lost"}]""", "set"),
            // A word of the language, a member of Form's, one of the form's own in its code, a control's and the form's name.
            .. ((string[])[basic ? "Friend" : "checked", "Text", "PaidAt", "PayButton", "PayForm"])
                .Select(name => ("""[{"control": "PayButton", "set": {"Text": "Lost"}}, {"add": "TextBox", "name": "NAME"}]""".Replace("NAME", name, StringComparison.Ordinal), name)),
        ])
        {
            CallToolResult none = await Changed(refused);
            Assert.True(none.IsError == true && Text(none).Contains(names, StringComparison.Ordinal), $"{refused} is answered: {Text(none)}");
            Assert.Equal(stands, Files());
        }

        // A page is no form: how it is changed is said.
        File.WriteAllText(Path.Combine(folder, "Order.axaml"), "<UserControl xmlns=\"https://github.com/avaloniaui\" />");
        CallToolResult page = await Result(client, McpTools.UiDesign, new() { ["path"] = "Order.axaml", ["changes"] = new JsonArray(new JsonObject { ["remove"] = true }) });
        Assert.True(page.IsError == true && Text(page).Contains(McpTools.CodeEdit, StringComparison.Ordinal), $"A page asked to be designed is answered: {Text(page)}");

        await Call(client, McpTools.IdeAction, new() { ["action"] = EditorActions.Undo });
        Assert.True(await Waiting.UntilAsync(() => Task.FromResult(Files() == before), TimeSpan.FromMinutes(1), Cancel, TimeSpan.FromMilliseconds(100)),
            $"One Undo did not take the three changes back: {Files()}");

        // A panel hides what it lies over, so that is pointed out.
        string covered = Text(await Changed("""[{"add": "Panel", "name": "Over", "at": [240, 50], "size": [60, 60]}]"""));
        Assert.True(covered.Split('\n').Any(line => line.StartsWith("- ", StringComparison.Ordinal) && line.Contains("Over", StringComparison.Ordinal) && line.Contains("PayButton", StringComparison.Ordinal)),
            $"A panel over a button is told as: {covered}");

        // Docked, its width is its dock's: the height is made, and that the width isn't is said, with the setting it follows.
        CallToolResult docked = await Changed("""[{"control": "PayButton", "set": {"Dock": "Top"}, "size": [90, 50]}]""");
        string half = Passenger.App.Refusals.FollowsSetting(property: Passenger.Core.Words.Verbatim("PayButton.Width"), setting: Passenger.Core.Words.Verbatim("PayButton.Dock")).English;
        Assert.True(docked.IsError != true && Text(docked).Contains(half, StringComparison.Ordinal) && Regex.IsMatch(Text(docked), @"\bPayButton Button [^\n]*x50\b"),
            $"A docked button given a size is told as: {Text(docked)}");
        string twice = Text(await Changed("""[{"control": "PayButton", "set": {"Text": "Twice"}}, {"control": "PayButton", "set": {"Text": "Twice"}}]"""));
        Assert.Single(twice.Split('\n'), line => line.Contains("PayButton, Text", StringComparison.Ordinal));

        string Files() => string.Join("\n", ((string[])[code, designer, resx]).Where(File.Exists).Select(File.ReadAllText));

        Task<CallToolResult> Changed(string changes) => Result(client, McpTools.UiDesign, new() { ["path"] = Path.GetFileName(code), ["changes"] = JsonNode.Parse(changes) });
    }
}
