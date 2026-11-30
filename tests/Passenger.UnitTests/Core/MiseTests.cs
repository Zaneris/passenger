using System.Diagnostics;
using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>What Passenger makes of mise's answer for a folder: its variables by what sets them, given to what starts there
/// over the environment it inherits; the dotnet it puts first for the folder, global.json still choosing among them; the
/// config files it sees by name and which no trust guards; and what a refusal of mise's is read as.</summary>
public sealed class MiseTests : IDisposable
{
    private readonly string root = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-unit-").FullName);

    public void Dispose()
    {
        Mise.Forget();
        Mise.Used = true;
        Mise.TakeEnv = true;
        Mise.Servers = true;
        Mise.Named = null;
        Mise.Asker = null;
        Mise.ProgramSearch = null;
        Directory.Delete(root, recursive: true);
    }

    [Fact]
    public void Mises_answer_is_read_and_given_by_what_sets_each_variable() => Cases.All(
        ("a tool's variable is known from a config's by what sets it, PATH by neither, and what is no string is passed over", () =>
        {
            MiseVariables read = Mise.Read("""
                {"PATH": {"value": "/a:/b"}, "JAVA_HOME": {"value": "/installs/java/21", "source": "", "tool": "java"}, "FOO": {"value": "bar", "source": "/work/mise.toml"}, "NOT_A_STRING": {"value": 7}}
                """);
            Assert.Equal(["/a:/b", "/installs/java/21", "bar"], new[] { "PATH", "JAVA_HOME", "FOO" }.Select(name => read.Variables[name]));
            Assert.Equal(["/work/mise.toml", "java"], new[] { "FOO", "JAVA_HOME" }.Select(name => read.Sources[name]));
            Assert.Equal(["JAVA_HOME"], read.Tools);
            Assert.False(read.Variables.ContainsKey("NOT_A_STRING"));
        }),
        ("with the config's env off, a tool's variables and PATH alone are given", () =>
        {
            MiseVariables read = Mise.Read("""
                {"PATH": {"value": "/a"}, "JAVA_HOME": {"value": "/j", "source": "", "tool": "java"}, "FOO": {"value": "bar", "source": "/work/mise.toml"}}
                """);
            Assert.Equal(["FOO", "JAVA_HOME", "PATH"], Mise.Given(read).Keys.OrderBy(k => k, StringComparer.Ordinal));
            Mise.TakeEnv = false;
            Assert.Equal(["JAVA_HOME", "PATH"], Mise.Given(read).Keys.OrderBy(k => k, StringComparer.Ordinal));
            Mise.TakeEnv = true;
        }),
        ("a start for the folder, or one under it, is given mise's variables over its own; with none kept nothing", () =>
        {
            string work = Directory.CreateDirectory(Path.Join(root, "work", "src")).FullName;
            ProcessStartInfo start = new("git") { WorkingDirectory = Path.Join(work, "src") };
            start.Environment["JAVA_HOME"] = "/old";
            start.Environment["TERM"] = "xterm";
            Mise.Give(start, Path.Join(work, "src"));
            Assert.Equal("/old", start.Environment["JAVA_HOME"]);

            Mise.Keep(work, MiseAnswer.Answered(Mise.Read("""{"PATH": {"value": "/mise/bin:/usr/bin"}, "JAVA_HOME": {"value": "/mise/java"}}"""), [Path.Join(work, "mise.toml")]));
            Mise.Give(start, Path.Join(work, "src"));
            Assert.Equal("/mise/java", start.Environment["JAVA_HOME"]);
            Assert.Equal("/mise/bin:/usr/bin", start.Environment["PATH"]);
            Assert.Equal("xterm", start.Environment["TERM"]);
            Assert.Equal("/mise/java", Mise.KeptFor(Path.Join(work, "src"))!.Variables!.Variables["JAVA_HOME"]);
            Assert.Null(Mise.KeptFor(root));
            Mise.Forget(work);
            Assert.Null(Mise.KeptFor(work));
            ProcessStartInfo elsewhere = new("git") { WorkingDirectory = root };
            elsewhere.Environment["JAVA_HOME"] = "/old";
            Mise.Give(elsewhere, root);
            Assert.Equal("/old", elsewhere.Environment["JAVA_HOME"]);
        }),
        ("mise off, nothing is kept for any folder", () =>
        {
            Mise.Keep(root, MiseAnswer.Answered(Mise.Read("""{"PATH": {"value": "/mise"}}"""), []));
            Mise.Used = false;
            Assert.Null(Mise.KeptFor(root));
        }));

    [Fact]
    public void Mises_dotnet_comes_first_and_its_configs_are_seen_by_name() => Cases.All(
        ("each dotnet on mise's PATH is a candidate before every other, a shim passed over, and global json still chooses among them", () =>
        {
            string work = Directory.CreateDirectory(Path.Join(root, "work")).FullName;
            DotnetFound eleven = Installation("installs/dotnet/11.0.100", "11.0.100");
            DotnetFound ten = Installation("installs/dotnet/10.0.404", "10.0.404");
            Directory.CreateDirectory(Path.Join(root, "shims"));
            File.WriteAllText(Path.Join(root, "shims", Dotnet.HostName), "mise\n");
            string misePath = string.Join(Path.PathSeparator, [Path.Join(root, "shims"), Path.GetDirectoryName(eleven.Host)!, Path.GetDirectoryName(ten.Host)!, Path.Join(root, "nowhere")]);
            Mise.Keep(work, MiseAnswer.Answered(Mise.Read("{\"" + RuntimeVariables.Root + "\": {\"value\": \"" + Path.GetDirectoryName(eleven.Host) + "\", \"source\": \"\", \"tool\": \"dotnet\"}, \"PATH\": {\"value\": \"" + misePath + "\"}}"), [Path.Join(work, "mise.toml")]));
            Mise.Named = Path.Join(root, "shims", Dotnet.HostName);

            List<DotnetFound> every = [.. Dotnet.Candidates(Path.Join(root, "home"), work)];
            Assert.Equal([(DotnetPlace.Mise, "11.0.100"), (DotnetPlace.Mise, "10.0.404")], every.Take(2).Select(found => (found.Place, Path.GetFileName(Path.GetDirectoryName(found.Host)))));
            Assert.DoesNotContain(every.Skip(2), found => found.Place == DotnetPlace.Mise);
            Assert.DoesNotContain(Dotnet.Candidates(Path.Join(root, "home"), Path.Join(root, "elsewhere")), found => found.Place == DotnetPlace.Mise);

            File.WriteAllText(Path.Join(work, "global.json"), """{ "sdk": { "version": "10.0.404", "rollForward": "disable" } }""");
            (DotnetFound? chosen, bool takes) = Dotnet.Choose(every, work, DotnetInstallation.Read);
            Assert.Equal((ten.Host, true), (chosen!.Host, takes));
        }),
        ("the configs mise lists are their paths in its order, and nothing else is a list", () =>
        {
            Assert.Equal(["/work/.mise.toml", "/home/.config/mise/config.toml"], Mise.ReadConfigs("""[{"path": "/work/.mise.toml", "tools": ["dotnet"], "override": false}, {"path": "/home/.config/mise/config.toml"}]"""));
            Assert.Empty(Mise.ReadConfigs("mise ERROR Config files in /work/mise.toml are not trusted."));
            Assert.Empty(Mise.ReadConfigs("""{"path": "/work/mise.toml"}"""));
        }),
        ("a config is seen by name in the folder or above it, else the person's own; the person's and the system's are trusted by nature", () =>
        {
            string work = Directory.CreateDirectory(Path.Join(root, "home", "work", "src")).FullName;
            string home = Path.Join(root, "home");
            string personal = Path.Join(home, ".config", "mise", "config.toml");
            List<string> own = [personal, Path.Join(home, "mise.toml")];
            Assert.Null(Mise.ConfigIn(work, own));

            File.WriteAllText(Path.Join(root, "home", "work", ".mise.toml"), "[tools]\n");
            Assert.Equal(Path.Join(root, "home", "work", ".mise.toml"), Mise.ConfigIn(Path.Join(work, "src"), own));
            File.WriteAllText(Path.Join(work, "mise.local.toml"), "[tools]\n");
            Assert.Equal(Path.Join(work, "mise.local.toml"), Mise.ConfigIn(work, own));
            Directory.CreateDirectory(Path.GetDirectoryName(personal)!);
            File.WriteAllText(personal, "[tools]\n");
            Assert.Equal(personal, Mise.ConfigIn(root, own));

            Func<string, string?> variables = name => name == "HOME" ? home : null;
            Assert.True(Mise.Personal(personal, home, variables));
            Assert.True(Mise.Personal(Path.Join(home, "mise.toml"), home, variables));
            Assert.False(Mise.Personal(Path.Join(root, "home", "work", ".mise.toml"), home, variables));
            // The system's own ends the list, wherever the system keeps it.
            Assert.True(Mise.Personal(Mise.PersonalConfigs(home, variables)[^1], home, variables));
        }),
        ("a refusal is mise's own trust where it says so, naming the file, else a failure with its words", () =>
        {
            MiseAnswer trust = Mise.Refused(new ChildResult(1, "", "mise ERROR error parsing config file: /work/mise.toml\nmise ERROR Config files in /work/mise.toml are not trusted.\nTrust them with `mise trust`."), "/usr/bin/mise");
            Assert.Equal((MiseProblem.MiseTrust, "/work/mise.toml"), (trust.Problem, trust.File));
            Assert.False(trust.Asked);

            MiseAnswer failed = Mise.Refused(new ChildResult(2, "", "error: unexpected argument '--json-extended' found"), "/usr/bin/mise");
            Assert.Equal(MiseProblem.Failed, failed.Problem);
            Assert.Contains("--json-extended", failed.Said);
        }));

    [Fact]
    public async Task Asked_through_a_stand_in_mise_answers_what_it_does_off_or_nowhere_the_answer_says_so()
    {
        Mise.Asker = _ => Task.FromResult(MiseAnswer.None(MiseProblem.NotFound, null));
        Assert.Equal(MiseProblem.NotFound, (await Mise.AskAsync(root, TestContext.Current.CancellationToken)).Problem);
        Mise.Asker = null;
        Mise.Used = false;
        Assert.Equal(MiseProblem.Off, (await Mise.AskAsync(root, TestContext.Current.CancellationToken)).Problem);
        Mise.Used = true;
        Mise.ProgramSearch = () => null;
        Assert.Equal(MiseProblem.NotFound, (await Mise.AskAsync(root, TestContext.Current.CancellationToken)).Problem);
    }

    /// <summary>An installation under the test's folder holding these SDKs, each with its runtime, as one dotnet finds.</summary>
    private DotnetFound Installation(string name, params string[] sdks)
    {
        string installation = Directory.CreateDirectory(Path.Join(root, name)).FullName;
        string host = Path.Join(installation, Dotnet.HostName);
        File.WriteAllText(host, "the installed host\n");
        foreach (string sdk in sdks)
        {
            string runtime = $"{sdk.Split('.')[0]}.0.0";
            string folder = Directory.CreateDirectory(Path.Join(installation, "sdk", sdk)).FullName;
            File.WriteAllText(Path.Join(folder, "dotnet.dll"), "cli\n");
            File.WriteAllText(Path.Join(folder, "dotnet.runtimeconfig.json"), $$"""{ "runtimeOptions": { "tfm": "net10.0", "framework": { "name": "Microsoft.NETCore.App", "version": "{{runtime}}" } } }""");
            Directory.CreateDirectory(Path.Join(installation, "shared", "Microsoft.NETCore.App", runtime));
        }
        return new DotnetFound(host, DotnetPlace.Installed);
    }
}
