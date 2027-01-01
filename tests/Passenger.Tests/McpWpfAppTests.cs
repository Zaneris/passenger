using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App.Mcp;
using Passenger.Core;
using Debuggees = Passenger.Tests.Debugging.Helpers.Debuggees;

namespace Passenger.Tests;

/// <summary>Agents testing a WPF app Passenger runs: tests/Debuggees/WpfTreeApp (a counter's button, a name box that greets
/// on Enter, a misspelt binding, a drop-down and a list to scroll), written into a folder of the test's own and restored
/// from the run's feed; then a Windows Forms app, tests/Debuggees/FormsTreeApp, much the same with a menu. Both run on
/// Windows alone, so elsewhere the test skips.</summary>
[Collection(ProcessAlone.Name)]
public sealed class McpWpfAppTests : McpRig
{
    /// <summary>A WPF app and a Windows Forms app as agents test them, one after the other.</summary>
    [Fact]
    public async Task Agents_run_wpf_and_windows_forms_apps_see_them_click_and_type_into_them_and_read_where_their_controls_are_written()
    {
        await Flow.StepAsync("an agent runs a wpf app sees it clicks its button types into it and reads its failed bindings", An_agent_runs_a_wpf_app_sees_it_clicks_its_button_types_into_it_and_reads_its_failed_bindings);
        await Flow.StepAsync("an agent runs a windows forms app clicks its button and menu item types into it and reads its designer lines", An_agent_runs_a_windows_forms_app_clicks_its_button_and_menu_item_types_into_it_and_reads_its_designer_lines);
    }

    /// <summary>Stop closed the app's window, as a person closes it, and the app exited by itself, which its answer says.</summary>
    private static void ClosedAsAsked(string stopped) =>
        Assert.True(stopped.Contains(ExitCodes.Said(0), StringComparison.Ordinal), $"The app did not end by its window's close: {stopped}");

    /// <summary>The pointer can't be left to rest here, as the framework reads the real one: the agent is refused, and what the
    /// test reads next of the button's presses says none came of it.</summary>
    private async Task RefusesToRestAsync(McpClient client)
    {
        CallToolResult rested = await Result(client, McpTools.UiUse, new() { ["action"] = "click", ["control"] = "#Count", ["count"] = 0 });
        Assert.True(rested.IsError == true, $"Resting the pointer in an app that reads the person's own answered: {Text(rested)}");
    }

    private async Task An_agent_runs_a_wpf_app_sees_it_clicks_its_button_types_into_it_and_reads_its_failed_bindings()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "WPF runs on Windows alone");
        string wpf = PathNames.Canonical(TestFolders.Create("mcpwpf-"));
        DeleteAtEnd(wpf);
        await TestFolders.PrepareAsync(async () =>
        {
            foreach (string file in Directory.GetFiles(Debuggees.Source("WpfTreeApp")))
            {
                File.Copy(file, Path.Combine(wpf, Path.GetFileName(file)));
            }
            await Restore.RunAsync(WpfApp.Project(wpf, "WpfTreeApp"));
        }, wpf);
        // The inspector traces to a file a failure quotes: the variable is the started Passenger's, never this process's.
        string trace = Path.Combine(wpf, "inspector.log");
        await using McpClient client = await Start(["--mcp", wpf], environment: new() { [Passenger.Inspector.Wire.TraceVariable] = trace }, languageServer: false);
        JsonElement built = await Call(client, McpTools.ProjectBuild);
        Assert.True(built.GetProperty("succeeded").GetBoolean(), $"The app did not build: {built}");
        // Its window by its file, before anything runs: drawn, each element at its line, and the bound ones that show nothing named.
        CallToolResult drawn = await Result(client, McpTools.UiShow, new() { ["path"] = "MainWindow.xaml" });
        Assert.True(drawn.IsError != true && drawn.Content.OfType<ImageContentBlock>().Count() == 1, $"The window's page was not drawn: {Text(drawn)}");
        Assert.Matches(@"Count Button ""Count"" [^\n]*:11", Text(drawn));
        Assert.Matches(@"lines 6, 7\b", Text(drawn));
        CallToolResult sized = await Result(client, McpTools.UiShow, new() { ["path"] = "MainWindow.xaml", ["size"] = "phone" });
        Assert.True(sized.IsError == true, $"A WPF page, drawn at its own size alone, took a phone's: {Text(sized)}");
        JsonElement ran = await Call(client, McpTools.RunStart, new() { ["waitSeconds"] = 0 });
        Assert.True(ran.GetProperty("stillRunning").GetBoolean(), $"The app ended as it started: {ran}");

        string windows = Text(await Call(client, McpTools.UiTree, new() { ["depth"] = 0 }));
        Assert.StartsWith("WPF ", AppTreeWindows.App(windows).Framework, StringComparison.Ordinal);
        Assert.True(AppTreeWindows.Of(windows).Count == 1,
            $"The app's windows are {windows}; the inspector traced:\n{(File.Exists(trace) ? Ui.Shared(trace) : "(nothing)")}");
        AppTreeWindows.Window main = AppTreeWindows.Of(windows)[0];
        Assert.Equal("WPF Tree App", main.Title);

        CallToolResult picture = await Result(client, McpTools.UiShow);
        Assert.True(picture.IsError != true && picture.Content.OfType<ImageContentBlock>().Count() == 1,
            $"The app drew no picture: {Text(picture)}; the inspector traced:\n{(File.Exists(trace) ? Ui.Shared(trace) : "(nothing)")}");
        ImageContentBlock image = picture.Content.OfType<ImageContentBlock>().Single();
        double scaling = main.Scaling;
        (int width, int height) = PngSize(image.DecodedData.ToArray());
        Assert.True(Math.Abs(width - (main.Width * scaling)) <= 1 && Math.Abs(height - (main.Height * scaling)) <= 1,
            $"The picture is {width}x{height} pixels for a window of {main}");
        Assert.True(image.DecodedData.Length > 4000, $"The app's picture is {image.DecodedData.Length} bytes, as a blank one would be");

        Assert.Contains("Button#Count \"Count\"", Text(await Call(client, McpTools.UiTree, new() { ["filter"] = "Button" })), StringComparison.Ordinal);
        string clicked = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "click", ["control"] = "#Count" }));
        Assert.StartsWith("Clicked Button#Count @", clicked, StringComparison.Ordinal);
        await RefusesToRestAsync(client);
        Assert.Contains("\"Clicked once\"", Text(await Call(client, McpTools.UiTree, new() { ["control"] = "#Counter" })), StringComparison.Ordinal);

        JsonElement button = await Call(client, McpTools.UiElement, new() { ["control"] = "#Count" });
        JsonElement margin = Assert.Single(button.GetProperty("properties").EnumerateArray(), p => p.GetProperty("name").GetString() == "Margin");
        Assert.True(margin.GetProperty("source").GetString() == "Style" && margin.GetProperty("place").GetString()!.StartsWith("App.xaml:", StringComparison.Ordinal),
            $"The button's margin did not come from App.xaml's style: {margin}");
        JsonElement[] styles = [.. button.GetProperty("styles").EnumerateArray()];
        Assert.Contains(styles, s => s.GetProperty("selector").GetString() == "Style TargetType=Button" && s.GetProperty("applies").GetBoolean());
        Assert.Contains(styles, s => s.GetProperty("selector").GetString() == "Trigger IsMouseOver=True" && !s.GetProperty("applies").GetBoolean()
            && s.GetProperty("whyNot").GetString() == "IsMouseOver is False, not True");

        Assert.Contains("it shows \"Ada\"", Text(await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["control"] = "#NameBox", ["text"] = "Ada" })), StringComparison.Ordinal);
        await Call(client, McpTools.UiUse, new() { ["action"] = "key", ["keys"] = "Enter" });
        Assert.Contains("\"Hello, Ada\"", Text(await Call(client, McpTools.UiTree, new() { ["control"] = "#Hello" })), StringComparison.Ordinal);
        Assert.Contains("it shows \"Grace\"", Text(await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["control"] = "#NameBox", ["text"] = "Grace", ["replace"] = true })), StringComparison.Ordinal);
        // Keys pressed by the characters a US keyboard types, a shifted one Shift's.
        string punctuated = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "key", ["control"] = "#NameBox", ["keys"] = "/ ? + = [ } ` ~ \\ |" }));
        Assert.True(punctuated.Contains("it shows \"Grace/?+=[}`~\\|\"", StringComparison.Ordinal), $"The punctuation keys pressed by their characters typed something else: {punctuated}");

        await Call(client, McpTools.UiUse, new() { ["action"] = "click", ["control"] = "#Colour" });
        string picked = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "click", ["control"] = "ComboBoxItem \"Blue\"" }));
        string colour = Text(await Call(client, McpTools.UiTree, new() { ["filter"] = "#Colour" }));
        Assert.True(colour.Contains("ComboBox#Colour \"Blue\"", StringComparison.Ordinal), $"Blue, clicked in the drop-down ({picked}), is not chosen: {colour}");

        Assert.Contains("ScrollViewer", Text(await Call(client, McpTools.UiUse, new() { ["action"] = "scroll", ["control"] = "#List", ["dy"] = 3 })), StringComparison.Ordinal);

        JsonElement failed = Assert.Single((await Call(client, McpTools.CodeProblems, new() { ["bindings"] = true })).EnumerateArray());
        Assert.Equal(("TextBlock#Caption", "Nmae", "Name"), (failed.GetProperty("control").GetString(), failed.GetProperty("path").GetString(),
            failed.GetProperty("nearest").EnumerateArray().Single().GetString()));
        Assert.StartsWith("MainWindow.xaml:", failed.GetProperty("place").GetString(), StringComparison.Ordinal);

        ClosedAsAsked(Text(await Call(client, McpTools.RunStop)));
    }

    private async Task An_agent_runs_a_windows_forms_app_clicks_its_button_and_menu_item_types_into_it_and_reads_its_designer_lines()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows Forms runs on Windows alone");
        string forms = PathNames.Canonical(TestFolders.Create("mcpforms-"));
        DeleteAtEnd(forms);
        await TestFolders.PrepareAsync(async () =>
        {
            foreach (string file in Directory.GetFiles(Debuggees.Source("FormsTreeApp")))
            {
                File.Copy(file, Path.Combine(forms, Path.GetFileName(file)));
            }
            await Restore.RunAsync(WpfApp.Project(forms, "FormsTreeApp", forms: true));
        }, forms);
        string trace = Path.Combine(forms, "inspector.log");
        string Traced() => File.Exists(trace) ? Ui.Shared(trace) : "(nothing)";
        await using McpClient client = await Start(["--mcp", forms], environment: new() { [Passenger.Inspector.Wire.TraceVariable] = trace }, languageServer: false);
        JsonElement built = await Call(client, McpTools.ProjectBuild);
        Assert.True(built.GetProperty("succeeded").GetBoolean(), $"The app did not build: {built}");
        JsonElement ran = await Call(client, McpTools.RunStart, new() { ["waitSeconds"] = 0 });
        Assert.True(ran.GetProperty("stillRunning").GetBoolean(), $"The app ended as it started: {ran}");

        string windows = Text(await Call(client, McpTools.UiTree, new() { ["depth"] = 0 }));
        Assert.StartsWith("Windows Forms ", AppTreeWindows.App(windows).Framework, StringComparison.Ordinal);
        Assert.True(AppTreeWindows.Of(windows).Count == 1, $"The app's windows are {windows}; the inspector traced:\n{Traced()}");
        AppTreeWindows.Window main = AppTreeWindows.Of(windows)[0];
        Assert.Equal("Forms Tree App", main.Title);

        CallToolResult picture = await Result(client, McpTools.UiShow);
        Assert.True(picture.IsError != true && picture.Content.OfType<ImageContentBlock>().Count() == 1, $"The app drew no picture: {Text(picture)}; the inspector traced:\n{Traced()}");
        ImageContentBlock image = picture.Content.OfType<ImageContentBlock>().Single();
        (int width, int height) = PngSize(image.DecodedData.ToArray());
        Assert.True(width == (int)main.Width && height == (int)main.Height, $"The picture is {width}x{height} pixels for a window of {main}");
        Assert.True(image.DecodedData.Length > 4000, $"The app's picture is {image.DecodedData.Length} bytes, as a blank one would be");

        Assert.Contains("Button#Count \"Count\"", Text(await Call(client, McpTools.UiTree, new() { ["filter"] = "Button" })), StringComparison.Ordinal);
        string clicked = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "click", ["control"] = "#Count" }));
        Assert.StartsWith("Clicked Button#Count @", clicked, StringComparison.Ordinal);
        await RefusesToRestAsync(client);
        Assert.Contains("\"Clicked once\"", Text(await Call(client, McpTools.UiTree, new() { ["control"] = "#Counter" })), StringComparison.Ordinal);

        JsonElement button = await Call(client, McpTools.UiElement, new() { ["control"] = "#Count" });
        JsonElement text = Assert.Single(button.GetProperty("properties").EnumerateArray(), p => p.GetProperty("name").GetString() == "Text");
        Assert.True(text.GetProperty("place").GetString()!.StartsWith("MainForm.Designer.cs:", StringComparison.Ordinal), $"The button's text is not placed in its designer code: {text}");

        // Two chords in one call each hold their own Shift as their key runs; a replace with nothing empties the box.
        string pressed = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "key", ["control"] = "#NameBox", ["keys"] = "shift+A shift+B" }));
        string typed = Text(await Call(client, McpTools.UiTree, new() { ["control"] = "#NameBox" }));
        Assert.True(typed.Contains("\"AB\"", StringComparison.Ordinal), $"shift+A shift+B typed {typed}, where it types AB (the keys answered {pressed})");
        string emptied = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["control"] = "#NameBox", ["text"] = "", ["replace"] = true }));
        string empty = Text(await Call(client, McpTools.UiTree, new() { ["control"] = "#NameBox" }));
        Assert.True(!empty.Contains("AB", StringComparison.Ordinal), $"An empty replace left {empty}, where it empties the box (it answered {emptied})");
        Assert.Contains("it shows \"Ada\"", Text(await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["control"] = "#NameBox", ["text"] = "Ada" })), StringComparison.Ordinal);
        await Call(client, McpTools.UiUse, new() { ["action"] = "key", ["keys"] = "Enter" });
        Assert.Contains("\"Hello, Ada\"", Text(await Call(client, McpTools.UiTree, new() { ["control"] = "#Hello" })), StringComparison.Ordinal);
        await Call(client, McpTools.UiUse, new() { ["action"] = "click", ["control"] = "#HelpItem" });
        Assert.Contains("\"Help asked\"", Text(await Call(client, McpTools.UiTree, new() { ["control"] = "#Hello" })), StringComparison.Ordinal);
        Assert.Contains("ListBox#List", Text(await Call(client, McpTools.UiUse, new() { ["action"] = "scroll", ["control"] = "#List", ["dy"] = 3 })), StringComparison.Ordinal);

        // A password box's text, whatever its password character, reaches an agent only as dots: in the tree and its details.
        string secret = Text(await Call(client, McpTools.UiTree, new() { ["control"] = "#Secret" }));
        Assert.True(secret.Contains("\"•••••••\"", StringComparison.Ordinal) && !secret.Contains("hunter2", StringComparison.Ordinal), $"The password box showed an agent {secret}");
        JsonElement masked = await Call(client, McpTools.UiElement, new() { ["control"] = "#Secret" });
        Assert.False(masked.ToString().Contains("hunter2", StringComparison.Ordinal), $"The password box's details showed an agent its text: {masked}");

        ClosedAsAsked(Text(await Call(client, McpTools.RunStop)));
    }
}
