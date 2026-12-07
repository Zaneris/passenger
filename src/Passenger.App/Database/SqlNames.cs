using System.Globalization;

namespace Passenger.App.Database;

/// <summary>A SQL name's characters where it is not quoted, as the SQL standard's identifiers take them and every database
/// Passenger speaks reads them: one begins with a letter of any script or an underscore, and goes on with those, a digit,
/// a letter's combining mark (Hindi's vowel signs), a connector and a dollar sign (PostgreSQL's, MySQL's, Snowflake's).</summary>
public static class SqlNames
{
    /// <summary>Whether a name may begin with a character.</summary>
    public static bool Starts(char c) => char.IsLetter(c) || c == '_';

    /// <summary>Whether a name goes on through a character.</summary>
    public static bool Continues(char c) => Starts(c) || c == '$' || char.GetUnicodeCategory(c) is UnicodeCategory.DecimalDigitNumber or UnicodeCategory.LetterNumber
        or UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.ConnectorPunctuation;
}
