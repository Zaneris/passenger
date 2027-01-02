using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App;
using Passenger.App.Mcp;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using SkiaSharp;

namespace Passenger.Tests;

/// <summary>An agent beside a person shown a page and a form by naming their files (ui_show): the picture, and in words each
/// part's place and line and what is cut off, covered or faint; as somebody else will see it, dark or on a phone; a mistake
/// in place of a picture; and the person's window exactly as it was.</summary>
[Collection(ProcessAlone.Name)]
public sealed class McpShowTests(AgentAppFolder app) : McpRig, IClassFixture<AgentAppFolder>
{
    private const string Page = """
        <UserControl xmlns="https://github.com/avaloniaui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                     Width="300" Height="200" Background="White">
          <Grid>
            <TextBlock x:Name="Faint" Text="Hard to read" FontSize="16" Foreground="#DDDDDD" VerticalAlignment="Top" />
            <Button x:Name="Past" Content="Go" Width="150" Height="30" Margin="220,60,0,0" HorizontalAlignment="Left" VerticalAlignment="Top" />
            <Button x:Name="Under" Content="A" Width="60" Height="30" Margin="10,120,0,0" HorizontalAlignment="Left" VerticalAlignment="Top" />
            <Button x:Name="Over" Content="B" Width="60" Height="30" Margin="40,130,0,0" HorizontalAlignment="Left" VerticalAlignment="Top" />
          </Grid>
        </UserControl>
        """;

    private const string Form = """
        namespace Till;

        partial class PayForm
        {
            private void InitializeComponent()
            {
                PayButton = new System.Windows.Forms.Button();
                SuspendLayout();
                PayButton.Location = new System.Drawing.Point(250, 60);
                PayButton.Name = "PayButton";
                PayButton.Size = new System.Drawing.Size(120, 30);
                PayButton.Text = "Pay now";
                Store = new System.Windows.Forms.TextBox();
                Store.Location = new System.Drawing.Point(10, 10);
                Store.Name = "Store";
                Store.Size = new System.Drawing.Size(200, 23);
                Store.Text = "Server=db;User Id=shop;Password=hunter2secret";
                ClientSize = new System.Drawing.Size(320, 110);
                Controls.Add(PayButton);
                Controls.Add(Store);
                Text = "Pay";
                ResumeLayout(false);
            }

            private System.Windows.Forms.Button PayButton;
            private System.Windows.Forms.TextBox Store;
        }
        """;

    [AvaloniaFact]
    public void An_agent_is_shown_a_page_and_a_form_by_their_files_while_the_persons_window_stays_as_it_was()
    {
        MainWindow window = AgentsWindow(app.Folder, languageServer: false);
        McpClient? client = null;
        try
        {
            Ui.Run(window, AppActions.Build);
            Ui.Settle();
            Write("Notes.txt", string.Concat(Enumerable.Range(0, 300).Select(i => $"line {i}\n")));
            Write("Order.axaml", Page);
            Write("Till/Till.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net11.0-windows</TargetFramework><UseWindowsForms>true</UseWindowsForms></PropertyGroup></Project>""");
            Write("Till/PayForm.cs", "namespace Till;\npublic partial class PayForm : System.Windows.Forms.Form { public PayForm() => InitializeComponent(); }\n");
            Write("Till/PayForm.Designer.cs", Form);
            window.OpenFile(Path.Combine(app.Folder, "MainWindow.axaml.cs"));
            window.OpenFile(Path.Combine(app.Folder, "Notes.txt"));
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            int at = editor.Document.Snapshot.ToString().IndexOf("line 200", StringComparison.Ordinal);
            editor.Focus();
            editor.AccessibleText.Select(new TextRange(at, 8));
            Ui.Settle();
            Assert.True(editor.ScrollOffset.Y > 0, "The person's file is not scrolled, so it could not show that it stays where it is");
            string stood = Stands(window);
            client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");

            CallToolResult page = Shown("Order.axaml");
            string said = Text(page);
            Assert.Matches(@"\bPast Button ""Go"" 220,60 150x30 :5\b", said);
            string[] facts = [.. said.Split('\n').Where(line => line.StartsWith("- ", StringComparison.Ordinal))];
            Assert.True(facts.Length == 3 && facts.Any(f => f.Contains("Past", StringComparison.Ordinal) && f.Contains("70", StringComparison.Ordinal))
                && facts.Any(f => f.Contains("Under", StringComparison.Ordinal) && f.Contains("Over", StringComparison.Ordinal))
                && facts.Any(f => f.Contains("Faint", StringComparison.Ordinal) && f.Contains("#dddddd", StringComparison.Ordinal)),
                $"A page with a button past its edge, two over each other and faint words is told as: {said}");
            Assert.Equal((600, 400), PngSize(Picture(page)));

            // The same page as somebody else sees it, and one element of it.
            string phone = Text(Shown("Order.axaml", ("size", "phone")));
            Assert.Contains("412x915", phone, StringComparison.Ordinal);
            string one = Text(Shown("Order.axaml", ("element", "Past"), ("picture", false)));
            Assert.True(one.Contains("Past Button", StringComparison.Ordinal) && !one.Contains("Under Button", StringComparison.Ordinal), $"One element asked for is told as: {one}");
            uint light = Corner(Shown("MainWindow.axaml", ("theme", "light")));
            uint dark = Corner(Shown("MainWindow.axaml", ("theme", "dark")));
            Assert.True(ThemeColours.Luminance(light) > 0.8 && ThemeColours.Luminance(dark) < 0.2, $"The page asked for light has a ground of {light:x8}, asked for dark one of {dark:x8}");

            // Words in the very color of their ground, the faintest there are.
            Write("Order.axaml", Page.Replace("Foreground=\"#DDDDDD\"", "Foreground=\"White\"", StringComparison.Ordinal));
            string unseen = Text(Shown("Order.axaml", ("element", "Faint")));
            Assert.True(unseen.Split('\n').Any(line => line.StartsWith("- Faint", StringComparison.Ordinal) && line.Contains("#ffffff", StringComparison.Ordinal)), $"White words on white are told as: {unseen}");

            // A mistake is told at its line, with no picture.
            Write("Order.axaml", Page.Replace("Foreground=\"#DDDDDD\"", "Foregroung=\"#DDDDDD\"", StringComparison.Ordinal));
            CallToolResult mistaken = Shown("Order.axaml");
            Assert.Empty(mistaken.Content.OfType<ImageContentBlock>());
            Assert.True(Text(mistaken).Contains("Foregroung", StringComparison.Ordinal) && Regex.IsMatch(Text(mistaken), @"\b4\b"), $"A misspelt property on line 4 is told as: {Text(mistaken)}");

            CallToolResult form = Shown("Till/PayForm.cs");
            Assert.Matches(@"\bPayButton Button ""Pay now"" 250,60 120x30 :9\b", Text(form));
            Assert.True(Text(form).Split('\n').Any(line => line.StartsWith("- ", StringComparison.Ordinal) && line.Contains("PayButton", StringComparison.Ordinal) && line.Contains("50", StringComparison.Ordinal)),
                $"A form whose button is 50 past its edge is told as: {Text(form)}");

            // As fine as asked, its frame as large in units at every scale; on Windows, which draws a form at one pixel a unit, the answer says so.
            CallToolResult[] scaled = [.. new[] { 1, 2, 3 }.Select(scale => Shown("Till/PayForm.cs", ("scale", scale)))];
            (int Width, int Height)[] sizes = [.. scaled.Select(s => PngSize(Picture(s)))];
            string[] units = [.. scaled.Select(s => Regex.Match(Text(s), @"\b\d+x\d+\b").Value)];
            Assert.True(sizes[0].Width == 320 && Enumerable.Range(0, 3).All(i => sizes[i] == (sizes[0].Width * (OperatingSystem.IsWindows() ? 1 : i + 1), sizes[0].Height * (OperatingSystem.IsWindows() ? 1 : i + 1))),
                $"A form asked for at 1, 2 and 3 pixels a unit is pictured at {string.Join(", ", sizes)}");
            Assert.True(units[0] == $"{sizes[0].Width}x{sizes[0].Height}" && units.Distinct().Count() == 1, $"The form's size in units goes by the scale it is drawn at: {string.Join(", ", units)}");
            Assert.Equal(OperatingSystem.IsWindows(), Regex.IsMatch(Text(scaled[2]).Split('\n')[0], @"\b3\b.*\b1\b|\b1\b.*\b3\b"));

            // A password in a box is in neither the words nor the picture.
            CallToolResult store = Shown("Till/PayForm.cs", ("element", "Store"));
            Assert.All([form, store], s => Assert.DoesNotContain("hunter2secret", Text(s), StringComparison.Ordinal));
            using (SKBitmap box = SKBitmap.Decode(Picture(store)))
            {
                Assert.True(Enumerable.Range(box.Width / 5, box.Width * 3 / 5).Select(x => box.GetPixel(x, box.Height / 2)).Distinct().Count() == 1,
                    "A box holding a connection string's password is drawn with its words in sight");
            }

            // Drawn by Passenger itself, in its own theme, beside the person's window.
            Write("Guide.md", "# The till\n\nHow a sale goes.\n");
            CallToolResult guide = Shown("Guide.md", ("theme", "dark"));
            Assert.Matches(@"\bHeading ""The till"" [^\n]* :1\b", Text(guide));
            Assert.True(ThemeColours.Luminance(Corner(guide)) < 0.2, "A page asked for dark is not dark");

            Assert.Equal(stood, Stands(window));

            // Drawing runs the project's code: once the folder isn't trusted nothing is drawn, the form looked at last neither.
            Write("Order.axaml", Page);
            using (WorkspaceTrust.Ask(app.Folder))
            {
                Ui.Settle();
                foreach (string held in (string[])["Till/PayForm.cs", "Order.axaml"])
                {
                    CallToolResult refused = Asked(held);
                    Assert.True(refused.IsError == true && Text(refused).Contains(Refusals.Untrusted.English, StringComparison.Ordinal) && !refused.Content.OfType<ImageContentBlock>().Any(),
                        $"{held} of a folder not trusted is answered: {Text(refused)}");
                }
            }
        }
        finally
        {
            if (client is not null)
            {
                Gone(client);
            }
            window.Close();
        }

        void Write(string name, string text)
        {
            string file = Path.Combine([app.Folder, .. name.Split('/')]);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }

        CallToolResult Shown(string path, params (string Name, object Value)[] how)
        {
            CallToolResult result = Asked(path, how);
            Assert.True(result.IsError != true, $"{path} was not shown: {Text(result)}");
            return result;
        }

        CallToolResult Asked(string path, params (string Name, object Value)[] how) =>
            UnaskedResult(window, client!, McpTools.UiShow, how.Append(("path", path)).ToDictionary(h => h.Item1, h => (object?)h.Item2));
    }

    private static byte[] Picture(CallToolResult shown) => Assert.Single(shown.Content.OfType<ImageContentBlock>()).DecodedData.ToArray();

    /// <summary>The colour of a picture's top left corner.</summary>
    private static uint Corner(CallToolResult shown)
    {
        using SKBitmap picture = SKBitmap.Decode(Picture(shown));
        return (uint)picture.GetPixel(2, 2);
    }

    /// <summary>What a person sees of a window that a look at another file must leave alone: its tabs, the one shown in each
    /// group and what stands beside it, the caret, what is selected and the scroll, what has the keys, and the tool windows open.</summary>
    private static string Stands(MainWindow window) => string.Join('\n',
    [
        $"tabs {string.Join(", ", window.EditorArea.TabDocuments.Select(d => d.Path))}",
        .. window.EditorArea.Groups.Select(g => $"{g.Active?.Path} {g.Editor.Selections.Primary} {g.Editor.ScrollOffset} beside {g.Side?.GetType().Name}"),
        $"keys {TopLevel.GetTopLevel(window)?.FocusManager?.GetFocusedElement()?.GetType().Name}",
        $"open {string.Join(", ", window.DockHost.Windows.Where(w => w.IsShown).Select(w => w.Id))}",
    ]);
}
