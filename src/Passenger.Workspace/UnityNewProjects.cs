using System.Formats.Tar;
using System.Text.Json;
using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>A project template a Unity editor carries for new projects, as its package.json names it: its package's name,
/// the name and words Unity shows for it, and the archive the editor clones a project from.</summary>
public sealed record UnityProjectTemplate(string Name, string DisplayName, string? Description, string Archive);

/// <summary>A new Unity project as Unity Hub makes one: the editor run on a folder it makes a project in (-createProject),
/// cloned from one of the editor's own templates (-cloneFromTemplate) or else empty, here headless and quitting once made,
/// then opened again (<see cref="OpenArguments"/>) to take in what was written since. An editor's templates are package
/// archives in its Resources' PackageManager/ProjectTemplates, read as data.</summary>
public static class UnityNewProjects
{
    /// <summary>The flag naming the folder an editor makes a project in.</summary>
    public const string CreateFlag = "-createProject";

    /// <summary>The flag naming the template archive the new project is cloned from.</summary>
    public const string TemplateFlag = "-cloneFromTemplate";

    /// <summary>The flag that has the editor quit once its work is done.</summary>
    public const string QuitFlag = "-quit";

    /// <summary>The most a template's archive is unpacked to find its package.json: Unity's carry their project's assets too.</summary>
    private const long MostUnpacked = 2L * 1024 * 1024 * 1024;

    /// <summary>The most a template's package.json is read.</summary>
    private const int MostManifest = 1024 * 1024;

    /// <summary>The entry of a template's archive naming it.</summary>
    private const string ManifestEntry = "package/package.json";

    /// <summary>Whether an editor makes the projects New Project makes: Unity 7 from <see cref="SupportedVersions.Unity.Least"/>,
    /// which compiles them through MSBuild by default; an editor of no version read is the person's to answer for.</summary>
    public static bool Makes(UnityEditor editor) =>
        editor.Version.Length == 0 || UnityEditors.Newer.Compare(editor.Version, SupportedVersions.Unity.Least) >= 0;

    /// <summary>The editor New Project uses: the one at <paramref name="chosen"/> (an editor's executable) where given, else the
    /// newest installed that makes its projects; null where none is. It reads the disk.</summary>
    public static UnityEditor? EditorFor(string? chosen) =>
        chosen is not null ? UnityEditors.At(chosen) : UnityEditors.Installed().FirstOrDefault(Makes);

    /// <summary>The folder of an editor's project templates.</summary>
    public static string TemplatesFolder(UnityEditor editor) => Path.Combine(UnityEditors.ResourcesOf(editor), "PackageManager", "ProjectTemplates");

    /// <summary>The project templates an editor carries, by the name Unity shows them by; none where it carries none. It reads
    /// each archive until its package.json, so off the window's thread.</summary>
    public static IReadOnlyList<UnityProjectTemplate> TemplatesOf(UnityEditor editor)
    {
        string folder = TemplatesFolder(editor);
        if (!Directory.Exists(folder))
        {
            return [];
        }
        return [.. Directory.EnumerateFiles(folder, "*.tgz").Select(Read).OfType<UnityProjectTemplate>().OrderBy(t => t.DisplayName, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>A template archive's own words: its package.json's name, displayName and description; null for an archive
    /// that names no template or does not read.</summary>
    public static UnityProjectTemplate? Read(string archive)
    {
        try
        {
            using FileStream file = File.OpenRead(archive);
            using Stream unpacked = Streams.Unpacking(file, Packing.GZip, MostUnpacked, Words.Verbatim(Path.GetFileName(archive)));
            using TarReader reader = new(unpacked);
            while (reader.GetNextEntry() is { } entry)
            {
                if (entry.Name != ManifestEntry || entry.DataStream is not { } data || entry.Length > MostManifest)
                {
                    continue;
                }
                using JsonDocument manifest = JsonDocument.Parse(data);
                JsonElement root = manifest.RootElement;
                return root.ValueKind == JsonValueKind.Object && JsonMembers.Text(root, "name") is { Length: > 0 } name
                    ? new UnityProjectTemplate(name, JsonMembers.Text(root, "displayName") is { Length: > 0 } shown ? shown : name, JsonMembers.Text(root, "description"), archive)
                    : null;
            }
            return null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or FormatException or PastMostException)
        {
            return null;
        }
    }

    /// <summary>The log a new project's editor writes, in the project's Logs, where Unity keeps its own.</summary>
    public const string LogName = "Created.log";

    /// <summary>The longest an editor is given to make a project: a template's packages come from Unity's registry first.</summary>
    public static readonly TimeSpan Longest = TimeSpan.FromMinutes(30);

    /// <summary>A new project's .gitignore lines: what Unity makes of a project and keeps per machine, which its manual leaves
    /// out of version control (Library, Temp, Logs, UserSettings, obj).</summary>
    public const string Ignores = "/[Ll]ibrary/\n/[Tt]emp/\n/[Ll]ogs/\n/[Uu]ser[Ss]ettings/\n/[Oo]bj/\n";

    /// <summary>Why an editor made no project, as the last line of its log saying an error or a missing licence does; null
    /// where it says none. It reads the disk.</summary>
    [VerbatimWords("Unity's own words, as its log writes them")]
    public static Words? WhyNotMade(string log)
    {
        try
        {
            string? said = File.ReadLines(log).Select(l => l.Trim())
                .LastOrDefault(l => l.Contains("error", StringComparison.OrdinalIgnoreCase) || l.Contains("license", StringComparison.OrdinalIgnoreCase) || l.StartsWith("Aborting", StringComparison.Ordinal));
            return said is { Length: > 0 } ? Words.Verbatim(TextCuts.To(said, 400)) : null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The editor's arguments that open the project in <paramref name="folder"/> with nothing shown and quit once it
    /// has taken in what changed (a package written into it), its log written to <paramref name="log"/>.</summary>
    public static IReadOnlyList<string> OpenArguments(string folder, string log) =>
        [UnityPrograms.ProjectFlag, folder, .. UnityPrograms.Windowless, QuitFlag, UnityEditors.LogFlag, log];

    /// <summary>The editor's arguments that make a project in <paramref name="folder"/>, from <paramref name="archive"/> (null for
    /// an empty one), with nothing shown, its log written to <paramref name="log"/>.</summary>
    public static IReadOnlyList<string> Arguments(string folder, string? archive, string log) =>
        [CreateFlag, folder, .. archive is null ? [] : (string[])[TemplateFlag, archive], .. UnityPrograms.Windowless, QuitFlag, UnityEditors.LogFlag, log];
}
