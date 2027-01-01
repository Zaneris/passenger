using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Editing;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Simplification;

namespace Passenger.Roslyn.Extension;

/// <summary>A project's calls that read or write JSON through reflection (<see cref="JsonCall"/>) changed to what
/// System.Text.Json's generator writes for their types, all at once: a context of the project's own is told of each type it
/// lacks, or one is made, and each call takes the type from it.</summary>
internal sealed class JsonContexts
{
    private const string SerializableType = "System.Text.Json.Serialization.JsonSerializableAttribute";
    private const string SettingsType = "System.Text.Json.Serialization.JsonSourceGenerationOptionsAttribute";
    private const string PropertyName = "TypeInfoPropertyName";

    /// <summary>A context: the project's own, or one to be made, and the types it is to be told of.</summary>
    private sealed class Plan(string name, INamedTypeSymbol? own, JsonDefaults defaults)
    {
        public string Name => name;

        public INamedTypeSymbol? Own => own;

        /// <summary>What it reads and writes by; <see cref="JsonDefaults.Own"/> for one with settings of its own, taken only where a call's options name it.</summary>
        public JsonDefaults Defaults => defaults;

        /// <summary>Each type the context knows, by the name of what it generated for it.</summary>
        public Dictionary<ITypeSymbol, string> Known { get; } = new(SymbolEqualityComparer.Default);

        public List<(ITypeSymbol Type, string? Name)> Added { get; } = [];

        /// <summary>What the context generates for a type, told of it where it wasn't.</summary>
        public string PropertyOf(ITypeSymbol type)
        {
            if (Known.TryGetValue(type, out string? known))
            {
                return known;
            }
            string plain = Generated(type), named = plain;
            for (int i = 2; Known.ContainsValue(named); i++)
            {
                named = string.Create(CultureInfo.InvariantCulture, $"{plain}{i}");
            }
            Known.Add(type, named);
            Added.Add((type, named == plain ? null : named));
            return named;
        }
    }

    private readonly Project project;
    private readonly Compilation compilation;
    private readonly List<Plan> own;
    private readonly List<Plan> made = [];
    private readonly Dictionary<DocumentId, Dictionary<SyntaxNode, Func<SyntaxNode, SyntaxGenerator, SyntaxNode>>> edits = [];
    private readonly List<(DocumentId Document, SyntaxNode After, Func<SyntaxGenerator, SyntaxNode[]> Written)> inserted = [];
    private readonly HashSet<BaseObjectCreationExpressionSyntax> resolved = [];

    /// <summary>The namespaces of the calls, whose shared one a context made here is put in.</summary>
    private readonly List<string> spaces = [];

    private JsonContexts(Project project, Compilation compilation, List<Plan> own) => (this.project, this.compilation, this.own) = (project, compilation, own);

    /// <summary>A project's contexts as its code has them; null for one without System.Text.Json's generator.</summary>
    public static async Task<JsonContexts?> OfAsync(Project project, CancellationToken cancel)
    {
        if (await project.GetCompilationAsync(cancel).ConfigureAwait(false) is not { } compilation || compilation.GetTypeByMetadataName(JsonCall.ContextType) is not { } context)
        {
            return null;
        }
        List<Plan> own = [];
        IEnumerable<INamedTypeSymbol> found = await SymbolFinder.FindDerivedClassesAsync(context, project.Solution, transitive: false,
            projects: ImmutableHashSet.Create(project), cancel).ConfigureAwait(false);
        foreach (INamedTypeSymbol each in found.Where(c => DeclarationOf(c, project, cancel) is not null && JsonCall.IsNamed(c))
            .OrderBy(c => c.Locations[0].SourceTree?.FilePath, StringComparer.Ordinal).ThenBy(c => c.Locations[0].SourceSpan.Start))
        {
            ImmutableArray<AttributeData> told = each.GetAttributes();
            AttributeData? settings = told.FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == SettingsType);
            // JsonSerializerDefaults.Web is 1.
            Plan plan = new(each.Name, each, settings switch
            {
                null or { ConstructorArguments: [] or [{ Value: 0 }], NamedArguments: [] } => JsonDefaults.General,
                { ConstructorArguments: [{ Value: 1 }], NamedArguments: [] } => JsonDefaults.Web,
                _ => JsonDefaults.Own,
            });
            foreach (AttributeData type in told.Where(a => a.AttributeClass?.ToDisplayString() == SerializableType))
            {
                if (type.ConstructorArguments is [{ Value: ITypeSymbol known }])
                {
                    plan.Known.TryAdd(known, type.NamedArguments.FirstOrDefault(a => a.Key == PropertyName).Value.Value as string ?? Generated(known));
                }
            }
            own.Add(plan);
        }
        return new JsonContexts(project, compilation, own);
    }

    /// <summary>The name of the context a call would take its type from.</summary>
    public string NameFor(JsonCall call) => Planned(call).Name;

    /// <summary>The project's contexts and the types each knows: those it was told of, and those their values are made of.</summary>
    public IEnumerable<(INamedTypeSymbol Context, IReadOnlyCollection<ITypeSymbol> Known)> Own => own.Select(p => (p.Own!, (IReadOnlyCollection<ITypeSymbol>)Reached(p.Own!, p.Known.Keys)));

    /// <summary>The types a context has something generated for, as System.Text.Json's generator goes from each type told of to its
    /// elements and properties: as generated, and as read here where the generator hasn't run since.</summary>
    private static HashSet<ITypeSymbol> Reached(INamedTypeSymbol context, IEnumerable<ITypeSymbol> told)
    {
        HashSet<ITypeSymbol> reached = new(SymbolEqualityComparer.Default);
        Queue<(ITypeSymbol Type, int Steps)> left = new(told.Select(t => (t, 0)));
        while (left.TryDequeue(out (ITypeSymbol Type, int Steps) next))
        {
            // A generic type can hold itself of itself without end, which the generator refuses.
            if (next.Steps < MostSteps && reached.Add(next.Type))
            {
                foreach (ITypeSymbol inner in Within(next.Type))
                {
                    left.Enqueue((inner, next.Steps + 1));
                }
            }
        }
        reached.UnionWith(context.GetMembers().OfType<IPropertySymbol>().Select(p => p.Type).OfType<INamedTypeSymbol>().Where(t => t is { Name: "JsonTypeInfo", TypeArguments.Length: 1 }).Select(t => t.TypeArguments[0]));
        return reached;
    }

    private const int MostSteps = 40;

    private static IEnumerable<ITypeSymbol> Within(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => [array.ElementType],
        // .NET's own are read and written by converters: only what they hold is generated for.
        INamedTypeSymbol named when named.ContainingNamespace?.ToDisplayString() is { } space && (space == "System" || space.StartsWith("System.", StringComparison.Ordinal)) => named.TypeArguments,
        INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct or TypeKind.Interface } named => Properties(named).Select(p => p.Type),
        _ => [],
    };

    private static IEnumerable<IPropertySymbol> Properties(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? at = type; at is not null; at = at.BaseType)
        {
            foreach (IPropertySymbol property in at.GetMembers().OfType<IPropertySymbol>().Where(p => p is { DeclaredAccessibility: Accessibility.Public, IsStatic: false, IsIndexer: false, GetMethod: not null }
                && !p.GetAttributes().Any(a => a.AttributeClass?.Name == "JsonIgnoreAttribute")))
            {
                yield return property;
            }
        }
    }

    /// <summary>Has a call of a document take its type from a context.</summary>
    public void Take(DocumentId document, JsonCall call)
    {
        Plan plan = Planned(call);
        string property = plan.PropertyOf(call.Type);
        foreach (ITypeSymbol beside in call.Beside)
        {
            plan.PropertyOf(beside);
        }
        spaces.Add(SpaceOf(call.Call));
        Edit(document, call.Call, (now, write) => call.Written((InvocationExpressionSyntax)now, write, Named(plan, call.Call, write), property));
        if (call is { Making: { } making, Resolves: null } && resolved.Add(making) && project.Solution.GetDocumentId(making.SyntaxTree) is { } holder)
        {
            Edit(holder, making, (now, write) => JsonCall.Resolving((BaseObjectCreationExpressionSyntax)now, Named(plan, making, write)));
        }
    }

    /// <summary>Tells a context of types, the one named or, with none, the first with the serializer's own defaults, and has
    /// what names it written after a statement of a document; the context's name.</summary>
    public string Tell(IEnumerable<ITypeSymbol> types, INamedTypeSymbol? context, DocumentId? document,
        (SyntaxNode After, Func<SyntaxNode, SyntaxGenerator, ExpressionSyntax, SyntaxNode[]> Written)? naming)
    {
        Plan plan = context is null ? Planned(JsonDefaults.General) : own.First(p => SymbolEqualityComparer.Default.Equals(p.Own, context));
        foreach (ITypeSymbol type in types)
        {
            plan.PropertyOf(type);
        }
        if (naming is var (after, written) && document is not null)
        {
            spaces.Add(SpaceOf(after));
            inserted.Add((document, after, write => written(after, write, Named(plan, after, write))));
        }
        return plan.Name;
    }

    private void Edit(DocumentId document, SyntaxNode node, Func<SyntaxNode, SyntaxGenerator, SyntaxNode> change)
    {
        if (!edits.TryGetValue(document, out Dictionary<SyntaxNode, Func<SyntaxNode, SyntaxGenerator, SyntaxNode>>? changes))
        {
            edits.Add(document, changes = []);
        }
        changes[node] = change;
    }

    private Plan Planned(JsonCall call) => call.Resolves is { } resolves && own.FirstOrDefault(p => SymbolEqualityComparer.Default.Equals(p.Own, resolves)) is { } named ? named
        : Planned(call.Defaults == JsonDefaults.Web ? JsonDefaults.Web : JsonDefaults.General);

    private Plan Planned(JsonDefaults defaults)
    {
        if (own.Concat(made).FirstOrDefault(p => p.Defaults == defaults) is { } plan)
        {
            return plan;
        }
        string name = defaults == JsonDefaults.Web ? "AppWebJsonContext" : "AppJsonContext", free = name;
        for (int i = 2; compilation.GetSymbolsWithName(free, SymbolFilter.Type).Any(); i++)
        {
            free = string.Create(CultureInfo.InvariantCulture, $"{name}{i}");
        }
        plan = new Plan(free, null, defaults);
        made.Add(plan);
        return plan;
    }

    /// <summary>The solution with every change made.</summary>
    public async Task<Solution> MadeAsync(CancellationToken cancel)
    {
        foreach (Plan plan in own.Where(p => p.Added.Count > 0))
        {
            ClassDeclarationSyntax declaration = DeclarationOf(plan.Own!, project, cancel)!;
            Edit(project.Solution.GetDocumentId(declaration.SyntaxTree)!, declaration, (now, write) => Told((ClassDeclarationSyntax)now, write, plan));
        }
        Solution solution = project.Solution;
        // A program of one file, with no project to take in another, has its context in that file.
        DocumentId? alone = made.Count > 0 && !string.Equals(Path.GetExtension(project.FilePath), ".csproj", StringComparison.OrdinalIgnoreCase) ? edits.Keys.Concat(inserted.Select(i => i.Document)).First() : null;
        foreach (DocumentId id in edits.Keys.Concat(inserted.Select(i => i.Document)).Distinct().ToList())
        {
            Document document = solution.GetDocument(id)!;
            SyntaxNode root = (await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!;
            SyntaxEditor editor = new(root, solution.Services);
            foreach ((SyntaxNode node, Func<SyntaxNode, SyntaxGenerator, SyntaxNode> change) in (edits.GetValueOrDefault(id) ?? []).OrderBy(c => c.Key.Span.Length))
            {
                editor.ReplaceNode(node, change);
            }
            foreach ((_, SyntaxNode after, Func<SyntaxGenerator, SyntaxNode[]> written) in inserted.Where(i => i.Document == id))
            {
                editor.InsertAfter(after, written(editor.Generator));
            }
            SyntaxNode changed = editor.GetChangedRoot();
            if (id == alone && changed is CompilationUnitSyntax unit)
            {
                changed = unit.AddMembers([.. made.Select(p => Declared(editor.Generator, p).WithLeadingTrivia(SyntaxFactory.ElasticCarriageReturnLineFeed, SyntaxFactory.ElasticCarriageReturnLineFeed))]);
            }
            solution = solution.WithDocumentSyntaxRoot(id, changed);
        }
        return alone is null ? made.Aggregate(solution, Added) : solution;
    }

    /// <summary>A context made in a file of its own beside the project's.</summary>
    private Solution Added(Solution solution, Plan plan)
    {
        SyntaxGenerator write = SyntaxGenerator.GetGenerator(project);
        MemberDeclarationSyntax declared = Declared(write, plan);
        string space = Shared();
        if (space.Length > 0)
        {
            NameSyntax name = SyntaxFactory.ParseName(space);
            declared = compilation is CSharpCompilation { LanguageVersion: >= LanguageVersion.CSharp10 } ? SyntaxFactory.FileScopedNamespaceDeclaration(name).AddMembers(declared)
                : SyntaxFactory.NamespaceDeclaration(name).AddMembers(declared);
        }
        SyntaxNode root = SyntaxFactory.CompilationUnit().AddMembers(declared).NormalizeWhitespace().WithTrailingTrivia(SyntaxFactory.ElasticLineFeed).WithAdditionalAnnotations(Formatter.Annotation);
        string file = plan.Name + ".cs";
        return solution.AddDocument(DocumentId.CreateNewId(project.Id), file, root, filePath: Path.Combine(Path.GetDirectoryName(project.FilePath) ?? string.Empty, file));
    }

    private MemberDeclarationSyntax Declared(SyntaxGenerator write, Plan plan)
    {
        List<AttributeListSyntax> told = [];
        if (plan.Defaults == JsonDefaults.Web)
        {
            ExpressionSyntax web = SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, Known(write, JsonCall.DefaultsType), SyntaxFactory.IdentifierName("Web"));
            told.Add(SyntaxFactory.AttributeList([SyntaxFactory.Attribute((NameSyntax)Known(write, SettingsType), SyntaxFactory.AttributeArgumentList([SyntaxFactory.AttributeArgument(web)]))]));
        }
        told.AddRange(plan.Added.Select(a => Telling(write, a)));
        return SyntaxFactory.ClassDeclaration(plan.Name).WithAttributeLists([.. told])
            .AddModifiers(SyntaxFactory.Token(SyntaxKind.InternalKeyword), SyntaxFactory.Token(SyntaxKind.PartialKeyword))
            .AddBaseListTypes(SyntaxFactory.SimpleBaseType(Known(write, JsonCall.ContextType))).WithAdditionalAnnotations(Formatter.Annotation);
    }

    /// <summary>A context's declaration told of the types it lacked, each on a line of its own after what it was told of before.</summary>
    private ClassDeclarationSyntax Told(ClassDeclarationSyntax declaration, SyntaxGenerator write, Plan plan)
    {
        string end = declaration.SyntaxTree.GetText().Lines is [var first, ..] && first.EndIncludingLineBreak - first.End == 1 ? "\n" : "\r\n";
        SyntaxTriviaList leading = declaration.AttributeLists is [.., var last] ? last.GetLeadingTrivia() : declaration.GetLeadingTrivia();
        SyntaxTriviaList indent = [.. leading.Reverse().TakeWhile(t => t.IsKind(SyntaxKind.WhitespaceTrivia))];
        List<AttributeListSyntax> added = [.. plan.Added.Select(a => Telling(write, a).WithLeadingTrivia(indent).WithTrailingTrivia(SyntaxFactory.EndOfLine(end)))];
        if (declaration.AttributeLists.Count > 0)
        {
            return declaration.WithAttributeLists(declaration.AttributeLists.AddRange(added));
        }
        added[0] = added[0].WithLeadingTrivia(leading);
        return declaration.WithLeadingTrivia(indent).WithAttributeLists([.. added]);
    }

    private AttributeListSyntax Telling(SyntaxGenerator write, (ITypeSymbol Type, string? Name) added)
    {
        List<AttributeArgumentSyntax> arguments = [SyntaxFactory.AttributeArgument(SyntaxFactory.TypeOfExpression(JsonCall.Named(write, added.Type)))];
        if (added.Name is { } name)
        {
            arguments.Add(SyntaxFactory.AttributeArgument(SyntaxFactory.LiteralExpression(SyntaxKind.StringLiteralExpression, SyntaxFactory.Literal(name)))
                .WithNameEquals(SyntaxFactory.NameEquals(PropertyName)).NormalizeWhitespace());
        }
        return SyntaxFactory.AttributeList([SyntaxFactory.Attribute((NameSyntax)Known(write, SerializableType),
            SyntaxFactory.AttributeArgumentList(SyntaxFactory.SeparatedList(arguments, Enumerable.Repeat(SyntaxFactory.Token(SyntaxKind.CommaToken).WithTrailingTrivia(SyntaxFactory.Space), arguments.Count - 1))))]);
    }

    private TypeSyntax Known(SyntaxGenerator write, string type) => JsonCall.Named(write, compilation.GetTypeByMetadataName(type)!);

    /// <summary>A context as a place of the code names it.</summary>
    private ExpressionSyntax Named(Plan plan, SyntaxNode place, SyntaxGenerator write)
    {
        if (plan.Own is { } context)
        {
            return JsonCall.Named(write, context);
        }
        (string space, string at) = (Shared(), SpaceOf(place));
        return space.Length == 0 || at == space || at.StartsWith(space + ".", StringComparison.Ordinal) ? SyntaxFactory.IdentifierName(plan.Name)
            : SyntaxFactory.ParseName($"global::{space}.{plan.Name}").WithAdditionalAnnotations(Simplifier.Annotation);
    }

    /// <summary>The namespace every call is in or under.</summary>
    private string Shared()
    {
        string[] shared = spaces[0].Split('.');
        foreach (string[] other in spaces.Select(s => s.Split('.')))
        {
            shared = [.. shared.Zip(other).TakeWhile(p => p.First == p.Second).Select(p => p.First)];
        }
        return string.Join('.', shared);
    }

    private static string SpaceOf(SyntaxNode node) =>
        string.Join('.', node.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(n => n.Name.ToString().Replace(" ", string.Empty, StringComparison.Ordinal)));

    /// <summary>Where a context of the project's code is told of its types; null for one it only refers to, or its generator can't add to.</summary>
    private static ClassDeclarationSyntax? DeclarationOf(INamedTypeSymbol context, Project project, CancellationToken cancel) =>
        context.DeclaringSyntaxReferences.Where(r => project.Solution.GetDocument(r.SyntaxTree) is { } holder && holder.Project.Id == project.Id && holder is not SourceGeneratedDocument)
            .Select(r => r.GetSyntax(cancel)).OfType<ClassDeclarationSyntax>().Where(c => c.Modifiers.Any(SyntaxKind.PartialKeyword)).MaxBy(c => c.AttributeLists.Count);

    /// <summary>The name the generator gives what it makes for a type, as its documentation tells: a list of orders is ListOrder.</summary>
    private static string Generated(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol array)
        {
            return Generated(array.ElementType) + (array.Rank == 1 ? "Array" : string.Create(CultureInfo.InvariantCulture, $"Array{array.Rank}D"));
        }
        StringBuilder name = new(type.Name);
        List<ITypeSymbol> arguments = [];
        for (INamedTypeSymbol? at = type as INamedTypeSymbol; at is not null; at = at.ContainingType)
        {
            arguments.InsertRange(0, at.TypeArguments);
        }
        foreach (ITypeSymbol argument in arguments)
        {
            name.Append(Generated(argument));
        }
        return name.ToString();
    }
}
