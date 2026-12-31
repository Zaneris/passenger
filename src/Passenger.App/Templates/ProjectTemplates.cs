using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Passenger.Core;

namespace Passenger.App.Templates;

/// <summary>The templates <c>dotnet new</c> has installed for one SDK: its project templates, with the known packages'
/// kinds it lacks, in families (Console, Unit Test, Web), each Type a template group (xUnit Test Project) with its
/// languages, target frameworks and options; the solution formats <c>dotnet new sln</c> makes; and its item templates
/// (API Controller, Razor Component, .gitignore), as groups alike.</summary>
public sealed record TemplateCatalog(string Sdk, IReadOnlyList<TemplateFamily> Families, IReadOnlyList<string> SolutionFormats, string SolutionFormat,
    IReadOnlyList<ProjectTemplate> Items)
{
    /// <summary>Every template, family by family.</summary>
    public IReadOnlyList<ProjectTemplate> Templates { get; } = [.. Families.SelectMany(f => f.Types)];

    /// <summary>What it offers, as text: two reads of the same templates (the watch's after the dialog's own) are the same.</summary>
    public string Shape { get; } = ShapeOf(Sdk, Families, SolutionFormats, SolutionFormat, Items);

    private static string ShapeOf(string sdk, IReadOnlyList<TemplateFamily> families, IReadOnlyList<string> formats, string format, IReadOnlyList<ProjectTemplate> items)
    {
        static string Variant(TemplateVariant v) =>
            $"{v.Identity}:{v.Language}:{string.Join(',', v.Frameworks)}:{v.DefaultFramework}:{v.OutputType}:{v.Description.English}:{v.Refused?.English}:"
            + string.Join(',', v.Options.Select(o => string.Create(CultureInfo.InvariantCulture, $"{o.Name}={o.Default}/{o.Label}/{o.Kind}/{o.Choices.Count}/{o.EnabledWhen}/{o.Through}")));
        static string Type(string family, ProjectTemplate t) =>
            $"{family}|{t.TypeName}|{t.Name}|{t.Shown}|{string.Join(',', t.ShortNames)}|{t.IsSolution}|{t.Pack?.Id}|{t.DefaultName}|{string.Join(';', t.Variants.Select(Variant))}";
        IEnumerable<string> types = families.SelectMany(f => f.Types.Select(t => Type(f.Name, t)));
        return string.Join('\n', [sdk, string.Join(',', formats), format, .. types, .. items.Select(i => Type("item", i))]);
    }
}

/// <summary>A template group as <c>dotnet new list</c> shows it, by the name and short name of its newest template, made
/// of a template per language and framework band (<see cref="Variants"/>, newest first).</summary>
public sealed record ProjectTemplate([VerbatimWords("a template's name, by which it is known; Shown and Titled are what a person reads")] string Name, IReadOnlyList<string> ShortNames, string Author, IReadOnlyList<string> Classifications,
    string DefaultName, IReadOnlyList<TemplateVariant> Variants)
{
    /// <summary>The name it is created by.</summary>
    public string ShortName => ShortNames[0];

    /// <summary>Its name as New Project shows it: its template's own in the language its words were read in, where it
    /// carries one, else <see cref="Name"/>, by which it is known.</summary>
    public string Shown { get; init; } = Name;

    /// <summary>Its name as New Item and Add show it: Passenger's own item template's in the language in force,
    /// dotnet new's as its package names it (<see cref="Name"/>).</summary>
    public Words Titled { get; init; } = Words.Verbatim(Name);

    /// <summary>The family New Project lists it in (<see cref="TemplateFamilies"/>).</summary>
    public string Family { get; init; } = Name;

    /// <summary>Its name in its family's Type chooser: its name without what the family's says ("xUnit" of xUnit Test
    /// Project in Unit Test).</summary>
    public string TypeName { get; init; } = Name;

    /// <summary>Whether it makes a whole solution (its type is "solution"), which only New Solution offers.</summary>
    public bool IsSolution { get; init; }

    /// <summary>The package that brings it when dotnet new has not got it yet; null for an installed template.</summary>
    public TemplatePack? Pack { get; init; }

    /// <summary>Passenger's own item template it is, which the IDE makes itself; null for dotnet new's.</summary>
    public OwnTemplate? Own { get; init; }

    /// <summary>For one of Passenger's own, dotnet new's template of the same item (its class of Passenger's Class), which New
    /// Item lists in no row of its own but offers to make it under More options; null where dotnet new has none.</summary>
    public ProjectTemplate? Twin { get; init; }

    /// <summary>Whether it is Passenger's own Godot 4 game, whose files the IDE writes itself (<see cref="OwnTemplates.GodotGame"/>).</summary>
    public bool GodotGame { get; init; }

    /// <summary>Whether it is Passenger's own Unity project, which the person's Unity editor makes (<see cref="OwnTemplates.UnityProject"/>).</summary>
    public bool UnityProject { get; init; }

    /// <summary>Whether it is a project template of Passenger's own whose files the IDE writes in dotnet new's place, the rest of
    /// a creation as dotnet new's (<see cref="OwnTemplates.WinUIApp"/>).</summary>
    public bool OwnProject { get; init; }

    /// <summary>Whether Passenger makes it rather than dotnet new, so no list of dotnet new's has it: an item template of
    /// its own, its Godot game, its Unity project or a project template of its own.</summary>
    public bool PassengersOwn => Own is not null || GodotGame || UnityProject || OwnProject;

    /// <summary>Whether it makes what it makes by the name given: false for one whose name has no default (.gitignore).</summary>
    public bool TakesName { get; init; } = true;

    /// <summary>The systems it is made on, as a template's os constraint names them (Windows, Linux, OSX); null for every one.</summary>
    public IReadOnlyList<string>? Systems { get; init; }

    /// <summary>Whether it is made on this system (<see cref="ProjectTemplates.MadeOn"/>), and so listed.</summary>
    public bool MadeHere => ProjectTemplates.MadeOn(Systems);

    /// <summary>Why dotnet new refuses each of its templates here (<see cref="TemplateVariant.Refused"/>), the first's words,
    /// which lists it greyed; null where it makes one.</summary>
    public Words? Refused => Variants.All(v => v.Refused is not null) ? Variants[0].Refused : null;

    /// <summary>Off Windows, the Windows desktop UI its app is made with that runs only there (WPF, WinUI), though it restores
    /// here; null on Windows and for any other template, a Windows Forms one's too (<see cref="FormsTemplates"/>).</summary>
    public string? WindowsOnly => OperatingSystem.IsWindows() ? null
        : Classifications.Contains("WPF", StringComparer.OrdinalIgnoreCase) ? "WPF"
        : Classifications.Contains("WinUI", StringComparer.OrdinalIgnoreCase) ? "WinUI"
        : null;

    /// <summary>Whether it makes a Windows Forms app, or a library of its controls.</summary>
    public bool IsForms => FormsTemplates.Is(Classifications);

    /// <summary>Its languages, C# first, as <c>dotnet new list</c> lists them.</summary>
    public IReadOnlyList<string> Languages =>
        [.. Variants.Select(v => v.Language).OfType<string>().Distinct().OrderBy(ProjectTemplates.LanguageOrder).ThenBy(l => l, StringComparer.Ordinal)];

    /// <summary>The frameworks it can target in a language, those of its newest templates first, as <c>dotnet new</c>'s
    /// help lists them.</summary>
    public IReadOnlyList<string> Frameworks(string? language) =>
        [.. Variants.Where(v => v.Language == language).SelectMany(v => v.Frameworks).Distinct()];

    /// <summary>The template <c>dotnet new</c> makes for a language and framework: the newest of the language that targets
    /// it.</summary>
    public TemplateVariant Variant(string? language, string? framework) =>
        Variants.FirstOrDefault(v => v.Language == language && (framework is null || v.Frameworks.Count == 0 || v.Frameworks.Contains(framework)))
        ?? Variants.FirstOrDefault(v => v.Language == language) ?? Variants[0];
}

/// <summary>One template of a group: its language, the frameworks it targets (with the option that sets them) and the
/// options an IDE shows for it.</summary>
public sealed record TemplateVariant(string Identity, string? Language, int Precedence, Words Description, string? FrameworkOption,
    IReadOnlyList<string> Frameworks, string? DefaultFramework, IReadOnlyList<TemplateOption> Options)
{
    /// <summary>The option that keeps dotnet new from restoring what it made (skipRestore's), when the template restores.</summary>
    public string? SkipRestoreOption { get; init; }

    /// <summary>Whether dotnet new restores what it made, by the template's restore post action, unless told not to
    /// (<see cref="SkipRestoreOption"/>), which runs the MSBuild files of the folders above it.</summary>
    public bool Restores { get; init; }

    /// <summary>The output type of the projects it makes, where their files say it alike (Exe, Library); null where an SDK
    /// of their own or a choice decides it, or it makes no project read here.</summary>
    public string? OutputType { get; init; }

    /// <summary>Its constraints, which dotnet new reads before it makes it (<see cref="TemplateConstraints"/>).</summary>
    public IReadOnlyList<TemplateConstraint> Constraints { get; init; } = [];

    /// <summary>Why dotnet new refuses it on this machine (<see cref="TemplateConstraints.OfMachine"/>), which New Item and
    /// New Project list greyed saying so; null where it makes it here.</summary>
    public Words? Refused { get; init; }
}

public enum TemplateOptionKind
{
    Bool,
    Choice,
    Text,
    Integer,
    Float,
}

/// <summary>One of a template's options, as an IDE shows it: its label, what it is for (the template's own words, or
/// Passenger's for a template of its own), kind, default and choices, the command line's name for it, whether the checkbox
/// means its opposite (ide.host.json's <c>invertBoolean</c>), and when it is enabled.</summary>
public sealed record TemplateOption(string Name, string Option, string Label, Words? Description, TemplateOptionKind Kind, string Default,
    IReadOnlyList<TemplateChoice> Choices, bool Inverted, bool Required, string? EnabledWhen)
{
    /// <summary>Whether the template's ide.host.json shows it (HTTPS too), as against one of the rest of its parameters,
    /// which shows its description under it.</summary>
    public bool Picked { get; init; }

    /// <summary>Whether it waits under More options: one of the rest where the template picked others, and not needed.</summary>
    public bool More { get; init; }

    /// <summary>Whether it is named by its switch, the template giving it no name of its own.</summary>
    public bool NamedBySwitch => Label == $"--{Option}";

    /// <summary>Where the template reads the option only from an IDE's host and the command line sets the same through
    /// another (Blazor's Include sample pages, the command line's --empty): that one's name and whether it is the opposite;
    /// null where the command line takes the option itself.</summary>
    public (string Option, bool Opposite)? Through { get; init; }

    /// <summary>Whether Passenger asks it of a template of dotnet new's and does what it says itself, dotnet new told nothing.</summary>
    public bool Passengers { get; init; }

    /// <summary>Its label in the language in force, for an option of Passenger's own templates; null for a template's
    /// own, named in every language as its template names it (<see cref="Label"/>).</summary>
    public Words? Worded { get; init; }

    /// <summary>Its label as shown: worded where Passenger's own template words it, else as its template names it.</summary>
    public Words Shown => Worded ?? Words.Verbatim(Label);
}

public sealed record TemplateChoice(string Value, string Label, string? Description)
{
    /// <summary>Its label in the language in force, for a choice Passenger's own template makes; null for one named in
    /// every language as its template or the program it comes from names it (<see cref="Label"/>).</summary>
    public Words? Worded { get; init; }

    /// <summary>Its label as shown: worded where Passenger's own template words it, else as named.</summary>
    public Words Shown => Worded ?? Words.Verbatim(Label);
}

/// <summary>Reads the templates from what <c>dotnet new</c> itself keeps: <c>dotnet new list</c> brings its cache of the
/// installed templates up to date, and the cache (templatecache.json, per SDK under DOTNET_CLI_HOME or the home folder)
/// has each template's parameters. The options shown are every parameter the command line takes, those a template's
/// ide.host.json makes visible first, with its labels. Read once per SDK, ahead of the dialog and again on a change
/// (ProjectTemplates.Ahead.cs), with the kinds of <see cref="TemplatePacks"/> not installed, in families.</summary>
public static partial class ProjectTemplates
{
    private static readonly ConcurrentDictionary<(string Sdk, string? Hive, string Language), Lazy<Task<TemplateCatalog>>> Read = new();

    /// <summary>A member's name read in any letter case, as ide.host.json files write them both ways.</summary>
    private const bool AnyCase = true;

    /// <summary>The template engine's post action that restores what a template made.</summary>
    private static readonly Guid RestorePostAction = new("210D431B-A78B-4D2F-B762-4ED3E3EA9025");

    /// <summary>What the dialog asks or sets for itself: the name, the framework, the language, the restore, the host.</summary>
    private static readonly HashSet<string> NotShown = new(StringComparer.OrdinalIgnoreCase)
    {
        "name", "type", "language", "Framework", "skipRestore", "HostIdentifier",
    };

    private static volatile string? customHive;

    /// <summary>Where dotnet new keeps the IDE's templates when not in its own home (its <c>--debug:custom-hive</c>); null
    /// for dotnet new's own. Changed once the templates are watched, the watch follows it.</summary>
    public static string? Hive
    {
        get => customHive;
        set
        {
            customHive = value;
            if (Volatile.Read(ref watching) == 1)
            {
                WatchPackages();
            }
        }
    }

    /// <summary>Whether dotnet new lists the templates the .NET SDK and its workloads carry: false only for a test, with a
    /// <see cref="Hive"/> of its own, standing in for a .NET that lacks a workload's (its <c>--debug:disable-sdk-templates</c>).</summary>
    public static bool SdkTemplates { get; set; } = true;

    /// <summary>The .NET command line's arguments for <c>dotnet new</c> with these, in the IDE's hive.</summary>
    public static IReadOnlyList<string> New(IEnumerable<string> arguments) =>
        ["new", .. arguments, .. Hive is { } hive ? ["--debug:custom-hive", hive] : Array.Empty<string>(),
            .. SdkTemplates ? Array.Empty<string>() : ["--debug:disable-sdk-templates"]];

    /// <summary><c>dotnet new</c> with these arguments in a folder, in the IDE's hive.</summary>
    public static System.Diagnostics.ProcessStartInfo NewCommand(IEnumerable<string> arguments, string folder) =>
        ChildProcesses.DotnetCommand(New(arguments), folder);

    /// <summary><c>dotnet restore</c> of a project a template made, run in a folder, with EnableWindowsTargeting for one that
    /// targets Windows off it (<paramref name="windowsTargeting"/>), as its builds have it: null once restored, else what
    /// dotnet said why not, or why it was not run (in a folder not trusted, whose MSBuild files it would run).</summary>
    public static async Task<Words?> RestoreAsync(string project, string folder, CancellationToken cancel = default, bool windowsTargeting = false)
    {
        if (!WorkspaceTrust.Trusts(project))
        {
            return Refusals.Untrusted;
        }
        IReadOnlyList<string> arguments = windowsTargeting ? ["restore", project, PropertySwitch.Of(MSBuildNames.EnableWindowsTargeting, "true")] : ["restore", project];
        Task<ChildResult> restore = ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(arguments, folder), limit: TimeSpan.FromMinutes(10), cancel: cancel);
        BackgroundWork.Track(restore);
        ChildResult restored = await restore;
        return restored.Succeeded ? null : restored.Worded;
    }

    /// <summary>Lets go of the templates read, once a package is installed, so the next read lists its templates.</summary>
    public static void Forget() => Read.Clear();

    /// <summary>The templates of the SDK a folder builds with (its global.json's), read the first time they are asked for
    /// and kept until what they come from changes; a read that fails is tried again next time. Runs <c>dotnet</c>, so
    /// never on the window's thread.</summary>
    public static async Task<TemplateCatalog> LoadAsync(string folder)
    {
        string sdk = await SdkAsync(folder);
        Remember(folder);
        // Read in the language in force, whose translations a template carries (its templatestrings files).
        UiLanguage language = UiLanguage.InForce;
        (string, string?, string) key = (sdk, Hive, language.Tag);
        Lazy<Task<TemplateCatalog>> once = Read.GetOrAdd(key, _ => new Lazy<Task<TemplateCatalog>>(() => ReadAsync(folder, sdk, key.Item2, language)));
        try
        {
            TemplateCatalog catalog = await once.Value;
            Newest[key] = catalog;
            Watch(await InstallOfAsync(folder));
            return catalog;
        }
        catch
        {
            Read.TryRemove(KeyValuePair.Create(key, once));
            throw;
        }
    }

    /// <summary>The SDK a folder's dotnet runs (<see cref="Dotnet.SdkAsync"/>), kept as the one it said last.</summary>
    private static async Task<string> SdkAsync(string folder)
    {
        string sdk = await Dotnet.SdkAsync(folder);
        Sdks[folder] = sdk;
        lastSdk = sdk;
        return sdk;
    }

    internal static int LanguageOrder(string language) => language switch { "C#" => 0, "F#" => 1, "VB" => 2, _ => 3 };

    /// <summary>dotnet new list, which brings dotnet new's cache up to date, then the cache.</summary>
    private static async Task<TemplateCatalog> ReadAsync(string folder, string sdk, string? custom, UiLanguage language)
    {
        ChildResult listed = await ChildProcesses.RunAsync(NewCommand(["list", "--type", "project"], folder), limit: TimeSpan.FromMinutes(3));
        if (!listed.Succeeded)
        {
            throw new RefusedException(TemplateWords.ListFailed(listed.Worded));
        }
        string root = TemplateRoot(custom)
            ?? throw new RefusedException(TemplateWords.NoTemplateHome);
        string cache = CacheFile(root, sdk) ?? throw new RefusedException(TemplateWords.NoTemplateCache(Path.Combine(root, "dotnetcli", sdk, "templatecache.json")));
        return await ParseAsync(cache, sdk, folder, language);
    }

    /// <summary>The cache dotnet new keeps of an SDK's templates, when it keeps one.</summary>
    private static string? CacheFile(string root, string sdk) =>
        new[] { Path.Combine(root, "dotnetcli", sdk, "templatecache.json"), Path.Combine(root, "dotnetcli", "v" + sdk, "templatecache.json") }.FirstOrDefault(File.Exists);

    /// <summary>The folder dotnet new keeps what it installs and caches in: .templateengine in its home, or the custom
    /// hive, which is what it keeps there; null when there is no home.</summary>
    private static string? TemplateRoot(string? custom) =>
        custom ?? (Dotnet.CliHome() is { } home ? Path.Combine(home, ".templateengine") : null);

    /// <summary>The templates in dotnet new's cache, each one's options from its parameters with its ide.host.json's over
    /// them, the project templates with the known packages' kinds it has not got (as the .NET a folder's projects take builds
    /// them), in families, and the item templates; each template's words in <paramref name="language"/> where it carries them.</summary>
    private static async Task<TemplateCatalog> ParseAsync(string cache, string sdk, string folder, UiLanguage language)
    {
        using JsonDocument document = await ReadSharedAsync(cache);
        List<JsonElement> all = JsonMembers.Value(document.RootElement, "TemplateInfo") is { ValueKind: JsonValueKind.Array } listed
            ? [.. listed.EnumerateArray()]
            : throw new RefusedException(TemplateWords.CacheListsNone(cache));
        using HostFiles ide = new(language);
        bool workloads = all.Any(t => TemplateConstraints.Of(t).Any(c => c.Type == TemplateConstraints.Workload));
        TemplateMachine machine = new(sdk, workloads ? await TemplateConstraints.WorkloadsAsync(folder, sdk) : null);
        List<ProjectTemplate> templates = Groups(all.Where(t => Tag(t, "type") is "project" or "solution" && TemplateConstraints.MadeOnThisSystem(TemplateConstraints.Of(t))), ide, machine, project: true);
        List<ProjectTemplate> items = Groups(all.Where(t => Tag(t, "type") == "item"), ide, machine, project: false);
        (IReadOnlyList<string> formats, string format) = SolutionFormats(all);
        IEnumerable<ProjectTemplate> offered = TemplatePacks.Offered(templates, await Mobile.AndroidHosts.UnbuiltAsync(folder));
        return new TemplateCatalog(sdk, TemplateFamilies.Of([.. templates, .. offered]), formats, format, items);
    }

    /// <summary>Templates as groups, each of its templates a variant, newest first, with its constraints and why the machine
    /// refuses it (a project template's as <see cref="TemplateConstraints.OfMachine"/> reads one).</summary>
    private static List<ProjectTemplate> Groups(IEnumerable<JsonElement> all, HostFiles ide, TemplateMachine machine, bool project)
    {
        List<ProjectTemplate> templates = [];
        foreach (IGrouping<string, JsonElement> group in all.GroupBy(t => JsonMembers.Scalar(t, "GroupIdentity", AnyCase) ?? JsonMembers.Scalar(t, "Identity", AnyCase)!))
        {
            List<TemplateVariant> variants = [];
            foreach (JsonElement template in group.OrderByDescending(t => Int(t, "Precedence")).ThenBy(t => LanguageOrder(Tag(t, "language") ?? string.Empty)))
            {
                if (Variant(template, ide) is { } variant)
                {
                    IReadOnlyList<TemplateConstraint> constraints = TemplateConstraints.Of(template);
                    variants.Add(variant with { Constraints = constraints, Refused = TemplateConstraints.OfMachine(constraints, machine, project) });
                }
            }
            if (variants.Count == 0)
            {
                continue;
            }
            JsonElement newest = group.Where(t => variants.Any(v => v.Identity == JsonMembers.Scalar(t, "Identity", AnyCase)))
                .OrderByDescending(t => Int(t, "Precedence")).ThenBy(t => LanguageOrder(Tag(t, "language") ?? string.Empty)).First();
            string name = JsonMembers.Scalar(newest, "Name", AnyCase) ?? JsonMembers.Scalar(newest, "Identity", AnyCase)!;
            IReadOnlyList<string> classifications = [.. JsonMembers.Texts(newest, "Classifications", AnyCase)];
            if (project && FormsTemplates.Is(classifications))
            {
                variants = [.. variants.Select(FormsTemplates.Asking)];
            }
            templates.Add(new ProjectTemplate(name, [.. JsonMembers.Texts(newest, "ShortNameList", AnyCase)], JsonMembers.Scalar(newest, "Author", AnyCase) ?? string.Empty,
                classifications, DefaultName(newest, name), variants)
            {
                Shown = Given(ide.Strings(newest).GetValueOrDefault("name")) ?? name,
                IsSolution = Tag(newest, "type") == "solution",
                TakesName = JsonMembers.Items(newest, "Parameters", AnyCase).Any(p => JsonMembers.Scalar(p, "Name", AnyCase) == "name" && JsonMembers.Scalar(p, "DefaultValue", AnyCase) is not null),
            });
        }
        return templates;
    }

    /// <summary>The cache, read as another dotnet new may be writing it: a read that does not parse is tried again.</summary>
    private static async Task<JsonDocument> ReadSharedAsync(string path)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                return await JsonDocument.ParseAsync(stream, LenientJson.Document);
            }
            catch (Exception error) when (attempt < 3 && error is IOException or JsonException)
            {
                await Task.Delay(200);
            }
        }
    }

    /// <summary>Whether a template made only on <paramref name="systems"/>, as a template's os constraint names them
    /// (Windows, Linux, OSX), is made on this one, so New Project lists it: Passenger's own and those of the packages it
    /// offers (dotnet new's read whole, <see cref="TemplateConstraints"/>); any for none.</summary>
    public static bool MadeOn(IReadOnlyList<string>? systems) =>
        systems is null || systems.Any(s => OperatingSystem.IsOSPlatform(s.Equals("OSX", StringComparison.OrdinalIgnoreCase) ? "macOS" : s));

    /// <summary>One template as a variant of its group: null when every framework it targets is .NET Framework, or
    /// Windows' alone off Windows, which Passenger does not build.</summary>
    private static TemplateVariant? Variant(JsonElement template, HostFiles ide)
    {
        IReadOnlyDictionary<string, string> strings = ide.Strings(template);
        Dictionary<string, JsonElement> parameters = new(StringComparer.Ordinal);
        foreach (JsonElement parameter in JsonMembers.Items(template, "Parameters", AnyCase))
        {
            if (JsonMembers.Scalar(parameter, "Name", AnyCase) is { } name)
            {
                parameters[name] = parameter;
            }
        }
        Dictionary<string, JsonElement> cli = HostSymbols(template);
        string? frameworkOption = null;
        List<string> frameworks = [];
        string? defaultFramework = null;
        if (parameters.TryGetValue("Framework", out JsonElement framework))
        {
            frameworkOption = LongName(cli, "Framework");
            List<string> offered = [.. Choices(framework, strings).Select(c => c.Value)];
            frameworks = [.. offered.Where(Targetable)];
            if (offered.Count > 0 && frameworks.Count == 0)
            {
                return null;
            }
            defaultFramework = JsonMembers.Scalar(framework, "DefaultValue", AnyCase) is { } given && frameworks.Contains(given) ? given : frameworks.FirstOrDefault();
        }
        List<TemplateOption> options = [];
        if (ide.Read(template) is { } host)
        {
            // ide.host.json's visible options come first, in its order, with its labels and inversions.
            foreach (JsonElement symbol in JsonMembers.Items(host, "symbolInfo", AnyCase))
            {
                if (JsonMembers.Scalar(symbol, "id", AnyCase) is { } id && Bool(symbol, "isVisible") && !NotShown.Contains(id) && parameters.TryGetValue(id, out JsonElement parameter)
                    && Option(parameter, cli, symbol, strings, picked: true, inverted: Bool(symbol, "invertBoolean"), label: JsonMembers.Scalar(JsonMembers.Object(symbol, "name", AnyCase), "text", AnyCase)) is { } option)
                {
                    options.Add(option);
                }
            }
            if (JsonMembers.Scalar(host, "disableHttpsSymbol", AnyCase) is { } https && parameters.TryGetValue(https, out JsonElement noHttps) && options.All(o => o.Name != https)
                && Option(noHttps, cli, null, strings, picked: true, inverted: true, label: TemplateWords.ConfigureForHttps.In(ide.Language)) is { } configure)
            {
                // The template describes the switch that turns it off.
                options.Add(configure with { Description = TemplateWords.ConfigureForHttpsNote });
            }
        }
        bool folds = options.Count > 0;
        IReadOnlyList<Alike> alike = options.Count > 0 ? Alikes(ide.Computed(template), parameters) : [];
        foreach ((string name, JsonElement parameter) in parameters)
        {
            bool hidden = cli.TryGetValue(name, out JsonElement symbol) && Bool(symbol, "isHidden");
            if (NotShown.Contains(name) || hidden || options.Any(o => o.Name == name))
            {
                continue;
            }
            // One a computed symbol makes the same switch as an option shown is that option.
            int shown = options.FindIndex(o => alike.Any(a => a.Shown == o.Name && a.Other == name));
            if (shown >= 0)
            {
                Alike same = alike.First(a => a.Shown == options[shown].Name && a.Other == name);
                if (same.ShownByIdeAlone && same.Opposite is { } opposite)
                {
                    options[shown] = options[shown] with { Through = (LongName(cli, name), opposite) };
                }
                continue;
            }
            if (Option(parameter, cli, null, strings, picked: false, inverted: false, label: null) is { } option)
            {
                options.Add(option with { More = folds && !option.Required });
            }
        }
        return new TemplateVariant(JsonMembers.Scalar(template, "Identity", AnyCase)!, Tag(template, "language") is { Length: > 0 } language ? language : null, Int(template, "Precedence"),
            Words.Verbatim(Given(strings.GetValueOrDefault("description")) ?? JsonMembers.Scalar(template, "Description", AnyCase) ?? string.Empty),
            frameworkOption, frameworks, defaultFramework, options)
        {
            SkipRestoreOption = parameters.ContainsKey("skipRestore") ? LongName(cli, "skipRestore") : null,
            Restores = JsonMembers.Texts(template, "PostActions", AnyCase).Any(a => Guid.TryParse(a, out Guid action) && action == RestorePostAction),
            OutputType = Tag(template, "type") == "project" ? ide.OutputType(template) : null,
        };
    }

    /// <summary>Two parameters a computed symbol makes one switch, each alone in a term of its "or" (webapi's UsingControllers:
    /// UseControllers || !UseMinimalAPIs): whether the first's term holds only for an IDE's host (it asks HostIdentifier !=),
    /// and whether one's value is the other's opposite, unknown where a term compares rather than tests one.</summary>
    private sealed record Alike(string Shown, string Other, bool ShownByIdeAlone, bool? Opposite);

    /// <summary>Every pair of parameters the computed symbols make one switch, each pair both ways.</summary>
    private static List<Alike> Alikes(IReadOnlyList<string> computed, Dictionary<string, JsonElement> parameters)
    {
        List<Alike> alike = [];
        foreach (string value in computed)
        {
            List<(string Name, bool IdeAlone, bool? Negated)> terms = [];
            foreach (List<string> term in Terms(value))
            {
                List<int> named = [.. Enumerable.Range(0, term.Count).Where(i => term[i] != "HostIdentifier" && parameters.ContainsKey(term[i]))];
                if (named.Select(i => term[i]).Distinct(StringComparer.Ordinal).Count() != 1)
                {
                    continue;
                }
                int at = named[0];
                bool compared = named.Count > 1 || term.ElementAtOrDefault(at + 1) is "==" or "!=" || term.ElementAtOrDefault(at - 1) is "==" or "!=";
                int negations = 0;
                for (int before = at - 1; before >= 0 && term[before] is "!" or "("; before--)
                {
                    negations += term[before] == "!" ? 1 : 0;
                }
                bool ideAlone = Enumerable.Range(0, term.Count - 1).Any(i => term[i] == "HostIdentifier" && term[i + 1] == "!=");
                terms.Add((term[at], ideAlone, compared ? null : negations % 2 == 1));
            }
            foreach ((string name, bool ideAlone, bool? negated) in terms)
            {
                foreach ((string other, _, bool? otherNegated) in terms.Where(t => t.Name != name))
                {
                    alike.Add(new Alike(name, other, ideAlone, negated is { } one && otherNegated is { } two ? one != two : null));
                }
            }
        }
        return alike;
    }

    /// <summary>The terms of an expression's top "or", each as its tokens, the brackets around the whole taken off.</summary>
    private static List<List<string>> Terms(string expression)
    {
        List<string> tokens = TemplateConditions.Tokens(expression);
        while (tokens.Count >= 2 && tokens[0] == "(" && Closing(tokens, 0) == tokens.Count - 1)
        {
            tokens = tokens[1..^1];
        }
        List<List<string>> terms = [[]];
        int depth = 0;
        foreach (string token in tokens)
        {
            depth += token == "(" ? 1 : token == ")" ? -1 : 0;
            if (token == "||" && depth == 0)
            {
                terms.Add([]);
            }
            else
            {
                terms[^1].Add(token);
            }
        }
        return terms;

        static int Closing(List<string> tokens, int open)
        {
            int depth = 0;
            for (int i = open; i < tokens.Count; i++)
            {
                depth += tokens[i] == "(" ? 1 : tokens[i] == ")" ? -1 : 0;
                if (depth == 0)
                {
                    return i;
                }
            }
            return -1;
        }
    }

    /// <summary>A framework Passenger builds for here: no .NET Framework (net48), and Windows' own only on Windows.</summary>
    private static bool Targetable(string framework) =>
        !Regex.IsMatch(framework, @"^net\d+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
        && (OperatingSystem.IsWindows() || !framework.EndsWith("-windows", StringComparison.OrdinalIgnoreCase));

    /// <summary>A parameter as an option: its name and description the template's own in the language read (<paramref
    /// name="strings"/>) where it carries them, else as its ide.host.json, then its template.json, writes them; an inverted
    /// one's as its ide.host.json writes them, which say the opposite of its parameter's.</summary>
    private static TemplateOption? Option(JsonElement parameter, Dictionary<string, JsonElement> cli, JsonElement? ide, IReadOnlyDictionary<string, string> strings,
        bool picked, bool inverted, string? label)
    {
        string name = JsonMembers.Scalar(parameter, "Name", AnyCase)!;
        if (JsonMembers.Scalar(parameter, "Type", AnyCase) is { } type && type != "parameter")
        {
            return null;
        }
        JsonElement? precedence = JsonMembers.Object(parameter, "Precedence", AnyCase);
        // Implicit (the name, the type and language) and Disabled are never asked of a person.
        int definition = precedence is { } ? Int(precedence, "PrecedenceDefinition") : 2;
        if (definition is 3 or 5)
        {
            return null;
        }
        TemplateOptionKind kind = (JsonMembers.Scalar(parameter, "DataType", AnyCase) ?? "string").ToLowerInvariant() switch
        {
            "bool" or "boolean" => TemplateOptionKind.Bool,
            "choice" => TemplateOptionKind.Choice,
            "int" or "integer" => TemplateOptionKind.Integer,
            "float" => TemplateOptionKind.Float,
            _ => TemplateOptionKind.Text,
        };
        List<TemplateChoice> choices = [.. Choices(parameter, strings)];
        if (kind == TemplateOptionKind.Choice && choices.Count == 0)
        {
            return null;
        }
        string? translated(string key) => inverted ? null : Given(strings.GetValueOrDefault($"symbols/{name}/{key}"));
        string? described = translated("description") ?? Given(ide is { } symbol ? JsonMembers.Scalar(JsonMembers.Object(symbol, "description", AnyCase), "text", AnyCase) : null)
            ?? Given(JsonMembers.Scalar(parameter, "Description", AnyCase));
        string? named = translated("displayName") ?? Given(label) ?? Given(JsonMembers.Scalar(parameter, "DisplayName", AnyCase));
        string option = LongName(cli, name);
        // With no name of its own, one the template picked is labelled by its description, then not told again as its tip.
        bool byDescription = named is null && picked && described is not null;
        string shown = named is not null ? TemplateStrings.Plain(named) : byDescription ? TemplateStrings.Plain(described!.TrimEnd().TrimEnd('.')) : $"--{option}";
        string fallback = kind switch { TemplateOptionKind.Bool => "false", TemplateOptionKind.Choice => choices[0].Value, _ => string.Empty };
        return new TemplateOption(name, option, shown, byDescription || described is null ? null : TemplateStrings.Plain(described), kind,
            JsonMembers.Scalar(parameter, "DefaultValue", AnyCase) ?? fallback, choices, inverted && kind == TemplateOptionKind.Bool,
            Bool(precedence, "IsRequired"), JsonMembers.Scalar(precedence, "IsEnabledCondition", AnyCase))
        {
            Picked = picked,
        };
    }

    /// <summary>A choice parameter's choices, each named and described in the language read where the template carries it.</summary>
    private static IEnumerable<TemplateChoice> Choices(JsonElement parameter, IReadOnlyDictionary<string, string> strings)
    {
        string at = $"symbols/{JsonMembers.Scalar(parameter, "Name", AnyCase)}/choices/";
        foreach (JsonProperty choice in JsonMembers.Properties(parameter, "Choices"))
        {
            string? display = Given(strings.GetValueOrDefault($"{at}{choice.Name}/displayName")) ?? Given(JsonMembers.Scalar(choice.Value, "DisplayName", AnyCase));
            yield return new TemplateChoice(choice.Name, display ?? choice.Name,
                Given(strings.GetValueOrDefault($"{at}{choice.Name}/description")) ?? JsonMembers.Scalar(choice.Value, "Description", AnyCase));
        }
    }

    /// <summary>A template's text where it says something: dotnet new's cache keeps a name or description left out as "".</summary>
    private static string? Given(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    /// <summary>The command line's name for an option: its dotnetcli.host.json long name, else its own.</summary>
    private static string LongName(Dictionary<string, JsonElement> cli, string name) =>
        cli.TryGetValue(name, out JsonElement symbol) && JsonMembers.Scalar(symbol, "longName", AnyCase) is { Length: > 0 } longName ? longName : name;

    private static Dictionary<string, JsonElement> HostSymbols(JsonElement template)
    {
        Dictionary<string, JsonElement> symbols = new(StringComparer.Ordinal);
        if (JsonMembers.Scalar(template, "HostData", AnyCase) is { Length: > 0 } data)
        {
            using JsonDocument host = JsonDocument.Parse(data, LenientJson.Document);
            if (JsonMembers.Object(host.RootElement, "symbolInfo", AnyCase) is { } info)
            {
                foreach (JsonProperty symbol in info.EnumerateObject())
                {
                    symbols[symbol.Name] = symbol.Value.Clone();
                }
            }
        }
        return symbols;
    }

    /// <summary>The name a new project of it gets, before a number makes it unique: the template's default name, else its
    /// name without spaces or punctuation.</summary>
    private static string DefaultName(JsonElement template, string name)
    {
        string given = JsonMembers.Scalar(template, "DefaultName", AnyCase) ?? string.Empty;
        given = Regex.Replace(given, @"\d+$", string.Empty);
        return given.Length > 0 ? given : new string([.. name.Where(char.IsLetterOrDigit)]);
    }

    /// <summary>The formats dotnet new sln makes, and the one it makes by default: a .sln alone where it has no choice.</summary>
    private static (IReadOnlyList<string> Formats, string Default) SolutionFormats(List<JsonElement> all)
    {
        JsonElement? solution = all.Where(t => JsonMembers.Texts(t, "ShortNameList", AnyCase).Contains("sln")).OrderByDescending(t => Int(t, "Precedence")).Cast<JsonElement?>().FirstOrDefault();
        JsonElement? format = JsonMembers.Items(solution, "Parameters").Where(p => JsonMembers.Scalar(p, "Name", AnyCase) == "Format").Cast<JsonElement?>().FirstOrDefault();
        if (format is not { } choice)
        {
            return (["sln"], "sln");
        }
        List<string> formats = [.. Choices(choice, TemplateStrings.None).Select(c => c.Value)];
        string preferred = JsonMembers.Scalar(choice, "DefaultValue", AnyCase) is { } given && formats.Contains(given) ? given : formats.FirstOrDefault() ?? "sln";
        return (formats.Count == 0 ? ["sln"] : [.. formats.OrderBy(f => f == preferred ? 0 : 1)], preferred);
    }

    private static string? Tag(JsonElement template, string tag) =>
        JsonMembers.Scalar(JsonMembers.Object(template, "TagsCollection"), tag, AnyCase);

    /// <summary>A flag as dotnet new's files write it, <c>true</c> or <c>"true"</c>; false when it is neither.</summary>
    private static bool Bool(JsonElement? element, string name) =>
        JsonMembers.Bool(element, name, AnyCase) ?? (bool.TryParse(JsonMembers.Text(element, name, AnyCase), out bool value) && value);

    /// <summary>A whole number as dotnet new's files write it, a number or its text; 0 when it is neither.</summary>
    private static int Int(JsonElement? element, string name) => int.TryParse(JsonMembers.Scalar(element, name, AnyCase), out int value) ? value : 0;

    /// <summary>A template's own files in its package (or folder): its ide.host.json, the computed symbols of its
    /// template.json and the output type of the projects it makes, each package opened once and each template.json read once.</summary>
    private sealed class HostFiles(UiLanguage language) : IDisposable
    {
        private readonly Dictionary<string, ZipEntries?> packages = new(StringComparer.Ordinal);
        private readonly Dictionary<string, JsonElement?> parsed = new(StringComparer.Ordinal);
        private readonly List<JsonDocument> read = [];

        public JsonElement? Read(JsonElement template) => Parsed(template, "ide.host.json");

        /// <summary>The language the templates' words are read in.</summary>
        public UiLanguage Language => language;

        /// <summary>The template's words in the language read, by the keys of its localize/templatestrings.CULTURE.json ("name",
        /// "symbols/Framework/displayName"): of the nearest culture it carries (<see cref="TemplateStrings.Nearest"/>); none for English or
        /// where it carries none.</summary>
        public IReadOnlyDictionary<string, string> Strings(JsonElement template)
        {
            if (language.Reached is null || TemplateStrings.Nearest(Localized(template), language) is not { } culture
                || Parsed(template, $"localize/templatestrings.{culture}.json") is not { ValueKind: JsonValueKind.Object } strings)
            {
                return TemplateStrings.None;
            }
            Dictionary<string, string> said = new(StringComparer.Ordinal);
            foreach (JsonProperty each in strings.EnumerateObject())
            {
                if (each.Value.ValueKind == JsonValueKind.String && each.Value.GetString() is { } text)
                {
                    said[each.Name] = text;
                }
            }
            return said;
        }

        /// <summary>The cultures a template carries its words in, by its localize folder's templatestrings files.</summary>
        private List<string> Localized(JsonElement template)
        {
            if (JsonMembers.Scalar(template, "MountPointUri", AnyCase) is not { } mount || JsonMembers.Scalar(template, "ConfigPlace", AnyCase) is not { } place)
            {
                return [];
            }
            if (mount.StartsWith("file:", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(mount, UriKind.Absolute, out Uri? uri))
            {
                mount = uri.LocalPath;
            }
            string folder = $"{Folder(place.TrimStart('/'))}localize/";
            const string Prefix = "templatestrings.";
            const string Json = ".json";
            try
            {
                IEnumerable<string> names = Directory.Exists(mount)
                    ? Directory.Exists(Path.Combine(mount, folder)) ? Directory.EnumerateFiles(Path.Combine(mount, folder), Prefix + "*" + Json).Select(f => Path.GetFileName(f)) : []
                    : Package(mount)?.Entries.Where(e => e.Path.StartsWith(folder, StringComparison.Ordinal) && !e.Path[folder.Length..].Contains('/')).Select(e => e.Name) ?? [];
                // A culture's file names it between the two (templatestrings.json, a culture's of none, is passed over).
                return [.. names.Where(n => n.Length > Prefix.Length + Json.Length && n.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) && n.EndsWith(Json, StringComparison.OrdinalIgnoreCase))
                    .Select(n => n[Prefix.Length..^Json.Length])];
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                return [];
            }
        }

        /// <summary>The values of its template.json's computed symbols; none where it cannot be read.</summary>
        public IReadOnlyList<string> Computed(JsonElement template) =>
            Parsed(template, null) is { } config && JsonMembers.Object(config, "symbols", AnyCase) is { ValueKind: JsonValueKind.Object } symbols
                ? [.. symbols.EnumerateObject().Where(s => JsonMembers.Scalar(s.Value, "type", AnyCase) == "computed")
                    .Select(s => JsonMembers.Scalar(s.Value, "value", AnyCase)).OfType<string>()]
                : [];

        /// <summary>The output type of the projects among its template.json's primary outputs, where their files say one
        /// alike (<see cref="TemplateProjects.OutputType"/>); null where it names none, or one leaves it to its SDK or cannot be read.</summary>
        public string? OutputType(JsonElement template)
        {
            List<string?> types = [];
            // The folders its files are taken from, itself where it names none.
            string[] sources = [.. JsonMembers.Items(Parsed(template, null), "sources", AnyCase).Select(s => JsonMembers.Scalar(s, "source", AnyCase)).OfType<string>().Select(Inside).Where(s => !s.Contains("..")).Append(string.Empty).Distinct()];
            foreach (JsonElement output in JsonMembers.Items(Parsed(template, null), "primaryOutputs", AnyCase))
            {
                if (JsonMembers.Scalar(output, "path", AnyCase) is not { } path || !TemplateProjects.IsProject(path))
                {
                    continue;
                }
                string inside = Inside(path);
                // A primary output is named from the folder holding .template.config, where its files are.
                types.Add(inside.Split('/').Contains("..") ? null
                    : sources.Select(source => Text(template, config => $"{Folder(Folder(config))}{(source.Length == 0 ? string.Empty : source.TrimEnd('/') + "/")}{inside}")).FirstOrDefault(text => text is not null) is { } project
                        ? TemplateProjects.OutputType(project) : null);
            }
            return types is [{ } first, ..] && types.All(t => string.Equals(t, first, StringComparison.OrdinalIgnoreCase)) ? first : null;

            static string Inside(string path)
            {
                string inside = path.Replace('\\', '/');
                while (inside.StartsWith("./", StringComparison.Ordinal))
                {
                    inside = inside[2..];
                }
                return inside;
            }
        }

        /// <summary>A path's folder with its slash, or nothing for a path in none.</summary>
        private static string Folder(string path) => path[..(path.TrimEnd('/').LastIndexOf('/') + 1)];

        /// <summary>A file beside the template's template.json (the template.json itself given null), parsed; null where
        /// it is not there or cannot be read.</summary>
        private JsonElement? Parsed(JsonElement template, string? beside)
        {
            string key = $"{JsonMembers.Scalar(template, "MountPointUri", AnyCase)}\n{JsonMembers.Scalar(template, "ConfigPlace", AnyCase)}\n{beside}";
            if (parsed.TryGetValue(key, out JsonElement? known))
            {
                return known;
            }
            JsonElement? found = null;
            if (Text(template, config => beside is null ? config : $"{Folder(config)}{beside}") is { } text)
            {
                try
                {
                    JsonDocument document = JsonDocument.Parse(text, LenientJson.Document);
                    read.Add(document);
                    found = document.RootElement;
                }
                catch (JsonException)
                {
                    found = null;
                }
            }
            parsed[key] = found;
            return found;
        }

        /// <summary>One of the template's files, by its path in the package (or folder) from that of its template.json; null
        /// where it is not there or cannot be read.</summary>
        private string? Text(JsonElement template, Func<string, string> entryOf)
        {
            if (JsonMembers.Scalar(template, "MountPointUri", AnyCase) is not { } mount || JsonMembers.Scalar(template, "ConfigPlace", AnyCase) is not { } place)
            {
                return null;
            }
            if (mount.StartsWith("file:", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(mount, UriKind.Absolute, out Uri? uri))
            {
                mount = uri.LocalPath;
            }
            string entry = entryOf(place.TrimStart('/'));
            try
            {
                if (Directory.Exists(mount))
                {
                    string file = Path.Combine(mount, entry);
                    return File.Exists(file) ? File.ReadAllText(file) : null;
                }
                if (Package(mount)?.Entry(entry) is { } zipped)
                {
                    return zipped.Text(ZipEntries.MostManifest);
                }
                return null;
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                return null;
            }
        }

        private ZipEntries? Package(string path)
        {
            if (!packages.TryGetValue(path, out ZipEntries? archive))
            {
                archive = File.Exists(path) ? ZipEntries.Open(path) : null;
                packages[path] = archive;
            }
            return archive;
        }

        public void Dispose()
        {
            foreach (ZipEntries? archive in packages.Values)
            {
                archive?.Dispose();
            }
            foreach (JsonDocument document in read)
            {
                document.Dispose();
            }
        }
    }
}
