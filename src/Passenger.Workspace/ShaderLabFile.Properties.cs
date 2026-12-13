using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>A Properties block's properties and a Tags block's pairs, read as ShaderLab writes them.</summary>
public sealed partial class ShaderLabFile
{
    private static readonly string[] Numeric = ["Float", "Int", "Integer", "Range"];

    private static readonly string[] Tuples = ["Color", "Vector"];

    /// <summary>A Properties block read to its closing brace: each property in turn.</summary>
    private void PropertiesBody(ShaderLabBlock block, Token word, int open)
    {
        int index = bodies.Count;
        bodies.Add((ShaderLabPlace.Properties, open, text.Length));
        while (!AtEnd && Peek.Kind != Kind.Close)
        {
            Property(block);
        }
        if (AtEnd)
        {
            NeverClosed(word);
            block.End = text.Length;
            return;
        }
        Token close = tokens[at++];
        bodies[index] = (ShaderLabPlace.Properties, open, close.Start);
        block.End = close.End;
    }

    /// <summary>A property, <c>[Attribute] _Name ("Shown name", Type) = default</c>: one written otherwise said, and the rest
    /// of the line it went wrong on passed over.</summary>
    private void Property(ShaderLabBlock block)
    {
        while (Is(Kind.LeftBracket))
        {
            Grouped();
        }
        if (AtEnd || Peek.Kind == Kind.Close)
        {
            return;
        }
        Token name = Peek;
        if (name.Kind != Kind.Word)
        {
            at++;
            Malformed(name, name);
            return;
        }
        at++;
        if (!Expect(Kind.LeftParen) || !Expect(Kind.String) || !Expect(Kind.Comma) || !Is(Kind.Word))
        {
            Malformed(name, AtEnd ? tokens[^1] : Peek);
            return;
        }
        Token type = tokens[at++];
        string typed = TextOf(type);
        int typeEnd = type.End;
        if (typed.Equals("Range", StringComparison.OrdinalIgnoreCase))
        {
            if (!Expect(Kind.LeftParen) || !Expect(Kind.Number) || !Expect(Kind.Comma) || !Expect(Kind.Number) || !Expect(Kind.RightParen))
            {
                Malformed(name, AtEnd ? tokens[^1] : Peek);
                return;
            }
            typeEnd = tokens[at - 1].End;
        }
        else if (!ShaderLabCommands.PropertyTypes.Contains(typed, StringComparer.OrdinalIgnoreCase))
        {
            problems.Add(new ShaderLabProblem(type.Start, type.End, ShaderLabWords.PropertyType(type: Words.Code(typed),
                types: Plural.Either([.. ShaderLabCommands.PropertyTypes.Select(Words.Code)]))));
        }
        if (!Expect(Kind.RightParen) || !Expect(Kind.Equals))
        {
            Malformed(name, AtEnd ? tokens[^1] : Peek);
            return;
        }
        if (!Default(typed))
        {
            return;
        }
        block.Properties.Add(new ShaderLabProperty(TextOf(name), text[type.Start..typeEnd], name.Start, tokens[at - 1].End));
    }

    /// <summary>A property's default, as its type writes it: a number, a colour's or vector's numbers in parentheses, or a
    /// texture's name in quotes with its braces; whether it was.</summary>
    private bool Default(string type)
    {
        bool numeric = Numeric.Contains(type, StringComparer.OrdinalIgnoreCase);
        bool tuple = Tuples.Contains(type, StringComparer.OrdinalIgnoreCase);
        bool known = ShaderLabCommands.PropertyTypes.Contains(type, StringComparer.OrdinalIgnoreCase);
        Token first = AtEnd ? tokens[^1] : Peek;
        bool written = !AtEnd && Peek.Kind switch
        {
            Kind.Number => (numeric || !known) && Taken(),
            Kind.LeftParen => (tuple || !known) && Numbers(),
            Kind.String => !numeric && !tuple && Taken() && (!Is(Kind.Open) || Braces()),
            _ => false,
        };
        if (!written)
        {
            string form = numeric ? "1.0" : tuple ? "(1, 1, 1, 1)" : "\"white\" {}";
            problems.Add(new ShaderLabProblem(first.Start, Math.Max(first.End, AtEnd ? first.End : tokens[Math.Max(at - 1, 0)].End),
                ShaderLabWords.DefaultWritten(type: Words.Code(type), form: Words.Code(form))));
            PassLine(first.Line);
        }
        return written;
    }

    private bool Taken()
    {
        at++;
        return true;
    }

    /// <summary>A colour's or vector's numbers: one to four of them, in parentheses, with commas between.</summary>
    private bool Numbers()
    {
        at++;
        int count = 0;
        while (Expect(Kind.Number))
        {
            count++;
            if (!Expect(Kind.Comma))
            {
                break;
            }
        }
        return count is > 0 and <= 4 && Expect(Kind.RightParen);
    }

    /// <summary>A texture's braces after its name, with whatever they hold.</summary>
    private bool Braces()
    {
        int depth = 0;
        while (!AtEnd)
        {
            Token token = tokens[at++];
            depth += token.Kind == Kind.Open ? 1 : token.Kind == Kind.Close ? -1 : 0;
            if (depth == 0)
            {
                return true;
            }
        }
        return false;
    }

    private bool Expect(Kind kind)
    {
        if (!Is(kind))
        {
            return false;
        }
        at++;
        return true;
    }

    /// <summary>A property written wrongly from its name to <paramref name="bad"/>, said, and the rest of that line passed over:
    /// to the token before it where it stands on a later line, the next property's.</summary>
    private void Malformed(Token name, Token bad)
    {
        Token before = tokens[Math.Max(at - 1, 0)];
        int end = bad.Line == name.Line ? Math.Max(bad.End, before.End) : Math.Max(name.End, before.End);
        problems.Add(new ShaderLabProblem(name.Start, end, ShaderLabWords.PropertyWritten(Words.Code("_Name (\"Shown name\", Type) = default"))));
        PassLine(name.Line);
    }

    /// <summary>The tokens left on a line passed over, braces paired, so a brace closing the block is left to it.</summary>
    private void PassLine(int line)
    {
        int depth = 0;
        while (!AtEnd && Peek.Line == line && !(Peek.Kind == Kind.Close && depth == 0))
        {
            depth += Peek.Kind == Kind.Open ? 1 : Peek.Kind == Kind.Close ? -1 : 0;
            at++;
        }
    }

    /// <summary>A Tags block read to its closing brace: each <c>"Key" = "Value"</c>, kept in the block it is written in.</summary>
    private void TagsBody(ShaderLabBlock block, Token word, int open)
    {
        int index = bodies.Count;
        bodies.Add((ShaderLabPlace.Tags, open, text.Length));
        while (!AtEnd && Peek.Kind != Kind.Close)
        {
            Token key = tokens[at++];
            if (key.Kind == Kind.String)
            {
                Tagged(key, string.Empty);
            }
            if (key.Kind == Kind.String && Is(Kind.Equals) && at + 1 < tokens.Count && tokens[at + 1].Kind == Kind.String)
            {
                Token value = tokens[at + 1];
                at += 2;
                string named = text[(key.Start + 1)..(key.End - 1)];
                Tagged(value, named);
                block.Tags.Add((named, text[(value.Start + 1)..Math.Max(value.Start + 1, value.End - 1)]));
                continue;
            }
            problems.Add(new ShaderLabProblem(key.Start, key.End, ShaderLabWords.TagWritten(Words.Code("\"Key\" = \"Value\""))));
        }
        if (AtEnd)
        {
            NeverClosed(word);
            return;
        }
        bodies[index] = (ShaderLabPlace.Tags, open, tokens[at++].Start);
    }

    /// <summary>A string of a Tags block known as a key (an empty <paramref name="key"/>) or as the value of the key named.</summary>
    private void Tagged(Token written, string key)
    {
        int found = strings.FindLastIndex(s => s.Start == written.Start);
        if (found >= 0)
        {
            strings[found] = strings[found] with { Key = key };
        }
    }
}
