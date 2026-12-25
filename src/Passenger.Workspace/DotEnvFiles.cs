using System.Text.RegularExpressions;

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

    private static string Unquoted(string value) => value.Length > 1 && value[0] is '"' or '\'' && value[^1] == value[0] ? value[1..^1]
        : value.IndexOf(" #", StringComparison.Ordinal) is int comment and >= 0 ? value[..comment].TrimEnd() : value;

    [GeneratedRegex(@"^[ \t]*(?:export[ \t]+)?(?<name>[A-Za-z_][A-Za-z0-9_.\-]*)[ \t]*=(?<value>[^\r\n]*)", RegexOptions.Multiline)]
    private static partial Regex Line();
}
