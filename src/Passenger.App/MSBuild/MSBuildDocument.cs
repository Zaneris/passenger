using System.Globalization;
using Passenger.App.Packages;
using Passenger.App.Run;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Host;
using Passenger.Packages;
using Passenger.Text;
using Passenger.Workspace;
using Passenger.Xaml.Syntax;

namespace Passenger.App.MSBuild;

/// <summary>One open MSBuild file's code help. Completion reads its text as typed with the project's last evaluation;
/// the project is evaluated again with the open files' unsaved text once typing pauses, so its errors and values are
/// the screen's, and its errors and warnings in this file, with the advisories of the packages it references and the
/// versions of them their owners deprecated, are the file's markers. An evaluation that fails (XML that does not read,
/// an unknown SDK) keeps the last one that did for names and values, and says why on its line.</summary>
public sealed class MSBuildDocument : IDisposable
{
    /// <summary>Who checks the file, as an agent is told while its check is under way.</summary>
    internal const string Checker = "the project's MSBuild evaluation";

    private readonly MSBuildService service;
    private readonly Debounce inspecting;
    private (int Version, XmlTree Tree)? parsed;
    private IReadOnlyList<InsightDiagnostic> diagnostics = [];

    /// <summary>The deprecated versions of the packages the file references, by id and version as its marks read them,
    /// for the card over one.</summary>
    private IReadOnlyDictionary<(string Id, string Version), Deprecation> deprecated = new Dictionary<(string, string), Deprecation>();

    /// <summary>The project's vulnerable versions it gets only through others, by package, as its marks read them.</summary>
    private IReadOnlyDictionary<string, IReadOnlyList<TransitiveUse>> exposed = new Dictionary<string, IReadOnlyList<TransitiveUse>>();

    private bool disposed;

    internal MSBuildDocument(MSBuildService service, OpenDocument document)
    {
        this.service = service;
        Document = document;
        inspecting = new Debounce(Editors.TypingPauses.ProjectFile, InspectAsync, () => document.Checking(Checker));
        document.Text.Changed += OnChanged;
        First = InspectAsync();
    }

    public OpenDocument Document { get; }

    /// <summary>The project the file was last evaluated through; null before, or with none to evaluate it through.</summary>
    public string? Project { get; private set; }

    /// <summary>The project's last evaluation that succeeded, for names and values; null before one has.</summary>
    public MSBuildInsight? Insight { get; private set; }

    /// <summary>The text version the last evaluation (successful or not) was of.</summary>
    public int? EvaluatedVersion { get; private set; }

    /// <summary>The file's first evaluation, which hover and Go to Declaration wait for.</summary>
    public Task First { get; }

    /// <summary>The file's markup as it stands, parsed once a version: for an action that changes the text at once (a
    /// completion's commit) or an agent's call; what each pause reads is parsed on a worker (<see cref="ParsedAsync"/>).</summary>
    public XmlTree Tree
    {
        get
        {
            int version = Document.Text.Version;
            if (parsed is { } kept && kept.Version == version)
            {
                return kept.Tree;
            }
            XmlTree tree = XmlTree.Parse(Document.Text.Snapshot.ToString());
            parsed = (version, tree);
            return tree;
        }
    }

    /// <summary>The file's markup as it stands as this is asked, with that text: parsed once a version, on a worker.</summary>
    private async Task<(TextSnapshot Text, XmlTree Tree)> ParsedAsync()
    {
        int version = Document.Text.Version;
        TextSnapshot text = Document.Text.Snapshot;
        if (parsed is { } kept && kept.Version == version)
        {
            return (text, kept.Tree);
        }
        XmlTree tree = await BackgroundWork.Run(() => XmlTree.Parse(text.ToString()));
        if (Document.Text.Version == version)
        {
            parsed = (version, tree);
        }
        return (text, tree);
    }

    /// <summary>Whether the last evaluation read one of these files, or the file is one of them; with files come or gone
    /// among them, whether one is in a folder its wildcards walked.</summary>
    internal bool Read(IReadOnlyCollection<string> paths, bool cameOrWent) =>
        paths.Any(p => PathNames.Same(p, Document.Path)) || Insight?.Raw.Inputs.Any(i => paths.Any(p => PathNames.Same(p, i.Path))) == true
            || (Project is { } project && paths.Any(p => PathNames.Same(p, project)))
            || (cameOrWent && Insight is { } last && paths.Any(last.Walked));

    /// <summary>Whether the file is a project whose restore (its project.assets.json, as its evaluation names it) is among
    /// those written.</summary>
    internal bool Restores(IReadOnlySet<string> assets) =>
        assets.Count > 0 && Project is { } own && PathNames.Same(own, Document.Path)
        && (Insight?.Value(CarriedProperties.ProjectAssetsFile) is { Length: > 0 } named ? named : Passenger.Xaml.Projects.ProjectInputs.FindAssets(own)) is { } restore
        && assets.Any(a => PathNames.Same(a, PathNames.Canonical(restore)));

    /// <summary>Whether the last evaluation walked folders, whose files coming or going would change what its items take in.</summary>
    internal bool Walks => Insight?.Raw.Folders.Count > 0;

    /// <summary>Has the file evaluated again once typing would have paused.</summary>
    internal void Again() => inspecting.Restart();

    private async Task<MSBuildContext> ContextAsync()
    {
        (_, XmlTree tree) = await ParsedAsync();
        IReadOnlyList<string> sdks = await service.SdksAsync();
        MSBuildSchema schema = await BackgroundWork.Run(() => MSBuildSchema.Instance);
        return new MSBuildContext(Document.Path, tree, schema, Insight, sdks);
    }

    /// <summary>What completion offers at a caret, for the text as it stands: package ids and versions asked of the feeds, a
    /// version marked where it is vulnerable or deprecated, its card saying the advisory and the deprecation in full.</summary>
    public async Task<MSBuildCompletionList?> CompleteAsync(int caret, CancellationToken cancel)
    {
        MSBuildContext context = await ContextAsync();
        MSBuildCompletionList? list = await BackgroundWork.Run(() => MSBuildCompletion.At(context, caret), cancel);
        if (list?.Packages is not { } ask || service.Feed is not { } feeds)
        {
            return list;
        }
        IPackageFeed? feed = null;
        try
        {
            feed = await feeds();
            if (ask.Id is null)
            {
                IReadOnlyList<PackageSummary> found = await feed.SearchAsync(ask.Typed.Trim(), false, cancel);
                return list with
                {
                    Items = [.. found.Select((p, i) => new MSBuildItem(p.Id, MSBuildItemKind.Package, p.Id, p.Version, p.Description.Length > 0 ? p.Description : null)
                    {
                        Package = new PackageChoice(p.Id, p.Version),
                        SortText = string.Create(CultureInfo.InvariantCulture, $"{i:D4}"),
                    })],
                };
            }
            IReadOnlyList<string> versions = await feed.VersionsAsync(ask.Id, true, cancel);
            Task<VulnerabilityData> auditing = service.KnownVulnerabilitiesAsync();
            Task deprecating = service.DeprecationsAsync([.. versions.Select(v => (ask.Id, v))]);
            await Task.WhenAll(auditing, deprecating);
            VulnerabilityData known = await auditing;
            return list with
            {
                Items = [.. versions.OrderByDescending(v => v, VersionOrder.Instance).Select((v, i) =>
                {
                    Deprecation? deprecation = service.Deprecated?.Invoke(ask.Id, v);
                    // Both marks shortened to fit the width a list gives a detail; the card says them whole.
                    Words? detail = (known.Of(ask.Id, v), deprecation) switch
                    {
                        ([{ } gravest, ..], not null) => MSBuildWords.VulnerableDeprecated(gravest.Severity.ToString()),
                        ([{ } gravest, ..], null) => MSBuildWords.SeverityVulnerability(gravest.Severity.ToString()),
                        (_, not null) => MSBuildWords.Deprecated,
                        _ => VersionOrder.IsPrerelease(v) ? MSBuildWords.Prerelease : null,
                    };
                    Words[] said = [.. Card(Advise(known, ask.Id, v)?.Message, deprecation is null ? [] : Told(ask.Id, v, deprecation))];
                    return new MSBuildItem(v, MSBuildItemKind.Version, v, detail, said.Length > 0 ? Words.Joined("\n", said) : null) { SortText = string.Create(CultureInfo.InvariantCulture, $"{i:D4}") };
                })],
            };
        }
        catch (Exception failed) when (FeedSet.IsFeedFailure(failed) && !cancel.IsCancellationRequested)
        {
            service.Say(MSBuildWords.DidNotAnswer(feed is null ? MSBuildWords.FolderFeeds : Words.Verbatim(feed.Name), RefusedException.Of(failed)));
            return null;
        }
    }

    /// <summary>The name at an offset and what completion and the cards read, once the file's first evaluation is in.</summary>
    public async Task<(MSBuildSymbol Symbol, MSBuildContext Context)?> SymbolAsync(int offset)
    {
        await First;
        MSBuildContext context = await ContextAsync();
        return MSBuildNavigation.At(context.Tree, offset) is { } symbol ? (symbol, context) : null;
    }

    /// <summary>The hover card's words for the name at an offset.</summary>
    public async Task<IReadOnlyList<Words>?> DescribeAsync(int offset)
    {
        if (await SymbolAsync(offset) is not { } found)
        {
            return null;
        }
        VulnerabilityData known = found.Symbol.Kind == MSBuildSymbolKind.Item && MSBuildSyntax.PackageItems.Contains(found.Symbol.Name)
            ? await service.KnownVulnerabilitiesAsync()
            : VulnerabilityData.None;
        IReadOnlyDictionary<(string Id, string Version), Deprecation> told = deprecated;
        return await BackgroundWork.Run(() => MSBuildNavigation.Describe(found.Symbol, found.Context, (id, version) => Card(Advise(known, id, version)?.Message, Told(told, id, version))));
    }

    /// <summary>A package version's card lines: its known vulnerability where it has one, then its deprecation's.</summary>
    private static IReadOnlyList<Words> Card(Words? advisory, IReadOnlyList<Words> deprecation) => [.. advisory is null ? [] : new[] { advisory }, .. deprecation];

    /// <summary>The card's lines on a deprecated version: why and what to use instead, then its owner's own; none where it
    /// is not deprecated.</summary>
    private static IReadOnlyList<Words> Told(IReadOnlyDictionary<(string Id, string Version), Deprecation> told, string id, string version) =>
        told.FirstOrDefault(t => t.Key.Id.Equals(id, StringComparison.OrdinalIgnoreCase) && t.Key.Version.Equals(version, StringComparison.OrdinalIgnoreCase)).Value
            is { } deprecation ? Told(id, version, deprecation) : [];

    /// <summary>The card's lines on a version deprecated as given: why and what to use instead, then its owner's own, as
    /// written.</summary>
    private static IReadOnlyList<Words> Told(string id, string version, Deprecation deprecation) =>
        [Deprecated(id, version, deprecation), .. Words.Names(deprecation.Message.Split('\n', StringSplitOptions.TrimEntries).Where(l => l.Length > 0))];

    /// <summary>The words on a deprecated package version: why, and the package its owner names to use instead.</summary>
    private static Words Deprecated(string id, string version, Deprecation deprecation) => deprecation.Instead is { } instead
        ? MSBuildWords.DeprecatedUseInstead(id, version, deprecation.Why, instead)
        : MSBuildWords.DeprecatedBecause(id, version, deprecation.Why);

    /// <summary>Where Go to Declaration may go from the name at an offset; each file gone into is evaluated through this
    /// file's project.</summary>
    public async Task<(MSBuildSymbol Symbol, IReadOnlyList<MSBuildTarget> Targets)?> TargetsAsync(int offset)
    {
        if (await SymbolAsync(offset) is not { } found)
        {
            return null;
        }
        IReadOnlyList<MSBuildTarget> targets = await BackgroundWork.Run(() => MSBuildNavigation.Targets(found.Symbol, found.Context));
        if (Project is { } project)
        {
            foreach (MSBuildTarget target in targets)
            {
                service.CameFrom(target.Place.Path, project);
            }
        }
        return (found.Symbol, targets);
    }

    /// <summary>Evaluates the project through which the file is read, its open files' text as it stands, and shows what it
    /// found in this file, unless the text changed meanwhile (the next pause asks again).</summary>
    private async Task InspectAsync()
    {
        using IDisposable held = BackgroundWork.Scope();
        using IDisposable checking = Document.Checking(Checker);
        if (disposed || service.ProjectFor(Document.Path) is not { } project)
        {
            return;
        }
        int version = Document.Text.Version;
        Dictionary<string, TextSnapshot> texts = service.Texts();
        Dictionary<string, string> properties = service.Properties();
        MSBuildInsight insight;
        try
        {
            if (await service.HostAsync() is not { } host)
            {
                return;
            }
            insight = await BackgroundWork.Run(async () => new MSBuildInsight(await host.InspectAsync(project, properties, MSBuildService.TextsOf(texts))));
        }
        catch (ProjectHostFailed failed)
        {
            if (!disposed)
            {
                service.Say(MSBuildWords.CouldNotEvaluate(Words.Verbatim(Path.GetFileName(project)), failed.Why));
            }
            return;
        }
        if (disposed)
        {
            return;
        }
        MSBuildFiles.Learn(insight.Raw.Installed);
        await TakeAsync(insight, version);
        service.Inspected(this, insight, texts);
    }

    /// <summary>Another open file's evaluation of this file's project, taken up when it read this file's text as it stands
    /// (its unsaved text, or the disk's when it has none), so the project's files never ask again of each other.</summary>
    internal async Task AdoptAsync(MSBuildInsight insight, IReadOnlyDictionary<string, TextSnapshot> texts)
    {
        using IDisposable held = BackgroundWork.Scope();
        using IDisposable checking = Document.Checking(Checker);
        int version = Document.Text.Version;
        TextSnapshot now = Document.Text.Snapshot;
        bool same = Document.IsModified
            ? texts.TryGetValue(Document.Path, out TextSnapshot? read)
                && (ReferenceEquals(read, now) || read.Length == now.Length && await BackgroundWork.Run(() => read.ToString() == now.ToString()))
            : !texts.ContainsKey(Document.Path);
        if (same && !disposed)
        {
            await TakeAsync(insight, version);
        }
        else
        {
            Again();
        }
    }

    /// <summary>An evaluation of the text at a version: kept for names and values when it succeeded, and its problems in
    /// this file shown, unless the text changed meanwhile (the next pause asks again).</summary>
    private async Task TakeAsync(MSBuildInsight insight, int version)
    {
        Project = insight.Project;
        if (insight.Evaluated)
        {
            Insight = insight;
        }
        if (Document.Text.Version != version)
        {
            return;
        }
        EvaluatedVersion = version;
        diagnostics = [.. insight.Raw.Diagnostics.Where(d => d.File.Length > 0 && PathNames.Same(PathNames.Canonical(d.File), Document.Path)
            || (d.File.Length == 0 && PathNames.Same(insight.Project, Document.Path)))];
        (TextSnapshot text, XmlTree tree) = await ParsedAsync();
        (IReadOnlyList<Marker> advisories, Task deprecating) = await AdvisoriesAsync(tree, version);
        // Typed on meanwhile, the next pause evaluates the text as it stands and shows what that finds.
        if (Document.Text.Version == version)
        {
            Show(text, tree, advisories);
        }
        if (deprecating.IsCompleted)
        {
            return;
        }
        // The file's own problems are shown before the feeds say which versions are deprecated.
        await deprecating;
        if (!disposed && Document.Text.Version == version)
        {
            (advisories, _) = await AdvisoriesAsync(tree, version);
            if (Document.Text.Version == version)
            {
                Show(text, tree, advisories);
            }
        }
    }

    /// <summary>The packages this file references or pins whose version a known advisory affects, NuGet's audit warning on
    /// the version (or the id, when the version is the central one), and whose version its owner deprecated, as far as
    /// known; with the read of those not known yet.</summary>
    private async Task<(IReadOnlyList<Marker> Marked, Task Deprecating)> AdvisoriesAsync(XmlTree tree, int version)
    {
        List<(XmlElement Element, string Id, string Version, TextRange Range)> packages = [];
        IReadOnlyDictionary<string, (string Version, MSBuildPlace Place)> central = Insight?.CentralVersions() ?? new Dictionary<string, (string, MSBuildPlace)>();
        foreach (XmlElement element in tree.Elements.Where(e => MSBuildSyntax.PackageItems.Contains(e.LocalName) && MSBuildSyntax.RoleOf(e) == MSBuildRole.Item))
        {
            if (element.Attribute("Include") is not { HasValue: true } include || include.Value.Trim() is not { Length: > 0 } id || MSBuildSyntax.IsExpression(id))
            {
                continue;
            }
            XmlAttribute? written = element.Attribute(MSBuildNames.VersionOverride) ?? element.Attribute(MSBuildNames.Version);
            string? pinned = written?.Value.Trim() ?? MSBuildSyntax.ValueOf(element, MSBuildNames.VersionOverride, tree.Text) ?? MSBuildSyntax.ValueOf(element, MSBuildNames.Version, tree.Text);
            if (pinned is { Length: > 0 } && !MSBuildSyntax.IsExpression(pinned))
            {
                packages.Add((element, id, pinned, written?.ValueRange ?? include.ValueRange));
            }
            else if (pinned is null && element.LocalName == MSBuildNames.PackageReference && central.TryGetValue(id, out (string Version, MSBuildPlace Place) given) && given.Version.Length > 0)
            {
                packages.Add((element, id, given.Version, include.ValueRange));
            }
        }
        // A project file's own: the packages it gets only through others, which no reference of its marks.
        IReadOnlyDictionary<string, IReadOnlyList<TransitiveUse>> brought = Project is { } own && PathNames.Same(own, Document.Path) && service.Brought is { } bringing
            ? await bringing(own) : new Dictionary<string, IReadOnlyList<TransitiveUse>>();
        if (packages.Count == 0 && brought.Count == 0)
        {
            deprecated = new Dictionary<(string, string), Deprecation>();
            exposed = new Dictionary<string, IReadOnlyList<TransitiveUse>>();
            return ([], Task.CompletedTask);
        }
        VulnerabilityData known = await service.KnownVulnerabilitiesAsync();
        if (disposed || Document.Text.Version != version)
        {
            return ([], Task.CompletedTask);
        }
        exposed = brought.Select(b => (b.Key, Uses: (IReadOnlyList<TransitiveUse>)[.. b.Value.Where(u => known.Of(b.Key, u.Version).Count > 0)]))
            .Where(b => b.Uses.Count > 0).ToDictionary(b => b.Key, b => b.Uses, StringComparer.OrdinalIgnoreCase);
        Task deprecating = service.DeprecationsAsync([.. packages.Select(p => (p.Id, p.Version)).Distinct()]);
        Dictionary<(string Id, string Version), Deprecation> told = [];
        foreach ((_, string id, string at, _) in packages)
        {
            if (service.Deprecated?.Invoke(id, at) is { } deprecation)
            {
                told.TryAdd((id, at), deprecation);
            }
        }
        deprecated = told;
        IEnumerable<Marker> vulnerable = packages.Select(p => (p.Range, Advice: Advise(known, p.Id, p.Version))).Where(p => p.Advice is not null)
            .Select(p => Marked(p.Range, p.Advice!.Value));
        IEnumerable<Marker> outdated = packages.Where(p => told.ContainsKey((p.Id, p.Version)))
            .Select(p => (p.Range, Said: Deprecated(p.Id, p.Version, told[(p.Id, p.Version)])))
            .Select(p => new Marker(p.Range, MarkerKind.Warning, p.Said.English) { Worded = p.Said });
        return ([.. vulnerable, .. outdated, .. Exposed(tree, exposed, known)], deprecating);
    }

    /// <summary>NuGet's audit warning on each vulnerable version the project gets only through others, on each reference of
    /// the file that brings it in, else on the project's element: what brings it in, for which frameworks.</summary>
    private static IEnumerable<Marker> Exposed(XmlTree tree, IReadOnlyDictionary<string, IReadOnlyList<TransitiveUse>> exposed, VulnerabilityData known)
    {
        foreach ((string id, IReadOnlyList<TransitiveUse> uses) in exposed)
        {
            foreach (IGrouping<(string By, string Version), TransitiveUse> each in uses.SelectMany(u => u.BroughtBy.Select(by => (By: by, Use: u)))
                .GroupBy(b => (b.By, b.Use.Version), b => b.Use))
            {
                string[] frameworks = [.. each.Select(u => u.Framework).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)];
                if ((BringerOf(tree, each.Key.By) ?? tree.Root?.NameRange) is { } at && Advise(known, id, each.Key.Version, (each.Key.By, frameworks)) is { } advice)
                {
                    yield return Marked(at, advice);
                }
            }
        }
    }

    /// <summary>The include of the file's reference to a package or project that brings others in, by its name; null where
    /// the file has none (another file's reference brings it in).</summary>
    private static TextRange? BringerOf(XmlTree tree, string name) =>
        tree.Elements.FirstOrDefault(e => MSBuildSyntax.RoleOf(e) == MSBuildRole.Item && e.Attribute("Include") is { HasValue: true } include
            && ((e.LocalName == MSBuildNames.PackageReference && include.Value.Trim().Equals(name, StringComparison.OrdinalIgnoreCase))
                || (e.LocalName == MSBuildNames.ProjectReference && Path.GetFileNameWithoutExtension(include.Value.Trim().Replace('\\', '/')).Equals(name, StringComparison.OrdinalIgnoreCase))))
            ?.Attribute("Include")?.ValueRange;

    /// <summary>The vulnerable versions the project gets only through others whose mark holds an offset of the file as it
    /// stands, by package: those a reference there brings in, or on the project's element those no reference of the file
    /// brings in; none in a file that is no project, or before its marks were read.</summary>
    public IReadOnlyList<(string Id, IReadOnlyList<TransitiveUse> Uses)> ExposedAt(int offset)
    {
        if (exposed.Count == 0)
        {
            return [];
        }
        XmlTree tree = Tree;
        List<(string, IReadOnlyList<TransitiveUse>)> found = [];
        foreach ((string id, IReadOnlyList<TransitiveUse> uses) in exposed)
        {
            TextRange?[] places = [.. uses.SelectMany(u => u.BroughtBy).Distinct(StringComparer.OrdinalIgnoreCase).Select(by => BringerOf(tree, by) ?? tree.Root?.NameRange)];
            if (places.Any(p => p is { } at && offset >= at.Start && offset <= at.End))
            {
                found.Add((id, uses));
            }
        }
        return found;
    }

    /// <summary>NuGet's audit words for a package version's gravest known advisory (NU1901 low to NU1904 critical), naming
    /// the reference that brings it in, for which frameworks, where the project gets it only <paramref name="through"/> one.</summary>
    private static (string Code, Words Message)? Advise(VulnerabilityData known, string id, string version, (string By, string[] Frameworks)? through = null) =>
        known.Of(id, version) is [{ } gravest, ..]
            ? (gravest.Severity switch
            {
                AdvisorySeverity.Low => "NU1901",
                AdvisorySeverity.Moderate => "NU1902",
                AdvisorySeverity.High => "NU1903",
                _ => "NU1904",
            }, through switch
            {
                null => MSBuildWords.KnownVulnerability(id, version, gravest.Severity.ToString(), gravest.Address),
                ({ } by, []) => MSBuildWords.KnownVulnerabilityBroughtIn(id, version, by, gravest.Severity.ToString(), gravest.Address),
                ({ } by, { } frameworks) => MSBuildWords.KnownVulnerabilityBroughtInFor(id, version, by, Plural.Listed(Words.Names(frameworks)), gravest.Severity.ToString(), gravest.Address),
            })
            : null;

    /// <summary>A mark of NuGet's audit warning, its words in each reader's language beside its English.</summary>
    private static Marker Marked(TextRange range, (string Code, Words Message) advice) =>
        Marker.Coded(range, MarkerKind.Warning, advice.Code, advice.Message.English) with { Worded = advice.Message };

    /// <summary>The evaluation's problems in this file placed on its lines, with the advisories and the references breaking the
    /// folder's layer rules, in the text as it stands and its markup.</summary>
    private void Show(TextSnapshot text, XmlTree tree, IReadOnlyList<Marker> advisories)
    {
        if (disposed)
        {
            return;
        }
        shownAdvisories = advisories;
        IEnumerable<Marker> found = diagnostics.Select(d => Marker.Coded(RangeOf(text, tree, d), d.Error ? MarkerKind.Error : MarkerKind.Warning, d.Code, BuildOutput.Unplaced(d.Message)));
        LayersBroken = LayerMarks(tree);
        NativesMissing = NativeMarks(tree);
        // Text typed at a problem's start goes before it.
        Document.Markers = [.. found.Concat(advisories).Concat(LayersBroken.Select(b => b.Mark)).Concat(NativesMissing.Select(m => m.Mark)).Concat(UnstatedMarks(tree))
            .Select(m => m with { Range = Clamped(m.Range, text.Length), StartGravity = AnchorGravity.After })];
    }

    /// <summary>The advisories last shown, which the marks are shown with again as the layer rules change.</summary>
    private IReadOnlyList<Marker> shownAdvisories = [];

    /// <summary>The file's references to projects the folder's layer rules keep its project's layer from using, as last shown:
    /// each marked on its include, with the layer of the project and that of the one it references.</summary>
    public IReadOnlyList<(Marker Mark, string From, string To)> LayersBroken { get; private set; } = [];

    /// <summary>The project's packages with no native library for the system its program runs on here, as last shown: each
    /// marked where the file names it or what brings it in, else on the project's element.</summary>
    public IReadOnlyList<(Marker Mark, ShownMissingNative Shown)> NativesMissing { get; private set; } = [];

    /// <summary>The marks of a project file's packages with no native library here; none in a file that is no project.</summary>
    private IReadOnlyList<(Marker Mark, ShownMissingNative Shown)> NativeMarks(XmlTree tree) =>
        Project is { } project && PathNames.Same(project, Document.Path) && service.MissingNatives?.Invoke(project) is { } missing
            ? [.. missing.Select(shown => (new Marker(ReferenceOf(tree, shown.Missing) ?? tree.Root?.NameRange ?? new TextRange(0, 0), MarkerKind.Warning, shown.Said.English) { Worded = shown.Said }, shown))]
            : [];

    /// <summary>A quiet mark on each reference of a project file whose package, or one it brings in, doesn't say it works as the
    /// project is to be published: one a reference, and none for what another file references. What the native AOT compiler
    /// found there that no line of code has is a warning, on the project's element where the file has no such reference.</summary>
    private IEnumerable<Marker> UnstatedMarks(XmlTree tree) =>
        Project is { } project && PathNames.Same(project, Document.Path) && service.Unstated?.Invoke(project) is { } unstated
            ? UnstatedPackage.ByReference(unstated).Select(r => (At: BringerOf(tree, r.Reference) ?? (r.Alone ? tree.Root?.NameRange : null), r.Said, r.Alone)).Where(r => r.At is not null)
                .Select(r => new Marker(r.At!.Value, r.Alone ? MarkerKind.Warning : MarkerKind.Info, r.Said.English) { Worded = r.Said })
            : [];

    /// <summary>Where a project file names a package with no native library, or the first that brings it in; null where it
    /// names neither.</summary>
    internal static TextRange? ReferenceOf(XmlTree tree, ProjectMissingNative missing) =>
        missing.BroughtBy.DefaultIfEmpty(missing.Id).Select(name => BringerOf(tree, name)).FirstOrDefault(range => range is not null);

    /// <summary>Where a project's file on disk names the first of some packages or projects; null where it names none, or does not
    /// read.</summary>
    internal static TextPosition? PlaceOf(string project, IEnumerable<string> names)
    {
        try
        {
            return FileText.Load(project) is { } file && XmlTree.Parse(file.Text) is var tree && names.Select(name => BringerOf(tree, name)).FirstOrDefault(range => range is not null) is { } range
                ? TextSnapshot.From(file.Text).GetPosition(range.Start) : null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The folder's layer rules, or what its packages lack, changed: the file's marks shown again with
    /// its references held to them, as its text was last evaluated.</summary>
    internal void MarksChanged()
    {
        if (EvaluatedVersion is { } version && version == Document.Text.Version && parsed is { } kept && kept.Version == version)
        {
            Show(Document.Text.Snapshot, kept.Tree, shownAdvisories);
        }
    }

    /// <summary>A project file's references to projects in a layer its own may not use, by the rules, each project placed by
    /// its name and its file (<see cref="Roslyn.Extension.LayerRules.Breaks(string, string, string, string)"/>).</summary>
    private IReadOnlyList<(Marker Mark, string From, string To)> LayerMarks(XmlTree tree)
    {
        if (service.Layers?.Invoke() is not { } rules || Project is not { } project || !PathNames.Same(project, Document.Path)
            || rules.Of(Path.GetFileNameWithoutExtension(project), string.Empty, project) is not { } user)
        {
            return [];
        }
        List<(Marker, string, string)> found = [];
        foreach (XmlElement element in tree.Elements.Where(e => e.LocalName == MSBuildNames.ProjectReference && MSBuildSyntax.RoleOf(e) == MSBuildRole.Item))
        {
            if (element.Attribute("Include") is not { HasValue: true } include)
            {
                continue;
            }
            string referenced = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(project)!, ItemPaths.Unescaped(include.Value.Trim()).Replace('\\', '/')));
            string name = Path.GetFileNameWithoutExtension(referenced);
            if (rules.Of(name, string.Empty, referenced) is { } used && Roslyn.Extension.LayerRules.Breaks(user, used))
            {
                Words broken = DependencyMap.LayersFile.Said(rules, user.Name, used.Name, name);
                found.Add((new Marker(include.ValueRange, MarkerKind.Warning, broken.English) { Worded = broken }, user.Name, used.Name));
            }
        }
        return found;
    }

    /// <summary>A range held inside a text of a length.</summary>
    private static TextRange Clamped(TextRange range, int length)
    {
        int start = Math.Clamp(range.Start, 0, length);
        return TextRange.FromBounds(start, Math.Clamp(range.End, start, length));
    }

    /// <summary>Where a problem MSBuild places at a line and column goes: an import not found on its Project, a
    /// condition's on its value, an element's on its name; one with no place (an unknown SDK) on the Project's Sdk.</summary>
    private static TextRange RangeOf(TextSnapshot text, XmlTree tree, InsightDiagnostic diagnostic)
    {
        if (diagnostic.Line <= 0 || diagnostic.Line > text.LineCount)
        {
            return tree.Root is { } root ? root.Attribute("Sdk") is { HasValue: true } sdk ? sdk.ValueRange : root.NameRange : new TextRange(0, 0);
        }
        LineSpan line = text.GetLine(diagnostic.Line - 1);
        int at = line.Start + Math.Clamp(diagnostic.Column - 1, 0, line.Length);
        if (at < line.End && text[at] == '<' && tree.ElementAt(at + 1) is { } element && element.Start == at)
        {
            return diagnostic.Code == "MSB4019" && element.Attribute("Project") is { HasValue: true } project && project.ValueRange.Length > 0
                ? project.ValueRange
                : element.NameRange;
        }
        if (tree.ElementAt(at) is { } owner && owner.Attributes.FirstOrDefault(a => a.NameStart == at) is { } attribute)
        {
            return attribute.HasValue && attribute.ValueRange.Length > 0 ? attribute.ValueRange : attribute.NameRange;
        }
        int end = at;
        while (end < line.End && MarkupNames.IsNameChar(text[end]))
        {
            end++;
        }
        return end > at ? TextRange.FromBounds(at, end) : TextRange.FromBounds(line.Start + (line.Length - text.GetText(line.Start, line.Length).TrimStart().Length), line.End);
    }

    private void OnChanged(object? sender, DocumentChangedEventArgs e) => inspecting.Restart();

    public void Dispose()
    {
        disposed = true;
        inspecting.Stop();
        Document.Text.Changed -= OnChanged;
        if (Document.Markers.Count > 0)
        {
            Document.Markers = [];
        }
    }
}
