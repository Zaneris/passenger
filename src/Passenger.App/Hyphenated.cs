using System.Text;

namespace Passenger.App;

/// <summary>A name made of another's words as an id or a service's name takes them: its ASCII letters and digits in lower
/// case, each run of anything else one hyphen, none at either end ("My App.Api" is "my-app-api").</summary>
public static class Hyphenated
{
    public static string Of(string words)
    {
        StringBuilder made = new(words.Length);
        foreach (char c in words.ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                made.Append(c);
            }
            else if (made.Length > 0 && made[^1] != '-')
            {
                made.Append('-');
            }
        }
        return made.ToString().TrimEnd('-');
    }
}
