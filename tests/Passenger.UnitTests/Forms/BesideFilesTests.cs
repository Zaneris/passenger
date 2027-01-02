using System.Security.Cryptography;
using Passenger.Core;
using Passenger.WindowsForms;

namespace Passenger.UnitTests.Forms;

/// <summary>The folder an app has in place of the one it lies in, where it may not write in that: whose each file is as versions come and go, which copy of the app has which folder, and that a start ended at
/// any moment loses nothing.</summary>
public sealed class BesideFilesTests : IDisposable
{
    private const string Till = "shop.till";

    private readonly string root = Directory.CreateTempSubdirectory("passenger-unit-").FullName;

    public BesideFilesTests() => Assert.SkipWhen(OperatingSystem.IsWindows(), "on Windows an app has the folder it lies in");

    public void Dispose() => Directory.Delete(root, recursive: true);

    private string Drives => Path.Combine(root, "data", "Till");

    /// <summary>A bundle as a publish makes it, in the place of whatever is there, each file with its text.</summary>
    private string Bundle(string place, params (string Name, string Text)[] files)
    {
        string bundle = Path.Combine(root, place, "Till.app"), lies = Path.Combine(bundle, "Contents", "Resources", "app") + "/";
        if (Directory.Exists(bundle))
        {
            Directory.Delete(bundle, recursive: true);
        }
        Fill(lies, files);
        return lies;
    }

    private static void Fill(string lies, (string Name, string Text)[] files)
    {
        foreach ((string name, string text) in files.Append(("Till.dll", "code")))
        {
            Write(lies + name, text);
        }
        Write(Path.Combine(lies, "..", "..", "MacOS", "Till"), "program");
        Write(lies + "Passenger.WindowsForms/published.txt", string.Join('\n', files.Select(each => each.Name).Append("Till.dll").Append("Passenger.WindowsForms/published.txt").Select(each => $"0 Contents/Resources/app/{each}")));
    }

    private BesideFiles Beside(string lies, string id = Till, Action? between = null, params string[] files) =>
        new(lies, [id, .. files.Select(each => $"={Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(lies + each)))} {each}"), ">Till.dll"], Drives, Path.GetFullPath(Path.Combine(lies, "..", "..", "MacOS", "Till"))) { Between = between };

    private string Lay(string lies, params string[] files) => Beside(lies, files: files).Lay() is ({ } takes, null) ? takes : throw new InvalidOperationException("no folder");

    [Fact]
    public void What_the_app_changed_stays_as_a_new_version_comes_and_what_it_left_alone_is_the_new_versions()
    {
        string[] first = ["kept.ini", "data/left.txt", "gone.txt", "old.txt"];
        string takes = Lay(Bundle("Applications", [.. first.Select(each => (each, "first"))]), first);
        Assert.Equal(["Till", "Till.dll", .. first.Order(StringComparer.Ordinal)], Files(takes));
        Assert.Equal("code", File.ReadAllText(takes + "Till.dll"));
        Write(takes + "kept.ini", "the person's");
        Write(takes + "made.log", "of the app");
        File.Delete(takes + "gone.txt");

        // The next is another in all of them, has one of a name the app has made a file of itself, one more, and one less.
        string[] next = ["kept.ini", "data/left.txt", "gone.txt", "made.log", "new.txt"];
        string lies = Bundle("Applications", [.. next.Select(each => (each, "second"))]);
        BesideFiles beside = Beside(lies, files: next);
        Assert.Equal((takes, null), beside.Lay());
        Assert.Equal(["Till", "Till.dll", "data/left.txt", "kept.ini", "made.log", "new.txt"], Files(takes));
        Assert.Equal(("the person's", "second", "of the app", "second"), (Read("kept.ini"), Read("data/left.txt"), Read("made.log"), Read("new.txt")));
        // Where the new one lies is said of both the person's has stayed for.
        Assert.Equal(2, beside.Kept.Count);
        Assert.All(["kept.ini", "made.log"], each => Assert.Contains(beside.Kept, said => said.Contains(lies + each, StringComparison.Ordinal)));

        // What was taken away stays so in the version after it too, and what was kept is said no more.
        BesideFiles third = Beside(Bundle("Applications", [.. next.Select(each => (each, each == "new.txt" ? "third" : "second"))]), files: next);
        third.Lay();
        Assert.Equal((false, "third", 0), (File.Exists(takes + "gone.txt"), Read("new.txt"), third.Kept.Count));

        string Read(string name) => File.ReadAllText(takes + name);
    }

    /// <summary>Its own file is as it was given, and what was saved is all beside it: the next version has another of it, or makes it by itself.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_database_with_something_still_to_be_settled_is_never_replaced_nor_taken_away(bool hasNext)
    {
        string takes = Lay(Bundle("Applications", ("shop.db", "first")), "shop.db");
        Write(takes + "shop.db-wal", "saved last");
        Lay(hasNext ? Bundle("Applications", ("shop.db", "second")) : Bundle("Applications"), hasNext ? ["shop.db"] : []);
        Assert.Equal(("first", "saved last"), (File.ReadAllText(takes + "shop.db"), File.ReadAllText(takes + "shop.db-wal")));
    }

    /// <summary>macOS starts a downloaded app from another place each time, which may be there still after it has ended; and any of its starts may be ended before it is done.</summary>
    [Fact]
    public void An_app_started_from_a_passing_place_has_its_one_folder_and_nothing_is_copied_again()
    {
        string first = Bundle("AppTranslocation/1/d", ("a.ini", "x")), takes = Lay(first, "a.ini");
        Write(takes + "a.ini", "entered");
        bool isEnded = true;
        for (int ends = 0; isEnded; ends++)
        {
            string next = Bundle($"AppTranslocation/{ends + 2}/d", ("a.ini", "x"));
            int left = ends;
            isEnded = false;
            BesideFiles beside = Beside(next, between: () => { if (left-- == 0) { isEnded = true; throw new OperationCanceledException(); } }, files: "a.ini");
            // What isn't there can't be copied.
            File.Delete(next + "a.ini");
            (string? had, string? why) = (null, null);
            _ = Record.Exception(() => (had, why) = beside.Lay());
            if (!isEnded)
            {
                Assert.Equal((takes, null), (had, why));
                Assert.Equal(("entered", next + "Till.dll", Path.GetFullPath(Path.Combine(next, "..", "..", "MacOS", "Till"))), (File.ReadAllText(takes + "a.ini"), new FileInfo(takes + "Till.dll").LinkTarget, new FileInfo(takes + "Till").LinkTarget));
                Assert.True(ends > 4, $"Only {ends} moments were tried");
            }
        }
    }

    /// <summary>One moved or replaced finds its folder again; a second beside it, as a developer's own publish is, and another app of the same name never come to it.</summary>
    [Fact]
    public void Each_app_and_each_place_it_lies_in_has_its_own_folder_and_one_that_moved_has_the_one_it_had()
    {
        string installed = Lay(Bundle("Applications", ("a.ini", "x")), "a.ini"), developers = Lay(Bundle("work/publish", ("a.ini", "x")), "a.ini");
        Assert.NotEqual(installed, developers);
        string others = Beside(Bundle("Others", ("a.ini", "x")), "another.till", files: "a.ini").Lay().Takes!;
        Assert.Equal(3, new[] { installed, developers, others }.Distinct().Count());
        Write(installed + "a.ini", "entered");
        Assert.Equal((installed, developers), (Lay(Bundle("Applications", ("a.ini", "y")), "a.ini"), Lay(Bundle("work/publish", ("a.ini", "y")), "a.ini")));

        Directory.Move(Path.Combine(root, "Applications"), Path.Combine(root, "Moved"));
        string moved = Path.Combine(root, "Moved", "Till.app", "Contents", "Resources", "app") + "/";
        Assert.Equal(installed, Lay(moved, "a.ini"));
        Assert.Equal(("entered", "code"), (File.ReadAllText(installed + "a.ini"), File.ReadAllText(installed + "Till.dll")));
    }

    /// <summary>What an app wrote into its bundle before it had a folder, with a new version copied over that bundle: brought once, and left where it is.</summary>
    [Fact]
    public void What_was_written_into_the_bundle_is_taken_over_once()
    {
        // Below a folder that is called as one in every bundle.
        string lies = Bundle("Contents/Applications", ("Shop.mdf", "of the author"));
        Write(lies + "Shop.mdf.db", "entered");
        Write(lies + "Shop.mdf.db-wal", "entered last");
        Write(lies + "logs/a.log", "a line");
        Fill(lies, [("Shop.mdf", "of the author")]);
        string takes = Lay(lies, "Shop.mdf");
        Assert.Equal(["Shop.mdf", "Shop.mdf.db", "Shop.mdf.db-wal", "Till", "Till.dll", "logs/a.log"], Files(takes));
        Assert.Equal("entered", File.ReadAllText(lies + "Shop.mdf.db"));

        // The next version lies where the last did, and what the app has by now is newer.
        Write(takes + "Shop.mdf.db", "entered since");
        File.Delete(takes + "logs/a.log");
        Write(lies + "note.txt", "new");
        Fill(lies, [("Shop.mdf", "of the author"), ("note.txt", "new")]);
        Lay(lies, "Shop.mdf", "note.txt");
        Assert.Equal(["Shop.mdf", "Shop.mdf.db", "Shop.mdf.db-wal", "Till", "Till.dll", "note.txt"], Files(takes));
        Assert.Equal("entered since", File.ReadAllText(takes + "Shop.mdf.db"));
    }

    /// <summary>Ended before each thing it does, in turn: the start after it has all of it as if nothing had been, and no file is ever seen in part.</summary>
    [Fact]
    public void A_start_ended_at_any_moment_is_done_whole_by_the_next()
    {
        string[] first = ["kept.ini", "left.txt", "old.txt"], next = ["kept.ini", "left.txt", "new.txt"];
        for (int ends = 0; ; ends++)
        {
            string lies = Bundle("Applications", [.. first.Select(each => (each, "first"))]);
            string takes = Lay(lies, first);
            Write(takes + "kept.ini", "the person's");
            lies = Bundle("Applications", [.. next.Select(each => (each, "second"))]);
            Write(lies + "Shop.mdf.db", "entered");
            Write(lies + "Shop.mdf.db-wal", "entered last");
            int left = ends;
            bool isEnded = false;
            try
            {
                Beside(lies, between: () => { if (left-- == 0) { isEnded = true; throw new OperationCanceledException(); } }, files: next).Lay();
            }
            catch (OperationCanceledException)
            {
                Assert.All(Files(takes), each => Assert.Contains(File.ReadAllText(takes + each), (string[])["first", "second", "the person's", "code", "program", "entered", "entered last"]));
                Assert.False(File.Exists(takes + "Shop.mdf.db") && !File.Exists(takes + "Shop.mdf.db-wal"), "A database is there without what was saved in it last");
            }
            Assert.Equal(takes, Lay(lies, next));
            Assert.Equal(["Shop.mdf.db", "Shop.mdf.db-wal", "Till", "Till.dll", "kept.ini", "left.txt", "new.txt"], Files(takes));
            Assert.Equal(("the person's", "second", "second", "entered"), (File.ReadAllText(takes + "kept.ini"), File.ReadAllText(takes + "left.txt"), File.ReadAllText(takes + "new.txt"), File.ReadAllText(takes + "Shop.mdf.db")));
            Assert.Equal([Path.TrimEndingDirectorySeparator(takes)], Directory.GetDirectories(Drives));
            Directory.Delete(Path.Combine(root, "data"), recursive: true);
            if (!isEnded)
            {
                Assert.True(ends > 10, $"Only {ends} moments were tried");
                return;
            }
        }
    }

    /// <summary>A disk with no more room, or a folder that can't be written to: an app that has its folder goes on in it, as what it saved is there, and one that has none is told of none.</summary>
    [Fact]
    public void An_app_goes_on_in_the_folder_it_has_where_a_new_versions_files_cannot_be_put_there()
    {
        string takes = Lay(Bundle("Applications", ("a.ini", "first")), "a.ini"), lies = Bundle("Applications", ("a.ini", "second"));
        (string? had, string? why) = Beside(lies, between: () => throw new IOException("No space left on device"), files: "a.ini").Lay();
        Assert.Equal((takes, "No space left on device"), (had, why));
        Assert.Equal("first", File.ReadAllText(takes + "a.ini"));
        Assert.Null(Beside(Bundle("Others", ("a.ini", "x")), "another.till", () => throw new IOException("No space left on device"), "a.ini").Lay().Takes);
        Assert.Equal((takes, null), Beside(lies, files: "a.ini").Lay());
        Assert.Equal("second", File.ReadAllText(takes + "a.ini"));
    }

    [Fact]
    public void A_note_that_is_damaged_costs_no_file()
    {
        string takes = Lay(Bundle("Applications", ("a.ini", "first")), "a.ini");
        Write(takes + "made.txt", "entered");
        string note = Assert.Single(Directory.GetFiles(Drives, "*.state"));
        File.WriteAllLines(note, [.. File.ReadAllLines(note)[..2], "?", "=", "=nothing", string.Empty]);
        Assert.Equal(takes, Lay(Bundle("Applications", ("a.ini", "second")), "a.ini"));
        Assert.Equal(("first", "entered"), (File.ReadAllText(takes + "a.ini"), File.ReadAllText(takes + "made.txt")));
    }

    [Fact]
    public void Of_many_first_starts_at_once_each_has_the_whole_of_the_one_folder()
    {
        string lies = Bundle("Applications", ("a.ini", "x"), ("b.ini", "x"));
        string?[] taken = new string?[8];
        ApartScheduler.ForEach("first start", Enumerable.Range(0, taken.Length).ToArray(), taken.Length, TestContext.Current.CancellationToken, i =>
        {
            taken[i] = Beside(lies, files: ["a.ini", "b.ini"]).Lay().Takes;
            Assert.Equal(["Till", "Till.dll", "a.ini", "b.ini"], Files(taken[i]!));
        });
        Assert.Single(taken.Distinct());
    }

    private static string[] Files(string folder) => [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(each => Path.GetRelativePath(folder, each)).Order(StringComparer.Ordinal)];

    private static void Write(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }
}
