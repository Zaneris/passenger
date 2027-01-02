using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.Languages.CSharp;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Testing;

/// <summary>What Run Tests runs from the editor: the test method the caret is in, else every test of the
/// class it is in, found from the file's own syntax so it needs no build to know where it is; and the tests a file
/// declares, for the gutter's marks and the Unit Tests window's tree. The syntax is an open file's shared parse, or a
/// closed file's own; lines are the editor's.</summary>
public static class TestsAtCaret
{
    /// <summary>The test the caret's line (from zero, the editor's line, which Roslyn may count as several) is in: its
    /// test method, else the nearest type around it holding tests, its own or its nested types' (the method null). A test
    /// is one by its attributes or one a runner found there (<paramref name="found"/>, given a type and a method or null);
    /// null where there is none.</summary>
    public static DeclaredPlace? At(ParsedText syntax, int line, Func<string, string?, bool>? found = null)
    {
        SyntaxNode? node = NodeAt(syntax, line);
        MethodDeclarationSyntax? method = node?.AncestorsAndSelf().OfType<MethodDeclarationSyntax>().FirstOrDefault();
        TypeDeclarationSyntax? type = (method?.Parent as TypeDeclarationSyntax) ?? node?.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault();
        if (type is null)
        {
            return null;
        }
        if (method is not null && (IsTest(method, NoneOwn) || found?.Invoke(FullName(type), method.Identifier.ValueText) == true))
        {
            return Place(syntax, FullName(type), method.Identifier.ValueText, method.Identifier, method);
        }
        foreach (TypeDeclarationSyntax around in type.AncestorsAndSelf().OfType<TypeDeclarationSyntax>())
        {
            string name = FullName(around);
            if (HoldsTests(around) || found?.Invoke(name, null) == true)
            {
                return Place(syntax, name, null, around.Identifier, around);
            }
        }
        return null;
    }

    /// <summary>The class, struct, record or interface the caret's line (from zero, the editor's) is in, the innermost; null
    /// where it is in none.</summary>
    public static DeclaredPlace? TypeAt(ParsedText syntax, int line) =>
        NodeAt(syntax, line)?.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault() is { } type
            ? Place(syntax, FullName(type), null, type.Identifier, type)
            : null;

    /// <summary>The syntax a line (from zero, the editor's) begins with, past its indent; null for a line the text lacks.</summary>
    private static SyntaxNode? NodeAt(ParsedText syntax, int line)
    {
        TextSnapshot text = syntax.Text;
        if (line < 0 || line >= text.LineCount)
        {
            return null;
        }
        string content = text.GetLineText(line);
        SyntaxNode root = syntax.Root;
        return root.FindToken(Math.Min(text.GetLineStart(line) + (content.Length - content.TrimStart().Length), root.FullSpan.End)).Parent;
    }

    /// <summary>Every type and method a file declares and where, read without going into any member's body.</summary>
    public static FilePlaces Places(ParsedText syntax)
    {
        List<DeclaredPlace> types = [];
        List<DeclaredPlace> methods = [];
        foreach (TypeDeclarationSyntax type in Types(syntax.Root))
        {
            string name = FullName(type);
            types.Add(Place(syntax, name, null, type.Identifier, type));
            foreach (MethodDeclarationSyntax method in type.Members.OfType<MethodDeclarationSyntax>())
            {
                methods.Add(Place(syntax, name, method.Identifier.ValueText, method.Identifier, method));
            }
        }
        return new FilePlaces(types, methods);
    }

    /// <summary>A declaration's place: its name's line and its first and last, the editor's.</summary>
    private static DeclaredPlace Place(ParsedText syntax, string type, string? method, SyntaxToken name, SyntaxNode declaration) =>
        new(type, method, syntax.Text.GetLineFromOffset(name.SpanStart), syntax.Text.GetLineFromOffset(declaration.SpanStart),
            syntax.Text.GetLineFromOffset(declaration.Span.End));

    private static readonly IReadOnlySet<string> NoneOwn = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>Everything a file declares for testing, going into no member's body but a test's, for its code: a test is a
    /// method with a framework's test attribute (<see cref="TestFrameworks.TestAttributes"/>), or one of <paramref name="own"/>,
    /// the attributes its project derives from them.</summary>
    public static FileTests Read(ParsedText syntax, IReadOnlySet<string>? own = null)
    {
        own ??= NoneOwn;
        List<(string, int)> types = [];
        List<DeclaredTest> tests = [];
        HashSet<string> methods = new(StringComparer.Ordinal);
        HashSet<string> attributes = new(StringComparer.Ordinal);
        foreach (TypeDeclarationSyntax type in Types(syntax.Root))
        {
            string name = FullName(type);
            bool any = false;
            bool inherited = InheritedOnly(type);
            if (type.BaseList?.Types.FirstOrDefault()?.Type is { } baseType && IsTestAttribute(Simple(baseType), own))
            {
                attributes.Add(Unsuffixed(type.Identifier.ValueText));
            }
            IReadOnlyList<KeyValuePair<string, string>>? typeTraits = null;
            bool? typeExplicit = null;
            foreach (MethodDeclarationSyntax method in type.Members.OfType<MethodDeclarationSyntax>())
            {
                methods.Add(method.Identifier.ValueText);
                if (!IsTest(method, own))
                {
                    continue;
                }
                any = true;
                typeTraits ??= Traits(type.AttributeLists);
                typeExplicit ??= type.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().Any(t => Explicit(t.AttributeLists));
                tests.Add(new DeclaredTest(name, method.Identifier.ValueText, syntax.Text.GetLineFromOffset(method.Identifier.SpanStart),
                    [.. typeTraits, .. Traits(method.AttributeLists)], inherited)
                {
                    Cases = Cases(method.AttributeLists),
                    Explicit = typeExplicit.Value || Explicit(method.AttributeLists),
                    Code = TestCode.Of(method),
                    Written = syntax.Root.ContainsDirectives ? WrittenAt(method) : null,
                });
            }
            if (any)
            {
                types.Add((name, syntax.Text.GetLineFromOffset(type.Identifier.SpanStart)));
            }
        }
        return new FileTests(types, tests, methods) { Attributes = attributes };
    }

    /// <summary>The declarations of a file a test runner calls, each by where its name stands: its tests, the types holding
    /// them, and of those types the constructors and the members an attribute marks (a set-up, a clean-up).</summary>
    public static IReadOnlySet<int> CalledByRunner(ParsedText syntax, IReadOnlySet<string>? own = null)
    {
        HashSet<int> called = [];
        foreach (TypeDeclarationSyntax type in Types(syntax.Root))
        {
            if (!type.Members.OfType<MethodDeclarationSyntax>().Any(m => IsTest(m, own ?? NoneOwn)))
            {
                continue;
            }
            foreach (TypeDeclarationSyntax around in type.AncestorsAndSelf().OfType<TypeDeclarationSyntax>())
            {
                called.Add(around.Identifier.SpanStart);
            }
            foreach (MemberDeclarationSyntax member in type.Members)
            {
                if (member is ConstructorDeclarationSyntax constructor)
                {
                    called.Add(constructor.Identifier.SpanStart);
                }
                else if (member is MethodDeclarationSyntax { AttributeLists.Count: > 0 } method)
                {
                    called.Add(method.Identifier.SpanStart);
                }
            }
        }
        return called;
    }

    /// <summary>Where a test is written when a <c>#line</c> directive names another file for it: its name's line where the
    /// name is itself written there (a Razor component's <c>@code</c>), else its first statement shown to a debugger's (a
    /// Reqnroll scenario's code-behind: its .feature file, at the scenario's line); null otherwise.</summary>
    private static (string File, int Line)? WrittenAt(MethodDeclarationSyntax method)
    {
        if (WrittenLine(method.Identifier) is { } named)
        {
            return named;
        }
        SyntaxTree tree = method.SyntaxTree;
        foreach (StatementSyntax statement in method.Body?.Statements ?? [])
        {
            if (tree.GetLineVisibility(statement.SpanStart) != LineVisibility.Visible)
            {
                continue;
            }
            FileLinePositionSpan mapped = tree.GetMappedLineSpan(statement.Span);
            return mapped.HasMappedPath && mapped.Path.Length > 0 ? (mapped.Path, mapped.StartLinePosition.Line) : null;
        }
        return null;
    }

    /// <summary>A file not open in an editor, parsed on its own with its project's symbols (<see cref="CSharpParsing"/>),
    /// its documentation comments passed over: an open one's tests are read from its shared parse.</summary>
    public static FileTests Read(string text, CSharpParseOptions options, IReadOnlySet<string>? own = null) =>
        Read(new ParsedText(CSharpParsing.Parse(text, options.WithDocumentationMode(DocumentationMode.None)), TextSnapshot.From(text)), own);

    /// <summary>The tests of C# a generator writes of another file (a Razor component's, its <c>@code</c> written in the
    /// component), parsed once, and where its line directives place each test method in that file, from its first written
    /// line to its last, and each type holding one, as the whole file from its first line; the lines the compiler's, from zero.</summary>
    public static (FileTests Tests, FilePlaces Places) ReadWritten(string text, CSharpParseOptions options, IReadOnlySet<string>? own = null)
    {
        ParsedText syntax = new(CSharpParsing.Parse(text, options.WithDocumentationMode(DocumentationMode.None)), TextSnapshot.From(text));
        FileTests tests = Read(syntax, own);
        HashSet<(string, string)> named = [.. tests.Tests.Select(t => (t.Type, t.Method))];
        List<DeclaredPlace> types = [];
        List<DeclaredPlace> methods = [];
        foreach (TypeDeclarationSyntax type in Types(syntax.Root))
        {
            string name = FullName(type);
            foreach (MethodDeclarationSyntax method in type.Members.OfType<MethodDeclarationSyntax>())
            {
                if (!named.Contains((name, method.Identifier.ValueText)) || WrittenLine(method.Identifier) is not (string file, int line))
                {
                    continue;
                }
                int first = WrittenLine(method.GetFirstToken()) is (string from, int at) && from == file ? Math.Min(at, line) : line;
                int last = WrittenLine(method.GetLastToken()) is (string to, int end) && to == file ? Math.Max(end, line) : line;
                methods.Add(new DeclaredPlace(name, method.Identifier.ValueText, line, first, last));
                if (!types.Any(t => t.Type == name))
                {
                    types.Add(new DeclaredPlace(name, null, 0, 0, int.MaxValue));
                }
            }
        }
        return (tests, new FilePlaces(types, methods));
    }

    /// <summary>The file and line (from zero) a token is written at where a line directive maps it into another file; null
    /// for one written where it stands, or hidden.</summary>
    private static (string File, int Line)? WrittenLine(SyntaxToken token) =>
        token.SyntaxTree is { } tree && tree.GetLineVisibility(token.SpanStart) == LineVisibility.Visible
        && tree.GetMappedLineSpan(token.Span) is { HasMappedPath: true, Path.Length: > 0 } mapped
            ? (mapped.Path, mapped.StartLinePosition.Line)
            : null;

    /// <summary>Whether a test's full name (a theory's rows, NUnit's cases and fixtures' instances included) belongs to a
    /// type and method.</summary>
    public static bool Matches(string fullyQualifiedName, string type, string? method)
    {
        string name = TestItem.MethodOf(fullyQualifiedName);
        string normalized = name.Replace('+', '.');
        string owner = type.Replace('+', '.');
        return method is null ? normalized.StartsWith(owner + ".", StringComparison.Ordinal) : normalized == $"{owner}.{method}";
    }

    /// <summary>The types a file declares, nested ones too, found without going into any member's body.</summary>
    private static IEnumerable<TypeDeclarationSyntax> Types(SyntaxNode root) =>
        root.DescendantNodes(n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax or TypeDeclarationSyntax).OfType<TypeDeclarationSyntax>();

    private static bool IsTest(MethodDeclarationSyntax method, IReadOnlySet<string> own) =>
        method.AttributeLists.SelectMany(l => l.Attributes).Any(a => IsTestAttribute(Name(a), own));

    private static bool IsTestAttribute(string name, IReadOnlySet<string> own) => TestFrameworks.TestAttributes.Contains(name) || own.Contains(name);

    /// <summary>Whether a type or a type nested in it declares a test, found without going into any member's body.</summary>
    private static bool HoldsTests(TypeDeclarationSyntax type) =>
        type.DescendantNodesAndSelf(n => n is TypeDeclarationSyntax).OfType<TypeDeclarationSyntax>().Any(t => t.Members.OfType<MethodDeclarationSyntax>().Any(m => IsTest(m, NoneOwn)));

    /// <summary>An abstract or generic type, or one inside such a type: a runner runs its tests as a derived type's.</summary>
    private static bool InheritedOnly(TypeDeclarationSyntax type) =>
        type.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().Any(t => t.TypeParameterList is not null || t.Modifiers.Any(SyntaxKind.AbstractKeyword));

    /// <summary>The traits as VSTest's adapters name them, when written as string literals: a framework's trait attribute's
    /// name and value, and its category attribute's value by the attribute's name.</summary>
    private static IReadOnlyList<KeyValuePair<string, string>> Traits(SyntaxList<AttributeListSyntax> lists)
    {
        List<KeyValuePair<string, string>> traits = [];
        foreach (AttributeSyntax attribute in lists.SelectMany(l => l.Attributes))
        {
            string[] values = [.. (attribute.ArgumentList?.Arguments ?? []).Where(a => a.NameEquals is null && a.NameColon is null)
                .Select(a => a.Expression is LiteralExpressionSyntax { RawKind: (int)SyntaxKind.StringLiteralExpression } literal ? literal.Token.ValueText : null)
                .OfType<string>()];
            string name = Name(attribute);
            if (values.Length == 2 && TestFrameworks.TraitAttributes.Contains(name))
            {
                traits.Add(new(values[0], values[1]));
            }
            else if (values.Length == 1 && TestFrameworks.CategoryAttributes.Contains(name))
            {
                traits.Add(new(name, values[0]));
            }
        }
        return traits;
    }

    /// <summary>Whether attributes mark what they sit on explicit: a framework's explicit attribute, or a test attribute with
    /// its explicit argument true.</summary>
    private static bool Explicit(SyntaxList<AttributeListSyntax> lists) =>
        lists.SelectMany(l => l.Attributes).Any(a => TestFrameworks.ExplicitAttributes.Contains(Name(a)) || (a.ArgumentList?.Arguments ?? []).Any(argument =>
            argument.NameEquals is { } named && TestFrameworks.ExplicitArguments.Contains(named.Name.Identifier.ValueText)
            && argument.Expression.IsKind(SyntaxKind.TrueLiteralExpression)));

    /// <summary>The names a framework's case attributes give their cases as string literals (NUnit's TestName = "Adds"), but
    /// those made from a pattern ("{m}({a})").</summary>
    private static string[] Cases(SyntaxList<AttributeListSyntax> lists) =>
        [.. lists.SelectMany(l => l.Attributes).SelectMany(a => TestFrameworks.NamedCases.Where(c => c.Attribute == Name(a))
                .SelectMany(c => (a.ArgumentList?.Arguments ?? []).Where(argument => argument.NameEquals?.Name.Identifier.ValueText == c.Argument)))
            .Select(a => a.Expression is LiteralExpressionSyntax { RawKind: (int)SyntaxKind.StringLiteralExpression } literal ? literal.Token.ValueText : null)
            .OfType<string>().Where(n => n.Length > 0 && !n.Contains('{', StringComparison.Ordinal))];

    private static string Name(AttributeSyntax attribute) => Simple(attribute.Name);

    /// <summary>A type's name as written, less its namespace, its type arguments and an "Attribute" at its end.</summary>
    private static string Simple(TypeSyntax type) => Unsuffixed(type switch
    {
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        _ => type.ToString(),
    });

    private static string Unsuffixed(string name) => name.EndsWith("Attribute", StringComparison.Ordinal) ? name[..^"Attribute".Length] : name;

    private static string FullName(TypeDeclarationSyntax type)
    {
        List<string> names = [type.Identifier.ValueText];
        SyntaxNode? parent = type.Parent;
        string? space = null;
        while (parent is not null)
        {
            switch (parent)
            {
                case TypeDeclarationSyntax outer:
                    names.Insert(0, outer.Identifier.ValueText + "+");
                    break;
                case BaseNamespaceDeclarationSyntax ns:
                    space = space is null ? ns.Name.ToString() : $"{ns.Name}.{space}";
                    break;
            }
            parent = parent.Parent;
        }
        string typeName = string.Concat(names);
        return space is null ? typeName : $"{space}.{typeName}";
    }
}
