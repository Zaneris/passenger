using Passenger.Core;
using Passenger.Text;

namespace Passenger.Workspace;

/// <summary>The reading itself: the text cut into tokens, programs and comments passed over, then each block read by the
/// commands its place takes.</summary>
public sealed partial class ShaderLabFile
{
    private enum Kind
    {
        Word,
        Number,
        String,
        Open,
        Close,
        LeftParen,
        RightParen,
        LeftBracket,
        RightBracket,
        Comma,
        Equals,
        Program,
        Other,
    }

    /// <summary>A token's kind, where it starts and ends, and the line it starts on.</summary>
    private readonly record struct Token(Kind Kind, int Start, int End, int Line);

    private void Tokenize()
    {
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (c == '\n')
            {
                lineStarts.Add(i + 1);
                i++;
            }
            else if (char.IsWhiteSpace(c))
            {
                i++;
            }
            else if (c == '/' && i + 1 < text.Length && text[i + 1] is '/' or '*')
            {
                int end = text[i + 1] == '/' ? TextNavigation.LineEnd(text, i) : Ended(text.IndexOf("*/", i + 2, StringComparison.Ordinal), 2);
                comments.Add((i, end));
                i = Lines(i, end);
            }
            else if (c == '"')
            {
                int close = text.IndexOfAny(['"', '\n'], i + 1);
                bool closed = close >= 0 && text[close] == '"';
                int end = closed ? close + 1 : close < 0 ? text.Length : close;
                if (!closed)
                {
                    Say(i, end, ShaderLabWords.StringNeverClosed);
                }
                Add(Kind.String, i, end);
                strings.Add((i, end, closed, null));
                i = end;
            }
            else if (IsWordChar(c) || c is '-' or '.' && StartsNumber(i + 1))
            {
                i = Word(i);
            }
            else
            {
                Add(c switch
                {
                    '{' => Kind.Open,
                    '}' => Kind.Close,
                    '(' => Kind.LeftParen,
                    ')' => Kind.RightParen,
                    '[' => Kind.LeftBracket,
                    ']' => Kind.RightBracket,
                    ',' => Kind.Comma,
                    '=' => Kind.Equals,
                    _ => Kind.Other,
                }, i, i + 1);
                i++;
            }
        }
    }

    /// <summary>Whether a number's digits, or its point and digits, start at an offset, after a sign or a point.</summary>
    private bool StartsNumber(int at) =>
        at < text.Length && (char.IsAsciiDigit(text[at]) || text[at] == '.' && at + 1 < text.Length && char.IsAsciiDigit(text[at + 1]));

    /// <summary>A word or number from <paramref name="start"/> (a number running into letters, 2D, a word), or a program
    /// passed over to its last word; where it ends.</summary>
    private int Word(int start)
    {
        int end = start + 1;
        while (end < text.Length && (IsWordChar(text[end]) || text[end] == '.' && end + 1 < text.Length && char.IsAsciiDigit(text[end + 1])))
        {
            end++;
        }
        bool number = double.TryParse(text.AsSpan(start, end - start), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _);
        string word = text[start..end];
        if (!number && ShaderLabCommands.EndOf(word) is { } last)
        {
            int found = start;
            do
            {
                found = text.IndexOf(last, found + 1, StringComparison.Ordinal);
            }
            while (found >= 0 && (IsWordChar(text[found - 1]) || found + last.Length < text.Length && IsWordChar(text[found + last.Length])));
            int ends = found < 0 ? text.Length : found + last.Length;
            programs.Add(new ShaderLabProgram(word, start, ends, found >= 0));
            if (found < 0)
            {
                Say(start, end, ShaderLabWords.ProgramNeverEnded(start: Words.Code(word), end: Words.Code(last)));
            }
            Add(Kind.Program, start, ends);
            return Lines(start, ends);
        }
        Add(number ? Kind.Number : Kind.Word, start, end);
        return end;
    }

    /// <summary>The lines a stretch passed over starts; where it ends.</summary>
    private int Lines(int start, int end)
    {
        for (int i = start; i < end; i++)
        {
            if (text[i] == '\n')
            {
                lineStarts.Add(i + 1);
            }
        }
        return end;
    }

    private int Ended(int found, int length) => found < 0 ? text.Length : found + length;

    private void Add(Kind kind, int start, int end) => tokens.Add(new Token(kind, start, end, lineStarts.Count - 1));

    private bool AtEnd => at >= tokens.Count;

    private Token Peek => tokens[at];

    private string TextOf(Token token) => text[token.Start..token.End];

    private bool Is(Kind kind) => !AtEnd && Peek.Kind == kind;

    private void ReadTop()
    {
        while (!AtEnd)
        {
            Token token = tokens[at++];
            if (token.Kind == Kind.Word && TextOf(token).Equals("Shader", StringComparison.OrdinalIgnoreCase))
            {
                Command(ShaderLabCommands.All[0], token, ShaderLabPlace.Top, Root);
            }
            else if (token.Kind == Kind.Close)
            {
                Say(token.Start, token.End, ShaderLabWords.ClosesNothing);
            }
            else if (token.Kind is Kind.Word or Kind.Program)
            {
                string word = TextOf(token)[..(token.Kind == Kind.Program ? WordAt(token.Start) - token.Start : token.End - token.Start)];
                if (ShaderLabCommands.Named(word) is { } known)
                {
                    Say(token.Start, token.Start + word.Length, ShaderLabWords.OutsideShader(Words.Code(word)));
                    Command(known, token, ShaderLabPlace.Top, Root);
                }
                else
                {
                    Unknown(token, ShaderLabPlace.Top);
                }
            }
        }
    }

    /// <summary>Reads a block's commands to its closing brace; false where the file ended first, which is said once.</summary>
    private void Body(ShaderLabPlace place, ShaderLabBlock block, Token word, int open)
    {
        int index = bodies.Count;
        bodies.Add((place, open, text.Length));
        while (!AtEnd && Peek.Kind != Kind.Close)
        {
            Token token = tokens[at++];
            if (token.Kind is Kind.Word or Kind.Program)
            {
                string name = token.Kind == Kind.Program ? text[token.Start..WordAt(token.Start)] : TextOf(token);
                if (ShaderLabCommands.In(name, place) is { } command)
                {
                    Command(command, token, place, block);
                }
                else if (ShaderLabCommands.Named(name) is { } elsewhere)
                {
                    Say(token.Start, token.Start + name.Length, elsewhere.Places == ShaderLabPlace.Top
                        ? ShaderLabWords.ShaderAtTop
                        : ShaderLabWords.Misplaced(name: Words.Code(elsewhere.Name), places: PlacesOf(elsewhere.Places), block: Words.Code(ShaderLabCommands.BlocksOf(place).FirstOrDefault() ?? "Shader")));
                    Command(elsewhere, token, place, block);
                }
                else
                {
                    Unknown(token, place);
                }
            }
            else if (token.Kind == Kind.Open)
            {
                at--;
                SkipBlock(word);
            }
        }
        if (AtEnd)
        {
            NeverClosed(word);
            block.End = text.Length;
            return;
        }
        Token close = tokens[at++];
        bodies[index] = (place, open, close.Start);
        block.End = close.End;
    }

    /// <summary>A problem said where it stands, one a line: the first of its line, as one mistake brings others after it.</summary>
    private void Say(int start, int end, Words said)
    {
        int line = LineOf(start);
        int on = problems.FindIndex(p => LineOf(p.Start) == line);
        if (on < 0)
        {
            problems.Add(new ShaderLabProblem(start, end, said));
        }
        else if (start < problems[on].Start)
        {
            problems[on] = new ShaderLabProblem(start, end, said);
        }
    }

    /// <summary>A block the file ends inside, said once at its word: not where a program never ended took the rest of the file,
    /// which that program's mark says.</summary>
    private void NeverClosed(Token word)
    {
        if (!unclosedTold && programs.All(p => p.Ended))
        {
            unclosedTold = true;
            Say(word.Start, WordAt(word.Start), ShaderLabWords.NeverClosed(Words.Code(text[word.Start..WordAt(word.Start)])));
        }
    }

    /// <summary>Where the word starting at an offset ends.</summary>
    private int WordAt(int start)
    {
        int end = start;
        while (end < text.Length && IsWordChar(text[end]))
        {
            end++;
        }
        return end;
    }

    /// <summary>A command's values read after its word, as its shape reads them, in a place of the file.</summary>
    private void Command(ShaderLabCommand command, Token word, ShaderLabPlace place, ShaderLabBlock block)
    {
        Run run = new(command, word.Kind == Kind.Program ? WordAt(word.Start) : word.End) { ArgumentsEnd = word.End };
        runs.Add(run);
        switch (command.Shape)
        {
            case ShaderLabShape.Program:
                return;
            case ShaderLabShape.Named:
                if (Is(Kind.String))
                {
                    block = Opened(block, command, word, TextOf(Peek)[1..^1]);
                    at++;
                }
                else
                {
                    Written(command, word);
                    block = Opened(block, command, word, null);
                }
                Block(command, word, block, place);
                return;
            case ShaderLabShape.Block:
                Block(command, word, command.Inner is ShaderLabPlace.Properties or ShaderLabPlace.SubShader or ShaderLabPlace.Pass or ShaderLabPlace.Category
                    ? Opened(block, command, word, null) : block, place);
                return;
            case ShaderLabShape.Unread:
                Values(run, place, word, _ => true);
                if (Is(Kind.Open))
                {
                    SkipBlock(word);
                }
                return;
            case ShaderLabShape.Values:
                Counted(run, place, word);
                return;
            case ShaderLabShape.Fitting:
                List<Token> taken = [];
                if (Values(run, place, word, token => token.Kind is Kind.Number or Kind.Comma or Kind.LeftBracket
                    || token.Kind == Kind.Word && command.Takes(TextOf(token)), taken) == 0)
                {
                    Takes(command, word);
                }
                else if (!Grouped(command, taken))
                {
                    Say(word.Start, run.ArgumentsEnd, command.GroupsSaid?.Invoke(Words.Code(command.Name)) ?? WrittenWords(command));
                }
                return;
            case ShaderLabShape.Number:
                Shaped(run, place, word, [Kind.Number]);
                return;
            case ShaderLabShape.Strings:
                if (Shaped(run, place, word, [.. Enumerable.Repeat(Kind.String, command.Count)]) && command.Name.Equals("Name", StringComparison.OrdinalIgnoreCase))
                {
                    block.Title = text[(tokens[at - 1].Start + 1)..(tokens[at - 1].End - 1)];
                }
                return;
            case ShaderLabShape.Dependency:
                Shaped(run, place, word, [Kind.String, Kind.Equals, Kind.String]);
                return;
            case ShaderLabShape.Fallback:
                if (!AtEnd && Peek.Line == word.Line && (Peek.Kind == Kind.String || Peek.Kind == Kind.Word && TextOf(Peek).Equals("Off", StringComparison.OrdinalIgnoreCase)))
                {
                    run.Values.Add(Peek.Start);
                    run.ArgumentsEnd = Peek.End;
                    at++;
                }
                else
                {
                    Written(command, word);
                }
                return;
        }
    }

    /// <summary>A block the outline shows, opened under the block it stands in.</summary>
    private static ShaderLabBlock Opened(ShaderLabBlock parent, ShaderLabCommand command, Token word, string? title)
    {
        ShaderLabBlock block = new(command.Name, word.Start) { Title = title };
        parent.Blocks.Add(block);
        return block;
    }

    /// <summary>A command's block, its opening brace on its line or the next: read in the command's place, its properties or tags
    /// read as such, else passed over.</summary>
    private void Block(ShaderLabCommand command, Token word, ShaderLabBlock block, ShaderLabPlace place)
    {
        if (!Is(Kind.Open))
        {
            Written(command, word);
            return;
        }
        int open = tokens[at++].End;
        switch (command.Inner)
        {
            case ShaderLabPlace.Properties:
                PropertiesBody(block, word, open, place);
                break;
            case ShaderLabPlace.Tags:
                TagsBody(block, word, open, place);
                break;
            default:
                Body(command.Inner, block, word, open);
                break;
        }
    }

    /// <summary>Values of a command that takes so many: each taken whatever it is, those it does not take said.</summary>
    private void Counted(Run run, ShaderLabPlace place, Token word)
    {
        int taken = 0;
        Token last = word;
        while (taken < run.Command.Count && Value(place, last) is { } value)
        {
            last = value;
            run.Values.Add(value.Start);
            run.ArgumentsEnd = tokens[at - 1].End;
            if (!(value.Kind == Kind.LeftBracket || value.Kind == Kind.Word && run.Command.Takes(TextOf(value))))
            {
                Say(value.Start, tokens[at - 1].End, TakesWords(run.Command));
            }
            taken++;
        }
        if (taken == 0)
        {
            Takes(run.Command, word);
        }
    }

    /// <summary>Values that fit a command, on its line or after a comma ending one: each that <paramref name="fits"/> taken,
    /// any other word not the place's said as one it does not take; how many it took.</summary>
    private int Values(Run run, ShaderLabPlace place, Token word, Func<Token, bool> fits, List<Token>? values = null)
    {
        int taken = 0;
        Token last = word;
        while (Value(place, last) is { } value)
        {
            if (!fits(value))
            {
                Say(value.Start, tokens[at - 1].End, TakesWords(run.Command));
            }
            run.Values.Add(value.Start);
            run.ArgumentsEnd = tokens[at - 1].End;
            last = tokens[at - 1];
            taken++;
            values?.Add(value);
        }
        return taken;
    }

    /// <summary>Whether a command's values, its commas between them, make the groups it takes (Blend's two factors, once or
    /// twice): a render target's number first where it takes one, and its one value alone (Off) where it has one.</summary>
    private bool Grouped(ShaderLabCommand command, List<Token> values)
    {
        if (command.PerGroup == 0)
        {
            return true;
        }
        List<List<Token>> groups = [[]];
        foreach (Token value in values)
        {
            if (value.Kind == Kind.Comma)
            {
                groups.Add([]);
            }
            else
            {
                groups[^1].Add(value);
            }
        }
        if (command.Targeted && groups[0] is [{ Kind: Kind.Number }, _, ..])
        {
            groups[0].RemoveAt(0);
        }
        if (command.Alone is { } alone && groups is [[{ Kind: Kind.Word } only]] && TextOf(only).Equals(alone, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        return groups.Count >= command.LeastGroups && groups.Count <= command.MostGroups && groups.All(g => g.Count == command.PerGroup);
    }

    /// <summary>The values of a command written in one shape, kind by kind, on its line; whether they were.</summary>
    private bool Shaped(Run run, ShaderLabPlace place, Token word, Kind[] shape)
    {
        foreach (Kind kind in shape)
        {
            if (AtEnd || Peek.Line != tokens[at - 1].Line || Peek.Kind != kind && !(kind == Kind.Number && Peek.Kind == Kind.LeftBracket))
            {
                Written(run.Command, AtEnd || Peek.Line != tokens[at - 1].Line ? word : Peek);
                Values(run, place, word, _ => true);
                return false;
            }
            run.Values.Add(Peek.Start);
            if (Peek.Kind == Kind.LeftBracket)
            {
                Grouped();
            }
            else
            {
                at++;
            }
            run.ArgumentsEnd = tokens[at - 1].End;
        }
        return true;
    }

    /// <summary>The next value of a command whose last token is <paramref name="last"/>: on its line, or after a comma; a word
    /// the place takes as a command, a brace or a program ends them. A bracket's or parenthesis's group is one value.</summary>
    private Token? Value(ShaderLabPlace place, Token last)
    {
        if (AtEnd || Peek.Line != last.Line && last.Kind != Kind.Comma || Peek.Kind is Kind.Open or Kind.Close or Kind.Program
            || Peek.Kind == Kind.Word && ShaderLabCommands.In(TextOf(Peek), place) is not null)
        {
            return null;
        }
        Token value = Peek;
        if (value.Kind is Kind.LeftBracket or Kind.LeftParen)
        {
            Grouped();
        }
        else
        {
            at++;
        }
        return value;
    }

    /// <summary>A bracket's or parenthesis's group passed over to its closing one, on its line.</summary>
    private void Grouped()
    {
        Kind close = Peek.Kind == Kind.LeftBracket ? Kind.RightBracket : Kind.RightParen;
        int line = Peek.Line;
        at++;
        while (!AtEnd && Peek.Line == line && Peek.Kind is not (Kind.Open or Kind.Close))
        {
            if (tokens[at++].Kind == close)
            {
                return;
            }
        }
    }

    /// <summary>A block passed over to its closing brace, the braces inside it paired; one never closed said at the word
    /// that opened it.</summary>
    private void SkipBlock(Token owner)
    {
        int depth = 0;
        while (!AtEnd)
        {
            Token token = tokens[at++];
            depth += token.Kind == Kind.Open ? 1 : token.Kind == Kind.Close ? -1 : 0;
            if (depth == 0)
            {
                return;
            }
        }
        NeverClosed(owner);
    }

    /// <summary>A word ShaderLab has no command of, said, and what follows it on its line and the block after it passed over.</summary>
    private void Unknown(Token word, ShaderLabPlace place)
    {
        Say(word.Start, word.End, ShaderLabWords.Unknown(Words.Code(TextOf(word))));
        Token last = word;
        while (Value(place, last) is { } value)
        {
            last = tokens[at - 1];
        }
        if (Is(Kind.Open))
        {
            SkipBlock(word);
        }
    }

    private void Written(ShaderLabCommand command, Token at) => Say(at.Start, at.End, WrittenWords(command));

    private static Words WrittenWords(ShaderLabCommand command) => ShaderLabWords.CommandWritten(command: Words.Code(command.Name), form: Words.Code(command.Form));

    private void Takes(ShaderLabCommand command, Token word) => Say(word.Start, word.End, TakesWords(command));

    private static Words TakesWords(ShaderLabCommand command) =>
        command.Values.Count == 0
            ? WrittenWords(command)
            : ShaderLabWords.Takes(command: Words.Code(command.Name), values: Plural.Either([.. command.Values.Select(Words.Code)]));

    /// <summary>The blocks a command stands in, as a choice of their names.</summary>
    private static Words PlacesOf(ShaderLabPlace places) => Plural.Either([.. ShaderLabCommands.BlocksOf(places).Select(Words.Code)]);
}
