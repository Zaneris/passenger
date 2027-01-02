using System.Globalization;

// What the debuggees' sources take of .NET that .NET Framework has not: by the compiler's own rule, a type of the name.
namespace System
{
    public readonly struct DateOnly(int year, int month, int day)
    {
        private readonly DateTime date = new(year, month, day);

        public override string ToString() => date.ToString("M/d/yyyy", CultureInfo.InvariantCulture);
    }

    public readonly struct TimeOnly(int hour, int minute, int second)
    {
        private readonly DateTime time = new(1, 1, 1, hour, minute, second);

        public override string ToString() => time.ToString("h:mm tt", CultureInfo.InvariantCulture);
    }

    internal static class HashCode
    {
        public static int Combine<T1, T2>(T1 first, T2 second) => ((first?.GetHashCode() ?? 0) * 31) + (second?.GetHashCode() ?? 0);
    }
}

namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit;

    [AttributeUsage(AttributeTargets.All)]
    internal sealed class RequiredMemberAttribute : Attribute;

    [AttributeUsage(AttributeTargets.All, AllowMultiple = true)]
    internal sealed class CompilerFeatureRequiredAttribute(string name) : Attribute
    {
        public string Name => name;
    }
}

namespace System.Diagnostics.CodeAnalysis
{
    [AttributeUsage(AttributeTargets.Constructor)]
    internal sealed class SetsRequiredMembersAttribute : Attribute;
}
