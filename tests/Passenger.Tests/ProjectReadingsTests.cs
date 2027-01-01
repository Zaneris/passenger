using Avalonia.Headless.XUnit;
using Passenger.App.Godot;
using Passenger.App.Unity;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>What a Godot project's scenes and a Unity project's assets are read as, while their files go, come back and are
/// written: as the disk has them at the next question, whatever came between.</summary>
public sealed class ProjectReadingsTests
{
    /// <summary>One file of a project read by an index: what it says by its text, and how the index hears of it.</summary>
    private sealed record Reading(string File, Func<int, string> Text, Func<string, Task<string?>> Said, Action<IEnumerable<string>, bool> CameOrWent, Action<IEnumerable<string>> Written, Func<CheckHold> HoldNextParse, Func<CheckHold> HoldNextWalk);

    [AvaloniaFact]
    public void A_file_that_goes_and_comes_back_or_is_written_as_it_is_read_is_read_as_it_stands()
    {
        foreach (Reading reading in (Reading[])[Godot(), Unity()])
        {
            string file = reading.File, folder = Path.GetDirectoryName(file)!, away = folder + "Away";
            Write(1);
            Says(1, "read first");

            File.Delete(file);
            reading.CameOrWent([file], false);
            Write(2);
            reading.CameOrWent([file], false);
            Says(2, "deleted and put back before the next question");

            Directory.Move(folder, away);
            reading.CameOrWent([folder, away], false);
            Directory.Move(away, folder);
            reading.CameOrWent([away, folder], false);
            Says(2, "under a folder renamed and renamed back");

            File.Delete(file);
            reading.CameOrWent([file], false);
            Says(null, "deleted");
            Write(3);
            reading.CameOrWent([file], false);
            Says(3, "put back after a question");

            // Written again while the write before is parsed, then the watcher's changes lost meanwhile.
            foreach ((int first, int then, bool lost) in ((int, int, bool)[])[(4, 5, false), (6, 7, true)])
            {
                Write(first);
                reading.Written([file]);
                using CheckHold parse = reading.HoldNextParse();
                Task<string?> asked = reading.Said(file);
                Ui.PumpUntil(() => parse.Reached, "the file to be parsed");
                Write(then);
                if (lost)
                {
                    reading.CameOrWent([], true);
                }
                else
                {
                    reading.Written([file]);
                }
                parse.Dispose();
                Ui.Await(asked, "the reading under way");
                Says(then, lost ? "written as it was read, its changes lost" : "written as it was read");
            }

            // What comes, goes or is lost while the project is walked anew, which may have passed its place: the folder has each file once.
            string other = Path.Combine(folder, $"two{Path.GetFileName(file)[Path.GetFileName(file).IndexOf('.')..]}");
            Walked(() => Made(8), 8, "made as the project was walked", now: true);
            Walked(() => { File.Delete(other); reading.CameOrWent([other], false); }, null, "deleted as the project was walked", now: true);
            Walked(() => { Made(9); reading.CameOrWent([], true); }, 9, "made as the project was walked, the changes lost", now: false);

            void Made(int text)
            {
                File.WriteAllText(other, reading.Text(text));
                reading.CameOrWent([other], false);
            }

            // Now: by the reading the walk was for. Else by the one after it, that one ending on what it began with.
            void Walked(Action meanwhile, int? text, string when, bool now)
            {
                reading.CameOrWent([], true);
                using CheckHold walk = reading.HoldNextWalk();
                Task<string?> asked = reading.Said(other);
                Ui.PumpUntil(() => walk.Reached, "the project to be walked");
                meanwhile();
                walk.Dispose();
                string? said = Ui.Await(asked, "the reading the walk was for");
                Assert.True(!now || said == (text is { } at ? Name(at) : null), $"{Path.GetFileName(other)}, {when}, is read as {said ?? "not there"}");
                Says(text, when, other);
            }

            void Write(int text)
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(file, reading.Text(text));
            }

            void Says(int? text, string when, string? of = null)
            {
                string? said = Ui.Await(reading.Said(of ?? file), "the project's reading");
                Assert.True(said == (text is { } at ? Name(at) : null), $"{Path.GetFileName(of ?? file)}, {when}, is read as {said ?? "not there"}");
            }
        }
    }

    /// <summary>A branch switched while a large project is walked brings thousands of paths: the disk is asked of them, and the
    /// files gone taken out, off the window's thread, in one pass over the files whether one went or a thousand.</summary>
    [AvaloniaFact]
    public void What_came_and_went_as_a_project_was_walked_costs_the_window_nothing_and_one_pass_however_much_it_is()
    {
        string folder = PathNames.Canonical(TestFolders.Create("walk-lands-"));
        string[] files = [.. Enumerable.Range(0, 2_000).Select(at => Path.Combine(folder, $"in{at % 50}", $"{at}{GodotFileKinds.Script}"))];
        int Asked(int went)
        {
            int asked = 0;
            HashSet<string> gone = new(files.Take(went), PathNames.Comparer);
            Assert.Equal(files.Length - went, ReadInTurn.Without(files, path => { asked++; return gone.Contains(path); }).Count);
            return asked;
        }
        int few = Asked(1), many = Asked(1_000);
        Assert.True(many <= few, $"A thousand files gone of {files.Length} were asked for {many} times, one {few} times");
        Assert.DoesNotContain(ReadInTurn.Without(files, path => path == Path.Combine(folder, "in7")), file => file.Contains("in7" + Path.DirectorySeparatorChar, StringComparison.Ordinal));

        string made = Path.Combine(folder, "made.gd"), late = Path.Combine(folder, "late.gd"), inside = Path.Combine(folder, "in");
        Directory.CreateDirectory(inside);
        File.WriteAllText(made, "made\n");
        File.WriteAllText(late, "late\n");
        HashSet<string> during = new([made, inside, files[0]], PathNames.Comparer);
        List<string> come = [];
        int window = Environment.CurrentManagedThreadId;
        HashSet<int> on = [];
        Task<HashSet<string>> landing = ReadInTurn.LandAsync(new(files, PathNames.Comparer), during, path => { lock (on) { on.Add(Environment.CurrentManagedThreadId); } return true; }, come, landed => landed);
        // Heard once the first round has begun, so looked at in another before anything is in force.
        Assert.False(landing.IsCompleted, "The disk was asked in the window's own turn");
        during.Add(late);
        HashSet<string> paths = Ui.Await(landing, "the walk to land");
        Assert.True(paths.Contains(made) && paths.Contains(late) && !paths.Contains(files[0]) && paths.Count == files.Length + 1, $"The walk landed with {paths.Count} files");
        Assert.Equal([inside], come);
        Assert.DoesNotContain(window, on);
    }

    private static string Name(int text) => $"{text}".PadLeft(32, 'a');

    private static Reading Godot()
    {
        string folder = PathNames.Canonical(TestFolders.Create("godot-read-"));
        File.WriteAllText(Path.Combine(folder, "project.godot"), "config_version=5\n");
        GodotSceneIndex index = new();
        return new Reading(Path.Combine(folder, "levels", "one.gd"), Name, async file => (await index.ScenesAsync(folder)).Texts.GetValueOrDefault($"res://levels/{Path.GetFileName(file)}"),
            index.CameOrWent, index.FilesChanged, () => index.HoldNextParse(folder), () => index.HoldNextWalk(folder));
    }

    private static Reading Unity()
    {
        string folder = PathNames.Canonical(TestFolders.Create("unity-read-"));
        UnityAssetIndex index = new();
        string file = Path.Combine(folder, "Assets", "Levels", "One.cs.meta");
        return new Reading(file, text => $"fileFormatVersion: 2\nguid: {Name(text)}\n", async asked => (await index.AssetsAsync(folder)).GuidOf(asked[..^".meta".Length]),
            index.CameOrWent, index.FilesChanged, () => index.HoldNextParse(folder), () => index.HoldNextWalk(folder));
    }
}
