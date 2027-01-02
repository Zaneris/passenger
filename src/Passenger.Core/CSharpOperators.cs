namespace Passenger.Core;

/// <summary>A C# operator's name, read from its method's in metadata (<c>op_Addition</c>): the sign its caller's code writes
/// ("+") and the name its type declares it by ("operator +").</summary>
public static class CSharpOperators
{
    /// <summary>An operator's method (<c>op_Addition</c>) by its sign as the code using it writes it ("+"), a conversion by the
    /// type it makes ("(decimal)"); null for a method of any other name.</summary>
    public static string? SignOf(string method, string returned) => method is "op_Implicit" or "op_Explicit" or "op_CheckedExplicit" ? $"({returned})"
        : Read(method) is (string sign, _) ? sign : null;

    /// <summary>An operator's method named as its type declares it ("operator +", "operator checked +", "explicit operator
    /// decimal"); null for a method of any other name.</summary>
    public static string? Named(string method, string returned) => method switch
    {
        "op_Implicit" => $"{ImplicitOperator}{returned}",
        "op_Explicit" => $"{ExplicitOperator}{returned}",
        "op_CheckedExplicit" => $"{ExplicitOperator}checked {returned}",
        _ => Read(method) is (string sign, bool isChecked) ? $"{Operator}{(isChecked ? "checked " : string.Empty)}{sign}" : null,
    };

    /// <summary>The sign of an operator named as its type declares it (<see cref="Named"/>), as <see cref="SignOf"/>
    /// gives it; null for any other name.</summary>
    public static string? SignIn(string named)
    {
        int at = named.IndexOf(Operator, StringComparison.Ordinal);
        if (at != 0 && !(named.StartsWith(ImplicitOperator, StringComparison.Ordinal) || named.StartsWith(ExplicitOperator, StringComparison.Ordinal)))
        {
            return null;
        }
        string sign = named[(at + Operator.Length)..];
        sign = sign.StartsWith("checked ", StringComparison.Ordinal) ? sign["checked ".Length..] : sign;
        return at == 0 ? sign : $"({sign})";
    }

    private const string Operator = "operator ";
    private const string ImplicitOperator = "implicit operator ";
    private const string ExplicitOperator = "explicit operator ";

    /// <summary>The sign of the operator a method's metadata name is of, and whether it is the one a checked context runs.</summary>
    private static (string Sign, bool IsChecked)? Read(string method)
    {
        const string prefix = "op_";
        const string checkedPrefix = "op_Checked";
        if (!method.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }
        bool isChecked = method.StartsWith(checkedPrefix, StringComparison.Ordinal);
        return Signs.TryGetValue(method[(isChecked ? checkedPrefix : prefix).Length..], out string? sign) ? (sign, isChecked) : null;
    }

    /// <summary>C#'s operators' signs by their metadata names, past their op_.</summary>
    private static readonly Dictionary<string, string> Signs = new(StringComparer.Ordinal)
    {
        ["Addition"] = "+", ["Subtraction"] = "-", ["Multiply"] = "*", ["Division"] = "/", ["Modulus"] = "%",
        ["UnaryPlus"] = "+", ["UnaryNegation"] = "-", ["LogicalNot"] = "!", ["OnesComplement"] = "~", ["Increment"] = "++", ["Decrement"] = "--",
        ["True"] = "true", ["False"] = "false",
        ["Equality"] = "==", ["Inequality"] = "!=", ["LessThan"] = "<", ["LessThanOrEqual"] = "<=", ["GreaterThan"] = ">", ["GreaterThanOrEqual"] = ">=",
        ["BitwiseAnd"] = "&", ["BitwiseOr"] = "|", ["ExclusiveOr"] = "^", ["LeftShift"] = "<<", ["RightShift"] = ">>", ["UnsignedRightShift"] = ">>>",
        ["AdditionAssignment"] = "+=", ["SubtractionAssignment"] = "-=", ["MultiplicationAssignment"] = "*=", ["DivisionAssignment"] = "/=",
        ["ModulusAssignment"] = "%=", ["BitwiseAndAssignment"] = "&=", ["BitwiseOrAssignment"] = "|=", ["ExclusiveOrAssignment"] = "^=",
        ["LeftShiftAssignment"] = "<<=", ["RightShiftAssignment"] = ">>=", ["UnsignedRightShiftAssignment"] = ">>>=",
        ["IncrementAssignment"] = "++", ["DecrementAssignment"] = "--",
    };
}
