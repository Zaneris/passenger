using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.Core;

namespace Passenger.Roslyn.Extension;

/// <summary>What an _Imports.razor gives the components under it besides usings, and a _ViewImports.cshtml its pages, which one
/// that leaves its reach would lose with nothing said: a page's [Authorize], its layout, the class it inherits, a service it
/// uses. Razor has a file's own layout, base class and service win over its folder's, but gives a class every attribute and
/// interface of both, where one that may stand once doesn't compile twice; and [AllowAnonymous] opens a page whatever else
/// asks for authorization.</summary>
internal sealed partial class ComponentMoves
{
    private const string Attribute = "attribute";
    private const string Implements = "implements";
    private const string Inherits = "inherits";
    private const string Inject = "inject";

    /// <summary>A directive of a Razor file: its kind, what it gives, and where it is written.</summary>
    private sealed record Imported(string Kind, string Given, RazorFile File, int Line)
    {
        public string Written => $"@{Kind} {Given}";
    }

    /// <summary>The attributes a directive or a code-behind gives a class: whether one opens a page to anybody, whether one asks
    /// for authorization, and those that may stand on a class only once.</summary>
    private sealed record Gives(bool Opens, bool Guards, IReadOnlyList<INamedTypeSymbol> Once);

    private readonly List<ImportsGave> gave = [];

    /// <summary>What a person must know of a page's protection, or of what no longer builds.</summary>
    private readonly List<UseLeft> warned = [];

    /// <summary>The directives a component's old folder gave it and its new one does not, for the file to have itself: every
    /// attribute and interface, the layout and base class nearest it where it names none, and a service it uses.</summary>
    private async Task<IReadOnlyList<Imported>> CarriedAsync(RazorFile file)
    {
        IReadOnlyList<Imported> own = DirectivesIn(file);
        IReadOnlyList<Imported> before = Over(file, moving: false);
        IReadOnlyList<Imported> after = Over(file, moving: true);
        (Gives behind, string? derives) = IsPage(file.Path) ? (await ByModelAsync(file).ConfigureAwait(false), null) : await BehindAsync(file).ConfigureAwait(false);
        bool guarded = IsGuarded(file);
        Dictionary<Imported, Gives> gives = [];
        foreach (Imported each in own.Concat(before).Concat(after).Where(static d => d.Kind == Attribute))
        {
            gives[each] = await GivenByAsync(each).ConfigureAwait(false);
        }
        bool Opens(IEnumerable<Imported> lines) => guarded && (behind.Opens || lines.Any(l => gives.TryGetValue(l, out Gives? each) && each.Opens));
        bool Guards(IEnumerable<Imported> lines) => guarded && (behind.Guards || lines.Any(l => gives.TryGetValue(l, out Gives? each) && each.Guards));
        Imported? Twice(IReadOnlyList<INamedTypeSymbol> once) => after.FirstOrDefault(a => gives.TryGetValue(a, out Gives? there) && there.Once.Any(t => once.Contains(t, SymbolEqualityComparer.Default)));
        if (Opens(before.Concat(own)))
        {
            opens.Add(file);
        }

        List<Imported> carried = [];
        foreach (Imported given in before.Where(static d => d.Kind is not (AddHelper or RemoveHelper or HelperPrefix)).DistinctBy(static d => d.Written))
        {
            bool lacks = given.Kind is Attribute or Implements or Inject
                ? !after.Concat(own).Any(d => d.Written == given.Written)
                : !own.Any(d => d.Kind == given.Kind) && before.Last(d => d.Kind == given.Kind).Written == given.Written && after.LastOrDefault(d => d.Kind == given.Kind)?.Written != given.Written;
            // Who may open a view its controller says: such a line in one says nothing.
            if (!guarded && given.Kind == Attribute && (gives[given].Opens || gives[given].Guards))
            {
                continue;
            }
            if (!lacks || given.Kind == Inject && !await UsesAsync(file, given.Given.Split(' ')[^1]).ConfigureAwait(false))
            {
                continue;
            }
            if (given.Given.Count(static c => c is '[' or '(') != given.Given.Count(static c => c is ']' or ')'))
            {
                Warn(file, Wordings.ImportLineLeft(given.Written, ImportsNameOf(file)));
            }
            else if (given.Kind == Attribute && gives[given].Opens && Guards(after.Concat(own)))
            {
                Warn(file, Wordings.PageGuardedThere(given.Written));
            }
            else if (given.Kind == Attribute && Twice(gives[given].Once) is { } there)
            {
                left.Add(new UseLeft(file.Path, new Place(0, 0), Wordings.ImportGivesOther(given.Written, there.Written)));
            }
            else
            {
                carried.Add(given);
            }
        }
        if (Guards(before.Concat(own)) && !Opens(before.Concat(own)) && Opens(after))
        {
            Warn(file, Wordings.PageOpenThere(after.First(a => gives.TryGetValue(a, out Gives? each) && each.Opens).Written));
        }
        TakeOutTwice();
        if (derives is not null && !own.Concat(carried).Any(static d => d.Kind == Inherits) && after.Any(static d => d.Kind == Inherits))
        {
            // Its code-behind names its base class, which Razor's half must name too.
            carried.Add(new Imported(Inherits, derives, file, -1));
        }
        if (IsPage(file.Path))
        {
            carried.AddRange(await HelpersAsync(file, own, before, after).ConfigureAwait(false));
        }
        return carried;

        // What the component gives itself and its new folder gives it too, where a class takes it only once.
        void TakeOutTwice()
        {
            foreach (Imported mine in own)
            {
                Imported? there = mine.Kind == Implements ? after.FirstOrDefault(a => a.Written == mine.Written) : mine.Kind == Attribute ? Twice(gives[mine].Once) : null;
                if (there is null)
                {
                    continue;
                }
                EditsOf(file).Replace(file.Text.Lines[mine.Line].SpanIncludingLineBreak, string.Empty);
                if (there.Written != mine.Written)
                {
                    Warn(file, Wordings.OwnGaveWay(mine.Written, there.Written));
                }
            }
            if (Twice(behind.Once) is { } both)
            {
                Warn(file, Wordings.GivenTwice(both.Written));
            }
        }
    }

    private void Warn(RazorFile file, Wording why) => warned.Add(new UseLeft(file.Path, new Place(0, 0), why));

    /// <summary>The directives that reach a file from the files of imports over it, the farthest first, now or once moved.</summary>
    private IReadOnlyList<Imported> Over(RazorFile file, bool moving) =>
        [.. ImportsOver(file, moving).Reverse().SelectMany(static f => DirectivesIn(f.File))];

    private static IReadOnlyList<Imported> DirectivesIn(RazorFile file) =>
        [.. Written(file.Text).Select(static l => (l.LineNumber, Match: ImportedLine().Match(l.ToString()))).Where(static l => l.Match.Success)
            .Select(l => new Imported(l.Match.Groups[1].Value, string.Join(' ', l.Match.Groups[2].Value.Split(' ', '\t').Where(static w => w.Length > 0)), file, l.LineNumber))];

    /// <summary>What an attribute line gives, its names read as the file that writes it reads them.</summary>
    private async Task<Gives> GivenByAsync(Imported line)
    {
        AttributeSyntax[] written = [.. SyntaxFactory.ParseCompilationUnit(line.Given + " class C;").DescendantNodes().OfType<AttributeSyntax>()];
        List<INamedTypeSymbol> types = [];
        foreach (SourceGeneratedDocument made in line.File.Made)
        {
            if ((await made.GetSyntaxRootAsync(cancel).ConfigureAwait(false))?.DescendantNodes().OfType<ClassDeclarationSyntax>().FirstOrDefault() is not { } type
                || await made.GetSemanticModelAsync(cancel).ConfigureAwait(false) is not { } model)
            {
                continue;
            }
            types = [.. written.Select(a => model.GetSpeculativeSymbolInfo(type.SpanStart, a)).Select(static s => (s.Symbol ?? s.CandidateSymbols.FirstOrDefault())?.ContainingType).OfType<INamedTypeSymbol>()];
            if (types.Count == written.Length)
            {
                break;
            }
        }
        return Of(types);
    }

    private static Gives Of(IReadOnlyCollection<INamedTypeSymbol> types)
    {
        return new Gives(types.Any(static t => Is(t, "IAllowAnonymous")), types.Any(static t => Is(t, "IAuthorizeData") || Is(t, "IAuthorizationRequirementData")), [.. types.Where(static t => !Repeats(t))]);

        static bool Is(INamedTypeSymbol type, string name) => type.AllInterfaces.Any(i => i.Name == name && Interfaces.Namespace(i) == "Microsoft.AspNetCore.Authorization");

        static bool Repeats(INamedTypeSymbol? type)
        {
            for (; type is not null; type = type.BaseType)
            {
                if (type.GetAttributes().FirstOrDefault(static a => a.AttributeClass?.Name == nameof(AttributeUsageAttribute)) is { } usage)
                {
                    return usage.NamedArguments.Any(static n => n is { Key: nameof(AttributeUsageAttribute.AllowMultiple), Value.Value: true });
                }
            }
            return false;
        }
    }

    /// <summary>The attributes a component's code-behind gives its class, and the base class it names.</summary>
    private async Task<(Gives Attributes, string? Derives)> BehindAsync(RazorFile file)
    {
        List<INamedTypeSymbol> types = [];
        string? derives = null;
        foreach (Document document in SyntaxReads.DocumentIdsOf(solution, file.Path + ".cs").Select(solution.GetDocument).OfType<Document>().Take(1))
        {
            SyntaxNode root = (await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!;
            SemanticModel model = (await document.GetSemanticModelAsync(cancel).ConfigureAwait(false))!;
            foreach (ClassDeclarationSyntax type in root.DescendantNodes().OfType<ClassDeclarationSyntax>().Where(c => c.Identifier.ValueText == Path.GetFileNameWithoutExtension(file.Path)))
            {
                types.AddRange(type.AttributeLists.SelectMany(static l => l.Attributes).Select(a => model.GetSymbolInfo(a, cancel).Symbol?.ContainingType).OfType<INamedTypeSymbol>());
                derives ??= type.BaseList?.Types.Select(t => model.GetTypeInfo(t.Type, cancel).Type).FirstOrDefault(static t => t is { TypeKind: TypeKind.Class })?.ToDisplayString();
            }
        }
        return (Of(types), derives);
    }

    /// <summary>Whether a component names a service it is given, in its markup, its <c>@code</c> or its code-behind.</summary>
    private async Task<bool> UsesAsync(RazorFile file, string service)
    {
        foreach (Document document in file.Made.Concat(IsPage(file.Path) ? [] : SyntaxReads.DocumentIdsOf(solution, file.Path + ".cs").Select(solution.GetDocument).OfType<Document>()))
        {
            if (await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false) is { } root && root.DescendantTokens().Any(t => t.IsKind(SyntaxKind.IdentifierToken) && t.ValueText == service
                && t.Parent?.FirstAncestorOrSelf<PropertyDeclarationSyntax>()?.Identifier.ValueText != service))
            {
                return true;
            }
        }
        return false;
    }

    [GeneratedRegex(@"^\s*@(attribute|inherits|implements|layout|inject|model|addTagHelper|removeTagHelper|tagHelperPrefix)\s+(\S.*?)\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex ImportedLine();
}
