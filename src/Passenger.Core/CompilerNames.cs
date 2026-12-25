namespace Passenger.Core;

/// <summary>The names the C# compiler gives what it makes of the code written: a lambda's method (<c>&lt;Total&gt;b__0_0</c>)
/// and a local function's (<c>&lt;Sum&gt;g__Add|0_0</c>), each by the method it is written in, the classes their closures
/// are kept in (<c>&lt;&gt;c</c>, <c>&lt;&gt;c__DisplayClass0_0</c>), and a program's top-level statements
/// (<c>&lt;Main&gt;$</c>), read as the code names them: one reading for the debugger's frames, read from a module's
/// metadata, and the profiler's, which have only the names a trace gives.</summary>
public static partial class CompilerNames
{
    /// <summary>The method the compiler makes of a program's top-level statements.</summary>
    public const string TopLevel = "<Main>$";

    /// <summary>What a lambda is called where its method is named: Total.lambda.</summary>
    public const string Lambda = "lambda";

    /// <summary>The method a lambda or a local function is written in, as the compiler's name for its method says (".ctor"
    /// for a constructor, <see cref="TopLevel"/> for top-level statements), and a local function's own name, null for a
    /// lambda's; null for a name of any other kind.</summary>
    public static (string Enclosing, string? Local)? WrittenIn(string method)
    {
        char kind = Kind(method, out int close);
        if (kind is not ('b' or 'g'))
        {
            return null;
        }
        string enclosing = method[1..close];
        if (kind == 'b')
        {
            return (enclosing, null);
        }
        // '<' method '>' 'g' "__" name '|' ordinals.
        int start = close + 4;
        int end = start < method.Length ? method.IndexOf('|', start) : -1;
        return end > start && method.AsSpan(close + 2, 2).SequenceEqual("__") ? (enclosing, method[start..end]) : null;
    }

    /// <summary>What the Visual Basic compiler begins the names of its lambdas' closures' classes with (<c>_Closure$__15-0</c>).</summary>
    public const string VisualBasicClosure = "_Closure$__";

    /// <summary>Whether a type is one the C# or the Visual Basic compiler keeps closures in, a lambda's or a local function's.</summary>
    public static bool IsClosure(string type) => Kind(type, out _) == 'c' || type.StartsWith(VisualBasicClosure, StringComparison.Ordinal);

    /// <summary>The method a state machine the compiler made of an async method or an iterator is of, as the compiler
    /// names that method ("LoadAsync" of <c>&lt;LoadAsync&gt;d__1</c>, a lambda's own name of one made of a lambda); null for
    /// a type of any other kind.</summary>
    public static string? MachineOf(string type) => Kind(type, out int close) == 'd' ? type[1..close] : null;

    /// <summary>A method as the code names it, in the type its code is written in (the closures it is kept in left out) with
    /// its parameters as given: a lambda by the method it is written in (Basket.Total.lambda(int p)), a local function by
    /// that method and its own name, top-level statements and what is written in them as such.</summary>
    public static Words Written(string type, string method, string parameters) =>
        WrittenIn(method) is (string enclosing, var local)
            ? enclosing == TopLevel ? InTopLevelStatements($"{local ?? Lambda}({parameters})") : Words.Verbatim($"{type}.{enclosing}.{local ?? Lambda}({parameters})")
            : method == TopLevel ? TopLevelStatements(type)
            : Words.Verbatim($"{type}.{method}({parameters})");

    /// <summary>The letter after a compiler's name's bracketed part (b a lambda's method, g a local function, c a closure's
    /// class), with where that part closes; none for a name the compiler did not make so.</summary>
    private static char Kind(string name, out int close)
    {
        close = -1;
        if (!name.StartsWith('<'))
        {
            return default;
        }
        int depth = 0;
        for (int i = 0; i < name.Length; i++)
        {
            depth += name[i] == '<' ? 1 : name[i] == '>' ? -1 : 0;
            if (depth == 0)
            {
                close = i;
                break;
            }
        }
        return close > 0 && close + 1 < name.Length && name[close + 1] is (>= 'a' and <= 'z') or (>= '1' and <= '9') ? name[close + 1] : default;
    }
}
