using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Workspace;

/// <summary>The Solution view's edits to a solution's file, a .sln or a .slnx: solution folders added, renamed and
/// removed with all they hold, projects and files put in a folder, taken out again, moved from one folder to another and
/// followed where their files moved; and a
/// solution filter's list of projects changed as the solution's are. Each changes only the lines or elements it is about,
/// the rest kept in its encoding, line endings and indentation. A folder is named by its path in the solution,
/// <see cref="SolutionFolder.Path"/>. An edit returns null when done, else why not; a file that cannot be read or written
/// throws.</summary>
public static class SolutionEdits
{
    public static Words? AddFolder(string solution, string? parent, string name) =>
        InvalidFolderName(name) ?? Edit(solution, file => file.AddFolder(parent, name));

    public static Words? RenameFolder(string solution, string folder, string name) =>
        InvalidFolderName(name) ?? Edit(solution, file => file.RenameFolder(folder, name));

    /// <summary>Takes a folder out with every folder, project and file under it; their files stay on disk.</summary>
    public static Words? RemoveFolder(string solution, string folder) => Edit(solution, file => file.RemoveFolder(folder));

    /// <summary>Puts a project (a canonical path) in a folder, or at the solution's top with none.</summary>
    public static Words? AddProject(string solution, string? folder, string project) =>
        Edit(solution, file => file.AddProject(folder, project));

    /// <summary>Has a .slnx say that a project it lists is built with it (<see cref="SlnxBuilds"/>).</summary>
    public static Words? BuildProject(string solution, string project) => Edit(solution, file => file.BuildProject(project));

    public static Words? RemoveProject(string solution, string project) => Edit(solution, file => file.RemoveProject(project));

    /// <summary>Puts a project of the solution (a canonical path) in a solution filter's list of those it keeps, from the
    /// solution's folder with the separator the list's first is written with (a backslash, as dotnet sln writes it, when
    /// it has none), the rest of the file as it was; a <paramref name="copy"/> given holds the filter's text in its place
    /// (a change prepared apart), its paths still taken from where the filter is. Null once the filter keeps it, else why
    /// not.</summary>
    public static Words? AddToFilter(string filter, string project, string? copy = null) =>
        EditFilter(filter, copy ?? filter, filter, (text, read) =>
        {
            if (read.Projects.Contains(project))
            {
                return (text, null);
            }
            string relative = Written(Path.GetRelativePath(Path.GetDirectoryName(read.Solution)!, project), FirstListed(text));
            (string? added, Words? problem) = JsonText.AddToArray(text, Listed, JsonValue.Create(relative));
            return (added, added is null ? ProjectWords.FilterCannotKeep(Path.GetFileName(filter), Path.GetFileNameWithoutExtension(project), problem!) : null);
        }).Problem;

    /// <summary>Takes projects of the solution (canonical paths) out of a solution filter's list, each with its line, the
    /// rest of the file as it was. Null once the filter keeps none of them, else why not.</summary>
    public static Words? RemoveFromFilter(string filter, IReadOnlyCollection<string> projects)
    {
        HashSet<string> going = new(projects, PathNames.Comparer);
        return EditFilter(filter, filter, filter, (text, read) =>
        {
            string root = Path.GetDirectoryName(read.Solution)!;
            (string? kept, Words? problem) = JsonText.ChangeItems(text, Listed, item =>
                item is JsonValue value && value.TryGetValue(out string? written) && going.Contains(SolutionFilter.Named(written, root)) ? null : item);
            return (kept, kept is null ? ProjectWords.FilterCannotLetGo(Path.GetFileName(filter), Path.GetFileNameWithoutExtension(projects.First()), problem!) : null);
        }).Problem;
    }

    /// <summary>A solution filter following files and folders that moved or were renamed, itself among them: the solution
    /// and each project it names named where they went, from where it is now, each with the separator it was written with,
    /// the rest of the file as it was. Whether it changed.</summary>
    public static bool MoveInFilter(string filter, IReadOnlyList<(string From, string To)> moves)
    {
        string Now(string path) => PathNames.AfterMoves(path, moves);
        // Read from where it was, it names the paths as they were before the moves.
        string was = PathNames.BeforeMoves(filter, moves);
        return EditFilter(filter, filter, was, (text, read) =>
        {
            string solution = Now(read.Solution);
            string before = Path.GetDirectoryName(read.Solution)!;
            string after = Path.GetDirectoryName(solution)!;
            if (!PathNames.Same(solution, read.Solution) || !PathNames.Same(Path.GetDirectoryName(filter)!, Path.GetDirectoryName(was)!))
            {
                string named = JsonNode.Parse(text, documentOptions: LenientJson.Document)!["solution"]!["path"]!.GetValue<string>();
                (string? renamed, Words? unrenamed) = JsonText.SetInRoot(text, "solution", "path",
                    JsonValue.Create(Written(Path.GetRelativePath(Path.GetDirectoryName(filter)!, solution), named)));
                if (renamed is null)
                {
                    return (null, unrenamed);
                }
                text = renamed;
            }
            (string? Text, Words? Problem) followed = JsonText.ChangeItems(text, Listed, item =>
            {
                if (item is not JsonValue value || !value.TryGetValue(out string? written))
                {
                    return item;
                }
                string project = SolutionFilter.Named(written, before);
                string moved = Now(project);
                return PathNames.Same(moved, project) && PathNames.Same(before, after)
                    ? item
                    : JsonValue.Create(Written(Path.GetRelativePath(after, moved), written));
            });
            return (followed.Text, followed.Problem);
        }).Changed;
    }

    /// <summary>Puts a file (a canonical path) in a folder, as a Solution Item.</summary>
    public static Words? AddFile(string solution, string folder, string path) => Edit(solution, file => file.AddFile(folder, path));

    public static Words? RemoveFile(string solution, string folder, string path) => Edit(solution, file => file.RemoveFile(folder, path));

    /// <summary>Moves projects, solution folders and files of the solution into another of its folders, or to its top with none, each
    /// with all the solution says of it (its configurations, its place in what depends on it); a file has no place at the top. All of
    /// them, or none where one can't go.</summary>
    public static Words? MoveInto(string solution, string? into, IReadOnlyList<SolutionPlace> entries) =>
        Edit(solution, file => entries.Select(entry => entry.Kind switch
        {
            SolutionPlaceKind.Project => file.MoveProject(into, entry.Path),
            SolutionPlaceKind.Folder => file.MoveFolder(into, entry.Path),
            _ when into is null => ProjectWords.FileNeedsFolder(Path.GetFileName(entry.Path)),
            _ => file.AddFile(into, entry.Path) ?? file.RemoveFile(entry.Holder!, entry.Path),
        }).FirstOrDefault(refused => refused is not null));

    /// <summary>The solution following files and folders that moved or were renamed: each project and file it names
    /// names where it went, and a .sln's project named after its file takes the file's new name. Whether it changed.</summary>
    public static bool Move(string solution, IReadOnlyList<(string From, string To)> moves)
    {
        SolutionText file = Open(solution);
        if (!file.Move(path => PathNames.AfterMoves(path, moves)))
        {
            return false;
        }
        file.Write();
        return true;
    }

    /// <summary>Why a name cannot be a solution folder's (Visual Studio refuses the same characters), or null.</summary>
    public static Words? InvalidFolderName(string name) =>
        name.Trim().Length == 0 ? ProjectWords.NameNeeded
        : name.Trim() is "." or ".." || name.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) >= 0 ? ProjectWords.NotFolderName(name)
        : null;

    /// <summary>Where a solution filter lists the projects it keeps.</summary>
    private static readonly string[] Listed = ["solution", "projects"];

    /// <summary>One change to a solution filter's file, or to the <paramref name="file"/> holding its text in its place, read
    /// as a save reads a file and as the filter at <paramref name="at"/> names its paths; written back only when the change
    /// made another text. Whether it did, else why not.</summary>
    private static (bool Changed, Words? Problem) EditFilter(string filter, string file, string at,
        Func<string, SolutionFilter, (string? Text, Words? Problem)> change)
    {
        string name = Path.GetFileName(filter);
        FileText read = FileText.Load(file) ?? throw new NotTextFileException(file);
        if (SolutionFilter.Read(at, read.Text) is not { } listed)
        {
            return (false, ProjectWords.NotAFilter(name));
        }
        (string? text, Words? problem) = change(read.Text, listed);
        if (text is null || text == read.Text)
        {
            return (false, problem);
        }
        FileText.SaveOver(file, read, text);
        return (true, null);
    }

    /// <summary>A path from a filter's folder or its solution's written with the separator <paramref name="like"/> is: a slash
    /// where it has slashes and no backslash, else a backslash, as dotnet sln writes one.</summary>
    private static string Written(string relative, string? like) =>
        like is not null && like.Contains('/') && !like.Contains('\\') ? relative.Replace('\\', '/') : relative.Replace('/', '\\');

    /// <summary>The first project a filter's text lists as written, null with none.</summary>
    private static string? FirstListed(string text)
    {
        try
        {
            using JsonDocument read = JsonDocument.Parse(text, LenientJson.Document);
            return JsonMembers.Items(JsonMembers.Object(read.RootElement, "solution"), "projects") is [{ ValueKind: JsonValueKind.String } first, ..]
                ? first.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Words? Edit(string solution, Func<SolutionText, Words?> change)
    {
        SolutionText file = Open(solution);
        if (change(file) is { } problem)
        {
            return problem;
        }
        file.Write();
        return null;
    }

    private static SolutionText Open(string solution) =>
        Path.GetExtension(solution).Equals(".slnx", StringComparison.OrdinalIgnoreCase) ? new SlnxText(solution) : new SlnText(solution);

    /// <summary>A solution's file read for one change as a save reads a file: its encoding, byte order mark and line
    /// breaks, which go back as they came.</summary>
    private abstract class SolutionText
    {
        private readonly FileText file;

        protected SolutionText(string path)
        {
            FilePath = path;
            Root = Path.GetDirectoryName(path)!;
            file = FileText.Load(path) ?? throw new NotTextFileException(path);
            Text = file.Text;
        }

        protected string FilePath { get; }

        /// <summary>The solution's folder, which the paths in it are relative to.</summary>
        protected string Root { get; }

        protected string Text { get; }

        public abstract Words? AddFolder(string? parent, string name);
        public abstract Words? RenameFolder(string folder, string name);
        public abstract Words? RemoveFolder(string folder);
        public abstract Words? AddProject(string? folder, string project);
        public abstract Words? RemoveProject(string project);

        /// <summary>A .sln lists what is built with each project it is given, so there is nothing to say of one.</summary>
        public virtual Words? BuildProject(string project) => null;

        public abstract Words? MoveProject(string? into, string project);
        public abstract Words? MoveFolder(string? into, string folder);
        public abstract Words? AddFile(string folder, string path);
        public abstract Words? RemoveFile(string folder, string path);

        /// <summary>Each path it names as <paramref name="moved"/> gives where that is now; whether one changed.</summary>
        public abstract bool Move(Func<string, string> moved);

        protected abstract string Written();

        /// <summary>Writes the solution back as an editor's save does (<see cref="FileText.SaveOver"/>), in the encoding
        /// and line breaks it came with.</summary>
        public void Write() => FileText.SaveOver(FilePath, file, Written());

        /// <summary>The platform a project of these platforms alone builds as for a solution's platform: the one of its name,
        /// else its first.</summary>
        protected static string PlatformFor(string solution, IReadOnlyList<string> own) =>
            own.FirstOrDefault(p => p.Equals(solution, StringComparison.OrdinalIgnoreCase)) ?? own[0];

        /// <summary>The platforms a project builds for alone where it names only processors' (a WinUI app's x86, x64 and
        /// ARM64, no AnyCPU), as its file writes them; null for any other, which builds as AnyCPU. A solution's first such
        /// project gives the solution those platforms and is mapped to each, as Visual Studio's template does, which a
        /// .slnx would otherwise map to Any CPU: no configuration then builds it as AnyCPU, which it refuses.</summary>
        protected static IReadOnlyList<string>? ProcessorsAlone(string project)
        {
            string? written = File.Exists(project) && FileText.Load(project) is { } file ? ProjectEdits.PropertyIn(file.Text, "Platforms") : null;
            string[] platforms = (written ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return platforms.Length > 0 && !platforms.Any(p => p.Equals(BuildConfigurations.AnyCpu, StringComparison.OrdinalIgnoreCase)) ? platforms : null;
        }

        /// <summary>A path the solution names, relative to it, as the file system names it.</summary>
        protected string Resolve(string relative) => NamedPaths.Canonical(Path.Combine(Root, relative.Replace('\\', '/')), Root);

        protected string Relative(string path) => Path.GetRelativePath(Root, path);

        /// <summary>Where a path the solution names went, relative to it, with the separators the path it replaces was
        /// written with (the file's own for a bare name).</summary>
        protected string Followed(string written, string to, char separator)
        {
            char used = written.Contains('\\') ? '\\' : written.Contains('/') ? '/' : separator;
            return Relative(to).Replace('\\', used).Replace('/', used);
        }

        /// <summary>Whether a folder would go into itself, or into one it holds.</summary>
        protected static bool Inside(string? into, string folder) => into?.StartsWith(folder, StringComparison.Ordinal) == true;

        protected static string NameOf(string project) => Path.GetFileNameWithoutExtension(project);

        protected static Words NoFolder(string folder) => ProjectWords.NoSolutionFolder(folder.Trim('/'));
    }

    /// <summary>A .sln, line by line, each line kept as it was read: a CRLF file's lines keep their '\r', and the lines
    /// added end the same way.</summary>
    private sealed class SlnText : SolutionText
    {
        private readonly List<string> lines;
        private readonly string cr;

        public SlnText(string path) : base(path)
        {
            lines = [.. Text.Split('\n')];
            cr = Text.Contains("\r\n", StringComparison.Ordinal) ? "\r" : string.Empty;
        }

        protected override string Written() => string.Join('\n', lines);

        private List<SlnProject> Entries() => SlnLines.Projects(lines);

        private (int Start, int End)? Section([IdentifierOf(typeof(SlnLines))] string name) => SlnLines.GlobalSection(lines, name);

        private Dictionary<string, string> Parents() => SlnLines.Parents(lines);

        /// <summary>The folder a path in the solution names, found as <see cref="SolutionModel"/> reads one: each name inside
        /// the folder NestedProjects puts it in.</summary>
        private SlnProject? Folder(string path)
        {
            List<SlnProject> entries = Entries();
            Dictionary<string, string> parents = Parents();
            SlnProject? at = null;
            foreach (string part in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
            {
                at = entries.FirstOrDefault(e => e.IsFolder && e.Name == part && string.Equals(parents.GetValueOrDefault(e.Id), at?.Id, StringComparison.OrdinalIgnoreCase));
                if (at is null)
                {
                    return null;
                }
            }
            return at;
        }

        private IEnumerable<SlnProject> Children(string? folder)
        {
            Dictionary<string, string> parents = Parents();
            return Entries().Where(e => string.Equals(parents.GetValueOrDefault(e.Id), folder, StringComparison.OrdinalIgnoreCase));
        }

        public override Words? AddFolder(string? parent, string name)
        {
            SlnProject? into = parent is null ? null : Folder(parent);
            if (parent is not null && into is null)
            {
                return NoFolder(parent);
            }
            if (Children(into?.Id).Any(e => e.IsFolder && e.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                return ProjectWords.AlreadyThere(name);
            }
            string id = NewId();
            InsertEntry(SlnLines.FolderType, name, name, id);
            if (into is not null)
            {
                Nest(id, into.Id);
            }
            return null;
        }

        public override Words? RenameFolder(string folder, string name)
        {
            if (Folder(folder) is not { } renamed)
            {
                return NoFolder(folder);
            }
            Dictionary<string, string> parents = Parents();
            if (Children(parents.GetValueOrDefault(renamed.Id)).Any(e => e.IsFolder && e.Id != renamed.Id && e.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                return ProjectWords.AlreadyThere(name);
            }
            Respell(renamed, name, name);
            return null;
        }

        private void Respell(SlnProject entry, string name, string path) => lines[entry.Start] = SlnLines.Respelled(lines[entry.Start], name, path);

        public override bool Move(Func<string, string> moved)
        {
            bool changed = false;
            foreach (SlnProject entry in Entries())
            {
                if (entry.IsFolder)
                {
                    // Its files ("path = path"), each line replaced by one, so the entries found stay where they are.
                    (int Start, int End) items = Items(entry) ?? (0, 0);
                    for (int i = items.Start + 1; i < items.End; i++)
                    {
                        if (SlnLines.ItemPath(lines[i]) is { } item && Resolve(item) is var path && moved(path) is var to && to != path)
                        {
                            string written = Followed(item, to, '\\');
                            lines[i] = $"{lines[i][..(lines[i].Length - lines[i].TrimStart().Length)]}{written} = {written}{cr}";
                            changed = true;
                        }
                    }
                    continue;
                }
                string was = Resolve(entry.Path);
                if (moved(was) is var now && now == was)
                {
                    continue;
                }
                // Visual Studio names a project after its file, so one that was takes its file's new name.
                bool named = entry.Name.Equals(Path.GetFileNameWithoutExtension(entry.Path.Replace('\\', '/')), StringComparison.OrdinalIgnoreCase);
                Respell(entry, named ? NameOf(now) : entry.Name, Followed(entry.Path, now, '\\'));
                changed = true;
            }
            return changed;
        }

        public override Words? RemoveFolder(string folder)
        {
            if (Folder(folder) is not { } removed)
            {
                return NoFolder(folder);
            }
            Dictionary<string, string> parents = Parents();
            HashSet<string> gone = new(StringComparer.OrdinalIgnoreCase) { removed.Id };
            for (bool more = true; more;)
            {
                more = false;
                foreach ((string child, string parent) in parents)
                {
                    more |= gone.Contains(parent) && gone.Add(child);
                }
            }
            RemoveEntries(gone);
            return null;
        }

        public override Words? AddProject(string? folder, string project)
        {
            SlnProject? into = folder is null ? null : Folder(folder);
            if (folder is not null && into is null)
            {
                return NoFolder(folder);
            }
            if (Entries().Any(e => !e.IsFolder && Resolve(e.Path) == project))
            {
                return ProjectWords.AlreadyInSolution(NameOf(project));
            }
            // A shared project keeps the id its items file shares, and builds in the projects importing it, never on its own.
            if (SharedProjects.Is(project))
            {
                string shared = SharedProjects.GuidOf(project) ?? NewId();
                InsertEntry(SlnLines.ProjectType(project), NameOf(project), Relative(project).Replace('/', '\\'), shared);
                if (into is not null)
                {
                    Nest(shared, into.Id);
                }
                return null;
            }
            // A solution's first project of processors alone gives it those platforms (ProcessorsAlone).
            IReadOnlyList<string>? own = ProcessorsAlone(project);
            bool first = !Entries().Any(e => !e.IsFolder);
            string id = NewId();
            InsertEntry(SlnLines.ProjectType(project), NameOf(project), Relative(project).Replace('/', '\\'), id);
            // A project the configurations do not name is never built with the solution: each builds it as Any CPU.
            string[] declared = own is not null && first
                ? [.. ((string[])["Debug", "Release"]).SelectMany(c => own.Select(p => $"{c}|{p} = {c}|{p}"))]
                : ["Debug|Any CPU = Debug|Any CPU", "Release|Any CPU = Release|Any CPU"];
            (int Start, int End) configurations = Section(SlnLines.SolutionConfigurationPlatforms)
                ?? AddSection(SlnLines.SolutionConfigurationPlatforms, SlnLines.PreSolution, null, declared);
            List<string> names = [.. lines.GetRange(configurations.Start + 1, configurations.End - configurations.Start - 1).Select(l => l.Split('=')[0].Trim()).Where(l => l.Length > 0)];
            (int Start, int End) platforms = Section(SlnLines.ProjectConfigurationPlatforms)
                ?? AddSection(SlnLines.ProjectConfigurationPlatforms, SlnLines.PostSolution, configurations.End + 1, []);
            lines.InsertRange(platforms.End, names.SelectMany(n => new[]
            {
                $"\t\t{id}.{n}.ActiveCfg = {n.Split('|')[0]}|{PlatformOf(n, own)}{cr}",
                $"\t\t{id}.{n}.Build.0 = {n.Split('|')[0]}|{PlatformOf(n, own)}{cr}",
            }));
            if (into is not null)
            {
                Nest(id, into.Id);
            }
            return null;
        }

        /// <summary>The platform a project of these platforms alone builds as for a solution configuration
        /// (<see cref="PlatformFor"/>); Any CPU for a project of none.</summary>
        private static string PlatformOf(string configuration, IReadOnlyList<string>? own) =>
            own is null ? "Any CPU" : PlatformFor(configuration.Split('|') is [_, { } named] ? named : "Any CPU", own);

        public override Words? RemoveProject(string project)
        {
            if (Entries().FirstOrDefault(e => !e.IsFolder && Resolve(e.Path) == project) is not { } removed)
            {
                return ProjectWords.NotInSolution(NameOf(project));
            }
            RemoveEntries(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { removed.Id });
            return null;
        }

        public override Words? MoveProject(string? into, string project)
        {
            SlnProject? holder = into is null ? null : Folder(into);
            if (into is not null && holder is null)
            {
                return NoFolder(into);
            }
            if (Entries().FirstOrDefault(e => !e.IsFolder && Resolve(e.Path) == project) is not { } moved)
            {
                return ProjectWords.NotInSolution(NameOf(project));
            }
            Renest(moved.Id, holder?.Id);
            return null;
        }

        public override Words? MoveFolder(string? into, string folder)
        {
            SlnProject? holder = into is null ? null : Folder(into);
            if (into is not null && holder is null || Folder(folder) is not { } moved)
            {
                return NoFolder(into is not null && holder is null ? into : folder);
            }
            if (Inside(into, folder))
            {
                return ProjectWords.FolderIntoItself(moved.Name);
            }
            if (Children(holder?.Id).Any(e => e.IsFolder && e.Id != moved.Id && e.Name.Equals(moved.Name, StringComparison.OrdinalIgnoreCase)))
            {
                return ProjectWords.AlreadyThere(moved.Name);
            }
            Renest(moved.Id, holder?.Id);
            return null;
        }

        /// <summary>Puts an entry in another folder, or at the top with none: its line of NestedProjects alone changes, and the section
        /// goes once it names none.</summary>
        private void Renest(string id, string? parent)
        {
            int line = Section(SlnLines.NestedProjects) is { } nested
                ? Enumerable.Range(nested.Start + 1, nested.End - nested.Start - 1).FirstOrDefault(i => SlnLines.Pair(lines[i]) is { } pair && pair.Left.Equals(id, StringComparison.OrdinalIgnoreCase), -1) : -1;
            if (parent is null)
            {
                if (line >= 0)
                {
                    lines.RemoveAt(line);
                    if (Section(SlnLines.NestedProjects) is { } left && left.End == left.Start + 1)
                    {
                        lines.RemoveRange(left.Start, 2);
                    }
                }
            }
            else if (line >= 0)
            {
                lines[line] = $"{lines[line][..(lines[line].IndexOf('=') + 1)]} {parent}{cr}";
            }
            else
            {
                Nest(id, parent);
            }
        }

        public override Words? AddFile(string folder, string path)
        {
            if (Folder(folder) is not { } into)
            {
                return NoFolder(folder);
            }
            string item = Relative(path).Replace('/', '\\');
            if (Items(into) is { } items)
            {
                if (Enumerable.Range(items.Start + 1, items.End - items.Start - 1).Any(i => ItemPath(i) == path))
                {
                    return ProjectWords.AlreadyInFolder(Path.GetFileName(path), into.Name);
                }
                lines.Insert(items.End, $"\t\t{item} = {item}{cr}");
            }
            else
            {
                lines.InsertRange(into.End, [$"{SlnLines.ProjectSectionLine(SlnLines.SolutionItems, SlnLines.PreProject)}{cr}", $"\t\t{item} = {item}{cr}", $"\t{SlnLines.EndProjectSection}{cr}"]);
            }
            return null;
        }

        public override Words? RemoveFile(string folder, string path)
        {
            if (Folder(folder) is not { } from)
            {
                return NoFolder(folder);
            }
            int line = Items(from) is { } listed ? Enumerable.Range(listed.Start + 1, listed.End - listed.Start - 1).FirstOrDefault(i => ItemPath(i) == path, -1) : -1;
            if (line < 0 || Items(from) is not { } items)
            {
                return ProjectWords.NotInFolder(Path.GetFileName(path), from.Name);
            }
            lines.RemoveAt(line);
            // A folder with no files left has no section for them, as Visual Studio writes one.
            if (items.End - 1 == items.Start + 1)
            {
                lines.RemoveRange(items.Start, 2);
            }
            return null;
        }

        private (int Start, int End)? Items(SlnProject folder) => SlnLines.ProjectSection(lines, folder, SlnLines.SolutionItems);

        private string? ItemPath(int line) => SlnLines.ItemPath(lines[line]) is { } item ? Resolve(item) : null;

        /// <summary>A Project block after the last one, before Global.</summary>
        private void InsertEntry(string type, string name, string path, string id)
        {
            int at = Entries().LastOrDefault() is { } last ? last.End + 1 : GlobalStart();
            lines.InsertRange(at, [$"{SlnLines.ProjectLine(type, name, path, id)}{cr}", $"{SlnLines.EndProject}{cr}"]);
        }

        private void Nest(string child, string parent)
        {
            (int Start, int End) nested = Section(SlnLines.NestedProjects)
                ?? AddSection(SlnLines.NestedProjects, SlnLines.PreSolution, Section(SlnLines.ExtensibilityGlobals)?.Start, []);
            lines.Insert(nested.End, $"\t\t{child} = {parent}{cr}");
        }

        /// <summary>A new global section, at a line or before EndGlobal, the Global block itself made when there is none.</summary>
        private (int Start, int End) AddSection([IdentifierOf(typeof(SlnLines))] string name, [IdentifierOf(typeof(SlnLines))] string when, int? at, IReadOnlyList<string> content)
        {
            int end = lines.FindIndex(l => SlnLines.Is(l, SlnLines.EndGlobal));
            if (end < 0)
            {
                end = GlobalStart();
                lines.InsertRange(end, [$"{SlnLines.Global}{cr}", $"{SlnLines.EndGlobal}{cr}"]);
                end++;
            }
            int start = at ?? end;
            lines.InsertRange(start, [$"{SlnLines.GlobalSectionLine(name, when)}{cr}", .. content.Select(c => $"\t\t{c}{cr}"), $"\t{SlnLines.EndGlobalSection}{cr}"]);
            return (start, start + content.Count + 1);
        }

        /// <summary>Where Global begins, or would: before the empty line after the file's last line break.</summary>
        private int GlobalStart()
        {
            int global = lines.FindIndex(l => SlnLines.Is(l, SlnLines.Global));
            return global >= 0 ? global : lines.Count > 0 && lines[^1].Length == 0 ? lines.Count - 1 : lines.Count;
        }

        /// <summary>Takes out entries' blocks and every line that names them: their nesting, their configurations and the
        /// dependencies other projects have on them. A section they leave empty goes too.</summary>
        private void RemoveEntries(HashSet<string> ids)
        {
            SortedSet<int> gone = [];
            List<SlnProject> entries = Entries();
            foreach (SlnProject entry in entries.Where(e => ids.Contains(e.Id)))
            {
                for (int i = entry.Start; i <= entry.End; i++)
                {
                    gone.Add(i);
                }
            }
            List<(int Start, int End)> emptied = [];
            foreach (string name in new[] { SlnLines.NestedProjects, SlnLines.ProjectConfigurationPlatforms })
            {
                if (Section(name) is not { } section)
                {
                    continue;
                }
                List<int> naming = [.. Enumerable.Range(section.Start + 1, section.End - section.Start - 1).Where(i => Names(lines[i]))];
                gone.UnionWith(naming);
                if (naming.Count > 0 && naming.Count == section.End - section.Start - 1)
                {
                    emptied.Add(section);
                }
            }
            foreach (SlnProject entry in entries)
            {
                if (SlnLines.ProjectSection(lines, entry, SlnLines.ProjectDependencies) is { } dependencies)
                {
                    for (int i = dependencies.Start + 1; i < dependencies.End; i++)
                    {
                        if (SlnLines.Pair(lines[i]) is { } pair && ids.Contains(pair.Left))
                        {
                            gone.Add(i);
                        }
                    }
                }
            }
            foreach ((int start, int end) in emptied)
            {
                gone.Add(start);
                gone.Add(end);
            }
            foreach (int line in gone.Reverse())
            {
                lines.RemoveAt(line);
            }

            bool Names(string line) =>
                SlnLines.Pair(line) is { } pair ? ids.Contains(pair.Left) || ids.Contains(pair.Right)
                : SlnLines.ConfiguredId(line) is { } configured && ids.Contains(configured);
        }

        private static string NewId() => Guid.NewGuid().ToString("B").ToUpperInvariant();
    }

    /// <summary>A .slnx, changed through <see cref="XmlText"/>: an element added is indented as its neighbours are, one
    /// taken out goes with its line, and every other character stays as it was read.</summary>
    private sealed class SlnxText : SolutionText
    {
        private readonly XmlText xml;

        public SlnxText(string path) : base(path) => xml = new XmlText(Text);

        private XElement Solution => xml.Root;

        protected override string Written() => xml.Text;

        /// <summary>The Folder elements, each with its path in the solution as the reader makes it ("/src/tools/").</summary>
        private IEnumerable<(XElement Element, string Path)> Folders() =>
            Solution.Elements().Where(e => e.Name.LocalName == "Folder" && e.Attribute("Name") is not null)
                .Select(e => (e, PathOf(e.Attribute("Name")!.Value)));

        private static string PathOf(string name) => $"/{string.Join('/', name.Split('/', StringSplitOptions.RemoveEmptyEntries))}/";

        /// <summary>Whether a folder is in the solution: written, or implied by a folder written inside it.</summary>
        private bool Has(string folder) => Folders().Any(f => f.Path.StartsWith(folder, StringComparison.Ordinal));

        private static string ParentOf(string folder) => folder[..(folder.TrimEnd('/').LastIndexOf('/') + 1)];

        private bool Taken(string path, string? except = null) =>
            Folders().Any(f => f.Path.StartsWith(path, StringComparison.OrdinalIgnoreCase) && !(except is not null && f.Path.StartsWith(except, StringComparison.Ordinal)));

        public override Words? AddFolder(string? parent, string name)
        {
            if (parent is not null && !Has(parent))
            {
                return NoFolder(parent);
            }
            string path = $"{parent ?? "/"}{name}/";
            if (Taken(path))
            {
                return ProjectWords.AlreadyThere(name);
            }
            Element(path);
            return null;
        }

        public override Words? RenameFolder(string folder, string name)
        {
            if (!Has(folder))
            {
                return NoFolder(folder);
            }
            string renamed = $"{ParentOf(folder)}{name}/";
            if (Taken(renamed, except: folder))
            {
                return ProjectWords.AlreadyThere(name);
            }
            Repath(folder, renamed);
            return null;
        }

        /// <summary>Names a folder by another path, the folders inside it with it, as a .slnx names each by its whole path.</summary>
        private void Repath(string folder, string renamed) =>
            xml.Apply([.. Folders().Where(f => f.Path.StartsWith(folder, StringComparison.Ordinal))
                .Select(f => (xml.ValueOf(f.Element, "Name")!.Value, renamed + f.Path[folder.Length..]))
                .Select(v => (v.Value.Start, v.Value.Length, XmlEntities.Encode(v.Item2, xml.Text[v.Value.Start - 1])))]);

        public override Words? RemoveFolder(string folder)
        {
            if (!Folders().Any(f => f.Path.StartsWith(folder, StringComparison.Ordinal)))
            {
                return NoFolder(folder);
            }
            while (Folders().FirstOrDefault(f => f.Path.StartsWith(folder, StringComparison.Ordinal)).Element is { } gone)
            {
                xml.Remove(gone);
            }
            return null;
        }

        public override Words? AddProject(string? folder, string project)
        {
            if (folder is not null && !Has(folder))
            {
                return NoFolder(folder);
            }
            if (Projects().Any(p => p.Path == project))
            {
                return ProjectWords.AlreadyInSolution(NameOf(project));
            }
            if (NamedThere(folder, project) is { } taken)
            {
                return taken;
            }
            // A solution's first project of processors alone gives it those platforms (ProcessorsAlone).
            IReadOnlyList<string>? alone = ProcessorsAlone(project);
            IReadOnlyList<string>? own = alone is not null && !Projects().Any() && xml.Section("Configurations") is null ? alone : null;
            foreach (string platform in own ?? [])
            {
                xml.AddChild("Configurations", $"<Platform Name=\"{XmlEntities.Encode(platform, '"')}\" />");
            }
            // A project of processors alone is mapped from each of the solution's platforms, which would build it as AnyCPU.
            IReadOnlyList<(string Solution, string Project)> mapped = alone is null ? [] : [.. (own ?? SolutionPlatforms()).Select(p => (p, PlatformFor(p, alone)))];
            XElement into = folder is null ? Solution : Element(folder);
            string path = XmlEntities.Encode(Relative(project).Replace('\\', '/'), '"');
            string inside = xml.IndentIn(into);
            string[] says = [.. mapped.Select(m => $"<Platform Solution=\"*|{XmlEntities.Encode(m.Solution, '"')}\" Project=\"{XmlEntities.Encode(m.Project, '"')}\" />"),
                .. SlnxBuilds.HasToBeSaid(project) ? [SlnxBuilds.Said] : Array.Empty<string>()];
            string added = says.Length == 0 ? $"<Project Path=\"{path}\" />"
                : $"<Project Path=\"{path}\">{string.Concat(says.Select(s => $"{xml.NewLine}{inside}{xml.StepIn(into)}{s}"))}{xml.NewLine}{inside}</Project>";
            Put(into, added);
            return null;
        }

        /// <summary>The solution's platforms as its Configurations declare them; Any CPU alone where they declare none.</summary>
        private IReadOnlyList<string> SolutionPlatforms() =>
            Solution.Elements().FirstOrDefault(e => e.Name.LocalName == "Configurations")?.Elements().Where(e => e.Name.LocalName == "Platform")
                .Select(e => e.Attribute("Name")?.Value).OfType<string>().ToList() is { Count: > 0 } declared ? declared : ["Any CPU"];

        public override bool Move(Func<string, string> moved)
        {
            List<(int Start, int Length, string With)> edits = [];
            // A project's or file's Path, and a build dependency's Project.
            foreach (XElement element in Solution.Descendants())
            {
                string? named = element.Name.LocalName switch
                {
                    "Project" or "File" => "Path",
                    "BuildDependency" => "Project",
                    _ => null,
                };
                if (named is null || element.Attribute(named) is not { } attribute || xml.ValueOf(element, named) is not { } span)
                {
                    continue;
                }
                string was = Resolve(attribute.Value);
                if (moved(was) is var now && now != was)
                {
                    edits.Add((span.Start, span.Length, XmlEntities.Encode(Followed(attribute.Value, now, '/'), xml.Text[span.Start - 1])));
                }
            }
            if (edits.Count == 0)
            {
                return false;
            }
            xml.Apply(edits);
            return true;
        }

        public override Words? RemoveProject(string project)
        {
            if (Projects().FirstOrDefault(p => p.Path == project).Element is not { } removed)
            {
                return ProjectWords.NotInSolution(NameOf(project));
            }
            Remove(removed);
            return null;
        }

        public override Words? BuildProject(string project)
        {
            if (Projects().FirstOrDefault(p => p.Path == project).Element is not { } built)
            {
                return ProjectWords.NotInSolution(NameOf(project));
            }
            if (!SlnxBuilds.SaysBuild(built))
            {
                xml.Append(built, SlnxBuilds.Said);
            }
            return null;
        }

        public override Words? MoveProject(string? into, string project)
        {
            if (into is not null && !Has(into))
            {
                return NoFolder(into);
            }
            if (Projects().FirstOrDefault(p => p.Path == project).Element is not { } moved)
            {
                return ProjectWords.NotInSolution(NameOf(project));
            }
            if (NamedThere(into, project, but: moved) is { } taken)
            {
                return taken;
            }
            // As it is written, what it holds with it (its configurations, its build dependencies).
            string written = xml.OuterOf(moved);
            string indent = xml.IndentIn(moved.Parent!);
            Remove(moved);
            XElement holder = into is null ? Solution : Element(into);
            Put(holder, written.Replace(xml.NewLine + indent, xml.NewLine + xml.IndentIn(holder), StringComparison.Ordinal));
            return null;
        }

        /// <summary>Writes a project's element after the last project of what holds it.</summary>
        private void Put(XElement into, string project)
        {
            if (into.Elements().LastOrDefault(e => e.Name.LocalName == "Project") is { } last)
            {
                xml.After(last, project);
            }
            else
            {
                xml.Append(into, project);
            }
        }

        /// <summary>Why a project can't stand in a folder, or at the top: another of its file name does, which MSBuild refuses of a
        /// .slnx whatever their letter case; null where it can.</summary>
        private Words? NamedThere(string? folder, string project, XElement? but = null)
        {
            XElement? holder = folder is null ? Solution : Folders().FirstOrDefault(f => f.Path == folder).Element;
            return holder?.Elements().Any(e => e != but && e.Name.LocalName == "Project" && e.Attribute("Path") is { } path
                && string.Equals(NameOf(Resolve(path.Value)), NameOf(project), StringComparison.OrdinalIgnoreCase)) != true ? null
                : folder is null ? ProjectWords.NamedAtTop(NameOf(project)) : ProjectWords.NamedInFolder(NameOf(project), folder.Trim('/').Split('/')[^1]);
        }

        public override Words? MoveFolder(string? into, string folder)
        {
            if (!Has(folder) || into is not null && !Has(into))
            {
                return NoFolder(Has(folder) ? into! : folder);
            }
            string name = folder.Trim('/').Split('/')[^1];
            string moved = $"{into ?? "/"}{name}/";
            if (Inside(into, folder))
            {
                return ProjectWords.FolderIntoItself(name);
            }
            if (Taken(moved, except: folder))
            {
                return ProjectWords.AlreadyThere(name);
            }
            // The folder it leaves is written where only it said there was one, so that one stays.
            string from = ParentOf(folder);
            Repath(folder, moved);
            if (from != "/" && !Has(from))
            {
                Element(from);
            }
            return null;
        }

        public override Words? AddFile(string folder, string path)
        {
            if (!Has(folder))
            {
                return NoFolder(folder);
            }
            XElement into = Element(folder);
            if (Files(into).Any(f => f.Path == path))
            {
                return ProjectWords.AlreadyInFolder(Path.GetFileName(path), folder.Split('/', StringSplitOptions.RemoveEmptyEntries)[^1]);
            }
            // Files come before projects in a folder, as Visual Studio writes them.
            string added = $"<File Path=\"{XmlEntities.Encode(Relative(path).Replace('\\', '/'), '"')}\" />";
            if (into.Elements().LastOrDefault(e => e.Name.LocalName == "File") is { } last)
            {
                xml.After(last, added);
            }
            else if (into.Elements().FirstOrDefault(e => e.Name.LocalName == "Project") is { } first)
            {
                xml.Before(first, added);
            }
            else
            {
                xml.Append(into, added);
            }
            return null;
        }

        public override Words? RemoveFile(string folder, string path)
        {
            XElement? removed = Folders().Where(f => f.Path == folder).SelectMany(f => Files(f.Element)).FirstOrDefault(f => f.Path == path).Element;
            if (removed is null)
            {
                return ProjectWords.NotInFolder(Path.GetFileName(path), folder.Trim('/'));
            }
            Remove(removed);
            return null;
        }

        private IEnumerable<(XElement Element, string Path)> Projects() =>
            Solution.Descendants().Where(e => e.Name.LocalName == "Project" && e.Attribute("Path") is not null).Select(e => (e, Resolve(e.Attribute("Path")!.Value)));

        private IEnumerable<(XElement Element, string Path)> Files(XElement folder) =>
            folder.Elements().Where(e => e.Name.LocalName == "File" && e.Attribute("Path") is not null).Select(e => (e, Resolve(e.Attribute("Path")!.Value)));

        /// <summary>A folder's own element, written now if the folder was only implied: among the folders in order of their
        /// paths, before the solution's own projects, as Visual Studio writes them. As the text reads once it is written.</summary>
        private XElement Element(string folder)
        {
            if (Folders().FirstOrDefault(f => f.Path == folder).Element is { } written)
            {
                return written;
            }
            string made = $"<Folder Name=\"{XmlEntities.Encode(folder, '"')}\" />";
            if (Folders().FirstOrDefault(f => string.Compare(f.Path, folder, StringComparison.OrdinalIgnoreCase) > 0).Element is { } next)
            {
                xml.Before(next, made);
            }
            else if (Folders().LastOrDefault().Element is { } last)
            {
                xml.After(last, made);
            }
            else if (Solution.Elements().FirstOrDefault(e => e.Name.LocalName == "Project") is { } project)
            {
                xml.Before(project, made);
            }
            else
            {
                xml.Append(Solution, made);
            }
            return Folders().First(f => f.Path == folder).Element;
        }

        /// <summary>Takes an element out with its line; a folder left with nothing in it closes itself.</summary>
        private void Remove(XElement element)
        {
            string? holder = element.Parent is { } parent && parent != Solution && parent.Attribute("Name") is { } name ? PathOf(name.Value) : null;
            xml.Remove(element);
            if (holder is not null && Folders().FirstOrDefault(f => f.Path == holder).Element is { } folder
                && !folder.Elements().Any() && folder.Nodes().All(n => n is XText { Value: var text } && string.IsNullOrWhiteSpace(text)) && xml.InnerOf(folder) is not null)
            {
                xml.Replace(folder, xml.StartTag(folder) + " />");
            }
        }
    }
}

/// <summary>What a solution holds that moves from one of its folders to another.</summary>
public enum SolutionPlaceKind
{
    Project,
    Folder,
    File,
}

/// <summary>A project or a file by its canonical path, or a solution folder by its path in the solution, and for a file the folder
/// that lists it.</summary>
public sealed record SolutionPlace(SolutionPlaceKind Kind, string Path, string? Holder = null);
