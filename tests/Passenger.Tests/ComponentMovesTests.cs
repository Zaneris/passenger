using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.CSharp;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Lsp;

namespace Passenger.Tests;

/// <summary>A Razor component moved to another folder takes that folder's namespace, and everything that names it goes on
/// compiling: a tag brought by a using, one written whole, C#'s own names, an alias of it, its code-behind and what it
/// names itself, all of it one command of Undo; a folder of components renamed alike; and what a project it comes to cannot see is said.</summary>
public sealed class ComponentMovesTests(BlazorModesApp app) : IClassFixture<BlazorModesApp>
{
    private const string Shelf = "Orchard/Components/Shelf";
    private const string Stores = "Orchard/Components/Pages/Stores";

    /// <summary>The files that name a jar or are one, with their texts before any move.</summary>
    private static readonly Dictionary<string, string> Files = new()
    {
        [Shelf + "/_Imports.razor"] = "@using System.Globalization\n@using Numbers = System.Globalization.CultureInfo\n",
        [Shelf + "/Lid.razor"] = "<span>lid</span>\n",
        [Shelf + "/Jar.razor"] = "<Lid />\n<p>@Size.ToString(CultureInfo.InvariantCulture) @Numbers.InvariantCulture.Name</p>\n",
        [Shelf + "/Deep/Flask.razor"] = "<i>flask</i>\n",
        [Stores + "/_Imports.razor"] = "@using Orchard.Components.Shelf.Deep\n@using Pot = Orchard.Components.Shelf.Jar\n",
        [Stores + "/Attic.razor"] = "@page \"/attic\"\n\n<Flask />\n<p>@typeof(Pot).Name</p>\n",
        [Shelf + "/Jar.razor.cs"] = "using Microsoft.AspNetCore.Components;\n\nnamespace Orchard.Components.Shelf;\n\npublic partial class Jar\n{\n    [Parameter]\n    public int Size { get; set; }\n\n"
            + "    private Type Cover => typeof(Lid);\n\n    private Ledger? Kept { get; set; }\n}\n",
        ["Orchard/Ledger.cs"] = "namespace Orchard;\n\npublic sealed class Ledger;\n",
        ["Orchard/Jars.cs"] = "using Orchard.Components.Shelf;\nusing Crock = Orchard.Components.Shelf.Jar;\n\nnamespace Orchard.Counting;\n\npublic static class Jars\n{\n    public static Type Kind => typeof(Jar);\n\n"
            + "    public static Type Other => typeof(Crock);\n}\n",
        ["Orchard/Components/Pages/Pantry.razor"] = "@page \"/pantry\"\n@using Orchard.Components.Shelf\n\n<Jar Size=\"3\" />\n<Lid />\n",
        ["Orchard/Components/Pages/Cellar.razor"] = "@page \"/cellar\"\n\n<Orchard.Components.Shelf.Jar Size=\"1\"></Orchard.Components.Shelf.Jar>\n",
    };

    [AvaloniaFact]
    public void A_component_moved_to_another_folder_is_followed_by_all_that_names_it_and_one_Undo_takes_it_back()
    {
        foreach ((string file, string text) in Files)
        {
            TestFolders.Write(app.Folder, file, text);
        }
        Directory.CreateDirectory(app.PathOf("Orchard/Components/Kitchen"));
        MainWindow window = Ui.OpenFolder(app.Folder);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        try
        {
            Flow.Step(nameof(A_component_dragged_to_a_folder_keeps_every_file_compiling), () => A_component_dragged_to_a_folder_keeps_every_file_compiling(window));
            Flow.Step(nameof(A_folder_of_components_renamed_takes_its_usings_with_it), () => A_folder_of_components_renamed_takes_its_usings_with_it(window));
            Flow.Step(nameof(A_component_moved_to_a_project_that_lacks_what_it_names_says_so), () => A_component_moved_to_a_project_that_lacks_what_it_names_says_so(window));
        }
        finally
        {
            window.Close();
        }
    }

    private void A_component_dragged_to_a_folder_keeps_every_file_compiling(MainWindow window)
    {
        Compiles(window, "before anything moved");
        Assert.Equal(2, Ui.Await(window.PutAsync([app.PathOf(Shelf + "/Jar.razor")], app.PathOf("Orchard/Components/Kitchen"), copy: false), "the component's move").Count);
        Ui.Settle();
        Assert.Equal(Files["Orchard/Components/Pages/Pantry.razor"].Replace("Shelf\n", "Shelf\n@using Orchard.Components.Kitchen\n", StringComparison.Ordinal), Read(window, "Orchard/Components/Pages/Pantry.razor"));
        Assert.Equal(Files["Orchard/Components/Pages/Cellar.razor"].Replace("Shelf", "Kitchen", StringComparison.Ordinal), Read(window, "Orchard/Components/Pages/Cellar.razor"));
        Assert.Equal(["@using Orchard.Components.Shelf", "@using System.Globalization", "@using Numbers = System.Globalization.CultureInfo"], Read(window, "Orchard/Components/Kitchen/Jar.razor").Split('\n').Where(l => l.StartsWith("@using", StringComparison.Ordinal)));
        Assert.Contains("namespace Orchard.Components.Kitchen;", Read(window, "Orchard/Components/Kitchen/Jar.razor.cs"), StringComparison.Ordinal);
        Assert.Equal(Files[Stores + "/_Imports.razor"].Replace("Shelf.Jar", "Kitchen.Jar", StringComparison.Ordinal), Read(window, Stores + "/_Imports.razor"));
        string counting = Read(window, "Orchard/Jars.cs");
        Assert.Contains("typeof(Jar)", counting, StringComparison.Ordinal);
        Assert.Contains("using Crock = Orchard.Components.Kitchen.Jar;", counting, StringComparison.Ordinal);
        Assert.Contains("typeof(Crock)", counting, StringComparison.Ordinal);
        Compiles(window, "after the component moved");
        Undone(window);
    }

    private void A_folder_of_components_renamed_takes_its_usings_with_it(MainWindow window)
    {
        Assert.Null(Ui.Await(window.RenameAsync(app.PathOf(Shelf), "Larder"), "the folder's rename"));
        Ui.Settle();
        Assert.Equal(Files["Orchard/Components/Pages/Pantry.razor"].Replace("Shelf", "Larder", StringComparison.Ordinal), Read(window, "Orchard/Components/Pages/Pantry.razor"));
        Assert.Equal(Files[Stores + "/_Imports.razor"].Replace("Shelf", "Larder", StringComparison.Ordinal), Read(window, Stores + "/_Imports.razor"));
        Assert.Equal(Files[Shelf + "/Jar.razor"], Read(window, "Orchard/Components/Larder/Jar.razor"));
        Compiles(window, "after the folder was renamed");
        Undone(window);
    }

    private void A_component_moved_to_a_project_that_lacks_what_it_names_says_so(MainWindow window)
    {
        Ui.Await(window.PutAsync([app.PathOf(Shelf + "/Jar.razor")], app.PathOf("Orchard.Client"), copy: false), "the component's move to the client");
        Ui.Settle();
        Words lacks = AssistWords.ComponentLacks(component: Words.Code("Jar"), names: Plural.Listed(Words.Names(["Ledger", "Lid"])), project: Words.Verbatim("Orchard.Client"));
        Assert.True(window.Status?.Contains(lacks.Shown, StringComparison.Ordinal) == true, $"What the client cannot see is said, where the status bar reads: {window.Status}");
        Undone(window);
    }

    /// <summary>Every file that names a jar or is one has no error, wherever it is now, once the projects loaded with it there.</summary>
    private void Compiles(MainWindow window, string when)
    {
        foreach (string name in Files.Keys.Where(f => !f.EndsWith("_Imports.razor", StringComparison.Ordinal)).Select(f => Path.GetFileName(f)!))
        {
            string path = Directory.EnumerateFiles(app.Folder, name, SearchOption.AllDirectories).Single(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
            window.OpenFile(path);
            Ui.Settle();
            OpenDocument document = window.EditorArea.Active!;
            Ui.WaitFor(() => window.CSharpService?.For(document) is { Diagnostics: { } found } && !document.IsChecking && found.All(d => d.Severity != DiagnosticSeverity.Error),
                () => $"{name} to have no error {when}, where it has {string.Join(" | ", (window.CSharpService?.For(document)?.Diagnostics ?? []).Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Message))}\n{document.Text.Snapshot}",
                TimeSpan.FromMinutes(3));
        }
    }

    /// <summary>One Undo in the Solution view, after which every file is where it was and as it was.</summary>
    private void Undone(MainWindow window)
    {
        window.ExplorerView.Reveal(app.PathOf("Orchard/Program.cs"));
        Ui.Settle();
        Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Path == app.PathOf("Orchard/Program.cs")));
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => Files.All(f => File.Exists(app.PathOf(f.Key)) && Read(window, f.Key) == f.Value),
            () => $"one Undo to put every file back, where these differ: {string.Join(", ", Files.Where(f => !File.Exists(app.PathOf(f.Key)) || Read(window, f.Key) != f.Value).Select(f => f.Key))} ({window.Status})");
    }

    /// <summary>A file's text as its editor has it, or as it is on disk where none shows it.</summary>
    private string Read(MainWindow window, string file) =>
        (window.EditorArea.Find(app.PathOf(file))?.Text.Snapshot.ToString() ?? File.ReadAllText(app.PathOf(file))).ReplaceLineEndings("\n");
}
