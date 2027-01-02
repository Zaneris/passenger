using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.CSharp;
using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>A web site of no project file in the window.</summary>
public sealed class WebSiteTests
{
    /// <summary>A site read again while the server's first load waits, now with the project it references, is loaded as last read: loaded as it was
    /// before, every name of the library's would be marked for as long as the solution is open.</summary>
    [AvaloniaFact]
    public void A_site_read_again_as_the_server_starts_is_loaded_with_the_project_it_references()
    {
        _ = WebFormsFrameworkTests.ReferenceAssemblies();
        string folder = PathNames.Canonical(TestFolders.Create("web-site-start-"));
        McpWebSiteTests.WriteSolution(folder);
        string uses = PathNames.Canonical(Path.Combine(folder, "Web", "App_Code", "Shop.vb"));
        // A mistake that is one whatever the site is given, so that its being listed says the site was analysed.
        string wrong = TestFolders.Write(folder, "Web/App_Code/Wrong.vb", "Public Class Wrong\n    Inherits String\nEnd Class\n");
        TaskCompletionSource read = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ProjectBuilds.HoldStart(folder, read.Task);
        MainWindow window = new() { Width = 1200, Height = 800 };
        try
        {
            // Not waited for to be quiet, as the builds held keep it from that.
            window.Show();
            window.OpenFolder(folder);
            Ui.PumpUntil(() => window.CSharpService?.ProjectsNow?.Invoke().Any(p => p.Path.EndsWith("App_Code" + MadeProjects.Extension, StringComparison.Ordinal)
                && p.ProjectReferences.Any(r => Path.GetFileName(r) == "Lib.csproj")) == true, "the site read with the library it references");
            read.TrySetResult();
            ProblemsTests.AnalyseSolution(window);
            string[] Codes(string path) => [.. window.CSharpService!.SolutionProblemsOf(path).Select(p => p.Diagnostic.Code ?? string.Empty)];
            Ui.WaitFor(() => window.CSharpService is { IsReady: true, IsAnalysing: false } && Codes(wrong) is ["BC30299"], () => $"Wrong.vb's mistake listed, where it has [{string.Join(", ", Codes(wrong))}]", TimeSpan.FromMinutes(2));
            Assert.DoesNotContain("BC30002", Codes(uses));
        }
        finally
        {
            read.TrySetResult();
            window.Close();
            TestFolders.Delete(folder);
        }
    }

    /// <summary>A Visual Basic page's control is used, declared and renamed where the page has it as it stands, changed and not saved: one that
    /// is no longer in it isn't renamed in the code alone.</summary>
    [AvaloniaFact]
    public void A_Visual_Basic_pages_control_is_found_in_the_page_as_it_stands()
    {
        _ = WebFormsFrameworkTests.ReferenceAssemblies();
        string folder = PathNames.Canonical(TestFolders.Create("web-site-page-"));
        McpWebSiteTests.WriteSolution(folder);
        string page = Path.Combine(folder, "Web", "Default.aspx"), code = page + ".vb";
        MainWindow window = Ui.OpenFolder(folder, autosaves: false);
        try
        {
            window.OpenFile(page);
            window.OpenFile(code);
            Ui.WaitFor(() => window.CSharpService?.IsReady == true, "the site's code to be read", TimeSpan.FromMinutes(3));
            string edited = Now(page).Replace("<form ", "<p>Said, above</p>\n<form ", StringComparison.Ordinal);
            Flow.Step("its uses have the page's line as it is now", () =>
            {
                window.OpenFile(page);
                Typing.Replace(window, "<form ", "<p>Said, above</p>\n<form ");
                Assert.Equal(edited, Now(page));
                window.OpenFile(code);
                Ui.PlaceAfter(window.EditorArea.CodeEditor, "        Sai");
                Ui.FindUsagesAtCaret(window);
                Ui.WaitFor(() => window.Find.Rows.Any(r => r.Usage is not null && r.Label.Contains("ID=\"Said\"", StringComparison.Ordinal)), () => $"the page's control among the usages: {string.Join("; ", window.Find.Rows.Select(r => r.Label))}",
                    TimeSpan.FromMinutes(2));
            });
            Flow.Step("its rename writes its ID there, and nothing else", () =>
            {
                Rename("Said", "Told");
                Ui.WaitFor(() => Now(code).Contains("Told.Text", StringComparison.Ordinal), () => $"the code's name: {Now(code)}\n{window.Status}", TimeSpan.FromMinutes(1));
                Assert.Equal(edited.Replace("ID=\"Said\"", "ID=\"Told\"", StringComparison.Ordinal), Now(page));
            });
            Flow.Step("taken out of the page, it keeps its name in the code", () =>
            {
                Ui.Run(window, AppActions.SaveAll);
                Ui.Settle();
                window.OpenFile(page);
                Typing.Replace(window, "<asp:Label ID=\"Told\" runat=\"server\" />", "<p>gone</p>");
                string before = Now(page), named = Now(code);
                Assert.DoesNotContain("Told", before, StringComparison.Ordinal);
                window.OpenFile(code);
                Ui.PlaceAfter(window.EditorArea.CodeEditor, "        Tol");
                Rename("Told", "Heard");
                string why = AssistWords.ControlNotInPage(control: Words.Verbatim("Told"), page: Words.Verbatim("Default.aspx")).Shown;
                Ui.WaitFor(() => window.Status?.Contains(why, StringComparison.Ordinal) == true, () => $"the rename to be refused: {window.Status}", TimeSpan.FromMinutes(1));
                Assert.Equal((before, named), (Now(page), Now(code)));
            });

            string Now(string path) => window.EditorArea.Find(path)?.Text.Snapshot.ToString() ?? File.ReadAllText(path);

            void Rename(string old, string name)
            {
                window.EditorArea.CodeEditor.Focus();
                Ui.Run(window, AppActions.Rename);
                Ui.WaitFor(() => window.Assist.Renaming == old, () => $"the rename box on {old}: {window.Status}", TimeSpan.FromMinutes(1));
                window.KeyTextInput(name);
                Ui.Press(window, "ENTER");
            }
        }
        finally
        {
            window.Close();
            TestFolders.Delete(folder);
        }
    }
}
