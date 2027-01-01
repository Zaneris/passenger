using Passenger.App.CSharp;
using Passenger.App.Editors;
using Passenger.App.Web;
using Passenger.App.Workspace;
using Passenger.App.Xaml;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Xaml;
using Passenger.Xaml.Features;
using Passenger.Xaml.Pages;

namespace Passenger.App.WebForms;

/// <summary>A Web Forms page read as its text stood: its directives and tags, the controls it may use (null while its project's types
/// are read, or for a page of no project), and the site it is in.</summary>
internal sealed record PageRead(PageFile Page, PageControls? Controls, XamlProject? Project, string Root)
{
    /// <summary>The designer file the page lacks, for a page of a web application project (<see cref="PageDesigner.Lacking"/>); null for none.</summary>
    public (string Path, string Text)? Lacking { get; init; }

    /// <summary>Whether its code is Visual Basic's.</summary>
    public bool IsBasic { get; init; }

    /// <summary>Its C# as the language server is asked of it (<see cref="PageScript"/>); null for a page that holds none, or of a site no
    /// project of the server's holds.</summary>
    public ServedCode? Code { get; init; }
}

/// <summary>Each open Web Forms page, control, master page or handler read by Passenger (<see cref="PageFile"/>), its server controls by
/// the types of its project as XAML's are (<see cref="XamlService.SiteAsync"/>), as it opens, once its typing pauses and as what
/// it is read against changes: what is wrong marked beside its HTML server's marks (<see cref="WebDocument.ShowBeside"/>), and its
/// code coloured in the language its site's configuration gives it. A UI-thread object.</summary>
internal sealed class PageChecks(XamlService xaml, Func<OpenDocument, WebDocument?> webOf, Func<OpenTexts> texts, Func<string?> folder, Func<(string? Root, IReadOnlyList<string> Files)> files, Func<string, Words?> whyUnreferenced,
    Func<RoslynSession?> server) : OpenFileChecks<PageChecks.Kept>(TypingPauses.WebChecks)
{
    /// <summary>Who checks a page, as an agent is told while a check is under way.</summary>
    public const string Checker = "Passenger's reading of the page";

    /// <summary>The extensions of the files a page names controls by.</summary>
    private static readonly string[] Named = [".ascx", ".master"];

    /// <summary>What it last read of an open page, at the text's version it read.</summary>
    internal sealed class Kept(OpenDocument document)
    {
        /// <summary>C#'s colours of its code.</summary>
        public ServedColours Colours { get; } = new(document);

        /// <summary>Whether any of the marks shown is of its code.</summary>
        public bool MarksCode { get; set; }

        public (int Version, PageRead Read, IReadOnlyList<XamlDiagnostic> Problems)? Last { get; set; }
    }

    public static bool IsPage(OpenDocument document) => document.Language == Language.WebForms || document.Language == Language.WebHandler;

    /// <summary>Files written or typed that pages are read against: a site's configuration, a user control or a master page.</summary>
    public void FilesChanged(IEnumerable<string> paths)
    {
        if (paths.Any(p => Path.GetFileName(p).Equals(PageConfig.FileName, StringComparison.OrdinalIgnoreCase) || Named.Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase)))
        {
            Changed(kept =>
            {
                kept.Last = null;
                return true;
            });
        }
    }

    protected override (string Checker, Kept Kept)? Follow(OpenDocument document) => IsPage(document) ? (Checker, new Kept(document)) : null;

    protected override void LetGo(OpenDocument document, Kept kept) => kept.Colours.Dispose();

    protected override async Task CheckAsync(OpenDocument document, Kept kept)
    {
        Reading reading = Begin(document);
        TextSnapshot text = document.Text.Snapshot;
        Task<XamlProject?> project = xaml.SiteAsync(document.Path);
        if (!project.IsCompleted)
        {
            // Its directives and its language need no types, which take a while to read.
            Mark(document, reading, await ReadAsync(document.Path, text, null));
        }
        PageFound found = await ReadAsync(document.Path, text, await project);
        if (found.Read.Project?.Inputs.Site?.Lacks is { } framework && whyUnreferenced(framework) is { } why && NamedFirst(found.Read.Page) is { } at)
        {
            // Said once, on the page's directive: each control's own card says no more than that it isn't known.
            found = found with { Problems = [.. found.Problems, new XamlDiagnostic(at, XamlSeverity.Note, why)] };
        }
        if (!Stands(document, reading))
        {
            return;
        }
        kept.Last = (reading.Version, found.Read, found.Problems);
        // Those of its C# stay as they are until the server has answered for this text, so none goes and comes again at each pause.
        Task<Roslyn.Extension.XamlCodeChecksFound?> asked = found.Read.Code?.ChecksAsync(server()) ?? Task.FromResult<Roslyn.Extension.XamlCodeChecksFound?>(null);
        if (!kept.MarksCode && !asked.IsCompleted)
        {
            Mark(document, reading, found);
        }
        Roslyn.Extension.XamlCodeChecksFound? coded = await asked;
        IReadOnlyList<Marker> marks = ServedCode.Marks(coded, text.Length);
        if (Mark(document, reading, found, marks))
        {
            kept.MarksCode = marks.Count > 0;
            kept.Colours.Show(coded?.Colours ?? [], reading.Version);
        }
    }

    /// <summary>Where what is said of a page as a whole is marked: its directive's name, else its first tag's.</summary>
    private static TextRange? NamedFirst(PageFile page) => page.Main is { Name.Length: > 0 } main ? new TextRange(main.NameStart, main.Name.Length)
        : page.Tags.FirstOrDefault(t => t.Name.Length > 0) is { } first ? new TextRange(first.NameStart, first.Name.Length) : null;

    private bool Mark(OpenDocument document, Reading reading, PageFound found, IReadOnlyList<Marker>? coded = null)
    {
        if (!Stands(document, reading))
        {
            return false;
        }
        document.BasicByDefault = found.Basic;
        IReadOnlyList<Marker> marks = [.. (coded ?? []).Concat(found.Problems
            .Select(p => new Marker(p.Range, p.Severity switch { XamlSeverity.Error => MarkerKind.Error, XamlSeverity.Warning => MarkerKind.Warning, _ => MarkerKind.Info }, p.Message.English) { Worded = p.Message })).OrderBy(m => m.Range.Start)];
        if (webOf(document) is { } web)
        {
            web.ShowBeside(marks);
            return true;
        }
        return Show(document, reading, marks);
    }

    /// <summary>An open page read as its text stands, against its project as it stands: what its last check read where neither changed
    /// since, else read now off the window's thread; null for a file that is no page.</summary>
    public async Task<PageRead?> ReadAsync(OpenDocument document)
    {
        UiThread.Check();
        if (KeptOf(document) is not { } kept)
        {
            return null;
        }
        TextSnapshot text = document.Text.Snapshot;
        int version = document.Text.Version;
        XamlProject? project = await xaml.SiteAsync(document.Path);
        if (kept.Last is ({ } read, { } last, _) && read == version && last.Project == project)
        {
            return last;
        }
        PageFound found = await ReadAsync(document.Path, text, project);
        if (document.Text.Version == version)
        {
            kept.Last = (version, found.Read, found.Problems);
        }
        return found.Read;
    }

    /// <summary>The problems of an open page as its text stands; none before they are found.</summary>
    public IReadOnlyList<XamlDiagnostic> ProblemsOf(OpenDocument document) => KeptOf(document) is { Last: ({ } version, _, { } problems) } && version == document.Text.Version ? problems : [];

    /// <summary>An open page as it was last read; null where its text changed since.</summary>
    public PageRead? LatestOf(OpenDocument document) => KeptOf(document) is { Last: ({ } version, { } read, _) } && version == document.Text.Version ? read : null;

    /// <summary>Whether an open page's code is Visual Basic's, as it was last read.</summary>
    public bool IsBasic(OpenDocument document) => KeptOf(document)?.Last?.Read.IsBasic == true;

    /// <summary>Whether a place is in a script of an open page's, by the page as last read and what was typed since.</summary>
    public bool IsInScript(OpenDocument document, int offset) => KeptOf(document)?.Last?.Read is { Code: not null } read
        && read.Page.Code.Any(c => c.Kind == PagePieceKind.Script && c.Start <= offset && offset <= c.End + document.Text.Snapshot.Length - read.Page.Text.Length);

    /// <summary>The page a file of the code written for a web site's pages is of; null for any other file.</summary>
    public Func<string, string?>? PageOf { get; set; }

    private IReadOnlyList<string>? listed;
    private IReadOnlyList<string> pages = [];

    /// <summary>The folder's Web Forms pages, by its files as they are listed; read again only as those change.</summary>
    public IReadOnlyList<string> Pages
    {
        get
        {
            UiThread.Check();
            if (files() is ({ } root, { } now) && now != listed)
            {
                listed = now;
                pages = [.. now.Where(f => Language.ForPath(f) is var language && (language == Language.WebForms || language == Language.WebHandler)).Select(f => Path.Combine(root, f))];
            }
            return pages;
        }
    }

    /// <summary>Where the folder's pages name a symbol of their code (<see cref="PageUses"/>), each read against its project as its text
    /// stands, or as <paramref name="held"/> has it, and its C# by the language server; only those that hold its name are, and none whose class
    /// has the name of the one the files of <paramref name="declared"/> declare and is another.</summary>
    public async Task<IReadOnlyList<(string Path, TextSnapshot Text, IReadOnlyList<TextRange> Uses)>> UsesAsync(PageSymbol symbol, string id, IReadOnlyList<string>? declared, Func<string, TextSnapshot?>? held = null)
    {
        IReadOnlyList<string> asked = Pages;
        if (asked.Count == 0)
        {
            return [];
        }
        Func<string, string?> read = texts().Text;
        IReadOnlyList<(string Path, TextSnapshot Text)> naming = await BackgroundWork.Run(() => Naming(asked, symbol.Name, read, held));
        List<(string, TextSnapshot, IReadOnlyList<TextRange>)> found = [];
        foreach ((string path, TextSnapshot text) in naming)
        {
            if (await xaml.SiteAsync(path) is not { } project)
            {
                continue;
            }
            PageRead page = (await ReadAsync(path, text, project)).Read;
            if (declared is not null && page.Controls?.Code is { } own && page.Page.Main?["Inherits"]?.Split(',')[0].Trim() == symbol.Type
                && !declared.Any(d => PathNames.Same(own, d) || PageOf?.Invoke(d) is { } of && PathNames.Same(of, path)))
            {
                continue;
            }
            List<TextRange> uses = [.. await BackgroundWork.Run(() => PageUses.Of(page.Page, page.Controls!, symbol))];
            uses.AddRange(page.Code is { } code ? await code.UsesAsync(server(), id) : []);
            if (uses.Count > 0)
            {
                found.Add((path, text, [.. uses.Distinct().OrderBy(u => u.Start)]));
            }
        }
        return found;
    }

    /// <summary>The folder's pages and sites' configurations that hold a name, each with its text as an editor or the disk has it, or as it
    /// is held.</summary>
    public async Task<(IReadOnlyList<(string Path, TextSnapshot Text)> Pages, IReadOnlyList<(string Path, TextSnapshot Text)> Configurations)> NamingAsync(string name, Func<string, TextSnapshot?>? held)
    {
        IReadOnlyList<string> asked = Pages;
        (string? root, IReadOnlyList<string> all) = files();
        Func<string, string?> read = texts().Text;
        return await BackgroundWork.Run(() => (Naming(asked, name, read, held),
            Naming(root is null ? [] : [.. all.Where(f => Path.GetFileName(f).Equals(PageConfig.FileName, StringComparison.OrdinalIgnoreCase)).Select(f => Path.Combine(root, f))], name, read, held)));
    }

    /// <summary>Those of some files that hold a name, each with its text as an editor or the disk has it, or as it is held.</summary>
    internal static IReadOnlyList<(string Path, TextSnapshot Text)> Naming(IReadOnlyList<string> files, string name, Func<string, string?> read, Func<string, TextSnapshot?>? held) => [.. files
        .Select(p => (Path: p, Text: held?.Invoke(p) ?? (read(p) is { } text ? TextSnapshot.From(text) : null)))
        .Where(p => p.Text?.ToString().Contains(name, StringComparison.Ordinal) == true).Select(p => (p.Path, p.Text!))];

    /// <summary>What a read of a page found: the page, what is wrong in it, and whether its code is Visual Basic's where it doesn't say.</summary>
    private sealed record PageFound(PageRead Read, IReadOnlyList<XamlDiagnostic> Problems, bool Basic);

    private Task<PageFound> ReadAsync(string path, TextSnapshot text, XamlProject? project)
    {
        UiThread.Check();
        Func<string, string?> read = texts().Text;
        string? open = folder();
        return BackgroundWork.Run(() =>
        {
            string root = project?.Inputs.Folder ?? PageConfig.SiteOf(path, open) ?? Path.GetDirectoryName(path)!;
            PageFile page = PageFile.Read(text.ToString());
            PageConfig config = PageConfig.Of(path, root, read);
            PageControls? controls = project is null ? null : ControlsOf(page, path, root, project, read, config);
            return new PageFound(new PageRead(page, controls, project, root)
            {
                IsBasic = config.IsVisualBasic(page),
                Code = controls is null || config.IsVisualBasic(page) ? null : Asked(path, page, PageScript.Of(page, controls, config.Namespaces)),
                Lacking = controls is null || project!.Inputs.Site is not null ? null : PageDesigner.Lacking(page, controls, path, root, read),
            }, PageDiagnostics.Of(page, controls), PageConfig.IsBasic(config.DefaultLanguage));
        });
    }

    /// <summary>A page's C# as Passenger's extension takes it, each piece at its place in the page.</summary>
    private static ServedCode? Asked(string path, PageFile page, PageScript? script) => script is null ? null
        : new ServedCode(path, page.Text, new Roslyn.Extension.XamlCode(script.Base, [.. script.Pieces.Select((p, i) =>
            new Roslyn.Extension.XamlCodeBlock(page.Text.Substring(p.Start, p.Length), [.. Enumerable.Range(p.Start, p.Length + 1)])
            {
                Before = p.Before,
                After = i < script.Pieces.Count - 1 ? p.After : p.After + script.Ends,
            })]) { DerivesWith = script.Usings });

    /// <summary>What a page's tags name, by its project's types and its site's configuration.</summary>
    internal static PageControls ControlsOf(PageFile page, string path, string root, XamlProject project, Func<string, string?> read, PageConfig? config = null)
    {
        config ??= PageConfig.Of(path, root, read);
        PageControls controls = new(project.Types, config.With(page, path, root), read, config.Whole, Known(project)) { Site = project.Inputs.Site is null ? null : root };
        return controls.CodeOf(page, path) is not { } code ? controls : new PageControls(project.Types, config.With(page, path, root), read, config.Whole, Known(project)) { Site = root, Code = code };
    }

    /// <summary>The assemblies whose types a project's read has as they stand: those it references and those of the C# read, none that
    /// is known as of a build alone.</summary>
    private static HashSet<string> Known(XamlProject project) =>
        [with(StringComparer.OrdinalIgnoreCase), .. project.Types.Assemblies.Select(a => a.Name).Append(project.Types.AssemblyName).Concat(project.Referenced.Select(r => r.AssemblyName)).Where(n => !project.Unread.Contains(n))];

    /// <summary>A site's own files of an extension, by the address a page names each by.</summary>
    public static IReadOnlyList<string> FilesOf(string root, string extension) =>
        [.. ProjectFolders.Under(root).SelectMany(f => Directory.EnumerateFiles(f, "*" + extension)).Select(f => "~/" + PathNames.Relative(f, root)).Order(StringComparer.OrdinalIgnoreCase)];
}
