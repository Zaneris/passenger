using Passenger.Core;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests;

/// <summary>The check a release makes of Passenger's words (tools/words.py --check, release.yml's), run as the release runs
/// it, in a checkout of its own once just words wrote it: words under src/ translated in every language a translation file
/// there names pass, one read as its English told and never refused, the unit tests' own words outside src/ passed over
/// however unfinished; a unit untranslated, translated as nothing or older than its English in one language, a .resx
/// without one language's file, or a file of the desktop's words (the Linux desktop entry, a macOS bundle's language)
/// written before a translation changed, is refused, naming each unit or file and its language.</summary>
[Collection(Beside.Name)]
public sealed class WordsCheckTests
{
    private const string Xliff = "urn:oasis:names:tc:xliff:document:1.2";

    [Fact]
    public async Task A_release_is_refused_naming_each_word_unfinished_in_a_language_Passenger_carries()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "release.yml checks the words on Linux, and just words runs them with python3, which Windows names otherwise");
        Assert.SkipWhen(Programs.OnPath("python3") is null, "No python3 on the PATH to run the words' check");
        await Cases.EachAsync<(string Holds, Dictionary<string, string?> Changed, bool Refused, string[] Named, string[] Unnamed)>(
        [
            ("every word translated in each language passes, one read as its English told", [], false,
                ["  src/Lib/LibWords.resx: Product in de, fr: Passenger", "every word of Passenger's is translated in each language it carries (de, fr)"],
                ["TestWords", "unfinished"]),
            ("a unit new in one language is refused, naming it, its file and its language",
                new() { ["src/Lib/xlf/LibWords.de.xlf"] = Translation("de", "LibWords", ("Greeting", "Hello", "translated", "Hallo"), ("Product", "Passenger", "translated", "Passenger"),
                    ("Farewell", "Goodbye {name}", "new", "Goodbye {name}")) }, true,
                ["  de: src/Lib/xlf/LibWords.de.xlf: Farewell is untranslated", "1 unit unfinished and 0 files missing"], ["fr: src/Lib", "TestWords"]),
            ("a unit translated as nothing and one older than its English are refused, each named",
                new() { ["src/Lib/xlf/LibWords.fr.xlf"] = Translation("fr", "LibWords", ("Greeting", "Hello", "translated", " "), ("Product", "Passenger", "translated", "Passenger"),
                    ("Farewell", "Goodbye", "translated", "Au revoir {name}")) }, true,
                ["  fr: src/Lib/xlf/LibWords.fr.xlf: Greeting is untranslated", "  fr: src/Lib/xlf/LibWords.fr.xlf: Farewell is older than its English"], ["de: src/Lib"]),
            ("a .resx without a language another file under src/ carries is refused, naming the file and its language",
                new() { ["src/Other/xlf/OtherWords.de.xlf"] = null }, true,
                ["  de: src/Other/xlf/OtherWords.de.xlf is missing, so OtherWords.resx is untranslated", "0 units unfinished and 1 file missing"], ["fr: src/Other"]),
            ("a desktop entry and a bundle's language written before their translation changed are refused, each named",
                new() { [DesktopGerman] = Translation("de", "DesktopWords", ("GenericName", "Integrated Development Environment", "translated", "Entwicklungsumgebung"),
                    ("Comment", "An IDE for C# and .NET", "translated", "Eine IDE für C# und .NET"), ("SolutionKind", "Solution File", "translated", "Projektmappe")) }, true,
                ["2 files of the desktop's words not as just words writes them", "  tools/linux/io.github.zaneris.passenger.desktop", "  tools/mac/de.lproj/InfoPlist.strings"],
                ["tools/mac/fr.lproj", "tools/mac/en.lproj"]),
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
