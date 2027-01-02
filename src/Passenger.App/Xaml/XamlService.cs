using System.Runtime.CompilerServices;
using Avalonia.Threading;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages.CSharp;
using Passenger.Text;
using Passenger.Workspace;
using Passenger.Xaml;
using Passenger.Xaml.Features;
using Passenger.Xaml.Projects;
using Passenger.Xaml.Syntax;

namespace Passenger.App.Xaml;

/// <summary>XAML for a folder's session: each project with XAML Passenger reads (an Avalonia or WPF project) loaded the first time one of
/// its files opens, wholly off the UI thread (its project file and restore read, its assemblies and C#), and kept current
/// as its C# and XAML change (typed in an open file, or written on disk); every open XAML file given a
/// <see cref="XamlDocument"/>. A UI-thread object: the loads and reads run on the thread pool, each project's builder
/// taking its own lock.</summary>
public sealed class XamlService : IDisposable
{
    /// <summary>How long typing in a C# file pauses before the XAML that names its types reads it again.</summary>
    private static readonly TimeSpan SourceSettle = TimeSpan.FromMilliseconds(500);

    /// <summary>Where the <c>dotnet</c> that builds a project keeps its packs, which hold the framework's reference
    /// assemblies (<see cref="Dotnet.WorkloadsAsync"/>); found off the UI thread, as finding it may wait for the login
    /// shell's environment.</summary>
    internal static async Task<WorkloadFolders?> DotnetAsync(string project)
    {
        try
        {
            return await Dotnet.WorkloadsAsync(Path.GetDirectoryName(project));
        }
        catch (FileNotFoundException)
        {
            // No SDK: the framework's reference assemblies are not read, the packages' still are.
            return null;
        }
    }

    private readonly Dictionary<string, XamlLoading> projects = new(PathNames.Comparer);

    /// <summary>Each library's own XAML being read (a theme's, from its Source Link), by the folder its files are kept in
    /// (<see cref="LibrarySources.EntryOf"/>).</summary>
    private readonly Dictionary<string, XamlLoading> libraries = new(PathNames.Comparer);
    private readonly Dictionary<OpenDocument, XamlDocument> documents = [];

    /// <summary>The open XAML files no project was found for yet, looked for again as the window lists its projects
    /// (<see cref="ProjectsListed"/>).</summary>
    private readonly HashSet<OpenDocument> unplaced = [];
    private readonly Dictionary<OpenDocument, TypedSource> sources = [];
    private readonly List<SourcesPending> pending = [];

    /// <summary>Each project's last ask of the language server for what its source generators add (<see cref="AskGenerated"/>),
    /// which its next waits for.</summary>
    private readonly Dictionary<string, Task> generatedAsked = new(PathNames.Comparer);

    /// <summary>The files each project and those it references give their source generators, as the server last told
    /// (<see cref="AskGenerated"/>): one written asks again what they make.</summary>
    private readonly Dictionary<string, HashSet<string>> generatorInputs = new(PathNames.Comparer);

    /// <summary>How long a file given to generators is waited for, from its write, until the server holds it as written.</summary>
    private static TimeSpan InputHeld => Waits.Of(TimeSpan.FromSeconds(10));

    /// <summary>How often the server is asked again whether it holds such a file as written.</summary>
    private static readonly TimeSpan InputAskedEvery = TimeSpan.FromMilliseconds(50);

    /// <summary>The changes of the projects' C# under way off the UI thread (<see cref="UpdateAsync"/>), each one's end awaited by <see cref="CurrentAsync"/>.</summary>
    private Task updating = Task.CompletedTask;

    /// <summary>The projects whose folders were found holding no XAML, not looked in again until a XAML file comes.</summary>
    private readonly HashSet<string> withoutXaml = new(PathNames.Comparer);

    /// <summary>How many times files came that may be XAML where a project was found without any.</summary>
    private int xamlMayHaveCome;

    private int filesWalked;
    private bool disposed;

    /// <summary>The next text of an open C# file held by a test (<see cref="HoldNextText"/>): what it waits for, and done
    /// once it waits.</summary>
    private (Task Until, TaskCompletionSource Holding)? textHeld;

    /// <summary>What the next project's load waits for before it begins (<see cref="HoldNextLoad"/>); null when nothing.</summary>
    private Task? loadHeld;

    /// <summary>A project's types or XAML files were read again; raised on the UI thread.</summary>
    public event EventHandler<XamlProject>? ProjectChanged;

    /// <summary>An open XAML file's text changed; raised on the UI thread.</summary>
    public event EventHandler<OpenDocument>? Edited;

    /// <summary>Where a library's own files come from (a theme's XAML for go to declaration): its Source Link, through the
    /// symbol servers the window's settings allow, as its session sets it; asking none until set.</summary>
    public ILibraryFiles LibraryFiles { get; set; } = new SourceLink(() => []);

    /// <summary>The C# project the window lists that holds a file (<see cref="ProjectSession.ProjectOf"/>), the project of a
    /// file the walk up from it finds none for: one the person opened, in a folder the walk passes over as another account's.
    /// UI thread.</summary>
    public Func<string, string?>? Listed { get; set; }

    /// <summary>The C# projects the window lists, by their files, one of which a library's own XAML is read for. UI thread.</summary>
    public Func<IReadOnlyList<string>>? Projects { get; set; }

    /// <summary>What MSBuild's evaluation says of a project, by its path, asked from any thread: where its assets file,
    /// packages and build are, which a project's XAML and preview take before what its folders suggest.</summary>
    public Func<string, ProjectEvaluation?>? Evaluations { get; set; }

    /// <summary>The projects whose evaluation moved their restore or build are read again, so their XAML and preview take
    /// what it now names.</summary>
    public void EvaluationsChanged(IReadOnlyCollection<string> projectPaths)
    {
        UiThread.Check();
        foreach (XamlDocument document in documents.Values.Where(d => projectPaths.Contains(d.Loading.ProjectPath, PathNames.Comparer)))
        {
            document.Choose(ChosenFramework(document));
        }
        foreach (XamlLoading loading in projects.Values.Where(l => projectPaths.Contains(l.ProjectPath, PathNames.Comparer)).ToList())
        {
            Reload(loading);
        }
    }

    /// <summary>The design-time builds landed, writing the code they make again: each project read reads the assembly
    /// attributes MSBuild writes for it again (<see cref="XamlProjectBuilder.MadeWritten"/>), its XAML checked again where
    /// they changed.</summary>
    public void MadeWritten()
    {
        UiThread.Check();
        foreach (XamlLoading loading in projects.Values.ToList())
        {
            IdeErrors.Observe(UpdateAsync(loading, builder => builder.MadeWritten()));
        }
    }

    /// <summary>The C# language server of the session, which checks a MAUI file's expressions and reruns MAUI's source
    /// generator over it as it is typed; null before one has started.</summary>
    public Func<Passenger.Lsp.RoslynSession?>? Server { get; set; }

    /// <summary>A XAML file's C# expression as Passenger's extension in the server takes it.</summary>
    internal static Roslyn.Extension.MauiExpression Asked(XamlExpression expression) =>
        new(expression.Attribute.RawValue, expression.RootType, expression.DataType, expression.EventOwner, expression.EventName, expression.Types);

    /// <summary>The open files' texts as the editor has them now, each a snapshot any thread reads, for the .resx and XLIFF
    /// files a XAML file's localized strings are read from off the UI thread; none open without it.</summary>
    public Func<Func<string, TextSnapshot?>>? Snapshots { get; set; }

    /// <summary>The open files' texts as the editor has them now (<see cref="Snapshots"/>), taken on the UI thread.</summary>
    internal Func<string, TextSnapshot?> OpenSnapshots()
    {
        UiThread.Check();
        return Snapshots?.Invoke() ?? (_ => null);
    }

    /// <summary>A .resx or XLIFF file changed: each open XAML file that reads localized strings is checked again; no other.</summary>
    public void LocalizationChanged()
    {
        UiThread.Check();
        foreach (XamlDocument document in documents.Values.Where(d => d.ReadsLocalized))
        {
            document.Recheck();
        }
    }

    /// <summary>The C# language server has loaded the projects, first or again: each open file whose check asks it is checked
    /// again, as one checked while it loaded was answered nothing, and one checked before a restore had no generator to run;
    /// and each project read is told anew what the generators add to its types (<see cref="AskGenerated"/>).</summary>
    public void ServerLoaded()
    {
        UiThread.Check();
        foreach (XamlDocument document in documents.Values.Where(d => d.AsksServer))
        {
            document.Recheck();
        }
        foreach (XamlLoading loading in projects.Values.Where(l => l.Loaded.IsCompletedSuccessfully && l.Loaded.Result is not null).ToList())
        {
            AskGenerated(loading, null);
        }
    }

    /// <summary>Whether a path is a XAML file Passenger reads, by its name.</summary>
    public static bool IsXaml(string path) => Languages.Language.ForPath(path) == Languages.Language.Xaml;

    /// <summary>An open file's XAML, null for a file that is not XAML of a C# project.</summary>
    public XamlDocument? For(OpenDocument document) => documents.GetValueOrDefault(document);

    public IReadOnlyCollection<XamlDocument> Documents => documents.Values;

    /// <summary>A XAML file read as the editor has it, else as on disk, against its project as it stands (an open file's
    /// own read, <see cref="XamlDocument.FileAsync"/>); null for a file of no C# project, or of one whose XAML Passenger
    /// does not read.</summary>
    public async Task<XamlFile?> FileAsync(string path)
    {
        UiThread.Check();
        if (documents.Values.FirstOrDefault(d => PathNames.Same(d.Document.Path, path)) is { } open)
        {
            return await open.FileAsync();
        }
        if (disposed || !IsXaml(path) || ProjectOf(path) is not { } loading || await loading.Builder is not { } builder || await loading.Loaded is null)
        {
            return null;
        }
        XamlProject project = builder.Current;
        Func<string, TextSnapshot?> texts = OpenSnapshots();
        return await BackgroundWork.Run(() => (texts(path) ?? EditorArea.Read(path)) is { } text ? XamlDocument.Read(path, text.ToString(), project, null) : null);
    }

    /// <summary>The project a XAML file is in as its XAML is read, its load begun if it has not been; null for a file of no
    /// C# project, or of one whose XAML Passenger does not read.</summary>
    public Task<XamlProject?> ProjectAsync(string path)
    {
        UiThread.Check();
        return !disposed && IsXaml(path) && ProjectOf(path) is { } loading ? loading.Loaded : Task.FromResult<XamlProject?>(null);
    }

    /// <summary>The project a Web Forms page is in, read for the types it names as XAML's are, its load begun if it has not been, as
    /// it stands; a web site of no project file by its Web.config (<see cref="Sites"/>). Null for a page of neither, or of a
    /// project that isn't .NET Framework's.</summary>
    public async Task<XamlProject?> SiteAsync(string path)
    {
        UiThread.Check();
        while (!disposed && (ConfigOf(Sites?.Invoke(path)) ?? Listed?.Invoke(path) ?? ProjectFile(path, "*.csproj", "*.vbproj")
            ?? ConfigOf(Passenger.Xaml.Pages.PageConfig.SiteOf(path, OpenFolder?.Invoke()))) is { } project)
        {
            XamlLoading loading = LoadingOf(project);
            if (await loading.Loaded is null)
            {
                return null;
            }
            if (projects.GetValueOrDefault(project) == loading && await loading.Builder is { } builder)
            {
                if (!await BackgroundWork.Run(() => builder.IsBehindBin))
                {
                    return builder.Current;
                }
                if (projects.GetValueOrDefault(project) == loading)
                {
                    Reload(loading);
                }
            }
        }
        return null;
    }

    /// <summary>A site's Web.config, by which it is read; null for none.</summary>
    private static string? ConfigOf(string? site) => site is null ? null : Passenger.Xaml.Pages.PageConfig.ConfigIn(site);

    /// <summary>The folder of the web site of no project file the window lists that holds a file; null for a file in none. UI thread.</summary>
    public Func<string, string?>? Sites { get; set; }

    /// <summary>The folder open, no site being looked for above it. UI thread.</summary>
    public Func<string?>? OpenFolder { get; set; }

    /// <summary>An open XAML file's text as it stands, by its path; null when it is not open.</summary>
    public TextSnapshot? OpenText(string path)
    {
        UiThread.Check();
        return documents.Keys.FirstOrDefault(d => PathNames.Same(d.Path, path))?.Text.Snapshot;
    }

    /// <summary>Gives an open XAML file of a C# project its share of the project's XAML, and follows an open C# file as it
    /// is typed, so the XAML naming its types sees them.</summary>
    public void Attach(OpenDocument document)
    {
        UiThread.Check();
        if (disposed || documents.ContainsKey(document) || sources.ContainsKey(document))
        {
            return;
        }
        // A library's own XAML Passenger keeps (a theme's, from its Source Link) is read for a project referencing it.
        (string Folder, string Name)? entry = IsXaml(document.Path) ? LibrarySources.EntryOf(document.Path) : null;
        if (IsXaml(document.Path) && (entry is not null || !PathNames.Within(document.Path, LibrarySources.Folder)))
        {
            if ((entry is { } library ? LibraryOf(library) : ProjectOf(document.Path)) is { } loading)
            {
                unplaced.Remove(document);
                XamlDocument xaml = new(this, document, loading);
                documents[document] = xaml;
                foreach (SourcesPending change in pending)
                {
                    change.Hold(xaml);
                }
            }
            else
            {
                unplaced.Add(document);
            }
            return;
        }
        if (document.Language == Languages.Language.CSharp)
        {
            // Only a file a XAML project may read waits for a pause: each wait holds background work half a second.
            Debounce wait = new(SourceSettle, () => SourceTypedAsync(document), () => Pending(Reading(document.Path)));
            EventHandler<DocumentChangedEventArgs> handler = (_, _) =>
            {
                if (Reading(document.Path).Any())
                {
                    wait.Restart();
                }
            };
            document.Text.Changed += handler;
            document.Parsed += OnParsed;
            sources[document] = new TypedSource(handler, wait);
        }
    }

    /// <summary>The window has read its projects, first or again: each open XAML file no project was found for looks again,
    /// as does each library's no project was found to read it for.</summary>
    public void ProjectsListed()
    {
        UiThread.Check();
        foreach (OpenDocument document in unplaced.ToList())
        {
            Attach(document);
        }
        foreach ((string folder, XamlLoading unread) in libraries.ToList())
        {
            if (!(unread.Builder.IsCompletedSuccessfully && unread.Builder.Result is null))
            {
                continue;
            }
            libraries.Remove(folder);
            XamlLoading again = LibraryOf((folder, unread.AssemblyName));
            foreach (XamlDocument document in documents.Values.Where(d => d.Loading == unread))
            {
                document.Follow(again);
            }
        }
    }

    public void Detach(OpenDocument document)
    {
        UiThread.Check();
        unplaced.Remove(document);
        if (documents.Remove(document, out XamlDocument? xaml))
        {
            xaml.Dispose();
        }
        if (sources.Remove(document, out TypedSource? source))
        {
            document.Text.Changed -= source.Handler;
            document.Parsed -= OnParsed;
            bool typed = source.Wait.IsWaiting;
            source.Wait.Stop();
            if (typed)
            {
                // Closed before its typing paused (saved as it closed), it is read from the disk now, not once the watcher hears.
                FilesChanged([document.Path]);
            }
        }
    }

    /// <summary>How many files Find Usages and Safe Delete have looked at for XAML in projects not yet read, for a test.</summary>
    public int FilesWalked => Volatile.Read(ref filesWalked);

    /// <summary>How many projects' XAML (and with it all their C#) has been read, for a test.</summary>
    public int ProjectsRead { get; private set; }

    /// <summary>Files or folders came or went (<paramref name="every"/>: changes the watcher lost): a project found holding
    /// no XAML is looked in again once a XAML file, or what may be a folder holding one, came or went in or above its
    /// folder.</summary>
    public void CameOrWent(IEnumerable<string> paths, bool every = false)
    {
        UiThread.Check();
        List<string> named = every ? [] : [.. paths.Where(p => IsXaml(p) || Languages.Language.ForPath(p) == Languages.Language.PlainText)];
        if (!every && named.Count == 0)
        {
            return;
        }
        xamlMayHaveCome++;
        if (every)
        {
            withoutXaml.Clear();
            return;
        }
        withoutXaml.RemoveWhere(project => Path.GetDirectoryName(project) is { } folder && named.Any(p => PathNames.Within(p, folder) || PathNames.Within(folder, p)));
    }

    /// <summary>Files changed on disk: a project's C# or XAML read again where it changed, a project file or restore (its
    /// assets) loading the whole project again, and a file given its source generators (a .resx, an additional file) asking
    /// again what they make once the server holds it as written.</summary>
    public void FilesChanged(IEnumerable<string> paths)
    {
        UiThread.Check();
        IReadOnlyCollection<string> written = paths as IReadOnlyCollection<string> ?? [.. paths];
        foreach ((string project, HashSet<string> inputs) in generatorInputs)
        {
            if (projects.GetValueOrDefault(project) is { } fed && written.Where(inputs.Contains).ToList() is { Count: > 0 } given)
            {
                AskGenerated(fed, null, given);
            }
        }
        foreach (IGrouping<XamlLoading, string> changed in written.SelectMany(p => OwnersOf(p).Select(owner => (Path: p, Owner: owner)))
            .GroupBy(p => p.Owner, p => p.Path))
        {
            XamlLoading loading = changed.Key;
            List<string> files = [.. changed];
            if (files.Any(f => f.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".vbproj", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(f) == "project.assets.json"
                || PathNames.Same(f, loading.ProjectPath)))
            {
                Reload(loading);
                continue;
            }
            HashSet<string> open = [.. documents.Keys.Select(d => d.Path)];
            Dictionary<string, (TypedSource Source, TextSnapshot Text, int Version)> typed = new(StringComparer.Ordinal);
            foreach ((OpenDocument document, TypedSource source) in sources)
            {
                typed[document.Path] = (source, document.Text.Snapshot, document.Text.Version);
            }
            IdeErrors.Observe(UpdateAsync(loading, builder =>
            {
                XamlProject? made = null;
                foreach (string file in files)
                {
                    if (file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                    {
                        // An open file's types are its editor's text, which the disk's may be behind; a file deleted goes.
                        made = (typed.TryGetValue(file, out (TypedSource Source, TextSnapshot Text, int Version) editor) && File.Exists(file)
                            ? editor.Source.Give(builder, file, editor.Text, editor.Version)
                            : builder.SourceChanged(file, null)) ?? made;
                    }
                    // A referenced project's dictionary is taken as it is on disk, open or not: what a build takes.
                    else if (builder.Merges(file) || (builder.Owns(file) && !open.Contains(file)))
                    {
                        made = builder.XamlChanged(file, null);
                    }
                }
                return made;
            }));
            if (files.Where(f => f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)).ToList() is { Count: > 0 } code)
            {
                AskGenerated(loading, code);
            }
        }
    }

    /// <summary>An open XAML file's text changed (<see cref="Edited"/>).</summary>
    internal void Typed(XamlDocument changed) => Edited?.Invoke(this, changed.Document);

    /// <summary>An open XAML file's resources, includes or names changed as it was typed: the project's other open files
    /// are checked again against them.</summary>
    internal void Summarised(XamlDocument changed)
    {
        foreach (XamlDocument document in documents.Values.Where(d => d != changed && d.Loading.ProjectPath == changed.Loading.ProjectPath))
        {
            document.ProjectChanged();
        }
    }

    /// <summary>A build ended: each open XAML file takes the XAML compiler's problems in it, in place of the last build's,
    /// those of a multi-targeted project's inner builds shown for the framework chosen alone. A site whose own types are
    /// known as of a build is read again.</summary>
    public void Built(IReadOnlyList<Run.Problem> problems)
    {
        UiThread.Check();
        foreach (XamlLoading loading in projects.Values.Where(l => l.Loaded.IsCompletedSuccessfully && l.Loaded.Result is { Dialect: Passenger.Xaml.Dialects.PagesDialect, Unread.Count: > 0 }).ToList())
        {
            Reload(loading);
        }
        foreach (XamlDocument document in documents.Values)
        {
            document.Built(problems.Where(p => p.Path is { } path && PathNames.Same(path, document.Document.Path)), ChosenFramework(document));
        }
    }

    /// <summary>The framework chosen for a XAML file's multi-targeted project (<see cref="ProjectEvaluation.TargetFramework"/>); null for one of one.</summary>
    private string? ChosenFramework(XamlDocument document) => Evaluations?.Invoke(document.Loading.ProjectPath)?.TargetFramework;

    private void OnParsed(object? sender, Languages.CSharp.ParsedText parsed)
    {
        if (sender is OpenDocument document)
        {
            BackgroundWork.Track(ShowColoursAsync(document, parsed));
        }
    }

    /// <summary>A C# file parsed: its colours (Color.Parse, FromRgb and the rest) found off the UI thread, and their
    /// swatches shown when the text is still the one parsed.</summary>
    private async Task ShowColoursAsync(OpenDocument document, Languages.CSharp.ParsedText parsed)
    {
        try
        {
            IReadOnlyList<Passenger.Xaml.Features.ColourUse> colours = await BackgroundWork.Run(() => Passenger.Xaml.Features.Colours.InCSharp(parsed.Root));
            if (!disposed && document.Text.Snapshot == parsed.Text && (colours.Count > 0 || document.Swatches.Count > 0))
            {
                document.Swatches = Editors.ColourSwatches.Of(parsed.Text, colours);
            }
        }
        catch (Exception error)
        {
            IdeErrors.Report(error);
        }
    }

    /// <summary>The load of the project a XAML file is in, begun if it has not been: the nearest the walk up from it finds,
    /// else the C# project the window lists holding it (<see cref="Listed"/>); null for a file in no C# project. Whether the
    /// project's XAML is one Passenger reads is learned off the UI thread, as the load begins.</summary>
    private XamlLoading? ProjectOf(string path) =>
        (ProjectFile(path) ?? (Listed?.Invoke(path) is { } listed && listed.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) ? listed : null)) is { } project
            ? LoadingOf(project)
            : null;

    /// <summary>The load of a library's own XAML (<see cref="XamlProjectBuilder.ForLibrary"/>), by the entry its files are
    /// kept in, begun if it has not been: read for the project its version was had for, else for the first project the window
    /// lists that references its assembly, a project whose XAML is read first.</summary>
    private XamlLoading LibraryOf((string Folder, string Name) entry)
    {
        if (libraries.TryGetValue(entry.Folder, out XamlLoading? loading))
        {
            return loading;
        }
        IReadOnlyList<string> candidates = [.. projects.Values.Where(l => l.Loaded.IsCompletedSuccessfully && l.Loaded.Result is not null).Select(l => l.ProjectPath)
            .Concat(Projects?.Invoke() ?? []).Distinct(PathNames.Comparer)];
        Task<XamlProjectBuilder?> builder = LibraryBuilderAsync(entry, candidates, Evaluations);
        loading = new XamlLoading(Path.Combine(entry.Folder, entry.Name + ".csproj"), builder, LoadAsync(builder, OpenTexts())) { IsLibrary = true };
        libraries[entry.Folder] = loading;
        IdeErrors.Observe(AnnounceAsync(loading));
        return loading;
    }

    /// <summary>A library's XAML's builder, read for the first of <paramref name="candidates"/> that references its assembly
    /// at the version its files were had for (a Source Link entry's stamp), else the first that references it; none where no
    /// project does, or the session ended meanwhile.</summary>
    private async Task<XamlProjectBuilder?> LibraryBuilderAsync((string Folder, string Name) entry, IReadOnlyList<string> candidates,
        Func<string, ProjectEvaluation?>? evaluations)
    {
        using IDisposable held = BackgroundWork.Scope();
        await Dispatcher.Yield(DispatcherPriority.Background);
        if (disposed)
        {
            return null;
        }
        string stamp = Path.GetFileName(entry.Folder);
        return await BackgroundWork.Run(async () =>
        {
            XamlProjectBuilder? first = null;
            foreach (string project in candidates)
            {
                if (XamlProjectBuilder.ForLibrary(project, entry.Name, entry.Folder, await DotnetAsync(project), CSharpParsing.Default, IdeErrors.Report, evaluations) is not { } builder)
                {
                    continue;
                }
                if (builder.LibraryAssembly is { } assembly && LibrarySources.Stamp(LibrarySources.Implementation(assembly)) == stamp)
                {
                    return builder;
                }
                first ??= builder;
            }
            return first;
        });
    }

    /// <summary>The load of a project by its file, begun if it has not been.</summary>
    private XamlLoading LoadingOf(string project)
    {
        if (projects.TryGetValue(project, out XamlLoading? loading))
        {
            return loading;
        }
        ProjectsRead++;
        Dictionary<string, TextSnapshot> texts = OpenTexts();
        Task? held = loadHeld;
        loadHeld = null;
        Task<XamlProjectBuilder?> builder = BuilderAsync(project, Evaluations, held);
        loading = new XamlLoading(project, builder, LoadAsync(builder, texts));
        projects[project] = loading;
        IdeErrors.Observe(AnnounceAsync(loading));
        return loading;
    }

    /// <summary>A project's builder, made on the thread pool once the window has laid out and drawn what it had to (the
    /// file whose opening asked for it): the read that follows keeps every processor and the collector busy for a while,
    /// which that first frame would otherwise wait behind. None for a session ended meanwhile.</summary>
    private async Task<XamlProjectBuilder?> BuilderAsync(string project, Func<string, ProjectEvaluation?>? evaluations, Task? until = null)
    {
        if (until is not null)
        {
            await until;
        }
        using IDisposable held = BackgroundWork.Scope();
        await Dispatcher.Yield(DispatcherPriority.Background);
        return disposed ? null : await BackgroundWork.Run(async () => XamlProjectBuilder.For(project, await DotnetAsync(project), CSharpParsing.Default, IdeErrors.Report, evaluations));
    }

    private static async Task<XamlProject?> LoadAsync(Task<XamlProjectBuilder?> made, Dictionary<string, TextSnapshot> texts)
    {
        if (await made is not { } builder)
        {
            return null;
        }
        return await BackgroundWork.Run(() => builder.Load(p => texts.TryGetValue(p, out TextSnapshot? text) ? text.ToString() : null));
    }

    /// <summary>The IDE's log learns once a project's XAML has loaded, and of a load that failed.</summary>
    private async Task AnnounceAsync(XamlLoading loading)
    {
        try
        {
            if (await loading.Loaded is { } project && !disposed)
            {
                IdeErrors.Write($"XAML for {Path.GetFileName(loading.ProjectPath)} read: {Numbers.Said(project.Types.All.Count())} types, {Numbers.Said(project.Files.Count)} XAML files");
                ProjectChanged?.Invoke(this, project);
                if (projects.GetValueOrDefault(loading.ProjectPath) == loading)
                {
                    AskGenerated(loading, null);
                }
            }
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            IdeErrors.Report(error);
        }
    }

    /// <summary>The project already loading or loaded that a file belongs to.</summary>
    private XamlLoading? Loaded(string path) =>
        projects.Values.Where(l => PathNames.Within(path, l.Folder)).OrderByDescending(l => l.Folder.Length).FirstOrDefault();

    /// <summary>The projects loaded or loading that a file changed on disk may change: for C#, each that may read it; for
    /// anything else, the project it is in, or whose restore it is.</summary>
    private IEnumerable<XamlLoading> OwnersOf(string path)
    {
        if (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
        {
            return Reading(path);
        }
        IEnumerable<XamlLoading> owner = (RestoredFor(path) ?? Loaded(path)) is { } of ? [of] : [];
        return IsXaml(path) ? owner.Concat(Reading(path)).Distinct() : owner;
    }

    /// <summary>The projects whose XAML may read a C# file, or merge a XAML one: each read whose folder or a referenced project's holds it (an
    /// app's XAML binding to App.Core's view models), and each still loading, whose references are not known yet; none
    /// whose XAML Passenger does not read. Each builder says off the UI thread whether it compiles the file.</summary>
    private IEnumerable<XamlLoading> Reading(string path) =>
        projects.Values.Where(l => !l.Loaded.IsCompleted || (l.Loaded.IsCompletedSuccessfully && l.Loaded.Result is { } project
            && (PathNames.Within(path, l.Folder) || project.Referenced.Any(r => PathNames.Within(path, r.Folder)))));

    /// <summary>The project a restore's assets under an artifacts folder are of (UseArtifactsOutput's
    /// artifacts/obj/Project/project.assets.json), under no project's folder: the project of that name below the folder
    /// holding artifacts.</summary>
    private XamlLoading? RestoredFor(string path)
    {
        if (Path.GetFileName(path) != "project.assets.json" || Path.GetDirectoryName(path) is not { } named || Path.GetDirectoryName(named) is not { } obj
            || Path.GetFileName(obj) != "obj" || Path.GetDirectoryName(obj) is not { } artifacts || Path.GetFileName(artifacts) != "artifacts"
            || Path.GetDirectoryName(artifacts) is not { } root)
        {
            return null;
        }
        string name = Path.GetFileName(named);
        return projects.Values.Where(l => Path.GetFileNameWithoutExtension(l.ProjectPath) == name && PathNames.Within(l.ProjectPath, root))
            .OrderByDescending(l => l.Folder.Length).FirstOrDefault();
    }

    /// <summary>A project's load begun again, its builder made again: what it references now says whether its XAML is one
    /// Passenger reads and in which dialect (Avalonia added through NuGet, or restored at last for a fresh clone).</summary>
    private void Reload(XamlLoading loading)
    {
        Dictionary<string, TextSnapshot> texts = OpenTexts();
        Task<XamlProjectBuilder?> builder = BuilderAsync(loading.ProjectPath, Evaluations);
        XamlLoading again = loading with { Builder = builder, Loaded = LoadAsync(builder, texts) };
        projects[loading.ProjectPath] = again;
        foreach (XamlDocument document in documents.Values.Where(d => d.Loading.ProjectPath == loading.ProjectPath))
        {
            document.Follow(again);
        }
        IdeErrors.Observe(AnnounceAsync(again));
    }

    /// <summary>The paths of the open XAML files with changes not yet saved.</summary>
    internal HashSet<string> Unsaved()
    {
        UiThread.Check();
        return new HashSet<string>(documents.Keys.Where(d => d.Text.IsModified).Select(d => d.Path), PathNames.Comparer);
    }

    /// <summary>Each open XAML or C# file's text as it stands, by its path.</summary>
    internal Dictionary<string, TextSnapshot> OpenTexts()
    {
        UiThread.Check();
        Dictionary<string, TextSnapshot> texts = new(StringComparer.Ordinal);
        foreach (OpenDocument document in documents.Keys.Concat(sources.Keys))
        {
            texts[document.Path] = document.Text.Snapshot;
        }
        return texts;
    }

    /// <summary>A C# file typed in: its types read again from its text as it stands, by every project that reads it, which
    /// takes it only when it took no newer text of the file meanwhile (<see cref="TypedSource.Give"/>).</summary>
    private async Task SourceTypedAsync(OpenDocument document)
    {
        if (!sources.TryGetValue(document, out TypedSource? source))
        {
            return;
        }
        string path = document.Path;
        TextSnapshot text = document.Text.Snapshot;
        int version = document.Text.Version;
        if (textHeld is { } held)
        {
            textHeld = null;
            held.Holding.SetResult();
            await held.Until;
        }
        List<XamlLoading> reading = [.. Reading(path)];
        await Task.WhenAll(reading.Select(loading => UpdateAsync(loading, builder => source.Give(builder, path, text, version))));
        foreach (XamlLoading loading in reading)
        {
            AskGenerated(loading, [path]);
        }
    }

    /// <summary>Holds the next text of an open C# file, taken as its typing pauses, from the projects that read it until
    /// <paramref name="until"/> ends, for a test to land a file's texts out of order. Done once it is held.</summary>
    public Task HoldNextText(Task until)
    {
        UiThread.Check();
        TaskCompletionSource holding = new(TaskCreationOptions.RunContinuationsAsynchronously);
        textHeld = (until, holding);
        return holding.Task;
    }

    /// <summary>Holds the next project's load from its beginning until <paramref name="until"/> ends, for a test to ask of a
    /// project whose XAML is still read.</summary>
    public void HoldNextLoad(Task until)
    {
        UiThread.Check();
        loadHeld = until;
    }

    /// <summary>Done once the C# typed in and changed on disk that the projects have yet to read is theirs, so a XAML file read
    /// next reads the code as it stands, a rename's or an agent's own edits a moment before among it.</summary>
    public async Task CurrentAsync()
    {
        UiThread.Check();
        await TypedNowAsync();
        await updating;
    }

    /// <summary>Asks the language server what its generators add to a project's types (<see cref="XamlProjectBuilder.Generated"/>):
    /// to all of them (<paramref name="files"/> null), or to those the C# files given declare, as they stand in the server
    /// now; to all once it holds as written the generators' files <paramref name="written"/>. A project's asks are answered
    /// in turn, and awaited as its C# changes are (<see cref="CurrentAsync"/>); none while no server has loaded, whose load
    /// asks for all (<see cref="ServerLoaded"/>).</summary>
    private void AskGenerated(XamlLoading loading, IReadOnlyList<string>? files, IReadOnlyList<string>? written = null)
    {
        if (disposed || Server?.Invoke() is not { IsLoaded: true, Server.ExtensionProblem: null } server)
        {
            return;
        }
        Task asked = GeneratedAsync(generatedAsked.GetValueOrDefault(loading.ProjectPath) ?? Task.CompletedTask, loading, server, files, written);
        generatedAsked[loading.ProjectPath] = asked.Ended();
        updating = updating.IsCompleted ? asked.Ended() : Task.WhenAll(updating, asked.Ended());
        IdeErrors.Observe(asked);
    }

    private async Task GeneratedAsync(Task before, XamlLoading loading, Passenger.Lsp.RoslynSession server, IReadOnlyList<string>? files, IReadOnlyList<string>? written)
    {
        using IDisposable held = BackgroundWork.Scope();
        Deadline until = Deadline.In(InputHeld);
        await before;
        if (await loading.Loaded is null || await loading.Builder is not { } builder || disposed)
        {
            return;
        }
        Roslyn.Extension.GeneratedMembersFound? found;
        try
        {
            if (written is not null)
            {
                await HeldAsWrittenAsync(server, written, until);
            }
            else if (files is null)
            {
                // A load's generators run a moment after it, before which the server answers with what they made before.
                await server.GeneratorsRunAsync();
            }
            found = await server.GeneratedMembersAsync(files is null ? builder.ProjectFiles : [], files ?? [], loading.ProjectPath);
        }
        catch (Passenger.Lsp.LanguageServerFailed)
        {
            // A server gone or refusing tells nothing; its next load asks again.
            return;
        }
        if (found is null || disposed)
        {
            return;
        }
        if (files is null)
        {
            generatorInputs[loading.ProjectPath] = new HashSet<string>(found.Inputs ?? [], PathNames.Comparer);
        }
        List<Passenger.Xaml.Metadata.GeneratedPart> parts = [.. found.Types.Select(Part)];
        List<Passenger.Xaml.Metadata.GeneratedAttribute> attributes = [.. (found.Attributes ?? []).Select((a, at) => new Passenger.Xaml.Metadata.GeneratedAttribute(Attribute(a),
            found.AttributeAssemblies is { } assemblies && at < assemblies.Count ? assemblies[at] : null))];
        await ChangeAsync(loading, b => b.Generated(parts, files, attributes));
    }

    /// <summary>Done once the server holds the files given as the disk has them (one it holds no document of passed over), or
    /// once <paramref name="until"/> has passed: the folder's watcher tells it of a write a moment after its own hearing.</summary>
    private static async Task HeldAsWrittenAsync(Passenger.Lsp.RoslynSession server, IReadOnlyList<string> paths, Deadline until)
    {
        IReadOnlyList<string> unread = paths;
        while (true)
        {
            IReadOnlyList<Roslyn.Extension.TextHeld> texts = await server.HeldTextsAsync(unread);
            // Each read off the window's thread, as a file given to generators may be of any size.
            unread = await BackgroundWork.Run(() => texts.Where(t => t.Hash is { } hash && Passenger.Lsp.HeldTexts.OnDisk(t.Path, hash) == false).Select(t => t.Path).ToList());
            if (unread.Count == 0 || until.Passed)
            {
                return;
            }
            await Task.Delay(InputAskedEvery);
        }
    }

    /// <summary>A type's generated members as the language server tells them, as the project's types hold them, with its
    /// shape where generated code alone declares it and the assembly its project compiles it into.</summary>
    private static Passenger.Xaml.Metadata.GeneratedPart Part(Roslyn.Extension.GeneratedType type) =>
        new(type.Name, type.Files, [.. type.Members.Select(m => new Passenger.Xaml.Metadata.GeneratedMember(m.Name, m.Kind switch
        {
            "P" => Passenger.Xaml.Metadata.MemberKind.Property,
            "F" => Passenger.Xaml.Metadata.MemberKind.Field,
            "E" => Passenger.Xaml.Metadata.MemberKind.Event,
            _ => Passenger.Xaml.Metadata.MemberKind.Method,
        }, Reference(m.Type), m.IsStatic, m.CanWrite, [.. m.Parameters.Select(Reference)], m.ParameterNames, [.. m.Attributes.Select(Attribute)],
            m is { Path: { } path, At: { } at } ? new Passenger.Xaml.Metadata.SourcePlace(path, at.Line, at.Character) : null,
            m.Receiver is { } receiver ? Reference(receiver) : null))],
            type.Shape is { } shape
                ? new Passenger.Xaml.Metadata.GeneratedShape(shape.Namespace, shape.Name, shape.DeclaringType, shape.Kind switch
                {
                    "struct" => Passenger.Xaml.Metadata.ClrTypeKind.Struct,
                    "interface" => Passenger.Xaml.Metadata.ClrTypeKind.Interface,
                    "enum" => Passenger.Xaml.Metadata.ClrTypeKind.Enum,
                    "delegate" => Passenger.Xaml.Metadata.ClrTypeKind.Delegate,
                    _ => Passenger.Xaml.Metadata.ClrTypeKind.Class,
                }, shape.Base is { } baseType ? Reference(baseType) : null, [.. shape.Interfaces.Select(Reference)], [.. shape.Attributes.Select(Attribute)],
                    shape.IsAbstract, shape.IsStatic, shape.HasDefaultConstructor, shape.GenericParameters)
                : null,
            type.Assembly);

    private static Passenger.Xaml.Metadata.ClrAttribute Attribute(Roslyn.Extension.MemberAttribute attribute) =>
        new(attribute.Name, [.. attribute.Arguments], [.. (attribute.Named ?? []).Select(n => new KeyValuePair<string, object?>(n.Name, n.Value))]);

    /// <summary>A type as the language server names it, nested no deeper than its answer's JSON was read.</summary>
    private static Passenger.Xaml.Metadata.TypeRef Reference(Roslyn.Extension.MemberType type) =>
        new(type.Name, [.. type.Arguments.Select(Reference)], type.IsArray, IsGenericParameter: type.IsParameter);

    /// <summary>A change made to a loaded project off the UI thread; its open XAML files read against the result.</summary>
    private Task UpdateAsync(XamlLoading loading, Func<XamlProjectBuilder, XamlProject?> change)
    {
        Task update = ChangeAsync(loading, change);
        updating = updating.IsCompleted ? update.Ended() : Task.WhenAll(updating, update.Ended());
        return update;
    }

    private async Task ChangeAsync(XamlLoading loading, Func<XamlProjectBuilder, XamlProject?> change)
    {
        using SourcesPending checking = Pending([loading]);
        try
        {
            if (await loading.Loaded is null || await loading.Builder is not { } builder)
            {
                return;
            }
            XamlProject? made = await BackgroundWork.Run(() => change(builder));
            if (made is null || disposed)
            {
                return;
            }
            foreach (XamlDocument document in documents.Values.Where(d => d.Loading.ProjectPath == loading.ProjectPath))
            {
                document.ProjectChanged();
            }
            ProjectChanged?.Invoke(this, made);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            IdeErrors.Report(error);
        }
    }

    /// <summary>Whether any of the projects given may hold XAML: one read, or one whose folders have yet to be walked for it.
    /// UI thread.</summary>
    public bool MayHoldXaml(IEnumerable<string> projectFiles) => projectFiles.Any(MayHoldXaml);

    private bool MayHoldXaml(string projectFile) =>
        !disposed && projectFile.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) && !withoutXaml.Contains(projectFile);

    /// <summary>Whether any of the projects given holds XAML: one whose XAML was read, else as their folders, walked off the
    /// UI thread where not yet known to hold none, say.</summary>
    public async Task<bool> HoldsXamlAsync(IEnumerable<string> projectFiles)
    {
        UiThread.Check();
        List<string> given = [.. projectFiles.Where(MayHoldXaml)];
        return given.Any(projects.ContainsKey) || (given.Count > 0 && (await HoldingXamlAsync(given)).Count > 0);
    }

    /// <summary>The projects not yet read that hold XAML in their folders, walked off the UI thread; the others are not looked
    /// in again until a XAML file may have come.</summary>
    private async Task<HashSet<string>> HoldingXamlAsync(IReadOnlyCollection<string> unread)
    {
        int came = xamlMayHaveCome;
        HashSet<string> holding = await BackgroundWork.Run(() => unread.Where(p =>
        {
            (bool holds, int walked) = XamlProjectBuilder.HoldsXaml(p);
            Interlocked.Add(ref filesWalked, walked);
            return holds;
        }).ToHashSet(PathNames.Comparer));
        if (came == xamlMayHaveCome)
        {
            withoutXaml.UnionWith(unread.Where(p => !holding.Contains(p)));
        }
        return holding;
    }

    /// <summary>Where the XAML of the projects given uses a symbol of their C# (<see cref="CodeSymbol"/>): each project's
    /// XAML read first where no open file has had it read and its folders hold XAML, and the C# typed in that it has yet to
    /// read taken in. By file, its text as the editor has it, else as on disk, with the ranges of the uses in it, read off
    /// the UI thread; <paramref name="reading"/> told as a project's XAML is read, by work a person waits on.</summary>
    public async Task<IReadOnlyList<(string Path, TextSnapshot Text, IReadOnlyList<TextRange> Uses)>> UsesAsync(IEnumerable<string> projectFiles, CodeSymbol symbol,
        Action<Words>? reading = null)
    {
        IReadOnlyList<XamlProject> read = await ReadAsync(projectFiles, symbol, reading);
        Func<string, TextSnapshot?> open = OpenSnapshots();
        return read.Count == 0 ? [] : await BackgroundWork.Run(() => Uses(read, symbol, open).Where(f => f.Uses.Count > 0).Select(f => (f.Path, f.Text, f.Uses)).ToList());
    }

    /// <summary>The edits the XAML of the projects given takes as a symbol of their C# is renamed to <paramref name="name"/>
    /// (<see cref="XamlRefactorings.CodeRename"/>), its uses found as <see cref="UsesAsync"/> finds them, each open file's
    /// in the text <paramref name="texts"/> gives (a rename's request's), else as on disk: by file, with the text the edits
    /// are in; or why the rename cannot follow them. <paramref name="reading"/> told as <see cref="UsesAsync"/> tells it.</summary>
    public async Task<(IReadOnlyList<(string Path, TextSnapshot Text, IReadOnlyList<TextEdit> Edits)> Files, Words? Problem)> RenamesAsync(
        IEnumerable<string> projectFiles, CodeSymbol symbol, string name, Func<string, TextSnapshot?> texts, Action<Words>? reading = null)
    {
        IReadOnlyList<XamlProject> read = await ReadAsync(projectFiles, symbol, reading);
        if (read.Count == 0)
        {
            return ([], null);
        }
        return await BackgroundWork.Run(() => Renames(read, symbol, name, texts));
    }

    private static (IReadOnlyList<(string Path, TextSnapshot Text, IReadOnlyList<TextEdit> Edits)> Files, Words? Problem) Renames(IReadOnlyList<XamlProject> read,
        CodeSymbol symbol, string name, Func<string, TextSnapshot?> texts)
    {
        List<(string, TextSnapshot, IReadOnlyList<TextEdit>)> files = [];
        foreach ((string path, TextSnapshot text, XamlFile file, IReadOnlyList<TextRange> uses) in Uses(read, symbol, texts))
        {
            (IReadOnlyList<TextEdit> edits, Words? problem) = XamlRefactorings.CodeRename(file, symbol, uses, name);
            if (problem is not null)
            {
                return ([], problem);
            }
            if (edits.Count > 0)
            {
                files.Add((path, text, edits));
            }
        }
        return (files, null);
    }

    /// <summary>What the XAML of the projects given takes as a type of their C# moves to another namespace (<see cref="XamlTypeMoves"/>), its uses
    /// found as <see cref="RenamesAsync"/> finds them, and those its C# makes, <paramref name="inCode"/>: by file, with the text the edits are in and the
    /// uses that can't follow.</summary>
    public async Task<IReadOnlyList<(string Path, TextSnapshot Text, IReadOnlyList<TextEdit> Edits, IReadOnlyList<TextRange> Left)>> TypeMovedAsync(IEnumerable<string> projectFiles,
        CodeSymbol type, string from, string to, IReadOnlyDictionary<string, IReadOnlyList<TextRange>> inCode, Func<string, TextSnapshot?> texts, Action<Words>? reading)
    {
        IReadOnlyList<XamlProject> read = await ReadAsync(projectFiles, type, reading);
        return read.Count == 0 ? [] : await BackgroundWork.Run(() => Uses(read, type, texts, all: true).Select(found =>
        {
            IReadOnlyList<string> names = type.NamesIn(found.File.Types);
            string? assembly = type.In(found.File.Types) is { IsFromSource: false } built ? built.Origin.AssemblyName : null;
            (IReadOnlyList<TextEdit> edits, IReadOnlyList<TextRange> left) = XamlTypeMoves.Followed(found.File, found.Uses, inCode.GetValueOrDefault(found.Path) ?? [], names, from, to, assembly);
            return (found.Path, found.Text, edits, left);
        }).Where(f => f.edits.Count > 0 || f.left.Count > 0).ToList());
    }

    /// <summary>What the XAML of the window's projects takes once files and folders moved, the moves made: each path it names a file by
    /// written anew where that led to one that moved, or led from a XAML file that did (<see cref="XamlSources"/>), by file at its path now with
    /// the text the edits are in, and the paths that can't be, by theirs. Read off the UI thread, no types among it.</summary>
    public async Task<IReadOnlyList<(string Path, TextSnapshot Text, IReadOnlyList<TextEdit> Edits, IReadOnlyList<string> Left)>> SourcesFollowAsync(IReadOnlyList<(string From, string To)> moved)
    {
        UiThread.Check();
        if (disposed || Projects?.Invoke() is not { Count: > 0 } listed)
        {
            return [];
        }
        Func<string, TextSnapshot?> open = OpenSnapshots();
        return await BackgroundWork.Run(() =>
        {
            // Listed as they were or, read again by now, as they are.
            List<string> files = [.. listed.Select(p => PathNames.AfterMoves(p, moved)).Distinct(PathNames.Comparer)];
            string? Text(string path) => open(path)?.ToString() ?? EditorArea.ReadText(path);
            List<SourceProject> sources = [.. files.Select(p => new SourceProject(Path.GetDirectoryName(p)!, Path.GetDirectoryName(PathNames.BeforeMoves(p, moved))!,
                Text(p) is { } project && ProjectEdits.PropertyIn(project, MSBuildNames.AssemblyName) is { Length: > 0 } given ? given : Path.GetFileNameWithoutExtension(p)))];
            string[] names = [.. moved.Select(m => Path.GetFileName(m.From)).SelectMany(name => new[] { name, Uri.EscapeDataString(name), XmlEntities.Encode(name, '"') }).Distinct(StringComparer.Ordinal)];
            List<(string, TextSnapshot, IReadOnlyList<TextEdit>, IReadOnlyList<string>)> followed = [];
            foreach (string file in files.SelectMany(XamlProjectBuilder.XamlIn).Select(PathNames.Canonical).Distinct(PathNames.Comparer))
            {
                // One that stayed names one that moved by the name it had, or that of the folder it was in.
                if (Text(file) is not { } text || !moved.Any(m => PathNames.Within(file, m.To)) && !names.Any(name => text.Contains(name, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }
                (IReadOnlyList<TextEdit> edits, IReadOnlyList<string> left) = XamlSources.Followed(text, file, moved, sources, path => FoundPaths.Askable(path) && File.Exists(path));
                if (edits.Count > 0 || left.Count > 0)
                {
                    followed.Add((file, TextSnapshot.From(text), edits, left));
                }
            }
            return followed;
        });
    }

    /// <summary>The projects given whose XAML has been read, each read first where no open file has had it read and its
    /// folders hold XAML (that may use <paramref name="naming"/>, where given, as no other can:
    /// reading a project's XAML reads every C# file of it), with the C# typed in that they have yet to read taken in, and
    /// what the server's generators add as last asked; none once the service has ended. Its reading of a project's XAML is
    /// told to <paramref name="reading"/> alone, for work a person waits on: work nobody asked for says nothing.</summary>
    private async Task<IReadOnlyList<XamlProject>> ReadAsync(IEnumerable<string> projectFiles, CodeSymbol? naming = null, Action<Words>? reading = null)
    {
        UiThread.Check();
        if (disposed)
        {
            return [];
        }
        List<string> given = [.. projectFiles.Where(p => p.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)).Distinct(PathNames.Comparer)];
        Func<string, TextSnapshot?> open = OpenSnapshots();
        HashSet<string> named = await HoldingXamlAsync([.. given.Where(p => !projects.ContainsKey(p) && !withoutXaml.Contains(p))]);
        if (naming is not null && named.Count > 0)
        {
            named = await BackgroundWork.Run(() => named.Where(p => XamlProjectBuilder.XamlHolds(p, naming, f => open(f)?.ToString())).ToHashSet(PathNames.Comparer));
        }
        if (disposed)
        {
            return [];
        }
        List<XamlLoading> loadings = [.. given.Where(p => projects.ContainsKey(p) || named.Contains(p)).Select(LoadingOf)];
        await TypedNowAsync();
        List<XamlProject> read = [];
        foreach (XamlLoading loading in loadings)
        {
            if (await loading.Builder is not { } builder)
            {
                continue;
            }
            if (!loading.Loaded.IsCompleted)
            {
                reading?.Invoke(XamlWords.ReadingTypes(Words.Verbatim(Path.GetFileNameWithoutExtension(loading.ProjectPath))));
            }
            if (await loading.Loaded is not null)
            {
                // What the server's generators add, asked for as the load ended, is part of the types the uses are read against.
                if (!generatedAsked.ContainsKey(loading.ProjectPath))
                {
                    AskGenerated(loading, null);
                }
                await (generatedAsked.GetValueOrDefault(loading.ProjectPath) ?? Task.CompletedTask);
                read.Add(builder.Current);
            }
        }
        return read;
    }

    /// <summary>Each file of the projects whose text names the symbol, with its uses: one read only in part with them too,
    /// none found in it, as a use past where reading stopped goes unseen (<see cref="XamlRefactorings.CodeRename"/>), and every one
    /// with <paramref name="all"/>.</summary>
    private static List<(string Path, TextSnapshot Text, XamlFile File, IReadOnlyList<TextRange> Uses)> Uses(IReadOnlyList<XamlProject> read, CodeSymbol symbol,
        Func<string, TextSnapshot?> open, bool all = false)
    {
        List<(string, TextSnapshot, XamlFile, IReadOnlyList<TextRange>)> found = [];
        HashSet<string> seen = new(PathNames.Comparer);
        foreach (XamlProject project in read)
        {
            IReadOnlyList<string> names = symbol.NamesIn(project.Types);
            foreach (string path in project.Files.Keys.Order(StringComparer.Ordinal))
            {
                if (!seen.Add(path) || (open(path) ?? EditorArea.Read(path)) is not { } text)
                {
                    continue;
                }
                string written = text.ToString();
                if (names.Any(n => written.Contains(n, StringComparison.OrdinalIgnoreCase))
                    && XamlDocument.Read(path, written, project, null) is var file && XamlNavigation.Uses(file, names, symbol.Is) is var named
                    && (symbol.IsConstructor ? XamlNavigation.Creations(file, named) : named) is var uses
                    && (uses.Count > 0 || file.Tree.Stopped is not null || all))
                {
                    found.Add((path, text, file, uses));
                }
            }
        }
        return found;
    }

    /// <summary>Where the MAUI XAML of the projects that can use a C# symbol names it in one of its C# expressions, as the
    /// language server binds each expression the way MAUI's source generator writes it: the files whose expressions write
    /// one of the symbol's names, asked of the server a file at a time, each open file's in the text <paramref name="texts"/>
    /// gives (a rename's request's), else as the editor has it now. None with no server loaded.</summary>
    public async Task<IReadOnlyList<(string Path, TextSnapshot Text, IReadOnlyList<TextRange> Uses)>> ExpressionUsesAsync(IEnumerable<string> projectFiles,
        CodeSymbol symbol, string id, Func<string, TextSnapshot?>? texts = null)
    {
        if (Server?.Invoke() is not { IsLoaded: true } server)
        {
            return [];
        }
        IReadOnlyList<XamlProject> read = await ReadAsync(projectFiles, symbol);
        Func<string, TextSnapshot?> open = texts ?? OpenSnapshots();
        List<(string Path, TextSnapshot Text, IReadOnlyList<XamlExpression> Expressions)> written = await BackgroundWork.Run(() => ExpressionsNaming(read, symbol, open));
        List<(string, TextSnapshot, IReadOnlyList<TextRange>)> found = [];
        foreach ((string path, TextSnapshot text, IReadOnlyList<XamlExpression> expressions) in written)
        {
            IReadOnlyList<Roslyn.Extension.MauiUse>? uses;
            try
            {
                uses = await server.MauiUsesAsync(path, [.. expressions.Select(Asked)], id);
            }
            catch (Passenger.Lsp.LanguageServerFailed)
            {
                continue;
            }
            if (uses is { Count: > 0 })
            {
                found.Add((path, text, [.. uses.Where(u => u.Expression < expressions.Count)
                    .Select(u => TextRange.FromBounds(expressions[u.Expression].ValueStart + u.Start, expressions[u.Expression].ValueStart + u.End))]));
            }
        }
        return found;
    }

    /// <summary>Where the x:Code of the XAML of the projects that can use a C# symbol names it, its declarations there among
    /// them, as the language server reads each page's blocks in its class: the files whose blocks write one of the symbol's
    /// names, asked of the server a file at a time, each open file's in the text <paramref name="texts"/> gives (a rename's
    /// request's), else as the editor has it now. None with no server loaded.</summary>
    public async Task<IReadOnlyList<(string Path, TextSnapshot Text, IReadOnlyList<TextRange> Uses)>> CodeBlockUsesAsync(IEnumerable<string> projectFiles,
        CodeSymbol symbol, string id, Func<string, TextSnapshot?>? texts = null)
    {
        if (Server?.Invoke() is not { IsLoaded: true } server)
        {
            return [];
        }
        IReadOnlyList<XamlProject> read = await ReadAsync(projectFiles, symbol);
        Func<string, TextSnapshot?> open = texts ?? OpenSnapshots();
        List<(string Path, TextSnapshot Text, Roslyn.Extension.XamlCode Code)> written = await BackgroundWork.Run(() => BlocksNaming(read, symbol, open));
        List<(string, TextSnapshot, IReadOnlyList<TextRange>)> found = [];
        foreach ((string path, TextSnapshot text, Roslyn.Extension.XamlCode code) in written)
        {
            IReadOnlyList<Roslyn.Extension.XamlCodeEdit>? uses;
            try
            {
                uses = (await server.XamlCodeUsesAsync(path, code, id))?.Uses;
            }
            catch (Passenger.Lsp.LanguageServerFailed)
            {
                continue;
            }
            if (uses is { Count: > 0 })
            {
                found.Add((path, text, [.. uses.Select(u => TextRange.FromBounds(u.Start, u.End))]));
            }
        }
        return found;
    }

    /// <summary>Each XAML file of the projects whose x:Code writes one of a symbol's names, with its blocks as the extension
    /// is asked of them.</summary>
    private static List<(string Path, TextSnapshot Text, Roslyn.Extension.XamlCode Code)> BlocksNaming(IReadOnlyList<XamlProject> read, CodeSymbol symbol,
        Func<string, TextSnapshot?> open)
    {
        List<(string, TextSnapshot, Roslyn.Extension.XamlCode)> found = [];
        HashSet<string> seen = new(PathNames.Comparer);
        foreach (XamlProject project in read)
        {
            IReadOnlyList<string> names = symbol.NamesIn(project.Types);
            foreach (string path in project.Files.Keys.Order(StringComparer.Ordinal))
            {
                if (!seen.Add(path) || (open(path) ?? EditorArea.Read(path)) is not { } text || !text.ToString().Contains(":Code", StringComparison.Ordinal)
                    || !names.Any(n => text.ToString().Contains(n, StringComparison.Ordinal)))
                {
                    continue;
                }
                if (CSharp.XamlAssist.Asked(XamlDocument.Read(path, text.ToString(), project, null)) is { } code
                    && code.Blocks.Any(b => names.Any(n => b.Code.Contains(n, StringComparison.Ordinal))))
                {
                    found.Add((path, text, code));
                }
            }
        }
        return found;
    }

    /// <summary>Each XAML file of the projects reading expressions whose expressions write one of a symbol's names, with those.</summary>
    private static List<(string Path, TextSnapshot Text, IReadOnlyList<XamlExpression> Expressions)> ExpressionsNaming(IReadOnlyList<XamlProject> read, CodeSymbol symbol,
        Func<string, TextSnapshot?> open)
    {
        List<(string, TextSnapshot, IReadOnlyList<XamlExpression>)> found = [];
        HashSet<string> seen = new(PathNames.Comparer);
        foreach (XamlProject project in read.Where(p => p.Dialect.ReadsExpressions))
        {
            IReadOnlyList<string> names = symbol.NamesIn(project.Types);
            foreach (string path in project.Files.Keys.Order(StringComparer.Ordinal))
            {
                if (!seen.Add(path) || (open(path) ?? EditorArea.Read(path)) is not { } text || !names.Any(n => text.ToString().Contains(n, StringComparison.Ordinal)))
                {
                    continue;
                }
                XamlFile file = XamlDocument.Read(path, text.ToString(), project, null);
                List<XamlExpression> naming = [.. XamlExpressions.In(file).Where(e => names.Any(n => e.Code.Code.Contains(n, StringComparison.Ordinal)))];
                if (naming.Count > 0)
                {
                    found.Add((path, text, naming));
                }
            }
        }
        return found;
    }

    /// <summary>The C# typed in that the projects reading it are still to read once typing pauses, read by them now.</summary>
    private Task TypedNowAsync()
    {
        List<OpenDocument> typed = [.. sources.Where(s => s.Value.Wait.IsWaiting).Select(s => s.Key)];
        foreach (OpenDocument document in typed)
        {
            sources[document].Wait.Stop();
        }
        return Task.WhenAll(typed.Select(SourceTypedAsync));
    }

    /// <summary>The XAML file whose <c>x:Class</c> is a class, in the project of a C# file of it: an open one's text first,
    /// else the project's files on disk, read off the UI thread by the walk a project's files take (<see cref="FolderWalk"/>);
    /// null for none.</summary>
    public async Task<string?> ClassFileAsync(string className, string near)
    {
        UiThread.Check();
        foreach (XamlDocument document in documents.Values)
        {
            if (Declares(document.Document.Text.Snapshot.ToString(), className))
            {
                return document.Document.Path;
            }
        }
        return await BackgroundWork.Run(() => ProjectFile(near) is { } project
            ? FolderWalk.Files(Path.GetDirectoryName(project)!, built: true).Where(IsXaml).FirstOrDefault(file => ReadXaml(file) is { } text && Declares(text, className))
            : null);
    }

    /// <summary>Whether a XAML file's root names a class in its <c>x:Class</c>, as XAML reads the attribute however it is
    /// written (its prefix, quotes and spacing).</summary>
    private static bool Declares(string text, string className) =>
        text.Contains(className, StringComparison.Ordinal) && XamlFile.ClassAttribute(XmlTree.Parse(text)) is { IsValueClosed: true } declared
        && declared.Value == className;

    private static string? ReadXaml(string file)
    {
        try
        {
            return File.ReadAllText(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Gone, or not readable: no XAML to go to.
            return null;
        }
    }

    /// <summary>A file's project: the nearest folder at or above it with a C# project file, in the person's folders
    /// (<see cref="FoldersUp"/>).</summary>
    private static string? ProjectFile(string path) => ProjectFile(path, "*.csproj");

    private static string? ProjectFile(string path, params string[] named)
    {
        foreach (string at in Path.GetDirectoryName(Path.GetFullPath(path)) is { } start ? FoldersUp.From(start) : [])
        {
            try
            {
                string? found = named.SelectMany(n => Directory.EnumerateFiles(at, n)).Order(StringComparer.Ordinal).FirstOrDefault(f => FoldersUp.Found(at, Path.GetFileName(f)) is not null);
                if (found is not null)
                {
                    return found;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
        return null;
    }

    /// <summary>Lets go of the open files and every project read, as the folder's session ends.</summary>
    public void Dispose()
    {
        disposed = true;
        foreach (OpenDocument document in documents.Keys.Concat(sources.Keys).ToList())
        {
            Detach(document);
        }
        unplaced.Clear();
        projects.Clear();
        libraries.Clear();
    }

    /// <summary>Holds the checks of the open XAML files of the projects a change of their C# reaches, those opened meanwhile
    /// too, until it ends: the XAML is read against the new code (<see cref="XamlDocument.ProjectChanged"/>) before an agent's
    /// diagnostics answer.</summary>
    private SourcesPending Pending(IEnumerable<XamlLoading> reading)
    {
        SourcesPending change = new(this, [.. reading.Select(l => l.ProjectPath)]);
        pending.Add(change);
        foreach (XamlDocument document in documents.Values)
        {
            change.Hold(document);
        }
        return change;
    }

    /// <summary>A change of C# on its way to the XAML of some projects, holding their open files' checks (<see cref="Pending"/>).</summary>
    private sealed class SourcesPending(XamlService service, HashSet<string> projects) : IDisposable
    {
        private readonly List<IDisposable> held = [];

        public void Hold(XamlDocument document)
        {
            if (projects.Contains(document.Loading.ProjectPath))
            {
                held.Add(document.Document.Checking(XamlDocument.Checker));
            }
        }

        public void Dispose()
        {
            if (service.pending.Remove(this))
            {
                foreach (IDisposable hold in held)
                {
                    hold.Dispose();
                }
            }
        }
    }

    /// <summary>An open C# file a XAML project may read, followed as it is typed: its texts given to each project's builder
    /// one at a time, by the document's version, so an older one never lands after a newer one.</summary>
    private sealed class TypedSource(EventHandler<DocumentChangedEventArgs> handler, Debounce wait)
    {
        private readonly object gate = new();

        /// <summary>The version of the file's text each builder took last.</summary>
        private readonly ConditionalWeakTable<XamlProjectBuilder, StrongBox<int>> taken = [];

        public EventHandler<DocumentChangedEventArgs> Handler { get; } = handler;

        public Debounce Wait { get; } = wait;

        /// <summary>Gives a builder the file's text of a version, off the UI thread, unless it took that version or a newer one
        /// already: the project it then makes, or null when it makes none.</summary>
        public XamlProject? Give(XamlProjectBuilder builder, string path, TextSnapshot text, int version)
        {
            lock (gate)
            {
                if (taken.TryGetValue(builder, out StrongBox<int>? last) && last.Value >= version)
                {
                    return null;
                }
                XamlProject? made = builder.SourceChanged(path, text.ToString());
                taken.AddOrUpdate(builder, new StrongBox<int>(version));
                return made;
            }
        }
    }
}

/// <summary>One project's XAML being read: its project file and folder at once, its builder and its first read once the
/// thread pool has made them (null for a project whose XAML Passenger does not read).</summary>
public sealed record XamlLoading(string ProjectPath, Task<XamlProjectBuilder?> Builder, Task<XamlProject?> Loaded)
{
    public string Folder => Path.GetDirectoryName(ProjectPath)!;

    /// <summary>Whether it is a library's own XAML (<see cref="XamlProjectBuilder.ForLibrary"/>), its project file named
    /// after the library's assembly in the folder its files are kept in.</summary>
    public bool IsLibrary { get; init; }

    /// <summary>The assembly a library's XAML is of, as its project file is named.</summary>
    public string AssemblyName => Path.GetFileNameWithoutExtension(ProjectPath);
}
