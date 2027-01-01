using System.Text;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Host;
using Passenger.Packages;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Packages;

/// <summary>What a change of a packages.config takes of its session: the solution's folder, where there is one, a folder for
/// NuGet's own restores, and the packages folder brought what a project's list names (null once it holds it all).</summary>
public sealed record ClassicPackagesOf(Func<string?> Solution, Func<string> Scratch, Func<string, Action<Words>, Task<Words?>> Bring);

/// <summary>The packages of a project of the format from before the SDK, which its packages.config lists: put in, moved and taken
/// out as NuGet does it in Visual Studio, by the same one path as any other's (<see cref="ChangeAsync"/>).</summary>
public sealed partial class FolderPackages
{
    /// <summary>What a change of a packages.config takes of the session.</summary>
    public ClassicPackagesOf? Classic { get; init; }

    /// <summary>Whether a package goes into a project's packages.config: one of the format from before the SDK that has the list,
    /// though it be empty. One without refers to its packages itself, as any project does.</summary>
    private static bool TakesList(ProjectModel project) =>
        project.Listed.Count > 0 || project.Evaluated is { IsClassic: true } && project.Packages.Count == 0 && PackagesFolders.ListOf(project.Path) is not null;

    /// <summary>Packages put into a project's list, or moved, with those they need.</summary>
    private Task<PackageOutcome> ListAsync(Words stage, Words name, ProjectModel project, CommandHistory.Recording? within, IReadOnlyList<(string Id, string Version)> packages) =>
        ClassicAsync(stage, name, project, within, [.. packages.Select(p => new ClassicPackage(p.Id, p.Version,
            project.Listed.FirstOrDefault(l => l.Id.Equals(p.Id, StringComparison.OrdinalIgnoreCase))?.Development == true))], []);

    /// <summary>A package taken out of a project's list, refused where another there needs it.</summary>
    private Task<PackageOutcome> UnlistAsync(Words stage, Words name, ProjectModel project, CommandHistory.Recording? within, string id) =>
        ClassicAsync(stage, name, project, within, [], [id]);

    private async Task<PackageOutcome> ClassicAsync(Words stage, Words name, ProjectModel project, CommandHistory.Recording? within, IReadOnlyList<ClassicPackage> asked, IReadOnlyList<string> gone)
    {
        IReadOnlyList<string> unrun = [];
        PackageOutcome outcome = await ChangeAsync(stage, name, project, within, async _ =>
        {
            if (await Classic!.Bring(project.Path, manager.Say) is not { } failed)
            {
                return true;
            }
            manager.Say(failed);
            return false;
        }, own: async () =>
        {
            if (!WorkspaceTrust.Trusts(project.Folder))
            {
                return CentralWrites.Refusing(Refusals.Untrusted);
            }
            (CentralWrites writes, unrun) = await BackgroundWork.Run(() => ClassicWritesAsync(project, asked, gone, root() ?? project.Folder, Classic!));
            return writes;
        }, reached: _ => Task.FromResult<IReadOnlyList<ProjectModel>>([]));
        return outcome.Done && unrun.Count > 0 ? outcome with { Along = PackagesWords.LeftOutOfProject(FewNames.Of([.. unrun])) } : outcome;
    }

    /// <summary>The texts a change of a project's list writes: the list, the project, and the configuration where its libraries
    /// were built against others' older versions; or why it can't be made. With the packages whose own files for a project are
    /// left out.</summary>
    private static async Task<(CentralWrites Writes, IReadOnlyList<string> Unrun)> ClassicWritesAsync(ProjectModel project, IReadOnlyList<ClassicPackage> asked, IReadOnlyList<string> gone, string root, ClassicPackagesOf classic)
    {
        if (FileText.Load(project.Path) is not { } text || PackagesFolders.ListOf(project.Path) is not { } list || FileText.Load(list) is not { } had || ClassicPackages.Read(had.Text) is not { } listed)
        {
            return (CentralWrites.Refusing(PackagesWords.DoesNotEvaluate(Words.Verbatim(project.Shown))), []);
        }
        string framework = project.TargetFrameworks[0];
        string scratch = Path.Combine(classic.Scratch(), FileNames.Hash(project.Path, 12));
        Directory.CreateDirectory(scratch);
        ClassicResolution resolved = new([], null);
        if (gone.Count > 0)
        {
            (IReadOnlyList<string> needing, Words? failed) = await ClassicResolver.NeedingAsync(listed, gone, framework, root, scratch);
            if ((failed ?? (needing.Count > 0 ? PackagesWords.NeededBy(packages: FewNames.Of([.. needing]), id: Words.Verbatim(gone[0])) : null)) is { } refused)
            {
                return (CentralWrites.Refusing(refused), []);
            }
        }
        else
        {
            resolved = await ClassicResolver.ResolveAsync(listed, asked, framework, root, scratch);
            if (resolved.Refused is { } refused)
            {
                return (CentralWrites.Refusing(refused), []);
            }
        }
        string[] leaving = [.. listed.Where(l => gone.Concat(resolved.Put.Select(p => p.Package.Id)).Contains(l.Id, StringComparer.OrdinalIgnoreCase)).Select(ClassicPackageEdits.FolderOf)];
        string packages = PackagesFolders.FolderOf(project.Path, listed, classic.Solution());
        string written = Path.GetRelativePath(project.Folder, packages).Replace('/', '\\');
        string newList = ClassicPackageEdits.WithListed(had.Text, [.. resolved.Put.Select(p => p.Package)], new HashSet<string>(gone, StringComparer.OrdinalIgnoreCase), framework)!;
        if (ClassicPackageEdits.WithPackages(text.Text, written, resolved.Put, leaving) is not { } changed)
        {
            return (CentralWrites.Refusing(PackagesWords.DoesNotEvaluate(Words.Verbatim(project.Shown))), []);
        }
        Dictionary<string, (FileText Had, string Text)> texts = new(PathNames.Comparer) { [list] = (had, newList) };
        string? config = Directory.EnumerateFiles(project.Folder, project.IsWebApplication ? "Web.config" : "App.config", new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive }).FirstOrDefault();
        // MSBuild adds a program's redirects to its configuration's where the project asks it to; a web app's are its Web.config's alone.
        bool asks = !project.IsWebApplication && AsksRedirects(changed);
        if (!asks || config is not null)
        {
            IReadOnlyList<string> restored = NuGetSettings.PackageFolders(root);
            (IReadOnlyList<System.Reflection.AssemblyName> libraries, IReadOnlyList<System.Reflection.AssemblyName> needed) = AssemblyRedirects.Of(ClassicPackageEdits.HintPaths(changed).Select(hint => PackagesFolders.FileOf(Path.GetFullPath(Path.Combine(project.Folder, hint.Replace('\\', Path.DirectorySeparatorChar))), packages, restored)));
            FileText? settings = config is null ? null : FileText.Load(config);
            if (config is null && needed.Count > 0 && project.OutputType is "Exe" or "WinExe")
            {
                config = Path.Combine(project.Folder, "App.config");
                changed = ClassicPackageEdits.WithShown(changed, "App.config");
            }
            if (config is not null && AssemblyRedirects.With(settings?.Text ?? "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<configuration>\n</configuration>\n", libraries, asks ? [] : needed) is { } redirected)
            {
                texts[config] = (settings ?? New, redirected);
            }
        }
        texts[project.Path] = (text, changed);
        return (new CentralWrites(texts, null), resolved.Unrun);
    }

    /// <summary>What stands for a file that isn't there yet.</summary>
    private static FileText New { get; } = new(string.Empty, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), HasBom: false);

    private static bool AsksRedirects(string project) => ProjectEdits.PropertyIn(project, "AutoGenerateBindingRedirects") is { } asks && asks.Trim().Equals("true", StringComparison.OrdinalIgnoreCase);
}
