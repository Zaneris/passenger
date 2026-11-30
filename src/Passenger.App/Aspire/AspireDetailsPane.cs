using System.Globalization;
using System.Text.Json;
using Avalonia.Controls;
using Passenger.App.Containers;
using Passenger.App.ToolWindows;
using Passenger.Core;

namespace Passenger.App.Aspire;

/// <summary>A resource's Details tab in the Aspire window: the resource (its type, state and health, what it waits for
/// while it waits, its source, when it started and stopped), its health reports, its addresses (links to the browser),
/// what it waits for and references and what waits for and references it (links to those resources, <paramref name="choose"/>),
/// as the AppHost's model relates them, its environment and properties (a secret's value masked by <see cref="ContainerSecrets"/>'
/// rule, one the AppHost marks sensitive whatever its name, and an argument it marks so whatever is before it) and its
/// volumes. Read from the resources as the window last had them.</summary>
public sealed class AspireDetailsPane(Action<Uri> browse, Action<string> open, Action<string> choose) : DetailsTables
{
    /// <summary>The resource shown, or null.</summary>
    public AspireResource? Resource { get; private set; }

    /// <summary>Whether the resource shown was said left unstarted.</summary>
    private bool shownUnstarted;

    /// <summary>What the other resources said of the one shown (<see cref="RelatedBy"/>) and the states of those it waits for, as shown.</summary>
    private string shownRelated = string.Empty;

    /// <summary>Shows a resource's details, or says to choose one; one its run left unstarted (<paramref name="leftUnstarted"/>,
    /// as its configuration says Don't start) is Not started, never a failure. The resource shown already, which an AppHost's
    /// update that did not change it gives again, is left as it is, its tables never made again to find nothing changed.</summary>
    public void Show(AspireResource? resource, bool leftUnstarted = false, IReadOnlyList<AspireResource>? all = null)
    {
        UiThread.Check();
        IReadOnlyList<AspireResource> others = all ?? [];
        string related = resource is null ? string.Empty : Related(resource, others);
        if (resource is not null && ReferenceEquals(resource, Resource) && leftUnstarted == shownUnstarted && related == shownRelated)
        {
            return;
        }
        Resource = resource;
        shownUnstarted = leftUnstarted;
        shownRelated = related;
        if (resource is null)
        {
            Say(AspireWords.ChooseResourceDetails);
            return;
        }
        // Shown again as each of the AppHost's updates comes: tables that show what they showed stay, a press on a link kept.
        Show(() => Fill(resource, leftUnstarted, others));
    }

    private void Fill(AspireResource resource, bool leftUnstarted, IReadOnlyList<AspireResource> others)
    {
        JsonElement data = resource.Data;
        IReadOnlyList<(string Name, string Type)> own = Relations(resource);
        List<(Words, Control)> about = [(AspireWords.DetailsType, Words(resource.TypeShown is { } type ? type : AspireWords.DetailsUnknown))];
        about.Add((ToolWindowWords.DetailsState, leftUnstarted ? State(AspireWords.DetailsNotStarted, null)
            : State(resource.State is { } state ? state : AspireWords.DetailsUnknown, Health(resource))));
        if (leftUnstarted)
        {
            about.Add((AspireWords.DetailsWhy, Words(AspireAppRun.NotStartedWhy, brush: TokenKeys.TextMuted)));
        }
        else if (resource.State == AspireStates.Waiting && WaitingFor(own, others) is { } waiting)
        {
            about.Add((AspireWords.DetailsWhy, Words(AspireWords.WaitingForResources(waiting), brush: TokenKeys.TextMuted)));
        }
        else if (resource.State == AspireStates.ValueMissing)
        {
            about.Add((AspireWords.DetailsWhy, Words(ValueMissingWhy, brush: TokenKeys.TextMuted)));
        }
        if (resource.IsUnsetParameter)
        {
            about.Add((AspireWords.DetailsValue, Words(UnsetWhy, brush: TokenKeys.TextMuted)));
        }
        if (resource.Source is { } source)
        {
            about.Add((AspireWords.DetailsSource, Path.IsPathFullyQualified(source)
                ? Link(Path.GetFileName(source), source, () => open(source), "aspireSource")
                : Words(source, code: true)));
        }
        foreach ((Words name, string field) in (ReadOnlySpan<(Words, string)>)[(AspireWords.DetailsStarted, "startTimestamp"), (AspireWords.DetailsStopped, "stopTimestamp")])
        {
            if (JsonMembers.Text(data, field) is { } said && DateTimeOffset.TryParse(said, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTimeOffset at))
            {
                about.Add((name, Words(ContainerDetailsPane.When(at))));
            }
        }
        Section(AspireWords.DetailsResource, about);
        if (JsonMembers.Properties(data, "healthReports") is { Count: > 0 } reports)
        {
            Section(ToolWindowWords.DetailsHealth, [.. reports.Select(report => (Core.Words.Verbatim(report.Name), (Control)Report(report.Value)))]);
        }
        List<(Words, Control)> addresses = [];
        foreach (JsonElement url in JsonMembers.Items(data, "urls"))
        {
            if (JsonMembers.Text(url, "url") is not { } address || !Uri.TryCreate(address, UriKind.Absolute, out Uri? target))
            {
                continue;
            }
            string name = JsonMembers.Text(url, "displayName") ?? JsonMembers.Text(url, "name") ?? target.Scheme;
            bool inactive = JsonMembers.Bool(url, "isInactive") is true;
            addresses.Add((name, target.Scheme is "http" or "https" && !inactive
                ? Link(target.AbsoluteUri, target.AbsoluteUri, () => browse(target), "aspireDetailsUrl")
                : Words(target.AbsoluteUri, brush: inactive ? TokenKeys.TextMuted : null)));
        }
        if (addresses.Count > 0)
        {
            Section(AspireWords.DetailsUrls, addresses);
        }
        List<(Words, Control)> relationships = [.. own.Select(r => (Own(r.Type), (Control)ResourceLink(r.Name, others)))];
        relationships.AddRange(RelatedBy(resource, others).Select(r => (Theirs(r.Type), (Control)ResourceLink(r.Name, others))));
        if (relationships.Count > 0)
        {
            Section(AspireWords.DetailsRelationships, relationships);
        }
        if (JsonMembers.Properties(data, "environment") is { Count: > 0 } environment)
        {
            Section(ToolWindowWords.DetailsEnvironment, [.. environment.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
                .Select(e => (Core.Words.Verbatim(e.Name), (Control)Value(e.Name, e.Value)))]);
        }
        if (JsonMembers.Properties(data, "properties") is { Count: > 0 } properties)
        {
            Dictionary<string, string> titles = JsonMembers.Properties(data, "propertyMetadata")
                .Where(m => JsonMembers.Text(m.Value, "displayName") is { Length: > 0 })
                .ToDictionary(m => m.Name, m => JsonMembers.Text(m.Value, "displayName")!, StringComparer.Ordinal);
            Section(ToolWindowWords.DetailsProperties, [.. properties.Where(p => p.Value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
                .OrderBy(p => p.Name, StringComparer.Ordinal)
                .Select(p => (Core.Words.Verbatim(titles.GetValueOrDefault(p.Name) ?? p.Name), (Control)Value(p.Name, p.Value)))]);
        }
        if (JsonMembers.Items(data, "volumes") is { Count: > 0 } volumes)
        {
            Section(AspireWords.DetailsVolumes, [.. volumes.Select(v => (Core.Words.Verbatim(JsonMembers.Text(v, "target") ?? "?"), (Control)Words(
                ContainerDetailsPane.Mount($"{JsonMembers.Text(v, "mountType")} {JsonMembers.Text(v, "source")}".Trim(), JsonMembers.Bool(v, "isReadOnly") is true))))]);
        }
    }

    /// <summary>What a parameter with no value its AppHost needs is waiting for.</summary>
    public static Words ValueMissingWhy => AspireWords.ValueMissingWhy;

    /// <summary>What a parameter that runs with no value gives what uses it.</summary>
    public static Words UnsetWhy => AspireWords.UnsetWhy;

    /// <summary>The AppHost's kinds of relationship a resource has to another: it waits for it, references it, or is its child.</summary>
    private const string WaitFor = "WaitFor";
    private const string Reference = "Reference";
    private const string ParentOf = "Parent";

    /// <summary>What a resource says of those it relates to, by their names and the kind of each relationship.</summary>
    internal static IReadOnlyList<(string Name, string Type)> Relations(AspireResource resource) =>
        [.. JsonMembers.Items(resource.Data, "relationships").Select(r => (JsonMembers.Text(r, "resourceName") ?? "?", JsonMembers.Text(r, "type") ?? string.Empty))];

    /// <summary>What the other resources say of this one: each that relates to it, by the name it shows, with the kind.</summary>
    private static IEnumerable<(string Name, string Type)> RelatedBy(AspireResource resource, IReadOnlyList<AspireResource> others) =>
        others.Where(other => !ReferenceEquals(other, resource) && other.Name != resource.Name)
            .SelectMany(other => Relations(other).Where(r => resource.IsNamed(r.Name)).Select(r => (other.DisplayName, r.Type)))
            .Distinct();

    /// <summary>Of those a resource waits for, the ones not yet running, each with its state; all of them where none says;
    /// null where it waits for none.</summary>
    private static Words? WaitingFor(IReadOnlyList<(string Name, string Type)> own, IReadOnlyList<AspireResource> others)
    {
        List<(string Name, AspireResource? Resource)> waited = [.. own.Where(r => r.Type == WaitFor).Select(r => (r.Name, others.FirstOrDefault(o => o.IsNamed(r.Name))))];
        List<Words> unready = [.. waited.Where(w => w.Resource is not { State: AspireStates.Running, HealthStatus: null or "Healthy" })
            .Select(w => w.Resource?.State is { } state ? AspireWords.ResourceInState(w.Name, state.ToLowerInvariant()) : Core.Words.Verbatim(w.Name))];
        return waited.Count == 0 ? null : Plural.Listed(unready.Count > 0 ? unready : Core.Words.Names(waited.Select(w => w.Name)));
    }

    /// <summary>A key of what the details read beside the resource itself, so the others' change that alters it shows.</summary>
    private static string Related(AspireResource resource, IReadOnlyList<AspireResource> others) =>
        string.Join("\n", RelatedBy(resource, others).Select(r => $"{r.Name} {r.Type}")
            .Concat(Relations(resource).Select(r => $"{r.Name} {others.FirstOrDefault(o => o.IsNamed(r.Name))?.State} {others.FirstOrDefault(o => o.IsNamed(r.Name))?.HealthStatus}")));

    /// <summary>A relationship's words as the resource it is of says it.</summary>
    private static Words Own(string type) => type switch
    {
        WaitFor => AspireWords.WaitsFor,
        Reference => AspireWords.References,
        ParentOf => AspireWords.Parent,
        _ => type,
    };

    /// <summary>A relationship's words as the resource it names says it.</summary>
    private static Words Theirs(string type) => type switch
    {
        WaitFor => AspireWords.WaitedForBy,
        Reference => AspireWords.ReferencedBy,
        ParentOf => AspireWords.Child,
        _ => AspireWords.RelationOf(type),
    };

    /// <summary>A link to a resource the AppHost runs, which chooses its row; words alone for a name no resource has.</summary>
    private Control ResourceLink(string name, IReadOnlyList<AspireResource> others) =>
        others.Any(o => o.IsNamed(name)) ? Link(name, AspireWords.ShowResource(name), () => choose(name), "aspireRelated") : Words(name);

    /// <summary>A resource's health as the lists show it (healthy, unhealthy, degraded), or null for one with no health
    /// report, as a container with no health check shows none (Aspire calls such a resource healthy once it runs).</summary>
    internal static string? Health(AspireResource resource) =>
        JsonMembers.Properties(resource.Data, "healthReports").Count > 0 ? resource.HealthStatus?.ToLowerInvariant() : null;

    /// <summary>A health report: its status, what it says, and an exception it carries.</summary>
    private static SelectableWords Report(JsonElement report)
    {
        string? status = JsonMembers.Text(report, "status")?.ToLowerInvariant();
        Words? said = status is null ? AspireWords.NoStatus : null;
        foreach (string part in ((string?[])[status, JsonMembers.Text(report, "description"), JsonMembers.Text(report, "exceptionMessage")]).OfType<string>().Where(w => w.Length > 0))
        {
            said = said is null ? part : AspireWords.ReportSaid(said, part);
        }
        return Words(said ?? Core.Words.Verbatim(string.Empty), brush: status == "unhealthy" ? TokenKeys.Error : null);
    }

    /// <summary>A variable's or property's value, a secret's masked whatever the AppHost sent (a list's items as a program's
    /// arguments, the word after a flag naming a secret among them); none said so.</summary>
    private static SelectableWords Value(string name, JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => Words(AspireWords.NoValue, brush: TokenKeys.TextMuted),
        JsonValueKind.String => Words(ContainerSecrets.Shown(name, value.GetString() ?? string.Empty), code: true),
        JsonValueKind.Array => Words(ContainerSecrets.Shown(name, string.Join(", ", ContainerSecrets.Arguments([.. value.EnumerateArray().Select(Plain)]))), code: true),
        _ => Words(ContainerSecrets.Shown(name, value.GetRawText()), code: true),
    };

    private static string Plain(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.GetRawText();
}
