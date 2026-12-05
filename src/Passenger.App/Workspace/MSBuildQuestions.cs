using System.Text.Json;
using Passenger.Core;

namespace Passenger.App.Workspace;

/// <summary>A question of one project for MSBuild: the targets it runs, the properties, items and target results it
/// answers once they ran, and the properties it is given over the solution's.</summary>
public sealed record MSBuildQuestion(IReadOnlyList<string> Targets)
{
    public IReadOnlyList<string> Properties { get; init; } = [];

    public IReadOnlyList<string> Items { get; init; } = [];

    /// <summary>The targets whose results it answers, which MSBuild runs too.</summary>
    public IReadOnlyList<string> TargetResults { get; init; } = [];

    public IReadOnlyDictionary<string, string> Given { get; init; } = new Dictionary<string, string>();

    /// <summary>Whether MSBuild says nothing but its errors and warnings: a run for its targets' work, whose words are read
    /// only where it fails.</summary>
    public bool Quiet { get; init; }

    /// <summary>MSBuild's switches asking for the answer.</summary>
    public IReadOnlyList<string> Asking =>
        [.. Properties.Select(p => $"-getProperty:{p}"), .. Items.Select(i => $"-getItem:{i}"), .. TargetResults.Select(t => $"-getTargetResult:{t}")];

    /// <summary>The property MSBuild answers alone, its value bare, as it does one asked with nothing else; null where it
    /// answers in JSON.</summary>
    public string? Alone => Properties is [{ } alone] && Items.Count == 0 && TargetResults.Count == 0 ? alone : null;
}

/// <summary>MSBuild's questions of a project, each asked of the .NET CLI as the IDE's own question (no telemetry), in the
/// project's folder: its targets run with the globals given but their target framework, the question's own properties over
/// them and the framework where one is given; its answer read once, by <see cref="MSBuildAnswer"/>. A project not trusted
/// is asked nothing (<see cref="WorkspaceTrust.Check"/>), whatever the window kept of its evaluation.</summary>
public static class MSBuildQuestions
{
    private static int asked;

    /// <summary>The last questions asked, by their number in the process's count, as <see cref="AskedSince"/> names them.</summary>
    private static readonly Queue<(int Number, string Said)> lastAsked = new();

    /// <summary>How many of the last questions <see cref="AskedSince"/> names.</summary>
    private const int Named = 32;

    /// <summary>How many questions the process has asked MSBuild: a test's count of those a window asks.</summary>
    public static int Asked => Volatile.Read(ref asked);

    /// <summary>The questions asked since the count was <paramref name="count"/>, of the last 32, each its project's file name,
    /// its framework where one was given and its targets (else what it asked): what a test names of those it counted.</summary>
    public static IReadOnlyList<string> AskedSince(int count)
    {
        lock (lastAsked)
        {
            return [.. lastAsked.Where(q => q.Number > count).Select(q => q.Said)];
        }
    }

    /// <summary>One more question counted and named.</summary>
    private static void Counted(string project, string? framework, IReadOnlyList<string> asking)
    {
        int number = Interlocked.Increment(ref asked);
        string said = $"{Path.GetFileName(project)}{(framework is null ? string.Empty : $" ({framework})")}: {string.Join(' ', asking)}";
        lock (lastAsked)
        {
            lastAsked.Enqueue((number, said));
            if (lastAsked.Count > Named)
            {
                lastAsked.Dequeue();
            }
        }
    }

    /// <summary>What MSBuild answers the question of the project, for <paramref name="framework"/> or the project as a
    /// whole.</summary>
    public static async Task<MSBuildAnswer> AskAsync(string project, string? framework, IReadOnlyDictionary<string, string> globals, MSBuildQuestion question,
        CancellationToken cancel)
    {
        WorkspaceTrust.Check(project);
        Counted(project, framework, question.Targets.Count > 0 ? question.Targets : question.Asking);
        ChildResult said = await ChildProcesses.RunAsync(ChildProcesses.DotnetQuestion(Arguments(project, framework, globals, question), Path.GetDirectoryName(project)!),
            cancel: cancel);
        return new MSBuildAnswer(said, question.Alone);
    }

    /// <summary>What MSBuild answers the question of a file-based program (a single-file AppHost), which only the .NET CLI's
    /// build reads: the program built into <paramref name="output"/> with the switches given (its build configuration's), in
    /// its folder; refused where the program is not trusted, as every question is.</summary>
    public static async Task<MSBuildAnswer> AskOfProgramAsync(string program, string output, IReadOnlyList<string> switches, MSBuildQuestion question,
        CancellationToken cancel)
    {
        WorkspaceTrust.Check(program);
        Counted(program, null, question.Targets.Count > 0 ? question.Targets : question.Asking);
        ChildResult said = await ChildProcesses.RunAsync(ChildProcesses.DotnetQuestion(["build", program, "--output", output, "--no-restore", "--nologo", .. switches, .. question.Asking],
            Path.GetDirectoryName(program)!), cancel: cancel);
        return new MSBuildAnswer(said, question.Alone);
    }

    /// <summary>The .NET CLI running the question's targets for their work rather than an answer (an installer's), in the
    /// project's folder; refused where the project is not trusted.</summary>
    public static System.Diagnostics.ProcessStartInfo Command(string project, string? framework, IReadOnlyDictionary<string, string> globals, MSBuildQuestion question)
    {
        WorkspaceTrust.Check(project);
        return ChildProcesses.DotnetCommand(Arguments(project, framework, globals, question), Path.GetDirectoryName(project)!);
    }

    /// <summary>The .NET CLI's arguments that ask the question.</summary>
    public static IReadOnlyList<string> Arguments(string project, string? framework, IReadOnlyDictionary<string, string> globals, MSBuildQuestion question)
    {
        Dictionary<string, string> given = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string name, string value) in globals.Where(g => !string.Equals(g.Key, MSBuildNames.TargetFramework, StringComparison.OrdinalIgnoreCase)).Concat(question.Given))
        {
            given[name] = value;
        }
        if (framework is not null)
        {
            given[MSBuildNames.TargetFramework] = framework;
        }
        return ["msbuild", project, "-nologo", .. question.Quiet ? ["-verbosity:quiet"] : Array.Empty<string>(), .. question.Targets.Count > 0 ? [$"-target:{string.Join(';', question.Targets)}"] : Array.Empty<string>(),
            .. question.Asking, .. given.Select(g => PropertySwitch.Of(g.Key, g.Value))];
    }
}

/// <summary>What MSBuild answered a question: how it ended and what it wrote, and the answer read from its output past any
/// line beside it there (a task's own words): the JSON of what was asked (<see cref="JsonMembers.ObjectIn"/>), or a
/// property asked alone, whose value comes bare as the output's last line.</summary>
public sealed class MSBuildAnswer
{
    // The members MSBuild's JSON answer holds what was asked in.
    private const string PropertiesMember = "Properties";
    private const string ItemsMember = "Items";
    private const string TargetResultsMember = "TargetResults";

    private readonly JsonElement? json;

    private readonly string? alone;

    private readonly string? bare;

    /// <summary>The answer of a run asking <paramref name="alone"/> alone where it names one, else asking in JSON.</summary>
    public MSBuildAnswer(ChildResult said, string? alone = null)
    {
        Said = said;
        this.alone = alone;
        if (alone is null)
        {
            json = JsonMembers.ObjectIn(said.Output);
        }
        else
        {
            bare = said.Output.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0);
        }
    }

    public ChildResult Said { get; }

    public bool Succeeded => Said.Succeeded;

    /// <summary>Whether MSBuild wrote an answer to read.</summary>
    public bool Answered => json is not null || bare is not null;

    /// <summary>A property's value as MSBuild answered it; null where it answered none of that name.</summary>
    public string? Property(string name) =>
        alone is null ? JsonMembers.Text(JsonMembers.Object(json, PropertiesMember), name)
        : string.Equals(name, alone, StringComparison.OrdinalIgnoreCase) ? bare : null;

    /// <summary>The properties answered with a value, by name in any letter case.</summary>
    public IReadOnlyDictionary<string, string> Properties
    {
        get
        {
            IEnumerable<KeyValuePair<string, string?>> answered = alone is null
                ? JsonMembers.Properties(json, PropertiesMember).Where(p => p.Value.ValueKind == JsonValueKind.String).Select(p => KeyValuePair.Create(p.Name, p.Value.GetString()))
                : [KeyValuePair.Create(alone, bare)];
            return answered.Where(p => p.Value is { Length: > 0 }).ToDictionary(p => p.Key, p => p.Value!, StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>An item type's items as MSBuild answered them, each with its metadata; none where it answered none.</summary>
    public IReadOnlyList<JsonElement> Items(string type) => JsonMembers.Items(JsonMembers.Object(json, ItemsMember), type);

    /// <summary>A target's result as MSBuild answered it (its Result and Items); null where it answered none.</summary>
    public JsonElement? TargetResult(string target) => JsonMembers.Object(JsonMembers.Object(json, TargetResultsMember), target);
}
