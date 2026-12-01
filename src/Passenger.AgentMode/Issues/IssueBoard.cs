using System.Globalization;
using Passenger.AgentMode.Plans;
using Passenger.Text;

namespace Passenger.AgentMode.Issues;

/// <summary>An issue's or a milestone's file as read: where it is and what it says.</summary>
public sealed record Placed<T>(string Path, T Value);

/// <summary>A file agent mode could not read: where it is, its line from 1, and why, said to the person, never dropped.</summary>
public sealed record UnreadFile(string Path, int Line, string Why);

/// <summary>What a folder's agent mode files say at once: its issues by id, its milestones by title, and each file that
/// could not be read with its line and why. Read whole each time, from the disk (<see cref="Read"/>) or from texts.</summary>
public sealed class IssueBoard
{
    private IssueBoard(string folder, IReadOnlyList<Placed<Issue>> issues, IReadOnlyList<Placed<Milestone>> milestones, IReadOnlyList<Placed<Plan>> plans,
        IReadOnlyList<string> reviews, IReadOnlyDictionary<int, string> reports, IReadOnlyDictionary<int, string> previous, IReadOnlyList<UnreadFile> unread, int highest,
        FrontMatter? project)
    {
        Project = project;
        Reviews = reviews;
        this.reports = reports;
        this.previous = previous;
        Folder = folder;
        Issues = issues;
        Milestones = milestones;
        Plans = plans;
        Unread = unread;
        NextId = highest + 1;
    }

    /// <summary>The project's file's keys (<see cref="IssueFolder.ProjectOf"/>), or null where the folder has none.</summary>
    public FrontMatter? Project { get; }

    /// <summary>The folder whose files these are.</summary>
    public string Folder { get; }

    /// <summary>The issues, by their files' names.</summary>
    public IReadOnlyList<Placed<Issue>> Issues { get; }

    /// <summary>The milestones, by their files' names.</summary>
    public IReadOnlyList<Placed<Milestone>> Milestones { get; }

    /// <summary>The issues' plans, by their files' names.</summary>
    public IReadOnlyList<Placed<Plan>> Plans { get; }

    private readonly IReadOnlyDictionary<int, string> reports;
    private readonly IReadOnlyDictionary<int, string> previous;

    /// <summary>An issue's plan as it stood before its agent last wrote it again, whole; null where it was written once.</summary>
    public string? PreviousPlanOf(int issue) => previous.GetValueOrDefault(issue);

    /// <summary>An issue's report for the person's review, as its agent wrote it; null where it has none.</summary>
    public string? ReportOf(int issue) => reports.GetValueOrDefault(issue);

    /// <summary>The review files there are, by path, which a report writes over.</summary>
    public IReadOnlyList<string> Reviews { get; }

    public IReadOnlyList<UnreadFile> Unread { get; }

    /// <summary>The id a new issue takes: one past the highest any issue's file holds or begins its name with, a file that
    /// could not be read among them, so no id is given twice.</summary>
    public int NextId { get; }

    public Placed<Issue>? IssueOf(int id) => Issues.FirstOrDefault(i => i.Value.Id == id);

    public Placed<Milestone>? MilestoneOf(string title) => Milestones.FirstOrDefault(m => m.Value.Title == title);

    /// <summary>An issue's plan, or null where it has none yet.</summary>
    public Placed<Plan>? PlanOf(int issue) => Plans.FirstOrDefault(p => p.Value.Issue == issue);

    /// <summary>The folder's files as they are on disk, each read as Passenger reads any text file (its encoding kept); a
    /// folder with none is a board with nothing on it. Blocks on the disk: the window reads it off its own thread.</summary>
    public static IssueBoard Read(string folder)
    {
        List<(string Path, string? Text)> issues = Texts(IssueFolder.IssuesOf(folder));
        List<(string Path, string? Text)> milestones = Texts(IssueFolder.MilestonesOf(folder));
        List<(string Path, string? Text)> plans = Texts(IssueFolder.PlansOf(folder));
        List<(string Path, string? Text)> reports = Texts(IssueFolder.ReviewsOf(folder));
        List<(string Path, string? Text)> previous = Texts(Path.Combine(IssueFolder.PlansOf(folder), "previous"));
        string projectPath = IssueFolder.ProjectOf(folder);
        string? project = File.Exists(projectPath) && FileText.Load(projectPath) is { IsBinary: false } read ? read.Text : null;
        IssueBoard board = Of(folder, issues, milestones, plans, reportTexts: reports, previousTexts: previous, projectText: project);
        board.texts = [.. issues, .. milestones, .. plans, .. reports, .. previous, (projectPath, project)];
        return board;
    }

    private IReadOnlyList<(string Path, string? Text)>? texts;

    /// <summary>Whether both were read from the disk (<see cref="Read"/>) and found the same files word for word, so what
    /// shows one shows the other: a board made by <see cref="Of"/> reads as no other.</summary>
    public bool ReadsAs(IssueBoard other) =>
        texts is { } mine && other.texts is { } theirs && Folder == other.Folder && mine.SequenceEqual(theirs);

    /// <summary>What the texts given say, each with the path it was read from: two issues of one id leave the later file
    /// unread, as do two milestones of one title.</summary>
    public static IssueBoard Of(string folder, IEnumerable<(string Path, string? Text)> issueTexts, IEnumerable<(string Path, string? Text)> milestoneTexts,
        IEnumerable<(string Path, string? Text)>? planTexts = null, IReadOnlyList<string>? reviews = null,
        IEnumerable<(string Path, string? Text)>? reportTexts = null, IEnumerable<(string Path, string? Text)>? previousTexts = null, string? projectText = null)
    {
        Dictionary<int, string> previous = [];
        foreach ((string path, string? text) in previousTexts ?? [])
        {
            if (IdNamed(path) is > 0 and var id && text is not null)
            {
                previous[id] = text;
            }
        }
        List<(string Path, string? Text)> reported = [.. reportTexts ?? []];
        Dictionary<int, string> reports = [];
        foreach ((string path, string? text) in reported)
        {
            if (IdNamed(path) is > 0 and var id && text is not null)
            {
                reports[id] = text;
            }
        }
        List<Placed<Plan>> plans = [];
        List<Placed<Issue>> issues = [];
        List<Placed<Milestone>> milestones = [];
        List<UnreadFile> unread = [];
        int highest = 0;
        foreach ((string path, string? text) in issueTexts)
        {
            highest = Math.Max(highest, IdNamed(path));
            FileRead<Issue> read = text is null ? FileRead<Issue>.Misread(1, "The file is not text") : IssueFile.Read(text);
            if (read.Value is not { } issue)
            {
                unread.Add(new UnreadFile(path, read.Line, read.Why!));
            }
            else if (issues.FirstOrDefault(i => i.Value.Id == issue.Id) is { } first)
            {
                unread.Add(new UnreadFile(path, issue.Keys.FieldOf(IssueFile.IdKey)!.Value.Line, $"Issue #{issue.Id} is {System.IO.Path.GetFileName(first.Path)}'s id too"));
            }
            else
            {
                issues.Add(new Placed<Issue>(path, issue));
                highest = Math.Max(highest, issue.Id);
            }
        }
        foreach ((string path, string? text) in milestoneTexts)
        {
            FileRead<Milestone> read = text is null ? FileRead<Milestone>.Misread(1, "The file is not text") : MilestoneFile.Read(text);
            if (read.Value is not { } milestone)
            {
                unread.Add(new UnreadFile(path, read.Line, read.Why!));
            }
            else if (milestones.FirstOrDefault(m => m.Value.Title == milestone.Title) is { } first)
            {
                unread.Add(new UnreadFile(path, milestone.Keys.FieldOf(MilestoneFile.TitleKey)!.Value.Line, $"Milestone {milestone.Title} is {System.IO.Path.GetFileName(first.Path)}'s title too"));
            }
            else
            {
                milestones.Add(new Placed<Milestone>(path, milestone));
            }
        }
        foreach ((string path, string? text) in planTexts ?? [])
        {
            FileRead<Plan> read = text is null ? FileRead<Plan>.Misread(1, "The file is not text") : PlanFile.Read(text);
            if (read.Value is { } plan)
            {
                plans.Add(new Placed<Plan>(path, plan));
            }
            else
            {
                unread.Add(new UnreadFile(path, read.Line, read.Why!));
            }
        }
        FrontMatter? project = null;
        if (projectText is not null)
        {
            FileRead<FrontMatter> read = FrontMatter.Read(projectText);
            if (read.Value is { } keys)
            {
                project = keys;
            }
            else
            {
                unread.Add(new UnreadFile(IssueFolder.ProjectOf(folder), read.Line, read.Why!));
            }
        }
        return new IssueBoard(folder, issues, milestones, plans, reviews ?? [.. reported.Select(r => r.Path)], reports, previous, unread, highest, project);
    }

    /// <summary>Each Markdown file of a folder, in its names' order, with its text, null for one that is not text.</summary>
    private static List<(string Path, string? Text)> Texts(string folder) => Directory.Exists(folder)
        ? Directory.EnumerateFiles(folder, "*.md").Order(StringComparer.Ordinal).Select(path => (path, FileText.Load(path) is { IsBinary: false } read ? read.Text : null)).ToList()
        : [];

    /// <summary>The id an issue's file name begins with ("15-fix….md"), 0 for one that begins with none.</summary>
    private static int IdNamed(string path)
    {
        string name = System.IO.Path.GetFileName(path);
        int digits = 0;
        while (digits < name.Length && char.IsAsciiDigit(name[digits]))
        {
            digits++;
        }
        return digits > 0 && int.TryParse(name.AsSpan(0, digits), NumberStyles.None, CultureInfo.InvariantCulture, out int id) ? id : 0;
    }
}
