using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Passenger.Core;

namespace Passenger.Host;

// The project host's protocol, one definition for both ends (the app compiles this file too): one JSON object a line
// each way over the host's standard input and output. The app asks (HostRequest); the host answers each request with
// partial results as they come, then with its result or why it failed (HostReply's lines, by the request's id). The host's
// first line, id 0, says which SDK's MSBuild it loaded, or why it loaded none.

public sealed record HostRequest(int Id, string Method, JsonElement Params);

/// <summary>A reply's line, {"id":N,"partial":value}, {"id":N,"result":value} or {"id":N,"error":"why"}: its value written
/// straight into the line by the host and read in place by the app, by these names.</summary>
public static class HostReply
{
    public static ReadOnlySpan<byte> Id => "id"u8;

    public static ReadOnlySpan<byte> Partial => "partial"u8;

    public static ReadOnlySpan<byte> Result => "result"u8;

    public static ReadOnlySpan<byte> Error => "error"u8;
}

public static class HostMethods
{
    /// <summary><see cref="EvaluateParams"/>: an <see cref="EvaluatedProject"/> partial per project as each is evaluated,
    /// then <see cref="EvaluateDone"/>.</summary>
    public const string Evaluate = "evaluate";

    /// <summary><see cref="BuildParams"/>: a <see cref="BuiltProject"/> partial per project as its design-time build ends,
    /// then <see cref="BuildDone"/>.</summary>
    public const string Build = "build";

    /// <summary><see cref="CancelParams"/>: ends a request still running (an evaluation, a build round, a hold) that the
    /// app gave up on, so the host's one build session is free for the next folder's; answered once it is asked, the
    /// request itself answering that it was cancelled once it has stopped.</summary>
    public const string Cancel = "cancel";

    /// <summary><see cref="InspectParams"/> to <see cref="ProjectInsight"/>: one project evaluated for the code help in its
    /// MSBuild files (its properties with where each was set, its items, targets and imports, its evaluation's errors and
    /// warnings), the open files' unsaved text taken in place of what is on disk; cached while what it read holds.</summary>
    public const string Inspect = "inspect";

    /// <summary><see cref="HoldParams"/>: a build of the IDE's own is to run, so no design-time build that runs WPF's markup
    /// compilation or Avalonia's resources starts until the request is cancelled; a <see cref="HoldState"/> partial says it is held once none runs,
    /// after one naming those still running, if any.</summary>
    public const string Hold = "hold";

    /// <summary><see cref="PropertiesParams"/> to <see cref="PropertiesAnswer"/>: the values of some properties of one project
    /// evaluated with the global properties given (a publish profile's, which the SDK imports by PublishProfile), as a build
    /// with those properties would see them.</summary>
    public const string Properties = "properties";

    /// <summary><see cref="ProgramParams"/>: a file-based program's project as the SDK made it, which the host evaluates and
    /// builds in place of a project file whenever a request names the program's C# file; answered true once taken.</summary>
    public const string Program = "program";

    /// <summary><see cref="InputsParams"/> to a <see cref="BuildInputs"/> for each project, in the order asked: what a build of
    /// it with the global properties given reads (stamped) and makes, its references' too, or why a build of it reads more
    /// than its evaluations say.</summary>
    public const string Inputs = "inputs";

    /// <summary><see cref="SolutionParams"/> to <see cref="SolutionBuild"/>: the configuration and platform a build of a
    /// solution gives each project it builds, as MSBuild reads the solution.</summary>
    public const string Solution = "solution";

    /// <summary><see cref="MakesParams"/> to <see cref="MakesAnswer"/>: what builds of one project in each of its
    /// configurations would work from, its text on disk or one given in its place.</summary>
    public const string Makes = "makes";

    /// <summary><see cref="AotArgumentsParams"/> to <see cref="AotArgumentsAnswer"/>: what the native AOT compiler would be given
    /// for a project as it was last built, as a publish of it writes it, with nothing compiled, published or restored.</summary>
    public const string AotArguments = "aotArguments";

    /// <summary><see cref="AotToolsParams"/> to <see cref="AotToolsAnswer"/>: what the SDK needs of the system to publish a project
    /// with native AOT and doesn't find, as its own target looks for it.</summary>
    public const string AotTools = "aotTools";
}

public static class HostJson
{
    /// <summary>A request's line as the host reads it.</summary>
    public static JsonTypeInfo<HostRequest> Request { get; } = PeerJson.Of<HostRequest>();
}

/// <summary>The SDK the host loaded: its folder (MSBuild's) and version.</summary>
public sealed record HostReady(string Sdk, string Version);

/// <summary>What the host's first line says, past the SDK's version, when it loads no MSBuild of the SDK a folder picks.</summary>
public static class HostWords
{
    /// <summary>The SDK is newer than the runtime the host runs on: only a host on a runtime as new loads its MSBuild.</summary>
    public const string NewerSdk = "is newer than the runtime the project host runs on";

    /// <summary>The SDK's MSBuild lacks what the host reads projects by: no host reads them with it.</summary>
    public const string OlderSdk = "is older than any the project host reads projects with";

    /// <summary>The first SDK whose MSBuild (15.7) has what the host reads projects by, its shared evaluations and the
    /// options a project is loaded with.</summary>
    public const string LeastSdk = "2.1.300";
}

/// <summary>Projects to evaluate, with the global properties they are evaluated with (the solution's).</summary>
public sealed record EvaluateParams(IReadOnlyList<string> Projects, IReadOnlyDictionary<string, string> Properties)
{
    /// <summary>The global properties some projects take beyond <see cref="Properties"/>, by path: the configuration and
    /// platform a build gives each.</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? Each { get; init; }

    /// <summary>The global properties one project is evaluated with.</summary>
    public IReadOnlyDictionary<string, string> Of(string project) => HostProperties.Of(Properties, Each, project);
}

/// <summary>Global properties given to every project of a request, with those given to some beyond them.</summary>
public static class HostProperties
{
    /// <summary>The properties one project takes: <paramref name="all"/>, and its own over them.</summary>
    public static IReadOnlyDictionary<string, string> Of(IReadOnlyDictionary<string, string> all, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? each,
        string project)
    {
        if (each is null || !each.TryGetValue(project, out IReadOnlyDictionary<string, string>? own) || own.Count == 0)
        {
            return all;
        }
        Dictionary<string, string> merged = new(all, StringComparer.OrdinalIgnoreCase);
        foreach ((string name, string value) in own)
        {
            merged[name] = value;
        }
        return merged;
    }
}

public sealed record EvaluateDone(int Evaluated, double Seconds);

/// <summary>One project as MSBuild evaluates it, every target framework of it: what the Solution view shows and what
/// knows when it changed. A project that does not evaluate has its <see cref="Problem"/> and nothing else.</summary>
public sealed record EvaluatedProject
{
    public required string Path { get; init; }

    /// <summary>False for a multi-targeted project known so far by its outer evaluation alone, which its frameworks'
    /// follow (the same project again, complete): the outer one is a fraction of the cost and shows the same files.</summary>
    public bool Complete { get; init; } = true;

    /// <summary>Why it did not evaluate: MSBuild's message, with the file and line it names.</summary>
    public string? Problem { get; init; }

    public string? AssemblyName { get; init; }

    public string? OutputType { get; init; }

    public IReadOnlyList<string> TargetFrameworks { get; init; } = [];

    /// <summary>IsTestProject as evaluated (a test SDK's props set it).</summary>
    public bool IsTestProject { get; init; }

    /// <summary>Whether it is a project Unity generated (its capability Unity) for a test assembly, its assembly definition
    /// naming NUnit or, in Unity's MSBuild mode, the project saying so itself, whose tests Unity's editor runs.</summary>
    public bool UnityTests { get; init; }

    /// <summary>Whether the evaluated project uses Aspire's AppHost SDK.</summary>
    public bool IsAspireHost { get; init; }

    /// <summary>Whether a web SDK builds it (Microsoft.NET.Sdk.Web, .Razor, .BlazorWebAssembly or .StaticWebAssets), whose
    /// static web assets are the files of the wwwroot at its top.</summary>
    public bool IsWeb { get; init; }

    /// <summary>Whether it is a .NET Framework project, or a database project, of the format from before the SDK, whose build
    /// is Visual Studio's.</summary>
    public bool IsClassic { get; init; }

    /// <summary>The packages its packages.config lists, for one of the format from before the SDK (<see cref="IsClassic"/>).</summary>
    public IReadOnlyList<ClassicPackage> Listed { get; init; } = [];

    /// <summary>Its packages and project references, a target framework each, or one with none for a project with one.</summary>
    public IReadOnlyList<FrameworkDependencies> Dependencies { get; init; } = [];

    /// <summary>The preprocessor symbols and C# version each target framework compiles with, in the order of
    /// <see cref="TargetFrameworks"/>; none for a multi-targeted project known by its outer evaluation alone.</summary>
    public IReadOnlyList<FrameworkSymbols> Symbols { get; init; } = [];

    /// <summary>The files the project holds, every framework's, each once.</summary>
    public IReadOnlyList<EvaluatedItem> Items { get; init; } = [];

    /// <summary>The options the project gives its runtime (its RuntimeHostConfigurationOption items), each value by its name,
    /// the last given winning, as its runtimeconfig.json carries them.</summary>
    public IReadOnlyDictionary<string, string> HostOptions { get; init; } = new Dictionary<string, string>();

    /// <summary>Its project capabilities (its ProjectCapability items: CSharp, Avalonia), every framework's, each once, which a
    /// template's project-capability constraint asks of it.</summary>
    public IReadOnlyList<string> Capabilities { get; init; } = [];

    /// <summary>The namespaces a Visual Basic project's files are all read in (its Import items); none for any other project.</summary>
    public IReadOnlyList<string> Imports { get; init; } = [];

    /// <summary>The feature generators' inputs by canonical path, including items hidden from the Solution view.</summary>
    public IReadOnlyList<string> FeatureFiles { get; init; } = [];

    /// <summary>The project file and the files it imports outside the SDK and the package folders (which change only
    /// with their versions, and so with these), and those it would import were they there (the Directory.* files above it,
    /// its restore's props and targets), as they were when it was evaluated.</summary>
    public IReadOnlyList<Stamp> Inputs { get; init; } = [];

    /// <summary>The folders its items' wildcards walked, as they were: one whose files came or went changed.</summary>
    public IReadOnlyList<Stamp> Folders { get; init; } = [];

    /// <summary>The properties of <see cref="CarriedProperties.Names"/> that have a value, as evaluated: what finds and makes
    /// its container run configurations, wherever a build would take them from (a Directory.Build.props, an import, a
    /// condition that holds), never a comment.</summary>
    public IReadOnlyDictionary<string, EvaluatedProperty> Properties { get; init; } = new Dictionary<string, EvaluatedProperty>();
}

/// <summary>A property's evaluated value, and whether the project's own files set it (the project, a Directory.Build.props,
/// an import outside the SDK and the package folders) rather than the SDK's or a package's defaults.</summary>
public sealed record EvaluatedProperty(string Value, bool Own);

/// <summary>The properties an evaluation carries beyond what the Solution view shows (<see cref="EvaluatedProject.Properties"/>):
/// Docker's and the .NET SDK container's, by which a project's container run configurations are found and made, and the
/// user secrets a container of it is given.</summary>
[IdentifierHome]
public static class CarriedProperties
{
    public const string EnableSdkContainerSupport = "EnableSdkContainerSupport";
    public const string ContainerRepository = "ContainerRepository";
    public const string ContainerImageName = "ContainerImageName";
    public const string ContainerBaseImage = "ContainerBaseImage";
    public const string DockerfileFile = "DockerfileFile";
    public const string DockerfileContext = "DockerfileContext";
    public const string DockerfileFastModeStage = "DockerfileFastModeStage";
    public const string ContainerDevelopmentMode = "ContainerDevelopmentMode";
    public const string DockerDefaultTargetOS = "DockerDefaultTargetOS";
    public const string UserSecretsId = "UserSecretsId";

    /// <summary>Whether Publish offers the project: an executable's unless it says false, a library's only when it says true.</summary>
    public const string IsPublishable = "IsPublishable";

    /// <summary>Where the project's restore writes its project.assets.json, wherever its obj folder was moved.</summary>
    public const string ProjectAssetsFile = "ProjectAssetsFile";

    /// <summary>The package folder the project restores into.</summary>
    public const string NuGetPackageRoot = "NuGetPackageRoot";

    /// <summary>The package folders the project's restore resolved packages from, separated by ';': its root, then its
    /// fallback folders.</summary>
    public const string NuGetPackageFolders = "NuGetPackageFolders";

    /// <summary>The assembly the project's build makes, wherever its output folder was moved.</summary>
    public const string TargetPath = "TargetPath";

    /// <summary>The lock file the project's restore writes, when the project names its own.</summary>
    public const string NuGetLockFilePath = "NuGetLockFilePath";

    /// <summary>The namespace the project's code begins from, which a type added to it takes.</summary>
    public const string RootNamespace = "RootNamespace";

    /// <summary>The folder the SDK imports the project's publish profiles from, under its AppDesignerFolder unless it names
    /// another.</summary>
    public const string PublishProfileRootFolder = "_PublishProfileRootFolder";

    /// <summary>Whether the project's package versions are managed centrally, in <see cref="DirectoryPackagesPropsPath"/>.</summary>
    public const string ManagePackageVersionsCentrally = "ManagePackageVersionsCentrally";

    /// <summary>The Directory.Packages.props NuGet imports into the project, and writes a package's version to under central
    /// package management: the nearest above it, or the one the project names; none where the project turns it off.</summary>
    public const string DirectoryPackagesPropsPath = "DirectoryPackagesPropsPath";

    /// <summary>Whether a package the project gets only through others takes its central version (transitive pinning), as
    /// one it references does.</summary>
    public const string CentralPackageTransitivePinningEnabled = "CentralPackageTransitivePinningEnabled";

    /// <summary>Whether the project's restore keeps to its lock file, failing where the two differ (NU1004), rather than
    /// write it.</summary>
    public const string RestoreLockedMode = "RestoreLockedMode";

    /// <summary>The folder of the Godot project Godot.NET.Sdk builds the project for, which holds its project.godot (the
    /// project's own folder unless it names another); a project of another SDK may name one too, as a program running that
    /// game with Godot as a library of its own does.</summary>
    public const string GodotProjectDir = "GodotProjectDir";

    /// <summary>"true" where Godot.NET.Sdk builds the project, as its props alone say: Godot runs what that project builds.</summary>
    public const string UsingGodotNETSdk = "UsingGodotNETSdk";

    /// <summary>The folder Godot's source generators name a project's scripts from, in base 64, which Godot.NET.Sdk's props
    /// write from <see cref="GodotProjectDir"/> as it stands before the project's own body.</summary>
    public const string GodotProjectDirBase64 = "GodotProjectDirBase64";

    /// <summary>The path a Razor class library's static web assets are served under (<c>_content/Name</c> unless it names
    /// its own), which a page that links them names.</summary>
    public const string StaticWebAssetBasePath = "StaticWebAssetBasePath";

    /// <summary>The id a project packs under, its assembly's name unless it names another, which its CSS isolation bundle's
    /// file takes (<c>Id.styles.css</c>).</summary>
    public const string PackageId = "PackageId";

    /// <summary>The version of Aspire's AppHost SDK an AppHost builds with, whose Aspire.Hosting it references unless it
    /// names its own.</summary>
    public const string AspireHostingSDKVersion = "AspireHostingSDKVersion";

    /// <summary>Whether .NET for Android builds an app of it, which it makes of a project whose OutputType was Exe, giving it
    /// OutputType Library (an Android app has no Main of its own).</summary>
    public const string AndroidApplication = "AndroidApplication";

    /// <summary>The configurations the project declares, separated by ';' (the SDK's Debug;Release unless it names others,
    /// Godot.NET.Sdk's Debug;ExportDebug;ExportRelease), which a folder with no solution chooses its builds' from.</summary>
    public const string Configurations = "Configurations";

    /// <summary>The platforms the project declares, separated by ';' (the SDK's AnyCPU unless it names others).</summary>
    public const string Platforms = "Platforms";

    /// <summary>The version of Azure Functions' host a Functions app runs on (v4), which every Functions SDK sets: a
    /// runnable project with one is a .NET isolated worker, which Azure Functions Core Tools' func runs.</summary>
    public const string AzureFunctionsVersion = "AzureFunctionsVersion";

    /// <summary>Whether Avalonia's XAML compiler compiles the project's XAML into its assembly, which Avalonia's own build
    /// files set true unless the project says false; none for a project without Avalonia.</summary>
    public const string EnableAvaloniaXamlCompilation = "EnableAvaloniaXamlCompilation";

    /// <summary>The project's nullable context (enable, annotations, warnings, disable), which a Windows Forms handler the
    /// designer writes follows.</summary>
    public const string Nullable = "Nullable";

    /// <summary>Whether WPF's markup compiler records each element's place in the BAML it makes ("true" in a Debug build),
    /// which WPF tells a debugger of as the app reads it.</summary>
    public const string XamlDebuggingInformation = "XamlDebuggingInformation";

    /// <summary>The platforms a project of Unity's MSBuild mode says its assembly definition includes ("Editor" for an assembly
    /// of the editor's alone), written in the project itself: the editor's own symbols come only from what Unity generates
    /// beside it, which a project read as Unity writes may not import yet.</summary>
    public const string UnityPlatformInclude = "UnityPlatformInclude";

    /// <summary>Whether the SDK's wildcards take the files of the project's folder, as they do unless it says false: one that
    /// does names its files itself.</summary>
    public const string EnableDefaultItems = "EnableDefaultItems";

    /// <summary><see cref="EnableDefaultItems"/> for the code it compiles alone.</summary>
    public const string EnableDefaultCompileItems = "EnableDefaultCompileItems";

    /// <summary><see cref="EnableDefaultItems"/> for the SQL a database project is built from, which alone turns its SDK's
    /// wildcard for it off.</summary>
    public const string EnableDefaultSqlItems = "EnableDefaultSqlItems";

    /// <summary>"True" once the project's restore succeeded, as the props it writes say: dotnet new makes a template that
    /// asks for project capabilities only in a project restored.</summary>
    public const string RestoreSuccess = "RestoreSuccess";

    /// <summary>"true" for a Windows Forms app that is its own program off Windows, as the Passenger.WindowsForms package says of one that has it, by a library it references too.</summary>
    public const string PassengerFormsOwnProgram = "PassengerFormsOwnProgram";

    /// <summary>"true" for a database project of the format from before the SDK that Passenger's own files build
    /// (src/Passenger.NetFramework), as they say once the project reads them.</summary>
    public const string PassengerDatabase = "PassengerDatabase";

    /// <summary>Where a .NET Framework project's build off Windows leaves the assembly it can't finish there, beside its libraries, as
    /// Passenger's own files say: what the form designer draws the project's own controls from.</summary>
    public const string PassengerDrawnFrom = "PassengerDrawnFrom";

    public static readonly IReadOnlyList<string> Names =
    [
        EnableDefaultItems, EnableDefaultCompileItems, EnableDefaultSqlItems, EnableSdkContainerSupport, ContainerRepository, ContainerImageName, ContainerBaseImage, DockerfileFile, DockerfileContext,
        MSBuildNames.PublishAot, MSBuildNames.JsonReflection, MSBuildNames.PublishTrimmed, MSBuildNames.IsAotCompatible, MSBuildNames.SuppressTrimAnalysisWarnings,
        DockerfileFastModeStage, ContainerDevelopmentMode, DockerDefaultTargetOS, UserSecretsId, IsPublishable, ProjectAssetsFile,
        NuGetPackageRoot, NuGetPackageFolders, TargetPath, NuGetLockFilePath, RootNamespace, PublishProfileRootFolder, ManagePackageVersionsCentrally,
        DirectoryPackagesPropsPath, CentralPackageTransitivePinningEnabled, RestoreLockedMode, GodotProjectDir, GodotProjectDirBase64, UsingGodotNETSdk, StaticWebAssetBasePath, PackageId, AspireHostingSDKVersion,
        AndroidApplication, Configurations, Platforms, AzureFunctionsVersion, EnableAvaloniaXamlCompilation, MSBuildNames.UseMaui,
        MSBuildNames.EnableMsixTooling, MSBuildNames.WindowsPackageType, Nullable, MSBuildNames.ImplicitUsings, XamlDebuggingInformation, UnityPlatformInclude, RestoreSuccess, PassengerFormsOwnProgram, PassengerDatabase,
        MSBuildNames.RuntimeIdentifier, MSBuildNames.PlatformTarget, MSBuildNames.NETCoreSdkRuntimeIdentifier,
        MSBuildNames.ProjectTypeGuids, PassengerDrawnFrom, MSBuildNames.SignAssembly, MSBuildNames.AssemblyOriginatorKeyFile,
    ];
}

public sealed record FrameworkDependencies(string? Framework, IReadOnlyList<PackageDependency> Packages, IReadOnlyList<string> Projects)
{
    /// <summary>The versions its central package management gives, whichever packages it references: the PackageVersion
    /// items of the project's own files, none the SDK or a package adds; none where it is off.</summary>
    public IReadOnlyList<CentralVersion> Central { get; init; } = [];

    /// <summary>The shared frameworks it references (FrameworkReference: Microsoft.NETCore.App, WPF's
    /// Microsoft.WindowsDesktop.App.WPF), the SDK's implicit ones included.</summary>
    public IReadOnlyList<string> FrameworkReferences { get; init; } = [];

    /// <summary>Whether the host evaluated it with EnableWindowsTargeting, which a Windows-only framework needs off Windows,
    /// so a build of it needs it too.</summary>
    public bool WindowsTargeting { get; init; }

    /// <summary>The assembly the framework's build makes, wherever its output folder was moved; null without one.</summary>
    public string? TargetPath { get; init; }

    /// <summary>The projects among <see cref="Projects"/> whose build its compiler loads as analyzers and source generators
    /// (a ProjectReference whose OutputItemType is Analyzer), each by its full path.</summary>
    public IReadOnlyList<string> AnalyzerProjects { get; init; } = [];

    /// <summary>The reference pack of each shared framework it references, as the SDK names it for this framework.</summary>
    public IReadOnlyList<TargetingPack> TargetingPacks { get; init; } = [];

    /// <summary>The assemblies it references by themselves (its own Reference items, none the SDK, a package or a
    /// workload adds), each once.</summary>
    public IReadOnlyList<AssemblyDependency> Assemblies { get; init; } = [];

    /// <summary>The Windows desktop frameworks a .NET Framework one draws with, by .NET's names for them (<see cref="FrameworkNames.Wpf"/>,
    /// <see cref="FrameworkNames.WindowsForms"/>), as it references their assemblies, no shared framework; none for .NET's own.</summary>
    public IReadOnlyList<string> NetFrameworkDesktop { get; init; } = [];
}

/// <summary>An assembly a project references by itself: its name as the Reference names it (a strong name's version and
/// key aside), and the file its HintPath names, or the item itself where it names a file; null where it names none, an
/// assembly the build finds by its name alone.</summary>
public sealed record AssemblyDependency(string Name, string? Path);

/// <summary>A shared framework's reference pack as the SDK's KnownFrameworkReference names it for a target framework: its
/// name (<c>Microsoft.NETCore.App.Ref</c>, a workload's <c>Microsoft.Android.Ref.37</c>), and its version, null where a
/// workload installs it (the SDK's <c>**FromWorkload**</c>).</summary>
public sealed record TargetingPack(string Framework, string Name, string? Version);

/// <summary>What a target framework of a project compiles its C# with: its DefineConstants, with the symbols the .NET SDK
/// adds for the framework and its platform (NET11_0, NET8_0_OR_GREATER, WINDOWS), and its LangVersion ("12", "preview"),
/// the SDK's for the framework when the project sets none, or null where the evaluation has none.</summary>
public sealed record FrameworkSymbols(string Framework, IReadOnlyList<string> Symbols, string? LanguageVersion = null);

/// <summary>A package reference, its version as restore takes it: its own, its VersionOverride, or the central one.</summary>
public sealed record PackageDependency(string Name, string? Version, bool Implicit);

/// <summary>A central version (a PackageVersion item): the package, its version as given, and the file that gives it, null
/// for the project's Directory.Packages.props (<see cref="CarriedProperties.DirectoryPackagesPropsPath"/>), at the line of
/// the element that gives the version, from 1.</summary>
public sealed record CentralVersion(string Name, string Version, string? File = null, int Line = 0)
{
    /// <summary>What decides that it is this one and no other.</summary>
    public CentralScope Scope { get; init; }
}

/// <summary>What decides which of a package's central versions is in force, as evaluations of the project tell: never read
/// out of a condition's text.</summary>
public enum CentralScope
{
    /// <summary>Nothing: it is the only one its file gives.</summary>
    Every,

    /// <summary>The framework: it stands otherwise, or not at all, for another framework of the project or for none.</summary>
    Framework,

    /// <summary>Something else (a configuration, a property of the person's): its file gives another that is in force for no
    /// framework of the project.</summary>
    Apart,
}

/// <summary>A file of the project: its item type, full path, its Link (where it shows when it lives elsewhere), the file
/// it depends on, relative to its own folder, as MSBuild's DependentUpon is, the shared project's items file
/// (<see cref="SharedItemsExtension"/>) that names it, for a file a shared project brings in, and whether a NuGet
/// package's own build file names it from a package folder (AndroidX's ProGuard rules, a source package's code): every
/// project's copy of the package, its Link only one the package wrote, never the one the SDK gives any file from
/// elsewhere by its name; and whether a build's targets made it (<see cref="BuiltProject.Made"/>), no item of the
/// evaluation's, its DependentUpon then the file of the project's it is made from; and the custom tool that makes code of
/// it.</summary>
public sealed record EvaluatedItem([IdentifierOf(typeof(MSBuildNames))] [property: IdentifierOf(typeof(MSBuildNames))] string Type, string Path, string? Link = null, string? DependentUpon = null, string? Shared = null, bool Packaged = false,
    bool Made = false, ItemTool? Tool = null)
{
    /// <summary>A shared project's items file (.projitems), which each project sharing its files imports.</summary>
    public const string SharedItemsExtension = ".projitems";
}

/// <summary>The custom tool an item names (its Generator, SettingsSingleFileGenerator), the file it last wrote, relative to the
/// item's own folder (LastGenOutput), and the namespace asked of it (CustomToolNamespace).</summary>
public sealed record ItemTool(string Name, string? Output = null, string? Namespace = null);

/// <summary>The request to end, by its id.</summary>
public sealed record CancelParams(int Request);

/// <summary>Projects to build at design time, with the global properties (the solution's, Roslyn's server's own).</summary>
public sealed record BuildParams(IReadOnlyList<string> Projects, IReadOnlyDictionary<string, string> Properties)
{
    /// <summary>How many projects at the front must finish before the others start, for the file shown.</summary>
    public int First { get; init; }

    /// <summary>Whether the host builds in its own process alone, as another host's MSBuild reached no node it started.</summary>
    public bool Alone { get; init; }

    /// <summary>The global properties some projects take beyond <see cref="Properties"/>, by path: the configuration and
    /// platform a build gives each.</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? Each { get; init; }
}

public sealed record BuildDone(int Built, double Seconds, NodeReach Nodes = NodeReach.Reached);

/// <summary>Whether MSBuild reaches the nodes it starts, the processes that build projects beside each other.</summary>
public enum NodeReach
{
    /// <summary>As far as the host knows: none it started was out of reach.</summary>
    Reached,

    /// <summary>One it started was not, for a reason the host does not know.</summary>
    Unreached,

    /// <summary>One it started was not, as it runs with other rights than the host's.</summary>
    OtherRights,

    /// <summary>One it started was not, as the system lets the host open no pipe made for its user alone, not even its own:
    /// it runs with restricted rights, as in a sandbox.</summary>
    Restricted,
}

/// <summary>A project's design-time builds as Roslyn's server takes them (a JSON array of its ProjectFileInfo, one a target
/// framework, carried as its bytes), what they read (the project file, its imports outside the SDK and package folders and those it would import
/// were they there, its packages' assets, its folders), and why they failed, when they did; with the errors and warnings
/// the builds logged, and the code the builds' targets wrote under the project's intermediate output for it to compile,
/// every framework's, each file once (<see cref="EvaluatedItem.Made"/>).</summary>
public sealed record BuiltProject(string Path, RawJson Infos, IReadOnlyList<Stamp> Inputs, string? Problem, IReadOnlyList<BuildDiagnostic>? Diagnostics = null,
    IReadOnlyList<EvaluatedItem>? Made = null)
{
    /// <summary>A reply's build read in place, its infos copied out of it as their bytes (from a string too, as a host
    /// before these wrote them) and the rest read by the serializer.</summary>
    [VerbatimWords("the project host's wire read wrongly, which only a bug reaches and the log names")]
    public static BuiltProject Read(ReadOnlySpan<byte> json)
    {
        Utf8JsonReader reader = new(json);
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("a build that is not an object");
        }
        string? path = null;
        RawJson infos = RawJson.EmptyArray;
        IReadOnlyList<Stamp>? inputs = null;
        string? problem = null;
        IReadOnlyList<BuildDiagnostic>? diagnostics = null;
        IReadOnlyList<EvaluatedItem>? made = null;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            bool isPath = reader.ValueTextEquals("path"u8);
            bool isInfos = reader.ValueTextEquals("infos"u8);
            bool isInputs = reader.ValueTextEquals("inputs"u8);
            bool isProblem = reader.ValueTextEquals("problem"u8);
            bool isDiagnostics = reader.ValueTextEquals("diagnostics"u8);
            bool isMade = reader.ValueTextEquals("made"u8);
            reader.Read();
            if (isPath)
            {
                path = reader.GetString();
            }
            else if (isInfos && reader.TokenType == JsonTokenType.String)
            {
                infos = new RawJson(Encoding.UTF8.GetBytes(reader.GetString()!));
            }
            else if (isInfos)
            {
                int start = (int)reader.TokenStartIndex;
                reader.Skip();
                infos = new RawJson(json[start..(int)reader.BytesConsumed].ToArray());
            }
            else if (isInputs)
            {
                inputs = JsonSerializer.Deserialize<List<Stamp>>(ref reader, PeerJson.Options);
            }
            else if (isProblem)
            {
                problem = reader.GetString();
            }
            else if (isDiagnostics)
            {
                diagnostics = JsonSerializer.Deserialize<List<BuildDiagnostic>>(ref reader, PeerJson.Options);
            }
            else if (isMade)
            {
                made = JsonSerializer.Deserialize<List<EvaluatedItem>>(ref reader, PeerJson.Options);
            }
            else
            {
                reader.Skip();
            }
        }
        return new BuiltProject(path ?? throw new JsonException("a build with no path"), infos, inputs ?? [], problem, diagnostics, made);
    }
}

/// <summary>An error or warning a design-time build logged, with the project file it was logged for, and whether it is one
/// the project's last restore logged, which the build read again from its assets (<see cref="MSBuildNames.ResolvePackageAssets"/>):
/// one a restore of the project as it stands may clear. Its code (NU1101, MSB4025) and its line and column, counted from 1,
/// where MSBuild gave them (0 for none), in the project's own file, or in <paramref name="File"/>, another its words name
/// (a .feature a generator read, a referenced project's file), canonical. <paramref name="PackageGone"/> is whether it says a
/// package the last restore brought is in no package folder any more, which a restore brings again.</summary>
public sealed record BuildDiagnostic(bool Error, string Message, string Project, bool Restored = false, string? Code = null, int Line = 0, int Column = 0,
    string? File = null, bool PackageGone = false);

/// <summary>What a hold is asked with: nothing.</summary>
public sealed record HoldParams;

/// <summary>A hold's progress: the projects whose design-time builds it waits for, or that it holds them off.</summary>
public sealed record HoldState(IReadOnlyList<string> Running, bool Held);

/// <summary>A file's last write (UTC ticks) and length, 0 and -1 for one not there; for a folder, the hash of its names and
/// how many (<see cref="Stamps.Folder"/>); for a program's C# file, the hash of its head's directives and how many
/// (<see cref="Stamps.Head"/>); for a file that counts only by being there or not, 0 and 0, or 0 and -1
/// (<see cref="Stamps.Presence"/>).</summary>
public sealed record Stamp(string Path, long Ticks, long Length, bool Folder = false, bool Head = false, bool Presence = false);

/// <summary>A project to evaluate for code help, with the global properties (the solution's) and the text of the open
/// MSBuild files that differ from what is on disk, by path, which its evaluation reads instead.</summary>
public sealed record InspectParams(string Project, IReadOnlyDictionary<string, string> Properties, IReadOnlyDictionary<string, string> Texts);

/// <summary>What a project's evaluation knows for the code help in its files. A project that did not evaluate (an unknown
/// SDK, a malformed condition, XML that does not read) has <see cref="Evaluated"/> false and its diagnostics alone. Places
/// name their file by its index in <see cref="Files"/>; what lies in the SDK and the package folders (<see cref="Installed"/>)
/// is named only where code help goes into it (a target's or a property's definition, an import), never listed.</summary>
public sealed record ProjectInsight
{
    public required string Project { get; init; }

    public bool Evaluated { get; init; }

    /// <summary>The target framework evaluated, for a multi-targeted project (its first); null for one with one.</summary>
    public string? Framework { get; init; }

    public IReadOnlyList<string> Files { get; init; } = [];

    /// <summary>The evaluation's errors and warnings in the project's own files (an unknown SDK, a malformed condition, an
    /// import not found), as MSBuild words them.</summary>
    public IReadOnlyList<InsightDiagnostic> Diagnostics { get; init; } = [];

    public IReadOnlyList<InsightProperty> Properties { get; init; } = [];

    public IReadOnlyList<InsightItemType> ItemTypes { get; init; } = [];

    /// <summary>The items each element of the project's own files made, by the element's place.</summary>
    public IReadOnlyList<InsightItem> Items { get; init; } = [];

    public IReadOnlyList<InsightTarget> Targets { get; init; } = [];

    /// <summary>What each import of the project's own files brought in, an SDK's implicit ones included.</summary>
    public IReadOnlyList<InsightImport> Imports { get; init; } = [];

    /// <summary>The target frameworks the SDK knows (SupportedTargetFramework's aliases), newest first, with their names.</summary>
    public IReadOnlyList<InsightFramework> Frameworks { get; init; } = [];

    /// <summary>The folders whose files only change with their versions (the .NET install, the package folders), which an
    /// editor opens read-only.</summary>
    public IReadOnlyList<string> Installed { get; init; } = [];

    /// <summary>The project file and its imports outside <see cref="Installed"/>, as they were when evaluated.</summary>
    public IReadOnlyList<Stamp> Inputs { get; init; } = [];

    /// <summary>The folders its items' wildcards walked, as they were (<see cref="EvaluatedProject.Folders"/>'): a file come
    /// into or gone from one changes its item counts.</summary>
    public IReadOnlyList<Stamp> Folders { get; init; } = [];

    public double Seconds { get; init; }
}

/// <summary>A project to evaluate with these global properties (the solution's, and what a build would be given), and the
/// properties whose values are wanted.</summary>
public sealed record PropertiesParams(string Project, IReadOnlyDictionary<string, string> Properties, IReadOnlyList<string> Names);

/// <summary>Each property asked for that has a value, as evaluated, or why the project did not evaluate.</summary>
public sealed record PropertiesAnswer(IReadOnlyDictionary<string, string> Values, string? Problem);

/// <summary>A project to evaluate once for each of these sets of global properties, its text (<see cref="Text"/>) read in
/// place of the disk's where given: the properties and the item types wanted of it.</summary>
public sealed record MakesParams(string Project, string? Text, IReadOnlyList<IReadOnlyDictionary<string, string>> Each, IReadOnlyList<string> Names, IReadOnlyList<string> Types);

/// <summary>A project built with these global properties, the framework of one with several, and the folder what is written
/// for the compiler goes to, so nothing of the project's own output is touched.</summary>
public sealed record AotArgumentsParams(string Project, IReadOnlyDictionary<string, string> Properties, string? Framework, string Folder);

/// <summary>The compiler and the file of its arguments, whose paths are the project's folder's; or why there is none, a package
/// the project's restore didn't bring among the reasons, as MSBuild words it.</summary>
public sealed record AotArgumentsAnswer(string? Compiler, string? Arguments, string? Problem);

/// <summary>A project as <see cref="AotArgumentsParams"/> names one, and a folder of ours for what the SDK's target keeps.</summary>
public sealed record AotToolsParams(string Project, IReadOnlyDictionary<string, string> Properties, string? Framework, string Folder);

/// <summary>What of the system's a publish with native AOT lacks.</summary>
public enum AotTool
{
    /// <summary>The program that links: any of those named.</summary>
    Linker,

    /// <summary>The program that takes the symbols out: any of those named.</summary>
    SymbolStripper,

    /// <summary>Apple's developer tools.</summary>
    XcodeTools,

    /// <summary>Visual Studio's C++ tools for the processor named.</summary>
    VisualStudioTools,
}

/// <summary>What is missing and the names that go with it; or <see cref="Problem"/>, why that can't be told; neither where all is here.</summary>
public sealed record AotToolsAnswer(AotTool? Missing, IReadOnlyList<string> Names, string? Problem);

/// <summary>An item of a project's evaluation: its include as evaluated, the file it names, its metadata and whether the
/// project's own file wrote it rather than an import.</summary>
public sealed record MadeItem(string Type, string Include, string Path, IReadOnlyDictionary<string, string> Metadata, bool Own)
{
    /// <summary>A metadata's value, empty where the item has none.</summary>
    public string this[string name] => Metadata.GetValueOrDefault(name, string.Empty);
}

/// <summary>What one evaluation of a project makes: the properties asked for (empty where unset), the items, and the names of
/// the targets its imports define.</summary>
public sealed record ProjectMakes(IReadOnlyDictionary<string, string> Properties, IReadOnlyList<MadeItem> Items, IReadOnlyList<string> Targets);

/// <summary>An evaluation for each set of properties asked, in their order, or why the project did not evaluate.</summary>
public sealed record MakesAnswer(IReadOnlyList<ProjectMakes> Each, string? Problem);

/// <summary>A solution (.sln, .slnx) whose build is asked about, under the solution configuration and platform named, or
/// what MSBuild takes given none.</summary>
public sealed record SolutionParams(string Path, string? Configuration = null, string? Platform = null);

/// <summary>Each project a build of the solution builds, with the configuration and platform it gives it (the solution
/// configuration's mapping of it); or why MSBuild could not read the solution.</summary>
public sealed record SolutionBuild(IReadOnlyList<SolutionBuilt> Projects, string? Problem)
{
    /// <summary>The solution configurations it declares, in its order, each a configuration and a platform ("Any CPU").</summary>
    public IReadOnlyList<SolutionConfiguration> Declared { get; init; } = [];

    /// <summary>The one a build given no configuration or platform takes; null where the solution did not read.</summary>
    public SolutionConfiguration? Default { get; init; }

    /// <summary>The one the answer is for: the one asked, else what the environment names, else the default.</summary>
    public SolutionConfiguration? Taken { get; init; }

    /// <summary>Every project it maps, built or not (left out of <see cref="Projects"/>), with what it maps it to.</summary>
    public IReadOnlyList<SolutionBuilt> Mapped { get; init; } = [];
}

/// <summary>A solution configuration: its configuration and its platform, as the solution names them.</summary>
public sealed record SolutionConfiguration(string Configuration, string Platform);

/// <summary>A project's full path, and the Configuration and Platform a build of its solution gives it ("AnyCPU", never
/// "Any CPU", as MSBuild gives it).</summary>
public sealed record SolutionBuilt(string Project, string Configuration, string Platform);

/// <summary>A file-based program's C# file, with the project the SDK makes of it (<c>dotnet run-api</c>): where that project
/// would be (app.cs.csproj beside app.cs) and its XML; or why the SDK made none (a directive it does not read).</summary>
public sealed record ProgramParams(string Path, string? Project, string? Content, string? Problem);

/// <summary>Projects builds are about to build, with the global properties those builds give each (its framework among them).</summary>
public sealed record InputsParams(IReadOnlyList<string> Projects, IReadOnlyDictionary<string, string> Properties);

/// <summary>What a build of a project reads and makes, as its evaluations say, with the projects it references in turn.</summary>
public sealed record BuildInputs
{
    /// <summary>Why a build of it reads more than its evaluations say (a target of the project's own, a project of a kind
    /// not known, an evaluation that failed); null when they say it all.</summary>
    public string? Unknown { get; init; }

    /// <summary>The files it reads, stamped before they were read (as not there too, for those whose coming would change it):
    /// each project file and its imports, its restore's assets, its items' files, the analyzers' settings over its sources
    /// and the repository's HEAD.</summary>
    public IReadOnlyList<Stamp> Reads { get; init; } = [];

    /// <summary>The project's output folder, and the file its build lists what it wrote in (FileListAbsolute.txt); null for
    /// a build that names none, a multi-targeted project's of no one framework.</summary>
    public string? Output { get; init; }

    public string? Written { get; init; }

    /// <summary>The assemblies of the projects it references, every framework's, which its build copies from.</summary>
    public IReadOnlyList<string> Referenced { get; init; } = [];

    /// <summary>Those of <see cref="Reads"/> a restore writes (each project's assets, lock file and the props and targets it
    /// imports), which the build's own restore may write before anything reads them.</summary>
    public IReadOnlyList<string> Restored { get; init; } = [];

    /// <summary>Whether a file is a static one the SDK's build makes into another, so a change to it reaches the app only
    /// through a build, though no item the build copies names it: a component's or page's scoped CSS
    /// (<c>Counter.razor.css</c>, <c>Index.cshtml.css</c>), rewritten under obj and bundled into the app's styles.</summary>
    public static bool IsProcessedStatic(string path) =>
        path.EndsWith(".razor.css", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".cshtml.css", StringComparison.OrdinalIgnoreCase);
}

/// <summary>A place in a file of <see cref="ProjectInsight.Files"/>, its line and column from 1 as MSBuild counts them.</summary>
public sealed record InsightPlace(int File, int Line, int Column);

public sealed record InsightDiagnostic(bool Error, string? Code, string Message, string File, int Line, int Column);

public enum PropertyOrigin
{
    Set,
    Global,
    Environment,
    Reserved,
}

/// <summary>A property's evaluated value and the places that set it, the one that last did first.</summary>
public sealed record InsightProperty(string Name, string Value, PropertyOrigin Origin, IReadOnlyList<InsightPlace> Set);

/// <summary>An item type: how many items it has, the first of them, the metadata they carry and where the project's own
/// files add to it.</summary>
public sealed record InsightItemType(string Name, int Count, IReadOnlyList<string> Includes, IReadOnlyList<string> Metadata, IReadOnlyList<InsightPlace> Defined);

/// <summary>What one item element made: its items' includes (the first of them) and how many, and the first's metadata.</summary>
public sealed record InsightItem([IdentifierOf(typeof(MSBuildNames))] [property: IdentifierOf(typeof(MSBuildNames))] string Type, InsightPlace Element, int Count, IReadOnlyList<string> Includes, IReadOnlyDictionary<string, string> Metadata);

/// <summary>A target and every place it is defined, the one in force first.</summary>
public sealed record InsightTarget(string Name, IReadOnlyList<InsightPlace> Defined);

/// <summary>An import element's place and the file it brought in: an SDK's implicit import names the SDK, at the place of
/// the attribute or element that names it.</summary>
public sealed record InsightImport(InsightPlace Element, string Imported, string? Sdk);

public sealed record InsightFramework(string Alias, string Name);
