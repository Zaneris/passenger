using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.UnitTests.Vcs;

/// <summary>What Git reads of git's answers and gives it, apart from any git: the working tree's top as rev-parse names
/// it, a space it ends with kept, a path as git takes it, a backslash a letter of its name off Windows, why git did not
/// start, why its output could not be read, a tag's name, a tag and a tag's push as git takes and writes them,
/// worktrees as git lists them, remotes as git's config writes them, and a stretch's authors from a blame carried
/// through the edits since, read as one copied line by line reads, a change costing the lines it reached, and a blame
/// as git's porcelain writes it.</summary>
public class GitTests
{
    [Fact]
    public void Gits_answers_and_failures_are_read_as_git_means_them_and_a_path_given_as_git_takes_it() => Cases.All(
        ("the working trees top and gits folder keep the spaces their names begin or end with", The_working_trees_top_and_gits_folder_keep_the_spaces_their_names_begin_or_end_with),
        ("an answer of other than two lines names no working tree", An_answer_of_other_than_two_lines_names_no_working_tree),
        ("a path reaches git with slashes and a backslash is a letter of its name off windows", A_path_reaches_git_with_slashes_and_a_backslash_is_a_letter_of_its_name_off_windows),
        ("git is said not installed only where the system found no file to run", Git_is_said_not_installed_only_where_the_system_found_no_file_to_run),
        ("a read of gits output that failed is a failure in the systems words never git missing nor unstarted", A_read_of_gits_output_that_failed_is_a_failure_in_the_systems_words_never_git_missing_nor_unstarted),
        ("a tags name is refused where git refuses it and a tag and a push its remote refused are read as git writes them", A_tags_name_is_refused_where_git_refuses_it_and_a_tag_and_a_push_its_remote_refused_are_read_as_git_writes_them),
        ("worktrees are read as git lists them and a new ones folder goes beside the main one named for its branch", Worktrees_are_read_as_git_lists_them_and_a_new_ones_folder_goes_beside_the_main_one_named_for_its_branch),
        ("a linked worktree is dated by its gitdir file and one whose file is damaged or missing alone has no date", A_linked_worktree_is_dated_by_its_gitdir_file_and_one_whose_file_is_damaged_or_missing_alone_has_no_date),
        ("a bare repositorys own folder is read as bare and its worktrees as checkouts", A_bare_repositorys_own_folder_is_read_as_bare_and_its_worktrees_as_checkouts),
        ("remotes are read with their urls as gits config writes them and a name or url git takes no remote by is refused", Remotes_are_read_with_their_urls_as_gits_config_writes_them_and_a_name_or_url_git_takes_no_remote_by_is_refused),
        ("a stretchs authors are its committers from a blame carried through edits that marks the lines they touched not committed", A_stretchs_authors_are_its_committers_from_a_blame_carried_through_edits_that_marks_the_lines_they_touched_not_committed),
        ("a blame carried through random changes reads as one copied line by line and a change costs the lines it reached", A_blame_carried_through_random_changes_reads_as_one_copied_line_by_line_and_a_change_costs_the_lines_it_reached),
        ("a blame is read from gits bytes a line of the file each its commits fields once at a reference a line", A_blame_is_read_from_gits_bytes_a_line_of_the_file_each_its_commits_fields_once_at_a_reference_a_line));

    /// <summary>Git's <c>blame --porcelain</c> of 20,000 lines by three commits and some not committed yet reads as a line of
    /// the file each: a commit's author, time and summary from the first time git names it, a line's own text passed over
    /// whatever it holds, and the whole at a reference a line, where each line of git's output made strings (over 300 bytes a
    /// line of the file).</summary>
    private void A_blame_is_read_from_gits_bytes_a_line_of_the_file_each_its_commits_fields_once_at_a_reference_a_line()
    {
        const int Lines = 20_000;
        (string Hash, string Author, long Time, string Summary)[] commits =
        [
            (new string('a', 40), "Ada Lovelace", 1_700_000_000, "The first: with a colon"),
            (new string('b', 40), "Grace Höpper", 1_710_000_000, "summary of the second"),
            (new string('0', 40), "Not Committed Yet", 1_720_000_000, "Version of file.cs from file.cs"),
            (new string('c', 64), "Barbara", 1_730_000_000, string.Empty),
        ];
        System.Text.StringBuilder porcelain = new();
        HashSet<int> named = [];
        for (int line = 0; line < Lines; line++)
        {
            int by = (line / 7) % commits.Length;
            porcelain.Append(System.Globalization.CultureInfo.InvariantCulture, $"{commits[by].Hash} {line + 1} {line + 1}{(line % 7 == 0 ? " 7" : string.Empty)}\n");
            if (named.Add(by))
            {
                porcelain.Append(System.Globalization.CultureInfo.InvariantCulture, $"author {commits[by].Author}\nauthor-mail <someone@example.com>\nauthor-time {commits[by].Time}\nauthor-tz +0100\n"
                    + $"committer {commits[by].Author}\ncommitter-time 1\nsummary {commits[by].Summary}\nfilename file.cs\n");
            }
            porcelain.Append(System.Globalization.CultureInfo.InvariantCulture, $"\t{(line % 5 == 0 ? "author Nobody" : $"    int value{line} = {line};")}\n");
        }
        byte[] bytes = System.Text.Encoding.UTF8.GetBytes(porcelain.ToString());
        _ = Git.BlameLines(bytes.AsSpan(0, 4096));
        long before = GC.GetAllocatedBytesForCurrentThread();
        IReadOnlyList<BlameLine> read = Git.BlameLines(bytes);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(Lines, read.Count);
        for (int line = 0; line < Lines; line += 97)
        {
            (string hash, string author, long time, string summary) = commits[(line / 7) % commits.Length];
            Assert.Equal(new BlameLine(hash, author, DateTimeOffset.FromUnixTimeSeconds(time), summary), read[line]);
            Assert.Equal(hash[0] != '0', read[line].IsCommitted);
        }
        Assert.True(allocated < 16 * Lines, $"A blame of {Lines:N0} lines allocated {allocated / 1024} KB to read, {allocated / Lines} bytes a line: each line of git's answer was made a string");
    }

    /// <summary>A blame carried through edits keeps each untouched line's commit where the line went, a line an edit touched
    /// or made not committed yet, taken in only as it is read; a stretch's authors are its committers, the one of most lines
    /// first with how many others, its newest commit the latest, and a stretch of no commit says so.</summary>
    private void A_stretchs_authors_are_its_committers_from_a_blame_carried_through_edits_that_marks_the_lines_they_touched_not_committed()
    {
        BlameLine ada = new(new string('a', 40), "Ada", DateTimeOffset.FromUnixTimeSeconds(100), "First");
        BlameLine grace = new(new string('b', 40), "Grace", DateTimeOffset.FromUnixTimeSeconds(200), "Second");
        Passenger.Text.TextDocument document = new("one\ntwo\nthree\nfour\n");
        Passenger.App.Vcs.CarriedBlame carried = new([ada, grace, ada, ada], document.Snapshot);
        document.Changed += (_, change) => carried.Follow(change);
        Passenger.Text.TextSnapshot before = document.Snapshot;
        // A line put in above the second, and the fourth typed into.
        document.Edit([new Passenger.Text.TextEdit(before.GetLineStart(1), 0, "new\n"), new Passenger.Text.TextEdit(before.GetLineStart(3) + 2, 0, "x")],
            Passenger.Text.SelectionSet.Single(0), Passenger.Text.SelectionSet.Single(0));
        IReadOnlyList<BlameLine> now = carried.Now(document.Snapshot) ?? throw new InvalidOperationException("The blame carried no further than the text blamed");
        string read = string.Join(", ", now.Select(l => l.IsCommitted ? l.Author : "-"));
        Assert.True(read == "Ada, -, Grace, Ada, -", $"The blame carried through the edits reads \"{read}\", not \"Ada, -, Grace, Ada, -\"");

        StretchAuthors? whole = BlameAuthors.Of(now, 0, 4);
        Assert.True(whole is { IsCommitted: true } && whole.Label.English == "Ada +1" && whole.Latest == grace,
            $"Lines 1 to 5's authors are {whole?.Label} with {whole?.Latest.Summary} newest, not Ada +1 with Second");
        Assert.True(BlameAuthors.Of(now, 1, 1) is { IsCommitted: false } none && none.Label == BlameAuthors.NotCommitted, "A stretch of no commit names an author");
        Assert.Null(BlameAuthors.Of(now, 7, 9));
    }

    /// <summary>Random changes (typing, line breaks, lines put in at a line's start or after its end, deletions within a line
    /// and across lines, edits at several carets) to a blamed file, taken in a few at a time: after each read, the blame
    /// carried reads, by index and in order, as a plain list copied line by line through each change does, its annotations
    /// name each commit's blocks and list the commits' labels, the same list while the commits are the last read's (a key
    /// in the one line not committed yet too; #2658, #2880); a change among 20,000 lines allocates as one among 2,000.</summary>
    private void A_blame_carried_through_random_changes_reads_as_one_copied_line_by_line_and_a_change_costs_the_lines_it_reached()
    {
        Random random = new(2654);
        BlameLine[] commits = [.. Enumerable.Range(0, 5).Select(i => new BlameLine(new string((char)('a' + i), 40), $"Author {i}", DateTimeOffset.FromUnixTimeSeconds(100 * (i + 1)), $"Commit {i}"))];
        // A key in the one line not committed yet takes it out and puts it in again, the lines holding the same commits.
        Passenger.Text.TextDocument one = new("one\ntwo\n");
        Passenger.App.Vcs.CarriedBlame oneCarried = new([commits[0], commits[1]], one.Snapshot);
        one.Changed += (_, change) => oneCarried.Follow(change);
        one.Edit([new Passenger.Text.TextEdit(1, 0, "x")], Passenger.Text.SelectionSet.Single(1), Passenger.Text.SelectionSet.Single(2));
        IReadOnlyList<string>? listed = oneCarried.Labels(one.Snapshot, Label)?.Distinct;
        one.Edit([new Passenger.Text.TextEdit(2, 0, "y")], Passenger.Text.SelectionSet.Single(2), Passenger.Text.SelectionSet.Single(3));
        Assert.True(listed is not null && ReferenceEquals(oneCarried.Labels(one.Snapshot, Label)?.Distinct, listed),
            "A key in the one line not committed yet had its blame's labels listed anew, which the column measures again");
        Passenger.Text.TextDocument document = new(string.Concat(Enumerable.Range(0, 400).Select(i => $"line {i}\n")));
        List<BlameLine> model = [.. Enumerable.Range(0, 400).Select(i => commits[i / 7 % commits.Length])];
        Passenger.App.Vcs.CarriedBlame carried = new([.. model], document.Snapshot);
        document.Changed += (_, change) =>
        {
            carried.Follow(change);
            model = Copied(model, change);
        };
        string[] typed = ["x", "\n", "int y;\n", "\nint z;", "", "a\nb\nc\n"];
        HashSet<string> heldBefore = [];
        IReadOnlyList<string>? listedBefore = null;
        int kept = 0;
        for (int step = 0; step < 400; step++)
        {
            Passenger.Text.TextSnapshot text = document.Snapshot;
            List<Passenger.Text.TextEdit> edits = [];
            int from = 0;
            for (int caret = random.Next(1, 4); caret > 0 && from <= text.Length; caret--)
            {
                // Now and then a line's own start or end, where lines put in leave it as it was.
                int line = text.GetLineFromOffset(random.Next(from, text.Length + 1));
                int at = random.Next(3) switch
                {
                    0 => Math.Max(from, text.GetLineStart(line)),
                    1 => Math.Max(from, text.GetLine(line).End),
                    _ => random.Next(from, text.Length + 1),
                };
                int length = random.Next(4) switch
                {
                    0 or 1 => 0,
                    2 => Math.Min(text.Length - at, random.Next(1, 6)),
                    _ => Math.Min(text.Length - at, random.Next(10, 120)),
                };
                edits.Add(new Passenger.Text.TextEdit(at, length, typed[random.Next(typed.Length)]));
                from = at + length + 1;
            }
            document.Edit(edits, Passenger.Text.SelectionSet.Single(0), Passenger.Text.SelectionSet.Single(0));
            if (random.Next(3) != 0)
            {
                continue;
            }
            IReadOnlyList<BlameLine> now = carried.Now(document.Snapshot) ?? throw new InvalidOperationException($"Step {step} (seed 2654): the blame carried no further than the text blamed");
            Assert.True(now.Count == model.Count, $"Step {step} (seed 2654): the blame carried holds {now.Count} lines, where one copied line by line holds {model.Count}");
            int i = 0;
            foreach (BlameLine read in now)
            {
                Assert.True(read == model[i] && now[i] == model[i],
                    $"Step {step} (seed 2654): line {i + 1} of the blame carried reads {read.Author} in order and {now[i].Author} by index, where one copied line by line reads {model[i].Author}");
                i++;
            }
            Passenger.App.Vcs.BlameLabels labels = carried.Labels(document.Snapshot, Label) ?? throw new InvalidOperationException($"Step {step} (seed 2654): no annotations of the text as it stands");
            HashSet<string> expectedDistinct = new(model.Select(Label), StringComparer.Ordinal);
            Assert.Equal(expectedDistinct, labels.Distinct.ToHashSet(StringComparer.Ordinal));
            HashSet<string> held = new(model.Select(l => l.Hash), StringComparer.Ordinal);
            if (held.SetEquals(heldBefore))
            {
                Assert.True(ReferenceEquals(labels.Distinct, listedBefore),
                    $"Step {step} (seed 2654): the lines hold the commits they held at the last read, yet their labels were listed anew, which the column measures again");
                kept++;
            }
            (heldBefore, listedBefore) = (held, labels.Distinct);
            for (i = 0; i < model.Count; i++)
            {
                string? label = i > 0 && model[i - 1].Hash == model[i].Hash ? null : Label(model[i]);
                Assert.True(labels[i] == label, $"Step {step} (seed 2654): line {i + 1}'s annotation is '{labels[i]}', where its commit's block names it '{label}'");
            }
        }
        Assert.True(kept > 50, $"Only {kept} reads (seed 2654) found the lines holding the commits of the read before");
        long few = Carried(2_000);
        long many = Carried(20_000);
        Assert.True(many < few + 1024, $"A change among 20,000 blamed lines allocated {many:N0} bytes carrying the blame, against {few:N0} among 2,000: the lines it did not reach were copied");

        // A commit's label as long as its letter's place in the alphabet three times, a line not committed yet's longer still.
        static string Label(BlameLine line) => new('x', line.IsCommitted ? (line.Hash[0] - 'a' + 1) * 3 : 20);

        // The least a key typed in the middle of a blamed file allocates as its blame is next read, of three, after
        // changes at fifty places have cut it into stretches.
        static long Carried(int lines)
        {
            Passenger.Text.TextDocument document = new(string.Concat(Enumerable.Repeat("line\n", lines)));
            Passenger.App.Vcs.CarriedBlame carried = new([.. Enumerable.Range(0, lines).Select(i => new BlameLine(new string('a', 40), "Ada", default, "First"))], document.Snapshot);
            document.Changed += (_, change) => carried.Follow(change);
            for (int place = 0; place < 50; place++)
            {
                int at = document.Snapshot.GetLineStart(place * (lines / 50));
                document.Edit([new Passenger.Text.TextEdit(at, 0, "x")], Passenger.Text.SelectionSet.Single(at), Passenger.Text.SelectionSet.Single(at + 1));
            }
            Assert.NotNull(carried.Now(document.Snapshot));
            long least = long.MaxValue;
            for (int key = 0; key < 3; key++)
            {
                int middle = document.Snapshot.GetLineStart((lines / 2) + 3) + 2;
                document.Edit([new Passenger.Text.TextEdit(middle, 0, "x")], Passenger.Text.SelectionSet.Single(middle), Passenger.Text.SelectionSet.Single(middle + 1));
                long before = GC.GetAllocatedBytesForCurrentThread();
                Assert.NotNull(carried.Now(document.Snapshot));
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            }
            return least;
        }

        // A blame copied line by line through a change: the lines each run of edits touched not committed yet, as they
        // stand after it, the rest as they were, a line that lines were put in above or below (a paste at its start, Enter
        // at its end) among them.
        static List<BlameLine> Copied(List<BlameLine> lines, Passenger.Text.DocumentChangedEventArgs change)
        {
            BlameLine uncommitted = new(new string('0', 40), "Not Committed Yet", default, string.Empty);
            Passenger.Text.TextSnapshot before = change.Before;
            IReadOnlyList<Passenger.Text.TextEdit> edits = change.Edits;
            List<BlameLine> made = [];
            int copied = 0;
            int i = 0;
            while (i < edits.Count)
            {
                int first = before.GetLineFromOffset(edits[i].Start);
                int last = before.GetLineFromOffset(edits[i].End);
                int added = edits[i].Text.Count(c => c == '\n') - (last - first);
                int j = i + 1;
                while (j < edits.Count && before.GetLineFromOffset(edits[j].Start) <= last)
                {
                    int end = before.GetLineFromOffset(edits[j].End);
                    added += edits[j].Text.Count(c => c == '\n') - (end - before.GetLineFromOffset(edits[j].Start));
                    last = Math.Max(last, end);
                    j++;
                }
                Passenger.Text.LineSpan at = before.GetLine(first);
                bool lone = j == i + 1 && edits[i].Length == 0 && added > 0;
                int kept = lone && edits[i].Start == at.Start && edits[i].Text.EndsWith('\n') ? 0
                    : lone && edits[i].Start == at.End && edits[i].Text.StartsWith('\n') ? 1
                    : -1;
                for (int line = copied; line < (kept == 1 ? first + 1 : first) && line < lines.Count; line++)
                {
                    made.Add(lines[line]);
                }
                for (int line = first; line <= last + added - (kept >= 0 ? 1 : 0); line++)
                {
                    made.Add(uncommitted);
                }
                copied = kept == 0 ? first : last + 1;
                i = j;
            }
            for (int line = copied; line < lines.Count; line++)
            {
                made.Add(lines[line]);
            }
            return made;
        }
    }

    private void The_working_trees_top_and_gits_folder_keep_the_spaces_their_names_begin_or_end_with()
    {
        Assert.Equal(("/work/repo ", "/work/repo /.git"), Git.Places("/work/repo \n/work/repo /.git\n"));
        Assert.Equal(("/work/ repo", "/work/ repo/.git"), Git.Places("/work/ repo\n/work/ repo/.git\n"));
    }

    private void A_path_reaches_git_with_slashes_and_a_backslash_is_a_letter_of_its_name_off_windows()
    {
        string root = Path.Combine(Path.GetTempPath(), "repo");
        Assert.Equal("src/Shop.cs", Git.RelativeIn(root, Path.Combine(root, "src", "Shop.cs")));
        Assert.Equal(OperatingSystem.IsWindows() ? "a/b.txt" : "a\\b.txt", Git.RelativeIn(root, Path.Combine(root, "a\\b.txt")));
    }

    private void Git_is_said_not_installed_only_where_the_system_found_no_file_to_run()
    {
        GitResult missing = Git.StartFailure(new System.ComponentModel.Win32Exception(2, "No such file or directory"));
        Assert.Equal((127, "git is not installed: No such file or directory"), (missing.Code, missing.Message));
        GitResult tooLong = Git.StartFailure(new System.ComponentModel.Win32Exception(7, "Argument list too long"));
        Assert.Equal((126, "git could not be started: Argument list too long"), (tooLong.Code, tooLong.Message));
        GitResult unrunnable = Git.StartFailure(new System.ComponentModel.Win32Exception(13, "Permission denied"));
        Assert.Equal("git could not be started: Permission denied", unrunnable.Message);
    }

    private void A_read_of_gits_output_that_failed_is_a_failure_in_the_systems_words_never_git_missing_nor_unstarted()
    {
        GitResult unread = Git.ReadFailure(new IOException("Broken pipe"));
        Assert.False(unread.Succeeded, "A call whose output could not be read was taken for git's success");
        Assert.Equal("git's output could not be read: Broken pipe", unread.Message);
        Assert.DoesNotContain(unread.Code, (int[])[126, 127, 128]);
    }

    private void An_answer_of_other_than_two_lines_names_no_working_tree()
    {
        Assert.Null(Git.Places(string.Empty));
        Assert.Null(Git.Places("/work/repo\n"));
        Assert.Null(Git.Places("/work/repo\n\n"));
        Assert.Null(Git.Places("/work/repo\n/work/repo/.git\n/elsewhere\n"));
    }

    /// <summary>Names as git check-ref-format and git tag take them (each refusal's checked against git 2.54's), a tag
    /// read from for-each-ref, and a push --porcelain's refusal for the remote's own tag told from its other answers.</summary>
    private void A_tags_name_is_refused_where_git_refuses_it_and_a_tag_and_a_push_its_remote_refused_are_read_as_git_writes_them()
    {
        foreach (string taken in (string[])["v1.0", "release/1.0", "a@b", "@", "ü-1"])
        {
            Assert.True(RefNames.WhyNot(taken, "tag") is null, $"{taken}, a name git tags by, was refused: {RefNames.WhyNot(taken, "tag")}");
        }
        foreach (string refused in (string[])["", "-x", "a b", "a~1", "a^", "a:b", "a?", "a*", "a[", "a\\b", "a..b", "a@{b", "/a", "a/", "a//b", "a.", ".a", "a/.b", "a.lock", "a/b.lock/c", "a\tb"])
        {
            Assert.True(RefNames.WhyNot(refused, "tag") is not null, $"{refused}, a name git refuses to tag by, was taken");
        }
        string listed = "refs/tags/v1\u001fcommit\u001fabc\u001f\u001f\u001f\u001f\u001e\nrefs/tags/v2\u001ftag\u001ftagobj\u001fdef\u001fAda\u001f-----BEGIN SSH SIGNATURE-----\nU1N\n-----END SSH SIGNATURE-----\n\u001fRelease two\n\nNotes\n-----BEGIN SSH SIGNATURE-----\nU1N\n-----END SSH SIGNATURE-----\n\u001e\n";
        Assert.Equal(new TagInfo("v1", "abc"), TagNames.Read(listed, "refs/tags/v1"));
        Assert.Equal(new TagInfo("v2", "def", "Release two\n\nNotes", "Ada", Signed: true), TagNames.Read(listed, "refs/tags/v2"));
        Assert.Null(TagNames.Read(listed, "refs/tags/v"));
        GitResult ownTag = new(1, "To ../remote.git\n!\trefs/tags/v1:refs/tags/v1\t[rejected] (already exists)\nDone\n", "error: failed to push some refs");
        GitResult other = new(1, "To ../remote.git\n!\trefs/heads/main:refs/heads/main\t[rejected] (fetch first)\nDone\n", "error: failed to push some refs");
        Assert.True(TagNames.RemoteHasAnother(ownTag), "A push the remote refused for having its own tag of the name was not told so");
        Assert.False(TagNames.RemoteHasAnother(other), "A branch's push refused for another reason was told as the remote having its own tag");
    }

    /// <summary>What git keeps of three linked worktrees, in a folder made for it: the first's gitdir file holds a NUL, which
    /// no path has, the second has none, and the third's names its folder's .git; the third alone is dated, by its file's
    /// time, and a common folder with no worktrees dates none.</summary>
    private void A_linked_worktree_is_dated_by_its_gitdir_file_and_one_whose_file_is_damaged_or_missing_alone_has_no_date()
    {
        string common = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-unit-").FullName);
        try
        {
            Assert.Empty(Worktrees.Made(common));
            string kept = Path.Combine(common, "worktrees");
            string tree = Path.Combine(common, "trees", "feature");
            Directory.CreateDirectory(Path.Combine(kept, "a-damaged"));
            Directory.CreateDirectory(Path.Combine(kept, "b-bare"));
            Directory.CreateDirectory(Path.Combine(kept, "c-feature"));
            File.WriteAllText(Path.Combine(kept, "a-damaged", "gitdir"), "/src/shop\0-damaged/.git\n");
            File.WriteAllText(Path.Combine(kept, "c-feature", "gitdir"), Path.Combine(tree, ".git") + "\n");
            DateTime made = new(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(Path.Combine(kept, "c-feature", "gitdir"), made);
            IReadOnlyDictionary<string, DateTimeOffset> dated = Worktrees.Made(common);
            KeyValuePair<string, DateTimeOffset> one = Assert.Single(dated);
            Assert.True(PathNames.Same(tree, one.Key), $"The worktree dated is {one.Key}, not {tree}");
            Assert.Equal(new DateTimeOffset(made), one.Value);
        }
        finally
        {
            Directory.Delete(common, recursive: true);
        }
    }

    /// <summary>`git worktree list --porcelain` as git 2.54 writes it: the main worktree first, a detached and locked one,
    /// one on a branch, and one whose folder is gone; and the folder New Worktree… offers, beside the main one.</summary>
    private void Worktrees_are_read_as_git_lists_them_and_a_new_ones_folder_goes_beside_the_main_one_named_for_its_branch()
    {
        // Git writes forward slashes on every system, and a person reads the system's own.
        string src = OperatingSystem.IsWindows() ? @"C:\src\" : "/src/";
        string listed = ("worktree /src/shop\nHEAD 0285f32\nbranch refs/heads/main\n\nworktree /src/shop-old\nHEAD caa5eae\ndetached\nlocked on a USB stick\n\n"
            + "worktree /src/shop-feature\nHEAD 0285f32\nbranch refs/heads/feature\n\nworktree /src/shop-gone\nHEAD 0285f32\nbranch refs/heads/gone\nprunable gitdir file points to non-existent location\n\n")
            .Replace("/src/", OperatingSystem.IsWindows() ? "C:/src/" : "/src/", StringComparison.Ordinal);
        Assert.Equal(
            [
                new WorktreeInfo(src + "shop", "0285f32", "refs/heads/main", true),
                new WorktreeInfo(src + "shop-old", "caa5eae", null, false, "on a USB stick"),
                new WorktreeInfo(src + "shop-feature", "0285f32", "refs/heads/feature", false),
                new WorktreeInfo(src + "shop-gone", "0285f32", "refs/heads/gone", false, Gone: "gitdir file points to non-existent location"),
            ], Worktrees.Read(listed));
        Assert.Equal("feature", Worktrees.Read(listed)[2].BranchName);
        string main = Path.Combine(Path.GetTempPath(), "shop");
        Assert.Equal(Path.Combine(Path.GetTempPath(), "shop-feature-login"), Worktrees.Beside(main, "feature/login"));
        Assert.Equal("A branch cannot be named HEAD", RefNames.WhyNot("HEAD", "branch")?.English);
        Assert.Null(RefNames.WhyNot("HEAD", "tag"));
    }

    /// <summary>`git worktree list --porcelain` run in a worktree of a bare repository, as git 2.54 writes it: the
    /// repository's own folder first, marked bare with no HEAD, then its worktrees, none of them bare.</summary>
    private void A_bare_repositorys_own_folder_is_read_as_bare_and_its_worktrees_as_checkouts()
    {
        IReadOnlyList<WorktreeInfo> read = Worktrees.Read("worktree /src/shop.git\nbare\n\nworktree /src/shop-main\nHEAD 0285f32\nbranch refs/heads/main\n\n");
        Assert.True(read is [{ Folder: "/src/shop.git", IsMain: true, Bare: true, Head: null }, { Folder: "/src/shop-main", IsMain: false, Bare: false }],
            $"A bare repository's folder was to read as bare and its worktree as a checkout, or Open Worktree… and the launch would offer a folder with nothing checked out: {string.Join(", ", read)}");
    }

    /// <summary>`git config -z --get-regexp` of remote.*.url and remote.*.pushurl as git 2.54 writes it: a key and its value
    /// on two lines, each entry ended by a NUL, a remote's name holding a dot read whole, the first URL of several kept, and
    /// a remote its config names no URL for listed with none; and the names and URLs Add Remote… refuses.</summary>
    private void Remotes_are_read_with_their_urls_as_gits_config_writes_them_and_a_name_or_url_git_takes_no_remote_by_is_refused()
    {
        string config = "remote.origin.url\nhttps://example.invalid/shop.git\0remote.origin.pushurl\nssh://git@example.invalid/shop.git\0"
            + "remote.up.stream.url\n/src/upstream\0remote.up.stream.url\n/src/second\0";
        Assert.Equal(
            [
                new RemoteInfo("origin", "https://example.invalid/shop.git", "ssh://git@example.invalid/shop.git"),
                new RemoteInfo("up.stream", "/src/upstream"),
                new RemoteInfo("bare", string.Empty),
            ], Remotes.Read(["origin", "up.stream", "bare"], config));
        Assert.Null(Remotes.WhyNot("backup", ["origin"]));
        Assert.Null(Remotes.WhyNot("team/backup", ["origin"]));
        Assert.Equal("There is a remote named origin already", Remotes.WhyNot("origin", ["origin"])?.English);
        Assert.Equal("A remote's name cannot hold a space", Remotes.WhyNot("my remote", [])?.English);
        Assert.Equal("A remote's name cannot begin with a dash", Remotes.WhyNot("-x", [])?.English);
        Assert.NotNull(Remotes.WhyNotUrl(string.Empty));
        Assert.NotNull(Remotes.WhyNotUrl(" https://example.invalid/shop.git"));
        Assert.Null(Remotes.WhyNotUrl("git@example.invalid:team/shop.git"));
    }
}
