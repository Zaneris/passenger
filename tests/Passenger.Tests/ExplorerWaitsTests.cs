using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Microsoft.Win32.SafeHandles;
using Passenger.App.Debugging;
using Passenger.App;
using Passenger.App.CSharp;
using Passenger.App.Editors;
using Passenger.App.Explorer;
using Passenger.App.Vcs;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>What a folder's move, rename or delete in the Explorer waits for or is refused over: a design-time build or
/// the language server working in it, the MSBuild nodes a round of builds left, and on Windows a program that holds
/// it.</summary>
[AboutMacOS("moves folders macOS's own file watcher and running builds hold")]
public sealed class ExplorerWaitsTests : ExplorerRig
{
    public ExplorerWaitsTests() : this(TestFolders.Create("files-"), initialized: false)
    {
    }

    private ExplorerWaitsTests(string folder, bool initialized = false)
        : base(folder, initialized)
    {
    }

    private static string WritePreRestoredLibFolder()
    {
        string made = TestFolders.Create("files-");
        File.WriteAllText(Path.Combine(made, "Shop.csproj"), TestProjects.Library());
        Directory.CreateDirectory(Path.Combine(made, "Models"));
        string library = Directory.CreateDirectory(Path.Combine(made, "Lib")).FullName;
        File.WriteAllText(Path.Combine(library, "Lib.csproj"), TestProjects.Library());
        File.WriteAllText(Path.Combine(library, "Code.cs"), "class Code\n{\n}\n");
        return made;
    }

    private static void RestoreParallel(params string[] targets)
    {
        if (targets.Length == 0)
        {
            return;
        }
        CancellationToken cancel = TestContext.Current.CancellationToken;
        Ui.AwaitPumped(Waiting.Apart(async () =>
        {
            using SemaphoreSlim limit = new(4, 4);
            await Task.WhenAll(targets.Select(async target =>
            {
                await limit.WaitAsync(cancel);
                try
                {
                    await Restore.RunAsync(target);
                }
                finally
                {
                    limit.Release();
                }
            }));
        }, cancel), "restoring the Explorer test projects", Restore.Limit * Math.Max(1, (targets.Length + 3) / 4) + TestFolders.Spare);
    }

    /// <summary>On Windows a folder a program works in, or one under which a program holds a file, is refused a move
    /// naming the program and the file, as one flow of Windows's steps, each in an instance of its own.</summary>
    [AvaloniaFact]
    public void On_Windows_a_folder_a_program_works_in_or_holds_a_file_of_is_refused_naming_it()
    {
        Flow.StepApart<ExplorerWaitsTests>("a folder a program works in is refused on Windows naming the program", t => t.A_folder_a_program_works_in_is_refused_on_Windows_naming_the_program());
        Flow.StepApart<ExplorerWaitsTests>("a folder whose file a program holds is refused on Windows naming the program and the file (\"rename\")", t => t.A_folder_whose_file_a_program_holds_is_refused_on_Windows_naming_the_program_and_the_file("rename"));
    }

    private static void WithPreRestoredLibs(int count, Action<string[]> run)
    {
        string[] preRestored = [.. Enumerable.Range(0, count).Select(_ => WritePreRestoredLibFolder())];
        try
        {
            RestoreParallel([.. preRestored.Select(root => Path.Combine(root, "Lib", "Lib.csproj"))]);
            run(preRestored);
        }
        finally
        {
            foreach (string root in preRestored)
            {
                TestFolders.Delete(root);
            }
        }
    }

    /// <summary>Deleting or moving a folder waits for in-flight design-time builds and language server watches working in it.</summary>
    [AvaloniaFact]
    public void A_folder_moved_or_deleted_waits_for_the_builds_and_the_server_working_in_it() => WithPreRestoredLibs(3, preRestored =>
    {
        Flow.StepApart("typing in a file while its folders delete waits for a design time build goes to the Trash with it", () => new ExplorerWaitsTests(preRestored[0], initialized: true), t => t.Typing_in_a_file_while_its_folders_delete_waits_for_a_design_time_build_goes_to_the_Trash_with_it(preRestored: true));
        Flow.StepApart("a loaded projects folder watched for the language server goes renames and moves (\"delete\")", () => new ExplorerWaitsTests(preRestored[1], initialized: true), t => t.A_loaded_projects_folder_watched_for_the_language_server_goes_renames_and_moves("delete", preRestored: true));
        Flow.StepApart("a loaded projects folder watched for the language server goes renames and moves (\"move\")", () => new ExplorerWaitsTests(preRestored[2], initialized: true), t => t.A_loaded_projects_folder_watched_for_the_language_server_goes_renames_and_moves("move", preRestored: true));
    });

    /// <summary>Renaming a loaded project's folder waits for generator queries and server reloads already in flight.</summary>
    [AvaloniaFact]
    public void A_loaded_projects_folder_renamed_waits_for_generator_and_reload() => WithPreRestoredLibs(2, preRestored =>
    {
        Flow.StepApart("a loaded projects folder renamed as the generators question is answered waits for the answer and one asked meanwhile reads nothing there", () => new ExplorerWaitsTests(preRestored[0], initialized: true), t => t.A_loaded_projects_folder_renamed_as_the_generators_question_is_answered_waits_for_the_answer_and_one_asked_meanwhile_reads_nothing_there(preRestored: true));
        Flow.StepApart("a loaded projects folder renamed as the language server loads it again waits for that load to end", () => new ExplorerWaitsTests(preRestored[1], initialized: true), t => t.A_loaded_projects_folder_renamed_as_the_language_server_loads_it_again_waits_for_that_load_to_end(preRestored: true));
    });

    /// <summary>Renaming, moving or letting go of a folder waits for design-time builds and holds off wildcard evaluation.</summary>
    [AvaloniaFact]
    public void A_folders_rename_move_or_release_waits_for_design_time_builds_and_holds_wildcards() => WithPreRestoredLibs(2, preRestored =>
    {
        Flow.StepApart("a folders rename or move waits for the design time build of its project to end (true)", () => new ExplorerWaitsTests(preRestored[0], initialized: true), t => t.A_folders_rename_or_move_waits_for_the_design_time_build_of_its_project_to_end(true, preRestored: true));
        Flow.StepApart("a projects folder renamed or deleted as its design time build lands goes before the language server is told the project (true)", () => new ExplorerWaitsTests(preRestored[1], initialized: true), t => t.A_projects_folder_renamed_or_deleted_as_its_design_time_build_lands_goes_before_the_language_server_is_told_the_project(true, preRestored: true));
        Flow.StepApart<ExplorerWaitsTests>("a folder let go of holds off evaluating the projects whose wildcards walk it until let go", t => t.A_folder_let_go_of_holds_off_evaluating_the_projects_whose_wildcards_walk_it_until_let_go());
    });

    /// <summary>A project's folder deleted while its design-time build runs waits for the build to end; what is typed into
    /// the project's open file meanwhile goes to the Trash with it, the file saved again just before it goes.</summary>
    private void Typing_in_a_file_while_its_folders_delete_waits_for_a_design_time_build_goes_to_the_Trash_with_it(bool preRestored = false)
    {
        string library = Directory.CreateDirectory(Path.Combine(folder, "Lib")).FullName;
        string release = Path.Combine(folder, "release");
        if (!preRestored)
        {
            File.WriteAllText(Path.Combine(library, "Lib.csproj"), TestProjects.Library());
            File.WriteAllText(Path.Combine(library, "Code.cs"), "class Code\n{\n}\n");
            Restore.Run(Path.Combine(library, "Lib.csproj"));
        }
        File.WriteAllText(Path.Combine(library, "Directory.Build.targets"), Holding(release));
        MainWindow window = new() { Width = 1200, Height = 800 };
        window.Show();
        window.OpenFolder(folder);
        try
        {
            // Pumped, not settled: the language server's load waits for the design-time build.
            Ui.PumpUntil(() => File.Exists(Path.Combine(library, "held")), "Lib's design-time build to be held", TimeSpan.FromMinutes(2));
            string code = PathNames.Canonical(Path.Combine(library, "Code.cs"));
            window.OpenFile(code);
            window.Confirm = (_, _, _) => Task.FromResult(true);
            Task<bool> deleting = window.DeleteAsync(PathNames.Canonical(library));
            Ui.PumpUntil(() => deleting.IsCompleted || window.Status?.StartsWith("Waiting for the design-time build of Lib", StringComparison.Ordinal) == true,
                "the delete to wait for Lib's design-time build");
            Assert.False(deleting.IsCompleted, $"The delete of Lib did not wait for its design-time build: {window.Status}");
            window.EditorArea.CodeEditor.Focus();
            window.KeyTextInput("// typed while it waited ");
            Assert.True(window.EditorArea.Active is { IsModified: true }, "Code.cs took no typing while its folder's delete waited");
            File.WriteAllText(release, "go");
            Assert.True(Ui.AwaitPumped(deleting, "the delete of Lib", TimeSpan.FromMinutes(2)), $"Lib was not deleted: {window.Status}{Holders(window, library)}");
            Assert.Equal("// typed while it waited class Code\n{\n}\n", File.ReadAllText(Path.Combine(trash, "Lib", "Code.cs")));
            Assert.Empty(window.EditorArea.Documents);
        }
        finally
        {
            File.WriteAllText(release, "go");
            window.Close();
        }
    }

    /// <summary>A loaded project's folder, whose build output is watched for the C# language server, goes to the Trash, takes a
    /// new name or moves into another folder: what watches inside it lets go first, as Windows moves and deletes no folder
    /// with one inside it watched, and nothing under it is watched once it is gone.</summary>
    private void A_loaded_projects_folder_watched_for_the_language_server_goes_renames_and_moves(string change, bool preRestored = false)
    {
        string library = Directory.CreateDirectory(Path.Combine(folder, "Lib")).FullName;
        if (!preRestored)
        {
            File.WriteAllText(Path.Combine(library, "Lib.csproj"), TestProjects.Library());
            File.WriteAllText(Path.Combine(library, "Code.cs"), "class Code\n{\n}\n");
            Restore.Run(Path.Combine(library, "Lib.csproj"));
        }
        MainWindow window = Ui.OpenFolder(folder);
        string lib = PathNames.Canonical(library);
        Ui.WaitFor(() => window.CSharpService?.Watching?.Watching.Any(w => PathNames.Within(w.Folder, lib)) == true,
            () => $"Lib's build output to be watched for the C# language server, where {string.Join(", ", (window.CSharpService?.Watching?.Watching ?? []).Select(w => w.Folder))} are",
            TimeSpan.FromMinutes(2));
        window.Confirm = (_, _, _) => Task.FromResult(true);
        string models = PathNames.Canonical(Path.Combine(folder, "Models"));
        string? refused = change switch
        {
            "delete" => Ui.Await(window.DeleteAsync(lib), "the delete") ? null : "it was not deleted",
            "rename" => Ui.Await(window.RenameAsync(lib, "Core"), "the rename")?.English,
            _ => Ui.Await(window.PutAsync([lib], models, copy: false), "the move").Count > 0 ? null : "nothing was moved",
        };

        Assert.True(refused is null && !Directory.Exists(lib), $"Lib's {change} was refused: {refused}, the status bar saying {window.Status}{Holders(window, lib)}");
        string went = change switch
        {
            "delete" => Path.Combine(trash, "Lib"),
            "rename" => Path.Combine(folder, "Core"),
            _ => Path.Combine(models, "Lib"),
        };
        Assert.True(File.Exists(Path.Combine(went, "Lib.csproj")), $"Lib's {change} did not take it to {went}: {window.Status}");
        Ui.Settle();
        Assert.DoesNotContain(window.CSharpService?.Watching?.Watching ?? [], w => PathNames.Within(w.Folder, lib));
        window.Close();
    }

    /// <summary>A loaded project's folder renamed as the C# language server answers the window's question of whether its
    /// generators ran, which reads each document the projects' builds wrote, waits for the answer, and the question asked
    /// meanwhile reads nothing under the folder: on Windows a folder with a file under it open does not move. The answer is
    /// held, as a busy machine holds it.</summary>
    private void A_loaded_projects_folder_renamed_as_the_generators_question_is_answered_waits_for_the_answer_and_one_asked_meanwhile_reads_nothing_there(bool preRestored = false)
    {
        string library = Directory.CreateDirectory(Path.Combine(folder, "Lib")).FullName;
        if (!preRestored)
        {
            File.WriteAllText(Path.Combine(library, "Lib.csproj"), TestProjects.Library());
            File.WriteAllText(Path.Combine(library, "Code.cs"), "class Code\n{\n}\n");
            Restore.Run(Path.Combine(library, "Lib.csproj"));
        }
        MainWindow window = Ui.OpenFolder(folder);
        string lib = PathNames.Canonical(library);
        Ui.WaitFor(() => window.CSharpService?.Watching?.Watching.Any(w => PathNames.Within(w.Folder, lib)) == true,
            () => $"Lib's build output to be watched for the C# language server, where {string.Join(", ", (window.CSharpService?.Watching?.Watching ?? []).Select(w => w.Folder))} are",
            TimeSpan.FromMinutes(2));
        Passenger.Lsp.RoslynSession server = window.CSharpService!.Session!;
        TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task held = server.Server.HoldNextAnswer(Passenger.Lsp.LspMethods.DispatchExtensionMessage, p => AsksGenerators(p) is not null, released.Task);
        Task<Passenger.Roslyn.Extension.GeneratorsRan> asked = server.GeneratorsRunAsync();
        window.Confirm = (_, _, _) => Task.FromResult(true);
        Task<string?> renaming;
        string? passed = null;
        try
        {
            // Pumped, not settled: the answer held holds the IDE's quiet.
            Ui.PumpUntil(() => held.IsCompleted, "the generators' question to be answered and its answer held", TimeSpan.FromMinutes(1));
            renaming = EnglishOf(window.RenameAsync(lib, "Core"));
            Ui.PumpUntil(() => renaming.IsCompleted || window.Status?.StartsWith("Waiting for the design-time build of Lib", StringComparison.Ordinal) == true,
                "the rename to wait for the generators' answer");
            Assert.False(renaming.IsCompleted, $"Lib was renamed while the generators' question, which reads its builds' documents, was still to be answered: {window.Status}");
            Task told = server.Server.HoldNext(Passenger.Lsp.LspMethods.DispatchExtensionMessage, p => (passed ??= AsksGenerators(p)) is not null, Task.CompletedTask);
            Ui.AwaitPumped(server.GeneratorsRunAsync(), "the generators' question asked as the rename waits", TimeSpan.FromMinutes(1));
            Assert.True(told.IsCompleted, "The generators' question asked as the rename waits was never sent");
        }
        finally
        {
            released.TrySetResult();
        }
        Assert.True(passed is not null && System.Text.Json.JsonSerializer.Deserialize<Passenger.Roslyn.Extension.GeneratorsAsked>(passed)?.Passing.Any(f => PathNames.Same(f, lib)) == true,
            $"The generators' question asked as Lib's rename waited did not pass over Lib, so it may read there as Lib moves: {passed}");
        Ui.AwaitPumped(asked, "the generators' question held");
        string? refused = Ui.AwaitPumped(renaming, "the rename", TimeSpan.FromMinutes(1));
        Assert.True(refused is null && File.Exists(Path.Combine(folder, "Core", "Lib.csproj")), $"Lib's rename did not take it to Core: {refused ?? window.Status}{Holders(window, lib)}");
        window.Close();
    }

    /// <summary>A loaded project's folder renamed as the C# language server loads the project again, which reads each of its
    /// C# files and its assets file, waits for that load to end, then goes: on Windows a folder with a file under it open
    /// does not move. The load's end is held, as a busy machine holds it.</summary>
    private void A_loaded_projects_folder_renamed_as_the_language_server_loads_it_again_waits_for_that_load_to_end(bool preRestored = false)
    {
        string library = Directory.CreateDirectory(Path.Combine(folder, "Lib")).FullName;
        if (!preRestored)
        {
            File.WriteAllText(Path.Combine(library, "Lib.csproj"), TestProjects.Library());
            File.WriteAllText(Path.Combine(library, "Code.cs"), "class Code\n{\n}\n");
            Restore.Run(Path.Combine(library, "Lib.csproj"));
        }
        MainWindow window = Ui.OpenFolder(folder);
        string lib = PathNames.Canonical(library);
        string project = Path.Combine(lib, "Lib.csproj");
        Ui.WaitFor(() => window.CSharpService?.Session is { IsLoaded: true, Fed: true }, () => $"Lib to load ({window.CSharpService?.State})", TimeSpan.FromMinutes(2));
        Passenger.Lsp.RoslynSession server = window.CSharpService!.Session!;
        TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task held = server.HoldLoadEnd(project, released.Task);
        window.CSharpService.Reload([project]);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        Task<string?> renaming;
        try
        {
            Ui.PumpUntil(() => held.IsCompleted, "Lib's load again to end and its end held", TimeSpan.FromMinutes(1));
            // What the window does as the load ends (its generators asked again) is over first: only the load is left to wait for.
            Ui.Settle();
            renaming = EnglishOf(window.RenameAsync(lib, "Core"));
            Ui.PumpUntil(() => renaming.IsCompleted || window.Status?.StartsWith("Waiting for the design-time build of Lib", StringComparison.Ordinal) == true,
                "the rename to wait for Lib's load");
            Assert.False(renaming.IsCompleted, $"Lib was renamed while the language server's load of it, which reads its files, was still under way: {window.Status}");
        }
        finally
        {
            released.TrySetResult();
        }
        string? refused = Ui.AwaitPumped(renaming, "the rename", TimeSpan.FromMinutes(1));
        Assert.True(refused is null && File.Exists(Path.Combine(folder, "Core", "Lib.csproj")), $"Lib's rename did not take it to Core: {refused ?? window.Status}{Holders(window, lib)}");
        window.Close();
    }

    /// <summary>The message of a request to the extension asking whether the generators ran, or null for another request.</summary>
    private static string? AsksGenerators(object parameters) =>
        parameters is Passenger.Lsp.RoslynExtension.DispatchWorkspaceMessageParams { MessageName: Passenger.Roslyn.Extension.Handlers.GeneratorsRun } ask ? ask.Message : null;

    /// <summary>A project's folder renamed, or moved into another folder, while its design-time build runs waits for the build
    /// to end, as a delete does: the build, still writing its obj/, would make the folder again where it was, and on Windows
    /// the folder it works in would not move.</summary>
    private void A_folders_rename_or_move_waits_for_the_design_time_build_of_its_project_to_end(bool move, bool preRestored = false)
    {
        string library = Directory.CreateDirectory(Path.Combine(folder, "Lib")).FullName;
        string release = Path.Combine(folder, "release");
        if (!preRestored)
        {
            File.WriteAllText(Path.Combine(library, "Lib.csproj"), TestProjects.Library());
            File.WriteAllText(Path.Combine(library, "Code.cs"), "class Code\n{\n}\n");
            Restore.Run(Path.Combine(library, "Lib.csproj"));
        }
        File.WriteAllText(Path.Combine(library, "Directory.Build.targets"), Holding(release));
        MainWindow window = new() { Width = 1200, Height = 800 };
        window.Show();
        window.OpenFolder(folder);
        string change = move ? "move" : "rename";
        try
        {
            // Pumped, not settled: the language server's load waits for the design-time build.
            Ui.PumpUntil(() => File.Exists(Path.Combine(library, "held")), "Lib's design-time build to be held", TimeSpan.FromMinutes(2));
            string lib = PathNames.Canonical(library);
            string models = PathNames.Canonical(Path.Combine(folder, "Models"));
            Task<string?> changing = move ? Moved(window.PutAsync([lib], models, copy: false)) : EnglishOf(window.RenameAsync(lib, "Core"));
            string went = move ? Path.Combine(models, "Lib") : Path.Combine(folder, "Core");
            Ui.PumpUntil(() => changing.IsCompleted || window.Status?.StartsWith("Waiting for the design-time build of Lib", StringComparison.Ordinal) == true,
                $"the {change} to wait for Lib's design-time build");
            Assert.False(changing.IsCompleted, $"The {change} of Lib did not wait for its design-time build, which still writes its obj/: {window.Status}");

            File.WriteAllText(release, "go");
            string? refused = Ui.AwaitPumped(changing, $"the {change} of Lib", TimeSpan.FromMinutes(2));
            Assert.True(refused is null && File.Exists(Path.Combine(went, "Lib.csproj")),
                $"Lib's {change} did not take it to {went}: {refused ?? "it said it did"}, the status bar saying {window.Status}{Holders(window, library)}");
            Assert.False(Directory.Exists(library), $"Lib is there again after its {change}, holding [{string.Join(", ", Left(library))}]: its design-time build wrote where it had been");
        }
        finally
        {
            File.WriteAllText(release, "go");
            window.Close();
        }
    }

    /// <summary>A project's folder renamed or deleted while its design-time build runs, the C# language server waiting for
    /// that build, goes before the server is told the project: telling it looks at the project's files, and the server then
    /// reads them, as the build lands, and on Windows a folder with a file under it open does not move. The project's file
    /// is shown, so the server asks for it first.</summary>
    private void A_projects_folder_renamed_or_deleted_as_its_design_time_build_lands_goes_before_the_language_server_is_told_the_project(bool delete, bool preRestored = false)
    {
        string library = Directory.CreateDirectory(Path.Combine(folder, "Lib")).FullName;
        string release = Path.Combine(folder, "release");
        if (!preRestored)
        {
            File.WriteAllText(Path.Combine(library, "Lib.csproj"), TestProjects.Library());
            File.WriteAllText(Path.Combine(library, "Code.cs"), "class Code\n{\n}\n");
            Restore.Run(Path.Combine(library, "Lib.csproj"));
        }
        File.WriteAllText(Path.Combine(library, "Directory.Build.targets"), Holding(release));
        string lib = PathNames.Canonical(library);
        string change = delete ? "delete" : "rename";
        MainWindow window = new() { Width = 1200, Height = 800 };
        window.Show();
        window.OpenFolder(folder);
        window.OpenFile(Path.Combine(lib, "Code.cs"));
        ProjectBuilds builds = window.Session.DesignTimeBuilds;
        string project = Path.Combine(lib, "Lib.csproj");
        Task asked = builds.HoldNextAsked(project, Task.CompletedTask);
        try
        {
            // Pumped, not settled: the language server's load waits for the design-time build.
            Ui.PumpUntil(() => File.Exists(Path.Combine(library, "held")), "Lib's design-time build to be held", TimeSpan.FromMinutes(2));
            Assert.True(Ui.Pumped(() => asked.IsCompleted, TimeSpan.FromMinutes(2)),
                $"The language server never asked for Lib's design-time build, {builds.Awaited} awaited{Ui.IdeLogTail()}{Ui.ServerLogTail()}");
            Task<string?>? changing = null;
            bool? toldAfter = null;
            builds.WhileNextLook(project, () => toldAfter = changing?.IsCompleted);
            window.Confirm = (_, _, _) => Task.FromResult(true);
            changing = delete ? Deleted(window, lib) : EnglishOf(window.RenameAsync(lib, "Core"));
            Ui.PumpUntil(() => changing.IsCompleted || window.Status?.StartsWith("Waiting for the design-time build of Lib", StringComparison.Ordinal) == true,
                $"the {change} to wait for Lib's design-time build");
            Assert.False(changing.IsCompleted, $"The {change} of Lib did not wait for its design-time build: {window.Status}");

            File.WriteAllText(release, "go");
            string? refused = Ui.AwaitPumped(changing, $"the {change} of Lib", TimeSpan.FromMinutes(2));
            Assert.True(refused is null && !Directory.Exists(library), $"Lib's {change} was refused: {refused}, the status bar saying {window.Status}{Holders(window, library)}");
            Ui.PumpUntil(() => toldAfter is not null, "the language server to be told Lib", TimeSpan.FromMinutes(1));
            Assert.True(toldAfter, $"The language server was told Lib, its files looked at, as its folder's {change} waited to go: the server then reads them, and on Windows a folder with a file under it open does not move");
        }
        finally
        {
            File.WriteAllText(release, "go");
            window.Close();
        }

        static async Task<string?> Deleted(MainWindow window, string lib) => await window.DeleteAsync(lib) ? null : window.Status;
    }

    /// <summary>On Windows a round of design-time builds is over only once the processes its build session started, MSBuild's
    /// nodes, are gone: a node goes on working in the folder of the project it built last until its process is gone, and a
    /// folder going, which waits for the round that built its project, would not move while one does. Shop's and Lib's builds
    /// are held at once, so one of them runs in a node.</summary>
    [AvaloniaFact]
    public void A_round_of_design_time_builds_is_over_only_once_the_msbuild_nodes_its_session_started_are_gone()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Only Windows keeps a folder a process works in from moving, which the round's end is waited for");
            return;
        }
        SkipUnlessTwoBuildsAtOnce();
        string library = Directory.CreateDirectory(Path.Combine(folder, "Lib")).FullName;
        string releaseLib = Path.Combine(folder, "release-lib");
        string releaseShop = Path.Combine(folder, "release-shop");
        File.WriteAllText(Path.Combine(library, "Lib.csproj"), TestProjects.Library());
        File.WriteAllText(Path.Combine(library, "Code.cs"), "class Code\n{\n}\n");
        File.WriteAllText(Path.Combine(library, "Directory.Build.targets"), Holding(releaseLib));
        File.WriteAllText(Path.Combine(folder, "Directory.Build.targets"), Holding(releaseShop));
        RestoreParallel(Path.Combine(library, "Lib.csproj"), Path.Combine(folder, "Shop.csproj"));
        MainWindow window = new() { Width = 1200, Height = 800 };
        window.Show();
        window.OpenFolder(folder);
        try
        {
            // Pumped, not settled: the language server's load waits for the design-time builds.
            Ui.PumpUntil(() => File.Exists(Path.Combine(library, "held")) && File.Exists(Path.Combine(folder, "held")),
                "Shop's and Lib's design-time builds to be held at once, in one round", TimeSpan.FromMinutes(2));
            int host = Ui.AwaitPumped(Waiting.Apart(() => Passenger.Workspace.ProjectHosts.ForAsync(folder)), "the folder's project host").ProcessId;
            // The round's nodes, held by handles of the test's own so no id is another process's by the time it is asked.
            List<(SafeProcessHandle Process, string Line)> nodes = [];
            foreach ((int child, int parent) in Kernel32.Processes())
            {
                SafeProcessHandle process = Kernel32.OpenProcess(Kernel32.Synchronize | Kernel32.ProcessQueryLimitedInformation, false, (uint)child);
                if (parent == host && !process.IsInvalid)
                {
                    nodes.Add((process, $"{DotnetProcesses.Describe(child)?.CommandLine ?? "a process"} ({child})"));
                }
                else
                {
                    process.Dispose();
                }
            }
            try
            {
                Assert.True(nodes.Count > 0, $"The project host (process {host}) started no process of its own to build Shop and Lib at once, so no node is there to be waited for");
                (IDisposable held, Task over) = window.Session.DesignTimeBuilds.HoldOff([PathNames.Canonical(library)]);
                using (held)
                {
                    File.WriteAllText(releaseLib, "go");
                    File.WriteAllText(releaseShop, "go");
                    Ui.AwaitPumped(over, "the round that builds Lib to be over", TimeSpan.FromMinutes(2));
                    List<string> left = [];
                    foreach ((SafeProcessHandle process, string line) in nodes)
                    {
                        if (Kernel32.WaitForSingleObject(process, 0) != 0)
                        {
                            left.Add(line);
                        }
                    }
                    Assert.True(left.Count == 0, $"The round that built Lib was over while processes its session started still ran, which work in the folder of the project each built last: {string.Join("; ", left)}");
                }
            }
            finally
            {
                nodes.ForEach(n => n.Process.Dispose());
            }
        }
        finally
        {
            File.WriteAllText(releaseLib, "go");
            File.WriteAllText(releaseShop, "go");
            window.Close();
        }
    }

    /// <summary>A folder let go of for a move or a delete holds off evaluating the projects that reach it, here Shop, whose
    /// wildcards walk Models though no project lies there, until let go, the round under way waited for: a round reads
    /// what each project's evaluation read and evaluates in the project host, and on Windows a folder with a file or folder
    /// under it open does not move.</summary>
    private void A_folder_let_go_of_holds_off_evaluating_the_projects_whose_wildcards_walk_it_until_let_go()
    {
        File.WriteAllText(Path.Combine(folder, "Models", "Order.cs"), "class Order { }\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        ProjectModels evaluations = window.Session.Models;
        string models = PathNames.Canonical(Path.Combine(folder, "Models"));
        string shop = PathNames.Canonical(Path.Combine(folder, "Shop.csproj"));
        TaskCompletionSource evaluating = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task reached = evaluations.HoldEvaluation(shop, evaluating.Task);
        File.WriteAllText(Path.Combine(folder, "Extra.cs"), "class Extra { }\n");
        window.Session.Evaluate();
        Ui.PumpUntil(() => reached.IsCompleted, "Shop's evaluation, its wildcards taking in Extra.cs, to begin");
        (IDisposable held, Task evaluated) = evaluations.HoldOff([models]);
        int before;
        try
        {
            Assert.False(evaluated.IsCompleted, "Models was let go of while Shop's evaluation, whose wildcards walk Models, was still under way");
            evaluating.SetResult();
            Ui.AwaitPumped(evaluated, "the round evaluating Shop to end");
            before = evaluations.Rounds;
            File.WriteAllText(Path.Combine(folder, "More.cs"), "class More { }\n");
            window.Session.Evaluate();
            Ui.Settle();
            Assert.True(evaluations.Rounds == before, $"A round began, looking at Shop, whose wildcards walk Models, while Models was let go of ({evaluations.Rounds - before} begun)");
        }
        finally
        {
            evaluating.TrySetResult();
            held.Dispose();
        }
        Ui.WaitFor(() => evaluations.Rounds > before, "the round held off to begin once Models was let go of");
        window.Close();
    }

    /// <summary>On Windows a folder some program works in will not go to the Trash, and the refusal names that program, so
    /// the person knows what holds it.</summary>
    private void A_folder_a_program_works_in_is_refused_on_Windows_naming_the_program()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows keeps a folder a program works in from going");
        string library = PathNames.Canonical(Directory.CreateDirectory(Path.Combine(folder, "Lib")).FullName);
        File.WriteAllText(Path.Combine(library, "Notes.txt"), "kept\n");
        string shell = Programs.OnPath("powershell.exe") ?? throw new InvalidOperationException("Windows has no powershell.exe on its PATH");
        MainWindow window = Open();
        window.Confirm = (_, _, _) => Task.FromResult(true);
        string started = Path.Combine(folder, "started");
        using System.Diagnostics.Process working = ChildProcesses.Start(ChildProcesses.Command(shell,
            ["-NoProfile", "-Command", $"Set-Content -Path '{started}' -Value started; Start-Sleep -Seconds 120"], library));
        try
        {
            Ui.WaitFor(() => File.Exists(started), "powershell to start, working in Lib");
            Assert.False(Ui.Await(window.DeleteAsync(library), "the delete"), $"Lib went to the Trash while powershell worked in it: {window.Status}");
            Assert.True(window.Status?.Contains($"Held by powershell (process {working.Id})", StringComparison.Ordinal) == true,
                $"The refusal does not name powershell, which works in Lib, so the person cannot tell what to close: {window.Status}");
            Assert.True(File.Exists(Path.Combine(library, "Notes.txt")), "Lib lost its file although the delete was refused");
        }
        finally
        {
            ChildProcesses.Kill(working);
        }
        window.Close();
    }

    /// <summary>On Windows a folder with a file under it some program holds open will not take a new name or move, and the
    /// refusal names that program and the file, so the person knows what to close.</summary>
    private void A_folder_whose_file_a_program_holds_is_refused_on_Windows_naming_the_program_and_the_file(string change)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows keeps a folder with a file under it held open from moving");
        string library = PathNames.Canonical(Directory.CreateDirectory(Path.Combine(folder, "Lib")).FullName);
        string held = Path.Combine(Directory.CreateDirectory(Path.Combine(library, "obj")).FullName, "held.txt");
        File.WriteAllText(held, "held\n");
        string shell = Programs.OnPath("powershell.exe") ?? throw new InvalidOperationException("Windows has no powershell.exe on its PATH");
        MainWindow window = Open();
        string started = Path.Combine(folder, "started");
        using System.Diagnostics.Process holding = ChildProcesses.Start(ChildProcesses.Command(shell,
            ["-NoProfile", "-Command", $"$held = [IO.File]::Open('{held}', 'Open', 'Read', 'ReadWrite, Delete'); Set-Content -Path '{started}' -Value started; Start-Sleep -Seconds 120"], folder));
        try
        {
            Ui.WaitFor(() => File.Exists(started), "powershell to start, holding Lib/obj/held.txt open");
            string models = PathNames.Canonical(Path.Combine(folder, "Models"));
            string? refused = change == "rename" ? Ui.Await(window.RenameAsync(library, "Core"), "the rename")?.English
                : Ui.Await(window.PutAsync([library], models, copy: false), "the move").Count > 0 ? null : window.Status;
            Assert.True(refused?.Contains($"Held by powershell (process {holding.Id}: {Path.Join("obj", "held.txt")})", StringComparison.Ordinal) == true,
                $"The {change}'s refusal does not name powershell and the file it holds under Lib, so the person cannot tell what to close: {refused ?? "it went"}");
            Assert.True(File.Exists(Path.Combine(library, "obj", "held.txt")), $"Lib is not where it was although its {change} was refused");
        }
        finally
        {
            ChildProcesses.Kill(holding);
        }
        window.Close();
    }

    /// <summary>Skips a test that holds Shop's and Lib's design-time builds at once: the project host gives MSBuild half the
    /// processors, and builds two projects at once only on two nodes; on fewer, one's hold keeps the other from starting
    /// until its Exec runs out.</summary>
    private static void SkipUnlessTwoBuildsAtOnce() => Assert.SkipWhen(Environment.ProcessorCount / 2 < 2,
        $"The project host builds two projects at once only on two MSBuild nodes, half of four processors, and this machine has {Environment.ProcessorCount}");

    /// <summary>A Directory.Build.targets holding the design-time builds of the projects below it before CoreCompile, each
    /// writing held into its project's folder, until <paramref name="release"/> is there.</summary>
    private static string Holding(string release) => $$"""
        <Project>
          <Target Name="Hold" BeforeTargets="CoreCompile" Condition="'$(DesignTimeBuild)' == 'true' And !Exists('{{release}}')">
            <Exec Condition="'$(OS)' == 'Windows_NT'" Timeout="120000" Command="powershell -NoProfile -Command &quot;Set-Content -Path held -Value held; while (-not (Test-Path '{{release}}')) { Start-Sleep -Milliseconds 100 }&quot;" />
            <Exec Condition="'$(OS)' != 'Windows_NT'" Timeout="120000" Command="echo held &gt; held; while [ ! -f '{{release}}' ]; do sleep 0.1; done" />
          </Target>
        </Project>
        """;

    /// <summary>What may hold a folder that would not go or move, for a failure to name: the folders under it watched for the
    /// C# language server, and on Windows the programs holding it, or a file or folder under it, open as the failure is said
    /// (<see cref="FileHolders.Within"/>); the refusal itself names those holding it as it was refused.</summary>
    private static string Holders(MainWindow window, string folder)
    {
        string[] watched = [.. (window.CSharpService?.Watching?.Watching ?? []).Select(w => w.Folder).Where(w => PathNames.Within(w, folder))];
        string[] open = [.. FileHolders.Within(folder).Select(held => $"{(held.Process == Environment.ProcessId ? FileHolders.Itself
            : DotnetProcesses.Describe(held.Process)?.Program ?? "a program")} (process {held.Process}) holding [{string.Join(", ", held.Paths)}]")];
        return $". Watched for the C# language server under it: [{string.Join(", ", watched)}]; held open now: [{string.Join("; ", open)}]";
    }
}
