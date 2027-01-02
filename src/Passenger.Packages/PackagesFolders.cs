using System.Text.RegularExpressions;
using System.Xml.Linq;
using NuGet.Configuration;
using NuGet.Frameworks;
using Passenger.Core;
using Passenger.Host;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.Packages;

/// <summary>The packages a project's packages.config lists that its packages folder lacks, and that folder.</summary>
public sealed record UnrestoredPackages(string Project, string Folder, IReadOnlyList<ClassicPackage> Packages);

/// <summary>What a restore of packages.config came to: NuGet's own errors, none where it brought all, and the packages it
/// brought that carry a script for Visual Studio's own console, which nothing here runs.</summary>
public sealed record PackagesRestored(IReadOnlyList<Words> Errors, IReadOnlyList<string> Scripted)
{
    /// <summary>Why a project's packages were not all brought: the error that names one of them, else the first.</summary>
    public Words WhyFor(UnrestoredPackages lacking) => NuGetWords.PackagesUnrestored(Path.GetFileName(lacking.Folder),
        Errors.FirstOrDefault(e => lacking.Packages.Any(p => e.English.Contains(p.Id, StringComparison.OrdinalIgnoreCase))) ?? Errors.FirstOrDefault()
            ?? NuGetWords.PackageNotInCache(lacking.Packages[0].Id, lacking.Packages[0].Version, NuGetSettings.PackageCache(lacking.Folder)));
}

/// <summary>Restores what packages.config lists, which the .NET SDK leaves alone, into the packages folder NuGet's own tools
/// use. NuGet's restore in the SDK downloads each package at its one version into the person's package cache, by the folder's
/// feeds, their mapping and sign-ins, and each is then laid out in the packages folder from there, whole or not at all. No
/// script a package holds is run.</summary>
public static partial class PackagesFolders
{
    /// <summary>The packages folder's name where nothing names another, as NuGet has it.</summary>
    private const string DefaultName = "packages";

    /// <summary>The file listing a project's packages; null where it has none.</summary>
    public static string? ListOf(string project) => ClassicPackages.FilesOf(project).FirstOrDefault(File.Exists);

    /// <summary>The folders holding the VSTest adapters a project's listed packages bring for a framework, as Visual Studio finds
    /// them there, whether or not the project's build puts one beside its tests; none for a project with no list.</summary>
    public static IReadOnlyList<string> AdaptersOf(string project, string? solution, string framework)
    {
        if (ListOf(project) is not { } list || FileText.Load(list) is not { } file || ClassicPackages.Read(file.Text) is not { } listed)
        {
            return [];
        }
        string folder = FolderOf(project, listed, solution);
        return [.. listed.Select(p => Path.Combine(folder, NameOf(p))).Select(at => AdapterIn(at, framework)).OfType<string>()];
    }

    /// <summary>What a VSTest adapter's file name ends in.</summary>
    public const string AdapterFile = "TestAdapter.dll";

    /// <summary>The folder of a package laid out that holds its VSTest adapter for a framework: of those named for frameworks the
    /// nearest, else one named for none (_common, lib itself); null for a package with none.</summary>
    internal static string? AdapterIn(string package, string framework)
    {
        if (!Directory.Exists(package))
        {
            return null;
        }
        string[] holding = [.. Directory.EnumerateFiles(package, "*" + AdapterFile, new EnumerationOptions { RecurseSubdirectories = true, MatchCasing = MatchCasing.CaseInsensitive })
            .Select(f => Path.GetDirectoryName(f)!).Distinct(PathNames.Comparer).Order(StringComparer.Ordinal)];
        Dictionary<NuGetFramework, string> named = [];
        foreach (string folder in holding)
        {
            if (NuGetFramework.ParseFolder(Path.GetFileName(folder)) is { IsSpecificFramework: true } its)
            {
                named.TryAdd(its, folder);
            }
        }
        return new FrameworkReducer().GetNearest(NuGetFramework.Parse(framework), named.Keys) is { } nearest ? named[nearest]
            : holding.FirstOrDefault(folder => !named.ContainsValue(folder));
    }

    /// <summary>What each project's packages folder lacks of its list; none for a project with no list, one that reads as
    /// none, or all of it there. <paramref name="solution"/> is the solution's folder, where there is one.</summary>
    public static IReadOnlyList<UnrestoredPackages> Lacking(IEnumerable<string> projects, string? solution)
    {
        List<UnrestoredPackages> lacking = [];
        foreach (string project in projects)
        {
            if (ListOf(project) is not { } list || FileText.Load(list) is not { } file || ClassicPackages.Read(file.Text) is not { } listed)
            {
                continue;
            }
            string folder = FolderOf(project, listed, solution);
            ClassicPackage[] missing = [.. listed.Where(p => FileNames.Safe(NameOf(p)) == NameOf(p) && !IsThere(folder, p))];
            if (missing.Length > 0)
            {
                lacking.Add(new UnrestoredPackages(project, folder, missing));
            }
        }
        return lacking;
    }

    /// <summary>A package's folder in the packages folder, its version as the list writes it, which the project's hint paths name.</summary>
    internal static string NameOf(ClassicPackage package) => ClassicPackageEdits.FolderOf(package);

    /// <summary>A file of the packages folder where it is, or, before its package is laid out there, in the folders a restore leaves it in
    /// (<see cref="NuGetSettings.PackageFolders"/>).</summary>
    public static string FileOf(string file, string packages, IReadOnlyList<string> restored)
    {
        if (File.Exists(file) || PathNames.Relative(file, packages) is not { } below || below.Split('/', 2) is not [string folder, string rest])
        {
            return file;
        }
        // The version begins at the first part that is a number: "Some.Package.1.2.3".
        string[] parts = folder.Split('.');
        for (int at = 1; at < parts.Length; at++)
        {
            if (char.IsAsciiDigit(parts[at][0]) && Cached(restored, new ClassicPackage(string.Join('.', parts[..at]), string.Join('.', parts[at..]), false)) is { } cached)
            {
                return Path.Combine(cached, rest.Replace('/', Path.DirectorySeparatorChar));
            }
        }
        return file;
    }

    private static bool IsThere(string folder, ClassicPackage package) =>
        Path.Combine(folder, NameOf(package)) is { } at && Directory.Exists(at) && Directory.EnumerateFileSystemEntries(at).Any();

    /// <summary>The packages folder of a project: the one its nuget.config names (repositoryPath), else the solution's, else the
    /// one its own references lead to, else the one beside its folder.</summary>
    public static string FolderOf(string project, IReadOnlyList<ClassicPackage> listed, string? solution)
    {
        string own = Path.GetDirectoryName(project)!;
        try
        {
            if (SettingsUtility.GetRepositoryPath(NuGetSettings.Load(solution ?? own)) is { Length: > 0 } named)
            {
                return PathNames.Canonical(named);
            }
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or InvalidOperationException or NuGetConfigurationException)
        {
            // The restore itself says what is wrong with the configuration.
        }
        if (solution is not null)
        {
            return PathNames.Canonical(Path.Combine(solution, DefaultName));
        }
        return LedTo(own, FileText.Load(project)?.Text ?? string.Empty, listed) ?? PathNames.Canonical(Path.GetFullPath(Path.Combine(own, "..", DefaultName)));
    }

    /// <summary>The folder a project's text finds one of its packages in (<c>..\packages\Id.1.2.3\lib</c>); null where it names none.</summary>
    internal static string? LedTo(string folder, string text, IReadOnlyList<ClassicPackage> listed) => listed
        .Select(p => PackagePath().Matches(text).FirstOrDefault(m => m.Groups["package"].Value.Equals(NameOf(p), StringComparison.OrdinalIgnoreCase)))
        .OfType<Match>()
        .Select(m => PathNames.Canonical(Path.GetFullPath(Path.Combine(folder, m.Groups["folder"].Value.Replace('\\', Path.DirectorySeparatorChar)))))
        .FirstOrDefault();

    /// <summary>Brings what is lacking, in one restore for the solution's folder (<paramref name="root"/>), whose
    /// configuration and SDK it takes, made in <paramref name="scratch"/>.</summary>
    public static async Task<PackagesRestored> RestoreAsync(IReadOnlyList<UnrestoredPackages> lacking, string root, string scratch, CancellationToken cancel = default)
    {
        ClassicPackage[] wanted = [.. lacking.SelectMany(l => l.Packages).DistinctBy(p => NameOf(p), StringComparer.OrdinalIgnoreCase)];
        IReadOnlyList<Words> errors = await DownloadAsync(wanted, root, scratch, cancel).ConfigureAwait(false);
        IReadOnlyList<string> restored = NuGetSettings.PackageFolders(root);
        List<string> scripted = [];
        foreach (UnrestoredPackages of in lacking)
        {
            foreach (ClassicPackage package in of.Packages.Where(p => !IsThere(of.Folder, p)))
            {
                cancel.ThrowIfCancellationRequested();
                // One no feed has keeps none of the others from their projects.
                if (Cached(restored, package) is not { } from)
                {
                    continue;
                }
                Lay(from, of.Folder, package);
                if (File.Exists(Path.Combine(of.Folder, NameOf(package), "tools", "init.ps1")))
                {
                    scripted.Add(package.Id);
                }
            }
        }
        return new PackagesRestored(errors, scripted);
    }

    /// <summary>Brings packages into the cache as a restore of <paramref name="root"/> would, by its configuration and SDK, from a project
    /// made in <paramref name="scratch"/>; why it couldn't, none once each is there.</summary>
    public static async Task<IReadOnlyList<Words>> DownloadAsync(IEnumerable<ClassicPackage> wanted, string root, string scratch, CancellationToken cancel = default)
    {
        Directory.CreateDirectory(scratch);
        string project = Path.Combine(scratch, "packages.csproj");
        AtomicFile.Write(project, System.Text.Encoding.UTF8.GetBytes(ProjectFor(wanted, root)));
        ChildResult ran = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["restore", project, "--nologo"], root), limit: TimeSpan.FromMinutes(30), cancel: cancel).ConfigureAwait(false);
        string said = $"{ran.Output}\n{ran.Error}";
        return ran.Succeeded ? [] : ErrorsOf(said) is { Count: > 0 } named ? [.. named.Select(Words.Verbatim)] : [Words.Verbatim(said.Trim())];
    }

    /// <summary>A project that downloads each package at its one version and references none, restored by the configuration of
    /// the folder given in place of its own.</summary>
    internal static string ProjectFor(IEnumerable<ClassicPackage> packages, string root) => new XElement("Project",
        new XElement("PropertyGroup",
            new XElement("ImportDirectoryBuildProps", "false"),
            new XElement("ImportDirectoryBuildTargets", "false"),
            new XElement("ImportDirectoryPackagesProps", "false")),
        new XElement("Import", new XAttribute("Project", "Sdk.props"), new XAttribute("Sdk", "Microsoft.NET.Sdk")),
        new XElement("PropertyGroup",
            new XElement("TargetFramework", "net48"),
            new XElement("AutomaticallyUseReferenceAssemblyPackages", "false"),
            new XElement("NuGetAudit", "false"),
            new XElement("DisableImplicitLibraryPacksFolder", "true"),
            new XElement("RestoreRootConfigDirectory", PropertySwitch.Escaped(root))),
        new XElement("ItemGroup", packages.GroupBy(p => p.Id, StringComparer.OrdinalIgnoreCase).Select(each =>
            new XElement("PackageDownload", new XAttribute("Include", each.Key), new XAttribute("Version", string.Join(';', each.Select(p => $"[{p.Version}]")))))),
        new XElement("Import", new XAttribute("Project", "Sdk.targets"), new XAttribute("Sdk", "Microsoft.NET.Sdk"))).ToString();

    /// <summary>NuGet's errors in a restore's output, each once, as it says them, without their codes and the project they name.</summary>
    internal static IReadOnlyList<string> ErrorsOf(string output) => [.. NuGetError().Matches(output).Select(e => e.Groups["why"].Value.Trim()).Distinct(StringComparer.Ordinal)];

    /// <summary>A package's folder in the first of the folders a restore leaves it in that has it, whose names are in lower case and versions
    /// normal (1.0 as 1.0.0, 1.2.3.0 as 1.2.3); null where none does.</summary>
    internal static string? Cached(IReadOnlyList<string> restored, ClassicPackage package) => restored
        .Select(folder => Path.Combine(folder, package.Id.ToLowerInvariant(), Normal(package.Version).ToLowerInvariant())).FirstOrDefault(Directory.Exists);

    internal static string Normal(string version)
    {
        string whole = version.Split('+')[0];
        int dash = whole.IndexOf('-', StringComparison.Ordinal);
        string[] numbers = [.. (dash < 0 ? whole : whole[..dash]).Split('.').Select(n => n.TrimStart('0') is { Length: > 0 } digits ? digits : "0")];
        IEnumerable<string> three = numbers.Concat(["0", "0"]).Take(Math.Max(3, numbers.Length));
        return string.Join('.', numbers is [_, _, _, "0"] ? numbers.Take(3) : three) + (dash < 0 ? string.Empty : whole[dash..]);
    }

    /// <summary>Lays a package out as NuGet's own tools do: its files and the package itself under its own name, without what
    /// the cache keeps beside them. It is made beside its place and moved there, so none is ever half there.</summary>
    internal static void Lay(string cached, string folder, ClassicPackage package)
    {
        string place = Path.Combine(folder, NameOf(package));
        string made = Path.Combine(folder, $".{NameOf(package)}.{Guid.NewGuid():N}");
        try
        {
            foreach (string file in Directory.EnumerateFiles(cached, "*", SearchOption.AllDirectories))
            {
                bool atTop = Path.GetDirectoryName(file) == cached;
                if (atTop && KeptByCache(file))
                {
                    continue;
                }
                string to = Path.Combine(made, atTop && file.EndsWith(".nupkg", StringComparison.OrdinalIgnoreCase) ? $"{NameOf(package)}.nupkg" : Path.GetRelativePath(cached, file));
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(file, to);
            }
            if (Directory.Exists(place) && !Directory.EnumerateFileSystemEntries(place).Any())
            {
                Directory.Delete(place);
            }
            if (!Directory.Exists(place))
            {
                Directory.Move(made, place);
            }
        }
        finally
        {
            if (Directory.Exists(made))
            {
                Directory.Delete(made, recursive: true);
            }
        }
    }

    private static bool KeptByCache(string file) => file.EndsWith(".nupkg.metadata", StringComparison.OrdinalIgnoreCase)
        || file.EndsWith(".nupkg.sha512", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"(?<folder>[^""'<>|;()]*)[\\/](?<package>[^\\/""'<>|;()]+)[\\/](lib|build|tools|content|analyzers|ref|runtimes)[\\/]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PackagePath();

    [GeneratedRegex(@"\berror NU\d+: (?<why>[^\r\n]*?)(\s+\[[^\]\r\n]*\])?\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex NuGetError();
}
