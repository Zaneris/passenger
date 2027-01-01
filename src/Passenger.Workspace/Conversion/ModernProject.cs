using System.Globalization;
using System.Xml.Linq;
using Passenger.Core;
using Passenger.Host;
using Passenger.Text;

namespace Passenger.Workspace;

/// <summary>A package a project references: at a version, moved to another, or gone (<see cref="To"/> null), as what it moves to
/// has it already.</summary>
public sealed record MovedPackage(string Id, string From, string? To);

/// <summary>A project of the SDK's format on .NET Framework, or on a .NET older than <see cref="First"/>, written for modern .NET, by changes of its text: its target framework,
/// its packages, and the settings and references that meant something on .NET Framework alone. Everything else stays.</summary>
public static class ModernProject
{
    /// <summary>The first .NET a project moves to: what Passenger's Windows Forms for macOS and Linux is built for.</summary>
    public const int First = 10;

    /// <summary>What says nothing on modern .NET, or says there what the SDK does by itself.</summary>
    private static readonly HashSet<string> Framework = new(StringComparer.Ordinal)
    {
        "Prefer32Bit", "AutoGenerateBindingRedirects", "GenerateBindingRedirectsOutputType", "EmbeddedResourceUseDependentUponConvention", "GenerateResourceUsePreserializedResources",
        "FileAlignment", "NoStdLib", "HighEntropyVA", "SubsystemVersion",
    };

    /// <summary>What the SDK says of an assembly by itself, of a project that gives none of it: AssemblyInfo.cs says it instead, and what that leaves unsaid stays so, as Windows
    /// Forms names the folder of a person's settings by it.</summary>
    private static readonly string[] SaidOfAssembly = ["Company", "Configuration", "FileVersion", "InformationalVersion", "Product", "Title", "Version"];

    /// <summary>What the SDK says of it beside that where a project in its format gives it, itself or in a Directory.Build.props: AssemblyInfo.cs may say it too, and said
    /// twice it doesn't compile.</summary>
    private static readonly string[] SaidWhereGiven = ["AssemblyCopyright", "AssemblyDescription", "AssemblyTrademark", "NeutralResourcesLanguage"];

    /// <summary>Whether a .NET is supported long: each even release, for three years from the November it comes in.</summary>
    public static bool IsLongTerm(int major) => major % 2 == 0;

    /// <summary>Whether Microsoft still supports a .NET on a day: three years from the November it comes in where that is long, else two.</summary>
    public static bool IsSupported(int major, DateTime day) => day < new DateTime(2015 + major + (IsLongTerm(major) ? 3 : 2), 11, 1);

    /// <summary>Whether a project on one target framework alone moves from it: .NET Framework's, or a .NET's older than <see cref="First"/> for no system but Windows.</summary>
    public static bool Moves(string framework) => FrameworkNames.IsNetFramework(framework.Split('-')[0])
        || (FrameworkNames.Major(framework) < First && FrameworkNames.PlatformOf(framework) is null or "windows");

    /// <summary>The .NET releases an SDK builds for that a project may move to, those whose missing types are known, the one to offer first at the front: the newest
    /// supported long and still so on a day, then the others, newest first.</summary>
    public static IReadOnlyList<int> Offered(int sdk, DateTime today)
    {
        List<int> each = [.. Enumerable.Range(First, Math.Max(sdk - First + 1, 0)).Where(ModernTypes.Knows).Reverse()];
        int? lasting = each.Where(m => IsLongTerm(m) && IsSupported(m, today)).Select(m => (int?)m).FirstOrDefault();
        return lasting is { } first ? [first, .. each.Where(m => m != first)] : each;
    }

    /// <summary>A release's number as a target framework, a symbol or a file's name writes it.</summary>
    public static string Said(int major) => major.ToString(CultureInfo.InvariantCulture);

    /// <summary>A release as a person reads it: .NET 10.</summary>
    public static Words Release(int major) => Words.Code($".NET {Said(major)}");

    /// <summary>The target framework a project moves to: Windows' own where it uses Windows Forms or what else is Windows' (<paramref name="forms"/>).</summary>
    /// <param name="from">The framework it leaves, whose Windows version, where it names one, it keeps.</param>
    public static string TargetOf(int major, bool forms, string from = "") =>
        $"net{Said(major)}.0{(!FrameworkNames.IsNetFramework(from.Split('-')[0]) && from.IndexOf('-') is > 0 and var at ? from[at..] : forms ? "-windows" : string.Empty)}";

    /// <summary>The one framework a project moves from, as its text says; null for a project that doesn't move.</summary>
    public static string? From(string text) => Read(text)?.Framework;

    /// <summary>A framework a project leaves, as a person reads it: .NET Framework, .NET 8, .NET Core 3.1.</summary>
    public static Words Left(string framework) => Words.Code(FrameworkNames.VersionOf(framework) is not { } version ? ".NET Framework"
        : version.Major < 5 ? $".NET Core {version.ToString(2)}" : $".NET {Said(version.Major)}");

    /// <summary>The project's text read, and its one target framework where it moves from that (<see cref="Moves"/>); null for any other project.</summary>
    internal static (XmlText Xml, XElement At, string Framework)? Read(string text)
    {
        try
        {
            XmlText xml = new(text);
            return Properties(xml).Where(p => p.Name.LocalName is MSBuildNames.TargetFramework or MSBuildNames.TargetFrameworks).ToList() is [{ } only]
                && !ProjectItems.Conditioned(only) && !ProjectItems.Conditioned(only.Parent!) && only.Value.Trim() is var framework
                && Moves(framework) ? (xml, only, framework) : null;
        }
        catch (System.Xml.XmlException)
        {
            return null;
        }
    }

    /// <summary>The first COM component a project refers to, which is there on Windows alone; null where it refers to none.</summary>
    public static string? ComComponent(string text) => ComReference(text)?.Name;

    /// <summary>That component with its line, from 1.</summary>
    internal static (string Name, int Line)? ComReference(string text)
    {
        try
        {
            return new XmlText(text).Root.Descendants().FirstOrDefault(e => e.Name.LocalName is MSBuildNames.COMReference or MSBuildNames.COMFileReference && e.Parent is { } group && ProjectItems.IsItemGroup(group)) is { } item
                ? (ClassicProject.Include(item), ClassicProject.LineOf(item)) : null;
        }
        catch (System.Xml.XmlException)
        {
            return null;
        }
    }

    /// <summary>The first line, from 1, on which something but its TargetFramework names the framework a project leaves (a
    /// condition, a path), which says something only a person knows how to say of the new one; null where nothing does.</summary>
    public static int? NamedAgain(string text) => Read(text) is not { } read ? null : read.Xml.Root.DescendantsAndSelf().Where(e => e != read.At && e.Name.LocalName is not MSBuildNames.DefineConstants)
        .FirstOrDefault(e => e.Attributes().Select(a => a.Value).Concat(e.HasElements ? [] : [e.Value]).Any(v => v.Contains(MSBuildNames.TargetFramework, StringComparison.Ordinal) || v.Contains(read.Framework, StringComparison.OrdinalIgnoreCase))) is { } at
            ? ClassicProject.LineOf(at) : null;

    /// <summary>The project's text on another framework, with its packages moved and those added, Windows Forms' own references
    /// brought in where it uses them without having said so.</summary>
    public static string Written(string text, string target, bool forms, bool wpf, IReadOnlyList<MovedPackage> moves, IReadOnlyList<(string Id, string Version)> added)
    {
        (XmlText xml, XElement at, string from) = Read(text) ?? throw new ArgumentException("not one framework's project", nameof(text));
        bool isFramework = FrameworkNames.VersionOf(from) is null;
        List<(int, int, string)> edits = [xml.Replacing(at, $"<{MSBuildNames.TargetFramework}>{target}</{MSBuildNames.TargetFramework}>")];
        edits.AddRange(Properties(xml).Where(p => isFramework && (Framework.Contains(p.Name.LocalName) || (p.Name.LocalName == "DebugType" && p.Value.Trim() is "full" or "pdbonly"))).Select(p => xml.Removing(p)));
        // Among the attributes the SDK writes is that the app is Windows' own, without which every use of Windows Forms is warned of (CA1416).
        if (FrameworkNames.PlatformOf(target) is not null && Properties(xml).FirstOrDefault(p => p.Name.LocalName == "GenerateAssemblyInfo" && p.Value.Trim().Equals("false", StringComparison.OrdinalIgnoreCase) && !ProjectItems.Conditioned(p)) is { Parent: { } group } written)
        {
            IEnumerable<string> own = [.. SaidOfAssembly.Select(each => "Assembly" + each), .. isFramework ? [] : SaidWhereGiven];
            edits.Add(xml.Replacing(written, string.Join(xml.NewLine + xml.IndentIn(group), own.Select(each => $"<Generate{each}Attribute>false</Generate{each}Attribute>"))));
        }
        foreach (XElement item in xml.Root.Elements().Where(ProjectItems.IsItemGroup).SelectMany(g => g.Elements()))
        {
            string include = ClassicProject.Include(item);
            if (isFramework && item.Name.LocalName == MSBuildNames.Reference && (ProjectItems.Value(item, MSBuildNames.HintPath) is not { } hint || FrameworkAssemblies.IsOwnFile(include.Split(',', 2)[0].Trim(), hint)) && !AssemblyFiles.Is(include) && FrameworkAssemblies.Holds(include.Split(',', 2)[0].Trim()))
            {
                edits.Add(xml.Removing(item));
            }
            else if (item.Name.LocalName == MSBuildNames.PackageReference && moves.FirstOrDefault(m => m.Id.Equals(include, StringComparison.OrdinalIgnoreCase)) is { } move)
            {
                if (move.To is null)
                {
                    edits.Add(xml.Removing(item));
                }
                else if (Version(xml, item) is { } version)
                {
                    edits.Add((version.Start, version.Length, XmlEntities.Encode(move.To, '"')));
                }
            }
        }
        xml.Apply(edits);
        foreach (string uses in (string[])[.. wpf ? [MSBuildNames.UseWPF] : (string[])[], .. forms ? [MSBuildNames.UseWindowsForms] : (string[])[]])
        {
            if (!Properties(xml).Any(p => p.Name.LocalName == uses))
            {
                xml.After(Properties(xml).First(p => p.Name.LocalName == MSBuildNames.TargetFramework), $"<{uses}>true</{uses}>");
            }
        }
        foreach ((string id, string version) in added)
        {
            string element = $"<{MSBuildNames.PackageReference} Include=\"{XmlEntities.Encode(id, '"')}\" {MSBuildNames.Version}=\"{XmlEntities.Encode(version, '"')}\" />";
            if (xml.Root.Elements().Where(ProjectItems.IsItemGroup).SelectMany(g => g.Elements()).LastOrDefault(i => i.Name.LocalName == MSBuildNames.PackageReference && ProjectItems.Unconditioned(i)) is { } last)
            {
                xml.After(last, element);
            }
            else
            {
                string outer = xml.IndentIn(xml.Root);
                XElement? targets = xml.Root.Elements().FirstOrDefault(e => e.Name.LocalName == "Import" && (string?)e.Attribute("Project") == "Sdk.targets");
                xml.After(xml.Root.Elements().Last(g => g.Name.LocalName == "PropertyGroup" && (targets is null || g.IsBefore(targets))),
                    $"<ItemGroup>{xml.NewLine}{outer}{xml.Unit}{element}{xml.NewLine}{outer}</ItemGroup>");
            }
        }
        xml.RemoveEmptyGroups();
        return xml.Text;
    }

    /// <summary>The packages a project's own file references with a version, in its order.</summary>
    public static IReadOnlyList<(string Id, string Version, int Line)> Packages(string text)
    {
        XmlText xml = new(text);
        return [.. xml.Root.Elements().Where(ProjectItems.IsItemGroup).SelectMany(g => g.Elements()).Where(i => i.Name.LocalName == MSBuildNames.PackageReference)
            .Select(i => (Id: ClassicProject.Include(i), Version: Version(xml, i) is { } at ? XmlEntities.Decode(xml.Written(at)).Trim() : string.Empty, Line: ClassicProject.LineOf(i))).Where(p => p.Id.Length > 0)];
    }

    private static (int Start, int Length)? Version(XmlText xml, XElement item) =>
        xml.ValueOf(item, MSBuildNames.Version) ?? xml.ValueOf(item, MSBuildNames.VersionOverride)
            ?? (item.Elements().FirstOrDefault(e => e.Name.LocalName is MSBuildNames.Version or MSBuildNames.VersionOverride) is { } inner ? xml.InnerOf(inner) : null);

    private static IEnumerable<XElement> Properties(XmlText xml) => xml.Root.Elements().Where(e => e.Name.LocalName == "PropertyGroup").SelectMany(g => g.Elements());
}
