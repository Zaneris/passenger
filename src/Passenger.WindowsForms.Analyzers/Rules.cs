using System;
using System.Globalization;
using System.Resources;
using Microsoft.CodeAnalysis;

namespace Passenger.WindowsForms.Analyzers;

/// <summary>What is said of a place in an app's code that does its work on Windows alone. Each is a suggestion: the package's build raises it to a
/// warning where the app is built to run elsewhere, and never to an error.</summary>
internal static class Rules
{
    private const string Category = "OffWindows";

    public static readonly DiagnosticDescriptor Unanswered = Of("PWF1001", nameof(Unanswered), "function", "library");

    public static readonly DiagnosticDescriptor Library = Of("PWF1002", nameof(Library), "function", "library");

    public static readonly DiagnosticDescriptor Component = Of("PWF1003", nameof(Component), "component");

    public static readonly DiagnosticDescriptor Member = Of("PWF1101", nameof(Member), "member");

    public static readonly DiagnosticDescriptor OwnPage = Of("PWF1102", nameof(OwnPage), "member");

    public static readonly DiagnosticDescriptor Program = Of("PWF1201", nameof(Program), "program");

    public static readonly DiagnosticDescriptor Cut = Of("PWF1301", nameof(Cut));

    private static DiagnosticDescriptor Of(string id, string words, params string[] arguments) =>
        new(id, new Finding(words + "Title", []), new Finding(words, arguments), Category, DiagnosticSeverity.Info, isEnabledByDefault: true, new Finding("Help", []));

    /// <summary>A rule's words in the language asked for (Findings.resx), whose arguments go by name, as the compiler takes them: by their place.</summary>
    private sealed class Finding(string key, string[] arguments) : LocalizableString
    {
        private static readonly ResourceManager Findings = new("Passenger.WindowsForms.Analyzers.Findings", typeof(Rules).Assembly);

        private readonly LocalizableResourceString words = new(key, Findings, typeof(Rules));

        protected override string GetText(IFormatProvider? formatProvider)
        {
            string text = words.ToString(formatProvider);
            for (int i = 0; i < arguments.Length; i++)
            {
                text = text.Replace($"{{{arguments[i]}}}", $"{{{i.ToString(CultureInfo.InvariantCulture)}}}");
            }
            return text;
        }

        protected override int GetHash() => StringComparer.Ordinal.GetHashCode(key);

        protected override bool AreEqual(object? other) => other is Finding finding && finding.ToString(CultureInfo.InvariantCulture) == ToString(CultureInfo.InvariantCulture);
    }
}
