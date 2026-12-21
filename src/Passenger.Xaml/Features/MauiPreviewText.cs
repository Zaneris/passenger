using Passenger.Core;
using Passenger.Text;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Syntax;

namespace Passenger.Xaml.Features;

/// <summary>A .NET MAUI file's XAML as its previewer is sent it: MAUI's runtime loader reads only the namespaces a file
/// writes, where MAUI's compiler declares its implicit ones (the default, <c>x:</c>, <c>d:</c>) for a file whose root
/// declares no default namespace, so those are written into the root's start tag after its last attribute, for each prefix
/// the root leaves undeclared. No line moves and nothing before the tag's end does, so the previewer's places stay the file's
/// but for what follows the root's start tag on its last line.</summary>
public static class MauiPreviewText
{
    /// <summary>The prefixes declared for the loader where the root declares no default namespace, in the order written.</summary>
    private static readonly (string Prefix, string Uri)[] Implied =
    [
        (string.Empty, MauiDialect.GlobalUri),
        ("x", XamlDialect.Xaml2009Uri),
        ("d", MauiDialect.DesignUri),
    ];

    /// <summary>The XAML with MAUI's implicit namespaces declared on its root; as it is where the root declares a default
    /// namespace, or where there is no root or its start tag is unclosed (the loader says what is wrong with it).</summary>
    public static string Declared(string xaml)
    {
        if (XmlTree.Parse(xaml).Root is not { IsStartTagClosed: true } root || root.Attribute("xmlns") is not null)
        {
            return xaml;
        }
        string added = string.Concat(Implied.Where(p => p.Prefix.Length == 0 || root.Attribute("xmlns:" + p.Prefix) is null)
            .Select(p => p.Prefix.Length == 0 ? $" xmlns=\"{p.Uri}\"" : $" xmlns:{p.Prefix}=\"{p.Uri}\""));
        int at = root.StartTagEnd - (root.IsSelfClosing ? 2 : 1);
        while (at > root.NameEnd && char.IsWhiteSpace(xaml[at - 1]))
        {
            at--;
        }
        return string.Concat(xaml.AsSpan(0, at), added, xaml.AsSpan(at));
    }

    /// <summary>How many of the project's views a file's preview takes from their text at most, so a project of thousands
    /// reads no more than a page could show.</summary>
    private const int MostIncluded = 64;

    /// <summary>The project's own views a file includes, and those they include in turn, each once and the file itself left
    /// out: every element whose type is the x:Class of another of the project's XAML files, read as
    /// <paramref name="textOf"/> gives its text (an open file's as it stands, else the disk's; null where it is unread).
    /// MAUI's runtime loader makes such an element by its constructor, from the last build's XAML, so the previewer draws
    /// each from the text sent.</summary>
    public static IReadOnlyList<XamlFile> Included(XamlFile file, Func<string, string?> textOf)
    {
        Dictionary<string, string> classes = new(StringComparer.Ordinal);
        foreach (XamlFileSummary summary in file.Project.Files.Values)
        {
            if (summary.Class is { } name && !summary.IsApplication)
            {
                classes.TryAdd(name, summary.Path);
            }
        }
        List<XamlFile> found = [];
        HashSet<string> seen = new(PathNames.Comparer) { file.Path };
        Queue<XamlFile> reading = new([file]);
        while (reading.TryDequeue(out XamlFile? reader))
        {
            foreach (XmlElement element in reader.Tree.Elements)
            {
                if (found.Count == MostIncluded)
                {
                    return found;
                }
                if (element.IsPropertyElement || reader.TypeOf(element)?.FullName is not { } name || !classes.TryGetValue(name, out string? path)
                    || !seen.Add(path) || textOf(path) is not { } text)
                {
                    continue;
                }
                XamlFile view = new(path, XmlTree.Parse(text), file.Project);
                found.Add(view);
                reading.Enqueue(view);
            }
        }
        return found;
    }

    /// <summary>A C# extension property a file sets: the element whose object it is set on (a property element's parent),
    /// the property, the stretch of text that sets it (an attribute, a property element), and the value written; null for
    /// a markup extension, a C# expression or elements, which MAUI's source generator alone reads.</summary>
    public sealed record ExtensionSet(XmlElement Element, XamlProperty Property, TextRange Written, string? Value);

    /// <summary>Each C# extension property a file sets, in the order written.</summary>
    public static IReadOnlyList<ExtensionSet> ExtensionsSet(XamlFile file)
    {
        List<ExtensionSet> found = [];
        foreach (XmlElement element in file.Tree.Elements)
        {
            if (element.IsPropertyElement)
            {
                if (file.PropertyElement(element).Property is { Kind: XamlPropertyKind.Extension } property && element.Ancestors().FirstOrDefault(a => !a.IsPropertyElement) is { } owner)
                {
                    string? value = element.Children.Count == 0 ? XmlEntities.DecodeText(file.Text[element.Content.Start..element.Content.End]).Trim() : null;
                    found.Add(new ExtensionSet(owner, property, TextRange.FromBounds(element.Start, element.End), value));
                }
                continue;
            }
            foreach (XmlAttribute attribute in element.Attributes)
            {
                if (file.MeaningOf(attribute).Property is { Kind: XamlPropertyKind.Extension } property)
                {
                    bool plain = MarkupExtension.Parse(file.Text, attribute.ValueStart, attribute.ValueEnd) is null && !XamlExpressions.Is(file, attribute);
                    found.Add(new ExtensionSet(element, property, TextRange.FromBounds(attribute.NameStart, attribute.End), plain ? attribute.Value : null));
                }
            }
        }
        return found;
    }

    /// <summary>The XAML with each C# extension property it sets taken out, as an attribute or a property element: MAUI's
    /// runtime loader, which the previewer draws with, sets none, refusing the whole page for one, so the previewer sets
    /// those it can itself (<see cref="ExtensionsSet"/>). Each is blanked where it stands, its line breaks kept, so no place
    /// moves.</summary>
    public static string WithoutExtensionProperties(XamlFile file)
    {
        List<TextEdit> blanked = [.. ExtensionsSet(file).Select(s => Blank(file.Text, s.Written.Start, s.Written.End))];
        // What lies inside a stretch taken out goes with it.
        return blanked.Count == 0 ? file.Text : TextEdit.Applied(file.Text, blanked.Where(b => !blanked.Any(o => o != b && o.Start <= b.Start && b.End <= o.End)));
    }

    /// <summary>A stretch of a text as spaces, its line breaks kept.</summary>
    private static TextEdit Blank(string text, int start, int end) =>
        new(start, end - start, string.Create(end - start, (text, start), static (blank, at) =>
        {
            for (int i = 0; i < blank.Length; i++)
            {
                blank[i] = at.text[at.start + i] is '\n' or '\r' ? at.text[at.start + i] : ' ';
            }
        }));

    /// <summary>App.xaml's text with each merged dictionary it names by a Source of the project's own written inline as
    /// that file's text stands where <paramref name="open"/> gives it (an open file, edited or not): the loader takes a
    /// Source from the build's compiled dictionary, so an edit not yet built would not be drawn. The dictionary's own
    /// namespaces go with its contents; lines move, which nothing places by in App.xaml's answer.</summary>
    /// <param name="open">A Source as written to its file's text where it is open, else null.</param>
    public static string WithOpenDictionaries(string xaml, Func<string, string?> open)
    {
        List<(int Start, int End, string Text)> inlined = [];
        foreach (XmlElement merged in XmlTree.Parse(xaml).Elements)
        {
            if (merged.LocalName != "ResourceDictionary" || !merged.IsSelfClosing || merged.Attribute("Source") is not { IsValueClosed: true } source
                || source.Value.Contains(";assembly=", StringComparison.Ordinal) || open(source.Value) is not { } text
                || XmlTree.Parse(text).Root is not { LocalName: "ResourceDictionary", IsStartTagClosed: true, EndTagStart: { } contentEnd } root)
            {
                continue;
            }
            IEnumerable<string> attributes = merged.Attributes.Where(a => a != source).Select(a => xaml[a.NameStart..a.End])
                .Concat(root.Attributes.Where(a => a.Name == "xmlns" || a.Prefix == "xmlns").Select(a => text[a.NameStart..a.End]));
            string tag = string.Join(' ', [merged.Name, .. attributes]);
            inlined.Add((merged.Start, merged.End, $"<{tag}>{text[root.StartTagEnd..contentEnd]}</{merged.Name}>"));
        }
        return TextEdit.Applied(xaml, inlined.Select(i => new TextEdit(i.Start, i.End - i.Start, i.Text)));
    }
}
