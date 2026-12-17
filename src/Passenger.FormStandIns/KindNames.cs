using Passenger.Core;
using Passenger.Workspace.WinForms;

namespace Passenger.FormStandIns;

/// <summary>Types as a form's code names them, read as the C# compiler reads them there (a full name, or a name in the class's
/// namespace, one around it or one a using brings) among the kinds carried, and written back as the code names them: a
/// keyword, else its name alone where the file's usings bring it and no other of that name, else its full name.</summary>
public sealed class KindNames(CarriedFacts facts, FormDesignRequest request)
{
    private static readonly Dictionary<string, string> Keywords = new(StringComparer.Ordinal)
    {
        ["System.Object"] = "object", ["System.String"] = "string", ["System.Boolean"] = "bool", ["System.Char"] = "char", ["System.Byte"] = "byte",
        ["System.SByte"] = "sbyte", ["System.Int16"] = "short", ["System.UInt16"] = "ushort", ["System.Int32"] = "int", ["System.UInt32"] = "uint",
        ["System.Int64"] = "long", ["System.UInt64"] = "ulong", ["System.Single"] = "float", ["System.Double"] = "double", ["System.Decimal"] = "decimal",
    };

    private readonly HashSet<string> known = [.. facts.Names];
    private readonly Func<string, string> spelling = FormKinds.Spelling(false, request.Usings);

    /// <summary>A kind's full name from its name as written; null for a type no kind carried is.</summary>
    public string? Full(string? written)
    {
        if (written is null)
        {
            return null;
        }
        string bare = written.StartsWith("global::", StringComparison.Ordinal) ? written["global::".Length..] : written;
        if (known.Contains(bare))
        {
            return bare;
        }
        foreach (string scope in Scopes())
        {
            if (known.Contains($"{scope}.{bare}"))
            {
                return $"{scope}.{bare}";
            }
        }
        return null;
    }

    /// <summary>The namespaces a name is read in: the class's and those around it, then the usings'.</summary>
    private IEnumerable<string> Scopes()
    {
        int dot = request.Class.LastIndexOf('.');
        for (string? at = dot > 0 ? request.Class[..dot] : null; at is { Length: > 0 }; at = at.LastIndexOf('.') is var outer and > 0 ? at[..outer] : null)
        {
            yield return at;
        }
        foreach (string space in request.Usings)
        {
            yield return space;
        }
    }

    /// <summary>A type (its full name) as the designer file names it: whole in a qualified file.</summary>
    public string Written(string full) => request.Qualified ? full : Declared(full);

    /// <summary>A type (its full name) as the form's code declares one, whatever the designer file's style: a keyword, else
    /// its name alone where a using brings it.</summary>
    public string Declared(string full)
    {
        if (full.EndsWith("[]", StringComparison.Ordinal))
        {
            return Declared(full[..^2]) + "[]";
        }
        return Keywords.GetValueOrDefault(full) ?? (full.Contains('`', StringComparison.Ordinal) ? full : spelling(full));
    }
}
