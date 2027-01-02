extern alias Analyzers;

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Analyzers::Passenger.Analyzers;

namespace Passenger.UnitTests.Analyzers;

/// <summary>The words rules over code compiled in memory, turned on as .editorconfig turns them on. PSG0012 (<see cref="UnextractedWords"/>):
/// words written in the code, a constant's too, English for agents and logs ([EnglishOnly]) or an enum's name made Words, a control's words or a
/// listed item, Words made a string or said in one language and made Words again, are flagged; a name, words with no letter,
/// Words given whole and code marked [VerbatimWords] pass, but where a sweep asks (an exception's message, given to
/// Words.Verbatim too). PSG0014 (<see cref="AgentsWords"/>), where agents read: Words made a string, given as an object or read as Shown. PSG0013 (<see cref="WordsComparisons"/>): Words
/// compared with a string. PSG0015 (<see cref="WordsGivenAsObjects"/>): Words given to a control as an object. PSG0016
/// (<see cref="UnwordedFailures"/>): a failure made from a message written in the code; an argument's exception, one only a
/// bug reaches and one made where [VerbatimWords] marks an agent's words pass. PSG0017 (<see cref="WordsThroughStrings"/>): such words kept first in a string, a list or what a delegate
/// or a type's ToString returns, made Words or a control's words further on, a title among them, flagged where written; a name and words kept
/// where [VerbatimWords] marks another program's own pass.</summary>
public class UnextractedWordsTests
{
    [Fact]
    public Task Words_a_person_reads_written_in_the_code_or_compared_with_a_string_are_flagged_and_names_and_resources_pass_but_where_a_sweep_asks() => Cases.EachAsync<(string Code, string? Flagged, string? Sweep)>(
    [
        ("Words w = \"Save all\";", "\"Save all\" is made Words", null),
        ("Words w = $\"Saved {name}\";", "\"Saved {}\" is made Words", null),
        ("TextBlock t = new() { Text = \"Saved\" };", "\"Saved\" is a control's Text", null),
        ("Button b = new(); b.Content = \"Save\";", "\"Save\" is a control's Content", null),
        ("ToolTip.SetTip(new Button(), \"Save every file\");", "\"Save every file\" is a control's Tip", null),
        ("string s = $\"{Words.Verbatim(name)}!\";", "Words are joined into a string", null),
        ("string s = \"in \" + Words.Verbatim(name);", "Words are joined into a string", null),
        ("string s = Words.Verbatim(name).ToString();", "Words are made a string", null),
        ("Words w = Words.Verbatim(name).English;", "Words said in one language (English) are made Words again", null),
        ("Words w = name.Length > 0 ? name : \"Unnamed\";", "\"Unnamed\" is made Words", null),
        ("Words w = name;", null, null),
        ("Words w = \"…\";", null, null),
        ("Words w = Titles.Set;", "\"Set Data Breakpoint\" is made Words", null),
        ("const string save = \"Save\"; Button b = new() { Content = save };", "\"Save\" is a control's Content", null),
        ("Words w = \"Save \" + \"every file\";", "\"Save every file\" is made Words", null),
        ("ListBox l = new() { ItemsSource = new[] { Titles.Set, Titles.Theme } };", "\"Set Data Breakpoint\" is an item a control lists", null),
        ("Words w = Titles.Theme; Words v = Titles.Settings; Words u = Words.Verbatim(Titles.Theme);", null, null),
        ("TextBlock t = new() { Text = name };", null, null),
        ("ShownWords.Set(new TextBlock(), Words.Verbatim(name));", null, null),
        ("Assert.Equal(name, Words.Verbatim(name));", "Equal compares Words with a string", null),
        ("Assert.Equal<object>(\"Saved\", Words.Verbatim(name));", "Equal compares Words with a string", null),
        ("Assert.Equal([name], new List<Words>());", "Equal compares Words with a string", null),
        ("Assert.Contains(name, new List<Words>());", "Contains compares Words with a string", null),
        ("Assert.Equal([(true, name)], new List<(bool, Words)>());", "Equal compares Words with a string", null),
        ("bool same = Words.Verbatim(name).Equals(name);", "Equals compares Words with a string", null),
        ("bool same = Words.Verbatim(name) == name;", "== compares Words with a string", null),
        ("bool same = Words.Verbatim(name) != Words.Verbatim(name);", null, null),
        ("Assert.Equal(\"Saved\", Words.Verbatim(name).English);", null, null),
        ("Assert.Equal(Words.Verbatim(name), Words.Verbatim(name));", null, null),
        ("Words w = new System.Exception().Message;", "new System.Exception().Message, an exception's message, is made Words", "messages"),
        ("Words w = new System.Exception().Message;", null, "verbatim"),
        ("Words w = Words.Verbatim(new System.Exception().Message);", "new System.Exception().Message, an exception's message, is made Words as written", "messages"),
        ("System.Exception? e = null; Words w = Words.Verbatim(e?.InnerException?.Message ?? name);", "e?.InnerException?.Message ?? name, an exception's message, is made Words as written", "messages"),
        ("Words w = Words.Verbatim(new System.Exception().Message);", null, "verbatim"),
        ("Words w = Words.Verbatim(new Parsed(name, 3).Message);", null, "messages"),
        ("Words w = name.Trim();", "name.Trim() is made Words as it is", "messages, verbatim"),
        ("Words w = name;", null, "messages, verbatim"),
        ("Words w = Words.Verbatim(name);", null, "messages, verbatim"),
        ("string s = $\"{Words.Verbatim(name)}!\";", "Words are joined into a string in the person's language", AgentsReading),
        ("string s = \"in \" + Words.Verbatim(name);", "Words are joined into a string in the person's language", AgentsReading),
        ("string s = string.Join(\", \", new List<Words>());", "Words are joined into a string in the person's language", AgentsReading),
        ("string s = Words.Verbatim(name).ToString();", "Words are made a string in the person's language", AgentsReading),
        ("string s = Words.Verbatim(name).Shown;", "Words are read in the person's language (Shown)", AgentsReading),
        ("new System.Text.StringBuilder().Append(Words.Verbatim(name));", "Words are given as an object, said in the person's language", AgentsReading),
        ("string s = $\"{Words.Verbatim(name).English}!\";", null, AgentsReading),
        ("Words w = \"Save all\";", null, AgentsReading),
        ("Button b = new(); b.Content = Words.Verbatim(name);", "A Button's Content takes Words as an object, shown in the language of the moment and never said again", null),
        ("ToolTip.SetTip(new Button(), Words.Verbatim(name));", "ToolTip.SetTip takes Words as an object, shown in the language of the moment and never said again", null),
        ("Button b = new() { [Button.ContentProperty] = Words.Verbatim(name) };", "Button.ContentProperty, set by an indexer, takes Words as an object, shown in the language of the moment and never said again", null),
        ("Button b = new() { [ShownWords.ContentProperty] = Words.Verbatim(name), Tag = Words.Verbatim(name) };", null, null),
        ("throw new System.InvalidOperationException($\"The program {name} is running\");", "This InvalidOperationException is made with \"The program {} is running\"", null),
        ("throw new System.InvalidOperationException(name);", null, null),
        ("throw new System.ArgumentOutOfRangeException(nameof(name), \"Unknown frame type\");", null, null),
        ("throw new System.Diagnostics.UnreachableException($\"The method {name} ended without ret\");", null, null),
        ("throw new Refused(Words.Verbatim(name));", null, null),
        ("throw new Told($\"{name} has ended\");", "This Told is made with \"{} has ended\"", null),
        ("throw ForAgents.Refused();", null, null),
        ("string said = \"Saved every file\"; Words w = said;", "\"Saved every file\" reaches words a person reads by way of said", null),
        ("(int, string) Read() => (1, \"the file is gone\"); (int n, string why) = Read(); Words w = why;",
            "\"the file is gone\" reaches words a person reads by way of Shows.Read's element 2 → why", null),
        ("Words w = new Row(name, Titles.Remove).Place!;", "\"Remove Data Breakpoint\" reaches words a person reads by way of Titles.Remove → Place → Row.Place", null),
        ("string title = \"Trusted Folders\"; Words w = title;", "\"Trusted Folders\" reaches words a person reads by way of title", null),
        ("string named = \"UTF-8 BOM\"; Words w = named;", null, null),
        ("Words w = new Row(name, \"from the file\").Place!;", "\"from the file\" reaches words a person reads by way of Place → Row.Place", null),
        ("string? said = name.Length > 0 ? \"Saved every file\" : null; if (said is { } shown) { TextBlock t = new() { Text = shown }; }",
            "\"Saved every file\" reaches words a person reads by way of said → shown", null),
        ("Words w = new Parsed(\"Expected an expression after it.\", 3).Message;", null, null),
        ("string named = \"Program.cs\"; Words w = named;", null, null),
        ("string said = \"Saved every file\"; System.Console.WriteLine(said);", null, null),
        ("Words w = Numbers.Said(3);", "Numbers.Said writes English for agents and logs, is made Words", null),
        ("TextBlock t = new() { Text = $\"+{Plural.Of(2, \"line\")}\" };", "Plural.Of writes English for agents and logs, is a control's Text", null),
        ("Words w = Words.Verbatim(Numbers.Said(3));", "Numbers.Said writes English for agents and logs, is made Words", null),
        ("Words w = Kind.Failed.ToString();", "Kind.Failed.ToString() names an enum's value in English, is made Words", null),
        ("Words w = $\"{Kind.Failed}\";", "{Kind.Failed} names an enum's value in English, is made Words", null),
        ("System.DateTime at = default; TextBlock t = new() { Text = at.ToString(\"g\") };", "at.ToString(\"g\") writes a moment in a culture and form of its own, is a control's Text", null),
        ("System.DateTimeOffset at = default; Words w = $\"{at:HH:mm}\";", "{at} writes a moment in a culture and form of its own, is made Words", null),
        ("System.DateTime at = default; string day = at.ToString(\"yyyy-MM-dd\"); Words w = day;",
            "at.ToString(\"yyyy-MM-dd\"), a moment written in a culture and form of its own, reaches words a person reads by way of day", null),
        ("System.DateTime at = default; System.Console.WriteLine(at.ToString(\"T\"));", null, null),
        ("ListBox l = new() { ItemsSource = new[] { name, \"Open Files\" } };", "\"Open Files\" is an item a control lists", null),
        ("Words w = Numbers.Words(3); Words v = ForAgents.Said();", null, null),
        ("_ = 0; } sealed class Peer : Avalonia.Automation.Peers.AutomationPeer { protected override string? GetNameCore() => \"Closed list\";",
            "\"Closed list\" is what a screen reader is answered by GetNameCore", null),
        ("_ = 0; } sealed class Peer(Words said) : Avalonia.Automation.Peers.AutomationPeer { protected override string? GetNameCore() => said.Shown; string? Of() => \"Closed list\";", null, null),
        ("string said = Numbers.Said(3); Words w = said;", "Numbers.Said's English for agents and logs reaches words a person reads by way of said", null),
        ("string said = Kind.Failed.ToString(); Words w = said;", "Kind.Failed.ToString(), an enum's value named in English, reaches words a person reads by way of said", null),
        ("string[] listed = [name, \"Open every file\"]; ListBox l = new() { ItemsSource = listed };", "\"Open every file\" reaches words a person reads by way of listed", null),
        ("System.Func<int, string> text = i => \"the file is gone\"; TextBlock t = new() { Text = text(1) };",
            "\"the file is gone\" reaches words a person reads by way of a lambda in Show → text's call", null),
        ("TextBlock t = new() { Text = new Passenger.Lists.Item { Detail = $\"in {name}\" }.Detail };", "\"in {}\" reaches words a person reads by way of Item.Detail", null),
        ("Words w = new Passenger.Lists.Place(\"read by the code\").Shown;", "\"read by the code\" reaches words a person reads by way of Place.Shown", null),
        ("Words w = new Passenger.Lists.Item { Detail = $\"{name}.cs\" }.Detail!;", null, null),
        ("ListBox l = new() { ItemsSource = new List<Timed>() };", "\"no time was measured\" reaches words a person reads by way of Timed.ToString's return", null),
    ], async row =>
    {
        string[] found = await FlaggedAsync(row.Code, row.Sweep);
        string[] expected = row.Flagged is null ? [] : [row.Flagged];
        Assert.True(found.SequenceEqual(expected), $"PSG0012, PSG0013, PSG0014, PSG0015, PSG0016 and PSG0017 said [{string.Join("; ", found)}] of {row.Code}{(row.Sweep is null ? string.Empty : $" swept for {row.Sweep}")}, not [{string.Join("; ", expected)}]");
    }, row => row.Sweep is null ? row.Code : $"{row.Code} swept for {row.Sweep}");

    /// <summary>What a row's sweep says where PSG0014 is on in PSG0012's place, as for the code answering agents.</summary>
    private const string AgentsReading = "agents";

    /// <summary>Stand-ins for Core's Words, Avalonia's controls and the door.</summary>
    private const string Home = """
        namespace Passenger.Core
        {
            public sealed class Words : System.IEquatable<Words>
            {
                public static Words Verbatim(string s) => null!;
                public static implicit operator Words(string s) => null!;
                public string Shown => null!;
                public string English => null!;
                public bool Equals(Words? other) => false;
                public static bool operator ==(Words? left, Words? right) => false;
                public static bool operator !=(Words? left, Words? right) => false;
            }
            public interface IWordedFailure { Words Why { get; } }
            public sealed class Refused(Words why) : System.InvalidOperationException(), IWordedFailure { public Words Why { get; } = why; }
            public sealed class Told(string message) : System.Exception(message), IWordedFailure { public Words Why => Words.Verbatim(message); }
        }
        namespace Avalonia
        {
            public class AvaloniaProperty { }
            public class AvaloniaObject { public object? this[AvaloniaProperty property] { get => null; set { } } public object? Tag { get; set; } }
        }
        namespace Avalonia.Controls
        {
            public class TextBlock : Avalonia.AvaloniaObject { public string? Text { get; set; } }
            public class Button : Avalonia.AvaloniaObject { public static readonly Avalonia.AvaloniaProperty ContentProperty = new(); public object? Content { get; set; } }
            public class ListBox : Avalonia.AvaloniaObject { public System.Collections.IEnumerable? ItemsSource { get; set; } }
            public static class ToolTip { public static void SetTip(Avalonia.AvaloniaObject control, object? tip) { } }
        }
        namespace Avalonia.Automation.Peers
        {
            public abstract class AutomationPeer { protected virtual string? GetNameCore() => null; }
        }
        namespace Passenger.Core
        {
            public enum Kind { Passed, Failed }
            public static class Numbers
            {
                [Passenger.EnglishOnly("Numbers.Words")] public static string Said(long count) => null!;
                public static Words Words(long count) => null!;
            }
            public static class Plural { [Passenger.EnglishOnly("a message whose count chooses its words")] public static string Of(long count, string one) => null!; }
        }
        namespace Area
        {
            public sealed record Row(string Name, string? Place);
            public static class Titles
            {
                public const string Set = "Set Data Breakpoint";
                public const string Remove = "Remove Data Breakpoint";
                public const string Settings = "settings.json";
                [Passenger.VerbatimWords("a theme's name")] public const string Theme = "High Contrast";
            }
            public sealed class Timed { public override string ToString() => "no time was measured"; }
            [Passenger.VerbatimWords("an agent's answer, English in every language")]
            public static class ForAgents
            {
                public static Passenger.Core.Words Said() => "The file is gone";
                public static System.Exception Refused() => new System.InvalidOperationException("The file is gone");
                public static Passenger.Core.Words Failed(System.Exception failure) => Passenger.Core.Words.Verbatim(failure.Message);
            }
            [Passenger.VerbatimWords("a parser's own words, said as written")]
            public sealed record Parsed(string Message, int Start);
        }
        namespace Passenger
        {
            public sealed class VerbatimWordsAttribute(string why) : System.Attribute { }
            public sealed class EnglishOnlyAttribute(string instead) : System.Attribute { }
        }
        namespace Passenger.Editor
        {
            public static class ShownWords
            {
                public static readonly Avalonia.AvaloniaProperty ContentProperty = new();
                public static void Set(Avalonia.AvaloniaObject control, Passenger.Core.Words words) { }
            }
        }
        """;

    private static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.Latest);

    private static readonly SyntaxTree HomeTree = CSharpSyntaxTree.ParseText(Home, ParseOptions);

    /// <summary>Another of Passenger's assemblies, whose types keep strings an assembly over it sets and shows.</summary>
    private static readonly MetadataReference Lists = CSharpCompilation.Create("Passenger.Lists",
        [CSharpSyntaxTree.ParseText("namespace Passenger.Lists { public sealed class Item { public string? Detail { get; init; } } public sealed record Place(string Shown); }", ParseOptions)],
        PlatformReferences.System, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable)).ToMetadataReference();

    private static readonly ImmutableArray<DiagnosticAnalyzer> Analyzers =
        [new UnextractedWords(), new WordsComparisons(), new AgentsWords(), new WordsGivenAsObjects(), new UnwordedFailures(), new WordsThroughStrings()];

    private static readonly CSharpCompilation StandardBase = BaseCompilation(agents: false);

    private static readonly CSharpCompilation AgentsBase = BaseCompilation(agents: true);

    private static CSharpCompilation BaseCompilation(bool agents) => CSharpCompilation.Create("Shows", [HomeTree],
        PlatformReferences.System.Add(PlatformReferences.FromAssembly(typeof(Assert).Assembly)).Add(Lists),
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, specificDiagnosticOptions: new Dictionary<string, ReportDiagnostic>
        {
            ["PSG0012"] = agents ? ReportDiagnostic.Suppress : ReportDiagnostic.Warn,
            ["PSG0013"] = ReportDiagnostic.Warn,
            ["PSG0014"] = agents ? ReportDiagnostic.Warn : ReportDiagnostic.Suppress,
            ["PSG0015"] = ReportDiagnostic.Warn,
            ["PSG0016"] = ReportDiagnostic.Warn,
            ["PSG0017"] = ReportDiagnostic.Warn,
        }, nullableContextOptions: NullableContextOptions.Enable));

    /// <summary>The messages PSG0012 (or PSG0014 in its place where agents read), PSG0013, PSG0015 and PSG0016 give over the code, the part
    /// naming what it is before the advice, the folder's .editorconfig asking PSG0012 for the sweep given.</summary>
    private static async Task<string[]> FlaggedAsync(string code, string? sweep)
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText("namespace Area { using System.Collections.Generic; using Xunit; using Passenger.Core; using Passenger.Editor; using Avalonia.Controls;\n"
            + $"public static class Shows {{ public static void Show(string name) {{ {code} }} }} }}", ParseOptions);
        CSharpCompilation compilation = (sweep == AgentsReading ? AgentsBase : StandardBase).AddSyntaxTrees(tree);
        Diagnostic[] errors = [.. compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error)];
        Assert.True(errors.Length == 0, $"The case does not compile:\n{code}\n{string.Join('\n', errors.Select(e => e.ToString()))}");
        ImmutableArray<Diagnostic> found = await compilation.WithAnalyzers(Analyzers,
            new AnalyzerOptions([], new Swept(sweep == AgentsReading ? null : sweep))).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
        return [.. found.Where(d => d.Id is "PSG0012" or "PSG0013" or "PSG0014" or "PSG0015" or "PSG0016" or "PSG0017").Select(d => d.GetMessage(System.Globalization.CultureInfo.InvariantCulture).Split(':')[0])];
    }

    /// <summary>A folder's .editorconfig as the analyzers read it, its only option the sweep it asks for.</summary>
    private sealed class Swept(string? sweep) : AnalyzerConfigOptionsProvider
    {
        private readonly Options options = new(sweep);

        public override AnalyzerConfigOptions GlobalOptions => options;

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => options;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => options;

        private sealed class Options(string? sweep) : AnalyzerConfigOptions
        {
            public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value)
            {
                value = key == UnextractedWords.SweepOption ? sweep : null;
                return value is not null;
            }
        }
    }
}
