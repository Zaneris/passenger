using System.Reflection;
using System.Text.Json;
using System.Xml.Linq;
using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.Packages;

/// <summary>What a change of a packages.config comes to: the packages it puts in the list, those asked for and those they need
/// that the list lacks or holds too old, each with what it gives the project; or why it can't be made.</summary>
public sealed record ClassicResolution(IReadOnlyList<ClassicContents> Put, Words? Refused)
{
    /// <summary>The packages put whose own script or files for a project's folder nothing here runs or adds.</summary>
    public IReadOnlyList<string> Unrun { get; init; } = [];
}

/// <summary>Resolves the packages of a project whose packages.config lists each it takes, as NuGet does in Visual Studio: the
/// packages listed stay at their versions but where one asked for needs a newer. NuGet's own restore, in the .NET SDK, picks
/// the versions and what each has for the project's framework, over a project of Passenger's own.</summary>
public static class ClassicResolver
{
    /// <summary>How often a listed package is raised for another's sake before the list is taken to have no answer.</summary>
    private const int Rounds = 8;

    /// <summary>A package as the restore resolved it: its folder in the cache, what it needs, and its files for the framework.</summary>
    private sealed record Resolved(ClassicPackage Package, string Folder, IReadOnlyDictionary<string, string> Needs, JsonElement Target);

    /// <summary>Resolves <paramref name="asked"/> into a list for a framework (net48), by the configuration of
    /// <paramref name="root"/>, in the folder <paramref name="scratch"/>.</summary>
    public static async Task<ClassicResolution> ResolveAsync(IReadOnlyList<ClassicPackage> listed, IReadOnlyList<ClassicPackage> asked, string framework, string root, string scratch, CancellationToken cancel = default)
    {
        Dictionary<string, ClassicPackage> direct = new(StringComparer.OrdinalIgnoreCase);
        foreach (ClassicPackage package in listed.Concat(asked))
        {
            direct[package.Id] = package;
        }
        HashSet<string> wanted = new(asked.Select(a => a.Id), StringComparer.OrdinalIgnoreCase);
        for (int round = 0; round < Rounds; round++)
        {
            (IReadOnlyDictionary<string, Resolved>? resolved, Words? failed) = await RestoreAsync(direct.Values, framework, root, scratch, cancel).ConfigureAwait(false);
            if (resolved is null)
            {
                return new ClassicResolution([], failed);
            }
            HashSet<string> closure = Closure(wanted, resolved);
            bool raised = false;
            foreach (Resolved package in resolved.Values.Where(r => closure.Contains(r.Package.Id) || direct.ContainsKey(r.Package.Id)))
            {
                foreach ((string id, string range) in package.Needs)
                {
                    if (!resolved.TryGetValue(id, out Resolved? held) || VersionRange.Parse(range) is not { } needs || needs.Contains(held.Package.Version))
                    {
                        continue;
                    }
                    bool asks = closure.Contains(package.Package.Id);
                    if (asks && !wanted.Contains(id) && needs.Min is { } least && VersionOrder.Instance.Compare(held.Package.Version, least) < 0)
                    {
                        direct[id] = held.Package with { Version = least };
                        raised = true;
                    }
                    else if (asks || wanted.Contains(id) || !listed.Any(l => l.Id.Equals(id, StringComparison.OrdinalIgnoreCase) && direct.TryGetValue(id, out ClassicPackage? now) && l.Version == now.Version))
                    {
                        return new ClassicResolution([], NuGetWords.ClassicConflict(package: package.Package.Id, version: package.Package.Version, needed: id, range: VersionRange.Said(range), held: held.Package.Version));
                    }
                    // Else the list held what one of its own doesn't fit before, which this change isn't to mend.
                }
            }
            if (raised)
            {
                continue;
            }
            Dictionary<string, string> had = listed.ToDictionary(l => l.Id, l => l.Version, StringComparer.OrdinalIgnoreCase);
            Resolved[] put = [.. resolved.Values.Where(r => wanted.Contains(r.Package.Id) || closure.Contains(r.Package.Id) && (!had.TryGetValue(r.Package.Id, out string? was) || VersionOrder.Instance.Compare(was, r.Package.Version) != 0))
                .OrderBy(r => r.Package.Id, StringComparer.OrdinalIgnoreCase)];
            return new ClassicResolution([.. put.Select(ContentsOf)], null) { Unrun = [.. put.Where(LeavesSomeUndone).Select(p => p.Package.Id)] };
        }
        return new ClassicResolution([], NuGetWords.ClassicUnresolved(asked[0].Id));
    }

    /// <summary>The packages of a list that need one of <paramref name="ids"/>, but those themselves; or why it can't be said.</summary>
    public static async Task<(IReadOnlyList<string> Needing, Words? Failed)> NeedingAsync(IReadOnlyList<ClassicPackage> listed, IReadOnlyCollection<string> ids, string framework, string root, string scratch, CancellationToken cancel = default)
    {
        (IReadOnlyDictionary<string, Resolved>? resolved, Words? failed) = await RestoreAsync(listed, framework, root, scratch, cancel).ConfigureAwait(false);
        return resolved is null ? ([], failed)
            : ([.. listed.Where(l => !ids.Contains(l.Id, StringComparer.OrdinalIgnoreCase) && resolved.TryGetValue(l.Id, out Resolved? its) && its.Needs.Keys.Any(n => ids.Contains(n, StringComparer.OrdinalIgnoreCase))).Select(l => l.Id)], null);
    }

    /// <summary>The packages asked for with all they need.</summary>
    private static HashSet<string> Closure(IEnumerable<string> asked, IReadOnlyDictionary<string, Resolved> resolved)
    {
        HashSet<string> closure = new(StringComparer.OrdinalIgnoreCase);
        Stack<string> next = new(asked);
        while (next.TryPop(out string? id))
        {
            if (resolved.TryGetValue(id, out Resolved? package) && closure.Add(id))
            {
                foreach (string need in package.Needs.Keys)
                {
                    next.Push(need);
                }
            }
        }
        return closure;
    }

    private static async Task<(IReadOnlyDictionary<string, Resolved>? Resolved, Words? Failed)> RestoreAsync(IEnumerable<ClassicPackage> packages, string framework, string root, string scratch, CancellationToken cancel)
    {
        string project = Path.Combine(scratch, "resolve.csproj");
        AtomicFile.Write(project, System.Text.Encoding.UTF8.GetBytes(ProjectFor(packages, framework, root)));
        ChildResult ran = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["restore", project, "--nologo"], root), limit: TimeSpan.FromMinutes(30), cancel: cancel).ConfigureAwait(false);
        if (!ran.Succeeded)
        {
            string said = $"{ran.Output}\n{ran.Error}";
            return (null, Words.Verbatim(PackagesFolders.ErrorsOf(said) is [{ } first, ..] ? first : said.Trim()));
        }
        using JsonDocument assets = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(scratch, "obj", "project.assets.json"), cancel).ConfigureAwait(false));
        IReadOnlyList<string> restored = NuGetSettings.PackageFolders(root);
        Dictionary<string, Resolved> resolved = new(StringComparer.OrdinalIgnoreCase);
        // Its one target without a runtime.
        JsonElement target = JsonMembers.Properties(assets.RootElement, "targets").First(t => !t.Name.Contains('/', StringComparison.Ordinal)).Value;
        foreach (JsonProperty package in target.EnumerateObject().Where(p => JsonMembers.Text(p.Value, "type") == "package"))
        {
            string[] named = package.Name.Split('/');
            ClassicPackage its = new(named[0], named[1], packages.FirstOrDefault(p => p.Id.Equals(named[0], StringComparison.OrdinalIgnoreCase))?.Development == true);
            if (PackagesFolders.Cached(restored, its) is not { } folder)
            {
                return (null, NuGetWords.PackageNotInCache(its.Id, its.Version, restored[0]));
            }
            resolved[its.Id] = new Resolved(its, folder,
                JsonMembers.Properties(package.Value, "dependencies").ToDictionary(d => d.Name, d => d.Value.GetString() ?? string.Empty, StringComparer.OrdinalIgnoreCase), package.Value.Clone());
        }
        return (resolved, null);
    }

    /// <summary>A project that refers to each package at its version, one older than another needs taken all the same, which
    /// <see cref="ResolveAsync"/> then raises.</summary>
    internal static string ProjectFor(IEnumerable<ClassicPackage> packages, string framework, string root) => new XElement("Project",
        new XElement("PropertyGroup",
            new XElement("ImportDirectoryBuildProps", "false"),
            new XElement("ImportDirectoryBuildTargets", "false"),
            new XElement("ImportDirectoryPackagesProps", "false")),
        new XElement("Import", new XAttribute("Project", "Sdk.props"), new XAttribute("Sdk", "Microsoft.NET.Sdk")),
        new XElement("PropertyGroup",
            new XElement(MSBuildNames.TargetFramework, framework),
            new XElement("AutomaticallyUseReferenceAssemblyPackages", "false"),
            new XElement("DisableImplicitLibraryPacksFolder", "true"),
            new XElement("DisableImplicitFrameworkReferences", "true"),
            new XElement("WarningsAsErrors", string.Empty),
            new XElement("NuGetAudit", "false"),
            new XElement("RestoreRootConfigDirectory", PropertySwitch.Escaped(root))),
        new XElement("ItemGroup", packages.Select(p => new XElement(MSBuildNames.PackageReference, new XAttribute("Include", p.Id), new XAttribute("Version", p.Version)))),
        new XElement("Import", new XAttribute("Project", "Sdk.targets"), new XAttribute("Sdk", "Microsoft.NET.Sdk"))).ToString();

    private static ClassicContents ContentsOf(Resolved package)
    {
        string[] build = [.. Files(package.Target, "build")];
        return new ClassicContents(package.Package,
            [.. Files(package.Target, "runtime").Select(f => (File: f, Name: NameOf(Path.Combine(package.Folder, f)))).Where(f => f.Name is not null).Select(f => new ClassicLibrary(f.File, f.Name!))],
            [.. JsonMembers.Items(package.Target, "frameworkAssemblies").Select(a => a.GetString()).OfType<string>()],
            [.. build.Where(f => f.EndsWith(".props", StringComparison.OrdinalIgnoreCase))], [.. build.Where(f => f.EndsWith(".targets", StringComparison.OrdinalIgnoreCase))],
            [.. AnalyzersIn(package.Folder)]);
    }

    /// <summary>A kind's files of a package for the framework, but what only says that it has none.</summary>
    private static IEnumerable<string> Files(JsonElement target, string kind) => JsonMembers.Properties(target, kind).Select(f => f.Name).Where(f => !f.EndsWith("/_._", StringComparison.Ordinal));

    /// <summary>The C# analyzers of a package, by their place in it.</summary>
    private static IEnumerable<string> AnalyzersIn(string folder)
    {
        string all = Path.Combine(folder, "analyzers");
        return !Directory.Exists(all) ? [] : Directory.EnumerateFiles(all, "*.dll", SearchOption.AllDirectories).Select(f => PathNames.Relative(f, folder)!)
            .Where(f => !f.EndsWith(".resources.dll", StringComparison.OrdinalIgnoreCase) && !f.Contains("/vb/", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal);
    }

    private static string? NameOf(string file)
    {
        try
        {
            return AssemblyName.GetAssemblyName(file).FullName;
        }
        catch (Exception unread) when (unread is IOException or BadImageFormatException)
        {
            return null;
        }
    }

    /// <summary>Whether a package has a script Visual Studio runs as it goes into a project, or files it adds to one.</summary>
    private static bool LeavesSomeUndone(Resolved package) => File.Exists(Path.Combine(package.Folder, "tools", "install.ps1")) || Directory.Exists(Path.Combine(package.Folder, "content"));
}
