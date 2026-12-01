using Microsoft.CodeAnalysis.CSharp;
using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>A C# name read and written where Roslyn is not (the project host, the text count of a parser's depth, a step's
/// snippet) is Roslyn's own, so each reads and writes a name as the compiler does.</summary>
public sealed class CSharpNamesTests
{
    [Fact]
    public void A_name_is_read_and_written_as_roslyn_reads_it() => Cases.All(
        ("every character starts and carries a name on as Roslyn reads it", () =>
        {
            List<string> differ = [];
            for (int c = char.MinValue; c <= char.MaxValue; c++)
            {
                if (CSharpNames.Starts((char)c) != SyntaxFacts.IsIdentifierStartCharacter((char)c) || CSharpNames.Continues((char)c) != SyntaxFacts.IsIdentifierPartCharacter((char)c))
                {
                    differ.Add($"U+{c:X4}");
                }
            }
            Assert.True(differ.Count == 0, $"{differ.Count} characters start or carry on a name otherwise than Roslyn reads them, so a name there is cut where the compiler reads on: {string.Join(", ", differ.Take(20))}");
        }),
        ("each reserved word is written after an @ and each contextual one as it is", () =>
        {
            string[] wrong = [.. SyntaxFacts.GetReservedKeywordKinds().Select(SyntaxFacts.GetText).Where(word => CSharpNames.Written(word) != "@" + word),
                .. SyntaxFacts.GetContextualKeywordKinds().Select(SyntaxFacts.GetText).Where(word => CSharpNames.Written(word) != word)];
            Assert.True(wrong.Length == 0, $"These names are written otherwise than the compiler takes them, so code written with one fails to build or names another: {string.Join(", ", wrong)}");
        }));
}
