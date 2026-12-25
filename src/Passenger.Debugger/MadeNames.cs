using System.Globalization;
using Microsoft.CodeAnalysis.CSharp.Symbols;

namespace Passenger.Debugger;

/// <summary>What a compiler made a name for.</summary>
internal enum MadeKind
{
    /// <summary>None: the name is as its code writes it.</summary>
    None,

    /// <summary>The class or struct a lambda's or a local function's captures live in.</summary>
    Closure,

    /// <summary>The type an async method's or an iterator's code runs in.</summary>
    StateMachine,

    /// <summary>A lambda's method.</summary>
    Lambda,

    /// <summary>A local function's method.</summary>
    LocalFunction,

    /// <summary>The field a closure or a state machine holds the user's 'this' in, or a lambda's closure.</summary>
    This,

    /// <summary>The field or local a closure is reached through: another's parent, or a state machine's of a scope.</summary>
    Link,

    /// <summary>A variable captured or carried by a closure or a state machine, under another name than its own.</summary>
    Variable,

    /// <summary>The object a query clause's range variables are carried in.</summary>
    RangeVariables,

    /// <summary>Anything else of the compiler's own.</summary>
    Other,
}

/// <summary>A name in metadata as the C# or the Visual Basic compiler makes one: what it is for, the name its code writes of a
/// variable it carries, and the slot of one a state machine holds, by which its scope is told. Visual Basic's are told by a
/// '$', which neither language's own names hold.</summary>
internal readonly record struct MadeName(MadeKind Kind, string? Variable = null, int? Slot = null)
{
    private const string VisualBasicClosure = "$VB$Closure_";
    private const string VisualBasicLambda = "_Lambda$__";

    /// <summary>What the fields Visual Basic's Static locals are kept in begin with.</summary>
    public const string StaticLocalPrefix = "$STATIC$";

    /// <summary>Whether a method's name is one the Visual Basic compiler gives a lambda's, which says nothing of the method it is
    /// written in, as the C# compiler's does.</summary>
    public static bool IsVisualBasicLambda(string name) => name.StartsWith(VisualBasicLambda, StringComparison.Ordinal);

    /// <summary>The name of a Visual Basic Static local, a field of its method's type ("$STATIC$AddLine$20288E$calls", the
    /// method's signature between), where the method given declares it; null for any other field, the one saying whether it is
    /// set yet among them.</summary>
    public static string? StaticLocal(string field, string method, ReadOnlySpan<byte> signature)
    {
        if (!field.StartsWith(StaticLocalPrefix, StringComparison.Ordinal) || field.EndsWith("$Init", StringComparison.Ordinal))
        {
            return null;
        }
        System.Text.StringBuilder declared = new(StaticLocalPrefix);
        declared.Append(method).Append('$');
        foreach (byte each in signature)
        {
            declared.Append(CultureInfo.InvariantCulture, $"{each:X}");
        }
        return After(field, declared.Append('$').ToString());
    }

    public static MadeName Of(string? name)
    {
        if (name is null || !name.Contains('$', StringComparison.Ordinal) && !name.Contains('<', StringComparison.Ordinal))
        {
            return default;
        }
        if (GeneratedNameParser.TryParseGeneratedName(name, out GeneratedNameKind kind, out int open, out int close))
        {
            int? slot = GeneratedNameParser.TryParseSlotIndex(name, out int parsed) ? parsed : null;
            return kind switch
            {
                GeneratedNameKind.None => default,
                GeneratedNameKind.LambdaDisplayClass => new(MadeKind.Closure),
                GeneratedNameKind.StateMachineType => new(MadeKind.StateMachine),
                GeneratedNameKind.LambdaMethod => new(MadeKind.Lambda),
                GeneratedNameKind.LocalFunction => new(MadeKind.LocalFunction),
                GeneratedNameKind.ThisProxyField => new(MadeKind.This),
                GeneratedNameKind.DisplayClassLocalOrField => new(MadeKind.Link, null, slot),
                GeneratedNameKind.HoistedLocalField => new(MadeKind.Variable, name[(open + 1)..close], slot),
                GeneratedNameKind.TransparentIdentifier => new(MadeKind.RangeVariables),
                _ => new(MadeKind.Other),
            };
        }
        return OfVisualBasic(name);
    }

    private static MadeName OfVisualBasic(string name)
    {
        if (name.StartsWith(Core.CompilerNames.VisualBasicClosure, StringComparison.Ordinal))
        {
            return new(MadeKind.Closure);
        }
        if (name.StartsWith("VB$StateMachine_", StringComparison.Ordinal))
        {
            return new(MadeKind.StateMachine);
        }
        if (IsVisualBasicLambda(name))
        {
            return new(MadeKind.Lambda);
        }
        if (name == "$VB$Me")
        {
            return new(MadeKind.This);
        }
        if (name.StartsWith(VisualBasicClosure, StringComparison.Ordinal) || name.StartsWith("$VB$NonLocal_", StringComparison.Ordinal))
        {
            return new(MadeKind.Link);
        }
        if (After(name, "$VB$Local_") is { } captured)
        {
            return new(MadeKind.Variable, captured);
        }
        if (After(name, "$VB$ResumableLocal_") is { } held && held.LastIndexOf('$') is > 0 and int slotted
            && int.TryParse(held.AsSpan(slotted + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int slot))
        {
            return held.StartsWith(VisualBasicClosure, StringComparison.Ordinal) ? new(MadeKind.Link, null, slot) : new(MadeKind.Variable, held[..slotted], slot);
        }
        return name.StartsWith('$') || name.StartsWith("VB$", StringComparison.Ordinal) ? new(MadeKind.Other) : default;
    }

    private static string? After(string name, string prefix) => name.StartsWith(prefix, StringComparison.Ordinal) && name.Length > prefix.Length ? name[prefix.Length..] : null;
}
