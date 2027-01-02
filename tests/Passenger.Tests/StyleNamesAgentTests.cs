using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App.Mcp;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>A class or an id found and renamed by an agent over a plain site, with no Node.js: the same places from every
/// rule that names it, whatever at-rule or rule holds it, from a page's attribute and its style block; every one of them
/// changed, and nothing of a page that shares no stylesheet; where SCSS or a script puts the name together, a library's
/// file names it, or the pages use the new name already, the rename refused, naming those places, until it is forced; and
/// an app's scripts with the stylesheets they import (#3168).</summary>
[Collection(Beside.Name)]
public sealed class StyleNamesAgentTests : McpRig
{
    private const string Index = """
        <!DOCTYPE html>
        <html>
        <head>
          <link rel="stylesheet" href="css/site.css" />
          <link rel="stylesheet" href="lib/kit.css" />
          <style>
            body > .foo { margin: 0; }
          </style>
        </head>
        <body>
          <p class="foo" id="top">one</p><p class="bar foo">two</p>
          <a href="#top">Up</a><div class="card card-title wide"></div><b class="20-off"></b>
          <script src="js/site.js"></script>
        </body>
        </html>

        """;

    private const string Sheet = """
        @import "parts.css";
        .foo { color: red; }
        .bar .foo { color: blue; }
        @media (min-width: 600px) {
          .foo { color: green; }
        }
        @supports (display: grid) { .foo { gap: 1px; } }
        @layer base { .foo { gap: 2px; } }
        @container (width > 30em) { .foo { gap: 3px; } }
        @scope (.foo) to (.bar) { p { gap: 4px; } }
        .box { gap: 5px; &:hover .foo { gap: 6px; } }
        [class~="foo"] { gap: 7px; }
        #top { gap: 8px; }
        .card-title, .wide { gap: 9px; }
        .\32 0-off { gap: 10px; }

        """;

    private const string Script = """
        document.querySelector('.foo').classList.add('foo');
        document.getElementById('top').className = 'card-' + kind;

        """;

    private static readonly (string Path, string Text)[] Site =
    [
        ("index.html", Index),
        ("about.html", "<link rel=\"stylesheet\" href=\"css/site.css\" />\n<p class=\"foo\">about</p>\n"),
        ("other.html", "<link rel=\"stylesheet\" href=\"css/other.css\" />\n<p class=\"foo\">other</p>\n"),
        ("css/site.css", Sheet),
        ("css/parts.css", ".foo::before { gap: 0; }\n"),
        ("css/other.css", ".foo { color: plum; }\n"),
        ("css/theme.scss", ".card {\n  color: red;\n\n  &-title {\n    color: blue;\n  }\n}\n"),
        ("lib/kit.css", ".wide { width: 100%; } .wide > p { margin: 0; } .bar .wide { margin: 1px; }\n"),
        ("js/site.js", Script),
        ("app/package.json", "{ \"name\": \"app\" }\n"),
        ("app/src/main.jsx", "import './App.css';\nimport tiles from './tile.module.css';\n"),
        ("app/src/App.jsx", App),
        ("app/src/App.css", ".hero { color: red; }\n"),
        ("app/src/tile.module.css", ".hero-tile { color: red; }\n"),
        ("app/src/apart.css", ".lone { color: red; }\n"),
    ];

    private const string App = """
        import tiles from './tile.module.css';
        export const App = ({ big }) => <p className={big ? 'hero' : "hero lone"} title="Don't">It's <b className={tiles.heroTile}>big</b></p>;

        """;

    /// <summary>Where the class is named: each file, and how many times.</summary>
    private static readonly (string Path, int Times)[] Named = [("index.html", 3), ("about.html", 1), ("css/site.css", 9), ("css/parts.css", 1), ("js/site.js", 2)];

    [Fact]
    public async Task An_agent_finds_and_renames_a_class_wherever_its_stylesheets_pages_and_scripts_name_it()
    {
        string site = PathNames.Canonical(TestFolders.Create("style-names-"));
        DeleteAtEnd(site);
        foreach ((string path, string text) in Site)
        {
            TestFolders.Write(site, path, text);
        }
        await using McpClient client = await Start(["--mcp", site]);

        string[] first = await UsesAsync(client, "css/site.css", Sheet, "\n.fo");
        Assert.True(Named.All(n => first.Count(u => u.StartsWith(n.Path.Replace('/', Path.DirectorySeparatorChar) + ":", StringComparison.Ordinal)) == n.Times) && first.Length == Named.Sum(n => n.Times),
            $"From its first rule the class is used at:\n{string.Join("\n", first)}");
        foreach ((string path, string text, string after) in ((string, string, string)[])
            [("css/site.css", Sheet, "600px) {\n  .fo"), ("css/site.css", Sheet, "grid) { .f"), ("css/site.css", Sheet, "base { ."), ("css/site.css", Sheet, "30em) { .foo"), ("css/site.css", Sheet, "@scope (.f"),
                ("css/site.css", Sheet, "&:hover .fo"), ("css/site.css", Sheet, "class~=\"fo"), ("index.html", Index, "<p class=\"fo"), ("index.html", Index, "bar foo"), ("index.html", Index, "body > .f"),
                ("css/parts.css", ".foo::before { gap: 0; }\n", ".foo")])
        {
            string[] here = await UsesAsync(client, path, text, after);
            Assert.True(here.SequenceEqual(first), $"From {path}, after '{after}', the class is used at:\n{string.Join("\n", here)}\nand from its first rule at:\n{string.Join("\n", first)}");
        }

        string renamed = (await Call(client, McpTools.CodeRename, new(At(Sheet, Slashed("css/site.css"), "600px) {\n  .fo")) { ["newName"] = ".zed" })).GetString()!;
        Assert.StartsWith("Renamed in 5 files: ", renamed, StringComparison.Ordinal);
        foreach ((string path, string text) in Site)
        {
            string expected = Named.Any(n => n.Path == path) ? text.Replace("foo", "zed", StringComparison.Ordinal) : text;
            Assert.Equal(expected, File.ReadAllText(Path.Combine(site, path)));
        }

        Assert.StartsWith("Renamed in 3 files: ", (await Call(client, McpTools.CodeRename, new(At(Index, "index.html", "href=\"#to")) { ["newName"] = "start" })).GetString(), StringComparison.Ordinal);
        Assert.Contains("id=\"start\"", File.ReadAllText(Path.Combine(site, "index.html")), StringComparison.Ordinal);
        Assert.Contains("<a href=\"#start\">", File.ReadAllText(Path.Combine(site, "index.html")), StringComparison.Ordinal);
        Assert.Contains("\n#start { gap: 8px; }", File.ReadAllText(Path.Combine(site, "css/site.css")), StringComparison.Ordinal);
        Assert.Contains("getElementById('start')", File.ReadAllText(Path.Combine(site, "js/site.js")), StringComparison.Ordinal);

        string before = File.ReadAllText(Path.Combine(site, "index.html"));
        Dictionary<string, object?> title = new(At(before, "index.html", "card card-ti")) { ["newName"] = "card-head" };
        JsonElement uses = await Call(client, McpTools.CodeUsages, new(title.Where(a => a.Key != "newName")));
        Assert.Equal("2 places may use it too: theme.scss:4 &-title; site.js:2 card-", uses.GetProperty("note").GetString());
        CallToolResult held = await Result(client, McpTools.CodeRename, title);
        Assert.True(held.IsError == true && Text(held) == "Rename was not applied: 2 places may use it too: theme.scss:4 &-title; site.js:2 card-; force: true renames it anyway",
            $"Renaming a class SCSS and a script put together answered: {Text(held)}");
        Assert.Equal(before, File.ReadAllText(Path.Combine(site, "index.html")));
        string forced = (await Call(client, McpTools.CodeRename, new(title) { ["force"] = true })).GetString()!;
        Assert.StartsWith("Renamed in 2 files, leaving theme.scss:4 &-title; site.js:2 card-: ", forced, StringComparison.Ordinal);
        Assert.Contains("class=\"card card-head wide\"", File.ReadAllText(Path.Combine(site, "index.html")), StringComparison.Ordinal);

        held = await Result(client, McpTools.CodeRename, new(At(File.ReadAllText(Path.Combine(site, "index.html")), "index.html", "card-head wi")) { ["newName"] = "broad" });
        Assert.True(held.IsError == true && Text(held).Contains("1 place may use it too: kit.css:1 wide", StringComparison.Ordinal), $"Renaming a class a library's stylesheet names answered: {Text(held)}");
        Assert.StartsWith("Renamed in 2 files: ", (await Call(client, McpTools.CodeRename, new(At(File.ReadAllText(Path.Combine(site, "index.html")), "index.html", "\"20-o")) { ["newName"] = "30:off" })).GetString(), StringComparison.Ordinal);
        Assert.Contains("\n.\\33 0\\:off { gap: 10px; }", File.ReadAllText(Path.Combine(site, "css/site.css")), StringComparison.Ordinal);

        // An app with no page: what its scripts import is theirs, while a module's name and a sheet nothing imports are told.
        string script = Slashed("app/src/App.jsx");
        Assert.StartsWith("Renamed in 2 files: ", (await Call(client, McpTools.CodeRename, new(At(".hero { color: red; }\n", Slashed("app/src/App.css"), ".he")) { ["newName"] = "lead" })).GetString(), StringComparison.Ordinal);
        Assert.Equal(App.Replace("'hero'", "'lead'", StringComparison.Ordinal).Replace("\"hero lone", "\"lead lone", StringComparison.Ordinal), File.ReadAllText(Path.Combine(site, script)));
        foreach ((string sheet, string text, string named, string told) in ((string, string, string, string)[])
            [("app/src/tile.module.css", ".hero-tile { color: red; }\n", ".hero-t", "App.jsx:2 tiles.heroTile"), ("app/src/apart.css", ".lone { color: red; }\n", ".lo", "App.jsx:2 lone")])
        {
            held = await Result(client, McpTools.CodeRename, new(At(text, Slashed(sheet), named)) { ["newName"] = "other" });
            Assert.True(held.IsError == true && Text(held).Contains($"1 place may use it too: {told};", StringComparison.Ordinal), $"Renaming {named}… from {sheet} answered: {Text(held)}");
        }

        // A name the same pages use already would make the two one: refused, naming where it stands, until forced.
        string merging = File.ReadAllText(Path.Combine(site, "index.html"));
        held = await Result(client, McpTools.CodeRename, new(At(merging, "index.html", "class=\"ze")) { ["newName"] = "bar" });
        Assert.True(held.IsError == true && Text(held).StartsWith("Rename was not applied: .bar is used already: index.html:11 bar; ", StringComparison.Ordinal)
            && Text(held).EndsWith("; force: true renames it anyway", StringComparison.Ordinal), $"Renaming a class to one its pages use answered: {Text(held)}");
        Assert.Equal(merging, File.ReadAllText(Path.Combine(site, "index.html")));

        held = await Result(client, McpTools.CodeRename, new(At(File.ReadAllText(Path.Combine(site, "index.html")), "index.html", "card-head wi")) { ["newName"] = "too wide" });
        Assert.True(held.IsError == true && Text(held) == "'too wide' can't name a class or an id, so .wide keeps its name", $"Renaming a class to two words answered: {Text(held)}");
    }

    private async Task<string[]> UsesAsync(McpClient client, string path, string text, string after) =>
        [.. Used(await Call(client, McpTools.CodeUsages, At(text, Slashed(path), after))).Select(u => $"{u.Path}:{u.Line}:{u.Column}").Order(StringComparer.Ordinal)];

    private static string Slashed(string path) => path.Replace('/', Path.DirectorySeparatorChar);
}
