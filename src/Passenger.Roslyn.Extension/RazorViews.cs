using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Mvc.Razor.Extensions;
using Microsoft.AspNetCore.Razor.Language;
using Microsoft.AspNetCore.Razor.Language.Extensions;
using Microsoft.AspNetCore.Razor.Language.Syntax;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Extensions;
using CSharpFactory = Microsoft.CodeAnalysis.CSharp.SyntaxFactory;
using CSharpKind = Microsoft.CodeAnalysis.CSharp.SyntaxKind;
using CSharpToken = Microsoft.CodeAnalysis.SyntaxToken;

namespace Passenger.Roslyn.Extension;

/// <summary>The C# of a .NET Framework view (.cshtml, ASP.NET MVC 5's Razor), as the blocks a XAML page's x:Code is answered by: read by
/// Razor's own parser, and written into the class the view is compiled as.</summary>
public sealed class RazorViewCode : IExtensionWorkspaceMessageHandler<RazorViewAsked, XamlCode>
{
    public Task<XamlCode> ExecuteAsync(RazorViewAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken) =>
        Task.FromResult(new RazorView(message, cancellationToken).Code());
}

/// <summary>A view's text as its class: its usings, what it derives from with its model, its helpers and functions as members, and its
/// statements and values in the order of the view in a method, its sections and templates as what they are given to.</summary>
internal sealed class RazorView(RazorViewAsked asked, CancellationToken cancel)
{
    private const string Written = "\n__written = (";

    private static readonly RazorParserOptions Options = RazorParserOptions.Create(RazorLanguageVersion.Latest, RazorFileKind.Legacy, static _ => { })
        .WithDirectives([ModelDirective.Directive, SectionDirective.Directive, FunctionsDirective.Directive, InheritsDirective.Directive]);

    private readonly string text = asked.Text;
    private readonly List<XamlCodeBlock> usings = [];
    private readonly List<XamlCodeBlock> members = [];
    private readonly List<XamlCodeBlock> body = [];
    private XamlCodeBlock? model;
    private XamlCodeBlock? inherits;

    /// <summary>What is written before the next block, which no block of the view's holds.</summary>
    private string pending = string.Empty;

    public XamlCode Code()
    {
        string main = WithoutHelpers();
        Visit(Parsed(main), body);
        if (asked.Caret is { } caret && caret > 0 && caret <= text.Length && text[caret - 1] == '@' && body.All(b => b.WrittenOf[0] > caret || b.WrittenOf[^1] < caret))
        {
            // Nothing is written yet after the mark: a value goes there.
            int after = body.TakeWhile(b => b.WrittenOf[0] < caret).Count();
            body.Insert(after, Block(caret, caret) with { Before = Written, After = "\n);" });
        }
        // ASP.NET names each once, however many say it.
        HashSet<string> own = [.. usings.Select(static u => u.Code)];
        string imported = string.Concat(asked.Usings.Where(u => !own.Contains(u)).Select(static u => $"using {u};\n"));
        List<XamlCodeBlock> blocks = [.. usings];
        string head = "\ninternal abstract class __PassengerPage : ";
        string type = $"global::{asked.Base}";
        XamlCodeBlock given = (inherits ?? model ?? Block(0, 0)) with { Before = string.Empty };
        blocks.Add(given with
        {
            Before = head + (inherits is not null ? string.Empty : asked.TakesModel ? type + "<" + (model is null ? "dynamic" : string.Empty) : type),
            After = (inherits is null && asked.TakesModel ? ">" : string.Empty) + "\n{\nobject __written;\n",
        });
        blocks.AddRange(members);
        blocks.Add(Block(0, 0) with { Before = "\nvoid __Execute()\n{\n" });
        blocks.AddRange(body);
        blocks[0] = blocks[0] with { Before = imported + blocks[0].Before };
        blocks[^1] = blocks[^1] with { After = blocks[^1].After + pending + "\n}\n}\n" };
        return new XamlCode(asked.Base + (asked.TakesModel ? "`1" : string.Empty), blocks) { IsWhole = true };
    }

    private SyntaxNode Parsed(string source) => RazorSyntaxTree.Parse(RazorSourceDocument.Create(source, "View.cshtml"), Options, cancel).Root;

    /// <summary>A stretch of the view as a block of its own code.</summary>
    private XamlCodeBlock Block(int start, int end) => new(text[start..end], [.. Enumerable.Range(start, end - start + 1)]);

    private void Add(List<XamlCodeBlock> into, int start, int end, string before = "", string after = "")
    {
        into.Add(Block(start, end) with { Before = pending + before, After = after });
        pending = string.Empty;
    }

    private void Visit(SyntaxNode node, List<XamlCodeBlock> into)
    {
        cancel.ThrowIfCancellationRequested();
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            return;
        }
        switch (node)
        {
            case RazorCommentBlockSyntax:
                return;
            case BaseRazorDirectiveSyntax directive:
                Directive(directive, into);
                return;
            case CSharpStatementLiteralSyntax statement:
                if (statement.Span.Length > 0)
                {
                    Add(into, statement.SpanStart, statement.Span.End, "\n");
                }
                return;
            case CSharpExplicitExpressionSyntax or CSharpImplicitExpressionSyntax:
                Expression(node, into);
                return;
            case CSharpTemplateBlockSyntax:
                Template(node, into);
                return;
        }
        foreach (SyntaxNode child in node.ChildNodes())
        {
            Visit(child, into);
        }
    }

    /// <summary>A value the view writes, whose C# may hold markup given as a value (a template).</summary>
    private void Expression(SyntaxNode node, List<XamlCodeBlock> into)
    {
        int first = into.Count;
        pending += Written;
        foreach (SyntaxNode part in node.DescendantNodes(static n => n is not CSharpTemplateBlockSyntax))
        {
            if (part is CSharpTemplateBlockSyntax)
            {
                Template(part, into);
            }
            else if (part is CSharpExpressionLiteralSyntax or CSharpStatementLiteralSyntax)
            {
                int end = part.Span.End;
                // The '.' a member is about to be written after, which Razor takes for the text's.
                end += node is CSharpImplicitExpressionSyntax && asked.Caret == end + 1 && end < text.Length && text[end] == '.' && node.Span.End == end ? 1 : 0;
                Add(into, part.SpanStart, end);
            }
        }
        if (into.Count == first)
        {
            pending = pending[..^Written.Length];
            return;
        }
        into[^1] = into[^1] with { After = into[^1].After + pending + "\n);" };
        pending = string.Empty;
    }

    private void Template(SyntaxNode node, List<XamlCodeBlock> into)
    {
        pending += "item => new System.Web.WebPages.HelperResult(__writer => {";
        foreach (SyntaxNode child in node.ChildNodes())
        {
            Visit(child, into);
        }
        pending += "\n})";
    }

    private void Directive(BaseRazorDirectiveSyntax directive, List<XamlCodeBlock> into)
    {
        int start = directive.SpanStart, end = directive.Span.End;
        string said = text[start..end];
        string name = directive.DirectiveDescriptor?.Directive ?? (said.StartsWith("@using", StringComparison.Ordinal) ? "using" : string.Empty);
        switch (name)
        {
            case "using":
                (int from, int to) = Trimmed(start + "@using".Length, end);
                usings.Add(Block(from, to) with { Before = "\nusing ", After = ";" });
                break;
            case "model" or "inherits":
                (from, to) = Trimmed(start + 1 + name.Length, end);
                _ = name == "model" ? model = Block(from, to) : inherits = Block(from, to);
                break;
            case "functions" when said.IndexOf('{') is > 0 and int open:
                members.Add(Block(start + open + 1, said.EndsWith('}') ? end - 1 : end) with { Before = "\n", After = "\n" });
                break;
            case "section" when said.IndexOf('{') is > 0 and int brace:
                pending += $"\nDefineSection(\"{said["@section".Length..brace].Trim()}\", () => {{";
                // Past the section's name, which is C# to the parser too.
                foreach (SyntaxNode child in directive.Body.DescendantNodes(n => n.SpanStart < start + brace).Where(n => n.SpanStart >= start + brace))
                {
                    Visit(child, into);
                }
                pending += "\n});";
                break;
        }
    }

    private (int Start, int End) Trimmed(int start, int end)
    {
        while (start < end && char.IsWhiteSpace(text[start]))
        {
            start++;
        }
        while (end > start && (char.IsWhiteSpace(text[end - 1]) || text[end - 1] == ';'))
        {
            end--;
        }
        return (start, end);
    }

    /// <summary>The view with its <c>@helper</c>s blanked out, each made a member: ASP.NET Core's Razor, whose parser this is, has none, so a
    /// helper's block is read apart as any other block of statements.</summary>
    private string WithoutHelpers()
    {
        const string Helper = "@helper ";
        string main = text;
        for (int at = main.IndexOf(Helper, StringComparison.Ordinal); at >= 0; at = main.IndexOf(Helper, at + 1, StringComparison.Ordinal))
        {
            int comment = main.LastIndexOf("@*", at, StringComparison.Ordinal);
            if (comment >= 0 && main.IndexOf("*@", comment, StringComparison.Ordinal) is var closes && (closes < 0 || closes > at) || SignatureEnd(at + Helper.Length) is not { } brace)
            {
                continue;
            }
            char[] alone = [.. main.Select(static c => c is '\r' or '\n' ? c : ' ')];
            alone[brace - 1] = '@';
            text.CopyTo(brace, alone, brace, text.Length - brace);
            if (Parsed(new string(alone)).DescendantNodes(null).OfType<CSharpStatementSyntax>().FirstOrDefault() is not { } block)
            {
                continue;
            }
            (int from, int to) = Trimmed(at + Helper.Length, brace);
            members.Add(Block(from, to) with { Before = "\nSystem.Web.WebPages.HelperResult ", After = "\n{" });
            foreach (SyntaxNode child in block.ChildNodes())
            {
                Visit(child, members);
            }
            members[^1] = members[^1] with { After = members[^1].After + pending + "\nreturn null;\n}\n" };
            pending = string.Empty;
            char[] rest = main.ToCharArray();
            for (int i = at; i < block.Span.End; i++)
            {
                rest[i] = rest[i] is '\r' or '\n' ? rest[i] : ' ';
            }
            main = new string(rest);
        }
        return main;
    }

    /// <summary>Where the brace after a helper's name and parameters stands; null for one still being written.</summary>
    private int? SignatureEnd(int start)
    {
        int depth = 0;
        foreach (CSharpToken token in CSharpFactory.ParseTokens(text, start, start))
        {
            switch (token.Kind())
            {
                case CSharpKind.OpenParenToken:
                    depth++;
                    break;
                case CSharpKind.CloseParenToken:
                    depth--;
                    break;
                case CSharpKind.OpenBraceToken when depth == 0:
                    return token.SpanStart;
                case CSharpKind.EndOfFileToken or CSharpKind.LessThanToken when depth == 0:
                    return null;
            }
        }
        return null;
    }
}
