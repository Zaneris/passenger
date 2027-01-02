namespace Passenger.Host;

/// <summary>A Visual Basic project's compiler arguments as its design-time build gives them, read back as Vbc wrote them.
/// MSBuild off Windows writes a task's output items with each backslash a slash, as it would a path's, so a define's
/// quoted text (<c>_MyType=\"Empty\"</c>) reaches the server as <c>_MyType=/"Empty/"</c>, which its parser reads as no
/// such value: the compilation then embeds My's Windows Forms types, an error with no place that fails Hot Reload's
/// every apply.</summary>
public static class VisualBasicArguments
{
    /// <summary>The arguments with each define's escaped quote as Vbc writes it, off Windows; as they are on Windows.</summary>
    public static string[] AsWritten(string[] arguments) => OperatingSystem.IsWindows() ? arguments : Unslashed(arguments);

    /// <summary>Each <c>/define:</c> argument's <c>/"</c> back to <c>\"</c>: Vbc puts a backslash only before a quote there.</summary>
    public static string[] Unslashed(string[] arguments) =>
        [.. arguments.Select(argument => IsDefine(argument) ? argument.Replace("/\"", "\\\"", StringComparison.Ordinal) : argument)];

    private static bool IsDefine(string argument) =>
        argument.Length > 1 && argument[0] is '/' or '-'
        && (argument.AsSpan(1).StartsWith("define:", StringComparison.OrdinalIgnoreCase) || argument.AsSpan(1).StartsWith("d:", StringComparison.OrdinalIgnoreCase));
}
