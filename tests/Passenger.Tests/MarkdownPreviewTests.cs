using System.Text;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Editors;
using Passenger.App.Navigation;
using Passenger.App.State;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using SkiaSharp;

namespace Passenger.Tests;

/// <summary>A Markdown file's live preview beside its editor: each kind of block a README has, GitHub's tables and task
/// lists, fenced code coloured as the editor colours it, the images of files inside the open folder and none from
/// outside it; following the typing and the editor's scroll; its links opening the browser, another file or a heading;
/// a typing pause in a long file reading again only what it reached; text nested too deep ending nothing; and the
/// file's headings as its outline in Structure and File Structure.</summary>
public sealed class MarkdownPreviewTests
{
    /// <summary>A shop folder with a README of every kind of block, an image inside it and one beside it, outside.</summary>
    private static (string Folder, string Readme) Shop()
    {
        string root = TestFolders.Create("markdown-");
        string folder = Path.Combine(root, "shop");
        Directory.CreateDirectory(Path.Combine(folder, "docs"));
        Directory.CreateDirectory(Path.Combine(folder, "images"));
        File.WriteAllBytes(Path.Combine(folder, "images", "inside.png"), Png(64, 32));
        File.WriteAllBytes(Path.Combine(root, "secret.png"), Png(40, 40));
        File.WriteAllText(Path.Combine(folder, "docs", "guide.md"), "# Guide\n\nThe guide.\n");
        File.WriteAllText(Path.Combine(folder, "Program.cs"), "Console.WriteLine(\"Hello\");\n");
        StringBuilder readme = new("""
            # Shop

            A shop with **strong words**, *emphasis* and `code spans`. See the [website](https://example.com/shop), the [guide](docs/guide.md), [the docs](docs), [the old docs](old) or [the prices](#prices).

            ![the inside picture](images/inside.png)

            ## Getting started

            1. Clone it
            2. Build it
               - with `dotnet build`
               - or with **just**
            3. Run it

            ### Tasks

            - [x] Write the shop
            - [ ] Ship the shop

            #### Prices

            | Item | Kind | Price |
            | :--- | :---: | ---: |
            | Apple | fruit | 1.20 |
            | Bread | bakery | 3.50 |

            ##### A quote

            > Shops sell things.

            ###### Code

            ```csharp
            public sealed class Shop
            {
                public decimal Total(int count) => count * 1.20m;
            }
            ```

            ```json
            { "name": "shop", "open": true }
            ```

            ```python
            def total(count):
                return count * 1.2
            ```

            ---

            From elsewhere: ![a secret](../secret.png) and from the web ![a badge](https://example.com/badge.png).

            """);
        // Enough below the blocks for any of them to come to the preview's top.
        for (int section = 1; section <= 40; section++)
        {
            readme.Append($"## Section {section}\n\nWhat section {section} says, at some length so that it fills a line or two of the preview.\n\n");
        }
        string path = Path.Combine(folder, "README.md");
        File.WriteAllText(path, readme.ToString().ReplaceLineEndings("\n"));
        return (folder, PathNames.Canonical(path));
    }

    private static byte[] Png(int width, int height)
    {
        using SKBitmap bitmap = new(width, height);
        bitmap.Erase(SKColors.SteelBlue);
        using SKImage image = SKImage.FromBitmap(bitmap);
        using SKData encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        return encoded.ToArray();
    }

    /// <summary>A README's blocks and links draw beside its editor and follow its typing, text nested too deep ends
    /// nothing, and its layouts show its editor, its preview or both.</summary>
    [AvaloniaFact]
    public void A_readme_draws_beside_its_editor_and_follows_it()
    {
        Flow.Step(nameof(A_README_shows_each_kind_of_block_beside_its_editor_follows_typing_and_scrolling_and_opens_its_links),
            A_README_shows_each_kind_of_block_beside_its_editor_follows_typing_and_scrolling_and_opens_its_links);
        OpenWindows.CloseAll();
        Flow.Step(nameof(A_file_nested_past_what_a_page_reads_shows_the_rest_as_words_and_ends_nothing),
            A_file_nested_past_what_a_page_reads_shows_the_rest_as_words_and_ends_nothing);
        OpenWindows.CloseAll();
        Flow.Step(nameof(A_READMEs_layouts_show_its_editor_its_preview_or_both_turn_the_split_and_open_as_last_left),
            A_READMEs_layouts_show_its_editor_its_preview_or_both_turn_the_split_and_open_as_last_left);
    }

    /// <summary>A README's headings nest by level in Structure and lead to their lines, a typing pause in a long
    /// file reads again only what it reached, and a paragraph of many code spans is drawn at the cost of its words.</summary>
    [AvaloniaFact]
    public void A_readmes_structure_and_long_previews_follow_their_editor()
    {
        Flow.Step(nameof(A_READMEs_headings_nest_by_level_in_Structure_and_File_Structure_follow_its_typing_and_go_to_their_lines),
            A_READMEs_headings_nest_by_level_in_Structure_and_File_Structure_follow_its_typing_and_go_to_their_lines);
        OpenWindows.CloseAll();
        Flow.Step(nameof(A_typing_pause_in_a_long_file_reads_again_only_the_lines_around_what_was_typed),
            A_typing_pause_in_a_long_file_reads_again_only_the_lines_around_what_was_typed);
        OpenWindows.CloseAll();
        Flow.Step(nameof(A_paragraph_of_many_code_spans_is_drawn_at_the_cost_of_its_words_not_their_square),
            A_paragraph_of_many_code_spans_is_drawn_at_the_cost_of_its_words_not_their_square);
        OpenWindows.CloseAll();
        Flow.Step(nameof(A_wheel_step_and_a_key_cost_a_file_of_long_paragraphs_what_they_cost_one_of_short_ones),
            A_wheel_step_and_a_key_cost_a_file_of_long_paragraphs_what_they_cost_one_of_short_ones);
        OpenWindows.CloseAll();
        Flow.Step(nameof(A_long_paragraph_selects_copies_and_reads_whole_across_the_parts_of_its_lines),
            A_long_paragraph_selects_copies_and_reads_whole_across_the_parts_of_its_lines);
    }

    /// <summary>A folder opened with no kept tabs opens its top README (<c>README.md</c>, <c>readme.md</c>, or
    /// extensionless <c>README</c>) in the preview behind the Explorer's focus, none where there is none, never again once
    /// closed for that folder, never for an agent's window, and never when the setting turns it off (#3202).</summary>
    [AvaloniaFact]
    public void Opening_a_folder_with_no_kept_tabs_shows_its_README_in_preview_unless_closed_for_an_agent_or_off()
    {
        Flow.Step(nameof(A_folder_with_no_kept_tabs_opens_its_top_README_in_preview_behind_Explorer),
            A_folder_with_no_kept_tabs_opens_its_top_README_in_preview_behind_Explorer);
        OpenWindows.CloseAll();
        Flow.Step(nameof(Closing_the_startup_README_keeps_it_closed_on_reopen_while_another_folder_opens_its_own),
            Closing_the_startup_README_keeps_it_closed_on_reopen_while_another_folder_opens_its_own);
        OpenWindows.CloseAll();
        Flow.Step(nameof(An_agents_window_and_ShowReadmeOnOpen_off_open_no_startup_README),
            An_agents_window_and_ShowReadmeOnOpen_off_open_no_startup_README);
    }

    /// <summary>Flowcharts, sequence and class diagrams draw in the theme's colours with their configuration, invalid
    /// and oversized diagrams show their code with why, and editing other text does not render a large diagram again (#3212).</summary>
    [AvaloniaFact]
    public void Mermaid_diagrams_draw_in_the_themes_colours_fall_back_with_why_and_keep_untouched_blocks()
    {
        string folder = TestFolders.Create("mermaid-");
        string doc = Path.Combine(folder, "diagrams.md");
        StringBuilder large = new("flowchart LR\n");
        for (int i = 0; i < 40; i++)
        {
            large.Append($"    N{i}[Node {i}] --> N{i + 1}[Node {i + 1}]\n");
        }
        string oversized = "flowchart LR\n" + new string(' ', 50_005) + "A --> B";
        string content = $$$$"""
            # Diagrams

            Intro paragraph.

            ```csharp
            var ok = true;
            ```

            ```mermaid
            flowchart LR
                A[Start] --> B{Check}
                B -->|ok| C[Done]
            ```

            ```Mermaid
            sequenceDiagram
                Alice->>Bob: Hello
                Bob-->>Alice: Hi
            ```

            ```mermaid
            ---
            title: Order Model
            config:
              theme: forest
            ---
            classDiagram
                class Order {
                    +int Id
                }
            ```

            ```mermaid
            classDiagram
                class Order {
                    +int Id
                }
            ```

            ```mermaid
            %%{init: {"flowchart": {"curve": "linear"}}}%%
            {{{{large}}}}
            ```

            ```mermaid
            flowchart LR
                Broken -->
            ```

            ```mermaid
            {{{{oversized}}}}
            ```
            """;
        File.WriteAllText(doc, content.ReplaceLineEndings("\n"));

        MainWindow window = Ui.OpenFolder(folder, width: 1400, height: 1200, languageServer: false);
        Assert.Null(window.OpenFile(doc));
        Ui.Settle();

        EditorGroup group = window.EditorArea.ActiveGroup;
        MarkdownPreview preview = Shown(group);
        Assert.Contains(preview.GetLogicalDescendants().OfType<ColouredCode>(), c => c.Language == "C#" && c.Code.Contains("var ok = true;", StringComparison.Ordinal));
        MarkdownDiagram[] diagrams = [.. preview.GetLogicalDescendants().OfType<MarkdownDiagram>()];
        Assert.Equal(7, diagrams.Length);
        Assert.Equal(7, preview.DiagramsRendered);

        for (int i = 0; i < 5; i++)
        {
            Assert.NotNull(diagrams[i].Picture);
            Assert.True(diagrams[i].Picture!.Size.Width > 0 && diagrams[i].Picture!.Size.Height > 0);
            Assert.Null(diagrams[i].Picture!.LeftOut);
            Assert.Null(diagrams[i].Problem);
        }

        // Front matter title adds height compared to the same diagram without front matter.
        Assert.True(diagrams[2].Picture!.Size.Height > diagrams[3].Picture!.Size.Height);

        Assert.Null(diagrams[5].Picture);
        Assert.NotNull(diagrams[5].Problem);
        Assert.Contains("2:15", diagrams[5].Problem, StringComparison.Ordinal);
        ColouredCode fallbackCode = Assert.Single(diagrams[5].GetLogicalDescendants().OfType<ColouredCode>());
        Assert.Contains("Broken -->", fallbackCode.Code, StringComparison.Ordinal);

        // Oversized Mermaid input (> 50,000 chars) falls back gracefully with a reason.
        Assert.Null(diagrams[6].Picture);
        Assert.NotNull(diagrams[6].Problem);

        // Switching theme re-renders diagrams, and switching back hits the cache.
        SvgPicture firstDark = diagrams[0].Picture!;
        Application.Current!.RequestedThemeVariant = ThemeVariant.Light;
        Ui.Settle();
        Assert.Equal(14, preview.DiagramsRendered);
        Assert.NotNull(diagrams[0].Picture);
        Assert.NotSame(firstDark, diagrams[0].Picture);
        Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
        Ui.Settle();
        Assert.Equal(14, preview.DiagramsRendered);

        // Editing another paragraph keeps the large diagram control and does not re-render it.
        int renderedBefore = preview.DiagramsRendered;
        MarkdownDiagram largeBefore = diagrams[4];
        string beforeIntro = group.Editor.Document.Snapshot.ToString();
        group.Editor.Document.Rewrite(beforeIntro.IndexOf("Intro paragraph.", StringComparison.Ordinal), "Intro paragraph.".Length, "Updated intro.");
        Ui.Settle();
        MarkdownDiagram[] afterEdit = [.. preview.GetLogicalDescendants().OfType<MarkdownDiagram>()];
        Assert.Same(largeBefore, afterEdit[4]);
        Assert.Equal(renderedBefore, preview.DiagramsRendered);

        // Editing the diagram itself re-renders only the changed diagram.
        string text = group.Editor.Document.Snapshot.ToString();
        group.Editor.Document.Rewrite(text.IndexOf("A[Start]", StringComparison.Ordinal), "A[Start]".Length, "A[Begin]");
        Ui.Settle();
        Assert.Equal(renderedBefore + 1, preview.DiagramsRendered);

        window.Close();
    }

    private void A_README_shows_each_kind_of_block_beside_its_editor_follows_typing_and_scrolling_and_opens_its_links()
    {
        (string folder, string readme) = Shop();
        MainWindow window = Ui.OpenFolder(folder, width: 1400, height: 900, languageServer: false);
        Assert.Null(window.OpenFile(readme));
        Ui.Settle();
        EditorGroup group = window.EditorArea.ActiveGroup;
        MarkdownPreview preview = Shown(group);
        Assert.True(group.Editor.IsEffectivelyVisible, "The README's editor went for its preview, which stands beside it");

        MarkdownText[] words = [.. preview.GetLogicalDescendants().OfType<MarkdownText>()];
        string[] headings = ["Shop", "Getting started", "Tasks", "Prices", "A quote", "Code"];
        string[] levels = [StyleClasses.MdHeading1, StyleClasses.MdHeading2, StyleClasses.MdHeading3, StyleClasses.MdHeading4, StyleClasses.MdHeading5, StyleClasses.MdHeading6];
        for (int level = 1; level <= 6; level++)
        {
            Assert.True(words.Any(w => w.Classes.Contains(levels[level - 1]) && w.Shown == headings[level - 1]),
                $"The preview draws no heading of level {level} saying '{headings[level - 1]}':\n{preview.Text}");
        }
        Assert.DoesNotContain("##", preview.Text, StringComparison.Ordinal);

        MarkdownText said = words.First(w => w.Shown.StartsWith("A shop with", StringComparison.Ordinal));
        Run[] runs = [.. said.Inlines!.OfType<Run>()];
        Assert.True(runs.Any(r => r.Text == "strong words" && r.FontWeight == FontWeight.Bold), "The strong words are not drawn bold");
        Assert.True(runs.Any(r => r.Text == "emphasis" && r.FontStyle == FontStyle.Italic), "The emphasis is not drawn in italics");
        Assert.True(runs.Any(r => r.Text == "code spans" && r.FontFamily == CodeEditor.CodeFont), "The code span is not drawn in the editor's font");

        Assert.True(preview.GetLogicalDescendants().OfType<StackPanel>().Any(l => l.Classes.Contains(StyleClasses.MdList)
            && l.GetLogicalDescendants().OfType<StackPanel>().Any(inner => inner.Classes.Contains(StyleClasses.MdList))), "The list inside a list is not drawn as one");
        Border[] tasks = [.. preview.GetLogicalDescendants().OfType<Border>().Where(b => b.Classes.Contains(StyleClasses.MdTask))];
        Assert.True(tasks.Length == 2 && tasks[0].Classes.Contains(StyleClasses.Done) && !tasks[1].Classes.Contains(StyleClasses.Done),
            $"The task list draws {tasks.Length} checks, done [{string.Join(", ", tasks.Select(t => t.Classes.Contains(StyleClasses.Done)))}], not one done and one to do");
        Assert.True(words.Any(w => w.Shown == "Ship the shop"), "A task's words still show its [ ] mark");

        Border[] cells = [.. preview.GetLogicalDescendants().OfType<Border>().Where(b => b.Classes.Contains(StyleClasses.MdCell))];
        Assert.True(cells.Length == 9 && cells.Take(3).All(c => c.Classes.Contains(StyleClasses.Head)), $"The table draws {cells.Length} cells, not its header's 3 and two rows' 6");
        Assert.Equal(TextAlignment.Center, Cell(cells, "fruit").TextAlignment);
        Assert.Equal(TextAlignment.Right, Cell(cells, "3.50").TextAlignment);
        Assert.Equal(TextAlignment.Left, Cell(cells, "Apple").TextAlignment);

        Assert.True(preview.GetLogicalDescendants().OfType<Border>().Any(b => b.Classes.Contains(StyleClasses.MdQuote)
            && b.GetLogicalDescendants().OfType<MarkdownText>().Any(t => t.Shown == "Shops sell things.")), "The block quote is not drawn as one");
        Assert.Contains(preview.GetLogicalDescendants().OfType<Border>(), b => b.Classes.Contains(StyleClasses.MdRule));

        ColouredCode[] code = [.. preview.GetLogicalDescendants().OfType<ColouredCode>()];
        Assert.True(code.Select(c => c.Language).SequenceEqual(["C#", "JSON", "Python"]), $"The fences are coloured as [{string.Join(", ", code.Select(c => c.Language))}], not C#, JSON and Python");
        IBrush keyword = Brush(window, TokenKeys.Syntax_Keyword);
        IBrush text = Brush(window, TokenKeys.Syntax_String);
        Ui.WaitFor(() => code[0].Runs.Any(r => r.Text == "class" && r.Foreground == keyword), "the C# fence's 'class' in the editor's keyword colour");
        Ui.WaitFor(() => code[1].Runs.Any(r => r.Text?.Contains("shop", StringComparison.Ordinal) == true && r.Foreground == text), "the JSON fence's string in the editor's string colour");
        Ui.WaitFor(() => code[2].Runs.Any(r => r.Text == "def" && r.Foreground == keyword), "the Python fence's 'def' in the editor's keyword colour");

        MarkdownPicture picture = Assert.Single(preview.GetLogicalDescendants().OfType<MarkdownPicture>());
        Assert.True(PathNames.Same(picture.File, PathNames.Canonical(Path.Combine(folder, "images", "inside.png"))), $"The picture drawn is {picture.File}, not the folder's own");
        Ui.WaitFor(() => picture.Shown is { PixelSize: { Width: 64, Height: 32 } }, "the folder's own picture read and drawn");
        MarkdownText elsewhere = words.First(w => w.Shown.StartsWith("From elsewhere", StringComparison.Ordinal));
        Assert.True(elsewhere.Shown.Contains("a secret", StringComparison.Ordinal) && elsewhere.Shown.Contains("a badge", StringComparison.Ordinal),
            $"The pictures from outside the folder are not their words: '{elsewhere.Shown}'");

        Uri website = new("https://example.com/shop");
        Ui.Click(said, said.PointOf(website));
        Assert.True(window.Browsed.LastOrDefault() == website, $"A click on the website's link opened [{string.Join(", ", window.Browsed)}]");

        Ui.Click(said, said.PointOf(new Uri("#prices", UriKind.Relative)));
        Control prices = preview.Heading("prices") ?? throw new Xunit.Sdk.XunitException("The Prices heading has no anchor 'prices'");
        Assert.True(Math.Abs(preview.Offset.Y - preview.TopOf(prices)) < 1,
            $"The link to #prices left the preview at {preview.Offset.Y:0}, not its heading's {preview.TopOf(prices):0}");
        CodeEditor editor = group.Editor;
        Assert.True(editor.Document.Snapshot.GetLineText(editor.LinesShown.First) == "#### Prices",
            $"The link to #prices left the editor's top line at '{editor.Document.Snapshot.GetLineText(editor.LinesShown.First)}', not its heading");

        int line = editor.Document.Snapshot.ToString().Split('\n').ToList().IndexOf("## Section 12");
        Scroll(editor, line);
        Assert.Equal(line, editor.LinesShown.First);
        Control twelve = preview.BlockAt(line) ?? throw new Xunit.Sdk.XunitException($"No block draws line {line}");
        Assert.True(Math.Abs(preview.Offset.Y - preview.TopOf(twelve)) < 1,
            $"With the editor's top at Section 12 the preview stands at {preview.Offset.Y:0}, not that heading's {preview.TopOf(twelve):0}");
        Scroll(editor, 0);
        Assert.Equal(0, preview.Offset.Y);

        Control[] before = [.. preview.Blocks];
        editor.Focus();
        Ui.PlaceAfter(editor, "inside.png)\n\n");
        // Typing's pause held open, so the heading and its line breaks come within it however slow the machine.
        using (preview.HoldTypingOpen())
        {
            window.KeyTextInput("## Typed heading");
            Ui.Press(window, "ENTER");
            Ui.Press(window, "ENTER");
        }
        Ui.Settle();
        Assert.True(preview.GetLogicalDescendants().OfType<MarkdownText>().Any(w => w.Classes.Contains(StyleClasses.MdHeading2) && w.Shown == "Typed heading"),
            $"The heading typed does not show in the preview:\n{preview.Text}");
        Control[] made = [.. preview.Blocks.Where(b => !before.Contains(b))];
        Assert.True(made.Length == 1 && before.All(preview.Blocks.Contains),
            $"A heading typed made {made.Length} blocks' controls and kept {before.Count(preview.Blocks.Contains)} of {before.Length}, not one and all");

        string docs = PathNames.Canonical(Path.Combine(folder, "docs"));
        Ui.Click(said, said.PointOf(new Uri("docs", UriKind.Relative)));
        Ui.WaitFor(() => window.ExplorerView.Selected is { IsExpanded: true, Path: { } chosen } && PathNames.Same(chosen, docs),
            "the docs folder's link to show that folder chosen and opened in the Explorer");
        Ui.Click(said, said.PointOf(new Uri("old", UriKind.Relative)));
        Assert.True(window.Status == WindowWords.PreviewLinkMissing("old").Shown && PathNames.Same(window.ExplorerView.Selected?.Path ?? "", docs),
            $"The link to a folder that is not there said '{window.Status}', not that it is missing, or chose {window.ExplorerView.Selected?.Path} in the Explorer");

        Ui.Click(said, said.PointOf(new Uri("docs/guide.md", UriKind.Relative)));
        Assert.True(PathNames.Same(window.EditorArea.Active?.Path ?? "", PathNames.Canonical(Path.Combine(folder, "docs", "guide.md"))),
            $"The guide's link opened {window.EditorArea.Active?.Path ?? "nothing"}");
        window.Close();
    }

    /// <summary>What is written deeper than a page reads is its words, and however deep a file goes the window stays.</summary>
    private void A_file_nested_past_what_a_page_reads_shows_the_rest_as_words_and_ends_nothing()
    {
        string folder = TestFolders.Create("markdown-deep-");
        string path = Path.Combine(folder, "deep.md");
        string quotes = new('>', 100_000);
        string lists = string.Concat(Enumerable.Repeat("- ", 100_000));
        string links = new string('[', 100_000) + "linked" + string.Concat(Enumerable.Repeat("](b)", 100_000));
        File.WriteAllText(path, $"{quotes} quoted\n\n{lists}listed\n\n{links}\n");
        MainWindow window = Ui.OpenFolder(folder, width: 1400, height: 900, languageServer: false);
        Assert.Null(window.OpenFile(PathNames.Canonical(path)));
        Ui.Settle();
        MarkdownPreview preview = Shown(window.EditorArea.ActiveGroup);
        foreach (string written in (string[])["quoted", "listed", "linked"])
        {
            Assert.Contains(written, preview.Text, StringComparison.Ordinal);
        }
        window.Close();
    }

    /// <summary>The README's layouts on its tab strip: its editor alone, as the preview kept off before there were layouts
    /// opens; both, pressed again turning them and once more turning them back; its preview alone, the keys going with it
    /// and going where a navigation takes the editor behind it; the next window opening on the layout left, the actions by
    /// their ids choosing as the buttons do; none offered for a C# file, which says the kinds they are for; and an SVG's
    /// the same three and keys, its own kept apart, its picture kept off before it had layouts its editor alone (#2761).</summary>
    private void A_READMEs_layouts_show_its_editor_its_preview_or_both_turn_the_split_and_open_as_last_left()
    {
        (string folder, string readme) = Shop();
        string state = TestFolders.Create("markdown-state-");
        File.WriteAllText(Path.Combine(state, "previews.json"), """{"version":1,"markdown":false,"svg":false,"html":true,"xaml":true}""");
        MainWindow window = Started(state, folder);
        Assert.Null(window.OpenFile(readme));
        Ui.Settle();
        EditorGroup group = window.EditorArea.ActiveGroup;
        ToggleButton Layout(string action) => Ui.Layout(group, action);
        Assert.True(group.Markdown is null && Layout(AppActions.EditorOnly).IsChecked == true,
            "The preview kept off before there were layouts did not open as the README's editor alone");

        Ui.Click(Layout(AppActions.EditorAndPreview));
        Shown(group);
        bool under = group.SideUnder;
        Ui.Click(Layout(AppActions.EditorAndPreview));
        Assert.True(group.SideUnder != under && Layout(AppActions.EditorAndPreview).IsChecked == true,
            $"Editor and Preview pressed again left the preview {(under ? "under" : "beside")} the editor");
        string turnBack = under ? "Preview Under the Editor" : "Preview Beside the Editor";
        Assert.True(ActionTips.Of(Layout(AppActions.EditorAndPreview)) == turnBack,
            $"With the split turned, Editor and Preview's tip says '{ActionTips.Of(Layout(AppActions.EditorAndPreview))}', not '{turnBack}'");

        group.Editor.Focus();
        Ui.Click(Layout(AppActions.PreviewOnly));
        MarkdownPreview preview = Shown(group);
        Control body = (Control)preview.Parent!;
        Assert.True(!group.Editor.IsEffectivelyVisible && Math.Abs(preview.Bounds.Width - body.Bounds.Width) < 1 && preview.IsKeyboardFocusWithin,
            $"Preview Only left the editor shown {group.Editor.IsEffectivelyVisible}, the preview {preview.Bounds.Width:0} wide of {body.Bounds.Width:0}, the keys in it {preview.IsKeyboardFocusWithin}");
        CodeEditor editor = group.Editor;
        int line = editor.Document.Snapshot.ToString().Split('\n').ToList().IndexOf("## Section 12");
        window.NavigateTo(readme, new TextPosition(line, 0));
        Ui.Settle();
        Control twelve = preview.BlockAt(line) ?? throw new Xunit.Sdk.XunitException($"Gone to Section 12, the preview alone draws no block of line {line}");
        Assert.True(Math.Abs(preview.Offset.Y - preview.TopOf(twelve)) < 1,
            $"Gone to Section 12, the preview alone stands at {preview.Offset.Y:0}, not that heading's {preview.TopOf(twelve):0}");
        Ui.Click(Layout(AppActions.EditorAndPreview));
        Assert.True(group.Editor.IsEffectivelyVisible && editor.LinesShown.First <= line && line <= editor.LinesShown.Last,
            $"Back beside the preview, the editor shows lines {editor.LinesShown.First} to {editor.LinesShown.Last}, not Section 12's {line}");

        // An SVG's picture kept off before it had layouts is its editor alone, an HTML page and a XAML preview kept on both.
        string picture = Path.Combine(folder, "mark.svg");
        File.WriteAllText(picture, """<svg xmlns="http://www.w3.org/2000/svg" width="8" height="8"/>""");
        Assert.Null(window.OpenFile(picture));
        Ui.Settle();
        EditorArea area = window.EditorArea;
        Assert.True(group.Svg is null && Layout(AppActions.EditorOnly).IsChecked == true && group.Editor.IsEffectivelyVisible,
            $"An SVG whose picture was kept off before it had layouts opened {(group.Svg is null ? "with no picture" : "with its picture")}, Editor Only "
                + $"{(Layout(AppActions.EditorOnly).IsChecked == true ? "pressed" : "not pressed")}: the update would bring back a picture the person had turned off");
        Assert.True(area.LayoutOf(PaneKind.Html).View == PaneView.Split && area.LayoutOf(PaneKind.Xaml).View == PaneView.Split,
            $"An HTML page and a XAML preview kept on before they had layouts open as {area.LayoutOf(PaneKind.Html).View} and {area.LayoutOf(PaneKind.Xaml).View}, not beside their editors as they were left");
        Ui.Click(Layout(AppActions.EditorAndPreview));
        SvgPreview drawn = group.Svg ?? throw new Xunit.Sdk.XunitException("Editor and Preview showed no picture beside the SVG");
        Assert.True(group.Editor.IsEffectivelyVisible && drawn.IsEffectivelyVisible && group.SideUnder == under && Layout(AppActions.EditorAndPreview).IsChecked == true,
            $"Editor and Preview on the SVG left its editor shown {group.Editor.IsEffectivelyVisible}, its picture {drawn.IsEffectivelyVisible}, "
                + $"{(group.SideUnder ? "under" : "beside")} the editor, where the README's turn of its own split is the README's alone");
        Ui.Click(Layout(AppActions.EditorAndPreview));
        Assert.True(group.SideUnder != under && ActionTips.Of(Layout(AppActions.EditorAndPreview)) == turnBack,
            $"Editor and Preview pressed again left the SVG's picture {(under ? "under" : "beside")} the editor, its tip '{ActionTips.Of(Layout(AppActions.EditorAndPreview))}'");
        group.Editor.Focus();
        Ui.Click(Layout(AppActions.PreviewOnly));
        Assert.True(!group.Editor.IsEffectivelyVisible && Math.Abs(drawn.Bounds.Width - body.Bounds.Width) < 1 && drawn.IsKeyboardFocusWithin,
            $"Preview Only left the SVG's editor shown {group.Editor.IsEffectivelyVisible}, its picture {drawn.Bounds.Width:0} wide of {body.Bounds.Width:0}, the keys in it {drawn.IsKeyboardFocusWithin}");
        Assert.True(area.LayoutOf(PaneKind.Markdown).View == PaneView.Split, $"The SVG's layouts left the README's as {area.LayoutOf(PaneKind.Markdown).View}, where each kind keeps its own");

        Assert.Null(window.OpenFile(readme));
        Ui.Settle();
        Ui.Click(Layout(AppActions.PreviewOnly));
        window.Close();
        Ui.Settle();

        window = Started(state, folder);
        Assert.Null(window.OpenFile(readme));
        Ui.Settle();
        group = window.EditorArea.ActiveGroup;
        Assert.True(Layout(AppActions.PreviewOnly).IsChecked == true && !group.Editor.IsEffectivelyVisible && Shown(group).IsEffectivelyVisible,
            "The next window did not open the README as its preview alone, as the last was left");
        Assert.True(window.Perform(AppActions.EditorAndPreview), "Editor and Preview did not run by its id, as its keys run it");
        Ui.Settle();
        Assert.True(group.Editor.IsEffectivelyVisible && group.SideUnder != under && Layout(AppActions.EditorAndPreview).IsChecked == true,
            "The next window's Editor and Preview did not show both, turned as the last window left them");
        Assert.True(window.Perform(AppActions.EditorAndPreview));
        Ui.Settle();
        Assert.True(group.SideUnder == under, "Editor and Preview pressed once more did not turn the split back to as the group's shape stands it");
        Shown(group).Focus();
        Ui.Click(Layout(AppActions.EditorOnly));
        Assert.True(group.Markdown is null && group.Editor.IsKeyboardFocusWithin, "Editor Only left the preview shown, or the keys out of the editor");

        Assert.Null(window.OpenFile(Path.Combine(folder, "Program.cs")));
        Ui.Settle();
        Assert.True(!Layout(AppActions.PreviewOnly).IsEffectivelyVisible && !window.Perform(AppActions.PreviewOnly),
            "A C# file's tab strip offers the README's layouts, or Preview Only ran on it");
        // One pattern says which kinds a preview's action takes: a layout every kind with a preview, a kind's own toggle its kind.
        Assert.Equal("The preview is for Markdown files, SVG files, HTML files and the XAML of an Avalonia, WPF or .NET MAUI project",
            window.Actions.WhyNot(AppActions.PreviewOnly, window.Actions.Context())?.English);
        Assert.Equal("The preview is for SVG files", window.Actions.WhyNot(AppActions.SvgPreview, window.Actions.Context())?.English);

        // The SVG opens as the last window left it; its layouts choose by their ids, and View, SVG Preview turns it off and on.
        Assert.Null(window.OpenFile(Path.Combine(folder, "mark.svg")));
        Ui.Settle();
        Assert.True(Layout(AppActions.PreviewOnly).IsChecked == true && !group.Editor.IsEffectivelyVisible && group.Svg is { IsEffectivelyVisible: true },
            "The next window did not open the SVG as its picture alone, as the last was left");
        Assert.True(window.Perform(AppActions.EditorOnly), "Editor Only did not run on the SVG by its id");
        Ui.Settle();
        Assert.True(group.Svg is null && group.Editor.IsEffectivelyVisible && Layout(AppActions.EditorOnly).IsChecked == true && window.EditorArea.LayoutOf(PaneKind.Markdown).View == PaneView.Editor,
            $"Editor Only left the SVG's picture shown, or its editor hidden; the README's layout is {window.EditorArea.LayoutOf(PaneKind.Markdown).View}");
        Assert.True(window.Perform(AppActions.SvgPreview), "View, SVG Preview did not run on the SVG");
        Ui.Settle();
        Assert.True(group.Svg is { IsEffectivelyVisible: true } && group.Editor.IsEffectivelyVisible && group.SideUnder != under && Layout(AppActions.EditorAndPreview).IsChecked == true,
            "SVG Preview did not show the picture with its editor, turned as the last window left them");

        // The keys the VS Code keymap gives a Markdown file's preview are every preview's, its toggle's and Preview Only's.
        Passenger.App.Settings.AppSettings settings = window.Settings;
        window.ApplySettings(settings with { Keymap = KeymapPreset.VSCode });
        try
        {
            group.Editor.Focus();
            Ui.Run(window, AppActions.MarkdownPreview);
            Assert.True(group.Svg is null && window.EditorArea.LayoutOf(PaneKind.Markdown).View == PaneView.Editor,
                $"On an SVG, the Markdown preview's keys left its picture shown, or turned the README's preview to {window.EditorArea.LayoutOf(PaneKind.Markdown).View}: {window.Status}");
            Ui.Run(window, AppActions.PreviewOnly);
            Assert.True(group.Svg is { IsEffectivelyVisible: true } && !group.Editor.IsEffectivelyVisible, $"On an SVG, Preview Only's keys did not show its picture alone: {window.Status}");
        }
        finally
        {
            window.ApplySettings(settings);
        }
        window.Close();
    }

    /// <summary>A window on the folder that keeps its layout and settings in <paramref name="state"/>, as the person's does.</summary>
    private static MainWindow Started(string state, string folder)
    {
        MainWindow window = new() { Width = 1400, Height = 900, StateFolder = state, StartsLanguageServer = false };
        window.Show();
        window.KeepLayout();
        window.KeepSettings();
        window.OpenFolder(folder);
        Ui.Settle();
        return window;
    }

    private void A_READMEs_headings_nest_by_level_in_Structure_and_File_Structure_follow_its_typing_and_go_to_their_lines()
    {
        (string folder, string readme) = Shop();
        MainWindow window = Ui.OpenFolder(folder, width: 1400, height: 900, languageServer: false);
        Assert.Null(window.OpenFile(readme));
        Ui.Settle();
        Ui.Run(window, AppActions.ShowStructure);
        StructureView structure = window.StructureView;
        Ui.WaitFor(() => structure.Rows.Any(r => r.Name == "Section 40"), () => $"the README's headings in Structure: {Listed(structure.Rows)} ({structure.Said})");
        (string, int)[] nested = [("Shop", 0), ("Getting started", 1), ("Tasks", 2), ("Prices", 3), ("A quote", 4), ("Code", 5), ("Section 1", 1)];
        Assert.Equal(nested, structure.Rows.Take(7).Select(r => (r.Name, r.Depth)));
        Assert.Equal(46, structure.Rows.Count);

        CodeEditor editor = window.EditorArea.CodeEditor;
        // Escape gives the keys back to the editor from the Structure window, which took them.
        Ui.Press(window, "ESCAPE");
        Assert.True(editor.IsKeyboardFocusWithin, "Escape in the Structure window left the keys away from the README's editor");
        Ui.PlaceAfter(editor, "- [ ] Ship the shop\n\n");
        window.KeyTextInput("### Shipping");
        Ui.Press(window, "ENTER");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => structure.Rows.Any(r => r.Name == "Shipping"), () => $"Structure to follow the heading typed: {Listed(structure.Rows)}");
        Assert.Equal([("Tasks", 2), ("Shipping", 2), ("Prices", 3)], structure.Rows.Skip(2).Take(3).Select(r => (r.Name, r.Depth)));

        ListBox list = structure.GetVisualDescendants().OfType<ListBox>().First();
        Ui.Click(Ui.Row(list, structure.Rows.First(r => r.Name == "A quote")));
        Ui.WaitFor(() => editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line) == "##### A quote",
            () => $"the heading's row to go to its line, not to '{editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line)}'");

        Ui.Run(window, AppActions.FileStructure);
        SymbolPopup popup = window.Popup as SymbolPopup
            ?? throw new Xunit.Sdk.XunitException($"File Structure on the README opened {window.Popup?.GetType().Name ?? "nothing"}; the status bar said: {window.Status}");
        Ui.WaitFor(() => popup.IsSettled && popup.Rows.Any(r => r.Name == "Section 12"), () => $"the README's headings in File Structure: {Listed(popup.Rows)}");
        window.KeyTextInput("Section 12");
        Ui.WaitFor(() => popup.IsSettled && popup.Rows.Any() && popup.Rows[^1].Name == "Section 12", () => $"File Structure filtered to Section 12, not [{Listed(popup.Rows)}]");
        if (popup.Selected?.Name == "Shop")
        {
            // The heading it is under comes first, for where the match is.
            Ui.Press(window, "DOWN");
        }
        Assert.Equal("Section 12", popup.Selected?.Name);
        Ui.Press(window, "ENTER");
        Assert.Equal("## Section 12", editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line));
        window.Close();

        static string Listed(IEnumerable<SymbolRow> rows) => string.Join(", ", rows.Select(r => $"{new string(' ', r.Depth)}{r.Name}"));
    }

    /// <summary>A pause in typing in a 600 KB changelog reads again only the lines around what was typed, which the preview
    /// shows, and leaves every other block as it was read: a long file costs a pause what the short block typed in does.</summary>
    private void A_typing_pause_in_a_long_file_reads_again_only_the_lines_around_what_was_typed()
    {
        string folder = TestFolders.Create("markdown-typed-");
        File.WriteAllText(Path.Combine(folder, "LONG.md"), Changelog(600_000));
        MainWindow window = Ui.OpenFolder(folder, width: 1200, height: 800, languageServer: false);
        // The preview shows beside a Markdown file unless turned off.
        Assert.Null(window.OpenFile("LONG.md"));
        Ui.Settle();
        EditorGroup group = window.EditorArea.ActiveGroup;
        MarkdownPreview preview = Shown(group);
        CodeEditor editor = group.Editor;
        string[] lines = editor.Document.Snapshot.ToString().Split('\n');
        Assert.True(preview.LinesRead == lines.Length, $"The preview's first read made {preview.LinesRead} of the file's {lines.Length} lines strings");

        int line = Array.FindIndex(lines, l => l.StartsWith("## [5.0.0]", StringComparison.Ordinal));
        Scroll(editor, line);
        editor.Focus();
        Ui.PlaceAfter(editor, "## [5.0.0] - 2026-01-");
        window.KeyTextInput("typed ");
        Ui.Settle();

        Control heading = preview.BlockAt(line) ?? throw new Xunit.Sdk.XunitException($"No block draws line {line}");
        Assert.True(heading.GetLogicalDescendants().Prepend(heading).OfType<MarkdownText>().Any(t => t.Shown.StartsWith("[5.0.0] - 2026-01-typed ", StringComparison.Ordinal)),
            $"The heading typed in does not show what was typed:\n{preview.Text}");
        Assert.True(preview.LinesRead < 50,
            $"A pause in typing in one heading of a {lines.Length}-line file read {preview.LinesRead} lines again, so a long file costs every pause its whole text");
        window.Close();
    }

    private void A_folder_with_no_kept_tabs_opens_its_top_README_in_preview_behind_Explorer()
    {
        foreach ((string name, string expected) in (ReadOnlySpan<(string, string)>)[("README.md", "Upper MD"), ("readme.md", "Lower MD"), ("README", "Extensionless")])
        {
            Check(name, expected);
        }

        string solutionFolder = TestFolders.Create("readme-slnx-");
        string slnx = Path.Combine(solutionFolder, "App.slnx");
        File.WriteAllText(slnx, "<Solution />\n");
        File.WriteAllText(Path.Combine(solutionFolder, "README.md"), "# Solution Readme\n");
        MainWindow slnWindow = Ui.OpenFolder(slnx, width: 1400, height: 900, languageServer: false);
        Ui.Settle();
        MarkdownPreview slnPreview = Shown(slnWindow.EditorArea.ActiveGroup);
        Assert.True(!slnWindow.EditorArea.ActiveGroup.Editor.IsEffectivelyVisible && slnPreview.IsEffectivelyVisible
            && slnWindow.ExplorerView.IsKeyboardFocusWithin, "Opening a solution did not show its README in preview behind Explorer");
        Assert.Contains("Solution Readme", slnPreview.Text, StringComparison.Ordinal);
        slnWindow.Close();
        Ui.Settle();

        string empty = TestFolders.Create("readme-none-");
        File.WriteAllText(Path.Combine(empty, "Program.cs"), "class Program { }\n");
        MainWindow noReadme = Ui.OpenFolder(empty, width: 1400, height: 900, languageServer: false);
        Ui.Settle();
        Assert.Empty(noReadme.EditorArea.Documents);
        noReadme.Close();
        Ui.Settle();

        // A file opened as the folder opens is what the person sees, whichever is read first.
        string busy = TestFolders.Create("readme-busy-");
        File.WriteAllText(Path.Combine(busy, "README.md"), "# Busy\n");
        string program = Path.Combine(busy, "Program.cs");
        File.WriteAllText(program, "class Program { }\n");
        MainWindow opening = Ui.OpenFolder(empty, width: 1400, height: 900, languageServer: false);
        PassengerApp.OpenProject(busy, OpenTarget.ThisWindow, opening, into => into.OpenFile(program));
        Ui.Settle();
        Assert.Equal(PathNames.Canonical(program), Assert.Single(opening.EditorArea.Documents).Path);
        opening.Close();
        Ui.Settle();

        // A link leading out of the folder is not followed for a person who asked for nothing.
        if (!OperatingSystem.IsWindows())
        {
            string linked = TestFolders.Create("readme-linked-");
            File.CreateSymbolicLink(Path.Combine(linked, "README.md"), Path.Combine(busy, "README.md"));
            MainWindow outside = Ui.OpenFolder(linked, width: 1400, height: 900, languageServer: false);
            Assert.Empty(outside.EditorArea.Documents);
            outside.Close();
            Ui.Settle();
        }

        void Check(string name, string expected)
        {
            string folder = TestFolders.Create("readme-open-");
            string path = Path.Combine(folder, name);
            File.WriteAllText(path, $"# {expected}\n\nWelcome.\n");
            MainWindow window = Ui.OpenFolder(folder, width: 1400, height: 900, languageServer: false);
            Ui.Settle();
            EditorGroup group = window.EditorArea.ActiveGroup;
            MarkdownPreview preview = Shown(group);
            Assert.True(!group.Editor.IsEffectivelyVisible && preview.IsEffectivelyVisible,
                $"Opening a folder with {name} left Editor={group.Editor.IsEffectivelyVisible}, Preview={preview.IsEffectivelyVisible}");
            Assert.Contains(expected, preview.Text, StringComparison.Ordinal);
            Assert.True(window.ExplorerView.IsKeyboardFocusWithin,
                $"Startup README stole focus from ExplorerView for {name}");
            Assert.Equal(PaneView.Split, window.EditorArea.LayoutOf(PaneKind.Markdown).View);
            window.Close();
            Ui.Settle();
        }
    }

    private void Closing_the_startup_README_keeps_it_closed_on_reopen_while_another_folder_opens_its_own()
    {
        string state = TestFolders.Create("readme-state-");
        string first = TestFolders.Create("readme-first-");
        string second = TestFolders.Create("readme-second-");
        File.WriteAllText(Path.Combine(first, "README.md"), "# First\n");
        File.WriteAllText(Path.Combine(second, "README.md"), "# Second\n");

        MainWindow window = Started(state, first);
        Passenger.App.Workspace.OpenDocument doc = Assert.Single(window.EditorArea.Documents);
        window.Close();
        Ui.Settle();

        // The tab is the folder's own from then on, and is still there to be read.
        window = Started(state, first);
        doc = Assert.Single(window.EditorArea.Documents);
        Assert.True(Shown(window.EditorArea.ActiveGroup).IsEffectivelyVisible && !window.EditorArea.ActiveGroup.Editor.IsEffectivelyVisible,
            "The README a folder opened on came back beside its Markdown at the folder's next opening");
        Assert.Null(window.EditorArea.Open(doc.Path, focus: true, behind: true));
        Ui.Settle();
        Assert.True(Shown(window.EditorArea.ActiveGroup).IsEffectivelyVisible && !window.EditorArea.ActiveGroup.Editor.IsEffectivelyVisible,
            "A README being read turned into its editor as something opened it behind, unasked by the person");
        Assert.Null(window.OpenFile(doc.Path));
        Ui.Settle();
        Assert.True(window.EditorArea.ActiveGroup.Editor.IsEffectivelyVisible, "A README opened by hand, as to edit it, stayed in its preview alone");
        Assert.True(window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, doc));
        Ui.Settle();
        window.Close();
        Ui.Settle();

        window = Started(state, first);
        Assert.Empty(window.EditorArea.Documents);

        window.OpenFolder(second);
        Ui.Settle();
        MarkdownPreview preview = Shown(window.EditorArea.ActiveGroup);
        Assert.Contains("Second", preview.Text, StringComparison.Ordinal);
        window.Close();
        Ui.Settle();
    }

    private void An_agents_window_and_ShowReadmeOnOpen_off_open_no_startup_README()
    {
        string folder = TestFolders.Create("readme-agent-");
        File.WriteAllText(Path.Combine(folder, "README.md"), "# Agent\n");

        MainWindow agent = new() { Width = 1400, Height = 900, AgentsOwn = true, StartsLanguageServer = false };
        agent.Show();
        agent.OpenFolder(folder);
        Ui.Settle();
        Assert.Empty(agent.EditorArea.Documents);
        agent.Close();
        Ui.Settle();

        string state = TestFolders.Create("readme-off-state-");
        MainWindow person = Started(state, folder);
        person.ApplySettings(person.Settings with { ShowReadmeOnOpen = false });
        Assert.True(person.EditorArea.CloseTab(person.EditorArea.ActiveGroup, Assert.Single(person.EditorArea.Documents)));
        Ui.Settle();
        person.Close();
        Ui.Settle();

        List<Passenger.App.Settings.Setting> declared = [.. Passenger.App.Settings.Declared.Every];
        int reopenAt = declared.IndexOf(Passenger.App.Settings.Declared.ReopenProjectsOnStartup);
        Assert.Equal(reopenAt + 1, declared.IndexOf(Passenger.App.Settings.Declared.ShowReadmeOnOpen));

        string other = TestFolders.Create("readme-other-");
        File.WriteAllText(Path.Combine(other, "README.md"), "# Other\n");
        person = Started(state, other);
        Assert.Empty(person.EditorArea.Documents);
        person.Close();
        Ui.Settle();
    }

    /// <summary>A paragraph of 1,600 code spans (a rule's, a changelog's) shows at a few times what one of 400 allocates on
    /// the window's thread, as its words are four times as many: each span added to a block already on its way to the page
    /// had the block's whole text read again, sixteen times the cost for four times the spans. A file shown before them
    /// takes what a first preview makes once.</summary>
    private void A_paragraph_of_many_code_spans_is_drawn_at_the_cost_of_its_words_not_their_square()
    {
        string folder = TestFolders.Create("markdown-spans-");
        File.WriteAllText(Path.Combine(folder, "FIRST.md"), "# First\n\nA line.\n");
        File.WriteAllText(Path.Combine(folder, "FEW.md"), "# Few\n\n" + Spans(400) + "\n");
        File.WriteAllText(Path.Combine(folder, "MANY.md"), "# Many\n\n" + Spans(1600) + "\n");
        MainWindow window = Ui.OpenFolder(folder, width: 1200, height: 800, languageServer: false);
        Drawn("FIRST.md", "A line.");
        long few = Drawn("FEW.md", "code399");
        long many = Drawn("MANY.md", "code1599");
        TestContext.Current.TestOutputHelper?.WriteLine($"A paragraph of 400 code spans allocated {few / 1024} KB on the window's thread to show, one of 1,600 {many / 1024} KB");
        Assert.True(many < few * 8,
            $"A paragraph of 1,600 code spans allocated {many / 1024} KB on the window's thread to show, against {few / 1024} KB for one of 400: each span read the block's whole text again");
        window.Close();

        static string Spans(int count) => string.Concat(Enumerable.Range(0, count).Select(i => $"word{i} `code{i}` "));

        long Drawn(string name, string last)
        {
            Ui.Settle();
            long before = GC.GetAllocatedBytesForCurrentThread();
            Assert.Null(window.OpenFile(name));
            Ui.Settle();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Contains(last, Shown(window.EditorArea.ActiveGroup).Text, StringComparison.Ordinal);
            return allocated;
        }
    }

    /// <summary>A file of 15,000-character paragraphs and list items (a file of rules) costs a wheel step of its preview, in
    /// the worst of a long scroll, about what one of 1,500-character ones does, and a key typed in the middle of one about
    /// what a key in a short one costs, each on the window's thread: a long paragraph is laid out by the lines in sight and
    /// what an edit reached, never whole as any of it comes into sight or changes (#2843).</summary>
    private void A_wheel_step_and_a_key_cost_a_file_of_long_paragraphs_what_they_cost_one_of_short_ones()
    {
        string folder = TestFolders.Create("markdown-long-");
        File.WriteAllText(Path.Combine(folder, "SHORT.md"), Rules(1_500, 200_000));
        File.WriteAllText(Path.Combine(folder, "LONG.md"), Rules(15_000, 200_000));
        MainWindow window = Ui.OpenFolder(folder, width: 1400, height: 900, languageServer: false);
        (long shortStep, long shortKey) = Costs("SHORT.md");
        (long longStep, long longKey) = Costs("LONG.md");
        TestContext.Current.TestOutputHelper?.WriteLine($"The worst wheel step allocated {shortStep / 1024} KB on the window's thread over paragraphs of 1,500 "
            + $"characters, {longStep / 1024} KB over ones of 15,000; a key {shortKey / 1024} KB and {longKey / 1024} KB");
        Assert.True(longStep <= (shortStep * 3 / 2) + (256 * 1024),
            $"The worst wheel step over paragraphs of 15,000 characters allocated {longStep / 1024} KB on the window's thread, against {shortStep / 1024} KB "
            + "over ones of 1,500: a long paragraph is laid out whole as any of it comes into sight, a frame a person feels");
        Assert.True(longKey <= (shortKey * 3 / 2) + (256 * 1024),
            $"A key typed in a paragraph of 15,000 characters allocated {longKey / 1024} KB on the window's thread, against {shortKey / 1024} KB in one of 1,500: "
            + "the preview lays the whole paragraph out again at each typing pause");
        window.Close();

        // The worst wheel step of a long scroll, and the least of three keys typed in a paragraph in sight.
        (long Step, long Key) Costs(string name)
        {
            Assert.Null(window.OpenFile(name));
            Ui.Settle();
            EditorGroup group = window.EditorArea.ActiveGroup;
            MarkdownPreview preview = Shown(group);
            Point over = Ui.Centre(preview, window);
            long worst = 0;
            for (int step = 0; step < 150; step++)
            {
                GC.Collect(1, GCCollectionMode.Forced, blocking: true);
                GC.WaitForPendingFinalizers();
                long before = GC.GetAllocatedBytesForCurrentThread();
                window.MouseWheel(over, new Vector(0, -1));
                Ui.Settle();
                worst = Math.Max(worst, GC.GetAllocatedBytesForCurrentThread() - before);
            }
            Assert.True(preview.Offset.Y > 0, $"150 wheel steps over the preview of {name} left it at its top");
            CodeEditor editor = group.Editor;
            int line = editor.LinesShown.First + ((editor.LinesShown.Last - editor.LinesShown.First) / 2);
            TextSnapshot text = editor.Document.Snapshot;
            while (text.GetLineText(line).Length < 40)
            {
                line++;
            }
            editor.Focus();
            editor.Selections = SelectionSet.Single(text.GetLineStart(line) + 20);
            Ui.Settle();
            long key = long.MaxValue;
            for (int typed = 0; typed < 3; typed++)
            {
                GC.Collect(1, GCCollectionMode.Forced, blocking: true);
                GC.WaitForPendingFinalizers();
                long before = GC.GetAllocatedBytesForCurrentThread();
                window.KeyTextInput("x");
                Ui.Settle();
                key = Math.Min(key, GC.GetAllocatedBytesForCurrentThread() - before);
            }
            Assert.Contains("xxx", preview.Text, StringComparison.Ordinal);
            return (worst, key);
        }
    }

    /// <summary>A long paragraph drawn in parts of its lines selects across them as it did whole: a drag from one part into
    /// the next, a Shift click in the next and Select All in one, each copied whole, Select All every word of it, those of
    /// parts not laid out too; and a screen reader reads it as one text, whole, with its words and lines, while only some
    /// of its parts are laid out, no part read on its own (#2843).</summary>
    private void A_long_paragraph_selects_copies_and_reads_whole_across_the_parts_of_its_lines()
    {
        string folder = TestFolders.Create("markdown-long-");
        File.WriteAllText(Path.Combine(folder, "LONG.md"), Rules(15_000, 40_000));
        MainWindow window = Ui.OpenFolder(folder, width: 1400, height: 900, languageServer: false);
        Assert.Null(window.OpenFile("LONG.md"));
        Ui.Settle();
        MarkdownPreview shown = Shown(window.EditorArea.ActiveGroup);
        Rect sight = new(shown.TranslatePoint(default, window)!.Value, shown.Bounds.Size);
        bool InSight(Control part) => sight.Contains(new Rect(part.TranslatePoint(default, window)!.Value, part.Bounds.Size));
        LongMarkdownText rule = shown.GetLogicalDescendants().OfType<LongMarkdownText>().FirstOrDefault(r => r.Parts.Count >= 2 && InSight(r.Parts[0]) && InSight(r.Parts[1]))
            ?? throw new Xunit.Sdk.XunitException("No long paragraph shows two parts of its lines in sight at the preview's top");
        MarkdownLines first = rule.Parts[0], second = rule.Parts[1];
        // On a word's letters, as the words take a press only where they are drawn.
        Point middleOfFirst = OnWord(first), middleOfSecond = OnWord(second);

        Ui.Drag(window, first.TranslatePoint(new Point(1, first.Bounds.Height / 2), window)!.Value, second.TranslatePoint(middleOfSecond, window)!.Value);
        Assert.True(first.IsKeyboardFocusWithin, "A press on a long paragraph's lines left the keys elsewhere");
        string dragged = Copied();
        Assert.True(Across(dragged), $"A drag from a long paragraph's first part of lines into its second copied '{dragged}', not the words between across both");

        Ui.Click(first, middleOfFirst);
        Ui.Click(second, middleOfSecond, RawInputModifiers.Shift);
        string extended = Copied();
        Assert.True(Across(extended), $"A Shift click in a long paragraph's second part of lines after a click in its first copied '{extended}', not the words between");

        Ui.Press(window, Ui.Shortcut(EditorActions.SelectAll));
        string whole = Copied();
        Assert.True(rule.Parts.Sum(p => p.Shown.Length) < rule.Shown.Length && whole == rule.Shown,
            $"Select All in a long paragraph copied {whole.Length} of its {rule.Shown.Length} characters, where it selects the paragraph whole, as it did before it was drawn in parts");

        AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(rule);
        AccessibleText read = rule.AccessibleText;
        int far = rule.Shown.LastIndexOf("Rule ", StringComparison.Ordinal);
        Assert.True(peer.GetAutomationControlType() == AutomationControlType.Document && read.Read(0, read.Length) == rule.Shown
            && read.LineCount == 1 && read.Line(0).Length == rule.Shown.Length && read.Read(read.WordAt(far)) == "Rule ",
            $"A screen reader reads the long paragraph as a {peer.GetAutomationControlType()} of {read.Length} characters in {read.LineCount} lines, its last rule's first word "
            + $"'{read.Read(read.WordAt(far))}', where it reads its {rule.Shown.Length} characters whole, one line, word by word, of only {rule.Parts.Count} parts laid out");
        Assert.True(rule.Parts.All(p => ControlAutomationPeer.CreatePeerForElement(p) is { } part && !part.IsControlElement() && !part.IsContentElement()),
            "A part of a long paragraph's lines reads to a screen reader on its own, beside the paragraph read whole");
        window.Close();

        static Point OnWord(MarkdownLines lines) =>
            lines.TextLayout.HitTestTextPosition(lines.Shown.IndexOf("holds", lines.Shown.Length / 2, StringComparison.Ordinal) + 2).Center;

        string Copied()
        {
            Ui.Press(window, Ui.Shortcut(EditorActions.Copy));
            return Ui.Await(ClipboardText.ReadAsync(window), "the clipboard's words") ?? "";
        }

        // Words from the end of the first part into the start of the second, as one stretch of the paragraph.
        bool Across(string copied) => rule.Shown.Contains(copied, StringComparison.Ordinal)
            && copied.Contains(first.Shown[^30..], StringComparison.Ordinal) && copied.Contains(second.Shown[..30], StringComparison.Ordinal);
    }

    /// <summary>Rules as a long file of them is written: each part a heading, a paragraph and a list of two items, each
    /// paragraph and item about <paramref name="length"/> characters of sentences with strong words, code and links in them,
    /// in lines of about a hundred characters, about <paramref name="size"/> characters in all.</summary>
    private static string Rules(int length, int size)
    {
        StringBuilder text = new("# Rules\n\n");
        int sentence = 0;
        for (int part = 1; text.Length < size; part++)
        {
            text.Append($"## Part {part}\n\n");
            Words("");
            Words("- ");
            Words("- ");
        }
        return text.ToString();

        void Words(string mark)
        {
            int line = 0;
            text.Append(mark);
            for (int written = 0; written < length; sentence++)
            {
                string said = $"Rule {sentence} holds **every program** the IDE starts to `ChildProcesses`, as [the rules](https://example.com/{sentence}) say. ";
                if (line + said.Length > 100)
                {
                    text.Append('\n').Append(' ', mark.Length);
                    line = 0;
                }
                text.Append(said);
                line += said.Length;
                written += said.Length;
            }
            text.Append("\n\n");
        }
    }

    /// <summary>A changelog of about a size, as a long project's grows: each version a heading, its fixes in a list, and now
    /// and then a fence of code and a table.</summary>
    private static string Changelog(int size)
    {
        StringBuilder text = new("# Changelog\n\n");
        for (int version = 999; text.Length < size; version--)
        {
            text.Append($"## [{version / 100}.{version / 10 % 10}.{version % 10}] - 2026-01-{(version % 28) + 1:00}\n\n### Fixed\n\n");
            for (int item = 0; item < 5; item++)
            {
                int issue = (version * 10) + item;
                text.Append($"- Fixed issue #{issue} where the **widget** would sometimes not render on `resize` ([#{issue}](https://example.com/pull/{issue}))\n");
            }
            if (version % 10 == 0)
            {
                text.Append("\n```csharp\npublic sealed class Widget\n{\n    public void Resize(int width) => Width = width;\n}\n```\n\n| Platform | Fixed |\n| :--- | ---: |\n| Desktop | yes |\n| Phone | yes |\n");
            }
            text.Append('\n');
        }
        return text.ToString();
    }

    /// <summary>The preview beside a group's editor, which must be shown.</summary>
    private static MarkdownPreview Shown(EditorGroup group)
    {
        MarkdownPreview? preview = group.Markdown;
        Assert.True(preview is { IsEffectivelyVisible: true }, $"{group.Active?.Name ?? "The group"} shows no preview beside its editor");
        Assert.True(preview!.Document == group.Active, $"The preview shows {preview.Document?.Name ?? "nothing"}, not {group.Active?.Name}");
        return preview;
    }

    private static MarkdownText Cell(Border[] cells, string words) =>
        cells.Select(c => c.Child).OfType<MarkdownText>().FirstOrDefault(t => t.Shown == words)
        ?? throw new Xunit.Sdk.XunitException($"No cell says '{words}'");

    private static IBrush Brush(MainWindow window, string key) =>
        window.TryFindResource(key, window.ActualThemeVariant, out object? found) && found is IBrush brush ? brush : throw new Xunit.Sdk.XunitException($"No {key} brush");

    /// <summary>The editor scrolled so a line (from zero) is its top one, as its scrollbar would.</summary>
    private static void Scroll(CodeEditor editor, int line)
    {
        int offset = editor.Document.Snapshot.GetLineStart(line);
        editor.ScrollTo(new Vector(0, editor.PointOf(offset).Y + editor.ScrollOffset.Y));
        Ui.Settle();
    }
}
