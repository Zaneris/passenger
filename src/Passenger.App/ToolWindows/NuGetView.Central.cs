using Avalonia.Controls;
using Passenger.App.MSBuild;
using Passenger.App.Packages;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Packages;
using Passenger.Workspace;

namespace Passenger.App.ToolWindows;

/// <summary>What central package management alone gives a version: a package projects are pinned to, moved from any of
/// their lines, and one no project references, listed with its version and moved from its file's own line.</summary>
public sealed partial class NuGetView
{
    /// <summary>Remove Unreferenced beside the count it is about, shown while packages nothing references are listed.</summary>
    private readonly Button removeUnreferenced;

    /// <summary>A row with where its central version stands: by project where that alone moves it there, and each file
    /// giving one no project references.</summary>
    private static PackageRow Standing(PackageRow row, CentralStandings central) => row with
    {
        Pinned = central.Pinned.GetValueOrDefault(row.Id) ?? [],
        Unreferenced = central.Unreferenced.GetValueOrDefault(row.Id) ?? [],
    };

    /// <summary>The packages no project references that a central version is given for, each a row at that version: those
    /// projects are pinned to, and those that stand alone.</summary>
    private static IEnumerable<PackageRow> CentralRows(CentralStandings central, Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> installed) =>
        central.Pinned.Select(p => (Id: p.Key, At: p.Value.Values.Select(v => v.At)))
            .Concat(central.Unreferenced.Where(u => !central.Pinned.ContainsKey(u.Key)).Select(u => (Id: u.Key, At: u.Value.Select(v => v.At))))
            .Where(p => !installed.ContainsKey(p.Id))
            .Select(p => UpdateRow(p.Id, [], [.. p.At]));

    /// <summary>What an update would move of a package, by project: its references' versions, the central version a project
    /// is pinned to, and one no project references as a project its evaluation gives it to has it.</summary>
    private static Dictionary<string, IReadOnlyList<InstalledVersion>> Movable(string id, IReadOnlyDictionary<string, IReadOnlyList<InstalledVersion>>? installed, CentralStandings central)
    {
        Dictionary<string, IReadOnlyList<InstalledVersion>> movable = new(installed ?? new Dictionary<string, IReadOnlyList<InstalledVersion>>(), PathNames.Comparer);
        foreach (CentralPlace place in Alone(id, central))
        {
            movable.TryAdd(place.Project, [place.At]);
        }
        return movable;
    }

    /// <summary>A package's central versions that move it alone: one for each project pinned to it, then each no project
    /// references.</summary>
    private static IEnumerable<CentralPlace> Alone(string id, CentralStandings central) =>
        [.. central.Pinned.GetValueOrDefault(id)?.Values.AsEnumerable() ?? [], .. central.Unreferenced.GetValueOrDefault(id) ?? []];

    /// <summary>The projects among <paramref name="moved"/> a run names for a package: every one referencing it, and, as a
    /// central version is written once, the first pinned to each that none of the others moves already.</summary>
    private IReadOnlyList<string> Once(PackageRow row, IEnumerable<string> moved)
    {
        ILookup<bool, string> byReference = moved.Order(PathNames.Comparer).ToLookup(row.Installed.ContainsKey);
        HashSet<(string File, string? Given)> written = [.. byReference[true]
            .Select(path => model.Projects.FirstOrDefault(p => PathNames.Same(p.Path, path)) is { } project ? CentralPackages.PlacesOf(project).GetValueOrDefault(row.Id) : null)
            .OfType<CentralPlace>().Where(p => row.Installed[p.Project].All(at => at.Given == p.At.Given)).Select(p => (p.File, p.At.Given))];
        return [.. byReference[true], .. byReference[false].Where(path => !row.Pinned.TryGetValue(path, out CentralPlace? place) || written.Add((place.File, place.At.Given)))];
    }

    /// <summary>The files giving the listed packages versions no project references.</summary>
    private IReadOnlyList<string> UnreferencedIn => [.. all.SelectMany(row => row.Unreferenced).Select(place => place.File).Distinct(PathNames.Comparer)];

    /// <summary>Why no version can be taken out of files: the folder isn't trusted, or one is read-only; null where it can.</summary>
    private Words? RemovesWhyNot(IEnumerable<string> files) => model.Unread() ?? files.Select(Refusals.ReadOnlyProject).FirstOrDefault(why => why is not null);

    /// <summary>Why the versions no project references can't be removed now; null where they can.</summary>
    public Words? RemoveUnreferencedWhyNot => UnreferencedIn is not { Count: > 0 } files ? Refusals.NoUnreferencedPackages : RemovesWhyNot(files) ?? WhyNot(putsIn: false);

    /// <summary>Remove Unreferenced: the versions no project uses taken out as one command of Undo, once
    /// <paramref name="agreed"/> over what goes and what stays and why; what it came to, null where the person did not agree.</summary>
    public async Task<(bool Done, Words Said)?> RemoveUnreferencedAsync(Func<UnreferencedVersions, Task<bool>> agreed)
    {
        FolderPackages asked = model;
        UnreferencedVersions? found = RemoveUnreferencedWhyNot is null ? await asked.UnreferencedAsync() : null;
        Words? none = found is null ? RemoveUnreferencedWhyNot : found.Refused is null && found is { Goes: [], Stays: [(string id, CentralPlace at, PackageNaming by), ..] } ? asked.StaysSaid(id, at.File, by) : found.WhyNone;
        if (none is not null || found is null)
        {
            Hold(none);
            return (false, none ?? Refusals.NoUnreferencedPackages);
        }
        if (!await agreed(found) || model != asked)
        {
            return null;
        }
        keys.Pressed();
        PackageOutcome ended = await asked.RemoveUnreferencedAsync([.. found.Goes.Select(g => g.Id).Distinct(StringComparer.OrdinalIgnoreCase)], PackageOutcome.Named(found.From));
        return (Said(ended), ended.Ending);
    }

    /// <summary>The line of each file giving a version no project references: the file, the version, Update or Downgrade to the
    /// version chosen, and Remove, which takes that version out.</summary>
    private IEnumerable<ProjectLine> CentralLines(PackageRow row)
    {
        foreach (CentralPlace place in row.Unreferenced)
        {
            ProjectLabel name = new(cutInMiddle: true) { VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
            name.ShowFile(place.File, row.Unreferenced.Count == 1 ? Path.GetFileName(place.File) : PathNames.Shown(place.File, model.Sources.Root));
            Border tag = Tagged(ToolWindowWords.NotReferencedTag);
            tag.Margin = default;
            ShownWords.Set(tag, ToolTip.TipProperty, ToolWindowWords.NotReferencedTip(place.Named));
            Button? moving = ChosenVersion is { } chosen && MoveTo(chosen, [place.At]) is PackageMove move and not PackageMove.None
                ? Action(Moved(move, chosen, [place.At]), putsIn: true, () => MoveCentralAsync(row, place)) : null;
            Button removing = Action(ToolWindowWords.RemovePackage, putsIn: false, async () => Said(await model.RemoveUnreferencedAsync([row.Id], place.Named)), never: RemovesWhyNot([place.File]));
            yield return new ProjectLine(name, VersionShown(Words.Verbatim(place.At.Shown ?? string.Empty), null, vulnerable: false), MarkSlot(), null, moving, removing, [tag]);
        }
    }

    /// <summary>Moves a central version no project references to the version chosen, in the file it stands in.</summary>
    public async Task<bool> MoveCentralAsync(PackageRow row, CentralPlace place) =>
        model.Projects.FirstOrDefault(p => PathNames.Same(p.Path, place.Project)) is { } project && ChosenVersion is { Length: > 0 } version
            && Said(await model.MoveCentralAsync(project, [(row.Id, version)]));

    /// <summary>The words on the line of a project pinned to a central version: that version, and on hover the file that
    /// gives it and what brings the package in.</summary>
    private static (Words Shown, Words Told) PinnedVersion(CentralPlace place, IReadOnlyList<TransitiveUse> uses) =>
        (Words.Verbatim(place.At.Shown ?? string.Empty),
            Clauses.Below(ToolWindowWords.VersionPinnedIn(Words.Verbatim(place.At.Shown ?? string.Empty), place.Named), ToolWindowWords.BroughtInBy(Words.Verbatim(BroughtBy(uses)))));
}
