using Passenger.Roslyn.Extension;
using Passenger.TestTables;

namespace Passenger.UnitTests.Roslyn;

/// <summary>A title or message of Roslyn's server in the language it speaks, matched against the server's wording of a
/// title and said again in English with what fills its holes: Passenger finds its own actions among a German server's and
/// tells an agent the server's words in English this way.</summary>
public sealed class WordingFormatTests
{
    [Fact]
    public void A_servers_words_in_a_language_match_their_wording_and_say_the_english_with_what_fills_each_hole()
    {
        Cases.Each(new (string Holds, string Format, string Text, bool Whole, string English, string? Said)[]
        {
            ("a German title, its hole between its words, says the English around what fills it",
                "Parameter für \"{0}\" einführen", "Parameter für \"1024\" einführen", true, "Introduce parameter for '{0}'", "Introduce parameter for '1024'"),
            ("a message's two holes are taken in turn, the words after them its own",
                "Der Typ \"{0}\" kann nicht implizit in \"{1}\" konvertiert werden.", "Der Typ \"string\" kann nicht implizit in \"int\" konvertiert werden.", true,
                "Cannot implicitly convert type '{0}' to '{1}'", "Cannot implicitly convert type 'string' to 'int'"),
            ("holes the English writes in another order are filled by their indexes",
                "„{1}“ in „{0}“", "„a“ in „b“", true, "{0} holds {1}", "b holds a"),
            ("asked at its start, a title going on past the wording matches it",
                "Lokale Konstante für \"{0}\" bereitstellen", "Lokale Konstante für \"1024\" bereitstellen (überall)", false, "Introduce local constant for '{0}'",
                "Introduce local constant for '1024'"),
            ("asked whole, the same title going on is no match",
                "Lokale Konstante für \"{0}\" bereitstellen", "Lokale Konstante für \"1024\" bereitstellen (überall)", true, "Introduce local constant for '{0}'", null),
            ("a title of other words is no match", "Parameter für \"{0}\" einführen", "Feld für \"x\" einführen", true, "Introduce parameter for '{0}'", null),
            ("a German server's log line of a project loaded gives its path, quoted as German quotes it",
                "Laden von \"{0}\" erfolgreich abgeschlossen", "Laden von \"/work/App/App.csproj\" erfolgreich abgeschlossen", true, "Successfully completed load of {0}",
                "Successfully completed load of /work/App/App.csproj"),
            ("a German server's line of a batch's end matches with its count and time",
                "(Neu-)Laden von {0} Projekt(en) in {1} abgeschlossen", "(Neu-)Laden von 2 Projekt(en) in 00:00:01.25 abgeschlossen", false,
                "Completed (re)load of {0} project(s) in {1}", "Completed (re)load of 2 project(s) in 00:00:01.25"),
            ("a German server's restore line gives its stage's file and what it says, after the server's own \": \"",
                "\"{0}\" wird wiederhergestellt: {1}", "\"App.csproj\" wird wiederhergestellt: \"dotnet restore\" wird auf \"C:\\work\\App.csproj\" ausgeführt", true,
                "Restoring {0}: {1}", "Restoring App.csproj: \"dotnet restore\" wird auf \"C:\\work\\App.csproj\" ausgeführt"),
            ("a German restore's start gives the path restored", "\"dotnet restore\" wird auf \"{0}\" ausgeführt",
                "\"dotnet restore\" wird auf \"/work/App/App.csproj\" ausgeführt", true, "Running dotnet restore on {0}", "Running dotnet restore on /work/App/App.csproj"),
            ("doubled braces are words, not a hole", "{{0}} heißt {0}", "{0} heißt x", true, "{{0}} is {0}", "{0} is x"),
            ("a hole written twice takes the same text both times", "{0} = {0}", "a = b", true, "{0} is {0}", null),
            ("a hole takes at least a character", "Feld \"{0}\"", "Feld \"\"", true, "Field '{0}'", null),
        }, row =>
        {
            WordingFormat format = WordingFormat.Read(row.Format) ?? throw new InvalidOperationException($"{row.Format} did not read");
            Assert.Equal(row.Said, format.Match(row.Text, row.Whole) is { } filled ? WordingFormat.Read(row.English)!.Filled(filled) : null);
        }, row => row.Holds);
        Assert.Null(WordingFormat.Read("a {x} b"));
        Assert.Null(WordingFormat.Read("a } b"));
        Assert.Null(WordingFormat.Read("a {0"));
    }
}
