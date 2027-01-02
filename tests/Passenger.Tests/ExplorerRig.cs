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

/// <summary>What the classes of the Explorer's file operations share: a folder of the test's own with a project in it,
/// a Trash that is a folder of the test's too, and a window taken from one folder to the next.</summary>
public abstract class ExplorerRig : IDisposable
{
    private protected readonly string folder;
    private protected readonly string trash = TestFolders.Create("trash-");
    private protected readonly List<string> extraFolders = [];

    /// <param name="initialized">Whether the folder holds its project already.</param>
    private protected ExplorerRig(string folder, bool initialized)
    {
        this.folder = folder;
        if (!initialized)
        {
            File.WriteAllText(Path.Combine(folder, "Shop.csproj"), TestProjects.Library());
            Directory.CreateDirectory(Path.Combine(folder, "Models"));
        }
        Trash.Folder = trash;
    }

    private protected MainWindow OpenOrSwitch(ref MainWindow? shared, string? targetFolder = null, bool setTrash = true)
    {
        string target = targetFolder ?? folder;
        if (setTrash)
        {
            Trash.Folder = trash;
        }
        if (shared is null)
        {
            shared = Ui.OpenFolder(target, languageServer: false);
            if (shared.WorkspaceModel?.ProjectFile is not null)
            {
                shared.ExplorerView.ShowView(ExplorerViewKind.Files);
                Ui.Settle();
            }
            return shared;
        }
        MainWindow window = shared;
        window.Autosaves = true;
        Ui.ResetPrompts(window);
        foreach (OpenDocument open in window.EditorArea.Documents.ToList())
        {
            window.EditorArea.CloseDeleted(open);
        }
        window.EditorArea.CloseAll();
        Ui.SwitchFolder(window, target, "the next Explorer folder to open");
        if (window.WorkspaceModel?.ProjectFile is not null)
        {
            window.ExplorerView.ShowView(ExplorerViewKind.Files);
        }
        Ui.Settle();
        return window;
    }

    private protected static void DisposeAll(IEnumerable<ExplorerRig> created)
    {
        foreach (ExplorerRig instance in created)
        {
            instance.Dispose();
        }
    }

    public void Dispose()
    {
        Trash.Folder = null;
        if (OperatingSystem.IsLinux())
        {
            FreedesktopTrash.Home = null;
            OtherDrive.Forget(folder);
        }
        TestFolders.Delete(folder);
        TestFolders.Delete(trash);
        foreach (string extra in extraFolders)
        {
            TestFolders.Delete(extra);
        }
    }

    /// <summary>Whether a project's evaluation holds a file.</summary>
    private protected static bool Holds(MainWindow window, string file) => window.Projects.Any(p => p.Evaluated?.Items.Any(i => PathNames.Same(i.Path, file)) == true);

    /// <summary>A file's row, opened to and chosen in the Explorer by its name in the folder.</summary>
    private protected ExplorerNode Row(MainWindow window, string name)
    {
        string path = PathNames.Canonical(Path.Combine(folder, name));
        window.ExplorerView.Reveal(path);
        Ui.Settle();
        return window.ExplorerView.Tree.Rows.FirstOrDefault(r => r.Path == path) ?? throw new InvalidOperationException($"The Explorer shows no row for {name}");
    }

    /// <summary>Clicks a row with the system's command key held, the key for choosing another row (Cmd on macOS, Ctrl
    /// elsewhere), failing unless it is then chosen with those before.</summary>
    private protected static void AlsoChoose(MainWindow window, ExplorerNode row)
    {
        int before = window.ExplorerView.SelectedNodes.Count;
        Ui.Click(Ui.Row(window.ExplorerView, row), modifiers: (RawInputModifiers)Keystroke.Command);
        Assert.True(window.ExplorerView.SelectedNodes.Count == before + 1 && window.ExplorerView.SelectedNodes.Contains(row),
            $"A click on {row.Name} with the key for choosing another held left [{string.Join(", ", window.ExplorerView.SelectedNodes.Select(n => n.Name))}] chosen");
    }

    /// <summary>The folder open: in the Files view this class is about where it holds Shop.csproj alone, which opens it as
    /// Shop, else as it opens, a solution's in the Solution view.</summary>
    private protected MainWindow Open()
    {
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        if (window.WorkspaceModel?.ProjectFile is not null)
        {
            window.ExplorerView.ShowView(ExplorerViewKind.Files);
            Ui.Settle();
        }
        return window;
    }

    /// <summary>Agrees to every question the window asks, keeping what each asked in order.</summary>
    private protected static List<string> Questions(MainWindow window)
    {
        List<string> asked = [];
        window.Confirm = (_, text, _) =>
        {
            asked.Add(text);
            return Task.FromResult(true);
        };
        return asked;
    }

    /// <summary>Agrees to every question the window asks, keeping their titles in order.</summary>
    private protected static List<string> Answer(MainWindow window)
    {
        List<string> asked = [];
        window.Confirm = (title, _, _) =>
        {
            asked.Add(title);
            return Task.FromResult(true);
        };
        return asked;
    }

    /// <summary>A move's refusal, as the status bar says it, or null once it put what it moved.</summary>
    private protected static async Task<string?> Moved(Task<IReadOnlyList<string>> moving) => (await moving).Count > 0 ? null : "nothing was moved";

    /// <summary>What a rename or a change came to, in English.</summary>
    private protected static async Task<string?> EnglishOf(Task<Words?> said) => (await said)?.English;

    /// <summary>What a folder holds, by its paths inside it, for a failure to name.</summary>
    private protected static IEnumerable<string> Left(string path) =>
        Directory.Exists(path) ? Directory.EnumerateFileSystemEntries(path, "*", SearchOption.AllDirectories).Select(p => Path.GetRelativePath(path, p)) : [];

    /// <summary>Whether the status bar says the work ended, as it does or with why it could not.</summary>
    private protected static bool Finished(MainWindow window, string done) =>
        window.Status is { } status && (status.StartsWith(done, StringComparison.Ordinal) || status.Contains("could not", StringComparison.Ordinal));
}
