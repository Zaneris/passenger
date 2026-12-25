using System.Collections.Concurrent;
using Passenger.Core;
using Passenger.Languages.WinForms;
using Passenger.Workspace;

namespace Passenger.App.WinForms;

/// <summary>The classes a project's own C# files declare (<see cref="DeclaredComponents"/>), for the Toolbox to say which of
/// them wait for a build; each file read again only once its stamp changed. Any thread but the window's.</summary>
internal static class SourceComponents
{
    /// <summary>What each file read declared, by its path, with its stamp as read.</summary>
    private static readonly ConcurrentDictionary<string, (FileStamp Stamp, IReadOnlyList<DeclaredClass> Classes)> Read = new(PathNames.Comparer);

    /// <summary>The classes a project's C# files declare, a part each.</summary>
    public static IReadOnlyList<DeclaredClass> Of(ProjectModel project)
    {
        List<DeclaredClass> found = [];
        foreach (string file in FolderWalk.ProjectFiles(project, ".cs"))
        {
            if (FileStamp.Of(file) is not { } stamp)
            {
                continue;
            }
            if (!Read.TryGetValue(file, out (FileStamp Stamp, IReadOnlyList<DeclaredClass> Classes) kept) || kept.Stamp != stamp)
            {
                try
                {
                    kept = (stamp, DeclaredComponents.Of(File.ReadAllText(file)));
                }
                catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
                {
                    continue;
                }
                Read[file] = kept;
            }
            found.AddRange(kept.Classes);
        }
        return found;
    }
}
