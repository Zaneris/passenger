using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Editing;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.Simplification;
using Microsoft.CodeAnalysis.Text;
using static Passenger.Roslyn.Extension.SyntaxReads;

namespace Passenger.Roslyn.Extension;

/// <summary>Move to Another File and Move to Namespace for a type declared in a namespace or at a file's top: the
/// type taken into a new file beside its own with the usings it needs, or into another namespace, every part of a partial
/// one with it, every file that uses it given a using of that namespace (or its qualified name changed) and the type a
/// using of the one it left where it still uses that one's types.</summary>
internal static class TypeMoves
{
    public static async Task<TypeSource> DescribeAsync(Document document, Place at, CancellationToken cancel)
    {
        (INamedTypeSymbol? type, BaseTypeDeclarationSyntax? declaration, Wording? problem) = await FindAsync(document, at, cancel).ConfigureAwait(false);
        if (type is null || declaration is null)
        {
            return new TypeSource(problem, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, 0);
        }
        return new TypeSource(null, type.Name, Kind(type), Interfaces.Namespace(type), Path.GetFileName(document.FilePath ?? string.Empty), type.Name + ".cs",
            TopLevelTypes(declaration.SyntaxTree.GetRoot(cancel)).Count());
    }

    public static async Task<Refactored> ToFileAsync(Document document, TypeToFile move, CancellationToken cancel)
    {
        (INamedTypeSymbol? type, BaseTypeDeclarationSyntax? declaration, Wording? problem) = await FindAsync(document, move.At, cancel).ConfigureAwait(false);
        if (type is null || declaration is null)
        {
            return Changes.Refused(problem!);
        }
        CompilationUnitSyntax root = (CompilationUnitSyntax)(await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!;
        if (TopLevelTypes(root).Count() < 2)
        {
            return Changes.Refused(Wordings.OnlyTypeInFile(type.Name, Path.GetFileName(document.FilePath) ?? string.Empty));
        }
        string fileName = move.FileName.Trim();
        if (Interfaces.FileProblem(document, fileName, type.Name) is { } wrongFile)
        {
            return Changes.Refused(wrongFile);
        }
        Solution solution = await MovedToFileAsync(document, root, declaration, fileName, cancel).ConfigureAwait(false);
        return await Changes.BetweenAsync(document.Project.Solution, solution, cancel).ConfigureAwait(false);
    }

    public static async Task<Refactored> ToNamespaceAsync(Document document, TypeToNamespace move, CancellationToken cancel)
    {
        (INamedTypeSymbol? type, BaseTypeDeclarationSyntax? declaration, Wording? problem) = await FindAsync(document, move.At, cancel).ConfigureAwait(false);
        if (type is null || declaration is null)
        {
            return Changes.Refused(problem!);
        }
        string from = Interfaces.Namespace(type);
        if (RefactoringChecks.WhyNotNamespace(move.Namespace, type.Name, from) is { } wrong)
        {
            return Changes.Refused(wrong);
        }
        string target = RefactoringChecks.Namespace(move.Namespace);
        Compilation compilation = (await document.Project.GetCompilationAsync(cancel).ConfigureAwait(false))!;
        if (compilation.GetTypeByMetadataName($"{target}.{type.MetadataName}") is not null)
        {
            return Changes.Refused(Wordings.TypeInNamespace(type.Name, target));
        }
        Solution before = document.Project.Solution;
        // Every part of a partial type moves, each in its own file; a generator's part follows the declaration it is made for.
        List<(Document Document, BaseTypeDeclarationSyntax Declaration)> parts = [(document, declaration)];
        foreach (SyntaxReference reference in type.DeclaringSyntaxReferences)
        {
            if (before.GetDocument(reference.SyntaxTree) is { } holder and not SourceGeneratedDocument
                && await reference.GetSyntaxAsync(cancel).ConfigureAwait(false) is BaseTypeDeclarationSyntax part
                && !(holder.Id == document.Id && part.Span == declaration.Span))
            {
                parts.Add((holder, part));
            }
        }

        // Its uses first, as the solution has them: each named in full in the new namespace, for the simplifier to shorten.
        SyntaxAnnotation moved = new();
        DocumentEditors editors = new(cancel);
        foreach (ReferencedSymbol referenced in await SymbolFinder.FindReferencesAsync(type, before, cancel).ConfigureAwait(false))
        {
            foreach (ReferenceLocation place in referenced.Locations)
            {
                if (place.IsImplicit || !place.Location.IsInSource || place.Document is SourceGeneratedDocument
                    || parts.Any(p => p.Document.Id == place.Document.Id && p.Declaration.Span.Contains(place.Location.SourceSpan)))
                {
                    continue;
                }
                SyntaxNode where = (await place.Document.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!.FindNode(place.Location.SourceSpan, getInnermostNodeForTie: true);
                if (where is not SimpleNameSyntax name || name.Parent is UsingDirectiveSyntax)
                {
                    continue;
                }
                DocumentEditor editor = await editors.OfAsync(place.Document).ConfigureAwait(false);
                if (name.Parent is QualifiedNameSyntax qualified && qualified.Right == name || name.Parent is MemberAccessExpressionSyntax access && access.Name == name)
                {
                    SyntaxNode whole = name.Parent;
                    editor.ReplaceNode(whole, (current, _) => Qualified(target, ((ExpressionSyntax)current).ChildNodes().OfType<SimpleNameSyntax>().Last(), current));
                }
                else if (!InNamespace(name, target))
                {
                    editor.ReplaceNode(name, (current, _) => Qualified(target, (SimpleNameSyntax)current, current));
                }
            }
        }

        // The type's own names of what is in the namespace it leaves, given the same treatment, so its files get a using of it.
        foreach ((Document holder, BaseTypeDeclarationSyntax part) in parts)
        {
            SemanticModel model = (await holder.GetSemanticModelAsync(cancel).ConfigureAwait(false))!;
            DocumentEditor own = await editors.OfAsync(holder).ConfigureAwait(false);
            foreach (SimpleNameSyntax name in part.DescendantNodes().OfType<SimpleNameSyntax>())
            {
                if (name.Parent is QualifiedNameSyntax { Right: var right } && right == name || name.Parent is MemberAccessExpressionSyntax { Name: var member } && member == name
                    || name.Parent is NameColonSyntax or NameEqualsSyntax || name.Parent is MemberBindingExpressionSyntax)
                {
                    continue;
                }
                if (model.GetSymbolInfo(name, cancel).Symbol is INamedTypeSymbol used && !SymbolEqualityComparer.Default.Equals(used.OriginalDefinition, type)
                    && used.ContainingType is null && Interfaces.Namespace(used) is { Length: > 0 } space && Visible(space, from) && !Visible(space, target))
                {
                    own.ReplaceNode(name, (current, _) => Qualified(space, (SimpleNameSyntax)current, current));
                }
            }
            own.ReplaceNode(part, (current, _) => current.WithAdditionalAnnotations(moved));
        }
        Solution renamed = editors.Into(before);
        foreach (DocumentId id in parts.Select(p => p.Document.Id).Distinct())
        {
            if (await RetargetedAsync(renamed, id, moved, type.Name, target, cancel).ConfigureAwait(false) is not { } retargeted)
            {
                return Changes.Refused(Interfaces.FileProblem(renamed.GetDocument(id)!, type.Name + ".cs", type.Name)!);
            }
            renamed = retargeted;
        }

        renamed = await WithoutLostUsingsAsync(renamed, from, cancel).ConfigureAwait(false);
        List<UseLeft> left = [];
        renamed = await WithMadeUsesAsync(before, renamed, type, from, target, left, cancel).ConfigureAwait(false);
        foreach (DocumentId id in renamed.GetChanges(before).GetProjectChanges().SelectMany(p => p.GetChangedDocuments(onlyGetDocumentsWithTextChanges: true).Concat(p.GetAddedDocuments())).ToList())
        {
            Document changed = renamed.GetDocument(id)!;
            changed = await Changes.TidiedAsync(changed, cancel, Microsoft.CodeAnalysis.Formatting.Formatter.Annotation).ConfigureAwait(false);
            renamed = changed.Project.Solution;
        }
        bool gone = true;
        foreach (Project project in renamed.Projects)
        {
            gone = gone && Namespace(await project.GetCompilationAsync(cancel).ConfigureAwait(false), from) is null;
        }
        return (await Changes.BetweenAsync(before, renamed, cancel).ConfigureAwait(false)) with
        {
            Left = left.Count == 0 ? null : left,
            Moved = new MovedType(type.GetDocumentationCommentId()!, type.Name, from, target, gone && from.Length > 0),
        };
    }

    /// <summary>The type's uses in what generators made of a project's files (a Razor component's markup), which the code's
    /// line directives map back there (<see cref="MadeCode"/>): a file naming it alone given a using of the namespace it moves
    /// to beside the using of the one it left that brings it in (in the file, or the _Imports.razor where that one is), else at
    /// its top, and every such using of a namespace now gone made one of the new; a name written with its namespace written
    /// with the new one. A use the file does not hold as the code writes it is left, said in <paramref name="left"/>.</summary>
    private static async Task<Solution> WithMadeUsesAsync(Solution before, Solution after, INamedTypeSymbol type, string from, string target, List<UseLeft> left,
        CancellationToken cancel)
    {
        Dictionary<DocumentId, (AdditionalDocument File, SourceText Text, Dictionary<int, (int Length, string Text)> Edits)> files = [];
        void Write(AdditionalDocument file, SourceText text, int at, int length, string written)
        {
            if (!files.TryGetValue(file.Id, out (AdditionalDocument File, SourceText Text, Dictionary<int, (int Length, string Text)> Edits) edits))
            {
                files[file.Id] = edits = (file, text, []);
            }
            edits.Edits.TryAdd(at, (length, written));
        }
        // Each file naming the type alone, with the code made of it that says what the file's usings are.
        Dictionary<DocumentId, (AdditionalDocument File, SourceText Text, List<SourceGeneratedDocument> Made)> naming = [];
        foreach (ReferencedSymbol referenced in await SymbolFinder.FindReferencesAsync(type, before, cancel).ConfigureAwait(false))
        {
            foreach (ReferenceLocation place in referenced.Locations)
            {
                if (place.IsImplicit || place.Document is not SourceGeneratedDocument made
                    || (await made.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!.FindNode(place.Location.SourceSpan, getInnermostNodeForTie: true) is not SimpleNameSyntax name
                    || name.Parent is UsingDirectiveSyntax
                    || await MadeCode.SourceOfAsync(before, made, name.Span, cancel).ConfigureAwait(false) is not { } source)
                {
                    // Code of the generator's own, written from what the type is wherever it moves.
                    continue;
                }
                ExpressionSyntax? qualifier = name.Parent switch
                {
                    QualifiedNameSyntax qualified when qualified.Right == name => qualified.Left,
                    MemberAccessExpressionSyntax access when access.Name == name => access.Expression,
                    _ => null,
                };
                if (qualifier is null)
                {
                    if (!naming.TryGetValue(source.File.Id, out (AdditionalDocument File, SourceText Text, List<SourceGeneratedDocument> Made) uses))
                    {
                        naming[source.File.Id] = uses = (source.File, source.Text, []);
                    }
                    uses.Made.Add(made);
                    continue;
                }
                string written = qualifier.ToString();
                string? now = written == from ? target : written == "global::" + from ? "global::" + target : null;
                if (now is not null && await MadeCode.SourceOfAsync(before, made, qualifier.Span, cancel).ConfigureAwait(false) is { } named)
                {
                    Write(named.File, named.Text, named.Span.Start, named.Span.Length, now);
                }
                else
                {
                    left.Add(new UseLeft(source.File.FilePath!, PlaceAt(source.Text, source.Span.Start), Wordings.MovedUseLeft(type.Name)));
                }
            }
        }
        foreach ((AdditionalDocument file, SourceText text, List<SourceGeneratedDocument> codes) in naming.Values)
        {
            bool given = false;
            foreach (SourceGeneratedDocument code in codes)
            {
                CompilationUnitSyntax root = (CompilationUnitSyntax)(await code.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!;
                if (root.DescendantNodes().OfType<UsingDirectiveSyntax>().Any(u => Imports(u, target))
                    || root.DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>().Any(n => Visible(target, n.Name.ToString())))
                {
                    given = true;
                    continue;
                }
                // Beside the using that brought the namespace left, wherever it is written.
                foreach (UsingDirectiveSyntax old in root.DescendantNodes().OfType<UsingDirectiveSyntax>().Where(u => Imports(u, from)))
                {
                    if (await MadeCode.SourceOfAsync(before, code, old.Name!.Span, cancel).ConfigureAwait(false) is { } at)
                    {
                        int end = at.Text.Lines.GetLineFromPosition(at.Span.End).End;
                        Write(at.File, at.Text, end, 0, LineBreakOf(at.Text) + "@using " + target);
                        given = true;
                    }
                }
            }
            if (!given)
            {
                (int at, string written) = AtTop(text, "@using " + target);
                Write(file, text, at, 0, written);
            }
        }
        // A namespace gone with the type is no namespace to import: its usings become the new one's.
        foreach (Project project in after.Projects)
        {
            if (Namespace(await project.GetCompilationAsync(cancel).ConfigureAwait(false), from) is not null || before.GetProject(project.Id) is not { } was)
            {
                continue;
            }
            foreach (SourceGeneratedDocument code in await was.GetSourceGeneratedDocumentsAsync(cancel).ConfigureAwait(false))
            {
                foreach (UsingDirectiveSyntax old in (await code.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!.DescendantNodes().OfType<UsingDirectiveSyntax>().Where(u => Imports(u, from)))
                {
                    if (await MadeCode.SourceOfAsync(before, code, old.Name!.Span, cancel).ConfigureAwait(false) is { } at)
                    {
                        // The using beside it, added above, is the same using.
                        int end = at.Text.Lines.GetLineFromPosition(at.Span.End).End;
                        if (files.TryGetValue(at.File.Id, out (AdditionalDocument File, SourceText Text, Dictionary<int, (int Length, string Text)> Edits) written))
                        {
                            written.Edits.Remove(end);
                        }
                        Write(at.File, at.Text, at.Span.Start, at.Span.Length, target);
                    }
                }
            }
        }
        foreach ((DocumentId id, (AdditionalDocument _, SourceText text, Dictionary<int, (int Length, string Text)> edits)) in files)
        {
            after = after.WithAdditionalDocumentText(id, text.WithChanges(edits.OrderBy(e => e.Key).Select(e => new TextChange(new TextSpan(e.Key, e.Value.Length), e.Value.Text))));
        }
        return after;
    }

    /// <summary>Whether a using imports a namespace's types: a plain one of it, written with global:: or not.</summary>
    private static bool Imports(UsingDirectiveSyntax directive, string space) =>
        directive.Alias is null && directive.StaticKeyword.IsKind(SyntaxKind.None) && directive.Name?.ToString() is { } name && (name == space || name == "global::" + space);

    /// <summary>A line given a Razor file after the directives it begins with (its page, usings, injections and the like),
    /// else at its start: where to write it and what.</summary>
    internal static (int At, string Text) AtTop(SourceText text, string line)
    {
        int after = -1;
        foreach (TextLine row in text.Lines)
        {
            string written = row.ToString().Trim();
            if (written.Length == 0)
            {
                continue;
            }
            if (!Directives.Any(d => written.StartsWith("@" + d, StringComparison.Ordinal) && (written.Length == d.Length + 1 || char.IsWhiteSpace(written[d.Length + 1]))))
            {
                break;
            }
            after = row.End;
        }
        return after < 0 ? (0, line + LineBreakOf(text)) : (after, LineBreakOf(text) + line);
    }

    /// <summary>The directives a Razor file begins with, before its markup and code.</summary>
    private static readonly string[] Directives = ["page", "using", "inject", "layout", "inherits", "implements", "namespace", "attribute", "rendermode", "typeparam",
        "preservewhitespace", "model", "addTagHelper", "removeTagHelper", "tagHelperPrefix"];

    internal static string LineBreakOf(SourceText text) => text.Lines.Count > 1 && text.Lines[0].EndIncludingLineBreak - text.Lines[0].End == 2 ? "\r\n" : "\n";

    /// <summary>A namespace of a compilation by its dotted name, null where it has none.</summary>
    internal static INamespaceSymbol? Namespace(Compilation? compilation, string space)
    {
        INamespaceSymbol? found = compilation?.GlobalNamespace;
        foreach (string part in space.Split('.'))
        {
            found = found?.GetNamespaceMembers().FirstOrDefault(n => n.Name == part);
        }
        return found;
    }

    /// <summary>A file holding a part of a type moved (marked <paramref name="moved"/>) put in the namespace: the namespace
    /// around it renamed where it holds that part alone, else the part given a namespace declaration of its own, or, in a
    /// file-scoped namespace holding other types or beside other code at the file's top, taken to a file of its own first;
    /// null where that file cannot be made.</summary>
    private static async Task<Solution?> RetargetedAsync(Solution solution, DocumentId id, SyntaxAnnotation moved, string type, string target, CancellationToken cancel)
    {
        Document file = solution.GetDocument(id)!;
        CompilationUnitSyntax root = (CompilationUnitSyntax)(await file.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!;
        BaseTypeDeclarationSyntax placed = root.GetAnnotatedNodes(moved).OfType<BaseTypeDeclarationSyntax>().First();
        if (placed.Parent is BaseNamespaceDeclarationSyntax { Parent: CompilationUnitSyntax } holder && holder.Members.Count == 1)
        {
            return solution.WithDocumentSyntaxRoot(file.Id, root.ReplaceNode(holder, holder.WithName(SyntaxFactory.ParseName(target).WithTriviaFrom(holder.Name))));
        }
        if (placed.Parent is CompilationUnitSyntax && root.Members.Count == 1)
        {
            return solution.WithDocumentSyntaxRoot(file.Id, Wrapped(root, placed, target));
        }
        if (placed.Parent is NamespaceDeclarationSyntax block && block.Parent is CompilationUnitSyntax)
        {
            NamespaceDeclarationSyntax made = SyntaxFactory.NamespaceDeclaration(SyntaxFactory.ParseName(target))
                .AddMembers(Changes.WithoutLeadingBlankLines(placed))
                .WithLeadingTrivia(SyntaxFactory.EndOfLine("\n"))
                .WithAdditionalAnnotations(Microsoft.CodeAnalysis.Formatting.Formatter.Annotation);
            CompilationUnitSyntax without = root.RemoveNode(placed, SyntaxRemoveOptions.KeepNoTrivia)!;
            NamespaceDeclarationSyntax left = without.Members.OfType<NamespaceDeclarationSyntax>().First(n => n.Name.ToString() == block.Name.ToString());
            return solution.WithDocumentSyntaxRoot(file.Id, without.InsertNodesAfter(left, [made]));
        }
        // A file-scoped namespace stands alone, before all a file holds: the type goes to a file of its own, then to its namespace.
        if (Interfaces.FileProblem(file, type + ".cs", type) is not null)
        {
            return null;
        }
        Solution apart = await MovedToFileAsync(file, root, placed, type + ".cs", cancel).ConfigureAwait(false);
        Document created = apart.GetDocument(apart.GetChanges(solution).GetProjectChanges().SelectMany(p => p.GetAddedDocuments()).First())!;
        CompilationUnitSyntax createdRoot = (CompilationUnitSyntax)(await created.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!;
        BaseTypeDeclarationSyntax there = createdRoot.GetAnnotatedNodes(moved).OfType<BaseTypeDeclarationSyntax>().Single();
        return apart.WithDocumentSyntaxRoot(created.Id, Retargeted(createdRoot, there, target));
    }

    /// <summary>The type at the caret, when it is one Move can take: declared in a namespace or at a file's top.</summary>
    private static async Task<(INamedTypeSymbol? Type, BaseTypeDeclarationSyntax? Declaration, Wording? Problem)> FindAsync(Document document, Place at, CancellationToken cancel)
    {
        int offset = await Changes.OffsetAsync(document, at, cancel).ConfigureAwait(false);
        (_, BaseTypeDeclarationSyntax? declaration) = await Changes.TypeAtAsync(document, offset, cancel).ConfigureAwait(false);
        while (declaration is not null && declaration.Parent is BaseTypeDeclarationSyntax outer)
        {
            declaration = outer;
        }
        if (declaration is null || (await document.GetSemanticModelAsync(cancel).ConfigureAwait(false))!.GetDeclaredSymbol(declaration, cancel) is not INamedTypeSymbol top)
        {
            return (null, null, Wordings.NoTypeToMove);
        }
        return (top, declaration, null);
    }

    private static string Kind(INamedTypeSymbol type) => type.TypeKind switch
    {
        TypeKind.Interface => "interface",
        TypeKind.Struct => type.IsRecord ? "record struct" : "struct",
        TypeKind.Enum => "enum",
        TypeKind.Delegate => "delegate",
        _ => type.IsRecord ? "record" : "class",
    };

    private static IEnumerable<BaseTypeDeclarationSyntax> TopLevelTypes(SyntaxNode root) =>
        root.DescendantNodes(n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax).OfType<BaseTypeDeclarationSyntax>();

    /// <summary>The solution with a type taken out of its file into a new one beside it: the new file the old one less every
    /// other type and assembly attribute, and less the usings it then does not need.</summary>
    private static async Task<Solution> MovedToFileAsync(Document document, CompilationUnitSyntax root, BaseTypeDeclarationSyntax declaration, string fileName, CancellationToken cancel)
    {
        SyntaxAnnotation kept = new();
        CompilationUnitSyntax marked = root.ReplaceNode(declaration, declaration.WithAdditionalAnnotations(kept));
        BaseTypeDeclarationSyntax moving = marked.GetAnnotatedNodes(kept).OfType<BaseTypeDeclarationSyntax>().Single();
        List<SyntaxNode> others = [.. TopLevelTypes(marked).Where(t => t != moving), .. marked.DescendantNodes(n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
            .OfType<DelegateDeclarationSyntax>(), .. marked.AttributeLists, .. marked.Members.OfType<GlobalStatementSyntax>()];
        CompilationUnitSyntax alone = marked.RemoveNodes(others, SyntaxRemoveOptions.KeepNoTrivia)!;
        alone = alone.RemoveNodes(alone.DescendantNodes().OfType<NamespaceDeclarationSyntax>().Where(n => !n.DescendantNodes().OfType<MemberDeclarationSyntax>().Any(m => m.HasAnnotation(kept))),
            SyntaxRemoveOptions.KeepNoTrivia)!;
        // Alone, it is spaced from what holds it as the first member there was.
        BaseTypeDeclarationSyntax lone = alone.GetAnnotatedNodes(kept).OfType<BaseTypeDeclarationSyntax>().Single();
        alone = alone.ReplaceNode(lone, Changes.WithBlankLinesOf(lone, declaration.Parent!.ChildNodes().OfType<MemberDeclarationSyntax>().First()));

        SyntaxNode? next = declaration.Parent!.ChildNodes().OfType<MemberDeclarationSyntax>().SkipWhile(m => m != declaration).Skip(1).FirstOrDefault();
        bool first = declaration.Parent!.ChildNodes().OfType<MemberDeclarationSyntax>().First() == declaration;
        CompilationUnitSyntax left = root.TrackNodes(next is null ? [declaration] : [declaration, next]);
        left = left.RemoveNode(left.GetCurrentNode(declaration)!, SyntaxRemoveOptions.KeepNoTrivia)!;
        if (first && next is not null && left.GetCurrentNode(next) is { } following)
        {
            left = left.ReplaceNode(following, Changes.WithBlankLinesOf(following, declaration));
        }

        string folder = Path.GetDirectoryName(document.FilePath!)!;
        Solution solution = document.Project.Solution.WithDocumentSyntaxRoot(document.Id, left);
        Document created = solution.GetProject(document.Project.Id)!.AddDocument(fileName, alone, document.Folders, Path.Combine(folder, fileName));
        return await WithoutUnusedUsingsAsync(created, cancel).ConfigureAwait(false);
    }

    /// <summary>A new file less the usings its code does not need, as the compiler finds them (CS8019).</summary>
    private static async Task<Solution> WithoutUnusedUsingsAsync(Document document, CancellationToken cancel)
    {
        SemanticModel model = (await document.GetSemanticModelAsync(cancel).ConfigureAwait(false))!;
        SyntaxNode root = (await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!;
        List<UsingDirectiveSyntax> unused = [.. model.GetDiagnostics(cancellationToken: cancel)
            .Where(d => d.Id is "CS8019" or "CS0105")
            .Select(d => root.FindNode(d.Location.SourceSpan))
            .OfType<UsingDirectiveSyntax>()
            .Where(u => u.GlobalKeyword.IsKind(SyntaxKind.None))
            .Distinct()];
        if (unused.Count == 0)
        {
            return document.Project.Solution;
        }
        SyntaxNode less = root.RemoveNodes(unused, SyntaxRemoveOptions.KeepNoTrivia)!;
        if (less is CompilationUnitSyntax unit && unit.Usings.Count == 0 && unit.Members.FirstOrDefault() is { } top)
        {
            less = unit.ReplaceNode(top, Changes.WithoutLeadingBlankLines(top));
        }
        return document.WithSyntaxRoot(less).Project.Solution;
    }

    /// <summary>A file of one type put in a namespace: the namespaces around it given way to one of the new name, or, with
    /// none, one wrapped around it.</summary>
    private static CompilationUnitSyntax Retargeted(CompilationUnitSyntax root, BaseTypeDeclarationSyntax type, string target)
    {
        if (type.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().LastOrDefault() is not { } outermost)
        {
            return Wrapped(root, type, target);
        }
        if (outermost is FileScopedNamespaceDeclarationSyntax)
        {
            return root.ReplaceNode(outermost, outermost.WithName(SyntaxFactory.ParseName(target).WithTriviaFrom(outermost.Name)));
        }
        NamespaceDeclarationSyntax made = SyntaxFactory.NamespaceDeclaration(SyntaxFactory.ParseName(target))
            .AddMembers(type)
            .WithTriviaFrom(outermost)
            .WithAdditionalAnnotations(Microsoft.CodeAnalysis.Formatting.Formatter.Annotation);
        return root.ReplaceNode(outermost, made);
    }

    /// <summary>A file whose one type is at its top put in a namespace: a file-scoped one where the language has them.</summary>
    private static CompilationUnitSyntax Wrapped(CompilationUnitSyntax root, BaseTypeDeclarationSyntax type, string target)
    {
        CompilationUnitSyntax without = root.RemoveNode(type, SyntaxRemoveOptions.KeepNoTrivia)!;
        bool fileScoped = ((CSharpParseOptions)root.SyntaxTree.Options).LanguageVersion >= LanguageVersion.CSharp10;
        MemberDeclarationSyntax holder = fileScoped
            ? SyntaxFactory.FileScopedNamespaceDeclaration(SyntaxFactory.ParseName(target)).AddMembers(type.WithLeadingTrivia(type.GetLeadingTrivia().Insert(0, SyntaxFactory.EndOfLine("\n"))))
            : SyntaxFactory.NamespaceDeclaration(SyntaxFactory.ParseName(target)).AddMembers(type);
        return without.AddMembers(holder.WithAdditionalAnnotations(Microsoft.CodeAnalysis.Formatting.Formatter.Annotation));
    }

    /// <summary>A name made fully qualified in a namespace and marked for the simplifier to shorten and the import adder to
    /// give a using, with the trivia of what it stands in for.</summary>
    internal static SyntaxNode Qualified(string space, SimpleNameSyntax name, SyntaxNode replaced)
    {
        string text = $"global::{space}.{name.WithoutTrivia()}";
        SyntaxNode made = replaced is ExpressionSyntax expression && !SyntaxFacts.IsInNamespaceOrTypeContext(expression)
            ? SyntaxFactory.ParseExpression(text)
            : SyntaxFactory.ParseName(text);
        return made.WithTriviaFrom(replaced).WithAdditionalAnnotations(Simplifier.Annotation, Simplifier.AddImportsAnnotation);
    }

    /// <summary>Whether a name is inside a namespace declaration of a namespace or one within it, where the namespace's
    /// types are in scope by their simple names.</summary>
    private static bool InNamespace(SyntaxNode name, string space) => FullNamespace(name) is { } inside && Visible(space, inside);

    private static string? FullNamespace(SyntaxNode node)
    {
        List<string> parts = [.. node.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(n => n.Name.ToString())];
        return parts.Count == 0 ? null : string.Join(".", parts);
    }

    /// <summary>Whether a namespace's types are in scope by simple name inside a namespace: it is that one or holds it.</summary>
    internal static bool Visible(string space, string inside) => inside == space || inside.StartsWith(space + ".", StringComparison.Ordinal);

    /// <summary>Usings of a namespace that no longer exists (the type moved was all it held) taken out of every file.</summary>
    private static async Task<Solution> WithoutLostUsingsAsync(Solution solution, string space, CancellationToken cancel)
    {
        if (space.Length == 0)
        {
            return solution;
        }
        foreach (ProjectId projectId in solution.ProjectIds)
        {
            Project project = solution.GetProject(projectId)!;
            if (Namespace(await project.GetCompilationAsync(cancel).ConfigureAwait(false), space) is not null)
            {
                continue;
            }
            foreach (DocumentId id in project.DocumentIds)
            {
                Document document = solution.GetDocument(id)!;
                SyntaxNode root = (await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!;
                List<UsingDirectiveSyntax> lost = [.. root.DescendantNodes().OfType<UsingDirectiveSyntax>()
                    .Where(u => u.Alias is null && u.StaticKeyword.IsKind(SyntaxKind.None) && u.Name?.ToString() == space)];
                if (lost.Count > 0)
                {
                    solution = solution.WithDocumentSyntaxRoot(id, root.RemoveNodes(lost, SyntaxRemoveOptions.KeepNoTrivia)!);
                }
            }
        }
        return solution;
    }
}
