using System.Text;
using System.Text.RegularExpressions;

namespace Passenger.App.Migrations;

/// <summary>What an Entity Framework 6 project's Visual Basic files tell the Migrations window, written as the C# that says the
/// same, line for line, so one reader (<see cref="EfTargets.ReadOf"/>, <see cref="Ef6Steps"/>) judges both: its namespaces, its
/// classes with their bases and the connection a constructor names, a migration's id, and the steps of Up and Down. All else
/// is left blank. Visual Basic's own parser is in Roslyn's server alone, and these are shapes of one line each.</summary>
internal static partial class Ef6VisualBasic
{
    public static string AsCSharp(string text)
    {
        string[] lines = text.ReplaceLineEndings("\n").Split('\n');
        string[] written = new string[lines.Length];
        Stack<string> types = [];
        bool header = false, based = false, constructing = false, passed = false, stepping = false, identified = false;
        for (int at = 0; at < lines.Length; at++)
        {
            string line = Code(lines[at]), said = line.Trim();
            written[at] = string.Empty;
            if (said.Length == 0)
            {
                continue;
            }
            if (header && Base().Match(said) is { Success: true } bases)
            {
                written[at] = (based ? ", " : ": ") + Type(bases.Groups[1].Value);
                based = true;
                continue;
            }
            string opened = header ? "{" : string.Empty;
            header = false;
            if (Space().Match(said) is { Success: true } space)
            {
                written[at] = $"{opened}namespace {Type(space.Groups[1].Value)} {{";
            }
            else if (Declared().Match(line) is { Success: true } declared)
            {
                string kind = declared.Groups[1].Value.ToUpperInvariant() switch { "MODULE" => "static class", "STRUCTURE" => "struct", "INTERFACE" => "interface", "ENUM" => "enum", _ => "class" };
                string before = opened + (Abstract().IsMatch(line[..declared.Groups[1].Index]) ? "abstract " : string.Empty);
                // Its name where Visual Basic has it, as a jump goes there.
                written[at] = $"{before}{kind} ".PadLeft(declared.Groups[2].Index) + Type(declared.Groups[2].Value + declared.Groups[3].Value);
                types.Push(Type(declared.Groups[2].Value));
                (header, based) = (true, false);
            }
            else if (Ended().Match(said) is { Success: true } ended)
            {
                written[at] = opened + "}";
                if (!ended.Groups[1].Value.Equals("Namespace", StringComparison.OrdinalIgnoreCase))
                {
                    types.TryPop(out _);
                }
            }
            else if (Constructor().Match(said) is { Success: true } constructor && types.TryPeek(out string? type))
            {
                written[at] = $"{opened}{type}({(constructor.Groups[1].Value.Trim().Length == 0 ? string.Empty : "object given")})";
                (constructing, passed) = (true, false);
            }
            else if (constructing && Passed().Match(said) is { Success: true } given)
            {
                written[at] = $": base({Arguments(given.Groups[1].Value)}) {{ }}";
                passed = true;
            }
            else if (Way().Match(said) is { Success: true } way)
            {
                written[at] = $"{opened}void {way.Groups[1].Value}() {{";
                stepping = true;
            }
            else if (EndSub().IsMatch(said))
            {
                written[at] = opened + (constructing ? passed ? string.Empty : "{ }" : stepping ? "}" : string.Empty);
                constructing = stepping = false;
            }
            else if (stepping)
            {
                int first = at;
                bool quoted = IsOpen(said);
                StringBuilder statement = new(said);
                while ((quoted || Depth(statement.ToString()) > 0) && at + 1 < lines.Length)
                {
                    written[++at] = string.Empty;
                    string next = Code(lines[at], quoted).Trim();
                    quoted ^= IsOpen(next);
                    statement.Append(' ').Append(next);
                }
                written[first] = Step(statement.ToString());
            }
            else if (Identity().IsMatch(said))
            {
                written[at] = opened + "string IMigrationMetadata.Id { get {";
                identified = true;
            }
            else if (identified && Returned().Match(said) is { Success: true } id)
            {
                written[at] = $"return {Value(id.Groups[1].Value)};";
            }
            else if (identified && EndProperty().IsMatch(said))
            {
                written[at] = "} }";
                identified = false;
            }
            else
            {
                written[at] = opened;
            }
        }
        return string.Join('\n', written);
    }

    /// <summary>Whether a line ends within a text the next goes on with, or ends one begun before it.</summary>
    private static bool IsOpen(string line) => line.Count(c => c == '"') % 2 != 0;

    /// <summary>A line without its comment, one that may begin within a text (<paramref name="quoted"/>).</summary>
    private static string Code(string line, bool quoted = false)
    {
        for (int i = 0; i < line.Length; i++)
        {
            quoted ^= line[i] == '"';
            if (line[i] == '\'' && !quoted)
            {
                return line[..i];
            }
        }
        return line;
    }

    /// <summary>How many brackets a statement leaves open.</summary>
    private static int Depth(string code) => Outside(code).Sum(c => c.Char is '(' or '{' ? 1 : c.Char is ')' or '}' ? -1 : 0);

    /// <summary>The characters outside a text's strings, each with its place.</summary>
    private static IEnumerable<(char Char, int At)> Outside(string code)
    {
        bool quoted = false;
        for (int i = 0; i < code.Length; i++)
        {
            quoted ^= code[i] == '"';
            if (!quoted && code[i] != '"')
            {
                yield return (code[i], i);
            }
        }
    }

    /// <summary>A type's name, its arguments in &lt;&gt; and no brackets round a keyword.</summary>
    private static string Type(string name)
    {
        string plain = name.Trim().Replace("[", string.Empty, StringComparison.Ordinal).Replace("]", string.Empty, StringComparison.Ordinal);
        plain = plain.StartsWith("Global.", StringComparison.OrdinalIgnoreCase) ? plain["Global.".Length..] : plain;
        return Of().IsMatch(plain) ? Of().Replace(plain, "<").Replace(')', '>') : plain;
    }

    /// <summary>A call of the migration's own as C# makes it; blank for any other statement.</summary>
    private static string Step(string statement)
    {
        if (Call().Match(statement) is not { Success: true } call)
        {
            return string.Empty;
        }
        string rest = statement[call.Length..];
        int depth = 1;
        foreach ((char c, int at) in Outside(rest))
        {
            depth += c is '(' or '{' ? 1 : c is ')' or '}' ? -1 : 0;
            if (depth == 0)
            {
                return $"{call.Groups[1].Value}({Arguments(rest[..at])});";
            }
        }
        return string.Empty;
    }

    private static string Arguments(string given)
    {
        List<string> parts = [];
        int from = 0, depth = 0;
        foreach ((char c, int at) in Outside(given))
        {
            depth += c is '(' or '{' ? 1 : c is ')' or '}' ? -1 : 0;
            if (c == ',' && depth == 0)
            {
                parts.Add(given[from..at]);
                from = at + 1;
            }
        }
        parts.Add(given[from..]);
        return string.Join(", ", parts.Select(p => p.Trim()).Where(p => p.Length > 0).Select(p => Named().Match(p) is { Success: true } named ? $"{named.Groups[1].Value}: {Value(named.Groups[2].Value)}" : Value(p)));
    }

    /// <summary>A value the reader asks about (a text, a number, a name, a column's definition), else null.</summary>
    private static string Value(string value)
    {
        string plain = value.Trim();
        if (Column().Match(plain) is { Success: true } column)
        {
            return $"c => c.{column.Groups[2].Value}({Arguments(column.Groups[3].Value)})";
        }
        return plain.ToUpperInvariant() switch
        {
            "NOTHING" => "null",
            "TRUE" => "true",
            "FALSE" => "false",
            // Both double a quote within a text, C# where it is written @"…".
            _ => WholeText().IsMatch(plain) ? "@" + plain : Plain().IsMatch(plain) ? plain : "null",
        };
    }

    private const RegexOptions AnyCase = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    [GeneratedRegex(@"^(?:Inherits|Implements)\s+(.+)$", AnyCase)]
    private static partial Regex Base();

    [GeneratedRegex(@"^Namespace\s+(\S+)$", AnyCase)]
    private static partial Regex Space();

    [GeneratedRegex(@"^\s*(?:<[^>]*>\s*)?(?:(?:Public|Friend|Private|Protected|Partial|MustInherit|NotInheritable|Shadows)\s+)*(Class|Module|Structure|Interface|Enum)\s+(\[?\w+\]?)(\s*\(Of[^)]*\))?", AnyCase)]
    private static partial Regex Declared();

    [GeneratedRegex(@"\bMustInherit\b", AnyCase)]
    private static partial Regex Abstract();

    [GeneratedRegex(@"^End\s+(Namespace|Class|Module|Structure|Interface|Enum)\b", AnyCase)]
    private static partial Regex Ended();

    [GeneratedRegex(@"^(?:(?:Public|Friend|Private|Protected|Shared)\s+)*Sub\s+New\s*\((.*)\)$", AnyCase)]
    private static partial Regex Constructor();

    [GeneratedRegex(@"^MyBase\.New\s*\((.*)\)$", AnyCase)]
    private static partial Regex Passed();

    [GeneratedRegex(@"^(?:(?:Public|Overrides)\s+)+Sub\s+(Up|Down)\s*\(\s*\)$", AnyCase)]
    private static partial Regex Way();

    [GeneratedRegex(@"^End\s+Sub\b", AnyCase)]
    private static partial Regex EndSub();

    [GeneratedRegex(@"\bProperty\b.*\bImplements\s+(?:[\w.]+\.)?IMigrationMetadata\.Id\s*$", AnyCase)]
    private static partial Regex Identity();

    [GeneratedRegex(@"^Return\s+(.+)$", AnyCase)]
    private static partial Regex Returned();

    [GeneratedRegex(@"^End\s+Property\b", AnyCase)]
    private static partial Regex EndProperty();

    [GeneratedRegex(@"\s*\(Of\s+", AnyCase)]
    private static partial Regex Of();

    [GeneratedRegex(@"^(?:Me\.)?(\w+)\s*\(", AnyCase)]
    private static partial Regex Call();

    [GeneratedRegex(@"^(\w+)\s*:=\s*(.+)$", AnyCase | RegexOptions.Singleline)]
    private static partial Regex Named();

    [GeneratedRegex(@"^Function\s*\(\s*(\w+)\s*\)\s*\1\.(\w+)\s*\((.*)\)$", AnyCase | RegexOptions.Singleline)]
    private static partial Regex Column();

    [GeneratedRegex("^\"(?:[^\"]|\"\")*\"$", RegexOptions.CultureInvariant)]
    private static partial Regex WholeText();

    [GeneratedRegex(@"^-?[\w.]+$", RegexOptions.CultureInvariant)]
    private static partial Regex Plain();
}
