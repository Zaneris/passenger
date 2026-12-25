using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Passenger.App;
using Passenger.Editor;
using Passenger.Languages.TextMate;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>The files beside the C# in colour: a project file, settings with comments, a CI workflow, a README and a
/// script each open with their tokens in their kinds' colours, in either theme; typing keeps the colours right however
/// far a comment or a code fence it opens or closes reaches; Comment with Line Comment and with Block Comment write
/// each language's own comments; and a tag's name lights up with its pair's.</summary>
public sealed class FileColoursTests : FileColoursFolder
{
    private const string Project = """
        <?xml version="1.0" encoding="utf-8"?>
        <Project Sdk="Microsoft.NET.Sdk">
          <!-- The build: an executable,
               with its analyzers. -->
          <PropertyGroup>
            <OutputType>Exe</OutputType>
            <Description>Shapes &amp; their areas</Description>
          </PropertyGroup>
          <ItemGroup>
            <PackageReference Include="Serilog" Version="4.0.0" />
            <None Update="appsettings.json">
              <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>
            </None>
          </ItemGroup>
        </Project>

        """;

    private const string EmbeddedCode = """"
        using System.Diagnostics.CodeAnalysis;
        using System.Text.RegularExpressions;

        static class Queries
        {
            [StringSyntax("Sql")]
            private static string Query { get; set; } = "select 7";

            [StringSyntax(StringSyntaxAttribute.Xml)]
            private static string Layout { get; set; } = "<root id='4' />";

            private static void Run([StringSyntax("Sql")] string command) { }

            private static void Read(int userId)
            {
                Run(command: "SELECT customer FROM users WHERE id = 71");
                Run("s\u0065lect 36");

                // language=SQL
                string marked = @"UPDATE customers SET active = 1";
                string block = /* lang=sql */ "TRUNCATE TABLE staging";
                Run($"""
                    /* multiline
                    SQL comment */
                    select customer
                    from customers
                    where id = {userId}
                    order by customer
                    """);
                string later = "DELETE FROM logs";
                Run(later);
                Query = "INSERT INTO logs VALUES (34)";

                // lang=sql
                string around = $"SELECT {("select 86")} FROM purchases";
                string plain = "select 99";
                string joined = /* lang=sql */ "select 91" + " from logs";
                // lang=unknown
                string unknown = "select 92";

                bool year = Regex.IsMatch("2026", @"^\d{2,4}");
                string word = /* lang=regex */ @"\w+";
                // lang=json
                string body = """{ "id": 57, "open": true }""";
                string broken = Regex.Replace("x", "(unclosed", "");

                string stamp = System.DateTime.Now.ToString("yyyy'T'HH:mm");
                // lang=datetime
                string day = "dddd";
                string hole = $"{System.DateTime.Now:fff}";
                string apart = System.DateTime.Now.ToString("ss" + "zz");
            }
        }
        """";

    private const string Settings = """
        {
          // Warning and up, unless a category says otherwise.
          "Logging": {
            "LogLevel": {
              "Default": "Warning"
            }
          },
          /* The hosts it answers on. */
          "AllowedHosts": "*",
          "Retries": 3,
          "UseCache": true
        }

        """;

    private const string Workflow = """
        # Builds and tests every push.
        name: CI
        on:
          push:
            branches: [ main ]
        jobs:
          build:
            runs-on: ubuntu-latest
            steps:
              - uses: actions/setup-dotnet@v4
                with:
                  dotnet-version: '10.0.x'
              - name: Test
                run: dotnet test -c Release
                timeout-minutes: 30

        """;

    private const string Readme = """
        # Shapes

        A library of **shapes** and their *areas*.

        ## Getting started

        Build it with `dotnet build`, from the [.NET SDK](https://dot.net/download).

        ```bash
        dotnet test --filter "Category!=Slow"
        ```

        > Areas are in square units.

        """;

    private const string Script = """
        #!/bin/sh
        # Packs every project.
        set -eu
        output="artifacts/packages"
        for project in src/*/*.csproj; do
            if [ -f "$project" ]; then
                dotnet pack "$project" -o "$output"
            fi
        done

        """;

    /// <summary>Each kind of file is coloured as its language in the theme's colours: a project file, settings, a
    /// workflow, a readme and a script, a Markdown file's blocks as their own files, GDScript, a scene and a shader,
    /// each kind in its own colour dark and light and a repository's code colour scheme on the theme's ground, two JSON
    /// documents sharing a tokenizer keeping their own states, and a comment written in each language's own
    /// way.</summary>
    [AvaloniaFact]
    public void Each_kind_of_file_is_coloured_as_its_language_in_the_themes_colours()
    {
        Flow.StepApart<FileColoursTests>("a project file settings a workflow a readme and a script each show their tokens in Riders colours", t => t.A_project_file_settings_a_workflow_a_readme_and_a_script_each_show_their_tokens_in_Riders_colours());
        Flow.StepApart<FileColoursTests>("a Markdown file's JSONC and tsx blocks and raw html and a Razor file's script are coloured as their own files are", t => t.A_markdown_files_jsonc_and_tsx_blocks_and_raw_html_and_a_razor_files_script_are_coloured_as_their_own_files_are());
        Flow.StepApart<FileColoursTests>("a GDScript file a scene and a shader show their tokens as their kinds", t => t.A_GDScript_file_a_scene_and_a_shader_show_their_tokens_as_their_kinds());
        Flow.StepApart<FileColoursTests>("a Protocol Buffers schema shows its keywords strings comments types and numbers as their kinds", t => t.A_protocol_buffers_schema_shows_its_keywords_strings_comments_types_and_numbers_as_their_kinds());
        Flow.StepApart<FileColoursTests>("a GraphQL schema and operation show their tokens as their kinds and GraphQL Config's files and an HTTP request's GraphQL body are coloured as their languages", t => t.A_graphql_schema_and_operation_show_their_tokens_as_their_kinds_and_graphql_configs_files_and_an_http_requests_graphql_body_are_coloured_as_their_languages());
        Flow.StepApart<FileColoursTests>("a Mermaid diagram in a standalone file and a Markdown fenced block shows its keywords arrows labels comments and directives as their kinds", t => t.A_mermaid_diagram_in_a_standalone_file_and_a_markdown_fenced_block_shows_its_keywords_arrows_labels_comments_and_directives_as_their_kinds());
        Flow.StepApart<FileColoursTests>("a C# string marked as another language takes its files' colours and one unmarked or joined stays a string", t => t.A_csharp_string_marked_as_another_language_takes_its_files_colours_and_one_unmarked_or_joined_stays_a_string());
        Flow.StepApart<FileColoursTests>("each kind is drawn in its own colour in the dark theme and the light", t => t.Each_kind_is_drawn_in_its_own_colour_in_the_dark_theme_and_the_light());
        Flow.StepApart<FileColoursTests>("a code colour scheme from the repository draws the code in its colours on the theme's ground under either theme", t => t.A_code_colour_scheme_from_the_repository_draws_the_code_in_its_colours_on_the_themes_ground_under_either_theme());
        Flow.StepApart<FileColoursTests>("two JSON documents keep independent states when their tokenizer is shared", t => t.Two_JSON_documents_keep_independent_states_when_their_tokenizer_is_shared());
        Flow.StepApart<FileColoursTests>("comment with line comment writes each languages own comment and block comment wraps XML in its own", t => t.Comment_with_line_comment_writes_each_languages_own_comment_and_block_comment_wraps_XML_in_its_own());
    }

    /// <summary>Colours follow what is typed and never hold the window: typing after an XML comment and a Markdown
    /// fence keeps colours right, a line the grammar runs out of time on or too long to colour leaves the lines after
    /// it as they read and is read once a pass, and a tag at the caret lights its pair, reading only the tags near
    /// it.</summary>
    [AvaloniaFact]
    public void Colours_follow_typing_and_a_line_too_long_or_slow_to_colour_never_holds_the_window()
    {
        Flow.StepApart<FileColoursTests>("typing keeps colours right after an XML comment and a Markdown code fence open and close", t => t.Typing_keeps_colours_right_after_an_XML_comment_and_a_Markdown_code_fence_open_and_close());
        Flow.StepApart<FileColoursTests>("a Unity asset's quote left open colours the same drawn whole line by line or after typing and never past its property", t => t.A_unity_assets_quote_left_open_colours_the_same_drawn_whole_line_by_line_or_after_typing_and_never_past_its_property());
        Flow.StepApart<FileColoursTests>("a comment line the grammar runs out of time on leaves the next line's keyword a keyword", t => t.A_comment_line_the_grammar_runs_out_of_time_on_leaves_the_next_lines_keyword_a_keyword());
        Flow.StepApart<FileColoursTests>("a line too long to colour that opens a comment leaves the next line in the comment", t => t.A_line_too_long_to_colour_that_opens_a_comment_leaves_the_next_line_in_the_comment());
        Flow.StepApart<FileColoursTests>("a line too long to colour is read once a pass and not for a key that leaves its state as it was", t => t.A_line_too_long_to_colour_is_read_once_a_pass_and_not_for_a_key_that_leaves_its_state_as_it_was());
        Flow.StepApart<FileColoursTests>("a tag name at the caret lights up with its pairs and brackets pair only outside strings", t => t.A_tag_name_at_the_caret_lights_up_with_its_pairs_and_brackets_pair_only_outside_strings());
        Flow.StepApart<FileColoursTests>("moving the caret onto a tags name reads only the tags near it and Matching Brace goes as far as its pair", t => t.Moving_the_caret_onto_a_tags_name_reads_only_the_tags_near_it_and_Matching_Brace_goes_as_far_as_its_pair());
    }

    private void A_project_file_settings_a_workflow_a_readme_and_a_script_each_show_their_tokens_in_Riders_colours()
    {
        MainWindow window = Window();
        CodeEditor editor = Open(window, "Shapes.csproj", Project);
        Assert.Equal(TokenKind.Tag, KindOf(editor, "<Project"));
        Assert.Equal(TokenKind.AttributeName, KindOf(editor, "Sdk"));
        Assert.Equal(TokenKind.AttributeValue, KindOf(editor, "\"Microsoft.NET.Sdk\""));
        Assert.Equal(TokenKind.Comment, KindOf(editor, "with its analyzers. -->"));
        Assert.Equal(TokenKind.Tag, KindOf(editor, "</OutputType>"));
        Assert.Equal(TokenKind.Text, KindOf(editor, "Exe<"[..3]));
        Assert.Equal(TokenKind.Entity, KindOf(editor, "&amp;"));

        editor = Open(window, "appsettings.json", Settings);
        Assert.Equal(TokenKind.Comment, KindOf(editor, "// Warning and up, unless a category says otherwise."));
        Assert.Equal(TokenKind.Comment, KindOf(editor, "/* The hosts it answers on. */"));
        Assert.Equal(TokenKind.JsonKey, KindOf(editor, "\"Logging\""));
        Assert.Equal(TokenKind.String, KindOf(editor, "\"Warning\""));
        Assert.Equal(TokenKind.Number, KindOf(editor, "3"));
        Assert.Equal(TokenKind.Keyword, KindOf(editor, "true"));

        editor = Open(window, Path.Combine(".github", "workflows", "ci.yml"), Workflow);
        Assert.Equal(TokenKind.Comment, KindOf(editor, "# Builds and tests every push."));
        Assert.Equal(TokenKind.YamlKey, KindOf(editor, "runs-on"));
        // A workflow's first key reads as YAML 1.1's boolean, but it is a key.
        Assert.Equal(TokenKind.YamlKey, KindOf(editor, "on:"[..2]));
        Assert.Equal(TokenKind.Text, KindOf(editor, "ubuntu-latest"));
        Assert.Equal(TokenKind.Text, KindOf(editor, "30"));
        Assert.Equal(TokenKind.String, KindOf(editor, "'10.0.x'"));
        Assert.Equal(TokenKind.Text, KindOf(editor, "dotnet test -c Release"));

        editor = Open(window, "README.md", Readme);
        Assert.Equal(TokenKind.Keyword, KindOf(editor, "##"));
        Assert.Equal(TokenKind.Heading, KindOf(editor, "Getting started"));
        Assert.Equal(TokenKind.Bold, KindOf(editor, "shapes"));
        Assert.Equal(TokenKind.Italic, KindOf(editor, "areas"));
        Assert.Equal(TokenKind.Code, KindOf(editor, "`dotnet build`"));
        Assert.Equal(TokenKind.Link, KindOf(editor, ".NET SDK"));
        Assert.Equal(TokenKind.LinkDestination, KindOf(editor, "https://dot.net/download"));
        Assert.Equal(TokenKind.Quote, KindOf(editor, "Areas are in square units."));
        Assert.Equal(TokenKind.String, KindOf(editor, "\"Category!=Slow\""));

        editor = Open(window, "pack.sh", Script);
        Assert.Equal(TokenKind.Comment, KindOf(editor, "# Packs every project."));
        Assert.Equal(TokenKind.Keyword, KindOf(editor, "for"));
        Assert.Equal(TokenKind.Keyword, KindOf(editor, "then"));
        Assert.Equal(TokenKind.String, KindOf(editor, "\"$project\""));
        Assert.Equal(TokenKind.Text, KindOf(editor, "dotnet pack"));
        window.Close();
    }

    /// <summary>A script whose first line, a comment, the grammar runs out of its time reading, as a grammar reading its
    /// patterns for the first time on a busy machine does: the line keeps its comment's colour, and the next line is read
    /// from where the comment's line began, its keyword a keyword rather than more of the comment. The lines after the
    /// comment are read once first with a line's whole time, so their own patterns are parsed before the millisecond.</summary>
    private void A_comment_line_the_grammar_runs_out_of_time_on_leaves_the_next_lines_keyword_a_keyword()
    {
        string? was = Environment.GetEnvironmentVariable(TextMateHighlighter.LineTimeVariable);
        MainWindow window = Window();
        try
        {
            const string Code = "function greet(name) {\n    return \"Hello, \" + name;\n}\n";
            Assert.Equal(TokenKind.Keyword, KindOf(Open(window, "warm.js", Code), "function"));
            Environment.SetEnvironmentVariable(TextMateHighlighter.LineTimeVariable, "1");
            // JSDoc tags the grammar has no name for keep it searching along the line: tens of milliseconds, however warm.
            string comment = "/** " + string.Concat(Enumerable.Repeat("@a ", 6600)) + "*/";
            CodeEditor editor = Open(window, "site.js", comment + "\n" + Code);
            TextMateHighlighter colours = (TextMateHighlighter)window.EditorArea.Active!.Highlighter!;
            Assert.True(colours.LinesOutOfTime > 0, "The grammar read the long comment within a millisecond, twice, so nothing here ran out of its time");
            Assert.True(KindOf(editor, "function") == TokenKind.Keyword,
                $"The line after a comment the grammar ran out of time on is coloured {KindOf(editor, "function")?.ToString() ?? "in several kinds"}, "
                + $"{Passenger.Core.Plural.Of(colours.LinesOutOfTime, "line")} of the script run out of a millisecond twice: the comment's rule reached past its line, or the line ran out of its own time");
            // Its tags take their own colour wherever the reading reached them, so only the comment's opening is the comment's.
            Assert.Equal(TokenKind.Comment, KindOf(editor, "/**"));
        }
        finally
        {
            Environment.SetEnvironmentVariable(TextMateHighlighter.LineTimeVariable, was);
            window.Close();
        }
    }

    /// <summary>A line too long to colour, a script's holding a long string, that opens a block comment closed on the next
    /// line, read within a long line's time as this machine has it: the next line's text is coloured as the comment it is
    /// in, and the code after the comment as code.</summary>
    private void A_line_too_long_to_colour_that_opens_a_comment_leaves_the_next_line_in_the_comment()
    {
        string? was = Environment.GetEnvironmentVariable(TextMateHighlighter.LineTimeVariable);
        // The line takes 20 to 50 ms of a developer's machine's 100: the run's machine has as many times that as it is slower.
        Environment.SetEnvironmentVariable(TextMateHighlighter.LineTimeVariable,
            ((int)TextMateHighlighter.LineTime.Scaled().TotalMilliseconds).ToString(System.Globalization.CultureInfo.InvariantCulture));
        MainWindow window = Window();
        try
        {
            string longLine = "var text = \"" + new string('a', 30_000) + "\"; /* opens";
            CodeEditor editor = Open(window, "bundle.js", longLine + "\nstill the comment */ function after() {}\n");
            TokenKind? still = KindOf(editor, "still the comment");
            Assert.True(still == TokenKind.Comment,
                $"The line after a {longLine.Length:N0}-character line opening a comment is coloured {still?.ToString() ?? "in several kinds"}: the long line's comment never reached it");
            Assert.Equal(TokenKind.Keyword, KindOf(editor, "function"));
        }
        finally
        {
            Environment.SetEnvironmentVariable(TextMateHighlighter.LineTimeVariable, was);
            window.Close();
        }
    }

    /// <summary>A script's line too long to colour that the grammar runs out of a long line's time on, a line's time cut to
    /// 100 ms: opening the script reads it once, a key typed in it once more, and a key on the line above, which leaves
    /// the state the long line begins in as it was, not at all; the comment it opens at its end, never reached, leaves
    /// the next line code.</summary>
    private void A_line_too_long_to_colour_is_read_once_a_pass_and_not_for_a_key_that_leaves_its_state_as_it_was()
    {
        string? was = Environment.GetEnvironmentVariable(TextMateHighlighter.LineTimeVariable);
        Environment.SetEnvironmentVariable(TextMateHighlighter.LineTimeVariable, "100");
        MainWindow window = Window();
        try
        {
            // About 0.3 s of the grammar's reading however warm, against the 10 ms a long line then has.
            string longLine = string.Concat(Enumerable.Repeat("(a,b)=>", 10_000)) + " /* opens";
            string text = "const before = 1;\n" + longLine + "\nfunction after() {}\n";
            CodeEditor editor = Open(window, "vendor.min.js", text);
            TextMateHighlighter colours = (TextMateHighlighter)window.EditorArea.Active!.Highlighter!;
            Assert.True(colours.LongLines == (1, 1),
                $"Opening a script read its {longLine.Length:N0}-character line {colours.LongLines.Read} times, {colours.LongLines.OutOfTime} of them out of time, where one read within a long line's time takes its state");
            Assert.True(KindOf(editor, "function") == TokenKind.Keyword,
                $"The line after a long line the grammar ran out of time on is coloured {KindOf(editor, "function")?.ToString() ?? "in several kinds"}: the state it was stopped in reached past it");

            editor.Selections = SelectionSet.Single(text.IndexOf("=>", StringComparison.Ordinal));
            editor.Focus();
            window.KeyTextInput("x");
            Ui.Settle();
            Assert.True(colours.LongLines == (2, 2),
                $"A key typed in the long line had it read {colours.LongLines.Read - 1} more times, {colours.LongLines.OutOfTime - 1} of them out of time, where once more takes its new state");

            editor.Selections = SelectionSet.Single(text.IndexOf("before", StringComparison.Ordinal) + 2);
            window.KeyTextInput("x");
            Ui.Settle();
            Assert.True(colours.LongLines.Read == 2,
                $"A key on the line above the long line, its state left as it was, had the long line read {colours.LongLines.Read - 2} more times");
        }
        finally
        {
            Environment.SetEnvironmentVariable(TextMateHighlighter.LineTimeVariable, was);
            window.Close();
        }
    }

    /// <summary>A Markdown file's blocks of JSON with comments and of TSX, and its raw HTML, are coloured as their own files
    /// are: the jsonc block's comment and key, the tsx block's comment and keywords, and the HTML's tag, attribute and value.</summary>
    private void A_markdown_files_jsonc_and_tsx_blocks_and_raw_html_and_a_razor_files_script_are_coloured_as_their_own_files_are()
    {
        MainWindow window = Window();
        try
        {
            CodeEditor editor = Open(window, "EMBEDS.md", "# Embeds\n\n```jsonc\n{\n  // The port.\n  \"port\": 8080\n}\n```\n\n"
                + "```tsx\n// A greeting.\nexport function greeting(): string {\n  return \"Hello\";\n}\n```\n\n<div class=\"note\">\n  Raw <b>HTML</b>\n</div>\n");
            (string Stretch, TokenKind Kind)[] expected = [("// The port.", TokenKind.Comment), ("\"port\"", TokenKind.JsonKey), ("// A greeting.", TokenKind.Comment),
                ("export", TokenKind.Keyword), ("function", TokenKind.Keyword), ("<div", TokenKind.Tag), ("class", TokenKind.AttributeName), ("\"note\"", TokenKind.AttributeValue)];
            string[] wrong = [.. expected.Select(e => (e.Stretch, e.Kind, Found: KindOf(editor, e.Stretch))).Where(e => e.Found != e.Kind)
                .Select(e => $"{e.Stretch} as {e.Found?.ToString() ?? "several kinds"}, not {e.Kind}")];
            Assert.True(wrong.Length == 0, $"Markdown's JSON with comments, TSX and raw HTML are not coloured as in their own files: {string.Join("; ", wrong)}");

            // Razor's grammar, before any language server answers, hands a script's code to JavaScript's, in a code block too.
            CodeEditor razor = Open(window, "Counter.razor", "<h1>Counter</h1>\n\n@if (true)\n{\n    <script>\n        function step() { }\n    </script>\n}\n");
            Assert.True(KindOf(razor, "function") == TokenKind.Keyword,
                $"A Razor file's script in a code block left function as {KindOf(razor, "function")?.ToString() ?? "several kinds"}, not a keyword as in a .js file");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A shared tokenizer's scratch buffers must not become a document's saved state or colours. Leave
    /// a comment open in one file, then edit both files before comparing their colours with fresh passes.</summary>
    private void Two_JSON_documents_keep_independent_states_when_their_tokenizer_is_shared()
    {
        MainWindow first = Window();
        MainWindow second = Window();
        try
        {
            CodeEditor comment = Open(first, "Comment.json", "/* Open comment\n{ \"closed\": false }\n");
            CodeEditor settings = Open(second, "Settings.json", "{ \"ready\": true, \"count\": 1 }\n");
            Assert.Equal(TokenKind.Comment, KindOf(comment, "false"));
            Assert.Equal(TokenKind.JsonKey, KindOf(settings, "\"ready\""));
            Assert.Equal(TokenKind.Keyword, KindOf(settings, "true"));

            comment.Focus();
            comment.Selections = SelectionSet.Single(comment.Document.Snapshot.ToString().IndexOf('{'));
            first.KeyTextInput("*/\n");
            settings.Focus();
            settings.Selections = SelectionSet.Single(settings.Document.Snapshot.ToString().IndexOf('1'));
            second.KeyTextInput("2");
            Ui.Settle();
            Assert.Null(((TextMateHighlighter)comment.Highlighter!).Failure);
            Assert.Null(((TextMateHighlighter)settings.Highlighter!).Failure);
            Assert.Equal(TokenKind.Keyword, KindOf(comment, "false"));
            Assert.Equal(TokenKind.Number, KindOf(settings, "21"));

            string commentText = comment.Document.Snapshot.ToString();
            string settingsText = settings.Document.Snapshot.ToString();
            string commentColours = Colours(comment);
            string settingsColours = Colours(settings);
            Assert.Equal(commentColours, Colours(Open(first, "FreshComment.json", commentText)));
            Assert.Equal(settingsColours, Colours(Open(second, "FreshSettings.json", settingsText)));
        }
        finally
        {
            first.Close();
            second.Close();
        }
    }

    private void Each_kind_is_drawn_in_its_own_colour_in_the_dark_theme_and_the_light()
    {
        MainWindow window = Window();
        (string File, string Text, string Token, TokenKind Kind)[] shown =
        [
            ("Shapes.csproj", Project, "PropertyGroup", TokenKind.Tag),
            ("Shapes.csproj", Project, "Include", TokenKind.AttributeName),
            ("Shapes.csproj", Project, "PreserveNewest</", TokenKind.Text),
            ("appsettings.json", Settings, "\"AllowedHosts\"", TokenKind.JsonKey),
            ("ci.yml", Workflow, "branches", TokenKind.YamlKey),
            ("README.md", Readme, "Getting started", TokenKind.Heading),
            ("README.md", Readme, "`dotnet build`", TokenKind.Code),
        ];
        foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            window.RequestedThemeVariant = theme;
            foreach ((string file, string text, string token, TokenKind kind) in shown)
            {
                CodeEditor editor = Open(window, file, text);
                string named = kind == TokenKind.Text ? TokenKeys.Editor_Text : $"Passenger.Syntax.{kind}";
                Color expected = Token(theme, named);
                Color ink = Ink(window, editor, text.IndexOf(token, StringComparison.Ordinal), token.TrimEnd('<', '/').Length);
                Color plain = Token(theme, TokenKeys.Editor_Text);
                Assert.True(kind == TokenKind.Text || Distance(ink, expected) < Distance(ink, plain),
                    $"In the {theme} theme {token} in {file} is drawn {ink}, nearer the text's {plain} than its {kind}'s {expected}");
                Assert.True(Distance(ink, expected) < 90, $"In the {theme} theme {token} in {file} is drawn {ink}, not its {kind}'s {expected}");
            }
        }
        window.Close();
    }

    /// <summary>Settings' Colour scheme: the themes repository's code colour scheme (Reef) for the code under either theme, at once, the editor keeping the
    /// theme's ground; the theme's own scheme back again.</summary>
    private void A_code_colour_scheme_from_the_repository_draws_the_code_in_its_colours_on_the_themes_ground_under_either_theme()
    {
        MainWindow window = Window();
        try
        {
            CodeEditor editor = Open(window, "Shapes.csproj", Project);
            int tag = Project.IndexOf("PropertyGroup", StringComparison.Ordinal);
            ThemeVariant theme = window.ActualThemeVariant;
            foreach (SourcedTheme? look in (SourcedTheme?[])[null, SourcedTheme.Repository("Harbour")])
            {
                window.ApplySettings(window.Settings with { Look = look, ColourScheme = null });
                Ui.Settle();
                Color own = Token(theme, TokenKeys.Syntax_Tag);
                Color ground = Token(theme, TokenKeys.Editor_Background);
                Assert.True(Distance(Ink(window, editor, tag, "PropertyGroup".Length), own) < 90, $"Under {look?.Name ?? "Passenger"}'s own scheme a tag is not drawn in its {own}");

                window.ApplySettings(window.Settings with { ColourScheme = SourcedTheme.Repository(ThemeSource.FormerScheme) });
                Ui.Settle();
                Color reef = Token(theme, TokenKeys.Syntax_Tag);
                Color ink = Ink(window, editor, tag, "PropertyGroup".Length);
                Assert.True(Distance(ink, reef) < Distance(ink, own) && Distance(ink, reef) < 90,
                    $"Under {look?.Name ?? "Passenger"} with Reef's colours a tag is drawn {ink}, not Reef's {reef} (the theme's own is {own})");
                Assert.True(Token(theme, TokenKeys.Editor_Background) == ground && Ui.Pixel(window, editor.TranslatePoint(new Point(editor.Bounds.Width - 40, editor.Bounds.Height - 20), window)!.Value) == ground,
                    $"Under {look?.Name ?? "Passenger"} with Reef's colours the editor is not on the theme's ground {ground}");
            }
        }
        finally
        {
            // The theme and scheme in force are the process's; the next test starts on Passenger's own.
            window.ApplySettings(new Passenger.App.Settings.AppSettings());
            window.Close();
        }
    }

    /// <summary>A Unity asset whose wrapped quoted value is left open by a key: the next property stays a key, drawn so after
    /// the key as the text drawn whole, a line at a time, or freshly opened has it.</summary>
    private void A_unity_assets_quote_left_open_colours_the_same_drawn_whole_line_by_line_or_after_typing_and_never_past_its_property()
    {
        const string asset = "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!114 &11400000\nMonoBehaviour:\n  m_Name: Notes\n"
            + "  text: 'A long line Unity wraps\n    word: goes on here'\n  next: 1\n  enabled: true\n";
        MainWindow window = Window();
        CodeEditor editor = Open(window, "Notes.asset", asset);
        editor.Focus();
        editor.Selections = SelectionSet.Single(asset.IndexOf("here'", StringComparison.Ordinal) + "here'".Length);
        Ui.Press(window, "BACK_SPACE");
        Ui.Settle();
        TextSnapshot text = editor.Document.Snapshot;
        string Said(IEnumerable<SyntaxSpan> spans) => string.Join(", ", spans.Select(s => $"{s.Kind} {text.GetText(s.Start, s.Length)}"));
        string whole = Said(editor.Highlighter!.GetSpans(text, 0, text.Length));
        string lines = Said(Enumerable.Range(0, text.LineCount).SelectMany(l => editor.Highlighter.GetSpans(text, text.GetLine(l).Start, text.GetLine(l).Length)));
        Assert.True(whole == lines, $"The asset's colours drawn a line at a time differ from those drawn whole:\n{lines}\n{whole}");
        Assert.Equal(TokenKind.YamlKey, KindOf(editor, "next"));
        Assert.Equal(TokenKind.String, KindOf(editor, "word: goes"));
        Assert.Equal(TokenKind.Text, KindOf(editor, "true"));
        int next = text.ToString().IndexOf("next", StringComparison.Ordinal);
        Color key = Token(window.ActualThemeVariant, $"Passenger.Syntax.{TokenKind.YamlKey}");
        Assert.True(Distance(Ink(window, editor, next, 4), key) < 90, $"After the quote was left open the next property's key is drawn {Ink(window, editor, next, 4)}, not as a key's {key}");
        Assert.True(whole == Colours(Open(window, "Fresh.asset", text.ToString())), "The asset's colours after the key differ from those of the same text opened afresh");
        window.Close();
    }

    private void Typing_keeps_colours_right_after_an_XML_comment_and_a_Markdown_code_fence_open_and_close()
    {
        MainWindow window = Window();
        CodeEditor editor = Open(window, "Shapes.csproj", Project);
        editor.Focus();

        int name = Project.IndexOf("OutputType", StringComparison.Ordinal) + "Output".Length;
        editor.Selections = SelectionSet.Single(name);
        window.KeyTextInput("X");
        Assert.Equal(TokenKind.Tag, KindOf(editor, "OutputXType", settle: false));
        Ui.Settle();
        Assert.Equal(TokenKind.Tag, KindOf(editor, "<OutputXType>"));

        int group = editor.Document.Snapshot.ToString().IndexOf("  <PropertyGroup>", StringComparison.Ordinal);
        editor.Selections = SelectionSet.Single(group);
        window.KeyTextInput("<!--");
        Ui.Settle();
        Assert.Equal(TokenKind.Comment, KindOf(editor, "<None Update"));
        Assert.Equal(TokenKind.Comment, KindOf(editor, "</Project>"));
        int end = editor.Document.Snapshot.ToString().IndexOf("</PropertyGroup>", StringComparison.Ordinal) + "</PropertyGroup>".Length;
        editor.Selections = SelectionSet.Single(end);
        window.KeyTextInput("-->");
        Ui.Settle();
        Assert.Equal(TokenKind.Comment, KindOf(editor, "<Description>"));
        Assert.Equal(TokenKind.Tag, KindOf(editor, "<None Update="[..5]));
        Assert.Equal(TokenKind.AttributeValue, KindOf(editor, "\"Serilog\""));
        Assert.Equal(TokenKind.Tag, KindOf(editor, "</Project>"));
        Assert.Equal(Colours(editor), Colours(Open(window, "Fresh.csproj", editor.Document.Snapshot.ToString())));

        editor = Open(window, "README.md", Readme);
        editor.Focus();
        int heading = Readme.IndexOf("## Getting started", StringComparison.Ordinal);
        editor.Selections = SelectionSet.Single(heading);
        window.KeyTextInput("```");
        Ui.Press(window, "ENTER");
        Ui.Settle();
        Assert.Equal(TokenKind.Code, KindOf(editor, "## Getting started"));
        Assert.Equal(TokenKind.Code, KindOf(editor, "`dotnet build`"));
        int afterHeading = editor.Document.Snapshot.ToString().IndexOf("## Getting started", StringComparison.Ordinal) + "## Getting started".Length;
        editor.Selections = SelectionSet.Single(afterHeading);
        Ui.Press(window, "ENTER");
        window.KeyTextInput("```");
        Ui.Settle();
        Assert.Equal(TokenKind.Code, KindOf(editor, "## Getting started"));
        Assert.Equal(TokenKind.Link, KindOf(editor, ".NET SDK"));
        Assert.Equal(TokenKind.Quote, KindOf(editor, "Areas are in square units."));
        Assert.Equal(Colours(editor), Colours(Open(window, "Fresh.md", editor.Document.Snapshot.ToString())));
        window.Close();
    }

    /// <summary>Godot's files in their kinds' colours: a GDScript file's keywords, function, class, string, number and
    /// comment, a scene's sections, strings and paths, and a shader's comment and number; a script names itself GDScript, indents
    /// with a tab where its lines say nothing, and comments a line with '#'.</summary>
    private void A_csharp_string_marked_as_another_language_takes_its_files_colours_and_one_unmarked_or_joined_stays_a_string()
    {
        File.WriteAllText(Path.Combine(folder, "Queries.csproj"),
            """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup></Project>""");
        MainWindow window = Window();
        try
        {
            CodeEditor file = Open(window, "Query.sql", "SELECT customer FROM users WHERE id = 71");
            TokenKind? keyword = KindOf(file, "SELECT");
            TokenKind? identifier = KindOf(file, "customer");
            Assert.Equal(TokenKind.Keyword, keyword);

            window.OpenFolder(folder);
            CodeEditor editor = Open(window, "Queries.cs", EmbeddedCode);
            Ui.WaitFor(() => KindOf(editor, "SELECT", settle: false) == keyword,
                () => $"the named SQL argument's keyword to be coloured ({window.CSharpService?.State})", TimeSpan.FromMinutes(2));

            foreach (string word in new[] { "select", "FROM", @"s\u0065lect", "UPDATE", "TRUNCATE", "order by", "DELETE", "INSERT INTO" })
            {
                Assert.True(KindOf(editor, word) == keyword, $"'{word}' should use the SQL keyword colour.");
            }
            foreach (string word in new[] { "customer", "purchases" })
            {
                Assert.True(KindOf(editor, word) == identifier, $"'{word}' should use the SQL identifier colour.");
            }
            Assert.Equal(TokenKind.Number, KindOf(editor, "71"));
            Assert.Equal(TokenKind.Tag, KindOf(editor, "root"));
            Assert.Equal(TokenKind.Keyword, KindOf(editor, "^"));
            Assert.Equal(TokenKind.Constant, KindOf(editor, @"\d"));
            Assert.Equal(TokenKind.Operator, KindOf(editor, "{2,4}"));
            Assert.Equal(TokenKind.Constant, KindOf(editor, @"\w"));
            Assert.Equal(TokenKind.JsonKey, KindOf(editor, "\"id\""));
            Assert.Equal(TokenKind.Number, KindOf(editor, "57"));
            Assert.Equal(TokenKind.Keyword, KindOf(editor, "true"));
            Assert.Equal(TokenKind.StringEscape, KindOf(editor, "yyyy"));
            Assert.Equal(TokenKind.String, KindOf(editor, "'T'"));
            Assert.Equal(TokenKind.StringEscape, KindOf(editor, "dddd"));
            Assert.Equal(TokenKind.StringEscape, KindOf(editor, "fff"));
            Assert.Equal(TokenKind.String, KindOf(editor, "\"ss\""));
            int unclosed = EmbeddedCode.IndexOf("(unclosed", StringComparison.Ordinal);
            Ui.WaitFor(() => editor.Markers.Any(m => m.Kind == MarkerKind.Warning && m.Range.Start <= unclosed + 9 && m.Range.End >= unclosed),
                () => $"the regex that doesn't parse marked as a warning, where the marks are [{string.Join("; ", editor.Markers.Select(m => $"{m.Kind} {m.Range.Start}: {m.Message}"))}]");
            Assert.Equal(TokenKind.Comment, KindOf(editor, "SQL comment"));
            foreach (string text in new[] { "select 86", "select 99", "select 91", "select 92" })
            {
                Assert.True(KindOf(editor, text) == TokenKind.String, $"'{text}' should keep the C# string colour.");
            }

            int at = EmbeddedCode.IndexOf("language=SQL", StringComparison.Ordinal) + "language=".Length;
            editor.Selections = SelectionSet.Single(new Selection(at, at + 3));
            editor.Focus();
            window.KeyTextInput("text");
            Ui.WaitFor(() => KindOf(editor, "UPDATE", settle: false) == TokenKind.String,
                "removing the SQL marker to restore the string's C# colour");
        }
        finally
        {
            window.Close();
        }
    }

    private void A_protocol_buffers_schema_shows_its_keywords_strings_comments_types_and_numbers_as_their_kinds()
    {
        MainWindow window = Window();
        CodeEditor editor = Open(window, "request.proto", """
            syntax = "proto3";
            package example.v1;
            import "types.proto";

            // A request uses a type declared in another file.
            message Request {
              Shared value = 13;
            }
            """);
        Assert.Same(Passenger.Languages.Language.Protobuf, window.EditorArea.Active!.Language);
        Assert.Equal(TokenKind.Keyword, KindOf(editor, "message"));
        Assert.Equal(TokenKind.String, KindOf(editor, "\"types.proto\""));
        Assert.Equal(TokenKind.Comment, KindOf(editor, "// A request"));
        Assert.Equal(TokenKind.Class, KindOf(editor, "Shared"));
        Assert.Equal(TokenKind.Number, KindOf(editor, "13"));
        window.Close();
    }

    private void A_graphql_schema_and_operation_show_their_tokens_as_their_kinds_and_graphql_configs_files_and_an_http_requests_graphql_body_are_coloured_as_their_languages()
    {
        MainWindow window = Window();
        const string Schema = """"
            # The shop's schema.
            """A person who orders."""
            type User implements Node @key(fields: "id") {
              id: ID!
              role: Role
              orders(first: Int = 10): [Order!]!
            }

            enum Role { ADMIN CUSTOMER }

            query GetUser($id: ID!, $withOrders: Boolean = false) {
              user(id: $id) {
                name
                picture: avatarUrl(size: 64)
                ...OrderFields @include(if: $withOrders)
              }
            }

            fragment OrderFields on User {
              orders(filter: { status: SHIPPED }) { total }
            }

            """";
        CodeEditor editor = Open(window, "shop.graphql", Schema);
        editor.Focus();
        Assert.Same(Passenger.Languages.Language.GraphQL, window.EditorArea.Active!.Language);
        Assert.Equal("GraphQL", window.LanguageShown);
        Assert.Equal(TokenKind.Comment, KindOf(editor, "# The shop's schema."));
        Assert.Equal(TokenKind.Comment, KindOf(editor, "\"\"\"A person who orders.\"\"\""));
        Assert.Equal(TokenKind.Keyword, KindOf(editor, "type"));
        Assert.Equal(TokenKind.Keyword, KindOf(editor, "implements"));
        Assert.Equal(TokenKind.Class, KindOf(editor, "User"));
        Assert.Equal(TokenKind.Class, KindOf(editor, "Node"));
        Assert.Equal(TokenKind.Method, KindOf(editor, "@key"));
        Assert.Equal(TokenKind.String, KindOf(editor, "\"id\""));
        Assert.Equal(TokenKind.Field, KindOf(editor, "role"));
        Assert.Equal(TokenKind.Class, KindOf(editor, "ID"));
        Assert.Equal(TokenKind.Parameter, KindOf(editor, "first"));
        Assert.Equal(TokenKind.Number, KindOf(editor, "10"));
        Assert.Equal(TokenKind.Keyword, KindOf(editor, "enum"));
        Assert.Equal(TokenKind.EnumMember, KindOf(editor, "ADMIN"));
        Assert.Equal(TokenKind.Keyword, KindOf(editor, "query"));
        Assert.Equal(TokenKind.Method, KindOf(editor, "GetUser"));
        Assert.Equal(TokenKind.Parameter, KindOf(editor, "$withOrders"));
        Assert.Equal(TokenKind.Class, KindOf(editor, "Boolean"));
        Assert.Equal(TokenKind.Keyword, KindOf(editor, "false"));
        Assert.Equal(TokenKind.Field, KindOf(editor, "name"));
        Assert.Equal(TokenKind.Field, KindOf(editor, "picture"));
        Assert.Equal(TokenKind.Field, KindOf(editor, "avatarUrl"));
        Assert.Equal(TokenKind.Method, KindOf(editor, "OrderFields"));
        Assert.Equal(TokenKind.Method, KindOf(editor, "@include"));
        Assert.Equal(TokenKind.Keyword, KindOf(editor, "fragment"));
        Assert.Equal(TokenKind.Field, KindOf(editor, "status"));
        Assert.Equal(TokenKind.EnumMember, KindOf(editor, "SHIPPED"));
        Assert.Equal(TokenKind.Field, KindOf(editor, "total"));
        editor.Selections = SelectionSet.Single(Schema.IndexOf("  role", StringComparison.Ordinal));
        Ui.Run(window, EditorActions.ToggleLineComment);
        Assert.Contains("\n  # role: Role\n", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);

        editor = Open(window, "orders.gql", "mutation Ship { ship(id: 7) { id } }\n");
        Assert.Same(Passenger.Languages.Language.GraphQL, window.EditorArea.Active!.Language);
        Assert.Equal(TokenKind.Keyword, KindOf(editor, "mutation"));
        Assert.Equal(TokenKind.Method, KindOf(editor, "Ship"));

        // GraphQL Config's .graphqlrc is read as YAML; its other names are already their extensions' languages.
        editor = Open(window, ".graphqlrc", "schema: shop.graphql\ndocuments: 'src/**/*.graphql'\n");
        Assert.Same(Passenger.Languages.Language.Yaml, window.EditorArea.Active!.Language);
        Assert.Equal(TokenKind.YamlKey, KindOf(editor, "schema"));
        editor = Open(window, "graphql.config.json", "{ \"schema\": \"shop.graphql\" }\n");
        Assert.Equal(TokenKind.JsonKey, KindOf(editor, "\"schema\""));

        editor = Open(window, "shop.http", "POST https://shop.example/graphql\nContent-Type: application/json\nX-REQUEST-TYPE: GraphQL\n\n"
            + "query Products {\n  products(first: 5) { name }\n}\n");
        Assert.Equal(TokenKind.Keyword, KindOf(editor, "query"));
        Assert.Equal(TokenKind.Field, KindOf(editor, "products"));
        Assert.Equal(TokenKind.Parameter, KindOf(editor, "first"));
        window.Close();
    }

    private void A_mermaid_diagram_in_a_standalone_file_and_a_markdown_fenced_block_shows_its_keywords_arrows_labels_comments_and_directives_as_their_kinds()
    {
        MainWindow window = Window();
        try
        {
            void Expect(CodeEditor editor, params (string Token, TokenKind Kind)[] expected)
            {
                Assert.Null(((TextMateHighlighter)editor.Highlighter!).Failure);
                foreach ((string token, TokenKind kind) in expected)
                {
                    Assert.Equal(kind, KindOf(editor, token));
                }
            }

            const string Flowchart = """
                %%{init: {'theme': 'dark'}}%%
                %% Flow overview.
                flowchart LR
                  %% Request path.
                  subgraph API [API Layer]
                    A["Start"] -->|ok| B(Done)
                  end

                """;
            CodeEditor editor = Open(window, "flow.mmd", Flowchart);
            editor.Focus();
            Assert.Same(Passenger.Languages.Language.Mermaid, window.EditorArea.Active!.Language);
            Assert.Equal("Mermaid", window.LanguageShown);
            Expect(editor, ("%%{", TokenKind.Preprocessor), ("init", TokenKind.Keyword), ("'dark'", TokenKind.String),
                ("%% Flow overview.", TokenKind.Comment), ("flowchart", TokenKind.Keyword), ("LR", TokenKind.Method),
                ("%% Request path.", TokenKind.Comment), ("subgraph", TokenKind.Keyword), ("\"Start\"", TokenKind.String),
                ("-->|", TokenKind.Keyword), ("ok", TokenKind.String), ("end", TokenKind.Keyword));
            editor.Selections = SelectionSet.Single(Flowchart.IndexOf("  subgraph", StringComparison.Ordinal));
            Ui.Run(window, EditorActions.ToggleLineComment);
            Assert.Contains("\n  %% subgraph API [API Layer]\n", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);

            editor = Open(window, "sequence.mermaid", "sequenceDiagram\n  participant Alice as A\n  Alice->>Bob: Hello\n  Bob-->>Alice: Hi\n");
            Assert.Same(Passenger.Languages.Language.Mermaid, window.EditorArea.Active!.Language);
            Expect(editor, ("sequenceDiagram", TokenKind.Keyword), ("participant", TokenKind.Keyword),
                ("->>", TokenKind.Keyword), ("-->>", TokenKind.Keyword), ("Hello", TokenKind.String));

            editor = Open(window, "classes.mermaid", "classDiagram\n  class Animal {\n    +int age\n    +eat() void\n  }\n  Animal <|-- Duck\n");
            Assert.Same(Passenger.Languages.Language.Mermaid, window.EditorArea.Active!.Language);
            Expect(editor, ("classDiagram", TokenKind.Keyword), ("Animal", TokenKind.Class), ("int", TokenKind.Keyword),
                ("age", TokenKind.Field), ("eat", TokenKind.Method), ("void", TokenKind.Keyword), ("<|--", TokenKind.Keyword),
                ("Duck", TokenKind.Class));

            // Kinds the carried grammar has no rules of its own for, one after front matter.
            editor = Open(window, "context.mmd", "---\ntitle: The shop\n---\nC4Context\n  Person(buyer, \"Buyer\")\n");
            Expect(editor, ("title", TokenKind.YamlKey), ("C4Context", TokenKind.Keyword), ("Person", TokenKind.Keyword), ("\"Buyer\"", TokenKind.String));
            editor = Open(window, "history.mmd", "timeline\n  title Releases\n  %% The first.\n  2025 : Preview\n");
            Expect(editor, ("timeline", TokenKind.Keyword), ("title", TokenKind.Keyword), ("Releases", TokenKind.String),
                ("%% The first.", TokenKind.Comment), ("2025", TokenKind.Number));
            editor = Open(window, "blocks.mmd", "block-beta\n  columns 2\n  a[\"Front\"] --> b\n");
            Expect(editor, ("block-beta", TokenKind.Keyword), ("columns", TokenKind.Keyword), ("\"Front\"", TokenKind.String), ("-->", TokenKind.Keyword));

            const string MarkdownDoc = """
                # Architecture

                ```mermaid
                %%{init: {'theme': 'dark'}}%%
                %% Diagram comment.
                flowchart LR
                  A["Start"] -->|ok| B(Done)
                ```

                ```mmd
                sequenceDiagram
                  participant Alice as A
                  Alice->>Bob: Hello
                ```

                # After

                """;
            editor = Open(window, "ARCHITECTURE.md", MarkdownDoc);
            Expect(editor, ("%%{", TokenKind.Preprocessor), ("%% Diagram comment.", TokenKind.Comment),
                ("flowchart", TokenKind.Keyword), ("LR", TokenKind.Method), ("\"Start\"", TokenKind.String),
                ("sequenceDiagram", TokenKind.Keyword), ("participant", TokenKind.Keyword),
                ("->>", TokenKind.Keyword), ("Hello", TokenKind.String), ("After", TokenKind.Heading));

            Assert.Same(Passenger.Languages.Language.Mermaid, ColouredCode.LanguageOf("mermaid"));
            Assert.Same(Passenger.Languages.Language.Mermaid, ColouredCode.LanguageOf("mmd"));
            Assert.Same(Passenger.Languages.Language.Mermaid, ColouredCode.LanguageOf("MERMAID"));
        }
        finally
        {
            window.Close();
        }
    }

    private void A_GDScript_file_a_scene_and_a_shader_show_their_tokens_as_their_kinds()
    {
        MainWindow window = Window();
        const string Script = "extends Node2D\n\n## How fast it spins.\n@export var speed: float = 2.5\n\nfunc _process(delta: float) -> void:\n"
            + "\tvar label := \"turns\"\n\tif speed > 1:\n\t\tprint(label, 42)\n";
        CodeEditor editor = Open(window, "main.gd", Script);
        editor.Focus();
        Assert.Equal("GDScript", window.LanguageShown);
        Assert.Equal(TokenKind.Keyword, KindOf(editor, "extends"));
        Assert.Equal(TokenKind.Class, KindOf(editor, "Node2D"));
        Assert.Equal(TokenKind.Comment, KindOf(editor, "## How fast it spins."));
        Assert.Equal(TokenKind.Keyword, KindOf(editor, "func"));
        Assert.Equal(TokenKind.Method, KindOf(editor, "_process"));
        Assert.Equal(TokenKind.String, KindOf(editor, "\"turns\""));
        Assert.Equal(TokenKind.Keyword, KindOf(editor, "if"));
        Assert.Equal(TokenKind.Number, KindOf(editor, "42"));
        Assert.True(window.EditorArea.Active!.Indentation.Options.UseTabs, "A GDScript file indents with spaces where Godot's editor writes tabs");
        editor.Selections = SelectionSet.Single(Script.IndexOf("@export", StringComparison.Ordinal));
        Ui.Run(window, EditorActions.ToggleLineComment);
        Assert.Contains("\n# @export var speed", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);

        editor = Open(window, "main.tscn", "[gd_scene load_steps=2 format=3]\n\n[ext_resource type=\"Script\" path=\"res://main.gd\" id=\"1\"]\n\n"
            + "[node name=\"Main\" type=\"Node2D\"]\nscript = ExtResource(\"1\")\n");
        Assert.Equal(TokenKind.Keyword, KindOf(editor, "gd_scene"));
        Assert.Equal(TokenKind.String, KindOf(editor, "\"1\""));
        Assert.Equal(TokenKind.Class, KindOf(editor, "\"Node2D\""));
        // A resource's path is set apart from the strings around it, as a call is.
        Assert.Equal(TokenKind.Method, KindOf(editor, "\"res://main.gd\""));
        Assert.Equal(TokenKind.Keyword, KindOf(editor, "ExtResource"));

        editor = Open(window, "glow.gdshader", "shader_type canvas_item;\n// The glow.\nuniform float strength = 0.5;\n");
        Assert.Equal(TokenKind.Comment, KindOf(editor, "// The glow."));
        Assert.Equal(TokenKind.Number, KindOf(editor, "0.5"));
        window.Close();
    }

    private void Comment_with_line_comment_writes_each_languages_own_comment_and_block_comment_wraps_XML_in_its_own()
    {
        MainWindow window = Window();
        CodeEditor editor = Open(window, "ci.yml", Workflow);
        editor.Focus();
        int build = Workflow.IndexOf("  build:", StringComparison.Ordinal);
        editor.Selections = SelectionSet.Single(new Selection(build, Workflow.IndexOf("runs-on: ubuntu-latest", StringComparison.Ordinal) + 3));
        Ui.Run(window, EditorActions.ToggleLineComment);
        Assert.Contains("  # build:\n  #   runs-on: ubuntu-latest\n", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Equal(TokenKind.Comment, KindOf(editor, "#   runs-on: ubuntu-latest"));
        Ui.Run(window, EditorActions.ToggleLineComment);
        Assert.Equal(Workflow, editor.Document.Snapshot.ToString());

        editor = Open(window, "appsettings.json", Settings);
        editor.Focus();
        editor.Selections = SelectionSet.Single(Settings.IndexOf("\"Retries\"", StringComparison.Ordinal));
        Ui.Run(window, EditorActions.ToggleLineComment);
        Assert.Contains("  // \"Retries\": 3,\n", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);

        // XML has no line comment: each line is wrapped in its block comment, and the toggle takes it off again.
        editor = Open(window, "Shapes.csproj", Project);
        editor.Focus();
        int reference = Project.IndexOf("<PackageReference", StringComparison.Ordinal);
        editor.Selections = SelectionSet.Single(reference + 3);
        Ui.Run(window, EditorActions.ToggleLineComment);
        Assert.Contains("    <!--<PackageReference Include=\"Serilog\" Version=\"4.0.0\" />-->\n", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Equal(TokenKind.Comment, KindOf(editor, "<!--<PackageReference Include=\"Serilog\" Version=\"4.0.0\" />-->"));
        Ui.Run(window, EditorActions.ToggleLineComment);
        Assert.Equal(Project, editor.Document.Snapshot.ToString());

        int output = Project.IndexOf("<OutputType>Exe</OutputType>", StringComparison.Ordinal);
        editor.Selections = SelectionSet.Single(new Selection(output, output + "<OutputType>Exe</OutputType>".Length));
        Ui.Run(window, EditorActions.ToggleBlockComment);
        Assert.Contains("    <!--<OutputType>Exe</OutputType>-->\n", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Equal("<!--<OutputType>Exe</OutputType>-->", editor.Document.Snapshot.GetText(editor.Selections.Primary.Range));
        Ui.Settle();
        Assert.Equal(TokenKind.Comment, KindOf(editor, "<!--<OutputType>Exe</OutputType>-->"));
        Ui.Run(window, EditorActions.ToggleBlockComment);
        Assert.Equal(Project, editor.Document.Snapshot.ToString());

        int text = Project.IndexOf("Shapes &amp;", StringComparison.Ordinal);
        editor.Selections = SelectionSet.Single(text);
        Ui.Run(window, EditorActions.ToggleBlockComment);
        Assert.Contains("<Description><!---->Shapes", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Equal(text + "<!--".Length, editor.Selections.Primary.Caret);
        window.KeyTextInput("note");
        Ui.Run(window, EditorActions.ToggleBlockComment);
        Assert.Contains("<Description>noteShapes", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);
        window.Close();
    }

    private void A_tag_name_at_the_caret_lights_up_with_its_pairs_and_brackets_pair_only_outside_strings()
    {
        MainWindow window = Window();
        CodeEditor editor = Open(window, "Shapes.csproj", Project);
        editor.Focus();
        int start = Project.IndexOf("<ItemGroup>", StringComparison.Ordinal) + 1;
        int end = Project.IndexOf("</ItemGroup>", StringComparison.Ordinal) + 2;

        Assert.Equal((start, end), PairAt(editor, start + 4));
        Assert.Equal((start, end), PairAt(editor, start));
        Assert.Equal((end, start), PairAt(editor, end + "ItemGroup".Length));
        Assert.Equal("ItemGroup", editor.Document.Snapshot.GetText(editor.MatchedBraces!.Value.Matching));
        Color lit = Token(window.ActualThemeVariant, TokenKeys.Editor_MatchedBrace);
        Assert.Equal(lit, Ui.Pixel(window, InBox(window, editor, start + 1)));
        Assert.Equal(lit, Ui.Pixel(window, InBox(window, editor, end + 1)));

        int none = Project.IndexOf("<None", StringComparison.Ordinal) + 1;
        Assert.Equal((none, Project.IndexOf("</None>", StringComparison.Ordinal) + 2), PairAt(editor, none + 2));
        Assert.Null(PairAt(editor, Project.IndexOf("PackageReference", StringComparison.Ordinal) + 3));
        Assert.Null(PairAt(editor, Project.IndexOf("build:", StringComparison.Ordinal) + 2));
        Assert.Null(PairAt(editor, Project.IndexOf("Serilog", StringComparison.Ordinal) + 2));

        editor.Selections = SelectionSet.Single(start + 4);
        Ui.Run(window, EditorActions.MatchBrace);
        Assert.Equal(end, editor.Selections.Primary.Caret);
        Ui.Run(window, EditorActions.MatchBrace);
        Assert.Equal(start, editor.Selections.Primary.Caret);

        // JSON's brackets pair across lines; one inside a string pairs with nothing.
        const string json = "{\n  \"a\": [1, 2],\n  \"b\": \"{ [ not code\",\n  \"c\": { \"d\": null }\n}\n";
        editor = Open(window, "data.json", json);
        Assert.Equal((0, json.LastIndexOf('}')), PairAt(editor, 0));
        Assert.Equal((json.IndexOf('['), json.IndexOf(']')), PairAt(editor, json.IndexOf('[')));
        Assert.Null(PairAt(editor, json.IndexOf("{ [", StringComparison.Ordinal) + 1));
        Assert.Null(PairAt(editor, json.IndexOf("{ [", StringComparison.Ordinal) + 3));
        window.Close();
    }

    /// <summary>The caret moved onto a tag's name finds its pair by reading the tags between them where they stand,
    /// near the caret only: onto the root element's start tag or its end tag in 1,900 lines of XML, a move and the pair
    /// it lights up allocate on the UI thread what they do in a hundred lines. In 20,000 lines the root's pair is too
    /// far to light up; Move Caret to Matching Brace, asked once, still goes there and back.</summary>
    private void Moving_the_caret_onto_a_tags_name_reads_only_the_tags_near_it_and_Matching_Brace_goes_as_far_as_its_pair()
    {
        MainWindow window = Window();
        (long longStart, long longEnd) = TagMoves(window, "Long.xml", Groups(95));
        (long shortStart, long shortEnd) = TagMoves(window, "Short.xml", Groups(5));
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"A move onto the root's start tag and its pair allocated {longStart:N0} bytes in 1,900 lines and {shortStart:N0} in 100; onto its end tag {longEnd:N0} and {shortEnd:N0}.");
        Assert.True(longStart <= shortStart + (16 * 1024),
            $"A move onto the root element's start tag in 1,900 lines allocated {longStart / 1024.0:F1} KB on the UI thread, against {shortStart / 1024.0:F1} KB in 100: it allocated for the tags between it and its end tag");
        Assert.True(longEnd <= shortEnd + (16 * 1024),
            $"A move onto the root element's end tag in 1,900 lines allocated {longEnd / 1024.0:F1} KB on the UI thread, against {shortEnd / 1024.0:F1} KB in 100: it allocated for the tags between it and its start tag");

        string longest = Groups(1000);
        CodeEditor editor = Open(window, "Longest.xml", longest);
        int start = longest.IndexOf("<Project", StringComparison.Ordinal) + 1;
        int end = longest.LastIndexOf("</Project>", StringComparison.Ordinal) + 2;
        Assert.Null(PairAt(editor, start + 3));
        int group = longest.IndexOf("<ItemGroup", StringComparison.Ordinal) + 1;
        Assert.Equal((group, longest.IndexOf("</ItemGroup>", StringComparison.Ordinal) + 2), PairAt(editor, group + 3));
        editor.Selections = SelectionSet.Single(start + 3);
        editor.Focus();
        Ui.Run(window, EditorActions.MatchBrace);
        Assert.Equal(end, editor.Selections.Primary.Caret);
        Ui.Run(window, EditorActions.MatchBrace);
        Assert.Equal(start, editor.Selections.Primary.Caret);
        window.Close();
    }
}

/// <summary>A key in a long file of a language TextMate colours costs the UI thread what one in a short file does, counted
/// in the lines the grammar reads and the bytes the UI thread allocates.</summary>
[SameOnEverySystem]
public sealed class FileColoursResponsivenessTests : FileColoursFolder
{
    /// <summary>A key colours only what it changed: in twenty thousand lines of XML or five thousand of Markdown it
    /// reads the line it changed, at the end of twenty thousand line comments it costs what it does in one block
    /// comment, a parse landing after a key hands the screen what its worker read, and a union typed has its name in a
    /// struct's colour where it is declared.</summary>
    [AvaloniaFact]
    public void A_key_colours_only_what_it_changed_however_long_the_file()
    {
        Flow.StepApart<FileColoursResponsivenessTests>("a key in twenty thousand lines of XML or five thousand of Markdown reads the line it changed", t => t.A_key_in_twenty_thousand_lines_of_XML_or_five_thousand_of_Markdown_reads_the_line_it_changed());
        Flow.StepApart<FileColoursResponsivenessTests>("a key at the end of twenty thousand line comments costs what it does in one block comment", t => t.A_key_at_the_end_of_twenty_thousand_line_comments_costs_what_it_does_in_one_block_comment());
        Flow.StepApart<FileColoursResponsivenessTests>("a parse landing after a key hands the screen the colours its worker read", t => t.A_parse_landing_after_a_key_hands_the_screen_the_colours_its_worker_read());
        Flow.StepApart<FileColoursResponsivenessTests>("a union typed has its name in a struct's colour where it is declared", t => t.A_union_typed_has_its_name_in_a_structs_colour_where_it_is_declared());
    }

    /// <summary>A key in a file of 20,000 lines of XML, or 5,000 of Markdown, has the grammar read the line it changed,
    /// off the UI thread, and the UI thread do what a key in a short file of the language costs it; a comment opened at the
    /// top is read to the end of the file and lands whole.</summary>
    private void A_key_in_twenty_thousand_lines_of_XML_or_five_thousand_of_Markdown_reads_the_line_it_changed()
    {
        string large = Groups(1000);
        Assert.True(large.Count(c => c == '\n') > 20_000);
        StringBuilder md = new("# Notes\n\n");
        for (int i = 0; md.ToString().Count(c => c == '\n') < 5000; i++)
        {
            md.Append(System.Globalization.CultureInfo.InvariantCulture, $"## Section {i}\n\nSome **bold** and *italic* text with `code` and a [link](https://example.com/{i}).\n\n");
            md.Append("- one item\n- another item\n\n```json\n{ \"a\": 1 }\n```\n\n> quoted\n\n");
        }
        string notes = md.ToString();
        MainWindow window = Window();

        foreach ((string file, string text, string at, string small, string smallAt) in new[]
        {
            ("Large.props", large, "File500_3.cs", "<Project>\n  <ItemGroup>\n    <Compile Include=\"File0.cs\" />\n  </ItemGroup>\n</Project>\n", "File0.cs"),
            ("Notes.md", notes, "Section 250", "# Notes\n\n## Section 1\n\nSome **bold** text.\n", "Section 1"),
        })
        {
            (long keyLong, double lines, TextMateHighlighter colours) = Keys(window, file, text, at);
            (long keyShort, _, _) = Keys(window, "Small" + Path.GetExtension(file), small, smallAt);
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"{file}: {text.Count(c => c == '\n'):N0} lines; a key allocated {keyLong:N0} bytes on the UI thread ({keyShort:N0} in a short file), "
                + $"the grammar reading {lines:F1} lines off it; opening it read {colours.Worked.Lines:N0} lines");
            Assert.True(lines <= 2, $"A key in {file} had the grammar read {lines:F1} lines");
            Assert.True(keyLong <= keyShort + LongFileSlack,
                $"A key in {file} allocated {keyLong:N0} bytes on the UI thread, against {keyShort:N0} in a short file: what the whole file has was made again");
        }

        CodeEditor editor = window.EditorArea.CodeEditor;
        Open(window, "Large.props", large);
        TextMateHighlighter highlighter = (TextMateHighlighter)window.EditorArea.Active!.Highlighter!;
        editor.Selections = SelectionSet.Single(large.IndexOf('\n') + 1);
        editor.Focus();
        (long before, _, TimeSpan time) = highlighter.Worked;
        window.KeyTextInput("<!--");
        Ui.Settle();
        Assert.Equal(TokenKind.Comment, KindOf(editor, "</Project>"));
        (long after, _, TimeSpan took) = highlighter.Worked;
        TestContext.Current.TestOutputHelper?.WriteLine($"Opening a comment at the top: {after - before:N0} lines read in {(took - time).TotalMilliseconds:F0} ms");
        window.Close();
    }

    /// <summary>A key typed at the end of 20,000 <c>//</c> lines costs the UI thread about what one at the end of as
    /// many lines inside one <c>/* */</c> does, and the comments are still coloured as comments, on screen and far from
    /// it.</summary>
    private void A_key_at_the_end_of_twenty_thousand_line_comments_costs_what_it_does_in_one_block_comment()
    {
        string[] lines = [.. Enumerable.Range(0, 20_000).Select(i => $"The notes, line {i}")];
        string head = "namespace Notes;\n\npublic static class Kept\n{\n    public const int Count = 1;\n}\n\n";
        string slashed = head + string.Concat(lines.Select(l => $"// {l}\n"));
        string blocked = head + $"/*\n{string.Concat(lines.Select(l => $"{l}\n"))}*/\n";
        MainWindow window = Window();
        long block = KeyCost(window, "Block.cs", blocked);
        long slashes = KeyCost(window, "Slashes.cs", slashed);
        TestContext.Current.TestOutputHelper?.WriteLine($"A key at the end of 20,000 // lines allocated {slashes / 1024} KB on the UI thread, inside one /* */ {block / 1024} KB");
        Assert.True(slashes <= block + (256 * 1024),
            $"A key at the end of 20,000 // lines allocated {slashes / 1024} KB on the UI thread, against {block / 1024} KB inside one /* */: every comment of the run was classified");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Assert.Equal(TokenKind.Comment, KindOf(editor, "// The notes, line 19998"));
        Assert.Equal(TokenKind.Comment, KindOf(editor, "// The notes, line 100\n"));
        Assert.Equal(TokenKind.Keyword, KindOf(editor, "const"));
        window.Close();

        // The least a key typed at the end of the file's last comment line allocated on the UI thread, with its frame.
        long KeyCost(MainWindow window, string file, string text)
        {
            CodeEditor editor = Open(window, file, text);
            editor.Selections = SelectionSet.Single(text.IndexOf("line 19999", StringComparison.Ordinal) + "line 19999".Length);
            editor.Focus();
            Ui.Settle();
            long least = long.MaxValue;
            for (int i = 0; i < 5; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                window.KeyTextInput("x");
                Dispatcher(window);
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
                Ui.Settle();
            }
            Assert.Equal(TokenKind.Comment, KindOf(editor, "line 19999xxxxx"));
            return least;
        }
    }

    /// <summary>A C# 15 union typed into a file has its name in a struct's colour at its declaration, as a record struct's
    /// is, from the parser's colours alone.</summary>
    private void A_union_typed_has_its_name_in_a_structs_colour_where_it_is_declared()
    {
        MainWindow window = Window();
        CodeEditor editor = Open(window, "Pets.cs", "public sealed record Cat(string Name);\npublic sealed record Dog(string Name);\n");
        editor.Selections = SelectionSet.Single(editor.Document.Snapshot.Length);
        editor.Focus();
        window.KeyTextInput("public union Pet(Cat, Dog);");
        Assert.True(KindOf(editor, "Pet") is TokenKind.Struct, $"The union's name typed is coloured as {KindOf(editor, "Pet")?.ToString() ?? "several kinds"}, not as a struct's");
        Assert.Equal(TokenKind.Keyword, KindOf(editor, "union"));
        window.Close();
    }

    /// <summary>The parse a key starts classifies the lines on screen on its worker, and its landing hands them to the
    /// screen: the frame after it classifies nothing again on the UI thread. A key classifies again at most the line it
    /// changed, counted in the characters classified there, not a time.</summary>
    private void A_parse_landing_after_a_key_hands_the_screen_the_colours_its_worker_read()
    {
        StringBuilder code = new("namespace Shapes;\n\npublic static class Areas\n{\n");
        for (int i = 0; i < 400; i++)
        {
            code.Append(System.Globalization.CultureInfo.InvariantCulture, $"    public static double Square{i}(double side) => side * side + {i} /* the {i}th square's area */;\n");
        }
        string text = code.Append("}\n").ToString();
        MainWindow window = Window();
        CodeEditor editor = Open(window, "Areas.cs", text);
        Passenger.Languages.CSharp.CSharpHighlighter syntax = window.EditorArea.Active!.Syntax!;
        int line = text.IndexOf("Square200(", StringComparison.Ordinal);
        editor.Selections = SelectionSet.Single(text.IndexOf("side + 200", line, StringComparison.Ordinal) + "side + 200".Length);
        editor.Focus();
        Ui.Settle();
        int length = text.IndexOf('\n', line) - text.LastIndexOf('\n', line);
        for (int i = 0; i < 3; i++)
        {
            long before = syntax.CharactersClassified;
            window.KeyTextInput("1");
            Ui.Settle();
            long classified = syntax.CharactersClassified - before;
            TestContext.Current.TestOutputHelper?.WriteLine($"Key {i + 1} and its parse's landing classified {classified} characters on the UI thread, its line {length}");
            Assert.True(classified <= 2 * length,
                $"A key and its parse's landing classified {classified} characters on the UI thread, more than twice its {length}-character line: the screen was classified again as the parse landed");
        }
        Assert.Equal(TokenKind.Number, KindOf(editor, "200111"));
        Assert.Equal(TokenKind.Comment, KindOf(editor, "/* the 201th square's area */"));
        window.Close();
    }
}

/// <summary>The folder a colours test writes its files to, and the helpers that open them in a window and read their colours.</summary>
public abstract class FileColoursFolder : IDisposable
{
    protected readonly string folder = TestFolders.Create("colours-");

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>What moving the caret onto the brace a JSON file opens with, and to just after the one it closes with, cost
    /// on the UI thread, each from a word beside it: the bytes allocated (the least of a few moves) and the lines the pair
    /// searches read (the most), each move lighting up the pair or, too far apart, none.</summary>
    protected (long Bytes, long Lines) BracketMoves(MainWindow window, string file, string text, bool paired)
    {
        CodeEditor editor = Open(window, file, text);
        TextMateHighlighter colours = (TextMateHighlighter)window.EditorArea.Active!.Highlighter!;
        int end = text.LastIndexOf('}');
        long least = long.MaxValue;
        long most = 0;
        for (int i = 0; i < 5; i++)
        {
            editor.Selections = SelectionSet.Single(text.IndexOf("items", StringComparison.Ordinal));
            Ui.Settle();
            long lines = colours.LinesPaired;
            long before = GC.GetAllocatedBytesForCurrentThread();
            editor.Selections = SelectionSet.Single(0);
            BracePair? first = editor.MatchedBraces;
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            Ui.Settle();
            editor.Selections = SelectionSet.Single(end + 1);
            BracePair? last = editor.MatchedBraces;
            most = Math.Max(most, colours.LinesPaired - lines);
            Assert.True(first?.Matching.Start == (paired ? end : null), $"The brace at the start of {file} paired with {first?.Matching.Start}");
            Assert.True(last?.Matching.Start == (paired ? 0 : null), $"The brace at the end of {file} paired with {last?.Matching.Start}");
            Ui.Settle();
        }
        return (least, most);
    }

    /// <summary>A JSON file of items, one to a line, in an array under the brace the file opens with.</summary>
    protected static string Items(int count)
    {
        StringBuilder json = new("{\n  \"items\": [\n");
        for (int i = 0; i < count; i++)
        {
            json.Append(System.Globalization.CultureInfo.InvariantCulture, $"    {{ \"id\": {i}, \"name\": \"Item {i}\" }}{(i < count - 1 ? "," : "")}\n");
        }
        return json.Append("  ]\n}\n").ToString();
    }

    /// <summary>What moving the caret onto the root element's start tag's name, and onto its end tag's, and the pair it
    /// lights up allocate on the UI thread, each from a blank line beside it: the least of a few moves, each finding its pair.</summary>
    protected (long Start, long End) TagMoves(MainWindow window, string file, string text)
    {
        CodeEditor editor = Open(window, file, text);
        int start = text.IndexOf("<Project", StringComparison.Ordinal) + 1;
        int end = text.LastIndexOf("</Project>", StringComparison.Ordinal) + 2;
        long Moves(int onName, int away, int pair)
        {
            long least = long.MaxValue;
            for (int i = 0; i < 5; i++)
            {
                editor.Selections = SelectionSet.Single(away);
                Ui.Settle();
                long before = GC.GetAllocatedBytesForCurrentThread();
                editor.Selections = SelectionSet.Single(onName);
                BracePair? found = editor.MatchedBraces;
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
                Assert.True(found?.Matching.Start == pair, $"The tag's name at {onName} in {file} paired with {found?.Matching.Start}, not {pair}");
                Ui.Settle();
            }
            return least;
        }
        long first = Moves(start + 3, text.IndexOf('\n') + 1, end);
        long last = Moves(end + 3, end - 3, start);
        return (first, last);
    }

    /// <summary>A project file of item groups, twenty lines each, each under a comment, with items that close themselves, an
    /// item with an element inside, and attributes with a bracket in their values.</summary>
    protected static string Groups(int count)
    {
        StringBuilder xml = new("<Project Sdk=\"Microsoft.NET.Sdk\">\n");
        for (int i = 0; i < count; i++)
        {
            xml.Append(System.Globalization.CultureInfo.InvariantCulture, $"  <!-- Group {i}:\n       its items. -->\n  <ItemGroup Condition=\"'$(Group)' == '{i}' &gt; 0\">\n");
            for (int j = 0; j < 10; j++)
            {
                xml.Append(System.Globalization.CultureInfo.InvariantCulture, $"    <Compile Include=\"File{i}_{j}.cs\" Label=\"a > b\" />\n");
            }
            xml.Append(System.Globalization.CultureInfo.InvariantCulture, $"    <PackageReference Include=\"Package{i}\"\n                      Version=\"1.0.{i}\" />\n");
            xml.Append("    <None Update=\"x.json\">\n      <CopyToOutputDirectory>Always</CopyToOutputDirectory>\n    </None>\n  </ItemGroup>\n\n");
        }
        return xml.Append("</Project>\n").ToString();
    }

    /// <summary>What a key may allocate on the UI thread in a long file beyond what it does in a short one: about 3 bytes a
    /// line of 20,000, where a copy of the file's text would be 2 MB.</summary>
    protected const long LongFileSlack = 256 * 1024;

    /// <summary>A file opened in the window and typed in at a place: the least a key allocates on the UI thread with its
    /// frame, and the lines the grammar read for each key off the UI thread.</summary>
    protected (long Key, double Lines, TextMateHighlighter Colours) Keys(MainWindow window, string file, string text, string at)
    {
        CodeEditor editor = Open(window, file, text);
        TextMateHighlighter colours = (TextMateHighlighter)window.EditorArea.Active!.Highlighter!;
        editor.Selections = SelectionSet.Single(text.IndexOf(at, StringComparison.Ordinal) + 2);
        editor.Focus();
        Ui.Settle();
        (long lines, int passes, _) = colours.Worked;
        long least = long.MaxValue;
        const int Count = 12;
        for (int i = 0; i < Count; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            window.KeyTextInput(i % 2 == 0 ? "x" : "y");
            Dispatcher(window);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            Ui.Settle();
        }
        (long linesAfter, int passesAfter, _) = colours.Worked;
        Assert.True(passesAfter - passes >= Count, $"{Count} keys in {file} made {passesAfter - passes} passes");
        return (least, (linesAfter - lines) / (double)Count, colours);
    }

    /// <summary>What the key left for the UI thread to do (its frame, drawn with the colours carried), done.</summary>
    protected static void Dispatcher(MainWindow window)
    {
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        _ = window;
    }

    protected MainWindow Window()
    {
        MainWindow window = new() { Width = 1200, Height = 800, Autosaves = false };
        window.Show();
        return window;
    }

    /// <summary>A file written to the folder and opened, with no folder opened, so no language server starts; once its
    /// colours have landed.</summary>
    protected CodeEditor Open(MainWindow window, string name, string text)
    {
        string path = Path.Combine(folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (!File.Exists(path) || File.ReadAllText(path) != text)
        {
            File.WriteAllText(path, text);
        }
        Assert.Null(window.OpenFile(path));
        Ui.Settle();
        Assert.Null((window.EditorArea.Active!.Highlighter as TextMateHighlighter)?.Failure);
        return window.EditorArea.CodeEditor;
    }

    /// <summary>The kind every character of a stretch of the editor's text is coloured as (its first occurrence), or
    /// null when they are not all one.</summary>
    protected static TokenKind? KindOf(CodeEditor editor, string stretch, bool settle = true)
    {
        if (settle)
        {
            Ui.Settle();
        }
        TextSnapshot text = editor.Document.Snapshot;
        int start = text.ToString().IndexOf(stretch, StringComparison.Ordinal);
        Assert.True(start >= 0, $"'{stretch}' is not in the text");
        IReadOnlyList<SyntaxSpan> spans = editor.Highlighter!.GetSpans(text, start, stretch.Length);
        TokenKind?[] kinds = new TokenKind?[stretch.Length];
        Array.Fill(kinds, TokenKind.Text);
        foreach (SyntaxSpan span in spans)
        {
            for (int i = Math.Max(span.Start, start); i < Math.Min(span.End, start + stretch.Length); i++)
            {
                kinds[i - start] = span.Kind;
            }
        }
        // Spaces take no colour a person could see.
        TokenKind?[] seen = [.. kinds.Where((_, i) => !char.IsWhiteSpace(stretch[i])).Distinct()];
        return seen.Length == 1 ? seen[0] : null;
    }

    /// <summary>Every span of the editor's text, as text, to compare with the same text opened afresh.</summary>
    protected static string Colours(CodeEditor editor)
    {
        Ui.Settle();
        TextSnapshot text = editor.Document.Snapshot;
        return string.Join(", ", editor.Highlighter!.GetSpans(text, 0, text.Length).Select(s => $"{s.Kind} {text.GetText(s.Start, s.Length)}"));
    }

    protected static (int Touched, int Matching)? PairAt(CodeEditor editor, int caret)
    {
        editor.Selections = SelectionSet.Single(caret);
        Ui.Settle();
        return editor.MatchedBraces is { } pair ? (pair.Touched.Start, pair.Matching.Start) : null;
    }

    /// <summary>A point inside the box drawn behind the character at an offset: at its top, above the glyph.</summary>
    protected static Point InBox(MainWindow window, CodeEditor editor, int offset) =>
        editor.TranslatePoint(new Point(editor.PointOf(offset + 1).X - 2, editor.PointOf(offset).Y + 1), window)!.Value;

    /// <summary>The colour of the most ink in a stretch of text as drawn: of every pixel in its boxes, the one farthest
    /// from the editor's background, which is where a glyph's stroke covers the pixel whole.</summary>
    internal static Color Ink(MainWindow window, CodeEditor editor, int start, int length)
    {
        Ui.Settle();
        Color background = Token(window.ActualThemeVariant, TokenKeys.Editor_Background);
        Point from = editor.TranslatePoint(editor.PointOf(start), window)!.Value;
        Point to = editor.TranslatePoint(editor.PointOf(start + length), window)!.Value;
        using Avalonia.Media.Imaging.WriteableBitmap frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("The window has drawn no frame.");
        PixelRect box = new PixelRect(PixelPoint.FromPoint(from, window.RenderScaling), PixelPoint.FromPoint(to + new Point(0, editor.LineHeight), window.RenderScaling));
        byte[] pixels = new byte[box.Width * box.Height * 4];
        System.Runtime.InteropServices.GCHandle pinned = System.Runtime.InteropServices.GCHandle.Alloc(pixels, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            frame.CopyPixels(box, pinned.AddrOfPinnedObject(), pixels.Length, box.Width * 4);
        }
        finally
        {
            pinned.Free();
        }
        bool rgba = frame.Format == Avalonia.Platform.PixelFormat.Rgba8888;
        Color inkiest = background;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            Color pixel = rgba ? Color.FromRgb(pixels[i], pixels[i + 1], pixels[i + 2]) : Color.FromRgb(pixels[i + 2], pixels[i + 1], pixels[i]);
            if (Distance(pixel, background) > Distance(inkiest, background))
            {
                inkiest = pixel;
            }
        }
        return inkiest;
    }

    internal static double Distance(Color a, Color b) =>
        Math.Sqrt(Math.Pow(a.R - b.R, 2) + Math.Pow(a.G - b.G, 2) + Math.Pow(a.B - b.B, 2));

    internal static Color Token(ThemeVariant theme, string key) =>
        Application.Current!.TryFindResource(key, theme, out object? brush) && brush is ISolidColorBrush solid
            ? solid.Color
            : throw new InvalidOperationException($"The {theme} theme has no {key}");
}
