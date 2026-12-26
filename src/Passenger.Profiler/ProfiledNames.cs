using System.Globalization;
using Passenger.Core;

namespace Passenger.Profiler;

/// <summary>A profiled method as its code names it: without its type's namespace (Report.Add(List&lt;string&gt;)), as a
/// row has room for, and whole (Shop.Report.Add(List&lt;string&gt;)), as a tip and an agent read it.</summary>
public sealed record ProfiledName(Words Written, Words Whole)
{
    /// <summary>How much of <see cref="Written"/> stands before the method's own name, its type and dot; none for a
    /// constructor or for words of the person's language.</summary>
    public int Owner { get; } = Written.IsVerbatim ? OwnerOf(Written.English) : 0;

    /// <summary>The method without its parameters, as a flame graph's bar has room for.</summary>
    public Words Named { get; } = Written.IsVerbatim ? Words.Verbatim(Unparametered(Written.English)) : Written;

    private static string Unparametered(string written)
    {
        int depth = 0;
        for (int i = written.Length - 1; i >= 0 && written[^1] == ')'; i--)
        {
            depth += written[i] == ')' ? 1 : written[i] == '(' ? -1 : 0;
            if (depth == 0)
            {
                return written[..i];
            }
        }
        return written;
    }

    private static int OwnerOf(string written)
    {
        int depth = 0;
        int owner = 0;
        for (int i = 0; i < written.Length && !(depth == 0 && written[i] is '(' or ' '); i++)
        {
            depth += written[i] == '<' ? 1 : written[i] == '>' ? -1 : 0;
            owner = depth == 0 && written[i] == '.' ? i + 1 : owner;
        }
        return owner;
    }
}

/// <summary>What a trace names, written as C# writes it: its types by their keywords and own names
/// (<see cref="TypeNames"/>), a constructor as "new Regex(string)", and what the compiler made of a lambda, a local
/// function, an async method or a program's top-level statements by the code it is made of, as the debugger's frames name
/// it (<see cref="CompilerNames"/>). A generic's arguments are those it ran with where the trace tells them; code shared by
/// every reference type names its type parameters, by their own names where the method's metadata is at hand.</summary>
[VerbatimWords("a type's or a method's name, which is its code's")]
public static class ProfiledNames
{
    /// <summary>The type argument the runtime names in code shared by every reference type.</summary>
    private const string Shared = "System.__Canon";

    /// <summary>A method as its code names it, from the name a trace gives it, its parameters' types with or without their
    /// namespaces, and what its metadata declares, where known; null for a name of no method (a native frame's).</summary>
    public static ProfiledName? Of(string traced, DeclaredMethod? declared = null)
    {
        int open = traced.IndexOf('(', StringComparison.Ordinal);
        if (open < 0 || !traced.EndsWith(')'))
        {
            return null;
        }
        // Metadata of a module built since names another method.
        declared = declared is not null && traced.AsSpan(0, open).EndsWith($".{declared.Name}", StringComparison.Ordinal) ? declared : null;
        int dot = declared is null ? MethodDot(traced, open) : open - declared.Name.Length - 1;
        if (dot <= 0)
        {
            return null;
        }
        string method = traced[(dot + 1)..open];
        (string[] nesting, string[] arguments) = Constructed(traced[..dot]);
        int kept = nesting.Length;
        bool constructor = method is ".ctor" or ".cctor";
        bool machine = method == "MoveNext" && kept > 1 && CompilerNames.MachineOf(nesting[kept - 1]) is not null;
        if (machine)
        {
            method = CompilerNames.MachineOf(nesting[--kept])!;
        }
        while (!constructor && kept > 1 && CompilerNames.IsClosure(nesting[kept - 1]))
        {
            kept--;
        }
        string[] listed = [.. Split(traced[(open + 1)..^1]).Where(p => !CompilerNames.IsClosure(Bare(p)))];
        Generics generics = new(ParametersOfType(nesting, arguments, declared), declared?.OfMethod ?? Numbered(CountOfMethod(listed)));
        string parameters = string.Join(", ", listed.Select(p => TypeNames.Short(Type(p, generics))));
        string[] owner = constructor ? [nesting[0], .. nesting[1..].Select(Made)] : nesting[..kept];
        string whole = Type(owner, generics.OfType);
        string type = OwnName(owner, generics.OfType);
        if (constructor)
        {
            string made = method == ".ctor" ? "new " : "static ";
            return new ProfiledName(Words.Verbatim($"{made}{type}({parameters})"), Words.Verbatim($"{made}{whole}({parameters})"));
        }
        if (CompilerNames.WrittenIn(method) is not null || method == CompilerNames.TopLevel)
        {
            return new ProfiledName(CompilerNames.Written(type, method, parameters), CompilerNames.Written(whole, method, parameters));
        }
        string own = $"{Declared(method)}{(machine || generics.OfMethod.Count == 0 ? string.Empty : $"<{string.Join(", ", generics.OfMethod)}>")}{(machine ? string.Empty : $"({parameters})")}";
        return new ProfiledName(Words.Verbatim($"{type}.{own}"), Words.Verbatim($"{whole}.{own}"));
    }

    /// <summary>A nested type whose constructor ran, one the compiler made by the code it is made of: a lambda's closure as
    /// lambda, an async method's or an iterator's state by the method; any other by its own name.</summary>
    private static string Made(string type) => CompilerNames.IsClosure(type) ? CompilerNames.Lambda
        : CompilerNames.MachineOf(type) is not { } method ? type
        : CompilerNames.WrittenIn(method) is (_, var local) ? local ?? CompilerNames.Lambda
        : method == CompilerNames.TopLevel ? "Main" : method;

    /// <summary>A type a trace names as C# writes it whole, "System.Collections.Generic.List&lt;string&gt;" of
    /// "System.Collections.Generic.List`1[System.String]"; its own name is <see cref="TypeNames.Short"/>'s of it.</summary>
    public static string TypeOf(string traced) => Type(traced, new Generics([], []));

    /// <summary>The type parameters' names in force where a type is read, or the types that stand for them.</summary>
    private sealed record Generics(IReadOnlyList<string> OfType, IReadOnlyList<string> OfMethod);

    /// <summary>What a method's type runs with: each argument the trace tells, and the parameter's name where code shared by
    /// every reference type leaves it open.</summary>
    private static string[] ParametersOfType(string[] nesting, string[] arguments, DeclaredMethod? declared)
    {
        IReadOnlyList<string> names = declared?.OfType ?? Numbered(Math.Max(arguments.Length, nesting.Sum(Arity)));
        Generics none = new([], []);
        return [.. names.Select((name, i) => i < arguments.Length && !arguments[i].Contains(Shared, StringComparison.Ordinal) ? Type(arguments[i], none) : name)];
    }

    /// <summary>Type parameters named for want of their own names: T, or T1 and T2.</summary>
    private static string[] Numbered(int count) =>
        count == 1 ? ["T"] : [.. Enumerable.Range(1, count).Select(i => $"T{i.ToString(CultureInfo.InvariantCulture)}")];

    /// <summary>How many type parameters of a method its parameters' types name (<c>!!0</c>, <c>!!1</c>).</summary>
    private static int CountOfMethod(string[] parameters)
    {
        int count = 0;
        foreach (string parameter in parameters)
        {
            for (int at = parameter.IndexOf("!!", StringComparison.Ordinal); at >= 0; at = parameter.IndexOf("!!", at + 2, StringComparison.Ordinal))
            {
                count = Math.Max(count, ReadNumber(parameter, at + 2).Number + 1);
            }
        }
        return count;
    }

    /// <summary>A method's own name as its type declares it: an operator by its sign, an interface's implemented by name with
    /// the interface's own name before it.</summary>
    private static string Declared(string method)
    {
        if (CSharpOperators.Named(method, string.Empty) is { } sign)
        {
            return sign.TrimEnd();
        }
        int dot = method.LastIndexOf('.');
        return dot <= 0 ? method : $"{TypeNames.Short(method[..dot].Replace(",", ", ", StringComparison.Ordinal))}{method[dot..]}";
    }

    /// <summary>Where the method's name begins after its type's: past the type's arguments where the trace writes them, else
    /// at the last dot outside the compiler's brackets; -1 for a name of no type.</summary>
    private static int MethodDot(string name, int open)
    {
        int depth = 0;
        for (int i = 0; i < open; i++)
        {
            depth += name[i] == '[' ? 1 : name[i] == ']' ? -1 : 0;
            if (depth == 0 && name[i] == ']' && i + 1 < open && name[i + 1] == '.')
            {
                return i + 1;
            }
        }
        depth = 0;
        for (int i = open - 1; i >= 0; i--)
        {
            depth += name[i] is '>' ? 1 : name[i] is '<' ? -1 : 0;
            if (depth == 0 && name[i] == '.')
            {
                // A constructor's name begins with a dot of its own.
                return i > 0 && name[i - 1] == '.' ? i - 1 : i;
            }
        }
        return -1;
    }

    /// <summary>A type a trace names before its method: the types it is nested in and itself, and its type arguments.</summary>
    private static (string[] Nesting, string[] Arguments) Constructed(string type)
    {
        int open = type.EndsWith(']') ? type.IndexOf('[', StringComparison.Ordinal) : -1;
        return ((open < 0 ? type : type[..open]).Split('+'), open < 0 ? [] : [.. Split(type[(open + 1)..^1])]);
    }

    /// <summary>A nested type with each type's arguments after its own name, the nesting joined by '.'.</summary>
    private static string Type(string[] nesting, IReadOnlyList<string> arguments)
    {
        int taken = 0;
        string written = string.Join('.', nesting.Select(type =>
        {
            int arity = Arity(type);
            string[] own = [.. arguments.Skip(taken).Take(arity)];
            taken += arity;
            string bare = arity == 0 ? type : type[..type.LastIndexOf('`')];
            return own.Length == 0 ? bare : $"{bare}<{string.Join(", ", own)}>";
        }));
        return written;
    }

    /// <summary>A nested type without its namespace, its arguments by their own names (<see cref="TypeNames.Short"/>).</summary>
    private static string OwnName(string[] nesting, IReadOnlyList<string> arguments) =>
        Type([nesting[0].StartsWith('<') ? nesting[0] : nesting[0][(nesting[0].LastIndexOf('.') + 1)..], .. nesting[1..]], [.. arguments.Select(TypeNames.Short)]);

    /// <summary>How many type arguments a type's name says it takes, past its '`'.</summary>
    private static int Arity(string type) => type.LastIndexOf('`') is > 0 and var tick ? ReadNumber(type, tick + 1).Number : 0;

    /// <summary>A type as the runtime writes it in a signature or for an argument ("class System.Collections.Generic.List`1&lt;!0&gt;[]",
    /// "unsigned int8&amp;"), as C# writes it whole.</summary>
    private static string Type(string traced, Generics generics)
    {
        string text = traced.Trim();
        for (bool more = true; more;)
        {
            more = false;
            foreach (string said in Said)
            {
                if (text.StartsWith(said, StringComparison.Ordinal))
                {
                    text = text[said.Length..];
                    more = true;
                }
            }
        }
        if (text.StartsWith("pMT: ", StringComparison.Ordinal) && text.IndexOf('<') is > 0 and var told)
        {
            // A stub made as the program runs names a type by its address, then its name.
            return Type(text[(told + 1)..^1], generics);
        }
        if (text.EndsWith('&'))
        {
            return $"ref {Type(text[..^1], generics)}";
        }
        if (text.EndsWith('*'))
        {
            return $"{Type(text[..^1], generics)}*";
        }
        if (text.EndsWith(']') && text.LastIndexOf('[') is >= 0 and var array && !text.AsSpan(array + 1, text.Length - array - 2).ContainsAnyExcept("0123456789., "))
        {
            return $"{Type(text[..array], generics)}[{new string(',', text.AsSpan(array).Count(','))}]";
        }
        if (text.StartsWith('!'))
        {
            bool ofMethod = text.StartsWith("!!", StringComparison.Ordinal);
            IReadOnlyList<string> names = ofMethod ? generics.OfMethod : generics.OfType;
            return ReadNumber(text, ofMethod ? 2 : 1).Number is var number && number < names.Count ? names[number] : text;
        }
        if (Keyword(text) is { } keyword)
        {
            return keyword;
        }
        int open = text.Contains('`') ? text.IndexOfAny(['<', '['], text.IndexOf('`')) : -1;
        if (open < 0 || text[^1] is not ('>' or ']'))
        {
            return Type(text.Split('+'), []);
        }
        string[] arguments = [.. Split(text[(open + 1)..^1]).Select(argument => Type(argument, generics))];
        return text[..open] == "System.Nullable`1" && arguments.Length == 1 ? $"{arguments[0]}?" : Type(text[..open].Split('+'), arguments);
    }

    /// <summary>What the runtime says of a type before its name, which C# leaves unsaid.</summary>
    private static readonly string[] Said = ["class ", "value class ", "pinned "];

    /// <summary>C#'s keyword for a type the runtime names by the word IL has for it, by its full name, or by its own alone.</summary>
    private static string? Keyword(string name) => name switch
    {
        "wchar" => "char",
        "int" => "nint",
        "unsigned int" => "nuint",
        "float32" => "float",
        "float64" => "double",
        "typedref" => "TypedReference",
        "bool" or "void" => name,
        Shared => "object",
        _ when name.StartsWith("unsigned int", StringComparison.OrdinalIgnoreCase) => TypeNames.Keyword(name.EndsWith("int8", StringComparison.OrdinalIgnoreCase) ? "System.Byte" : $"System.UInt{name["unsigned int".Length..]}"),
        "int8" or "Int8" => "sbyte",
        "int16" or "int32" or "int64" => TypeNames.Keyword($"System.I{name[1..]}"),
        _ => TypeNames.Keyword(name.Contains('.') ? name : $"System.{name}"),
    };

    /// <summary>A list the runtime writes with commas, parted at those outside any brackets.</summary>
    private static List<string> Split(string list)
    {
        List<string> parts = [];
        int depth = 0;
        int from = 0;
        for (int i = 0; i <= list.Length; i++)
        {
            if (i == list.Length || (depth == 0 && list[i] == ','))
            {
                if (list[from..i].Trim() is { Length: > 0 } part)
                {
                    parts.Add(part);
                }
                from = i + 1;
                continue;
            }
            depth += list[i] is '<' or '[' or '(' ? 1 : list[i] is '>' or ']' or ')' ? -1 : 0;
        }
        return parts;
    }

    private static (int Number, int End) ReadNumber(string text, int from)
    {
        int end = from;
        while (end < text.Length && char.IsAsciiDigit(text[end]))
        {
            end++;
        }
        return (int.TryParse(text.AsSpan(from, end - from), NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : 0, end);
    }

    /// <summary>A parameter's type without its namespace, nesting and being by reference: a closure's own name.</summary>
    private static string Bare(string parameter)
    {
        string type = parameter.TrimEnd('&', '*');
        int from = type.LastIndexOfAny(['.', '+', '/']) + 1;
        return type[Math.Max(from, type.LastIndexOf(' ') + 1)..];
    }
}
