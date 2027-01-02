using System.Reflection;

namespace Passenger.Inspector;

/// <summary>Which values say what they are by the framework's code alone: a preview, which shows a page nobody runs, reads a
/// value's words only where no code of the app's would run for them.</summary>
internal static class FrameworkTypes
{
    /// <summary>The public key tokens .NET, WPF and the libraries they bring are signed with.</summary>
    private static readonly HashSet<string> Tokens = new(StringComparer.Ordinal)
    {
        "7CEC85D7BEA7798E", "B03F5F7F11D50A3A", "B77A5C561934E089", "CC7B13FFCD2DDD51", "31BF3856AD364E35", "ADB9793829DDAE60",
    };

    /// <summary>Whether a value of a type is told, compared and written by the framework's code alone: a type of its own, whose
    /// arguments are too (a pair's words are its parts'), or an enum, whose names the framework reads whoever declares it.</summary>
    public static bool Speaks(Type type) => type.IsEnum
        || (IsOwn(type.Assembly) && (type.IsArray ? type.GetElementType() is { } element && Speaks(element) : !type.IsGenericType || type.GetGenericArguments().All(Speaks)));

    private static bool IsOwn(Assembly assembly) => assembly.GetName().GetPublicKeyToken() is { Length: > 0 } token && Tokens.Contains(Convert.ToHexString(token));
}
