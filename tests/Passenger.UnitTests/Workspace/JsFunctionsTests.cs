using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>Where JavaScript a JS interop call names is declared, so Go to Declaration from the call lands on the function: each
/// way a script declares one (a declaration, a class, a function or arrow function assigned or given as a member, a method),
/// never a call of it or a mention in a comment; and the files a module's path names under the projects that serve it.</summary>
public class JsFunctionsTests
{
    private const string Script = """
        // greet("Ada") says hello; function greet(x) { } in a comment declares nothing.
        export function greet(name) {
            return "Hello, " + name;
        }

        window.app = {
            shout: function (text) { return text.toUpperCase(); },
            "whisper": (text) => text.toLowerCase(),
            later: async x => x,
        };

        window.focusOn = (id) => document.getElementById(id).focus();
        const sum = async (a, b) => a + b;

        export class Map {
            draw(at) {
                greet("map");
            }
        }

        const url = "http://example.com/greet";
        /* function shout() { } */
        """;

    /// <summary>A script's functions are found by their names, and a module's path by the projects serving
    /// it.</summary>
    [Fact]
    public void A_scripts_functions_are_found_by_their_names() => Cases.All(
        (nameof(A_function_declaration_is_found_by_its_name_and_its_calls_and_comments_are_not),
            A_function_declaration_is_found_by_its_name_and_its_calls_and_comments_are_not),
        (nameof(An_arrow_function_assigned_a_class_and_a_method_are_each_found), An_arrow_function_assigned_a_class_and_a_method_are_each_found),
        (nameof(A_component_and_its_code_behind_share_one_collocated_script_and_a_minified_copy_is_no_script_to_read),
            A_component_and_its_code_behind_share_one_collocated_script_and_a_minified_copy_is_no_script_to_read),
        (nameof(A_modules_path_follows_its_script_as_its_page_is_served_it), A_modules_path_follows_its_script_as_its_page_is_served_it));

    private void A_modules_path_follows_its_script_as_its_page_is_served_it()
    {
        ScriptProject app = new(In("App", "App.csproj"), In("App", "App.csproj"));
        ScriptProject library = new(In("Lib", "Lib.csproj"), In("Lib", "Lib.csproj"));
        Dictionary<string, string> moved = new()
        {
            [In("App", "Pages", "Map.razor.js")] = In("App", "Maps", "Map.razor.js"),
            [In("App", "wwwroot", "js", "site.js")] = In("App", "wwwroot", "scripts", "site.js"),
            [In("Lib", "Dial.razor.js")] = In("Lib", "Dials", "Dial.razor.js"),
            [In("App", "Gone.razor.js")] = In("Lib", "Gone.razor.js"),
            [In("App", "both.js")] = In("App", "moved.js"),
        };
        foreach ((string given, string expected, bool left) in ((string, string, bool)[])
            [("./Pages/Map.razor.js", "./Maps/Map.razor.js", false), ("Pages/Map.razor.js?v=1", "Maps/Map.razor.js?v=1", false), ("/js/site.js", "/scripts/site.js", false),
                ("./_content/Lib/Dial.razor.js", "./_content/Lib/Dials/Dial.razor.js", false), ("./Gone.razor.js", "./Gone.razor.js", true), ("./Other/Map.razor.js", "./Other/Map.razor.js", false),
                ("https://example.com/Pages/Map.razor.js", "https://example.com/Pages/Map.razor.js", false), ("//Pages/Map.razor.js", "//Pages/Map.razor.js", false), ("./both.js", "./both.js", false)])
        {
            string text = $"await JS.InvokeAsync<IJSObjectReference>(\"import\", \"{given}\");";
            (IReadOnlyList<TextEdit> edits, IReadOnlyList<string> named) = JsModuleMoves.Followed(text, moved, [app, library], [app, library], f => f == In("App", "wwwroot", "both.js"));
            string now = edits.Aggregate(text, (at, e) => at[..e.Start] + e.Text + at[(e.Start + e.Length)..]);
            Assert.True(now.Contains($"\"{expected}\"", StringComparison.Ordinal) && named.Count == (left ? 1 : 0), $"{given} became {now}, left: {string.Join(", ", named)}");
        }

        static string In(params string[] parts) => Path.Combine([Path.GetTempPath(), "scripts", .. parts]);
    }

    private void A_function_declaration_is_found_by_its_name_and_its_calls_and_comments_are_not()
    {
        Assert.Equal(["export function greet(name) {"], Lines(Script, "greet"));
    }

    private void An_arrow_function_assigned_a_class_and_a_method_are_each_found()
    {
        Assert.Equal(["window.focusOn = (id) => document.getElementById(id).focus();"], Lines(Script, "focusOn"));
        Assert.Equal(["const sum = async (a, b) => a + b;"], Lines(Script, "sum"));
        Assert.Equal(["export class Map {"], Lines(Script, "Map"));
        Assert.Equal(["draw(at) {"], Lines(Script, "draw"));
    }

    private void A_component_and_its_code_behind_share_one_collocated_script_and_a_minified_copy_is_no_script_to_read()
    {
        Assert.Equal(Path.Combine("Pages", "Map.razor.js"), JsFunctions.CollocatedOf(Path.Combine("Pages", "Map.razor")));
        Assert.Equal(Path.Combine("Pages", "Map.razor.js"), JsFunctions.CollocatedOf(Path.Combine("Pages", "Map.razor.cs")));
        Assert.Equal(Path.Combine("Pages", "Index.cshtml.js"), JsFunctions.CollocatedOf(Path.Combine("Pages", "Index.cshtml")));
        Assert.Null(JsFunctions.CollocatedOf("Program.cs"));
        Assert.True(JsFunctions.IsScript("site.js"));
        Assert.True(JsFunctions.IsScript("module.mjs"));
        Assert.False(JsFunctions.IsScript("bootstrap.bundle.min.js"));
        Assert.False(JsFunctions.IsScript("site.css"));
    }

    /// <summary>The trimmed lines of a script where an identifier is declared.</summary>
    private static string[] Lines(string script, string identifier) =>
        [.. JsFunctions.Declared(script, identifier).Select(d =>
        {
            int start = script.LastIndexOf('\n', Math.Max(0, d.Start - 1)) + 1;
            int end = script.IndexOf('\n', d.Start);
            return script[start..(end < 0 ? script.Length : end)].Trim();
        })];
}
