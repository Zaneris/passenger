using System.Globalization;
using System.Text;
using Passenger.AgentMode.Issues;
using Passenger.Text;

namespace Passenger.AgentMode.Plans;

/// <summary>An issue's plan as its file says it: the issue it is for, when the person approved it (null until they do),
/// and the file's whole text, the plan's own Markdown under its keys, which a change rewrites in place.</summary>
public sealed record Plan(int Issue, string? Approved, FrontMatter Keys)
{
    public string Text => Keys.Text;

    /// <summary>The words under a section's heading (<see cref="PlanFile.YourNotes"/>), or null where it has none.</summary>
    public string? Section(string heading) => Sections.Text(Keys.Text, Keys.BodyStart, heading);

    /// <summary>The plan's title: its first "# " heading's words, else "Plan".</summary>
    public string Title
    {
        get
        {
            for (int start = Keys.BodyStart; start < Text.Length; start = TextNavigation.NextLineStart(Text, start))
            {
                string line = Text[start..TextNavigation.LineEnd(Text, start)];
                if (line.StartsWith("# ", StringComparison.Ordinal) && line[2..].Trim().Length > 0)
                {
                    return line[2..].Trim();
                }
            }
            return "Plan";
        }
    }
}

/// <summary>A plan's file, <c>.passenger/plans/15.md</c>: the issue it is for and, once the person approved it, when,
/// between "---" lines; then the agent's plan in its own words, the person's notes when they asked for it again, and the
/// agent's to-dos as a checklist Passenger keeps ticked as it works. Read and changed as text, so what the agent and the
/// person wrote stays as written.</summary>
public static class PlanFile
{
    public const string IssueKey = "issue";
    public const string ApprovedKey = "approved";

    public const string YourNotes = "Your notes";
    public const string ToDos = "To-dos";

    /// <summary>Where an issue's plan stood before its agent last wrote it again, kept for the person to see what changed.</summary>
    public static string PreviousOf(string folder, int issue) =>
        Path.Combine(IssueFolder.PlansOf(folder), "previous", issue.ToString(CultureInfo.InvariantCulture) + ".md");

    /// <summary>Where an issue's plan lives.</summary>
    public static string PathOf(string folder, int issue) =>
        Path.Combine(folder, IssueFolder.Kept, "plans", issue.ToString(CultureInfo.InvariantCulture) + ".md");

    /// <summary>The plan <paramref name="text"/> says, or the line that stops it being read and why.</summary>
    public static FileRead<Plan> Read(string text)
    {
        FileRead<FrontMatter> read = FrontMatter.Read(text);
        if (read.Value is not { } keys)
        {
            return FileRead<Plan>.Misread(read.Line, read.Why!);
        }
        if (keys.FieldOf(IssueKey) is not { } issue || !int.TryParse(issue.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int id) || id <= 0)
        {
            return FileRead<Plan>.Misread(keys.FieldOf(IssueKey)?.Line ?? keys.EndLine, "The plan does not say its issue: its keys need a line such as \"issue: 15\"");
        }
        return FileRead<Plan>.Of(new Plan(id, keys[ApprovedKey] is { Length: > 0 } when ? when : null, keys));
    }

    /// <summary>A plan's text for an issue, the agent's words under its keys, its lines broken by <paramref name="lineBreak"/>.</summary>
    public static Plan New(int issue, string words, string lineBreak)
    {
        StringBuilder text = new();
        text.Append(FrontMatter.Fence).Append(lineBreak);
        text.Append(IssueKey).Append(": ").Append(issue.ToString(CultureInfo.InvariantCulture)).Append(lineBreak);
        text.Append(FrontMatter.Fence).Append(lineBreak).Append(lineBreak);
        text.Append(words.Trim('\r', '\n').ReplaceLineEndings(lineBreak)).Append(lineBreak);
        return Read(text.ToString()).Sure;
    }

    /// <summary>The plan approved by the person at <paramref name="when"/>, as they read it.</summary>
    public static Plan Approved(Plan plan, string when) => Read(plan.Keys.With(ApprovedKey, when)).Sure;

    /// <summary>The plan with the person's note added under Your notes, as a line of its own.</summary>
    public static Plan WithNote(Plan plan, string note)
    {
        string had = plan.Section(YourNotes) ?? "";
        string line = "- " + note.ReplaceLineEndings(" ").Trim();
        string notes = had.Length == 0 ? line : had + "\n" + line;
        return Read(Sections.With(plan.Text, plan.Keys.BodyStart, YourNotes, notes, plan.Keys.LineBreak)).Sure;
    }

    /// <summary>The plan's to-dos as its checklist under To-dos says them, each with whether it is ticked; none where it has no such list.</summary>
    public static IReadOnlyList<(string Step, bool Done)> ToDosOf(Plan plan)
    {
        string list = plan.Section(ToDos) ?? "";
        List<(string Step, bool Done)> steps = [];
        for (int start = 0; start < list.Length; start = TextNavigation.NextLineStart(list, start))
        {
            string line = list[start..TextNavigation.LineEnd(list, start)].Trim();
            if (line.StartsWith("- [x] ", StringComparison.OrdinalIgnoreCase) || line.StartsWith("- [ ] ", StringComparison.Ordinal))
            {
                steps.Add((line[6..].Trim(), line[3] != ' '));
            }
        }
        return steps;
    }

    /// <summary>The plan with the agent's to-dos as a checklist under To-dos, written again whole: each ticked once done,
    /// the one under way said so.</summary>
    public static Plan WithToDos(Plan plan, IReadOnlyList<(string Step, bool Done, bool Working)> steps)
    {
        StringBuilder list = new();
        foreach ((string step, bool done, bool working) in steps)
        {
            list.Append(done ? "- [x] " : "- [ ] ").Append(step.ReplaceLineEndings(" ").Trim()).Append(working ? " (under way)" : "").Append('\n');
        }
        return Read(Sections.With(plan.Text, plan.Keys.BodyStart, ToDos, list.ToString(), plan.Keys.LineBreak)).Sure;
    }
}
