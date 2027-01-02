using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Resources;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;

namespace Passenger.UnitTests.Roslyn;

/// <summary>What C#'s refactorings refuse in the words they are asked, the one rule the extension refuses by and each
/// dialog checks its options by: a new file's name that is a path, a namespace that is no name, and a signature's
/// parameter nested too deeply to read as its declaration will be made; and every word the extension answers, which the
/// window says from its resources as the extension writes it in English.</summary>
public sealed class RefactoringChecksTests
{
    private static readonly Signature Scale = new(null, "method", "Calc", "public static", "Scale", "int",
        [new Parameter("", "int", "value", ""), new Parameter("", "int", "factor", "")], false);

    [Fact]
    public void Refactorings_refuse_in_the_words_asked_and_the_window_says_the_extensions_words_from_its_resources() => Cases.All(
        ("a new file's name is a C# file's name, never a path", () => Cases.Each<(string, string?)>(
        [
            ("IOrder.CS", null),
            ("sub/IOrder.cs", "'sub/IOrder.cs' is not a file name"),
            ("sub\\IOrder.cs", "'sub\\IOrder.cs' is not a file name"),
        ], row => Assert.Equal(row.Item2, RefactoringChecks.WhyNotFileName(row.Item1)?.English))),
        ("a namespace is read part by part, each trimmed", () => Cases.Each<(string, string?)>(
        [
            ("Shop.Sales", null),
            (" Shop . Reports ", "'Order' is already in namespace 'Shop.Reports'"),
            ("Shop.class", "'Shop.class' is not a valid namespace name"),
        ], row => Assert.Equal(row.Item2, RefactoringChecks.WhyNotNamespace(row.Item1, "Order", "Shop.Reports")?.English))),
        ("a parameter whose type or value reads alone but not as its declaration is refused saying it is nested too deeply", () =>
        {
            string type = string.Concat(Enumerable.Repeat("List<", 1000)) + "int" + new string('>', 1000);
            string value = new string('(', 1000) + "1" + new string(')', 1000);
            Assert.Null(WhyNot(Kept(0) with { Type = "List<int>" }, Kept(1)));
            Assert.Equal("A parameter is nested too deeply to read", WhyNot(Kept(0) with { Type = type }, Kept(1)));
            Assert.Equal("A parameter is nested too deeply to read", WhyNot(Kept(0), Kept(1) with { DefaultValue = value }));
            Assert.Equal("A parameter's type is nested too deeply to read", WhyNot(Kept(0) with { Type = "List<" + type + ">" }, Kept(1)));
            Assert.NotNull(RefactoringChecks.Declared("", "List<int>", "value", "null"));
        }),
        ("a parameter written whole where its type goes reads as its modifier, type and name, a type alone or one with a default as none", () => Cases.Each<(string, (string, string, string)?)>(
        [
            ("string note", ("", "string", "note")),
            ("Dictionary<string, int> map", ("", "Dictionary<string, int>", "map")),
            ("ref int count", ("ref", "int", "count")),
            ("string", null),
            ("int count = 1", null),
            ("int a, int b", null),
            ("int a) x", null),
            ("", null),
        ], row => Assert.Equal(row.Item2, RefactoringChecks.WrittenWhole(row.Item1)))),
        ("every word the extension answers is its key's in the window's resources, which say it as the extension writes it", () =>
        {
            MethodInfo[] members = [.. typeof(Wordings).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Where(m => m.ReturnType == typeof(Wording) && m.Name is not (nameof(Wordings.Verbatim) or nameof(Wordings.Listed)))];
            ResourceSet english = new ResourceManager(typeof(ExtensionWords)).GetResourceSet(CultureInfo.InvariantCulture, true, false)!;
            Assert.Equal([.. english.Cast<DictionaryEntry>().Select(e => (string)e.Key).Order(StringComparer.Ordinal)],
                [.. members.Select(m => m.Name.Replace("get_", string.Empty, StringComparison.Ordinal)).Order(StringComparer.Ordinal)]);
            foreach (MethodInfo member in members)
            {
                foreach (bool first in (bool[])[true, false])
                {
                    Wording wording = (Wording)member.Invoke(null, [.. member.GetParameters().Select(p => Sample(p.ParameterType, first))])!;
                    Words said = wording.Said;
                    Assert.False(said.IsVerbatim, $"{member.Name} is said as the extension writes it, its key or arguments not ExtensionWords.resx's");
                    Assert.Equal(wording.English, said.English);
                }
            }
            Wording listed = Wordings.Listed([Wordings.Quoted("Circle"), Wordings.Quoted("Square"), Wordings.Quoted("Shape")]);
            Assert.Equal("'Circle', 'Square' and 'Shape'", listed.Said.English);
        }));

    /// <summary>An argument for a Wordings member: a name, a count of one or three, either choice, the first or last of a kind,
    /// words of a key or a list of them.</summary>
    private static object Sample(Type type, bool first) => type == typeof(string) ? "Order"
        : type.IsEnum ? Enum.GetValues(type).GetValue(first ? 0 : Enum.GetValues(type).Length - 1)!
        : type == typeof(int) ? (first ? 1 : 3)
        : type == typeof(bool) ? first
        : type == typeof(Wording) ? Wordings.Quoted("Shop")
        : type == typeof(IReadOnlyList<Wording>) ? (first ? [Wordings.Quoted("Shop")] : new List<Wording> { Wordings.Quoted("Shop"), Wordings.SomeCode, Wordings.Quoted("Till") })
        : throw new ArgumentException($"No sample of {type}");

    private static string? WhyNot(params ParameterChange[] parameters) => RefactoringChecks.WhyNotSignature(Scale, "Scale", "int", parameters)?.English;

    private static ParameterChange Kept(int from) => new(from, "", Scale.Parameters[from].Type, Scale.Parameters[from].Name, "", "");
}
