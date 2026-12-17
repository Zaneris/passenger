using System.Text;

namespace Passenger.Workspace;

/// <summary>The language a stylesheet is written in: CSS, or one compiled to it, which puts names together.</summary>
public enum StyleSyntax
{
    Css,
    Scss,
    Less,
}

/// <summary>How a class's or an id's name is written where it stands: in a selector, its punctuation escaped; as it is, in
/// an attribute's value or a string; or in a selector a script's string holds.</summary>
public enum StyleWriting
{
    Selector,
    Plain,
    ScriptSelector,
}

/// <summary>A class, or an id, named whole: its name with its escapes read, and the stretch it is written in, its '.' or
/// '#' left out.</summary>
public readonly record struct StyleName(string Name, bool Id, int Start, int Length, StyleWriting Writing = StyleWriting.Selector);

/// <summary>A place that may name a class or an id without writing it whole: put together from what it begins and ends with
/// (<c>.icon-#{$name}</c>, <c>'card-' + kind</c>), or <paramref name="Begins"/> whole where <paramref name="From"/> is
/// given, made from that name (<c>&amp;-title</c> under <c>.card</c>) or a string that says it and may mean something
/// else. <paramref name="Id"/> is null where it may be a class or an id.</summary>
public readonly record struct StyleGuess(string Begins, string Ends, int Start, int Length, string? From = null, bool? Id = null)
{
    /// <summary>Whether the place may give a name, or would give another once that name is changed.</summary>
    public bool Gives(string name, bool id) => Id is not { } kind || kind == id
        ? From is not null ? name == Begins || name == From
            : name.Length >= Begins.Length + Ends.Length && name.StartsWith(Begins, StringComparison.Ordinal) && name.EndsWith(Ends, StringComparison.Ordinal)
        : false;
}

/// <summary>What a file says of classes and ids: those it names whole, and where it may name others.</summary>
public sealed record StyleNaming(IReadOnlyList<StyleName> Names, IReadOnlyList<StyleGuess> Guesses)
{
    public static StyleNaming None { get; } = new([], []);

    /// <summary>The name written at a place (on it, its '.' or '#', or just after it), or the one put together there
    /// (<c>&amp;-title</c>), and its stretch; null for none.</summary>
    public (string Name, bool Id, int Start, int Length)? At(int offset)
    {
        foreach (StyleName name in Names)
        {
            if (name.Start - (name.Writing == StyleWriting.Plain ? 0 : 1) <= offset && offset <= name.Start + name.Length)
            {
                return (name.Name, name.Id, name.Start, name.Length);
            }
        }
        foreach (StyleGuess guess in Guesses)
        {
            if (guess is { From: { } from, Id: { } id } && from != guess.Begins && guess.Start <= offset && offset <= guess.Start + guess.Length)
            {
                return (guess.Begins, id, guess.Start, guess.Length);
            }
        }
        return null;
    }
}

/// <summary>A class's or an id's name as a person gives it and as files write it. Pure.</summary>
public static class StyleNames
{
    /// <summary>Characters a name cannot hold in markup or a string without another spelling of it there.</summary>
    private const string Refused = "\"'`<>&@{}=\\";

    /// <summary>Whether a name can be written in markup and, escaped, in a selector.</summary>
    public static bool Valid(string name) => name.Length > 0 && !name.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || Refused.Contains(c, StringComparison.Ordinal));

    /// <summary>The language of a stylesheet's file; null for a file that is none.</summary>
    public static StyleSyntax? SyntaxOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".css" => StyleSyntax.Css,
        ".scss" => StyleSyntax.Scss,
        ".less" => StyleSyntax.Less,
        _ => null,
    };

    /// <summary>A name as it is written somewhere.</summary>
    public static string Written(string name, StyleWriting writing) => writing switch
    {
        StyleWriting.Plain => name,
        StyleWriting.ScriptSelector => Escaped(name).Replace("\\", "\\\\", StringComparison.Ordinal),
        _ => Escaped(name),
    };

    /// <summary>A name as CSS writes an identifier: a character no identifier holds escaped, and a digit it would begin with.</summary>
    private static string Escaped(string name)
    {
        StringBuilder written = new(name.Length + 4);
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            bool first = i == 0 || (i == 1 && name[0] == '-');
            if (first && char.IsAsciiDigit(c))
            {
                written.Append("\\3").Append(c).Append(' ');
            }
            else if (char.IsAsciiLetterOrDigit(c) || c == '_' || c > 0x7F || (c == '-' && name.Length > 1))
            {
                written.Append(c);
            }
            else
            {
                written.Append('\\').Append(c);
            }
        }
        return written.ToString();
    }
}
