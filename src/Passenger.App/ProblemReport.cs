using System.Runtime.InteropServices;
using System.Text;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App;

/// <summary>A problem reported on GitHub's new issue page for Passenger's repository, filled in for the person to read,
/// change and submit in their browser; Passenger sends nothing itself. It holds a title, the repository's form (Now, The
/// aim, Done when) with the person's own words to write, an error's exception and stack, and what this Passenger is and
/// runs on, and nothing private (<see cref="ReportPrivacy"/>). Its address is held to what a browser takes: a long error
/// is cut at a line's end, saying so and naming the log that keeps it whole.</summary>
[VerbatimWords("an issue for Passenger's repository, in English as its maintainers read it, as About's Copy gives Passenger's facts")]
public static class ProblemReport
{
    /// <summary>GitHub's page for a new issue of Passenger's repository, which takes the issue's title and body in its address.</summary>
    public static readonly Uri NewIssue = new("https://github.com/Zaneris/passenger/issues/new");

    /// <summary>The longest address handed to the browser: Windows' shell cuts one past 2,083 characters as it hands it on,
    /// and GitHub answers one past about 8 KB as too long.</summary>
    public static int Longest => OperatingSystem.IsWindows() ? 2_048 : 8_000;

    /// <summary>The address of a report of an error, or of Help's (<paramref name="error"/> null), its words masked by
    /// <paramref name="privacy"/> and its error cut where the whole would make it longer than <paramref name="longest"/>.</summary>
    public static Uri Address(IdeError? error, ReportFacts facts, ReportPrivacy privacy, int longest)
    {
        string title = error is null ? string.Empty : privacy.Masked(Title(error));
        string thrown = error is null ? string.Empty : privacy.Masked(Thrown(error));
        ReportFacts shown = facts.Masked(privacy);
        string whole = Of(thrown.Length);
        if (whole.Length <= longest)
        {
            return new Uri(whole);
        }
        int over = Sorted.FirstNotBefore(thrown.Length, (Made: (Func<int, string>)Of, Longest: longest), static (s, kept) => s.Made(kept).Length <= s.Longest);
        return new Uri(Of(Math.Max(0, over - 1)));

        string Of(int kept) => AddressOf(title, Body(error, shown, thrown, kept));
    }

    /// <summary>An error's title: whether it ended Passenger or Passenger ran on, the exception's type and the method it was
    /// thrown in (<see cref="Thrower"/>).</summary>
    private static string Title(IdeError error) =>
        $"{(error.EndedRun ? "Crash" : "IDE error")}: {error.Kind}{(Thrower(Thrown(error)) is { } place ? $" in {place}" : string.Empty)}";

    /// <summary>The exception whole, as the runtime wrote it, a crash's without the line saying which run ended on it.</summary>
    private static string Thrown(IdeError error) =>
        (error.EndedRun ? CrashText.Thrown(error.Details) : error.Details).ReplaceLineEndings("\n").Trim();

    /// <summary>The method an exception was thrown in, by its type's name ("App.Initialize"): the first frame of Passenger's
    /// own code on its stack, else its first; a lambda's or a local function's by the method it is written in. Null with
    /// no stack.</summary>
    private static string? Thrower(string thrown)
    {
        string[] frames = [.. thrown.Split('\n').Select(line => line.Trim()).Where(line => line.StartsWith("at ", StringComparison.Ordinal)).Select(line => line[3..])];
        if ((frames.FirstOrDefault(frame => frame.StartsWith("Passenger.", StringComparison.Ordinal)) ?? frames.FirstOrDefault()) is not { } frame)
        {
            return null;
        }
        int end = frame.IndexOfAny(['(', '[', ' ']);
        string call = end < 0 ? frame : frame[..end];
        int dot = call.LastIndexOf('.');
        // A constructor's name (.ctor) begins with the dot after its type's.
        if (dot > 0 && call[dot - 1] == '.')
        {
            dot--;
        }
        string method = Written(call[(dot + 1)..]);
        string? type = dot < 0 ? null : call[..dot].Split('.').LastOrDefault(part => part.Length > 0 && part[0] != '<');
        return type is null ? method : $"{type}.{method}";

        // A compiler's name for a local function (<Run>g__Local|0_0) holds its own; a lambda's (<Run>b__0, <<Main>$>b__0_0) the method it is in.
        static string Written(string name)
        {
            int local = name.IndexOf(">g__", StringComparison.Ordinal);
            if (local > 0 && name.IndexOf('|', local) is var bar and > 0)
            {
                return name[(local + 4)..bar];
            }
            string unbracketed = name.TrimStart('<');
            int close = unbracketed.IndexOf('>');
            return name.StartsWith('<') && close > 0 ? unbracketed[..close] : name;
        }
    }

    /// <summary>The body: a note that nothing is sent, the repository's form with what is known filled in and the person's
    /// words asked for in comments GitHub shows no one, the error kept to <paramref name="kept"/> of its characters, and
    /// the facts.</summary>
    private static string Body(IdeError? error, ReportFacts facts, string thrown, int kept)
    {
        StringBuilder body = new();
        body.Append("<!-- Passenger filled this in. Read it, change or take out anything, then submit it: nothing is sent until you do. -->\n\n");
        body.Append("**Now:** ").Append(error is null ? "<!-- What happens, as steps someone else can follow. -->"
            : $"Passenger {(error.EndedRun ? "ended on the error below as it last ran" : "caught the error below and ran on")}. <!-- What were you doing? Steps someone else can follow help most. -->");
        body.Append("\n\n**The aim:** <!-- What you expected Passenger to do instead. -->\n\n");
        body.Append("**Done when:** ").Append(error is null ? "<!-- What shows it fixed. -->" : "The same steps run without this error.").Append("\n\n");
        if (error is not null)
        {
            string fence = Fence(thrown);
            body.Append("**The error:**\n\n").Append(fence).Append('\n').Append(Kept(thrown, kept)).Append('\n').Append(fence).Append("\n\n");
            if (kept < thrown.Length)
            {
                body.Append("The rest is cut here to fit GitHub's address: `").Append(facts.Log).Append("` keeps it whole.\n\n");
            }
        }
        return body.Append("**This Passenger:**\n\n").Append(facts.Said).ToString();
    }

    /// <summary>The first characters of an error, to the end of the last line they hold whole, or all of them within its
    /// first line; never half a surrogate pair.</summary>
    private static string Kept(string thrown, int kept)
    {
        if (kept >= thrown.Length)
        {
            return thrown;
        }
        int end = thrown.LastIndexOf('\n', Math.Max(0, kept - 1), kept);
        if (end > 0)
        {
            return thrown[..end];
        }
        return kept > 0 && char.IsHighSurrogate(thrown[kept - 1]) ? thrown[..(kept - 1)] : thrown[..kept];
    }

    /// <summary>The fence that holds an error as code: longer than any run of backticks in it, so none of its lines ends it.</summary>
    private static string Fence(string thrown)
    {
        int longest = 0;
        int run = 0;
        foreach (char c in thrown)
        {
            run = c == '`' ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }
        return new string('`', Math.Max(3, longest + 1));
    }

    private static string AddressOf(string title, string body) =>
        $"{NewIssue.AbsoluteUri}?{(title.Length > 0 ? $"title={Uri.EscapeDataString(title)}&" : string.Empty)}body={Uri.EscapeDataString(body)}";
}

/// <summary>What this Passenger is and runs on, as a report lists it and About's Copy and Close copies it, and the log that
/// keeps an error whole.</summary>
[VerbatimWords("an issue's facts for Passenger's repository, in English as its maintainers read them")]
public sealed record ReportFacts(string Version, string System, string Processor, string Runtime, string Theme, string Language, string Log)
{
    /// <summary>Each fact by its name, in the order a report lists them.</summary>
    public IReadOnlyList<(string Name, string Value)> Listed =>
        [("Version", Version), ("System", System), ("Processor", Processor), ("Runtime", Runtime), ("Theme", Theme), ("Language", Language)];

    /// <summary>The facts as a report's list says them, a line each ("- Version: 0.5.0 (5039509c5a1b)").</summary>
    public string Said => string.Concat(Listed.Select(fact => $"- {fact.Name}: {fact.Value}\n"));

    /// <summary>This Passenger's facts, the theme and language as the window has them (<see cref="ThemeOf"/>,
    /// <see cref="LanguageOf"/>); read off the window's thread, as Linux's names its distribution in a file.</summary>
    public static ReportFacts Of(string theme, string language) => new(
        Product.Named, SystemNamed(), ProcessorNamed(), Product.Runtime, theme, language, IdeErrors.LogPath);

    /// <summary>The theme in force by its name and where it comes from, never a folder's or an address's own words; the
    /// system's High Contrast in its place; dark or light; the code's colors where a scheme gives them.</summary>
    public static string ThemeOf(SourcedTheme? look, SourcedTheme? scheme, bool dark, bool highContrast)
    {
        string theme = highContrast ? $"{ThemeSource.HighContrast} (as the system asks)" : Named(look ?? SourcedTheme.BuiltIn(ThemeSource.Own));
        return $"{theme}, {(dark ? "dark" : "light")}{(scheme is null ? string.Empty : $"; code colors {Named(scheme)}")}";

        static string Named(SourcedTheme theme) => $"{theme.Name} ({theme.From switch
        {
            null => "from a source Passenger doesn't read",
            { Kind: ThemeSourceKind.BuiltIn } => "carried",
            { Kind: ThemeSourceKind.Added } => "added from a file",
            { Kind: ThemeSourceKind.OpenVsx } => "Open VSX",
            { Kind: ThemeSourceKind.Folder } => "from a folder",
            { Kind: ThemeSourceKind.Web } => "from a web address",
            var source when source == ThemeSource.Repository => ThemeSource.RepositoryName,
            _ => "from a GitHub repository",
        }})";
    }

    /// <summary>The language Passenger's words are in, by its English name and its tag ("French (fr-CA)").</summary>
    public static string LanguageOf(UiLanguage language) => language.Pseudo ?? $"{(language.Reached is null ? "English" : language.Asked.EnglishName)} ({language.Tag})";

    /// <summary>The system as .NET names it, on Linux after the distribution's own name.</summary>
    private static string SystemNamed() => OperatingSystem.IsLinux() && Distribution() is { Length: > 0 } distribution
        ? $"{distribution}, {RuntimeInformation.OSDescription}"
        : RuntimeInformation.OSDescription;

    /// <summary>A Linux distribution's name as its os-release file gives it (PRETTY_NAME); null where none does.</summary>
    private static string? Distribution()
    {
        try
        {
            return ((string[])["/etc/os-release", "/usr/lib/os-release"]).FirstOrDefault(File.Exists) is { } file
                && File.ReadLines(file).FirstOrDefault(line => line.StartsWith(PrettyName, StringComparison.Ordinal)) is { } named
                ? named[PrettyName.Length..].Trim().Trim('"', '\'') : null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private const string PrettyName = "PRETTY_NAME=";

    /// <summary>The system's processor, the one Passenger runs as where it differs (x64 under Rosetta), and how many the
    /// system has.</summary>
    private static string ProcessorNamed()
    {
        Architecture system = RuntimeInformation.OSArchitecture;
        Architecture own = RuntimeInformation.ProcessArchitecture;
        return $"{Named(system)}{(own == system ? string.Empty : $", Passenger running as {Named(own)}")}, {Numbers.Said(Environment.ProcessorCount)} logical processors";

        static string Named(Architecture architecture) => architecture.ToString().ToLowerInvariant();
    }

    /// <summary>The facts with nothing private in them (<see cref="ReportPrivacy.Masked"/>): a theme's name from a person's
    /// folder, the log's path in their home.</summary>
    public ReportFacts Masked(ReportPrivacy privacy) => new(privacy.Masked(Version), privacy.Masked(System), privacy.Masked(Processor),
        privacy.Masked(Runtime), privacy.Masked(Theme), privacy.Masked(Language), privacy.Masked(Log));
}

/// <summary>What a report never says, as its words are put in: a secret, by the one rule (<see cref="Containers.ContainerSecrets"/>);
/// an open folder's path, as <see cref="FolderShown"/>; the home folder, as <c>~</c>; the person's user name and the
/// computer's name (which often holds the person's), each as a word.</summary>
[VerbatimWords("the marks a report for Passenger's repository puts in place of what is private, in English as its maintainers read it")]
public sealed record ReportPrivacy(string Home, string User, string Computer, IReadOnlyList<string> Folders)
{
    public const string FolderShown = "<open folder>";

    public const string UserShown = "<user>";

    public const string ComputerShown = "<computer>";

    /// <summary>This machine's home folder, user and name, and the folders given (the windows' open ones).</summary>
    public static ReportPrivacy OfThisMachine(IReadOnlyList<string> folders) =>
        new(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.UserName, Environment.MachineName, folders);

    /// <summary>Words with what is private in them masked: secrets first, then the open folders' paths (the longest first,
    /// so a folder inside another is masked whole), the home folder's, and the names.</summary>
    public string Masked(string said)
    {
        string masked = Containers.ContainerSecrets.InSaid(said);
        foreach (string folder in LongestFirst(Folders.SelectMany(Spellings)))
        {
            masked = PathMasked(masked, folder, FolderShown);
        }
        foreach (string home in LongestFirst(Spellings(Home)))
        {
            masked = PathMasked(masked, home, "~");
        }
        return NameMasked(NameMasked(masked, Computer, ComputerShown), User, UserShown);

        // A spelling that ends another (/tmp/shop of /private/tmp/shop) would leave what stands before it.
        static IEnumerable<string> LongestFirst(IEnumerable<string> spellings) => spellings.Distinct(StringComparer.Ordinal).OrderByDescending(s => s.Length);
    }

    /// <summary>The ways words may write a folder: as given, by its canonical path and as macOS's own link to it
    /// (<see cref="Linked"/>), its separators either way on Windows; none for a disk's root, which every path starts with.</summary>
    private static IEnumerable<string> Spellings(string folder)
    {
        string given = folder.TrimEnd('/', '\\');
        if (given.Length == 0 || Path.GetPathRoot(folder) is { } root && root.TrimEnd('/', '\\') == given)
        {
            yield break;
        }
        string canonical = PathNames.Canonical(given).TrimEnd('/', '\\');
        foreach (string spelled in (string[])[given, canonical, Linked(canonical)])
        {
            yield return spelled;
            if (OperatingSystem.IsWindows())
            {
                yield return spelled.Replace('\\', '/');
            }
        }
    }

    /// <summary>A folder under /private as macOS's links to it name it (/tmp/shop of /private/tmp/shop, /var's too), which
    /// many programs write; any other as it is.</summary>
    private static string Linked(string canonical) =>
        OperatingSystem.IsMacOS() && canonical.StartsWith(MacPrivate + "/", StringComparison.Ordinal)
            && canonical[MacPrivate.Length..] is var linked && PathNames.Same(PathNames.Canonical(linked), canonical) ? linked : canonical;

    private const string MacPrivate = "/private";

    /// <summary>Each place a path is written, in any letter case, as <paramref name="shown"/>, with what follows it: a path
    /// whose name only begins the same (<c>/home/ann</c> of <c>/home/anna</c>) is another's, left as it is.</summary>
    private static string PathMasked(string said, string path, string shown) => Replaced(said, path, shown, (text, end) =>
        end == text.Length || text[end] is '/' or '\\' || !(WordCharacters.IsWord(text[end]) || WordCharacters.Extends(text[end]) || text[end] is '.' or '-'));

    /// <summary>Each place a name is written as a word, in any letter case, as <paramref name="shown"/>; a name shorter
    /// than two characters is left, as it would mask words that are no one's.</summary>
    private static string NameMasked(string said, string name, string shown) => name.Length < 2 ? said : Replaced(said, name, shown, (text, end) =>
        (end == text.Length || !(WordCharacters.IsWord(text[end]) || WordCharacters.Extends(text[end])))
        && (end - name.Length == 0 || !WordCharacters.IsWord(text[end - name.Length - 1])));

    /// <summary>Each place <paramref name="written"/> stands in the words, in any letter case, where <paramref name="ends"/>
    /// says (given the words and where it ends) it stands whole, as <paramref name="shown"/>.</summary>
    private static string Replaced(string said, string written, string shown, Func<string, int, bool> ends)
    {
        StringBuilder? masked = null;
        int from = 0;
        int at = 0;
        while ((at = said.IndexOf(written, at, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            int end = at + written.Length;
            if (!ends(said, end))
            {
                at++;
                continue;
            }
            (masked ??= new StringBuilder(said.Length)).Append(said, from, at - from).Append(shown);
            from = at = end;
        }
        return masked is null ? said : masked.Append(said, from, said.Length - from).ToString();
    }
}
