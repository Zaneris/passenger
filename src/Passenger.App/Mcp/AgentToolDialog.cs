using Avalonia.Controls;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Mcp;

/// <summary>The question a person's window asks before an agent's call of a tool that changes something goes on: what the
/// tool would do and what the call asked with, then Deny, Allow Always (any agent in the folder for good, where the window
/// keeps the folder's allowances), Allow until Close (any agent in the window until it closes) and Allow Once (this call
/// alone); or, at the agent's request, the same for every such tool at once, Allow Once then for that agent's connection.
/// Allow Once, the safer answer, wears the accent, but the question comes on its own, so no key answers an Allow: Enter is
/// no answer, and Escape and closing answer Deny.</summary>
public sealed class AgentToolDialog : IdeWindow
{
    /// <param name="ownWindows">Whether the call gives input to Passenger's own windows (an app_ tool's app ide), which the
    /// question names, as there the agent's input does what the person's would.</param>
    /// <param name="always">Whether Allow Always is offered: the window keeps the folder's allowances.</param>
    public AgentToolDialog(Words agent, string tool, string what, bool ownWindows, Control? arguments, bool always)
    {
        Words toolName = Words.Verbatim(tool);
        DialogFooter.Question(this, ownWindows ? McpWords.AllowToolInOwnWindows(toolName) : McpWords.AllowTool(toolName),
        [
            DialogFooter.Paragraph(ownWindows ? McpWords.WantsToInOwnWindows(agent, Words.Verbatim(what), toolName) : McpWords.WantsTo(agent, Words.Verbatim(what), toolName)),
            DialogFooter.Paragraph(ownWindows ? McpWords.AllowOnceSaysInOwnWindows(toolName) : always ? McpWords.AllowAlwaysSays(toolName) : McpWords.AllowOnceSays(toolName)),
            .. arguments is null ? [] : new[] { arguments },
        ], Answers(always), width: QuestionWidth(always));
    }

    /// <summary>The question for every tool that changes something at once (the agent's request_full_access), naming what
    /// they do in the person's words over <paramref name="tools"/>, the list of them, Allow Always offered as
    /// <paramref name="always"/> says.</summary>
    public AgentToolDialog(Words agent, Control tools, bool always)
    {
        DialogFooter.Question(this, McpWords.AllowEveryTool,
        [
            DialogFooter.Paragraph(McpWords.AsksEveryTool(agent)),
            DialogFooter.Paragraph(always ? McpWords.EveryToolAlwaysSays : McpWords.EveryToolSays),
            tools,
        ], Answers(always), width: QuestionWidth(always));
    }

    /// <summary>The person's answer, once they gave one: what the window, which shows the question without waiting on it,
    /// reads as it closes.</summary>
    public Admission? Answered { get; private set; }

    /// <summary>The question's width: a wide one where it offers Allow Always, so its four answers stand in one row in every
    /// language Passenger carries (French's and German's are the longest).</summary>
    private static double QuestionWidth(bool always) => always ? DialogWidths.Wide : DialogWidths.Question;

    /// <summary>The answers, the briefest allowance first and wearing the accent: Allow Once, Allow until Close, Allow Always
    /// where offered, and Deny.</summary>
    private StackPanel Answers(bool always)
    {
        Button once = new() { [ShownWords.ContentProperty] = McpWords.AllowOnce, Classes = { StyleClasses.Primary } };
        once.Click += (_, _) => Answer(Admission.AllowedOnce);
        Button untilClose = new() { [ShownWords.ContentProperty] = McpWords.AllowUntilClose };
        untilClose.Click += (_, _) => Answer(Admission.AllowedUntilClose);
        Button kept = new() { [ShownWords.ContentProperty] = McpWords.AllowAlways };
        kept.Click += (_, _) => Answer(Admission.AllowedAlways);
        Button deny = DialogFooter.Cancel(() => Answer(Admission.NotAllowed), McpWords.Deny);
        return DialogFooter.Answers(always ? [once, untilClose, kept, deny] : [once, untilClose, deny]);
    }

    private void Answer(Admission said)
    {
        Answered = said;
        Close(said);
    }
}
