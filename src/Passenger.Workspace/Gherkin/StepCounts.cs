using System.Text.RegularExpressions;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Workspace.Gherkin;

/// <summary>A step definition's parameters counted against the arguments a step gives it, as Reqnroll counts them: a regular
/// expression's groups that captured, then the step's doc string or table. The words a step bound to a definition taking
/// another count is marked with (<see cref="Fails"/>), and the regular expressions' definitions whose expression alone shows
/// that their steps' arguments are not as many (<see cref="Miscounted"/>), which their C# files mark in the same words.</summary>
public static partial class StepCounts
{
    /// <summary>Why a definition does not take a step's <paramref name="given"/> arguments: it takes more or fewer.</summary>
    public static Words Said(StepBinding binding, int given) => StepWords.TakesParameters(Words.Verbatim(binding.Shown), binding.Parameters.Count, given);

    /// <summary>Why a run fails at a step it binds to a definition taking other than the step's <paramref name="given"/> arguments.</summary>
    public static Words Fails(StepBinding binding, int given) => StepWords.RunFailsThere(Said(binding, given));

    /// <summary>Why a run fails at each step a regular expression's definition binds, in a step's words, the step giving what
    /// the expression captures: it takes fewer parameters than every match captures, or more than the most it captures but
    /// for one last of a type a doc string or table is given as (not one Reqnroll makes from text alone, a number or a date).
    /// Null for a count some step gives, an expression not read whole, a definition Reqnroll refuses otherwise, and a Cucumber
    /// Expression's or a method name's.</summary>
    public static Words? Miscounted(StepBinding binding)
    {
        if (binding.Error is not null || binding.Expression is not { } expression || (binding.CucumberExpression ?? StepExpressions.IsCucumberExpression(expression))
            || CapturesOf(StepExpressions.WholeText(expression)) is not (int always, int most))
        {
            return null;
        }
        IReadOnlyList<StepParameter> parameters = binding.Parameters;
        if (parameters.Count < always)
        {
            return Fails(binding, always);
        }
        bool trailing = parameters.Count == most + 1 && !StepConversions.MadeFromText(parameters[^1]);
        return parameters.Count > most && !trailing ? Fails(binding, most) : null;
    }

    /// <summary>How many groups a regular expression captures in every match and at most: a group under a quantifier that
    /// allows none, in one branch of an alternation or in a negative lookaround is not captured in every match. Null for one
    /// .NET refuses, and one whose groups are not all read here (a conditional, a name given twice, explicit capture or
    /// white space ignored by an inline option), as their count is not known.</summary>
    public static (int Always, int Most)? CapturesOf(string pattern)
    {
        int groups;
        try
        {
            groups = new Regex(pattern, RegexOptions.CultureInvariant, TextSearch.Apart).GetGroupNumbers().Length - 1;
        }
        catch (ArgumentException)
        {
            return null;
        }
        return Scanned(pattern) is { } scanned && scanned.Most == groups ? scanned : null;
    }

    /// <summary>The groups of a pattern .NET reads, counted by reading its text; null where it holds what this does not read.</summary>
    private static (int Always, int Most)? Scanned(string pattern)
    {
        Stack<OpenGroup> open = new();
        open.Push(new OpenGroup(Captures: false, Negative: false));
        for (int i = 0; i < pattern.Length; i++)
        {
            switch (pattern[i])
            {
                case '\\':
                    i++;
                    break;
                case '[':
                    i = ClassEnd(pattern, i);
                    break;
                case '|':
                    open.Peek().Split = true;
                    break;
                case '(':
                    if (Opened(pattern, ref i) is not { } group)
                    {
                        return null;
                    }
                    if (group is { Captures: false, Negative: false, Inline: true })
                    {
                        continue;
                    }
                    open.Push(group);
                    break;
                case ')':
                    if (open.Count < 2)
                    {
                        return null;
                    }
                    OpenGroup closed = open.Pop();
                    int within = closed.Within + (closed.Captures ? 1 : 0);
                    int optional = closed.Split ? closed.Within : closed.Optional;
                    if (closed.Negative || AllowsNone(pattern, i + 1))
                    {
                        optional = within;
                    }
                    open.Peek().Within += within;
                    open.Peek().Optional += optional;
                    break;
            }
        }
        if (open.Count != 1)
        {
            return null;
        }
        OpenGroup whole = open.Pop();
        int most = whole.Within;
        return (most - (whole.Split ? most : whole.Optional), most);
    }

    /// <summary>The group a '(' at <paramref name="at"/> opens, <paramref name="at"/> left on the last character read of its
    /// opening; an inline option's or a comment's, which open none, as <see cref="OpenGroup.Inline"/>; null for what is not read.</summary>
    private static OpenGroup? Opened(string pattern, ref int at)
    {
        if (at + 1 >= pattern.Length || pattern[at + 1] != '?')
        {
            return new OpenGroup(Captures: true, Negative: false);
        }
        at++;
        char kind = at + 1 < pattern.Length ? pattern[at + 1] : '\0';
        switch (kind)
        {
            case ':' or '=' or '>':
                at++;
                return new OpenGroup(Captures: false, Negative: false);
            case '!':
                at++;
                return new OpenGroup(Captures: false, Negative: true);
            case '\'':
                return new OpenGroup(Captures: true, Negative: false);
            case '<':
                char after = at + 2 < pattern.Length ? pattern[at + 2] : '\0';
                return after switch
                {
                    '=' => new OpenGroup(Captures: false, Negative: false),
                    '!' => new OpenGroup(Captures: false, Negative: true),
                    _ => new OpenGroup(Captures: true, Negative: false),
                };
            case '#':
                int end = pattern.IndexOf(')', at);
                if (end < 0)
                {
                    return null;
                }
                at = end;
                return new OpenGroup(Captures: false, Negative: false) { Inline = true };
        }
        int option = at + 1;
        while (option < pattern.Length && pattern[option] is 'i' or 'm' or 's' or '-')
        {
            option++;
        }
        if (option >= pattern.Length || pattern[option] is not (':' or ')'))
        {
            return null;
        }
        at = option;
        return new OpenGroup(Captures: false, Negative: false) { Inline = pattern[option] == ')' };
    }

    /// <summary>Where a character class opening at <paramref name="at"/> ends: its last ']', a class subtracted inside it read through.</summary>
    private static int ClassEnd(string pattern, int at)
    {
        int depth = 1;
        int i = at + 1;
        if (i < pattern.Length && pattern[i] == '^')
        {
            i++;
        }
        if (i < pattern.Length && pattern[i] == ']')
        {
            i++;
        }
        for (; i < pattern.Length; i++)
        {
            if (pattern[i] == '\\')
            {
                i++;
            }
            else if (pattern[i] == '[' && pattern[i - 1] == '-')
            {
                depth++;
            }
            else if (pattern[i] == ']' && --depth == 0)
            {
                return i;
            }
        }
        return pattern.Length;
    }

    /// <summary>Whether the quantifier at <paramref name="at"/>, if one is there, lets what it follows match none.</summary>
    private static bool AllowsNone(string pattern, int at) =>
        at < pattern.Length && (pattern[at] is '?' or '*' || pattern[at] == '{' && LeastNone().IsMatch(pattern.AsSpan(at)));

    /// <summary>A group being read: whether it captures itself, whether it is a negative lookaround, the groups captured
    /// inside it and how many of those not in every match, and whether an alternation splits it.</summary>
    private sealed record OpenGroup(bool Captures, bool Negative)
    {
        public bool Inline { get; init; }

        public int Within { get; set; }

        public int Optional { get; set; }

        public bool Split { get; set; }
    }

    [GeneratedRegex(@"^\{0+(?:,\d*)?\}")]
    private static partial Regex LeastNone();
}
