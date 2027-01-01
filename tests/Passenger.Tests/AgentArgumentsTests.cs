using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Passenger.App;
using Passenger.App.CSharp;
using Passenger.App.Mcp;
using Passenger.App.Settings;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>What the question about an agent's call shows of an argument that is a list or an object: a line in words for
/// each thing it asks, never the agent's JSON (#3914).</summary>
public sealed class AgentArgumentsTests
{
    private const string Changes = """
        [{"control": "PayButton", "move": [-60, 0], "set": {"Text": "Pay", "Dock": null}}, {"add": "Button", "name": "CancelIt", "at": [10, 62], "on": {"Click": ""}},
         {"control": ["PayButton", "CancelIt"], "arrange": "sameWidth", "order": "front"}, {"control": "Old", "remove": true}, {"set": {"Text": "Till"}}]
        """;

    /// <summary>An argument of each tool that asks whose value is no plain one.</summary>
    private static readonly Dictionary<(string Tool, string Parameter), string> Given = new()
    {
        [(McpTools.AppClick, "modifiers")] = """["shift", "alt"]""",
        [(McpTools.AppScroll, "modifiers")] = """["shift"]""",
        [(McpTools.BreakpointSet, "scenarios")] = """["unhandled"]""",
        [(McpTools.BreakpointSet, "capture")] = """["order.Total", "count"]""",
        [(McpTools.UiDesign, "changes")] = Changes,
        [(McpTools.EngineEditor, "properties")] = """{"position": {"x": 3, "y": 4}, "visible": false, "text": "Say \"hi\""}""",
        [(McpTools.SettingsSet, "changes")] = """{"editorFontSize": 15, "terminalShell": null}""",
        [(McpTools.Refactor, "options")] = """{"name": "Total", "parameters": [{"from": "a", "name": "b"}, {"type": "int", "name": "c", "callValue": "0"}]}""",
        [(McpTools.VcsCommit, "paths")] = """["Till.cs", "Shop/Sale.cs"]""",
        [(McpTools.VcsCommit, "lines")] = """{"Till.cs": "3-5"}""",
    };

    /// <summary>What the question shows wrong of a tool's arguments that are no plain values, one without an example here
    /// among them; none where all stand in words.</summary>
    internal static IEnumerable<string> Wrong(string tool, JsonElement parameters)
    {
        foreach (string parameter in parameters.EnumerateObject().Where(p => !Plain(p.Value)).Select(p => p.Name))
        {
            if (!Given.TryGetValue((tool, parameter), out string? json))
            {
                yield return $"{tool}'s {parameter} is a list or an object AgentArgumentsTests has no example of";
                continue;
            }
            string[] shown = [.. ArgumentsInWords.Lines(tool, parameter, JsonDocument.Parse(json).RootElement).Select(line => line.English)];
            if (shown.Length == 0 || shown.Any(line => line.Length == 0 || line.AsSpan().ContainsAny("{}[]") || line.Contains("\":", StringComparison.Ordinal)))
            {
                yield return $"{tool}'s {parameter} is shown as: {string.Join(" | ", shown)}";
            }
        }

        static bool Plain(JsonElement schema) => schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty("type", out JsonElement type)
            && (type.ValueKind == JsonValueKind.String ? [type.GetString()] : type.EnumerateArray().Select(t => t.GetString())).All(t => t is not ("array" or "object"));
    }

    [Fact]
    public void A_forms_changes_are_told_one_a_line_by_what_is_done_and_a_setting_by_its_name_in_Settings()
    {
        IReadOnlyList<Words> lines = ArgumentsInWords.Lines(McpTools.UiDesign, "changes", JsonDocument.Parse(Changes).RootElement);
        Assert.Equal(
        [
            Line("PayButton", AgentArgumentWords.DesignMoved(x: Numbers.Words(-60), y: Numbers.Words(0)), AgentArgumentWords.DesignSet(property: "Text", value: "Pay"), AgentArgumentWords.DesignReset("Dock")),
            Line("CancelIt", AgentArgumentWords.DesignAdded("Button"), AgentArgumentWords.DesignPlaced(x: Numbers.Words(10), y: Numbers.Words(62)), AgentArgumentWords.DesignHandledUsual("Click")),
            Line("PayButton, CancelIt", ActionTitles.FormSameWidth, ActionTitles.FormBringToFront),
            Line("Old", AgentArgumentWords.DesignRemoved),
            Line(AgentArgumentWords.DesignedForm.English, AgentArgumentWords.DesignSet(property: "Text", value: "Till")),
        ], lines.Select(line => line.English));
        // Some agents send a list as its text.
        Assert.Equal(lines.Select(l => l.English), ArgumentsInWords.Lines(McpTools.UiDesign, "changes", JsonSerializer.SerializeToElement(Changes)).Select(l => l.English));

        Words size = Assert.Single(ArgumentsInWords.Lines(McpTools.SettingsSet, "changes", JsonDocument.Parse("""{"editorFontSize": 15}""").RootElement));
        Assert.Contains(Declared.Every.First(s => s.MemberPath == "editorFontSize").Row!.Label.English, size.English, StringComparison.Ordinal);

        // A file is named whole, and each parameter of a signature stands on a line of its own, under the command's own name.
        Words file = Assert.Single(ArgumentsInWords.Lines(McpTools.VcsCommit, "lines", JsonDocument.Parse("""{"Shop.Core/Till.cs": "3-5"}""").RootElement));
        Assert.Equal(AgentArgumentWords.NamedValue(name: "Shop.Core/Till.cs", value: "3-5").English, file.English);
        IReadOnlyList<Words> options = ArgumentsInWords.Lines(McpTools.Refactor, "options", JsonDocument.Parse(Given[(McpTools.Refactor, "options")]).RootElement);
        Assert.Equal(3, options.Count);
        Assert.All(options.Skip(1), parameter => Assert.StartsWith(AssistWords.Parameters.English, parameter.English, StringComparison.Ordinal));
        Assert.True(options[1].English.Contains(AgentArgumentWords.OldName.English, StringComparison.Ordinal) && options[2].English.Contains(AssistWords.ValuePassedByEveryCall.English, StringComparison.Ordinal),
            $"A signature's parameters are told as: {string.Join(" | ", options.Select(o => o.English))}");
        Words kind = Assert.Single(ArgumentsInWords.Lines(McpTools.Refactor, "kind", JsonSerializer.SerializeToElement("change_signature")));
        Assert.Equal(ActionTitles.ChangeSignature.TrimmedEnd('…').English, kind.English);

        static string Line(string control, params Words[] done) => AgentArgumentWords.DesignLine(control: control, changes: Words.Joined(", ", done)).English;
    }

    /// <summary>A list longer than is read at a glance shows its first lines and how many more there are, and every one once
    /// asked, before the question is answered.</summary>
    [AvaloniaFact]
    public void A_long_list_shows_its_first_lines_and_all_of_them_once_asked()
    {
        IReadOnlyList<Words> lines = [.. Enumerable.Range(1, 30).Select(at => Words.Verbatim($"Button{at}: removed"))];
        AgentToolDialog dialog = new(Words.Verbatim("Agent"), ToolsInWords.Does(McpTools.UiDesign)!, ownWindows: false, [AskedRow.Of(AgentArgumentWords.DesignChanges, lines)], always: true);
        dialog.Show();
        Ui.Settle();
        SelectableWords shown = dialog.GetLogicalDescendants().OfType<SelectableWords>().Single(w => w.Text?.Contains("Button1:", StringComparison.Ordinal) == true);
        Assert.Contains($"Button{AskedRow.FirstLines}:", shown.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Button30:", shown.Text, StringComparison.Ordinal);
        Ui.Click(dialog.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, SharedWords.ShowAllLines(lines.Count).Shown)));
        Assert.Contains("Button30:", shown.Text, StringComparison.Ordinal);
        Assert.Null(dialog.Answered);
        dialog.Close();
    }
}
