using Passenger.Core;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests;

/// <summary>The check a release makes of Passenger's words (tools/words.py --check, release.yml's), run as the release runs
/// it, in a checkout of its own once just words wrote it: words under src/ translated in every language a translation file
/// there names pass, one read as its English told and never refused, the unit tests' own words outside src/ passed over
/// however unfinished; a unit untranslated, translated as nothing or older than its English in one language, a .resx
/// without one language's file, a file of the desktop's words (the Linux desktop entry, a macOS bundle's language) written
/// before a translation changed, or a unit a commit an agent made marked a person's review, is refused, naming each unit or
/// file and its language; one a person's commit marked passes, and one no commit wrote yet is told.</summary>
[Collection(Beside.Name)]
public sealed class WordsCheckTests
{
    private const string Xliff = "urn:oasis:names:tc:xliff:document:1.2";

    [Fact]
    public async Task A_release_is_refused_naming_each_word_unfinished_in_a_language_Passenger_carries()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "release.yml checks the words on Linux, and just words runs them with python3, which Windows names otherwise");
        Assert.SkipWhen(Programs.OnPath("python3") is null, "No python3 on the PATH to run the words' check");
        await Cases.EachAsync<(string Holds, Dictionary<string, string?> Changed, string? Committed, bool Refused, string[] Named, string[] Unnamed)>(
        [
            ("every word translated in each language passes, one read as its English told", [], null, false,
                ["  src/Lib/LibWords.resx: Product in de, fr: Passenger", "every word of Passenger's is translated in each language it carries (de, fr)",
                    "no git history here tells whose review a unit marked a person's is, so 14 units marked so are not judged"],
                ["TestWords", "unfinished"]),
            ("a unit new in one language is refused, naming it, its file and its language",
                new() { ["src/Lib/xlf/LibWords.de.xlf"] = Translation("de", "LibWords", ("Greeting", "Hello", "translated", "Hallo"), ("Product", "Passenger", "translated", "Passenger"),
                    ("Farewell", "Goodbye {name}", "new", "Goodbye {name}")) }, null, true,
                ["  de: src/Lib/xlf/LibWords.de.xlf: Farewell is untranslated", "1 unit unfinished, 0 units marked a person's review by an agent and 0 files missing"],
                ["fr: src/Lib", "TestWords"]),
            ("a unit translated as nothing and one older than its English are refused, each named",
                new() { ["src/Lib/xlf/LibWords.fr.xlf"] = Translation("fr", "LibWords", ("Greeting", "Hello", "translated", " "), ("Product", "Passenger", "translated", "Passenger"),
                    ("Farewell", "Goodbye", "translated", "Au revoir {name}")) }, null, true,
                ["  fr: src/Lib/xlf/LibWords.fr.xlf: Greeting is untranslated", "  fr: src/Lib/xlf/LibWords.fr.xlf: Farewell is older than its English"], ["de: src/Lib"]),
            ("a .resx without a language another file under src/ carries is refused, naming the file and its language",
                new() { ["src/Other/xlf/OtherWords.de.xlf"] = null }, null, true,
                ["  de: src/Other/xlf/OtherWords.de.xlf is missing, so OtherWords.resx is untranslated", "0 units unfinished, 0 units marked a person's review by an agent and 1 file missing"],
                ["fr: src/Other"]),
            ("a desktop entry and a bundle's language written before their translation changed are refused, each named",
                new() { [DesktopGerman] = Translation("de", "DesktopWords", ("GenericName", "Integrated Development Environment", "translated", "Entwicklungsumgebung"),
                    ("Comment", "An IDE for C# and .NET", "translated", "Eine IDE für C# und .NET"), ("SolutionKind", "Solution File", "translated", "Projektmappe")) }, null, true,
                ["2 files of the desktop's and the carried themes' words not as just words writes them", "  tools/linux/io.github.zaneris.passenger.desktop", "  tools/mac/de.lproj/InfoPlist.strings"],
                ["tools/mac/fr.lproj", "tools/mac/en.lproj"]),
            ("a unit a commit an agent made marked a person's review is refused, naming it and its language, the units a person's commit marked passing",
                ReviewedGreeting, "Greeting reviewed\n\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>", true,
                ["  de: src/Lib/xlf/LibWords.de.xlf: Greeting is marked a person's review by a commit an agent made", "0 units unfinished, 1 unit marked a person's review by an agent"],
                ["Farewell is marked", "Product is marked", "fr: src/Lib"]),
            ("a unit a person's commit marked a person's review passes", ReviewedGreeting, "Greeting reviewed", false,
                ["every word of Passenger's is translated in each language it carries (de, fr)"], ["marked a person's review"]),
            ("a unit marked a person's review that no commit wrote yet passes, told as judged once committed", ReviewedGreeting, "", false,
                ["1 unit marked a person's review that no commit tells of yet", "  src/Lib/xlf/LibWords.de.xlf: Greeting", "every word of Passenger's is translated"],
                ["Farewell", "a commit an agent made"]),
        ], async row =>
        {
            string root = TestFolders.Create("words-check-");
            string script = TestFolders.Write(root, "tools/words.py", File.ReadAllText(Path.Combine(Debuggees.Root, "tools", "words.py")));
            foreach ((string path, string? text) in Complete())
            {
                TestFolders.Write(root, path, text!);
            }
            ChildResult wrote = await ChildProcesses.RunAsync(ChildProcesses.Command("python3", ["-I", "-B", script], root),
                limit: TimeSpan.FromMinutes(1).Scaled(), cancel: TestContext.Current.CancellationToken);
            string entry = File.ReadAllText(Path.Combine(root, "tools", "linux", "io.github.zaneris.passenger.desktop"));
            string kinds = File.ReadAllText(Path.Combine(root, "tools", "mac", "de.lproj", "InfoPlist.strings"));
            Assert.True(wrote.Succeeded && entry.Contains("GenericName[de]=Integrierte Entwicklungsumgebung\n", StringComparison.Ordinal)
                && entry.Contains("Comment[fr]=Un IDE pour C# et .NET\n", StringComparison.Ordinal) && kinds.Contains("\"Solution File\" = \"Projektmappendatei\";", StringComparison.Ordinal),
                $"just words wrote the desktop's words without each language's (exit {wrote.ExitCode}), so a German or French desktop names Passenger and its files in English:\n"
                + $"{wrote.Output}{wrote.Error}\n{entry}\n{kinds}");
            if (row.Committed is not null)
            {
                await TestGit.InitAsync(root);
            }
            foreach ((string path, string? text) in row.Changed)
            {
                if (text is null)
                {
                    File.Delete(Path.Combine(root, path));
                }
                else
                {
                    TestFolders.Write(root, path, text);
                }
            }
            if (row.Committed is { } message)
            {
                // Written again as just words writes it, so the commit changes the unit's lines alone, as a translator's does.
                ChildResult again = await ChildProcesses.RunAsync(ChildProcesses.Command("python3", ["-I", "-B", script], root),
                    limit: TimeSpan.FromMinutes(1).Scaled(), cancel: TestContext.Current.CancellationToken);
                Assert.True(again.Succeeded, $"just words did not write the row's translation (exit {again.ExitCode}):\n{again.Output}{again.Error}");
                if (message.Length > 0)
                {
                    await TestGit.RunAsync(root, "commit", "-q", "-am", message);
                }
            }
            ChildResult checkedWords = await ChildProcesses.RunAsync(ChildProcesses.Command("python3", ["-I", "-B", script, "--check"], root),
                limit: TimeSpan.FromMinutes(1).Scaled(), cancel: TestContext.Current.CancellationToken);
            string said = checkedWords.Output + checkedWords.Error;
            Assert.True(checkedWords.Succeeded != row.Refused, $"The words' check {(row.Refused ? "let through" : "refused")} a release with exit {checkedWords.ExitCode}, "
                + $"so a release {(row.Refused ? "ships a word in English where a language Passenger carries reads its own" : "is held back for no word missing")}:\n{said}");
            string[] unnamed = [.. row.Named.Where(line => !said.Contains(line, StringComparison.Ordinal))];
            Assert.True(unnamed.Length == 0, $"The words' check said nothing of {string.Join("; ", unnamed)}, so whoever releases can't tell what to translate:\n{said}");
            string[] named = [.. row.Unnamed.Where(line => said.Contains(line, StringComparison.Ordinal))];
            Assert.True(named.Length == 0, $"The words' check named {string.Join("; ", named)}, words it holds nothing against:\n{said}");
        }, row => row.Holds);
    }

    /// <summary>Two .resx of Passenger's words translated whole into French and German, and the unit tests' own words with
    /// one unit new in French and Punjabi alone.</summary>
    private static Dictionary<string, string?> Complete() => new()
    {
        ["src/Lib/LibWords.resx"] = Resx(("Greeting", "Hello"), ("Product", "Passenger"), ("Farewell", "Goodbye {name}")),
        ["src/Lib/xlf/LibWords.fr.xlf"] = Translation("fr", "LibWords", ("Greeting", "Hello", "translated", "Bonjour"), ("Product", "Passenger", "translated", "Passenger"),
            ("Farewell", "Goodbye {name}", "translated", "Au revoir {name}")),
        ["src/Lib/xlf/LibWords.de.xlf"] = Translation("de", "LibWords", ("Greeting", "Hello", "translated", "Hallo"), ("Product", "Passenger", "translated", "Passenger"),
            ("Farewell", "Goodbye {name}", "translated", "Auf Wiedersehen {name}")),
        ["src/Other/OtherWords.resx"] = Resx(("Moved", "It moved")),
        ["src/Other/xlf/OtherWords.fr.xlf"] = Translation("fr", "OtherWords", ("Moved", "It moved", "translated", "Il a bougé")),
        ["src/Other/xlf/OtherWords.de.xlf"] = Translation("de", "OtherWords", ("Moved", "It moved", "translated", "Es wurde verschoben")),
        ["tests/Passenger.UnitTests/Localization/TestWords.resx"] = Resx(("NotYetTranslated", "Not yet translated")),
        ["tests/Passenger.UnitTests/Localization/xlf/TestWords.fr.xlf"] = Translation("fr", "TestWords", ("NotYetTranslated", "Not yet translated", "new", "Not yet translated")),
        ["tests/Passenger.UnitTests/Localization/xlf/TestWords.pa.xlf"] = Translation("pa", "TestWords", ("NotYetTranslated", "Not yet translated", "new", "Not yet translated")),
        ["src/Passenger.App/DesktopWords.resx"] = Resx(("GenericName", "Integrated Development Environment"), ("Comment", "An IDE for C# and .NET"), ("SolutionKind", "Solution File")),
        [DesktopGerman] = Translation("de", "DesktopWords", ("GenericName", "Integrated Development Environment", "translated", "Integrierte Entwicklungsumgebung"),
            ("Comment", "An IDE for C# and .NET", "translated", "Eine IDE für C# und .NET"), ("SolutionKind", "Solution File", "translated", "Projektmappendatei")),
        ["src/Passenger.App/xlf/DesktopWords.fr.xlf"] = Translation("fr", "DesktopWords", ("GenericName", "Integrated Development Environment", "translated", "Environnement de développement intégré"),
            ("Comment", "An IDE for C# and .NET", "translated", "Un IDE pour C# et .NET"), ("SolutionKind", "Solution File", "translated", "Fichier solution")),
        ["tools/linux/io.github.zaneris.passenger.desktop"] = "[Desktop Entry]\nType=Application\nName=Passenger\nGenericName=IDE\nComment=An IDE\nExec=passenger-ide %f\n",
    };

    private const string DesktopGerman = "src/Passenger.App/xlf/DesktopWords.de.xlf";

    /// <summary>German's Greeting written over, as a person or an agent writes a review: translated, no machine's mark.</summary>
    private static Dictionary<string, string?> ReviewedGreeting => new()
    {
        ["src/Lib/xlf/LibWords.de.xlf"] = Translation("de", "LibWords", ("Greeting", "Hello", "translated", "Guten Tag"), ("Product", "Passenger", "translated", "Passenger"),
            ("Farewell", "Goodbye {name}", "translated", "Auf Wiedersehen {name}")),
    };

    private static string Resx(params (string Key, string English)[] entries) =>
        new System.Xml.Linq.XElement("root", entries.Select(entry => new System.Xml.Linq.XElement("data", new System.Xml.Linq.XAttribute("name", entry.Key),
            new System.Xml.Linq.XElement("value", entry.English)))).ToString();

    private static string Translation(string culture, string name, params (string Key, string English, string State, string Target)[] units)
    {
        System.Xml.Linq.XNamespace x = Xliff;
        return new System.Xml.Linq.XElement(x + "xliff", new System.Xml.Linq.XAttribute("version", "1.2"),
            new System.Xml.Linq.XElement(x + "file", new System.Xml.Linq.XAttribute("source-language", "en"), new System.Xml.Linq.XAttribute("target-language", culture),
                new System.Xml.Linq.XAttribute("original", $"../{name}.resx"),
                new System.Xml.Linq.XElement(x + "body", units.Select(unit => new System.Xml.Linq.XElement(x + "trans-unit", new System.Xml.Linq.XAttribute("id", unit.Key),
                    new System.Xml.Linq.XElement(x + "source", unit.English),
                    new System.Xml.Linq.XElement(x + "target", new System.Xml.Linq.XAttribute("state", unit.State), unit.Target)))))).ToString();
    }
}
