using System.Text.RegularExpressions;
using Passenger.Text;

namespace Passenger.Workspace;

/// <summary>A .env file, whose variables Compose and the loaders a program calls (DotNetEnv and its like) read: each line
/// <c>NAME=value</c>, after an <c>export</c> or not, the value in quotes or up to a <c> #</c>.</summary>
public static partial class DotEnvFiles
{
    /// <summary>The endings of a .env kept in the repository to be copied, which nothing loads.</summary>
    private static readonly string[] Examples = [".example", ".sample", ".template", ".dist"];

    /// <summary>Whether a file is one by its name: .env, or one of an environment's (.env.local, .env.Development), never the
    /// example a repository keeps for people to copy.</summary>
    public static bool Is(string path)
    {
        string name = Path.GetFileName(path);
        return name.Equals(".env", StringComparison.Ordinal)
            || name.StartsWith(".env.", StringComparison.Ordinal) && !Examples.Any(e => name.EndsWith(e, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The file's variables in its order, each where its name stands, as written.</summary>
    public static IEnumerable<FileKey> Of(string? text)
    {
        foreach (Match line in Line().Matches(text ?? string.Empty))
        {
            Group name = line.Groups["name"];
            yield return new FileKey(name.Value, name.Index, name.Index + name.Length, Unquoted(line.Groups["value"].Value.Trim()));
        }
    }

    /// <summary>A value as its loaders read it: one in quotes up to the quote that closes it, whatever follows, a double-quoted one's
    /// escapes read; any other up to a comment.</summary>
    private static string Unquoted(string value)
    {
        if (value.Length > 1 && value[0] is '"' or '\'' && End(value) is int end and > 0)
        {
            return value[0] is '"' ? BackslashEscapes.Read(value[1..end], '\0', 0, escaped => escaped switch { 'n' => '\n', 'r' => '\r', 't' => '\t', _ => escaped }) : value[1..end];
        }
        return value.IndexOf(" #", StringComparison.Ordinal) is int comment and >= 0 ? value[..comment].TrimEnd() : value;
    }

    /// <summary>Where the quote a value begins with is closed, past the escaped ones of a double-quoted value; 0 where nothing closes it.</summary>
    private static int End(string value)
    {
        for (int i = 1; i < value.Length; i++)
        {
            if (value[i] == value[0])
            {
                return i;
            }
            i += value[0] is '"' && value[i] is '\\' ? 1 : 0;
        }
        return 0;
    }

    [GeneratedRegex(@"^[ \t]*(?:export[ \t]+)?(?<name>[A-Za-z_][A-Za-z0-9_.\-]*)[ \t]*=(?<value>[^\r\n]*)", RegexOptions.Multiline)]
    private static partial Regex Line();
}
