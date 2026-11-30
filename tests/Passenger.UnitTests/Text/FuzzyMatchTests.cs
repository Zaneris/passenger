using System.Buffers;
using System.Runtime;
using Passenger.Text;

namespace Passenger.UnitTests.Text;

/// <summary>Go To File's and completion's matching: which names a query matches, in what order, and that asking costs no
/// allocation, as it is asked of every file or item on every key.</summary>
public class FuzzyMatchTests
{
    private static readonly string[] Files =
    [
        "src/Editor/Editor.cs",
        "src/Editor/EditorArea.cs",
        "src/Editor/CodeEditor.cs",
        "tests/Editor/MyEditorTests.cs",
        "src/Reditor.cs",
        "src/EdXitor.cs",
        "src/Other.cs",
        "src/deep/er/still/Editor.cs",
    ];

    [Fact]
    public void A_name_or_label_ranks_exact_then_prefix_then_humps_then_inside_and_letters_out_of_order_match_nothing() => Cases.All(
        ("A files name ranks by exact then prefix then humps then inside then letters close in order", A_files_name_ranks_by_exact_then_prefix_then_humps_then_inside_then_letters_close_in_order),
        ("Initials of a names words match it across case separators and runs of capitals", Initials_of_a_names_words_match_it_across_case_separators_and_runs_of_capitals),
        ("A query whose letters are not in the name in order or are spread through it matches nothing", A_query_whose_letters_are_not_in_the_name_in_order_or_are_spread_through_it_matches_nothing),
        ("A query with a slash matches along the path either slash alike inside first then letters in order", A_query_with_a_slash_matches_along_the_path_either_slash_alike_inside_first_then_letters_in_order),
        ("A completion label ranks by prefix in its case then any case then humps from its start then later then inside", A_completion_label_ranks_by_prefix_in_its_case_then_any_case_then_humps_from_its_start_then_later_then_inside),
        ("A choice list keeps what holds each word in its order then what the text names by its humps", A_choice_list_keeps_what_holds_each_word_in_its_order_then_what_the_text_names_by_its_humps));

    /// <summary>Run Anything's and every choice popup's narrowing: the words typed, each in the label or the words beside it,
    /// keep their list's order; a label the whole text names by its humps ("wapi", WebApi) follows, where words alone found
    /// nothing; nothing typed leaves all.</summary>
    private void A_choice_list_keeps_what_holds_each_word_in_its_order_then_what_the_text_names_by_its_humps()
    {
        (string Label, string Detail)[] choices = [("Shop.WebApi", "Run configuration"), ("Worker", "Run configuration"), ("dotnet watch", "Run again in the Terminal"),
            ("WebApp", "Run configuration")];
        string[] Left(string query) => [.. FuzzyMatch.Narrowed(choices, query, c => c.Label, c => c.Detail).Select(c => c.Label)];
        Assert.Equal(["Shop.WebApi", "WebApp"], Left("web"));
        Assert.Equal(["dotnet watch"], Left("terminal watch"));
        Assert.Equal(["Shop.WebApi"], Left("wapi"));
        Assert.Equal(["Shop.WebApi", "Worker", "dotnet watch", "WebApp"], Left("  "));
        Assert.Empty(Left("zzz"));
    }

    private void A_files_name_ranks_by_exact_then_prefix_then_humps_then_inside_then_letters_close_in_order()
    {
        Assert.Equal(
            ["src/Editor/Editor.cs", "src/deep/er/still/Editor.cs", "src/Editor/EditorArea.cs", "src/Editor/CodeEditor.cs", "tests/Editor/MyEditorTests.cs",
                "src/Reditor.cs", "src/EdXitor.cs"],
            Ranked("editor", Files));
    }

    private void Initials_of_a_names_words_match_it_across_case_separators_and_runs_of_capitals() => Cases.Each<(string query, string path)>(
    [
        ("CE", "src/Editor/CodeEditor.cs"),
        ("coed", "src/Editor/CodeEditor.cs"),
        ("fm", "src/fuzzy_match.py"),
        ("ipa", "src/IPAddress.cs"),
        ("ad", "src/IPAddress.cs"),
        ("kel", "src/Kelvin.cs"),
    ], row =>
    {
        (string query, string path) = row;
        Assert.NotNull(FuzzyMatch.Score(query, path));
    });

    private void A_query_whose_letters_are_not_in_the_name_in_order_or_are_spread_through_it_matches_nothing() => Cases.Each<(string query, string path)>(
    [
        ("xyz", "src/Editor/CodeEditor.cs"),
        ("ce", "src/Comment/Plain.cs"),
        ("ec", "src/Editor/CodeEditor.cs"),
        ("eoz", "src/abcdefghijklmnopqrstuvwxyz.cs"),
        ("src", "src/Editor/CodeEditor.cs"),
    ], row =>
    {
        (string query, string path) = row;
        Assert.Null(FuzzyMatch.Score(query, path));
    });

    private void A_query_with_a_slash_matches_along_the_path_either_slash_alike_inside_first_then_letters_in_order()
    {
        int? inside = FuzzyMatch.Score("editor/code", "src/Editor/CodeEditor.cs");
        Assert.Equal(inside, FuzzyMatch.Score("editor\\code", "src\\Editor\\CodeEditor.cs"));
        int? spread = FuzzyMatch.Score("edit/code", "src/Editor/CodeEditor.cs");
        Assert.NotNull(spread);
        Assert.True(inside > spread, $"A path holding the query ({inside}) ranks below one holding only its letters in order ({spread})");
        Assert.Null(FuzzyMatch.Score("tests/code", "src/Editor/CodeEditor.cs"));
    }

    private void A_completion_label_ranks_by_prefix_in_its_case_then_any_case_then_humps_from_its_start_then_later_then_inside()
    {
        string[] labels = ["Asbestos", "ToStringBuilder", "StringBuilder", "SByte", "sbyte", "Absolute"];
        Assert.Equal(["sbyte", "SByte", "StringBuilder", "ToStringBuilder", "Asbestos"],
            labels.Select(l => (Label: l, Score: FuzzyMatch.Label("sb", l))).Where(m => m.Score is not null).OrderByDescending(m => m.Score).Select(m => m.Label));
        Assert.Equal(0, FuzzyMatch.Label(string.Empty, "Anything"));
        Assert.Null(FuzzyMatch.Label("s", "Absolute"));
    }

    [Fact]
    public void Scoring_allocates_nothing_and_a_long_query_or_path_matches_as_a_short_one() => Cases.All(
        ("The score of a file read with its letters is the score of its path for every query", The_score_of_a_file_read_with_its_letters_is_the_score_of_its_path_for_every_query),
        ("Scoring names paths and labels allocates nothing", Scoring_names_paths_and_labels_allocates_nothing),
        ("Scoring a query and path too long for the stack allocates nothing once the shared pool holds nothing", Scoring_a_query_and_path_too_long_for_the_stack_allocates_nothing_once_the_shared_pool_holds_nothing),
        ("A query and path too long for the stack match along the path as short ones do and a query longer than the path matches nothing", A_query_and_path_too_long_for_the_stack_match_along_the_path_as_short_ones_do_and_a_query_longer_than_the_path_matches_nothing));

    /// <summary>The letters a file is indexed with only ever pass over a file the query cannot match, so the quick score is the
    /// full one for every query and file, a letter matched in another case (the Kelvin sign's k) included.</summary>
    private void The_score_of_a_file_read_with_its_letters_is_the_score_of_its_path_for_every_query()
    {
        string[] paths = [.. Files, "src/Kelvin.cs", "src/IPAddress.cs", "docs\\read_me.md", "src/Straße.cs", "src/a1b2.cs"];
        string[] queries = ["e", "ed", "editor", "CE", "kel", "KEL", "ipa", "read/me", "docs\\", "strasse", "straß", "12", "a1", "x", "/", "e/c"];
        foreach (string path in paths)
        {
            PathLetters letters = PathLetters.Of(path);
            foreach (string query in queries)
            {
                Assert.True(FuzzyMatch.Score(query, path) == FuzzyMatch.Score(query, FuzzyMatch.Wanted(query), path, letters),
                    $"'{query}' scores {FuzzyMatch.Score(query, path)} against {path} but {FuzzyMatch.Score(query, FuzzyMatch.Wanted(query), path, letters)} with its letters");
            }
        }
    }

    /// <summary>Each call is measured apart, so a failure names the calls that allocated, in how many rounds, and how many
    /// methods the runtime compiled on this thread meanwhile: bytes in every round are the scoring's garbage, bytes in one
    /// round alone something done once.</summary>
    private void Scoring_names_paths_and_labels_allocates_nothing()
    {
        string longPath = string.Join('/', Enumerable.Repeat("folder", 60)) + "/CodeEditor.cs";
        string longQuery = string.Join('\\', Enumerable.Repeat("fold", 70));
        PathLetters letters = PathLetters.Of(longPath);
        ulong wanted = FuzzyMatch.Wanted("ced");
        string[] said =
        [
            .. Files.SelectMany(path => new[] { $"Score(\"ced\", \"{path}\")", $"Score(\"editor/code\", \"{path}\")" }),
            $"Score of a query of {longQuery.Length} characters with slashes against a path of {longPath.Length}",
            "Score(\"ced\") of that path read with its letters",
            "Label(\"sb\", \"StringBuilder\")",
            "Label(\"gTOD\", \"GetTypeOrDefault\")",
        ];
        Allocations seen = new(said);
        int matched = 0;
        void Ask(int round)
        {
            int call = 0;
            foreach (string path in Files)
            {
                long at = seen.Begin();
                matched += FuzzyMatch.Score("ced", path) is null ? 0 : 1;
                seen.End(call++, round, at);
                at = seen.Begin();
                matched += FuzzyMatch.Score("editor/code", path) is null ? 0 : 1;
                seen.End(call++, round, at);
            }
            long since = seen.Begin();
            matched += FuzzyMatch.Score(longQuery, longPath) is null ? 0 : 1;
            seen.End(call++, round, since);
            since = seen.Begin();
            matched += FuzzyMatch.Score("ced", wanted, longPath, letters) is null ? 0 : 1;
            seen.End(call++, round, since);
            since = seen.Begin();
            matched += FuzzyMatch.Label("sb", "StringBuilder") is null ? 0 : 1;
            seen.End(call++, round, since);
            since = seen.Begin();
            matched += FuzzyMatch.Label("gTOD", "GetTypeOrDefault") is null ? 0 : 1;
            seen.End(call, round, since);
        }
        Ask(round: -1);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int round = 0; round < Allocations.Rounds; round++)
        {
            Ask(round);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(allocated == 0, $"A thousand rounds of scoring allocated {allocated:N0} bytes: Go To File would make garbage on every key for every file. {seen.Said(allocated)}");
        Assert.True(matched > 0);
    }

    /// <summary>A collection under memory pressure can leave the shared pool holding nothing, so the next to rent an array makes one.</summary>
    private void Scoring_a_query_and_path_too_long_for_the_stack_allocates_nothing_once_the_shared_pool_holds_nothing()
    {
        string longPath = string.Join('\\', Enumerable.Repeat("folder", 60)) + "\\CodeEditor.cs";
        string longQuery = string.Join('/', Enumerable.Repeat("folder", 40));
        Assert.Equal(600 - longPath.Length, FuzzyMatch.Score(longQuery, longPath));
        bool made = false;
        while (!made)
        {
            long renting = GC.GetAllocatedBytesForCurrentThread();
            ArrayPool<char>.Shared.Rent(longPath.Length);
            made = GC.GetAllocatedBytesForCurrentThread() != renting;
        }
        long before = GC.GetAllocatedBytesForCurrentThread();
        int? score = FuzzyMatch.Score(longQuery, longPath);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(allocated == 0, $"Scoring allocated {allocated:N0} bytes with the pool empty: Go To File would make garbage on a key whenever the machine is short of memory");
        Assert.Equal(600 - longPath.Length, score);
    }

    private void A_query_and_path_too_long_for_the_stack_match_along_the_path_as_short_ones_do_and_a_query_longer_than_the_path_matches_nothing()
    {
        string path = string.Join('\\', Enumerable.Repeat("folder", 60)) + "\\CodeEditor.cs";
        string query = string.Join('/', Enumerable.Repeat("FOLDER", 59)) + "/code";
        Assert.Equal(600 - path.Length, FuzzyMatch.Score(query, path));
        Assert.Equal(600 - path.Length, FuzzyMatch.Score(query[..300], path));
        int passedOver = "folder\\od".Length;
        Assert.Equal(300 - passedOver - path.Length / 4, FuzzyMatch.Score(query.Replace("/code", "/ce", StringComparison.Ordinal), path));
        Assert.Null(FuzzyMatch.Score(query + "/nothing", path));
        Assert.Null(FuzzyMatch.Score(path + "/", path));
        Assert.Null(FuzzyMatch.Score("a/b/", "a/b"));
    }

    private static IEnumerable<string> Ranked(string query, IEnumerable<string> paths) =>
        paths.Select(p => (Path: p, Score: FuzzyMatch.Score(query, p))).Where(m => m.Score is not null).OrderByDescending(m => m.Score).Select(m => m.Path);

    /// <summary>What each call allocated on this thread across the measured rounds, kept in arrays made before them so that
    /// keeping it allocates nothing: with the methods the runtime compiled on this thread in those calls, and, of the first
    /// round each allocated in, the thread before and after, the query room before and after, and the collections within.</summary>
    private sealed class Allocations
    {
        public const int Rounds = 1_000;

        private readonly string[] said;
        private readonly long[] bytes;
        private readonly int[] rounds;
        private readonly int[] firstRound;
        private readonly long[] compiled;
        private readonly Moment[] before;
        private readonly Moment[] after;
        private Moment at;

        public Allocations(string[] said)
        {
            this.said = said;
            bytes = new long[said.Length];
            rounds = new int[said.Length];
            firstRound = new int[said.Length];
            compiled = new long[said.Length];
            before = new Moment[said.Length];
            after = new Moment[said.Length];
        }

        /// <summary>Reads what a call may change, the room last, then this thread's count of bytes, which it returns.</summary>
        public long Begin()
        {
            at = Moment.Now();
            return GC.GetAllocatedBytesForCurrentThread();
        }

        /// <summary>Notes what the call begun at <paramref name="since"/> allocated in a measured round; round -1 only warms what
        /// the rounds run.</summary>
        public void End(int call, int round, long since)
        {
            long allocated = GC.GetAllocatedBytesForCurrentThread() - since;
            Moment now = Moment.Now();
            if (round < 0 || allocated == 0)
            {
                return;
            }
            if (rounds[call] == 0)
            {
                firstRound[call] = round;
                before[call] = at;
                after[call] = now;
            }
            rounds[call]++;
            bytes[call] += allocated;
            compiled[call] += now.Compiled - at.Compiled;
        }

        /// <summary>Each call that allocated, and what the rounds allocated outside the calls.</summary>
        public string Said(long allocated)
        {
            List<string> calls = [];
            for (int call = 0; call < said.Length; call++)
            {
                if (rounds[call] > 0)
                {
                    calls.Add($"{said[call]} allocated {bytes[call]:N0} bytes in {rounds[call]:N0} of the {Rounds:N0} rounds, "
                        + $"first in round {firstRound[call] + 1:N0}, as the runtime compiled {compiled[call]:N0} methods on this thread; "
                        + Moment.Said(before[call], after[call]));
                }
            }
            long between = allocated - bytes.Sum();
            if (between != 0)
            {
                calls.Add($"{between:N0} bytes were allocated between the calls");
            }
            return string.Join("; ", calls) + ".";
        }
    }

    /// <summary>What a call may change, read before it or after it.</summary>
    private struct Moment
    {
        public int Thread;
        public char[]? Room;
        public int Young;
        public int Middle;
        public int Old;
        public long Compiled;
        public TimeSpan Paused;

        public static Moment Now() => new()
        {
            Thread = Environment.CurrentManagedThreadId,
            Young = GC.CollectionCount(0),
            Middle = GC.CollectionCount(1),
            Old = GC.CollectionCount(2),
            Compiled = JitInfo.GetCompiledMethodCount(currentThread: true),
            Paused = GC.GetTotalPauseDuration(),
            Room = FuzzyMatch.QueryRoom,
        };

        public static string Said(Moment before, Moment after)
        {
            string room = ReferenceEquals(before.Room, after.Room) ? $"kept its query room of {before.Room?.Length ?? 0:N0} characters"
                : before.Room is null ? $"found no query room and left one of {after.Room?.Length ?? 0:N0} characters"
                : $"made its query room again, {before.Room.Length:N0} characters before and {after.Room?.Length ?? 0:N0} after";
            return $"in that round it began on managed thread {before.Thread} and ended on {after.Thread}, {room}, and saw "
                + $"{after.Young - before.Young}, {after.Middle - before.Middle} and {after.Old - before.Old} collections of "
                + $"generations 0, 1 and 2 begin within it, and was paused {(after.Paused - before.Paused).TotalMilliseconds:N1} ms by collections";
        }
    }
}
