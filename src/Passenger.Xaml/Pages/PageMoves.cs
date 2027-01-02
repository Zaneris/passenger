using System.Text.RegularExpressions;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Xaml.Pages;

/// <summary>What a page or a view writes of a type as the type goes to another namespace: its full name in the new one (Inherits, a
/// handler's Class, a name in the code), and for one written by its name alone the new namespace beside the old, registered with a
/// control's prefix or imported for the code.</summary>
public static partial class PageMoves
{
    /// <summary>A file's edits, and the uses that can't be written from the file itself, which the move leaves wrong.</summary>
    public sealed record Moved(IReadOnlyList<TextEdit> Edits, IReadOnlyList<TextRange> Left);

    /// <summary>A page's, by where it names the type (<see cref="PageUses"/> and its code's).</summary>
    /// <param name="gone">Whether nothing is left in the namespace: what brings that in is then of the new one, as it compiles no more.</param>
    /// <param name="import">Where a page takes an import, and its line.</param>
    public static Moved OfPage(string text, IReadOnlyList<TextRange> uses, string from, string to, bool gone, Func<(int At, string Line)> import)
    {
        PageFile page = PageFile.Read(text);
        List<TextEdit> edits = [];
        List<TextRange> left = [];
        List<TextRange> alone = Qualified(text, uses, from, to, edits, left);
        foreach (IGrouping<string, TextRange> prefixed in alone.Where(u => TagOf(u) is not null).GroupBy(u => TagOf(u)!.Prefix!, StringComparer.OrdinalIgnoreCase))
        {
            PageDirective[] registered = [.. page.Directives.Where(d => d.Name.Equals("Register", StringComparison.OrdinalIgnoreCase) && prefixed.Key.Equals(d["TagPrefix"], StringComparison.OrdinalIgnoreCase))];
            if (registered.Any(d => d["Namespace"] == to))
            {
                continue;
            }
            if (registered.FirstOrDefault(d => d["Namespace"] == from) is not { } of)
            {
                // Registered by the site's configuration, for every page of it.
                left.AddRange(prefixed.Where(u => TagOf(u)!.NameEnd == u.End));
            }
            else if (!gone)
            {
                PageAttribute space = NamespaceOf(of);
                string line = text[of.Start..of.End];
                edits.Add(new TextEdit(of.End, 0, TextDocument.DetectLineEnding(text) + line[..(space.ValueStart - of.Start)] + to + line[(space.ValueEnd - of.Start)..]));
            }
        }
        bool imported = false;
        foreach (PageDirective directive in page.Directives.Where(d => d["Namespace"] is { } space && (space == from && gone || space == to)))
        {
            imported |= directive.Name.Equals("Import", StringComparison.OrdinalIgnoreCase);
            PageAttribute space = NamespaceOf(directive);
            if (space.Value == from)
            {
                edits.Add(new TextEdit(space.ValueStart, from.Length, to));
            }
        }
        if (alone.Any(u => TagOf(u) is null) && !imported)
        {
            Import(text, import(), edits);
        }
        return new Moved([.. edits.OrderBy(e => e.Start)], [.. left.OrderBy(r => r.Start)]);

        PageTag? TagOf(TextRange use) => page.Tags.FirstOrDefault(t => t.Prefix is not null && (t.NameEnd == use.End && t.NameStart < use.Start || t.EndName + t.Name.Length == use.End && t.EndName < use.Start));

        static PageAttribute NamespaceOf(PageDirective directive) => directive.Attributes.First(a => a.Name.Equals("Namespace", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>As <see cref="OfPage"/>, of a view of .NET Framework's Razor, which has its code alone.</summary>
    public static Moved OfView(string text, IReadOnlyList<TextRange> uses, string from, string to, bool gone, Func<(int At, string Line)> import)
    {
        List<TextEdit> edits = [];
        List<TextRange> left = [];
        List<TextRange> alone = Qualified(text, uses, from, to, edits, left);
        bool imported = false;
        foreach (Group space in Using().Matches(text).Select(m => m.Groups["space"]).Where(s => s.Value == to || gone && s.Value == from))
        {
            imported = true;
            if (space.Value == from)
            {
                edits.Add(new TextEdit(space.Index, from.Length, to));
            }
        }
        if (alone.Count > 0 && !imported)
        {
            Import(text, import(), edits);
        }
        return new Moved([.. edits.OrderBy(e => e.Start)], left);
    }

    /// <summary>A site's configuration, where nothing is left in the namespace: the prefixes and imports it gives every page.</summary>
    public static IReadOnlyList<TextEdit> OfConfiguration(string text, string from, string to) =>
        [.. ConfiguredSpace().Matches(text).Select(m => m.Groups["space"]).Where(s => s.Value == from).Select(s => new TextEdit(s.Index, from.Length, to))];

    /// <summary>Writes the new namespace where the old stands before the name: the uses with none before them.</summary>
    private static List<TextRange> Qualified(string text, IReadOnlyList<TextRange> uses, string from, string to, List<TextEdit> edits, List<TextRange> left)
    {
        List<TextRange> alone = [];
        foreach (TextRange use in uses)
        {
            ReadOnlySpan<char> before = text.AsSpan(0, use.Start);
            bool isQualified = before.EndsWith("."), isGlobal = before.EndsWith("global::");
            int start = use.Start - 1 - from.Length;
            if (isQualified && from.Length > 0 && start >= 0 && before[start..^1].SequenceEqual(from) && (start == 0 || !CSharpNames.Continues(text[start - 1]) && text[start - 1] != '.'))
            {
                edits.Add(new TextEdit(start, from.Length, to));
            }
            else if (isQualified)
            {
                left.Add(use);
            }
            else if (from.Length == 0 && (isGlobal || PageFile.Read(text).DirectiveAt(use.Start) is not null))
            {
                edits.Add(new TextEdit(use.Start, 0, to + "."));
            }
            else
            {
                alone.Add(use);
            }
        }
        return alone;
    }

    private static void Import(string text, (int At, string Line) import, List<TextEdit> edits) =>
        edits.Add(new TextEdit(import.At, 0, import.Line + TextDocument.DetectLineEnding(text)));

    [GeneratedRegex(@"^[ \t]*@using[ \t]+(?<space>[\w.]+)[ \t]*;?[ \t]*\r?$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Using();

    [GeneratedRegex(@"<add\b[^>]*?\bnamespace\s*=\s*[""'](?<space>[\w.]+)[""']", RegexOptions.CultureInvariant)]
    private static partial Regex ConfiguredSpace();
}
