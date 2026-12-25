using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Text;

namespace Passenger.Roslyn.Extension;

/// <summary>A class's members put in another part of it: a code-behind's in the text of a component's <c>@code</c> block, and
/// a block's among a code-behind's own. Whatever stands between the braces goes, however it is laid out, comments and
/// directives with it, and <see cref="Pieces"/> tells whether all of it came.</summary>
internal static class MemberBlocks
{
    private const string Head = "class C ";

    /// <summary>A component's markup with a class's members at the end of its <c>@code</c> block, one made where it has none, and
    /// where they begin; the comments around the class above them. Null where the block would not hold exactly what it held
    /// and what the class has, or a directive stands outside the class's braces.</summary>
    public static (string Text, int At)? Into(string markup, ClassDeclarationSyntax type, string eol, IndentedBy indent)
    {
        if (type.OpenBraceToken.IsMissing || type.CloseBraceToken.IsMissing || Around(type, indent) is not { } around || Between(type, indent) is not { } between)
        {
            return null;
        }
        string body = string.Join(eol, around.Count > 0 && between.Count > 0 ? [.. around, string.Empty, .. between] : [.. around, .. between]);
        if (body.Length == 0)
        {
            return (markup, 0);
        }
        string head = markup.TrimEnd();
        head = (head.Length == 0 ? string.Empty : head + eol + eol) + "@code {";
        string held = string.Empty;
        string rest = "}" + eol;
        if (RazorTags.CodeBlock().Match(markup) is { Success: true } block && RazorTags.EndOf(markup, block.Index + block.Length - 1) is { } close)
        {
            head = markup[..(block.Index + block.Length)];
            held = markup[head.Length..close];
            rest = markup[close..];
        }
        string above = head + held.TrimEnd() + eol + (held.Trim().Length == 0 ? string.Empty : eol);
        string text = above + body + eol + rest;
        CSharpParseOptions? options = type.SyntaxTree.Options as CSharpParseOptions;
        return PiecesOf(text[(head.Length - 1)..]) is { } now && PiecesOf("{" + held + "\n}") is { } was && PiecesOf("{\n" + string.Join('\n', around) + "\n}") is { } said
            && now.SequenceEqual([.. was, .. said, .. Pieces(type)], StringComparer.Ordinal) ? (text, above.Length + body.Length - body.TrimStart().Length) : null;

        IReadOnlyList<string>? PiecesOf(string braces) =>
            SyntaxFactory.ParseCompilationUnit(Head + braces, options: options).Members.FirstOrDefault() is ClassDeclarationSyntax { CloseBraceToken.IsMissing: false } read ? Pieces(read) : null;
    }

    /// <summary>What stands between a type's braces, in order: each token as written, and each comment, directive and stretch a
    /// directive leaves out, less its whitespace.</summary>
    public static IReadOnlyList<string> Pieces(TypeDeclarationSyntax type)
    {
        List<string> pieces = [];
        int from = type.OpenBraceToken.SpanStart;
        int to = type.CloseBraceToken.SpanStart;
        foreach (SyntaxToken token in from == to ? [] : type.DescendantTokens().Where(t => t.SpanStart >= from && t.SpanStart <= to))
        {
            if (token.SpanStart > from)
            {
                Trivia(token.LeadingTrivia);
            }
            if (token.SpanStart > from && token.SpanStart < to)
            {
                pieces.Add(token.Text);
            }
            if (token.SpanStart < to)
            {
                Trivia(token.TrailingTrivia);
            }
        }
        return pieces;

        void Trivia(SyntaxTriviaList list) =>
            pieces.AddRange(list.Where(static t => !IsBlank(t)).Select(static t => Bare(t.ToFullString())).Where(static t => t.Length > 0));
    }

    /// <summary>Whether a class holds what two parts of it held, in whatever order and layout.</summary>
    public static bool Holds(TypeDeclarationSyntax now, TypeDeclarationSyntax into, TypeDeclarationSyntax from) =>
        Pieces(now).Select(Bare).Order(StringComparer.Ordinal).SequenceEqual(Pieces(into).Concat(Pieces(from)).Select(Bare).Order(StringComparer.Ordinal), StringComparer.Ordinal);

    private static string Bare(string text) => string.Concat(text.Where(static c => !char.IsWhiteSpace(c)));

    private static bool IsBlank(SyntaxTrivia trivia) => trivia.Kind() is SyntaxKind.WhitespaceTrivia or SyntaxKind.EndOfLineTrivia;

    /// <summary>The comments of a file outside its class's braces, as lines of a block, a documentation comment made a plain one, as
    /// it would otherwise be the first member's; null where a directive is among them.</summary>
    private static List<string>? Around(ClassDeclarationSyntax type, IndentedBy indent)
    {
        List<string> lines = [];
        SyntaxNode root = type.SyntaxTree.GetRoot();
        TextSpan[] written = [.. type.AttributeLists.Select(static a => a.Span), .. (type.BaseList?.Types ?? default).Select(static t => t.Span)];
        foreach (SyntaxTrivia trivia in root.DescendantTrivia().Where(t => !IsBlank(t) && (t.SpanStart < type.OpenBraceToken.SpanStart || t.SpanStart >= type.CloseBraceToken.SpanStart)
            && !written.Any(w => w.Contains(t.SpanStart))))
        {
            if (trivia.IsDirective || trivia.Kind() is SyntaxKind.DisabledTextTrivia or SyntaxKind.SkippedTokensTrivia)
            {
                return null;
            }
            foreach (string line in trivia.ToFullString().Split('\n').Select(static l => l.Trim()).Where(static l => l.Length > 0))
            {
                string plain = line.StartsWith("///", StringComparison.Ordinal) && !line.StartsWith("////", StringComparison.Ordinal) ? "//" + line[3..]
                    : line.StartsWith("/**", StringComparison.Ordinal) && line != "/**/" ? "/*" + line[3..] : line;
                lines.Add(indent.Whitespace(indent.Size) + (plain[0] == '*' ? " " : string.Empty) + plain);
            }
        }
        return lines;
    }

    /// <summary>The lines between a class's braces at a block's indentation, each as deep below the shallowest as it was, but
    /// those within a string, which are its text and stay as they are; null where one of those begins with whitespace the
    /// file they come to would write otherwise.</summary>
    private static List<string>? Between(ClassDeclarationSyntax type, IndentedBy indent)
    {
        SyntaxNode root = type.SyntaxTree.GetRoot();
        int from = type.OpenBraceToken.Span.End;
        int to = type.CloseBraceToken.SpanStart;
        List<(string Text, int? Columns, bool Tells, bool Within, bool Goes)> read = [];
        foreach (TextLine line in type.SyntaxTree.GetText().Lines.Where(l => from < to && l.EndIncludingLineBreak > from && l.Start < to))
        {
            string text = line.ToString()[Math.Max(0, from - line.Start)..Math.Max(Math.Max(0, from - line.Start), Math.Min(line.End, to) - line.Start)];
            bool within = line.Start > from && IsInString(root, line.Start);
            string lead = text[..(text.Length - text.TrimStart(' ', '\t').Length)];
            if (within && text.Length > 0 && lead != indent.Whitespace(indent.WidthOf(lead)))
            {
                return null;
            }
            // A directive may stand at any column, and a comment's further lines and what follows the brace say nothing of it.
            bool tells = !within && line.Start > from && text.Trim().Length > 0 && text[lead.Length] != '#' && !IsInComment(root, line.Start);
            read.Add((text, line.Start > from ? indent.LevelsOf(lead) : null, tells, within, IsInString(root, line.End)));
        }
        int shallowest = read.Where(static l => l.Tells).Min(static l => l.Columns) ?? 0;
        List<string> lines = [.. read.Select(l => l.Within ? l.Text : l.Text.Trim().Length == 0 ? string.Empty
            : indent.Whitespace(indent.Size + Math.Max(0, (l.Columns ?? shallowest) - shallowest)) + (l.Goes ? l.Text.TrimStart(' ', '\t') : l.Text.Trim()))];
        while (lines.Count > 0 && lines[0].Length == 0)
        {
            lines.RemoveAt(0);
        }
        while (lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }
        return lines;
    }

    private static bool IsInString(SyntaxNode root, int at)
    {
        SyntaxToken token = root.FindToken(at);
        return token.SpanStart < at && at < token.Span.End
            || token.Parent?.AncestorsAndSelf().OfType<InterpolatedStringExpressionSyntax>().Any(s => s.SpanStart < at && at < s.Span.End) == true;
    }

    private static bool IsInComment(SyntaxNode root, int at) => root.FindTrivia(at) is { RawKind: not 0 } trivia && trivia.SpanStart < at && !IsBlank(trivia) && !trivia.IsKind(SyntaxKind.DisabledTextTrivia);

    /// <summary>A class with another part's members put in it, each after the last one of its kind there, else after those that
    /// come before its kind, a blank line between any two but fields; the comments by the part's braces go with the members
    /// beside them. Where either part has directives the members stay together, before any of the class's own.</summary>
    public static ClassDeclarationSyntax With(ClassDeclarationSyntax into, ClassDeclarationSyntax from, SyntaxAnnotation moved)
    {
        if (into.OpenBraceToken.IsMissing || into.OpenBraceToken.IsKind(SyntaxKind.None))
        {
            into = into.WithSemicolonToken(default).WithOpenBraceToken(SyntaxFactory.Token(SyntaxKind.OpenBraceToken)).WithCloseBraceToken(SyntaxFactory.Token(SyntaxKind.CloseBraceToken))
                .WithAdditionalAnnotations(Formatter.Annotation);
        }
        SyntaxTriviaList before = Told(from.OpenBraceToken.TrailingTrivia);
        SyntaxTriviaList after = Told(from.CloseBraceToken.LeadingTrivia);
        if (from.Members.Count == 0)
        {
            return into.WithCloseBraceToken(into.CloseBraceToken.WithLeadingTrivia(before.AddRange(after).AddRange(into.CloseBraceToken.LeadingTrivia)));
        }
        List<MemberDeclarationSyntax> moving = [.. from.Members];
        moving[0] = moving[0].WithLeadingTrivia(before.AddRange(moving[0].GetLeadingTrivia()));
        moving[^1] = moving[^1].WithTrailingTrivia(Ended(moving[^1].GetTrailingTrivia()).AddRange(after));
        bool together = into.ContainsDirectives || from.ContainsDirectives;
        if (together)
        {
            // A directive is one only at the start of a line.
            into = into.WithOpenBraceToken(into.OpenBraceToken.WithTrailingTrivia(Ended(into.OpenBraceToken.TrailingTrivia)));
        }
        List<MemberDeclarationSyntax> members = [.. into.Members];
        int put = 0;
        foreach (MemberDeclarationSyntax member in moving)
        {
            int rank = Rank(member);
            int at = together ? put++ : members.FindLastIndex(m => Rank(m) == rank) is >= 0 and int alike ? alike + 1 : members.FindLastIndex(m => Rank(m) < rank) + 1;
            MemberDeclarationSyntax placed = Changes.WithoutLeadingBlankLines(member).WithTrailingTrivia(Ended(member.GetTrailingTrivia()));
            if (at > 0 && !(rank == 0 && Rank(members[at - 1]) == 0))
            {
                placed = Spaced(placed);
            }
            if (at < members.Count && !(rank == 0 && Rank(members[at]) == 0))
            {
                members[at] = Spaced(Changes.WithoutLeadingBlankLines(members[at]));
            }
            members.Insert(at, placed.WithAdditionalAnnotations(moved, Formatter.Annotation));
        }
        return into.WithMembers(SyntaxFactory.List(members));

        static SyntaxTriviaList Told(SyntaxTriviaList trivia) => trivia.All(IsBlank) ? default : trivia;

        static SyntaxTriviaList Ended(SyntaxTriviaList trivia) => trivia.Any(static t => t.IsKind(SyntaxKind.EndOfLineTrivia)) ? trivia : trivia.Add(SyntaxFactory.EndOfLine("\n"));
    }

    /// <summary>A member with a blank line above it.</summary>
    public static MemberDeclarationSyntax Spaced(MemberDeclarationSyntax member) => member.WithLeadingTrivia(member.GetLeadingTrivia().Insert(0, SyntaxFactory.EndOfLine("\n")));

    /// <summary>Where a kind of member comes among a class's: fields, constructors, properties and events, methods, types.</summary>
    private static int Rank(MemberDeclarationSyntax member) => member switch
    {
        BaseFieldDeclarationSyntax => 0,
        ConstructorDeclarationSyntax or DestructorDeclarationSyntax => 1,
        BasePropertyDeclarationSyntax => 2,
        BaseMethodDeclarationSyntax => 3,
        _ => 4,
    };
}
