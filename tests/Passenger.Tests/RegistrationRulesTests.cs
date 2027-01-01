using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Passenger.App;
using Passenger.App.Agents;
using Passenger.App.Mcp;
using Passenger.App.Run.Devices;
using Passenger.App.Web;
using Passenger.Core;
using Passenger.Languages;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests;

/// <summary>Each family of members Passenger grows (a served web language, an agent, a device's platform, a carried theme)
/// grows by one entry, which what follows from it is read from: a member written outside its entry, or a place an entry
/// cannot make held out of step with it, fails here, named.</summary>
[Collection(Beside.Name)]
[SameOnEverySystem]
public sealed class RegistrationRulesTests
{
    [Fact]
    public void Each_family_grows_by_one_entry() => Cases.All(
        ("a served web language is its Language entry, its kind and its WebServers entry", A_served_web_language_is_one_entry),
        ("an agent is its AgentSurface entry, the site's agents page held to it", An_agent_is_one_entry),
        ("a tool given another name is its McpTools.Former entry, docs/agents.md's table held to it", A_tools_former_name_is_one_entry),
        ("a device's platform is its TargetPlatform and its DevicePlatforms entry", A_devices_platform_is_one_entry),
        ("a carried theme is its tools/themes.py entry, the built-in source and ThemeSource.Carried held to it", A_carried_theme_is_one_entry));

    /// <summary>Every server kind has one entry, each serving a service a Language entry names, no two the same; and no
    /// switch or list of kinds is written outside WebServers.cs, so a new server's facts are its entry's alone. Read from
    /// the code as written, comments passed over.</summary>
    private static void A_served_web_language_is_one_entry()
    {
        Assert.Equal(Enum.GetValues<WebServerKind>().Order(), WebServers.All.Select(server => server.Kind).Order());
        Assert.True(WebServers.All.Select(server => server.Service).Distinct().Count() == WebServers.All.Count,
            "Two web servers' entries serve one language service, so which a file of it opens in is their order's");
        Language[] languages = [.. typeof(Language).GetFields(BindingFlags.Public | BindingFlags.Static).Where(field => field.FieldType == typeof(Language))
            .Select(field => (Language)field.GetValue(null)!)];
        foreach (WebServer server in WebServers.All)
        {
            Assert.True(languages.Any(language => language.Service == server.Service),
                $"{server.Name}'s entry serves {server.Service}, which no Language entry names, so no file opens in it");
            Assert.Same(server, WebServers.Of(server.Kind));
        }
        List<string> found = SourceFiles.Lines(@"WebServerKind\.\w+\s*(=>|or\b)|case\s+WebServerKind\.|\(WebServerKind\.\w+,[^)]*\)\s*=>",
            homes: ["src/Passenger.App/Web/WebServers.cs"]);
        Assert.True(found.Count == 0, "A web server's fact chosen by its kind outside its entry is one more place a new server must be written into, "
            + $"by hand and in step: give it to WebServer and set it in the server's entry in WebServers.All:\n{string.Join('\n', found)}");
    }

    /// <summary>The names tools had before are looked up in docs/agents.md, by someone whose rule in an agent names one, so its table is
    /// the code's own list: a name added there alone, or the other way round, fails.</summary>
    private static void A_tools_former_name_is_one_entry()
    {
        string[] table = [.. McpTools.Former.OrderBy(was => was.Key, StringComparer.Ordinal).Select(was => $"| `{was.Key}` | `{was.Value.Tool}` | {was.Value.Given} |")];
        string[] shown = [.. File.ReadAllLines(Path.Combine(Debuggees.Root, "docs", "agents.md")).Where(line => line.StartsWith("| `", StringComparison.Ordinal))];
        Assert.True(table.SequenceEqual(shown), $"docs/agents.md's table of old and new names is not McpTools.Former's, which is:\n{string.Join('\n', table)}");
    }

    /// <summary>Every command or configuration AgentSetup writes is shown by an agent's entry, which Settings › Agents
    /// lists; and the site's agents page, a page of Svelte no entry can write, shows each entry's setups as code, in the
    /// entries' order, as AgentSetup writes them for its own example (macOS's path, a folder of the person's, sh), and
    /// names each agent, so a setup changed or added in one place alone fails here.</summary>
    private static void An_agent_is_one_entry()
    {
        AgentSetup example = new("/Applications/Passenger.app/Contents/MacOS/Passenger", "/Users/you/src/app", ShellKind.Posix);
        AgentSetupShown[] setups = [.. AgentSurface.All.SelectMany(agent => agent.Setups)];
        HashSet<string> shown = [.. setups.Select(setup => setup.Text(example))];
        string[] unshown = [.. typeof(AgentSetup).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.PropertyType == typeof(string) && property.Name is not (nameof(AgentSetup.Executable) or nameof(AgentSetup.Folder) or nameof(AgentSetup.RunIn)))
            .Where(property => !shown.Contains((string)property.GetValue(example)!)).Select(property => property.Name)];
        Assert.True(unshown.Length == 0, $"AgentSetup writes {string.Join(", ", unshown)}, which no agent's entry shows, so Settings › Agents lists no "
            + "setup for it: give it to its agent's entry in AgentSurface.All (Setups)");
        string page = File.ReadAllText(Path.Combine(Debuggees.Root, "site-src", "src", "pages-written", "agents.svelte")).Replace("\r\n", "\n", StringComparison.Ordinal);
        string[] written = [.. Regex.Matches(page, @"<pre>(.*?)</pre>", RegexOptions.Singleline).Select(pre => SiteCode(pre.Groups[1].Value))];
        Assert.Equal(setups.Where(setup => setup.OnSite).Select(setup => setup.Text(example)), written);
        foreach (AgentSurface agent in AgentSurface.All.Where(agent => agent.Name.IsVerbatim))
        {
            Assert.True(page.Contains($">{agent.Name.English}<", StringComparison.Ordinal),
                $"The site's agents page names no {agent.Name.English}, an agent Settings › Agents sets up");
        }
    }

    /// <summary>Every platform has one entry, in its kind's order, no two named alike or by one framework; and no switch or
    /// list of platforms is written outside DevicePlatforms.cs, so a new platform's facts are its entry's alone (its own
    /// workload's code lists its targets). Read from the code as written, comments passed over.</summary>
    private static void A_devices_platform_is_one_entry()
    {
        Assert.Equal(Enum.GetValues<TargetPlatform>(), DevicePlatforms.All.Select(platform => platform.Platform));
        Assert.True(DevicePlatforms.All.Select(platform => platform.Name).Distinct(StringComparer.Ordinal).Count() == DevicePlatforms.All.Count,
            "Two platforms' entries share a name, so the chooser says two platforms' targets alike");
        Assert.True(DevicePlatforms.All.Select(platform => platform.Framework).OfType<string>().Distinct(StringComparer.Ordinal).Count()
            == DevicePlatforms.All.Count(platform => platform.Framework is not null), "Two platforms' entries take one framework's platform, so which it runs on is their order's");
        List<string> found = SourceFiles.Lines(@"TargetPlatform\.\w+\s*(=>|or\b)|case\s+TargetPlatform\.|=>\s*(Devices\.)?TargetPlatform\.\w+,",
            homes: ["src/Passenger.App/Run/Devices/DevicePlatforms.cs"]);
        Assert.True(found.Count == 0, "A platform's fact chosen by its kind outside its entry is one more place a new platform must be written into, "
            + $"by hand and in step: give it to DevicePlatform and set it in the platform's entry in DevicePlatforms.All:\n{string.Join('\n', found)}");
    }

    /// <summary>A carried theme is its entry in tools/themes.py's BUILT_IN, which writes its file and the built-in source's
    /// index; ThemeSource.Carried, which the command line reads before the app's resources can be, names the index's
    /// themes in its order, and no carried theme's name is written in src's C# beside it, so a theme added or taken out in
    /// one place alone fails here. Its description (ThemeDescriptions.resx) is held by just words, its pictures by
    /// FirstStartPicturesTests.</summary>
    private static void A_carried_theme_is_one_entry()
    {
        string folder = Path.Combine(Debuggees.Root, "src", "Passenger.App", "Theme", "BuiltIn");
        using JsonDocument index = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "passenger-themes.json")));
        string[] indexed = [.. index.RootElement.GetProperty("themes").EnumerateArray().Select(file =>
        {
            using JsonDocument theme = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, file.GetString()!)));
            return theme.RootElement.GetProperty("name").GetString()!;
        })];
        string script = File.ReadAllText(Path.Combine(Debuggees.Root, "tools", "themes.py")).Replace("\r\n", "\n", StringComparison.Ordinal);
        int builtIn = script.IndexOf("\nBUILT_IN = {\n", StringComparison.Ordinal);
        Assert.True(builtIn >= 0, "tools/themes.py has no BUILT_IN, so the rule no longer reads which themes Passenger carries");
        string[] entries = [.. Regex.Matches(script[builtIn..script.IndexOf("\n}\n", builtIn, StringComparison.Ordinal)], "^    \"([^\"]+)\": dict\\(", RegexOptions.Multiline)
            .Select(entry => entry.Groups[1].Value)];
        Assert.True(entries.SequenceEqual(indexed), $"tools/themes.py carries {string.Join(", ", entries)}, the built-in source's index {string.Join(", ", indexed)}: "
            + "write the built-in source again with just themes src/Passenger.App/Theme/BuiltIn");
        Assert.True(ThemeSource.Carried.SequenceEqual(indexed), $"ThemeSource.Carried names {string.Join(", ", ThemeSource.Carried)}, where Passenger carries "
            + $"{string.Join(", ", indexed)}, so --look and a theme's base take another list than the app carries");
        List<string> found = [.. indexed.SelectMany(name => SourceFiles.Lines(Regex.Escape($"\"{name}\""), homes: ["src/Passenger.App/Theme/ThemeSources.cs"]))];
        Assert.True(found.Count == 0, "A carried theme named in src's C# beside ThemeSource.Carried is a place a theme added or taken out is left "
            + $"behind in: read ThemeSource.Carried:\n{string.Join('\n', found)}");
    }

    /// <summary>A code block of the site's page as it reads: a JavaScript string's text, its escaped $ as one, a line a
    /// backslash carries on joined to the next.</summary>
    private static string SiteCode(string pre)
    {
        string text = pre.StartsWith("{`", StringComparison.Ordinal) && pre.EndsWith("`}", StringComparison.Ordinal) ? pre[2..^2].Replace("\\$", "$", StringComparison.Ordinal) : pre;
        return Regex.Replace(text, @" \\\n\s*", " ");
    }
}
