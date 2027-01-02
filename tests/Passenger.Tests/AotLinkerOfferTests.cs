using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>A publish with native AOT on Windows offers the package that links the app there: put into the project and taken out by Undo, gone
/// without, which is kept for the project until its Publish dialog says otherwise, or called off. Whether the publish then ends well is
/// <c>tests/Passenger.AotLinkerTests</c>' to hold: here the AOT compiler's own packages are none's to restore.</summary>
public sealed class AotLinkerOfferTests(AotLinkerOfferTests.Hello hello) : IClassFixture<AotLinkerOfferTests.Hello>
{
    internal const string Profile = "Small";

    [AvaloniaFact]
    public void A_publish_with_native_aot_offers_the_package_that_links_it_once_a_project()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The package links on Windows, and a publish elsewhere offers nothing");
        using IDisposable hang = Limits.BeginHang();
        MainWindow window = hello.Open(null, languageServer: false);
        string project = PathNames.Canonical(hello.PathOf("Hello.csproj")), written = File.ReadAllText(project);
        Flow.Step("called off, nothing is published and the project stays as it is", () =>
        {
            Task<BuildOutcome> publish = Published();
            Asked().Close(null);
            Assert.Equal(BuildStatus.Stopped, Ended(publish).Status);
            Assert.Equal(written, File.ReadAllText(project));
        });
        Flow.Step("added, the project names it and is published, and Undo takes it out", () =>
        {
            Task<BuildOutcome> publish = Published();
            Ui.ClickButton(Asked(), LaunchWords.AddAotLinkerAnswer.Shown);
            Assert.NotEqual(BuildStatus.NotStarted, Ended(publish).Status);
            Assert.Contains($"Include=\"{AotLinkerPackage.Id}\" Version=\"{AotLinkerPackage.Version}\"", File.ReadAllText(project), StringComparison.Ordinal);
            // It has the package now, so nothing is asked.
            Assert.NotEqual(BuildStatus.Stopped, Ended(Published()).Status);
            // Taken back in the project's file, as in any it changed.
            window.OpenFile(project);
            Ui.Settle();
            window.Confirm = (_, _, _) => Task.FromResult(true);
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => File.ReadAllText(project) == written, () => $"Undo to take the package out of the project ({window.Status}):\n{File.ReadAllText(project)}");
        });
        Flow.Step("without it, the publish goes on, and the next one doesn't ask", () =>
        {
            Task<BuildOutcome> publish = Published();
            Ui.ClickButton(Asked(), LaunchWords.WithoutAotLinkerAnswer.Shown);
            Assert.NotEqual(BuildStatus.Stopped, Ended(publish).Status);
            Assert.NotEqual(BuildStatus.Stopped, Ended(Published()).Status);
            Assert.Equal(written, File.ReadAllText(project));
        });
        Flow.Step("the Publish dialog says so, and ticked there it is asked again", () =>
        {
            PublishDialog dialog = window.ShowPublish(project)!;
            Ui.WaitFor(() => dialog.AotLinkerBox.IsVisible, "the profile to be read as one with native AOT");
            Assert.False(dialog.AotLinkerBox.IsChecked);
            Ui.Click(dialog.AotLinkerBox);
            dialog.Close();
            Task<BuildOutcome> publish = Published();
            Asked().Close(null);
            Assert.Equal(BuildStatus.Stopped, Ended(publish).Status);
        });
        window.Close();

        Task<BuildOutcome> Published() => window.Builds.PublishAsync(new PublishRequest(project, Profile));

        ChoiceDialog Asked()
        {
            Ui.WaitFor(() => window.OwnedWindows.OfType<ChoiceDialog>().Any(d => d.IsVisible), "the publish to offer the package", TimeSpan.FromMinutes(1));
            return DialogButtonsTests.Check(window.OwnedWindows.OfType<ChoiceDialog>().Single(d => d.IsVisible));
        }

        static BuildOutcome Ended(Task<BuildOutcome> publish) => Ui.Await(publish, "the publish to end", TimeSpan.FromMinutes(5));
    }

    /// <summary>A console app with a profile for native AOT, and a feed that has the package, with nothing in it.</summary>
    public sealed class Hello : SharedProject
    {
        public Hello()
            : base("aot-offer-")
        {
            TestFolders.Write(Folder, "Program.cs", "System.Console.WriteLine(\"Hello\");\n");
            TestFolders.Write(Folder, "Hello.csproj", $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <OutputType>Exe</OutputType>
                    <TargetFramework>{TestProjects.Framework}</TargetFramework>
                  </PropertyGroup>
                </Project>

                """);
            TestFolders.Write(Folder, $"Properties/PublishProfiles/{Profile}.pubxml", """
                <Project>
                  <PropertyGroup>
                    <PublishAot>true</PublishAot>
                    <RuntimeIdentifier>win-x64</RuntimeIdentifier>
                    <PublishDir>out/</PublishDir>
                  </PropertyGroup>
                </Project>

                """);
            // The package here is empty, so it goes into a store of the folder's own: in the machine's it would stand for the real one of its version.
            TestFolders.Write(Folder, "nuget.config",
                "<configuration>\n  <packageSources><clear /><add key=\"local\" value=\"feed\" /></packageSources>\n  <config><add key=\"globalPackagesFolder\" value=\"packages\" /></config>\n</configuration>\n");
            Directory.CreateDirectory(Path.Combine(Folder, "feed"));
            File.WriteAllBytes(Path.Combine(Folder, "feed", $"{AotLinkerPackage.Id}.{AotLinkerPackage.Version}.nupkg"), StandInFeed.Package(AotLinkerPackage.Id, AotLinkerPackage.Version));
        }
    }
}
