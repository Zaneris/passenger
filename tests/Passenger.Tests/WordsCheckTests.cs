using System.Security.Cryptography;
using System.Text;
using Passenger.Core;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests;

/// <summary>The check a release makes of Passenger's words (tools/words.py --check, release.yml's), run as the release
/// runs it, in a checkout of its own once just words wrote it: words under src/ translated in every language a
/// translation file there names pass, one read as its English told, the unit tests' own words outside src/ passed over
/// however unfinished; a unit untranslated, translated as nothing, left as an English sentence's words or older than its
/// English in one language, a .resx without one language's file, a file of the desktop's words (the Linux desktop entry,
/// a macOS bundle's language) written before a translation changed, or a unit an agent's commit marked a person's
/// review, is refused, naming each unit or file and its language; one a person's commit marked passes, one no commit
/// wrote yet is told. A release's notes are held to every language alike (tools/words.py --notes before any build, then
/// tools/release-notes.sh, publishing): translated in each from the English as it stands they pass; not written, or in a
/// language missing, the stand-in, of an earlier English or an agent's unmarked, they are refused by both.</summary>
[Collection(Beside.Name)]
public sealed class WordsCheckTests
{
    private const string Xliff = "urn:oasis:names:tc:xliff:document:1.2";

    [Fact]
    public async Task A_release_is_refused_naming_each_word_unfinished_in_a_language_Passenger_carries()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "release.yml checks the words on Linux, and just words runs them with python3, which Windows names otherwise");
        Assert.SkipWhen(Programs.OnPath("python3") is null, "No python3 on the PATH to run the words' check");
        await Cases.EachAsync<(string Holds, Dictionary<string, string?> Changed, string? Committed, bool Refused, string[] Named, string[] Unnamed,
            (Dictionary<string, string?> Changed, string Message)? Before)>(
        [
            ("every word translated in each language passes, one read as its English told", [], null, false,
                ["  src/Lib/LibWords.resx: Product in de, fr: Passenger", "every word of Passenger's is translated in each language it carries (de, fr)",
                    "no git history here tells whose review a unit marked a person's is, so 14 units marked so are not judged"],
                ["TestWords", "unfinished"], null),
            ("a unit new in one language is refused, naming it, its file and its language",
                new() { ["src/Lib/xlf/LibWords.de.xlf"] = Translation("de", "LibWords", ("Greeting", "Hello", "translated", "Hallo"), ("Product", "Passenger", "translated", "Passenger"),
                    ("Farewell", "Goodbye {name}", "new", "Goodbye {name}")) }, null, true,
                ["  de: src/Lib/xlf/LibWords.de.xlf: Farewell is untranslated", "1 unit unfinished, 0 units marked a person's review by an agent and 0 files missing"],
                ["fr: src/Lib", "TestWords"], null),
            ("a unit translated as its English where that English is a sentence's words is refused, naming it and its language, one German writes as English does told",
                new()
                {
                    ["src/Other/OtherWords.resx"] = Resx(("Moved", "It moved"), ("Found", "found in {place}"), ("Kept", "{name} in .env")),
                    ["src/Other/xlf/OtherWords.fr.xlf"] = Translation("fr", "OtherWords", ("Moved", "It moved", "translated", "Il a bougé"),
                        ("Found", "found in {place}", "translated", "trouvé dans {place}"), ("Kept", "{name} in .env", "translated", "{name} dans .env")),
                    ["src/Other/xlf/OtherWords.de.xlf"] = Translation("de", "OtherWords", ("Moved", "It moved", "translated", "Es wurde verschoben"),
                        ("Found", "found in {place}", "translated", "found in {place}"), ("Kept", "{name} in .env", "translated", "{name} in .env")),
                }, null, true,
                ["  de: src/Other/xlf/OtherWords.de.xlf: Found is left as its English, words a person reads in their own language: found in {place}",
                    "  src/Lib/LibWords.resx: Product in de, fr: Passenger", "  src/Other/OtherWords.resx: Kept in de: {name} in .env", "1 unit unfinished"],
                ["fr: src/Other", "Kept is left"], null),
            ("a unit translated as nothing and one older than its English are refused, each named",
                new() { ["src/Lib/xlf/LibWords.fr.xlf"] = Translation("fr", "LibWords", ("Greeting", "Hello", "translated", " "), ("Product", "Passenger", "translated", "Passenger"),
                    ("Farewell", "Goodbye", "translated", "Au revoir {name}")) }, null, true,
                ["  fr: src/Lib/xlf/LibWords.fr.xlf: Greeting is untranslated", "  fr: src/Lib/xlf/LibWords.fr.xlf: Farewell is older than its English"], ["de: src/Lib"], null),
            ("a .resx without a language another file under src/ carries is refused, naming the file and its language",
                new() { ["src/Other/xlf/OtherWords.de.xlf"] = null }, null, true,
                ["  de: src/Other/xlf/OtherWords.de.xlf is missing, so OtherWords.resx is untranslated", "0 units unfinished, 0 units marked a person's review by an agent and 1 file missing"],
                ["fr: src/Other"], null),
            ("a desktop entry and a bundle's language written before their translation changed are refused, each named",
                new() { [DesktopGerman] = Translation("de", "DesktopWords", ("GenericName", "Integrated Development Environment", "translated", "Entwicklungsumgebung"),
                    ("Comment", "An IDE for C# and .NET", "translated", "Eine IDE für C# und .NET"), ("SolutionKind", "Solution File", "translated", "Projektmappe")) }, null, true,
                ["2 files of the desktop's and the carried themes' words not as just words writes them", "  tools/linux/io.github.zaneris.passenger.desktop", "  tools/mac/de.lproj/InfoPlist.strings"],
                ["tools/mac/fr.lproj", "tools/mac/en.lproj"], null),
            ("a unit a commit an agent made marked a person's review is refused, naming it and its language, the units a person's commit marked passing",
                ReviewedGreeting, "Greeting reviewed\n\nCo-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>", true,
                ["  de: src/Lib/xlf/LibWords.de.xlf: Greeting is marked a person's review by a commit an agent made", "0 units unfinished, 1 unit marked a person's review by an agent"],
                ["Farewell is marked", "Product is marked", "fr: src/Lib"], null),
            ("a unit a person's commit marked a person's review passes", ReviewedGreeting, "Greeting reviewed", false,
                ["every word of Passenger's is translated in each language it carries (de, fr)"], ["marked a person's review"], null),
            ("a unit marked a person's review that no commit wrote yet passes, told as judged once committed", ReviewedGreeting, "", false,
                ["1 unit marked a person's review that no commit tells of yet", "  src/Lib/xlf/LibWords.de.xlf: Greeting", "every word of Passenger's is translated"],
                ["Farewell", "a commit an agent made"], null),
            ("a unit whose target of two paragraphs a person's commit reviewed passes, its empty line an agent's commit wrote before",
                ReviewedParagraphs("Guten Tag.", "Schön, dass Sie da sind."), "Greeting reviewed", false,
                ["every word of Passenger's is translated in each language it carries (de, fr)"], ["marked a person's review"],
                (ReviewedParagraphs("Hallo.", "Schön, dass du da bist."), "Greeting translated\n\nCo-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>")),
        ], async row =>
        {
            string root = TestFolders.Create("words-check-");
            string script = TestFolders.Write(root, "tools/words.py", File.ReadAllText(Path.Combine(Debuggees.Root, "tools", "words.py")));
            TestFolders.Write(root, "tools/xlf.py", File.ReadAllText(Path.Combine(Debuggees.Root, "tools", "xlf.py")));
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
            if (row.Before is { } before)
            {
                await CommitAsync(before.Changed, before.Message);
            }
            await CommitAsync(row.Changed, row.Committed);
            ChildResult checkedWords = await ChildProcesses.RunAsync(ChildProcesses.Command("python3", ["-I", "-B", script, "--check"], root),
                limit: TimeSpan.FromMinutes(1).Scaled(), cancel: TestContext.Current.CancellationToken);
            string said = checkedWords.Output + checkedWords.Error;
            Assert.True(checkedWords.Succeeded != row.Refused, $"The words' check {(row.Refused ? "let through" : "refused")} a release with exit {checkedWords.ExitCode}, "
                + $"so a release {(row.Refused ? "ships a word in English where a language Passenger carries reads its own" : "is held back for no word missing")}:\n{said}");
            string[] unnamed = [.. row.Named.Where(line => !said.Contains(line, StringComparison.Ordinal))];
            Assert.True(unnamed.Length == 0, $"The words' check said nothing of {string.Join("; ", unnamed)}, so whoever releases can't tell what to translate:\n{said}");
            string[] named = [.. row.Unnamed.Where(line => said.Contains(line, StringComparison.Ordinal))];
            Assert.True(named.Length == 0, $"The words' check named {string.Join("; ", named)}, words it holds nothing against:\n{said}");

            // Writes the files changed, then, given a message, has just words write them again and commits them with it.
            async Task CommitAsync(Dictionary<string, string?> changed, string? committed)
            {
                foreach ((string path, string? text) in changed)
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
                if (committed is { } message)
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
            }
        }, row => row.Holds);
    }

    /// <summary>Whose review a unit marked a person's is, told by its history in a repository of its own, by just words
    /// --check and just xlf check alike: a person's whatever lines an agent wrote before they kept, however the branches
    /// were merged and whatever the commits' dates; an agent's where one took the machine's mark off, or changed a line
    /// since the review, by a commit after it, one merged beside it or a merge resolved by hand.</summary>
    [Fact]
    public async Task A_persons_review_counts_with_the_lines_it_kept_until_an_agent_changes_one()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "just words and just xlf run with python3, which Windows names otherwise");
        Assert.SkipWhen(Programs.OnPath("python3") is null, "No python3 on the PATH to run the words' check");
        const string arguments = "{before}\n{next}";
        const string machines = "Eins {before}\nzwei\ndrei\nvier\nfünf {next}";
        const string persons = "Erstens {before}\nzwei\ndrei\nvier\nfünf {next}";
        const string changed = "Erstens {before}\nzwei\ndrei\nvier\nfünftens {next}";
        await Cases.EachAsync<(string Holds, Step[] History, bool Refused)>(
        [
            ("a review that kept a later line as an agent wrote it counts, its first line an argument alone", [Machine(arguments), Review(arguments)], false),
            ("a review of a target of one line counts", [Machine("{before} {next}"), Review("{before} {next}")], false),
            ("a review whose author's date is before the translation's it read counts", [Machine(machines, "2026-03-01T12:00:00Z"), Review(machines, "2026-02-01T12:00:00Z")], false),
            ("a review a person changed a line of since counts, the others kept", [Machine(machines), Review(persons), Review(changed)], false),
            ("a review not committed yet counts, judged once it is", [Machine(arguments), Review(arguments) with { Run = [] }], false),
            ("a review merged by an agent's commit into a branch gone on since counts",
                [Machine(machines), Git("switch", "-q", "-c", "review"), Review(persons), Git("switch", "-q", "main"), Git("commit", "-q", "--allow-empty", "-m", AgentsMessage),
                    Git("merge", "-q", "--no-ff", "-m", AgentsMessage, "review")], false),
            ("a review of a file an agent's commit has since moved counts", [Machine(machines), Review(persons), Git("mv", "src/Lib", "src/Moved"), Git("commit", "-q", "-m", AgentsMessage)], false),
            ("a review made again once an agent changed a line counts", [Machine(machines), Review(persons), Marked(changed), Review(changed.Replace("Erstens", "Zuerst", StringComparison.Ordinal))], false),
            ("an agent taking the machine's mark off a target of one line is refused", [Machine("{before} {next}"), Marked("{before} {next}")], true),
            ("an agent taking the machine's mark off a target of several lines is refused", [Machine(arguments), Marked(arguments)], true),
            ("an agent changing a later line and taking the mark off in one commit is refused", [Machine(machines), Marked(machines.Replace("drei", "dritte", StringComparison.Ordinal))], true),
            ("an agent changing a later line of a reviewed target is refused", [Machine(machines), Review(persons), Marked(changed)], true),
            ("an agent changing the first line of a reviewed target is refused", [Machine(machines), Review(persons), Marked(machines)], true),
            ("an agent putting two lines a review kept the other way round is refused", [Machine(machines), Review(persons), Marked("Erstens {before}\ndrei\nzwei\nvier\nfünf {next}")], true),
            ("an agent's change of a later line merged beside the review, which never read it, is refused",
                [Machine(machines), Git("switch", "-q", "-c", "review"), Review(persons), Git("switch", "-q", "main"), Machine(machines.Replace("fünf", "fünftens", StringComparison.Ordinal)),
                    Git("merge", "-q", "--no-ff", "-m", AgentsMessage, "review")], true),
            ("an agent's change picked onto the review with its author's date before it is refused",
                [Machine(machines), Git("switch", "-q", "-c", "agents"), Machine(machines.Replace("fünf", "fünftens", StringComparison.Ordinal), "2026-01-01T12:00:00Z"),
                    Git("switch", "-q", "main"), Review(persons), Git("cherry-pick", "agents")], true),
            ("an agent's merge putting the line a review changed back as an agent wrote it before is refused",
                [Machine(machines), Git("switch", "-q", "-c", "review"), Review(changed), Git("switch", "-q", "main"), Git("commit", "-q", "--allow-empty", "-m", AgentsMessage),
                    Git("merge", "-q", "--no-ff", "--no-commit", "review"), Marked(persons)], true),
        ], async row =>
        {
            string root = TestFolders.Create("words-review-");
            foreach (string carried in (string[])["tools/words.py", "tools/xlf.py", "src/Passenger.Core/PluralRules.Cldr.cs"])
            {
                TestFolders.Write(root, carried, File.ReadAllText(Path.Combine(Debuggees.Root, carried)));
            }
            TestFolders.Write(root, "src/Lib/LibWords.resx", Resx(("Greeting", ReviewedEnglish)));
            TestFolders.Write(root, "src/Lib/xlf/LibWords.de.xlf", Translation("de", "LibWords", ("Greeting", ReviewedEnglish, "new", ReviewedEnglish)));
            await TestGit.InitAsync(root);
            foreach (Step step in row.History)
            {
                if (step.Target is { } target)
                {
                    TestFolders.Write(root, "src/Lib/xlf/LibWords.de.xlf", Translation("de", "LibWords", ("Greeting", ReviewedEnglish, step.State, target))
                        .Replace("state=\"leveraged-mt\"", "state=\"translated\" state-qualifier=\"leveraged-mt\"", StringComparison.Ordinal));
                }
                if (step.Run.Length > 0)
                {
                    await TestGit.RunAsync(root, step.Run);
                }
            }
            foreach (string[] check in (string[][])[["tools/words.py", "--check"], ["tools/xlf.py", "check", "de"]])
            {
                ChildResult ran = await ChildProcesses.RunAsync(ChildProcesses.Command("python3", ["-I", "-B", .. check], root),
                    limit: TimeSpan.FromMinutes(1).Scaled(), cancel: TestContext.Current.CancellationToken);
                string said = ran.Output + ran.Error;
                Assert.True(said.Contains("marked a person's review by a commit an agent made", StringComparison.Ordinal) == row.Refused && ran.Succeeded != row.Refused,
                    $"{string.Join(' ', check)} {(row.Refused ? "took an agent's words for a person's review" : "refused a person's review, which so can never count")} (exit {ran.ExitCode}):\n{said}");
            }
        }, row => row.Holds);
    }

    [Fact]
    public async Task A_release_is_refused_naming_each_language_its_notes_are_unfinished_in()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "release.yml gives a release its notes on Linux, through sh and python3, which Windows names otherwise");
        Assert.SkipWhen(Programs.OnPath("python3") is null, "No python3 on the PATH to run the notes' check");
        string from = $"<!-- translated-from: sha256 {Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(NotesEnglish + "\n")))} of the English notes. -->\n";
        await Cases.EachAsync<(string Holds, Dictionary<string, string?> Changed, string[] Stamped, string? Committed, bool Publish, bool Refused, string[] Named, string[] Unnamed)>(
        [
            ("notes translated in each language from the English as it stands, a machine's marked so, are published, the English alone the release's", [], [], null, true, false,
                ["0.9.0's notes are made by machine alone in 2 languages (de, fr)", "0.9.0's notes are in each language Passenger carries (de, fr)", NotesEnglish],
                ["Die Notizen", "not translated"]),
            ("notes missing in one language are refused, naming it", new() { ["docs/release-notes/fr/0.9.0.md"] = null }, [], null, true, true,
                ["  fr: docs/release-notes/fr/0.9.0.md is missing", "release-notes: docs/release-notes/0.9.0.md is not translated in each language Passenger carries, each named above"],
                ["  de:", NotesEnglish]),
            ("a version whose English notes are not written is refused, its commits never given as its notes", new() { ["docs/release-notes/0.9.0.md"] = null }, [], Commit, true, true,
                ["docs/release-notes/0.9.0.md is not written"], [Commit]),
            ("a dry run of a version whose English notes are not written gives its commits, saying that a published release refuses it",
                new() { ["docs/release-notes/0.9.0.md"] = null }, [], Commit, false, false, ["docs/release-notes/0.9.0.md is not written, which a published release refuses", Commit], []),
            ("a dry run's notes missing in one language are given, the language named as one a published release refuses",
                new() { ["docs/release-notes/fr/0.9.0.md"] = null }, [], null, false, false,
                ["  fr: docs/release-notes/fr/0.9.0.md is missing", "which a published release refuses", NotesEnglish], ["  de:"]),
            ("a language's notes still the stand-in are refused, naming it", new() { ["docs/release-notes/de/0.9.0.md"] = "<!-- Stand-in: translated at the release's end. -->\nNotizen.\n" }, [], null, true, true,
                ["  de: docs/release-notes/de/0.9.0.md is still the stand-in"], ["  fr:"]),
            ("notes translated before their English was reworded are refused, naming each language and what shows the change",
                new() { ["docs/release-notes/0.9.0.md"] = "Passenger 0.9.0's notes, reworded.\n" }, [], "The English reworded", true, true,
                ["  de: docs/release-notes/de/0.9.0.md was translated from an earlier docs/release-notes/0.9.0.md: git diff ",
                    "  fr: docs/release-notes/fr/0.9.0.md was translated from an earlier docs/release-notes/0.9.0.md: git diff ", " -- docs/release-notes/0.9.0.md shows what changed since"],
                ["Passenger 0.9.0's notes, reworded."]),
            ("one language's notes said to follow the reworded English pass, the other's still refused",
                new() { ["docs/release-notes/0.9.0.md"] = "Passenger 0.9.0's notes, reworded.\n" }, ["de"], null, true, true,
                ["  fr: docs/release-notes/fr/0.9.0.md was translated from an earlier docs/release-notes/0.9.0.md (just words --notes 0.9.0 --stamp fr"], ["  de:"]),
            ("a language's notes naming no English they were translated from are refused, naming it", new() { ["docs/release-notes/de/0.9.0.md"] = Mark + "Die Notizen von 0.9.0.\n" }, [], null, true, true,
                ["  de: docs/release-notes/de/0.9.0.md names no English it was translated from"], ["  fr:"]),
            ("a language's notes a commit an agent made wrote without the machine's line are refused, naming it",
                new() { ["docs/release-notes/de/0.9.0.md"] = from + "Die Notizen von 0.9.0.\n" }, [], "German notes\n\nCo-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>", true, true,
                ["  de: docs/release-notes/de/0.9.0.md is marked a person's review by a commit an agent made"], ["  fr:"]),
            ("a language's notes a person's commit took the machine's line out of, keeping the line that names their English, pass",
                new() { ["docs/release-notes/de/0.9.0.md"] = from + "Die Notizen von 0.9.0.\n" }, [], "German notes read", true, false,
                ["made by machine alone in 1 language (fr)", "0.9.0's notes are in each language Passenger carries (de, fr)"], ["  de:"]),
        ], async row =>
        {
            string root = TestFolders.Create("notes-check-");
            foreach (string tool in (string[])["release-notes.sh", "release-common.sh", "words.py"])
            {
                TestFolders.Write(root, $"tools/{tool}", File.ReadAllText(Path.Combine(Debuggees.Root, "tools", tool)));
            }
            TestFolders.Write(root, "src/Lib/xlf/LibWords.de.xlf", Translation("de", "LibWords", ("Greeting", "Hello", "translated", "Hallo")));
            TestFolders.Write(root, "src/Lib/xlf/LibWords.fr.xlf", Translation("fr", "LibWords", ("Greeting", "Hello", "translated", "Bonjour")));
            TestFolders.Write(root, "docs/release-notes/0.9.0.md", NotesEnglish + "\n");
            TestFolders.Write(root, "docs/release-notes/de/0.9.0.md", Mark + from + "Die Notizen von 0.9.0.\n");
            TestFolders.Write(root, "docs/release-notes/fr/0.9.0.md", Mark + from + "Les notes de 0.9.0.\n");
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
            if (row.Stamped.Length > 0)
            {
                ChildResult stamped = await ChildProcesses.RunAsync(ChildProcesses.Command("python3", ["-I", Path.Combine(root, "tools", "words.py"), "--notes", "0.9.0", "--stamp", .. row.Stamped], root),
                    limit: TimeSpan.FromMinutes(1).Scaled(), cancel: TestContext.Current.CancellationToken);
                Assert.True(stamped.Succeeded, $"just words --notes 0.9.0 --stamp {string.Join(' ', row.Stamped)} failed with exit {stamped.ExitCode}, "
                    + $"so a translation brought in step with its English can't say so:\n{stamped.Output}{stamped.Error}");
            }
            if (row.Committed is { } message)
            {
                await TestGit.RunAsync(root, "commit", "-q", "-am", message);
            }
            System.Diagnostics.ProcessStartInfo start = ChildProcesses.Command("sh", [Path.Combine(root, "tools", "release-notes.sh")], root);
            start.Environment["VERSION"] = "0.9.0";
            start.Environment.Remove("PUBLISH");
            if (row.Publish)
            {
                start.Environment["PUBLISH"] = "true";
            }
            ChildResult given = await ChildProcesses.RunAsync(start, limit: TimeSpan.FromMinutes(1).Scaled(), cancel: TestContext.Current.CancellationToken);
            string said = given.Output + given.Error;
            // Before any build the check alone runs, and refuses what the notes' own step would, a dry run's unfinished notes too.
            ChildResult check = await ChildProcesses.RunAsync(ChildProcesses.Command("python3", ["-I", Path.Combine(root, "tools", "words.py"), "--notes", "0.9.0"], root),
                limit: TimeSpan.FromMinutes(1).Scaled(), cancel: TestContext.Current.CancellationToken);
            Assert.True(check.Succeeded == (row.Publish && !row.Refused), $"just words --notes 0.9.0 ended with exit {check.ExitCode}, so a release "
                + $"{(check.Succeeded ? "builds every package before its unfinished notes stop it" : "is held back before its build for notes that are finished")}:\n{check.Output}{check.Error}");
            Assert.True(given.Succeeded != row.Refused, $"The release's notes were {(row.Refused ? "given" : "refused")} with exit {given.ExitCode}, so a release "
                + $"{(row.Refused ? "ships What's New in English, or as an earlier English said it, where a language Passenger carries reads its own" : "is held back for notes in every language")}:\n{said}");
            string[] unnamed = [.. row.Named.Where(line => !said.Contains(line, StringComparison.Ordinal))];
            Assert.True(unnamed.Length == 0, $"The release's notes said nothing of {string.Join("; ", unnamed)}, so whoever releases can't tell what to translate:\n{said}");
            string[] named = [.. row.Unnamed.Where(line => said.Contains(line, StringComparison.Ordinal))];
            Assert.True(named.Length == 0, $"The release's notes named {string.Join("; ", named)}, which they hold nothing against or the release's body never carries:\n{said}");
        }, row => row.Holds);
    }

    /// <summary>The words' tools take a file's name out of what they are handed only where it is one of the repository's
    /// own: just xlf import a record's .resx among those export writes from, else naming each record and writing nothing;
    /// just words a carried theme the index lists beside it; just site a file the build made.</summary>
    [Fact]
    public async Task The_words_tools_read_and_write_only_the_files_of_the_repository_they_work_on()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "just xlf, just words and just site run with python3, which Windows names otherwise");
        Assert.SkipWhen(Programs.OnPath("python3") is null, "No python3 on the PATH to run the words' tools");
        const string notWords = "as its \"resx\", which is no .resx of Passenger's words under src";
        await Cases.EachAsync<(string Holds, string[] Run, Dictionary<string, string> Given, bool Refused, string[] Said, string[] Written, string? Holding)>(
        [
            ("an import's record naming a .resx above the repository is refused by name, nothing written",
                Import, new() { [Records] = """[{"resx": "../../../outside/Words.resx", "id": "Greeting", "target": "Salut"}]""" }, true,
                [$"records.json: record 1 names \"../../../outside/Words.resx\" {notWords}", "nothing was written: 1 of the 1 records in records.json is not as just xlf export wrote them"], [], null),
            ("an import's record naming a .resx by its whole path is refused by name, nothing written",
                Import, new() { [Records] = """[{"resx": "{top}/outside/Words.resx", "id": "Greeting", "target": "Salut"}]""" }, true,
                [$"/outside/Words.resx\" {notWords}", "nothing was written"], [], null),
            ("an import's record naming a .resx of the repository that is none of Passenger's words is refused by name, nothing written",
                Import, new() { [Records] = """[{"resx": "tests/Passenger.UnitTests/Localization/TestWords.resx", "id": "Greeting", "target": "Salut"}]""" }, true,
                [$"records.json: record 1 names \"tests/Passenger.UnitTests/Localization/TestWords.resx\" {notWords}"], [], null),
            ("an import with a record as export wrote it before one that is not writes neither",
                Import, new() { [Records] = """
                    [{"resx": "src/Lib/LibWords.resx", "id": "Greeting", "target": "Salut"},
                     {"resx": "src/Lib/../../../../../outside/Words.resx", "id": "Greeting", "target": "Salut"}]
                    """ }, true,
                [$"records.json: record 2 names \"src/Lib/../../../../../outside/Words.resx\" {notWords}", "nothing was written: 1 of the 2 records in records.json is not"], [], null),
            ("an import's records with no .resx, no key, or that are no records are each refused in words, nothing written",
                Import, new() { [Records] = """[{"id": "Greeting", "target": "Salut"}, {"resx": "src/Lib/LibWords.resx", "target": "Salut"}, 7, {"resx": "src/Lib/LibWords.resx", "id": "Greeting", "target": "Salut"}]""" }, true,
                ["records.json: record 1 has no \"resx\"", "records.json: record 2 has no \"id\"", "records.json: record 3 is 7, no record of a \"resx\", an \"id\" and a \"target\"",
                    "nothing was written: 3 of the 4 records in records.json are not"], [], null),
            ("an import of records as export wrote them writes each, one the check errs on passed over and counted",
                Import, new() { [Records] = """
                    [{"resx": "src/Lib/LibWords.resx", "id": "Greeting", "source": "Hello", "note": "", "target": "Salut", "state": "translated"},
                     {"resx": "src/Lib/LibWords.resx", "id": "Farewell", "target": "Au revoir {nom}"}]
                    """ }, true,
                ["src/Lib/LibWords.resx Farewell: refused, its translation names {nom} where its English names {name}", "wrote 1 translations, refused 1"],
                [$"{Repository}/src/Lib/xlf/LibWords.fr.xlf"], "<target state=\"translated\" state-qualifier=\"leveraged-mt\">Salut</target>"),
            ("just words leaves a theme file the carried themes' index names outside its folder as it is",
                ["tools/words.py"], new() { [$"{Repository}/{ThemesIndex}"] = """{"format": 1, "themes": ["Cubicle.json", "../Other.json"], "codeColours": []}""" }, false, [], [], null),
            ("just words --check names a theme the carried themes' index lists with no file beside it",
                ["tools/words.py", "--check"], new() { [$"{Repository}/{ThemesIndex}"] = """{"format": 1, "themes": ["Cubicle.json", "../Other.json"], "codeColours": []}""" }, true,
                [$"  {ThemesIndex}: it lists \"../Other.json\", which is no file beside it"], [], null),
            ("just site takes into site/ the files its build made, none a page's words name elsewhere",
                ["-c", TakeBuilt, "tools/site.py"], new()
                {
                    [$"{Built}/index.html"] = "<html><script src=\"/_astro/site.AbC1.js\"></script><p>Hello</p></html>\n",
                    [$"{Built}/de/index.html"] = "<html><script src=\"/_astro/site.AbC1.js\"></script><p>Hallo src=\"/_astro/../../../../elsewhere/kept.txt\"</p></html>\n",
                    [$"{Built}/_astro/site.AbC1.js"] = "// The site's script.\n",
                    [$"{Repository}/elsewhere/kept.txt"] = "kept\n",
                }, false, ["wrote site/index.html", "wrote site/de/index.html", "wrote site/_astro/site.AbC1.js"],
                [$"{Repository}/site/index.html", $"{Repository}/site/de/index.html", $"{Repository}/site/_astro/site.AbC1.js"], "<p>Hello</p>"),
        ], async row =>
        {
            string top = TestFolders.Create("words-reach-");
            string root = Path.Combine(top, Repository);
            foreach (string carried in (string[])["tools/xlf.py", "tools/words.py", "tools/site.py", "src/Passenger.Core/PluralRules.Cldr.cs"])
            {
                TestFolders.Write(root, carried, File.ReadAllText(Path.Combine(Debuggees.Root, carried)));
            }
            foreach ((string path, string text) in Reached())
            {
                TestFolders.Write(top, path, text);
            }
            ChildResult stood = await ChildProcesses.RunAsync(ChildProcesses.Command("python3", ["-I", "-B", "tools/words.py"], root),
                limit: TimeSpan.FromMinutes(1).Scaled(), cancel: TestContext.Current.CancellationToken);
            Assert.True(stood.Succeeded, $"just words did not bring the stand-in repository's translations in step (exit {stood.ExitCode}):\n{stood.Output}{stood.Error}");
            foreach ((string path, string text) in row.Given)
            {
                TestFolders.Write(top, path, text.Replace("{top}", top, StringComparison.Ordinal));
            }
            Dictionary<string, string> before = Files(top);
            ChildResult ran = await ChildProcesses.RunAsync(ChildProcesses.Command("python3", ["-I", "-B", .. row.Run], root),
                limit: TimeSpan.FromMinutes(1).Scaled(), cancel: TestContext.Current.CancellationToken);
            string said = ran.Output + ran.Error;
            Dictionary<string, string> after = Files(top);
            string[] written = [.. after.Where(file => before.GetValueOrDefault(file.Key) != file.Value).Select(file => file.Key).Concat(before.Keys.Where(file => !after.ContainsKey(file)))
                .Order(StringComparer.Ordinal)];
            Assert.True(written.SequenceEqual(row.Written.Order(StringComparer.Ordinal), StringComparer.Ordinal),
                $"The tool wrote, made or removed {(written.Length == 0 ? "nothing" : string.Join(", ", written))} where it was to write {(row.Written.Length == 0 ? "nothing" : string.Join(", ", row.Written))}, "
                + $"so a file handed to it decides which files it writes, beyond the repository's own words:\n{said}");
            Assert.True(ran.Succeeded != row.Refused && !said.Contains("Traceback", StringComparison.Ordinal),
                $"The tool {(row.Refused ? "took" : "refused")} what it was handed with exit {ran.ExitCode}, so whoever runs it {(row.Refused ? "is told nothing of a file it can't take" : "can't do the tool's own work")}:\n{said}");
            string[] unsaid = [.. row.Said.Where(line => !said.Contains(line, StringComparison.Ordinal))];
            Assert.True(unsaid.Length == 0, $"The tool said nothing of {string.Join("; ", unsaid)}, so whoever handed it the file can't tell what to put right:\n{said}");
            Assert.True(row.Holding is null || File.ReadAllText(Path.Combine(top, row.Written[0])).Contains(row.Holding, StringComparison.Ordinal),
                $"{row.Written.FirstOrDefault()} was written without {row.Holding}, so the tool's own work is not done:\n{said}");
        }, row => row.Holds);
    }

    /// <summary>The site's translations keep their English's markup (tools/site-words.py, in a stand-in site of its own),
    /// read as a browser reads it where each stands: one adding a tag, changing an attribute, writing one with no space
    /// after a quoted value, ending the attribute's value it stands in or naming a tag by its references in JSON-LD is
    /// refused by just site-words --check, naming its language, place and what differs, and by put before it is written;
    /// translations with their English's markup pass, counted.</summary>
    [Fact]
    public async Task The_sites_translations_are_refused_where_their_markup_is_not_their_Englishs()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "just site-words runs with python3, which Windows names otherwise");
        Assert.SkipWhen(Programs.OnPath("python3") is null, "No python3 on the PATH to run the site's words");
        const string untouched = "out of step";
        await Cases.EachAsync<(string Holds, string Language, string Place, string Words, bool Put, bool Refused, string[] Named, string[] Unnamed)>(
        [
            ("translations each with its English's markup pass, counted", "", "", "", false, false,
                ["each of the 60 translated units with its English's markup"], ["markup is not", "problems"]),
            ("a tag added is refused, naming its language, its place and the tag", "de", "index: p 1", "Lies <a href=\"/notes\">die Notizen</a> <b>zuerst</b>.", false, true,
                ["de: at index: p 1, its markup is not its English's: <b> where its English has nothing"], ["fr:", untouched, "share card"]),
            ("a link's address changed is refused, naming both", "fr", "index: p 1", "Lisez <a href=\"https://example.com/\">les notes</a> d'abord.", false, true,
                ["fr: at index: p 1, its markup is not its English's: <a href=\"https://example.com/\"> where its English has <a href=\"/notes\">"], ["de:", untouched]),
            ("an attribute with no space after the quoted value before it is read as a browser reads it and refused", "ja", "index: p 1",
                "<a href=\"/notes\"onclick=\"go()\">ノート</a>を先に読む。", false, true,
                ["ja: at index: p 1, its markup is not its English's: <a href=\"/notes\" onclick=\"go()\"> where its English has <a href=\"/notes\">"], [untouched]),
            ("a quotation mark ending the attribute's value a translation stands in is refused, naming what the element reads after it", "es", "index: img alt 1",
                "La ventana\" onerror=\"go()", false, true,
                ["es: at index: img alt 1, its markup is not its English's: the end of the attribute's value, then onerror=\"go()\" where its English has nothing"], [untouched]),
            ("a JSON-LD string naming a tag by its references, which the build reads before it writes the string, is refused", "zh-Hans", "index: JSON-LD description 1",
                "一个 IDE&lt;/script&gt;&lt;script&gt;go()&lt;/script&gt;", false, true,
                ["zh-Hans: at index: JSON-LD description 1, its markup is not its English's: </script> where its English has nothing"], [untouched]),
            ("put refuses an attribute with no space after a quoted value, as the check does, writing nothing of it", "de", "index: p 1",
                "<a href=\"/notes\"onclick=\"go()\">Die Notizen</a> zuerst lesen.", true, true,
                ["refused 4 (index: p 1): its markup is not its English's: <a href=\"/notes\" onclick=\"go()\"> where its English has <a href=\"/notes\">", "de: refused 1"], []),
        ], async row =>
        {
            string root = TestFolders.Create("site-words-");
            TestFolders.Write(root, "tools/site-words.py", File.ReadAllText(Path.Combine(Debuggees.Root, "tools", "site-words.py")));
            TestFolders.Write(root, "tools/site-words/reading.json", File.ReadAllText(Path.Combine(Debuggees.Root, "tools", "site-words", "reading.json")));
            TestFolders.Write(root, "tools/site-words/words.json", "{}\n");
            TestFolders.Write(root, "tools/social-card.html", "<!doctype html>\n<html lang=\"en\">\n<head><style></style></head>\n<body><h1>A card to share</h1></body>\n</html>\n");
            TestFolders.Write(root, "site/index.html", SitePage);
            ChildResult stood = await ChildProcesses.RunAsync(ChildProcesses.Command("python3",
                    ["-I", "-B", "-c", SiteTranslated, "tools/site-words.py", .. (row.Put ? (string[])[] : [row.Language, row.Place, row.Words])], root),
                limit: TimeSpan.FromMinutes(1).Scaled(), cancel: TestContext.Current.CancellationToken);
            Assert.True(stood.Succeeded, $"The stand-in site's words could not be translated (exit {stood.ExitCode}):\n{stood.Output}{stood.Error}");
            string units = Path.Combine(root, "tools", "site-words", $"site.{row.Language}.xlf");
            string? before = row.Put ? File.ReadAllText(units) : null;
            if (row.Put)
            {
                TestFolders.Write(root, "put.txt", $"{Array.IndexOf(SitePlaces, row.Place) + 1}\t{row.Words}\n");
            }
            ChildResult ran = await ChildProcesses.RunAsync(ChildProcesses.Command("python3",
                    ["-I", "-B", "tools/site-words.py", .. (row.Put ? (string[])["put", row.Language, "put.txt"] : ["--check"])], root),
                limit: TimeSpan.FromMinutes(1).Scaled(), cancel: TestContext.Current.CancellationToken);
            string said = ran.Output + ran.Error;
            Assert.True(ran.Succeeded != row.Refused && !said.Contains("Traceback", StringComparison.Ordinal), $"The site's words were {(row.Refused ? "taken" : "refused")} "
                + $"with exit {ran.ExitCode}, so {(row.Refused ? "a translation puts markup its English lacks into a page and the share card" : "a translation is held back for markup it carries as its English does")}:\n{said}");
            Assert.True(before is null || File.ReadAllText(units) == before, $"put wrote {units} with a translation it refused, so the site is made from it:\n{said}");
            string[] unsaid = [.. row.Named.Where(line => !said.Contains(line, StringComparison.Ordinal))];
            Assert.True(unsaid.Length == 0, $"The site's words said nothing of {string.Join("; ", unsaid)}, so whoever translates can't tell what to put right:\n{said}");
            string[] named = [.. row.Unnamed.Where(line => said.Contains(line, StringComparison.Ordinal))];
            Assert.True(named.Length == 0, $"The site's words named {string.Join("; ", named)}, which they hold nothing against:\n{said}");
        }, row => row.Holds);
    }

    /// <summary>The stand-in site's one page: its title, description, JSON-LD, a paragraph with a link and a picture's
    /// words.</summary>
    private const string SitePage = """
        <!doctype html>
        <html lang="en">
        <head>
        <meta charset="utf-8">
        <title>A page of the site</title>
        <meta name="description" content="What the page says">
        <script type="application/ld+json">{"@type": "SoftwareApplication", "description": "An IDE that runs anywhere"}</script>
        </head>
        <body>
        <p>Read <a href="/notes">the notes</a> first.</p>
        <img src="/window.webp" alt="The window">
        </body>
        </html>

        """;

    /// <summary>The stand-in site's units in the order just site-words todo numbers them, the share card's last.</summary>
    private static readonly string[] SitePlaces =
        ["index: title 1", "index: meta description 1", "index: JSON-LD description 1", "index: p 1", "index: img alt 1", "social-card: h1 1"];

    /// <summary>Python that has a copy of tools/site-words.py, named as its first argument, translate each of the site's
    /// units in each language as its English, but the unit a language and a place name as the words after them, written
    /// as just site-words put writes them, and mark each share card drawn from them as just site-words cards does.</summary>
    private const string SiteTranslated = """
        import importlib.util, json, os, sys
        spec = importlib.util.spec_from_file_location("site_words", sys.argv[1])
        words = importlib.util.module_from_spec(spec)
        sys.modules[spec.name] = words
        spec.loader.exec_module(words)
        order = words.wanted()[0]
        for language in words.LANGUAGES:
            units = {key: words.Unit(english, sys.argv[4] if sys.argv[2:4] == [language.tag, place] else english, "translated", words.MACHINE, place)
                     for key, (english, place) in order.items()}
            with open(words.xliff_path(language), "w", encoding="utf-8", newline="\n") as out:
                out.write(words.xliff_text(language, units))
        for language in [words.ENGLISH, *words.LANGUAGES]:
            folder = os.path.join(words.SITE, words.card_folder(language))
            os.makedirs(folder, exist_ok=True)
            open(os.path.join(folder, "social-00000000.png"), "wb").close()
        with open(words.CARDS_DRAWN, "w", encoding="utf-8") as out:
            json.dump({tag: words.card_digest(page) for tag, page in words.everything()[4].items()}, out)
        """;

    /// <summary>The stand-in repository's place in a test's folder, with folders above it that are the test's own.</summary>
    private const string Repository = "deep/er/repo";

    private const string Records = $"{Repository}/records.json";

    private const string ThemesIndex = "src/Passenger.App/Theme/BuiltIn/passenger-themes.json";

    private const string Built = $"{Repository}/artifacts/site/built";

    private static readonly string[] Import = ["tools/xlf.py", "import", "fr", "records.json"];

    /// <summary>Python that has a copy of tools/site.py, named as its argument, take what its build folder holds into site/.</summary>
    private const string TakeBuilt = "import importlib.util, sys; spec = importlib.util.spec_from_file_location('passenger_site', sys.argv[1]); "
        + "site = importlib.util.module_from_spec(spec); sys.modules[spec.name] = site; spec.loader.exec_module(site); site.install(site.made())";

    /// <summary>Each file under a folder by its path below it, with its content's hash.</summary>
    private static Dictionary<string, string> Files(string top) => Directory.EnumerateFiles(top, "*", SearchOption.AllDirectories)
        .ToDictionary(path => PathNames.Relative(path, top)!, path => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))), StringComparer.Ordinal);

    /// <summary>A test's folder for the tools' reach: a repository with one .resx of Passenger's words, the unit tests' own,
    /// the desktop's and a carried theme's, each in French, a theme outside the carried themes' folder, and beside the
    /// repository a .resx with its French that is none of it.</summary>
    private static Dictionary<string, string> Reached()
    {
        const string theme = "{\n  \"format\": 1,\n  \"name\": \"Cubicle\",\n  \"description\": \"An office.\",\n  \"tokens\": {}\n}\n";
        return new()
        {
            [$"{Repository}/src/Lib/LibWords.resx"] = Resx(("Greeting", "Hello"), ("Farewell", "Goodbye {name}")),
            [$"{Repository}/src/Lib/xlf/LibWords.fr.xlf"] = Translation("fr", "LibWords", ("Greeting", "Hello", "translated", "Bonjour"), ("Farewell", "Goodbye {name}", "translated", "Au revoir {name}")),
            [$"{Repository}/tests/Passenger.UnitTests/Localization/TestWords.resx"] = Resx(("Greeting", "Hello")),
            [$"{Repository}/tests/Passenger.UnitTests/Localization/xlf/TestWords.fr.xlf"] = Translation("fr", "TestWords", ("Greeting", "Hello", "translated", "Bonjour")),
            [$"{Repository}/src/Passenger.App/DesktopWords.resx"] = Resx(("GenericName", "Integrated Development Environment")),
            [$"{Repository}/src/Passenger.App/xlf/DesktopWords.fr.xlf"] = Translation("fr", "DesktopWords", ("GenericName", "Integrated Development Environment", "translated", "Environnement de développement intégré")),
            [$"{Repository}/src/Passenger.App/Theme/ThemeDescriptions.resx"] = Resx(("Cubicle", "An office.")),
            [$"{Repository}/src/Passenger.App/Theme/xlf/ThemeDescriptions.fr.xlf"] = Translation("fr", "ThemeDescriptions", ("Cubicle", "An office.", "translated", "Un bureau.")),
            [$"{Repository}/{ThemesIndex}"] = "{\"format\": 1, \"themes\": [\"Cubicle.json\"], \"codeColours\": []}",
            [$"{Repository}/src/Passenger.App/Theme/BuiltIn/Cubicle.json"] = theme,
            [$"{Repository}/src/Passenger.App/Theme/Other.json"] = theme,
            ["outside/Words.resx"] = Resx(("Greeting", "Hello")),
            ["outside/xlf/Words.fr.xlf"] = Translation("fr", "Words", ("Greeting", "Hello", "translated", "Bonjour")),
        };
    }

    /// <summary>The English notes of the version a notes' check is asked of, the release's body.</summary>
    private const string NotesEnglish = "Passenger 0.9.0's notes, in English.";

    /// <summary>The message of the commit a version whose notes are not written was made by.</summary>
    private const string Commit = "Undo keeps its step near a file's end";

    /// <summary>The line that marks a language's notes a machine's translation.</summary>
    private const string Mark = "<!-- leveraged-mt: made by machine from the English; a person who speaks the language takes this line out once they have read the notes. -->\n";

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

    /// <summary>The English of the unit whose history <see cref="A_persons_review_counts_with_the_lines_it_kept_until_an_agent_changes_one"/>
    /// makes, naming the arguments a row's translation may.</summary>
    private const string ReviewedEnglish = "First {before}\nsecond {next}";

    private const string AgentsMessage = "Words\n\nCo-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>";

    /// <summary>A step of a unit's history: its translation written in a state, where one is given, then git run as given,
    /// where it is.</summary>
    private sealed record Step(string? Target, string State, string[] Run);

    /// <summary>An agent's commit of a translation marked a machine's.</summary>
    private static Step Machine(string target, string date = "2026-01-15T12:00:00Z") => new(target, "leveraged-mt", ["commit", "-q", "-am", AgentsMessage, "--date", date]);

    /// <summary>An agent's commit of a translation marked a person's.</summary>
    private static Step Marked(string target) => new(target, "translated", ["commit", "-q", "-am", AgentsMessage]);

    /// <summary>A person's commit of a translation marked a person's.</summary>
    private static Step Review(string target, string date = "2026-01-15T12:00:00Z") => new(target, "translated", ["commit", "-q", "-am", "Words reviewed", "--date", date]);

    private static Step Git(params string[] run) => new(null, "", run);

    private const string DesktopGerman = "src/Passenger.App/xlf/DesktopWords.de.xlf";

    /// <summary>German's Greeting written over, as a person or an agent writes a review: translated, no machine's mark.</summary>
    private static Dictionary<string, string?> ReviewedGreeting => new()
    {
        ["src/Lib/xlf/LibWords.de.xlf"] = Translation("de", "LibWords", ("Greeting", "Hello", "translated", "Guten Tag"), ("Product", "Passenger", "translated", "Passenger"),
            ("Farewell", "Goodbye {name}", "translated", "Auf Wiedersehen {name}")),
    };

    /// <summary>German's Greeting translated as two paragraphs, an empty line between them, marked a person's review.</summary>
    private static Dictionary<string, string?> ReviewedParagraphs(string first, string second) => new()
    {
        ["src/Lib/xlf/LibWords.de.xlf"] = Translation("de", "LibWords", ("Greeting", "Hello", "translated", $"{first}\n\n{second}"), ("Product", "Passenger", "translated", "Passenger"),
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
