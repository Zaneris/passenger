using System.Globalization;

namespace Passenger.Core;

/// <summary>A C# name's characters as Roslyn reads them (its SyntaxFacts' IsIdentifierStartCharacter and
/// IsIdentifierPartCharacter), for code compiled where Roslyn is not: a letter, a letter number among them, or '_' starts
/// one, and a letter, a decimal digit, connector punctuation, a combining mark or a format character carries it on.</summary>
public static class CSharpNames
{
    /// <summary>Whether a C# name may start with a character.</summary>
    public static bool Starts(char c) =>
        c < 128 ? c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or '_' : IsLetter(CharUnicodeInfo.GetUnicodeCategory(c));

    /// <summary>Whether a character carries a C# name on.</summary>
    public static bool Continues(char c) =>
        c < 128 ? c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_'
            : CharUnicodeInfo.GetUnicodeCategory(c) is var category && (IsLetter(category) || category is UnicodeCategory.DecimalDigitNumber
                or UnicodeCategory.ConnectorPunctuation or UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.Format);

    /// <summary>A name as C# code writes it: one of C#'s reserved words verbatim, after an @ (<c>@class</c>), any other as it is.</summary>
    public static string Written(string name) => Reserved.Contains(name) ? "@" + name : name;

    /// <summary>C#'s reserved words, as Roslyn's SyntaxFacts lists them, which a name takes an @ to be written as.</summary>
    private static readonly HashSet<string> Reserved = new(StringComparer.Ordinal)
    {
        "bool", "byte", "sbyte", "short", "ushort", "int", "uint", "long", "ulong", "double", "float", "decimal", "string", "char", "void",
        "object", "typeof", "sizeof", "null", "true", "false", "if", "else", "while", "for", "foreach", "do", "switch", "case", "default", "try",
        "catch", "finally", "lock", "goto", "break", "continue", "return", "throw", "public", "private", "internal", "protected", "static",
        "readonly", "sealed", "const", "fixed", "stackalloc", "volatile", "new", "override", "abstract", "virtual", "event", "extern", "ref",
        "out", "in", "is", "as", "params", "__arglist", "__makeref", "__reftype", "__refvalue", "this", "base", "namespace", "using", "class",
        "struct", "interface", "enum", "delegate", "checked", "unchecked", "unsafe", "operator", "implicit", "explicit",
    };

    private static bool IsLetter(UnicodeCategory category) => category is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter
        or UnicodeCategory.TitlecaseLetter or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter or UnicodeCategory.LetterNumber;
}
