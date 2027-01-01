using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Passenger.App.Showing;
using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.App.Mcp;

/// <summary>A Windows Forms form changed in its design, for an agent that names its controls: the changes of a call made as the
/// designer makes them, all as one step of Undo or none, answered with how the form then looks.</summary>
public sealed partial class PassengerTools
{
    [McpServerTool(Name = McpTools.UiDesign, Title = "Design a form", Destructive = true), Description(
        "Changes a Windows Forms form as its designer does; answers as ui_show. changes: a list, made in order as one " +
        "step of Undo, all or none, each {control: a name or several (none: the form), with any of set: {Text: Pay, Dock: null} " +
        "(null: the default), at: [x, y] in its holder, size: [w, h], move: [dx, dy], to: a holder, order: front or back, on: " +
        "{Click: a method, empty for the usual name, null for none}, remove: true, arrange: lefts, centers, rights, tops, middles, " +
        "bottoms, sameWidth, sameHeight, sameSize, spaceAcross or spaceDown, by the last named}; or for a new one {add: Button, " +
        "name, to, and any of these}.")]
    public Task<CallToolResult> UiDesign(string path, JsonElement changes, CancellationToken cancel = default) => OnUi(cancel, async () =>
    {
        string full = Resolve(path, changes: true);
        IReadOnlyList<FormChange> asked = [.. ChangesOf(changes)];
        foreach (OpenDocument open in Editors.Documents.Where(d => WinForms.FormFiles.ReadFor(full, d.Path)).ToList())
        {
            await open.TakeDiskTextAsync(cancel);
        }
        List<string> said = [];
        ShownPicture shown = await window.ChangeFormAsync(full, asked, new ShownAs(null, null, 2, null), said, cancel);
        await SaveLandedAsync(cancel);
        return await ShownAnswerAsync(shown, null, null, picture: true, string.Concat(said.Select(s => s + "\n")), cancel);
    });

    /// <summary>What a change may hold, for one that names anything else to be told.</summary>
    private static readonly string[] ChangeMembers = ["control", "add", "name", "to", "set", "at", "size", "move", "arrange", "order", "on", "remove"];

    /// <summary>The changes an agent asks, for the question about them; null where they can't be read, which the call then says.</summary>
    internal static IReadOnlyList<FormChange>? ChangesRead(JsonElement given)
    {
        try
        {
            return [.. ChangesOf(given)];
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static IEnumerable<FormChange> ChangesOf(JsonElement given)
    {
        // Some agents send a list as its text.
        JsonElement changes = given.ValueKind == JsonValueKind.String && ListIn(given.GetString()!) is { } read ? read : given;
        IReadOnlyList<JsonElement> each = changes.ValueKind switch
        {
            JsonValueKind.Array => [.. changes.EnumerateArray()],
            JsonValueKind.Object => [changes],
            _ => [],
        };
        return each.Count == 0 ? throw new ArgumentException("changes is a list: [{\"control\": \"PayButton\", \"set\": {\"Text\": \"Pay\"}}]") : each.Select(ChangeOf);
    }

    private static JsonElement? ListIn(string text)
    {
        try
        {
            using JsonDocument read = JsonDocument.Parse(text);
            return read.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static FormChange ChangeOf(JsonElement change)
    {
        if (change.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException($"A change is an object of {Plural.Listed(ChangeMembers)}, not {change}");
        }
        if (change.EnumerateObject().Select(p => p.Name).FirstOrDefault(name => !ChangeMembers.Contains(name, StringComparer.Ordinal)) is { } unknown)
        {
            throw new ArgumentException($"A change has no {unknown}: it holds {Plural.Listed(ChangeMembers)}; a property goes in set");
        }
        return new FormChange(JsonMembers.Text(change, "control") is { } one ? [one] : JsonMembers.Texts(change, "control") is { Count: > 0 } several ? several : [string.Empty])
        {
            Add = JsonMembers.Text(change, "add"),
            Name = JsonMembers.Text(change, "name"),
            To = JsonMembers.Text(change, "to"),
            Set = [.. JsonMembers.Properties(change, "set").Select(p => (p.Name, p.Value.ValueKind == JsonValueKind.Null ? null : p.Value.ToString()))],
            At = PairIn(change, "at"),
            Size = PairIn(change, "size"),
            Move = PairIn(change, "move"),
            Arrange = JsonMembers.Text(change, "arrange") is not { } how ? null
                : Enum.TryParse(how, ignoreCase: true, out FormArrangement arranged) && Enum.IsDefined(arranged) ? arranged
                : throw new ArgumentException($"Nothing is arranged {how}: there are {string.Join(", ", Enum.GetNames<FormArrangement>())}"),
            Front = JsonMembers.Text(change, "order") switch
            {
                null => null,
                "front" => true,
                "back" => false,
                string order => throw new ArgumentException($"order is front or back, not {order}"),
            },
            On = [.. JsonMembers.Properties(change, "on").Select(p => (p.Name, p.Value.ValueKind == JsonValueKind.Null ? null : p.Value.ToString()))],
            Remove = JsonMembers.Bool(change, "remove") == true,
        };
    }

    private static (int, int)? PairIn(JsonElement change, string name)
    {
        if (JsonMembers.Value(change, name) is not { ValueKind: not JsonValueKind.Null } given)
        {
            return null;
        }
        return JsonMembers.Items(change, name) is [{ ValueKind: JsonValueKind.Number } first, { ValueKind: JsonValueKind.Number } second] && first.TryGetInt32(out int across) && second.TryGetInt32(out int down)
            ? (across, down) : throw new ArgumentException($"{name} is two whole numbers, as [12, 36], not {given}");
    }
}
