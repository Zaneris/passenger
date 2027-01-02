using System.Text.Json;
using System.Text.RegularExpressions;
using Passenger.App.Debugging;
using Passenger.Core;
using Passenger.Dap;

namespace Passenger.UnitTests.Debugger;

/// <summary>What .NET's browser debug proxy says of a stop and of values, as the Debug window shows them: a stop's .NET frames
/// alone, the browser's own passed over; values in C#'s words and types, an array's elements by their indices, a RootHidden
/// collection's gathered as one; a breakpoint's file matched whole by its pattern.</summary>
public sealed class WebAssemblyValuesTests
{
    private sealed class Nested;

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    [Fact]
    public void What_the_browser_debug_proxy_says_of_a_stop_and_its_values_shows_as_the_Debug_window_shows_a_programs() => Cases.All(
        ("a stop's frames are its dotnet frames with their file place and locals the browser's own passed over", () =>
        {
            string file = OperatingSystem.IsWindows() ? @"C:\app\Pages\Counter.razor" : "/app/Pages/Counter.razor";
            string url = new Uri(file).AbsoluteUri;
            JsonElement paused = Json($$$"""
                {"callFrames":[
                  {"functionName":"App.Pages.Counter.OnInitialized","callFrameId":"dotnet:scope:1","location":{"scriptId":"dotnet://197_0","lineNumber":17,"columnNumber":8},
                   "url":"{{{url}}}","scopeChain":[{"type":"local","object":{"type":"object","objectId":"dotnet:scope:1"}}]},
                  {"callFrameId":"-66.2.2","functionName":"$func1401","location":{"scriptId":"15","lineNumber":0,"columnNumber":478351},"url":"",
                   "scopeChain":[{"type":"local","object":{"objectId":"-66.2.19"}}]}],
                 "reason":"other","hitBreakpoints":["br:1:17:0"]}
                """);
            WebAssemblyFrame frame = Assert.Single(WebAssemblyValues.Frames(paused));
            Assert.Equal(new WebAssemblyFrame("dotnet:scope:1", "App.Pages.Counter.OnInitialized", file, 17, 8, "dotnet:scope:1", "dotnet://197_0"), frame);
        }),
        ("a frame's module is the one the proxy told its source of, the user's where its symbols name a file of theirs or it was built unoptimized", () =>
        {
            string root = OperatingSystem.IsWindows() ? @"C:\" : "/";
            string app = Path.Combine(root, "app"), library = Path.Combine(root, "library");
            // A source this machine has is told by its file's address, one it has not by the proxy's own.
            JsonElement Parsed(string script, string module, string path, bool here)
            {
                string written = path.Replace('\\', '/').TrimStart('/');
                string url = here ? new Uri(path).AbsoluteUri : $"dotnet://{module}/{written}";
                return Json($$"""{"scriptId":"{{script}}","url":"{{url}}","dotNetUrl":"dotnet://{{module}}/{{written}}"}""");
            }
            static WebAssemblyFrame Frame(string script, string? path) => new("dotnet:scope:1", "M", path, 0, 0, null, script);
            void Tell(WebAssemblyModules modules)
            {
                modules.Heard(Parsed("dotnet://1_0", "App.dll", Path.Combine(app, "Pages", "Counter.razor"), here: true));
                modules.Heard(Parsed("dotnet://2_0", "Library.dll", Path.Combine(library, "Twice.cs"), here: true));
                modules.Heard(Parsed("dotnet://3_0", "Debug.dll", Path.Combine(root, "elsewhere", "Steps.cs"), here: false));
                modules.Heard(Parsed("dotnet://4_0", "Made.dll", Path.Combine(app, "generated", "Made.cs"), here: true));
                modules.Heard(Json("""{"scriptId":"15","url":"http://localhost/_framework/dotnet.js"}"""));
            }
            HashSet<string> unoptimized = ["Debug.dll"];
            WebAssemblyModules modules = new(new OwnCode([app], Apart: [Path.Combine(app, "generated")]), unoptimized.Contains, _ => null);
            Tell(modules);
            Assert.Equal(("App.dll", "Library.dll", (string?)null), (modules.ModuleOf(Frame("dotnet://1_0", null)), modules.ModuleOf(Frame("dotnet://2_0", null)), modules.ModuleOf(Frame("15", null))));
            Assert.True(modules.IsOwn(Frame("dotnet://1_0", Path.Combine(app, "Pages", "Counter.razor"))) && modules.IsOwn(Frame("dotnet://3_0", null)),
                "The app's module, or one built unoptimized, was judged outside the user's code");
            Assert.False(modules.IsOwn(Frame("dotnet://2_0", Path.Combine(library, "Twice.cs"))) || modules.IsOwn(Frame("dotnet://4_0", Path.Combine(app, "generated", "Made.cs"))),
                "A library built optimized whose sources are elsewhere, or set apart, was judged the user's code");
            Assert.True(modules.IsOwn(Frame("dotnet://9_9", Path.Combine(app, "Told.cs"))) && !modules.IsOwn(Frame("dotnet://9_9", Path.Combine(library, "Told.cs"))),
                "A frame of a module the proxy told nothing of was not judged by its own file");
            WebAssemblyModules alone = new(new OwnCode([app], Alone: true), unoptimized.Contains, _ => null);
            Tell(alone);
            Assert.False(alone.IsOwn(Frame("dotnet://3_0", null)), "A module built unoptimized was the user's where their files alone make code theirs");
        }),
        ("a frame is named by its type and method, a constructor's, a generic type's and an explicit implementation's too", () =>
        {
            string Named(string method, IReadOnlyDictionary<string, int>? types) => new WebAssemblyFrame("dotnet:scope:1", method, null, 0, 0, null, null).ShortMethod(types);
            Dictionary<string, int> types = new() { ["App.Pages.Counter"] = 9, ["App.Pages.Counter.Row"] = 9, ["App.Grid"] = 3, ["Program"] = 0 };
            foreach ((string method, string known, string alone) in new[]
            {
                ("App.Pages.Counter.OnInitialized", "Counter.OnInitialized", "Counter.OnInitialized"),
                ("App.Pages.Counter..ctor", "Counter..ctor", "Counter..ctor"),
                ("App.Pages.Counter..cctor", "Counter..cctor", "Counter..cctor"),
                ("App.Grid<System.Int32>.Reload", "Grid<int>.Reload", "Grid<int>.Reload"),
                ("App.Grid<System.Collections.Generic.List<App.Item>>..ctor", "Grid<List<Item>>..ctor", "Grid<List<Item>>..ctor"),
                ("App.Pages.Counter.System.IDisposable.Dispose", "Counter.System.IDisposable.Dispose", "IDisposable.Dispose"),
                ("App.Pages.Counter.Row.Show", "Counter.Row.Show", "Row.Show"),
                ("App.Pages.Counter.<Load>b__0_1", "Counter.<Load>b__0_1", "Counter.<Load>b__0_1"),
                ("Program.<Main>$", "Program.<Main>$", "Program.<Main>$"),
                ("Main", "Main", "Main"),
            })
            {
                Assert.Equal((known, alone), (Named(method, types), Named(method, null)));
            }
            Assert.Equal((typeof(WebAssemblyFrame).Namespace!.Length, typeof(Nested).Namespace!.Length),
                (AssemblyFacts.TypesIn(typeof(WebAssemblyFrame).Assembly.Location)![typeof(WebAssemblyFrame).FullName!], AssemblyFacts.TypesIn(typeof(Nested).Assembly.Location)![typeof(Nested).FullName!.Replace('+', '.')]));
        }),
        ("values show as C# writes them with C#'s type names and only objects open", () =>
        {
            JsonElement number = Json("""{"type":"number","value":41,"description":"41","className":"Int32"}""");
            Assert.Equal(("41", "int"), (WebAssemblyValues.Shown(number), WebAssemblyValues.TypeOf(number)));
            JsonElement text = Json("""{"type":"string","value":"say \"hi\"\n","description":"say \"hi\"\n","objectId":"dotnet:object:5"}""");
            Assert.Equal(("\"say \\\"hi\\\"\\n\"", "string"), (WebAssemblyValues.Shown(text), WebAssemblyValues.TypeOf(text)));
            Assert.Null(WebAssemblyValues.Inside(text));
            JsonElement component = Json("""{"type":"object","value":null,"description":"App.Pages.Counter","className":"App.Pages.Counter","objectId":"dotnet:object:2"}""");
            Assert.Equal(("App.Pages.Counter", "App.Pages.Counter", "dotnet:object:2"),
                (WebAssemblyValues.Shown(component), WebAssemblyValues.TypeOf(component), WebAssemblyValues.Inside(component)));
            JsonElement none = Json("""{"type":"object","subtype":"null","value":null,"className":"App.Pages.Counter","description":"App.Pages.Counter"}""");
            Assert.Equal("null", WebAssemblyValues.Shown(none));
            Assert.Null(WebAssemblyValues.Inside(none));
            Assert.Null(WebAssemblyValues.TypeOf(Json("""{"type":"number","value":1.0,"description":"1","className":"Object"}""")));
        }),
        ("an array's elements are read in order by their indices, an object's members are no array's", () =>
        {
            JsonElement numbers = Json("""{"type":"object","value":null,"description":"int[250]","className":"int[]","objectId":"dotnet:array:7","subtype":"array"}""");
            Assert.True(WebAssemblyValues.Inside(numbers) is { } array && WebAssemblyValues.IsArray(array), "An array's value opened to no elements");
            Assert.False(WebAssemblyValues.IsArray("dotnet:object:2"), "An object's members were read as an array's elements");
            JsonElement read = Json("""
                {"result":[{"name":"0","value":{"type":"number","value":4,"description":"4","className":"Int32"}},
                  {"name":"1, 2","value":{"type":"number","value":5,"description":"5","className":"Int32"}},{"name":"broken"}]}
                """);
            Assert.Equal(["0 = 4", "1, 2 = 5"], WebAssemblyValues.Elements(read).Select(element => $"{element.Index} = {WebAssemblyValues.Shown(element.Value)}"));
        }),
        ("a RootHidden collection's elements the proxy lifts into an object's members gather by their indices where the first stood, to open in ranges", () =>
        {
            string items = string.Join(",", Enumerable.Range(0, 250).Select(i => $$$"""{"name":"Items[{{{i}}}]","value":{"type":"number","value":{{{i}}},"description":"{{{i}}}","className":"Int32"}}"""));
            JsonElement read = Json($$$"""
                {"result":[{"name":"Count","value":{"type":"number","value":250,"description":"250","className":"Int32"}},{{{items}}},
                  {"name":"Grid (Base)[1, 2]","value":{"type":"number","value":7,"description":"7","className":"Int32"}},{"name":"Capacity","get":{"type":"function"}},{"name":"Gone"}],
                 "privateProperties":[{"name":"Count","value":{"type":"number","value":0,"description":"0","className":"Int32"}}]}
                """);
            IReadOnlyList<WebAssemblyMember> members = WebAssemblyValues.Members(read);
            Assert.Equal(["Count", "Items", "Grid (Base)", "Capacity"], members.Select(member => member.Name));
            Assert.True(members[0].Run is null && members[3].Run is null, "An object's own member was taken for a lifted element");
            Assert.Equal("250", WebAssemblyValues.Shown(JsonMembers.Object(members[0].Property, "value")!.Value));
            IReadOnlyList<WebAssemblyElement> run = members[1].Run!;
            Assert.Equal(Enumerable.Range(0, 250).Select(i => i.ToString(System.Globalization.CultureInfo.InvariantCulture)), run.Select(element => element.Index));
            Assert.Equal(("Items[249]", "249"), (run[^1].Member, WebAssemblyValues.Shown(run[^1].Value)));
            Assert.Equal([(0UL, 100UL), (100UL, 100UL), (200UL, 50UL)], ValueRanges.Of(0, (ulong)run.Count));
            Assert.Equal(("1, 2", "Grid (Base)[1, 2]"), (members[2].Run!.Single().Index, members[2].Run!.Single().Member));
            Assert.True(WebAssemblyValues.Lifted("Items[]") is null && WebAssemblyValues.Lifted("[4]") is null && WebAssemblyValues.Lifted("Name[x]") is null,
                "A name that is no member's lifted element was read as one");
        }),
        ("a page's failure begins with what happened, past the exceptions that only hold it", () => Cases.Each(
        [
            ("ManagedError: AggregateException_ctor_DefaultMessage (Root component type 'App.Gone' could not be found (in 'App').)\n   at Start()", "Root component type 'App.Gone' could not be found (in 'App').\n   at Start()", true),
            ("One or more errors occurred. (One or more errors occurred. (No such item))", "No such item", false),
            ("AggregateException_ctor_DefaultMessage (cut", "AggregateException_ctor_DefaultMessage (cut", false),
            ("crit: App[0]\n      Unhandled", "crit: App[0]\n      Unhandled", true),
            ("a page's own words (all of them)", "a page's own words (all of them)", false),
        ], row => Assert.Equal((row.Item2, row.Item3), (WebAssemblyValues.Plain(row.Item1), WebAssemblyValues.Fails(row.Item1))), row => row.Item1)),
        ("a breakpoint's pattern matches its file whole by either separator and in any case only where asked", () =>
        {
            Regex either = new(WebAssemblyValues.PatternOf("/app/Pages/Counter.razor", ignoreCase: true));
            Assert.True(either.IsMatch("/app/Pages/Counter.razor") && either.IsMatch(@"\APP\pages\counter.razor"), "The pattern missed its file named another way");
            Assert.False(either.IsMatch("/app/Pages/Counter.razor.cs") || either.IsMatch("/other/app/Pages/Counter.razor"), "The pattern matched another file");
            Assert.False(new Regex(WebAssemblyValues.PatternOf("/app/Pages/Counter.razor", ignoreCase: false)).IsMatch("/app/pages/Counter.razor"),
                "A file system that tells case apart had another file's breakpoint");
        }),
        ("a tracepoint's string is quoted unless nq and its whole number is as wide as its type under h", () =>
        {
            JsonElement name = Json("""{"type":"string","value":"Ada","description":"Ada","objectId":"dotnet:object:5"}""");
            Assert.Equal(("\"Ada\"", "Ada"), (DisplayFormat.Shown(WebAssemblyValues.Displayed(name), []), DisplayFormat.Shown(WebAssemblyValues.Displayed(name), ["nq"])));
            Assert.Equal(("14", "0x0000000e"), (Shown("""{"type":"number","value":14,"description":"14","className":"Int32"}""", []),
                Shown("""{"type":"number","value":14,"description":"14","className":"Int32"}""", ["h"])));
            Assert.Equal("0x000000000000000e", Shown("""{"type":"number","value":14,"description":"14","className":"System.Int64"}""", ["h"]));
            Assert.Equal("0xffffffff", Shown("""{"type":"number","value":-1,"description":"-1","className":"Object"}""", ["h"]));
            Assert.Equal("3", Shown("""{"type":"number","value":3,"description":"3","className":"Double"}""", ["h"]));
            Assert.Equal("2.5", Shown("""{"type":"number","value":2.5,"description":"2.5"}""", ["h"]));

            static string Shown(string value, string[] specifiers) => DisplayFormat.Shown(WebAssemblyValues.Displayed(Json(value)), specifiers);
        }));

}
