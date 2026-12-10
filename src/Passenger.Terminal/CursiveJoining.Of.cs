using System.Globalization;
using Passenger.Core;

namespace Passenger.Terminal;

/// <summary>How a character joins the letters beside it in a cursive script (Unicode's Joining_Type): to the letter
/// before it alone (<see cref="Right"/>, as it stands in a script read right to left), to the one after it alone, to
/// both, to neither, by making its neighbours join as a letter would, or not at all, as a mark the join passes over.</summary>
public enum Joining
{
    None,
    Transparent,
    Right,
    Left,
    Dual,
    Causing,
}

public static partial class CursiveJoining
{
    /// <summary>A character's joining type: the listed one, else transparent for a mark or a format character.</summary>
    public static Joining Of(int rune)
    {
        if (Within(Ranges, rune) is int range and >= 0)
        {
            return (char)Types[range] switch
            {
                'R' => Joining.Right,
                'L' => Joining.Left,
                'D' => Joining.Dual,
                'C' => Joining.Causing,
                'T' => Joining.Transparent,
                _ => Joining.None,
            };
        }
        return CharUnicodeInfo.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format
            ? Joining.Transparent
            : Joining.None;
    }

    /// <summary>Whether a letter is a lam, which joins an alef after it as one ligature.</summary>
    public static bool IsLam(int rune) => Within(Lams, rune) >= 0;

    /// <summary>Whether a letter is an alef, which a lam before it joins as one ligature.</summary>
    public static bool IsAlef(int rune) => Within(Alefs, rune) >= 0;

    /// <summary>Whether a letter is a heh or a heh goal, which ends the name of God after its two lams.</summary>
    public static bool IsHeh(int rune) => Within(Hehs, rune) >= 0;

    /// <summary>Whether a letter is a seen or a sad, whose long stroke a kashida goes after first.</summary>
    public static bool IsSeen(int rune) => Within(Seens, rune) >= 0;

    /// <summary>Which of the ranges, each its first and last code point, holds a character, found by halving; -1 for none.</summary>
    private static int Within(ReadOnlySpan<int> ranges, int rune)
    {
        if (rune < ranges[0] || rune > ranges[^1])
        {
            return -1;
        }
        int range = Sorted.FirstAfter(ranges.Length / 2, ranges, static (table, i) => table[i * 2], rune) - 1;
        return range >= 0 && rune <= ranges[(range * 2) + 1] ? range : -1;
    }
}
