namespace Passenger.Core;

/// <summary>MSBuild's names Passenger writes, each named once: what it gives the builds, servers and evaluations it starts, or
/// keeps from them (in their environment, where a property given is one MSBuild takes as the project's, or as a global
/// property), the properties and items it asks an evaluation or a question for or writes into a project or publish
/// profile, and the targets it runs.
/// Those an evaluation carries (Host's CarriedProperties) are named there. Framework-free, since the project host compiles
/// it in.</summary>
[IdentifierHome]
public static class MSBuildNames
{
    /// <summary>The salt of MSBuild's handshake with its worker nodes: a build takes up only a node left by one of the same
    /// salt.</summary>
    public const string NodeHandshakeSalt = "MSBUILDNODEHANDSHAKESALT";

    /// <summary>How long a node waits for the build that started it to connect, in milliseconds; 15 minutes where unset.</summary>
    public const string NodeConnectionTimeout = "MSBUILDNODECONNECTIONTIMEOUT";

    /// <summary>"0" keeps a build out of MSBuild's server, by MSBuild's own switch.</summary>
    public const string UseServer = "MSBUILDUSESERVER";

    /// <summary>"0" keeps a build out of MSBuild's server, by the .NET command line's switch.</summary>
    public const string CliUseServer = "DOTNET_CLI_USE_MSBUILD_SERVER";

    /// <summary>Set by dotnet test for what it runs: each worker node then holds the command's output open as its own.</summary>
    public const string EnsureStdOutForTaskProcesses = "MSBUILDENSURESTDOUTFORTASKPROCESSES";

    // Where MSBuild and its SDKs are, as a build gives them to the programs it runs (dotnet run's, dotnet test's).
    public const string ExePath = "MSBUILD_EXE_PATH";
    public const string ExtensionsPath = "MSBuildExtensionsPath";
    public const string SdksPath = "MSBuildSDKsPath";
    public const string LoadMicrosoftTargetsReadOnly = "MSBuildLoadMicrosoftTargetsReadOnly";

    // The files MSBuild's own props and targets read beside their own, wherever a project's build names one.
    public const string AfterCommonProps = "CustomAfterMicrosoftCommonProps";
    public const string BeforeCommonTargets = "CustomBeforeMicrosoftCommonTargets";
    public const string AfterCommonTargets = "CustomAfterMicrosoftCommonTargets";

    /// <summary>The folder beside the app that holds the files a build of .NET Framework's older projects is given by those.</summary>
    public const string NetFrameworkFolder = "netframework";

    /// <summary>The folder in an older project's obj its restore goes to where it names no PackageReference, by those files.</summary>
    public const string RestoredApart = "passenger";

    /// <summary>"true" lets a project that references a framework the SDK marks Windows-only restore and build off Windows
    /// (NETSDK1100).</summary>
    public const string EnableWindowsTargeting = "EnableWindowsTargeting";

    /// <summary>"true" has a restore fetch only the targeting packs of frameworks a project references itself.</summary>
    public const string DisableTransitiveFrameworkReferenceDownloads = "DisableTransitiveFrameworkReferenceDownloads";

    /// <summary>The design-time targets Razor's generator runs in, which the design-time builds are given.</summary>
    public const string RazorDesignTimeTargets = "RazorDesignTimeTargets";

    /// <summary>Set to "true", a build only reads a project: the targets that make its output pass their work over.</summary>
    public const string DesignTimeBuild = "DesignTimeBuild";

    // The solution's, which a build of it gives every project.
    public const string SolutionDir = "SolutionDir";
    public const string SolutionPath = "SolutionPath";
    public const string SolutionName = "SolutionName";
    public const string SolutionFileName = "SolutionFileName";
    public const string SolutionExt = "SolutionExt";

    /// <summary>What a build of a solution tells each project its references are mapped to, which the project's
    /// AssignProjectConfiguration gives each reference it builds: an XML list of projects by path, each with its
    /// configuration and platform.</summary>
    public const string CurrentSolutionConfigurationContents = "CurrentSolutionConfigurationContents";

    // What a project builds for, and with.
    public const string Configuration = "Configuration";
    public const string Platform = "Platform";
    public const string TargetFramework = "TargetFramework";
    public const string TargetFrameworks = "TargetFrameworks";
    public const string TargetFrameworkMoniker = "TargetFrameworkMoniker";
    public const string TargetPlatformIdentifier = "TargetPlatformIdentifier";
    public const string RuntimeIdentifier = "RuntimeIdentifier";
    public const string RuntimeIdentifiers = "RuntimeIdentifiers";
    public const string RuntimeFrameworkVersion = "RuntimeFrameworkVersion";
    public const string PlatformTarget = "PlatformTarget";

    /// <summary>The kinds a project in the format from before .NET's SDK names, as Visual Studio tells its flavours.</summary>
    public const string ProjectTypeGuids = "ProjectTypeGuids";

    public const string SelfContained = "SelfContained";
    public const string Language = "Language";
    public const string Nullable = "Nullable";

    /// <summary>Whether the SDK gives the project's C# global usings (enable, disable), its UI framework's namespaces among
    /// them, which code Passenger writes into it needs no using for.</summary>
    public const string ImplicitUsings = "ImplicitUsings";

    /// <summary>The runtime identifier of the SDK's own machine.</summary>
    public const string NETCoreSdkRuntimeIdentifier = "NETCoreSdkRuntimeIdentifier";

    /// <summary>The portable runtime identifier of the SDK's own machine ("linux-x64" of a distribution's "fedora.40-x64").</summary>
    public const string NETCoreSdkPortableRuntimeIdentifier = "NETCoreSdkPortableRuntimeIdentifier";

    /// <summary>The runtime identifier a project of none builds its apphost for.</summary>
    public const string DefaultAppHostRuntimeIdentifier = "DefaultAppHostRuntimeIdentifier";

    /// <summary>The version of the framework a project builds for, after a "v" ("v10.0").</summary>
    public const string TargetFrameworkVersion = "TargetFrameworkVersion";

    /// <summary>The kind of framework a project builds for, one of FrameworkNames' identifiers (.NETCoreApp).</summary>
    public const string TargetFrameworkIdentifier = "TargetFrameworkIdentifier";
    public const string TargetFrameworkProfile = "TargetFrameworkProfile";

    // The compiler's own: the preprocessor symbols a project defines, and its C# version.
    public const string DefineConstants = "DefineConstants";
    public const string LangVersion = "LangVersion";

    // The compiler's switches and what a build makes besides an assembly, as a project sets them.
    public const string AllowUnsafeBlocks = "AllowUnsafeBlocks";
    public const string TreatWarningsAsErrors = "TreatWarningsAsErrors";
    public const string GenerateDocumentationFile = "GenerateDocumentationFile";
    public const string ApplicationIcon = "ApplicationIcon";

    /// <summary>Visual Basic's check of every conversion ("On", "Off").</summary>
    public const string OptionStrict = "OptionStrict";

    // Who made a project's assembly and package, and what it is.
    public const string Authors = "Authors";
    public const string Company = "Company";
    public const string Description = "Description";
    public const string Copyright = "Copyright";
    public const string PackageLicenseExpression = "PackageLicenseExpression";
    public const string PackageProjectUrl = "PackageProjectUrl";

    /// <summary>The items naming the assemblies a project opens its internals to.</summary>
    public const string InternalsVisibleTo = "InternalsVisibleTo";

    // The items a project lists its files by. Compile is also the target that compiles them, after CoreCompile.
    public const string Compile = "Compile";
    public const string CoreCompile = "CoreCompile";
    public const string None = "None";
    public const string Content = "Content";
    public const string EmbeddedResource = "EmbeddedResource";
    public const string AdditionalFiles = "AdditionalFiles";
    public const string Page = "Page";
    public const string Resource = "Resource";
    public const string ApplicationDefinition = "ApplicationDefinition";
    public const string SplashScreen = "SplashScreen";
    public const string Folder = "Folder";
    public const string COMFileReference = "COMFileReference";
    public const string COMReference = "COMReference";
    public const string EntityDeploy = "EntityDeploy";

    /// <summary>The item types that are files: those a project's folder views list.</summary>
    public static IReadOnlyList<string> FileItemTypes { get; } =
        [Compile, None, Content, EmbeddedResource, AdditionalFiles, Page, Resource, ApplicationDefinition, Folder];

    // A database project's (.sqlproj): the SQL its model is built from, its scripts, its renames and its extensions' settings.
    public const string Build = "Build";
    public const string PreDeploy = "PreDeploy";
    public const string PostDeploy = "PostDeploy";
    public const string PrePlan = "PrePlan";
    public const string RefactorLog = "RefactorLog";
    public const string BuildExtensionConfiguration = "BuildExtensionConfiguration";
    public const string DeploymentExtensionConfiguration = "DeploymentExtensionConfiguration";

    /// <summary>The item types that are files in a database project alone, whose SDK declares none as such: in another
    /// project one may be anything.</summary>
    public static IReadOnlyList<string> DatabaseItemTypes { get; } =
        [Build, PreDeploy, PostDeploy, PrePlan, RefactorLog, BuildExtensionConfiguration, DeploymentExtensionConfiguration];

    // What a file item may say of itself: the file it is shown under, where it is shown, and its path made whole.
    public const string DependentUpon = "DependentUpon";

    // The custom tool an item's code is made by as it is saved, the file it last wrote and the namespace asked of it.
    public const string Generator = "Generator";
    public const string LastGenOutput = "LastGenOutput";
    public const string CustomToolNamespace = "CustomToolNamespace";
    public const string Link = "Link";
    public const string LinkBase = "LinkBase";
    public const string Visible = "Visible";
    public const string FullPath = "FullPath";

    // A namespace all of a Visual Basic project's files are read in.
    public const string Import = "Import";

    // What a project says it is to the tools that read it (a project Unity generated says Unity).
    public const string ProjectCapability = "ProjectCapability";

    // An option a project gives its runtime, which its runtimeconfig.json carries: its name and its Value.
    public const string RuntimeHostConfigurationOption = "RuntimeHostConfigurationOption";
    public const string Value = "Value";

    // What a project references: packages (every project's, or downloaded alone; their versions, under central package
    // management in PackageVersion items), projects and shared frameworks, and the frameworks the SDK knows with their
    // targeting packs.
    public const string PackageReference = "PackageReference";
    public const string GlobalPackageReference = "GlobalPackageReference";
    public const string PackageDownload = "PackageDownload";
    public const string PackageVersion = "PackageVersion";

    /// <summary>The projects a restore restores together in place of the one it is run on, separated by ';'.</summary>
    public const string RestoreGraphProjectInput = "RestoreGraphProjectInput";
    public const string RestoreUseStaticGraphEvaluation = "RestoreUseStaticGraphEvaluation";
    public const string Version = "Version";
    public const string VersionOverride = "VersionOverride";
    public const string IsImplicitlyDefined = "IsImplicitlyDefined";
    public const string ProjectReference = "ProjectReference";
    public const string FrameworkReference = "FrameworkReference";
    public const string KnownFrameworkReference = "KnownFrameworkReference";
    public const string TargetingPackName = "TargetingPackName";
    public const string TargetingPackVersion = "TargetingPackVersion";
    public const string IsWindowsOnly = "IsWindowsOnly";

    public const string ReqnrollFeatureFile = "ReqnrollFeatureFile";
    public const string ReqnrollFeatureFiles = "ReqnrollFeatureFiles";
    public const string SpecFlowFeatureFiles = "SpecFlowFeatureFiles";

    /// <summary>The item types a project's SDK declares beside the built-in ones, which its folder views list too.</summary>
    public const string AvailableItemName = "AvailableItemName";

    // An assembly referenced by its file, where it lies; whether a project reference's assembly is referenced or the
    // project only built first.
    public const string Reference = "Reference";
    public const string HintPath = "HintPath";
    public const string ReferenceOutputAssembly = "ReferenceOutputAssembly";

    /// <summary>A project reference's item type for its build's assembly in the referrer: Analyzer, for a project whose
    /// build the referrer's compiler loads as an analyzer or source generator.</summary>
    public const string OutputItemType = "OutputItemType";
    public const string Analyzer = "Analyzer";

    /// <summary>The .editorconfig files a project's compiler reads, which a design-time build lists.</summary>
    public const string EditorConfigFiles = "EditorConfigFiles";

    /// <summary>"true" for a project of tests, as the test SDKs set it.</summary>
    public const string IsTestProject = "IsTestProject";

    // Where a project is and what its build makes.
    public const string ProjectDir = "ProjectDir";
    public const string AssemblyName = "AssemblyName";
    public const string OutputType = "OutputType";
    public const string UseWindowsForms = "UseWindowsForms";
    public const string UseWPF = "UseWPF";
    public const string UseArtifactsOutput = "UseArtifactsOutput";
    public const string ArtifactsPath = "ArtifactsPath";
    public const string OutputPath = "OutputPath";
    public const string TargetDir = "TargetDir";
    public const string TargetFileName = "TargetFileName";
    public const string ProjectDepsFileName = "ProjectDepsFileName";
    public const string ProjectRuntimeConfigFileName = "ProjectRuntimeConfigFileName";
    public const string IntermediateOutputPath = "IntermediateOutputPath";
    public const string BaseIntermediateOutputPath = "BaseIntermediateOutputPath";

    /// <summary>Where Microsoft.Extensions.ApiDescription.Server writes a build's OpenAPI documents.</summary>
    public const string OpenApiDocumentsDirectory = "OpenApiDocumentsDirectory";

    /// <summary>The Design assembly a project names for dotnet ef in place of EF Core's.</summary>
    public const string DesignAssembly = "DesignAssembly";

    /// <summary>The program dotnet run starts.</summary>
    public const string RunCommand = "RunCommand";

    /// <summary>The version of Godot.NET.Sdk a Godot project builds with, as the SDK sets it.</summary>
    public const string GodotSdkVersion = "PackageVersion_Godot_NET_Sdk";

    /// <summary>The arguments dotnet run gives it (StartArguments' too).</summary>
    public const string RunArguments = "RunArguments";

    /// <summary>Where dotnet run runs it (StartWorkingDirectory's when the project sets only that).</summary>
    public const string RunWorkingDirectory = "RunWorkingDirectory";

    /// <summary>The run settings file a test project names.</summary>
    public const string RunSettingsFilePath = "RunSettingsFilePath";

    // A project's container (Docker's and the .NET SDK's), beside those CarriedProperties holds.
    public const string DockerfileBuildArguments = "DockerfileBuildArguments";
    public const string DockerfileRunArguments = "DockerfileRunArguments";
    public const string DockerfileTag = "DockerfileTag";
    public const string ContainerPort = "ContainerPort";
    public const string ContainerImageTag = "ContainerImageTag";

    /// <summary>The registry an SDK container's image is pushed to; none for the engine on this machine.</summary>
    public const string ContainerRegistry = "ContainerRegistry";

    /// <summary>The engine on this machine an SDK container's image is loaded into, by its CLI (Docker, Podman); with none
    /// named, the SDK takes the first it finds, Apple's or WSL's own before either.</summary>
    public const string LocalRegistry = "LocalRegistry";

    /// <summary>An SDK container's several tags, the one tag's place where it has more than one.</summary>
    public const string ContainerImageTags = "ContainerImageTags";

    /// <summary>The runtime an SDK container is made for, and the several of an image of more than one platform.</summary>
    public const string ContainerRuntimeIdentifier = "ContainerRuntimeIdentifier";
    public const string ContainerRuntimeIdentifiers = "ContainerRuntimeIdentifiers";

    // A Docker Compose project's (.dcproj).
    public const string DockerComposeBaseFilePath = "DockerComposeBaseFilePath";
    public const string AdditionalComposeFilePaths = "AdditionalComposeFilePaths";
    public const string DockerServiceName = "DockerServiceName";
    public const string DockerServiceUrl = "DockerServiceUrl";
    public const string DockerLaunchAction = "DockerLaunchAction";
    public const string DockerLaunchBrowser = "DockerLaunchBrowser";
    public const string DockerComposeProjectName = "DockerComposeProjectName";

    /// <summary>Whether a program's build lets its runtime call startup hooks (<see cref="RuntimeSwitches.StartupHooks"/>).</summary>
    public const string StartupHookSupport = "StartupHookSupport";

    // A publish and its profile's (.pubxml).
    public const string PublishProfile = "PublishProfile";
    public const string LastUsedBuildConfiguration = "LastUsedBuildConfiguration";
    public const string PublishSelfContained = "PublishSelfContained";
    public const string PublishSingleFile = "PublishSingleFile";
    public const string PublishReadyToRun = "PublishReadyToRun";
    public const string PublishTrimmed = "PublishTrimmed";
    public const string DeleteExistingFiles = "DeleteExistingFiles";

    /// <summary>The file Passenger's targets write what they published of an older project in (src/Passenger.NetFramework).</summary>
    public const string PassengerPublishedList = "PassengerPublishedList";
    public const string PublishAot = "PublishAot";

    // What gives an assembly its strong name.
    public const string SignAssembly = "SignAssembly";
    public const string AssemblyOriginatorKeyFile = "AssemblyOriginatorKeyFile";

    // What signs an application ClickOnce installs, and its version.
    public const string SignManifests = "SignManifests";
    public const string ManifestKeyFile = "ManifestKeyFile";
    public const string ManifestCertificateThumbprint = "ManifestCertificateThumbprint";
    public const string ApplicationVersion = "ApplicationVersion";
    public const string ApplicationRevision = "ApplicationRevision";

    /// <summary>"true" where System.Text.Json may still work out types as it runs, which trimming and native AOT turn off.</summary>
    public const string JsonReflection = "JsonSerializerIsReflectionEnabledByDefault";

    /// <summary>"true" for a library whose author holds it to native AOT, and so what it references.</summary>
    public const string IsAotCompatible = "IsAotCompatible";

    /// <summary>"true" where trimming is an SDK's own doing, as Blazor WebAssembly's, and its warnings are nobody's to mend.</summary>
    public const string SuppressTrimAnalysisWarnings = "SuppressTrimAnalysisWarnings";
    public const string PublishDir = "PublishDir";
    public const string PublishUrl = "PublishUrl";
    public const string WebPublishMethod = "WebPublishMethod";
    public const string PublishProtocol = "PublishProtocol";
    public const string PublishProvider = "PublishProvider";

    /// <summary>"true" tells a project's evaluation it is a publish's, as dotnet publish says.</summary>
    public const string IsPublishing = "_IsPublishing";

    /// <summary>The kind of target a profile publishes to, as Visual Studio writes it ("Folder").</summary>
    public const string PublishTargetId = "_TargetId";

    /// <summary>The target that publishes a project as a container image, into the engine.</summary>
    public const string PublishContainer = "PublishContainer";

    /// <summary>The target that works out the SDK container's base image, after which ContainerBaseImage holds it.</summary>
    public const string ComputeContainerBaseImage = "ComputeContainerBaseImage";

    /// <summary>The targets that make a web app's static web assets made by its build again, its scoped CSS's bundle among
    /// them, with no compile.</summary>
    public const string GenerateComputedBuildStaticWebAssets = "GenerateComputedBuildStaticWebAssets";
    public const string ResolveReferencedProjectsStaticWebAssets = "ResolveReferencedProjectsStaticWebAssets";

    /// <summary>The target that restores a project's packages.</summary>
    public const string Restore = "Restore";

    // WPF's markup compilation at design time, and the target a build runs it after, which resolves the references.
    public const string DesignTimeMarkupCompilation = "DesignTimeMarkupCompilation";
    public const string ResolveReferences = "ResolveReferences";

    // The targets that write a .resx's strongly typed class (its item's StronglyTypedLanguage), its file then a Compile item.
    public const string PrepareResourceNames = "PrepareResourceNames";
    public const string ResGen = "ResGen";
    public const string StronglyTypedLanguage = "StronglyTypedLanguage";

    // What names a .resx's class file: the name its item gives it, else the resources file MSBuild makes of the .resx.
    public const string StronglyTypedFileName = "StronglyTypedFileName";
    public const string ManifestResourceName = "ManifestResourceName";

    /// <summary>"true" has a question's evaluation pass over the restore's assets, which it reads nothing of.</summary>
    public const string SkipResolvePackageAssets = "SkipResolvePackageAssets";

    /// <summary>The SDK's task that reads a restore's assets for a build, logging again the errors and warnings NuGet wrote
    /// into them (each by NuGet's code, NU…).</summary>
    public const string ResolvePackageAssets = "ResolvePackageAssets";

    /// <summary>The version of the platform a project builds for (37.0 of net11.0-android, its own where the framework names none).</summary>
    public const string TargetPlatformVersion = "TargetPlatformVersion";

    /// <summary>The SDK's target naming the workloads a project's frameworks need that the .NET it builds with lacks.</summary>
    public const string GetRequiredWorkloads = "_GetRequiredWorkloads";

    // A mobile workload's: the device a run takes, its listing of devices, an app's install there and how it starts.
    public const string Device = "Device";
    public const string Devices = "Devices";
    public const string ComputeAvailableDevices = "ComputeAvailableDevices";
    public const string DeployToDevice = "DeployToDevice";
    public const string ComputeRunArguments = "ComputeRunArguments";

    // The Android workload's: the Android SDK and JDK it builds with, the SDK's tools, what an app needs installed and its installer.
    public const string AndroidSdkDirectory = "AndroidSdkDirectory";
    public const string JavaSdkDirectory = "JavaSdkDirectory";
    public const string JavaSdkVersion = "JavaSdkVersion";
    public const string AdbToolPath = "AdbToolPath";
    public const string EmulatorToolPath = "EmulatorToolPath";
    public const string GetAndroidDependencies = "GetAndroidDependencies";
    public const string AndroidDependency = "AndroidDependency";
    public const string JavaDependency = "JavaDependency";
    public const string InstallAndroidDependencies = "InstallAndroidDependencies";
    public const string AndroidInstallJavaDependencies = "AndroidInstallJavaDependencies";
    public const string AcceptAndroidSdkLicenses = "AcceptAndroidSDKLicenses";

    // An installed Android app's start, as the workload's ComputeRunArguments leaves it.
    public const string AndroidPackage = "_AndroidPackage";
    public const string AndroidLaunchActivity = "AndroidLaunchActivity";
    public const string AndroidInstrumentation = "AndroidInstrumentation";

    // The Apple workloads' check of the Xcode they build with: its developer folder and SDK version.
    public const string DetectSdkLocations = "_DetectSdkLocations";
    public const string SdkDevPath = "_SdkDevPath";
    public const string SdkVersion = "_SdkVersion";

    // The Apple workloads' reading of an app's project: the Info.plist it takes and those laid over it, the least version
    // of the platform the project builds for and the least its workload builds for, whether the workload checks the app's
    // scene manifest, and whether the project makes an app's bundle, an app extension's being none.
    public const string DetectAppManifest = "_DetectAppManifest";
    public const string AppBundleManifest = "AppBundleManifest";
    public const string PartialAppManifest = "PartialAppManifest";
    public const string SupportedOSPlatformVersion = "SupportedOSPlatformVersion";
    public const string MinSupportedOSPlatformVersion = "MinSupportedOSPlatformVersion";
    public const string ValidateSceneManifest = "ValidateSceneManifest";
    public const string CanOutputAppBundle = "_CanOutputAppBundle";
    public const string IsAppExtension = "IsAppExtension";

    /// <summary>The Apple workload's own folder, whose Versions.plist maps Mac Catalyst's versions to macOS's.</summary>
    public const string XamarinSdkRootDirectory = "_XamarinSdkRootDirectory";

    /// <summary>The least Android API the Android workload builds an app for.</summary>
    public const string AndroidMinimumSupportedApiLevel = "AndroidMinimumSupportedApiLevel";

    // A project of .NET MAUI's, and the namespace its own code is written in.
    public const string UseMaui = "UseMaui";
    public const string RootNamespace = "RootNamespace";

    /// <summary>"true" in a project whose XAML is WinUI's, the Windows App SDK's.</summary>
    public const string UseWinUI = "UseWinUI";

    /// <summary>How a Windows App SDK app is packaged: "MSIX" (registered and started as a package), "None" (run as a plain
    /// program).</summary>
    public const string WindowsPackageType = "WindowsPackageType";

    /// <summary>"true" where a Windows App SDK project's build lays out its MSIX package (its .build.appxrecipe).</summary>
    public const string EnableMsixTooling = "EnableMsixTooling";

    /// <summary>The <see cref="WindowsPackageType"/> of an app that runs unpackaged.</summary>
    public const string Unpackaged = "None";

    // The folders a MAUI project takes each Apple head's files from, which its package sets where the project does not.
    public const string PlatformsProjectFolder = "PlatformsProjectFolder";
    public const string IosProjectFolder = "iOSProjectFolder";
    public const string MacCatalystProjectFolder = "MacCatalystProjectFolder";

    // An Apple app's bundle as the Apple workloads name it (_GenerateBundleName), setting its folder.
    public const string GenerateBundleName = "_GenerateBundleName";
    public const string AppBundleDir = "AppBundleDir";

    // The Apple workloads' trimming of an app's build, which a project sets as MtouchLink and its build reads as _LinkMode:
    // None leaves every assembly whole.
    public const string MtouchLink = "MtouchLink";
    public const string LinkMode = "_LinkMode";
}
