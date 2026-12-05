using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;
using static Passenger.Roslyn.Extension.SyntaxReads;

namespace Passenger.Roslyn.Extension;

/// <summary>The step definitions, hooks and step argument transformations of the Reqnroll and SpecFlow projects
/// (<see cref="StepBindingReading"/>).</summary>
public sealed class StepBindings : IExtensionWorkspaceMessageHandler<StepsRequest, StepsFound>
{
    public Task<StepsFound> ExecuteAsync(StepsRequest message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken) =>
        StepBindingReading.ReadAsync(context.Solution, message, cancellationToken);
}

/// <summary>Reads a Reqnroll (or SpecFlow) project's bindings from its compilation as the server holds it, with no build, as
/// Reqnroll's runtime discovers them: every method of a class marked <c>[Binding]</c> (its base classes' too) in the
/// project's code and the binding assemblies its configuration names (a referenced project's or a package's), whose attributes derive
/// from the step definition, hook or transformation attributes; a <c>[Scope]</c> of the class and of the method each an
/// alternative. A project is Reqnroll's or SpecFlow's where its compilation knows that one's <c>BindingAttribute</c>.</summary>
internal static class StepBindingReading
{
    private static readonly string[] Namespaces = ["Reqnroll", "TechTalk.SpecFlow"];

    public static async Task<StepsFound> ReadAsync(Solution solution, StepsRequest asked, CancellationToken cancel)
    {
        List<ProjectStepsFound> found = [];
        HashSet<string> seen = new(PathNames.Comparer);
        DocumentId[] holding = asked.File is { } written ? [.. DocumentIdsOf(solution, written)] : [];
        foreach (Project project in solution.Projects)
        {
            cancel.ThrowIfCancellationRequested();
            // Read once per project file (several targets), never compiled for one reaching no Reqnroll or SpecFlow.
            if (project.Language != LanguageNames.CSharp || project.FilePath is not { } file
                || (asked.Projects.Count > 0 && !asked.Projects.Any(path => SamePath(path, file))) || (asked.File is not null && !holding.Any(id => id.ProjectId == project.Id))
                || !seen.Add(PathNames.Canonical(file))
                || (!project.MetadataReferences.Any(r => Path.GetFileName(r.Display) is "Reqnroll.dll" or "TechTalk.SpecFlow.dll") && !project.ProjectReferences.Any())
                || await project.GetCompilationAsync(cancel).ConfigureAwait(false) is not { } compilation)
            {
                continue;
            }
            string? ns = Namespaces.FirstOrDefault(n => compilation.GetTypeByMetadataName(n + ".BindingAttribute") is not null);
            // A project not restored or still loading binds no attribute: its bindings are unknown, never none.
            if (ns is null || compilation.GetSpecialType(SpecialType.System_Object).TypeKind == TypeKind.Error)
            {
                continue;
            }
            IReadOnlyList<string> named = asked.BindingAssemblies?.FirstOrDefault(p => SamePath(p.Key, file)).Value ?? [];
            ProjectReading reading = new(compilation, ns, cancel) { File = asked.File };
            if (asked.File is null)
            {
                await reading.ReadAsync(AssembliesOf(solution, compilation, named)).ConfigureAwait(false);
            }
            else
            {
                await reading.ReadFileAsync([.. holding.Where(id => id.ProjectId == project.Id).Select(project.GetDocument).OfType<Document>()], file).ConfigureAwait(false);
            }
            found.Add(new ProjectStepsFound(PathNames.Canonical(file), ns != "Reqnroll", reading.Steps, reading.Hooks, reading.Transformations));
        }
        return new StepsFound(found);
    }

    /// <summary>The assemblies a project's bindings may be in, as Reqnroll's runtime finds them: its own, and each its
    /// configuration names, a referenced project's or a package's; with the project file each is the code of, where it is a
    /// project's.</summary>
    private static IEnumerable<(IAssemblySymbol Assembly, string? Project)> AssembliesOf(Solution solution, Compilation compilation, IReadOnlyList<string> named)
    {
        Project? owner = solution.Projects.FirstOrDefault(p => p.AssemblyName == compilation.AssemblyName);
        yield return (compilation.Assembly, owner?.FilePath);
        foreach (MetadataReference reference in compilation.References)
        {
            if (compilation.GetAssemblyOrModuleSymbol(reference) is not IAssemblySymbol assembly)
            {
                continue;
            }
            if (!named.Contains(assembly.Name, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }
            yield return (assembly, reference is CompilationReference referenced
                ? solution.Projects.FirstOrDefault(p => p.AssemblyName == referenced.Compilation.AssemblyName)?.FilePath : null);
        }
    }

    private sealed class ProjectReading(Compilation compilation, string ns, CancellationToken cancel)
    {
        private readonly INamedTypeSymbol? binding = compilation.GetTypeByMetadataName(ns + ".BindingAttribute");
        private readonly INamedTypeSymbol? stepBase = compilation.GetTypeByMetadataName(ns + ".StepDefinitionBaseAttribute");
        private readonly INamedTypeSymbol? transformation = compilation.GetTypeByMetadataName(ns + ".StepArgumentTransformationAttribute");
        private readonly INamedTypeSymbol? scope = compilation.GetTypeByMetadataName(ns + ".ScopeAttribute");

        /// <summary>The file whose bindings alone are read; null for every one's.</summary>
        public string? File { get; init; }

        public List<ProjectStep> Steps { get; } = [];

        public List<StepHookFound> Hooks { get; } = [];

        public List<StepTransformationFound> Transformations { get; } = [];

        public async Task ReadAsync(IEnumerable<(IAssemblySymbol Assembly, string? Project)> assemblies)
        {
            foreach ((IAssemblySymbol assembly, string? project) in assemblies)
            {
                foreach (INamedTypeSymbol type in TypesOf(assembly.GlobalNamespace))
                {
                    cancel.ThrowIfCancellationRequested();
                    if (type.TypeKind == TypeKind.Class && IsBinding(type))
                    {
                        await ReadTypeAsync(type, project).ConfigureAwait(false);
                    }
                }
            }
        }

        /// <summary>The bindings a file's documents write, from the classes they declare alone (nested ones too), never a walk of
        /// the assembly: a method a class here inherits from another file's is passed over (<see cref="File"/>), and so is one
        /// written here in a class no binding is, which only a class elsewhere deriving from it makes one.</summary>
        public async Task ReadFileAsync(IReadOnlyList<Document> documents, string project)
        {
            HashSet<INamedTypeSymbol> read = new(SymbolEqualityComparer.Default);
            foreach (Document document in documents)
            {
                if (await document.GetSyntaxTreeAsync(cancel).ConfigureAwait(false) is not { } tree || !compilation.ContainsSyntaxTree(tree))
                {
                    continue;
                }
                SemanticModel model = compilation.GetSemanticModel(tree);
                SyntaxNode root = await tree.GetRootAsync(cancel).ConfigureAwait(false);
                foreach (TypeDeclarationSyntax declared in root.DescendantNodes(n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax or TypeDeclarationSyntax)
                    .OfType<TypeDeclarationSyntax>())
                {
                    cancel.ThrowIfCancellationRequested();
                    if (model.GetDeclaredSymbol(declared, cancel) is { TypeKind: TypeKind.Class } type && read.Add(type) && IsBinding(type))
                    {
                        await ReadTypeAsync(type, project).ConfigureAwait(false);
                    }
                }
            }
        }

        private static IEnumerable<INamedTypeSymbol> TypesOf(INamespaceSymbol space)
        {
            foreach (INamespaceOrTypeSymbol member in space.GetMembers())
            {
                if (member is INamespaceSymbol inner)
                {
                    foreach (INamedTypeSymbol type in TypesOf(inner))
                    {
                        yield return type;
                    }
                }
                else if (member is INamedTypeSymbol type)
                {
                    yield return type;
                    foreach (INamedTypeSymbol nested in type.GetTypeMembers().SelectMany(Nested))
                    {
                        yield return nested;
                    }
                }
            }

            static IEnumerable<INamedTypeSymbol> Nested(INamedTypeSymbol type) => [type, .. type.GetTypeMembers().SelectMany(Nested)];
        }

        private bool IsBinding(INamedTypeSymbol type)
        {
            for (INamedTypeSymbol? at = type; at is not null; at = at.BaseType)
            {
                if (at.GetAttributes().Any(a => Derives(a.AttributeClass, binding)))
                {
                    return true;
                }
            }
            return false;
        }

        private async Task ReadTypeAsync(INamedTypeSymbol type, string? project)
        {
            List<StepScopeFound> typeScopes = ScopesOf(type.GetAttributes());
            for (INamedTypeSymbol? at = type; at is not null && at.SpecialType != SpecialType.System_Object; at = at.BaseType)
            {
                foreach (IMethodSymbol method in at.GetMembers().OfType<IMethodSymbol>().Where(m => m.MethodKind == MethodKind.Ordinary))
                {
                    if (!ReferenceEquals(at, type) && method.DeclaredAccessibility != Accessibility.Public)
                    {
                        continue;
                    }
                    await ReadMethodAsync(type, method, typeScopes, project).ConfigureAwait(false);
                }
            }
        }

        private async Task ReadMethodAsync(INamedTypeSymbol type, IMethodSymbol method, List<StepScopeFound> typeScopes, string? project)
        {
            IReadOnlyList<AttributeData> attributes = method.GetAttributes();
            if (attributes.Count == 0 || (File is not null && !method.DeclaringSyntaxReferences.Any(r => SamePath(r.SyntaxTree.FilePath, File))))
            {
                return;
            }
            List<StepScopeFound> scopes = [.. typeScopes, .. ScopesOf(attributes)];
            StepPlace? methodAt = await PlaceOfAsync(method.Locations.FirstOrDefault(l => l.IsInSource)).ConfigureAwait(false);
            string typeName = FullName(type);
            foreach (AttributeData attribute in attributes)
            {
                if (attribute.AttributeClass is not { } kind)
                {
                    continue;
                }
                if (Derives(kind, stepBase))
                {
                    string? expression = attribute.ConstructorArguments.FirstOrDefault().Value as string ?? Named(attribute, "Expression") as string;
                    string? expressionType = Named(attribute, "ExpressionType") switch
                    {
                        1 => "CucumberExpression",
                        2 => "RegularExpression",
                        _ => null,
                    };
                    StepPlace? expressionAt = await LiteralPlaceAsync(attribute).ConfigureAwait(false);
                    Steps.Add(new ProjectStep(new StepDefinitionFound(StepKindOf(kind), expression, expressionType, method.Name, typeName,
                        [.. method.Parameters.Select(ParameterOf)], scopes, ErrorOf(method, type), methodAt, expressionAt, SummaryOf(method, cancel),
                        await TablesReadAsync(method).ConfigureAwait(false)), project));
                }
                else if (Derives(kind, transformation))
                {
                    string? regex = attribute.ConstructorArguments.FirstOrDefault().Value as string ?? Named(attribute, "Regex") as string;
                    Transformations.Add(new StepTransformationFound(regex, Named(attribute, "Name") as string, ReturnedName(method.ReturnType), methodAt,
                        [.. method.Parameters.Select(p => FullName(p.Type))], await TablesReadAsync(method).ConfigureAwait(false), $"{type.Name}.{method.Name}"));
                }
                else if (HookKind(kind) is { } hook)
                {
                    IEnumerable<StepScopeFound> tags = attribute.ConstructorArguments.Where(a => a.Kind == TypedConstantKind.Array)
                        .SelectMany(a => a.Values).Select(v => v.Value).OfType<string>().Select(t => new StepScopeFound(t, null, null));
                    int order = Named(attribute, "Order") is int named ? named : 10000;
                    Hooks.Add(new StepHookFound(hook, method.Name, typeName, [.. scopes, .. tags], order, methodAt));
                }
            }
        }

        /// <summary>Why Reqnroll would refuse a step definition: one it cannot call or call as a step.</summary>
        private static string? ErrorOf(IMethodSymbol method, INamedTypeSymbol type)
        {
            if (method.DeclaredAccessibility != Accessibility.Public)
            {
                return "A step definition must be public.";
            }
            if (method.IsAsync && method.ReturnsVoid)
            {
                return "A step definition must not be async void: return a Task.";
            }
            if (method.Parameters.Any(p => p.RefKind is RefKind.Out or RefKind.Ref))
            {
                return "A step definition's parameters cannot be out or ref.";
            }
            return type.IsAbstract && !method.IsStatic ? "A step definition of an abstract class must be static." : null;
        }

        private string StepKindOf(INamedTypeSymbol kind)
        {
            for (INamedTypeSymbol? at = kind; at is not null; at = at.BaseType)
            {
                if (at.ContainingNamespace?.ToDisplayString() == ns && at.Name is "GivenAttribute" or "WhenAttribute" or "ThenAttribute")
                {
                    return at.Name[..^"Attribute".Length];
                }
            }
            return "StepDefinition";
        }

        private string? HookKind(INamedTypeSymbol kind)
        {
            for (INamedTypeSymbol? at = kind; at is not null; at = at.BaseType)
            {
                if (at.ContainingNamespace?.ToDisplayString() == ns && at.Name.EndsWith("Attribute", StringComparison.Ordinal)
                    && (at.Name.StartsWith("Before", StringComparison.Ordinal) || at.Name.StartsWith("After", StringComparison.Ordinal)))
                {
                    string name = at.Name[..^"Attribute".Length];
                    return name switch
                    {
                        "Before" => "BeforeScenario",
                        "After" => "AfterScenario",
                        _ => name,
                    };
                }
            }
            return null;
        }

        private List<StepScopeFound> ScopesOf(IEnumerable<AttributeData> attributes) =>
            [.. attributes.Where(a => Derives(a.AttributeClass, scope))
                .Select(a => new StepScopeFound(Named(a, "Tag") as string, Named(a, "Feature") as string, Named(a, "Scenario") as string))];

        private static object? Named(AttributeData attribute, string name) =>
            attribute.NamedArguments.FirstOrDefault(a => a.Key == name) is { Key: not null } named ? named.Value.Value : null;

        private static bool Derives(INamedTypeSymbol? type, INamedTypeSymbol? of)
        {
            for (INamedTypeSymbol? at = type; at is not null && of is not null; at = at.BaseType)
            {
                if (SymbolEqualityComparer.Default.Equals(at.OriginalDefinition, of))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>A method's documentation comment's summary as words, its tags' text kept and its whitespace joined; null for none.</summary>
        private static string? SummaryOf(IMethodSymbol method, CancellationToken cancel)
        {
            if ((method.GetDocumentationCommentXml(cancellationToken: cancel) is { Length: > 0 } documented ? documented : WrittenComment(method, cancel)) is not { Length: > 0 } xml)
            {
                return null;
            }
            try
            {
                System.Xml.Linq.XElement read = System.Xml.Linq.XElement.Parse(xml);
                if (read.Element("summary") is not { } summary)
                {
                    return null;
                }
                System.Text.StringBuilder said = new();
                foreach (System.Xml.Linq.XNode node in summary.DescendantNodes())
                {
                    // A <see cref="T:Shop.Basket"/> reads as the name it points at ("Basket"), in its place among the words.
                    said.Append(node switch
                    {
                        System.Xml.Linq.XText text => text.Value,
                        System.Xml.Linq.XElement { IsEmpty: true } empty => Named((string?)empty.Attribute("cref") ?? (string?)empty.Attribute("name") ?? (string?)empty.Attribute("langword")),
                        _ => string.Empty,
                    });
                }
                string words = string.Join(' ', said.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                return words.Length > 0 ? words : null;
            }
            catch (System.Xml.XmlException)
            {
                return null;
            }
        }

        /// <summary>A reference's name as C#'s hover shows it: its last part, past its kind and namespace and before its parameters.</summary>
        private static string Named(string? reference)
        {
            if (reference is null)
            {
                return string.Empty;
            }
            string name = reference.Length > 2 && reference[1] == ':' ? reference[2..] : reference;
            name = name.Split('(')[0];
            return name[(name.LastIndexOf('.') + 1)..];
        }

        /// <summary>A method's <c>///</c> lines as written, where its project parses no documentation (no documentation file
        /// asked for), as one element; null for none.</summary>
        private static string? WrittenComment(IMethodSymbol method, CancellationToken cancel)
        {
            if (method.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancel) is not { } declared)
            {
                return null;
            }
            string[] lines = [.. declared.GetLeadingTrivia().Select(t => t.ToFullString())
                .SelectMany(t => t.Split('\n')).Select(l => l.Trim()).Where(l => l.StartsWith("///", StringComparison.Ordinal)).Select(l => l[3..])];
            return lines.Length == 0 ? null : $"<member>{string.Join('\n', lines)}</member>";
        }

        private static StepParameterFound ParameterOf(IParameterSymbol parameter)
        {
            ITypeSymbol? under = UnderNullable(parameter.Type);
            ITypeSymbol type = under ?? parameter.Type;
            IReadOnlyList<string>? members = type.TypeKind == TypeKind.Enum
                ? [.. type.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue).Select(f => f.Name)]
                : null;
            string? underlying = type is INamedTypeSymbol { EnumUnderlyingType: { } integer } ? FullName(integer) : null;
            return new StepParameterFound(parameter.Name, FullName(type), members, under is not null, underlying, Unconverted(type));
        }

        /// <summary>A nullable value type's underlying type; null for any other type.</summary>
        private static ITypeSymbol? UnderNullable(ITypeSymbol type) =>
            type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable ? nullable.TypeArguments[0] : null;

        /// <summary>Whether Reqnroll's converter makes no value of a type from text, as no type converter it reads takes text and
        /// <c>Convert.ChangeType</c> refuses it: a class or struct the solution's code declares (no generic one) with no
        /// <c>[TypeConverter]</c> on it or a type it derives from.</summary>
        private static bool Unconverted(ITypeSymbol type)
        {
            if (type is not INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct, IsGenericType: false, SpecialType: SpecialType.None } named
                || !named.Locations.Any(l => l.IsInSource))
            {
                return false;
            }
            for (INamedTypeSymbol? at = named; at is not null; at = at.BaseType)
            {
                if (at.GetAttributes().Any(a => a.AttributeClass is { Name: "TypeConverterAttribute" } converter && converter.ContainingNamespace?.ToDisplayString() == "System.ComponentModel"))
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>The name of the type a transformation makes, as Reqnroll reads its return type: a task's result's, a
        /// nullable value type's underlying type's with a <c>?</c>.</summary>
        private static string ReturnedName(ITypeSymbol returned)
        {
            if (returned is INamedTypeSymbol { IsGenericType: true, TypeArguments: [{ } result] } awaited
                && awaited.OriginalDefinition.ToDisplayString() is "System.Threading.Tasks.Task<TResult>" or "System.Threading.Tasks.ValueTask<TResult>")
            {
                returned = result;
            }
            return UnderNullable(returned) is { } under ? FullName(under) + "?" : FullName(returned);
        }

        /// <summary>The tables a binding's code reads through Reqnroll's table helpers: each call of <c>CreateSet&lt;T&gt;</c> or
        /// <c>CreateInstance&lt;T&gt;</c> on one of its parameters, with the members of T a column may set (its public properties
        /// and fields, a base type's too).</summary>
        private async Task<IReadOnlyList<StepTableReadFound>?> TablesReadAsync(IMethodSymbol method)
        {
            if (!method.Parameters.Any(p => IsTable(p.Type)))
            {
                return null;
            }
            List<StepTableReadFound> found = [];
            foreach (SyntaxReference reference in method.DeclaringSyntaxReferences)
            {
                SyntaxNode declared = await reference.GetSyntaxAsync(cancel).ConfigureAwait(false);
                if (ModelOf(declared.SyntaxTree) is not { } model)
                {
                    continue;
                }
                foreach (InvocationExpressionSyntax call in declared.DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    if (model.GetSymbolInfo(call, cancel).Symbol is not IMethodSymbol { Name: "CreateSet" or "CreateInstance", TypeArguments: [INamedTypeSymbol made] } helper
                        || (helper.ReducedFrom ?? helper).ContainingType is not { Name: "TableHelperExtensionMethods" } helpers
                        || helpers.ContainingNamespace?.ToDisplayString() is not ("Reqnroll" or "TechTalk.SpecFlow.Assist" or "TechTalk.SpecFlow"))
                    {
                        continue;
                    }
                    ExpressionSyntax? table = helper.ReducedFrom is not null
                        ? (call.Expression as MemberAccessExpressionSyntax)?.Expression
                        : call.ArgumentList.Arguments.FirstOrDefault()?.Expression;
                    if (table is null || model.GetSymbolInfo(table, cancel).Symbol is not IParameterSymbol read
                        || !SymbolEqualityComparer.Default.Equals(read.ContainingSymbol, method))
                    {
                        continue;
                    }
                    found.Add(new StepTableReadFound(read.Ordinal, helper.Name, FullName(made), MembersOf(made)));
                }
            }
            return found.Count > 0 ? found : null;
        }

        /// <summary>The members a table helper may set on a type: its public properties (no indexer) and fields, those of the
        /// types it derives from too, each with its <c>[TableAliases]</c>.</summary>
        private static List<StepMemberFound> MembersOf(INamedTypeSymbol type)
        {
            List<StepMemberFound> members = [];
            for (INamedTypeSymbol? at = type; at is not null && at.SpecialType != SpecialType.System_Object; at = at.BaseType)
            {
                foreach (ISymbol member in at.GetMembers().Where(m => m.DeclaredAccessibility == Accessibility.Public && (ReferenceEquals(at, type) || !m.IsStatic)))
                {
                    if (member is IPropertySymbol { IsIndexer: false } or IFieldSymbol { IsImplicitlyDeclared: false } && !members.Any(m => m.Name == member.Name))
                    {
                        members.Add(new StepMemberFound(member.Name, member is IPropertySymbol, AliasesOf(member)));
                    }
                }
            }
            return members;
        }

        private static List<string> AliasesOf(ISymbol member) =>
            [.. member.GetAttributes().Where(a => a.AttributeClass?.Name == "TableAliasesAttribute")
                .SelectMany(a => a.ConstructorArguments).SelectMany(a => a.Kind == TypedConstantKind.Array ? a.Values : [a]).Select(v => v.Value).OfType<string>()];

        private bool IsTable(ITypeSymbol type) => Derives(type as INamedTypeSymbol, compilation.GetTypeByMetadataName(ns + ".Table"));

        /// <summary>The semantic model of a tree of the project's code or a project's it references; null for none.</summary>
        private SemanticModel? ModelOf(SyntaxTree tree)
        {
            if (compilation.ContainsSyntaxTree(tree))
            {
                return compilation.GetSemanticModel(tree);
            }
            return compilation.References.OfType<CompilationReference>().Select(r => r.Compilation).FirstOrDefault(c => c.ContainsSyntaxTree(tree))?.GetSemanticModel(tree);
        }

        /// <summary>A type's full metadata name, a nested type's after a <c>+</c> ("Shop.Basket+Color").</summary>
        private static string FullName(ITypeSymbol type)
        {
            if (type is IArrayTypeSymbol array)
            {
                return FullName(array.ElementType) + "[]";
            }
            string name = type.MetadataName;
            for (INamedTypeSymbol? outer = type.ContainingType; outer is not null; outer = outer.ContainingType)
            {
                name = outer.MetadataName + "+" + name;
            }
            return type.ContainingNamespace is { IsGlobalNamespace: false } space ? space.ToDisplayString() + "." + name : name;
        }

        private async Task<StepPlace?> PlaceOfAsync(Location? location)
        {
            if (location?.SourceTree is not { } tree || tree.FilePath is not { Length: > 0 } path)
            {
                return null;
            }
            SourceText text = await tree.GetTextAsync(cancel).ConfigureAwait(false);
            return new StepPlace(PathNames.Canonical(path), PlaceAt(text, location.SourceSpan.Start), location.SourceSpan.Length);
        }

        /// <summary>Where an attribute's expression is written: its first argument's string literal.</summary>
        private async Task<StepPlace?> LiteralPlaceAsync(AttributeData attribute)
        {
            if (attribute.ApplicationSyntaxReference is not { } reference
                || await reference.GetSyntaxAsync(cancel).ConfigureAwait(false) is not AttributeSyntax syntax
                || syntax.ArgumentList?.Arguments.FirstOrDefault(a => a.NameEquals is null || a.NameEquals.Name.Identifier.ValueText == "Expression")?.Expression is not LiteralExpressionSyntax literal)
            {
                return null;
            }
            return await PlaceOfAsync(literal.GetLocation()).ConfigureAwait(false);
        }
    }
}
