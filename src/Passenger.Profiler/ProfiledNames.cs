using Passenger.Core;

namespace Passenger.Profiler;

/// <summary>A profiled method the compiler made of a lambda, a local function or a program's top-level statements, named
/// as the debugger's frames name it (<see cref="CompilerNames"/>), from the name a trace gives it
/// ("Shop.Basket+&lt;&gt;c__DisplayClass0_0.&lt;Total&gt;b__0(Int32)" is Shop.Basket.Total.lambda(Int32)): in the type
/// its code is written in, the closure classes it is kept in and the closure its parameters take left out.</summary>
public static class ProfiledNames
{
    /// <summary>The method as its code names it; null for any other, whose name is its code's as it stands.</summary>
    public static Words? Written(string name)
    {
        int open = name.IndexOf('(', StringComparison.Ordinal);
        if (open < 0 || !name.EndsWith(')') || MethodDot(name, open) is not (> 0 and int dot) || name[dot + 1] != '<')
        {
            return null;
        }
        string method = name[(dot + 1)..open];
        if (method != CompilerNames.TopLevel && CompilerNames.WrittenIn(method) is null)
        {
            return null;
        }
        string[] nesting = name[..dot].Split('+');
        int kept = nesting.Length;
        while (kept > 1 && CompilerNames.IsClosure(nesting[kept - 1]))
        {
            kept--;
        }
        string[] parameters = [.. name[(open + 1)..^1].Split(", ").Where(p => p.Length > 0 && !CompilerNames.IsClosure(Bare(p)))];
        return CompilerNames.Written(string.Join('+', nesting[..kept]), method, string.Join(", ", parameters));
    }

    /// <summary>Where the method's name begins after its type's: the last dot outside the compiler's brackets and the
    /// generic arguments a trace writes; -1 for a name of no type.</summary>
    private static int MethodDot(string name, int open)
    {
        int depth = 0;
        for (int i = open - 1; i >= 0; i--)
        {
            depth += name[i] is '>' or ']' ? 1 : name[i] is '<' or '[' ? -1 : 0;
            if (depth == 0 && name[i] == '.')
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>A parameter's type without its namespace, nesting and being by reference: a closure's own name.</summary>
    private static string Bare(string parameter)
    {
        string type = parameter.TrimEnd('&', '*');
        return type[(type.LastIndexOfAny(['.', '+', '/']) + 1)..];
    }
}
