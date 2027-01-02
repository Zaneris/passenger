using System.Xml.Linq;
using Passenger.Core;
using Passenger.Host;
using Passenger.Text;

namespace Passenger.Workspace;

public sealed partial class ClassicConversion
{
    /// <summary>The properties a build's output depends on, which an evaluation is asked for: one the project writes goes where
    /// the SDK gives the same value in every build, and each is the same once converted (<see cref="Differs"/>).</summary>
    public static IReadOnlyList<string> Kept { get; } =
    [
        MSBuildNames.AssemblyName, MSBuildNames.RootNamespace, MSBuildNames.OutputType, MSBuildNames.OutputPath, MSBuildNames.PlatformTarget, "Prefer32Bit", MSBuildNames.AllowUnsafeBlocks,
        "CheckForOverflowUnderflow", "Optimize", "DebugSymbols", "DebugType", MSBuildNames.DefineConstants, MSBuildNames.SignAssembly, "DelaySign", MSBuildNames.AssemblyOriginatorKeyFile,
        "StartupObject", MSBuildNames.ApplicationIcon, "ApplicationManifest", "Win32Resource", "NoWin32Manifest", "DocumentationFile", MSBuildNames.LangVersion, "NoStdLib", MSBuildNames.TreatWarningsAsErrors,
        "WarningsAsErrors", "WarningLevel", "BaseAddress", "FileAlignment", "HighEntropyVA", "SubsystemVersion", "ErrorReport", "Deterministic",
        "GenerateSerializationAssemblies", "NoConfig", "RemoveIntegerChecks",
    ];

    /// <summary>What an evaluation is asked for: those kept, and whether the folder's packages are managed centrally.</summary>
    public static IReadOnlyList<string> Asked { get; } = [.. Kept, CarriedProperties.ManagePackageVersionsCentrally];

    /// <summary>What Visual Studio kept in the file for itself, or NuGet for packages.config: no build reads any of it.</summary>
    private static readonly HashSet<string> Unread = new(StringComparer.Ordinal)
    {
        "ProjectGuid", "ProjectTypeGuids", "ProductVersion", "SchemaVersion", "FileUpgradeFlags", "OldToolsVersion", "UpgradeBackupLocation", "UseVSHostingProcess",
        "NuGetPackageImportStamp", "RestorePackages", "ExpressionBlendVersion", MSBuildNames.TargetFrameworkProfile, MSBuildNames.TargetFrameworkIdentifier, "AppDesignerFolder",
        "CodeAnalysisIgnoreBuiltInRules", "CodeAnalysisIgnoreBuiltInRuleSets", "CodeAnalysisFailOnMissingRules", "CodeAnalysisRuleDirectories", "CodeAnalysisRuleSetDirectories",
        "CodeAnalysisLogFile", "CodeAnalysisUseTypeNameInSuppression", "CodeAnalysisModuleSuppressionsFile", "DefaultClientScript", "DefaultHTMLPageLayout", "DefaultTargetSchema",
        "TestProjectType", "IsCodedUITest", "RegisterForComInterop", "TargetFrameworkSubset",
    };

    /// <summary>ClickOnce's settings as Visual Studio writes them into a project the first time its publishing is looked at.</summary>
    private static readonly Dictionary<string, string> ClickOnce = new(StringComparer.Ordinal)
    {
        [MSBuildNames.PublishUrl] = @"publish\", ["Install"] = "true", ["InstallFrom"] = "Disk", ["UpdateEnabled"] = "false", ["UpdateMode"] = "Foreground", ["UpdateInterval"] = "7",
        ["UpdateIntervalUnits"] = "Days", ["UpdatePeriodically"] = "false", ["UpdateRequired"] = "false", ["MapFileExtensions"] = "true", ["ApplicationRevision"] = "0",
        ["ApplicationVersion"] = "1.0.0.%2a", ["IsWebBootstrapper"] = "false", ["UseApplicationTrust"] = "false", ["BootstrapperEnabled"] = "true",
        ["GenerateManifests"] = "false", ["SignManifests"] = "false", ["PublishWizardCompleted"] = "false",
    };

    private void Properties()
    {
        ownSymbols = NamesNewSymbol();
        List<XElement> written = [.. project.PropertyGroups.SelectMany(g => g.Elements())];
        XElement? framework = written.LastOrDefault(p => p.Name.LocalName == MSBuildNames.TargetFrameworkVersion);
        List<XElement> publishing = [.. written.Where(p => ClickOnce.ContainsKey(p.Name.LocalName))];
        ClickOnceSettings(publishing);
        foreach (IGrouping<string, XElement> named in written.Except(publishing).Where(p => !gone.Contains(p)).GroupBy(p => p.Name.LocalName, StringComparer.Ordinal))
        {
            switch (named.Key)
            {
                case MSBuildNames.TargetFrameworkVersion:
                    gone.UnionWith(named.Where(p => p != framework));
                    edits.Add(xml.Replacing(framework!, $"<{MSBuildNames.TargetFramework}>{Short(input.Framework)}{(OfClient ? "-client" : string.Empty)}</{MSBuildNames.TargetFramework}>"));
                    break;
                case MSBuildNames.Configuration or MSBuildNames.Platform:
                    foreach (XElement property in named)
                    {
                        ByDefault(property);
                    }
                    break;
                case MSBuildNames.OutputType:
                    // The SDK's own is a library, whatever the empty project was given.
                    if (named.All(ByBuild) && input.Now.All(n => n.Properties[MSBuildNames.OutputType].Equals("Library", StringComparison.OrdinalIgnoreCase)))
                    {
                        gone.UnionWith(named);
                    }
                    break;
                case "CodeAnalysisRuleSet":
                    // Visual Studio's own sets, which it names by their file alone; one a property leads to, as $(SolutionDir) does, is the project's.
                    gone.UnionWith(named.Where(p => p.Value.Trim() is { Length: > 0 } rules && ProjectItems.PathOf(input.Folder, rules) is { } file && !input.Exists(file.Path)));
                    break;
                case var name when Unread.Contains(name) && !Reads(name):
                    gone.UnionWith(named);
                    break;
                case "DebugType" when input.Now.All(n => n.Properties["DebugType"] is "full" or "pdbonly") && named.All(ByBuild):
                    // One for every build, as the two write the same symbols, which the SDK would write as portable ones.
                    gone.UnionWith(named);
                    added.Add(("DebugType", "full", null));
                    break;
                case MSBuildNames.DefineConstants when ownSymbols:
                    break;
                case var name when Kept.Contains(name) && named.All(ByBuild) && !Reads(name) && !input.Now.Where((n, i) => !Same(name, n.Properties[name], input.Bare[i].Properties[name])).Any():
                    gone.UnionWith(named);
                    break;
            }
        }
        added.InsertRange(0, OfConversion());
        if (input.Wanted is { Count: > 0 } wanted)
        {
            added.AddRange(wanted);
        }
        IReadOnlyList<(string Configuration, string Platform)> builds = project.Builds;
        if (builds.Select(b => b.Configuration).Distinct().Except(["Debug", "Release"]).Any())
        {
            added.Add(("Configurations", string.Join(';', builds.Select(b => b.Configuration).Distinct()), null));
        }
        if (builds.Select(b => b.Platform).Distinct().Except(["AnyCPU"]).Any())
        {
            added.Add(("Platforms", string.Join(';', builds.Select(b => b.Platform).Distinct()), null));
        }
    }

    /// <summary>What the conversion itself has a project of the SDK say, where the SDK's own way would make another program:
    /// its attributes stay AssemblyInfo.cs's, its output stays where it was, and a form's resources keep their names.</summary>
    private IEnumerable<(string Name, string Value, string? Condition)> OfConversion()
    {
        if (UsesForms(input.Framework, input.Now[0]))
        {
            yield return (MSBuildNames.UseWindowsForms, "true", null);
        }
        if (UsesWpf(input.Framework, input.Text, input.Now[0]))
        {
            yield return (MSBuildNames.UseWPF, "true", null);
        }
        yield return ("GenerateAssemblyInfo", "false", null);
        yield return ("AppendTargetFrameworkToOutputPath", "false", null);
        if (convention)
        {
            yield return ("EmbeddedResourceUseDependentUponConvention", "true", null);
        }
        if (Pictures > 0)
        {
            yield return ("GenerateResourceUsePreserializedResources", "true", null);
        }
        if (project.Property("Deterministic") is null && compiled.Any(f => input.Read(f) is { } code && FloatingVersion().IsMatch(code)))
        {
            yield return ("Deterministic", "false", null);
        }
        if (ownSymbols)
        {
            yield return ("DisableImplicitFrameworkDefines", "true", null);
            yield return ("DisableImplicitConfigurationDefines", "true", null);
        }
        if (leftOut.Count > 0)
        {
            yield return ("DefaultItemExcludes", "$(DefaultItemExcludes);" + string.Join(';', leftOut), null);
        }
        if (listed)
        {
            yield return (CarriedProperties.EnableDefaultCompileItems, "false", null);
        }
        if (pagesListed)
        {
            yield return ("EnableDefaultPageItems", "false", null);
        }
        if (ownApplication)
        {
            yield return ("EnableDefaultApplicationDefinition", "false", null);
        }
    }

    /// <summary>Whether the project defines its symbols alone.</summary>
    private bool ownSymbols;

    /// <summary>Whether the SDK's own symbols would build other code than now: the code asks for one (NET48, NETFRAMEWORK,
    /// RELEASE) the project never defined, or a build of it is without DEBUG where the SDK defines it.</summary>
    private bool NamesNewSymbol()
    {
        HashSet<string> defined = [.. input.Now.SelectMany(n => Symbols(n.Properties[MSBuildNames.DefineConstants]))];
        HashSet<string> given = [.. input.Bare.SelectMany(b => Symbols(b.Properties[MSBuildNames.DefineConstants]))];
        return input.Now.Where((n, i) => Symbols(input.Bare[i].Properties[MSBuildNames.DefineConstants]).Contains("DEBUG") && !Symbols(n.Properties[MSBuildNames.DefineConstants]).Contains("DEBUG")).Any()
            || compiled.Any(f => input.Read(f) is { } code && Directives().Matches(code)
            .SelectMany(d => d.Groups["symbol"].Captures.Select(c => c.Value))
            .Any(s => !defined.Contains(s) && (s == "NETFRAMEWORK" || given.Contains(s) || SdkSymbol().IsMatch(s))));
    }

    /// <summary>A Configuration or Platform the project takes where none is given: it goes where the SDK takes the same,
    /// else it is taken in place of the SDK's, which has set its own by then.</summary>
    private void ByDefault(XElement property)
    {
        string name = property.Name.LocalName;
        string sdks = name == MSBuildNames.Configuration ? "Debug" : "AnyCPU";
        if (!ProjectItems.Conditioned(property) || ProjectItems.Conditioned(property.Parent!))
        {
            return;
        }
        if (property.Value.Trim() == sdks)
        {
            gone.Add(property);
            return;
        }
        edits.Add(xml.Replacing(property, $"<{name} Condition=\"'$({name})' == '' Or '$({name})' == '{sdks}'\">{XmlEntities.Encode(property.Value.Trim())}</{name}>"));
    }

    /// <summary>Whether it targets 4.0's client profile, the one profile the SDK builds for.</summary>
    private bool OfClient => input.Framework == "4.0" && project.Property(MSBuildNames.TargetFrameworkProfile) is { Value: var profile } && profile.Equals("Client", StringComparison.OrdinalIgnoreCase);

    /// <summary>The first of ClickOnce's settings a person set; null where all are as Visual Studio first writes them.</summary>
    private static XElement? SetIn(List<XElement> publishing) => publishing.FirstOrDefault(p => !string.Equals(ClickOnce[p.Name.LocalName], p.Value.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether the converted project still says how ClickOnce publishes it.</summary>
    private bool PublishesByClickOnce => project.PropertyGroups.SelectMany(g => g.Elements()).Where(p => ClickOnce.ContainsKey(p.Name.LocalName)).ToList() is { Count: > 0 } publishing
        && (SetIn(publishing) is not null || !choices.Takes(input.Project, ClickOnceChange, true));

    private void ClickOnceSettings(List<XElement> publishing)
    {
        XElement? own = SetIn(publishing);
        List<XElement> bootstrappers = [.. project.Items.Where(i => ClassicProject.Is(i, "BootstrapperPackage"))];
        if (own is not null)
        {
            notes.Add(new PlannedNote(input.Project, ClassicProject.LineOf(own), ConversionWords.ClickOnceKept));
            List<XElement> manifests = [.. publishing.Where(p => p.Name.LocalName is "GenerateManifests" or "SignManifests" && p.Value.Trim().Equals("true", StringComparison.OrdinalIgnoreCase))];
            bool turnsOff = choices.Takes(input.Project, ClickOnceChange, true);
            if (manifests.Count > 0)
            {
                changes.Add(new PlannedChange(ClickOnceChange, ConversionWords.ManifestsOff, ConversionWords.ManifestsOffWhy, Optional: true, Chosen: turnsOff));
            }
            if (turnsOff)
            {
                edits.AddRange(manifests.Select(p => xml.Replacing(p, $"<{p.Name.LocalName}>false</{p.Name.LocalName}>")));
            }
            return;
        }
        if (publishing.Count + bootstrappers.Count == 0)
        {
            return;
        }
        bool drops = choices.Takes(input.Project, ClickOnceChange, true);
        changes.Add(new PlannedChange(ClickOnceChange, ConversionWords.PublishSettings, Optional: true, Chosen: drops));
        if (drops)
        {
            gone.UnionWith(publishing);
            gone.UnionWith(bootstrappers);
        }
    }

    /// <summary>Whether an element holds in every build, or by its configuration and platform alone.</summary>
    private static bool ByBuild(XElement property) => property.AncestorsAndSelf().Select(e => (string?)e.Attribute("Condition")).OfType<string>()
        .All(c => !OtherProperty().IsMatch(c));

    /// <summary>Whether something that stays reads a property, but the property itself.</summary>
    private bool Reads(string name) => project.Root.Descendants().Where(e => e.Name.LocalName != name && !gone.Contains(e))
        .Any(e => e.Attributes().Select(a => a.Value).Concat(e.HasElements ? [] : [e.Value]).Any(v => v.Contains($"$({name})", StringComparison.OrdinalIgnoreCase)));

    /// <summary>Whether two evaluations give a property the same meaning; one that gives it no value takes the default either
    /// way. Symbols are compared as a set, a path by its parts, and both older kinds of symbols as one.</summary>
    internal static bool Same(string name, string now, string then) => name == MSBuildNames.DefineConstants ? SameSymbols(now, then) : now.Length == 0 || name switch
    {
        MSBuildNames.OutputPath or "DocumentationFile" or MSBuildNames.AssemblyOriginatorKeyFile or MSBuildNames.ApplicationIcon or "ApplicationManifest" =>
            now.Replace('\\', '/').TrimEnd('/').Equals(then.Replace('\\', '/').TrimEnd('/'), StringComparison.Ordinal),
        "DebugType" => Older(now) == Older(then),
        "ErrorReport" => true,
        // Names a program is known by: guitar.exe is another file than Guitar.exe to Linux, and to who looks for it.
        MSBuildNames.AssemblyName or MSBuildNames.RootNamespace or "StartupObject" => now == then,
        MSBuildNames.PlatformTarget => now.Equals(then, StringComparison.OrdinalIgnoreCase) || (then.Length == 0 && now.Equals("AnyCPU", StringComparison.OrdinalIgnoreCase)),
        _ => now.Equals(then, StringComparison.OrdinalIgnoreCase) || (then.Length == 0 && now.Equals("false", StringComparison.OrdinalIgnoreCase)),
    };

    /// <summary>Whether two sets of symbols build the same code; a configuration's own name (RELEASE), which the SDK defines
    /// besides, builds the same unless the code asks for it (<see cref="NamesNewSymbol"/>).</summary>
    private static bool SameSymbols(string now, string then)
    {
        HashSet<string> had = [.. Symbols(now)];
        string[] has = Symbols(then);
        return had.IsSubsetOf(has) && has.Except(had).All(s => s is not ("DEBUG" or "TRACE"));
    }

    private static string Older(string symbols) => symbols.Equals("pdbonly", StringComparison.OrdinalIgnoreCase) ? "full" : symbols.ToLowerInvariant();

    private static string[] Symbols(string written) => written.Split([';', ',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>What a converted project's builds would work from that isn't as before (<see cref="Converted"/>'s promise),
    /// the first by name; null where nothing is. The properties to write so that it holds are the ones a project left to
    /// Visual Studio's defaults (<paramref name="wanted"/>), empty where that can't mend it.</summary>
    public static string? Differs(ConversionInput input, IReadOnlyList<ProjectMakes> then, out IReadOnlyList<(string Name, string Value, string? Condition)> wanted)
    {
        List<(string, string, string?)> mended = [];
        string? first = null;
        IReadOnlyList<(string Configuration, string Platform)> builds = ClassicProject.Read(input.Text)!.Builds;
        // Passenger's own build files say NoStdLib of a project whose restore has run: only one that writes it itself means it.
        foreach (string name in Kept.Where(k => k != "NoStdLib" || input.Text.Contains("<NoStdLib", StringComparison.Ordinal)))
        {
            List<int> unlike = [.. Enumerable.Range(0, builds.Count).Where(i => !Same(name, input.Now[i].Properties[name], then[i].Properties[name]))];
            if (unlike.Count == 0)
            {
                continue;
            }
            first ??= name;
            bool alike = unlike.Count == builds.Count && unlike.Select(i => input.Now[i].Properties[name]).Distinct().Count() == 1;
            mended.AddRange(alike ? [(name, input.Now[0].Properties[name], null)]
                : unlike.Select(i => (name, input.Now[i].Properties[name], (string?)$"'$({MSBuildNames.Configuration})|$({MSBuildNames.Platform})' == '{builds[i].Configuration}|{builds[i].Platform}'")));
        }
        wanted = mended;
        foreach (string type in (string[])[MSBuildNames.Compile, MSBuildNames.EmbeddedResource, MSBuildNames.ProjectReference, .. OfWpf, .. UsesWpf(input.Framework, input.Text, input.Now[0]) ? [MSBuildNames.Content] : (string[])[]])
        {
            for (int i = 0; i < builds.Count; i++)
            {
                if (!Alike(input.Now[i], then[i], type))
                {
                    wanted = [];
                    return type;
                }
            }
        }
        return first;
    }

    /// <summary>Whether two evaluations hold the same files of a type, none twice where it was once, which the SDK refuses, and each
    /// resource named the same in the assembly.</summary>
    internal static bool Alike(ProjectMakes now, ProjectMakes then, string type)
    {
        Dictionary<string, MadeItem> theirs = new(PathNames.Comparer);
        bool twice = false;
        foreach (MadeItem item in then.Items.Where(i => i.Type == type))
        {
            twice |= !theirs.TryAdd(item.Path, item);
        }
        if (twice && now.Items.Where(i => i.Type == type).GroupBy(i => i.Path, PathNames.Comparer).All(g => g.Count() == 1))
        {
            return false;
        }
        HashSet<string> own = new(now.Items.Where(i => i.Type == type).Select(i => i.Path), PathNames.Comparer);
        return own.SetEquals(theirs.Keys) && ((type != MSBuildNames.EmbeddedResource && !OfWpf.Contains(type)) || now.Items.Where(i => i.Type == type).All(i => theirs[i.Path] is var other
            && i["LogicalName"] == other["LogicalName"] && i[MSBuildNames.Link] == other[MSBuildNames.Link] && Named(i) == Named(other)));
    }

    /// <summary>The C# file whose first type names a resource: the one it depends on, else, by the SDK's convention, the one
    /// beside it.</summary>
    private static string Named(MadeItem resource) => resource.Path.EndsWith(".resx", StringComparison.OrdinalIgnoreCase) && resource[MSBuildNames.DependentUpon] is { Length: > 0 } on
        && !on.Equals(Path.GetFileName(BesideOf(resource.Path)), StringComparison.OrdinalIgnoreCase) ? on : string.Empty;
}
