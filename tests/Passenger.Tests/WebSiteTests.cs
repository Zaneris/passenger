using Avalonia.Headless.XUnit;
using Passenger.App;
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
}
