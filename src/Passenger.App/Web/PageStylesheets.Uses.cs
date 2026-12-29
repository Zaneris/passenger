using System.Text.RegularExpressions;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Web;

/// <summary>A place a file names a class or an id, or may name one, in the file's text as it was read: a stretch of it, and
/// how a name is written there.</summary>
public sealed record StyleUse(string Path, string Text, int Start, int Length, StyleWriting Writing = StyleWriting.Plain);

/// <summary>Where a class or an id is used: every place named whole, those of them Passenger changes nowhere (a package's
/// or a library's files), and the places that may name it, or make its name of another; and, where a new name was given for
/// it, the places the same pages name that already.</summary>
public sealed record StyleUses(IReadOnlyList<StyleUse> Places, IReadOnlyList<StyleUse> Kept, IReadOnlyList<StyleUse> Unsure, IReadOnlyList<StyleUse> Taken);

/// <summary>Where a class or an id is used, found as the page stylesheets are linked: a name is one name over a page, the
/// stylesheets it links and the scripts it runs, and over every other page one of those serves; a component's scoped
/// stylesheet names its own component's alone, and through <c>::deep</c> those it renders. SCSS, Less and the stylesheets
/// a script imports, which no page links, go with their project's pages and scripts.</summary>
public sealed partial class PageStylesheets
{
    /// <summary>Folders that hold others' files in a web root, as a library manager or a template lays them.</summary>
    private static readonly string[] LibraryFolders = ["lib", "libs", "vendor", "vendors", "node_modules", "bower_components"];

    /// <summary>Done once the folder's files are listed and its projects read, which say what each page links.</summary>
    public Func<CancellationToken, Task> Settled { get; init; } = _ => Task.CompletedTask;

    /// <summary>Whether a file may name a page's classes and ids, read as a stylesheet or as markup.</summary>
    public static bool Names(string path) => StyleNames.SyntaxOf(path) is not null || IsMarkup(path);

    /// <summary>What a stylesheet's or a markup file's text names of classes and ids, a page's style blocks and scripts with
    /// it; a long one let go of as <paramref name="cancel"/> asks.</summary>
    public static StyleNaming NamingOf(string path, string text, CancellationToken cancel)
    {
        StyleReading reading = new(cancel);
        if (StyleNames.SyntaxOf(path) is { } syntax)
        {
            return CssRules.Read(text, syntax, reading).Naming;
        }
        if (ScriptNames.IsScript(path))
        {
            return ScriptNames.Read(text, reading).Naming;
        }
        if (!IsMarkup(path))
        {
            return path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ? new StyleNaming([], CSharpStrings.Read(text, 0, text.Length, reading)) : StyleNaming.None;
        }
        bool razor = RazorFiles.Is(path);
        List<StyleNaming> parts = [MarkupTags.Naming(text, razor, reading)];
        if (PageLinks.StyleText(text, razor, reading) is { } style)
        {
            parts.Add(CssRules.Read(style, StyleSyntax.Css, reading).Naming);
        }
        if (PageLinks.ScriptText(text, razor, reading) is { } script)
        {
            parts.Add(ScriptNames.Read(script, reading).Naming);
        }
        if (razor)
        {
            parts.AddRange(MarkupTags.CodeBlocks(text, reading).Select(b => new StyleNaming([], CSharpStrings.Read(text, b.Start, b.End, reading))));
        }
        return new StyleNaming([.. parts.SelectMany(p => p.Names)], [.. parts.SelectMany(p => p.Guesses)]);
    }

    /// <summary>Where the class or the id a file names is used, and where the same pages name <paramref name="given"/>, the name
    /// it is to have. What it waits for and does is told to <paramref name="say"/>, as a folder still opening has its projects
    /// to read first.</summary>
    public async Task<StyleUses> UsesAsync(string path, string name, bool id, string? given, Action<Words> say, CancellationToken cancel)
    {
        UiThread.Check();
        // Held throughout: between what it waits for landing and its going on, nothing else is counted.
        using IDisposable held = BackgroundWork.Scope();
        Words shown = Words.Verbatim((id ? "#" : ".") + name);
        Task settled = Settled(cancel);
        if (!settled.IsCompleted)
        {
            say(WebWords.WaitingForProjects(shown));
        }
        await settled;
        say(WebWords.FindingUses(shown));
        OpenTexts texts = Texts();
        (string? root, IReadOnlyList<string> files) = Files();
        IReadOnlyList<ProjectModel> projects = Projects();
        return await BackgroundWork.Run(() => new Search(this, texts, root, files, projects, name, id, given, cancel).FindAsync(path), cancel);
    }

    private static bool IsMarkup(string path) => RazorFiles.Is(path) || PathNames.HasExtension(path, [".html", ".htm"]);

    /// <summary>One search for a name over the folder's files. Two files are of one name where a page (<see cref="PageSet"/>)
    /// has both, so it goes from each file that names it to the pages that have it, and from those to their other files.</summary>
    private sealed class Search
    {
        private readonly PageStylesheets sheets;
        private readonly OpenTexts texts;
        private readonly string? root;
        private readonly IReadOnlyList<string> files;
        private readonly IReadOnlyList<ProjectModel> projects;
        private readonly string name;
        private readonly bool id;
        private readonly string? given;
        private readonly CancellationToken cancel;

        /// <summary>Any of the words it and the name given for it are made of, which a file that names one or puts it together says.</summary>
        private readonly Regex mentions;

        private readonly Dictionary<string, FileRead?> read = new(PathNames.Comparer);
        private readonly Dictionary<string, PageSet> pages = new(PathNames.Comparer);
        private readonly HashSet<string> found = new(PathNames.Comparer);
        private readonly HashSet<PageSet> spread = [];
        private readonly Queue<string> next = new();

        /// <summary>The file asked from, which may put the name together where others write it whole.</summary>
        private string asked = string.Empty;

        private readonly List<string> markups = [];
        private readonly List<string> scripts = [];
        private readonly List<string> styles = [];
        private readonly List<string> packages = [];

        /// <summary>The C# beside the folder's Razor files.</summary>
        private readonly HashSet<string> behind = new(PathNames.Comparer);

        /// <summary>Each place's scripts, the stylesheets they import, and those no page can be seen to link: those and its
        /// SCSS and Less.</summary>
        private readonly Dictionary<string, List<string>> ran = new(PathNames.Comparer);
        private readonly Dictionary<string, List<string>> imported = new(PathNames.Comparer);
        private readonly Dictionary<string, List<string>> unlinked = new(PathNames.Comparer);

        /// <summary>The CSS modules imported, by the scripts that do and the name each takes them as.</summary>
        private readonly Dictionary<string, List<(string Script, string Binding)>> modules = new(PathNames.Comparer);

        private readonly Dictionary<string, string> placed = new(PathNames.Comparer);
        private readonly Dictionary<PageSet, IReadOnlyList<string>> styling = [];

        public Search(PageStylesheets sheets, OpenTexts texts, string? root, IReadOnlyList<string> files, IReadOnlyList<ProjectModel> projects, string name, bool id, string? given,
            CancellationToken cancel)
        {
            (this.sheets, this.texts, this.root, this.files, this.projects, this.name, this.id, this.given, this.cancel) = (sheets, texts, root, files, projects, name, id, given, cancel);
            // A digit a name begins with may stand escaped in a stylesheet (\31 0), so it is looked for without.
            IEnumerable<string> words = ((string?[])[name, given]).OfType<string>().SelectMany(n => WordsOf().Matches(n)).Select(m => char.IsAsciiDigit(m.Value[0]) ? m.Value[1..] : m.Value)
                .DefaultIfEmpty(string.Empty).Distinct(StringComparer.Ordinal);
            mentions = new Regex(string.Join('|', words.Select(Regex.Escape)), RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        }

        /// <summary>A file's text as it was read and what it names.</summary>
        private sealed record FileRead(string Text, StyleNaming Naming);

        /// <summary>The markup one set of pages styles, a project's Razor files or one HTML file, with the stylesheets those
        /// pages link, the places (<see cref="PlaceOf"/>) whose scripts run on them, and those scripts alone where the page
        /// names them all.</summary>
        private sealed record PageSet(bool Razor, IReadOnlyList<string> Markup, PageSheets Linked, IReadOnlySet<string> Places, IReadOnlySet<string>? Scripts);

        public async Task<StyleUses> FindAsync(string from)
        {
            asked = from;
            List();
            await ReadPagesAsync();
            ReadPlaces();
            Found(from);
            while (next.TryDequeue(out string? file))
            {
                cancel.ThrowIfCancellationRequested();
                Follow(file);
            }
            return Gathered();
        }

        /// <summary>The folder's files that may name it, by kind.</summary>
        private void List()
        {
            foreach (string relative in files)
            {
                string path = root is null ? relative : Path.Combine(root, relative);
                if (IsMarkup(path))
                {
                    markups.Add(path);
                }
                else if (StyleNames.SyntaxOf(path) is not null)
                {
                    styles.Add(path);
                }
                else if (ScriptNames.IsScript(path))
                {
                    scripts.Add(path);
                }
                else if (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) && RazorFiles.Is(path[..^3]))
                {
                    behind.Add(path);
                }
                else if (Path.GetFileName(path) == "package.json")
                {
                    packages.Add(Path.GetDirectoryName(path)!);
                }
            }
            foreach ((List<string> kind, bool of) in ((List<string>, bool)[])[(markups, IsMarkup(asked)), (styles, StyleNames.SyntaxOf(asked) is not null)])
            {
                if (of && !kind.Contains(asked, PathNames.Comparer))
                {
                    kind.Add(asked);
                }
            }
        }

        /// <summary>The pages of each project whose files mention it, or may link a stylesheet that does, and of each HTML file.</summary>
        private async Task ReadPagesAsync()
        {
            foreach (IGrouping<string, string> styled in markups.GroupBy(KeyOf, PathNames.Comparer))
            {
                string first = styled.First();
                bool razor = RazorFiles.Is(first);
                ProjectModel? project = ProjectOf(first, projects);
                PageSheets linked = await sheets.LinkedAsync(first, sheets.Pages(first, razor, project, projects, root, files), projects, root, files, texts, cancel);
                HashSet<string> places = new([PlaceOf(first)], PathNames.Comparer);
                if (razor && project is not null)
                {
                    HashSet<string> dependents = ProjectModel.Dependents(projects, project.Path);
                    places.UnionWith(projects.Where(p => dependents.Contains(p.Path)).Select(p => p.Folder));
                }
                pages[styled.Key] = new PageSet(razor, [.. styled], linked, places, razor ? null : sheets.ScriptsOf(first, project, projects, texts, cancel));
            }
        }

        /// <summary>The pages that style a markup file, by a key of theirs: a project's for a Razor file, else its own.</summary>
        private string KeyOf(string markup) => RazorFiles.Is(markup) && ProjectOf(markup, projects) is { } project ? project.Path : markup;

        /// <summary>The place a script or a stylesheet no page links belongs to: its project's folder, else the nearest
        /// package's, else the open folder.</summary>
        private string PlaceOf(string path) => placed.TryGetValue(path, out string? place) ? place : placed[path] = ProjectOf(path, projects)?.Folder
            ?? packages.Where(p => PathNames.Within(path, p)).MaxBy(p => p.Length) ?? root ?? Path.GetDirectoryName(path)!;

        /// <summary>The scripts and the stylesheets of each place that its pages do not name, the scripts read for what they import.</summary>
        private void ReadPlaces()
        {
            foreach (string sheet in styles.Where(s => StyleNames.SyntaxOf(s) != StyleSyntax.Css && ScopedTo(s) is null && !IsModule(s)))
            {
                Listed(unlinked, PlaceOf(sheet)).Add(sheet);
            }
            foreach (string script in scripts)
            {
                cancel.ThrowIfCancellationRequested();
                Listed(ran, PlaceOf(script)).Add(script);
                if (texts.Text(script) is not { } text || !text.Contains("css", StringComparison.Ordinal) && !text.Contains(".less", StringComparison.Ordinal))
                {
                    continue;
                }
                foreach ((string address, string? binding) in ScriptNames.Read(text, new StyleReading(cancel)).Sheets)
                {
                    string ending = address.TrimStart('@', '~', '/', '.').Replace('/', Path.DirectorySeparatorChar);
                    string? sheet = address.StartsWith('.') ? PathNames.Canonical(Path.Combine(Path.GetDirectoryName(script)!, address.Replace('/', Path.DirectorySeparatorChar)))
                        : styles.FirstOrDefault(s => s.EndsWith(Path.DirectorySeparatorChar + ending, StringComparison.Ordinal));
                    if (sheet is null)
                    {
                        continue;
                    }
                    if (IsModule(sheet))
                    {
                        if (binding is not null)
                        {
                            Listed(modules, sheet).Add((script, binding));
                        }
                        continue;
                    }
                    Listed(imported, PlaceOf(script)).Add(sheet);
                    Listed(unlinked, PlaceOf(script)).Add(sheet);
                }
            }

            static List<T> Listed<T>(Dictionary<string, List<T>> by, string key) => by.TryGetValue(key, out List<T>? had) ? had : by[key] = [];
        }

        /// <summary>A stylesheet whose classes a script takes by its import, given names of their own as it is built.</summary>
        private static bool IsModule(string path) => Path.GetFileNameWithoutExtension(path).EndsWith(".module", StringComparison.OrdinalIgnoreCase);

        /// <summary>The component or page a scoped stylesheet styles, SCSS and Less it is compiled from too; null for another.</summary>
        private static string? ScopedTo(string sheet) => StyleNames.SyntaxOf(sheet) is not null && Path.ChangeExtension(sheet, null) is { } markup && RazorFiles.Is(markup) ? markup : null;

        /// <summary>Others' files, in which a change is lost or not the person's to make: a package's, one of a library's
        /// folder, and a minified copy.</summary>
        private bool IsKept(string path) => ReadOnlyFiles.Holds(path) || Path.GetFileNameWithoutExtension(path).EndsWith(".min", StringComparison.OrdinalIgnoreCase)
            || root is not null && PathNames.IsUnder(path, root)
                && PathNames.Relative(Path.GetDirectoryName(path)!, root)!.Split('/').Any(folder => LibraryFolders.Contains(folder, StringComparer.OrdinalIgnoreCase));

        private FileRead? Read(string path)
        {
            if (!read.TryGetValue(path, out FileRead? file))
            {
                cancel.ThrowIfCancellationRequested();
                file = texts.Text(path) is { } text ? new FileRead(text, mentions.IsMatch(text) ? NamingOf(path, text, cancel) : StyleNaming.None) : null;
                read[path] = file;
            }
            return file;
        }

        private bool Says(string path) => PathNames.Same(path, asked) || Read(path) is { } file && Says(file.Naming);

        private bool Says(StyleNaming naming) => naming.Names.Any(n => n.Id == id && n.Name == name);

        /// <summary>The stylesheets that style every page of a set and name it: those linked, a style block in a page among
        /// them, and those no page links.</summary>
        private IReadOnlyList<string> SheetsOf(PageSet set) => styling.TryGetValue(set, out IReadOnlyList<string>? had) ? had : styling[set] =
            [.. set.Linked.Sheets.Where(s => s.Component is null && Says(s.Sheet.Naming)).Select(s => s.Path).Concat(UnlinkedOf(set.Places).Where(Says)).Distinct(PathNames.Comparer)];

        private IEnumerable<string> UnlinkedOf(IEnumerable<string> places) => places.SelectMany(p => unlinked.GetValueOrDefault(p) ?? []);

        private IEnumerable<string> ScriptsOf(PageSet set) =>
            set.Places.SelectMany(p => ran.GetValueOrDefault(p) ?? []).Where(s => set.Scripts is not { } own || own.Contains(s));

        private void Found(string path)
        {
            if (found.Add(path))
            {
                next.Enqueue(path);
            }
        }

        /// <summary>From a file that names it to the others it names it with.</summary>
        private void Follow(string file)
        {
            if (IsModule(file))
            {
                return;
            }
            if (ScopedTo(file) is { } component)
            {
                Found(component);
                foreach (string twin in styles.Where(s => ScopedTo(s) is { } other && PathNames.Same(other, component)).Where(Says))
                {
                    Found(twin);
                }
                foreach (PageSet set in pages.Values.Where(p => p.Razor))
                {
                    foreach (string markup in set.Markup.Where(m => DeepOf(m, set).Any(s => PathNames.Same(s, file))).Where(Says))
                    {
                        Found(markup);
                    }
                }
                return;
            }
            if (IsMarkup(file))
            {
                if (pages.GetValueOrDefault(KeyOf(file)) is not { } set)
                {
                    return;
                }
                foreach (string scoped in styles.Where(s => ScopedTo(s) is { } own && PathNames.Same(own, file)).Concat(DeepOf(file, set)).Where(Says))
                {
                    Found(scoped);
                }
                if (SheetsOf(set).Any() || ScriptsOf(set).Any(Says))
                {
                    Spread(set);
                }
                return;
            }
            bool script = ScriptNames.IsScript(file);
            foreach (PageSet set in pages.Values)
            {
                if (script ? ScriptsOf(set).Contains(file, PathNames.Comparer) : SheetsOf(set).Contains(file, PathNames.Comparer))
                {
                    Spread(set);
                }
            }
            // A single-page app's scripts write the markup the stylesheets they import style, with no page that shows it.
            string place = PlaceOf(file);
            IEnumerable<string> beside = UnlinkedOf([place]);
            if (script || beside.Contains(file, PathNames.Comparer))
            {
                foreach (string other in beside.Concat((ran.GetValueOrDefault(place) ?? []).Where(s => pages.Values.All(p => p.Scripts?.Contains(s) != true))).Where(Says))
                {
                    Found(other);
                }
            }
        }

        private void Spread(PageSet set)
        {
            if (!spread.Add(set))
            {
                return;
            }
            foreach (string file in SheetsOf(set).Concat(ScriptsOf(set).Where(Says)).Concat(set.Markup.Where(Says)))
            {
                Found(file);
            }
        }

        /// <summary>The scoped stylesheets of the components that render one, whose <c>::deep</c> rules name it.</summary>
        private IEnumerable<string> DeepOf(string markup, PageSet set)
        {
            List<StyledBy> deep = [.. set.Linked.Sheets.Where(s => s.Component is not null && s.Sheet.Rules.Any(r => r.Deep && r.Name == name))];
            if (id || deep.Count == 0)
            {
                return [];
            }
            HashSet<string> parents = sheets.Parents(markup, set.Linked.Bundled, texts);
            return [.. deep.Where(s => parents.Contains(s.Component!)).Select(s => s.Path)];
        }

        private StyleUses Gathered()
        {
            List<StyleUse> places = [];
            List<StyleUse> kept = [];
            List<StyleUse> unsure = [];
            foreach (string path in found)
            {
                List<StyleUse> named = [.. Named(path, name).DistinctBy(n => n.Start)];
                places.AddRange(named);
                kept.AddRange(IsKept(path) ? named : []);
            }
            HashSet<string> guessing = new(found, PathNames.Comparer);
            foreach (PageSet set in pages.Values.Where(p => spread.Contains(p) || p.Markup.Any(found.Contains)))
            {
                guessing.UnionWith(set.Linked.Sheets.Where(s => s.Component is null).Select(s => s.Path));
                guessing.UnionWith(UnlinkedOf(set.Places));
                guessing.UnionWith(ScriptsOf(set));
                foreach (string markup in spread.Contains(set) ? set.Markup : set.Markup.Where(found.Contains))
                {
                    guessing.Add(markup);
                    guessing.UnionWith(behind.Contains(markup + ".cs") ? [markup + ".cs"] : []);
                }
            }
            unsure.AddRange(guessing.Where(p => !IsKept(p)).SelectMany(Guessed));
            unsure.AddRange(modules.Where(m => found.Contains(m.Key)).SelectMany(m => m.Value).Distinct().SelectMany(m =>
                texts.Text(m.Script) is { } text ? ScriptNames.ModuleUses(text, m.Binding, name, new StyleReading(cancel)).Select(u => new StyleUse(m.Script, text, u.Start, u.Length)) : []));
            unsure.AddRange(Apart());
            return new StyleUses(InOrder(places), InOrder(kept), InOrder(unsure), given is null ? [] : InOrder(guessing.SelectMany(p => Named(p, given))));
        }

        /// <summary>Where a file names one whole, of the kind asked of.</summary>
        private IEnumerable<StyleUse> Named(string path, string of) => Read(path) is not { } file ? []
            : file.Naming.Names.Where(n => n.Id == id && n.Name == of).Select(n => new StyleUse(path, file.Text, n.Start, n.Length, n.Writing));

        /// <summary>Where a file may name it, but in a place that names it whole.</summary>
        private IEnumerable<StyleUse> Guessed(string path)
        {
            if (Read(path) is not { } file || file.Naming.Guesses.Where(g => g.Gives(name, id)).DistinctBy(g => g.Start).ToList() is not { Count: > 0 } guesses)
            {
                return [];
            }
            List<StyleUse> whole = [.. Named(path, name).OrderBy(n => n.Start)];
            return guesses.Where(g => Sorted.FirstAfter(whole, n => n.Start, g.Start) is var after && (after == 0 || whole[after - 1].Start + whole[after - 1].Length <= g.Start))
                .Select(g => new StyleUse(path, file.Text, g.Start, g.Length));
        }

        /// <summary>Where the same name stands in files of the same place that nothing links to these: a stylesheet no page
        /// is seen to link, for a page; and for such a stylesheet, the place's pages and scripts.</summary>
        private IEnumerable<StyleUse> Apart()
        {
            HashSet<string> linked = new(pages.Values.SelectMany(p => p.Linked.Sheets).Select(s => s.Path).Concat(imported.Values.SelectMany(i => i)), PathNames.Comparer);
            bool Alone(string sheet) => StyleNames.SyntaxOf(sheet) == StyleSyntax.Css && ScopedTo(sheet) is null && !IsModule(sheet) && !linked.Contains(sheet) && !IsKept(sheet);
            string place = PlaceOf(asked);
            IEnumerable<string> others = found.Any(f => !Alone(f)) ? styles.Where(Alone) : markups.Concat(scripts).Concat(styles.Where(s => ScopedTo(s) is null && !IsModule(s)));
            return IsModule(asked) || ScopedTo(asked) is not null ? [] : [.. others.Where(o => !found.Contains(o) && !IsKept(o) && PathNames.Same(PlaceOf(o), place)).SelectMany(o => Named(o, name))];
        }

        /// <summary>Places by file, the one asked from first, each file's in the order written.</summary>
        private IReadOnlyList<StyleUse> InOrder(IEnumerable<StyleUse> uses) =>
            [.. uses.DistinctBy(u => (u.Path, u.Start)).OrderBy(u => PathNames.Same(u.Path, asked) ? 0 : 1).ThenBy(u => u.Path, StringComparer.Ordinal).ThenBy(u => u.Start)];
    }

    [GeneratedRegex(@"[\p{L}\p{N}]+", RegexOptions.CultureInvariant)]
    private static partial Regex WordsOf();
}
