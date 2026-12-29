using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>A C# project file of the format from before .NET's SDK, as Visual Studio wrote it for .NET Framework: every
/// file listed, its build brought in by an Import of C#'s targets. Read from its text alone: the configurations and
/// platforms its conditions name, the import its build comes from, and what in it only Visual Studio's build can do.</summary>
public sealed partial class ClassicProject
{
    private const string WpfKind = "{60DC8134-EBA5-43B8-BCC9-BB4BC16C2548}";

    /// <summary>The kinds ProjectTypeGuids name that the .NET SDK builds: C#, a test project and WPF.</summary>
    private static readonly HashSet<string> PlainKinds = new(StringComparer.OrdinalIgnoreCase)
        { "{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}", "{3AC096D0-A1C2-E12C-1390-A8335801FDAB}", WpfKind };

    /// <summary>The kinds that are web apps for IIS, or their websites.</summary>
    private static readonly HashSet<string> WebKinds = new(StringComparer.OrdinalIgnoreCase)
    {
        "{349C5851-65DF-11DA-9384-00065B846F21}", "{E24C65DC-7377-472B-9ABA-BC803B73C61A}", "{F85E285D-A4E0-4152-9332-AB1D724D3325}",
        "{E3E379DF-F4C6-4180-9B81-6769533ABE47}", "{E53F8FEA-EAE0-44A6-8774-FFD645390401}", "{603C0E0B-DB56-11DC-BE95-000D561079B0}",
        "{8BB2217D-0F2D-49D1-97BC-3654ED321F3B}",
    };

    private ClassicProject(XmlText xml) => Xml = xml;

    internal XmlText Xml { get; }

    internal XElement Root => Xml.Root;

    /// <summary>A project file's text read as one of the classic format; null for any other: one of the SDK, one of another
    /// language or tool, or no XML.</summary>
    public static ClassicProject? Read(string text)
    {
        try
        {
            ClassicProject read = new(new XmlText(text));
            return read.Root.Name.LocalName == "Project" && !read.NamesSdk && read.Build is not null ? read : null;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private bool NamesSdk => Root.Attribute("Sdk") is not null || Root.Elements().Any(e => e.Name.LocalName == "Sdk" || e.Attribute("Sdk") is not null);

    /// <summary>The Import that brings in C#'s build.</summary>
    internal XElement? Build => Imports.FirstOrDefault(i => FileOf(i).Equals("Microsoft.CSharp.targets", StringComparison.OrdinalIgnoreCase));

    /// <summary>The Import of what every project's build begins with, which newer ones have at their top.</summary>
    internal XElement? Common => Imports.FirstOrDefault(i => FileOf(i).Equals("Microsoft.Common.props", StringComparison.OrdinalIgnoreCase));

    internal IEnumerable<XElement> Imports => Root.Elements().Where(e => Is(e, "Import"));

    /// <summary>The project's own property groups, in no Choose or target.</summary>
    internal IEnumerable<XElement> PropertyGroups => Root.Elements().Where(e => Is(e, "PropertyGroup"));

    /// <summary>The items of the project's own item groups, in no Choose or target.</summary>
    internal IEnumerable<XElement> Items => Root.Elements().Where(ProjectItems.IsItemGroup).SelectMany(g => g.Elements());

    internal static bool Is(XElement element, string name) => element.Name.LocalName == name;

    internal static string Include(XElement item) => ((string?)item.Attribute("Include") ?? string.Empty).Trim();

    internal static int LineOf(XElement element) => ((IXmlLineInfo)element).LineNumber;

    /// <summary>The name of the file an Import takes, whatever properties its folder is written with.</summary>
    internal static string FileOf(XElement import) => ((string?)import.Attribute("Project") ?? string.Empty).Split('\\', '/')[^1].Trim();

    /// <summary>The last value the project's groups give a property whatever is built, with its element; null where none does.</summary>
    internal (string Value, XElement At)? Property(string name) =>
        PropertyGroups.Where(g => !ProjectItems.Conditioned(g)).SelectMany(g => g.Elements()).LastOrDefault(p => Is(p, name) && !ProjectItems.Conditioned(p)) is { } set
            ? (set.Value.Trim(), set) : null;

    /// <summary>Each configuration and platform its conditions name, in its order; Debug and Release of AnyCPU where they
    /// name none.</summary>
    public IReadOnlyList<(string Configuration, string Platform)> Builds
    {
        get
        {
            List<(string, string)> named = [];
            foreach (string condition in Root.Descendants().Select(e => (string?)e.Attribute("Condition")).OfType<string>())
            {
                foreach (Match pair in BuildIn().Matches(condition))
                {
                    named.Add((pair.Groups["configuration"].Value, pair.Groups["platform"].Value));
                }
            }
            return named.Count > 0 ? [.. named.Distinct()] : [("Debug", "AnyCPU"), ("Release", "AnyCPU")];
        }
    }

    /// <summary>Why the project can't be converted as its text alone says, with the line that says it: what builds it, or a
    /// step of its build, comes only with Visual Studio. Null where nothing does.</summary>
    internal (Words Why, int Line)? OnlyVisualStudios()
    {
        if (Property("ProjectTypeGuids") is { Value.Length: > 0 } kinds)
        {
            string[] named = ItemPaths.Parts(kinds.Value);
            Words? kind = named.Any(WebKinds.Contains) ? ConversionWords.LeftWeb
                : named.All(PlainKinds.Contains) ? null : ConversionWords.LeftKind;
            if (kind is not null)
            {
                return (kind, LineOf(kinds.At));
            }
        }
        foreach (XElement import in Imports.Where(i => i != Build && i != Common))
        {
            string file = FileOf(import);
            string from = (string?)import.Attribute("Project") ?? string.Empty;
            if (file.StartsWith("Microsoft.Web", StringComparison.OrdinalIgnoreCase))
            {
                return (ConversionWords.LeftWeb, LineOf(import));
            }
            if (OfVisualStudio().IsMatch(from) && !IsTestTools(import) && !IsWpfs(import))
            {
                return (ConversionWords.LeftImport(file), LineOf(import));
            }
        }
        foreach (XElement item in Root.Descendants().Where(ItemPlaced))
        {
            Words? why = item.Name.LocalName switch
            {
                // A workflow's XAML, which another compiler than WPF's makes.
                "XamlAppDef" => ConversionWords.LeftKind,
                MSBuildNames.COMReference => ConversionWords.LeftCom(Include(item)),
                MSBuildNames.EntityDeploy => ConversionWords.LeftModel(Include(item)),
                _ => null,
            };
            if (why is not null)
            {
                return (why, LineOf(item));
            }
        }
        return Turned("RegisterForComInterop") is { } registers ? (ConversionWords.LeftComRegistration, LineOf(registers))
            // An app run in a browser, published as nothing else builds.
            : Turned("HostInBrowser") is { } browser ? (ConversionWords.LeftKind, LineOf(browser)) : null;

        XElement? Turned(string name) => Root.Descendants().FirstOrDefault(e => Is(e, name) && e.Value.Trim().Equals("true", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Whether it says that it is a WPF project.</summary>
    internal bool IsWpf => Property("ProjectTypeGuids") is { } kinds && ItemPaths.Parts(kinds.Value).Contains(WpfKind, StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether an Import is of WPF's own build, which C#'s brings from .NET Framework 3.5 on.</summary>
    internal static bool IsWpfs(XElement import) => FileOf(import).Equals("Microsoft.WinFX.targets", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether an Import is of Visual Studio's own tests' targets, which a project takes only where they are there.</summary>
    internal static bool IsTestTools(XElement import) =>
        FileOf(import).Equals("Microsoft.TestTools.targets", StringComparison.OrdinalIgnoreCase) && ProjectItems.Conditioned(import);

    private static bool ItemPlaced(XElement element) => element.Parent is { } group && ProjectItems.IsItemGroup(group);

    [GeneratedRegex(@"'\$\(Configuration\)\s*\|\s*\$\(Platform\)'\s*==\s*'(?<configuration>[^'|]+)\|(?<platform>[^'|]+)'", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BuildIn();

    [GeneratedRegex(@"\$\((MSBuildExtensionsPath(32|64)?|VSToolsPath|MSBuildToolsPath|MSBuildBinPath|DevEnvDir|VSINSTALLDIR)\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OfVisualStudio();
}
