using System.Buffers.Binary;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Passenger.Core;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests;

/// <summary>What the tools' recipes share is written once: a fetch of another project's file, and the Godot commit the
/// GDScript port's tables are read at, in tools/fetched.py; a failure said, the checkout's root and a Release publish in
/// tools/release-common.sh, and there too a command an outside signing service answers, tried again while it fails it,
/// in outside_service; the .NET every workflow installs in .github/actions/dotnet; each Python script writes its
/// standard output and error as UTF-8 by the same two lines, and puts a module it loads from its file in sys.modules
/// first, read from the scripts as written, comments passed over. No package is named under a condition. The tools follow no symbolic link: the repository holds
/// none, as git's index says, and a tool given a folder stops at one in it (tools/unlinked.py), each run as a recipe runs
/// it. Every pin is one just versions reads, each supported program's version is written in tools/supported-versions.json
/// alone, and the release's own file is read as tools/release-file.py writes it. Git and the tools run here, so the class runs
/// on each system.</summary>
[Collection(Beside.Name)]
public sealed partial class ToolsRulesTests
{
    /// <summary>Another project's own tests, fetched and built as they stand, run by a person's hand alone: a workflow or a recipe that ran them would build what somebody else wrote where a
    /// release is made.</summary>
    [Fact]
    public void Windows_Forms_own_tests_are_run_by_hand_alone()
    {
        const string Tool = "forms-own-tests";
        string root = Debuggees.Root;
        string[] named = [.. Directory.GetFiles(Path.Combine(root, ".github"), "*", SearchOption.AllDirectories).Concat(Directory.GetFiles(Path.Combine(root, "tools"), "*.sh")).Concat(Directory.GetFiles(Path.Combine(root, "tools"), "*.py"))
            .Where(path => File.ReadAllText(path).Contains(Tool, StringComparison.Ordinal)).Select(path => Path.GetRelativePath(root, path))];
        Assert.Empty(named);
        // The recipe's own two lines, and no other recipe's.
        string[] lines = [.. File.ReadLines(Path.Combine(root, "justfile")).Where(line => !line.StartsWith('#') && line.Contains(Tool, StringComparison.Ordinal))];
        Assert.Equal(2, lines.Length);
        Assert.DoesNotContain(Tool, File.ReadAllText(Path.Combine(root, "Passenger.slnx")), StringComparison.Ordinal);
    }

    /// <summary>No Python recipe but fetched.py opens an address or names Godot's commit: one fetching by itself keeps a
    /// file cut short as whole, and one naming the commit again reads its table from another Godot once the port moves.</summary>
    [Fact]
    public void Every_recipe_fetches_through_fetched_and_names_Godots_commit_there_alone()
    {
        string tools = Path.Combine(Debuggees.Root, "tools");
        string commit = GodotCommit().Match(File.ReadAllText(Path.Combine(tools, "fetched.py"))).Groups[1].Value;
        Assert.True(commit.Length == 40, "tools/fetched.py names no GODOT_COMMIT, which the Godot recipes read their sources at");
        List<string> found = Lines(tools, "*.py", "fetched.py", "#", line => line.Contains("urlopen(", StringComparison.Ordinal) || line.Contains(commit, StringComparison.Ordinal));
        Assert.True(found.Count == 0, "A recipe fetches by itself or names Godot's commit again, so a fetch cut short is kept as whole, or one table "
            + $"is read from another Godot than the rest: fetch through fetched.cached or fetched.godot, and read fetched.GODOT_COMMIT:\n{string.Join('\n', found)}");
    }

    /// <summary>No shell script of the tools' own folder but release-common.sh says a failure or publishes a project by its
    /// own words, and none sourcing it finds the checkout's root by hand: a publish of its own restores what no lock file
    /// pins and leaves MSBuild's nodes running. tools/linux/install.sh, which goes out alone in Linux's archive, keeps its own.</summary>
    [Fact]
    public void Every_release_script_fails_finds_its_root_and_publishes_through_release_common()
    {
        string tools = Path.Combine(Debuggees.Root, "tools");
        List<string> found = Lines(tools, "*.sh", "release-common.sh", "#", line => FailDeclared().IsMatch(line) || line.Contains("dotnet publish", StringComparison.Ordinal));
        foreach (string script in Directory.EnumerateFiles(tools, "*.sh").Order(StringComparer.Ordinal))
        {
            string[] lines = File.ReadAllLines(script);
            if (lines.Any(line => line.Contains("release-common.sh\"", StringComparison.Ordinal) && line.TrimStart().StartsWith('.')))
            {
                found.AddRange(lines.Index().Where(line => line.Item.Contains("$(dirname \"$0\")/..", StringComparison.Ordinal))
                    .Select(line => $"tools/{Path.GetFileName(script)}:{line.Index + 1}: {line.Item.Trim()}"));
            }
        }
        Assert.True(found.Count == 0, "A release script says a failure, finds the checkout or publishes by its own words, so it fails unlike the rest, "
            + $"or its publish restores unlocked and leaves MSBuild's nodes running: take fail, checkout_root and publish_project from release-common.sh:\n{string.Join('\n', found)}");
    }

    /// <summary>No project names a package under a condition: a lock file holds one list of them, so one named on some systems alone has a
    /// restore by it refused on the others (NU1004), as CI and a release restore. What Directory.Build.props gives src alone goes by the
    /// project's place, the same on each.</summary>
    [Fact]
    public void No_package_is_named_under_a_condition_as_a_lock_file_holds_the_same_on_every_system()
    {
        string props = Path.Combine(Debuggees.Root, "Directory.Build.props");
        List<string> found = [];
        foreach (string file in ((string[])["src", "tests", "tools"]).SelectMany(folder => Directory.EnumerateFiles(Path.Combine(Debuggees.Root, folder), "*.*proj", SearchOption.AllDirectories)).Append(props))
        {
            found.AddRange(XDocument.Load(file).Descendants("PackageReference").Where(package => package.AncestorsAndSelf().Any(held => held.Attribute("Condition") is { } condition
                && !(file == props && condition.Value.Contains("$(MSBuildProjectDirectory", StringComparison.Ordinal)))).Select(package => $"{PathNames.Relative(file, Debuggees.Root)}: {package.Attribute("Include")?.Value}"));
        }
        Assert.True(found.Count == 0, "A package is named under a condition, so a clean machine of another system can't restore the solution by its lock files: name it on every system, "
            + $"and put the condition on what uses it:\n{string.Join('\n', found)}");
    }

    /// <summary>Every command an outside signing service answers in the tools and workflows (codesign with --timestamp,
    /// notarytool, stapler, signtool and vpk's pack, which runs signtool) goes through release-common.sh's outside_service
    /// with its tool's judge, or package-mac.sh's apple_service, its dry run's door to it, so a moment's failure of the
    /// service is tried again: one run bare failed 0.5.8's Release on "The timestamp service is not available." partway
    /// through signing the app. A command's continued lines are read as one.</summary>
    [Fact]
    public void Every_command_an_outside_service_answers_runs_through_outside_service()
    {
        string root = Debuggees.Root;
        string tools = Path.Combine(root, "tools");
        string github = Path.Combine(root, ".github");
        string mac = Path.Combine(tools, "package-mac.sh");
        string[] files =
        [
            .. Directory.EnumerateFiles(tools, "*.sh", SearchOption.AllDirectories),
            .. Directory.EnumerateFiles(tools, "*.py", SearchOption.AllDirectories),
            .. Directory.EnumerateFiles(github, "*.yml", SearchOption.AllDirectories),
            Path.Combine(root, "justfile"),
        ];
        Dictionary<string, int> through = OutsideServiceCommands.Select(each => each.Judge).Distinct().ToDictionary(judge => judge, _ => 0);
        List<string> found = [];
        foreach (string file in files.Order(StringComparer.Ordinal))
        {
            string[] lines = File.ReadAllLines(file);
            for (int at = 0; at < lines.Length; at++)
            {
                int first = at;
                string command = lines[at];
                while (command.EndsWith('\\') && at + 1 < lines.Length)
                {
                    command = command[..^1] + " " + lines[++at].Trim();
                }
                if (command.TrimStart().StartsWith('#') || OutsideServiceCommands.FirstOrDefault(each => each.Command.IsMatch(command)) is not { Judge: { } judge })
                {
                    continue;
                }
                string door = PathNames.Same(file, mac) ? @"(?:\boutside_service\s+\S+|\bapple_service)" : @"\boutside_service\s+\S+";
                if (Regex.IsMatch(command, $@"{door}\s+{judge}\s"))
                {
                    through[judge]++;
                }
                else
                {
                    found.Add($"{PathNames.Relative(file, root)}:{first + 1}: {command.Trim()}");
                }
            }
        }
        Assert.True(found.Count == 0, "A command an outside signing service answers runs bare, or judged by another tool's words, so a moment's failure of a "
            + $"timestamp server, the notary or the ticketing service fails the release: run it as outside_service with its tool's judge (tools/release-common.sh):\n{string.Join('\n', found)}");
        string[] unread = [.. through.Where(each => each.Value == 0).Select(each => each.Key)];
        Assert.True(unread.Length == 0, $"No command judged by {string.Join(", ", unread)} runs through outside_service: the rule no longer reads the tools that sign");
        string common = File.ReadAllText(Path.Combine(tools, "release-common.sh"));
        string[] unjudged = [.. through.Keys.Where(judge => !Regex.IsMatch(common, $@"^{judge}\(\) \{{", RegexOptions.Multiline))];
        Assert.True(unjudged.Length == 0, $"tools/release-common.sh defines no {string.Join(", ", unjudged)}, so outside_service judges by nothing and fails the release");
        Match apple = Regex.Match(File.ReadAllText(mac), @"^apple_service\(\) \{\n(?<body>(?:.*\n)*?)\}$", RegexOptions.Multiline);
        Assert.True(apple.Success && apple.Groups["body"].Value.Contains("outside_service \"$work\" \"$@\"", StringComparison.Ordinal),
            "tools/package-mac.sh's apple_service no longer runs its command through outside_service, so a signature or the notary is tried once");
    }

    /// <summary>Every workflow sets .NET up through .github/actions/dotnet, never setup-dotnet itself, and that action
    /// installs the SDK tools/dotnet-sdk.py reads from global.json, never global.json's roll-forward, which took each
    /// servicing release's SDK the day it came out and broke the locked restore; a workload goes in only through
    /// tools/workload-install.sh, at the action's WORKLOAD_SET, never the newest set. Comments passed over.</summary>
    [Fact]
    public void Every_workflow_installs_global_jsons_SDK_and_the_workload_set_exactly_through_one_action()
    {
        string github = Path.Combine(Debuggees.Root, ".github");
        string[] action = File.ReadAllLines(Path.Combine(github, "actions", "dotnet", "action.yml"));
        List<string> found = [];
        int uses = 0;
        foreach (string workflow in Directory.EnumerateFiles(Path.Combine(github, "workflows"), "*.yml").Order(StringComparer.Ordinal))
        {
            foreach ((int at, string line) in File.ReadAllLines(workflow).Index().Where(line => !line.Item.TrimStart().StartsWith('#')))
            {
                uses += line.Contains("uses: ./.github/actions/dotnet", StringComparison.Ordinal) ? 1 : 0;
                if (line.Contains("actions/setup-dotnet", StringComparison.Ordinal) || line.Contains("global-json-file", StringComparison.Ordinal)
                    || line.Contains("workload install", StringComparison.Ordinal))
                {
                    found.Add($".github/workflows/{Path.GetFileName(workflow)}:{at + 1}: {line.Trim()}");
                }
            }
        }
        Assert.True(uses >= 10, $"Only {uses} jobs' steps set .NET up through .github/actions/dotnet: the rule no longer reads the workflows");
        Assert.True(found.Count == 0, "A workflow sets .NET up or installs a workload by its own words, so a .NET servicing release changes what it builds "
            + "with on the day it comes out, or a feed's passing failure fails the job: use ./.github/actions/dotnet, and install workloads through "
            + "tools/workload-install.sh:\n" + string.Join('\n', found));
        Assert.True(File.ReadAllLines(Path.Combine(Debuggees.Root, "tools", "workload-install.sh")).Any(line => line.Contains("workload install \"$@\" --version \"$WORKLOAD_SET\"", StringComparison.Ordinal)),
            "tools/workload-install.sh no longer installs at --version \"$WORKLOAD_SET\", so every workflow's workloads take the newest set the day it comes out");
        int dotnetVersion = Array.FindIndex(action, line => line.Trim() == "dotnet-version: |");
        Assert.True(action.Count(line => line.Contains("uses: actions/setup-dotnet@", StringComparison.Ordinal)) == 1
            && action.Any(line => line.Contains("-I tools/dotnet-sdk.py)", StringComparison.Ordinal))
            && !action.Any(line => line.Contains("global-json-file", StringComparison.Ordinal))
            && dotnetVersion >= 0 && dotnetVersion + 1 < action.Length && action[dotnetVersion + 1].Trim() == "${{ steps.sdk.outputs.version }}",
            ".github/actions/dotnet no longer installs exactly the SDK tools/dotnet-sdk.py reads from global.json, so CI takes whatever newer one "
            + "global.json's roll-forward allows: give its one setup-dotnet dotnet-version: ${{ steps.sdk.outputs.version }} first");
    }

    /// <summary>Every test a workflow names in a filter is a test, so a step says what it checks and checks it: one renamed, or
    /// made a step of another's flow, was passed over in silence beside a name that still matched (#4202).</summary>
    [Fact]
    public void Every_test_a_workflow_names_is_one()
    {
        string[] tests = [.. typeof(ToolsRulesTests).Assembly.GetTypes().SelectMany(type => type.GetMethods()
            .Where(method => method.GetCustomAttributes(inherit: false).OfType<Xunit.v3.IFactAttribute>().Any()).Select(method => $"{type.FullName}.{method.Name}"))];
        (string Workflow, string Test)[] named = [.. Directory.EnumerateFiles(Path.Combine(Debuggees.Root, ".github", "workflows"), "*.yml").Order(StringComparer.Ordinal)
            .SelectMany(file => Regex.Matches(File.ReadAllText(file), @"FullyQualifiedName[~=]([\w.]+)").Select(match => (Path.GetFileName(file), match.Groups[1].Value)))];
        Assert.True(named.Length >= 4, $"Only {named.Length} tests are named in the workflows' filters: the rule no longer reads them");
        string[] none = [.. named.Where(each => !tests.Any(test => test.EndsWith($".{each.Test}", StringComparison.Ordinal))).Select(each => $"{each.Workflow}: {each.Test}")];
        Assert.True(none.Length == 0, $"A workflow names what is no test, so its step passes without it:\n{string.Join('\n', none)}");
    }

    /// <summary>Every Python script of the tools that is run by itself or writes sets its standard output and error to
    /// UTF-8 by the two lines all share, after its imports and before any function: piped on Windows each is the ANSI code
    /// page otherwise, so a word, a path or a name with a character outside it stops the script, or reaches standard error
    /// as escapes, and a recipe's python3 -I reads no PYTHONUTF8 or PYTHONIOENCODING that would say it for the script. A
    /// module the others load, which writes nothing itself, is held to none.</summary>
    [Fact]
    public void Every_Python_tool_writes_its_standard_output_and_error_as_UTF8()
    {
        const string lines = "\nsys.stdout.reconfigure(encoding=\"utf-8\", errors=\"replace\")\nsys.stderr.reconfigure(encoding=\"utf-8\", errors=\"backslashreplace\")\n";
        string tools = Path.Combine(Debuggees.Root, "tools");
        Assert.True(PythonWrites().IsMatch("        print(f\"wrote {shown(path)}\")") && PythonWrites().IsMatch("    sys.exit(check())") && PythonDeclares().IsMatch("def main():"),
            "The rule no longer knows a Python script's write or function when it reads one");
        List<string> found = [];
        int read = 0;
        foreach (string script in Directory.EnumerateFiles(tools, "*.py", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string text = File.ReadAllText(script).ReplaceLineEndings("\n");
            if (!text.StartsWith("#!", StringComparison.Ordinal) && !text.Contains("__main__", StringComparison.Ordinal) && !PythonWrites().IsMatch(text))
            {
                continue;
            }
            read++;
            int at = text.IndexOf(lines, StringComparison.Ordinal);
            string before = at < 0 ? string.Empty : text[..(at + 1)];
            if (at < 0 || PythonWrites().IsMatch(before) || PythonDeclares().IsMatch(before))
            {
                found.Add($"{PathNames.Relative(script, Debuggees.Root)}: {(at < 0 ? "has no such lines" : "writes or declares a function before them")}");
            }
        }
        Assert.True(read >= 20, $"Only {read} Python scripts of the tools were read: the rule no longer finds them");
        Assert.True(found.Count == 0, "A Python tool writes in the system's code page, so with its output piped where that page is not UTF-8 it stops at a word, a path or a name "
            + "with a character outside that page (UnicodeEncodeError), or writes it to standard error as escapes: after its imports, before any function, "
            + $"give it the two lines the others have:{lines}{string.Join('\n', found)}");
    }

    /// <summary>Every module a Python tool loads from its file is put in sys.modules under its name before it runs, as an
    /// import puts it: a dataclass whose annotation is written as text looks its module up there as it is made, so on a
    /// Python before 3.15 (Ubuntu 26.04's 3.14, macOS's own 3.9) a module loaded without it stops at its first such class
    /// (site-words.py's Element).</summary>
    [Fact]
    public void Every_module_a_tool_loads_from_its_file_is_in_sys_modules_before_it_runs()
    {
        int loads = 0;
        List<string> found = [];
        foreach (string script in Directory.EnumerateFiles(Path.Combine(Debuggees.Root, "tools"), "*.py", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string[] lines = File.ReadAllLines(script);
            foreach ((int at, string line) in lines.Index())
            {
                if (ModuleRun().Match(line) is not { Success: true } run)
                {
                    continue;
                }
                loads++;
                if (at == 0 || lines[at - 1].Trim() != $"sys.modules[{run.Groups[1].Value}.name] = {run.Groups[2].Value}")
                {
                    found.Add($"{PathNames.Relative(script, Debuggees.Root)}:{at + 1}: {line.Trim()}");
                }
            }
        }
        Assert.True(loads >= 20, $"Only {loads} modules the tools load from their files were read: the rule no longer finds them");
        Assert.True(found.Count == 0, "A Python tool runs a module it loads from its file before sys.modules holds it, so before Python 3.15 a dataclass "
            + $"annotated as text there stops the tool as it loads: put sys.modules[spec.name] = module on the line before:\n{string.Join('\n', found)}");
    }

    /// <summary>The repository holds no symbolic link, as git's index lists its files (mode 120000): its tools walk its
    /// folders and write its files where they are named, and git checks a link out as one wherever core.symlinks holds,
    /// which would lead a tool outside the checkout.</summary>
    [Fact]
    public async Task The_repository_holds_no_symbolic_link()
    {
        string[] entries = (await TestGit.RunAsync(Debuggees.Root, "ls-files", "--stage", "-z")).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        Assert.True(entries.Length > 1000, $"git listed {entries.Length} files in {Debuggees.Root}: the rule no longer reads the repository's index");
        string[] links = [.. entries.Where(entry => entry.StartsWith("120000 ", StringComparison.Ordinal)).Select(entry => entry[(entry.IndexOf('\t', StringComparison.Ordinal) + 1)..])];
        Assert.True(links.Length == 0, "The repository holds a symbolic link, which git checks out as a link wherever core.symlinks holds and a tool walking "
            + $"the checkout or writing its files would follow outside it: keep the file itself in its place:\n{string.Join('\n', links)}");
    }

    /// <summary>A tool given a folder follows no symbolic link in it: just themes and the themes' pictures, just comments,
    /// just rider-keymaps and the tests' times each stop at a link where a file it reads or writes would be, naming it,
    /// before reading or writing anything, and what the link leads to is left as it was.</summary>
    [Fact]
    public async Task A_tool_given_a_folder_stops_at_a_symbolic_link_in_it_naming_it()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The tools' recipes run python3, which Windows names otherwise");
        Assert.SkipWhen(Programs.OnPath("python3") is null, "No python3 on the PATH to run the tools");
        string index = File.ReadAllText(Path.Combine(Debuggees.Root, "tests", "Passenger.Tests", "Themes", "passenger-themes.json"));
        await Cases.EachAsync<(string Holds, string Tool, string Given, string Link, bool LinksFolder, string[] After)>(
        [
            ("just themes stops at a theme's file that is a link, writing none", "themes.py", "passenger-themes.json", "Sorbet.json", false, []),
            ("the themes' pictures stop at a pictures folder that is a link, drawing none", "theme-pictures.py", "passenger-themes.json", "pictures", true, ["sorbet"]),
            ("just comments stops at a link in a folder it walks", "check-comments.py", "Code.cs", "Linked.cs", false, []),
            ("just rider-keymaps stops at a jar that is a link", "rider-keymaps.py", "Contents/lib/app.jar", "Contents/lib/keymaps.jar", false, []),
            ("the tests' times stop at a run's result that is a link", "test-times.py", "results/one.trx", "results/two.trx", false, []),
        ], async row =>
        {
            string top = TestFolders.Create("tool-links-");
            string given = Path.Combine(top, "given");
            string outside = Path.Combine(top, "outside");
            string kept = TestFolders.Write(outside, "kept.json", "{}\n");
            TestFolders.Write(given, row.Given, row.Tool == "themes.py" ? index : "{}\n");
            string link = Path.Combine(given, row.Link);
            Directory.CreateDirectory(Path.GetDirectoryName(link)!);
            if (row.LinksFolder)
            {
                Directory.CreateSymbolicLink(link, outside);
            }
            else
            {
                File.CreateSymbolicLink(link, kept);
            }
            ChildResult ran = await ChildProcesses.RunAsync(ChildProcesses.Command("python3", ["-I", "-B", Path.Combine(Debuggees.Root, "tools", row.Tool), given, .. row.After], top),
                limit: TimeSpan.FromMinutes(1).Scaled(), cancel: TestContext.Current.CancellationToken);
            string said = ran.Output + ran.Error;
            Assert.True(!ran.Succeeded && said.Contains($"{link} is a symbolic link", StringComparison.Ordinal) && !said.Contains("Traceback", StringComparison.Ordinal),
                $"tools/{row.Tool} went on past {link} with exit {ran.ExitCode}, so a folder holding a link has it read or write outside that folder:\n{said}");
            Assert.True(File.ReadAllText(kept) == "{}\n" && Directory.EnumerateFileSystemEntries(outside).Count() == 1,
                $"tools/{row.Tool} wrote through {link} into {outside}, outside the folder it was given:\n{said}");
        }, row => row.Holds);
    }

    /// <summary>just comments never passes for what it did not read: a path that isn't there fails, named, as does a list of
    /// files given as one argument, and its last line says how many files it checked.</summary>
    [Fact]
    public async Task Just_comments_fails_naming_a_path_that_is_not_there_and_says_how_many_files_it_checked()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The tools' recipes run python3, which Windows names otherwise");
        Assert.SkipWhen(Programs.OnPath("python3") is null, "No python3 on the PATH to run the tools");
        string top = TestFolders.Create("tool-comments-");
        string one = TestFolders.Write(top, "One.cs", "namespace N;\n\n/// <summary>A type.</summary>\npublic class One;\n");
        string two = TestFolders.Write(top, "Two.cs", "namespace N;\n\npublic class Two\n{\n    public void Run()\n    {\n        // Two lines,\n        // where a body has one.\n        Go();\n    }\n}\n");
        string other = TestFolders.Write(top, "Other.cs", "namespace N;\n\npublic class Other;\n");
        TestFolders.Write(top, "notes.txt", "No comment is read in it.\n");
        string gone = Path.Combine(top, "Gone.cs");
        await Cases.EachAsync<(string Holds, string[] Given, bool Passes, string Says)>(
        [
            ("a path that isn't there fails, the rest within their limits", [one, gone], false, $"so nothing was checked: '{gone}'"),
            ("a list of files given as one argument fails", [$"{one}\n{two}"], false, $"so nothing was checked: '{one}\\n{two}'"),
            ("the files checked are counted", [one, other], true, "0 comments over their limits or doubled in 2 files\n"),
            ("a folder's are too, but those that hold no code", [top], false, "1 comments over their limits or doubled in 3 files\n"),
        ], async row =>
        {
            ChildResult ran = await ChildProcesses.RunAsync(ChildProcesses.Command("python3", ["-I", "-B", Path.Combine(Debuggees.Root, "tools", "check-comments.py"), .. row.Given], top),
                limit: TimeSpan.FromMinutes(1).Scaled(), cancel: TestContext.Current.CancellationToken);
            string said = (ran.Output + ran.Error).ReplaceLineEndings("\n");
            Assert.True(ran.Succeeded == row.Passes && said.Contains(row.Says, StringComparison.Ordinal),
                $"just comments ended with exit {ran.ExitCode}, so a gate running it takes files it never read as within their limits:\n{said}");
        }, row => row.Holds);
    }

    /// <summary>A package is refused where a file it carries for programs of other processors is built for one alone, and
    /// where a folder of them holds none to check (tools/processors.py, run by each package script): the debug adapter
    /// built for x64 runs no 32-bit program's debugger (#3147).</summary>
    [Fact]
    public async Task A_package_is_refused_a_file_a_program_of_another_processor_cannot_load()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The tools' recipes run python3, which Windows names otherwise");
        Assert.SkipWhen(Programs.OnPath("python3") is null, "No python3 on the PATH to run the tools");
        string app = TestFolders.Create("processors-");
        byte[] any = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "updatehandlers", "Passenger.UpdateHandlers.dll"));
        foreach (string folder in (string[])["debugger", "debugger/x86", "debugger/x64", "inspector", "inspector/winui/x64", "inspector/winui/arm64", "inspector/winui/x86", "updatehandlers",
            "testframes", "testhits", "coverage/collector", "netframework", "netframework/x86", "sampler", "wpfpreview", "wpfpreview/netframework", "inspector/netframework", "winformsdesigner"])
        {
            File.WriteAllBytes(Path.Combine(Directory.CreateDirectory(Path.Combine(app, folder)).FullName, "Carried.dll"), any);
        }
        (bool passed, string said) = await Checked();
        Assert.True(passed, $"A package whose carried files are each built for any processor was refused, so no release could be made:\n{said}");

        string adapter = Path.Combine(app, "debugger", "Carried.dll");
        byte[] x64 = [.. any];
        BinaryPrimitives.WriteUInt16LittleEndian(x64.AsSpan(BinaryPrimitives.ReadInt32LittleEndian(any.AsSpan(0x3C)) + 4), 0x8664);
        File.WriteAllBytes(adapter, x64);
        (passed, said) = await Checked();
        Assert.True(!passed && said.Contains($"{adapter} is built for x64 alone, and the debugger's host for another processor loads it", StringComparison.Ordinal),
            $"A package whose debug adapter is built for x64 alone was not refused naming it, so a release could debug no 32-bit program:\n{said}");

        File.Delete(adapter);
        (passed, said) = await Checked();
        Assert.True(!passed && said.Contains($"{Path.GetDirectoryName(adapter)} holds no file", StringComparison.Ordinal),
            $"A package with no debug adapter where the check looks was not refused saying so, so the check would pass over it once the folder is renamed:\n{said}");

        async Task<(bool Passed, string Said)> Checked()
        {
            ChildResult ran = await ChildProcesses.RunAsync(ChildProcesses.Command("python3", ["-I", "-B", Path.Combine(Debuggees.Root, "tools", "processors.py"), app], app),
                limit: TimeSpan.FromMinutes(1).Scaled(), cancel: TestContext.Current.CancellationToken);
            return (ran.Succeeded, ran.Output + ran.Error);
        }
    }

    /// <summary>A Linux package is refused where a file it carries links a library the system gives that its list of them
    /// (tools/linux/libraries, which install.sh gives nix-ld's setting from on NixOS) leaves out, and where the list says a
    /// library is linked, or named by a file, that is not (tools/linux-libraries.py, run by tools/package-linux.sh): every
    /// native library the app carries for Linux is held to the list's linked libraries as it stands, so a package taking a
    /// new one fails here before a release leaves NixOS without it (#3241).</summary>
    [Fact]
    public async Task A_Linux_package_is_refused_a_library_its_files_link_that_its_list_leaves_out()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The tools' recipes run python3, which Windows names otherwise");
        Assert.SkipWhen(Programs.OnPath("python3") is null, "No python3 on the PATH to run the tools");
        string passenger = Path.Combine(TestFolders.Create("libraries-"), "passenger");
        string app = Directory.CreateDirectory(Path.Combine(passenger, "app")).FullName;
        string[] natives = [.. Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "runtimes", "linux-x64", "native"), "*.so").Order(StringComparer.Ordinal)];
        Assert.True(natives.Any(native => Path.GetFileName(native) == "libSkiaSharp.so"),
            $"The tests' build carries {string.Join(", ", natives.Select(Path.GetFileName))} for Linux, without SkiaSharp's: the check no longer reads the app's native libraries");
        foreach (string native in natives)
        {
            File.Copy(native, Path.Combine(app, Path.GetFileName(native)));
        }
        string[] linked = [.. File.ReadLines(Path.Combine(Debuggees.Root, "tools", "linux", "libraries"))
            .Select(line => line.Split('#')[0].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(fields => fields.Length >= 3 && fields[1] != "-" && fields[2] == "linked").Select(fields => string.Join(' ', fields))];
        string list = Path.Combine(passenger, "libraries");

        File.WriteAllLines(list, linked);
        (bool passed, string said) = await Checked();
        Assert.True(passed, $"The app's native libraries for Linux link one tools/linux/libraries does not list, so nix-ld's setting install.sh gives on NixOS leaves it out:\n{said}");

        File.WriteAllLines(list, linked.Where(line => !line.StartsWith("libfontconfig.so.1 ", StringComparison.Ordinal)));
        (passed, said) = await Checked();
        Assert.True(!passed && said.Contains("app/libSkiaSharp.so links libfontconfig.so.1", StringComparison.Ordinal),
            $"A package whose list leaves out fontconfig, which SkiaSharp links, was not refused naming both, so a release could leave NixOS without it:\n{said}");

        File.WriteAllLines(list, [.. linked, "libgone.so.1 gone linked", "libunnamed.so.2 unnamed app/libSkiaSharp.so"]);
        (passed, said) = await Checked();
        Assert.True(!passed && said.Contains("says libgone.so.1 is linked, and no file of the package links it", StringComparison.Ordinal)
            && said.Contains("says app/libSkiaSharp.so loads libunnamed.so.2, which it never names", StringComparison.Ordinal),
            $"A package whose list names a library no file links or names was not refused saying so, so nix-ld's setting would ask for packages Passenger never loads:\n{said}");

        async Task<(bool Passed, string Said)> Checked()
        {
            ChildResult ran = await ChildProcesses.RunAsync(ChildProcesses.Command("python3", ["-I", "-B", Path.Combine(Debuggees.Root, "tools", "linux-libraries.py"), passenger], passenger),
                limit: TimeSpan.FromMinutes(1).Scaled(), cancel: TestContext.Current.CancellationToken);
            return (ran.Succeeded, ran.Output + ran.Error);
        }
    }

    /// <summary>The file tools/release-file.py writes among a release's files is what the check for updates reads: the release
    /// by the version given, each file from its tag, and the newest security release up to it by its notes (a later one's, a
    /// pre-release's and an unmarked one's passed over), said only to a version older than that one, GitHub's list never
    /// asked; a file it could not read would send every Passenger back to GitHub's API, which a network sharing one address
    /// uses up (#3299).</summary>
    [Fact]
    public async Task The_release_file_the_release_workflow_writes_is_what_the_check_for_updates_reads()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The tools' recipes run python3, which Windows names otherwise");
        Assert.SkipWhen(Programs.OnPath("python3") is null, "No python3 on the PATH to run the tools");
        string top = TestFolders.Create("release-file-");
        string assets = Path.Combine(top, "assets");
        string notes = Path.Combine(top, "notes");
        string asset = Passenger.App.Updates.Releases.ThisSystemsAsset(portable: false) ?? "Passenger-linux-x64.tar.gz";
        TestFolders.Write(assets, asset, "12345");
        TestFolders.Write(assets, ReleaseSums.Name, $"{new string('0', 64)}  {asset}\n");
        string marker = Passenger.App.Updates.ReleaseNotes.SecurityMarker;
        TestFolders.Write(notes, "0.1.0.md", $"{marker}\nPassenger 0.1.0 closes a hole.\n\n## Security\n\n- **Agents reach only the open folder**: a path outside it is refused.\n");
        TestFolders.Write(notes, "0.1.5.md", "Passenger 0.1.5 fixes things.\n\n## Security\n\n- Not marked a security release.\n");
        TestFolders.Write(notes, "0.2.0.md", "Passenger 0.2.0 fixes things.\n");
        TestFolders.Write(notes, "0.2.1-rc.1.md", $"{marker}\n\n## Security\n\n- A pre-release's fix.\n");
        TestFolders.Write(notes, "0.3.0.md", $"{marker}\n\n## Security\n\n- A fix not yet released.\n");
        ChildResult ran = await ChildProcesses.RunAsync(ChildProcesses.Command("python3", ["-I", "-B", Path.Combine(Debuggees.Root, "tools", "release-file.py"), "0.2.0", assets, notes], top),
            limit: TimeSpan.FromMinutes(1).Scaled(), cancel: TestContext.Current.CancellationToken);
        Assert.True(ran.Succeeded, $"tools/release-file.py failed with exit {ran.ExitCode}:\n{ran.Output}{ran.Error}");

        await using UpdatesTests.StandIn github = new() { Own = new(200, File.ReadAllText(Path.Combine(assets, Passenger.App.Updates.ReleaseFeed.OwnFile))) };
        Passenger.App.Updates.ReleaseFeed feed = new(github.Listing, Passenger.App.Updates.ReleaseFeed.AnswerLimit.Scaled());
        async Task<Passenger.App.Updates.ReleaseAnswer> Asked(string running) => (await Passenger.App.Updates.Releases.AskAsync(feed, running,
            Passenger.App.Updates.PreviewsTaken.None, Passenger.App.Updates.GitHubListing.None, TimeProvider.System, TestContext.Current.CancellationToken)).Answer;
        Passenger.App.Updates.ReleaseAnswer older = await Asked("0.0.9");
        Assert.True(older is Passenger.App.Updates.ReleaseAnswer.Newer { Release: { Version: "0.2.0", Tag: "v0.2.0", Security: "Agents reach only the open folder: a path outside it is refused" } release }
            && release.File(asset) is { Size: 5 } download && download.Url == new Uri(github.Downloads, $"v0.2.0/{asset}") && release.File(ReleaseSums.Name) is not null
            && release.File(Passenger.App.Updates.ReleaseFeed.OwnFile) is null && release.Page.AbsoluteUri == "https://github.com/Zaneris/passenger/releases/tag/v0.2.0",
            $"The file tools/release-file.py wrote does not read as v0.2.0, carrying {asset} and {ReleaseSums.Name} from its tag, a security update in 0.1.0's words to a Passenger 0.0.9: {older.Said}");
        Passenger.App.Updates.ReleaseAnswer marked = await Asked("0.1.0");
        Assert.True(marked is Passenger.App.Updates.ReleaseAnswer.Newer { Release: { Version: "0.2.0", Security: null } },
            $"A Passenger 0.1.0, which has 0.1.0's security fixes, was told otherwise than that 0.2.0 is out: {marked.Said}");
        Passenger.App.Updates.ReleaseAnswer current = await Asked("0.2.0");
        Assert.True(current is Passenger.App.Updates.ReleaseAnswer.Current, $"A Passenger 0.2.0 was not told it is up to date: {current.Said}");
        Assert.True(github.Listings == 0, $"With the release's own file read, GitHub's list of releases was asked {github.Listings} times");
    }

    /// <summary>What the release workflow takes for a release's version (tools/release-common.sh), the release's own file and a
    /// release's notes alike: numbers alone, or a preview's label numbered from 1, whose notes are in English alone and whose
    /// file names a preview's security release where a stable one's never does; any other label no Passenger would find. A
    /// release has patches from the earlier ones people update from, none from before the first that takes one (#4345).</summary>
    [Fact]
    public async Task A_release_is_a_stable_one_or_a_numbered_preview_and_any_other_label_is_refused()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The tools' recipes run python3, which Windows names otherwise");
        Assert.SkipWhen(Programs.OnPath("python3") is null, "No python3 on the PATH to run the tools");
        string top = TestFolders.Create("release-kinds-");
        string assets = Directory.CreateDirectory(Path.Combine(top, "assets")).FullName;
        string notes = Path.Combine(top, "notes");
        string marker = Passenger.App.Updates.ReleaseNotes.SecurityMarker;
        TestFolders.Write(notes, "0.9.0.md", $"{marker}\n\n## Security\n\n- One.\n");
        TestFolders.Write(notes, "1.0.0-preview.2.md", $"{marker}\n\n## Security\n\n- Two.\n");
        string tools = Path.Combine(Debuggees.Root, "tools");
        List<string> wrong = [];
        foreach ((string version, string? kind, string? security) in ((string, string?, string?)[])
            [("1.0.0", "stable", "v0.9.0"), ("1.0.0-preview.1", "preview", "v0.9.0"), ("1.0.0-preview.10", "preview", "v1.0.0-preview.2"),
                ("1.0.0-preview.0", null, null), ("1.0.0-preview", null, null), ("1.0.0-rc.1", null, null), ("1.0", null, null)])
        {
            ChildResult said = await Ran("/bin/sh", ["-c", ". \"$1\"; release_kind \"$2\"", "release", Path.Combine(tools, "release-common.sh"), version]);
            ChildResult wrote = await Ran("python3", ["-I", "-B", Path.Combine(tools, "release-file.py"), version, assets, notes]);
            string file = Path.Combine(assets, Passenger.App.Updates.ReleaseFeed.OwnFile);
            using System.Text.Json.JsonDocument? own = wrote.Succeeded ? System.Text.Json.JsonDocument.Parse(File.ReadAllText(file)) : null;
            string? marked = own?.RootElement.GetProperty("security").GetProperty("tag").GetString();
            if ((said.Succeeded ? said.Output.Trim() : null) != kind || wrote.Succeeded != (kind is not null) || marked != security)
            {
                wrong.Add($"{version} is {(said.Succeeded ? said.Output.Trim() : "refused")}, its file {(wrote.Succeeded ? $"names {marked}" : "refused")}, not {kind ?? "refused"} naming {security}");
            }
        }
        Assert.True(wrong.Count == 0, string.Join('\n', wrong));

        const string Choice = """
            import importlib.util, sys
            spec = importlib.util.spec_from_file_location("release_patches", sys.argv[1])
            tool = importlib.util.module_from_spec(spec)
            spec.loader.exec_module(tool)
            print(" ".join(tool.earlier(sys.argv[2], sys.argv[3:])))
            """;
        string[] published = ["0.9.0", "1.0.0-preview.3", "1.0.0-preview.4", "1.0.0-preview.10", "1.0.0-preview.9", "1.0.0", "1.0.1", "1.0.2", "1.0.3", "1.0.4", "1.0.5", "1.1.0-preview.1", "0.9.1"];
        foreach ((string version, string from) in ((string, string)[])
            [("0.9.2", ""), ("1.0.0-preview.4", ""), ("1.0.0-preview.9", "1.0.0-preview.4"), ("1.0.0", "1.0.0-preview.10 1.0.0-preview.9"), ("1.0.1", "1.0.0"),
                ("1.0.6", "1.0.5 1.0.4 1.0.3 1.0.2 1.0.1"), ("1.1.0-preview.2", "1.0.5 1.1.0-preview.1"), ("1.1.0", "1.0.5 1.0.4 1.0.3 1.0.2 1.0.1 1.1.0-preview.1")])
        {
            ChildResult chose = await Ran("python3", ["-I", "-B", "-c", Choice, Path.Combine(tools, "release-patches.py"), version, .. published]);
            Assert.True(chose.Succeeded && chose.Output.Trim() == from, $"{version} gets patches from '{chose.Output.Trim()}', not '{from}': {chose.Error}");
        }

        async Task<ChildResult> Ran(string program, string[] arguments) => await ChildProcesses.RunAsync(ChildProcesses.Command(program, arguments, top),
            limit: TimeSpan.FromMinutes(1).Scaled(), cancel: TestContext.Current.CancellationToken);
    }

    /// <summary>A test process that ended with no test begun, as xUnit's adapter couldn't read what the test program said of
    /// itself (its console runner's waiting line behind it), is started a second time and the run says so; once alone, and
    /// one that ends with no test run for any other reason, or so again, stays a failure.</summary>
    [Fact]
    public async Task A_test_process_xunits_adapter_refused_is_started_once_more_and_no_other()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The tools' recipes run python3, which Windows names otherwise");
        Assert.SkipWhen(Programs.OnPath("python3") is null, "No python3 on the PATH to run the tools");
        const string Refused = "Passenger.Tests: Catastrophic failure: System.InvalidOperationException: Test process did not return valid JSON (non-object). Output:\\n{}\\nWaiting 10 seconds for foreground threads to exit...\\n";
        string top = TestFolders.Create("test-run-");
        foreach (string tool in (string[])["test-run.py", "test-shards.py", "test-times.py", "unlinked.py"])
        {
            File.Copy(Path.Combine(Debuggees.Root, "tools", tool), Path.Combine(Directory.CreateDirectory(Path.Combine(top, "tools")).FullName, tool));
        }
        TestFolders.Write(Path.Combine(top, "tests", "Passenger.Tests"), "ATests.cs", "public sealed class ATests\n{\n}\n");
        string starts = Path.Combine(top, "starts"), bin = Directory.CreateDirectory(Path.Combine(top, "bin")).FullName;
        foreach ((string first, string later, int started, bool passes) in ((string, string, int, bool)[])
            [(Refused, string.Empty, 2, true), (Refused, Refused, 2, false), ("The test host crashed\\n", string.Empty, 1, false)])
        {
            File.Delete(starts);
            // Lists the one test; then each start says what it is given to and fails, or passes the test and leaves its results.
            StandInProgram.Write(Path.Combine(bin, "dotnet"), $$"""
                #!/bin/sh
                case " $* " in *" --list-tests "*) printf 'The following Tests are available:\n    Passenger.Tests.ATests.One\n'; exit 0 ;; *" test "*) ;; *) exit 0 ;; esac
                said='{{later}}'; [ -f '{{starts}}' ] || said='{{first}}'
                echo started >> '{{starts}}'
                [ -z "$said" ] || { printf "$said"; exit 1; }
                while [ "$1" != --results-directory ]; do shift; done
                cat > "$2/one.trx" <<'TRX'
                <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010"><Times start="2027-01-01T00:00:00Z" finish="2027-01-01T00:00:01Z" /><Results><UnitTestResult testId="1" testName="Passenger.Tests.ATests.One" outcome="Passed" duration="00:00:00.1" /></Results>
                <TestDefinitions><UnitTest id="1" name="Passenger.Tests.ATests.One"><TestMethod className="Passenger.Tests.ATests" name="One" /></UnitTest></TestDefinitions></TestRun>
                TRX
                echo '  Passed Passenger.Tests.ATests.One [1 ms]'
                """);
            ProcessStartInfo run = ChildProcesses.Command("python3", ["-I", "-B", Path.Combine(top, "tools", "test-run.py"), "ATests", "2", "--no-build"], top);
            run.Environment["PATH"] = bin + Path.PathSeparator + run.Environment["PATH"];
            ChildResult ran = await ChildProcesses.RunAsync(run, limit: TimeSpan.FromMinutes(2).Scaled(), cancel: TestContext.Current.CancellationToken);
            Assert.True(File.Exists(starts), $"The run started no test process: {ran.Output}{ran.Error}");
            Assert.Equal((started, passes), (File.ReadAllLines(starts).Length, ran.Succeeded));
        }
    }

    /// <summary>Every pin is one just versions reads (tools/versions.py --pins, which asks nothing): each package version and
    /// version property of Directory.Packages.props, each action a workflow uses and each dependency of a package.json, so
    /// one added where the tool reads none is never left unchecked (#3002); a test's image is tools/supported-versions.json's,
    /// which the tool reads whole. A property an item's packages take (@(RoslynVisualBasic)) is read as each of them, never
    /// the item's text, which no registry knows (#3074), and each hold of tools/versions.json is on a pin it reads.</summary>
    [Fact]
    public async Task Every_pin_is_one_just_versions_reads()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The tools' recipes run python3, which Windows names otherwise");
        Assert.SkipWhen(Programs.OnPath("python3") is null, "No python3 on the PATH to run the tools");
        ChildResult ran = await ChildProcesses.RunAsync(ChildProcesses.Command("python3", ["-I", "-B", Path.Combine(Debuggees.Root, "tools", "versions.py"), "--pins"], Debuggees.Root),
            limit: TimeSpan.FromMinutes(1).Scaled(), cancel: TestContext.Current.CancellationToken);
        Assert.True(ran.Succeeded, $"just versions --pins failed with exit {ran.ExitCode}, so no pin is checked:\n{ran.Output}{ran.Error}");
        string[][] pins = [.. ran.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Split('\t'))];
        HashSet<string> places = [.. pins.Select(pin => pin[^1])];
        List<string> missed = [];
        foreach ((string file, Regex pin) in new (string, Regex)[]
        {
            ("Directory.Packages.props", PackagesPin()),
        }.Concat(Directory.EnumerateFiles(Path.Combine(Debuggees.Root, ".github"), "*.yml", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
            .Select(workflow => (PathNames.Relative(workflow, Debuggees.Root) ?? workflow, ActionPin()))))
        {
            missed.AddRange(File.ReadAllLines(Path.Combine(Debuggees.Root, file)).Index()
                .Where(line => pin.IsMatch(line.Item) && !places.Contains($"{file}:{line.Index + 1}")).Select(line => $"{file}:{line.Index + 1}: {line.Item.Trim()}"));
        }
        string[] manifests = (await TestGit.RunAsync(Debuggees.Root, "ls-files", "-z", "--", "package.json", "*/package.json")).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        foreach (string manifest in manifests)
        {
            using System.Text.Json.JsonDocument read = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(Debuggees.Root, manifest)));
            if (read.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object && JsonMembers.Value(read.RootElement, "dependencies") is { ValueKind: System.Text.Json.JsonValueKind.Object } dependencies)
            {
                missed.AddRange(dependencies.EnumerateObject().Where(d => !(d.Value.GetString() ?? string.Empty).StartsWith("file:", StringComparison.Ordinal)
                    && !pins.Any(pin => pin[0].EndsWith($"[{manifest}]", StringComparison.Ordinal) && (pin[0].Contains($":{d.Name} ", StringComparison.Ordinal) || pin[0].Contains($"({d.Name})", StringComparison.Ordinal))))
                    .Select(d => $"{manifest}: {d.Name}"));
            }
        }
        string[] unread = [.. pins.Where(pin => pin[0].Contains("@(", StringComparison.Ordinal) || pin[0].Contains("$(", StringComparison.Ordinal)).Select(pin => $"{pin[^1]}: {pin[0]}")];
        Assert.True(unread.Length == 0, "just versions asks a registry for an MSBuild item's or property's text as a package, which it never knows, so the "
            + $"packages it stands for go unchecked: read them in tools/versions.py:\n{string.Join('\n', unread)}");
        using System.Text.Json.JsonDocument kept = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(Debuggees.Root, "tools", "versions.json")));
        string[] idle = [.. kept.RootElement.GetProperty("holds").EnumerateArray().Select(hold => hold.GetProperty("pin").GetString()!).Except(pins.Select(pin => pin[0]))];
        Assert.True(idle.Length == 0, "tools/versions.json holds a pin just versions doesn't read, so its --check, a release's gate, fails: read the pin in tools/versions.py, "
            + $"or take the hold out where the pin is gone:\n{string.Join('\n', idle)}");
        Assert.True(pins.Length > 200 && manifests.Length >= 4, $"just versions read {pins.Length} pins and the rule {manifests.Length} package.json files: one no longer reads the repository");
        Assert.True(missed.Count == 0, "A version is pinned where just versions reads none, so no newer release of it, nor a vulnerability, is ever said: "
            + $"read it in tools/versions.py:\n{string.Join('\n', missed)}");
    }

    /// <summary>Each supported program's version is written once, in tools/supported-versions.json (#3003): no test, workflow,
    /// site source or the README names one in its notation (<see cref="Notations"/>) but where <see cref="WrittenApart"/> says
    /// why; the README says the Godot lines tested and the least .NET and .NET Framework as the file does, test.yml's runs-on names its Xcode, the
    /// carried typescript-language-server's engines ask its least Node.js, and Aspire's pins, which just versions reads where
    /// they stand (Directory.Packages.props, New Project's templates), are its tested releases. So a move is the file's alone.</summary>
    [Fact]
    public async Task Each_supported_programs_version_is_written_in_its_file_alone()
    {
        string root = Debuggees.Root;
        string[] held = [$"Passenger is tested on Godot {string.Join(" and ", SupportedVersions.Godot.Tested)}", $"'xcode-{SupportedVersions.Xcode.Ci}'"];
        string dotnet = $".NET {SupportedVersions.Dotnet.Least} or later";
        string[] files = (await TestGit.RunAsync(root, "ls-files", "-z", "--", "tests", ".github", "site-src", "tools/site-words", "README.md"))
            .Split('\0', StringSplitOptions.RemoveEmptyEntries);
        (string Program, Regex Written, bool InTests, string? FileNames)[] notations = Notations();
        HashSet<(string, string?, string)> used = [];
        List<string> found = [];
        // Lock files and TestTimes.json carry generated package hashes or measured durations, never hardcoded tool versions.
        foreach (string file in files.Where(f => !f.EndsWith("lock.json", StringComparison.Ordinal) && f != "tests/Passenger.Tests/TestTimes.json").Order(StringComparer.Ordinal))
        {
            byte[] bytes = File.ReadAllBytes(Path.Combine(root, file));
            if (bytes.AsSpan(0, Math.Min(bytes.Length, 8000)).Contains((byte)0))
            {
                continue;
            }
            bool test = file.StartsWith("tests/", StringComparison.Ordinal);
            string text = System.Text.Encoding.UTF8.GetString(bytes);
            (string Program, Regex Written, bool InTests, string? FileNames)[] here = [.. notations.Where(n => (n.InTests || !test)
                && (n.FileNames is null || text.Contains(n.FileNames, StringComparison.Ordinal)))];
            foreach ((int index, string line) in text.Split('\n').Index())
            {
                if (here.FirstOrDefault(n => n.Written.IsMatch(line)) is not { Program: { } program } || held.Any(h => line.Contains(h, StringComparison.Ordinal))
                    || (file == "README.md" && line.Contains(dotnet, StringComparison.Ordinal)))
                {
                    continue;
                }
                if (WrittenApart.FirstOrDefault(apart => file.StartsWith(apart.File, StringComparison.Ordinal) && (apart.Line is null || line.Contains(apart.Line, StringComparison.Ordinal)))
                    is { File: not null } excepted)
                {
                    used.Add(excepted);
                    continue;
                }
                found.Add($"{file}:{index + 1}: {program}: {line.Trim()}");
            }
        }
        Assert.True(found.Count == 0, "A supported program's version is written outside tools/supported-versions.json, so a move there leaves it behind: "
            + $"read it from SupportedVersions (C#), the Version component (the site) or the step reading the file (a workflow), or list why it stands apart:\n{string.Join('\n', found)}");
        string[] stale = [.. WrittenApart.Where(apart => !used.Contains(apart)).Select(apart => $"{apart.File} ({apart.Line ?? "the whole file"})")];
        Assert.True(stale.Length == 0, $"A place listed as writing a supported version apart names none now: take it out of the list:\n{string.Join('\n', stale)}");
        string readme = File.ReadAllText(Path.Combine(root, "README.md"));
        Assert.True(readme.Contains(held[0], StringComparison.Ordinal),
            $"The README no longer says \"{held[0]}\", the Godot lines tools/supported-versions.json says Passenger is tested on");
        int said = Regex.Count(readme, Regex.Escape(dotnet));
        Assert.True(said > 0 && said == Regex.Count(readme, @"\.NET\s+\d+\s+or\s+later"),
            $"The README says \"{dotnet}\", the least .NET tools/supported-versions.json says a project may target, {said} times, where each least .NET it names is that, on one line");
        Assert.True(readme.Contains($".NET Framework {SupportedVersions.NetFramework.Least} and later", StringComparison.Ordinal),
            $"The README no longer says .NET Framework {SupportedVersions.NetFramework.Least} and later, the least tools/supported-versions.json says a project may be built for");
        Assert.True(File.ReadAllText(Path.Combine(root, ".github", "workflows", "test.yml")).Contains(held[1], StringComparison.Ordinal),
            $"test.yml's mobile shards no longer run on {held[1]}, the Xcode tools/supported-versions.json names for CI");
        using System.Text.Json.JsonDocument locked = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "src", "Passenger.Lsp", "WebServers", "package-lock.json")));
        string? engines = JsonMembers.Text(JsonMembers.Value(JsonMembers.Value(JsonMembers.Value(locked.RootElement, "packages"), "node_modules/typescript-language-server"), "engines"), "node");
        Assert.True(engines == $">={SupportedVersions.Node.Least.Typescript}",
            $"The carried typescript-language-server asks Node.js {engines ?? "nothing"}, where tools/supported-versions.json says {SupportedVersions.Node.Least.Typescript}, which the site names");
        string[] aspire = [AvaloniaApp.Metadata("Aspire13Version"), AvaloniaApp.Metadata("AspireTemplatesVersion"),
            Passenger.App.Templates.TemplatePacks.All.Single(pack => pack.Id == "Aspire.ProjectTemplates").Version];
        Assert.True(aspire[..^1].SequenceEqual(SupportedVersions.Aspire.Tested) && aspire[^1] == SupportedVersions.Aspire.Tested[^1],
            $"Aspire's pins (Directory.Packages.props' Aspire13Version and AspireTemplatesVersion, New Project's Aspire templates) are {string.Join(", ", aspire)}, "
            + $"where tools/supported-versions.json says the tests run Aspire {string.Join(" and ", SupportedVersions.Aspire.Tested)}: move them together");
    }

    /// <summary>A release restores the app and all it is built with for one system, from the lock files alone: a project of
    /// Passenger's whose lock file lacks that system ends it (NU1004), one that runs on Windows alone too.</summary>
    [Fact]
    public void Every_project_of_Passengers_is_locked_for_each_system_it_is_published_for()
    {
        string root = Debuggees.Root;
        string systems = System.Xml.Linq.XDocument.Load(Path.Combine(root, "Directory.Build.props")).Descendants("RuntimeIdentifiers").First().Value;
        List<string> lacking = [];
        foreach (string file in Directory.EnumerateFiles(Path.Combine(root, "src"), "packages.lock.json", SearchOption.AllDirectories))
        {
            using System.Text.Json.JsonDocument locked = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file));
            string[] targets = [.. JsonMembers.Properties(locked.RootElement, "dependencies").Select(t => t.Name)];
            lacking.AddRange(targets.Where(t => !t.Contains('/')).SelectMany(t => systems.Split(';').Select(s => $"{t}/{s}")).Except(targets)
                .Select(t => $"{Path.GetRelativePath(root, file)}: {t}"));
        }
        Assert.True(lacking.Count == 0, "A release's publish ends at a lock file that lacks its system: have the project's RuntimeIdentifiers add to "
            + $"Directory.Build.props' ($(RuntimeIdentifiers);win-x86) and restore it:\n{string.Join('\n', lacking)}");
    }

    /// <summary>Linux's install.sh looks for a .NET SDK where Passenger does (dotnetup's folder, Dotnet.LinuxFolders,
    /// then the home's install script folder), so it never says none is there where Passenger finds one, and names no .NET version of its
    /// own: tools/package-linux.sh writes tools/supported-versions.json's least in for it.</summary>
    [Fact]
    public void Linux_install_sh_looks_for_NET_where_Passenger_does_and_names_the_least_the_versions_file_gives()
    {
        string[] script = File.ReadAllLines(Path.Combine(Debuggees.Root, "tools", "linux", "install.sh"));
        string[] looked = script.FirstOrDefault(line => line.StartsWith("dotnet_folders='", StringComparison.Ordinal)) is { } folders
            ? folders["dotnet_folders='".Length..].TrimEnd('\'').Split(' ') : [];
        string[] passengers = [$"~/{XdgFolders.DataUnderHome.Replace('\\', '/')}/{Dotnet.DotnetupBelow.Replace('\\', '/')}", .. Dotnet.LinuxFolders, $"~/{Dotnet.InstallScriptFolder}"];
        Assert.True(looked.SequenceEqual(passengers), $"Linux's install.sh looks for .NET in {string.Join(", ", looked)}, where Passenger looks in "
            + $"{string.Join(", ", passengers)}, so it says no SDK is installed where Passenger finds one, or the other way round");
        Assert.True(script.Contains("dotnet_least=@DOTNET_LEAST@", StringComparer.Ordinal), "Linux's install.sh names a .NET of its own as the least a project may target, "
            + "which a move of tools/supported-versions.json's leaves behind: keep its dotnet_least=@DOTNET_LEAST@ for tools/package-linux.sh to write in");
        Assert.True(File.ReadAllText(Path.Combine(Debuggees.Root, "tools", "package-linux.sh")).Contains("s/@DOTNET_LEAST@/$least/g", StringComparison.Ordinal),
            "tools/package-linux.sh no longer writes tools/supported-versions.json's least .NET into the archive's install.sh");
    }

    /// <summary>How each supported program's versions are written, whether in the tests too, and in files naming what: a
    /// Unity version of any kind, which no other number is written as; Godot's CI release, a line tested as prose names it
    /// (outside the tests, whose prose says which Godot made a fixture) and as a string of a file naming Godot; the least
    /// .NET as prose says it (outside the tests, whose programs target the .NET they run on); each least version, Vim's tag,
    /// the Android platform as sdkmanager names it, Xcode's runner label, each image a test runs, and Aspire's releases.</summary>
    private static (string Program, Regex Written, bool InTests, string? FileNames)[] Notations() =>
    [
        ("Unity", new Regex(@"\b\d{4}\.\d+\.\d+[abfp]\d+\b"), true, null),
        ("Godot", new Regex(Regex.Escape(SupportedVersions.Godot.Ci.Release)), true, null),
        .. SupportedVersions.Godot.Tested.Select(line => ("Godot", new Regex($@"\bGodot[ _-]?v?{Regex.Escape(line)}(?!\.?\d)"), false, (string?)null)),
        .. SupportedVersions.Godot.Tested.Select(line => ("Godot", new Regex($@"""{Regex.Escape(line)}"""), true, (string?)"Godot")),
        (".NET", new Regex($@"\.NET {Alone(SupportedVersions.Dotnet.Least)}(?:'s)? or later"), false, null),
        ("MAUI", Alone(SupportedVersions.Maui.Least), true, null),
        .. SupportedVersions.Node.Least.Yaml.Append(SupportedVersions.Node.Least.Typescript).Select(least => ("Node.js", Alone(least), true, (string?)null)),
        ("Compose", new Regex($@"[Cc]ompose\b.*{Alone(SupportedVersions.Compose.Least)}"), true, null),
        ("Android", new Regex($@"\bandroid-{Alone(SupportedVersions.Android.Platform)}"), true, null),
        ("Xcode", new Regex($@"\bxcode-{Regex.Escape(SupportedVersions.Xcode.Ci)}\b", RegexOptions.IgnoreCase), true, null),
        ("Vim", Alone(SupportedVersions.Vim.Tested), true, null),
        .. SupportedVersions.Aspire.Least.Where(least => least.Contains('.', StringComparison.Ordinal)).Concat(SupportedVersions.Aspire.Tested)
            .Select(release => ("Aspire", new Regex($@"(?<![\w.]){Regex.Escape(release)}(?!\.?\d)"), true, (string?)"Aspire")),
        .. typeof(SupportedVersions.Images).GetNestedTypes().SelectMany(group => group.GetFields()).Where(field => field.IsLiteral)
            .Select(field => ("Image", new Regex($@"(?<![\w./:@-]){Regex.Escape((string)field.GetRawConstantValue()!)}(?![\w.:@-])"), true, (string?)null)),
    ];

    /// <summary>A version as text writes it, alone: no digit or dot before it or another number after, a release's ".0"
    /// left out or not.</summary>
    private static Regex Alone(string version) =>
        new($@"(?<![\w.]){(version.EndsWith(".0", StringComparison.Ordinal) ? Regex.Escape(version[..^2]) + @"(?:\.0)?" : Regex.Escape(version))}(?!\.?\d)");

    /// <summary>Where a supported program's version is written apart from tools/supported-versions.json, each with why: by
    /// the start of its path and a text of its line (none: every line).</summary>
    private static readonly (string File, string? Line, string Why)[] WrittenApart =
    [
        ("tests/Passenger.UnitTests/Unity/UnityTests.cs", "string[] newest = [", "the order of Unity's versions, whose versions are its subject"),
        ("tests/Passenger.UnitTests/Unity/UnityTests.cs", "string Gone) unity = (", "the editors of a stand-in machine, whose versions tell them apart"),
        ("tests/Passenger.Tests/UnityEditorLinkTests.cs", "const string version = ", "a version Unity never made, newer than any installed"),
        ("tests/Passenger.UnitTests/Unity/UnityTests.cs", "string? Newest)[] offered = [", "editors against the least Unity a package's version asks, whose versions are its subject"),
        ("tests/Passenger.UnitTests/Godot/GodotDocsTests.cs", null, "the page of Godot's documentation for a Godot's version, whose version is its subject"),
        ("tests/Passenger.Tests/GodotProjectPageTests.cs", "config/features=PackedStringArray(", "a project.godot's features name the Godot that made it"),
        ("tests/Passenger.UnitTests/Workspace/GodotProjectTests.cs", "config/features=PackedStringArray(", "a project.godot's features name the Godot that made it"),
        ("tests/Passenger.Tests/MobileNeedsWindowTests.cs", null, "the Android workload's answers and Google's repository as a stand-in gives them, whose platform is the fixture's own"),
        ("tests/Passenger.UnitTests/Run/MobileNeedsTests.cs", null, "the Android workload's answers and Google's repository as they come, whose platform is the fixture's own"),
        ("tests/Passenger.UnitTests/Containers/ImageReferenceTests.cs", null, "an image's reference read apart, whose text is its subject"),
        ("tests/Passenger.UnitTests/Workspace/BackingImageTests.cs", null, "the service an image is known as, whose text is its subject"),
        ("tests/Passenger.Tests/DockerFilesTests.cs", "mcr.microsoft.com/mssql/server:", "SQL Server's images Passenger writes for a service (BackingServices) and a compose file's own, none a test runs"),
        ("tests/Passenger.UnitTests/Aspire/AspireHostsTests.cs", null, "an AppHost's head and SDK version read apart, whose own line decides what it is (17 adds its services by path), never the lines Passenger supports"),
    ];

    /// <summary>Each command an outside signing service answers, and the function of tools/release-common.sh that judges by
    /// its words whether the service failed it.</summary>
    private static readonly (Regex Command, string Judge)[] OutsideServiceCommands =
    [
        (new Regex(@"\bcodesign\b.*(?<![\w-])--timestamp\b(?!=none)"), "timestamp_failed"),
        (new Regex(@"\bnotarytool\b\W+(?:submit|store-credentials)\b"), "notary_failed"),
        (new Regex(@"\bstapler\b\W+(?:staple|validate)\b"), "ticket_failed"),
        (new Regex(@"\bsigntool(?:\.exe)?\W+sign\b"), "signtool_timestamp_failed"),
        (new Regex(@"\bvpk\s+(?:'\[\w+\]'\s+)?pack\b"), "signtool_timestamp_failed"),
    ];

    /// <summary>Each line of the tools' own folder's files of a pattern but one, outside comments, that matches.</summary>
    private static List<string> Lines(string tools, string pattern, string home, string comment, Func<string, bool> matches) =>
        [.. Directory.EnumerateFiles(tools, pattern).Where(file => Path.GetFileName(file) != home).Order(StringComparer.Ordinal)
            .SelectMany(file => File.ReadAllLines(file).Index()
                .Where(line => !line.Item.TrimStart().StartsWith(comment, StringComparison.Ordinal) && matches(line.Item))
                .Select(line => $"tools/{Path.GetFileName(file)}:{line.Index + 1}: {line.Item.Trim()}"))];

    [GeneratedRegex(@"<PackageVersion Include=""[^""]+"" Version=""[^""$]|^\s*<\w+Version>[^<]+</\w+Version>")]
    private static partial Regex PackagesPin();

    [GeneratedRegex(@"^\s*(?:- )?uses: [\w-]+/[\w./-]+@[0-9a-f]{40}")]
    private static partial Regex ActionPin();

    [GeneratedRegex(@"^GODOT_COMMIT = ""([0-9a-f]+)""", RegexOptions.Multiline)]
    private static partial Regex GodotCommit();

    [GeneratedRegex(@"^\s*fail\s*\(\s*\)")]
    private static partial Regex FailDeclared();

    [GeneratedRegex(@"\b(?:print|sys\.exit)\(|\bsys\.std(?:out|err)\.(?!reconfigure\()|\bSystemExit\b")]
    private static partial Regex PythonWrites();

    [GeneratedRegex(@"^(?:async def|def|class) ", RegexOptions.Multiline)]
    private static partial Regex PythonDeclares();

    [GeneratedRegex(@"^\s*(\w+)\.loader\.exec_module\((\w+)\)")]
    private static partial Regex ModuleRun();
}
