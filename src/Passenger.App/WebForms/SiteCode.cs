using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Passenger.App.CSharp;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Host;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;
using Passenger.Workspace;
using Passenger.Xaml;
using Passenger.Xaml.Metadata;
using Passenger.Xaml.Pages;
using Passenger.Xaml.Projects;

namespace Passenger.App.WebForms;

/// <summary>The code of the folder's web sites of no project file, given to the C# service as projects (<see cref="MadeProject"/>), one for each
/// assembly ASP.NET compiles it into. They are the service's alone: nothing that builds, restores, lists or commits the person's projects
/// is told of them, and none is written anywhere. A UI-thread object, but for its <see cref="Feed"/>.</summary>
internal sealed class SiteCode(Func<IReadOnlyList<WebSite>> sites, Func<string, Words?> bringFramework, Func<string, Task<XamlProject?>> typesOf, Func<OpenTexts> texts, Func<string, string?> outputOf, string cache)
{
    /// <summary>Each part by its path, as last read.</summary>
    private ImmutableDictionary<string, MadeProject> made = ImmutableDictionary.Create<string, MadeProject>(PathNames.Comparer);

    /// <summary>The files compiled with code that isn't known.</summary>
    private ImmutableHashSet<string> unread = ImmutableHashSet.Create<string>(PathNames.Comparer);

    /// <summary>Each file written for a page's part, with the page and its text as it was written of.</summary>
    private ImmutableDictionary<string, (string Page, string Text)> written = ImmutableDictionary.Create<string, (string, string)>(PathNames.Comparer);
    private Task reading = Task.CompletedTask;
    private bool again;

    /// <summary>Parts that are to be loaded, or loaded again, and those that are no more.</summary>
    public event Action<IReadOnlyList<string>, IReadOnlyList<string>>? Changed;

    /// <summary>The parts as the C# service knows its projects.</summary>
    public IReadOnlyList<ProjectModel> Models { get; private set; } = [];

    private (IReadOnlyList<ProjectModel> Projects, IReadOnlyList<ProjectModel> Parts, IReadOnlyList<ProjectModel> Both)? joined;

    /// <summary>The window's projects with the parts after them, the same list while neither changes: it is asked for at each key.</summary>
    public IReadOnlyList<ProjectModel> With(IReadOnlyList<ProjectModel> projects)
    {
        if (Models.Count == 0)
        {
            return projects;
        }
        if (joined is not { } last || last.Projects != projects || last.Parts != Models)
        {
            joined = last = (projects, Models, [.. projects, .. Models]);
        }
        return last.Both;
    }

    /// <summary>Whether a file written, come or gone may change what the sites' code is compiled of.</summary>
    public bool Concerns(string path) => sites().Any(s => PathNames.IsUnder(path, s.Folder))
        && Path.GetExtension(path).ToUpperInvariant() is ".CS" or ".VB" or ".CONFIG" or ".DLL" or ".REFRESH" or ".ASPX" or ".ASCX" or ".MASTER" or ".XSD" or ".WSDL" or ".DISCOMAP" or ".SVCMAP" or ".EDMX" or ".RESX" or "";

    /// <summary>The sites read as they are now, for an answer asked right after a change that no watcher has told of yet.</summary>
    public async Task NowAsync()
    {
        if (Models.Count > 0 || !reading.IsCompleted)
        {
            Read();
            await reading.Ended();
        }
    }

    /// <summary>Where the field of a page's control is declared, in the code written for the page; null for a page of a project, whose own
    /// designer file declares it.</summary>
    public SourcePlace? FieldOf(string page, string name)
    {
        foreach ((string file, (string Page, string Text) of) in written)
        {
            if (PathNames.Same(of.Page, page))
            {
                string[] lines = LinesOf(file) ?? [];
                int line = Array.FindIndex(lines, l => FieldIn(l) == name);
                return line < 0 ? null : new SourcePlace(file, line, PageDesigner.Field.NamedOn(lines[line])!.Value.Start);
            }
        }
        return null;
    }

    /// <summary>The control's field a line of code written here declares; null for any other line.</summary>
    private static string? FieldIn(string line) => PageDesigner.Field.NamedOn(line) is { } at ? line.Substring(at.Start, at.Length) : null;

    /// <summary>The lines of a file written here; null where it can't be read.</summary>
    private static string[]? LinesOf(string file)
    {
        try
        {
            return File.ReadAllLines(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The page a file written here is of; null for any other.</summary>
    public string? PageOf(string file) => written.TryGetValue(file, out (string Page, string Text) of) ? of.Page : null;

    /// <summary>Has the sites read, again where they are being read.</summary>
    public void Read()
    {
        UiThread.Check();
        if (!reading.IsCompleted)
        {
            again = true;
            return;
        }
        reading = ReadAsync();
        IdeErrors.Observe(reading);
    }

    private async Task ReadAsync()
    {
        do
        {
            again = false;
            string[] folders = [.. sites().Select(s => s.Folder)];
            if (folders.Length == 0 && made.Count == 0)
            {
                return;
            }
            Dictionary<string, XamlProject?> types = new(PathNames.Comparer);
            Dictionary<string, Exception> failed = new(PathNames.Comparer);
            foreach (string folder in folders)
            {
                try
                {
                    // By any page of it, there or not.
                    types[folder] = await typesOf(Path.Combine(folder, "Default.aspx"));
                }
                catch (Exception error)
                {
                    failed[folder] = error;
                }
            }
            Func<string, string?> read = texts().Text;
            // Each project a site references that is evaluated, with the assembly it makes.
            ILookup<string, (string Project, string Output)> references = sites().SelectMany(s => s.References.Select(r => (s.Folder, Project: r, Output: outputOf(r)))).Where(r => r.Output is not null)
                .ToLookup(r => r.Folder, r => (r.Project, r.Output!), PathNames.Comparer);
            HashSet<string> waits = new(sites().Where(s => s.References.Any(r => outputOf(r) is null)).Select(s => s.Folder), PathNames.Comparer);
            List<SiteRead> whole = await BackgroundWork.Run(() => SitesOf(types, references, waits, read, failed));
            Tell(failed);
            foreach (string framework in whole.Select(s => s.Lacks).OfType<string>().Distinct(StringComparer.Ordinal))
            {
                // Read again once it came.
                _ = bringFramework(framework);
            }
            ImmutableDictionary<string, MadeProject> before = made;
            MadeProject[] now = [.. whole.SelectMany(s => s.Made)];
            made = now.ToImmutableDictionary(m => m.Path, PathNames.Comparer);
            written = written.Clear().AddRange(whole.SelectMany(s => s.Written));
            unread = unread.Clear().Union(whole.SelectMany(s => s.Unread));
            Models = [.. now.Select(m => m.Model())];
            string[] changed = [.. now.Where(m => !before.TryGetValue(m.Path, out MadeProject? was) || was.Unread != m.Unread || was.Infos() != m.Infos()).Select(m => m.Path)], gone = [.. before.Keys.Where(p => !made.ContainsKey(p))];
            if (changed.Length + gone.Length > 0)
            {
                Changed?.Invoke(changed, gone);
            }
        }
        while (again);
    }

    /// <summary>A site read whole: its parts, the files of theirs compiled with code that isn't known, those written for its pages, and the
    /// framework whose reference assemblies it lacks.</summary>
    private sealed record SiteRead(string? Lacks)
    {
        public List<MadeProject> Made { get; } = [];

        public List<string> Unread { get; } = [];

        public Dictionary<string, (string Page, string Text)> Written { get; } = new(PathNames.Comparer);
    }

    /// <summary>The sites that can be read, each whole; one that can't is in <paramref name="failed"/> with why, and takes no other with it.</summary>
    private List<SiteRead> SitesOf(Dictionary<string, XamlProject?> sites, ILookup<string, (string Project, string Output)> references, HashSet<string> waits,
        Func<string, string?> read, Dictionary<string, Exception> failed)
    {
        List<SiteRead> whole = [];
        foreach ((string folder, XamlProject? types) in sites)
        {
            try
            {
                if (PageConfig.ConfigIn(folder) is { } config)
                {
                    whole.Add(SiteOf(folder, config, types, [.. references[folder]], waits.Contains(folder), read));
                    LetGoOfOld(Path.Combine(cache, HashOf(folder)), whole[^1].Written);
                }
            }
            catch (Exception error)
            {
                failed[folder] = error;
            }
        }
        return whole;
    }

    private SiteRead SiteOf(string folder, string config, XamlProject? types, (string Project, string Output)[] references, bool waits, Func<string, string?> read)
    {
        ProjectInputs inputs = ProjectInputs.OfSite(config);
        SiteParts parts = SiteParts.Of(inputs);
        SitePart[] all = [.. parts.Parts, .. types is null ? [] : SitePages.Parts(folder, PathNames.FilesUnder(folder, _ => true).SelectMany(f => f.Files), parts.Parts, (page, path) => PageChecks.ControlsOf(page, path, folder, types, read), read)];
        SiteRead site = new(all.Length > 0 ? inputs.Site?.Lacks : null);
        if (inputs.References.Count == 0 || !inputs.References.Any(r => Path.GetFileName(r).Equals("mscorlib.dll", StringComparison.OrdinalIgnoreCase)))
        {
            // Nothing is known without the framework: they are read once it came.
            return site;
        }
        // What a project not known yet makes isn't either.
        bool writes = waits || SiteParts.IsWrittenInPart(inputs);
        string[] outputs = [.. references.Select(r => r.Output)];
        string own = Path.Combine(cache, HashOf(folder)), assets = Path.Combine(own, "project.assets.json");
        if (!File.Exists(assets))
        {
            Directory.CreateDirectory(own);
            AtomicFile.Write(assets, Encoding.UTF8.GetBytes(MadeProject.NoPackages));
        }
        Dictionary<string, string> paths = all.ToDictionary(p => p.Assembly, p => Path.Combine(p.Folder, p.Assembly + MadeProjects.Extension), StringComparer.Ordinal);
        foreach (SitePart part in all)
        {
            List<string> files = [.. part.Files];
            foreach ((string page, string text) in part.Made)
            {
                // Named by what it holds: another text is another file, which the server reads with no watcher telling it.
                string file = Path.Combine(own, $"{PathNames.Relative(page, folder)}.{HashOf(text)}{(part.IsBasic ? ".vb" : ".cs")}");
                if (!File.Exists(file))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    AtomicFile.Write(file, Encoding.UTF8.GetBytes(text));
                }
                files.Add(PathNames.Canonical(file));
                site.Written[files[^1]] = (page, read(page) ?? string.Empty);
            }
            site.Made.Add(new MadeProject(paths[part.Assembly], part.Assembly, part.IsBasic, files, WithReferences(part.IsBasic ? parts.BasicArguments : parts.Arguments, outputs), [.. part.Uses.Select(u => paths[u])])
            {
                Framework = parts.Framework,
                // Loaded again as this changes: what was said of its files is asked for anew.
                Unread = writes || part.Unread,
                Assets = assets,
                References = [.. references.Select(r => r.Project)],
            });
            if (writes || part.Unread)
            {
                site.Unread.AddRange(files);
            }
        }
        return site;
    }

    /// <summary>Deletes what was written for a site's pages as they were before, a day old, as the server may still be reading it and another
    /// window have it; what can't be deleted now is left to the next read.</summary>
    private static void LetGoOfOld(string own, Dictionary<string, (string Page, string Text)> written)
    {
        try
        {
            foreach (string left in Directory.Exists(own) ? Directory.GetFiles(own, "*", SearchOption.AllDirectories) : [])
            {
                if (!left.EndsWith(".json", StringComparison.Ordinal) && !written.ContainsKey(PathNames.Canonical(left)) && DateTime.UtcNow - File.GetLastWriteTimeUtc(left) > TimeSpan.FromDays(1))
                {
                    Delete(left);
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Its folder went, or can't be listed: another window's to tidy.
        }

        static void Delete(string file)
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Open in another window's server.
            }
        }
    }

    /// <summary>The sites left out as they couldn't be read, each with why.</summary>
    private Dictionary<string, Exception> leftOut = new(PathNames.Comparer);

    /// <summary>Why a site's code isn't known to the C# service, by its folder; null where it is.</summary>
    public Words? WhyLeftOut(string folder) => leftOut.TryGetValue(folder, out Exception? error) ? SystemFailures.Of(error) : null;

    /// <summary>Takes the sites that couldn't be read, each logged once until it is read again.</summary>
    private void Tell(Dictionary<string, Exception> failed)
    {
        Dictionary<string, Exception> before = leftOut;
        leftOut = failed;
        foreach ((string folder, Exception error) in failed.Where(f => !before.ContainsKey(f.Key)))
        {
            IdeErrors.Write($"The web site {folder} has no help in its code, as it couldn't be read: {error.Message}");
            if (error is not (IOException or UnauthorizedAccessException))
            {
                IdeErrors.Report(error);
            }
        }
    }

    /// <summary>A part's arguments with the assemblies the site's referenced projects make, in place of the copies a build put in its Bin.</summary>
    private static IReadOnlyList<string> WithReferences(IReadOnlyList<string> arguments, string[] outputs) => outputs.Length == 0 ? arguments
        : [.. arguments.Where(a => !a.StartsWith("/reference:", StringComparison.Ordinal) || !outputs.Any(o => Path.GetFileName(o).Equals(Path.GetFileName(a["/reference:".Length..]), StringComparison.OrdinalIgnoreCase))),
            .. outputs.Select(o => $"/reference:{o}")];

    private static string HashOf(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];

    private OpenTexts TextsNow() => texts();

    /// <summary>The folder's own projects' feed with the sites' parts in it.</summary>
    public IProjectFeed Feed(IProjectFeed projects) => new WithParts(this, projects);

    private sealed class WithParts(SiteCode code, IProjectFeed projects) : IProjectFeed
    {
        public IReadOnlyDictionary<string, string>? Restored => projects.Restored;

        public Task<IDisposable?> RestoresAsync(CancellationToken cancel) => projects.RestoresAsync(cancel);

        public Task<Passenger.Roslyn.Extension.RestoreTurn> RestoredByAsync(IReadOnlyList<string> due) => projects.RestoredByAsync(due);

        public bool IsWritten(string path) => Volatile.Read(ref code.written).ContainsKey(path) || projects.IsWritten(path);

        public async Task<IReadOnlyList<LspLocation>> ShownAsync(IReadOnlyList<LspLocation> places)
        {
            ImmutableDictionary<string, (string Page, string Text)> pages = Volatile.Read(ref code.written);
            if (!places.Any(p => pages.ContainsKey(DocumentUris.ToPath(p.Uri))))
            {
                return await projects.ShownAsync(places).ConfigureAwait(false);
            }
            // As the editor has them, which the window's thread alone can say.
            OpenTexts texts = await UiThread.InvokeAsync(code.TextsNow).ConfigureAwait(false);
            return await projects.ShownAsync([.. places.SelectMany<LspLocation, LspLocation>(p => !pages.TryGetValue(DocumentUris.ToPath(p.Uri), out (string Page, string Text) of) ? [p]
                : (texts.TextOf(of.Page) ?? TextSnapshot.From(of.Text)) is var text && ControlAt(DocumentUris.ToPath(p.Uri), p.Range.Start.Line, text.ToString()) is { } range
                    ? [new LspLocation(DocumentUris.FromPath(of.Page), ServerLines.Of(text).RangeOf(range))] : [])]).ConfigureAwait(false);
        }

        /// <summary>A control of a page whose code is C# is found by who follows its symbols into the pages; Visual Basic's are followed into none.</summary>
        public async Task<IReadOnlyList<LspLocation>> UsedAsync(IReadOnlyList<LspLocation> places) => await projects.UsedAsync(!places.Any(p => IsWritten(DocumentUris.ToPath(p.Uri))) ? places
            : await ShownAsync([.. places.Where(p => DocumentUris.ToPath(p.Uri) is var path && (!IsWritten(path) || VisualBasicNames.IsFile(path)))]).ConfigureAwait(false)).ConfigureAwait(false);

        /// <summary>Visual Basic's code has its page's ID renamed here, as its symbols are followed into no page; C#'s has by who follows them.</summary>
        public JsonElement Kept(JsonElement edit, Func<string, TextSnapshot?>? texts)
        {
            List<PlacedEdits> pages = [];
            ImmutableDictionary<string, (string Page, string Text)> written = Volatile.Read(ref code.written);
            foreach (FileEdits file in Shapes.WorkspaceEdit(edit).Where(f => written.ContainsKey(DocumentUris.ToPath(f.Uri))))
            {
                string path = DocumentUris.ToPath(file.Uri);
                (string page, string read) = written[path];
                TextSnapshot text = texts?.Invoke(page) ?? TextSnapshot.From(read);
                List<LspTextEdit> renamed = [];
                if (path.EndsWith(".vb", StringComparison.OrdinalIgnoreCase) && LinesOf(path) is { } before)
                {
                    // The server writes a rename in its smallest pieces: the new name is what the line then holds.
                    string held = string.Join('\n', before);
                    ServerLines lines = ServerLines.Of(TextSnapshot.From(held));
                    string[] after = TextEdit.Applied(held, file.Edits.Select(e => new TextEdit(lines.OffsetOf(e.Range.Start), lines.OffsetOf(e.Range.End) - lines.OffsetOf(e.Range.Start), e.NewText))).Split('\n');
                    foreach (int line in file.Edits.Select(e => e.Range.Start.Line).Distinct().Where(l => l < before.Length && after.Length == before.Length))
                    {
                        if (FieldIn(before[line]) is { } old && FieldIn(after[line]) is { } name && name != old)
                        {
                            TextRange range = ControlAt(path, line, text.ToString()) ?? throw new WorkspaceEditFailed(AssistWords.ControlNotInPage(control: Words.Verbatim(old), page: Words.Verbatim(Path.GetFileName(page))));
                            renamed.Add(new LspTextEdit(ServerLines.Of(text).RangeOf(range), name));
                        }
                    }
                }
                if (renamed.Count > 0)
                {
                    pages.Add(new PlacedEdits(page, renamed));
                }
            }
            JsonElement kept = projects.Kept(Shapes.Without(edit, IsWritten), texts);
            return pages.Count > 0 ? TypeRename.With(kept, pages) : kept;
        }

        /// <summary>Where a page names the control whose field is on a line of the file written for it; null for a line of none.</summary>
        private static TextRange? ControlAt(string file, int line, string page)
        {
            string? name = LinesOf(file)?.ElementAtOrDefault(line) is { } field ? FieldIn(field) : null;
            return name is null ? null : PageFile.Read(page).Tags.Where(t => t.RunsAtServer).SelectMany(t => t.Attributes)
                .Where(a => a.Name.Equals("ID", StringComparison.OrdinalIgnoreCase) && a.Value?.Trim() == name).Select(a => (TextRange?)new TextRange(a.ValueStart, a.Value!.Length)).FirstOrDefault();
        }

        public bool IsUnread(string path) => Volatile.Read(ref code.unread).Contains(path) || projects.IsUnread(path);

        public async Task<FedProjects?> ProjectsAsync(CancellationToken cancel)
        {
            Task<FedProjects?> own = projects.ProjectsAsync(cancel);
            // However it ended: the projects have their help whatever became of the sites.
            await (await UiThread.InvokeAsync(() => Task.FromResult(code.reading)).ConfigureAwait(false)).Ended().ConfigureAwait(false);
            FedProjects? fed = await own.ConfigureAwait(false);
            // Named alone, so that each is asked for as it is loaded: a part read again by then would be loaded as it was, over its own reload.
            string[] parts = [.. Volatile.Read(ref code.made).Keys];
            return parts.Length == 0 || fed is null ? fed : fed.Rest is { } rest ? fed with { Rest = async () => WithParts(await rest().ConfigureAwait(false)) } : WithParts(fed);

            FedProjects WithParts(FedProjects last) => last with { Later = [.. last.Later, .. parts.Select(p => new ProjectToOpen(p, null))] };
        }

        public Task<FedProject> InfoAsync(string path, CancellationToken cancel) => !MadeProjects.Is(path) ? projects.InfoAsync(path, cancel)
            : Task.FromResult(new FedProject(new ProjectInfoResult(Volatile.Read(ref code.made).TryGetValue(path, out MadeProject? part) ? part.Infos() : null, "The web site has this part no more"), []));
    }
}
