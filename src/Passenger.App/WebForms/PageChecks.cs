using Passenger.App.Editors;
using Passenger.App.Web;
using Passenger.App.Workspace;
using Passenger.App.Xaml;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages;
using Passenger.Text;
using Passenger.Xaml;
using Passenger.Xaml.Features;
using Passenger.Xaml.Pages;

namespace Passenger.App.WebForms;

/// <summary>A Web Forms page read as its text stood: its directives and tags, the controls it may use (null while its project's types
/// are read, or for a page of no project), and the site it is in.</summary>
internal sealed record PageRead(PageFile Page, PageControls? Controls, XamlProject? Project, string Root);

/// <summary>Each open Web Forms page, control, master page or handler read by Passenger (<see cref="PageFile"/>), its server controls by
/// the types of its project as XAML's are (<see cref="XamlService.SiteAsync"/>), as it opens, once its typing pauses and as what
/// it is read against changes: what is wrong marked beside its HTML server's marks (<see cref="WebDocument.ShowBeside"/>), and its
/// code coloured in the language its site's configuration gives it. A UI-thread object.</summary>
internal sealed class PageChecks(XamlService xaml, Func<OpenDocument, WebDocument?> webOf, Func<OpenTexts> texts, Func<string?> folder) : OpenFileChecks<PageChecks.Kept>(TypingPauses.WebChecks)
{
    /// <summary>Who checks a page, as an agent is told while a check is under way.</summary>
    public const string Checker = "Passenger's reading of the page";

    /// <summary>The extensions of the files a page names controls by.</summary>
    private static readonly string[] Named = [".ascx", ".master"];

    /// <summary>What it last read of an open page, at the text's version it read.</summary>
    internal sealed class Kept
    {
        public (int Version, PageRead Read)? Last { get; set; }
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

    protected override (string Checker, Kept Kept)? Follow(OpenDocument document) => IsPage(document) ? (Checker, new Kept()) : null;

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
        if (Mark(document, reading, found))
        {
            kept.Last = (reading.Version, found.Read);
        }
    }

    private bool Mark(OpenDocument document, Reading reading, PageFound found)
    {
        if (!Stands(document, reading))
        {
            return false;
        }
        document.BasicByDefault = found.Basic;
        IReadOnlyList<Marker> marks = [.. found.Problems.OrderBy(p => p.Range.Start)
            .Select(p => new Marker(p.Range, p.Severity == XamlSeverity.Error ? MarkerKind.Error : MarkerKind.Warning, p.Message.English) { Worded = p.Message })];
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
        if (kept.Last is ({ } read, { } last) && read == version && last.Project == project)
        {
            return last;
        }
        PageFound found = await ReadAsync(document.Path, text, project);
        if (document.Text.Version == version)
        {
            kept.Last = (version, found.Read);
        }
        return found.Read;
    }

    /// <summary>What a read of a page found: the page, what is wrong in it, and whether its code is Visual Basic's where it doesn't say.</summary>
    private sealed record PageFound(PageRead Read, IReadOnlyList<XamlDiagnostic> Problems, bool Basic);

    private Task<PageFound> ReadAsync(string path, TextSnapshot text, XamlProject? project)
    {
        UiThread.Check();
        Func<string, string?> read = texts().Text;
        string? open = folder();
        return BackgroundWork.Run(() =>
        {
            string root = project?.Inputs.Folder ?? SiteOf(path, open);
            PageFile page = PageFile.Read(text.ToString());
            PageConfig config = PageConfig.Of(path, root, read);
            PageControls? controls = project is null ? null : new PageControls(project.Types, config.With(page, path, root), read, config.Whole, Known(project));
            return new PageFound(new PageRead(page, controls, project, root), PageDiagnostics.Of(page, controls), PageConfig.IsBasic(config.DefaultLanguage));
        });
    }

    /// <summary>The assemblies whose types a project's read has as they stand: those it references and those of the C# read, none that
    /// is known as of a build alone.</summary>
    private static HashSet<string> Known(XamlProject project) =>
        [with(StringComparer.OrdinalIgnoreCase), .. project.Types.Assemblies.Select(a => a.Name).Append(project.Types.AssemblyName).Concat(project.Referenced.Select(r => r.AssemblyName)).Where(n => !project.Unread.Contains(n))];

    /// <summary>The folder of the site a page of no project is in: the farthest above it that has a configuration, within the folder
    /// open; the page's own where none has.</summary>
    private static string SiteOf(string path, string? within)
    {
        string own = Path.GetDirectoryName(path)!;
        string site = own;
        for (string? at = own; at is not null && within is not null && (PathNames.Same(at, within) || PathNames.IsUnder(at, within)); at = Path.GetDirectoryName(at))
        {
            site = PageConfig.IsSite(at) ? at : site;
        }
        return site;
    }

    /// <summary>A site's own files of an extension, by the address a page names each by.</summary>
    public static IReadOnlyList<string> FilesOf(string root, string extension) =>
        [.. ProjectFolders.Under(root).SelectMany(f => Directory.EnumerateFiles(f, "*" + extension)).Select(f => "~/" + PathNames.Relative(f, root)).Order(StringComparer.OrdinalIgnoreCase)];
}
