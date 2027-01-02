using Microsoft.CodeAnalysis.CSharp;
using Passenger.App.Editors;
using Passenger.App.Explorer;
using Passenger.App.Templates;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>Add, New Item: dotnet new's item templates and Passenger's own in <see cref="NewItemDialog"/>, for the folder
/// of the Explorer's row (or of the file shown, else the open folder); and Add, the common kinds among them made from
/// a name alone. What either makes is one command Undo takes back whole, its files opened.</summary>
public partial class MainWindow
{
    /// <summary>The last New Item's or Add's adding of what dotnet new made, for a test to wait on: null once added,
    /// else why not.</summary>
    public Task<Words?>? ItemAdded { get; private set; }

    private void AddNewItemAction()
    {
        actions!.Add(new IdeAction(AppActions.NewItem, ActionTitles.NewItem, ActionGroups.Explorer, c => ShowNewItem(NewItemPlace(c)!))
        {
            WhyNot = c => NewItemPlace(c) is { } place ? RowOf(c)?.KeptOutOf(place) ?? ExplorerNode.KeptOut(place)
                : RowOf(c) is { } row ? WindowWords.NothingNewGoesIn(row.Name) : Refusals.NoFolder,
            // Shown in the Explorer's menus, where it takes the keys.
            KeysOf = () => AppActions.KeysIn(AppActions.NewItem) is var keys && keys != AppActions.NewItem ? keys : null,
        });
    }

    /// <summary>Where New Item makes things: where something new goes from the Explorer's row, else the folder of the file
    /// shown, else the open folder.</summary>
    private string? NewItemPlace(ActionContext context) => RowOf(context) is { } row ? NewGoesIn(row)
        : context.File?.Path is { } file && Path.IsPathRooted(file) && Path.GetDirectoryName(file) is { } beside && Directory.Exists(beside) ? beside
        : Folder;

    /// <summary>New Item for a folder: the dialog over this window, listing what the folder takes (<see cref="ItemTargetOf"/>),
    /// opening on the template made from last there where the window keeps its state, and what it made added once it closes,
    /// its template kept as made from last.</summary>
    public NewItemDialog ShowNewItem(string folder)
    {
        ItemTarget target = ItemTargetOf(folder);
        string place = ItemKinds.PlaceOf(target);
        NewItemDialog dialog = new(target, TemplatesFolder(folder), keepsWorkspace ? state!.Templates.Value.Items.GetValueOrDefault(place) : null);
        dialog.Closed += (_, _) =>
        {
            if (dialog.Made is { } made)
            {
                if (keepsWorkspace && dialog.Chosen is { } chosen)
                {
                    state!.Templates.Set(state.Templates.Value.MadeItem(place, ItemKinds.KeyOf(chosen)));
                }
                Task<Words?> adding = AddItemAsync(made);
                ItemAdded = adding;
                IdeErrors.Observe(adding);
            }
        };
        IdeErrors.Observe(dialog.ShowDialog(this));
        return dialog;
    }

    /// <summary>What a folder takes, as New Item and Add read it: its project's language (C# but for an F# or VB
    /// project's; none for a database's, or outside a project), how its code is written (<see cref="OwnStyleFor"/>), the items its project's
    /// kind puts first (a Unity project's scripts ahead of them), the project dotnet new finds for it, with its evaluation
    /// (<see cref="TemplateConstraints.ProjectFor"/>), and the Unity project whose assets or packages it holds.</summary>
    private ItemTarget ItemTargetOf(string folder)
    {
        string full = PathNames.Canonical(folder);
        ProjectModel? project = ProjectOf(full);
        string? language = project is null ? null : Path.GetExtension(project.Path).ToLowerInvariant() switch
        {
            ".fsproj" => "F#",
            ".vbproj" => "VB",
            DatabaseProjects.Extension => null,
            _ => "C#",
        };
        FoundProject found = TemplateConstraints.ProjectFor(full, path => Projects.FirstOrDefault(p => PathNames.Same(p.Path, path))?.Evaluated);
        string? unity = session.CompanionsOf(Path.Combine(full, "_")) is { Engine: GameEngine.Unity } engine ? engine.Folder : null;
        IReadOnlyList<string> first = [.. unity is null ? [] : OwnTemplates.UnityItems, .. ItemKinds.FirstOf(project)];
        return new ItemTarget(full, PathNames.Shown(full, Folder), language, OwnStyleFor(full), first, found, Folder, unity)
        {
            InBrowser = project is { RunsInBrowser: true },
            RenderModes = project is not null && first.Contains(OwnTemplates.RazorComponentName) ? BlazorChoices.ModesOf(project, Projects, path => Editors.TextOf(path)?.ToString()) : [],
        };
    }

    /// <summary>How a folder's C# is written, as Passenger's own templates write it: the namespace its code takes, a namespace
    /// file-scoped where its C# takes one (C# 10 and later) and its .editorconfig asks for no braces, and whether its project's
    /// SDK gives it implicit usings.</summary>
    private OwnStyle OwnStyleFor(string into)
    {
        string full = PathNames.Canonical(into);
        string code = Path.Combine(full, "Code.cs");
        bool takes = Editors.ParseOptions(code).LanguageVersion >= LanguageVersion.CSharp10;
        // A value's word before any severity (block_scoped:warning).
        EditorConfig config = RemoteVolume.Near(code, () => EditorConfig.For(code), EditorConfig.None);
        bool braces = EditorConfig.Word(config["csharp_style_namespace_declarations"])?.Split(':')[0] == "block_scoped";
        // A Visual Basic project imports Windows Forms' namespaces for all its files, as .NET's own template has one do.
        bool implicitUsings = ProjectOf(full) is { Evaluated.Imports: { } imports } && imports.Contains("System.Windows.Forms") && imports.Contains("System.Drawing")
            || ProjectOf(full)?.Property(MSBuildNames.ImplicitUsings) is { } given
            && (given.Equals("enable", StringComparison.OrdinalIgnoreCase) || given.Equals("true", StringComparison.OrdinalIgnoreCase));
        return new OwnStyle(NamespaceFor(full), takes && !braces, implicitUsings) { Indent = (config.Indent(new IndentOptions()) ?? new IndentOptions()).Unit };
    }

    /// <summary>The folder whose SDK's templates are read: the solution's, else the open folder, else the one given.</summary>
    private string TemplatesFolder(string folder) => Solution is { } solution ? Path.GetDirectoryName(solution.Path)! : Folder ?? folder;

    /// <summary>The top of Add for a row, as it opens: the common kinds its folder takes (<see cref="ItemKinds.Common"/>) of the
    /// templates read so far, a class first, each asking a name alone and made where New Type and New Item make them, a group
    /// apart from the one before; every one greyed saying why where nothing new goes. The solution's, and a solution
    /// folder's, end greyed saying a project's own items (a class, a form, a window) are made from its row.</summary>
    private IReadOnlyList<ListedItem> NewKinds(ExplorerNode? row)
    {
        if (row is null || NewGoesIn(row) is not { } into)
        {
            return [];
        }
        Words? whyNot = row.KeptOutOf(into);
        ItemTarget target = ItemTargetOf(into);
        List<ListedItem> kinds = [];
        foreach (IReadOnlyList<ProjectTemplate> group in ItemKinds.Common(target, ProjectTemplates.Ready(TemplatesFolder(into))))
        {
            bool apart = kinds.Count > 0;
            kinds.AddRange(group.Select((kind, at) => new ListedItem(WindowWords.KindInMenu(kind.Titled), () => AskKind(target, kind)) { WhyNot = whyNot ?? ItemKinds.WhyNot(target, kind) ?? ItemKinds.Untrusted(target, kind), Apart = apart && at == 0 }));
        }
        if (row.Kind is NodeKind.Solution or NodeKind.SolutionFolder && Projects.Count > 0)
        {
            kinds.Add(new ListedItem(WindowWords.ProjectItemsInMenu, () => { }) { WhyNot = WindowWords.ProjectItemsFromRow, Apart = kinds.Count > 0 });
        }
        return kinds;
    }

    /// <summary>A name given with the folders it goes in before it ("Models/Order"), taken apart: what those folders take, the folder a
    /// kind chosen puts it in below them, and the name; refused as any file's of such a name is.</summary>
    private (ItemTarget Target, string Name, Words? Problem) Placed(ItemTarget target, string name)
    {
        string[] parts = [.. name.Trim().Split('/', '\\').Where(p => p.Length > 0)];
        return parts.Length < 2 ? (target, parts is [{ } alone] ? alone : name.Trim(), null)
            : WhyNotNamed(name, out _) is { } problem ? (target, name, problem)
            : (ItemTargetOf(Path.Combine([target.Folder, .. parts[..^1]])), parts[^1], null);
    }

    /// <summary>A kind at the top of Add chosen: its name asked alone, then made as New Type makes Passenger's own (<see
    /// cref="CreateOwn"/>), else by dotnet new as New Item runs it, with the template's defaults and the folder's
    /// namespace where it takes one, what it made added as New Item adds it.</summary>
    private void AskKind(ItemTarget target, ProjectTemplate kind)
    {
        if (kind.Own is { Beside.Count: 0 } own)
        {
            AskName(WindowWords.NewItemTitle(kind: kind.Titled, folder: Path.GetFileName(target.Folder)), string.Empty, name => CreateOwn(target.Folder, name, own));
            return;
        }
        if (kind.Own is { } several)
        {
            AskName(WindowWords.NewItemTitle(kind: kind.Titled, folder: Path.GetFileName(target.Folder)), string.Empty, name => CreateOwnFilesAsync(target, kind.Titled, name, several));
            return;
        }
        TemplateVariant variant = kind.Variant(target.Language, null);
        // Closed while dotnet new runs, what it made meanwhile goes.
        CancellationTokenSource closed = new();
        Vcs.NamePopup popup = new(WindowWords.NewItemTitle(kind: kind.Titled, folder: Path.GetFileName(target.Folder)), string.Empty, async typed =>
        {
            (ItemTarget into, string name, Words? misplaced) = Placed(target, typed);
            if ((misplaced ?? ProjectNames.Problem(name, "Item", namesCode: false)) is { } problem)
            {
                return problem;
            }
            string? space = ItemKinds.TakesNamespace(variant) ? into.Namespace : null;
            MadeItem? made;
            Words? whyNot;
            try
            {
                (made, whyNot, _) = await ItemKinds.RunAsync(kind, into.Folder, name, ItemKinds.Arguments(kind, variant, name, into.Folder, space, []), closed.Token);
            }
            catch (OperationCanceledException)
            {
                return WindowWords.ItemNotMade(name);
            }
            if (made is null)
            {
                return whyNot;
            }
            Task<Words?> adding = AddItemAsync(made);
            ItemAdded = adding;
            return await adding;
        }, working: name => WindowWords.DotnetNewMaking(kind.ShortName, name));
        popup.DetachedFromVisualTree += (_, _) => closed.Cancel();
        popups.Show(popup, _ => { });
    }

    /// <summary>One of Passenger's own templates that makes files beside its own (a form's designer file, a window's
    /// code-behind), from Add: of the name given, a C# name where it declares a type, none of its files there yet, made
    /// as New Item makes it (<see cref="AddItemAsync"/>), one command Undo takes back whole. Null once made, else why not.</summary>
    private async Task<Words?> CreateOwnFilesAsync(ItemTarget target, Words titled, string name, OwnTemplate own)
    {
        (target, name, Words? misplaced) = Placed(target, name);
        string bare = own.Bare(name);
        if ((misplaced ?? ProjectNames.Problem(bare, "Item", namesCode: false)) is { } problem)
        {
            return problem;
        }
        if ((own.DeclaresType || own.NamesType) && !SyntaxFacts.IsValidIdentifier(bare))
        {
            return WindowWords.NotACSharpName(bare);
        }
        IReadOnlyList<(string Path, string Text)> files = own.Files(target.Folder, bare, target.Style);
        if (files.FirstOrDefault(f => Path.Exists(f.Path)) is { Path: { } there })
        {
            return TemplateWords.AlreadyThere(Path.GetFileName(there));
        }
        Task<Words?> adding = AddItemAsync(new MadeItem(bare, titled, [], [], files));
        ItemAdded = adding;
        return await adding;
    }

    /// <summary>What New Item made, one command Undo takes back whole: Passenger's own files written, or what dotnet new
    /// wrote taken in (its files made, its folders made whole, those a project or a shared project takes only by an item
    /// given one, the item of a folder its project kept empty taken out), then followed and opened, the first in front, of
    /// Passenger's own its first alone (a form, a window), what it made beside it opened from there. Null once added, else
    /// why not.</summary>
    private async Task<Words?> AddItemAsync(MadeItem made)
    {
        List<string> files = [.. made.Files];
        using (CommandHistory.Recording recording = Editors.Commands.RecordWrites(WindowWords.NewItemCommand(made.Template, made.Name)))
        {
            if (made.Own.Count > 0)
            {
                (string Path, string Text)[] texts = [.. made.Own, .. made.Companions];
                string written = texts[0].Path;
                try
                {
                    Following([.. texts.Select(t => t.Path)], () =>
                    {
                        foreach ((string path, string text) in texts)
                        {
                            written = path;
                            recording.Made(path);
                            FileText.SaveNew(path, text);
                        }
                    });
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    return Said(await recording.TakenBackAsync(NotMade(Path.GetFileName(written), error)));
                }
                files.AddRange(made.Own.Select(o => PathNames.Canonical(o.Path)));
            }
            foreach (string file in made.Files)
            {
                recording.Made(file, made.Under);
            }
            foreach (string folder in made.Folders)
            {
                recording.Leave(folder);
                recording.Also(await MadeFolderAsync(folder));
                files.AddRange(await BackgroundWork.Run(() => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(PathNames.Canonical).Order(StringComparer.Ordinal).ToList()));
            }
            if (made.Own.Count == 0)
            {
                CameOrWent([.. made.Under, .. made.Files, .. made.Folders]);
            }
            if ((IntoProjects(files, recording) ?? KeepFolders([], [.. files, .. made.Folders.Select(PathNames.Canonical)], [], recording)) is { } unshared)
            {
                status.Text = unshared;
            }
        }
        // Opened last first, so the first is in front.
        foreach (string file in Enumerable.Reverse(made.Own.Count > 0 ? [.. files.Take(1)] : files))
        {
            OpenFile(file);
        }
        if (made.Caret is { } caret && files.Count > 0)
        {
            PlaceCaretIn(files[0], caret);
        }
        if (files.Count > 0)
        {
            Explorer.Reveal(files[0]);
        }
        status.Text = WindowWords.ItemMade(made.Template, Plural.Listed(Words.Names(files.Select(f => PathNames.Shown(f, Folder)))));
        return null;
    }
}
