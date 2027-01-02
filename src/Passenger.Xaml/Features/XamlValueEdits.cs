using Passenger.Core;
using Passenger.Text;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Metadata;
using Passenger.Xaml.Syntax;

namespace Passenger.Xaml.Features;

/// <summary>What setting a XAML element's property comes to: the edit of its file, null where the file says so already, or why
/// the value is refused, with no edit.</summary>
public sealed record XamlValueEdit(TextEdit? Edit, Words? Refused = null);

/// <summary>A XAML element's property set to a text, or put back to its default, in the element's own start tag, with nothing
/// else in the file touched: a value set already is replaced between its own quotes, a new one goes after the last attribute,
/// on a line of its own where that has one. The text is read first as its framework reads it (<see cref="XamlDiagnostics"/>,
/// over the file as it would be), and one it can't read is refused with the check's words. A text in braces that names a
/// markup extension the file knows is written as one, whatever it leads to; any other is escaped by <c>{}</c>.</summary>
public static class XamlValueEdits
{
    /// <summary>Sets a property, by its name as an attribute writes it (<c>Grid.Row</c>).</summary>
    public static XamlValueEdit Set(XamlFile file, XmlElement element, string property, string text)
    {
        XmlAttribute? set = element.Attribute(property);
        if (!element.IsStartTagClosed || element.Attributes.Any(a => !a.IsValueClosed))
        {
            return new XamlValueEdit(null, XamlDiagnosticWords.TagNotFinished);
        }
        if (set is null && WrittenAsElement(file, element, property))
        {
            return new XamlValueEdit(null, XamlDiagnosticWords.WrittenAsElement);
        }
        if (set?.Value == text)
        {
            return new XamlValueEdit(null);
        }
        if (text.Length == 0 && !TakesNoText(file, element, set, property))
        {
            return new XamlValueEdit(Reset(file, element, property));
        }
        bool wasExtension = set is not null && MarkupExtension.Parse(file.Text, set.ValueStart, set.ValueEnd) is not null;
        if (MarkupExtension.Parse(text, 0, text.Length) is { } extension)
        {
            (XamlFile made, XmlAttribute written) = With(file, element, Written(file, element, set, property, text));
            if (XamlExpressions.Is(made, written))
            {
                return new XamlValueEdit(Written(file, element, set, property, text));
            }
            Words? unknown = Unknown(made, written);
            if (unknown is null && extension.IsClosed && string.IsNullOrWhiteSpace(text[extension.End..]))
            {
                return new XamlValueEdit(Written(file, element, set, property, text));
            }
            // Braces that name no extension are a text's own, but not where one is being changed: that is a slip of the keys.
            if (unknown is null || wasExtension)
            {
                return new XamlValueEdit(null, unknown ?? XamlDiagnosticWords.MarkupNotClosed);
            }
            text = "{}" + text;
        }
        if (TypeOf(file, element, set, property) is { } type && HasNoText(file, type))
        {
            return new XamlValueEdit(null, XamlDiagnosticWords.HasNoText(type: type.Display));
        }
        TextEdit edit = Written(file, element, set, property, text);
        (XamlFile after, XmlAttribute value) = With(file, element, edit);
        return ProblemOf(after, value) is { } refused ? new XamlValueEdit(null, refused) : new XamlValueEdit(edit);
    }

    /// <summary>Takes a property's attribute out with the space before it, or, where it stands first on its tag's line and the
    /// next has one of its own, with that after it, the next taking its place; null where the element doesn't set it.</summary>
    public static TextEdit? Reset(XamlFile file, XmlElement element, string property)
    {
        int at = element.Attributes.ToList().FindIndex(a => a.Name == property);
        if (at < 0)
        {
            return null;
        }
        XmlAttribute attribute = element.Attributes[at];
        int before = at == 0 ? element.NameEnd : element.Attributes[at - 1].End;
        if (at == 0 && at + 1 < element.Attributes.Count && element.Attributes[at + 1] is var next && !OwnLine(file, element, at) && OwnLine(file, element, at + 1))
        {
            return new TextEdit(attribute.NameStart, next.NameStart - attribute.NameStart, string.Empty);
        }
        return new TextEdit(before, attribute.End - before, string.Empty);
    }

    /// <summary>Whether a property is set by elements, which an attribute beside them would set twice.</summary>
    private static bool WrittenAsElement(XamlFile file, XmlElement element, string property) =>
        element.Children.Any(c => c.IsPropertyElement && XamlSetValues.NameOf(element, c) == property)
            || (file.ObjectOf(element) is { } type && file.Dialect.ContentProperty(file.Types, type)?.Name == property && XamlSetValues.ContentOf(file.Tree, element) is not null);

    /// <summary>Whether an empty text is a value of the property's (a string's, any object's) rather than none.</summary>
    private static bool TakesNoText(XamlFile file, XmlElement element, XmlAttribute? set, string property) =>
        TypeOf(file, element, set, property) is { } type && XamlValues.ReadAs(file.Types, type) is "System.String" or "System.Object";

    /// <summary>The type a property's value is read as; null for one nothing resolves, and an attached one not set yet.</summary>
    private static TypeRef? TypeOf(XamlFile file, XmlElement element, XmlAttribute? set, string property)
    {
        XamlProperty? found = set is not null ? file.MeaningOf(set).Property
            : file.ObjectOf(element) is { } type ? file.Dialect.Property(file.Types, type, property) : null;
        return found is null ? null : file.Dialect.ValueTypeOf(found.ValueType);
    }

    /// <summary>Whether no framework reads a type's values from text: a command, a template, an element of the page's own kind.</summary>
    private static bool HasNoText(XamlFile file, TypeRef type) => file.Types.Resolve(type) is { } read
        && (read.FullName == "System.Windows.Input.ICommand" || read.Name.EndsWith("Template", StringComparison.Ordinal)
            || Elements.Any(element => file.Types.IsA(read, element)));

    /// <summary>What every framework's elements are, and Avalonia's flyouts, which are none of them.</summary>
    private static readonly string[] Elements = ["Avalonia.Visual", "Avalonia.Controls.Primitives.FlyoutBase", "System.Windows.UIElement", "Microsoft.Maui.Controls.Element"];

    /// <summary>The edit that has the element's tag say a value: its attribute's text alone, or an attribute after the last.</summary>
    private static TextEdit Written(XamlFile file, XmlElement element, XmlAttribute? set, string property, string text)
    {
        if (set is not null)
        {
            return new TextEdit(set.ValueStart, set.ValueEnd - set.ValueStart, Encoded(text, set.Quote, set.RawValue));
        }
        int last = element.Attributes.Count - 1;
        char quote = last >= 0 && element.Attributes[last].Quote is '\'' ? '\'' : '"';
        int at = last < 0 ? element.NameEnd : element.Attributes[last].End;
        string gap = last >= 0 && OwnLine(file, element, last) ? "\n" + TextNavigation.IndentBefore(file.Text, element.Attributes[last].NameStart) : " ";
        return new TextEdit(at, 0, $"{gap}{property}={quote}{Encoded(text, quote, string.Empty)}{quote}");
    }

    /// <summary>A value's text as an attribute writes it: a line break or a tab, which XML reads as a space there, by its number,
    /// but where the value before was laid over lines or by tabs itself.</summary>
    private static string Encoded(string text, char quote, string before)
    {
        string encoded = XmlEntities.Encode(text, quote);
        encoded = before.Contains('\n') ? encoded : encoded.Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", "&#10;", StringComparison.Ordinal);
        return before.Contains('\t') ? encoded : encoded.Replace("\t", "&#9;", StringComparison.Ordinal);
    }

    /// <summary>Whether an attribute starts its line.</summary>
    private static bool OwnLine(XamlFile file, XmlElement element, int index)
    {
        int before = index == 0 ? element.NameEnd : element.Attributes[index - 1].End;
        return file.Text.AsSpan(before, element.Attributes[index].NameStart - before).ContainsAny('\n', '\r');
    }

    /// <summary>The file as an edit in an element's tag makes it, and the attribute the edit wrote there.</summary>
    private static (XamlFile File, XmlAttribute Written) With(XamlFile file, XmlElement element, TextEdit edit)
    {
        XmlTree tree = XmlTree.Parse(string.Concat(file.Text.AsSpan(0, edit.Start), edit.Text, file.Text.AsSpan(edit.Start + edit.Length)));
        XmlElement same = tree.Elements.First(e => e.Start == element.Start);
        return (new XamlFile(file.Path, tree, file.Project) { Variant = file.Variant }, same.Attributes.Last(a => a.NameStart <= edit.Start + edit.Text.Length));
    }

    /// <summary>Why a value written in braces is no markup extension the file knows; null where it is one, or where the
    /// project's types aren't there to tell.</summary>
    private static Words? Unknown(XamlFile file, XmlAttribute written)
    {
        MarkupExtension extension = MarkupExtension.Parse(file.Text, written.ValueStart, written.ValueEnd)!;
        return extension.Name.Length == 0 ? XamlDiagnosticWords.CannotResolveExtension(extension.Name)
            : XamlDiagnostics.Of(file).FirstOrDefault(d => d.Severity == XamlSeverity.Error && d.Range == extension.NameRange)?.Message;
    }

    /// <summary>What the check of the file finds wrong with a value.</summary>
    private static Words? ProblemOf(XamlFile file, XmlAttribute value) => XamlDiagnostics.Of(file)
        .FirstOrDefault(d => d.Severity == XamlSeverity.Error && d.Range.Start >= value.ValueStart && d.Range.End <= value.ValueEnd)?.Message;
}
