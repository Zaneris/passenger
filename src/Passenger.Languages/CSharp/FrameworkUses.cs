using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.Languages.CSharp;

/// <summary>What of .NET Framework a C# file uses that modern .NET hasn't in every project, by its syntax alone: a name counts
/// only where it can be nothing else, in code that compiles as it stands: a type's place, its namespace among the file's
/// usings or its own, and no type or alias of the solution's of that name. What isn't sure is left to the compiler.</summary>
public sealed class FrameworkUses : ICodeReading
{
    private const string Diagnostics = "System.Diagnostics";
    private const string ShellExecute = "UseShellExecute";
    private const string ComponentModel = "System.ComponentModel";

    /// <summary>The encodings modern .NET has in every project, by code page and name.</summary>
    private static readonly HashSet<string> Encodings = new(StringComparer.OrdinalIgnoreCase)
        { "65001", "1200", "1201", "12000", "12001", "20127", "28591", "utf-8", "utf8", "utf-16", "utf-16le", "utf-16be", "utf-32", "unicode", "us-ascii", "ascii", "iso-8859-1", "latin1" };

    public IReadOnlyList<DeclaredType> Declared(string text, IReadOnlyList<string> symbols, IReadOnlyList<string> usings, ModernTypes there)
    {
        CompilationUnitSyntax root = Root(text, symbols);
        string[] spaces = [.. usings, .. root.DescendantNodes(n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax).OfType<UsingDirectiveSyntax>().Where(u => u.Alias is null).Select(u => u.Name?.ToString()).OfType<string>(),
            .. root.DescendantNodes(n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax).OfType<BaseNamespaceDeclarationSyntax>().SelectMany(n => Enclosing(n.Name.ToString()))];
        return [.. root.DescendantNodes(n => n is not BaseMethodDeclarationSyntax).Select(n => n switch
        {
            BaseTypeDeclarationSyntax type => Of(type.Identifier.Text, type.BaseList),
            DelegateDeclarationSyntax made => Of(made.Identifier.Text, null),
            _ => null,
        }).OfType<DeclaredType>()];

        DeclaredType Of(string name, BaseListSyntax? bases)
        {
            string[][] parts = [.. bases?.Types.Select(b => Reader.Parts(b.Type)).OfType<string[]>() ?? []];
            return new DeclaredType(name, [.. parts.Select(p => p[^1])],
                parts.Any(p => p.Length > 1 ? there.IsComponent(string.Join('.', p[..^1]), p[^1]) || (p[^1], p[^2]) == ("IComponent", "ComponentModel")
                    : spaces.Any(s => there.IsComponent(s, p[0])) || (p[0] == "IComponent" && spaces.Contains("System.ComponentModel"))));
        }
    }

    public IReadOnlyList<string> GlobalUsings(string text) => !text.Contains("global using", StringComparison.Ordinal) ? []
        : [.. Root(text, []).Usings.Where(u => u.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword) && u.Alias is null && !u.StaticKeyword.IsKind(SyntaxKind.StaticKeyword)).Select(u => u.Name?.ToString()).OfType<string>()];

    /// <summary>A namespace and each it is inside, whose types its code names by themselves.</summary>
    private static IEnumerable<string> Enclosing(string space) => space.Split('.') is var parts ? parts.Select((_, i) => string.Join('.', parts[..(i + 1)])) : [];

    public CodeRead Read(string path, string text, CodeContext context) => new Reader(Root(text, context.Symbols), context).Read(path);

    private static CompilationUnitSyntax Root(string text, IReadOnlyList<string> symbols) => (CompilationUnitSyntax)CSharpParsing.Parse(text, CSharpParsing.Defining(symbols, null)).GetRoot();

    private sealed class Reader(CompilationUnitSyntax root, CodeContext context)
    {
        private readonly IReadOnlySet<string> declared = context.Declared;
        private readonly ModernTypes there = context.There;
        private readonly SourceText source = root.SyntaxTree.GetText();
        private readonly List<FrameworkUse> uses = [];
        private readonly List<CodeNote> notes = [];
        private readonly List<CodeNote> shared = [];
        private readonly List<CodeFix> fixes = [];
        private readonly HashSet<string> spaces = new(StringComparer.Ordinal);

        /// <summary>The namespaces its usings open, each with where the using stands.</summary>
        private readonly Dictionary<string, SyntaxNode> opened = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> aliases = new(StringComparer.Ordinal);

        /// <summary>The names the file gives its fields, properties, parameters and locals, which an expression may mean.</summary>
        private readonly HashSet<string> members = new(StringComparer.Ordinal);
        private bool codePage;
        private bool generated;

        public CodeRead Read(string path)
        {
            // A designer's own file, which Windows Forms doesn't check.
            generated = path.EndsWith(".Designer.cs", StringComparison.OrdinalIgnoreCase);
            List<UsingDirectiveSyntax> usings = [.. root.DescendantNodes(n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax).OfType<UsingDirectiveSyntax>()];
            foreach (UsingDirectiveSyntax directive in usings.Where(u => u.Name is not null))
            {
                if (directive.Alias is { } alias)
                {
                    aliases[alias.Name.Identifier.Text] = directive.Name!.ToString();
                }
                else if (!directive.StaticKeyword.IsKind(SyntaxKind.StaticKeyword))
                {
                    spaces.Add(directive.Name!.ToString());
                    opened.TryAdd(directive.Name!.ToString(), directive.Parent!);
                }
            }
            spaces.UnionWith(context.Usings);
            foreach (BaseNamespaceDeclarationSyntax space in root.DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>())
            {
                spaces.UnionWith(Enclosing(space.Name.ToString()));
            }
            HashSet<string> named = new(StringComparer.Ordinal);
            foreach (SyntaxNode node in root.DescendantNodes())
            {
                switch (node)
                {
                    case VariableDeclaratorSyntax variable: members.Add(variable.Identifier.Text); break;
                    case ParameterSyntax parameter: members.Add(parameter.Identifier.Text); break;
                    case PropertyDeclarationSyntax property: members.Add(property.Identifier.Text); break;
                    case SimpleNameSyntax name when !name.Ancestors().Any(a => a is UsingDirectiveSyntax): named.Add(name.Identifier.Text); break;
                }
            }
            foreach (SyntaxNode node in root.DescendantNodes())
            {
                Look(node);
            }
            return new CodeRead(path)
            {
                Uses = uses, Notes = notes, Shared = shared, Fixes = fixes, AsksCodePage = codePage, Entry = Entry(),
                Usings = [.. usings.Where(u => u.Alias is null && u.Name is not null && !u.StaticKeyword.IsKind(SyntaxKind.StaticKeyword) && there.IsAbsent(u.Name.ToString()))
                    .Select(u => new AbsentUsing(u.Name!.ToString(), LineOf(u).Line, LineSpan(u).Start, LineSpan(u).Length, there.In(u.Name.ToString()).Keys.Any(named.Contains)))],
            };
        }

        private void Look(SyntaxNode node)
        {
            switch (node)
            {
                case NameSyntax name when name.Parent is not (NameSyntax or MemberAccessExpressionSyntax or UsingDirectiveSyntax { Alias: null } or BaseNamespaceDeclarationSyntax or NameEqualsSyntax or NameColonSyntax)
                    && (name.Parent is AttributeSyntax or UsingDirectiveSyntax || SyntaxFacts.IsInTypeOnlyContext(name)):
                    Named(name, Parts(name), typed: true);
                    break;
                case MemberAccessExpressionSyntax { Parent: not MemberAccessExpressionSyntax } access when Parts(access) is { } parts:
                    Named(access, parts, typed: false);
                    break;
            }
            switch (node)
            {
                case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.Text: var called } access } call:
                    Called(call, access.Expression, called);
                    break;
                case ObjectCreationExpressionSyntax made:
                    Made(made);
                    break;
                case BasePropertyDeclarationSyntax property and (PropertyDeclarationSyntax or IndexerDeclarationSyntax):
                    Saved(property);
                    break;
                case MemberAccessExpressionSyntax { Name.Identifier.Text: "Default" } access when Is(access.Expression, "System.Text", "Encoding"):
                    Note(access, access.ToString(), ConversionWords.CodeEncodingDefault);
                    break;
            }
        }

        /// <summary>A dotted name looked for as a type of .NET Framework's: by the namespace written before it, or, by itself, by
        /// the file's usings.</summary>
        private void Named(SyntaxNode at, string[] parts, bool typed)
        {
            string first = parts[0];
            if (aliases.TryGetValue(first, out string? aliased))
            {
                parts = [.. aliased.Split('.'), .. parts[1..]];
            }
            for (int i = parts.Length - 1; i > 0; i--)
            {
                string space = string.Join('.', parts[..i]);
                if (Placed(space, parts[i], at) is { } whole)
                {
                    Add(space, parts[i], whole, at);
                    return;
                }
            }
            if (aliased is not null || declared.Contains(first) || (!typed && members.Contains(first)))
            {
                return;
            }
            if (Shares(first, at) is { } ofForms)
            {
                Add(ofForms.Space, first, ofForms.Place, at);
                return;
            }
            foreach (string space in spaces)
            {
                if (Placed(space, first, at) is { } place && (typed || !place.Hollow))
                {
                    Add(space, first, place, at);
                    return;
                }
            }
        }

        /// <summary>The place in Windows Forms of a name that a using of WPF's, standing beside its own, would have too: the code
        /// compiled, so the project never referred to WPF's. Null for any other name.</summary>
        private (string Space, TypePlace Place)? Shares(string name, SyntaxNode at)
        {
            List<(string Space, TypePlace Place)> had = [];
            foreach (string space in opened.Keys)
            {
                if (Placed(space, name, at) is { Hollow: false } place)
                {
                    had.Add((space, place));
                }
            }
            if (had.FirstOrDefault(p => p.Place.Desktop == TypePlace.Forms) is not { Space: { } forms } form
                || had.FirstOrDefault(p => p.Place.Desktop == TypePlace.Wpf && opened[p.Space] == opened[forms]) is not { Space: { } wpf })
            {
                return null;
            }
            (int line, int column) = LineOf(at);
            shared.Add(new CodeNote(line, column, name, ConversionWords.NameShared(type: name, first: $"{forms}.{name}", second: $"{wpf}.{name}")) { Breaks = true });
            return form;
        }

        /// <summary>Where a type of a namespace is; one of WPF's says nothing in a project that never referenced WPF, where the name
        /// is another type's (System.Drawing's Point, not System.Windows').</summary>
        private TypePlace? Placed(string space, string name, SyntaxNode at) =>
            (there.Of(space, name) ?? (at.Parent is AttributeSyntax ? there.Of(space, name + "Attribute") : null)) is { } place && (context.Wpf || place.Desktop != TypePlace.Wpf) ? place : null;

        private void Add(string space, string name, TypePlace place, SyntaxNode at)
        {
            (int line, int column) = LineOf(at);
            uses.Add(new FrameworkUse(space, name, place, line, column));
        }

        private void Called(InvocationExpressionSyntax call, ExpressionSyntax on, string name)
        {
            SeparatedSyntaxList<ArgumentSyntax> given = call.ArgumentList.Arguments;
            if (name == "Start" && given.Count is 1 or 2 && Is(on, Diagnostics, "Process"))
            {
                ExpressionSyntax opened = given[0].Expression;
                if (given.Count == 2 || IsText(opened))
                {
                    string made = on is MemberAccessExpressionSyntax { Expression: { } space } ? $"{space}.ProcessStartInfo" : "ProcessStartInfo";
                    fixes.Add(new CodeFix(CodeFixes.ProcessStart, call.ArgumentList.Span.Start, call.ArgumentList.Span.Length, $"(new {made}{call.ArgumentList} {{ {ShellExecute} = true }})"));
                }
                else if (opened is not ObjectCreationExpressionSyntax && !IsStartInfo(opened))
                {
                    Note(call, call.Expression.ToString(), ConversionWords.CodeProcessStart);
                }
            }
            else if (name == "GetEncoding" && given.Count > 0 && Is(on, "System.Text", "Encoding") && !(given[0].Expression is LiteralExpressionSyntax literal && Encodings.Contains(literal.Token.ValueText)))
            {
                codePage = true;
            }
            else if (name is "CreateDomain" or "Unload" && Is(on, "System", "AppDomain"))
            {
                Note(call, call.Expression.ToString(), ConversionWords.CodeThrows(call.Expression.ToString()));
            }
            else if (name == "Abort" && on is MemberAccessExpressionSyntax { Name.Identifier.Text: "CurrentThread" } current && Is(current.Expression, "System.Threading", "Thread"))
            {
                Note(call, call.Expression.ToString(), ConversionWords.CodeThrows(call.Expression.ToString()));
            }
        }

        /// <summary>A program's start made by itself: Windows opened what it names unless told otherwise, which a file that never
        /// says so is told now.</summary>
        private void Made(ObjectCreationExpressionSyntax made)
        {
            if (Is(made.Type, "System.Runtime.Serialization.Formatters.Binary", "BinaryFormatter"))
            {
                Note(made, "BinaryFormatter", ConversionWords.CodeThrows(Words.Code("BinaryFormatter")), breaks: true);
            }
            else if (!source.ToString().Contains(ShellExecute, StringComparison.Ordinal))
            {
                if (Is(made.Type, Diagnostics, "Process"))
                {
                    Note(made, made.ToString(), ConversionWords.CodeProcessStart);
                }
                else if (Is(made.Type, Diagnostics, "ProcessStartInfo"))
                {
                    fixes.Add(made.Initializer is { } initializer
                        ? new CodeFix(CodeFixes.ProcessStart, initializer.OpenBraceToken.Span.End, 0, $" {ShellExecute} = true{(initializer.Expressions.Count > 0 ? "," : string.Empty)}")
                        : new CodeFix(CodeFixes.ProcessStart, made.Span.End, 0, $" {{ {ShellExecute} = true }}"));
                }
            }
        }

        /// <summary>A component's property that says nothing of how a designer saves it, as Windows Forms' own check has it: one others
        /// may set, no override, with neither of the attributes that say so nor a method that does. It is told what .NET
        /// Framework took for granted, so the designer and what it wrote stay as they were.</summary>
        private void Saved(BasePropertyDeclarationSyntax property)
        {
            if (generated || property.Parent is not ClassDeclarationSyntax type || !context.Components.Contains(type.Identifier.Text)
                || property.ExplicitInterfaceSpecifier is not null || property.Modifiers.Any(SyntaxKind.StaticKeyword) || property.Modifiers.Any(SyntaxKind.OverrideKeyword)
                || !(property.Modifiers.Any(SyntaxKind.PublicKeyword) || property.Modifiers.Any(SyntaxKind.InternalKeyword))
                || property.AccessorList?.Accessors.FirstOrDefault(a => a.Kind() is SyntaxKind.SetAccessorDeclaration or SyntaxKind.InitAccessorDeclaration) is not { } setter
                || (setter.Modifiers.Any(SyntaxKind.PrivateKeyword) && !setter.Modifiers.Any(SyntaxKind.ProtectedKeyword))
                || Parts(property.Type) is [.., "ISite"]
                || property.AttributeLists.SelectMany(l => l.Attributes).Any(a => Parts(a.Name)[^1] is "DesignerSerializationVisibility" or "DesignerSerializationVisibilityAttribute" or "DefaultValue" or "DefaultValueAttribute")
                || (property is PropertyDeclarationSyntax { Identifier.Text: var name } && type.Members.OfType<MethodDeclarationSyntax>().Any(m => m.Identifier.Text == "ShouldSerialize" + name && m.ParameterList.Parameters.Count == 0)))
            {
                return;
            }
            string space = spaces.Contains(ComponentModel) ? string.Empty : ComponentModel + ".";
            int at = property.GetFirstToken().SpanStart;
            TextLine line = source.Lines.GetLineFromPosition(at);
            string before = source.ToString(TextSpan.FromBounds(line.Start, at));
            string after = string.IsNullOrWhiteSpace(before) ? source.ToString(TextSpan.FromBounds(line.End, line.EndIncludingLineBreak)) + before : " ";
            fixes.Add(new CodeFix(CodeFixes.DesignerSaves, at, 0, $"[{space}DesignerSerializationVisibility({space}{CodeFixes.DesignerSavesMark})]{after}"));
        }

        /// <summary>Whether an expression names a type of modern .NET's by itself, under the file's usings, or whole.</summary>
        private bool Is(ExpressionSyntax written, string space, string name) => Parts(written) is { } parts && parts[^1] == name
            && (parts.Length == 1 ? spaces.Contains(space) && !declared.Contains(name) && !members.Contains(name) && !aliases.ContainsKey(name) : string.Join('.', parts[..^1]) == space);

        /// <summary>Whether an expression is text as its syntax shows it, or a name the file declares as a string wherever it does.</summary>
        private bool IsText(ExpressionSyntax written) => written switch
        {
            LiteralExpressionSyntax literal => literal.IsKind(SyntaxKind.StringLiteralExpression),
            InterpolatedStringExpressionSyntax => true,
            BinaryExpressionSyntax sum => sum.IsKind(SyntaxKind.AddExpression) && (IsText(sum.Left) || IsText(sum.Right)),
            ParenthesizedExpressionSyntax inner => IsText(inner.Expression),
            InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.Text: "ToString" } } => true,
            MemberAccessExpressionSyntax { Name.Identifier.Text: "Text" or "FileName" or "LinkText" or "SelectedPath" } => true,
            IdentifierNameSyntax name => TypesOf(name.Identifier.Text) is { Count: > 0 } types && types.All(t => t is PredefinedTypeSyntax { Keyword.RawKind: (int)SyntaxKind.StringKeyword } or IdentifierNameSyntax { Identifier.Text: "String" }),
            _ => false,
        };

        private bool IsStartInfo(ExpressionSyntax written) => written is IdentifierNameSyntax name
            && TypesOf(name.Identifier.Text) is { Count: > 0 } types && types.All(t => t.ToString().EndsWith("ProcessStartInfo", StringComparison.Ordinal));

        /// <summary>The types the file declares a name of a variable, field or parameter with; one left to var by what it is given.</summary>
        private List<TypeSyntax> TypesOf(string name) =>
        [
            .. root.DescendantNodes().OfType<VariableDeclaratorSyntax>().Where(v => v.Identifier.Text == name).Select(v => (Declared: ((VariableDeclarationSyntax)v.Parent!).Type, v.Initializer))
                .Select(v => v.Declared.IsVar && v.Initializer?.Value is ObjectCreationExpressionSyntax made ? made.Type : v.Declared),
            .. root.DescendantNodes().OfType<ParameterSyntax>().Where(p => p.Identifier.Text == name).Select(p => p.Type).OfType<TypeSyntax>(),
            .. root.DescendantNodes().OfType<PropertyDeclarationSyntax>().Where(p => p.Identifier.Text == name).Select(p => p.Type),
        ];

        private void Note(SyntaxNode at, string named, Words what, bool breaks = false)
        {
            (int line, int column) = LineOf(at);
            notes.Add(new CodeNote(line, column, named, what) { Breaks = breaks });
        }

        /// <summary>The first statement of the file's one Main, or of a program written with none, before which another goes on a line
        /// of its own.</summary>
        private (int At, string Indent)? Entry()
        {
            StatementSyntax? alone = root.Members.OfType<GlobalStatementSyntax>().FirstOrDefault()?.Statement;
            List<MethodDeclarationSyntax> mains = [.. root.DescendantNodes().OfType<MethodDeclarationSyntax>().Where(m => m.Identifier.Text == "Main" && m.Modifiers.Any(SyntaxKind.StaticKeyword) && m.Body is { Statements.Count: > 0 })];
            if ((alone ?? (mains is [{ Body: { } body }] ? body.Statements[0] : null)) is not { SpanStart: var first })
            {
                return null;
            }
            TextLine line = source.Lines.GetLineFromPosition(first);
            string before = source.ToString(TextSpan.FromBounds(line.Start, first));
            return string.IsNullOrWhiteSpace(before) ? (first, before) : null;
        }

        private (int Line, int Column) LineOf(SyntaxNode node)
        {
            LinePosition at = source.Lines.GetLinePosition(node.SpanStart);
            return (at.Line + 1, at.Character + 1);
        }

        /// <summary>A using's whole line, its break with it; what it alone takes where more stands there.</summary>
        private TextSpan LineSpan(UsingDirectiveSyntax directive)
        {
            TextLine line = source.Lines.GetLineFromPosition(directive.SpanStart);
            return source.ToString(line.Span).Trim().Length == directive.Span.Length ? line.SpanIncludingLineBreak : directive.Span;
        }

        /// <summary>A dotted name's parts, its type arguments left off; null for any other expression.</summary>
        public static string[]? Parts(ExpressionSyntax written) => written switch
        {
            AliasQualifiedNameSyntax aliased => [aliased.Name.Identifier.Text],
            SimpleNameSyntax simple => [simple.Identifier.Text],
            QualifiedNameSyntax qualified => Parts(qualified.Left) is { } left ? [.. left, qualified.Right.Identifier.Text] : null,
            MemberAccessExpressionSyntax { RawKind: (int)SyntaxKind.SimpleMemberAccessExpression } access => Parts(access.Expression) is { } on ? [.. on, access.Name.Identifier.Text] : null,
            _ => null,
        };

        private static string[] Parts(NameSyntax written) => Parts((ExpressionSyntax)written)!;
    }
}
