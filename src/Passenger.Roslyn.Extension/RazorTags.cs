using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Passenger.Roslyn.Extension;

/// <summary>An attribute as a start tag writes it: its name, <c>@</c> and all, where that is, and where all of it is.</summary>
internal readonly record struct WrittenAttribute(string Name, TextSpan At, TextSpan Whole);

/// <summary>A start tag as a Razor file writes it: its name, where that is, its attributes, and where it ends.</summary>
internal sealed record WrittenTag(string Name, TextSpan At, IReadOnlyList<WrittenAttribute> Attributes, int End);

/// <summary>Where a Razor file writes its start tags. What a tag means is the C# Razor's generator makes to say, which maps
/// neither a tag nor a plain attribute to its place; the places here are taken only where they are as many as that C# has.</summary>
internal static partial class RazorTags
{
    /// <summary>The start tags of a text in order, those in its comments and its <c>@code</c> passed over; one that does not read
    /// as a tag to its end is none.</summary>
    public static IReadOnlyList<WrittenTag> In(string text) => Read(text, unended: false);

    /// <summary>The start tag that holds a place past its name, one still being written, with no end before the next tag, among
    /// them; null where none does.</summary>
    public static WrittenTag? At(string text, int at) => Read(text, unended: true).FirstOrDefault(t => t.At.End < at && at <= t.End && !(at == t.End && text[at - 1] == '>'));

    private static List<WrittenTag> Read(string text, bool unended)
    {
        List<WrittenTag> tags = [];
        int at = 0;
        while (at < text.Length)
        {
            if (Past(text, at, "@*", "*@") is { } comment)
            {
                at = comment;
            }
            else if (Past(text, at, "<!--", "-->") is { } hidden)
            {
                at = hidden;
            }
            else if (text[at] == '@' && BlockAt(text, at) is { } block)
            {
                at = block;
            }
            else if (text[at] == '<' && at + 1 < text.Length && char.IsAsciiLetter(text[at + 1]) && TagAt(text, at, unended) is { } tag)
            {
                tags.Add(tag);
                at = tag.End;
            }
            else
            {
                at++;
            }
        }
        return tags;
    }

    private static int? Past(string text, int at, string opening, string closing) => string.CompareOrdinal(text, at, opening, 0, opening.Length) != 0 ? null
        : text.IndexOf(closing, at + opening.Length, StringComparison.Ordinal) is >= 0 and int end ? end + closing.Length : text.Length;

    private static WrittenTag? TagAt(string text, int open, bool unended)
    {
        int at = open + 1;
        while (at < text.Length && (char.IsLetterOrDigit(text[at]) || text[at] is '.' or '-' or '_' or ':'))
        {
            at++;
        }
        TextSpan name = TextSpan.FromBounds(open + 1, at);
        List<WrittenAttribute> attributes = [];
        while (true)
        {
            while (at < text.Length && char.IsWhiteSpace(text[at]))
            {
                at++;
            }
            if (at >= text.Length || text[at] == '<')
            {
                return unended ? new WrittenTag(text[name.Start..name.End], name, attributes, at) : null;
            }
            if (text[at] == '>' || text[at] == '/' && at + 1 < text.Length && text[at + 1] == '>')
            {
                return new WrittenTag(text[name.Start..name.End], name, attributes, at + (text[at] == '>' ? 1 : 2));
            }
            int start = at;
            while (at < text.Length && !char.IsWhiteSpace(text[at]) && text[at] is not ('=' or '>' or '<' or '"' or '\'') && !(text[at] == '/' && at + 1 < text.Length && text[at + 1] == '>'))
            {
                at++;
            }
            if (at == start)
            {
                return null;
            }
            TextSpan given = TextSpan.FromBounds(start, at);
            int next = at;
            while (next < text.Length && char.IsWhiteSpace(text[next]))
            {
                next++;
            }
            if (next < text.Length && text[next] == '=')
            {
                next++;
                while (next < text.Length && char.IsWhiteSpace(text[next]))
                {
                    next++;
                }
                if (ValueEnd(text, next) is not { } end)
                {
                    return null;
                }
                at = end;
            }
            attributes.Add(new WrittenAttribute(text[given.Start..given.End], given, TextSpan.FromBounds(start, at)));
        }
    }

    /// <summary>Where an attribute's value ends, C# in it (<c>@(…)</c>, <c>@Names["one"]</c>) read past with the quotes it holds;
    /// null for one that does not end.</summary>
    private static int? ValueEnd(string text, int at)
    {
        char? quote = at < text.Length && text[at] is '"' or '\'' ? text[at] : null;
        at += quote is null ? 0 : 1;
        while (at < text.Length)
        {
            char c = text[at];
            if (quote is null ? char.IsWhiteSpace(c) || c == '>' : c == quote)
            {
                return quote is null ? at : at + 1;
            }
            if (c != '@')
            {
                at++;
                continue;
            }
            at++;
            while (at < text.Length && (char.IsLetterOrDigit(text[at]) || text[at] is '_' or '.' or '(' or '['))
            {
                if (text[at] is '(' or '[')
                {
                    if (Closed(text, at) is not { } past)
                    {
                        return null;
                    }
                    at = past;
                    continue;
                }
                at++;
            }
        }
        return null;
    }

    /// <summary>Past the bracket closing the one at a place, strings and characters in between read whole.</summary>
    private static int? Closed(string text, int at)
    {
        int depth = 0;
        for (; at < text.Length; at++)
        {
            char c = text[at];
            if (c is '"' or '\'')
            {
                int end = at + 1;
                while (end < text.Length && text[end] != c)
                {
                    end += text[end] == '\\' ? 2 : 1;
                }
                at = end;
            }
            else if (c is '(' or '[' or '{')
            {
                depth++;
            }
            else if (c is ')' or ']' or '}' && --depth == 0)
            {
                return at + 1;
            }
        }
        return null;
    }

    /// <summary>Past a block of members (<c>@code</c>) that begins at an offset; null where none does.</summary>
    private static int? BlockAt(string text, int at) =>
        (at == 0 || text[at - 1] == '\n') && CodeBlock().Match(text, at) is { Success: true } block && block.Index == at && EndOf(text, at + block.Length - 1) is { } end ? end + 1 : null;

    /// <summary>Where the brace closing a block of members opened at an offset is, as the compiler pairs them; null where none does.</summary>
    public static int? EndOf(string text, int open)
    {
        const string Head = "class C ";
        return SyntaxFactory.ParseCompilationUnit(Head + text[open..]).Members.FirstOrDefault() is ClassDeclarationSyntax { CloseBraceToken: { IsMissing: false } close }
            ? open + close.SpanStart - Head.Length : null;
    }

    [GeneratedRegex(@"^@(?:code|functions)\s*\{", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    public static partial Regex CodeBlock();
}
