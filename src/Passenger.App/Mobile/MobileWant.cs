using Passenger.Core;

namespace Passenger.App.Mobile;

/// <summary>What the folder's mobile projects need that this machine lacks, from what their workloads answered
/// (<see cref="ProjectNeeds"/>): the .NET workloads to install, the Android SDK, its packages and the JDK to install
/// through the Android workload's installer, the Xcode the Apple workloads want and the simulator runtimes it lacks, the
/// projects on a .NET whose mobile apps run on Mono, the edits a project's heads need (<see cref="HeadEdits"/>, which name
/// its move from Mono), those whose Apple apps build only on a Mac, and those whose Android apps this machine builds
/// none of (<see cref="AndroidHosts"/>). Said once, in the banner over the window.</summary>
public sealed record MobileWant
{
    /// <summary>Where Xcode installs simulator runtimes, as a message sends a person there: Xcode | Settings | Components.</summary>
    [VerbatimWords("Xcode's own menu and pane, which Xcode names in English in every language")]
    private static Words XcodeComponents => PlacePath.Of(Words.Verbatim("Xcode"), Words.Verbatim("Settings"), Words.Verbatim("Components"));

    public static MobileWant Nothing { get; } = new();

    /// <summary>The projects needing what is lacking, by name, in the folder's order.</summary>
    public IReadOnlyList<string> Projects { get; init; } = [];

    /// <summary>The workload ids to install, each once; off a Mac, for a project that builds only on one, only its platforms' own.</summary>
    public IReadOnlyList<string> Workloads { get; init; } = [];

    /// <summary>The Android SDK's folder, the one found or the one it would be installed into; null where no project's
    /// Android app was asked of.</summary>
    public string? AndroidSdk { get; init; }

    /// <summary>Whether there is no Android SDK at <see cref="AndroidSdk"/>.</summary>
    public bool NoAndroidSdk { get; init; }

    /// <summary>The SDK packages a build needs that the SDK lacks, as sdkmanager names them.</summary>
    public IReadOnlyList<string> AndroidPackages { get; init; } = [];

    /// <summary>The Java version the workload wants, where it found no JDK; null where it found one.</summary>
    public string? Java { get; init; }

    /// <summary>Whether the workload named no version of the JDK it found none of, so <see cref="Java"/> is the least one
    /// it takes, a later one as good.</summary>
    public bool JavaOrLater { get; init; }

    /// <summary>The folder JAVA_HOME names, where the workload wants a JDK though JAVA_HOME names one: no JDK it can use,
    /// which its installer would install over.</summary>
    public string? JavaHome { get; init; }

    /// <summary>Why the Apple workload cannot build with the Xcode it found, in its words; null where it can.</summary>
    public string? Xcode { get; init; }

    /// <summary>An Xcode in Applications that none chose, where the workload found none.</summary>
    public string? UnchosenXcode { get; init; }

    /// <summary>The folder DEVELOPER_DIR names, where the Apple workloads found no Xcode: they take it over the system's
    /// choice, so no Xcode chosen is used while it is set.</summary>
    public string? DeveloperDir { get; init; }

    /// <summary>The simulator runtimes the Apple apps need that Xcode has none of ("iOS 27.0"), each once.</summary>
    public IReadOnlyList<string> Simulators { get; init; } = [];

    /// <summary>The projects on .NET 10 or earlier, each with its first such framework, but those whose heads' edits name it.</summary>
    public IReadOnlyList<(string Project, string Framework)> OnMono { get; init; } = [];

    /// <summary>The projects whose heads need edits to build here, in the folder's order.</summary>
    public IReadOnlyList<HeadEdits> Heads { get; init; } = [];

    /// <summary>The projects needing their heads' edits alone, which the sentence of what is lacking leaves out.</summary>
    public IReadOnlyList<string> EditsAlone { get; init; } = [];

    /// <summary>The projects whose Mac Catalyst head's Debug build trims .NET's own assemblies, unsaid here: what a run of one
    /// says and the project's fix offer to keep them whole.</summary>
    public IReadOnlyList<HeadEdits> Trimmed { get; init; } = [];

    /// <summary>The projects whose every app is an Apple platform's, off a Mac.</summary>
    public IReadOnlyList<string> AppleOffMac { get; init; } = [];

    /// <summary>The projects with Apple apps beside others, off a Mac, each with those apps' platforms as a person names
    /// them ("iOS", "Mac Catalyst"): only a Mac makes those apps, with Xcode.</summary>
    public IReadOnlyList<(string Project, IReadOnlyList<string> Platforms)> AppleAppsOffMac { get; init; } = [];

    /// <summary>The projects with an Android app, where this machine builds none (<see cref="AndroidHost"/>).</summary>
    public IReadOnlyList<string> AndroidElsewhere { get; init; } = [];

    /// <summary>This machine as a person names it where it builds no Android app ("Linux on Arm64"); null where it does.</summary>
    public Words? AndroidHost { get; init; }

    /// <summary>Whether the Android workload's installer has something to install.</summary>
    public bool AndroidLacks => NoAndroidSdk || AndroidPackages.Count > 0 || Java is not null;

    /// <summary>Whether anything is said.</summary>
    public bool Says => MayChange || AppleOffMac.Count > 0 || AppleAppsOffMac.Count > 0 || AndroidElsewhere.Count > 0;

    /// <summary>Whether what is said may change with what the person installs outside Passenger (a workload, the Android
    /// SDK, a JDK, Xcode, a simulator runtime) or edits of a project's heads: all but what only another machine builds.</summary>
    public bool MayChange => Workloads.Count > 0 || AndroidLacks || Xcode is not null || Simulators.Count > 0 || OnMono.Count > 0 || Heads.Count > 0;

    /// <summary>What the folder's projects need, from their answers: <paramref name="usualSdk"/> is where the Android SDK
    /// is looked for where the workload found none, <paramref name="exists"/> whether a file or folder is there, and
    /// <paramref name="androidHost"/> this machine where it builds no Android app (<see cref="AndroidHosts.UnbuiltAsync"/>),
    /// whose projects' workloads are still offered, as they let them load to be edited, and never the Android SDK or a JDK.</summary>
    public static MobileWant Of(IReadOnlyList<ProjectNeeds> projects, bool onMac, Func<string, string?> environment, string usualSdk, Func<string, bool> exists,
        Words? androidHost = null)
    {
        List<string> needing = [];
        List<string> workloads = [];
        List<(string, string)> mono = [];
        List<string> offMac = [];
        List<(string, IReadOnlyList<string>)> appsOffMac = [];
        List<string> androidElsewhere = [];
        string? sdk = null;
        bool noSdk = false;
        List<string> packages = [];
        string? java = null;
        bool javaOrLater = false;
        string? xcode = null;
        string? unchosen = null;
        string? developerDir = null;
        List<string> simulators = [];
        List<HeadEdits> heads = [];
        List<string> editsAlone = [];
        List<HeadEdits> trimmed = [];
        foreach (ProjectNeeds project in projects)
        {
            bool needs = false;
            IReadOnlyList<string> mobile = MobilePlatforms.FrameworksOf(project.Frameworks);
            // Off a Mac an app only of Apple platforms takes only its platforms' own workloads, which let it load to be edited.
            bool appleOnly = !onMac && mobile.Count > 0 && mobile.All(f => MobilePlatforms.IsApple(MobilePlatforms.Of(f)!));
            IReadOnlyList<WorkloadLacked> lacking = appleOnly
                ? [.. project.Workloads.Where(w => w.Framework is { } framework && mobile.Contains(framework, StringComparer.OrdinalIgnoreCase))]
                : project.Workloads;
            foreach (WorkloadLacked workload in lacking.Where(w => !workloads.Contains(w.Id)))
            {
                workloads.Add(workload.Id);
            }
            needs |= lacking.Count > 0;
            if (project.Heads is { TrimsDebug: true } trims)
            {
                trimmed.Add(trims);
            }
            if (project.Heads is { Needed: true } head)
            {
                heads.Add(head);
            }
            else if (mobile.FirstOrDefault(f => FrameworkNames.Major(f) is < MobilePlatforms.FirstOnCoreClr) is { } old)
            {
                mono.Add((project.Name, old));
                needs = true;
            }
            if (appleOnly)
            {
                offMac.Add(project.Name);
                needs = true;
            }
            else if (!onMac && mobile.Select(f => MobilePlatforms.Of(f)!).Where(MobilePlatforms.IsApple).Distinct().ToList() is { Count: > 0 } appleHeads)
            {
                appsOffMac.Add((project.Name, [.. appleHeads.Select(MobilePlatforms.Named)]));
                needs = true;
            }
            bool androidHere = androidHost is null || !mobile.Any(f => MobilePlatforms.Of(f) == FrameworkNames.Android);
            if (!androidHere)
            {
                androidElsewhere.Add(project.Name);
                needs = true;
            }
            if (androidHere && project.Android is { } android)
            {
                string folder = AndroidFolders.Of(android, environment, usualSdk);
                bool none = android.Sdk is null && !exists(Path.Combine(folder, "platform-tools")) && !exists(Path.Combine(folder, "platforms"));
                IReadOnlyList<string> lacked = none ? [.. android.Packages.Where(p => !p.StartsWith("cmdline-tools", StringComparison.Ordinal))]
                    : AndroidFolders.Lacked(folder, android.Packages, exists);
                string? wanted = android.JavaUnfound && android.Java is null ? android.JavaVersion ?? LeastJava : null;
                sdk ??= folder;
                noSdk |= none;
                packages.AddRange(lacked.Where(p => !packages.Contains(p)));
                javaOrLater |= java is null && wanted is not null && android.JavaVersion is null;
                java ??= wanted;
                needs |= none || lacked.Count > 0 || wanted is not null;
            }
            if (onMac && project.Apple is { } apple)
            {
                if (apple.Problem is { } problem)
                {
                    xcode ??= problem;
                    unchosen ??= apple.Unchosen;
                    developerDir ??= MobileAnswers.FoundNoXcode(problem) && environment("DEVELOPER_DIR") is { Length: > 0 } named ? named : null;
                    needs = true;
                }
                simulators.AddRange(apple.Simulators.Where(r => !simulators.Contains(r)));
                needs |= apple.Simulators.Count > 0;
            }
            if (project.Heads is { Needed: true })
            {
                if (!needs)
                {
                    editsAlone.Add(project.Name);
                }
                needs = true;
            }
            if (needs)
            {
                needing.Add(project.Name);
            }
        }
        return new MobileWant
        {
            Projects = needing,
            Workloads = workloads,
            AndroidSdk = sdk,
            NoAndroidSdk = noSdk,
            AndroidPackages = packages,
            Java = java,
            JavaOrLater = javaOrLater,
            JavaHome = java is not null && environment("JAVA_HOME") is { Length: > 0 } javaHome ? javaHome : null,
            Xcode = xcode,
            UnchosenXcode = unchosen,
            DeveloperDir = developerDir,
            Simulators = simulators,
            OnMono = mono,
            Heads = heads,
            EditsAlone = editsAlone,
            Trimmed = trimmed,
            AppleOffMac = offMac,
            AppleAppsOffMac = appsOffMac,
            AndroidElsewhere = androidElsewhere,
            AndroidHost = androidElsewhere.Count > 0 ? androidHost : null,
        };
    }

    /// <summary>The least JDK the Android workload takes, where it names none.</summary>
    private const string LeastJava = "17";

    /// <summary>The first .NET whose mobile apps run on CoreCLR, as the words say it.</summary>
    internal static Words OnCoreClr => Words.Verbatim(MobilePlatforms.FirstOnCoreClr.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>What the Android workload's installer would install, each as the banner names it.</summary>
    private List<Words> AndroidLacked()
    {
        List<Words> lacks = [];
        if (Java is not null)
        {
            lacks.Add(JavaOrLater ? MobileWords.LacksJdkOrLater(Words.Verbatim(Java)) : MobileWords.LacksJdk(Words.Verbatim(Java)));
        }
        if (NoAndroidSdk)
        {
            lacks.Add(MobileWords.LacksAndroidSdk);
        }
        else if (AndroidPackages.Count > 0)
        {
            lacks.Add(MobileWords.LacksAndroidPackages(Plural.Listed(Words.Names(AndroidPackages))));
        }
        return lacks;
    }

    /// <summary>What a project's Android app lacks that the Android workload's installer installs, in the banner's own words
    /// ("Shop needs a JDK (Java 21)"): what a list of its Android devices says where they could not be listed; null where
    /// the banner names no such need of it.</summary>
    public Words? AndroidSaid(string project) => AndroidLacks && Projects.Contains(project) && !AndroidElsewhere.Contains(project)
        ? MobileWords.Needs(Plural.Listed(Words.Names([project])), 1, Plural.Listed(AndroidLacked())) : null;

    /// <summary>The banner's words: what the projects need that is lacking, then what Passenger cannot run of them; null
    /// with nothing to say.</summary>
    public Words? Said
    {
        get
        {
            List<Words> sentences = [];
            List<Words> lacks = [];
            if (Workloads.Count > 0)
            {
                lacks.Add(MobileWords.LacksWorkloads(Workloads.Count, Plural.Listed(Words.Names(Workloads))));
            }
            lacks.AddRange(AndroidLacked());
            if (Xcode is not null)
            {
                lacks.Add(UnchosenXcode is not { } found ? MobileWords.LacksXcode(Words.Verbatim(Xcode.TrimEnd('.')))
                    : DeveloperDir is null ? MobileWords.XcodeUnchosen(Words.Verbatim(found))
                    : MobileWords.XcodeIn(Words.Verbatim(found)));
            }
            if (Simulators.Count > 0)
            {
                lacks.Add(MobileWords.LacksSimulators(runtimes: Plural.Listed(Words.Names(Simulators)), count: Simulators.Count, place: XcodeComponents,
                    commands: Plural.Listed(Words.Names(Simulators.Select(r => r.Split(' ')[0]).Distinct().Select(p => $"xcodebuild -downloadPlatform {p}")))));
            }
            List<string> needing = [.. Projects.Where(p => !OnMono.Any(m => m.Project == p) && !EditsAlone.Contains(p) && !AppleOffMac.Contains(p)
                && !AndroidElsewhere.Contains(p))];
            if (lacks.Count > 0 && needing.Count > 0)
            {
                sentences.Add(MobileWords.Needs(Plural.Listed(Words.Names(needing)), needing.Count, Plural.Listed(lacks)));
            }
            if (JavaHome is { } javaHome)
            {
                sentences.Add(MobileWords.JavaHomeNoJdk(Words.Verbatim(javaHome)));
            }
            if (DeveloperDir is { } developerDir)
            {
                sentences.Add(MobileWords.DeveloperDirNoXcode(Words.Verbatim(developerDir)));
            }
            foreach (HeadEdits head in Heads)
            {
                sentences.Add(head.Said);
            }
            foreach ((string project, string framework) in OnMono)
            {
                sentences.Add(MobileWords.OnMono(Words.Verbatim(project), Words.Verbatim(framework), OnCoreClr));
            }
            if (AppleOffMac.Count > 0)
            {
                sentences.Add(MobileWords.AppleOnlyOnMac(Plural.Listed(Words.Names(AppleOffMac)), AppleOffMac.Count));
            }
            foreach (IGrouping<string, string> apps in AppleAppsOffMac.GroupBy(p => string.Join('\n', p.Platforms), p => p.Project))
            {
                sentences.Add(MobileWords.AppleAppsOnlyOnMac(Plural.Listed(Words.Names(apps)), apps.Count(), Plural.Listed(Words.Names(apps.Key.Split('\n')))));
            }
            if (AndroidElsewhere.Count > 0)
            {
                sentences.Add(AndroidHosts.Elsewhere(Plural.Listed(Words.Names(AndroidElsewhere)), AndroidElsewhere.Count, AndroidHost!));
            }
            return sentences.Count == 0 ? null : sentences.Skip(1).Aggregate(sentences[0], SharedWords.Sentences);
        }
    }

    /// <summary>Whether a load problem's words are of what a want says plainly: a workload, the Android SDK, a JDK or Xcode
    /// that a project's workloads could not find, or Mono.</summary>
    public static bool Explains(string message) => Lacking.Any(words => message.Contains(words, StringComparison.OrdinalIgnoreCase));

    /// <summary>What the SDK and the workloads say when what this want names is lacking.</summary>
    private static readonly string[] Lacking =
    [
        "workloads must be installed", "NETSDK1147", "NETSDK1178", "Java SDK", "JDK", "Android SDK", "android.jar", "XA5300", "XA5207", "Xcode",
        "MonoRuntimeNotSupportedForPlatform", "Mono runtime",
    ];
}
