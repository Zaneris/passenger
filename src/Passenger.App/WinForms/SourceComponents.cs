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
        IEnumerable<DeclaredClass> found = ByFile(project, language).SelectMany(f => f.Classes);
        return language == DesignerLanguage.VisualBasic && project.Property(Passenger.Host.CarriedProperties.RootNamespace) is { Length: > 0 } root
            ? [.. found.Select(c => c with { FullName = $"{root}.{c.FullName}" })] : [.. found];
    }

    /// <summary>The files of a project that declare a class, by the name its files give it, or one of the project's it derives from (<see cref="FormParts.FilesOf"/>).</summary>
    /// <param name="usings">The namespaces every file of the project uses.</param>
    public static IReadOnlyList<(string File, string Class)> PartsOf(ProjectModel project, DesignerLanguage language, string fullName, IReadOnlyList<string> usings)
    {
        string? root = language == DesignerLanguage.VisualBasic ? project.Property(Passenger.Host.CarriedProperties.RootNamespace) : null;
        return FormParts.FilesOf([.. ByFile(project, language).SelectMany(f => f.Classes.Select(c => (f.File, c.FullName)))], language, fullName, usings, root, Text);

        static string? Text(string file)
        {
            try
            {
                return FileText.Load(file)?.Text;
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }

    private static IEnumerable<(string File, IReadOnlyList<DeclaredClass> Classes)> ByFile(ProjectModel project, DesignerLanguage language)
    {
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
            yield return (file, kept.Classes);
        }
    }
}
