using System.Text;

namespace Passenger.Core;

/// <summary>What the debugger writes in C# (a type, a method of a frame, a value) as Visual Basic writes it, for a program's
/// Visual Basic files: Integer for int, List(Of String) for List&lt;string&gt;, AddLine(amount As Integer) for AddLine(int amount),
/// Me for this and Nothing for null. A name as its own code writes it is <see cref="Written"/>.</summary>
public static class VisualBasicNames
{
    /// <summary>Visual Basic's files' ending.</summary>
    public const string Extension = ".vb";

    /// <summary>Whether a file is Visual Basic's.</summary>
    public static bool IsFile(string? path) => path is not null && PathNames.HasExtension(path, [Extension]);

    /// <summary>A name as Visual Basic code writes it: one of its reserved words, in any letter case, in brackets (<c>[Next]</c>), any other
    /// as it is.</summary>
    public static string Written(string name) => Reserved.Contains(name) ? $"[{name}]" : name;

    /// <summary>Visual Basic's reserved words, as Roslyn's SyntaxFacts lists them.</summary>
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "AddHandler", "AddressOf", "Alias", "And", "AndAlso", "As", "Boolean", "ByRef", "ByVal", "Byte", "CBool", "CByte", "CChar", "CDate", "CDbl",
        "CDec", "CInt", "CLng", "CObj", "CSByte", "CShort", "CSng", "CStr", "CType", "CUInt", "CULng", "CUShort", "Call", "Case", "Catch", "Char",
        "Class", "Const", "Continue", "Date", "Decimal", "Declare", "Default", "Delegate", "Dim", "DirectCast", "Do", "Double", "Each", "Else",
        "ElseIf", "End", "EndIf", "Enum", "Erase", "Error", "Event", "Exit", "False", "Finally", "For", "Friend", "Function", "Get", "GetType",
        "GetXmlNamespace", "Global", "GoTo", "Gosub", "Handles", "If", "Implements", "Imports", "In", "Inherits", "Integer", "Interface", "Is",
        "IsNot", "Let", "Lib", "Like", "Long", "Loop", "Me", "Mod", "Module", "MustInherit", "MustOverride", "MyBase", "MyClass", "NameOf",
        "Namespace", "Narrowing", "New", "Next", "Not", "NotInheritable", "NotOverridable", "Nothing", "Object", "Of", "On", "Operator", "Option",
        "Optional", "Or", "OrElse", "Overloads", "Overridable", "Overrides", "ParamArray", "Partial", "Private", "Property", "Protected", "Public",
        "REM", "RaiseEvent", "ReDim", "ReadOnly", "RemoveHandler", "Resume", "Return", "SByte", "Select", "Set", "Shadows", "Shared", "Short",
        "Single", "Static", "Step", "Stop", "String", "Structure", "Sub", "SyncLock", "Then", "Throw", "To", "True", "Try", "TryCast", "TypeOf",
        "UInteger", "ULong", "UShort", "Using", "Variant", "Wend", "When", "While", "Widening", "With", "WithEvents", "WriteOnly", "Xor",
    };

    /// <summary>Visual Basic's keyword for each of C#'s.</summary>
    private static readonly Dictionary<string, string> Keywords = new(StringComparer.Ordinal)
    {
        ["bool"] = "Boolean", ["char"] = "Char", ["sbyte"] = "SByte", ["byte"] = "Byte", ["short"] = "Short", ["ushort"] = "UShort",
        ["int"] = "Integer", ["uint"] = "UInteger", ["long"] = "Long", ["ulong"] = "ULong", ["float"] = "Single", ["double"] = "Double",
        ["decimal"] = "Decimal", ["string"] = "String", ["object"] = "Object", ["dynamic"] = "Object", ["nint"] = "IntPtr", ["nuint"] = "UIntPtr",
        ["DateTime"] = "Date",
    };

    /// <summary>C#'s keyword of a type Visual Basic names by its own; null for any other name.</summary>
    public static string? KeywordOf(string type) =>
        type.Equals("Object", StringComparison.OrdinalIgnoreCase) ? "object" : Keywords.FirstOrDefault(k => k.Value is not ("IntPtr" or "UIntPtr" or "Date") && k.Value.Equals(type, StringComparison.OrdinalIgnoreCase)).Key;

    /// <summary>C#'s operators Visual Basic writes otherwise.</summary>
    private static readonly Dictionary<string, string> Operators = new(StringComparer.Ordinal)
    {
        ["=="] = "=", ["!="] = "<>", ["%"] = "Mod", ["!"] = "Not", ["~"] = "Not", ["&"] = "And", ["|"] = "Or", ["^"] = "Xor", ["true"] = "IsTrue", ["false"] = "IsFalse",
    };

    /// <summary>A type: its keywords, its type arguments in (Of …) and its arrays in round brackets, one given with its length
    /// ("int[3]") by its last index, as Visual Basic declares it ("Integer(2)").</summary>
    public static string Type(string type)
    {
        StringBuilder written = new(type.Length + 8);
        for (int at = 0; at < type.Length;)
        {
            char c = type[at];
            if (CSharpNames.Starts(c))
            {
                int end = at + 1;
                while (end < type.Length && CSharpNames.Continues(type[end]))
                {
                    end++;
                }
                string name = type[at..end];
                bool alone = (at == 0 || type[at - 1] is not ('.' or '+')) && (end == type.Length || type[end] != '.');
                written.Append(alone && Keywords.TryGetValue(name, out string? keyword) ? keyword : name);
                at = end;
                continue;
            }
            if (char.IsAsciiDigit(c))
            {
                int end = at + 1;
                while (end < type.Length && char.IsAsciiDigit(type[end]))
                {
                    end++;
                }
                written.Append(long.TryParse(type.AsSpan(at, end - at), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out long length)
                    ? (length - 1).ToString(System.Globalization.CultureInfo.InvariantCulture) : type[at..end]);
                at = end;
                continue;
            }
            written.Append(c switch
            {
                '<' => "(Of ",
                '>' or ']' => ")",
                '[' => "(",
                _ => c.ToString(),
            });
            at++;
        }
        return written.ToString();
    }

    /// <summary>A frame's method, whole or by its type and name alone: its parameters by name, then type, its type arguments
    /// as <see cref="Type"/> writes them, a constructor's New.</summary>
    public static string Method(string method)
    {
        int open = Parameters(method);
        if (open < 0)
        {
            return Name(method);
        }
        IEnumerable<string> parameters = Split(method[(open + 1)..^1]).Select(Parameter);
        return $"{Name(method[..open])}({string.Join(", ", parameters)})";
    }

    /// <summary>A value's text, its <paramref name="type"/> as the debugger names it (null where it isn't told): Nothing, True and False, a character as "a"c,
    /// and a type standing for a value with nothing else to show, or an array with its length, as <see cref="Type"/> writes it.</summary>
    public static string Value(string value, string? type) => value switch
    {
        "null" => "Nothing",
        "true" when type is null or "bool" or "bool?" => "True",
        "false" when type is null or "bool" or "bool?" => "False",
        ['\'', .. var character, '\''] when type is "char" or "char?" => $"\"{character}\"c",
        ['{', .. var braced, '}'] when type is not null && IsType(braced, TypeNames.Short(type)) => $"{{{Type(braced)}}}",
        _ when type is not null && IsType(value, TypeNames.Short(type)) => Type(value),
        _ => value,
    };

    /// <summary>A local's name: Me for this, any other as it is.</summary>
    public static string Local(string name) => name == "this" ? "Me" : name;

    /// <summary>Whether a value's text is its type, or an array's with its length in its brackets.</summary>
    private static bool IsType(string text, string type)
    {
        int bracket = type.IndexOf('[', StringComparison.Ordinal);
        return text == type || bracket > 0 && text.StartsWith(type[..(bracket + 1)], StringComparison.Ordinal) && text.EndsWith(']')
            && text.AsSpan(bracket).IndexOfAnyExcept("[],0123456789 ") < 0;
    }

    /// <summary>Where a method's parameters open: the first bracket outside its type arguments; -1 for a name without them.</summary>
    private static int Parameters(string method)
    {
        int depth = 0;
        for (int at = 0; at < method.Length && method.EndsWith(')'); at++)
        {
            depth += method[at] == '<' ? 1 : method[at] == '>' && depth > 0 ? -1 : 0;
            if (method[at] == '(' && depth == 0)
            {
                return at;
            }
        }
        return -1;
    }

    private static string Name(string name)
    {
        const string declared = "operator ";
        int at = name.LastIndexOf('.' + declared, StringComparison.Ordinal);
        if (at >= 0)
        {
            string sign = name[(at + 1 + declared.Length)..];
            return $"{Type(name[..at])}.Operator {Operators.GetValueOrDefault(sign, sign)}";
        }
        foreach (string constructor in (ReadOnlySpan<string>)["..ctor", "..cctor"])
        {
            if (name.EndsWith(constructor, StringComparison.Ordinal))
            {
                return $"{Type(name[..^constructor.Length])}.New";
            }
        }
        return Type(name);
    }

    /// <summary>A parameter as C# declares it, "ref int count", by its name, then its type: "ByRef count As Integer".</summary>
    private static string Parameter(string parameter)
    {
        string by = string.Empty;
        foreach (string reference in (ReadOnlySpan<string>)["ref readonly ", "ref ", "out ", "in "])
        {
            if (parameter.StartsWith(reference, StringComparison.Ordinal))
            {
                by = "ByRef ";
                parameter = parameter[reference.Length..];
                break;
            }
        }
        int name = parameter.LastIndexOf(' ');
        return name > 0 ? $"{by}{parameter[(name + 1)..]} As {Type(parameter[..name])}" : $"{by}{Type(parameter)}";
    }

    /// <summary>A list's parts at its own commas, none within a type's brackets.</summary>
    private static List<string> Split(string list)
    {
        List<string> parts = [];
        (int from, int depth) = (0, 0);
        for (int at = 0; at < list.Length; at++)
        {
            depth += list[at] is '<' or '(' or '[' ? 1 : list[at] is '>' or ')' or ']' ? -1 : 0;
            if (list[at] == ',' && depth == 0)
            {
                parts.Add(list[from..at].Trim());
                from = at + 1;
            }
        }
        if (list.Length > from)
        {
            parts.Add(list[from..].Trim());
        }
        return parts;
    }
}
