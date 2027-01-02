using System.Xml.Linq;
using Passenger.Core;
using Passenger.Host;
using Passenger.Text;

namespace Passenger.Workspace;

/// <summary>A library of a package for one framework: where it lies in the package ("lib/net45/Some.dll") and its full name.</summary>
public sealed record ClassicLibrary(string Path, string FullName);

/// <summary>What a package gives a project of the format from before the SDK, for the project's framework: its libraries, .NET
/// Framework's own it needs, the MSBuild files its build reads, before the project's text and after, and its analyzers.</summary>
public sealed record ClassicContents(ClassicPackage Package, IReadOnlyList<ClassicLibrary> Libraries, IReadOnlyList<string> Frameworks,
    IReadOnlyList<string> Props, IReadOnlyList<string> Targets, IReadOnlyList<string> Analyzers);

/// <summary>What packages.config keeps in a project of the format from before the SDK, written into its files as NuGet writes it
/// in Visual Studio: the list, and in the project file the references with their hint paths, the imports of the packages' MSBuild
/// files with a check that each is there, and the analyzers. Every other character of each file is as it was.</summary>
public static class ClassicPackageEdits
{
    private const string Checks = "EnsureNuGetPackageBuildImports";

    /// <summary>The list with these packages in it, each at its version for the framework, in the order of their names, and
    /// without those <paramref name="gone"/>; null for text that reads as no list.</summary>
    public static string? WithListed(string text, IReadOnlyList<ClassicPackage> put, IReadOnlyCollection<string> gone, string framework)
    {
        if (ClassicPackages.Read(text) is null)
        {
            return null;
        }
        XmlText xml = new(text);
        while (Of(gone.Contains) is { } leaving)
        {
            xml.Remove(leaving);
        }
        foreach (ClassicPackage package in put)
        {
            if (Of(id => id.Equals(package.Id, StringComparison.OrdinalIgnoreCase)) is { } listed)
            {
                xml.SetAttribute(listed, "version", package.Version);
                xml.SetAttribute(Of(id => id.Equals(package.Id, StringComparison.OrdinalIgnoreCase))!, "targetFramework", framework);
                continue;
            }
            string line = $"<package id=\"{XmlEntities.Encode(package.Id, '"')}\" version=\"{XmlEntities.Encode(package.Version, '"')}\" targetFramework=\"{framework}\"{(package.Development ? " developmentDependency=\"true\"" : string.Empty)} />";
            if (Of(id => string.Compare(id, package.Id, StringComparison.OrdinalIgnoreCase) > 0) is { } next)
            {
                xml.Before(next, line);
            }
            else
            {
                xml.Append(xml.Root, line, ownLine: true);
            }
        }
        return xml.Text;

        XElement? Of(Func<string, bool> named) => xml.Root.Elements().FirstOrDefault(e => e.Name.LocalName == "package" && (string?)e.Attribute("id") is { } id && named(id));
    }

    /// <summary>A project file with what these packages give it and without what those <paramref name="gone"/> gave, each named as
    /// its folder is ("Some.Package.1.2.3"); <paramref name="packages"/> is the packages folder as the project writes it
    /// ("..\packages"). Null for text that reads as no project.</summary>
    public static string? WithPackages(string text, string packages, IReadOnlyList<ClassicContents> put, IReadOnlyCollection<string> gone)
    {
        XmlText xml;
        try
        {
            xml = new XmlText(text);
        }
        catch (System.Xml.XmlException)
        {
            return null;
        }
        HashSet<string> leaving = new(gone.Concat(put.Select(p => FolderOf(p.Package))), StringComparer.OrdinalIgnoreCase);
        HashSet<string> kept = new(put.SelectMany(p => p.Libraries).Select(l => SimpleName(l.FullName)), StringComparer.OrdinalIgnoreCase);
        // What a package gave goes, but a reference to a library its new version has too, whose place it keeps.
        while (xml.Root.Descendants().FirstOrDefault(e => Leads(e, leaving) && !(e.Name.LocalName == "Reference" && kept.Contains(SimpleName((string?)e.Attribute("Include") ?? string.Empty)))) is { } old)
        {
            ProjectEdits.RemoveItem(xml, old);
        }
        foreach (ClassicContents each in put)
        {
            string at = $@"{packages}\{FolderOf(each.Package)}\";
            foreach (ClassicLibrary library in each.Libraries)
            {
                Refer(xml, library.FullName, at + Windows(library.Path));
            }
            foreach (string framework in each.Frameworks.Where(f => References(xml).All(r => !Names(r, f))))
            {
                AddItem(xml, "Reference", $"<Reference Include=\"{XmlEntities.Encode(framework, '"')}\" />");
            }
            foreach (string analyzer in each.Analyzers)
            {
                AddItem(xml, "Analyzer", $"<Analyzer Include=\"{Written(at + Windows(analyzer))}\" />");
            }
            foreach (string props in each.Props.Reverse())
            {
                string import = Import(at + Windows(props));
                if (xml.Root.Elements().FirstOrDefault() is { } first)
                {
                    xml.Before(first, import);
                }
                else
                {
                    xml.Append(xml.Root, import, ownLine: true);
                }
            }
            foreach (string targets in each.Targets)
            {
                xml.Append(xml.Root, Import(at + Windows(targets)), ownLine: true);
            }
            Check(xml, [.. each.Props.Concat(each.Targets).Select(f => at + Windows(f))]);
        }
        if (xml.Root.Elements().FirstOrDefault(e => (string?)e.Attribute("Name") == Checks && e.Elements().All(c => c.Name.LocalName == "PropertyGroup")) is { } empty)
        {
            xml.Remove(empty);
        }
        return xml.Text;
    }

    /// <summary>A project file that names a file beside it among its items, as Visual Studio shows it.</summary>
    public static string WithShown(string text, string file)
    {
        XmlText xml = new(text);
        if (xml.Root.Descendants().Any(e => ((string?)e.Attribute("Include"))?.Equals(file, StringComparison.OrdinalIgnoreCase) == true))
        {
            return text;
        }
        AddItem(xml, "None", $"<None Include=\"{XmlEntities.Encode(file, '"')}\" />");
        return xml.Text;
    }

    /// <summary>The files a project's references name by their hint paths, as written.</summary>
    public static IReadOnlyList<string> HintPaths(string text) =>
        [.. References(new XmlText(text)).Select(r => ProjectItems.Value(r, MSBuildNames.HintPath)).OfType<string>().Where(h => !h.Contains("$(", StringComparison.Ordinal))];

    /// <summary>A package's folder's name in the packages folder.</summary>
    public static string FolderOf(ClassicPackage package) => $"{package.Id}.{package.Version}";

    /// <summary>The name of a library alone, of its full name or a reference's.</summary>
    public static string SimpleName(string name) => name.Split(',')[0].Trim();

    private static string Windows(string path) => path.Replace('/', '\\');

    private static string Written(string path) => XmlEntities.Encode(ItemPaths.Named(path), '"');

    private static string Import(string file) => $"<Import Project=\"{Written(file)}\" Condition=\"Exists('{Written(file)}')\" />";

    private static IEnumerable<XElement> References(XmlText xml) => xml.Root.Descendants().Where(e => e.Name.LocalName == "Reference" && e.Parent?.Name.LocalName == "ItemGroup");

    private static bool Names(XElement reference, string library) => SimpleName((string?)reference.Attribute("Include") ?? string.Empty).Equals(library, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether an element leads into one of these packages' folders: a reference by its hint path, an import, a check
    /// that an import is there, or an analyzer.</summary>
    private static bool Leads(XElement element, HashSet<string> folders) => element.Name.LocalName switch
    {
        "Reference" => ProjectItems.Value(element, MSBuildNames.HintPath),
        "Import" => (string?)element.Attribute("Project"),
        "Analyzer" => (string?)element.Attribute("Include"),
        "Error" when (string?)element.Parent?.Attribute("Name") == Checks => (string?)element.Attribute("Condition"),
        _ => null,
    } is { } path && path.Split('\\', '/', '\'').Any(folders.Contains);

    /// <summary>A library referred to at its place: the reference it has already, or one of its own after the last.</summary>
    private static void Refer(XmlText xml, string fullName, string hint)
    {
        string name = $"{fullName}, processorArchitecture=MSIL";
        if (References(xml).FirstOrDefault(r => Names(r, SimpleName(fullName))) is not { } reference)
        {
            string indent = References(xml).LastOrDefault() is { } last && xml.IndentAfter(last) is { } after ? after : xml.IndentIn(xml.Root) + xml.Unit;
            AddItem(xml, "Reference", $"<Reference Include=\"{XmlEntities.Encode(name, '"')}\">{xml.NewLine}{indent}{xml.Unit}<HintPath>{XmlEntities.Encode(ItemPaths.Named(hint))}</HintPath>{xml.NewLine}{indent}</Reference>");
            return;
        }
        xml.SetAttribute(reference, "Include", name);
        reference = References(xml).First(r => Names(r, SimpleName(fullName)));
        if (reference.Elements().FirstOrDefault(e => e.Name.LocalName == MSBuildNames.HintPath) is { } written && xml.InnerOf(written) is { } inner)
        {
            xml.Apply([(inner.Start, inner.Length, XmlEntities.Encode(ItemPaths.Named(hint)))]);
        }
        else
        {
            xml.Append(reference, $"<HintPath>{XmlEntities.Encode(ItemPaths.Named(hint))}</HintPath>");
        }
    }

    /// <summary>An item after the last of its kind outside a condition, else in a group of its own.</summary>
    private static void AddItem(XmlText xml, string kind, string element)
    {
        if (xml.Root.Elements().Where(g => ProjectItems.IsItemGroup(g) && !ProjectItems.Conditioned(g)).SelectMany(g => g.Elements()).LastOrDefault(e => e.Name.LocalName == kind && !ProjectItems.Conditioned(e)) is { } last)
        {
            xml.After(last, element);
        }
        else
        {
            ProjectEdits.InGroupOfItsOwn(xml, element);
        }
    }

    /// <summary>Checks before a build that each file its packages have it import is there, which it would otherwise leave out
    /// unsaid; a check the project has from Visual Studio is added to.</summary>
    private static void Check(XmlText xml, IReadOnlyList<string> files)
    {
        if (files.Count == 0)
        {
            return;
        }
        if (Target() is null)
        {
            string indent = xml.IndentIn(xml.Root);
            xml.Append(xml.Root, $"<Target Name=\"{Checks}\" BeforeTargets=\"PrepareForBuild\">{xml.NewLine}{indent}{xml.Unit}<PropertyGroup>{xml.NewLine}{indent}{xml.Unit}{xml.Unit}"
                + $"<ErrorText>This project needs a file of a NuGet package that isn't in its packages folder: {{0}}</ErrorText>{xml.NewLine}{indent}{xml.Unit}</PropertyGroup>{xml.NewLine}{indent}</Target>", ownLine: true);
        }
        foreach (string file in files)
        {
            xml.Append(Target()!, $"<Error Condition=\"!Exists('{Written(file)}')\" Text=\"$([System.String]::Format('$(ErrorText)', '{Written(file)}'))\" />", ownLine: true);
        }

        XElement? Target() => xml.Root.Elements().FirstOrDefault(e => e.Name.LocalName == "Target" && (string?)e.Attribute("Name") == Checks);
    }
}
