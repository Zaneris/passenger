using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.AspNetCore.Mvc.Razor.Extensions;
using Microsoft.AspNetCore.Razor.Language;
using Microsoft.AspNetCore.Razor.Language.Components;
using Microsoft.AspNetCore.Razor.Language.Extensions;
using Microsoft.AspNetCore.Razor.Language.Syntax;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Extensions;
using CSharpFactory = Microsoft.CodeAnalysis.CSharp.SyntaxFactory;
using CSharpKind = Microsoft.CodeAnalysis.CSharp.SyntaxKind;
using CSharpToken = Microsoft.CodeAnalysis.SyntaxToken;

namespace Passenger.Roslyn.Extension;

/// <summary>What a Razor file's text holds, for its outline: read by Razor's own parser from the text sent alone, so a file of no
/// project and one half written are read as well.</summary>
public sealed class RazorOutlines : IExtensionWorkspaceMessageHandler<RazorPartsAsked, RazorPartsRead>
{
    public Task<RazorPartsRead> ExecuteAsync(RazorPartsAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken) =>
        Task.FromResult(RazorParts.Read(message.Text, message.Component, cancellationToken));
}

/// <summary>A Razor file's parts in the order written: its directives, and its markup as a tree of components, elements and the C#
/// statements around them. An element that tells nothing by itself, a div with neither id nor class, is passed over and what it
/// holds stands in its place. The C# of its <c>@code</c> is told by where it is alone, for Passenger's own reader of C#.</summary>
internal static class RazorParts
{
    /// <summary>The longest words of an element's or a statement a part repeats.</summary>
    private const int Longest = 60;

    /// <summary>The elements that say what they are for by their name alone.</summary>
    private static readonly HashSet<string> Telling = new(StringComparer.OrdinalIgnoreCase)
    {
        "article", "aside", "body", "button", "canvas", "dialog", "fieldset", "footer", "form", "h1", "h2", "h3", "h4", "h5", "h6", "head", "header", "iframe", "input", "main", "nav",
        "section", "select", "table", "textarea", "video",
    };

    /// <summary>The elements told by the words in them.</summary>
    private static readonly HashSet<string> Worded = new(StringComparer.OrdinalIgnoreCase) { "a", "button", "h1", "h2", "h3", "h4", "h5", "h6", "label", "legend", "PageTitle", "title" };

    /// <summary>The directives an outline names: where the page is, how it runs, what it is made of.</summary>
    private static readonly HashSet<string> Named = new(StringComparer.Ordinal) { "page", "rendermode", "layout", "inherits", "implements", "attribute", "typeparam", "model", "inject" };

    /// <summary>The directives Razor's parser is told of, as its compiler tells it: one it doesn't know is C# to it.</summary>
    private static readonly RazorParserOptions Components = Options(RazorFileKind.Component, ComponentCodeDirective.Directive, ComponentPageDirective.Directive, ComponentRenderModeDirective.Directive,
        ComponentLayoutDirective.Directive, ComponentInjectDirective.Directive, ComponentConstrainedTypeParamDirective.Directive, ComponentPreserveWhitespaceDirective.Directive);
    private static readonly RazorParserOptions Pages = Options(RazorFileKind.Legacy, PageDirective.Directive, ModelDirective.Directive, InjectDirective.Directive, SectionDirective.Directive);

    private static RazorParserOptions Options(RazorFileKind kind, params ReadOnlySpan<DirectiveDescriptor> own) => RazorParserOptions.Create(RazorLanguageVersion.Latest, kind, static _ => { })
        .WithDirectives([.. own, FunctionsDirective.Directive, AttributeDirective.Directive, ImplementsDirective.Directive, InheritsDirective.Directive, NamespaceDirective.Directive]);

    public static RazorPartsRead Read(string text, bool component, CancellationToken cancel)
    {
        RazorSyntaxTree tree = Parsed(text, component, cancel);
        List<int> unfinished = [];
        foreach (SyntaxNode node in tree.Root.DescendantNodes(null))
        {
            if (node is MarkupStartTagSyntax { Span: { Length: > 0 } tag } && text[tag.End - 1] != '>')
            {
                unfinished.Add(tag.Start);
            }
        }
        if (unfinished.Count > 0)
        {
            // A tag being written takes what follows it, the code block too, for attributes: read as if it weren't there yet.
            char[] without = text.ToCharArray();
            unfinished.ForEach(at => without[at] = ' ');
            text = new string(without);
            tree = Parsed(text, component, cancel);
        }
        Reader reader = new(text, component, cancel);
        List<RazorPart> parts = [];
        reader.Under(tree.Root, parts);
        return new RazorPartsRead(parts, reader.Code);
    }

    private static RazorSyntaxTree Parsed(string text, bool component, CancellationToken cancel) =>
        RazorSyntaxTree.Parse(RazorSourceDocument.Create(text, component ? "Read.razor" : "Read.cshtml"), component ? Components : Pages, cancel);

    private sealed class Reader(string text, bool component, CancellationToken cancel)
    {
        /// <summary>Where the C# within the braces of each <c>@code</c> or <c>@functions</c> is.</summary>
        public List<RazorStretch> Code { get; } = [];

        /// <summary>The parts directly under a node, put into those of the part it is in.</summary>
        public void Under(SyntaxNode node, List<RazorPart> into)
        {
            cancel.ThrowIfCancellationRequested();
            if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
            {
                return;
            }
            if (node is CSharpCodeBlockSyntax block)
            {
                Block(block, into);
                return;
            }
            foreach (SyntaxNode child in node.ChildNodes())
            {
                switch (child)
                {
                    case MarkupElementSyntax element:
                        Element(element, into);
                        break;
                    case BaseRazorDirectiveSyntax directive:
                        Directive(directive, into);
                        break;
                    case MarkupStartTagSyntax or MarkupEndTagSyntax or MarkupCommentBlockSyntax or RazorCommentBlockSyntax:
                        break;
                    default:
                        Under(child, into);
                        break;
                }
            }
        }

        private void Element(MarkupElementSyntax element, List<RazorPart> into)
        {
            List<RazorPart> held = [];
            foreach (RazorSyntaxNode child in element.Body)
            {
                if (child is MarkupElementSyntax inner)
                {
                    Element(inner, held);
                }
                else if (child is not (MarkupCommentBlockSyntax or RazorCommentBlockSyntax))
                {
                    Under(child, held);
                }
            }
            string name = element.StartTag?.Name.Content ?? string.Empty;
            bool made = component && name.Length > 0 && (char.IsUpper(name[0]) || name.Contains('.', StringComparison.Ordinal));
            Dictionary<string, string> given = AttributesOf(element);
            string? id = given.GetValueOrDefault("id");
            string? look = made ? null : given.GetValueOrDefault("class");
            if (name.Length == 0 || !made && id is null && !Telling.Contains(name) && (look is null || held.Count == 0))
            {
                into.AddRange(held);
                return;
            }
            string? told = given.GetValueOrDefault("@ref") ?? given.GetValueOrDefault("name") ?? given.GetValueOrDefault("FormName") ?? given.GetValueOrDefault("Title") ?? given.GetValueOrDefault("href")
                ?? (Worded.Contains(name) ? WordsOf(element) : null);
            into.Add(new RazorPart(made ? RazorPartKind.Component : RazorPartKind.Element,
                $"{name}{(id is null ? null : $"#{id}")}{(look is null ? null : string.Concat(look.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(static c => c[0] is not '@').Take(2).Select(static c => "." + c)))}",
                told, element.SpanStart, element.Span.End, element.StartTag!.Name.SpanStart, held));
        }

        /// <summary>An element's attributes as written, by their names; the first where one is given twice.</summary>
        private Dictionary<string, string> AttributesOf(MarkupElementSyntax element)
        {
            Dictionary<string, string> given = new(StringComparer.OrdinalIgnoreCase);
            foreach (RazorSyntaxNode attribute in element.StartTag?.Attributes ?? default)
            {
                if (attribute is MarkupAttributeBlockSyntax { Name: { } name, Value: { } value })
                {
                    given.TryAdd(text[name.SpanStart..name.Span.End], Short(text[value.SpanStart..value.Span.End]));
                }
            }
            return given;
        }

        /// <summary>The words an element shows, its tags left out; null for none.</summary>
        private string? WordsOf(MarkupElementSyntax element)
        {
            StringBuilder words = new();
            foreach (RazorSyntaxNode child in element.Body)
            {
                if (child is not MarkupElementSyntax)
                {
                    words.Append(text, child.SpanStart, child.Span.Length);
                }
            }
            return Short(words.ToString()) is { Length: > 0 } said ? said : null;
        }

        private void Directive(BaseRazorDirectiveSyntax directive, List<RazorPart> into)
        {
            string name = directive.DirectiveDescriptor?.Directive ?? string.Empty;
            if (name is "code" or "functions")
            {
                int open = text.IndexOf('{', directive.SpanStart);
                int end = directive.Span.End;
                if (open >= 0 && open < end)
                {
                    Code.Add(new RazorStretch(directive.SpanStart, open + 1, text[end - 1] == '}' && end - 1 > open ? end - 1 : end));
                }
                return;
            }
            string written = text[directive.SpanStart..directive.Span.End].TrimEnd();
            if (name == "section")
            {
                List<RazorPart> held = [];
                Under(directive.Body, held);
                into.Add(new RazorPart(RazorPartKind.Statement, Short(written[1..(written.IndexOf('{', StringComparison.Ordinal) is > 0 and int brace ? brace : written.Length)]), null, directive.SpanStart, directive.SpanStart + written.Length, directive.SpanStart, held));
            }
            else if (Named.Contains(name))
            {
                into.Add(new RazorPart(RazorPartKind.Directive, "@" + name, Short(written[Math.Min(written.Length, name.Length + 1)..]), directive.SpanStart, directive.SpanStart + written.Length, directive.SpanStart, []));
            }
        }

        /// <summary>The C# statements of a block and what is under each: Razor leaves them as stretches of C# between the markup, so
        /// their braces are read here, each opened by a statement's words until its own closes it.</summary>
        private void Block(CSharpCodeBlockSyntax block, List<RazorPart> into)
        {
            Stack<Open> open = new();
            open.Push(new Open(null, 0, into));
            StringBuilder words = new();
            int from = -1;
            foreach (SyntaxNode child in block.ChildNodes())
            {
                if (child is CSharpStatementLiteralSyntax code)
                {
                    foreach (CSharpToken token in CSharpFactory.ParseTokens(text, code.SpanStart, code.SpanStart).TakeWhile(t => t.SpanStart < code.Span.End && t.Kind() != CSharpKind.EndOfFileToken))
                    {
                        Token(token, open, words, ref from);
                    }
                }
                else if (child is MarkupElementSyntax element)
                {
                    Element(element, open.Peek().Held);
                }
                else if (child is BaseRazorDirectiveSyntax directive)
                {
                    Directive(directive, open.Peek().Held);
                }
                else
                {
                    Under(child, open.Peek().Held);
                }
            }
            while (open.Count > 1)
            {
                Close(open, block.Span.End);
            }
        }

        private static readonly HashSet<string> Statements = new(StringComparer.Ordinal) { "if", "else", "foreach", "for", "while", "do", "switch", "using", "lock", "try", "catch", "finally", "await" };

        private void Token(CSharpToken token, Stack<Open> open, StringBuilder words, ref int from)
        {
            switch (token.Kind())
            {
                case CSharpKind.OpenBraceToken:
                    string said = words.ToString();
                    bool named = Statements.Contains(said.Split(' ', '(')[0]);
                    open.Push(new Open(named ? said : null, named ? from : token.SpanStart, named ? [] : open.Peek().Held));
                    Clear(ref from);
                    break;
                case CSharpKind.CloseBraceToken:
                    CloseCase(open, token.SpanStart);
                    if (open.Count > 1)
                    {
                        Close(open, token.Span.End);
                    }
                    Clear(ref from);
                    break;
                case CSharpKind.SemicolonToken when words.ToString().Count(static c => c == '(') == words.ToString().Count(static c => c == ')'):
                    Clear(ref from);
                    break;
                case CSharpKind.ColonToken when words.Length > 0 && words.ToString().Split(' ')[0] is "case" or "default":
                    CloseCase(open, from);
                    open.Push(new Open(words.ToString(), from, []) { IsCase = true });
                    Clear(ref from);
                    break;
                default:
                    if (words.Length == 0)
                    {
                        from = token.SpanStart;
                    }
                    else if (token.SpanStart > lastEnd)
                    {
                        words.Append(' ');
                    }
                    words.Append(token.Text);
                    break;
            }
            lastEnd = token.Span.End;

            void Clear(ref int start)
            {
                words.Clear();
                start = -1;
            }
        }

        private int lastEnd;

        private static void CloseCase(Stack<Open> open, int end)
        {
            if (open.Peek().IsCase)
            {
                Close(open, end);
            }
        }

        private static void Close(Stack<Open> open, int end)
        {
            Open closed = open.Pop();
            if (closed.Said is { } said)
            {
                open.Peek().Held.Add(new RazorPart(RazorPartKind.Statement, Short(said), null, closed.From, end, closed.From, closed.Held));
            }
        }

        /// <summary>A brace open, or a case: the statement's words, none for one that is no part, where it starts, and what is in it.</summary>
        private sealed record Open(string? Said, int From, List<RazorPart> Held)
        {
            public bool IsCase { get; init; }
        }

        private static string Short(string words)
        {
            string one = string.Join(' ', words.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim('"');
            return one.Length <= Longest ? one : string.Concat(one.AsSpan(0, char.IsHighSurrogate(one[Longest - 2]) ? Longest - 2 : Longest - 1), "…");
        }
    }
}
