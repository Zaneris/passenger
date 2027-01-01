using Passenger.App.CSharp;
using Passenger.App.Editors;
using Passenger.App.Web;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Xaml.Pages;

namespace Passenger.App.WebForms;

/// <summary>Each open view of .NET Framework's Razor (ASP.NET MVC 5's .cshtml), its C# read by Razor's own parser in the language server
/// (<see cref="RoslynSession.RazorViewAsync"/>) and checked and coloured there as part of the class its configuration makes it, its
/// marks beside its HTML server's. A UI-thread object.</summary>
internal sealed class ViewChecks(Func<RoslynSession?> server, Func<OpenDocument, WebDocument?> webOf, Func<OpenTexts> texts, Func<string?> folder,
    Func<(string? Root, IReadOnlyList<string> Files)> files) : OpenFileChecks<ViewChecks.Kept>(TypingPauses.WebChecks)
{
    /// <summary>Who checks a view, as an agent is told while a check is under way.</summary>
    public const string Checker = "Passenger's reading of the view";

    /// <summary>What it last read of an open view, at the text's version, and how many changes the server had taken in as it was checked.</summary>
    internal sealed class Kept(OpenDocument document)
    {
        public (int Version, ServedCode Code)? Last { get; set; }

        public (RoslynSession Server, long Changes)? Checked { get; set; }

        public ServedColours Colours { get; } = new(document);
    }

    public static bool IsView(OpenDocument document) => document.Language == Language.RazorView;

    protected override (string Checker, Kept Kept)? Follow(OpenDocument document) => IsView(document) ? (Checker, new Kept(document)) : null;

    protected override void LetGo(OpenDocument document, Kept kept) => kept.Colours.Dispose();

    /// <summary>Files written that views are read by: their configuration.</summary>
    public void FilesChanged(IEnumerable<string> paths)
    {
        if (paths.Any(FrameworkViews.IsToldBy))
        {
            FrameworkViews.Forget();
            Changed(kept =>
            {
                kept.Last = null;
                return true;
            });
        }
    }

    /// <summary>A view shown again: checked anew where the server took in a change since, as of its model's class.</summary>
    public void Shown(OpenDocument document)
    {
        if (KeptOf(document) is { Checked: { } last } && server() is { IsLoaded: true } csharp && last != (csharp, csharp.Server.Changes))
        {
            Changed(kept => kept == KeptOf(document));
        }
    }

    protected override async Task CheckAsync(OpenDocument document, Kept kept)
    {
        Reading reading = Begin(document);
        int length = document.Text.Snapshot.Length;
        if (server() is not { IsLoaded: true } csharp)
        {
            // Checked again once it has loaded.
            return;
        }
        (RoslynSession, long) asked = (csharp, csharp.Server.Changes);
        if (await ReadAsync(document) is not { } code || await code.ChecksAsync(csharp) is not { } found || !Stands(document, reading))
        {
            return;
        }
        kept.Checked = asked;
        IReadOnlyList<Roslyn.Extension.RazorViewName> names = await NamesAsync(code, null) is { } named ? named.Names : [];
        if (!Stands(document, reading))
        {
            return;
        }
        IReadOnlyList<Marker> marks = [.. ServedCode.Marks(found, length).Concat(names.Where(n => n.Missing && n.End <= length).Select(Missing)).OrderBy(m => m.Range.Start)];
        if (webOf(document) is { } web)
        {
            web.ShowBeside(marks);
        }
        else
        {
            Show(document, reading, marks);
        }
        // The one directive ASP.NET Core's Razor has none of, whose colours a view has.
        const string Helper = "@helper";
        IEnumerable<Roslyn.Extension.XamlCodeColour> helpers = ViewCode.Read(code.Text).Where(p => p.Kind == ViewPieceKind.Statements && code.Text.AsSpan(p.Start).StartsWith(Helper, StringComparison.Ordinal))
            .Select(p => new Roslyn.Extension.XamlCodeColour(p.Start + 1, p.Start + Helper.Length, "keyword"));
        kept.Colours.Show([.. found.Colours.Concat(helpers).OrderBy(c => c.Start)], reading.Version);
    }

    /// <summary>A link to an action or a controller there is none of, which answers a person nothing as it is followed.</summary>
    private static Marker Missing(Roslyn.Extension.RazorViewName name)
    {
        Words said = name.Kind == Roslyn.Extension.RazorNameKind.Action ? PageWords.ActionUnknown(controller: Words.Verbatim(name.Controller!), name: Words.Verbatim(name.Value)) : PageWords.ControllerUnknown(name: Words.Verbatim(name.Value));
        return new Marker(TextRange.FromBounds(name.Start, name.End), MarkerKind.Warning, said.English) { Worded = said };
    }

    /// <summary>The actions, controllers and views a view's C# names, and what may stand at a place in a name.</summary>
    public async Task<Roslyn.Extension.RazorViewNamesFound?> NamesAsync(ServedCode code, int? at)
    {
        ViewPlace? place = ViewPlace.Of(code.Path);
        if (server() is not { IsLoaded: true } csharp)
        {
            return null;
        }
        try
        {
            return await csharp.RazorViewNamesAsync(new Roslyn.Extension.RazorViewNamesAsked(code.Path, code.Code, place?.Area, place?.Controller, at));
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
    }

    /// <summary>An open view's C# as its text stands, by the server; null before it has loaded, and for a file that is no view.</summary>
    /// <param name="caret">For completion, where the caret is, a member about to be named there being part of the C#.</param>
    public async Task<ServedCode?> ReadAsync(OpenDocument document, int? caret = null)
    {
        UiThread.Check();
        if (KeptOf(document) is not { } kept)
        {
            return null;
        }
        int version = document.Text.Version;
        if (caret is null && kept.Last is ({ } read, { } last) && read == version)
        {
            return last;
        }
        ServedCode? code = await ReadAsync(document.Path, document.Text.Snapshot.ToString(), caret);
        if (caret is null && code is not null && document.Text.Version == version)
        {
            kept.Last = (version, code);
        }
        return code;
    }

    private async Task<ServedCode?> ReadAsync(string path, string text, int? caret)
    {
        if (server() is not { IsLoaded: true } csharp)
        {
            return null;
        }
        Func<string, string?> read = texts().Text;
        string root = folder() ?? Path.GetDirectoryName(path)!;
        ViewConfig config = await BackgroundWork.Run(() => ViewConfig.Of(path, root, read));
        try
        {
            return await csharp.RazorViewAsync(new Roslyn.Extension.RazorViewAsked(text, config.Base, config.TakesModel, config.Namespaces, caret)) is { } code ? new ServedCode(path, text, code) : null;
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
    }

    private IReadOnlyList<string>? listed;
    private IReadOnlyList<string> views = [];

    /// <summary>The folder's views of .NET Framework's Razor, by its files as they are listed; read again only as those change.</summary>
    public IReadOnlyList<string> Views
    {
        get
        {
            UiThread.Check();
            if (files() is ({ } root, { } now) && now != listed)
            {
                listed = now;
                views = [.. now.Where(f => f.EndsWith(RazorFiles.Page, StringComparison.OrdinalIgnoreCase)).Select(f => Path.Combine(root, f)).Where(FrameworkViews.Holds)];
            }
            return views;
        }
    }

    /// <summary>The names of actions, controllers and views in the views that hold a name, each with where it stands in its view as that is held.</summary>
    public async Task<IReadOnlyList<(string Path, TextSnapshot Text, IReadOnlyList<Roslyn.Extension.RazorViewName> Names)>> ViewNamesAsync(string name, Func<string, TextSnapshot?>? held)
    {
        IReadOnlyList<string> asked = Views;
        Func<string, string?> read = texts().Text;
        List<(string, TextSnapshot, IReadOnlyList<Roslyn.Extension.RazorViewName>)> found = [];
        foreach ((string path, TextSnapshot text) in await BackgroundWork.Run(() => PageChecks.Naming(asked, name, read, held)))
        {
            if (await ReadAsync(path, text.ToString(), null) is { } code && await NamesAsync(code, null) is { } names)
            {
                found.Add((path, text, names.Names));
            }
        }
        return found;
    }

    /// <summary>The folder's views that hold a name, each with its text as an editor or the disk has it, or as it is held.</summary>
    public async Task<IReadOnlyList<(string Path, TextSnapshot Text)>> NamingAsync(string name, Func<string, TextSnapshot?>? held)
    {
        IReadOnlyList<string> asked = Views;
        Func<string, string?> read = texts().Text;
        return await BackgroundWork.Run(() => PageChecks.Naming(asked, name, read, held));
    }

    /// <summary>Where the folder's views name a symbol by its documentation id, each as its text stands, or as <paramref name="held"/> has it;
    /// only those that hold its name are read.</summary>
    public async Task<IReadOnlyList<(string Path, TextSnapshot Text, IReadOnlyList<TextRange> Uses)>> UsesAsync(string name, string id, Func<string, TextSnapshot?>? held = null)
    {
        IReadOnlyList<string> asked = Views;
        if (asked.Count == 0)
        {
            return [];
        }
        Func<string, string?> read = texts().Text;
        IReadOnlyList<(string Path, TextSnapshot Text)> naming = await BackgroundWork.Run(() => PageChecks.Naming(asked, name, read, held));
        List<(string, TextSnapshot, IReadOnlyList<TextRange>)> found = [];
        foreach ((string path, TextSnapshot text) in naming)
        {
            if (await ReadAsync(path, text.ToString(), null) is not { } code)
            {
                continue;
            }
            // An action by the string that names it too.
            List<TextRange> uses = [.. await code.UsesAsync(server(), id)];
            uses.AddRange(id.StartsWith("M:", StringComparison.Ordinal) && await NamesAsync(code, null) is { } named
                ? named.Names.Where(n => n.Ids.Contains(id) && n.Value.Equals(name, StringComparison.OrdinalIgnoreCase)).Select(n => TextRange.FromBounds(n.Start, n.End)) : []);
            if (uses.Count > 0)
            {
                found.Add((path, text, [.. uses.Distinct().OrderBy(u => u.Start)]));
            }
        }
        return found;
    }
}
