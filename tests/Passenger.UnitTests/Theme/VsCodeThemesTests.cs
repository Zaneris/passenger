using System.IO.Compression;
using System.Text;
using Passenger.App;
using Passenger.Core;

namespace Passenger.UnitTests.Theme;

/// <summary>VS Code colour themes read as data: a theme's JSON with comments and trailing commas, the files it includes, a
/// <c>.vsix</c>'s manifest and theme files; each refusal (no JSON, no theme, past a limit, a path leaving the extension, a
/// TextMate theme file), each saying why; TextMate scope selectors matched as VS Code matches them; and Open VSX's answers.
/// VS Code file icon themes alike: their SVG icons, what they draw and the icon a file or folder finds there.</summary>
public class VsCodeThemesTests
{
    private const string Dark = """
        // A theme's comment, as VS Code allows.
        {
          "name": "Lantern",
          "type": "dark",
          "semanticHighlighting": true,
          "colors": {
            "editor.background": "#202020",
            "editor.foreground": "#ddd",
            "editor.lineHighlightBackground": "#FFFFFF10",
            "sideBar.background": "not a colour",
          },
          "tokenColors": [
            { "settings": { "foreground": "#CCCCCC" } },
            { "scope": "comment", "settings": { "foreground": "#505050", "fontStyle": "italic" } },
            { "scope": ["keyword", "storage.modifier"], "settings": { "foreground": "#FF79C6" } },
            { "scope": "string, constant.numeric", "settings": { "foreground": "#F1FA8C" } },
          ],
          "semanticTokenColors": { "class": "#8BE9FD", "method": { "foreground": "#50FA7B", "italic": true } },
        }
        """;

    private static VsCodeThemes.ExtensionFile Files(params (string Path, string Text)[] files) => path =>
        files.FirstOrDefault(f => f.Path == path) is { Text: { } text } ? (Encoding.UTF8.GetBytes(text), null) : (null, $"no {path}");

    private static VsCodeTheme Read(string json, string path = "theme.json")
    {
        ThemeRead<VsCodeTheme> read = VsCodeThemes.ReadTheme(path, null, null, Files((path, json)));
        Assert.True(read.Read is not null, read.Refused?.English);
        return read.Read;
    }

    [Fact]
    public void A_vs_code_theme_reads_as_vs_code_reads_it() => Cases.All(
        ("a theme reads with comments and trailing commas its colours rules and semantic colours and names what it passed over", A_theme_reads_with_comments_and_trailing_commas_its_colours_rules_and_semantic_colours_and_names_what_it_passed_over),
        ("an included file is laid first so the theme s own colours and rules win", An_included_file_is_laid_first_so_the_theme_s_own_colours_and_rules_win),
        ("a vs code colour reads with its alpha last", () => Cases.Each<(string, uint)>(
        [
            ("#abc8", 0x88AABBCCu),
            ("#A1B2C380", 0x80A1B2C3u),
        ], row => A_vs_code_colour_reads_with_its_alpha_last(row.Item1, row.Item2))),
        ("the innermost scope a rule colours wins then the longer selector then more parents then the later rule", The_innermost_scope_a_rule_colours_wins_then_the_longer_selector_then_more_parents_then_the_later_rule),
        ("a vsix names its extension and colour themes and reads them from its zip", A_vsix_names_its_extension_and_colour_themes_and_reads_them_from_its_zip),
        ("open vsx s search answer lists each extension with its downloads rating and vsix", Open_vsx_s_search_answer_lists_each_extension_with_its_downloads_rating_and_vsix),
        ("a file icon theme reads its svg icons what it draws and its light section over them and names what it passed over", A_file_icon_theme_reads_its_svg_icons_what_it_draws_and_its_light_section_over_them_and_names_what_it_passed_over),
        ("a file finds its icon by its whole name then its extensions longest first each under its folder first then its language", () => Cases.Each<(string, string?, string?, bool, string?, bool)>(
        [
            ("Package.json", null, null, true, "npm", true),
            ("lib.d.ts", null, null, true, "dts", true),
            ("app.ts", null, null, true, "ts", true),
            ("ci.yml", "workflows", null, true, "workflow", true),
            ("ci.yml", "src", null, true, "yaml", true),
            ("README.md", null, "markdown", true, "markdown", true),
            ("Program.CS", null, "csharp", false, "csharpDay", true),
            ("notes.unknown", null, null, true, "_file", false),
        ], row => A_file_finds_its_icon_by_its_whole_name_then_its_extensions_longest_first_each_under_its_folder_first_then_its_language(row.Item1, row.Item2, row.Item3, row.Item4, row.Item5, row.Item6))),
        ("a folder finds its icon by its name open or closed else the themes folder", () => Cases.Each<(string, bool, string?, bool)>(
        [
            ("SRC", false, "src", true),
            ("src", true, "srcOpen", true),
            ("docs", false, "_folder", false),
            ("docs", true, "_open", false),
        ], row => A_folder_finds_its_icon_by_its_name_open_or_closed_else_the_themes_folder(row.Item1, row.Item2, row.Item3, row.Item4))),
        ("a vsix names its file icon themes and takes one with every svg it draws passing over one that is no svg", A_vsix_names_its_file_icon_themes_and_takes_one_with_every_svg_it_draws_passing_over_one_that_is_no_svg));

    private const string Icons = """
        // Lantern's icons.
        {
          "iconDefinitions": {
            "_file": {"iconPath": "./icons/file.svg"}, "_folder": {"iconPath": "./icons/folder.svg"}, "_open": {"iconPath": "./icons/open.svg"},
            "csharp": {"iconPath": "./icons/csharp.svg"}, "csharpDay": {"iconPath": "./icons/csharp-day.svg"},
            "dts": {"iconPath": "./icons/dts.svg"}, "ts": {"iconPath": "./icons/ts.svg"}, "npm": {"iconPath": "./icons/npm.svg"},
            "workflow": {"iconPath": "./icons/workflow.svg"}, "yaml": {"iconPath": "./icons/yaml.svg"}, "markdown": {"iconPath": "./icons/markdown.svg"},
            "src": {"iconPath": "./icons/src.svg"}, "srcOpen": {"iconPath": "./icons/src-open.svg"},
            "glyph": {"fontCharacter": "\\E001"}, "picture": {"iconPath": "./icons/picture.png"},
          },
          "file": "_file", "folder": "_folder", "folderExpanded": "_open",
          "fileNames": {"package.json": "npm", "ghost": "missing"},
          "fileExtensions": {"cs": "csharp", "d.ts": "dts", "ts": "ts", "yml": "yaml", "workflows/yml": "workflow", "glyph": "glyph"},
          "languageIds": {"markdown": "markdown"},
          "folderNames": {"src": "src"},
          "folderNamesExpanded": {"src": "srcOpen"},
          "light": {"fileExtensions": {"cs": "csharpDay"}},
          "hidesExplorerArrows": false,
          "somethingNew": true,
        }
        """;

    private static VsCodeIconTheme IconTheme() => VsCodeIconThemes.ReadTheme("dist/theme.json", "Lantern Icons", Encoding.UTF8.GetBytes(Icons)).Read!;

    private void A_file_icon_theme_reads_its_svg_icons_what_it_draws_and_its_light_section_over_them_and_names_what_it_passed_over()
    {
        ThemeRead<VsCodeIconTheme> read = VsCodeIconThemes.ReadTheme("dist/theme.json", "Lantern Icons", Encoding.UTF8.GetBytes(Icons));
        VsCodeIconTheme theme = read.Read!;
        Assert.Equal("Lantern Icons", theme.Name);
        Assert.Equal("dist/icons/csharp.svg", theme.Icons["csharp"]);
        Assert.False(theme.Icons.ContainsKey("glyph") || theme.Icons.ContainsKey("picture"), "An icon of a font's character or a PNG was read as an SVG");
        Assert.Equal(("_file", "_folder", "_open"), (theme.Dark.File, theme.Dark.Folder, theme.Dark.FolderExpanded));
        Assert.Equal(("csharp", "csharpDay"), (theme.Dark.FileExtensions["cs"], theme.Light.FileExtensions["cs"]));
        Assert.Equal("npm", theme.Light.FileNames["package.json"]);
        Assert.False(theme.Dark.FileNames.ContainsKey("ghost") || theme.Dark.FileExtensions.ContainsKey("glyph"), "A name kept an icon the theme draws no SVG for");
        Assert.Contains(read.Problems, p => p.English.Contains("glyph, picture are no SVG", StringComparison.Ordinal));
        Assert.Contains(read.Problems, p => p.English.Contains("2 files or folders name an icon it does not define as an SVG", StringComparison.Ordinal));
        Assert.Contains(read.Problems, p => p.English.Contains("somethingNew", StringComparison.Ordinal));
        Assert.DoesNotContain(read.Problems, p => p.English.Contains("hidesExplorerArrows", StringComparison.Ordinal));
    }

    private void A_file_finds_its_icon_by_its_whole_name_then_its_extensions_longest_first_each_under_its_folder_first_then_its_language(string name, string? folder,
        string? language, bool dark, string? icon, bool named) =>
        Assert.Equal(new VsCodeIconMatch(icon, named), IconTheme().FileIcon(name, folder, dark, () => language));

    private void A_folder_finds_its_icon_by_its_name_open_or_closed_else_the_themes_folder(string name, bool open, string? icon, bool named) =>
        Assert.Equal(new VsCodeIconMatch(icon, named), IconTheme().FolderIcon(name, open, dark: true));

    private void A_vsix_names_its_file_icon_themes_and_takes_one_with_every_svg_it_draws_passing_over_one_that_is_no_svg()
    {
        const string svg = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 16 16"><rect width="16" height="16"/></svg>""";
        string[] drawn = ["file", "folder", "open", "csharp", "csharp-day", "dts", "npm", "workflow", "yaml", "markdown", "src", "src-open"];
        byte[] vsix = Vsix([("extension/package.json", """
            {"publisher": "lantern", "name": "lantern-icons", "version": "2.0.0",
             "contributes": {"iconThemes": [{"id": "lantern-icons", "label": "Lantern Icons", "path": "./dist/theme.json"}, {"label": "Broken"}]}}
            """), ("extension/dist/theme.json", Icons), ("extension/dist/icons/ts.svg", "<html/>"), .. drawn.Select(d => ($"extension/dist/icons/{d}.svg", svg))]);
        ThemeRead<VsCodeExtension> manifest = VsCodeThemes.ReadManifest("package.json", VsCodeThemes.Vsix(vsix, out _)!(VsCodeThemes.Manifest).Bytes);
        Assert.Equal([new VsCodeIconContribution("lantern-icons", "Lantern Icons", "dist/theme.json")], manifest.Read!.IconThemes);
        Assert.Contains(manifest.Problems, p => p.English.Contains("a file icon theme it contributes", StringComparison.Ordinal));
        (VsCodeIconTaken? taken, Words? why) = VsCodeIconThemes.FromVsix(vsix, "lantern-icons");
        Assert.True(taken is not null, why?.English);
        Assert.Equal(((string[])[VsCodeThemes.Manifest, "dist/theme.json", .. drawn.Select(d => $"dist/icons/{d}.svg")]).Order(StringComparer.Ordinal), taken.Files.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("2.0.0", taken.Version);
        Assert.Contains(taken.Problems, p => p.English.Contains("dist/icons/ts.svg is no SVG", StringComparison.Ordinal));
        (VsCodeIconTaken? none, Words? refused) = VsCodeIconThemes.FromVsix(vsix, "Lantern Night");
        Assert.Null(none);
        Assert.Equal("lantern.lantern-icons 2.0.0 contributes no file icon theme labeled Lantern Night: it contributes Lantern Icons", refused?.English);
    }

    private void A_theme_reads_with_comments_and_trailing_commas_its_colours_rules_and_semantic_colours_and_names_what_it_passed_over()
    {
        ThemeRead<VsCodeTheme> read = VsCodeThemes.ReadTheme("theme.json", null, null, Files(("theme.json", Dark)));
        VsCodeTheme theme = read.Read!;
        Assert.Equal("Lantern", theme.Name);
        Assert.True(theme.Dark);
        Assert.True(theme.SemanticHighlighting);
        Assert.Equal(0xFF202020u, theme.Colors["editor.background"]);
        Assert.Equal(0xFFDDDDDDu, theme.Colors["editor.foreground"]);
        Assert.Equal(0x10FFFFFFu, theme.Colors["editor.lineHighlightBackground"]);
        Assert.False(theme.Colors.ContainsKey("sideBar.background"));
        Assert.Contains(read.Problems, p => p.English.Contains("sideBar.background", StringComparison.Ordinal));
        Assert.Equal(["string", "constant.numeric"], theme.TokenColors[3].Selectors);
        Assert.Equal(["keyword", "storage.modifier"], theme.TokenColors[2].Selectors);
        Assert.Empty(theme.TokenColors[0].Selectors);
        Assert.Equal(new VsCodeStyle(0xFF50FA7B, null, true), theme.SemanticColors["method"]);
    }

    private void An_included_file_is_laid_first_so_the_theme_s_own_colours_and_rules_win()
    {
        VsCodeTheme theme = VsCodeThemes.ReadTheme("themes/soft.json", null, null, Files(
            ("themes/soft.json", """{"include": "./base/dark.json", "colors": {"editor.background": "#111111"}, "tokenColors": [{"scope": "comment", "settings": {"foreground": "#999999"}}]}"""),
            ("themes/base/dark.json", """{"colors": {"editor.background": "#000000", "editor.foreground": "#EEEEEE"}, "tokenColors": [{"scope": "comment", "settings": {"foreground": "#555555"}}]}"""))).Read!;
        Assert.Equal(0xFF111111u, theme.Colors["editor.background"]);
        Assert.Equal(0xFFEEEEEEu, theme.Colors["editor.foreground"]);
        Assert.Equal([0xFF555555u, 0xFF999999u], theme.TokenColors.Select(r => r.Foreground!.Value));
    }

    [Fact]
    public void What_a_vs_code_theme_cannot_give_is_refused_and_nothing_outside_its_extension_is_read() => Cases.All(
        ("a theme that cannot be read is refused saying why", () => Cases.Each<(string, string)>(
        [
            ("""{"include": "../../outside.json", "colors": {"a": "#FFF"}}""", "not a file inside the extension"),
            ("""{"include": "theme.json", "colors": {"a": "#FFF"}}""", "includes more than the 8 files"),
            ("""{"tokenColors": "./dark.tmTheme"}""", "a TextMate theme file, which Passenger does not read"),
            ("""{"name": "Empty"}""", "gives no colors and no tokenColors"),
            ("""{"colors": {""", "is not JSON as VS Code reads it"),
        ], row => A_theme_that_cannot_be_read_is_refused_saying_why(row.Item1, row.Item2))),
        ("a theme file past the most a theme file holds is refused unread", A_theme_file_past_the_most_a_theme_file_holds_is_refused_unread),
        ("a theme and a manifest saved in another encoding are refused in words", A_theme_and_a_manifest_saved_in_another_encoding_are_refused_in_words),
        ("a path a file names is taken inside the extension or refused", () => Cases.Each<(string, string, string?)>(
        [
            ("theme/../themes/dark.json", "", "themes/dark.json"),
            ("../base.json", "themes", "base.json"),
            ("../base.json", "", null),
            ("/etc/dark.json", "", null),
            ("theme/dark.tmTheme", "", null),
        ], row => A_path_a_file_names_is_taken_inside_the_extension_or_refused(row.Item1, row.Item2, row.Item3))),
        ("a vsix that is no zip holds no manifest or is past a limit is refused saying why", A_vsix_that_is_no_zip_holds_no_manifest_or_is_past_a_limit_is_refused_saying_why),
        ("a manifest naming no publisher and name is refused", A_manifest_naming_no_publisher_and_name_is_refused),
        ("a file icon theme that cannot be read is refused saying why", () => Cases.Each<(string, string)>(
        [
            ("""{"iconDefinitions": {"glyph": {"fontCharacter": "\\E001"}}, "file": "glyph"}""", "defines no icon Passenger draws: it is no file icon theme of SVGs"),
            ("""{"iconDefinitions": {"a": {"iconPath": "../../outside.svg"}}}""", "defines no icon Passenger draws"),
            ("""{"iconDefinitions": {""", "is not JSON as VS Code reads it"),
        ], row => A_file_icon_theme_that_cannot_be_read_is_refused_saying_why(row.Item1, row.Item2))));

    private void A_theme_and_a_manifest_saved_in_another_encoding_are_refused_in_words()
    {
        byte[] theme = Encoding.Latin1.GetBytes("""{"name": "Mürbe", "colors": {"editor.background": "#111111"}}""");
        Assert.EndsWith(Utf8Json.NotUtf8.English, VsCodeThemes.ReadTheme("theme.json", null, null, _ => (theme, null)).Refused?.English, StringComparison.Ordinal);
        Assert.EndsWith(Utf8Json.NotUtf8.English, VsCodeThemes.ReadManifest("package.json", Encoding.Latin1.GetBytes("""{"publisher": "Jürgen", "name": "a"}""")).Refused?.English, StringComparison.Ordinal);
    }

    private void A_file_icon_theme_that_cannot_be_read_is_refused_saying_why(string json, string why)
    {
        ThemeRead<VsCodeIconTheme> read = VsCodeIconThemes.ReadTheme("theme.json", "Lantern Icons", Encoding.UTF8.GetBytes(json));
        Assert.Null(read.Read);
        Assert.Contains(why, read.Refused?.English, StringComparison.Ordinal);
    }

    private void A_theme_that_cannot_be_read_is_refused_saying_why(string json, string why)
    {
        ThemeRead<VsCodeTheme> read = VsCodeThemes.ReadTheme("theme.json", null, null, Files(("theme.json", json)));
        Assert.Null(read.Read);
        Assert.Contains(why, read.Refused?.English, StringComparison.Ordinal);
    }

    private void A_theme_file_past_the_most_a_theme_file_holds_is_refused_unread()
    {
        string big = $$"""{"colors": {"a": "#FFF"}, "name": "{{new string('x', 1_300_000)}}"}""";
        ThemeRead<VsCodeTheme> read = VsCodeThemes.ReadTheme("theme.json", null, null, Files(("theme.json", big)));
        Assert.Null(read.Read);
        Assert.Equal("theme.json is 1.2 MB, more than the 1 MB a theme file may hold", read.Refused?.English);
    }

    private void A_path_a_file_names_is_taken_inside_the_extension_or_refused(string path, string folder, string? inside) =>
        Assert.Equal(inside, VsCodeThemes.Inside(path, folder));

    private void A_vs_code_colour_reads_with_its_alpha_last(string text, uint argb) => Assert.Equal(argb, VsCodeThemes.Colour(text));

    private void A_vsix_names_its_extension_and_colour_themes_and_reads_them_from_its_zip()
    {
        byte[] vsix = Vsix(("extension/package.json", """
            {"publisher": "lantern", "name": "lantern-theme", "version": "1.2.3", "displayName": "Lantern Themes",
             "contributes": {"themes": [
               {"label": "Lantern", "uiTheme": "vs-dark", "path": "./themes/lantern.json"},
               {"label": "Lantern Day", "uiTheme": "vs", "path": "./themes/day.json"},
               {"label": "Broken", "uiTheme": "vs-dark"}]}}
            """), ("extension/themes/lantern.json", Dark), ("extension/themes/day.json", """{"colors": {"editor.background": "#FFFFFF"}}"""));
        VsCodeThemes.ExtensionFile files = VsCodeThemes.Vsix(vsix, out Words? why)!;
        Assert.Null(why);
        ThemeRead<VsCodeExtension> manifest = VsCodeThemes.ReadManifest("package.json", files(VsCodeThemes.Manifest).Bytes);
        VsCodeExtension extension = manifest.Read!;
        Assert.Equal(("lantern.lantern-theme", "1.2.3", "Lantern Themes"), (extension.Id, extension.Version, extension.DisplayName));
        Assert.Equal(["Lantern", "Lantern Day"], extension.Themes.Select(t => t.Label));
        Assert.Contains(manifest.Problems, p => p.English.Contains("passed over", StringComparison.Ordinal));
        VsCodeTheme day = VsCodeThemes.ReadContributed(extension.Themes[1], files).Read!;
        Assert.Equal(("Lantern Day", false), (day.Name, day.Dark));

        (VsCodeTaken? taken, Words? refused) = VsCodeThemes.FromVsix(vsix, "Lantern");
        Assert.Null(refused);
        Assert.Equal(["package.json", "themes/lantern.json"], taken!.Files.Keys.Order(StringComparer.Ordinal));
    }

    private void A_vsix_that_is_no_zip_holds_no_manifest_or_is_past_a_limit_is_refused_saying_why()
    {
        Assert.Null(VsCodeThemes.Vsix(Encoding.UTF8.GetBytes("no zip"), out Words? notZip));
        Assert.Contains("no zip Passenger reads", notZip?.English, StringComparison.Ordinal);
        Assert.Null(VsCodeThemes.Vsix(Vsix(("extension/readme.md", "hi")), out Words? noManifest));
        Assert.Contains("holds no extension/package.json", noManifest?.English, StringComparison.Ordinal);
        Assert.Null(VsCodeThemes.Vsix(Vsix([.. Enumerable.Range(0, VsCodeThemes.MostEntries + 1).Select(i => ($"extension/{i}.txt", string.Empty))]), out Words? many));
        Assert.Contains($"more than the {Passenger.Core.Numbers.Said(VsCodeThemes.MostEntries)} Passenger reads", many?.English, StringComparison.Ordinal);
        VsCodeThemes.ExtensionFile files = VsCodeThemes.Vsix(Vsix(("extension/package.json", "{}"), ("extension/big.json", new string(' ', 1_300_000))), out _)!;
        Assert.Equal("the .vsix's big.json is 1.2 MB, more than the 1 MB a theme file may hold", files("big.json").Why?.English);
        Assert.Contains("holds no gone.json", files("gone.json").Why?.English, StringComparison.Ordinal);
    }

    private void A_manifest_naming_no_publisher_and_name_is_refused()
    {
        ThemeRead<VsCodeExtension> read = VsCodeThemes.ReadManifest("package.json", Encoding.UTF8.GetBytes("""{"name": "x", "contributes": {}}"""));
        Assert.Null(read.Read);
        Assert.Contains("names no publisher and name", read.Refused?.English, StringComparison.Ordinal);
    }

    private void The_innermost_scope_a_rule_colours_wins_then_the_longer_selector_then_more_parents_then_the_later_rule()
    {
        VsCodeRule[] rules =
        [
            new(["string"], 0xFF000001, null),
            new(["string.quoted"], 0xFF000002, null),
            new(["source.json string.quoted"], 0xFF000003, null),
            new(["meta.structure"], 0xFF000004, null),
            new(["string.quoted"], 0xFF000005, "italic"),
            new(["comment - comment.block"], 0xFF000006, null),
        ];
        Assert.Equal(0xFF000003u, VsCodeScopes.Resolve(rules, ["source.json", "meta.structure", "string.quoted.double.json"]).Foreground);
        Assert.Equal(0xFF000005u, VsCodeScopes.Resolve(rules, ["source.cs", "string.quoted.double.cs"]).Foreground);
        Assert.Equal("italic", VsCodeScopes.Resolve(rules, ["source.cs", "string.quoted.double.cs"]).FontStyle);
        Assert.Equal(0xFF000001u, VsCodeScopes.Resolve(rules, ["source.cs", "string.interpolated.cs"]).Foreground);
        Assert.Equal(0xFF000004u, VsCodeScopes.Resolve(rules, ["source.cs", "meta.structure.cs", "punctuation.cs"]).Foreground);
        Assert.Equal(0xFF000006u, VsCodeScopes.Resolve(rules, ["source.cs", "comment.line.cs"]).Foreground);
        Assert.Null(VsCodeScopes.Resolve(rules, ["source.cs", "stringy"]).Foreground);
    }

    private void Open_vsx_s_search_answer_lists_each_extension_with_its_downloads_rating_and_vsix()
    {
        OpenVsxPage page = OpenVsx.ReadPage(Encoding.UTF8.GetBytes("""
            {"offset": 0, "totalSize": 2083, "extensions": [
              {"namespace": "dracula-theme", "name": "theme-dracula", "version": "2.25.1", "displayName": "Dracula Theme Official",
               "downloadCount": 463364, "averageRating": 5.0, "reviewCount": 3,
               "files": {"download": "https://open-vsx.org/api/dracula-theme/theme-dracula/2.25.1/file/x.vsix"}},
              {"namespace": "someone", "name": "unrated", "version": "0.1.0", "downloadCount": 12, "files": {"download": "http://example.com/x.vsix"}},
              {"name": "no-namespace"}]}
            """), out Words? why)!;
        Assert.Null(why);
        Assert.Equal(2083, page.Total);
        Assert.Equal(["dracula-theme.theme-dracula", "someone.unrated"], page.Extensions.Select(e => e.Id));
        OpenVsxEntry dracula = page.Extensions[0];
        Assert.Equal(("Dracula Theme Official", 463364L, 5.0, 3), (dracula.DisplayName, dracula.Downloads, dracula.Rating, dracula.Reviews));
        Assert.Equal("https://open-vsx.org/api/dracula-theme/theme-dracula/2.25.1/file/x.vsix", dracula.Download!.AbsoluteUri);
        Assert.Equal(("unrated", (double?)null), (page.Extensions[1].DisplayName, page.Extensions[1].Rating));
        Assert.Null(page.Extensions[1].Download);
        Assert.Null(OpenVsx.ReadPage(Encoding.UTF8.GetBytes("""{"error": "down"}"""), out Words? none));
        Assert.Contains("no list of extensions", none?.English, StringComparison.Ordinal);
    }

    /// <summary>A zip of files by their paths and texts, as a .vsix is.</summary>
    private static byte[] Vsix(params (string Path, string Text)[] files)
    {
        using MemoryStream bytes = new();
        using (ZipArchive zip = new(bytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string path, string text) in files)
            {
                using Stream entry = zip.CreateEntry(path, CompressionLevel.Fastest).Open();
                entry.Write(Encoding.UTF8.GetBytes(text));
            }
        }
        return bytes.ToArray();
    }
}
