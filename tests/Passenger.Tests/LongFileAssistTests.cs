using System.Text;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>The language server's help in a file of 20,000 lines costs a key what the key changed, never the file: its
/// colours, squiggles, hints and completion as you type, held to what the UI thread allocates and what reaches the server;
/// each test lazily builds a lean project holding only the files it measures.</summary>
[Collection(ProcessAlone.Name)]
public sealed class LongFileAssistTests : IClassFixture<LongFileAssistTests.Project>
{
    private readonly Project project;

    public LongFileAssistTests(Project project) => this.project = project;

    /// <summary>Opening a 20,000-line file sends its text to the language server off the UI thread, a dot typed at once
    /// follows it, and completion after a dot opens without parsing the file again.</summary>
    [AvaloniaFact]
    public void A_file_of_twenty_thousand_lines_opens_off_the_windows_thread_and_completes_without_reparsing()
    {
        LongFileSources.LeanProject slice = project.Create("open", ("Brief.cs", LongFileSources.Brief), ("Dotted.cs", LongFileSources.Dotted));
        MainWindow window = Flow.Step("a file of twenty thousand lines goes to its language server off the window's thread, and a key typed at once follows it",
            () => A_file_of_twenty_thousand_lines_goes_to_its_language_server_off_the_windows_thread_and_a_key_typed_at_once_follows_it(slice));
        try
        {
            LongFileSources.ResetWindow(window);
            Flow.Step("typing a dot in a file of twenty thousand lines opens completion without parsing the file again",
                () => Typing_a_dot_in_a_file_of_twenty_thousand_lines_opens_completion_without_parsing_the_file_again(slice, window));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Squiggles and server colours in a 20,000-line file stay on their words at a key's cost, and scrolling the
    /// Structure window over 4,000 members reuses its rows.</summary>
    [AvaloniaFact]
    public void Squiggles_colours_and_structure_in_a_file_of_twenty_thousand_lines_cost_only_what_changed()
    {
        LongFileSources.LeanProject slice = project.Create("tokens", ("Long.cs", LongFileSources.Long), ("Calls.cs", LongFileSources.Calls));
        MainWindow window = slice.Open(null);
        try
        {
            Flow.Step("squiggles and colours in a file of twenty thousand lines stay on their words, and a key reads and decodes only what it changed",
                () => Squiggles_and_colours_in_a_file_of_twenty_thousand_lines_stay_on_their_words_and_a_key_reads_and_decodes_only_what_it_changed(slice, window));
            LongFileSources.ResetWindow(window);
            Flow.Step("a scroll step down the structure of four thousand members hands the rows other members, never making one again",
                () => A_scroll_step_down_the_structure_of_four_thousand_members_hands_the_rows_other_members_never_making_one_again(slice, window));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A key typed above four thousand calls, a parameter's name hint before each argument, costs the UI
    /// thread about what it does above sixty (a screen of them, the rest naming their parameters), soft-wrapped or not,
    /// and each hint still stands before its argument.</summary>
    [AvaloniaFact]
    public void A_key_above_thousands_of_hinted_calls_costs_what_it_does_above_a_few_and_wraps_only_its_line()
    {
        LongFileSources.LeanProject slice = project.Create("hints", ("Few.cs", LongFileSources.Few), ("Calls.cs", LongFileSources.Calls));
        MainWindow window = slice.Open(null);
        try
        {
            foreach (bool wrapping in new[] { false, true })
            {
                (int few, long fewBytes, long fewWrapped) = HintedKeys(slice, window, "Few.cs", wrapping);
                (int many, long manyBytes, long manyWrapped) = HintedKeys(slice, window, "Calls.cs", wrapping);
                string how = wrapping ? "soft-wrapped" : "not wrapped";
                TestContext.Current.TestOutputHelper?.WriteLine(
                    $"A key {how} above {few} hints allocated {fewBytes / 1024} KB on the UI thread and wrapped {fewWrapped} characters; above {many}, {manyBytes / 1024} KB and {manyWrapped}");
                Assert.True(manyBytes <= fewBytes + (32 * 1024),
                    $"A key {how} above {many} hints allocated {manyBytes / 1024} KB on the UI thread, {(manyBytes - fewBytes) / 1024} KB more than above {few}: it copied or sorted every hint");
                Assert.True(manyWrapped <= fewWrapped,
                    $"A key {how} above {many} hints wrapped {manyWrapped} characters, more than the {fewWrapped} it wraps above {few}: it wrapped the hinted lines again");
            }
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Diagnostics landing among thousands of warnings cost what they do among a few, and Fold All over a
    /// thousand members has its signposts ask for a screen's worth of declarations at a time.</summary>
    [AvaloniaFact]
    public void Diagnostics_among_thousands_of_warnings_and_folded_signposts_cost_a_screens_worth()
    {
        LongFileSources.LeanProject slice = project.Create("diagnostics",
            ("FewLocals.cs", LongFileSources.FewLocals), ("Warned.cs", LongFileSources.Warned), ("Folded.cs", LongFileSources.Folded));
        MainWindow window = slice.Open(null);
        try
        {
            Flow.Step("diagnostics landing among thousands of warnings cost what they do among a few",
                () => Diagnostics_landing_among_thousands_of_warnings_cost_what_they_do_among_a_few(slice, window));
            LongFileSources.ResetWindow(window);
            Flow.Step("Fold All in a file of a thousand members has its signposts ask the server for a screen's worth of declarations at a time",
                () => Fold_All_in_a_file_of_a_thousand_members_has_its_signposts_ask_the_server_for_a_screens_worth_of_declarations_at_a_time(slice, window));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Completion after a dot reads the file's syntax (the live templates that fit there, the postfix templates
    /// for what is before the dot), which in a file of 20,000 lines is the highlighter's tree carried over the edit, never
    /// the file parsed again on the UI thread. What the window allocates is the count, not a time a slow machine would
    /// stretch: the frame that opens the list allocates less than one parse of the file does.</summary>
    private static void Typing_a_dot_in_a_file_of_twenty_thousand_lines_opens_completion_without_parsing_the_file_again(LongFileSources.LeanProject slice, MainWindow window)
    {
        window.OpenFile(slice.PathOf("Dotted.cs"));
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "        Console");
        editor.Focus();
        Ui.Settle();

        long before = GC.GetAllocatedBytesForCurrentThread();
        _ = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(LongFileSources.Dotted).GetRoot();
        long parse = GC.GetAllocatedBytesForCurrentThread() - before;

        // The list opens in the frame that has the server's answer, where the syntax at the dot is read.
        window.KeyTextInput(".");
        long opening = 0;
        Deadline limit = Deadline.In(TimeSpan.FromSeconds(60).Scaled());
        while (!window.Assist.IsCompletionOpen && !limit.Passed)
        {
            before = GC.GetAllocatedBytesForCurrentThread();
            Ui.Hold(TimeSpan.FromMilliseconds(10), "one frame, whose allocations are measured");
            opening = GC.GetAllocatedBytesForCurrentThread() - before;
        }
        Assert.True(window.Assist.IsCompletionOpen, "Completion never opened after the dot");
        Assert.Contains("WriteLine", window.Assist.CompletionLabels);
        Assert.True(opening < parse,
            $"The frame that opened completion allocated {opening / 1024} KB on the UI thread, more than the {parse / 1024} KB of one parse of the file: it parsed the file again");
    }

    /// <summary>Squiggles in a file of 20,000 lines stay on their words as lines go in above them, and so do the
    /// diagnostics a fix asked for at the caret is given, a key reading a few characters rather than the whole file.
    /// The server's colours, hundreds of thousands of tokens, are decoded off the UI thread: no frame while they land
    /// allocates a quarter of what one decoded copy takes, nor a key half of it; through the keys typed before they
    /// land, and after, a local keeps its colour on its word, on screen and off it.</summary>
    private static void Squiggles_and_colours_in_a_file_of_twenty_thousand_lines_stay_on_their_words_and_a_key_reads_and_decodes_only_what_it_changed(LongFileSources.LeanProject slice, MainWindow window)
    {
        string source = LongFileSources.Long;
        window.OpenFile(slice.PathOf("Long.cs"));
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        Passenger.App.CSharp.CSharpDocument csharp = window.CSharpService!.For(document)!;
        string[] literals = ["25", "75", "125", "175"];
        Ui.WaitFor(() => document.Markers.Count(m => m.Kind == MarkerKind.Error) == literals.Length, "the four errors' squiggles");
        void OnTheirWords(string when)
        {
            TextSnapshot text = document.Text.Snapshot;
            Marker[] errors = [.. document.Markers.Where(m => m.Kind == MarkerKind.Error).OrderBy(m => m.Range.Start)];
            Assert.True(errors.Select(m => text.GetText(m.Range)).SequenceEqual(literals),
                $"{when} the squiggles are under {string.Join(", ", errors.Select(m => $"'{text.GetText(m.Range)}'"))}");
            Passenger.Lsp.Diagnostic[] diagnosed = [.. csharp.Diagnostics.Where(d => d.Severity == Passenger.Lsp.DiagnosticSeverity.Error).OrderBy(d => d.Range.Start.Line)];
            Assert.Equal(literals.Length, diagnosed.Length);
            for (int i = 0; i < literals.Length; i++)
            {
                int line = text.GetLineFromOffset(errors[i].Range.Start);
                Assert.Equal($"        string wrong{literals[i]} = {literals[i]};", text.GetLineText(line));
                TextPosition start = new(diagnosed[i].Range.Start.Line, diagnosed[i].Range.Start.Character);
                TextPosition end = new(diagnosed[i].Range.End.Line, diagnosed[i].Range.End.Character);
                Assert.True(start.Line == line && text.GetText(TextRange.FromBounds(text.GetOffset(start), text.GetOffset(end))) == literals[i],
                    $"{when} the diagnostic under '{literals[i]}' on line {line + 1} is at {start.Line + 1}:{start.Column + 1}");
            }
        }
        OnTheirWords("Before any key");

        int top = source.IndexOf("seed + 0;", StringComparison.Ordinal) + "seed + 0;".Length;
        editor.Selections = SelectionSet.Single(top);
        editor.Focus();
        Ui.Settle();
        const int Keys = 5;
        long read = 0;
        for (int i = 0; i < Keys; i++)
        {
            long before = Passenger.Lsp.ServerLines.CharactersRead;
            window.KeyPress(Avalonia.Input.Key.Enter, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Enter, null);
            window.KeyRelease(Avalonia.Input.Key.Enter, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Enter, null);
            Ui.Hold(TimeSpan.FromMilliseconds(10), "a frame after the key");
            read += Passenger.Lsp.ServerLines.CharactersRead - before;
            OnTheirWords($"After {i + 1} lines went in above them");
        }
        Assert.Equal(source.Count(c => c == '\n') + Keys, document.Text.Snapshot.LineCount - 1);
        Assert.True(read / Keys < source.Length / 100,
            $"A key read {read / Keys} characters to find the server's lines, of the file's {source.Length}: it read the whole file again");

        Ui.Settle();
        OnTheirWords("Once the server's diagnostics came again");

        // The server's colours: a local's use on screen below the keys, and one at the file's end.
        TokenKind? KindAt(int offset) => document.Highlighter?.GetSpans(document.Text.Snapshot, offset, 1)
            .Where(s => s.Start == offset).Select(s => (TokenKind?)s.Kind).FirstOrDefault();
        int near = document.Text.Snapshot.ToString().IndexOf("value0 * 3", StringComparison.Ordinal);
        int far = document.Text.Snapshot.ToString().LastIndexOf("value98 * 3", StringComparison.Ordinal);
        Ui.WaitFor(() => KindAt(near) == TokenKind.Local && KindAt(far) == TokenKind.Local, "the server's colours on the locals");
        (Passenger.Lsp.SemanticTokens? Tokens, int Version) asked = Ui.Await(csharp.Lsp!.SemanticTokensAsync(), "the whole file's tokens");
        long decoded = asked.Tokens!.Data.Length / 5 * System.Runtime.CompilerServices.Unsafe.SizeOf<SyntaxSpan>();
        Assert.True(decoded > 1_000_000, $"The file's tokens decode to only {decoded / 1024} KB");

        // Keys that open no completion, before the first statement's end: everything after them moves.
        int typing = document.Text.Snapshot.ToString().IndexOf("seed + 0;", StringComparison.Ordinal) + "seed + ".Length;
        editor.Selections = SelectionSet.Single(typing);
        editor.Focus();
        Ui.Settle();
        long keys = 0;
        const string Digits = "123";
        for (int i = 0; i < Digits.Length; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            window.KeyTextInput(Digits[i].ToString());
            Ui.Hold(TimeSpan.FromMilliseconds(10), "a frame after the key, whose allocations are measured");
            keys = Math.Max(keys, GC.GetAllocatedBytesForCurrentThread() - before);
            Assert.True(KindAt(near + i + 1) == TokenKind.Local, $"After {i + 1} keys the local's use below them lost its colour: {KindAt(near + i + 1)}");
        }

        // A statement put in at once, whose use of the local only the server colours as one.
        editor.Selections = SelectionSet.Single(document.Text.Snapshot.ToString().IndexOf("0;", typing, StringComparison.Ordinal) + 2);
        const string Statement = " int fresh = value0;";
        window.KeyTextInput(Statement);
        int fresh = editor.Selections.Primary.Caret - "value0;".Length;
        int moved = Digits.Length + Statement.Length;
        long landing = 0;
        Deadline limit = Deadline.In(TimeSpan.FromSeconds(90).Scaled());
        while ((KindAt(fresh) != TokenKind.Local || BackgroundWork.Pending > 0) && !limit.Passed)
        {
            Assert.True(KindAt(near + moved) == TokenKind.Local, $"While the server's colours were out the local's use below lost its colour: {KindAt(near + moved)}");
            long before = GC.GetAllocatedBytesForCurrentThread();
            Ui.Hold(TimeSpan.FromMilliseconds(10), "one frame, whose allocations are measured");
            landing = Math.Max(landing, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.True(KindAt(fresh) == TokenKind.Local, "The local used in the statement put in never took the server's colour");
        Assert.True(KindAt(near + moved) == TokenKind.Local, "The local's use below the keys lost its colour once the server's landed");
        Assert.True(landing < decoded / 4,
            $"A frame while the server's colours landed allocated {landing / 1024} KB on the UI thread, a quarter or more of the {decoded / 1024} KB the file's tokens decode to: they were decoded there");
        Assert.True(keys < decoded / 2, $"A key allocated {keys / 1024} KB on the UI thread, half or more of the {decoded / 1024} KB the file's tokens decode to");

        for (int i = 0; i < Digits.Length; i++)
        {
            window.KeyTextInput(Digits[i].ToString());
            Ui.Hold(TimeSpan.FromMilliseconds(10), "a frame after the key");
            Assert.True(KindAt(far + moved + i + 1) == TokenKind.Local, $"After {i + 1} more keys the local's use at the end of the file lost its colour: {KindAt(far + moved + i + 1)}");
        }
        Ui.Settle();
        Assert.Equal(TokenKind.Local, KindAt(far + moved + Digits.Length));
        Assert.Equal(TokenKind.Local, KindAt(fresh));
    }

    /// <summary>The server's diagnostics landing after a typing pause cost the UI thread about what they do among forty
    /// warnings among four thousand in a file as long, the File tab of Problems listing them: after a key that changes none
    /// of them, after a key that adds an error and a warning beside it and the Backspace that takes them away, and after a
    /// name typed at two carets at once (a rename by hand), which moves every warning past the first caret and back. Every
    /// warning then still stands under its local, listed once.</summary>
    private static void Diagnostics_landing_among_thousands_of_warnings_cost_what_they_do_among_a_few(LongFileSources.LeanProject slice, MainWindow window)
    {
        Landings few = Landed(slice, window, "FewLocals.cs", 40);
        Landings many = Landed(slice, window, "Warned.cs", 4000);
        const int More = 4000 - 40;
        foreach ((string what, long fewBytes, long manyBytes, long most) in new (string, long, long, long)[]
        {
            ("a key that changes no diagnostic", few.Same, many.Same, 512),
            ("a key adding an error and a warning, and its Backspace", few.Changed, many.Changed, 2048),
            ("a name typed at two carets and its Undo", few.Renamed, many.Renamed, 1536),
        })
        {
            long each = (manyBytes - fewBytes) / More;
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"The diagnostics landing after {what} allocated {fewBytes / 1024:N0} KB on the UI thread among 40 warnings, {manyBytes / 1024:N0} KB among 4,000: {each} bytes a warning");
            Assert.True(each < most,
                $"The diagnostics landing after {what} allocated {manyBytes / 1024:N0} KB on the UI thread among 4,000 warnings, {fewBytes / 1024:N0} KB among 40: {each} bytes for each warning, where they were reported as they stood");
        }
    }

    /// <summary>What the diagnostics landing after each kind of edit allocate on the UI thread, with the edit and its frame,
    /// the caret's blinks taken out: the least of three rounds.</summary>
    private readonly record struct Landings(long Same, long Changed, long Renamed);

    private static Landings Landed(LongFileSources.LeanProject slice, MainWindow window, string file, int warned)
    {
        window.OpenFile(slice.PathOf(file));
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        Ui.WaitFor(() => editor.ProblemCount.Warnings == warned, $"the warnings of {file}'s {warned} locals never read");
        string source = document.Text.Snapshot.ToString();
        int declared = source.IndexOf("int total", StringComparison.Ordinal) + "int ".Length;
        int returned = source.IndexOf("return total;", StringComparison.Ordinal) + "return ".Length;
        editor.Focus();
        long blink = Ui.BlinkBytes(editor);
        long Landing(Action edit)
        {
            Ui.Settle();
            GC.Collect();
            long blinks = editor.Blinks;
            long before = GC.GetAllocatedBytesForCurrentThread();
            edit();
            Ui.Settle();
            return GC.GetAllocatedBytesForCurrentThread() - before - ((editor.Blinks - blinks) * blink);
        }
        string undo = Ui.Shortcut(EditorActions.Undo);
        Landings least = new(long.MaxValue, long.MaxValue, long.MaxValue);
        for (int round = 0; round < 3; round++)
        {
            editor.Selections = SelectionSet.Single(declared + "total = 0".Length);
            long same = Landing(() => window.KeyTextInput("1"));
            Ui.Press(window, "BACK_SPACE");
            editor.Selections = SelectionSet.Single(declared + "total".Length);
            long changed = Landing(() => window.KeyTextInput("x"));
            Assert.True(editor.ProblemCount.Errors == 1, $"With total named totalx, {file} shows {editor.ProblemCount.Errors} errors, not the 1 its return of total makes");
            changed += Landing(() => Ui.Press(window, "BACK_SPACE", settle: false));
            editor.Selections = SelectionSet.Single(new Selection(declared, declared + "total".Length)).Add(new Selection(returned, returned + "total".Length));
            long renamed = Landing(() => window.KeyTextInput("sum"));
            Assert.Contains("return sum;", document.Text.Snapshot.ToString(), StringComparison.Ordinal);
            renamed += Landing(() => Ui.Press(window, undo, settle: false));
            least = new(Math.Min(least.Same, same), Math.Min(least.Changed, changed), Math.Min(least.Renamed, renamed));
        }
        Assert.Equal(source, document.Text.Snapshot.ToString());
        Assert.Equal(0, editor.ProblemCount.Errors);
        TextSnapshot text = document.Text.Snapshot;
        List<Marker> warnings = [.. document.Markers.Where(m => m.Kind == MarkerKind.Warning)];
        Assert.Equal(warned, warnings.Count);
        foreach (Marker warning in warnings)
        {
            Assert.True(text.GetText(warning.Range.Start, "unused".Length) == "unused",
                $"After the edits, a warning of {file} stands on '{text.GetText(warning.Range.Start, Math.Min(12, text.Length - warning.Range.Start))}' on line {text.GetLineFromOffset(warning.Range.Start) + 1}");
        }
        IReadOnlyList<Passenger.App.Run.Problem> listed = window.BottomPanel.Problems.FileProblems;
        Assert.Equal(warned, listed.Count(p => p.Severity == Passenger.App.Run.ProblemSeverity.Warning));
        LongFileSources.ResetWindow(window);
        return least;
    }

    /// <summary>Keys typed above a file's calls once its hints have come, with soft wrap on or off: how many hints, and the
    /// bytes each key and the frame after it allocate on the UI thread and the characters each wraps, on average; every hint
    /// then still stands before its argument.</summary>
    private static (int Hints, long Bytes, long Wrapped) HintedKeys(LongFileSources.LeanProject slice, MainWindow window, string file, bool wrapping)
    {
        window.OpenFile(slice.PathOf(file));
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        int calls = (document.Text.Snapshot.ToString().Length - document.Text.Snapshot.ToString().Replace("Of(3, 4)", string.Empty, StringComparison.Ordinal).Length) / "Of(3, 4)".Length;
        Ui.WaitFor(() => editor.InlayHints.Count == 2 * calls, $"the hints of {file}'s {calls} calls");
        if (document.SoftWrap != wrapping)
        {
            Ui.Run(window, AppActions.SoftWrap);
        }
        Ui.PlaceAfter(editor, "int total = 0");
        editor.Focus();
        Ui.Settle();
        const int Keys = 5;
        long wrapped = editor.CharactersWrapped;
        long bytes = 0;
        for (int i = 0; i < Keys; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            window.KeyTextInput("1");
            Ui.Hold(TimeSpan.FromMilliseconds(10), "a frame after the key, whose allocations are measured");
            bytes += GC.GetAllocatedBytesForCurrentThread() - before;
        }
        wrapped = editor.CharactersWrapped - wrapped;
        TextSnapshot text = document.Text.Snapshot;
        foreach (InlayHint hint in editor.InlayHints)
        {
            string argument = hint.Label == "width:" ? "3" : "4";
            Assert.True(text.GetText(hint.Offset, 1) == argument,
                $"After {Keys} keys above them, {file}'s hint '{hint.Label}' stands before '{text.GetText(hint.Offset, Math.Min(8, text.Length - hint.Offset))}' on line {text.GetLineFromOffset(hint.Offset) + 1}");
        }
        Assert.Equal(2 * calls, editor.InlayHints.Count);
        LongFileSources.ResetWindow(window);
        return (2 * calls, bytes / Keys, wrapped / Keys);
    }

    /// <summary>The Structure window over a file of four thousand members is scrolled with the wheel as a person scrolls
    /// it: its rows are handed other members, none made again, and a step costs the UI thread what one down a file of two
    /// hundred does.</summary>
    private static void A_scroll_step_down_the_structure_of_four_thousand_members_hands_the_rows_other_members_never_making_one_again(LongFileSources.LeanProject slice, MainWindow window)
    {
        (long fewStep, int fewMade) = StructureScrolled(slice, window, "Long.cs", 200);
        (long manyStep, int manyMade) = StructureScrolled(slice, window, "Calls.cs", 4000);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"Structure: a wheel step allocated {fewStep / 1024} KB on the UI thread over Long.cs's members, {manyStep / 1024} KB over Calls.cs's; a scroll past the rows shown made {fewMade} and {manyMade} again");
        Assert.True(fewMade == 0 && manyMade == 0,
            $"Scrolling the Structure window made {fewMade} rows of Long.cs's members and {manyMade} of Calls.cs's again, where each row is kept and handed another: every member scrolled into view was built and styled anew");
        Assert.True(manyStep <= fewStep + (64 * 1024),
            $"A wheel step down the Structure window allocated {manyStep / 1024} KB on the UI thread over Calls.cs's members, against {fewStep / 1024} KB over Long.cs's: a step costs the list's length");
    }

    /// <summary>The least the UI thread allocated for a wheel step down the Structure window over a file's members, and
    /// how many rows a scroll past those first shown made again.</summary>
    private static (long Least, int Made) StructureScrolled(LongFileSources.LeanProject slice, MainWindow window, string file, int members)
    {
        window.OpenFile(slice.PathOf(file));
        window.Perform(AppActions.ShowStructure);
        Passenger.App.ToolWindows.StructureView structure = window.StructureView;
        string type = Path.GetFileNameWithoutExtension(file);
        Ui.WaitFor(() => structure.Rows.Count > members && structure.Rows.Any(r => r.Name == type),
            () => $"{file}'s {members} members in Structure, where it lists {structure.Rows.Count}");
        Ui.Settle();
        Avalonia.Controls.ListBox list = structure.GetVisualDescendants().OfType<Avalonia.Controls.ListBox>().Single();
        list.ScrollIntoView(structure.Rows[0]);
        Ui.Settle();
        (long, int) scrolled = LongListsTests.Scrolled(list);
        LongFileSources.ResetWindow(window);
        return scrolled;
    }

    /// <summary>The signposts ask the server to count a screen's worth of declarations a request, however many a screen of
    /// folded code holds (#2846): Fold All in a file of a thousand members, where the rows left span the file, asks for none
    /// but what stands, the class; with the class open again, a member a row down the screen, the members in sight are
    /// counted in turn, those nearest the caret first, and every one in the end.</summary>
    private static void Fold_All_in_a_file_of_a_thousand_members_has_its_signposts_ask_the_server_for_a_screens_worth_of_declarations_at_a_time(LongFileSources.LeanProject slice, MainWindow window)
    {
        window.Height = 1300;
        window.OpenFile(slice.PathOf("Folded.cs"));
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        TextSnapshot text = editor.Document.Snapshot;
        string Said(int line) => string.Join(" / ", editor.RowsAbove.Where(r => text.GetLineFromOffset(r.Offset) == line).SelectMany(r => r.Words).Select(w => w.Text));
        bool Counted(int line) => Said(line).StartsWith("no usages", StringComparison.Ordinal);
        // The members on the rows on screen, by their lines, while the class is open and each stands folded on a row.
        int[] InSight() => [.. Enumerable.Range(editor.LinesShown.First, editor.LinesShown.Last - editor.LinesShown.First + 1)
            .Where(line => text.GetLineText(line).StartsWith("    public static int Member", StringComparison.Ordinal))];
        Ui.WaitFor(() => Counted(0) && Counted(2), () => $"Folded.cs's signposts counted: its class's says '{Said(0)}' and its first member's '{Said(2)}'");
        Point over = editor.TranslatePoint(new Point(editor.Bounds.Width / 2, editor.Bounds.Height / 2), window)!.Value;
        window.MouseWheel(over, new Vector(0, -60));
        Ui.Settle();
        Assert.True(editor.LinesShown.First > 100, $"The wheel left Folded.cs's line {editor.LinesShown.First + 1} at the top");

        SignpostAsks asks = new(window.CSharpService!.Session!.Server);
        try
        {
            editor.Focus();
            Ui.Run(window, EditorActions.FoldAll);
            Ui.Settle();
            Assert.True(editor.RowsShown <= 4, $"Fold All left Folded.cs {editor.RowsShown} rows, where its class alone stands");
            Assert.True(asks.Most <= MainWindow.SignpostsAtOnce,
                $"Fold All in a file of {LongFileSources.FoldedMembers:N0} members had its signposts ask the server to count {asks.Most:N0} declarations in one request, "
                + $"where one asks for {MainWindow.SignpostsAtOnce} at most: the server is held for as long as the whole file takes it");

            // The class opened at the caret, its members a row each; then a scroll to members none of which is counted yet.
            Ui.Run(window, EditorActions.Unfold);
            Ui.Settle();
            Assert.True(editor.RowsShown > LongFileSources.FoldedMembers && InSight() is [2, 6, ..], $"Unfold on the class's line left Folded.cs {editor.RowsShown} rows, its members on screen at lines {string.Join(", ", InSight().Take(4))}");
            window.MouseWheel(over, new Vector(0, -100));
            // A member is four lines, so the fifth below the last on screen stands within the rows counted past it.
            int[] shown = InSight();
            int below = shown[^1] + 20;
            Assert.True(!Counted(shown[0]) && !Counted(below), $"The wheel brought Folded.cs's members from line {shown[0] + 1} on screen, the first saying '{Said(shown[0])}' already");
            TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Task second = asks.HoldOnce(() => Counted(shown[0]), release.Task);
            try
            {
                Ui.AwaitPumped(second, "the signposts' next request for a screen of folded members, once the first on screen is counted");
                Assert.True(!Counted(below),
                    $"With the first of the {shown.Length} members on screen counted and the signposts' next request on its way, the fifth below the last says '{Said(below)}' already, "
                    + "where the caret is above them all: those nearest it are counted first, the rest in turn");
            }
            finally
            {
                release.TrySetResult();
            }
            Ui.WaitFor(() => InSight().All(Counted) && Counted(below), () => $"every member on screen counted in the end: {InSight().Count(Counted)} of {InSight().Length} are, the fifth below them saying '{Said(below)}'");
            Ui.Settle();
            Assert.True(asks.Most <= MainWindow.SignpostsAtOnce && asks.Count >= 2,
                $"A screen of folded members was counted in {asks.Count} requests, the largest for {asks.Most} declarations, where one asks for {MainWindow.SignpostsAtOnce} at most");
        }
        finally
        {
            asks.Dispose();
        }
    }

    /// <summary>Hears each request for signposts' counts a server is sent, from when it is made until disposed: how many
    /// there were and the most declarations one asked for; and holds one of them unsent for a test of what stands meanwhile.</summary>
    private sealed class SignpostAsks : IDisposable
    {
        private readonly Passenger.Lsp.LanguageServer server;
        private readonly Lock gate = new();
        private readonly Task hearing;
        private int count;
        private int most;
        private bool done;

        public SignpostAsks(Passenger.Lsp.LanguageServer server)
        {
            this.server = server;
            hearing = server.HoldNext(Passenger.Lsp.LspMethods.DispatchDocumentExtensionMessage, Hear, Task.CompletedTask);
        }

        public int Count
        {
            get
            {
                lock (gate)
                {
                    return count;
                }
            }
        }

        public int Most
        {
            get
            {
                lock (gate)
                {
                    return most;
                }
            }
        }

        /// <summary>Holds the first request made once <paramref name="when"/> holds, until <paramref name="until"/> ends; done
        /// once it is held.</summary>
        public Task HoldOnce(Func<bool> when, Task until) =>
            server.HoldNext(Passenger.Lsp.LspMethods.DispatchDocumentExtensionMessage, parameters => Asked(parameters) is not null && when(), until);

        public void Dispose()
        {
            lock (gate)
            {
                done = true;
            }
            UnawaitedWork.Dismiss(hearing);
        }

        /// <summary>Notes a request for counts; taken as the one it waited for, and so heard no more, only once disposed.</summary>
        private bool Hear(object parameters)
        {
            int? asked = Asked(parameters);
            lock (gate)
            {
                if (asked is int declarations && !done)
                {
                    count++;
                    most = Math.Max(most, declarations);
                }
                return done;
            }
        }

        /// <summary>How many declarations a message to the extension asks the signposts' counts of; null for any other.</summary>
        private static int? Asked(object parameters) =>
            parameters is Passenger.Lsp.RoslynExtension.DispatchExtensionMessageParams { MessageName: Passenger.Roslyn.Extension.Handlers.Signposts } message
                ? System.Text.Json.JsonSerializer.Deserialize<Passenger.Roslyn.Extension.SignpostsAsked>(message.Message)!.At.Count
                : null;
    }

    /// <summary>A file's text goes to its language server off the window's thread (#2845): opening a file of 20,000 lines
    /// allocates there, for its server, no more than opening a short one does (what the same open allocates in a window with
    /// no server taken away), where the text copied and written for it there is megabytes; and a key typed at once, before
    /// the text has been written, reaches the server after it, which then completes at the key.</summary>
    private static MainWindow A_file_of_twenty_thousand_lines_goes_to_its_language_server_off_the_windows_thread_and_a_key_typed_at_once_follows_it(LongFileSources.LeanProject slice)
    {
        MainWindow plain = slice.Open(null, languageServer: false);
        long briefAlone = Opened(slice, plain, "Brief.cs");
        long dottedAlone = Opened(slice, plain, "Dotted.cs");
        plain.Close();

        MainWindow window = slice.Open(null);
        try
        {
            long brief = Opened(slice, window, "Brief.cs") - briefAlone;
            long dotted = Opened(slice, window, "Dotted.cs") - dottedAlone;
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"Opening a file allocated on the UI thread, for its language server, {brief / 1024:N0} KB for Brief.cs and {dotted / 1024:N0} KB for Dotted.cs, whose text is {LongFileSources.Dotted.Length * 2 / 1024:N0} KB");
            Assert.True(dotted <= brief + (512 * 1024),
                $"Opening Dotted.cs allocated {dotted / 1024:N0} KB on the UI thread for its language server, against {brief / 1024:N0} KB for Brief.cs: its text, {LongFileSources.Dotted.Length * 2 / 1024:N0} KB, was copied and written for the server there");

            // Opened again with its text held on its way to the server, as a server slow to read holds it, and a dot typed at once.
            window.Perform(AppActions.CloseAllTabs);
            Ui.Settle();
            TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Task held = window.CSharpService!.Session!.Server.HoldNext(Passenger.Lsp.LspMethods.DidOpen,
                sent => sent is Passenger.Lsp.DidOpenTextDocumentParams { TextDocument.Uri: { } uri } && uri.EndsWith("/Dotted.cs", StringComparison.Ordinal), release.Task);
            try
            {
                window.OpenFile(slice.PathOf("Dotted.cs"));
                CodeEditor editor = window.EditorArea.CodeEditor;
                Ui.PlaceAfter(editor, "        Console");
                editor.Focus();
                window.KeyTextInput(".");
                Ui.AwaitPumped(held, "Dotted.cs's text on its way to the language server, held there");
                Assert.Equal("        Console.", editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line));
            }
            finally
            {
                release.TrySetResult();
            }
            Ui.WaitFor(() => window.Assist.IsCompletionOpen && window.Assist.CompletionLabels.Contains("WriteLine"),
                () => $"completion after the dot typed as Dotted.cs opened: {(window.Assist.IsCompletionOpen ? string.Join(", ", window.Assist.CompletionLabels.Take(8)) : "no list")}, "
                    + "where the server must have the file's text first and the dot after it");
            return window;
        }
        catch
        {
            window.Close();
            throw;
        }
    }

    /// <summary>What <see cref="MainWindow.OpenFile(string)"/> of one of the project's files allocates on the UI thread, the
    /// file opened in the window's language server, where it has one, by the time it returns.</summary>
    private static long Opened(LongFileSources.LeanProject slice, MainWindow window, string file)
    {
        Ui.Settle();
        GC.Collect();
        long before = GC.GetAllocatedBytesForCurrentThread();
        window.OpenFile(slice.PathOf(file));
        long opened = GC.GetAllocatedBytesForCurrentThread() - before;
        OpenDocument document = window.EditorArea.Active!;
        Assert.True(document.Text.Snapshot.Length > 0 && (window.CSharpService is not { } csharp || csharp.For(document)?.Lsp is not null),
            $"{file} was not read, or not opened in the language server, by the time OpenFile returned: what it allocates for the server is not in the count");
        return opened;
    }

    /// <summary>Lazily creates and restores lean console projects holding only the files each test method uses, removing
    /// every folder when the class ends.</summary>
    public sealed class Project : IDisposable
    {
        private readonly List<string> folders = [];

        internal LongFileSources.LeanProject Create(string name, params (string Name, string Content)[] files)
        {
            LongFileSources.LeanProject made = LongFileSources.CreateProject($"long-assist-{name}-", git: false, files);
            folders.Add(made.Folder);
            return made;
        }

        public void Dispose()
        {
            foreach (string folder in folders)
            {
                TestFolders.Delete(folder);
            }
        }
    }
}

/// <summary>Long-file editor allocations with Git blame open or landing: separate from <see cref="LongFileAssistTests"/>
/// because it runs Git in a repository, which varies by system.</summary>
[Collection(ProcessAlone.Name)]
public sealed class LongFileAssistBlameTests : IClassFixture<LongFileAssistBlameTests.Project>
{
    private readonly Project project;

    public LongFileAssistBlameTests(Project project) => this.project = project;

    /// <summary>A statement's ';' typed in a file of 20,000 lines lays the statement out as it does in a short file whose
    /// screen shows the same code, and costs the UI thread what it does there: the key, from its change, its syntax read
    /// from the file's own parse off the UI thread, and each frame until its layout is made and its pause has passed, the
    /// file's Git blame carried for its signposts' authors and its annotations, open (#2658). The least of three rounds.</summary>
    [AvaloniaFact]
    public void A_statements_semicolon_in_a_file_of_twenty_thousand_lines_is_laid_out_and_annotated_at_a_short_files_cost()
    {
        LongFileSources.LeanProject slice = project.Create("long", ("Brief.cs", LongFileSources.Brief), ("Dotted.cs", LongFileSources.Dotted));
        MainWindow window = slice.Open("Brief.cs");
        try
        {
            (long fewKey, long fewFrame) = LaidOut(slice, window, "Brief.cs");
            (long manyKey, long manyFrame) = LaidOut(slice, window, "Dotted.cs");
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"A ';' allocated {fewKey:N0} bytes on the UI thread in a short file and {manyKey:N0} in one of 20,000 lines, the most a frame did until its layout was made {fewFrame:N0} and {manyFrame:N0}");
            // The file's text alone is over 2 MB: a key or a frame copying it, or parsing it again, allocates thirty times the margin.
            Assert.True(manyKey <= fewKey + (64 * 1024),
                $"A ';' allocated {manyKey:N0} bytes on the UI thread in a file of 20,000 lines, against {fewKey:N0} in a short one: it read the file there");
            Assert.True(manyFrame <= fewFrame + (64 * 1024),
                $"A frame until a ';''s layout was made allocated {manyFrame:N0} bytes on the UI thread in a file of 20,000 lines, against {fewFrame:N0} in a short one");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A statement's ';' typed with 4,000 members folded but the one typed in costs the UI thread what it does
    /// with 40 folded, wrapped or not (#2855), its Git blame and gutter annotations carried through. The least of three rounds.</summary>
    [AvaloniaFact]
    public void A_statements_semicolon_with_four_thousand_folded_members_is_laid_out_at_forty_members_cost()
    {
        LongFileSources.LeanProject slice = project.Create("folded", ("FewMembers.cs", LongFileSources.FewMembers), ("Members.cs", LongFileSources.Members));
        MainWindow window = slice.Open("FewMembers.cs");
        try
        {
            foreach (bool wrapped in new[] { false, true })
            {
                (long fewFolded, long fewFoldedFrame) = LaidOut(slice, window, "FewMembers.cs", folded: true, wrapped);
                (long manyFolded, long manyFoldedFrame) = LaidOut(slice, window, "Members.cs", folded: true, wrapped);
                string how = wrapped ? "soft-wrapped" : "not wrapped";
                TestContext.Current.TestOutputHelper?.WriteLine(
                    $"A ';' {how} allocated {fewFolded:N0} bytes on the UI thread with 40 members folded and {manyFolded:N0} with 4,000, the most a frame did until its layout was made {fewFoldedFrame:N0} and {manyFoldedFrame:N0}");
                // Its lines' ranges read again for a key would take 8 bytes a fold, 32 KB.
                Assert.True(manyFolded <= fewFolded + (8 * 1024),
                    $"A ';' {how} allocated {manyFolded:N0} bytes on the UI thread in a file of 20,000 lines with its 4,000 members folded but one, against {fewFolded:N0} with 40 folded: it read every fold's lines again");
                Assert.True(manyFoldedFrame <= fewFoldedFrame + (64 * 1024),
                    $"A frame until a ';''s layout was made {how} allocated {manyFoldedFrame:N0} bytes on the UI thread with 4,000 members folded, against {fewFoldedFrame:N0} with 40");
            }
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>What a statement's ';' typed on a new line of its own in Last() allocates on the UI thread from its change
    /// to the end of its handling, and the most a frame does from then until it is laid out, each frame the headless input
    /// draws as it settles taking its share; the least of three rounds. The file's annotations open on its blame, each round's
    /// naming the typed line as not committed yet, none of their labels measured again for the keys. Folded, every region is
    /// folded first but those around Last(), and the folds' lines and rows carried through the keys are read afresh.</summary>
    private static (long Key, long Frame) LaidOut(LongFileSources.LeanProject slice, MainWindow window, string file, bool folded = false, bool wrapped = false)
    {
        window.OpenFile(slice.PathOf(file));
        OpenDocument document = window.EditorArea.Active!;
        Ui.WaitFor(() => window.Vcs.BlameOf(document) is { Count: > 0 }, $"{file}'s Git blame, which its signposts' authors read");
        Task annotating = window.Vcs.IsAnnotated(document) ? Task.CompletedTask : window.ToggleAnnotationsAsync(document);
        Ui.Landed(() => annotating.IsCompleted && document.GutterAnnotations.Count > 0, $"{file}'s annotations");
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        string Line() => editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line);
        if (document.SoftWrap != wrapped)
        {
            Ui.Run(window, AppActions.SoftWrap);
        }
        if (folded)
        {
            editor.Focus();
            Ui.Run(window, EditorActions.FoldAll);
            Ui.Settle();
        }
        Ui.PlaceAfter(editor, "public static void Last()\n    {");
        if (folded)
        {
            int open = editor.FoldRegions.Count(r => !r.Folded);
            int lines = editor.Document.Snapshot.LineCount;
            Assert.True(open == 2 && editor.RowsShown < lines * 7 / 10,
                $"With the caret in Last(), {file} has {open} of its {editor.FoldRegions.Count} regions open and shows {editor.RowsShown} rows of its {lines} lines");
        }
        editor.Focus();
        Ui.Press(window, "ENTER");
        window.KeyTextInput("int n=1");
        (long Key, long Frame) least = (long.MaxValue, long.MaxValue);
        long? measured = null;
        for (int round = 0; round < 3; round++)
        {
            Ui.Settle();
            measured ??= editor.GutterLabelsMeasured;
            GC.Collect(1, GCCollectionMode.Forced, blocking: true);
            GC.WaitForPendingFinalizers();
            // From the key's change to its handling's end: the work and frames the input runs before and after it are not the key's.
            long? changed = null;
            long? handled = null;
            void Changed(object? sender, DocumentChangedEventArgs e) => changed ??= GC.GetAllocatedBytesForCurrentThread();
            void Handled(object? sender, TextInputEventArgs e) => handled ??= GC.GetAllocatedBytesForCurrentThread();
            editor.Document.ChangedFirst += Changed;
            window.AddHandler(InputElement.TextInputEvent, Handled, RoutingStrategies.Bubble, handledEventsToo: true);
            long drawn = editor.Frames;
            window.KeyTextInput(";");
            long settled = GC.GetAllocatedBytesForCurrentThread();
            window.RemoveHandler(InputElement.TextInputEvent, Handled);
            editor.Document.ChangedFirst -= Changed;
            long key = (handled ?? throw new InvalidOperationException($"The ';' typed in {file} was never handled"))
                - (changed ?? throw new InvalidOperationException($"The ';' typed in {file} changed nothing"));
            // The input settles after the key, drawing as many frames as the work come due asks: each its share.
            long frame = (settled - handled.Value) / Math.Max(1, editor.Frames - drawn);
            Deadline limit = Deadline.In(TimeSpan.FromSeconds(60).Scaled());
            while ((Line() != "        int n = 1;" || BackgroundWork.Pending > 0) && !limit.Passed)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                Ui.Hold(TimeSpan.FromMilliseconds(10), "one frame, whose allocations are measured");
                frame = Math.Max(frame, GC.GetAllocatedBytesForCurrentThread() - before);
            }
            Assert.True(Line() == "        int n = 1;", $"The ';' in {file} did not lay out its statement: '{Line()}'");
            int typed = editor.CaretPosition.Line;
            IReadOnlyList<Passenger.Vcs.BlameLine> blame = window.Vcs.BlameOf(document) ?? [];
            string Blamed(int line) => line >= blame.Count ? "no line" : blame[line].IsCommitted ? blame[line].Author : "not committed";
            Assert.True(Blamed(typed) == "not committed" && Blamed(typed - 1) == "Passenger Tests",
                $"The blame carried through the ';' in {file} reads line {typed + 1} as {Blamed(typed)} and the line above as {Blamed(typed - 1)}");
            Passenger.App.Vcs.BlameLabels labels = document.GutterAnnotations;
            HashSet<string> expectedDistinct = [.. labels.OfType<string>()];
            Assert.True(labels.Count == blame.Count && labels[typed] == "Not committed yet" && labels.Distinct.ToHashSet(StringComparer.Ordinal).SetEquals(expectedDistinct),
                $"The annotations through the ';' in {file} name line {typed + 1} '{labels[typed]}' over {labels.Count} lines of the blame's {blame.Count}, "
                + $"with distinct labels [{string.Join(", ", labels.Distinct)}]");
            least = (Math.Min(least.Key, key), Math.Min(least.Frame, frame));
            Ui.Run(window, EditorActions.Undo);
        }
        Ui.Settle();
        long remeasured = editor.GutterLabelsMeasured - measured!.Value;
        Assert.True(remeasured == 0, $"The keys typed in {file}'s line not committed yet had the annotations' column lay out {remeasured} labels again, where every label they show was measured already");
        string? misread = editor.CarriedRowsMisread();
        Assert.True(misread is null, $"Carried through the keys typed in {file}, {misread}");
        LongFileSources.ResetWindow(window);
        return least;
    }

    /// <summary>A file's blame landing costs the window's thread the signposts someone has read, those on screen, never
    /// every declaration's (#2844): with the last commit given another author, which names each row's authors anew, the
    /// window's thread allocates among four thousand declarations about what it does among forty in a file as long, the
    /// rows on screen naming the new author as it lands and a row never read naming it as it is first asked.</summary>
    [AvaloniaFact]
    public void A_blame_landing_among_four_thousand_declarations_words_the_signposts_in_sight_as_one_among_forty_does()
    {
        LongFileSources.LeanProject slice = project.Create("signposts", ("Forty.cs", LongFileSources.Forty), ("Calls.cs", LongFileSources.Calls));
        MainWindow window = slice.Open(null);
        try
        {
            long few = Blamed(slice, window, "Forty.cs", "    public static int Method39(int seed)");
            long many = Blamed(slice, window, "Calls.cs", "    public static int Call3999() => Of(3, 4);");
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"A blame landing with another author allocated {few / 1024:N0} KB on the UI thread among 40 declarations, {many / 1024:N0} KB among 4,000");
            Assert.True(many <= few + (256 * 1024),
                $"A blame landing with another author allocated {many / 1024:N0} KB on the UI thread among 4,000 declarations, {few / 1024:N0} KB among 40 in a file as long: "
                + "each declaration's authors were read and worded as it landed, where a screen shows a few");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>What the UI thread allocates from the last commit being given another author to a file's signposts naming
    /// them, the blame landed and the window settled, the caret's blinks taken out: the least of three rounds. The file's
    /// last declaration, <paramref name="last"/>, far below the screen and never read, names the last author once asked.</summary>
    private static long Blamed(LongFileSources.LeanProject slice, MainWindow window, string file, string last)
    {
        window.Perform(AppActions.CloseAllTabs);
        window.OpenFile(slice.PathOf(file));
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        TextSnapshot text = editor.Document.Snapshot;
        string Said(int line) => string.Join(" / ", editor.RowsAbove.Where(r => text.GetLineFromOffset(r.Offset) == line).SelectMany(r => r.Words).Select(w => w.Text));
        int top = text.GetLineFromOffset(text.ToString().IndexOf("static class", StringComparison.Ordinal));
        Ui.WaitFor(() => window.Vcs.BlameOf(document) is { Count: > 0 } && Said(top).Contains("no usages", StringComparison.Ordinal),
            () => $"{file}'s signposts counted and its blame landed: its class's says '{Said(top)}'");
        Ui.Settle();
        editor.Focus();
        long blink = Ui.BlinkBytes(editor);
        long least = long.MaxValue;
        string author = string.Empty;
        for (int round = 0; round < 3; round++)
        {
            author = $"{Path.GetFileNameWithoutExtension(file)} Author {round}";
            Ui.Settle();
            GC.Collect();
            long blinks = editor.Blinks;
            long before = GC.GetAllocatedBytesForCurrentThread();
            TestGit.Run(slice.Folder, "commit", "-q", "--amend", "--no-edit", $"--author={author} <author@passenger.invalid>");
            Ui.WaitFor(() => Said(top).Contains(author, StringComparison.Ordinal), () => $"{file}'s class's signpost naming {author} once the commit was theirs: '{Said(top)}'");
            Ui.Settle();
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before - ((editor.Blinks - blinks) * blink));
        }
        int far = text.GetLineFromOffset(text.ToString().IndexOf(last, StringComparison.Ordinal));
        Assert.True(far > editor.LinesShown.Last && Said(far).Contains(author, StringComparison.Ordinal),
            $"{file}'s last declaration, on line {far + 1} below the screen, says '{Said(far)}' once its signpost is asked, where the blame landed last names {author}");
        return least;
    }

    /// <summary>Lazily creates, commits to Git, and restores lean console projects holding only the files each test
    /// method uses, removing every folder when the class ends.</summary>
    public sealed class Project : IDisposable
    {
        private readonly List<string> folders = [];

        internal LongFileSources.LeanProject Create(string name, params (string Name, string Content)[] files)
        {
            LongFileSources.LeanProject made = LongFileSources.CreateProject($"long-assist-blame-{name}-", git: true, files);
            folders.Add(made.Folder);
            return made;
        }

        public void Dispose()
        {
            foreach (string folder in folders)
            {
                TestFolders.Delete(folder);
            }
        }
    }
}

/// <summary>What reading thousands of usages allocates across every thread: runs alone in its own test process so nothing
/// beside it in the same CLR counts as the read's.</summary>
[Collection(ProcessAlone.Name)]
public sealed class LongFileAssistBytesTests : IClassFixture<LongFileAssistBytesTests.Project>
{
    private readonly Project project;

    public LongFileAssistBytesTests(Project project)
    {
        this.project = project;
        project.Reset();
    }

    /// <summary>Find Usages' answer, like every answer that grows with the solution, is read into places off the UI thread,
    /// before what asked resumes there: a method called four thousand times answers as many places, and no frame while its
    /// answer lands allocates on the UI thread a quarter of what reading that answer takes, nor much past the most a frame
    /// does while a local's two usages land or while nothing is asked (the caret's blink draws the editor again).</summary>
    [AvaloniaFact]
    public void The_usages_of_a_method_called_thousands_of_times_are_read_off_the_UI_thread()
    {
        MainWindow window = project.Open("Calls.cs");
        (int few, long fewLanding, _) = Usages(window, "int total =");
        (int many, long manyLanding, long read) = Usages(window, "int Of(");
        long idle = Frames(() => false, 120);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{few} usages landed in frames of at most {fewLanding / 1024} KB on the UI thread; {many} in {manyLanding / 1024} KB, reading them taking {read / 1024} KB; "
            + $"a frame with nothing asked allocates up to {idle / 1024} KB");
        Assert.True(many > 4000, $"The method called four thousand times had {many} usages");
        Assert.True(manyLanding < read / 4,
            $"A frame while {many} usages landed allocated {manyLanding / 1024} KB on the UI thread, a quarter or more of the {read / 1024} KB reading them takes: they were read there");
        Assert.True(manyLanding <= Math.Max(fewLanding, idle) + (64 * 1024),
            $"A frame while {many} usages landed allocated {manyLanding / 1024} KB on the UI thread, against {fewLanding / 1024} KB for {few} and {idle / 1024} KB with nothing asked");
        window.Close();
    }

    /// <summary>The usages of what the shown file declares in <paramref name="declaration"/> (its own among them): how
    /// many, the most a frame on the UI thread allocated while they were asked for there and landed, and what reading the
    /// answer allocates (the same asked for from the thread pool, the window's thread waiting).</summary>
    private static (int Usages, long Landing, long Read) Usages(MainWindow window, string declaration)
    {
        Ui.Settle();
        OpenDocument document = window.EditorArea.Active!;
        Passenger.Lsp.LspDocument lsp = window.CSharpService!.For(document)!.Lsp!;
        int declared = document.Text.Snapshot.ToString().IndexOf(declaration, StringComparison.Ordinal) + "int ".Length;
        long read = GC.GetTotalAllocatedBytes(precise: true);
        int usages = Ui.Idle(Waiting.Apart(() => lsp.ReferencesAsync(declared)), $"the usages in {document.Name} asked from the thread pool").Count;
        read = GC.GetTotalAllocatedBytes(precise: true) - read;
        // What the wait above put off, done before the frames are counted.
        Ui.Settle();
        Task<IReadOnlyList<Passenger.Lsp.LspLocation>> asking = lsp.ReferencesAsync(declared);
        long landing = Frames(() => asking.IsCompleted, int.MaxValue);
        if (!asking.IsCompletedSuccessfully)
        {
            throw new Xunit.Sdk.XunitException($"The usages in {document.Name} never came");
        }
        Assert.Equal(usages, asking.Result.Count);
        return (usages, landing, read);
    }

    /// <summary>The most one frame allocated on the UI thread, of those run until <paramref name="done"/> or
    /// <paramref name="most"/> frames have run (a minute at most).</summary>
    private static long Frames(Func<bool> done, int most)
    {
        long largest = 0;
        Deadline limit = Deadline.In(TimeSpan.FromSeconds(60).Scaled());
        for (int frame = 0; frame < most && !done() && !limit.Passed; frame++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            Ui.Hold(TimeSpan.FromMilliseconds(10), "one frame, whose allocations are measured");
            largest = Math.Max(largest, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        return largest;
    }

    /// <summary>A console project holding only Calls.cs for measuring cross-thread usage reads.</summary>
    public sealed class Project : SharedProject
    {
        public Project()
            : base("long-assist-bytes-")
        {
            File.WriteAllText(PathOf("Sample.csproj"), TestProjects.Console());
            File.WriteAllText(PathOf("Program.cs"), "class Program\n{\n    static void Main()\n    {\n    }\n}\n");
            File.WriteAllText(PathOf("Calls.cs"), LongFileSources.Calls);
            // The server's first load makes bin, which a reset would take for a file the test added: made now, the folder stays as reset.
            Directory.CreateDirectory(PathOf("bin"));
        }
    }
}

/// <summary>Shared generated sources, lean project creation and window cleanup for the long-file assist test classes.</summary>
internal static class LongFileSources
{
    private static readonly Lazy<string> calls = new(() => Called("Calls", 4000, 4000));
    private static readonly Lazy<string> few = new(() => Called("Few", 4000, 60));
    private static readonly Lazy<string> folded = new(() => Bodied("Folded", FoldedMembers));
    private static readonly Lazy<string> warned = new(() => Locals("Warned", 4000, 4000));
    private static readonly Lazy<string> fewLocals = new(() => Locals("FewLocals", 4000, 40,
        rest: i => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"        Read({i});\n"), members: "    private static void Read(int value)\n    {\n    }\n\n"));
    private static readonly Lazy<string> longSource = new(() => TwentyThousandLines(errors: true, "Long", "}\n"));
    private static readonly Lazy<string> dotted = new(() => TwentyThousandLines(errors: false, "Dotted", "    public static void Last()\n    {\n        Console\n    }\n}\n"));
    private static readonly Lazy<string> forty = new(() => Methods(40, errors: false, "Forty", "}\n"));
    private static readonly Lazy<string> brief = new(() => Methods(2, errors: false, "Brief", "    public static void Last()\n    {\n        Console\n    }\n}\n"));
    private static readonly Lazy<string> members = new(() => Short(4000, "Members"));
    private static readonly Lazy<string> fewMembers = new(() => Short(40, "FewMembers"));

    /// <summary>Calls.cs: a method of two parameters called by four thousand members with literal arguments, each
    /// argument with its parameter's name hint before it; Few.cs the same, but for the first sixty, a screen of them,
    /// the rest naming their parameters, which shows none.</summary>
    public static string Calls => calls.Value;

    public static string Few => few.Value;

    /// <summary>How many members Folded.cs has.</summary>
    public const int FoldedMembers = 1000;

    /// <summary>Folded.cs: a thousand members of a body each and no line between them, so each folded is a row.</summary>
    public static string Folded => folded.Value;

    /// <summary>Warned.cs: a method of four thousand locals each given a number and never read, a warning each.</summary>
    public static string Warned => warned.Value;

    /// <summary>FewLocals.cs: Warned.cs's method but for the first forty of its locals, the rest each handed to a method
    /// of its own, so its total is named only where Warned.cs names it.</summary>
    public static string FewLocals => fewLocals.Value;

    /// <summary>Long.cs: two hundred methods of a hundred lines and more, every fiftieth with an error, a string given a number.</summary>
    public static string Long => longSource.Value;

    /// <summary>Dotted.cs: two hundred methods of a hundred lines with no error, and a last one where a dot goes after Console.</summary>
    public static string Dotted => dotted.Value;

    /// <summary>Forty.cs: forty methods of a hundred lines, as long a file as Calls.cs with a hundredth of its declarations.</summary>
    public static string Forty => forty.Value;

    /// <summary>Brief.cs: Dotted.cs's last methods alone, two of a hundred lines and the last, so a screen of it shows what
    /// one of Dotted.cs's does.</summary>
    public static string Brief => brief.Value;

    /// <summary>Members.cs: four thousand methods of five lines, 20,000 lines, and a last one, each folding to its first
    /// line; FewMembers.cs its last forty and the last, a screen of them folded.</summary>
    public static string Members => members.Value;

    public static string FewMembers => fewMembers.Value;

    /// <summary>Creates and restores a lean console project containing only the files one test method needs, optionally
    /// initialized as a Git repository.</summary>
    public static LeanProject CreateProject(string prefix, bool git, params (string Name, string Content)[] files)
    {
        string folder = TestFolders.Unowned(prefix);
        TestFolders.Prepare(() =>
        {
            File.WriteAllText(Path.Combine(folder, "Sample.csproj"), TestProjects.Console());
            File.WriteAllText(Path.Combine(folder, "Program.cs"), "class Program\n{\n    static void Main()\n    {\n    }\n}\n");
            foreach ((string name, string content) in files)
            {
                File.WriteAllText(Path.Combine(folder, name), content);
            }
            if (git)
            {
                File.WriteAllText(Path.Combine(folder, ".gitignore"), "bin/\nobj/\n");
            }
            // The server's first load makes bin, kept from the start as the full fixture did.
            Directory.CreateDirectory(Path.Combine(folder, "bin"));
            if (git)
            {
                TestGit.Init(folder);
            }
            Restore.Run(folder);
        }, folder);
        return new LeanProject(folder);
    }

    /// <summary>One lean project folder and its headless window opener, without a warm server shared across methods.</summary>
    public sealed class LeanProject(string folder)
    {
        public string Folder { get; } = folder;

        public string PathOf(string name) => Path.Combine(Folder, name);

        public MainWindow Open(string? file, bool languageServer = true)
        {
            MainWindow window = new()
            {
                Width = 1200,
                Height = 800,
                Autosaves = false,
                StartsLanguageServer = languageServer,
                Unseen = PassengerApp.ShowsNoWindow,
            };
            window.Show();
            window.OpenFolder(Folder);
            if (file is not null)
            {
                window.OpenFile(file);
            }
            Ui.Settle();
            if (languageServer)
            {
                Ui.WaitFor(() => window.CSharpService is { IsReady: true }, $"the language server to load the project ({window.CSharpService?.State})", TimeSpan.FromMinutes(3));
            }
            return window;
        }
    }

    /// <summary>Closes any open popups, tool panes and tabs without saving edits, ready for the next step.</summary>
    public static void ResetWindow(MainWindow window)
    {
        window.Assist.Dismiss(window);
        if (window.IsPopupOpen || window.Assist.IsCompletionOpen || window.Assist.HoverText is not null)
        {
            Ui.Press(window, "ESCAPE");
        }
        window.DockHost.Hide(ToolWindowIds.Structure);
        window.DockHost.Hide(ToolWindowIds.Problems);
        foreach (OpenDocument open in window.EditorArea.Documents.ToList())
        {
            window.EditorArea.CloseDeleted(open);
        }
        window.EditorArea.CloseAll();
        Ui.Settle();
    }

    /// <summary>A method of two parameters and members calling it, each in one of its own, the first
    /// <paramref name="hinted"/> with literal arguments, which show their parameters' names, the rest naming them.</summary>
    private static string Called(string name, int calls, int hinted)
    {
        StringBuilder text = new($"static class {name}\n{{\n    public static int Of(int width, int height) => width * height;\n\n    public static int Typed()\n    {{\n        int total = 0;\n        return total;\n    }}\n\n");
        for (int i = 0; i < calls; i++)
        {
            text.Append(System.Globalization.CultureInfo.InvariantCulture, $"    public static int Call{i}() => {(i < hinted ? "Of(3, 4)" : "Of(width: 3, height: 4)")};\n");
        }
        return text.Append("}\n").ToString();
    }

    /// <summary>A class of <paramref name="members"/> methods, each a body of one statement, one after another.</summary>
    private static string Bodied(string name, int members)
    {
        StringBuilder text = new($"static class {name}\n{{\n");
        for (int i = 0; i < members; i++)
        {
            text.Append(System.Globalization.CultureInfo.InvariantCulture, $"    public static int Member{i}()\n    {{\n        return {i};\n    }}\n");
        }
        return text.Append("}\n").ToString();
    }

    /// <summary>A method of <paramref name="lines"/> statements, the first <paramref name="warned"/> a local never read,
    /// the rest adding to a total it returns, or what <paramref name="rest"/> makes of their number, after the class's
    /// other <paramref name="members"/>.</summary>
    private static string Locals(string name, int lines, int warned, Func<int, string>? rest = null, string members = "")
    {
        StringBuilder text = new($"static class {name}\n{{\n{members}    public static int Typed()\n    {{\n        int total = 0;\n");
        for (int i = 0; i < lines; i++)
        {
            if (i < warned)
            {
                text.Append(System.Globalization.CultureInfo.InvariantCulture, $"        int unused{i} = {i};\n");
            }
            else if (rest is not null)
            {
                text.Append(rest(i));
            }
            else
            {
                text.Append(System.Globalization.CultureInfo.InvariantCulture, $"        total += {i};\n");
            }
        }
        return text.Append("        return total;\n    }\n}\n").ToString();
    }

    /// <summary>Two hundred methods of a hundred lines and more: 20,000 lines, as many as Roslyn parses fresh every time.</summary>
    private static string TwentyThousandLines(bool errors, string name, string end)
    {
        string source = Methods(200, errors, name, end);
        Assert.True(source.Count(c => c == '\n') > 20_000);
        return source;
    }

    /// <summary>A class of <paramref name="count"/> methods of five lines with the one before each, and a last one.</summary>
    private static string Short(int count, string name)
    {
        StringBuilder text = new($"static class {name}\n{{\n");
        for (int i = 0; i < count; i++)
        {
            text.Append(System.Globalization.CultureInfo.InvariantCulture, $"    public static int Member{i}(int seed)\n    {{\n        return seed + {i};\n    }}\n\n");
        }
        return text.Append("    public static void Last()\n    {\n    }\n}\n").ToString();
    }

    /// <summary>A class of <paramref name="count"/> methods of a hundred lines and more, every fiftieth with an error where
    /// <paramref name="errors"/> asks, and <paramref name="end"/> after them.</summary>
    private static string Methods(int count, bool errors, string name, string end)
    {
        StringBuilder text = new($"using System;\n\nstatic class {name}\n{{\n");
        for (int i = 0; i < count; i++)
        {
            text.Append(System.Globalization.CultureInfo.InvariantCulture, $"    public static int Method{i}(int seed)\n    {{\n        int value0 = seed + {i};\n");
            if (errors && i % 50 == 25)
            {
                text.Append(System.Globalization.CultureInfo.InvariantCulture, $"        string wrong{i} = {i};\n");
            }
            for (int j = 1; j < 100; j++)
            {
                text.Append(System.Globalization.CultureInfo.InvariantCulture, $"        int value{j} = value{j - 1} * 3 + \"{i}:{j}\".Length;\n");
            }
            text.Append("        return value99;\n    }\n\n");
        }
        return text.Append(end).ToString();
    }
}
