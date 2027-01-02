using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

namespace Passenger.WindowsForms;

/// <summary>Line ends as an app written for Windows has them, "\r\n", wherever its own code has .NET write one. What .NET, a library or
/// another program made ends its lines as the system does, so a text the app splits or replaces by <see cref="NewLine"/> is read by either
/// end, told by that very object: an app that names an end itself gets what it names. Looking for a place by it is .NET's own, as
/// the app counts on from there by the two letters. <see cref="KeepName"/> has all of it be the system's.</summary>
[DebuggerNonUserCode]
public static class LineEnds
{
    /// <summary>The name of the attribute (AssemblyMetadata) by which an app's build keeps the system's ends; its value says true.</summary>
    public const string KeepName = "Passenger.Forms.SystemLineEnds";

    /// <summary>Either end, the longer first, as a split takes the first that fits.</summary>
    private static readonly string[] Either = ["\r\n", "\n"];

    /// <summary>Whether the app's ends are others than the system's.</summary>
    internal static bool Differ { get; } = !OperatingSystem.IsWindows() && !IsKept(Assembly.GetEntryAssembly());

    /// <summary>What ends a line of the app's; an object of its own, which no text the app has is.</summary>
    internal static string New { get; } = Differ ? new string(['\r', '\n']) : Environment.NewLine;

    internal static bool IsKept(Assembly? app) => app?.GetCustomAttributes<AssemblyMetadataAttribute>().Any(each => each.Key == KeepName && bool.TryParse(each.Value, out bool keeps) && keeps) == true;

    /// <summary>A writer .NET made, its lines ended as the app's.</summary>
    internal static T Windows<T>(T writer) where T : TextWriter
    {
        writer.NewLine = New;
        return writer;
    }

    /// <summary>A writer to a stream. What is read here, by a program started or on the console, has the system's ends.</summary>
    internal static StreamWriter To(Stream stream, Encoding? encoding, int bufferSize, bool leaveOpen) =>
        Differ && stream is AnonymousPipeClientStream or AnonymousPipeServerStream ? new ProgramInput(stream, encoding, bufferSize, leaveOpen)
        : new StreamWriter(stream, encoding, bufferSize, leaveOpen) { NewLine = stream?.GetType().Assembly == typeof(Console).Assembly ? Environment.NewLine : New };

    /// <summary>A text .NET made with the system's ends, with the app's.</summary>
    private static string? Fit(string? text) => Differ ? text?.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", New, StringComparison.Ordinal) : text;

    private static bool IsNew(string? text) => Differ && ReferenceEquals(text, New);

    private static string[]? Fit(string[]? separators) => separators is not null && Array.Exists(separators, IsNew) ? [.. separators.SelectMany(each => IsNew(each) ? Either : [each])] : separators;

    [InsteadOf(typeof(Environment), "get_NewLine")]
    public static string NewLine() => New;

    [InsteadOf(typeof(StringBuilder), "AppendLine")]
    public static StringBuilder AppendLine(StringBuilder on) => on.Append(New);

    [InsteadOf(typeof(StringBuilder), "AppendLine")]
    public static StringBuilder AppendLine(StringBuilder on, string? value) => on.Append(value).Append(New);

    [InsteadOf(typeof(StringBuilder), "AppendLine")]
    public static StringBuilder AppendLine(StringBuilder on, [InterpolatedStringHandlerArgument(nameof(on))] ref StringBuilder.AppendInterpolatedStringHandler handler) => on.Append(ref handler).Append(New);

    [InsteadOf(typeof(StringBuilder), "AppendLine")]
    public static StringBuilder AppendLine(StringBuilder on, IFormatProvider? provider, [InterpolatedStringHandlerArgument(nameof(on), nameof(provider))] ref StringBuilder.AppendInterpolatedStringHandler handler) => on.Append(provider, ref handler).Append(New);

    [InsteadOf(typeof(StringWriter), ".ctor")]
    public static StringWriter NewStringWriter() => Windows(new StringWriter(CultureInfo.CurrentCulture));

    [InsteadOf(typeof(StringWriter), ".ctor")]
    public static StringWriter NewStringWriter(IFormatProvider? formatProvider) => Windows(new StringWriter(formatProvider));

    [InsteadOf(typeof(StringWriter), ".ctor")]
    public static StringWriter NewStringWriter(StringBuilder sb) => Windows(new StringWriter(sb, CultureInfo.CurrentCulture));

    [InsteadOf(typeof(StringWriter), ".ctor")]
    public static StringWriter NewStringWriter(StringBuilder sb, IFormatProvider? formatProvider) => Windows(new StringWriter(sb, formatProvider));

    [InsteadOf(typeof(string), "ReplaceLineEndings")]
    public static string ReplaceLineEndings(string on) => on.ReplaceLineEndings(New);

    [InsteadOf(typeof(string), "Split")]
    public static string[] Split(string on, string? separator, StringSplitOptions options) => IsNew(separator) ? on.Split(Either, options) : on.Split(separator, options);

    [InsteadOf(typeof(string), "Split")]
    public static string[] Split(string on, string? separator, int count, StringSplitOptions options) => IsNew(separator) ? on.Split(Either, count, options) : on.Split(separator, count, options);

    [InsteadOf(typeof(string), "Split")]
    public static string[] Split(string on, string[]? separator, StringSplitOptions options) => on.Split(Fit(separator), options);

    [InsteadOf(typeof(string), "Split")]
    public static string[] Split(string on, string[]? separator, int count, StringSplitOptions options) => on.Split(Fit(separator), count, options);

    [InsteadOf(typeof(string), "Replace")]
    public static string Replace(string on, string oldValue, string? newValue) => IsNew(oldValue) ? ReplaceEither(on, newValue) : on.Replace(oldValue, newValue);

    [InsteadOf(typeof(string), "Replace")]
    public static string Replace(string on, string oldValue, string? newValue, StringComparison comparisonType) => IsNew(oldValue) ? ReplaceEither(on, newValue) : on.Replace(oldValue, newValue, comparisonType);

    private static string ReplaceEither(string on, string? newValue) => on.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", newValue, StringComparison.Ordinal);

    [InsteadOf(typeof(Exception), "get_StackTrace", IsVirtual = true)]
    public static string? StackTrace(Exception on) => Fit(on.StackTrace);

    [InsteadOf(typeof(Environment), "get_StackTrace")]
    public static string StackTrace() => Fit(Environment.StackTrace)!;

    /// <summary>What an app writes to a program it started goes by one writer, however often it asks for it.</summary>
    private static readonly ConditionalWeakTable<StreamWriter, ProgramInput> Inputs = [];

    [InsteadOf(typeof(Process), "get_StandardInput")]
    public static StreamWriter StandardInput(Process on) => Differ ? Inputs.GetValue(on.StandardInput, given => new ProgramInput(given.BaseStream, given.Encoding, -1, leaveOpen: false) { AutoFlush = given.AutoFlush }) : on.StandardInput;
}
