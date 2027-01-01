using System.Text.Json;
using Passenger.App.Settings;
using Passenger.App.Showing;
using Passenger.App.ToolWindows;
using Passenger.Core;

namespace Passenger.App.Mcp;

/// <summary>An agent's argument as the question about its call shows it: a text as given, and a list or an object in words, a
/// line for each thing it asks, never as the agent's JSON writes it, which nobody can judge at a glance (#3914). What the
/// agent gave stands in the lines escaped and cut (<see cref="AskedArguments"/>), so none reads as another.</summary>
public static class ArgumentsInWords
{
    /// <summary>The lines of one argument, in the order given; one for a plain value.</summary>
    public static IReadOnlyList<Words> Lines([IdentifierOf(typeof(McpTools))] string tool, string parameter, JsonElement value)
    {
        if (tool == McpTools.UiDesign && parameter == "changes" && PassengerTools.ChangesRead(value) is { } changes)
        {
            return [.. changes.Select(Line)];
        }
        if (tool == McpTools.Refactor && parameter == "kind" && value.ValueKind == JsonValueKind.String && TitleOf(value.GetString()!) is { } title)
        {
            return [title.TrimmedEnd('…')];
        }
        return value.ValueKind switch
        {
            // A list of things of its own, a signature's parameters, has a line for each.
            JsonValueKind.Object => [.. value.EnumerateObject().SelectMany(member => member.Value.ValueKind == JsonValueKind.Array && member.Value.EnumerateArray().Any(each => each.ValueKind == JsonValueKind.Object)
                ? member.Value.EnumerateArray().Select(each => Member(tool, member.Name, member.Name, each)) : [Member(tool, member.Name, member.Name, member.Value)])],
            JsonValueKind.Array when value.EnumerateArray().Any(each => each.ValueKind is JsonValueKind.Object) => [.. value.EnumerateArray().Select(each => Said(tool, string.Empty, each))],
            _ => [Said(tool, string.Empty, value)],
        };
    }

    /// <summary>A refactoring by the name of the command that does it; null for one with none.</summary>
    private static Words? TitleOf(string kind) => kind.Trim().ToLowerInvariant().Replace(' ', '_').Replace('-', '_') switch
    {
        "change_signature" => ActionTitles.ChangeSignature,
        "safe_delete" => ActionTitles.SafeDelete,
        "move" => ActionTitles.Move,
        "extract_interface" => ActionTitles.ExtractInterface,
        "pull_members_up" => ActionTitles.PullMembersUp,
        "push_members_down" => ActionTitles.PushMembersDown,
        "encapsulate_field" => ActionTitles.EncapsulateField,
        "introduce_field" => ActionTitles.IntroduceField,
        "introduce_parameter" => ActionTitles.IntroduceParameter,
        "extract_variable" => ActionTitles.IntroduceVariable,
        "extract_function" => ActionTitles.ExtractMethod,
        "inline" => ActionTitles.Inline,
        "optimize_imports" => ActionTitles.OptimizeUsings,
        "code_cleanup" => ActionTitles.CodeCleanup,
        _ => null,
    };

    /// <summary>A member of an object, by the person's name for it where there is one: a setting's as Settings has it, an
    /// option's as the argument of that name, else its own.</summary>
    private static Words Member(string tool, string path, string name, JsonElement value)
    {
        Words named = (tool == McpTools.SettingsSet ? Declared.Every.FirstOrDefault(s => s.Row is not null && s.MemberPath == path)?.Row?.Label : ToolsInWords.Argument(tool, name)) ?? Given(name);
        return AgentArgumentWords.NamedValue(name: named, value: Said(tool, path, value));
    }

    private static Words Said(string tool, string path, JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => Given(value.GetString() ?? string.Empty),
        JsonValueKind.Null or JsonValueKind.Undefined => AgentArgumentWords.NoValue,
        JsonValueKind.True => ToolWindowWords.Yes,
        JsonValueKind.False => ToolWindowWords.No,
        JsonValueKind.Array => Among([.. value.EnumerateArray().Select(each => Said(tool, path, each))]),
        JsonValueKind.Object => Among([.. value.EnumerateObject().Select(member => Member(tool, path.Length == 0 ? member.Name : $"{path}.{member.Name}", member.Name, member.Value))]),
        _ => Given(value.GetRawText()),
    };

    private static Words Among(IReadOnlyList<Words> parts) => parts.Count == 0 ? AgentArgumentWords.NoValue : Words.Joined(", ", parts);

    /// <summary>What an agent gave, as the question shows it, saying where it was cut and how long it is.</summary>
    private static Words Given(string text) => AskedArguments.Cut(text) is int cut && cut < text.Length
        ? McpWords.ValueCut(Words.Verbatim(AskedArguments.Shown(text)), cut, text.Length)
        : Words.Verbatim(AskedArguments.Shown(text));

    /// <summary>A change of a form's design: what it is of, then all that is done to it.</summary>
    private static Words Line(FormChange change)
    {
        List<Words> done = [];
        if (change.Add is { } type && change.Name is not null)
        {
            done.Add(AgentArgumentWords.DesignAdded(Given(type)));
        }
        if (change.To is { } holder)
        {
            done.Add(AgentArgumentWords.DesignInto(Given(holder)));
        }
        if (change.At is var (x, y))
        {
            done.Add(AgentArgumentWords.DesignPlaced(x: Numbers.Words(x), y: Numbers.Words(y)));
        }
        if (change.Size is var (width, height))
        {
            done.Add(AgentArgumentWords.DesignSized(width: Numbers.Words(width), height: Numbers.Words(height)));
        }
        if (change.Move is var (across, down))
        {
            done.Add(AgentArgumentWords.DesignMoved(x: Numbers.Words(across), y: Numbers.Words(down)));
        }
        done.AddRange(change.Set.Select(set => set.Text is { } text ? AgentArgumentWords.DesignSet(property: Given(set.Property), value: Given(text)) : AgentArgumentWords.DesignReset(Given(set.Property))));
        if (change.Arrange is { } how)
        {
            done.Add(Arranged(how));
        }
        if (change.Front is { } front)
        {
            done.Add(front ? ActionTitles.FormBringToFront : ActionTitles.FormSendToBack);
        }
        done.AddRange(change.On.Select(on => on.Handler switch
        {
            null => AgentArgumentWords.DesignUnhandled(Given(on.Event)),
            "" => AgentArgumentWords.DesignHandledUsual(Given(on.Event)),
            string method => AgentArgumentWords.DesignHandled(@event: Given(on.Event), method: Given(method)),
        }));
        if (change.Remove)
        {
            done.Add(AgentArgumentWords.DesignRemoved);
        }
        Words of = change.Name is { } name ? Given(name)
            : change.Add is { } unnamed ? AgentArgumentWords.DesignAddedUnnamed(Given(unnamed))
            : Words.Joined(", ", [.. change.Controls.Select(control => control.Length == 0 ? AgentArgumentWords.DesignedForm : Given(control))]);
        return done.Count == 0 ? of : AgentArgumentWords.DesignLine(control: of, changes: Words.Joined(", ", done));
    }

    private static Words Arranged(FormArrangement how) => how switch
    {
        FormArrangement.Lefts => ActionTitles.FormAlignLefts,
        FormArrangement.Centers => ActionTitles.FormAlignCenters,
        FormArrangement.Rights => ActionTitles.FormAlignRights,
        FormArrangement.Tops => ActionTitles.FormAlignTops,
        FormArrangement.Middles => ActionTitles.FormAlignMiddles,
        FormArrangement.Bottoms => ActionTitles.FormAlignBottoms,
        FormArrangement.SameWidth => ActionTitles.FormSameWidth,
        FormArrangement.SameHeight => ActionTitles.FormSameHeight,
        FormArrangement.SameSize => ActionTitles.FormSameSize,
        FormArrangement.SpaceAcross => ActionTitles.FormSpaceAcross,
        FormArrangement.SpaceDown => ActionTitles.FormSpaceDown,
        _ => throw new ArgumentOutOfRangeException(nameof(how)),
    };
}
