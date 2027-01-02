using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Passenger.Text;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Syntax;

namespace Passenger.Xaml.Features;

/// <summary>How a colour is written, which a colour chosen for it is written back as.</summary>
public enum ColourForm
{
    /// <summary>XAML's or a string's <c>#RRGGBB</c>, a name where the colour has one.</summary>
    Text,

    /// <summary>C#'s <c>Color.FromRgb(r, g, b)</c>, the whole call.</summary>
    Call,

    /// <summary>C#'s <c>Color.FromArgb(a, r, g, b)</c>, the whole call: all that System.Drawing's and WinUI's Color have.</summary>
    AlphaCall,

    /// <summary>.NET MAUI's <c>Color.FromRgba(r, g, b, a)</c>, the whole call.</summary>
    RgbaCall,

    /// <summary>C#'s <c>0xAARRGGBB</c> given to <c>Color.FromUInt32</c>.</summary>
    Number,

    /// <summary>C#'s <c>Colors.Name</c>, the whole member access, its type named as written (<c>Avalonia.Media.Colors</c>).</summary>
    Named,
}

/// <summary>The framework whose Color a C# file's calls are of, where it takes others than WPF's and Avalonia's do.</summary>
public enum ColourFramework
{
    /// <summary>WPF's or Avalonia's: <c>FromRgb</c> and <c>FromArgb</c>.</summary>
    Usual,

    /// <summary>.NET MAUI's: <c>FromRgb</c> and <c>FromRgba</c>, its <c>FromArgb</c> taking text alone.</summary>
    Maui,

    /// <summary>WinUI's: <c>FromArgb</c> alone, of a Color in another namespace than its Colors.</summary>
    WinUI,
}

/// <summary>A colour a file writes or names: where it is, the colour, and where a colour chosen for it is written (in
/// <see cref="WritePath"/>, another file's for a resource a brush names, else this file) and in what form; no range to
/// write for one nothing can change in place (<c>Brushes.Red</c>).</summary>
public sealed record ColourUse(int Offset, Argb Colour, string? WritePath, TextRange? WriteRange, ColourForm Form, string Receiver = "Color");

/// <summary>The colours a XAML or C# file writes or names, and a colour chosen for one written back as it was written.</summary>
public static class Colours
{
    private static readonly HashSet<string> BrushTypes = new(StringComparer.Ordinal)
    {
        "Avalonia.Media.IBrush", "Avalonia.Media.Brush", "Avalonia.Media.ISolidColorBrush", "Avalonia.Media.SolidColorBrush", "Avalonia.Media.Color",
        "System.Windows.Media.Brush", "System.Windows.Media.SolidColorBrush", "System.Windows.Media.Color",
    };

    /// <summary>A XAML file's colours: a brush or colour property's literal, a Color element's text, and the colour of a
    /// resource a value names (its <paramref name="variant"/>'s definition where the theme has several), written back
    /// where that is defined.</summary>
    public static IReadOnlyList<ColourUse> InXaml(XamlFile file, string? variant)
    {
        List<ColourUse> found = [];
        XamlProject project = file.Project;
        XamlFileSummary own = project.Files.TryGetValue(file.Path, out XamlFileSummary? summary) ? summary : XamlFileSummary.Of(file.Path, file.Tree, project.ResolveSource);
        foreach (XmlElement element in file.Tree.Elements)
        {
            if (element.LocalName is "Color" or "SolidColorBrush" && element.Children.Count == 0 && element.Texts.Count == 1)
            {
                Written(element.Texts[0].Range);
            }
            foreach (XmlAttribute attribute in element.Attributes)
            {
                if (!attribute.HasValue || attribute.Prefix == "xmlns" || attribute.Name == "xmlns")
                {
                    continue;
                }
                if (MarkupExtension.Parse(file.Text, attribute.ValueStart, attribute.ValueEnd) is { } extension)
                {
                    if (extension.TakesResource && extension.Argument(null) is { Nested: null, Value.Length: > 0 } key
                        && Resource(project, own, key.Value, variant, 2) is { } resource)
                    {
                        found.Add(resource with { Offset = key.ValueStart });
                    }
                    continue;
                }
                if (!TakesColour(file, attribute))
                {
                    continue;
                }
                Written(attribute.ValueRange);
            }
        }
        return found;

        // A colour written as text, its white space aside.
        void Written(TextRange range)
        {
            TextRange trimmed = TextRange.Trimmed(file.Text, range);
            if (KnownColours.Parse(file.Text[trimmed.Start..trimmed.End]) is { } literal)
            {
                found.Add(new ColourUse(trimmed.Start, literal, file.Path, trimmed, ColourForm.Text));
            }
        }
    }

    /// <summary>Whether an attribute's value is read as a colour or brush: a property of such a type, or a setter's value
    /// for one.</summary>
    private static bool TakesColour(XamlFile file, XmlAttribute attribute)
    {
        if (attribute.Owner.LocalName == "Setter" && attribute.Name == "Value")
        {
            return XamlCompletion.SetterProperty(file, attribute.Owner) is { } set && BrushTypes.Contains(file.Dialect.ValueTypeOf(set.ValueType).Name);
        }
        return file.MeaningOf(attribute).Property is { } property && BrushTypes.Contains(file.Dialect.ValueTypeOf(property.ValueType).Name);
    }

    /// <summary>The colour a resource key names, from its definition for the variant asked (else its first), following a
    /// definition that names another resource a few steps.</summary>
    private static ColourUse? Resource(XamlProject project, XamlFileSummary own, string key, string? variant, int steps)
    {
        IReadOnlyList<ResourceDefinition> definitions = project.Definitions(own, key);
        ResourceDefinition? chosen = definitions.FirstOrDefault(d => d.Variant == variant && d.Colour is not null) ?? definitions.FirstOrDefault(d => d.Colour is not null);
        if (chosen?.Colour is not { } written)
        {
            return null;
        }
        if (KnownColours.Parse(written) is { } colour)
        {
            return new ColourUse(0, colour, chosen.Path, chosen.ColourRange, ColourForm.Text);
        }
        string trimmed = written.Trim();
        if (steps > 0 && trimmed.StartsWith('{') && MarkupExtension.Parse(trimmed, 0, trimmed.Length) is { TakesResource: true } named
            && named.Argument(null) is { Value.Length: > 0 } next && project.FileAt(chosen.Path) is { } defining)
        {
            return Resource(project, defining, next.Value, variant, steps - 1);
        }
        return null;
    }

    /// <summary>A C# file's colours: <c>Color.Parse("#…")</c> (and a brush's), <c>Color.FromRgb</c>, <c>FromRgba</c>, <c>FromArgb</c>
    /// and <c>Color.FromUInt32</c> of constants, <c>Colors.Name</c> and <c>Brushes.Name</c>; none, with nothing walked or
    /// made, in a file whose text names no colour or brush type.</summary>
    public static IReadOnlyList<ColourUse> InCSharp(SyntaxNode root)
    {
        if (root.SyntaxTree.TryGetText(out SourceText? text) && !NamesColours(text))
        {
            return [];
        }
        List<ColourUse> found = [];
        foreach (SyntaxNode node in root.DescendantNodes())
        {
            switch (node)
            {
                case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } call:
                    Call(call, access, found);
                    break;
                case MemberAccessExpressionSyntax member when LastName(member.Expression) is "Colors" or "Brushes" && member.Parent is not InvocationExpressionSyntax
                    && KnownColours.Parse(member.Name.Identifier.Text) is { } named:
                    bool colours = LastName(member.Expression) == "Colors";
                    found.Add(new ColourUse(member.SpanStart, named, null, colours ? new TextRange(member.SpanStart, member.Span.Length) : null, ColourForm.Named,
                        colours && member.Expression is not IdentifierNameSyntax ? member.Expression.ToString()[..^1] : "Color"));
                    break;
            }
        }
        return found;
    }

    /// <summary>The words every colour <see cref="InCSharp"/> finds is written with: each colour or brush type's name holds one.</summary>
    private static readonly string[] ColourWords = ["Color", "Brush"];

    /// <summary>How much of a text <see cref="NamesColours"/> reads at a time, each piece after the first beginning
    /// <see cref="Overlap"/> before the last ended, a word's length less one, so no word is cut in two.</summary>
    private const int Piece = 4096;

    private const int Overlap = 4;

    [ThreadStatic]
    private static char[]? piece;

    /// <summary>Whether a text holds a colour or brush type's name, read a piece at a time into this thread's own buffer.</summary>
    private static bool NamesColours(SourceText text)
    {
        char[] read = piece ??= new char[Piece];
        for (int start = 0; start < text.Length; start += Piece - Overlap)
        {
            int count = Math.Min(Piece, text.Length - start);
            text.CopyTo(start, read, 0, count);
            ReadOnlySpan<char> written = read.AsSpan(0, count);
            foreach (string word in ColourWords)
            {
                if (written.Contains(word, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            if (start + count == text.Length)
            {
                break;
            }
        }
        return false;
    }

    /// <summary>The last name of what a member is asked of (<c>Color</c> of <c>Avalonia.Media.Color</c>), read from the syntax
    /// with no string made; null for anything else.</summary>
    private static string? LastName(ExpressionSyntax receiver) => receiver switch
    {
        IdentifierNameSyntax name => name.Identifier.ValueText,
        MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
        AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        _ => null,
    };

    private static void Call(InvocationExpressionSyntax call, MemberAccessExpressionSyntax access, List<ColourUse> found)
    {
        string method = access.Name.Identifier.ValueText;
        if (method is not ("Parse" or "FromRgb" or "FromRgba" or "FromArgb" or "FromUInt32") || LastName(access.Expression) is not { } type)
        {
            return;
        }
        SeparatedSyntaxList<ArgumentSyntax> arguments = call.ArgumentList.Arguments;
        if (method == "Parse" && type is "Color" or "Brush" or "SolidColorBrush" && arguments.Count == 1
            && arguments[0].Expression is LiteralExpressionSyntax { Token.Value: string written } literal && KnownColours.Parse(written) is { } parsed)
        {
            TextRange inside = new(literal.SpanStart + 1, Math.Max(0, literal.Span.Length - 2));
            found.Add(new ColourUse(literal.SpanStart, parsed, null, literal.Token.Text.StartsWith('"') ? inside : null, ColourForm.Text));
            return;
        }
        if (type != "Color")
        {
            return;
        }
        if (method is "FromRgb" or "FromRgba" or "FromArgb" && arguments.Count == (method == "FromRgb" ? 3 : 4))
        {
            int[] values = [.. arguments.Select(a => Constant(a.Expression))];
            if (values.All(v => v is >= 0 and <= 255))
            {
                (Argb colour, ColourForm form) = method switch
                {
                    "FromRgb" => (new Argb(255, (byte)values[0], (byte)values[1], (byte)values[2]), ColourForm.Call),
                    "FromRgba" => (new Argb((byte)values[3], (byte)values[0], (byte)values[1], (byte)values[2]), ColourForm.RgbaCall),
                    _ => (new Argb((byte)values[0], (byte)values[1], (byte)values[2], (byte)values[3]), ColourForm.AlphaCall),
                };
                found.Add(new ColourUse(call.SpanStart, colour, null, new TextRange(call.SpanStart, call.Span.Length), form, access.Expression.ToString()));
            }
            return;
        }
        if (method == "FromUInt32" && arguments.Count == 1 && UInt(arguments[0].Expression) is { } value)
        {
            Argb colour = new((byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value);
            ExpressionSyntax argument = arguments[0].Expression;
            found.Add(new ColourUse(call.SpanStart, colour, null, new TextRange(argument.SpanStart, argument.Span.Length), ColourForm.Number));
        }
    }

    /// <summary>A small integer constant as written (a decimal or hex literal, maybe cast to byte); -1 for anything else, past
    /// the stack left too.</summary>
    private static int Constant(ExpressionSyntax expression) => !RuntimeHelpers.TryEnsureSufficientExecutionStack() ? -1 : expression switch
    {
        LiteralExpressionSyntax { Token.Value: int value } => value,
        LiteralExpressionSyntax { Token.Value: uint value } when value <= 255 => (int)value,
        CastExpressionSyntax cast => Constant(cast.Expression),
        ParenthesizedExpressionSyntax inner => Constant(inner.Expression),
        _ => -1,
    };

    private static uint? UInt(ExpressionSyntax expression) => expression switch
    {
        LiteralExpressionSyntax { Token.Value: uint value } => value,
        LiteralExpressionSyntax { Token.Value: int value } when value >= 0 => (uint)value,
        LiteralExpressionSyntax { Token.Value: long value } when value is >= 0 and <= uint.MaxValue => (uint)value,
        _ => null,
    };

    /// <summary>A colour written as a use of it was: a name where the colour has one and the use wrote a name or C# names
    /// it, else <c>#RRGGBB</c> (with alpha first when not opaque); a call that <paramref name="framework"/>'s Color has, the
    /// use's own where that can say the colour; a number's hex.</summary>
    public static string Written(ColourUse use, Argb colour, string written, ColourFramework framework = ColourFramework.Usual)
    {
        string? name = KnownColours.Names.Where(n => KnownColours.Parse(n.Value) == colour).Select(n => n.Name).FirstOrDefault();
        switch (use.Form)
        {
            case ColourForm.Named:
                return name is not null ? $"{use.Receiver}s.{name}"
                    : framework == ColourFramework.WinUI ? AlphaFirst("Windows.UI.Color", colour) : Rgb(use.Receiver, colour, framework);
            case ColourForm.Call:
                return Rgb(use.Receiver, colour, framework);
            case ColourForm.AlphaCall:
                return AlphaFirst(use.Receiver, colour);
            case ColourForm.RgbaCall:
                return AlphaLast(use.Receiver, colour);
            case ColourForm.Number:
                return $"0x{colour.A:X2}{colour.R:X2}{colour.G:X2}{colour.B:X2}";
        }
        bool wroteName = written.Length > 0 && !written.TrimStart().StartsWith('#');
        return wroteName && name is not null ? name : colour.Hex;
    }

    private static string Rgb(string receiver, Argb colour, ColourFramework framework) =>
        colour.A == 255 ? string.Create(CultureInfo.InvariantCulture, $"{receiver}.FromRgb({colour.R}, {colour.G}, {colour.B})")
        : framework == ColourFramework.Maui ? AlphaLast(receiver, colour) : AlphaFirst(receiver, colour);

    private static string AlphaLast(string receiver, Argb colour) =>
        string.Create(CultureInfo.InvariantCulture, $"{receiver}.FromRgba({colour.R}, {colour.G}, {colour.B}, {colour.A})");

    private static string AlphaFirst(string receiver, Argb colour) =>
        string.Create(CultureInfo.InvariantCulture, $"{receiver}.FromArgb({colour.A}, {colour.R}, {colour.G}, {colour.B})");
}
