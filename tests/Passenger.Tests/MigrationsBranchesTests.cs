using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Migrations;

namespace Passenger.Tests;

/// <summary>Two branches that each added a migration, put right from the Migrations window and the bar over the
/// snapshot in one step, which Undo takes back.</summary>
public sealed class MigrationsBranchesTests(MigrationsFixture fixture) : MigrationsRig
{
    /// <summary>Two branches that each added a migration (#3662). Main merged into a branch with the snapshot in conflict: the
    /// window waits and builds nothing, and the bar over the snapshot takes main's and adds the branch's again on top, what
    /// was written by hand in it kept and the database that had it rolled back first; Undo puts the merge back as it was, the
    /// conflict too, and says what it leaves. A branch merged into main without a conflict: main's stays and the branch's is
    /// added again, but not once the merge is on a remote.</summary>
    [AvaloniaFact]
    public void Two_branches_migrations_are_put_right_in_one_step_which_undo_takes_back()
    {
        fixture.PrepareBranching();
        string folder = fixture.Branching;
        string program = Path.Combine(folder, "Program.cs");
        string snapshot = Path.Combine(folder, "Migrations", "ShopContextModelSnapshot.cs");
        string trash = TestFolders.Create("migrations-trash-");
        string remote = TestFolders.Create("migrations-remote-");
        Trash.Folder = trash;
        TestFolders.Write(folder, ".gitignore", "bin/\nobj/\n*.db*\n");
        TestGit.Init(folder);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        void Listed(string what, params string[] names) => Ui.WaitFor(() => window.Migrations.Listed && window.Migrations.Busy is null && Rows(window).Select(r => r.Name).SequenceEqual(names),
            () => $"{what} ({window.Status}; {string.Join(", ", Rows(window))}; gaps: {Gaps(window)})", Slow);
        void Commit(string message)
        {
            TestGit.Run(folder, "add", "-A");
            TestGit.Run(folder, "commit", "-q", "-m", message);
        }
        void Refresh() => Ui.Await(window.Vcs.RefreshAsync(), "Git's state read again");
        void Switched(string what, string[] to, params string[] names)
        {
            TestGit.Run(folder, ["switch", "-q", .. to]);
            Refresh();
            Tool(window, AppActions.MigrationsRefresh);
            Listed(what, names);
        }
        void Property(string after, string name) =>
            Write(program, File.ReadAllText(program).Replace($"{after}\n", $"{after}\n    public int? {name} {{ get; set; }}\n", StringComparison.Ordinal));
        string Migration(string name) => Directory.GetFiles(Path.Combine(folder, "Migrations"), $"*_{name}.cs").Single();
        const string id = "    public int Id { get; set; }";
        const string named = "    public string Name { get; set; } = \"\";";
        const string byHand = "migrationBuilder.Sql(\"UPDATE Products SET Colour = 1\"); // Every one is green.";
        try
        {
            window.ShowToolWindow(ToolWindowIds.Migrations);
            Listed("the shop's migrations listed");
            Add(window, "Initial");
            Commit("Initial");
            TestGit.Run(folder, "switch", "-q", "-c", "zone");
            Property(named, "Zone");
            Add(window, "AddZone");
            Commit("AddZone");
            Switched("main's migrations alone", ["main"], "Initial");
            Property(id, "Age");
            Add(window, "AddAge");
            Commit("AddAge");
            Switched("the first migration alone", ["-c", "colour", "HEAD~1"], "Initial");
            Property(named, "Colour");
            Add(window, "AddColour");
            string colour = File.ReadAllText(Migration("AddColour"));
            int down = colour.IndexOf("protected override void Down", StringComparison.Ordinal);
            int end = colour.LastIndexOf('}', down);
            Write(Migration("AddColour"), colour.Insert(end, $"    {byHand}\n        "));
            Ui.Settle();
            Tool(window, AppActions.UpdateDatabase);
            Ui.WaitFor(() => Rows(window) is [("Initial", true), ("AddColour", true)] && window.Migrations.Busy is null, () => $"both applied ({window.Status})", Slow);
            Assert.Null(window.Migrations.Branched);
            MigrationRow applied = window.Migrations.Migrations[^1];
            Assert.Equal(MigrationsWords.StandsThere("AddColour"), window.Migrations.WhyNotUpdateTo(applied));
            Assert.Null(window.Migrations.WhyNotUpdateTo(window.Migrations.Migrations[0]));
            Commit("AddColour");

            Assert.ThrowsAny<Exception>(() => TestGit.Run(folder, "merge", "-q", "main"));
            Refresh();
            Ui.WaitFor(() => window.Migrations.Branched is not null, () => $"the snapshot's conflict seen as two branches' migrations ({string.Join(", ", window.Vcs.Conflicts.Select(c => c.Name))})", Slow);
            EfBranched branched = window.Migrations.Branched!;
            Assert.Equal((true, "AddColour", false), (branched.InConflict, Assert.Single(branched.Names), branched.KeepsYours));
            string merged = File.ReadAllText(snapshot);
            string[] files = Files(folder, "Migrations");
            window.OpenFile(snapshot);
            Ui.WaitFor(() => window.EditorArea.ActiveGroup.BannerLink == MigrationsWords.AddAgain("AddColour").Shown, () => $"the step offered over the snapshot, whose bar says {window.EditorArea.ActiveGroup.BannerText}");
            Assert.False(window.IsBuilding, "The window started a build over the conflict");

            Ui.Click(window.EditorArea.ActiveGroup.BannerLinkControl);
            ConfirmDialog asked = Asked<ConfirmDialog>(window, "the question before the database is rolled back", Slow);
            Assert.True(Words(asked).Contains(MigrationsWords.TakingApplied("AddColour").Shown, StringComparison.Ordinal), $"The step over an applied migration asks: {Words(asked)}");
            Ui.ClickButton(asked, MigrationsWords.RollBack.Shown);
            Listed("AddColour added again on top of AddAge", "Initial", "AddAge", "AddColour");
            Assert.Equal([true, false, false], Rows(window).Select(r => r.Applied == true));
            Assert.Empty(window.Vcs.Conflicts);
            Assert.Null(window.Migrations.Branched);
            // The merge's commit is to hold what the step made, not the migration it took away.
            Assert.Equal(string.Empty, TestGit.Run(folder, "status", "--porcelain").Split('\n').FirstOrDefault(l => l.Contains("Migrations/", StringComparison.Ordinal) && l[1] != ' ') ?? string.Empty);
            string again = File.ReadAllText(Migration("AddColour"));
            Assert.True(again.Contains(byHand, StringComparison.Ordinal), $"What was written by hand in the migration is lost as it is added again:\n{again}");
            Assert.False(again.Contains("\"Age\"", StringComparison.Ordinal), $"The migration added again holds more than its own change:\n{again}");
            string[] made = Files(folder, "Migrations");

            string question = string.Empty;
            window.Confirm = (_, text, _) =>
            {
                question = text;
                return Task.FromResult(true);
            };
            Ui.Run(window, Passenger.Editor.EditorActions.Undo);
            Ui.WaitFor(() => Files(folder, "Migrations").SequenceEqual(files) && window.Vcs.Conflicts.Count == 1, () => $"Undo to put the merge back, where there is {string.Join(", ", Files(folder, "Migrations"))} ({window.Status})", Slow);
            Assert.Equal(merged, File.ReadAllText(snapshot));
            Assert.True(question.Contains(MigrationsWords.DatabaseStays("AddColour").Shown, StringComparison.Ordinal), $"Undo's question says nothing of the database it leaves without the migration: {question}");
            Ui.Run(window, Passenger.Editor.EditorActions.Redo);
            Ui.WaitFor(() => Files(folder, "Migrations").SequenceEqual(made) && window.Vcs.Conflicts.Count == 0, () => $"Redo to make the step again, where there is {string.Join(", ", Files(folder, "Migrations"))} ({window.Status})", Slow);
            Assert.Equal(again, File.ReadAllText(Migration("AddColour")));
            Ui.Settle();

            TestGit.Run(folder, "reset", "-q", "--hard");
            TestGit.Run(folder, "switch", "-q", "main");
            TestGit.Run(folder, "merge", "-q", "--no-edit", "zone");
            TestGit.Run(remote, "init", "-q", "--bare");
            TestGit.Run(folder, "remote", "add", "origin", remote);
            TestGit.Run(folder, "push", "-q", "origin", "main");
            Refresh();
            Tool(window, AppActions.MigrationsRefresh);
            Listed("both branches' migrations", "Initial", "AddZone", "AddAge");
            Ui.WaitFor(() => window.Migrations.Branched is { MergedOn: not null }, () => $"the merge seen as two branches' migrations, on the remote already (gaps: {Gaps(window)})", Slow);
            Assert.Equal(EfFixKind.AddMigration, Assert.Single(window.Migrations.BranchedGap!.Fixes).Kind);
            TestGit.Run(folder, "remote", "remove", "origin");
            Refresh();
            Tool(window, AppActions.MigrationsRefresh);
            Ui.WaitFor(() => window.Migrations.Branched is { MergedOn: null } && window.Migrations.Busy is null, () => $"the merge as one no remote has (gaps: {Gaps(window)})", Slow);
            Assert.Equal((false, "AddZone", true), (window.Migrations.Branched!.InConflict, Assert.Single(window.Migrations.Branched.Names), window.Migrations.Branched.KeepsYours));
            Ui.ClickButton(window.MigrationsView, MigrationsWords.AddAgainOnYours("AddZone").Shown);
            Listed("AddZone added again on top of AddAge", "Initial", "AddAge", "AddZone");
            Assert.Null(window.Migrations.Branched);
        }
        finally
        {
            window.Close();
            Trash.Folder = null;
            TestFolders.Delete(trash);
            TestFolders.Delete(remote);
        }
    }
}
