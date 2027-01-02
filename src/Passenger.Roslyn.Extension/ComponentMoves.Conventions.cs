using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Passenger.Core;
using static Passenger.Roslyn.Extension.SyntaxReads;

namespace Passenger.Roslyn.Extension;

/// <summary>Who may open a page, as the program says it by where the page's file lies: AuthorizeFolder("/Admin") and the seven
/// calls beside it. ASP.NET Core says nothing of a folder or page such a call names that is not there. So the text follows
/// what it names where that moves whole, and a page that leaves a call's reach, or comes into one that opens it to anybody,
/// is warned of. A path the program works out as it runs is passed over.</summary>
internal sealed partial class ComponentMoves
{
    private const string Areas = "Areas";
    private const string DefaultPages = "Pages";

    /// <summary>What a page is to those calls: its area, null for none, and its path below its folder of pages ("/Admin/Index").</summary>
    private sealed record PagePlace(string? Area, string Path);

    /// <summary>One such call: whether it opens pages to anybody, whether it names a folder, what it names, and where its path and
    /// area are written as plain strings.</summary>
    private sealed record Convention(DocumentId File, string FilePath, Place At, string Method, bool Opens, bool IsFolder, PagePlace Names, LiteralExpressionSyntax? PathWritten, LiteralExpressionSyntax? AreaWritten, string Written)
    {
        public bool Reaches(PagePlace page) => string.Equals(Names.Area, page.Area, StringComparison.OrdinalIgnoreCase)
            && (IsFolder ? Names.Path == "/" || page.Path.StartsWith(Names.Path + "/", StringComparison.OrdinalIgnoreCase) : page.Path.Equals(Names.Path, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A project's calls, and the folder of its pages below the project ("Pages"), null where that can't be read.</summary>
    private sealed record PageRules(string? Pages, IReadOnlyList<Convention> Calls);

    private readonly Dictionary<ProjectId, PageRules> rules = [];

    /// <summary>The pages moved that anybody can open by their own attributes or their old folder's, whatever a call says.</summary>
    private readonly HashSet<RazorFile> opens = [];

    /// <summary>The calls whose text follows what it names, each with what it is to name.</summary>
    private readonly Dictionary<Convention, PagePlace> renamed = [];

    /// <summary>The calls that name a folder or page moved made to name it where it goes, and the pages moved warned of where a call
    /// no longer reaches them or opens them.</summary>
    private async Task<Solution> WithConventionsAsync(Solution after)
    {
        RazorFile[] pages = [.. files.Values.Where(static f => f.To != f.Path && IsPage(f.Path) && !IsImports(f.Path) && IsGuarded(f))];
        if (pages.Length == 0)
        {
            return after;
        }
        foreach (Project project in pages.SelectMany(static p => new[] { p.Project, p.Target }).DistinctBy(static p => p.Id))
        {
            rules[project.Id] = await RulesOfAsync(project).ConfigureAwait(false);
        }
        foreach (Project project in pages.Select(static p => p.Project).DistinctBy(static p => p.Id).Where(_ => !copies))
        {
            foreach (Convention call in rules[project.Id].Calls)
            {
                if (WhereTo(call, project) is { } there)
                {
                    renamed[call] = there;
                }
            }
        }
        foreach (RazorFile page in pages)
        {
            SayRules(page);
        }
        foreach (IGrouping<DocumentId, KeyValuePair<Convention, PagePlace>> file in renamed.GroupBy(static r => r.Key.File))
        {
            SyntaxNode root = (await after.GetDocument(file.Key)!.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!;
            Dictionary<LiteralExpressionSyntax, string> written = [];
            foreach ((Convention call, PagePlace there) in file)
            {
                left.Insert(0, new UseLeft(call.FilePath, call.At, Wordings.ConventionFollows(call.Written, there.Area is null || there.Area == call.Names.Area ? there.Path : $"{there.Area}, {there.Path}")));
                // Found again by its words, as the file may name classes moved too.
                foreach (InvocationExpressionSyntax same in root.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(i => WrittenOf(i) == call.Written))
                {
                    LiteralExpressionSyntax[] texts = [.. same.ArgumentList.Arguments.Select(static a => a.Expression).OfType<LiteralExpressionSyntax>()];
                    if (there.Path != call.Names.Path && call.PathWritten is { } path && texts.FirstOrDefault(t => t.Token.Text == path.Token.Text && t.Token.ValueText != call.Names.Area) is { } pathThere)
                    {
                        written[pathThere] = there.Path + (path.Token.ValueText.Length > 1 && path.Token.ValueText.EndsWith('/') ? "/" : string.Empty);
                    }
                    if (there.Area is { } area && area != call.Names.Area && texts.FirstOrDefault(t => t.Token.ValueText == call.Names.Area) is { } areaThere)
                    {
                        written[areaThere] = area;
                    }
                }
            }
            after = after.WithDocumentSyntaxRoot(file.Key, root.ReplaceNodes(written.Keys,
                (old, _) => SyntaxFactory.LiteralExpression(SyntaxKind.StringLiteralExpression, SyntaxFactory.Literal(written[old])).WithTriviaFrom(old)));
        }
        return after;
    }

    /// <summary>What a call is to name once the moves are made: null where what it names stays, goes where the call can't name it,
    /// or is not written there as a plain string.</summary>
    private PagePlace? WhereTo(Convention call, Project project)
    {
        string top = Path.GetDirectoryName(project.FilePath!)!;
        if (call.Names.Path == "/" && call.Names.Area is null || (call.Names.Area is { } area ? $"{Areas}/{area}/{DefaultPages}" : rules[project.Id].Pages) is not { } pages)
        {
            return null;
        }
        string named = Path.GetFullPath(Path.Combine(top, pages, call.Names.Path.Trim('/') + (call.IsFolder ? string.Empty : RazorFiles.Page))).TrimEnd(Path.DirectorySeparatorChar);
        string there = PathNames.AfterMoves(named, moves);
        return PathNames.Same(there, named) || PlaceOf(call.IsFolder ? Path.Combine(there, "Index" + RazorFiles.Page) : there, project) is not { } place ? null
            : place with { Path = call.IsFolder ? place.Path[..^"/Index".Length] is { Length: > 0 } folder ? folder : "/" : place.Path } is var to
                && (to.Area is null) == (call.Names.Area is null) && (to.Path == call.Names.Path || call.PathWritten is not null) && (to.Area == call.Names.Area || call.AreaWritten is not null) ? to : null;
    }

    /// <summary>Warns of a page a call protected and no longer does, of one it opens to anybody where it goes, and of one it opened.</summary>
    private void SayRules(RazorFile page)
    {
        PageRules before = rules[page.Project.Id];
        PageRules after = rules[page.Target.Id];
        PagePlace? was = PlaceOf(page.Path, page.Project);
        PagePlace? now = PlaceOf(page.To, page.Target);
        Convention[] reached = was is null ? [] : [.. before.Calls.Where(c => c.Reaches(was))];
        Convention[] reaches = now is null ? [] : [.. after.Calls.Where(c => (renamed.TryGetValue(c, out PagePlace? names) ? c with { Names = names } : c).Reaches(now))];
        bool opened = opens.Contains(page) || reached.Any(static c => c.Opens);
        foreach (Convention lost in reached.Except(reaches))
        {
            if (lost.Opens || !opened)
            {
                Warn(page, lost.Opens ? Wordings.ConventionClosed(lost.Written, Path.GetFileName(lost.FilePath)) : Wordings.ConventionLost(lost.Written, Path.GetFileName(lost.FilePath)));
            }
        }
        if (!opened && reaches.FirstOrDefault(static c => c.Opens) is { } call)
        {
            Warn(page, Wordings.ConventionOpens(call.Written, Path.GetFileName(call.FilePath)));
        }
    }

    /// <summary>What a .cshtml file is to the calls, by where it lies: below its project's folder of pages, or an area's. Nothing, for a
    /// page renamed to a file of another kind: no call names that.</summary>
    private PagePlace? PlaceOf(string path, Project project)
    {
        if (!IsPage(path) || PathNames.Relative(path, Path.GetDirectoryName(project.FilePath!)!) is not { } below)
        {
            return null;
        }
        below = below[..^RazorFiles.Page.Length];
        string[] names = below.Split('/');
        if (names.Length > 3 && names[0].Equals(Areas, StringComparison.OrdinalIgnoreCase) && names[2].Equals(DefaultPages, StringComparison.OrdinalIgnoreCase))
        {
            return new PagePlace(names[1], "/" + string.Join('/', names[3..]));
        }
        return rules[project.Id].Pages is not { } pages ? null : pages.Length == 0 ? new PagePlace(null, "/" + below)
            : below.StartsWith(pages + "/", StringComparison.OrdinalIgnoreCase) ? new PagePlace(null, below[pages.Length..]) : null;
    }

    /// <summary>A project's calls that say who may open its pages, and where it says its pages are.</summary>
    private async Task<PageRules> RulesOfAsync(Project project)
    {
        string? pages = DefaultPages;
        List<Convention> calls = [];
        foreach (Document document in project.Documents)
        {
            if (await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false) is not { } root
                || !root.DescendantTokens().Any(static t => t.IsKind(SyntaxKind.IdentifierToken) && (IsCall(t.ValueText) || t.ValueText is "RootDirectory" or "WithRazorPagesRoot" or "WithRazorPagesAtContentRoot")))
            {
                continue;
            }
            SemanticModel model = (await document.GetSemanticModelAsync(cancel).ConfigureAwait(false))!;
            foreach (AssignmentExpressionSyntax set in root.DescendantNodes().OfType<AssignmentExpressionSyntax>())
            {
                if (model.GetSymbolInfo(set.Left, cancel).Symbol is IPropertySymbol { Name: "RootDirectory", ContainingType.Name: "RazorPagesOptions" })
                {
                    pages = (model.GetConstantValue(set.Right, cancel).Value as string)?.Trim('/');
                }
            }
            foreach (InvocationExpressionSyntax call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (model.GetOperation(call, cancel) is not IInvocationOperation { TargetMethod: { } method } made || Interfaces.Namespace(method.ContainingType) != "Microsoft.Extensions.DependencyInjection")
                {
                    continue;
                }
                IArgumentOperation[] named = [.. made.Arguments.Where(static a => a.Parameter is { Type.SpecialType: SpecialType.System_String, Name: not "policy" }).OrderBy(static a => a.Parameter!.Ordinal)];
                if (method.Name is "WithRazorPagesRoot" or "WithRazorPagesAtContentRoot")
                {
                    pages = named is [var given] ? (given.Value.ConstantValue.Value as string)?.Trim('/') : string.Empty;
                }
                else if (IsCall(method.Name) && named.Length is 1 or 2 && named.All(static a => a.Value.ConstantValue is { HasValue: true, Value: string }))
                {
                    string path = "/" + ((string)named[^1].Value.ConstantValue.Value!).Trim('/');
                    calls.Add(new Convention(document.Id, document.FilePath!, PlaceAt(await document.GetTextAsync(cancel).ConfigureAwait(false), call.ArgumentList.SpanStart), method.Name,
                        method.Name.StartsWith("AllowAnonymous", StringComparison.Ordinal), method.Name.EndsWith("Folder", StringComparison.Ordinal),
                        new PagePlace(named.Length == 2 ? (string)named[0].Value.ConstantValue.Value! : null, path), named[^1].Value.Syntax as LiteralExpressionSyntax,
                        named.Length == 2 ? named[0].Value.Syntax as LiteralExpressionSyntax : null, WrittenOf(call)));
                }
            }
        }
        return new PageRules(pages, calls);
    }

    /// <summary>A call as a person knows it: its name and what it is given.</summary>
    private static string WrittenOf(InvocationExpressionSyntax call) =>
        ((call.Expression as MemberAccessExpressionSyntax)?.Name.Identifier.ValueText ?? call.Expression.ToString()) + call.ArgumentList;

    private static bool IsCall(string name) => name is "AuthorizePage" or "AuthorizeFolder" or "AuthorizeAreaPage" or "AuthorizeAreaFolder"
        or "AllowAnonymousToPage" or "AllowAnonymousToFolder" or "AllowAnonymousToAreaPage" or "AllowAnonymousToAreaFolder";
}
