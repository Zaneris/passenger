namespace Passenger.Xaml.Dialects;

/// <summary>A string's or character's text in a MAUI expression's code, as its tokens have it, and whether it is an
/// interpolation's format.</summary>
internal readonly record struct MauiLiteral(int Start, int End, bool Format);

/// <summary>How MAUI's source generator reads a call around a place of an expression's code from its text: the argument
/// list a place stands in, the chain of names it is called on, and a member access's chain after a name, each read as
/// the generator's own text scans read them.</summary>
internal static class MauiCallText
{
    /// <summary>Where the first character after white space from a place stands.</summary>
    public static int Skip(string text, int at)
    {
        while (at < text.Length && char.IsWhiteSpace(text[at]))
        {
            at++;
        }
        return at;
    }

    /// <summary>Where the last character before white space back from a place stands; -1 for none.</summary>
    public static int SkipBack(string text, int at)
    {
        while (at >= 0 && char.IsWhiteSpace(text[at]))
        {
            at--;
        }
        return at;
    }

    /// <summary>The first character before a place that is no white space; '\0' at the code's start.</summary>
    public static char Before(string text, int at) => SkipBack(text, at - 1) is >= 0 and int i ? text[i] : '\0';

    /// <summary>The word of letters, digits and '_' ending just before a place, past white space; null for none.</summary>
    public static string? WordBefore(string text, int at)
    {
        int end = SkipBack(text, at - 1);
        if (end < 0 || (!char.IsLetterOrDigit(text[end]) && text[end] != '_'))
        {
            return null;
        }
        int start = end;
        while (start > 0 && (char.IsLetterOrDigit(text[start - 1]) || text[start - 1] == '_'))
        {
            start--;
        }
        return text[start..(end + 1)];
    }

    /// <summary>Whether a word before a bracket makes it no call's.</summary>
    public static bool NoCall(string word) => word is "typeof" or "sizeof" or "default" or "nameof" or "return" or "throw" or "await" or "yield"
        or "case" or "in" or "is" or "as" or "var" or "if" or "while" or "for" or "foreach" or "using" or "lock" or "fixed" or "switch" or "catch"
        or "when" or "checked" or "unchecked" or "else" or "do";

    /// <summary>Whether a character may start what a cast applies to.</summary>
    public static bool StartsCastOperand(char c) => char.IsLetterOrDigit(c) || c is '_' or '(' or '"' or '\'' or '@' or '$' or '!' or '~' or '+' or '-';

    /// <summary>Whether a place is inside a string's text other than a format's.</summary>
    public static bool InText(int at, IReadOnlyList<MauiLiteral> literals) => literals.Any(l => !l.Format && at >= l.Start && at < l.End);

    /// <summary>The bracket of the argument list (or indexer's) a place stands in as an argument: just after it or after a
    /// comma of it, a call's (after a name, generic arguments or a call or indexer) and not an array's creation; null
    /// for none.</summary>
    public static (int Open, bool Indexer)? ArgumentListAt(string code, int at, IReadOnlyList<MauiLiteral> literals)
    {
        int before = SkipBack(code, at - 1);
        if (before < 0 || code[before] is not ('(' or ',' or '['))
        {
            return null;
        }
        (int Open, bool Indexer)? found = code[before] is '(' or '[' ? (before, code[before] == '[') : Opener(code, before, literals);
        if (found is not (int open, bool indexer))
        {
            return null;
        }
        if (indexer)
        {
            char ahead = Before(code, open);
            return (char.IsLetterOrDigit(ahead) || ahead is '_' or ')' or ']') && CalledOn(code, open, true, literals) is not { Created: true } ? found : null;
        }
        if (WordBefore(code, open) is { } word)
        {
            return NoCall(word) ? null : found;
        }
        char preceding = Before(code, open);
        if (preceding is ')' or ']')
        {
            return found;
        }
        return preceding == '>' && AnglesBack(code, SkipBack(code, open - 1)) is int generics && WordBefore(code, generics) is { } generic && !NoCall(generic)
            ? found : null;
    }

    /// <summary>The unclosed bracket a comma at a place stands in, read back past closed ones and strings' text; null where
    /// a brace or a statement's end comes first.</summary>
    private static (int Open, bool Indexer)? Opener(string code, int comma, IReadOnlyList<MauiLiteral> literals)
    {
        (int parentheses, int brackets, int braces) = (0, 0, 0);
        for (int i = comma - 1; i >= 0; i--)
        {
            if (InText(i, literals))
            {
                continue;
            }
            switch (code[i])
            {
                case ')':
                    parentheses++;
                    break;
                case ']':
                    brackets++;
                    break;
                case '}':
                    braces++;
                    break;
                case '(' when parentheses > 0:
                    parentheses--;
                    break;
                case '(' when brackets == 0 && braces == 0:
                    return (i, false);
                case '[' when brackets > 0:
                    brackets--;
                    break;
                case '[' when parentheses == 0 && braces == 0:
                    return (i, true);
                case '{' when braces > 0:
                    braces--;
                    break;
                case '{':
                    return null;
                case ';' when parentheses == 0 && brackets == 0 && braces == 0:
                    return null;
            }
        }
        return null;
    }

    /// <summary>Where generic arguments closed at a place open, past those nested in them; null where a bracket or an
    /// operator shows them none.</summary>
    public static int? AnglesBack(string text, int close)
    {
        if (close < 0 || text[close] != '>')
        {
            return null;
        }
        (int angles, int parentheses, int brackets) = (1, 0, 0);
        for (int i = close - 1; i >= 0; i--)
        {
            switch (text[i])
            {
                case ')':
                    parentheses++;
                    break;
                case '(' when parentheses == 0:
                    return null;
                case '(':
                    parentheses--;
                    break;
                case ']':
                    brackets++;
                    break;
                case '[' when brackets == 0:
                    return null;
                case '[':
                    brackets--;
                    break;
                case '>':
                    angles++;
                    break;
                case '<' when --angles == 0:
                    return parentheses == 0 && brackets == 0 ? i : null;
                case '?' when Skip(text, i + 1) is var next && (next >= text.Length || text[next] is not ('>' or ',' or '[' or ')' or '?')):
                    return null;
                case ';' or '{' or '}' or '=' or '&' or '|':
                    return null;
            }
        }
        return null;
    }

    /// <summary>The chain a call or indexer opened at a place is made on (<c>Helper.Format</c>, <c>local:Helper.Pick&lt;int&gt;</c>,
    /// <c>Items()[]</c>, its calls and indexers written as their brackets alone), and whether it creates an object
    /// (<c>new Thing(</c>); null where no such chain stands before it.</summary>
    public static (string Chain, bool Created)? CalledOn(string code, int open, bool generics, IReadOnlyList<MauiLiteral> literals)
    {
        int i = SkipBack(code, open - 1);
        if (i < 0)
        {
            return null;
        }
        List<string> parts = [];
        bool called = false;
        bool created = false;
        while (i >= 0)
        {
            while (i >= 0 && code[i] is ')' or ']')
            {
                char close = code[i];
                if (GroupBack(code, i, close == ')' ? '(' : '[', close, literals) is not int groupOpen || (i = SkipBack(code, groupOpen - 1)) < 0)
                {
                    return null;
                }
                parts.Add(close == ')' ? "()" : "[]");
                called = true;
            }
            string typeArguments = string.Empty;
            if (generics && code[i] == '>')
            {
                if (AnglesBack(code, i) is not int angles)
                {
                    return null;
                }
                typeArguments = code[angles..(i + 1)];
                if ((i = SkipBack(code, angles - 1)) < 0)
                {
                    return null;
                }
            }
            int end = i;
            while (i >= 0 && (char.IsLetterOrDigit(code[i]) || code[i] == '_'))
            {
                i--;
            }
            int start = i + 1;
            if (start > end)
            {
                return null;
            }
            string name = code[start..(end + 1)];
            parts.Add(name + typeArguments);
            int separator = SkipBack(code, start - 1);
            if (separator < 0)
            {
                if (NoCall(name))
                {
                    return null;
                }
                break;
            }
            if (code[separator] == '.')
            {
                parts.Add(".");
                i = SkipBack(code, separator - 1);
                continue;
            }
            if (code[separator] == ':')
            {
                if (separator > 0 && code[separator - 1] == ':')
                {
                    parts.Add("::");
                    i = SkipBack(code, separator - 2);
                    continue;
                }
                if (WordBefore(code, separator) is not { } prefix)
                {
                    return null;
                }
                int prefixStart = SkipBack(code, separator - 1) - (prefix.Length - 1);
                if (prefixStart < 0)
                {
                    return null;
                }
                parts.Add(":");
                parts.Add(prefix);
                created = !called && SkipBack(code, prefixStart - 1) >= 0 && NewBefore(code, prefixStart);
                break;
            }
            if (NoCall(name))
            {
                return null;
            }
            created = !called && NewBefore(code, start);
            break;
        }
        parts.Reverse();
        string chain = string.Concat(parts);
        return (chain, created || chain == "new");
    }

    /// <summary>Where a bracket closed at a place opens, past nested ones and strings' text; null where a statement's end
    /// comes first.</summary>
    private static int? GroupBack(string code, int close, char opening, char closing, IReadOnlyList<MauiLiteral> literals)
    {
        int depth = 1;
        for (int i = close - 1; i >= 0; i--)
        {
            if (InText(i, literals))
            {
                continue;
            }
            if (code[i] == closing)
            {
                depth++;
            }
            else if (code[i] == opening && --depth == 0)
            {
                return i;
            }
            else if (code[i] == ';')
            {
                return null;
            }
        }
        return null;
    }

    /// <summary>Whether <c>new</c> stands just before a place, not after a member access's dot.</summary>
    private static bool NewBefore(string code, int at)
    {
        if (WordBefore(code, at) != "new")
        {
            return false;
        }
        int previous = SkipBack(code, SkipBack(code, at - 1) - 3);
        return previous < 0 || code[previous] != '.';
    }

    /// <summary>Where a chain's last dot outside generic arguments stands; -1 for none.</summary>
    public static int LastDot(string chain)
    {
        int angles = 0;
        for (int i = chain.Length - 1; i >= 0; i--)
        {
            switch (chain[i])
            {
                case '>':
                    angles++;
                    break;
                case '<' when angles > 0:
                    angles--;
                    break;
                case '.' when angles == 0:
                    return i;
            }
        }
        return -1;
    }

    /// <summary>A chain's parts between its dots outside generic arguments.</summary>
    public static List<string> Parts(string chain)
    {
        List<string> parts = [];
        int start = 0;
        int angles = 0;
        for (int i = 0; i < chain.Length; i++)
        {
            switch (chain[i])
            {
                case '<':
                    angles++;
                    break;
                case '>' when angles > 0:
                    angles--;
                    break;
                case '.' when angles == 0:
                    parts.Add(chain[start..i]);
                    start = i + 1;
                    break;
            }
        }
        parts.Add(chain[start..]);
        return parts;
    }

    /// <summary>The member access chain starting at a place (<c>Helper.Pick&lt;int&gt;(…).Name</c>), each part its name, its
    /// generic arguments and its calls and indexers as their brackets alone; it ends where no dot follows a part, or a
    /// range's two do.</summary>
    public static List<string> AccessChain(string code, int at, IReadOnlyList<MauiLiteral> literals)
    {
        List<string> parts = [];
        int i = at;
        while (ChainPart(code, ref i, literals) is { } part)
        {
            parts.Add(part);
            int after = Skip(code, i);
            if (after >= code.Length || code[after] != '.' || (after + 1 < code.Length && code[after + 1] == '.') || (after > 0 && code[after - 1] == '.'))
            {
                break;
            }
            i = Skip(code, after + 1);
        }
        return parts;
    }

    /// <summary>One part of a member access chain at a place, which it moves past; null where no name starts there.</summary>
    private static string? ChainPart(string code, ref int i, IReadOnlyList<MauiLiteral> literals)
    {
        if (i >= code.Length || (!char.IsLetter(code[i]) && code[i] != '_'))
        {
            return null;
        }
        int start = i;
        while (i < code.Length && (char.IsLetterOrDigit(code[i]) || code[i] == '_'))
        {
            i++;
        }
        System.Text.StringBuilder part = new(code[start..i]);
        int after = Skip(code, i);
        if (after < code.Length && code[after] == '<' && Closing(code, after, '<', '>', literals, typeArguments: true) is int angle)
        {
            part.Append(code, after, angle - after + 1);
            i = angle + 1;
        }
        while (true)
        {
            int next = Skip(code, i);
            if (next >= code.Length || code[next] is not ('(' or '[') || Closing(code, next, code[next], code[next] == '(' ? ')' : ']', literals, false) is not int close)
            {
                return part.ToString();
            }
            part.Append(code[next] == '(' ? "()" : "[]");
            i = close + 1;
        }
    }

    /// <summary>Where a bracket opened at a place closes, past nested ones and strings' text; generic arguments past their
    /// parentheses and brackets, refused at a statement's end, a brace, '=', '&amp;' or '|'. Null for none.</summary>
    private static int? Closing(string code, int open, char opening, char closing, IReadOnlyList<MauiLiteral> literals, bool typeArguments)
    {
        (int depth, int parentheses, int brackets) = (0, 0, 0);
        for (int i = open; i < code.Length; i++)
        {
            if (InText(i, literals))
            {
                continue;
            }
            char c = code[i];
            bool inner = parentheses > 0 || brackets > 0;
            if (typeArguments && c is '(' or ')' or '[' or ']')
            {
                parentheses += c == '(' ? 1 : c == ')' && parentheses > 0 ? -1 : 0;
                brackets += c == '[' ? 1 : c == ']' && brackets > 0 ? -1 : 0;
            }
            else if (c == opening && !inner)
            {
                depth++;
            }
            else if (c == closing && !inner && --depth == 0)
            {
                return i;
            }
            else if (typeArguments && !inner && c is ';' or '{' or '}' or '=' or '&' or '|')
            {
                return null;
            }
        }
        return null;
    }

    /// <summary>A chain's part read: its name, how many generic arguments it gives, and its calls and indexers in turn.</summary>
    public static (string Name, int Arity, List<string> Suffixes) Part(string part)
    {
        int i = 0;
        while (i < part.Length && (char.IsLetterOrDigit(part[i]) || part[i] == '_'))
        {
            i++;
        }
        string name = part[..i];
        int arity = 0;
        if (i < part.Length && part[i] == '<')
        {
            (int angles, int parentheses, int brackets, int commas) = (0, 0, 0, 0);
            bool given = false;
            for (; i < part.Length; i++)
            {
                char c = part[i];
                if (c == '<')
                {
                    angles++;
                }
                else if (c == '>')
                {
                    if (--angles == 0)
                    {
                        i++;
                        break;
                    }
                }
                else if (angles >= 1)
                {
                    if (c == '(')
                    {
                        parentheses++;
                    }
                    else if (c == ')' && parentheses > 0)
                    {
                        parentheses--;
                    }
                    else if (c == '[')
                    {
                        brackets++;
                    }
                    else if (c == ']' && brackets > 0)
                    {
                        brackets--;
                    }
                    else if (c == ',' && angles == 1 && parentheses == 0 && brackets == 0)
                    {
                        commas++;
                    }
                    else if (!char.IsWhiteSpace(c))
                    {
                        given = true;
                    }
                }
            }
            arity = given || commas > 0 ? commas + 1 : 0;
        }
        List<string> suffixes = [];
        while (i + 1 < part.Length && part.Substring(i, 2) is "()" or "[]")
        {
            suffixes.Add(part.Substring(i, 2));
            i += 2;
        }
        return (name, arity, suffixes);
    }
}
