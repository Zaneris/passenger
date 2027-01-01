using System.Globalization;
using Passenger.Core;

namespace Passenger.UnitTests.Localization;

/// <summary>Words said in a language (<see cref="Words"/>) over this project's own TestWords.resx, translated into French
/// and, its greeting alone, Punjabi in Gurmukhi (xlf/TestWords.*.xlf, made satellites as the project builds): the nearest
/// carried language of .NET's chain, never across a change of script, else English; the system's languages followed to
/// the first that reaches one; a message's arguments, plurals by CLDR's rules and numbers in the asked culture; lists,
/// whiles, sizes and numbers by CLDR's patterns; a translation waiting or naming other arguments giving way to the English;
/// and the pseudo-locale.</summary>
public class WordsTests
{
    private static readonly IReadOnlyList<CultureInfo> Carried = UiLanguage.CarriedBy(typeof(WordsTests).Assembly);

    private static UiLanguage In(string tag) => UiLanguage.Of(tag, Carried) ?? throw new InvalidOperationException($"{tag} reaches no carried language");

    [Fact]
    public void Words_are_said_in_the_nearest_carried_language_of_their_chain_with_its_plurals_and_numbers() => Cases.All(
        ("the build carries each language its translations name", () => Assert.True(Carried.Select(c => c.Name).SequenceEqual(["fr", "pa"]),
            $"The test project carries [{string.Join(", ", Carried.Select(c => c.Name))}], where its xlf files name fr and pa: the build's satellites or the generator's attribute missed one")),
        ("a culture reaches the nearest carried language of its chain, never across a change of script, else English", A_culture_reaches_the_nearest_carried_language_never_across_a_script),
        ("the system's languages are followed to the first that reaches a carried one", The_systems_languages_are_followed_to_the_first_that_reaches_a_carried_one),
        ("a message says its arguments, plurals and numbers in its language", A_message_says_its_arguments_plurals_and_numbers_in_its_language),
        ("the name in a message is known by where its argument stands, in every language", The_name_in_a_message_is_known_by_where_its_argument_stands),
        ("a translation waiting or naming other arguments gives way to the English", A_translation_waiting_or_naming_other_arguments_gives_way_to_the_English),
        ("lists, whiles, sizes and numbers are said by the language's CLDR patterns, in English by Passenger's own", Lists_whiles_sizes_and_numbers_are_said_by_the_languages_CLDR_patterns),
        ("the pseudo-locale accents, lengthens and brackets a resource's words and leaves names alone", The_pseudo_locale_accents_lengthens_and_brackets_words_and_leaves_names_alone),
        ("every class a .resx fills finds its words in its assembly, whatever .cs file of its name stands beside it", Every_class_a_resx_fills_finds_its_words),
        ("words kept for a later session are said again in the language then in force, else as their English", Words_kept_are_said_again_in_the_language_then_in_force),
        ("Passenger's English is spelled as American English spells it", Passengers_English_is_spelled_as_American_English_spells_it),
        ("a place's path is written by PlacePath alone, in every language", A_places_path_is_written_by_PlacePath_alone),
        ("a moment is said in the person's culture, in English Passenger's own, and said again as it was kept", A_moment_is_said_in_the_persons_culture),
        ("words sort by the person's language's collation and match ignoring accents and case", Words_sort_by_their_languages_collation_and_match_ignoring_accents));

    /// <summary>The languages Core's words carry that the moments, order and matching rows read, beside this project's own.</summary>
    private static readonly IReadOnlyList<CultureInfo> CarriedByCore = [.. new[] { "de", "fr", "ja", "tr", "zh-Hans" }.Select(CultureInfo.GetCultureInfo)];

    private static UiLanguage Spoken(string tag) => UiLanguage.Of(tag, CarriedByCore) ?? throw new InvalidOperationException($"{tag} reaches no language Core carries");

    /// <summary>A language Core carries whose dates and times are written in the patterns given here, never the machine's own,
    /// which .NET may lay over a culture's (a person's 12-hour clock), so a row reads alike on every system.</summary>
    private static UiLanguage Written(string tag, string day, string clock, string point, string am = "", string pm = "")
    {
        CultureInfo culture = (CultureInfo)CultureInfo.GetCultureInfo(tag).Clone();
        DateTimeFormatInfo format = culture.DateTimeFormat;
        (format.ShortDatePattern, format.ShortTimePattern, format.LongTimePattern, format.AMDesignator, format.PMDesignator) = (day, clock, clock + ":ss", am, pm);
        // A pattern's '/' and ':' are the culture's separators, which a person's own settings may change too.
        (format.DateSeparator, format.TimeSeparator) = ("/", ":");
        culture.NumberFormat.NumberDecimalSeparator = point;
        return UiLanguage.Of(culture, CarriedByCore) ?? throw new InvalidOperationException($"{tag} reaches no language Core carries");
    }

    private static void A_moment_is_said_in_the_persons_culture()
    {
        DateTime at = new(2026, 3, 9, 15, 45, 7, 123);
        DateTimeOffset instant = new(at);
        UiLanguage german = Written("de", "dd.MM.yyyy", "HH:mm", ",");
        UiLanguage french = Written("fr", "dd/MM/yyyy", "HH:mm", ",");
        UiLanguage chinese = Written("zh-Hans", "yyyy/M/d", "HH:mm", ".");
        UiLanguage twelveHours = Written("zh-Hans", "yyyy/M/d", "tth:mm", ".", "上午", "下午");
        System.Text.Json.JsonSerializerOptions options = new() { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase };
        KeptWords kept = System.Text.Json.JsonSerializer.Deserialize<KeptWords>(System.Text.Json.JsonSerializer.Serialize(Moments.Words(instant).Keep(), options), options)!;
        Cases.Each(
        [
            ("a date and time, in English", Moments.Words(instant).English, "2026-03-09 15:45"),
            ("a date and time, as agents and logs keep it", Moments.Said(instant), "2026-03-09 15:45"),
            ("a time to the millisecond, in English", Moments.Words(instant, MomentParts.ClockMilliseconds).English, "15:45:07.123"),
            ("a date and time, in German", Moments.Words(instant).In(german), "09.03.2026 15:45"),
            ("a time to the millisecond, in German", Moments.Words(instant, MomentParts.ClockMilliseconds).In(german), "15:45:07,123"),
            ("a date and time, in French", Moments.Words(instant).In(french), "09/03/2026 à 15:45"),
            ("a date and time, in Chinese", Moments.Words(instant).In(chinese), "2026/3/9 15:45"),
            ("a date and time on the person's own 12-hour clock, in Chinese", Moments.Words(instant).In(twelveHours), "2026/3/9 下午3:45"),
            ("a database's reading to its fraction, in German", Moments.Read(at).In(german), "09.03.2026 15:45:07,123"),
            ("a moment today, in German", Moments.Words(new DateTimeOffset(DateTime.Today.AddHours(9)), MomentParts.Recent).In(german), "Heute 09:00"),
            ("a moment yesterday, in Chinese", Moments.Words(new DateTimeOffset(DateTime.Today.AddDays(-1).AddHours(9)), MomentParts.Recent).In(chinese), "昨天 09:00"),
            ("a moment kept and said again, in German", Words.Of(kept, typeof(Moments).Assembly).In(german), "09.03.2026 15:45"),
        ], row => Assert.True(row.Item2 == row.Item3, $"{row.Item1} reads \"{row.Item2}\", not \"{row.Item3}\""), row => row.Item1);
    }

    private static void Words_sort_by_their_languages_collation_and_match_ignoring_accents()
    {
        Cases.Each(
        [
            ("German puts Ä beside A", Spoken("de"), new[] { "Zebra", "Äpfel", "Birne", "Apfel" }, new[] { "Apfel", "Äpfel", "Birne", "Zebra" }),
            ("French puts É beside E", Spoken("fr"), ["Zèbre", "École", "Arbre", "Eau"], ["Arbre", "Eau", "École", "Zèbre"]),
            ("Chinese sorts by pinyin", Spoken("zh-Hans"), ["上海", "北京", "广州"], ["北京", "广州", "上海"]),
            ("Japanese sorts hiragana and katakana together, by their sounds", Spoken("ja"), ["かもめ", "アサヒ", "さくら"], ["アサヒ", "かもめ", "さくら"]),
            ("Turkish puts ç after c and the dotless ı before i", Spoken("tr"), ["iğne", "ılık", "çay", "ceviz"], ["ceviz", "çay", "ılık", "iğne"]),
        ], row =>
        {
            string[] sorted = [.. row.Item3.Order(Collation.Of(row.Item2))];
            Assert.True(sorted.SequenceEqual(row.Item4), $"{row.Item1}, yet [{string.Join(", ", row.Item3)}] sorts as [{string.Join(", ", sorted)}], not [{string.Join(", ", row.Item4)}]");
        }, row => row.Item1);
        Cases.Each(
        [
            ("French typed without accents finds the accented", "Débogage", "debogage", true),
            ("German's umlaut is found by its plain vowel, in any case", "Änderungen übernehmen", "ANDERUNG", true),
            ("Chinese is found as written", "调试程序", "调试", true),
            ("Turkish typed without its dotless ı finds it", "Kesme noktası", "noktasi", true),
            ("Turkish's dotted İ is found by a capital I, as the dotless ı by an i", "İptal Işık", "IPTAL isik", true),
            ("a word not there is not found", "Débogage", "deboguer", false),
        ], row => Assert.True(WordsMatch.Finds(row.Item2, row.Item3) == row.Item4,
            $"{row.Item1}, yet \"{row.Item3}\" {(row.Item4 ? "does not find" : "finds")} \"{row.Item2}\""), row => row.Item1);
        Assert.True(ReferenceEquals(WordsMatch.Folded("debu"), "debu") && WordsMatch.Folded("한국어") == "한국어",
            "Folding makes a new string of ASCII typed in lower case, which a key in Find Action folds, or changes a Hangul syllable, which it has no accent to take off");
    }

    /// <summary>British spellings Passenger's English once had; a word right after a double quote is a format's own (a theme
    /// file's "colour"), and Settings' search words may hold them to find a row by either.</summary>
    private static readonly System.Text.RegularExpressions.Regex British = new(@"\b(colour\w*|behaviour\w*|favour\w*|honour\w*|neighbour\w*|analys(e|ed|ing)"
        + @"|\w*(organis|recognis|realis|initialis|serialis|normalis|optimis|customis|prioritis|summaris|synchronis|visualis|localis|authoris|categoris|minimis|maximis)"
        + @"(e|ed|es|ing|ation|ations|er|ers)|centre[sd]?|licence[sd]?|cancell(ed|ing)|labell(ed|ing)|modell(ed|ing)|travell(ed|ing|er)|grey(s|ed|ing)?|catalogue[sd]?"
        + @"|judgement|whilst)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Every neutral .resx under src/ says its English (its text, not its arguments' names) in American spelling.</summary>
    private static void Passengers_English_is_spelled_as_American_English_spells_it()
    {
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Passenger.slnx")))
        {
            root = root.Parent;
        }
        Assert.True(root is not null, $"No Passenger.slnx above {AppContext.BaseDirectory} to read the English of");
        List<string> found = [];
        foreach (string resx in Directory.EnumerateFiles(Path.Combine(root.FullName, "src"), "*.resx", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            if (Path.GetFileName(resx).Count(c => c == '.') != 1 || resx.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            {
                continue;
            }
            foreach (System.Xml.Linq.XElement data in System.Xml.Linq.XDocument.Load(resx).Root!.Elements("data"))
            {
                if (data.Attribute("type") is not null || data.Attribute("mimetype") is not null || (string?)data.Element("comment") is { } note && note.StartsWith("Settings' search", StringComparison.Ordinal))
                {
                    continue;
                }
                foreach (string text in Texts(MessagePattern.Parse((string?)data.Element("value") ?? string.Empty).Parts))
                {
                    found.AddRange(British.Matches(text).Where(m => m.Index == 0 || text[m.Index - 1] != '"')
                        .Select(m => $"{Path.GetFileName(resx)} {data.Attribute("name")?.Value}: {m.Value}"));
                }
            }
        }
        Assert.True(found.Count == 0, $"{found.Count} British spellings in Passenger's English, which a person reads in American spelling everywhere else: {string.Join("; ", found)}");

        static IEnumerable<string> Texts(IReadOnlyList<MessagePart> parts) => parts.SelectMany<MessagePart, string>(part => part switch
        {
            TextPart text => [text.Text],
            ArgumentPart argument => argument.Cases.SelectMany(c => Texts(c.Parts)),
            _ => [],
        });
    }

    /// <summary>No words under src/ write a place's path by hand (Settings | Editor, File | Save, another program's menu):
    /// each takes it as an argument PlacePath makes, so its separator is PlacePath.Then's alone, in the English, in every
    /// translation, and in each note a translator reads.</summary>
    private static void A_places_path_is_written_by_PlacePath_alone()
    {
        string src = Path.Combine(Root(), "src");
        System.Xml.Linq.XNamespace xliff = "urn:oasis:names:tc:xliff:document:1.2";
        List<string> found = [];
        foreach (string file in Directory.EnumerateFiles(src, "*.*", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            bool english = file.EndsWith(".resx", StringComparison.Ordinal) && Path.GetFileName(file).Count(c => c == '.') == 1;
            if (!english && !file.EndsWith(".xlf", StringComparison.Ordinal))
            {
                continue;
            }
            string raw = File.ReadAllText(file);
            if (!raw.Contains('|') && !raw.Contains('›') && !raw.Contains("&#", StringComparison.Ordinal))
            {
                continue;
            }
            System.Xml.Linq.XElement root = System.Xml.Linq.XDocument.Parse(raw).Root!;
            IEnumerable<(string Key, string? Said, string? Note)> units = english
                ? root.Elements("data").Select(d => ((string)d.Attribute("name")!, (string?)d.Element("value"), (string?)d.Element("comment")))
                : root.Descendants(xliff + "trans-unit").Select(u => ((string)u.Attribute("id")!, (string?)u.Element(xliff + "target"), (string?)null));
            foreach ((string key, string? said, string? note) in units)
            {
                bool own = Path.GetFileName(file).StartsWith("PlacePath.", StringComparison.Ordinal) && key == "Then";
                if (!own && said is { } words && (words.Contains(" | ", StringComparison.Ordinal) || words.Contains('›')) || note?.Contains('›') == true)
                {
                    found.Add($"{Path.GetFileName(file)} {key}: {said}");
                }
            }
        }
        Assert.True(found.Count == 0, $"{found.Count} words write a place's path by hand, so it reads otherwise than the window names it and in two "
            + $"separators: take it as {{place}}, made by PlacePath.Of from each step's own words (MainMenu.PlaceOf, SettingsDialog.PlaceOf):\n{string.Join("\n", found)}");
    }

    /// <summary>The repository's root, above the test's own folder.</summary>
    private static string Root()
    {
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Passenger.slnx")))
        {
            root = root.Parent;
        }
        Assert.True(root is not null, $"No Passenger.slnx above {AppContext.BaseDirectory} to read the words of");
        return root.FullName;
    }

    /// <summary>Words kept as a state file keeps them (through JSON), said again in French, or as their English where the
    /// key is gone or takes other arguments; words a language's own patterns say kept by what they say.</summary>
    private static void Words_kept_are_said_again_in_the_language_then_in_force()
    {
        UiLanguage canada = In("fr-CA");
        Words said = TestWords.NotAProject(TestWords.Greeting);
        System.Text.Json.JsonSerializerOptions options = new() { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase };
        KeptWords kept = System.Text.Json.JsonSerializer.Deserialize<KeptWords>(System.Text.Json.JsonSerializer.Serialize(said.Keep(), options), options)!;
        System.Reflection.Assembly home = typeof(WordsTests).Assembly;
        KeptWords Patterned() => System.Text.Json.JsonSerializer.Deserialize<KeptWords>(System.Text.Json.JsonSerializer.Serialize(
            Plural.Listed([Durations.Words(TimeSpan.FromSeconds(90)), Sizes.Words(1536)]).Keep(), options), options)!;
        // The greeting by its French name and its name in the reader's language, as a language is named in its own and the reader's.
        Words bonjour = Words.Verbatim("Bonjour");
        Words unrepeated = Words.Unrepeated(Plural.Listed([bonjour, TestWords.Greeting]), bonjour, TestWords.Greeting);
        KeptWords keptUnrepeated = System.Text.Json.JsonSerializer.Deserialize<KeptWords>(System.Text.Json.JsonSerializer.Serialize(unrepeated.Keep(), options), options)!;
        Cases.Each(
        [
            ("words with words as an argument, in French", Words.Of(kept, home).In(canada), said.In(canada)),
            ("words whose key is gone, as their English", Words.Of(kept with { Key = "Gone" }, home).In(canada), said.English),
            ("words given other arguments, as their English", Words.Of(kept with { Arguments = [] }, home).In(canada), said.English),
            ("a name, as written", Words.Of(Words.Verbatim("Api").Keep(), home).In(canada), "Api"),
            ("a sentence as a clause, in French", Words.Of(said.Uncapitalized().Keep(), home).In(canada), said.Uncapitalized().In(canada)),
            ("a list of a while and a size, in French", Words.Of(Patterned(), home).In(canada),
                Plural.Listed([Durations.Words(TimeSpan.FromSeconds(90)), Sizes.Words(1536)]).In(canada)),
            ("a share padded in its column, in French", Words.Of(System.Text.Json.JsonSerializer.Deserialize<KeptWords>(System.Text.Json.JsonSerializer.Serialize(
                Numbers.Percent(12.5, 1).PaddedLeft(8).Keep(), options), options)!, home).In(canada), Numbers.Percent(12.5, 1).PaddedLeft(8).In(canada)),
            ("a name and its name in English, both in English", Words.Of(keptUnrepeated, home).English, "Bonjour and Hello"),
            ("a name and its name in French, once in French", Words.Of(keptUnrepeated, home).In(canada), "Bonjour"),
            ("words joined to a name, in French", Words.Of(System.Text.Json.JsonSerializer.Deserialize<KeptWords>(System.Text.Json.JsonSerializer.Serialize(
                Words.Joined("+", bonjour, TestWords.Greeting).Keep(), options), options)!, home).In(canada), $"Bonjour+{TestWords.Greeting.In(canada)}"),
        ], row => Assert.True(row.Item2 == row.Item3, $"{row.Item1} reads \"{row.Item2}\", not \"{row.Item3}\""), row => row.Item1);
    }

    /// <summary>Each class WordsResources fills, in every Passenger assembly this project loads, reaches its English through
    /// its ResourceManager: the manifest name is the .resx's folder and name, as the class is.</summary>
    private static void Every_class_a_resx_fills_finds_its_words()
    {
        Type[] near = [typeof(Words), typeof(Passenger.Text.TextSearch), typeof(Passenger.Workspace.Gherkin.StepLibrary), typeof(Passenger.Dap.DebuggerWords),
            typeof(Passenger.Profiler.ProfilerWords), typeof(Passenger.Terminal.TerminalWords), typeof(Passenger.Vcs.Git), typeof(Passenger.Xaml.XamlFile)];
        List<string> unfound = [];
        foreach (Type type in near.Select(t => t.Assembly).Distinct().SelectMany(a => a.GetTypes()))
        {
            if (type.GetProperty("WordsResources", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static) is { } property
                && property.GetValue(null) is System.Resources.ResourceManager resources && resources.GetResourceSet(CultureInfo.InvariantCulture, true, false) is null)
            {
                unfound.Add($"{type.FullName} (looked for {resources.BaseName}.resources)");
            }
        }
        Assert.True(unfound.Count == 0, $"{unfound.Count} classes a .resx fills find none of its words, so each of their words throws as it is said: {string.Join(", ", unfound)}");
    }

    private static void A_culture_reaches_the_nearest_carried_language_never_across_a_script() => Cases.Each(
    [
        ("fr-CA", "Bonjour"),
        ("fr", "Bonjour"),
        ("pa-IN", "ਸਤ ਸ੍ਰੀ ਅਕਾਲ"),
        ("pa-Guru-IN", "ਸਤ ਸ੍ਰੀ ਅਕਾਲ"),
        ("pa-Arab-PK", "Hello"),
        ("zh-Hant-TW", "Hello"),
        ("ja-JP", "Hello"),
        ("en-GB", "Hello"),
    ], row =>
    {
        (string tag, string greeting) = row;
        UiLanguage language = UiLanguage.Choose([tag], Carried);
        Assert.True(TestWords.Greeting.In(language) == greeting, $"{tag} reads the greeting as \"{TestWords.Greeting.In(language)}\", where its nearest "
            + $"carried language of the same script says \"{greeting}\": a person whose system asks {tag} reads another language's words, or none of their own");
    }, row => row.Item1);

    private static void The_systems_languages_are_followed_to_the_first_that_reaches_a_carried_one()
    {
        UiLanguage french = UiLanguage.Choose(["ja-JP", "fr-CA", "en-US"], Carried);
        Assert.True(french.Reached?.Name == "fr" && french.Asked.Name == "fr-CA",
            $"A system preferring Japanese, then Canadian French, chose {french.Tag} reaching {french.Reached?.Name ?? "English"}, where Japanese is not carried and fr-CA reaches fr");
        UiLanguage english = UiLanguage.Choose(["en-US", "fr"], Carried);
        Assert.True(english.IsEnglish, $"A system preferring English before French chose {english.Reached?.Name}, where its first choice is English");
        UiLanguage none = UiLanguage.Choose(["ja"], Carried);
        Assert.True(none.IsEnglish && none.Asked.Name == "ja",
            $"A system preferring only Japanese chose {none.Reached?.Name ?? "English"} asked as {none.Asked.Name}: English words, its asked culture Japanese for its fonts");
    }

    private static void A_message_says_its_arguments_plurals_and_numbers_in_its_language()
    {
        UiLanguage canada = In("fr-CA");
        string Grouped(double number) => number.ToString("#,0.###", canada.Asked);
        Cases.Each(
        [
            ("no file, in English", TestWords.FilesFound(0).English, "No file found"),
            ("one file, in English", TestWords.FilesFound(1).English, "1 file found"),
            ("1,500 files, in English", TestWords.FilesFound(1500).English, "1,500 files found"),
            ("no file, in French", TestWords.FilesFound(0).In(canada), "Aucun fichier trouvé"),
            ("1.5 files, singular in French", TestWords.FilesFound(1.5).In(canada), $"{Grouped(1.5)} fichier trouvé"),
            ("a million files, French's many", TestWords.FilesFound(1_000_000).In(canada), $"{Grouped(1_000_000)} de fichiers trouvés"),
            ("a name and words nested, in French", TestWords.Stopped(TestWords.NotAProject("Api"), "disk full").In(canada), "Api n'est pas un projet s'est arrêté : disk full"),
            ("a select's case", TestWords.Moved("folder").In(canada), "Le dossier a été déplacé"),
            ("a select's other", TestWords.Moved("link").English, "It moved"),
            ("numbers in English", TestWords.Measured(1234.5, 7.6).English, "1,234.5 of 8"),
            ("numbers in Canadian French", TestWords.Measured(1234.5, 7.6).In(canada), $"{Grouped(1234.5)} sur 8"),
            ("apostrophes quoting and standing for themselves", TestWords.Quoted.English, "The folder's {braces} and it's quoted"),
            ("verbatim words in French", ((Words)"Api.csproj").In(canada), "Api.csproj"),
            ("words without their dots, in English", TestWords.AsksMore.TrimmedEnd('…').English, "Rename"),
            ("words without their dots, in French", TestWords.AsksMore.TrimmedEnd('…').In(canada), "Renommer"),
            ("a sentence without its full stop", ((Words)"It stays as it is.").WithoutFullStop().English, "It stays as it is"),
            ("a sentence without its full stop, as Japanese and Chinese write it", ((Words)"今のままです。").WithoutFullStop().English, "今のままです"),
            ("a sentence without its full stop, as Hindi and Punjabi write it", ((Words)"वैसा ही रहता है।").WithoutFullStop().English, "वैसा ही रहता है"),
            ("a question, which has none", ((Words)"Does it run?").WithoutFullStop().English, "Does it run?"),
            ("a clause as a sentence, verbatim", ((Words)"it ended").Capitalized().English, "It ended"),
            ("a clause as a sentence, in French", TestWords.NotAProject("api").Capitalized().In(canada), "Api n'est pas un projet"),
            ("a sentence as a clause, verbatim", ((Words)"Without it").Uncapitalized().English, "without it"),
            ("a sentence as a clause, in French", TestWords.NotAProject("Api").Uncapitalized().In(canada), "api n'est pas un projet"),
        ], row => Assert.True(row.Item2 == row.Item3, $"{row.Item1} reads \"{row.Item2}\", not \"{row.Item3}\""), row => row.Item1);
    }

    private static void The_name_in_a_message_is_known_by_where_its_argument_stands() => Cases.Each(
    [
        ("a name at the start, in English", TestWords.NotAProject("Api"), UiLanguage.English, "Api"),
        ("the longer of two, at the end, in French", TestWords.Stopped("Api", "disk full"), In("fr"), "disk full"),
        ("the name in the words another message takes, in French", TestWords.Stopped(TestWords.NotAProject("Greenhouse.Core"), "full"), In("fr"), "Greenhouse.Core"),
        ("past the pseudo-locale's bracket", TestWords.Stopped("Api", "full"), In(UiLanguage.PseudoTag), "full"),
        ("none in a count's words", TestWords.FilesFound(1500), In("fr"), null),
        ("none in words that take no argument", TestWords.Greeting, In("fr"), null),
        ("none told in verbatim words, all name", (Words)"feature/longer", UiLanguage.English, null),
    ], row =>
    {
        string? named = row.Item2.NameIn(row.Item3) is (int start, int length) ? row.Item2.In(row.Item3).Substring(start, length) : null;
        Assert.True(named == row.Item4, $"{row.Item1}: \"{row.Item2.In(row.Item3)}\" holds the name \"{named ?? "none"}\", not \"{row.Item4 ?? "none"}\"");
    }, row => row.Item1);

    private static void Lists_whiles_sizes_and_numbers_are_said_by_the_languages_CLDR_patterns()
    {
        UiLanguage canada = In("fr-CA");
        UiLanguage punjabi = In("pa-IN");
        UiLanguage japanese = Spoken("ja-JP");
        UiLanguage turkish = Spoken("tr-TR");
        string Grouped(double number) => number.ToString("#,0.###", canada.Asked);
        Words three = Plural.Listed(Words.Names(["Api", "Web", "Worker"]));
        Cases.Each(
        [
            ("three names, in English", three.English, "Api, Web and Worker"),
            ("three names, in French", three.In(canada), "Api, Web et Worker"),
            ("a choice of two, in Punjabi", Plural.Either(Words.Names(["Api", "Web"])).In(punjabi), "Api ਜਾਂ Web"),
            ("three names, in Japanese", three.In(japanese), "Api、Web、Worker"),
            ("a choice of three, in Japanese, a space between its or and a Latin name", Plural.Either(Words.Names(["Float", "Cube", "Any"])).In(japanese), "Float、Cube、または Any"),
            ("three names, in Turkish", three.In(turkish), "Api, Web ve Worker"),
            ("a while of minutes, in English", Durations.Words(TimeSpan.FromSeconds(90)).English, "1.5 minutes"),
            ("a while of minutes, French's one", Durations.Words(TimeSpan.FromSeconds(90)).In(canada), $"{Grouped(1.5)} minute"),
            ("a while of milliseconds, in French", Durations.Words(TimeSpan.FromMilliseconds(250)).In(canada), "250\u202Fms"),
            ("a while of hours, Punjabi's other", Durations.Words(TimeSpan.FromHours(2)).In(punjabi), "2 ਘੰਟੇ"),
            ("a while of hours, in Japanese", Durations.Words(TimeSpan.FromHours(2)).In(japanese), "2 時間"),
            ("a while of hours, in Turkish", Durations.Words(TimeSpan.FromHours(2)).In(turkish), "2 saat"),
            ("a size, in English", Sizes.Words(1536).English, "1.5 KB"),
            ("a size, in French", Sizes.Words(1536).In(canada), $"{Grouped(1.5)}\u202Fko"),
            ("a count, in French", Numbers.Words(1234567).In(canada), Grouped(1234567)),
            ("a measure in a column padded to its width, in English", Numbers.Column(12, 1).PaddedLeft(6).English, "  12.0"),
            ("a measure in a column, in French", Numbers.Column(1234.5, 1).In(canada), 1234.5.ToString("N1", canada.Asked)),
            ("a share, in English", Numbers.Percent(12.5, 1).English, "12.5%"),
            ("a share, in French", Numbers.Percent(12.5, 1).In(canada), 0.125.ToString("P1", canada.Asked)),
            ("a list and a while given a message, in French", TestWords.Stopped(three, Durations.Words(TimeSpan.FromSeconds(3))).In(canada),
                "Api, Web et Worker s'est arrêté : 3\u202Fs"),
        ], row => Assert.True(row.Item2 == row.Item3, $"{row.Item1} reads \"{row.Item2}\", not \"{row.Item3}\""), row => row.Item1);
        string pseudo = Durations.Words(TimeSpan.FromSeconds(90)).In(In(UiLanguage.PseudoTag));
        Assert.True(pseudo.StartsWith("[1.5 ɱîñûţéš", StringComparison.Ordinal) && pseudo.EndsWith(']'),
            $"The pseudo-locale says a while as \"{pseudo}\", where it accents and brackets a while as it does a resource's words");
    }

    private static void A_translation_waiting_or_naming_other_arguments_gives_way_to_the_English()
    {
        UiLanguage french = In("fr");
        Cases.Each(
        [
            ("a unit not yet translated", TestWords.NotYetTranslated.In(french), "Not yet translated"),
            ("a unit translated as its English", TestWords.EnglishOnly.In(french), "Only in English"),
            ("a translation older than its English, still shown until reviewed", TestWords.EnglishChanged.In(french), "Mots dont l'anglais a changé"),
            ("a translation older than its English and naming another argument", TestWords.Renamed("Api").In(french), "Api was renamed"),
        ], row => Assert.True(row.Item2 == row.Item3, $"{row.Item1} reads \"{row.Item2}\" in French, not \"{row.Item3}\""), row => row.Item1);
    }

    private static void The_pseudo_locale_accents_lengthens_and_brackets_words_and_leaves_names_alone()
    {
        UiLanguage pseudo = In(UiLanguage.PseudoTag);
        string greeting = TestWords.Greeting.In(pseudo);
        Assert.True(greeting.StartsWith("[Ĥéļļö", StringComparison.Ordinal) && greeting.EndsWith(']') && greeting.Length >= "[Hello]".Length + 2,
            $"The pseudo-locale says \"Hello\" as \"{greeting}\", where it accents each letter, makes the words 40% longer and brackets them");
        string trimmed = TestWords.AsksMore.TrimmedEnd('…').In(pseudo);
        Assert.True(trimmed.StartsWith("[Ŕéñåɱé·", StringComparison.Ordinal) && trimmed.EndsWith(']'),
            $"The pseudo-locale says \"Rename…\" without its dots as \"{trimmed}\", where it takes them off before it lengthens and brackets the words");
        string named = TestWords.NotAProject("Api").In(pseudo);
        Assert.True(named.StartsWith("[Api ", StringComparison.Ordinal), $"The pseudo-locale says a project's name as \"{named}\": a name is said as written");
        Assert.True(In(UiLanguage.MirroredTag).RightToLeft && !pseudo.RightToLeft, "The mirrored pseudo-locale lays windows out right to left, and the other left to right");
    }

    [Fact]
    public void Each_languages_plural_categories_are_CLDRs() => Cases.Each(
    [
        ("en", 1.0, 0, "one"), ("en", 0.0, 0, "other"), ("en", 1.0, 1, "other"),
        ("fr", 0.0, 0, "one"), ("fr", 1.5, 1, "one"), ("fr", 2.0, 0, "other"), ("fr", 1_000_000.0, 0, "many"),
        ("pt", 0.0, 0, "one"), ("pt-PT", 0.0, 0, "other"), ("hi", 0.0, 0, "one"), ("pa", 1.0, 0, "one"), ("pa", 2.0, 0, "other"),
        ("zh-Hans", 1.0, 0, "other"), ("ja", 1.0, 0, "other"), ("tr", 1.0, 0, "one"), ("tr", 2.0, 0, "other"), ("ru", 2.0, 0, "few"), ("ru", 5.0, 0, "many"), ("ru", 21.0, 0, "one"),
        ("ar", 0.0, 0, "zero"), ("ar", 2.0, 0, "two"), ("ar", 103.0, 0, "few"), ("ar", 11.0, 0, "many"), ("ar", 100.0, 0, "other"),
    ], row =>
    {
        (string tag, double count, int places, string category) = row;
        string found = PluralRules.Of(CultureInfo.GetCultureInfo(tag), count, places);
        Assert.True(found == category, $"{tag} takes {count} written with {places} places as {found}, where CLDR's rules say {category}");
    }, row => $"{row.Item1} {row.Item2}");
}
