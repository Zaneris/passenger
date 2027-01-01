using System.Collections.Immutable;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Unity;

/// <summary>A Unity project's text-serialized assets (<see cref="UnityAssetFile"/>) and the guids its .meta files give its
/// files, under its own folders (<see cref="UnityProject.OwnFolders"/>, never Library), found by one walk of them the first
/// time the project is asked about (<see cref="FolderWalk"/>), then followed through the folder's watcher: a file written is
/// read again, one come or gone put in or taken out, the folders walked again only when changes were lost. An open file is
/// read as the editor has it. Its fetched packages' scripts are known by their guids alone, their .meta files under
/// Library/PackageCache read once, again as Unity resolves the packages anew. Asked on the UI thread; every read is made off it.</summary>
public sealed class UnityAssetIndex
{
    private readonly Dictionary<string, Project> projects = new(PathNames.Comparer);

    /// <summary>The open files' texts now, which an open asset is read from.</summary>
    public Func<OpenTexts> Texts { get; init; } = () => OpenTexts.None;

    /// <summary>An asset or .meta of a project asked about came, went or was written, on the UI thread.</summary>
    public event EventHandler? Changed;

    /// <summary>A settings file or actions asset of a project asked about came, went or was written, on the UI thread: what
    /// its scripts' strings are checked against changed.</summary>
    public event EventHandler? SettingsChanged;

    /// <summary>A project's assets as they stand, by its folder (canonical).</summary>
    public async Task<UnityAssets> AssetsAsync(string folder)
    {
        UiThread.Check();
        if (!projects.TryGetValue(folder, out Project? project))
        {
            projects[folder] = project = new Project(folder);
        }
        return await project.Turn.RunAsync(() => ReadAsync(project));
    }

    /// <summary>For a test: the next read of a project's assets held as it begins, until let go, as a large scene holds it.</summary>
    public CheckHold HoldNextRead() => holding = new CheckHold();

    /// <summary>For a test: a project's next reading held once it has parsed (<see cref="ReadInTurn.HoldNextParse"/>).</summary>
    public CheckHold HoldNextParse(string folder) => projects[folder].Turn.HoldNextParse();

    /// <summary>For a test: a project's next walk held once it has ended (<see cref="ReadInTurn.HoldNextWalk"/>).</summary>
    public CheckHold HoldNextWalk(string folder) => projects[folder].Turn.HoldNextWalk();

    private CheckHold? holding;

    private async Task<UnityAssets> ReadAsync(Project project)
    {
        if (holding is { } hold)
        {
            holding = null;
            await hold.HoldAsync();
        }
        // What this reading goes by, whatever is lost meanwhile: the next one walks the project again.
        Task<HashSet<string>> walking = project.Walking ??= BackgroundWork.Run(() => UnityProject.OwnFolders(project.Folder).Where(Directory.Exists)
            .SelectMany(own => FolderWalk.Files(own, built: true)).Where(Read)
            .Concat(Settings(project.Folder).Where(File.Exists)).ToHashSet(PathNames.Comparer));
        HashSet<string> walked = await project.Turn.WalkedAsync(walking);
        HashSet<string> paths = await ReadInTurn.LandAsync(walked, project.During, path => Read(path) || Raw(path), project.Come, files => project.Walking == walking ? project.Paths ??= files : files);
        project.Packaging ??= BackgroundWork.Run(() => Packaged(project.Folder));
        IReadOnlyDictionary<string, string> packaged = await project.Packaging;
        await ReadInTurn.CameAsync(project.Come, Read, paths, project.Dirty);
        OpenTexts texts = Texts();
        List<(string Path, TextSnapshot? Open)> unread = Unread(project, paths, texts);
        if (unread.Count == 0 && project.Gone.Count == 0 && project.Assets is { } kept && kept.Packaged == packaged)
        {
            return kept;
        }
        await project.Turn.TakeInAsync(unread, Parsed, read => Taken(read.Path, read.Open, read.File, read.Guid, read.Text), project.Gone, gone => Taken(gone, null, null, null, null), () => project.Paths);
        return project.Assets = new UnityAssets(project.Folder, project.Files, project.Guids, project.PathsByGuid, project.Raw, packaged);

        bool Taken(string path, TextSnapshot? open, UnityAssetFile? file, string? guid, string? text)
        {
            project.Take(path, open, file, guid, text);
            return true;
        }
    }

    /// <summary>The scripts of a project's fetched packages by the guids their .meta files give them.</summary>
    private static IReadOnlyDictionary<string, string> Packaged(string folder)
    {
        Dictionary<string, string> scripts = new(StringComparer.OrdinalIgnoreCase);
        string cache = Path.Combine(folder, UnityProject.PackageCache);
        if (!Directory.Exists(cache))
        {
            return scripts;
        }
        foreach (string meta in FolderWalk.Files(cache, built: true).Where(p => p.EndsWith(".cs.meta", StringComparison.OrdinalIgnoreCase)))
        {
            if (EditorArea.ReadText(meta) is { } text && UnityAssetFile.GuidOf(text) is { } guid)
            {
                scripts.TryAdd(guid, meta[..^".meta".Length]);
            }
        }
        return scripts;
    }

    /// <summary>The files of a project to read again (<see cref="ReadInTurn.Unread"/>), it primed from then on.</summary>
    private static List<(string Path, TextSnapshot? Open)> Unread(Project project, HashSet<string> paths, OpenTexts texts)
    {
        List<(string Path, TextSnapshot? Open)> unread = ReadInTurn.Unread(paths, project.Primed, project.Files.Keys.Concat(project.Guids.Keys).Concat(project.Raw.Keys),
            project.Gone, project.Dirty, project.FromOpen, path => project.ReadFrom.GetValueOrDefault(path), texts);
        // Of the walk in force alone: one begun after changes were lost has every file read.
        project.Primed = project.Paths == paths;
        return unread;
    }

    /// <summary>Whether a file of a project's own folders is one the index reads: an asset Unity may serialize as text, a
    /// .meta, or an Input System's actions asset.</summary>
    private static bool Read(string path) => UnityAssetFile.IsAsset(path) || IsMeta(path) || IsActions(path);

    private static bool IsActions(string path) => path.EndsWith(UnityProjectNames.ActionsExtension, StringComparison.OrdinalIgnoreCase);

    /// <summary>The settings files of a project its scripts' strings are checked against.</summary>
    private static IReadOnlyList<string> Settings(string folder) =>
        [Path.Combine(folder, UnityProjectNames.TagManager), Path.Combine(folder, UnityProjectNames.BuildSettings), Path.Combine(folder, UnityProjectNames.InputManager)];

    /// <summary>Whether a file is kept as text, what a project's names are read from: a settings file, an actions asset.</summary>
    private static bool Raw(string path) => IsActions(path) || Path.GetDirectoryName(path) is { } folder && Path.GetFileName(folder) == "ProjectSettings";

    private static bool IsMeta(string path) => path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase);

    /// <summary>A file the index reads, from its open text or the disk: an asset parsed (none for one Unity keeps in binary),
    /// or the guid a .meta gives the file beside it.</summary>
    private static (string Path, TextSnapshot? Open, UnityAssetFile? File, string? Guid, string? Text) Parsed(string path, TextSnapshot? open)
    {
        if (IsMeta(path))
        {
            return (path, open, null, (open?.ToString() ?? EditorArea.ReadText(path)) is { } meta ? UnityAssetFile.GuidOf(meta) : null, null);
        }
        if (Raw(path))
        {
            return (path, open, null, null, open?.ToString() ?? EditorArea.ReadText(path));
        }
        if (open is null && !StartsAsText(path))
        {
            return (path, null, null, null, null);
        }
        string? text = open?.ToString() ?? EditorArea.ReadText(path);
        return (path, open, text is not null && UnityAssetFile.IsText(text) ? UnityAssetFile.Parse(text) : null, null, null);
    }

    /// <summary>Whether a file begins as Unity's text serialization does, read from its first bytes alone.</summary>
    private static bool StartsAsText(string path)
    {
        try
        {
            using FileStream file = File.OpenRead(path);
            Span<byte> start = stackalloc byte[UnityAssetNames.TextStart.Length];
            return file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false) == start.Length && start.SequenceEqual(UnityAssetNames.TextStart);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Files written: an asset or .meta of a project asked about is read again when next asked.</summary>
    public void FilesChanged(IEnumerable<string> paths)
    {
        bool changed = false;
        bool settings = false;
        foreach (string path in paths)
        {
            foreach (Project project in projects.Values.Where(p => PathNames.Same(path, UnityManifest.LockIn(p.Folder))))
            {
                project.Packaging = null;
                changed = true;
            }
            foreach (Project project in projects.Values.Where(p => p.Paths?.Contains(path) == true))
            {
                project.Dirty.Add(path);
                project.Assets = null;
                changed = true;
                settings |= Raw(path);
            }
        }
        Tell(changed, settings);
    }

    private void Tell(bool changed, bool settings)
    {
        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
        if (settings)
        {
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Files or folders come or gone: an asset or .meta put in or taken out, a folder's walked for its own; with
    /// <paramref name="every"/> (changes lost) each project's folders walked again.</summary>
    public void CameOrWent(IEnumerable<string> paths, bool every = false)
    {
        bool changed = false;
        bool settings = false;
        foreach (Project project in projects.Values)
        {
            if (every)
            {
                project.Walking = null;
                project.Paths = null;
                project.During.Clear();
                project.Primed = false;
                project.Assets = null;
                changed = settings = true;
                continue;
            }
            foreach (string path in paths.Where(p => UnityProject.OwnFolders(project.Folder).Any(own => PathNames.IsUnder(p, own)) || Settings(project.Folder).Contains(p, PathNames.Comparer)))
            {
                if (project.Paths is not { } known)
                {
                    // Looked at again once the walk under way lands, which may have passed its place already.
                    if (project.Walking is not null)
                    {
                        project.During.Add(path);
                    }
                    continue;
                }
                if ((Read(path) || Raw(path)) && !Directory.Exists(path))
                {
                    if (File.Exists(path) ? known.Add(path) | project.Dirty.Add(path) : known.Remove(path) && project.Gone.Add(path))
                    {
                        project.Assets = null;
                        changed = true;
                        settings |= Raw(path);
                    }
                }
                else if (ReadInTurn.FolderCameOrWent(path, known, project.Gone, project.Come))
                {
                    project.Assets = null;
                    changed = true;
                }
            }
        }
        Tell(changed, settings);
    }

    private sealed class Project(string folder)
    {
        public string Folder => folder;

        /// <summary>The read of its fetched packages' scripts' guids, begun the first time it is asked about and again once
        /// Unity resolved its packages anew.</summary>
        public Task<IReadOnlyDictionary<string, string>>? Packaging { get; set; }

        /// <summary>The walk of its own folders, begun the first time it is asked about.</summary>
        public Task<HashSet<string>>? Walking { get; set; }

        /// <summary>Its assets' and .meta files' paths, from the walk and what came and went since.</summary>
        public HashSet<string>? Paths { get; set; }

        public HashSet<string> Dirty { get; } = new(PathNames.Comparer);

        public HashSet<string> Gone { get; } = new(PathNames.Comparer);

        /// <summary>What came or went while the project was walked (<see cref="ReadInTurn.Landed"/>).</summary>
        public HashSet<string> During { get; } = new(PathNames.Comparer);

        /// <summary>Folders come since it was walked, walked for their files as it is next asked about.</summary>
        public List<string> Come { get; } = [];

        /// <summary>The files last read from an open text, read again from the disk once closed, with that text.</summary>
        public HashSet<string> FromOpen { get; } = new(PathNames.Comparer);

        public Dictionary<string, TextSnapshot?> ReadFrom { get; } = new(PathNames.Comparer);

        public bool Primed { get; set; }

        public UnityAssets? Assets { get; set; }

        /// <summary>Its readings, one at a time.</summary>
        public ReadInTurn Turn { get; } = new();

        /// <summary>Its assets read as text, by path, changed a file at a time.</summary>
        public ImmutableDictionary<string, UnityAssetFile> Files { get; private set; } = ImmutableDictionary.Create<string, UnityAssetFile>(PathNames.Comparer);

        /// <summary>The guid each .meta gives, by the .meta's path, and the file each guid is of.</summary>
        public ImmutableDictionary<string, string> Guids { get; private set; } = ImmutableDictionary.Create<string, string>(PathNames.Comparer);

        public ImmutableDictionary<string, string> PathsByGuid { get; private set; } = ImmutableDictionary.Create<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Its settings files' and actions assets' texts, by path.</summary>
        public ImmutableDictionary<string, string> Raw { get; private set; } = ImmutableDictionary.Create<string, string>(PathNames.Comparer);

        /// <summary>A file's reading put in its place (or taken out, for none).</summary>
        public void Take(string path, TextSnapshot? open, UnityAssetFile? file, string? guid, string? text)
        {
            Files = Files.Remove(path);
            Raw = text is null ? Raw.Remove(path) : Raw.SetItem(path, text);
            if (Guids.TryGetValue(path, out string? was))
            {
                Guids = Guids.Remove(path);
                if (PathsByGuid.TryGetValue(was, out string? of) && PathNames.Same(of, path[..^".meta".Length]))
                {
                    PathsByGuid = PathsByGuid.Remove(was);
                }
            }
            if (file is not null)
            {
                Files = Files.SetItem(path, file);
            }
            if (guid is not null)
            {
                Guids = Guids.SetItem(path, guid);
                PathsByGuid = PathsByGuid.SetItem(guid, path[..^".meta".Length]);
            }
            ReadFrom[path] = open;
            if (open is not null && (file is not null || guid is not null || text is not null))
            {
                FromOpen.Add(path);
            }
            else
            {
                FromOpen.Remove(path);
            }
        }
    }
}
