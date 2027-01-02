using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;
using Passenger.Xaml.Pages;

namespace Passenger.App.CSharp;

/// <summary>What goes with an action of ASP.NET MVC 5 in the folder's C# and files: the strings that name it, the other methods that answer
/// by its name, and the views named after it (<see cref="ActionNames"/>).</summary>
internal sealed partial class ViewAssist
{
    /// <summary>An action with the views of its own name that it shows, by the files they are.</summary>
    internal sealed record ActionViews(string Name, ActionNamesFound Found, IReadOnlyList<string> Files);

    private async Task<ActionNamesFound?> ActionAsync(ActionNamesAsked asked)
    {
        if (Checks?.Invoke()?.Views.Count is not > 0 || context.CSharp?.Session is not { IsLoaded: true } session)
        {
            return null;
        }
        try
        {
            return await session.ActionNamesAsync(asked) is { Controller: not null } found ? found : null;
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
    }

    /// <summary>What goes with a C# symbol that is an action by its own name; null for any other, and in a folder with no view of .NET
    /// Framework's.</summary>
    private async Task<ActionNamesFound?> ActionAsync(NamedSymbol? symbol, string? name = null) =>
        symbol is { Id: ['M', ':', ..] id, Path: { } path } ? await ActionAsync(new ActionNamesAsked(path, id) { Name = name }) : null;

    /// <summary>The action a string at a place names, in a view or in C# (RedirectToAction's, ActionName's), and where its name starts there; to
    /// be told whether <paramref name="name"/> is taken. Null for a place in no such string.</summary>
    internal async Task<(ActionNamesFound Found, int Start)?> ActionNamedAsync(OpenDocument document, int offset, string? name = null)
    {
        if (ChecksOf(document) is { } checks)
        {
            return IsInString(document.Text.Snapshot, offset) && await checks.ReadAsync(document) is { } code
                && await NameAtAsync(checks, code, offset) is { Kind: RazorNameKind.Action, Declared: { Path: { } path, Id: { } id } } link
                && await ActionAsync(new ActionNamesAsked(path, id, link.Value) { Name = name }) is { } linked ? (linked, link.Start) : null;
        }
        if (document.Syntax?.Current is not { } parsed || Checks?.Invoke()?.Views.Count is not > 0 || StringAt(parsed.Root, offset) is not { } start)
        {
            return null;
        }
        LspPosition at = ServerLines.Of(document.Text.Snapshot).RangeOf(new TextRange(offset, 0)).Start;
        return await ActionAsync(new ActionNamesAsked(document.Path, At: new Place(at.Line, at.Character)) { Name = name }) is { } found ? (found, start) : null;
    }

    /// <summary>Where the text of a plain string at a place starts; null at any other place.</summary>
    private static int? StringAt(SyntaxNode root, int offset)
    {
        if (root.FullSpan.Length == 0)
        {
            return null;
        }
        SyntaxToken token = root.FindToken(Math.Min(offset, root.FullSpan.End - 1));
        return token.IsKind(SyntaxKind.StringLiteralToken) && token.Text.StartsWith('"') && token.SpanStart < offset && offset < token.Span.End ? token.SpanStart + 1 : null;
    }

    private static LspRange RangeOf(Place start, Place end) => new(new LspPosition(start.Line, start.Character), new LspPosition(end.Line, end.Character));

    /// <summary>Where the folder's C# names an action by a string.</summary>
    internal async Task<IReadOnlyList<LspLocation>> ActionUsesAsync(NamedSymbol? symbol) => await ActionAsync(symbol) is { } found
        ? [.. found.Uses.Where(u => u.Kind == RazorNameKind.Action).Select(u => new LspLocation(DocumentUris.FromPath(PathNames.Canonical(u.Path)), RangeOf(u.Start, u.End)))] : [];

    /// <summary>The edits of the folder's C# as an action is renamed from its method: the strings that name it, and the other methods of its
    /// name with their calls, as they are one action; or why it can't have the name.</summary>
    internal async Task<(IReadOnlyList<PlacedEdits> Edits, Words? Problem)> ActionRenameAsync(NamedSymbol symbol, string name) => await ActionAsync(symbol, name) is not { } found ? ([], null)
        : Taken(found, name) is { } taken ? ([], taken) : (EditsOf(found, name, found.Others), null);

    /// <summary>Why an action can't have a name: another of its controller has it and answers the same requests.</summary>
    internal static Words? Taken(ActionNamesFound found, string name) => found.IsTaken ? AssistWords.ActionTaken(controller: Words.Verbatim(found.Controller!), name: Words.Verbatim(name)) : null;

    private static PlacedEdits[] EditsOf(ActionNamesFound found, string name, IReadOnlyList<CodePlace> others) =>
        [.. found.Uses.Where(u => u.Kind == RazorNameKind.Action).Select(u => (u.Path, Range: RangeOf(u.Start, u.End))).Concat(others.Select(o => (o.Path, Range: RangeOf(o.Start, o.End))))
            .GroupBy(e => PathNames.Canonical(e.Path), PathNames.Comparer).Select(file => new PlacedEdits(file.Key, [.. file.Select(e => new LspTextEdit(e.Range, name))]))];

    /// <summary>The edits of an action no method has the name of (each is given it by ActionName) as it is renamed: every string that names
    /// it, in the C# and in the views.</summary>
    internal async Task<IReadOnlyList<PlacedEdits>> ActionStringsAsync(ActionNamesFound found, string name, Func<string, TextSnapshot?> held)
    {
        List<PlacedEdits> edits = [.. EditsOf(found, name, [])];
        foreach ((string path, TextSnapshot text, IReadOnlyList<RazorViewName> names) in Checks?.Invoke() is { } checks ? await checks.ViewNamesAsync(found.Name, held) : [])
        {
            ServerLines lines = ServerLines.Of(text);
            LspTextEdit[] links = [.. names.Where(n => n.Kind == RazorNameKind.Action && n.Ids.Any(found.Ids.Contains)).Select(n => new LspTextEdit(lines.RangeOf(TextRange.FromBounds(n.Start, n.End)), name))];
            if (links.Length > 0)
            {
                edits.Add(new PlacedEdits(path, links));
            }
        }
        return edits;
    }

    /// <summary>The views an action at a place of a file shows by its own name, by its method or by a string that names it; null where there is
    /// none to go with it.</summary>
    internal async Task<ActionViews?> ActionViewsAsync(OpenDocument document, LspDocument? served, int offset, CancellationToken cancel = default) => Checks?.Invoke()?.Views.Count is not > 0 ? null
        : (await ActionNamedAsync(document, offset))?.Found is { } named ? await ViewsOfAsync(named)
        : served is not null && await ActionAsync(await served.SymbolAtAsync(offset, cancel)) is { } found ? await ViewsOfAsync(found) : null;

    internal static async Task<ActionViews?> ViewsOfAsync(ActionNamesFound found)
    {
        if (!found.ShowsOwnView || (found.Method?.Path ?? (found.Uses.Count > 0 ? found.Uses[0].Path : null)) is not { } path)
        {
            return null;
        }
        IReadOnlyList<string> files = await BackgroundWork.Run(() => ViewPlace.OfController(path, found.Controller!, found.Area!)?.OwnOf(found.Name) ?? []);
        return files.Count > 0 ? new ActionViews(found.Name, found, files) : null;
    }

    /// <summary>The edits of what names an action's views, in the folder's C# and its other views, as those are named otherwise.</summary>
    internal async Task<IReadOnlyList<PlacedEdits>> ViewRenameAsync(ActionViews views, string name, Func<string, TextSnapshot?> held)
    {
        List<PlacedEdits> edits = [];
        foreach (IGrouping<string, ActionNameUse> file in views.Found.Uses.Where(u => u.Kind != RazorNameKind.Action).GroupBy(u => PathNames.Canonical(u.Path), PathNames.Comparer))
        {
            LspTextEdit[] named = await BackgroundWork.Run(() => file.Where(u => u.Controller is { } controller && Leads(ViewPlace.OfController(file.Key, controller, u.Area), u.Value))
                .Select(u => (Range: RangeOf(u.Start, u.End), To: ViewPlace.Renamed(u.Value, views.Name, name))).Where(e => e.To is not null).Select(e => new LspTextEdit(e.Range, e.To!)).ToArray());
            if (named.Length > 0)
            {
                edits.Add(new PlacedEdits(file.Key, named));
            }
        }
        foreach ((string path, TextSnapshot text, IReadOnlyList<RazorViewName> names) in Checks?.Invoke() is { } checks ? await checks.ViewNamesAsync(views.Name, held) : [])
        {
            ServerLines lines = ServerLines.Of(text);
            LspTextEdit[] named = await BackgroundWork.Run(() => names.Where(n => n.Kind is RazorNameKind.View or RazorNameKind.Layout && Leads(ViewPlace.Of(path), n.Value))
                .Select(n => (Range: lines.RangeOf(TextRange.FromBounds(n.Start, n.End)), To: ViewPlace.Renamed(n.Value, views.Name, name))).Where(e => e.To is not null).Select(e => new LspTextEdit(e.Range, e.To!)).ToArray());
            if (named.Length > 0)
            {
                edits.Add(new PlacedEdits(path, named));
            }
        }
        return edits;

        bool Leads(ViewPlace? from, string value) => from?.Find(value) is { } file && views.Files.Any(f => PathNames.Same(f, file));
    }
}
