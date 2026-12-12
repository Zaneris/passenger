using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.App;
using Passenger.App.Containers;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>Why an action cannot run reads the same wherever it is said, as <see cref="Refusals"/> words it: no string the
/// IDE's code writes is a refusal's words again, whole, with words added, or as one of Refusals' methods makes them.</summary>
[Collection(Beside.Name)]
[SameOnEverySystem]
public sealed class RefusalsTests
{
    /// <summary>The words Refusals' methods make, alone or after what the refusal stopped ("Reformat: "), each hole ({})
    /// where it takes a name or a verb.</summary>
    private static readonly Regex[] Made =
    [
        new(@"(?:^|: )(?:The file|\S+) is read-only$"),
        new(@"(?:^|: )Nothing to .+: no (?:folder is open|executable project)$"),
        new(@"(?:^|: )The AppHost is no longer owned by .+$"),
        new(@"(?:^|: )\{\} is not one of the (?:folder|solution)'s projects(?:$|\W)"),
        new(@"(?:^|: )\{\} is not a project(?:$|[^\w ])"),
        new(@"(?:^|: )\{\}(?: of \{\})? is not running(?:$|\W)"),
        new(@"(?:^|: |; )(?i:t)he tests in \{\} \(\{\}\) could not be found(?:$|\W)"),
        new(@"(?:^|: )No test of \{\} was found(?:$|\W)"),
        new(@"(?:^|: )\{\} tracks no remote's branch to update from$"),
        new(@"(?:^|: )\{\} was not renamed: "),
        new(@"(?:^|: )\{\} changed as it was read$"),
        new(@"(?i:a) (?:file|folder) of the package \{\}, as NuGet restored it"),
        new(@"(?:\b(?:it was|they were)|\{\} was|,) edited meanwhile(?:$|,)"),
        new(@"(?:^|: )Debugging \{\} has ended: "),
        new(@"(?:^|: )\{\} is no address(?:$|\W)"),
        new(@"(?:^|: )The debugger could not read memory at "),
    ];

    [Fact]
    public void A_refusals_words_are_written_only_in_Refusals()
    {
        // Each refusal that takes nothing, in English: Refusals.resx's words and those its members give whole.
        HashSet<string> words = [.. typeof(Refusals).GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(property => property.PropertyType == typeof(Words)).Select(property => ((Words?)property.GetValue(null))?.English).OfType<string>()];
        // A constant's words, more after them or not, alone or after what it stopped, its first letter in either case.
        Regex[] said = [.. words.Select(word => new Regex($@"(?:^|: )(?i:{Regex.Escape(word[..1])}){Regex.Escape(word[1..])}(?:$|\W)"))];
        List<string> found = [];
        foreach ((string relative, SyntaxTree tree) in Sources().Where(s => s.Relative != "src/Passenger.App/Refusals.cs"))
        {
            foreach (SyntaxNode node in tree.GetRoot(TestContext.Current.CancellationToken).DescendantNodes())
            {
                string? written = node switch
                {
                    LiteralExpressionSyntax plain when plain.IsKind(SyntaxKind.StringLiteralExpression) => plain.Token.ValueText,
                    InterpolatedStringExpressionSyntax interpolated => string.Concat(interpolated.Contents.Select(part => part is InterpolatedStringTextSyntax text ? text.TextToken.ValueText : "{}")),
                    _ => null,
                };
                if (written is not null && Made.Concat(said).Any(made => made.IsMatch(written)))
                {
                    found.Add($"{relative}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: \"{written}\"");
                }
            }
        }
        Assert.True(found.Count == 0, $"{found.Count} strings write a refusal's words outside Refusals, so the same want reads differently where an action greys, "
            + $"the status bar says it and an agent is answered, and drifts as one copy changes: say each through Refusals:\n{string.Join("\n", found)}");
    }

    /// <summary>A file's refusal as read-only is the file's own (<see cref="Passenger.App.Workspace.OpenDocument.ReadOnlyWhy"/>,
    /// <see cref="Passenger.App.Workspace.ReadOnlyFiles.Refused"/>), which words one read-only by where it lies as every
    /// refusal of such a file does, a package's naming the package: no code says a file plainly read-only by its name.</summary>
    [Fact]
    public void A_files_read_only_refusal_is_worded_by_the_file_never_by_its_name_alone()
    {
        List<string> found = [];
        foreach ((string relative, SyntaxTree tree) in Sources())
        {
            foreach (InvocationExpressionSyntax call in tree.GetRoot(TestContext.Current.CancellationToken).DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                bool readOnly = call.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ReadOnly", Expression: ExpressionSyntax of } && of.ToString().EndsWith("Refusals", StringComparison.Ordinal)
                    || relative == "src/Passenger.App/Refusals.cs" && call.Expression is IdentifierNameSyntax { Identifier.ValueText: "ReadOnly" };
                if (readOnly && call.ArgumentList.Arguments is [{ Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Name" } }])
                {
                    found.Add($"{relative}:{call.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: {call}");
                }
            }
        }
        Assert.True(found.Count == 0, $"{found.Count} refusals say a file is read-only by its name, so a package's file is refused without naming its package, "
            + $"unlike every other refusal of it: say the file's own ReadOnlyWhy:\n{string.Join("\n", found)}");
    }

    /// <summary>A regex stopped at its time limit is said in one wording wherever it cuts an answer short, Passenger.Text's
    /// (<see cref="Passenger.Text.TextSearch.RegexStopped"/>, which Refusals gives the App): no string of any project's code
    /// words it again or another way.</summary>
    [Fact]
    public void A_regex_stopped_at_its_time_limit_is_said_in_one_wording_across_the_code()
    {
        Regex other = new(@"(?i)took too long and stopped|the pattern given up on|expression ran past");
        List<string> found = [];
        foreach ((string relative, SyntaxTree tree) in Sources("src").Where(s => s.Relative != "src/Passenger.Text/TextSearch.cs"))
        {
            foreach (SyntaxNode node in tree.GetRoot(TestContext.Current.CancellationToken).DescendantNodes())
            {
                string? written = node switch
                {
                    LiteralExpressionSyntax plain when plain.IsKind(SyntaxKind.StringLiteralExpression) => plain.Token.ValueText,
                    InterpolatedStringExpressionSyntax interpolated => string.Concat(interpolated.Contents.Select(part => part is InterpolatedStringTextSyntax text ? text.TextToken.ValueText : "{}")),
                    _ => null,
                };
                if (written is not null && other.IsMatch(written))
                {
                    found.Add($"{relative}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: \"{written}\"");
                }
            }
        }
        Assert.True(found.Count == 0, $"{found.Count} strings word a regex stopped at its time limit apart from TextSearch.RegexStopped, so one stop reads "
            + $"differently where a search, a check or a declaration says it: say it through TextSearch.RegexStopped (Refusals.RegexStopped in the App):\n{string.Join("\n", found)}");
    }

    /// <summary>That nothing is debugged is said in one wording wherever it is said (the Debug window's tabs, a refusal, an
    /// agent's answer): Refusals.NothingDebugged, the debugger's own words; no other words of any project say it another way.</summary>
    [Fact]
    public void Nothing_debugged_is_said_in_one_wording_across_the_words()
    {
        Regex other = new(@"(?i)\bnot debugging\b|\bnothing (?:is )?(?:being )?debugged\b|\bno program is (?:being )?debugged\b");
        string root = Debugging.Helpers.Debuggees.Root;
        string[] found = [.. Directory.EnumerateFiles(Path.Combine(root, "src"), "*.resx", SearchOption.AllDirectories)
            .Where(file => Path.GetFileName(file).Count(c => c == '.') == 1 && Path.GetFileName(file) != "DebuggerWords.resx")
            .SelectMany(file => System.Xml.Linq.XDocument.Load(file).Root!.Elements("data")
                .Where(data => other.IsMatch((string?)data.Element("value") ?? string.Empty))
                .Select(data => $"{Path.GetRelativePath(root, file).Replace('\\', '/')}: {(string?)data.Attribute("name")} \"{(string?)data.Element("value")}\""))];
        Assert.True(found.Length == 0, $"{found.Length} words say nothing is debugged apart from Refusals.NothingDebugged, so one state reads differently in "
            + $"the Debug window's tabs, a greyed action and an agent's answer: say it through Refusals.NothingDebugged:\n{string.Join("\n", found)}");
        Assert.Matches(other, "Not debugging");
    }

    /// <summary>Why a folder has no C# language server is said in one wording wherever something greys or is refused for
    /// want of one: <see cref="ProjectSession.WhyNoCSharp"/>, the folder untrusted or having none, the only code naming
    /// Refusals.NoCSharp; no other words say whole that none runs or that it is not running (#2997).</summary>
    [Fact]
    public void Why_a_folder_has_no_CSharp_server_is_said_in_one_wording()
    {
        List<string> found = [.. Sources().Where(s => s.Relative != "src/Passenger.App/ProjectSession.cs")
            .SelectMany(s => s.Tree.GetRoot(TestContext.Current.CancellationToken).DescendantNodes().OfType<MemberAccessExpressionSyntax>()
                .Where(named => named.Name.Identifier.ValueText == nameof(Refusals.NoCSharp) && named.Expression.ToString().EndsWith("Refusals", StringComparison.Ordinal))
                .Select(named => $"{s.Relative}:{named.GetLocation().GetLineSpan().StartLinePosition.Line + 1}"))];
        Regex other = new(@"(?i)^(?:the )?C# language server is not running$|^no C# language server runs\b");
        string root = Debugging.Helpers.Debuggees.Root;
        found.AddRange(Directory.EnumerateFiles(Path.Combine(root, "src"), "*.resx", SearchOption.AllDirectories)
            .Where(file => Path.GetFileName(file).Count(c => c == '.') == 1)
            .SelectMany(file => System.Xml.Linq.XDocument.Load(file).Root!.Elements("data")
                .Where(data => other.IsMatch((string?)data.Element("value") ?? string.Empty)
                    && !(Path.GetFileName(file) == "Refusals.resx" && (string?)data.Attribute("name") is nameof(Refusals.NoCSharp) or nameof(Refusals.CSharpNotRunning)))
                .Select(data => $"{Path.GetRelativePath(root, file).Replace('\\', '/')}: {(string?)data.Attribute("name")} \"{(string?)data.Element("value")}\"")));
        Assert.True(found.Count == 0, $"{found.Count} places say a folder has no C# language server apart from ProjectSession.WhyNoCSharp, so one state reads "
            + $"differently where the map, an inspection or an agent's tool is refused: say it through WhyNoCSharp, or the server's own state:\n{string.Join("\n", found)}");
    }

    /// <summary>A container action refused reads whole in the person's language: in the pseudo-locale, which says each of a
    /// resource's words otherwise, no action or kind the engine's command names stands in it as English (#2722).</summary>
    [Fact]
    public void A_container_actions_refusal_reads_whole_in_the_persons_language()
    {
        UiLanguage pseudo = UiLanguage.Of(UiLanguage.PseudoTag, Passenger.App.Settings.LanguageSetting.Carried)!;
        string[] actions = ["start", "stop", "restart", "pause", "remove", "pull"];
        Regex english = new(@"\b(?:start|stop|restart|pause|remove|pull|image|volume|network)\b", RegexOptions.IgnoreCase);
        List<string> said = [.. actions.Select(action => ContainerWords.Cannot(action, "web").In(pseudo))];
        foreach (string kind in (string[])["image", "volume", "network"])
        {
            ContainerRow row = new(ContainerRowKind.Image, 1, kind, "web")
            {
                Object = new EngineObject(kind, "0123456789ab", "web", "", new Dictionary<string, string>()),
            };
            said.AddRange(actions.Select(action => ContainerCommands.For(action, row).WhyNot).OfType<Words>().Select(why => why.In(pseudo)));
        }
        string[] found = [.. said.Where(words => english.IsMatch(words))];
        Assert.True(said.Count > actions.Length && found.Length == 0, $"{found.Length} container refusals say the engine's English word in the pseudo-locale, so a person "
            + $"reads it in English inside their own language's sentence: {string.Join("; ", found)}");
    }

    /// <summary>The places whose pages offer the program they are the home of, any page of theirs counting as its download.</summary>
    private static readonly HashSet<string> SoftwareHomes = new(StringComparer.OrdinalIgnoreCase)
    {
        "dotnet.microsoft.com", "visualstudio.microsoft.com", "nodejs.org", "bun.sh", "deno.com", "pnpm.io", "yarnpkg.com", "rustup.rs",
        "git-scm.com", "docker.com", "www.docker.com", "desktop.docker.com", "godotengine.org", "developer.apple.com", "developer.android.com",
        "adoptium.net", "java.com", "www.java.com", "python.org", "www.python.org", "unity.com",
    };

    /// <summary>The addresses a page of downloads may begin with that Passenger reads as data, never offering a program, each
    /// with why.</summary>
    private static readonly (string Address, string Why)[] DataAddresses =
    [
        ("https://msdl.microsoft.com/download/symbols", "Microsoft's symbol server, whose PDBs the debugger reads as data (SymbolKey)"),
        ("https://symbols.nuget.org/download/symbols", "NuGet's symbol server, whose PDBs the debugger reads as data (SymbolKey)"),
    ];

    /// <summary>The places of the repository whose words reach a person: the app's sources, the site's pages and their words
    /// in every language, and the README.</summary>
    private static readonly string[] Shown = ["src", "site-src", "tools/site-words", "README.md"];

    /// <summary>The folders of src whose files Passenger carries as their makers wrote them, read as data, with why.</summary>
    private static readonly (string Folder, string Why)[] CarriedAsWritten =
    [
        ("src/Passenger.Lsp/WebServers/schemas/", "the JSON schemas the web servers read, their makers' documentation kept whole (CarriedSchemasTests)"),
    ];

    /// <summary>No link to or download of software Passenger doesn't make: where an SDK or program is missing, Passenger
    /// names it and the version needed, never an install, a download or a download page's link. No address in the app's
    /// sources, the site's or the README (<see cref="Shown"/>: code, words in every language, markup, build files) reads as
    /// such a page, by its words or its place (<see cref="SoftwareHomes"/>), but Passenger's own (its repository, its site)
    /// and the data it reads (<see cref="DataAddresses"/>), so a changed line cannot point a person elsewhere (#3000).</summary>
    [Fact]
    public void No_source_links_to_or_offers_a_download_of_software_Passenger_does_not_make()
    {
        Regex address = new(@"https?://[^\s""'<>()\[\]{}`\\]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        Regex download = new(@"download|install|setup|/releases(?:/|$)|get-?started|getting-started", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        Regex own = new(@"^https?://(?:(?:www\.)?passenger-ide\.net|github\.com/Zaneris/passenger|api\.github\.com/repos/Zaneris/passenger)(?:[/?#]|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        string root = Debugging.Helpers.Debuggees.Root;
        List<string> found = [];
        IEnumerable<string> files = Shown.Select(place => Path.Combine(root, place))
            .SelectMany(place => File.Exists(place) ? (IEnumerable<string>)[place] : Directory.EnumerateFiles(place, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal));
        foreach (string file in files)
        {
            string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative.Contains("/obj/", StringComparison.Ordinal) || relative.Contains("/bin/", StringComparison.Ordinal) || relative.Contains("/node_modules/", StringComparison.Ordinal)
                || relative.Contains("/.astro/", StringComparison.Ordinal) || CarriedAsWritten.Any(c => relative.StartsWith(c.Folder, StringComparison.Ordinal)) || File.ReadAllBytes(file) is var bytes && bytes.Contains((byte)0))
            {
                continue;
            }
            string[] lines = File.ReadAllLines(file);
            for (int line = 0; line < lines.Length; line++)
            {
                foreach (Match link in address.Matches(lines[line]))
                {
                    string named = link.Value.TrimEnd('.', ',', ';', ':');
                    bool home = Uri.TryCreate(named, UriKind.Absolute, out Uri? uri) && SoftwareHomes.Contains(uri.Host);
                    if ((home || download.IsMatch(named)) && !own.IsMatch(named) && !DataAddresses.Any(d => named.StartsWith(d.Address, StringComparison.OrdinalIgnoreCase)))
                    {
                        found.Add($"{relative}:{line + 1}: {named}");
                    }
                }
            }
        }
        Assert.True(found.Count == 0, $"{found.Count} addresses a person reads lead to a download, release or install page of a program Passenger does not make, which a "
            + $"changed line could point anywhere: name what is missing instead, or list a data endpoint with why:\n{string.Join("\n", found)}");
        Assert.Matches(download, "https://dotnet.microsoft.com/download/dotnet/10.0");
    }

    /// <summary>The App's source files, by their paths from the repository's root, each read as C#.</summary>
    private static IEnumerable<(string Relative, SyntaxTree Tree)> Sources() => Sources(Path.Combine("src", "Passenger.App"));

    /// <summary>The source files under a folder of the repository, by their paths from its root, each read as C#.</summary>
    private static IEnumerable<(string Relative, SyntaxTree Tree)> Sources(string under)
    {
        string root = Debugging.Helpers.Debuggees.Root;
        foreach (string file in Directory.EnumerateFiles(Path.Combine(root, under), "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (!relative.Contains("/obj/", StringComparison.Ordinal) && !relative.Contains("/bin/", StringComparison.Ordinal))
            {
                yield return (relative, CSharpSyntaxTree.ParseText(File.ReadAllText(file), cancellationToken: TestContext.Current.CancellationToken));
            }
        }
    }
}
