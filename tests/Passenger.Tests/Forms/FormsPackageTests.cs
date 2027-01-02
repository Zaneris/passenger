using System.Diagnostics;
using System.IO.Compression;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using Passenger.App.Godot;
using Passenger.Core;
using Passenger.Tests.Debugging.Helpers;
using Passenger.TestTables;
using Passenger.WindowsForms.SqlServer.DataFiles;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.Tests.Forms;

/// <summary>The package Passenger.WindowsForms as an app has it: packed, restored from a folder into a package cache with nothing of ours in it, and the app built, run and
/// published with that alone, in a folder where nothing of Passenger's is in reach.</summary>
[AboutMacOS]
[Collection(Beside.Name)]
public sealed class FormsPackageTests
{
    private const string Id = FormsPackage.Id;

    /// <summary>The folder beside an app that has all of ours.</summary>
    private const string Ours = Id;

    /// <summary>What the test's apps are built for.</summary>
    private string framework = FormsPackage.Framework;

    private readonly string folder = PathNames.Canonical(TestFolders.Create("forms-package-"));

    [Theory]
    [InlineData(null)]
    [InlineData(FormsPackage.Oldest)]
    public async Task An_app_builds_runs_and_publishes_with_the_package_alone_and_is_for_windows_what_it_was(string? older)
    {
        framework = older ?? framework;
        string version = await FormsPackage.PackAsync(folder);
        MakeApp(version);

        // For Windows, on whichever system: the very files, with the package and without it.
        foreach (string[] asked in (string[][])[["build", "-r", "win-x64"], ["publish", "-r", "win-x64", "--no-self-contained", "-c", "Release"]])
        {
            IReadOnlyList<string> having = await FormsPackage.WindowsFilesAsync(Path.Combine(folder, "App"), asked), lacking = await FormsPackage.WindowsFilesAsync(Path.Combine(folder, "App"), [.. asked, "-p:Without=true"]);
            Assert.NotEmpty(having);
            Assert.Equal(lacking, having);
        }
        if (OperatingSystem.IsWindows())
        {
            // Its windows open on the desktop there, so on a runner's alone: started as published, and its tests.
            if (TestRun.OnRunner)
            {
                await DotnetAsync("App", "publish", "-o", Path.Combine(folder, "windows"), "-r", FormsPackage.Machine, "--no-self-contained");
                ChildResult shown = await ChildProcesses.RunAsync(ChildProcesses.Command(Path.Combine(folder, "windows", "App.exe"), ["no database"]), cancel: TestContext.Current.CancellationToken);
                Assert.True(shown.ExitCode == 0 && shown.Output.Contains("of the library: True", StringComparison.Ordinal), shown.Output + shown.Error);
                await TestedAsync();
            }
            return;
        }

        // Here, after a build for Windows in the same folder, and again with nothing changed.
        Assert.Contains("warning PWF1001", await DotnetAsync("App", "build", "-p:RunAnalyzers=true"), StringComparison.Ordinal);
        string built = Path.Combine(folder, "App", "bin", "Debug", framework);
        Assert.Equal(["made before Main", "1 of the database", "of the library: True", "arguments one,two", "its own file: True", "one it names alone: False", "ended"], await RunAsync(Path.Combine(built, "App"), "one", "two"));
        Assert.All(Directory.EnumerateFiles(built, "Passenger.*.resources.dll", SearchOption.AllDirectories), each => Assert.StartsWith(Ours, PathNames.Relative(each, built), StringComparison.Ordinal));
        await DotnetAsync("App", "build", "-r", "win-x64");
        await DotnetAsync("App", "build");
        Assert.Equal("2 of the database", (await RunAsync(Path.Combine(built, "App")))[1]);

        // Published for any system's .NET, and for this one.
        string any = Path.Combine(folder, "any"), given = Path.Combine(folder, "one");
        await DotnetAsync("App", "publish", "-o", any);
        // For a person who has no .NET. The other flag keeps the SDK from asking for ASP.NET's runtime too, which nothing here uses.
        await DotnetAsync("App", "publish", "-o", given, "-r", FormsPackage.Machine, "--self-contained", "-p:DisableTransitiveFrameworkReferenceDownloads=true");
        (string one, string started) = OperatingSystem.IsMacOS() ? await BundledAsync(given) : (given, Path.Combine(given, "App"));
        Assert.Equal("3 of the database", (await RunAsync(Path.Combine(any, "App")))[1]);
        Assert.Equal("4 of the database", (await RunAsync(started))[1]);
        if (OperatingSystem.IsMacOS())
        {
            // From the disk's top folder, where the Finder starts every app.
            Assert.Contains("one it names alone: True", await RunAsync(started, display: null, [], from: "/"));

            // Published again after it was tried: what it wrote beside itself is not lost, and not in the new one, which is sealed whole again.
            File.WriteAllText(Path.Combine(one, "entered.db"), "entered");
            await DotnetAsync("App", "publish", "-o", given, "-r", FormsPackage.Machine, "--self-contained", "-p:DisableTransitiveFrameworkReferenceDownloads=true");
            Assert.False(File.Exists(Path.Combine(one, "entered.db")));
            Assert.Equal("entered", File.ReadAllText(Assert.Single(Directory.GetFiles(given, "entered.db", SearchOption.AllDirectories))));
            Assert.Equal(started, (await BundledAsync(given)).Program);
        }
        Assert.False(Directory.Exists(Path.Combine(one, Ours, "runtimes")), "A publish for one system carries the others' libraries");
        Assert.True(File.Exists(Path.Combine(one, Ours, "THIRD-PARTY-NOTICES.txt")), "Whoever is given the app isn't given the licences of what it carries");
        Assert.True(File.Exists(Path.Combine(one, Ours, "ja", "Passenger.Win32.resources.dll")), "The words of what an app runs over are not in its languages");

        // In windows of its own, of an X server that draws to memory: by what the package brings to show them, no test's.
        if (OperatingSystem.IsLinux() && await VirtualDisplays.OpenAsync(TestContext.Current.CancellationToken) is { } display)
        {
            Assert.Equal("5 of the database", (await RunAsync(started, display, []))[1]);
        }

        if (OperatingSystem.IsLinux())
        {
            // Where nobody can see it, that is said in a line, and no code of anybody's is named.
            ProcessStartInfo blind = ChildProcesses.Command(started, []);
            FormsAppRun.AtHome(blind, Path.Combine(folder, "home"));
            blind.Environment.Remove("DISPLAY");
            ChildResult told = await ChildProcesses.RunAsync(blind, cancel: TestContext.Current.CancellationToken);
            Assert.Equal(1, told.ExitCode);
            Assert.Contains("DISPLAY", told.Error, StringComparison.Ordinal);
            Assert.DoesNotContain("   at ", told.Error, StringComparison.Ordinal);
        }

        if (OperatingSystem.IsLinux())
        {
            string moved = Path.Combine(folder, "it's \"$one\" off");
            Directory.Move(one, moved);
            await ListedAsync(moved);
            string needs = Path.Combine(folder, "needs");
            await DotnetAsync("App", "publish", "-o", needs, "-r", FormsPackage.Machine, "--no-self-contained", "-p:DisableTransitiveFrameworkReferenceDownloads=true");
            await SaysWhatLacksAsync(needs);
        }

        // As one file, with what the app itself keeps beside it where it looks for that on Windows.
        string alone = Path.Combine(folder, "alone");
        await DotnetAsync("App", "publish", "-o", alone, "-r", FormsPackage.Machine, "--no-self-contained", "-p:PublishSingleFile=true", "-p:DisableTransitiveFrameworkReferenceDownloads=true");
        Assert.Equal(["App", "App.pdb", "Library.pdb", "note.txt"], Directory.EnumerateFileSystemEntries(alone).Select(each => Path.GetFileName(each)).Order(StringComparer.Ordinal));
        string[] said = await RunAsync(Path.Combine(alone, "App"));
        Assert.EndsWith("of the database", said[1], StringComparison.Ordinal);
        Assert.Contains("its own file: True", said);

        // Visual Basic's own start, as its template writes it, which asks for the Windows account; of a project for 32 bits, as many old ones are.
        MakeVisualBasicApp(version);
        await DotnetAsync("Basic", "build");
        Assert.Equal(["its Startup came", "signed in: True"], await RunAsync(Path.Combine(folder, "Basic", "bin", "Debug", framework, "Basic")));

        await TestedAsync();
    }

    /// <summary>An app of typed data sets, its database's file brought along: what a person enters is there at the next start, from the build and published, and once another version has been put in the published
    /// one's place, as a person puts it there. A Mac's is replaced whole; on Linux a new one is unpacked over it, or it lies where the person may not write.</summary>
    [Fact]
    public async Task An_app_of_typed_data_sets_keeps_what_was_entered_from_the_build_published_and_in_its_next_version()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "On_Windows_the_same_build_goes_on_using_LocalDB is for Windows");
        FormsDataApp.Write(folder, await FormsPackage.PackAsync(folder), framework);
        string project = Path.Combine(folder, FormsDataApp.Name);
        await DotnetAsync(FormsDataApp.Name, "build");
        string built = Path.Combine(project, "bin", "Debug", framework, FormsDataApp.Name);
        Assert.Equal([FormsDataApp.Told(1), FormsDataApp.Told(2)], [.. await StartedAsync(built), .. await StartedAsync(built)]);
        // Named by a folder of its author's machine, it is the one beside the app all the same.
        string config = Path.Combine(project, "App.config");
        File.WriteAllText(built + ".dll.config", OfAuthors(File.ReadAllText(built + ".dll.config")));
        Assert.Equal([FormsDataApp.Told(3)], await StartedAsync(built));

        await PublishedAsync("first");
        File.WriteAllText(Path.Combine(project, "settings.ini"), "sound=off");
        File.WriteAllText(config, OfAuthors(File.ReadAllText(config)));
        await PublishedAsync("second");
        string place = Path.Combine(folder, "My Applications"), installed = await PutAsync("first", place, replaces: true);
        Assert.Equal([FormsDataApp.Told(1), FormsDataApp.Told(2)], [.. await StartedAsync(installed), .. await StartedAsync(installed)]);
        Assert.Equal(installed, await PutAsync("second", place, replaces: OperatingSystem.IsMacOS()));
        Assert.Equal([FormsDataApp.Told(3, "off")], await StartedAsync(installed));
        if (OperatingSystem.IsMacOS())
        {
            ChildResult whole = await ChildProcesses.RunAsync(ChildProcesses.Command("codesign", ["--verify", "--strict", "--deep", Assert.Single(Directory.GetDirectories(place, "*.app"))]), cancel: TestContext.Current.CancellationToken);
            Assert.True(whole.Succeeded, $"What the app saved has broken its seal: {whole.Error}");
            // The developer's own, beside the one that is installed.
            Assert.Equal([FormsDataApp.Told(1, "off"), FormsDataApp.Told(4, "off")], [.. await StartedAsync(Program(Path.Combine(folder, "second"))), .. await StartedAsync(installed)]);
            return;
        }
        string everyones = Path.Combine(folder, "opt"), shared = await PutAsync("first", everyones, replaces: true);
        await MayWriteAsync(everyones, false);
        Assert.Equal([FormsDataApp.Told(1), FormsDataApp.Told(2)], [.. await StartedAsync(shared), .. await StartedAsync(shared)]);
        await MayWriteAsync(everyones, true);
        await PutAsync("second", everyones, replaces: true);
        await MayWriteAsync(everyones, false);
        Assert.Equal([FormsDataApp.Told(3, "off")], await StartedAsync(shared));
        await MayWriteAsync(everyones, true);

        static string OfAuthors(string settings) => settings.Contains("|DataDirectory|", StringComparison.Ordinal) ? settings.Replace("|DataDirectory|", @"C:\Users\author", StringComparison.Ordinal) : throw new InvalidOperationException(settings);

        // As a desktop starts it: from the folder it lies in, and a Mac's app from the disk's top one.
        Task<string[]> StartedAsync(string program) => RunAsync(program, display: null, [], from: program.Contains(".app/", StringComparison.Ordinal) ? "/" : Path.GetDirectoryName(program));

        async Task PublishedAsync(string into) => await DotnetAsync(FormsDataApp.Name, "publish", "-o", Path.Combine(folder, into), "-r", FormsPackage.Machine, "--no-self-contained", "-p:DisableTransitiveFrameworkReferenceDownloads=true");

        static string Program(string published) => OperatingSystem.IsMacOS() ? Path.Combine(Assert.Single(Directory.GetDirectories(published, "*.app")), "Contents", "MacOS", FormsDataApp.Name) : Path.Combine(published, FormsDataApp.Name);

        async Task<string> PutAsync(string version, string into, bool replaces)
        {
            if (replaces && Directory.Exists(into))
            {
                Directory.Delete(into, recursive: true);
            }
            Directory.CreateDirectory(into);
            ChildResult copied = await ChildProcesses.RunAsync(ChildProcesses.Command("cp", ["-R", Path.Combine(folder, version) + "/.", into]), cancel: TestContext.Current.CancellationToken);
            Assert.True(copied.Succeeded, copied.Error);
            return Program(into);
        }

        static async Task MayWriteAsync(string place, bool may) => Assert.True((await ChildProcesses.RunAsync(ChildProcesses.Command("chmod", ["-R", may ? "u+w" : "a-w", place]), cancel: TestContext.Current.CancellationToken)).Succeeded);
    }

    /// <summary>Published for Windows, with the package as without it, the two kinds of app have LocalDB itself: it says so, asked by itself what they entered.</summary>
    [Fact]
    public async Task On_Windows_the_same_build_goes_on_using_LocalDB()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "LocalDB is Windows' alone");
        Assert.SkipUnless(TestRun.OnRunner, "its windows would open on the person's desktop, and its databases be made in their LocalDB");
        await using SqlConnection server = new(SqlServerRig.LocalServer);
        try
        {
            await server.OpenAsync(TestContext.Current.CancellationToken);
        }
        catch (SqlException e)
        {
            Assert.Skip($"This machine has no LocalDB: {e.Message}");
        }
        string version = await FormsPackage.PackAsync(folder);
        MakeApp(version);
        string file = await MadeByLocalDbAsync();
        FormsDataApp.Write(folder, version, framework, file);
        foreach (string app in (string[])["App", FormsDataApp.Name])
        {
            await DotnetAsync(app, "publish", "-o", Path.Combine(folder, "with", app), "-r", FormsPackage.Machine, "--no-self-contained");
        }
        await DotnetAsync("App", "publish", "-o", Path.Combine(folder, "without", "App"), "-r", FormsPackage.Machine, "--no-self-contained", "-p:Without=true");
        string having = Path.Combine(folder, "with", "App", "App.exe"), orders = Path.Combine(folder, "with", FormsDataApp.Name);
        Assert.Equal(["1 of the database", "2 of the database", "3 of the database"], [(await StartedAsync(having))[1], (await StartedAsync(having))[1], (await StartedAsync(Path.Combine(folder, "without", "App", "App.exe")))[1]]);
        Assert.Equal(3, await AskAsync("SELECT COUNT(*) FROM Packed.dbo.starts"));

        Assert.Equal([FormsDataApp.Told(1), FormsDataApp.Told(2)], [.. await StartedAsync(Path.Combine(orders, FormsDataApp.Name + ".exe")), .. await StartedAsync(Path.Combine(orders, FormsDataApp.Name + ".exe"))]);
        Assert.Equal(1, await AskAsync($"SELECT COUNT(*) FROM sys.master_files WHERE physical_name = N'{Path.Combine(orders, "Shop.mdf")}'"));
        Assert.Empty(Directory.GetFiles(folder, "*.mdf.db", SearchOption.AllDirectories));

        // As Visual Studio makes one: a file of LocalDB's own, which a server for another system's paths are in is none. It is read here too as elsewhere, by ours.
        async Task<string> MadeByLocalDbAsync()
        {
            string made = Path.Combine(folder, "Shop.mdf");
            await using SqlConnection maker = new(SqlServerRig.LocalServer);
            await maker.OpenAsync(TestContext.Current.CancellationToken);
            foreach (string batch in FormsDataApp.Script.Split("\nGO\n").Prepend("USE ShopMade").Prepend($"CREATE DATABASE ShopMade ON (NAME = ShopMade, FILENAME = N'{made}')").Append("USE master").Append("ALTER DATABASE ShopMade SET SINGLE_USER WITH ROLLBACK IMMEDIATE").Append("EXEC sp_detach_db 'ShopMade', 'true'"))
            {
                await using SqlCommand command = new(batch, maker);
                await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            }
            SqlConnection.ClearAllPools();
            using DataFile read = new(made);
            read.Check();
            Contents contents = new(read);
            Assert.Equal([("dbo.Customers", 2), ("dbo.Orders", 1), ("SalesLT.Orders", 2), ("SalesLT.SalesOrderDetail", 1)], contents.Tables.Select(each => (InSchema.Shown(each.Name), contents.RowsOf(each).Count())).Order());
            Assert.Contains("Žlutý kůň", contents.RowsOf(contents.Tables.Single(each => each.Name == "Customers")).SelectMany(row => row));
            return made;
        }

        async Task<object?> AskAsync(string sql)
        {
            await using SqlCommand command = new(sql, server);
            return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        }

        static async Task<string[]> StartedAsync(string program)
        {
            ChildResult ended = await ChildProcesses.RunAsync(ChildProcesses.Command(program, [], Path.GetDirectoryName(program)), cancel: TestContext.Current.CancellationToken);
            Assert.True(ended.ExitCode == 0, $"{program} ended with {ended.ExitCode}: {ended.Output}{ended.Error}");
            return ended.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }
    }

    /// <summary>The app's tests by dotnet test, as a person or a workflow runs them, with no display: they reach the package through the app alone. One asks for a thread of one
    /// apartment, which NUnit skips off Windows.</summary>
    private async Task TestedAsync()
    {
        MakeTests();
        ProcessStartInfo tests = ChildProcesses.DotnetCommand(["test", Path.Combine(folder, "Tests"), "-nologo", "--logger", "trx;LogFileName=own.trx", "--results-directory", folder], folder);
        tests.Environment.Remove("DISPLAY");
        ChildResult tested = await ChildProcesses.RunAsync(tests, cancel: TestContext.Current.CancellationToken);
        Assert.True(tested.ExitCode == 0, tested.Output + tested.Error);
        Assert.Equal(["Passed", "Passed"], XDocument.Load(Path.Combine(folder, "own.trx")).Descendants().Where(each => each.Name.LocalName == "UnitTestResult").Select(each => each.Attribute("outcome")?.Value));
        Assert.DoesNotContain("PWF0002", tested.Output, StringComparison.Ordinal);
    }

    /// <summary>An app for a Mac is one a Mac takes whole, by its own word; where its files are, and its program.</summary>
    private async Task<(string Files, string Program)> BundledAsync(string published)
    {
        string bundle = Assert.Single(Directory.GetDirectories(published, "*.app")), contents = Path.Combine(bundle, "Contents"), program = Path.Combine(contents, "MacOS", "App");
        Assert.Equal("Shop Till.app", Path.GetFileName(bundle));
        ChildResult sealedWhole = await ChildProcesses.RunAsync(ChildProcesses.Command("codesign", ["--verify", "--strict", "--deep", bundle]), cancel: TestContext.Current.CancellationToken);
        Assert.True(sealedWhole.Succeeded, sealedWhole.Error);
        ChildResult read = await ChildProcesses.RunAsync(ChildProcesses.Command("plutil", ["-extract", "CFBundleIconFile", "raw", Path.Combine(contents, "Info.plist")]), cancel: TestContext.Current.CancellationToken);
        Assert.True(File.Exists(Path.Combine(contents, "Resources", read.Output.Trim())), read.Output + read.Error);
        return (Path.Combine(contents, "Resources", "app"), program);
    }

    /// <summary>An app that needs a .NET the machine lacks says so in a box where the menu starts it, by the app's name and .NET's number and in the person's language, as only a
    /// terminal hears .NET's own words.</summary>
    private async Task SaysWhatLacksAsync(string published)
    {
        string home = Path.Combine(folder, "home"), shown = Path.Combine(folder, "shown.txt"), script = Path.Combine(published, "install.sh");
        string boxes = Path.GetDirectoryName(StandInProgram.Write(Path.Combine(folder, "boxes", "zenity"), $"#!/bin/sh\n{TestFolders.RecordsSh(shown)}\n"))!;
        Assert.True((await AskAsync("en_US.UTF-8")).Succeeded);
        Assert.Contains($"Exec=\"{script}\" --start", File.ReadAllLines(Path.Combine(home, "data", "applications", "app.desktop")));
        const int NoNet = 131;
        Assert.Equal(NoNet, (await AskAsync("en_US.UTF-8", "--start")).ExitCode);
        Assert.Equal(NoNet, (await AskAsync("de_CH.UTF-8", "--start")).ExitCode);
        string[] said = File.ReadAllLines(shown);
        Assert.Equal(2, said.Length);
        Assert.All(said, each => Assert.Contains($".NET {framework["net".Length..framework.IndexOf('.', StringComparison.Ordinal)]}", each, StringComparison.Ordinal));
        Assert.All(said, each => Assert.Contains("--text=Shop Till", each, StringComparison.Ordinal));
        Assert.NotEqual(said[0], said[1]);

        // An app that ends by that code of its own accord an hour later lacks nothing.
        string later = Path.Combine(folder, "later");
        StandInProgram.Write(Path.Combine(boxes, "date"), $"#!/bin/sh\ncat '{later}' 2>/dev/null || echo 0\n[ -s '{later}' ] || echo 3600 > '{later}'\n");
        Assert.Equal(NoNet, (await AskAsync("en_US.UTF-8", "--start")).ExitCode);
        Assert.True(File.Exists(later), "The script asked for no time");
        Assert.Equal(said, File.ReadAllLines(shown));

        async Task<ChildResult> AskAsync(string language, params string[] arguments)
        {
            ProcessStartInfo start = ChildProcesses.Command(script, arguments);
            FormsAppRun.AtHome(start, home);
            start.Environment["PATH"] = $"{boxes}:{start.Environment["PATH"]}";
            start.Environment["LANG"] = language;
            start.Environment[RuntimeVariables.Root] = boxes;
            foreach (string other in new[] { "LC_ALL", "LC_MESSAGES", RuntimeVariables.RootFor("x64"), RuntimeVariables.RootFor("arm64") })
            {
                start.Environment.Remove(other);
            }
            return await ChildProcesses.RunAsync(start, cancel: TestContext.Current.CancellationToken);
        }
    }

    /// <summary>An app for Linux is put among a person's by its script, wherever its folder lies and whatever that is called, and taken out again.</summary>
    private async Task ListedAsync(string published)
    {
        string home = Path.Combine(folder, "home"), entry = Path.Combine(home, "data", "applications", "app.desktop");
        await InstallAsync();
        string[] says = File.ReadAllLines(entry);
        Assert.Contains("Name=Shop Till", says);
        Assert.Contains("Path=" + published, says);
        Assert.Contains("Icon=" + Path.Combine(published, "app.png"), says);
        // As a desktop reads it: a text whose \\ is one \, then a command's word between its quotes.
        string command = says.Single(line => line.StartsWith("Exec=", StringComparison.Ordinal))["Exec=\"".Length..^1].Replace("\\\\", "\\", StringComparison.Ordinal);
        Assert.Equal(Path.Combine(published, "App"), command.Replace("\\\"", "\"", StringComparison.Ordinal).Replace("\\$", "$", StringComparison.Ordinal));
        await InstallAsync("--uninstall");
        Assert.False(File.Exists(entry));
        Assert.True(File.Exists(Path.Combine(published, "App")));

        async Task InstallAsync(params string[] arguments)
        {
            ProcessStartInfo start = ChildProcesses.Command(Path.Combine(published, "install.sh"), arguments);
            FormsAppRun.AtHome(start, home);
            ChildResult ran = await ChildProcesses.RunAsync(start, cancel: TestContext.Current.CancellationToken);
            Assert.True(ran.Succeeded, ran.Output + ran.Error);
        }
    }

    /// <summary>What can't run off Windows is named by the build, and never found out at a start.</summary>
    [Theory]
    [InlineData("PWF0005", "net9.0-windows", "", "")]
    [InlineData("PWF0006", "", "<UseWPF>true</UseWPF>", "")]
    [InlineData("PWF0008", "", "", "linux-musl-x64")]
    public async Task What_cannot_run_here_ends_its_build_by_name(string code, string other, string property, string system)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "a build on Windows is for Windows");
        string version = await FormsPackage.PackAsync(folder);
        string project = Path.Combine(folder, "App");
        Directory.CreateDirectory(project);
        File.WriteAllText(Path.Combine(project, "App.csproj"), FormsPackage.Project(version, other.Length == 0 ? framework : other, property, string.Empty));
        File.WriteAllText(Path.Combine(project, "Program.cs"), "System.Windows.Forms.Application.Run(new System.Windows.Forms.Form());");
        // Asked of the targets alone, as no reference pack of another .NET need be on this machine.
        ChildResult told = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["msbuild", Path.Combine(project, "App.csproj"), "-nologo", "-t:HoldToServedOffWindows", .. await RestoredAsync(version), .. system.Length == 0 ? Array.Empty<string>() : [$"-p:RuntimeIdentifier={system}"]], project), cancel: TestContext.Current.CancellationToken);
        Assert.NotEqual(0, told.ExitCode);
        Assert.Contains($"error {code}", told.Output, StringComparison.Ordinal);
    }

    /// <summary>Nothing in the package says where it was made: neither this repository's folder, nor the account.</summary>
    [Fact]
    public async Task The_package_names_what_it_carries_and_the_notices_go_with_it()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "what Windows Forms is written over is made on macOS and Linux");
        string version = await FormsPackage.PackAsync(folder);
        using ZipArchive package = await ZipFile.OpenReadAsync(Path.Combine(folder, "feed", $"{Id}.{version}.nupkg"), TestContext.Current.CancellationToken);
        string[] names = [.. package.Entries.Select(entry => entry.FullName)];
        using StreamReader notices = new((package.GetEntry("THIRD-PARTY-NOTICES.txt") ?? throw new InvalidOperationException("the package has no notices")).Open());
        string said = await notices.ReadToEndAsync(TestContext.Current.CancellationToken);
        Assert.All(["Avalonia", "SkiaSharp", "HarfBuzzSharp", "Microsoft.WindowsDesktop.App.Runtime.win-arm64", "Microsoft.SqlServer.TransactSql.ScriptDom", "SQLite", "Selawik"], each => Assert.Contains(each, said, StringComparison.Ordinal));
        Assert.All([$"tools/net{Environment.Version.Major}.0/winforms/System.Windows.Forms.dll", "tools/layer/Passenger.FormsLayer.dll", "tools/sql/Passenger.WindowsForms.SqlServer.dll", "README.md", "analyzers/dotnet/Passenger.WindowsForms.Analyzers.dll", "analyzers/dotnet/ja/Passenger.WindowsForms.Analyzers.resources.dll", "analyzers/dotnet/Passenger.WindowsForms.Fixes.dll", "analyzers/dotnet/ja/Passenger.WindowsForms.Fixes.resources.dll", "build/Passenger.WindowsForms.globalconfig"], each => Assert.Contains(each, names));
        // What nobody is to read in it: tools/check-package.py looks into the package a release makes too.
        if (Programs.OnPath("python3") is not null)
        {
            string made = Path.Combine(folder, "feed", $"{Id}.{version}.nupkg"), planted = Path.Combine(folder, "planted.nupkg");
            ChildResult looked = await LookedIntoAsync(made);
            Assert.True(looked.Succeeded, looked.Output + looked.Error);
            foreach (string text in (string[])[File.ReadLines(Path.Combine(Debuggees.Root, "LICENSE")).Single(line => line.StartsWith("Copyright", StringComparison.Ordinal)), "someone@example.com", Path.Combine(Debuggees.Root, "src")])
            {
                File.Copy(made, planted, overwrite: true);
                AddTo(planted, "tools/more.txt", text);
                Assert.False((await LookedIntoAsync(planted)).Succeeded, $"A package that holds \"{text}\" is let through");
            }
        }
        // An editor has a compiler of its own, and the command line has none of an editor's library.
        Assert.DoesNotContain(names, each => each.Contains("Microsoft.CodeAnalysis", StringComparison.Ordinal));
        // What is Windows' alone, or nobody's off it.
        Assert.DoesNotContain(names, each => each.Contains("Avalonia.Win32", StringComparison.Ordinal) || each.Contains("av_libglesv2", StringComparison.Ordinal) || each.EndsWith("winforms/System.Management.dll", StringComparison.Ordinal));
    }

    private static Task<ChildResult> LookedIntoAsync(string package) => ChildProcesses.RunAsync(ChildProcesses.Command("python3", ["-I", "-B", Path.Combine(Debuggees.Root, "tools", "check-package.py"), package, "--systems", FormsPackage.Machine, "--working-build"]), cancel: TestContext.Current.CancellationToken);

    private static void AddTo(string package, string name, string text)
    {
        using ZipArchive opened = ZipFile.Open(package, ZipArchiveMode.Update);
        using StreamWriter written = new(opened.CreateEntry(name).Open());
        written.Write(text);
    }

    /// <summary>The package as a restore lays it, and the targets' own import, for a question asked with no restore.</summary>
    private async Task<string[]> RestoredAsync(string version)
    {
        string laid = Path.Combine(folder, "laid");
        await ZipFile.ExtractToDirectoryAsync(Path.Combine(folder, "feed", $"{Id}.{version}.nupkg"), laid, TestContext.Current.CancellationToken);
        return [$"-p:CustomAfterMicrosoftCommonTargets={Path.Combine(laid, "build", Id + ".targets")}"];
    }

    /// <summary>An app as its author on Windows has it: a form made before Main, its data in LocalDB, and a form of a library that names no package.</summary>
    private void MakeApp(string version)
    {
        string app = Path.Combine(folder, "App"), library = Path.Combine(folder, "Library");
        Directory.CreateDirectory(app);
        Directory.CreateDirectory(library);
        File.WriteAllText(Path.Combine(app, "App.csproj"), FormsPackage.Project(version, framework, "<AssemblyTitle>Shop Till</AssemblyTitle><ApplicationIcon>till.ico</ApplicationIcon>", FormsPackage.Of("Microsoft.Data.SqlClient") + FormsPackage.Of("Microsoft.Bcl.Cryptography") + "<Content Include=\"note.txt\" CopyToOutputDirectory=\"PreserveNewest\" /><ProjectReference Include=\"../Library/Library.csproj\" />"));
        File.WriteAllText(Path.Combine(app, "note.txt"), "a note");
        File.Copy(Path.Combine(Debuggees.Root, "src", "Passenger.App", "Assets", "Passenger.ico"), Path.Combine(app, "till.ico"));
        File.WriteAllText(Path.Combine(library, "Library.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>{framework}</TargetFramework>
                <UseWindowsForms>true</UseWindowsForms>
                <EnableWindowsTargeting>true</EnableWindowsTargeting>
                <ImplicitUsings>enable</ImplicitUsings>
              </PropertyGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(library, "Own.cs"), "namespace Library; public class Own : Form { public static string Path => System.IO.Path.GetFullPath(@\"C:\\Data\"); public Own() => Text = \"of the library\"; }");
        File.WriteAllText(Path.Combine(app, "Program.cs"), """
            using System.Runtime.InteropServices;
            using Microsoft.Data.SqlClient;

            internal static class Program
            {
                [DllImport("kernel32.dll")]
                private static extern nint CreateRemoteThread(nint program);

                // A thread in another program: nobody answers this one off Windows, nor will, and the build says so.
                public static void Never() => CreateRemoteThread(0);

                private const string Server = @"Data Source=(LocalDB)\MSSQLLocalDB;Integrated Security=True;";

                private static readonly Form First = new() { Text = "made before Main" };

                [STAThread]
                private static void Main(string[] arguments)
                {
                    // More nodes than fit, where a designer puts a tree: Windows Forms makes it as wide as a number can be while it puts them in (#3880).
                    TreeView tree = new() { Bounds = new Rectangle(12, 12, 160, 130) };
                    tree.Nodes.AddRange([.. Enumerable.Range(1, 40).Select(each => new TreeNode($"Node {each}"))]);
                    First.Controls.Add(tree);
                    First.Shown += (_, _) =>
                    {
                        Console.WriteLine(First.Text);
                        Console.WriteLine($"{(arguments is ["no database"] ? "none" : Ask())} of the database");
                        using Library.Own own = new();
                        own.Shown += (_, _) => own.BeginInvoke(own.Close);
                        own.ShowDialog(First);
                        Console.WriteLine($"{own.Text}: {Thread.CurrentThread.GetApartmentState() == ApartmentState.STA}");
                        First.BeginInvoke(First.Close);
                    };
                    Application.Run(First);
                    Console.WriteLine($"arguments {string.Join(',', arguments)}");
                    Console.WriteLine($"its own file: {File.Exists(Path.Combine(AppContext.BaseDirectory, "note.txt"))}");
                    Console.WriteLine($"one it names alone: {File.Exists("note.txt")}");
                    Console.WriteLine("ended");
                }

                private static object Ask()
                {
                    using (SqlConnection server = new(Server))
                    {
                        server.Open();
                        using SqlCommand make = new("IF DB_ID('Packed') IS NULL CREATE DATABASE Packed", server);
                        make.ExecuteNonQuery();
                    }
                    using SqlConnection shop = new(Server + "Initial Catalog=Packed");
                    shop.Open();
                    using SqlCommand count = new("IF OBJECT_ID('starts') IS NULL CREATE TABLE starts (id int IDENTITY PRIMARY KEY); INSERT INTO starts DEFAULT VALUES; SELECT COUNT(*) FROM starts", shop);
                    return count.ExecuteScalar();
                }
            }
            """);
    }

    private void MakeTests()
    {
        string tests = Path.Combine(folder, "Tests");
        Directory.CreateDirectory(tests);
        File.WriteAllText(Path.Combine(tests, "Tests.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>{framework}</TargetFramework>
                <UseWindowsForms>true</UseWindowsForms>
                <EnableWindowsTargeting>true</EnableWindowsTargeting>
                <ImplicitUsings>enable</ImplicitUsings>
                <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="Microsoft.NET.Test.Sdk" Version="{TestPackages.TestSdk}" />
                <PackageReference Include="NUnit" Version="{TestPackages.NUnit}" />
                <PackageReference Include="NUnit3TestAdapter" Version="{TestPackages.NUnitAdapter}" />
                <ProjectReference Include="../App/App.csproj" />
              </ItemGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(tests, "OwnTests.cs"), """
            using NUnit.Framework;

            public class OwnTests
            {
                [Test]
                public void A_form_is_shown_and_pressed() => Press();

                [Test, Apartment(ApartmentState.STA)]
                public void One_is_on_a_thread_of_one_apartment() => Press();

                private static void Press()
                {
                    int pressed = 0;
                    using Library.Own form = new() { BackColor = Color.Blue };
                    using Button button = new();
                    button.Click += (_, _) => { pressed++; form.Close(); };
                    form.Controls.Add(button);
                    form.Shown += (_, _) => form.BeginInvoke(button.PerformClick);
                    form.ShowDialog();
                    Assert.That(pressed, Is.EqualTo(1));
                }
            }
            """);
    }

    private void MakeVisualBasicApp(string version)
    {
        string app = Path.Combine(folder, "Basic");
        Directory.CreateDirectory(app);
        File.WriteAllText(Path.Combine(app, "Basic.vbproj"), FormsPackage.Project(version, framework, "<StartupObject>Sub Main</StartupObject><MyType>WindowsForms</MyType><PlatformTarget>x86</PlatformTarget>", "<Import Include=\"System.Windows.Forms\" />"));
        File.WriteAllText(Path.Combine(app, "App.vb"), """
            Namespace My
                Partial Friend Class MyApplication
                    Public Sub New()
                        MyBase.New(Global.Microsoft.VisualBasic.ApplicationServices.AuthenticationMode.Windows)
                        Me.IsSingleInstance = False
                        Me.EnableVisualStyles = True
                        Me.ShutdownStyle = Global.Microsoft.VisualBasic.ApplicationServices.ShutdownMode.AfterMainFormCloses
                    End Sub
                    Protected Overrides Sub OnCreateMainForm()
                        Me.MainForm = Global.Basic.First
                    End Sub
                    Private Sub Begins(sender As Object, e As Global.Microsoft.VisualBasic.ApplicationServices.StartupEventArgs) Handles Me.Startup
                        Global.System.Console.WriteLine("its Startup came")
                    End Sub
                End Class
            End Namespace
            Public Class First
                Inherits Form
                Private Sub Came(sender As Object, e As EventArgs) Handles Me.Shown
                    Console.WriteLine($"signed in: {My.User.IsAuthenticated}")
                    BeginInvoke(Sub() Close())
                End Sub
            End Class
            """);
    }

    private async Task<string> DotnetAsync(string project, params string[] asked)
    {
        ChildResult ran = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand([asked[0], Path.Combine(folder, project), "-nologo", .. asked[1..]], folder), cancel: TestContext.Current.CancellationToken);
        Assert.True(ran.ExitCode == 0, ran.Output + ran.Error);
        return ran.Output;
    }

    /// <summary>The app started as a person starts it, by its own file, its windows shown to nobody by .NET's hook for what runs before a program; what it says.</summary>
    private Task<string[]> RunAsync(string program, params string[] arguments) => RunAsync(program, display: null, arguments);

    /// <summary>What an app says until it ends by itself: seen by nobody, or on an X server's display.</summary>
    private async Task<string[]> RunAsync(string program, string? display, string[] arguments, string? from = null)
    {
        ProcessStartInfo start = ChildProcesses.Command(program, arguments, from);
        FormsAppRun.AtHome(start, Path.Combine(folder, "home"));
        Directory.CreateDirectory(Path.Combine(folder, "home"));
        if (display is null)
        {
            FormsAppRun.Unseen(start, $"nobody-{Guid.NewGuid():N}"[..20]);
        }
        else
        {
            start.Environment["DISPLAY"] = display;
        }
        ChildResult ended = await ChildProcesses.RunAsync(start, cancel: TestContext.Current.CancellationToken);
        Assert.True(ended.ExitCode == 0, $"the app ended with {ended.ExitCode}: {ended.Output}{ended.Error}");
        return ended.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
