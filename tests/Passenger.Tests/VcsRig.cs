using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Editors;
using Passenger.App.Explorer;
using Passenger.App.History;
using Passenger.App.ToolWindows;
using Passenger.App.Vcs;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.Tests;

/// <summary>What the classes of Git over a real working tree share: a repository of the test's own holding Shop.cs,
/// copied from one made once a run, a Trash of its own, a window taken from one step's repository to the next, and what
/// the window shows of it.</summary>
public abstract class VcsRig : IDisposable
{
    private protected const string Original = "class Shop\n{\n    int count;\n\n    void Add() { count++; }\n}\n";
    private protected static readonly Lock TemplateGate = new();
    private protected static string? templateFolder;
    private protected readonly string folder = TestFolders.Create("git-");
    private protected readonly string trash = TestFolders.Create("trash-");

    private protected VcsRig()
    {
        TestFolders.Prepare(() => CopyDirectory(TemplateFolder(), folder), folder);
        Trash.Folder = trash;
    }

    public void Dispose()
    {
        Trash.Folder = null;
        TestFolders.Delete(folder);
        TestFolders.Delete(trash);
    }

    /// <summary>A window shared across compatible steps, closed before any step's folder is deleted.</summary>
    private protected abstract class SharedScope(MainWindow? initial) : IDisposable
    {
        public MainWindow? Window { get; set; } = initial;

        public abstract void Dispose();
    }

    /// <summary>Holds one window shared across compatible steps, closing it before deleting any step's folder.</summary>
    /// <typeparam name="TTests">The class whose steps share it, each on an instance of its own.</typeparam>
    private protected sealed class SharedScope<TTests>(MainWindow? initial = null) : SharedScope(initial)
        where TTests : VcsRig, new()
    {
        private readonly List<TTests> created = [];

        public void Step(string name, Action<TTests> run) =>
            Flow.Step(name, () =>
            {
                TTests instance = new();
                created.Add(instance);
                run(instance);
            });

        public override void Dispose()
        {
            Window?.Close();
            Window = null;
            foreach (TTests instance in created)
            {
                instance.Dispose();
            }
        }
    }

    private protected MainWindow OpenOrSwitch(SharedScope scope, bool openShop = true) =>
        OpenOrSwitchFolder(scope, folder, openShop);

    private protected MainWindow OpenOrSwitchFolder(SharedScope scope, string path, bool openShop)
    {
        Trash.Folder = trash;
        MainWindow? shared = scope.Window;
        if (shared is null)
        {
            shared = Ui.OpenFolder(path, languageServer: false);
            scope.Window = shared;
        }
        else
        {
            foreach (Window owned in shared.OwnedWindows.ToList())
            {
                owned.Close();
            }
            if (shared.IsPopupOpen)
            {
                Ui.Press(shared, "ESCAPE");
            }
            shared.Autosaves = true;
            Ui.ResetPrompts(shared);
            shared.ApplySettings(new Passenger.App.Settings.AppSettings());
            shared.EditorArea.SaveAll();
            shared.EditorArea.CloseAll();
            shared.CommitView.Amend = false;
            shared.CommitView.Message = string.Empty;
            shared.CommitView.MovesFirst = true;
            shared.CommitView.MovesMessage = string.Empty;
            if (shared.CommitView.ShowsStashes)
            {
                shared.CommitView.ShowStashes(false);
            }
            shared.GitLog.FilterText = string.Empty;
            shared.DockHost.Hide(ToolWindowIds.Commit);
            shared.DockHost.Hide(ToolWindowIds.Git);
            shared.DockHost.Show(ToolWindowIds.Explorer);
            Ui.SwitchFolder(shared, path, "the next repository folder to open");
        }
        if (openShop)
        {
            shared.OpenFile(Path.Combine(path, "Shop.cs"));
            Ui.Settle();
        }
        return shared;
    }

    private protected const string Notes = "one\ntwo\nthree\nfour\nfive\nsix\nseven\neight\nnine\nten\n";

    private protected static Avalonia.Media.Color Modified() =>
        Avalonia.Controls.ResourceNodeExtensions.TryFindResource(Avalonia.Application.Current!, TokenKeys.Vcs_Modified, Avalonia.Styling.ThemeVariant.Dark, out object? brush) && brush is Avalonia.Media.ISolidColorBrush solid
            ? solid.Color
            : throw new InvalidOperationException("The theme has no modified bar's colour");

    /// <summary>The Explorer's row of a path, revealed.</summary>
    private protected static Passenger.App.Explorer.ExplorerNode Row(MainWindow window, string path)
    {
        window.ExplorerView.Reveal(path);
        Ui.Settle();
        return window.ExplorerView.Tree.Rows.FirstOrDefault(r => r.Path is { } at && PathNames.Same(at, path))
            ?? throw new InvalidOperationException($"The Explorer shows no row of {path}: [{string.Join(", ", window.ExplorerView.Tree.Rows.Select(r => r.Name))}]");
    }

    /// <summary>A path as the hook's shell and git's configuration take it on every system.</summary>
    private protected static string Unix(string path) => path.Replace('\\', '/');

    private protected static Avalonia.Controls.ListBox Find(Avalonia.Controls.Control view, object rows) =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view).OfType<Avalonia.Controls.ListBox>().First(l => ReferenceEquals(l.ItemsSource, rows));

    private protected MainWindow Open()
    {
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.OpenFile(Path.Combine(folder, "Shop.cs"));
        Ui.Settle();
        return window;
    }

    private protected static IReadOnlyList<ChangeMark> Marks(MainWindow window) => window.EditorArea.Active?.ChangeMarks ?? [];

    private protected static string Text(MainWindow window) => window.EditorArea.Active!.Text.Snapshot.ToString();

    private protected string Git(params string[] arguments) => TestGit.Run(folder, arguments);

    /// <summary>The base Shop.cs repository made once per run and copied into each instance's folder.</summary>
    private protected static string TemplateFolder()
    {
        lock (TemplateGate)
        {
            if (templateFolder is not null && Directory.Exists(templateFolder))
            {
                return templateFolder;
            }
            string made = TestFolders.Unowned("git-template-");
            TestFolders.Prepare(() =>
            {
                File.WriteAllText(Path.Combine(made, "Shop.cs"), Original);
                TestGit.Init(made);
            }, made);
            templateFolder = made;
            return made;
        }
    }

    private protected static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (string file in Directory.EnumerateFiles(source))
        {
            if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
            {
                continue;
            }
            string destination = Path.Combine(target, Path.GetFileName(file));
            File.Copy(file, destination, overwrite: true);
            if (OperatingSystem.IsWindows() && (File.GetAttributes(destination) & FileAttributes.ReadOnly) != 0)
            {
                File.SetAttributes(destination, FileAttributes.Normal);
            }
        }
        foreach (string directory in Directory.EnumerateDirectories(source))
        {
            if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            {
                continue;
            }
            CopyDirectory(directory, Path.Combine(target, Path.GetFileName(directory)));
        }
    }

    private protected static CommitFolder Folder(CommitView commit, string name) => commit.Rows.OfType<CommitFolder>().Single(f => f.Name == name);

    /// <summary>The words a file's row of the Commit window shows: its name, its letter and its folder.</summary>
    private protected static string Words(ListBox list, CommitView commit, string name) => string.Join(" ",
        Ui.Row(list, commit.Rows.OfType<CommitRow>().Single(r => r.Change.Name == name)).GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsVisible).Select(t => t.Text));

    private protected MainWindow OpenWithState(string state)
    {
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false, StateFolder = state };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(folder);
        Ui.Settle();
        window.Perform(AppActions.ShowCommit);
        return window;
    }

    /// <summary>What a commit changed as git shows it, renames found.</summary>
    private protected string[] Shown(string commit) =>
        [.. Git("show", "--name-status", "--format=", "-M", commit).Split('\n', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal)];

    private protected static string Listed(MainWindow window) => string.Join(", ", window.Vcs.Changes.Select(c => $"{c.Name} ({c.Kind})"));
}
