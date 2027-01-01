using System.Collections.Concurrent;
using Passenger.Core;
using Passenger.Languages.WinForms;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.WinForms;

/// <summary>The classes a project's own files declare (<see cref="DeclaredComponents"/>), for the Toolbox to say which of
/// them wait for a build; each file read again only once its stamp changed. Any thread but the window's.</summary>
internal static class SourceComponents
{
    /// <summary>What each file read declared, by its path, with its stamp as read.</summary>
    private static readonly ConcurrentDictionary<string, (FileStamp Stamp, IReadOnlyList<DeclaredClass> Classes)> Read = new(PathNames.Comparer);

    /// <summary>The classes a project's files of its language declare, a part each, by the names its assembly gives them.</summary>
    public static IReadOnlyList<DeclaredClass> Of(ProjectModel project, DesignerLanguage language)
    {
        List<DeclaredClass> found = [];
        foreach (string file in FolderWalk.ProjectFiles(project, language.Extension))
        {
            if (FileStamp.Of(file) is not { } stamp)
            {
                continue;
            }
            if (!Read.TryGetValue(file, out (FileStamp Stamp, IReadOnlyList<DeclaredClass> Classes) kept) || kept.Stamp != stamp)
            {
                try
                {
                    kept = (stamp, language.Components(FileText.Load(file)?.Text ?? string.Empty));
                }
                catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
                {
                    continue;
                }
                Read[file] = kept;
            }
            found.AddRange(kept.Classes);
        }
        return language == DesignerLanguage.VisualBasic && project.Property(Passenger.Host.CarriedProperties.RootNamespace) is { Length: > 0 } root
            ? [.. found.Select(c => c with { FullName = $"{root}.{c.FullName}" })] : found;
    }
}
