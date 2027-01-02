using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Passenger.Core;
using Passenger.Host;
using Passenger.Text;

namespace Passenger.Workspace;

/// <summary>A classic project's file written in the .NET SDK's format, still for .NET Framework, by changes of its text: what the
/// SDK gives by itself goes, as an evaluation of an empty project in its place says it (<see cref="ConversionInput.Bare"/>);
/// what differs stays as written, or is written so that a build works from the same files, resources, references and settings
/// as before, which <see cref="Differs"/> then holds the converted text to. What it isn't sure of leaves the project whole.</summary>
public sealed partial class ClassicConversion
{
    /// <summary>The package that builds pictures and other objects in .resx files without Visual Studio, its version and the
    /// first .NET Framework it serves.</summary>
    public const string PicturesPackage = "System.Resources.Extensions";

    public const string PicturesVersion = "11.0.1";

    /// <summary>Its last version for .NET Framework 4.6.1.</summary>
    internal const string PicturesVersionBefore = "6.0.0";

    /// <summary>The id of the change that adds the package pictures are built with.</summary>
    internal const string PicturesChange = "pictures";

    private static readonly Version CurrentPictures = new(4, 6, 2);

    /// <summary>The first .NET Framework whose .resx files the .NET SDK builds at all.</summary>
    public static Version ResourcesFrom { get; } = new(4, 0);

    /// <summary>The first .NET Framework a WPF project is converted for: what is older nobody has tried with the SDK's own WPF compiler.</summary>
    public static Version WpfFrom { get; } = new(4, 5);

    /// <summary>The .NET Framework a WPF project has to move to; null where it stays.</summary>
    public static Version? WpfNeeds(Version framework) => framework < WpfFrom ? CurrentPictures : null;

    /// <summary>The .NET Framework a project has to move to for the pictures in its .resx files; null where it builds them.</summary>
    public static Version? PicturesNeed(Version framework) => framework < new Version(4, 6, 1) ? CurrentPictures : null;

    private string Extensions => Version.Parse(input.Framework) < CurrentPictures ? PicturesVersionBefore : PicturesVersion;

    /// <summary>The id of the change dropping ClickOnce's untouched settings, which may be left out.</summary>
    public const string ClickOnceChange = "clickonce";

    private readonly ConversionInput input;
    private readonly ClassicProject project;
    private readonly PlanChoices choices;
    private readonly XmlText xml;
    private readonly HashSet<XElement> gone = [];
    private readonly List<(int Start, int Length, string With)> edits = [];
    private readonly List<(string Name, string Value, string? Condition)> added = [];
    private readonly List<PlannedChange> changes = [];
    private readonly List<PlannedNote> notes = [];
    private IReadOnlyList<ClassicPackage> packages = [];

    private ClassicConversion(ConversionInput input, ClassicProject project, PlanChoices choices)
    {
        this.input = input;
        this.project = project;
        this.choices = choices;
        xml = project.Xml;
    }

    /// <summary>The project of the SDK's format that brings nothing of its own but its framework and kind: what it evaluates
    /// to is what the SDK gives a converted one by itself.</summary>
    public static string Bare(string framework, string outputType, bool forms, bool wpf) =>
        $"""
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>{Short(framework)}</TargetFramework>
            <OutputType>{XmlEntities.Encode(outputType)}</OutputType>
            <UseWindowsForms>{(forms ? "true" : "false")}</UseWindowsForms>
            <UseWPF>{(wpf ? "true" : "false")}</UseWPF>
            <AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath>
          </PropertyGroup>
        </Project>
        """;

    /// <summary>A .NET Framework version as a target framework names it: net472 of 4.7.2.</summary>
    public static string Short(string version) => "net" + version.Replace(".", string.Empty, StringComparison.Ordinal);

    /// <summary>The version TargetFrameworkVersion writes (v4.7.2), without its v; null where it isn't one.</summary>
    public static string? VersionOf(string written) => Version.TryParse(written.Trim().TrimStart('v', 'V'), out Version? version) && version.Major is >= 2 and <= 4
        ? written.Trim().TrimStart('v', 'V') : null;

    /// <summary>Whether the SDK's Windows Forms support serves a project's framework and the project uses Windows Forms.</summary>
    public static bool UsesForms(string framework, ProjectMakes now) =>
        Version.Parse(framework) >= new Version(3, 0) && now.Items.Any(i => i.Type == MSBuildNames.Reference && NameOf(i.Include).Equals("System.Windows.Forms", StringComparison.OrdinalIgnoreCase));

    /// <summary>The same of WPF, which a project uses that says so or has XAML, a resource or a splash screen of WPF's.</summary>
    public static bool UsesWpf(string framework, string text, ProjectMakes now) => Version.Parse(framework) >= new Version(3, 0)
        && (now.Items.Any(i => OfWpf.Contains(i.Type)) || ClassicProject.Read(text)?.IsWpf == true);

    public static Converted Of(ConversionInput input, PlanChoices choices) => ClassicProject.Read(input.Text) is { } project
        ? new ClassicConversion(input, project, choices).Convert()
        : throw new ArgumentException("not a classic project", nameof(input));

    private Converted Convert()
    {
        string before = xml.Text;
        if (project.OnlyVisualStudios() is { } visualStudios)
        {
            return Converted.LeftWhole(visualStudios.Why, visualStudios.Line);
        }
        if (input.Read(input.PackagesFile) is { } packaged)
        {
            if (ClassicPackages.Read(packaged) is not { } read)
            {
                return Converted.LeftWhole(ConversionWords.LeftUnread(Words.Verbatim(ClassicPackages.FileName)), null);
            }
            packages = read;
        }
        if ((Signing() ?? Intermediate()) is { } stays)
        {
            return stays;
        }
        if (Imports() is { } imported)
        {
            return imported;
        }
        if (Items() is { } listedWrong)
        {
            return listedWrong;
        }
        bool ownSteps = OwnSteps();
        Properties();
        if (PackagePaths() is { } package)
        {
            return package;
        }
        Written(ownSteps);
        string text = xml.Text;
        if (packages.Count > 0)
        {
            changes.Insert(0, new PlannedChange("packages", ConversionWords.PackagesMoved(packages.Count)));
        }
        if (Pictures > 0)
        {
            changes.Add(new PlannedChange(PicturesChange, ConversionWords.PicturesPackage(package: PicturesPackage, version: Extensions), Clauses.Then(ConversionWords.PicturesPackageWhy(Pictures), ConversionWords.PicturesPackageFiles)));
        }
        changes.Insert(0, new PlannedChange(ProjectChange, Rewritten(input.Project, before, text)));
        return new Converted(text, changes, notes, packages.Count > 0);
    }

    /// <summary>The id of the change that is the project file in the SDK's format.</summary>
    private const string ProjectChange = "project";

    private static Words Rewritten(string project, string before, string after) => ConversionWords.ProjectRewritten(before: Lines(before), file: Path.GetFileName(project), after: Lines(after));

    private static int Lines(string text) => text.AsSpan().TrimEnd().Count('\n') + 1;

    /// <summary>A plan whose converted project file says how many lines it is written with, as what comes after the conversion takes lines from it and adds some.</summary>
    internal static ProjectPlan Counted(ProjectPlan plan) =>
        plan.Changes.Any(change => change.Id == ProjectChange) && plan.Writes.FirstOrDefault(write => PathNames.Same(write.Path, plan.Project)) is { Before: { } before, After: { } after }
            ? plan with { Changes = [.. plan.Changes.Select(change => change.Id == ProjectChange ? change with { What = Rewritten(plan.Project, before, after) } : change)] } : plan;

    /// <summary>A program signed with a .pfx, which the .NET SDK doesn't sign with.</summary>
    private Converted? Signing() => project.Root.Descendants().Any(e => ClassicProject.Is(e, MSBuildNames.SignAssembly) && e.Value.Trim().Equals("true", StringComparison.OrdinalIgnoreCase))
        && project.Root.Descendants().FirstOrDefault(e => ClassicProject.Is(e, MSBuildNames.AssemblyOriginatorKeyFile) && e.Value.Trim().EndsWith(".pfx", StringComparison.OrdinalIgnoreCase)) is { } key
            ? Converted.LeftWhole(ConversionWords.LeftKey(Words.Verbatim(key.Value.Trim())), ClassicProject.LineOf(key)) : null;

    /// <summary>A folder of its own for what a build makes on the way, which the SDK reads before the project says it.</summary>
    private Converted? Intermediate()
    {
        foreach (XElement property in project.PropertyGroups.SelectMany(g => g.Elements()).Where(p => ClassicProject.Is(p, MSBuildNames.BaseIntermediateOutputPath)))
        {
            if (property.Value.Trim().TrimEnd('\\', '/') != "obj")
            {
                return Converted.LeftWhole(ConversionWords.LeftDiffers(MSBuildNames.BaseIntermediateOutputPath), ClassicProject.LineOf(property));
            }
            gone.Add(property);
        }
        return null;
    }

    /// <summary>What an Import brought that the SDK or a package reference brings now goes; one of the packages folder's
    /// that packages.config doesn't list stays and is caught by <see cref="PackagePaths"/>.</summary>
    private Converted? Imports()
    {
        foreach (XElement import in project.Imports)
        {
            string from = (string?)import.Attribute("Project") ?? string.Empty;
            if (ClassicProject.IsTestTools(import) || ClassicProject.IsWpfs(import) || ClassicProject.FileOf(import).Equals("NuGet.targets", StringComparison.OrdinalIgnoreCase) || OfPackage(from) is not null)
            {
                gone.Add(import);
            }
        }
        foreach (XElement target in project.Root.Elements().Where(e => ClassicProject.Is(e, "Target")))
        {
            string name = (string?)target.Attribute("Name") ?? string.Empty;
            if (name == "EnsureNuGetPackageBuildImports")
            {
                gone.Add(target);
            }
            else if (input.Bare[0].Targets.Contains(name, StringComparer.OrdinalIgnoreCase) && !Overridable.Contains(name))
            {
                return Converted.LeftWhole(ConversionWords.LeftTarget(name), ClassicProject.LineOf(target));
            }
        }
        return null;
    }

    /// <summary>The empty targets C#'s build leaves for a project to fill, which one written after the build's import does.</summary>
    private static readonly HashSet<string> Overridable = new(StringComparer.OrdinalIgnoreCase)
    {
        "BeforeBuild", "AfterBuild", "BeforeRebuild", "AfterRebuild", "BeforeClean", "AfterClean", "BeforePublish", "AfterPublish", "BeforeCompile", "AfterCompile",
        "BeforeResolveReferences", "AfterResolveReferences", "BeforeResGen", "AfterResGen",
    };

    /// <summary>Whether something of the project's own follows the import of its build and reads or fills what that import
    /// set (an event's $(TargetDir), a target): it then stays there, the SDK imported around it by name.</summary>
    private bool OwnSteps()
    {
        XElement build = project.Build!;
        bool own = false;
        foreach (XElement after in build.ElementsAfterSelf().Where(e => !gone.Contains(e)))
        {
            own |= after.Name.LocalName switch
            {
                "PropertyGroup" => after.Elements().Any(p => p.Value.Trim().Length > 0 || p.HasElements),
                "ItemGroup" or "ProjectExtensions" => false,
                _ => true,
            };
        }
        foreach (XElement step in project.PropertyGroups.SelectMany(g => g.Elements()).Where(p => p.Name.LocalName is "PreBuildEvent" or "PostBuildEvent"))
        {
            if (step.Value.Trim().Length == 0)
            {
                gone.Add(step);
            }
            else if (WindowsCommand().IsMatch(step.Value))
            {
                notes.Add(new PlannedNote(input.Project, ClassicProject.LineOf(step), ConversionWords.EventForWindows));
            }
        }
        return own;
    }

    /// <summary>Anything left that names a package's place in the packages folder, which a machine that restores the
    /// converted project no longer fills.</summary>
    private Converted? PackagePaths()
    {
        foreach (XElement element in project.Root.Descendants().Where(e => !e.AncestorsAndSelf().Any(gone.Contains)))
        {
            foreach (string written in element.Attributes().Select(a => a.Value).Concat(element.HasElements ? [] : [element.Value]))
            {
                if (OfPackage(written) is { } named)
                {
                    return Converted.LeftWhole(ConversionWords.LeftPackagePath(Words.Verbatim(named)), ClassicProject.LineOf(element));
                }
            }
        }
        return null;
    }

    /// <summary>The part of a value that names a package of packages.config in a packages folder (packages\Id.1.2.3); null
    /// where it names none.</summary>
    private string? OfPackage(string value)
    {
        foreach (ClassicPackage package in packages)
        {
            string folder = $"{package.Id}.{package.Version}";
            int at = value.IndexOf(folder, StringComparison.OrdinalIgnoreCase);
            if (at > 0 && value[at - 1] is '\\' or '/' && (at + folder.Length == value.Length || value[at + folder.Length] is '\\' or '/'))
            {
                return folder;
            }
        }
        return null;
    }

    /// <summary>The text with every change made: what goes taken out, what is added put where the project's first
    /// properties are, its groups left empty gone, and the SDK named at its top, or imported by name around its own steps.</summary>
    private void Written(bool ownSteps)
    {
        const string sdk = "Microsoft.NET.Sdk";
        XElement build = project.Build!;
        if (ownSteps)
        {
            edits.Add(xml.Replacing(build, $"<Import Project=\"Sdk.targets\" Sdk=\"{sdk}\" />"));
        }
        else
        {
            gone.Add(build);
        }
        if (project.Common is { } common)
        {
            gone.Add(common);
        }
        edits.AddRange(gone.Where(e => !e.Ancestors().Any(gone.Contains)).Select(e => xml.Removing(e)));
        xml.Apply(edits);
        XElement first = project.PropertyGroups.First(g => g.Elements().Any(p => ClassicProject.Is(p, MSBuildNames.TargetFramework)));
        XElement framework = first.Elements().First(p => ClassicProject.Is(p, MSBuildNames.TargetFramework));
        if (added.Count > 0)
        {
            string between = xml.NewLine + xml.IndentIn(first);
            string properties = string.Join(between, added.Select(p =>
                $"<{p.Name}{(p.Condition is { } when ? $" Condition=\"{when}\"" : string.Empty)}>{XmlEntities.Encode(p.Value)}</{p.Name}>"));
            xml.After(framework, properties);
        }
        if (packages.Count > 0 || Pictures > 0)
        {
            References();
        }
        xml.RemoveEmptyGroups();
        if (ownSteps)
        {
            xml.Before(project.Root.Elements().First(), $"<Import Project=\"Sdk.props\" Sdk=\"{sdk}\" />");
        }
        string text = TemplateAdvice().Replace(xml.Text, string.Empty);
        text = Declaration().Replace(text, string.Empty);
        string opened = string.Concat(project.Root.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.LocalName is not "ToolsVersion"
                && !(a.Name.LocalName == "DefaultTargets" && a.Value == "Build"))
            .Select(a => $" {a.Name.LocalName}=\"{XmlEntities.Encode(a.Value, '"')}\""));
        xml.Apply([(0, xml.Text.Length, Opening().Replace(text, _ => $"<Project{(ownSteps ? string.Empty : $" Sdk=\"{sdk}\"")}{opened}>", 1))]);
    }

    /// <summary>The package references written after the project's properties, in packages.config's order.</summary>
    private void References()
    {
        bool central = input.Bare[0].Properties.GetValueOrDefault(CarriedProperties.ManagePackageVersionsCentrally)?.Equals("true", StringComparison.OrdinalIgnoreCase) == true;
        string version = central ? MSBuildNames.VersionOverride : MSBuildNames.Version;
        if (Pictures > 0)
        {
            packages = [.. packages.Select(Raised)];
        }
        List<string> lines = [.. packages.Select(p => $"<PackageReference Include=\"{XmlEntities.Encode(p.Id, '"')}\" {version}=\"{XmlEntities.Encode(p.Version, '"')}\"{(p.Development ? " PrivateAssets=\"all\"" : string.Empty)} />")];
        if (Pictures > 0 && !packages.Any(p => p.Id.Equals(PicturesPackage, StringComparison.OrdinalIgnoreCase)))
        {
            lines.Add($"<PackageReference Include=\"{PicturesPackage}\" {version}=\"{Extensions}\" />");
        }
        string outer = xml.IndentIn(project.Root);
        StringBuilder group = new("<ItemGroup>");
        foreach (string line in lines)
        {
            group.Append(xml.NewLine).Append(outer).Append(xml.Unit).Append(line);
        }
        group.Append(xml.NewLine).Append(outer).Append("</ItemGroup>");
        XElement? targets = project.Imports.FirstOrDefault(i => (string?)i.Attribute("Project") == "Sdk.targets");
        XElement last = project.PropertyGroups.Last(g => targets is null || g.IsBefore(targets));
        xml.After(last, group.ToString());
    }

    /// <summary>What the package that builds pictures brings with it on .NET Framework, at the least versions it takes.</summary>
    private static readonly Dictionary<string, string> Brought = new(StringComparer.OrdinalIgnoreCase)
    {
        [PicturesPackage] = PicturesVersion, ["System.Formats.Nrbf"] = PicturesVersion, ["System.Reflection.Metadata"] = PicturesVersion, ["System.Collections.Immutable"] = PicturesVersion,
        ["System.Memory"] = "4.6.3", ["System.Buffers"] = "4.6.1", ["System.Numerics.Vectors"] = "4.6.1", ["System.Runtime.CompilerServices.Unsafe"] = "6.1.2",
        ["Microsoft.Bcl.HashCode"] = "6.0.0", ["System.ValueTuple"] = "4.6.2",
    };

    private static readonly Dictionary<string, string> BroughtBefore = new(StringComparer.OrdinalIgnoreCase)
    {
        [PicturesPackage] = PicturesVersionBefore, ["System.Memory"] = "4.5.4", ["System.Buffers"] = "4.5.1", ["System.Numerics.Vectors"] = "4.5.0",
        ["System.Runtime.CompilerServices.Unsafe"] = "4.5.3",
    };

    /// <summary>A package at the version the one that builds pictures needs of it, where the project had an older: a restore
    /// refuses the older beside it.</summary>
    private ClassicPackage Raised(ClassicPackage package)
    {
        if (!(Extensions == PicturesVersion ? Brought : BroughtBefore).TryGetValue(package.Id, out string? least) || VersionOrder.Instance.Compare(package.Version, least) >= 0)
        {
            return package;
        }
        changes.Add(new PlannedChange($"package {package.Id}", ConversionWords.PackageRaised(package: package.Id, from: package.Version, to: least), ConversionWords.PackageRaisedWhy(PicturesPackage)));
        return package with { Version = least };
    }

    /// <summary>An assembly's name of what a Reference includes: System.Xml of "System.Xml, Version=4.0.0.0".</summary>
    private static string NameOf(string include) => include.Split(',', 2)[0].Trim();

    [GeneratedRegex(@"[ \t]*<!--\s*To modify your build process, add your task inside one of the targets below.*?-->[ \t]*(\r?\n)?", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex TemplateAdvice();

    [GeneratedRegex(@"\A\uFEFF?<\?xml[^>]*\?>\s*", RegexOptions.CultureInvariant)]
    private static partial Regex Declaration();

    [GeneratedRegex(@"<Project\b(?:[^>""']|""[^""]*""|'[^']*')*>", RegexOptions.CultureInvariant)]
    private static partial Regex Opening();

    [GeneratedRegex(@"(?im)^\s*@?(call|copy|xcopy|robocopy|del|erase|move|ren|rd|rmdir|if\s+(not\s+)?(exist|errorlevel|/i|\$\(|"")|start|echo\s+off|set\s)\b|\.(exe|bat|cmd)\b|%\w+%", RegexOptions.CultureInvariant)]
    private static partial Regex WindowsCommand();
}
