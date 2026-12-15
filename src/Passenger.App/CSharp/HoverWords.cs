using Passenger.Core;
using Passenger.Lsp;

namespace Passenger.App.CSharp;

/// <summary>A hover card's parts as plain text, as an agent and Read as Text read them: code and words as they are, a
/// language server's made plain (<see cref="Plain"/>) and set apart from the rest by a blank line, with a symbol's whole
/// documentation where it is asked for (<paramref name="whole"/>, an agent's symbol_info), each part under its heading.</summary>
internal sealed class HoverWords(bool whole = false) : IHoverCard
{
    private readonly List<(string Text, bool Served)> parts = [];

    public bool Whole => whole;

    public string Text => string.Concat(parts.Select((p, i) => (i == 0 ? string.Empty : p.Served || parts[i - 1].Served ? "\n\n" : "\n") + p.Text));

    public void AddCode(Words code, Languages.Language? language = null) => Add(code.English, false);

    public void AddText(Words text) => Add(text.English, false);

    public void AddHover(Hover hover, bool csharp = false)
    {
        Add(Plain(Markdown(hover, heading => heading.English), HoverMarkdown.IsPlain(hover.Contents)), true);
        foreach ((Words heading, IReadOnlyList<string> said) in PartsOf(hover))
        {
            Add($"{heading.English}:\n{string.Join('\n', said.Select(markdown => Plain(markdown, plainText: false)))}", true);
        }
    }

    private void Add(string text, bool served)
    {
        if (text.Trim() is { Length: > 0 } said)
        {
            parts.Add((said, served));
        }
    }

    /// <summary>A symbol's whole documentation, where the hover came with it, as Quick Documentation, the hover card and an
    /// agent read it, part by part in one order, each under its heading with what it says as Markdown, a part that says
    /// nothing left out: type parameters, parameters, what it returns, its value, exceptions, remarks, examples, what to see
    /// also, then what trimming, native AOT and a single-file app require.</summary>
    public static IEnumerable<(Words Heading, IReadOnlyList<string> Said)> PartsOf(Hover hover)
    {
        if (hover.Documentation is not { } whole)
        {
            return [];
        }
        (Words Heading, IEnumerable<string?> Said)[] parts =
        [
            (AssistWords.DocumentedTypeParameters, whole.TypeParameters), (AssistWords.DocumentedParameters, whole.Parameters),
            (AssistWords.DocumentedReturns, [whole.Returns]), (AssistWords.DocumentedValue, [whole.Value]),
            (AssistWords.DocumentedExceptions, whole.Exceptions), (AssistWords.DocumentedRemarks, [whole.Remarks]),
            (AssistWords.DocumentedExamples(whole.Examples.Count), whole.Examples), (AssistWords.DocumentedSeeAlso, whole.SeeAlso),
            .. RequiredOf(hover),
        ];
        return parts.Select(part => (part.Heading, (IReadOnlyList<string>)[.. part.Said.OfType<string>().Where(said => said.Trim().Length > 0)]))
            .Where(part => part.Item2.Count > 0);
    }

    /// <summary>What a hover's symbol requires of a trimmed, native AOT or single-file app, by kind.</summary>
    private static IEnumerable<(Words Heading, IEnumerable<string?> Said)> RequiredOf(Hover hover)
    {
        return
        [
            (AssistWords.RequiredTrimmed, Of(Roslyn.Extension.RequirementKind.UnreferencedCode)),
            (AssistWords.RequiredAheadOfTime, Of(Roslyn.Extension.RequirementKind.DynamicCode)),
            (AssistWords.RequiredSingleFile, Of(Roslyn.Extension.RequirementKind.AssemblyFiles)),
        ];

        IEnumerable<string?> Of(Roslyn.Extension.RequirementKind kind) => (hover.Requires ?? []).Where(r => r.Kind == kind).Select(r => r.Message);
    }

    /// <summary>A hover's own words; one without its symbol's whole documentation ends with what its symbol requires, each
    /// under a heading written as the server writes its own there ("Returns:", "Exceptions:"), its words indented.</summary>
    public static string Markdown(Hover hover, Func<Words, string> say)
    {
        string own = Shapes.Text(hover.Contents);
        return hover.Documentation is null && hover.Requires is { Count: > 0 }
            ? own.TrimEnd() + string.Concat(RequiredOf(hover).Where(part => part.Said.Any())
                .Select(part => $"\n\n{say(AssistWords.HoverHeading(part.Heading))}{string.Concat(part.Said.Select(said => "  \n" + Indent + said!.Replace("\n", "\n" + Indent, StringComparison.Ordinal)))}"))
            : own;
    }

    /// <summary>What the server begins each line under a heading of a hover with.</summary>
    private const string Indent = "&nbsp;&nbsp;";

    /// <summary>A hover card's words as plain text, by its kind: plain text as written, Markdown made plain text, its code
    /// fences, backslash escapes, entities and line-break spaces taken out, the code in it kept as written; no image's data
    /// (<see cref="HoverMarkdown.ByKind"/>), a run of blank lines kept as one.</summary>
    public static string Plain(Hover hover) => Plain(Shapes.Text(hover.Contents), HoverMarkdown.IsPlain(hover.Contents));

    /// <summary>Text of a hover's kind made plain as <see cref="Plain(Hover)"/> makes a hover's.</summary>
    private static string Plain(string said, bool plainText)
    {
        System.Text.StringBuilder text = new();
        bool gap = false;
        foreach (string line in HoverMarkdown.ByKind(said, plainText, words: false).SelectMany(b => b.Lines))
        {
            string plain = line.TrimEnd();
            if (plain.Trim().Length == 0)
            {
                gap = text.Length > 0;
                continue;
            }
            text.Append(gap ? "\n" : string.Empty).Append(plain).Append('\n');
            gap = false;
        }
        return text.ToString().TrimEnd();
    }
}
