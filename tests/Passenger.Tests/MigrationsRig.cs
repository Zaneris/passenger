using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Migrations;

namespace Passenger.Tests;

/// <summary>What the classes of the Migrations window's tests share: a window opened on a project of the fixture's, the
/// window's rows, form and fixes, and what each command came to.</summary>
public abstract class MigrationsRig : IClassFixture<MigrationsFixture>
{
    /// <summary>The longest a build and a dotnet ef command take together on a developer's machine, scaled by the run.</summary>
    private protected static readonly TimeSpan Slow = TimeSpan.FromMinutes(2);

    /// <summary>What the Migrations window holds, for a wait's words: what it said, what it runs, its gaps, rows and choice, and
    /// what the project hosts were asked.</summary>
    private protected static string Held(MainWindow window) => $"status: {window.Status}; under way: {window.Migrations.Busy?.Shown}; gaps: {Gaps(window)}; "
        + $"rows: [{string.Join(", ", Rows(window))}], {window.MigrationsView.Chosen?.Name ?? "none"} chosen; hosts: {Passenger.Workspace.ProjectHosts.Unanswered()}";

    /// <summary>What a dialog says, without the places its long names may break at.</summary>
    private protected static string Words(Window dialog) =>
        string.Join(' ', dialog.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)).Replace("\u200B", string.Empty, StringComparison.Ordinal);

    /// <summary>A statement run on a SQLite file, and what it answers first.</summary>
    private protected static object? Sql(string file, string statement)
    {
        using Microsoft.Data.Sqlite.SqliteConnection connection = new($"Data Source={file};Pooling=False");
        connection.Open();
        using Microsoft.Data.Sqlite.SqliteCommand command = connection.CreateCommand();
        command.CommandText = statement;
        return command.ExecuteScalar();
    }

    private protected static void Write(string file, string text) => File.WriteAllText(file, text);

    private protected static string Names(IEnumerable<Passenger.Workspace.ProjectModel> projects) => string.Join(", ", projects.Select(p => p.Name));

    /// <summary>A shop whose ShopContext no host registers and which has no parameterless constructor, so dotnet ef cannot
    /// make it without a design-time factory.</summary>
    internal const string Unregistered = """
        using Microsoft.EntityFrameworkCore;

        using ShopContext context = new(new DbContextOptionsBuilder<ShopContext>().UseSqlite("Data Source=shop.db").Options);
        Console.WriteLine(context.Products.Count());

        public sealed class Product
        {
            public int Id { get; set; }
            public string Name { get; set; } = "";
        }

        public sealed class ShopContext(DbContextOptions<ShopContext> options) : DbContext(options)
        {
            public DbSet<Product> Products => Set<Product>();
        }

        """;

    /// <summary>The environments a chooser offers, as its rows say them.</summary>
    private protected static string Offered(ComboBox chooser) =>
        string.Join(", ", chooser.Items.OfType<EfEnvironment>().Select(e => e.Note is { } note ? $"{e.Name} ({note})" : e.Name));

    /// <summary>An editable drop-down's list opened by a click on its glyph, beside its field, as a person opens it.</summary>
    private protected static void Open(ComboBox chooser)
    {
        Ui.Click(chooser, new Avalonia.Point(chooser.Bounds.Width - 12, chooser.Bounds.Height / 2));
        Ui.WaitFor(() => chooser.IsDropDownOpen, "the environments' list to open");
    }

    /// <summary>A window that keeps its state in a folder of its own, on the folder given.</summary>
    private protected static MainWindow Keeping(string settings, string folder)
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = false };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(folder);
        Ui.Settle();
        return window;
    }

    private protected const string Sqlite = "Microsoft.EntityFrameworkCore.Sqlite";
    private protected const string Design = "Microsoft.EntityFrameworkCore.Design";

    /// <summary>The NuGet window shown, a package found and chosen, and a version picked in its picker as a person picks it.</summary>
    private protected static Passenger.App.ToolWindows.NuGetView Chosen(MainWindow window, string id, string version)
    {
        window.ShowToolWindow(ToolWindowIds.NuGet);
        Passenger.App.ToolWindows.NuGetView nuget = window.NuGet;
        nuget.Query = id;
        Task searched = nuget.RefreshAsync();
        Ui.Landed(() => searched.IsCompleted && nuget.Selected?.Id == id && nuget.Versions.Contains(version),
            $"{id} found and chosen, {version} among its versions [{string.Join(", ", nuget.Versions)}] ({nuget.Status})");
        NuGetTests.Choose(nuget, version);
        return nuget;
    }

    /// <summary>The button the NuGet window offers on the shop's line for the version chosen.</summary>
    private protected static Button Offered(Passenger.App.ToolWindows.NuGetView nuget, string label) => NuGetTests.Action(nuget, "Shop", label)
        ?? throw new Xunit.Sdk.XunitException($"The NuGet window offers no {label} on Shop's line for {nuget.ChosenVersion}");

    /// <summary>Undo from the Solution view, a row chosen there, its question answered yes: the last command taken back;
    /// <paramref name="opened"/> says where the files open in editors were opened from.</summary>
    internal static void UndoFromExplorer(MainWindow window, string path, Func<string>? opened = null)
    {
        List<string> asked = [];
        window.Confirm = (_, question, _) =>
        {
            asked.Add(question);
            return Task.FromResult(true);
        };
        window.ExplorerView.Reveal(path);
        Ui.Settle();
        Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Name.StartsWith(Path.GetFileNameWithoutExtension(path), StringComparison.Ordinal)));
        string? next = window.EditorArea.Commands.ToUndo(null)?.Name.English;
        string open = string.Join(", ", window.EditorArea.Documents.Select(d => Path.GetFileName(d.Path)));
        string? active = window.EditorArea.Active?.Path is { } shown ? Path.GetFileName(shown) : null;
        string? focused = window.FocusManager?.GetFocusedElement()?.GetType().Name;
        Ui.Run(window, Passenger.Editor.EditorActions.Undo);
        Assert.True(asked.Count == 1, $"Undo asked {asked.Count} questions: {string.Join(" | ", asked)} (the command to undo was {next ?? "none"}; "
            + $"open: {open}; active: {active ?? "none"}; the keys with: {focused ?? "nothing"}; the status bar said {window.Status}){(opened is null ? "" : $"\n{opened()}")}");
    }

    /// <summary>Add Migration… from the window's button, its question waited for.</summary>
    private protected static AddMigrationDialog Open(MainWindow window)
    {
        Tool(window, AppActions.AddMigration);
        return Asked<AddMigrationDialog>(window, "Add Migration's question");
    }

    /// <summary>The C# files in a folder under a project's, by name, in order.</summary>
    private protected static string[] Files(string project, string folder) =>
        Directory.Exists(Path.Combine(project, folder)) ? [.. Directory.GetFiles(Path.Combine(project, folder), "*.cs").Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)] : [];

    private protected static string Gaps(MainWindow window) => string.Join(" | ", window.MigrationsView.GapsShown);

    private protected static IReadOnlyList<(string Name, bool? Applied)> Rows(MainWindow window) => [.. window.Migrations.Migrations.Select(m => (m.Name, m.Applied))];

    /// <summary>Add Migration… from the window's button, its name typed into its question, waited for until it is listed.</summary>
    private protected static void Add(MainWindow window, string name)
    {
        Tool(window, AppActions.AddMigration);
        Name(window, name);
        Ui.WaitFor(() => window.Migrations.Busy is null && window.Migrations.Migrations.Any(m => m.Name == name), () => $"{name} added and listed ({window.Status})", Slow);
    }

    private protected static void Name(MainWindow window, string name)
    {
        AddMigrationDialog dialog = Asked<AddMigrationDialog>(window, "Add Migration's question");
        dialog.KeyTextInput(name);
        Ui.ClickButton(dialog, "Add");
    }

    /// <summary>A click on one of the Migrations window's tool buttons, by the action it runs, the window shown first: never
    /// its empty state's link, named by the action it offers too.</summary>
    private protected static void Tool(MainWindow window, string action)
    {
        window.ShowToolWindow(ToolWindowIds.Migrations);
        Ui.Settle();
        Button button = window.MigrationsView.GetVisualDescendants().OfType<Button>().Single(b => b.Name == action && !b.Classes.Contains(StyleClasses.Link));
        Ui.Click(button, settle: false);
    }

    private protected static T Asked<T>(MainWindow window, string what, TimeSpan? limit = null)
        where T : Window
    {
        Ui.WaitFor(() => window.OwnedWindows.OfType<T>().Any(d => d.IsVisible), () => $"{what} ({Held(window)})", limit);
        return DialogButtonsTests.Check(window.OwnedWindows.OfType<T>().Single(d => d.IsVisible));
    }
}

/// <summary>The dotnet ef commands the IDE starts on a folder's projects, by their verbs ("migrations list"), and its
/// builds there, each a process a person waits on: what each step of a test ran held to what that step needs.</summary>
internal sealed class EfRuns : IDisposable
{
    private static readonly string[] Verbs = ["migrations", "dbcontext", "database"];
    private readonly List<string> started = [];
    private readonly EventHandler<Passenger.Core.ChildStart> heard;
    private (string Verb, Action Then) awaited;

    public EfRuns(string folder)
    {
        string under = Passenger.Core.PathNames.Canonical(folder);
        heard = (_, child) =>
        {
            if (child.Start is not { } start || !start.ArgumentList.Any(a => a.Contains(under, StringComparison.Ordinal)))
            {
                return;
            }
            List<string> words = [.. start.ArgumentList];
            int verb = words.FindIndex(w => Verbs.Contains(w));
            // The SQL beside the list, which nobody waits on: a command asked for meanwhile stops it.
            if (words.Contains(MigrationsController.ScriptVerb[^1]))
            {
                return;
            }
            string? ran = words is ["build", ..] ? "build"
                : verb >= 0 && verb + 1 < words.Count && words.Any(w => w is "--startup-project" or "--startup-assembly") ? $"{words[verb]} {words[verb + 1]}" : null;
            if (ran is not null)
            {
                Action? then = null;
                lock (started)
                {
                    started.Add(ran);
                    if (ran == awaited.Verb)
                    {
                        (then, awaited) = (awaited.Then, default);
                    }
                }
                if (then is not null)
                {
                    Avalonia.Threading.Dispatcher.UIThread.Post(then);
                }
            }
        };
        Passenger.Core.ChildProcesses.Started += heard;
    }

    /// <summary>Does something in the window as the next of a command (or "build") starts, while it runs.</summary>
    public void AsNext(string verb, Action then)
    {
        lock (started)
        {
            awaited = (verb, then);
        }
    }

    /// <summary>Holds what ran since the last step to the dotnet ef commands given, in any order; builds are told, not held.</summary>
    public void Ran(string step, params string[] needed)
    {
        string[] ran;
        lock (started)
        {
            ran = [.. started];
            started.Clear();
        }
        string[] ef = [.. ran.Where(r => r != "build").Order(StringComparer.Ordinal)];
        Assert.True(ef.SequenceEqual(needed.Order(StringComparer.Ordinal)),
            $"{step} ran dotnet ef {ef.Length} times ({string.Join(", ", ef)}) where it needs {string.Join(", ", needed)}: "
            + $"a person waits on each. Everything it started, in order: {string.Join(", ", ran)}");
    }

    /// <summary>Whether this dotnet ef command was started since the last step, which it then ends.</summary>
    public bool Took(string verb)
    {
        lock (started)
        {
            bool ran = started.Contains(verb);
            if (ran)
            {
                started.Clear();
            }
            return ran;
        }
    }

    public void Dispose() => Passenger.Core.ChildProcesses.Started -= heard;
}

/// <summary>Writes and restores each <see cref="MigrationsTests"/> method's EF Core project folders on demand in
/// parallel batches of up to four, cleaning up every created folder when the class finishes.</summary>
public sealed class MigrationsFixture : IDisposable
{
    private readonly List<string> owned = [];
    private string? full;
    private string? losing;
    private string? undoing;
    private string? branching;
    private string? providers;
    private string? missingToolAndDesign;
    private string? missingDesign;
    private string? unregisteredFactory;
    private string? layered;
    private string? providerBehind;
    private string? providerUnrestorable;
    private string? providerYoung;
    private string? unregisteredEnv;
    private string? nuGetWarnSet;
    private string? nuGetCentral;
    private string? nuGetSetMove;
    private string? ef11;
    private string? sets;

    public string Full => full ?? throw new InvalidOperationException("Full was not prepared");

    public string MissingToolAndDesign => missingToolAndDesign ?? throw new InvalidOperationException("MissingToolAndDesign was not prepared");

    public string MissingDesign => missingDesign ?? throw new InvalidOperationException("MissingDesign was not prepared");

    public string UnregisteredFactory => unregisteredFactory ?? throw new InvalidOperationException("UnregisteredFactory was not prepared");

    public string Layered => layered ?? throw new InvalidOperationException("Layered was not prepared");

    public string ProviderBehind => providerBehind ?? throw new InvalidOperationException("ProviderBehind was not prepared");

    public string ProviderUnrestorable => providerUnrestorable ?? throw new InvalidOperationException("ProviderUnrestorable was not prepared");

    public string ProviderYoung => providerYoung ?? throw new InvalidOperationException("ProviderYoung was not prepared");

    public string UnregisteredEnv => unregisteredEnv ?? throw new InvalidOperationException("UnregisteredEnv was not prepared");

    public string NuGetWarnSet => nuGetWarnSet ?? throw new InvalidOperationException("NuGetWarnSet was not prepared");

    public string NuGetCentral => nuGetCentral ?? throw new InvalidOperationException("NuGetCentral was not prepared");

    public string NuGetSetMove => nuGetSetMove ?? throw new InvalidOperationException("NuGetSetMove was not prepared");

    private string? configured;
    private string? configured11;

    public string Configured => configured ?? throw new InvalidOperationException("Configured was not prepared");

    public string Configured11 => configured11 ?? throw new InvalidOperationException("Configured11 was not prepared");

    public string Ef11 => ef11 ?? throw new InvalidOperationException("Ef11 was not prepared");

    public string Sets => sets ?? throw new InvalidOperationException("Sets was not prepared");

    public MigrationsFixture() => ShopApp.EnsureFeeds();

    public void PrepareFull()
    {
        List<string> targets = [];
        full = Track(ShopApp.WriteUnowned(design: true, tool: ShopApp.Version), targets);
        RestoreBatch(targets, []);
    }

    public string Losing => losing ?? throw new InvalidOperationException("Losing was not prepared");

    public string Branching => branching ?? throw new InvalidOperationException("Branching was not prepared");

    public string Undoing => undoing ?? throw new InvalidOperationException("Undoing was not prepared");

    public string Providers => providers ?? throw new InvalidOperationException("Providers was not prepared");

    private string? twoContexts;

    public string TwoContexts => twoContexts ?? throw new InvalidOperationException("TwoContexts was not prepared");

    public void PrepareTwoContexts()
    {
        List<string> targets = [];
        twoContexts = Track(ShopApp.WriteUnowned(design: true, tool: ShopApp.Version, program: MigrationsChoicesTests.TwoContexts), targets);
        RestoreBatch(targets, []);
    }

    public void PrepareBranching()
    {
        List<string> targets = [];
        branching = Track(ShopApp.WriteUnowned(design: true, tool: ShopApp.Version), targets);
        RestoreBatch(targets, []);
    }

    public void PrepareUndoAndProviders()
    {
        List<string> targets = [];
        undoing = Track(ShopApp.WriteUnowned(design: true, tool: ShopApp.Version), targets);
        providers = Track(ShopApp.WriteProvidersUnowned(), targets);
        RestoreBatch(targets, []);
    }

    public void PrepareLosing()
    {
        List<string> targets = [];
        losing = Track(ShopApp.WriteUnowned(design: true, tool: ShopApp.Version), targets);
        RestoreBatch(targets, []);
    }

    public void PrepareMissingFixes()
    {
        List<string> targets = [];
        missingToolAndDesign = Track(ShopApp.WriteUnowned(design: false, tool: null), targets);
        missingDesign = Track(ShopApp.WriteUnowned(design: false, tool: ShopApp.Version), targets);
        unregisteredFactory = Track(ShopApp.WriteUnowned(design: true, tool: ShopApp.Version, program: MigrationsRig.Unregistered), targets);
        RestoreBatch(targets, []);
    }

    public void PrepareProvidersAndNuGet()
    {
        List<string> first = [];
        List<string> later = [];
        // Put one provider-1.0.0 project in the first wave so its stand-in package extracts to the cache once before the others.
        providerBehind = Track(ShopApp.WriteUnowned(design: true, tool: ShopApp.Version, provider: "1.0.0", providers: [("1.0.0", $"[{ShopApp.Older}]")]), first);
        providerUnrestorable = Track(ShopApp.WriteUnowned(design: true, tool: ShopApp.Version, provider: "1.0.0",
            providers: [("1.0.0", $"[{ShopApp.Older}]"), ("3.0.0", $"[{ShopApp.Version}]")], unrestorable: "3.0.0"), later);
        providerYoung = Track(ShopApp.WriteUnowned(design: true, tool: ShopApp.Version, provider: "1.0.0",
            providers: [("1.0.0", $"[{ShopApp.Older}]"), ("5.0.0", $"[{ShopApp.Version}]")], young: "5.0.0"), later);
        nuGetWarnSet = Track(ShopApp.WriteUnowned(design: true, tool: null, provider: "1.0.0", ef: ShopApp.Older,
            providers: [("1.0.0", $"[{ShopApp.Older}]"), ("2.0.0", $"[{ShopApp.Version}]")]), later);
        nuGetCentral = Track(ShopApp.WriteUnowned(design: true, tool: null, provider: "1.0.0", ef: ShopApp.Older,
            providers: [("1.0.0", $"[{ShopApp.Older}]"), ("2.0.0", $"[{ShopApp.Version}]")], central: true), later);
        nuGetSetMove = Track(ShopApp.WriteUnowned(design: true, tool: null, ef: ShopApp.Older), later);
        RestoreBatch(first, later);
    }

    public void PrepareProjectsAndEnvironment()
    {
        List<string> targets = [];
        layered = Track(ShopApp.WriteLayeredUnowned(), targets);
        unregisteredEnv = Track(ShopApp.WriteUnowned(design: true, tool: ShopApp.Version, program: MigrationsRig.Unregistered), targets);
        RestoreBatch(targets, []);
    }

    public void PrepareEf11AndSets()
    {
        List<string> targets = [];
        ef11 = Track(ShopApp.WriteEf11Unowned(), targets);
        sets = Track(ShopApp.WriteSetsUnowned(), targets);
        configured = Track(ShopApp.WriteUnowned(design: true, tool: ShopApp.Version), targets);
        configured11 = Track(ShopApp.WriteEf11Unowned(), targets);
        string defaults = Path.Combine(configured11, ".config", "dotnet-ef.json");
        File.WriteAllText(defaults, File.ReadAllText(defaults).Replace("\"project\"", "\"configuration\": \"Debug\",\n  \"project\"", StringComparison.Ordinal));
        // Built by the solution's folder, which dotnet ef, asking MSBuild where the app is, has to know as the build did (#4350).
        string web = Path.Combine(configured11, "Web", "Web.csproj");
        File.WriteAllText(web, File.ReadAllText(web).Replace("    <OutputType>Exe</OutputType>\n", "    <OutputType>Exe</OutputType>\n    <OutputPath>$(SolutionDir)Web/bin/$(Configuration)/</OutputPath>\n", StringComparison.Ordinal));
        RestoreBatch(targets, []);
    }

    public void Dispose()
    {
        foreach (string path in owned)
        {
            TestFolders.Delete(path);
        }
    }

    private string Track((string Folder, string Target, string StandIns) made, List<string> targets)
    {
        owned.Add(made.Folder);
        owned.Add(made.StandIns);
        targets.Add(made.Target);
        return made.Folder;
    }

    private string Track((string Folder, string Target) made, List<string> targets)
    {
        owned.Add(made.Folder);
        targets.Add(made.Target);
        return made.Folder;
    }

    private static void RestoreBatch(IReadOnlyList<string> firstWave, IReadOnlyList<string> laterWaves)
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        Ui.AwaitPumped(Waiting.Apart(async () =>
        {
            if (firstWave.Count > 0)
            {
                await Task.WhenAll(firstWave.Select(Restore.RunAsync));
            }
            if (laterWaves.Count > 0)
            {
                using SemaphoreSlim slots = new(4, 4);
                await Task.WhenAll(laterWaves.Select(async target =>
                {
                    await slots.WaitAsync(cancel);
                    try
                    {
                        await Restore.RunAsync(target);
                    }
                    finally
                    {
                        slots.Release();
                    }
                }));
            }
        }, cancel), "the EF Core projects restored", Restore.Limit + TestFolders.Spare);
    }
}
