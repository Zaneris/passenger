using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Settings;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>Vim mode through the window, keys pressed as a keyboard presses them (the key with its character, then the
/// character as text unless the key was taken): what only the window can show, as what each key does is held to Vim
/// itself by VimTests. The setting turns it on and off live and the status bar says the mode, an insert session is one step
/// of the window's undo, + is the system clipboard, a read-only file refuses every change, ex commands save and run in
/// every file as one command of undo, the mappings file maps keys, the command line takes an input method's text, and
/// Vim's errors read in the person's language.</summary>
public sealed class VimModeTests : IDisposable
{
    private readonly string folder = TestFolders.Create("vim-");

    public void Dispose() => TestFolders.Delete(folder);

    [AvaloniaFact]
    public void Vim_mode_takes_its_keys_in_the_window_and_its_changes_are_the_windows_own() => Cases.All(
        ("normal mode's keys move and delete, only insert mode types, and the status bar says the mode", Vim_mode_takes_normal_modes_keys_types_only_in_insert_mode_and_says_its_mode),
        ("an insert session is one step of undo, undo and redo leave the caret where Vim's leave the cursor and mark [ ] as Vim's, and a change of nothing is a step, = that lays out nothing too",
            An_insert_session_is_one_step_of_undo_and_undo_leaves_the_caret_on_a_character),
        ("insert mode's Home, Up and Down at the text's ends and a click move as Vim's do", Insert_modes_home_up_and_down_and_a_click_move_as_vims_do),
        ("registers keep what was yanked, and + is the system clipboard", Registers_keep_what_was_yanked_and_plus_is_the_system_clipboard),
        ("a read-only file refuses Vim's every change, saying why", A_read_only_file_refuses_vims_every_change_saying_why),
        ("a closed fold is one line to Vim's keys and insert mode opens it", A_closed_fold_is_one_line_to_vims_keys_and_insert_mode_opens_it),
        ("Vim mode's Ctrl keys scroll and count under every keymap, and Settings gives them back to the keymap", Ctrl_D_and_Ctrl_U_scroll_half_the_view_under_every_keymap),
        (":set relativenumber and number read and change Settings' line numbers, which the gutter shows", Set_relativenumber_and_number_read_and_change_settings_line_numbers),
        ("insert mode's Ctrl+N and Ctrl+P open and walk the code's list, and leaving insert mode lets go of it, by a mapping and by Ctrl+[",
            Ctrl_N_and_P_walk_the_codes_list_and_leaving_insert_mode_lets_go_of_it));

    [AvaloniaFact]
    public void Ex_commands_save_and_change_every_file_as_one_command_of_undo() => Cases.All(
        (":s is one step of undo, :m and J carry marks, :w saves, :e opens and :q closes", Ex_commands_substitute_as_one_step_save_open_and_close),
        (":bufdo and :windo change every file as one command of undo", Bufdo_and_windo_change_every_file_as_one_command_of_undo));

    /// <summary>The mappings file in the state folder is read as Vim mode comes on and again as it changes: its mappings
    /// take keys in their modes, the leader it sets among them and Shift+Tab, press an arrow as the keymap has it, and are
    /// undone as one change; a line it cannot read said in the status bar and passed over.</summary>
    [AvaloniaFact]
    public void The_mappings_file_maps_keys_and_is_read_again_as_it_changes()
    {
        string state = Path.Combine(folder, "state");
        Directory.CreateDirectory(state);
        string vimrc = Path.Combine(state, "vimrc");
        File.WriteAllText(vimrc, "set nocompatible\nsyntax on\nfiletype plugin indent on\nlet mapleader = \",\"\nnnoremap <leader>d dd\ninoremap jk <Esc>\n"
            + "set incsearch relativenumber ignorecase\ninoremap <C-l> <Right>\nnnoremap <S-Tab> xx\n");
        (MainWindow window, CodeEditor editor) = Open("one\ntwo\nthree\n", state: state);
        try
        {
            Assert.Equal(PathNames.Canonical(vimrc), PathNames.Canonical(window.VimMappingsPath));
            window.ApplySettings(window.Settings with { VimMode = true });
            Ui.WaitFor(() => window.VimMappings.All.Count == 4, "the mappings file read as Vim mode came on");
            Assert.True(window.Settings.LineNumbers == LineNumbering.Relative && editor.LineNumbers == LineNumbering.Relative,
                $"The mappings file's set relativenumber left Settings' line numbers {window.Settings.LineNumbers}, the gutter's {editor.LineNumbers}");
            // What Vim mode always does passes without a word, and an option it lacks leaves the rest of its line set, as Vim sets them all.
            Assert.Equal(WindowWords.VimMappingsPassedOver(1, Path.GetFileName(window.VimMappingsPath), VimWords.UnknownOption("incsearch")).Shown, StatusWords(window));
            Keys(window, ":set ic? nocp?<CR>");
            Assert.Equal("ignorecase  nocompatible", StatusWords(window));
            Keys(window, ",d", together: true);
            Assert.Equal("two\nthree\n", Text(editor));
            Keys(window, "ix");
            Keys(window, "jk", together: true);
            Assert.Equal(("NORMAL", "1:1"), Status(window));
            Assert.Equal("xtwo\nthree\n", Text(editor));
            // A key a mapping presses that types nothing is pressed as the keymap has it, and such a key maps as Vim names it.
            Keys(window, "a");
            Ui.Press(window, "control L");
            Keys(window, "y<Esc>");
            Assert.Equal("xtywo\nthree\n", Text(editor));
            Ui.Press(window, "shift TAB");
            Assert.Equal("xto\nthree\n", Text(editor));
            // u takes back all a mapping changed.
            Keys(window, "u");
            Ui.WaitFor(() => Text(editor) == "xtywo\nthree\n", () => $"u after a mapping of two changes left \"{Text(editor)}\", not both taken back");

            File.WriteAllText(vimrc, "nnoremap Q dd\nnmap\n");
            Ui.WaitFor(() => window.VimMappings.All.Count == 1, "the mappings file read again as it changed");
            Assert.Equal("Vim mode passed over 1 line of vimrc, line 2: a mapping names the keys it takes", StatusWords(window));
            Keys(window, "Q");
            Assert.Equal("three\n", Text(editor));

            // Settings opens the file in a tab, made anew where there is none, and a mapping saved there maps at once (#3248).
            File.Delete(vimrc);
            Ui.WaitFor(() => window.VimMappings.All.Count == 0, "the mappings file read again as it went");
            SettingsDialog settings = window.ShowSettings();
            settings.Page = SettingsDialog.TypingPage;
            Ui.Settle();
            Ui.Click(settings.GetVisualDescendants().OfType<Button>().Single(b => b.Name == SettingsDialog.OpenVimrcName));
            settings.Close();
            Ui.WaitFor(() => window.EditorArea.ActiveFile is { } shown && PathNames.Same(shown.Path, vimrc) && File.Exists(vimrc),
                () => $"Settings' Open left {window.EditorArea.ActiveFile?.Path} open, where the mappings file is made and opened");
            window.EditorArea.CodeEditor.ApplyEdits([new TextEdit(0, 0, "nnoremap Z dd\n")]);
            window.Perform(AppActions.Save);
            Ui.WaitFor(() => window.VimMappings.All.Count == 1, "the mapping saved in the tab Settings opened read at once");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>An input method composes on the command line, its composition at the line's end in the status bar, a key it
    /// takes running nothing; what it commits, a dead key's character with no key of its own and press and hold's accent
    /// over the letter held are typed on the line, in replace mode and for a command waiting for its character (r, f, t)
    /// alike, the text left alone until a command runs; closed, the line leaves the keys to Vim's commands again, a
    /// search's error said in the person's language.</summary>
    [AvaloniaFact]
    public void The_command_line_takes_what_an_input_method_composes_and_commits_and_leaves_the_text_alone()
    {
        (MainWindow window, CodeEditor editor) = Open("alpha 日本 café\nsecond line\n");
        try
        {
            window.ApplySettings(window.Settings with { VimMode = true });
            Ui.Settle();
            Avalonia.Input.TextInput.TextInputMethodClientRequestedEventArgs asked = new() { RoutedEvent = InputElement.TextInputMethodClientRequestedEvent };
            editor.RaiseEvent(asked);
            Avalonia.Input.TextInput.TextInputMethodClient client = asked.Client ?? throw new InvalidOperationException("The editor gave the input method no client");
            Keys(window, "/");
            Assert.True(InputMethod.GetIsInputMethodEnabled(editor), "No input method composes on the command line");
            double after = editor.PointOf(1).X;
            client.SetPreeditText("にほん");
            Ui.Settle();
            Assert.Equal("/にほん", StatusWords(window));
            Assert.True(editor.PointOf(1).X == after, "The composition was drawn in the text at the caret, moving what follows it aside");
            TextBlock words = window.FindControl<TextBlock>("StatusText")!;
            Point end = words.TranslatePoint(new Point(words.TextLayout.WidthIncludingTrailingWhitespace, 0), editor)!.Value;
            Point told = client.CursorRectangle.TopLeft;
            Assert.True(Math.Abs(told.X - end.X) < 0.5 && Math.Abs(told.Y - end.Y) < 0.5,
                $"The input method's window would open at {told}, not at the command line's end in the status bar, {end}");

            window.KeyPress(Avalonia.Input.Key.ImeProcessed, RawInputModifiers.None, PhysicalKey.Enter, null);
            window.KeyRelease(Avalonia.Input.Key.ImeProcessed, RawInputModifiers.None, PhysicalKey.Enter, null);
            Ui.Settle();
            Assert.True(StatusWords(window) == "/にほん" && editor.Selections.Primary.Caret == 0,
                $"The Enter the input method took ran the search, the status bar saying \"{StatusWords(window)}\" and the caret at {editor.Selections.Primary.Caret}");
            client.SetPreeditText(null);
            window.KeyTextInput("日本");
            Ui.Settle();
            Assert.Equal("/日本", StatusWords(window));
            Assert.Equal("alpha 日本 café\nsecond line\n", Text(editor));
            Assert.True(client.CursorRectangle.X > told.X - (words.TextLayout.WidthIncludingTrailingWhitespace / 2), "The input method's window stayed where the composition began, not at the line's end");
            Keys(window, "<CR>");
            Assert.Equal(6, editor.Selections.Primary.Caret);
            Assert.False(InputMethod.GetIsInputMethodEnabled(editor), "An input method still composes once the command line closed");

            Keys(window, ":s/caf");
            window.KeyTextInput("é");
            Ui.Settle();
            Assert.Equal(":s/café", StatusWords(window));
            Keys(window, "/cafe");
            Avalonia.Input.TextInput.TextSelection held = client.Selection;
            client.Selection = new Avalonia.Input.TextInput.TextSelection(held.End - 1, held.End);
            window.KeyTextInput("è");
            Ui.Settle();
            Assert.Equal(":s/café/cafè", StatusWords(window));
            Assert.Equal("alpha 日本 café\nsecond line\n", Text(editor));
            Keys(window, "<CR>");
            Assert.Equal("alpha 日本 cafè\nsecond line\n", Text(editor));
            Keys(window, "x");
            Assert.Equal("lpha 日本 cafè\nsecond line\n", Text(editor));
            // Replace mode types over with what comes as text alone, a dead key's character and an input method's commit.
            Keys(window, "R");
            Assert.True(InputMethod.GetIsInputMethodEnabled(editor), "No input method composes in replace mode");
            window.KeyTextInput("é");
            window.KeyTextInput("日本");
            Keys(window, "x<Esc>");
            Assert.Equal("é日本x 日本 cafè\nsecond line\n", Text(editor));
            Keys(window, "u");
            Ui.WaitFor(() => Text(editor) == "lpha 日本 cafè\nsecond line\n", () => $"u after replace mode left \"{Text(editor)}\"");
            // Press and hold's accent in replace mode types over the letter its key just typed, not the one after it.
            Keys(window, "0Re");
            Avalonia.Input.TextInput.TextSelection typedOver = client.Selection;
            client.Selection = new Avalonia.Input.TextInput.TextSelection(typedOver.End - 1, typedOver.End);
            window.KeyTextInput("é");
            Keys(window, "<Esc>");
            Assert.Equal("épha 日本 cafè\nsecond line\n", Text(editor));
            // A command waiting for its character takes one that comes as text alone, r, f and t alike, and Escape still cancels it (#3346).
            Keys(window, "0r");
            Assert.True(InputMethod.GetIsInputMethodEnabled(editor), "No input method composes for r's character");
            window.KeyTextInput("ê");
            Ui.Settle();
            Assert.Equal("êpha 日本 cafè\nsecond line\n", Text(editor));
            Keys(window, "f");
            window.KeyTextInput("è");
            Ui.Settle();
            Assert.Equal(11, editor.Selections.Primary.Caret);
            Keys(window, "0t");
            window.KeyTextInput("日");
            Ui.Settle();
            Assert.Equal(4, editor.Selections.Primary.Caret);
            Keys(window, "r<Esc>x");
            Assert.True(Text(editor) == "êpha日本 cafè\nsecond line\n" && !InputMethod.GetIsInputMethodEnabled(editor),
                $"r, Escape and x left \"{Text(editor)}\", where Escape cancels r and x deletes the blank, normal mode's keys commands again");

            // Vim's errors read in the person's language, their numbers kept for a search of Vim's help.
            UiLanguage.Put(UiLanguage.Of(UiLanguage.PseudoTag, LanguageSetting.Carried)!);
            Keys(window, "/zzz<CR>");
            Assert.True(StatusWords(window) is { } said && said.StartsWith('[') && said.Contains("486", StringComparison.Ordinal)
                && said.Contains("zzz", StringComparison.Ordinal) && !said.Contains("Pattern not found", StringComparison.Ordinal),
                $"A search Vim mode found nothing for said \"{StatusWords(window)}\" under the pseudo-locale, English in every language");
        }
        finally
        {
            window.Close();
            UiLanguage.Put(LanguageSetting.InForce(null));
        }
    }

    /// <summary>The editor's closed fold is one line to Vim mode, as VimTests holds it to Vim's: j and k go over it, zo
    /// and zc open and close it as the editor's own folding does, zr and zm fold it to a level as Expand All to Level
    /// does, A on it opens it as insert mode begins, Escape standing on its line's last character, o opens a line below
    /// what it hides, and dd takes it whole.</summary>
    private void A_closed_fold_is_one_line_to_vims_keys_and_insert_mode_opens_it()
    {
        (MainWindow window, CodeEditor editor) = Open("class A\n{\n    void F()\n    {\n        x();\n    }\n    void G()\n}\n");
        try
        {
            TextSnapshot text = editor.Document.Snapshot;
            editor.SetFoldRegions([new FoldRegion(text.GetLine(2).End, text.GetLine(5).End, "{...}", Folded: true)]);
            window.ApplySettings(window.Settings with { VimMode = true });
            editor.GoTo(new TextPosition(2, 4));
            Ui.Settle();
            const string Class = "class A\n{\n    void F()\n    {\n        x();\n    }\n    void G()\n}\n";
            void Stands(string after, TextPosition at, string expected, bool folded = true)
            {
                bool isFolded = editor.FoldRegions.Any(r => r.Folded);
                Assert.True(editor.CaretPosition == at && isFolded == folded && Text(editor) == expected,
                    $"After {after} the caret is at {editor.CaretPosition}, not {at}, with F {(isFolded ? "folded" : "unfolded")} in:\n{Text(editor)}");
            }
            Keys(window, "j");
            Stands("j over the fold", new TextPosition(6, 0), Class);
            Keys(window, "k");
            Stands("k back onto it", new TextPosition(2, 0), Class);
            Keys(window, "zo");
            Stands("zo on it", new TextPosition(2, 0), Class, folded: false);
            Keys(window, "zc");
            Stands("zc on its first line", new TextPosition(2, 0), Class);
            Keys(window, "zr");
            Stands("zr from level 0, where the fold stood at the first z", new TextPosition(2, 0), Class, folded: false);
            Keys(window, "zm");
            Stands("zm back to level 0", new TextPosition(2, 0), Class);
            Keys(window, "A");
            Assert.False(editor.FoldRegions.Any(r => r.Folded), "A on a closed fold left it closed, so what it types stands beside lines hidden");
            Keys(window, "<Esc>");
            Stands("A and Escape on it", new TextPosition(2, 11), Class, folded: false);
            Keys(window, "j");
            Stands("j into what it hid", new TextPosition(3, 4), Class, folded: false);
            editor.SetFoldRegions([new FoldRegion(text.GetLine(2).End, text.GetLine(5).End, "{...}", Folded: true)]);
            editor.GoTo(new TextPosition(2, 4));
            Ui.Settle();
            Keys(window, "o<Esc>");
            Stands("o on it", new TextPosition(6, 0), "class A\n{\n    void F()\n    {\n        x();\n    }\n\n    void G()\n}\n");
            Keys(window, "kdd");
            Assert.Equal("class A\n{\n\n    void G()\n}\n", Text(editor));
            Assert.Equal(new TextPosition(2, 0), editor.CaretPosition);
        }
        finally
        {
            window.Close();
        }
    }

    private void Vim_mode_takes_normal_modes_keys_types_only_in_insert_mode_and_says_its_mode()
    {
        (MainWindow window, CodeEditor editor) = Open("one two\nthree\nfour\n");
        try
        {
            Assert.False(window.FindControl<TextBlock>("VimModeText")!.IsVisible, "The status bar shows a Vim mode with Vim mode off");
            window.ApplySettings(window.Settings with { VimMode = true });
            Ui.Settle();
            Assert.Equal(("NORMAL", "1:1"), Status(window));

            Key(window, "W", "w");
            Key(window, "X", "x");
            Key(window, "X", "x");
            Assert.Equal("one o\nthree\nfour\n", Text(editor));
            Key(window, "U", "u");
            Ui.WaitFor(() => Text(editor) == "one wo\nthree\nfour\n", () => $"u left \"{Text(editor)}\", not the text before the last x alone");

            Key(window, "2", "2");
            // The Shift of Shift+G goes down on its own first, as a person presses it.
            window.KeyPress(Avalonia.Input.Key.LeftShift, RawInputModifiers.Shift, PhysicalKey.None, null);
            window.KeyRelease(Avalonia.Input.Key.LeftShift, RawInputModifiers.None, PhysicalKey.None, null);
            Ui.Settle();
            Assert.Equal("NORMAL 2", Status(window).Mode);
            Key(window, "shift G", "G");
            Assert.Equal(("NORMAL", "2:5"), Status(window));

            Key(window, "shift Q", "Q");
            Ui.Press(window, "ENTER");
            Ui.Press(window, "TAB");
            Key(window, "K", "k");
            Assert.True(Text(editor) == "one wo\nthree\nfour\n", "normal mode's Q, Enter or Tab typed into the text");
            Assert.Equal(("NORMAL", "2:1"), Status(window));

            Key(window, "I", "i");
            Assert.Equal(("INSERT", "2:1"), Status(window));
            Key(window, "shift Z", "Z");
            Key(window, "Z", "z");
            Ui.Press(window, "ESCAPE");
            Assert.Equal("one wo\nZzthree\nfour\n", Text(editor));
            Assert.Equal(("NORMAL", "2:2"), Status(window));
            // Ctrl+[ is Escape to Vim mode, as to Vim: it leaves insert mode, drops a count and closes the command line.
            Key(window, "A", "a");
            Ui.Press(window, "control OPEN_BRACKET");
            Key(window, "3", "3");
            Ui.Press(window, "control OPEN_BRACKET");
            Assert.Equal((WindowWords.VimNormal.Shown, "2:2"), Status(window));
            Keys(window, ":");
            Ui.Press(window, "control OPEN_BRACKET");
            Assert.True(editor.VimCommandLine is null && Text(editor) == "one wo\nZzthree\nfour\n",
                $"Ctrl+[ left the command line {editor.VimCommandLine} open and the text \"{Text(editor)}\", where Vim takes it as Escape");

            window.ApplySettings(window.Settings with { VimMode = false });
            Ui.Settle();
            Assert.False(window.FindControl<TextBlock>("VimModeText")!.IsVisible, "The status bar still shows a Vim mode once Vim mode is off");
            Assert.Equal("2:2", Status(window).Caret);
            Key(window, "Q", "q");
            Assert.True(Text(editor) == "one wo\nZqzthree\nfour\n", "with Vim mode turned off, typing typed nothing");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The window's Home, Up and Down and a click in insert mode go as Vim's do, as VimTests holds the keys alone:
    /// Home to the line's first column past its indent, Up on the first line and Down on the last staying with the insert
    /// going on as one step, Down off a line o opened and left blank taking its indent back with o's own step, and a click
    /// beginning a new insert that u takes back alone, leaving the caret where it began, and . types again.</summary>
    private void Insert_modes_home_up_and_down_and_a_click_move_as_vims_do()
    {
        (MainWindow window, CodeEditor editor) = Open("    alpha\nomega\n");
        try
        {
            window.ApplySettings(window.Settings with { VimMode = true });
            Ui.Settle();
            Keys(window, "A");
            Ui.Press(window, "HOME");
            Keys(window, "x<Esc>");
            Assert.True(Text(editor) == "x    alpha\nomega\n", $"Home in insert mode stopped short of the line's first column, leaving \"{Text(editor)}\"");
            Keys(window, "u");
            Ui.WaitFor(() => Text(editor) == "    alpha\nomega\n", () => $"u left \"{Text(editor)}\"");
            Keys(window, "Ax");
            Ui.Press(window, "UP");
            Keys(window, "y<Esc>");
            Assert.True(Text(editor) == "    alphaxy\nomega\n", $"Up on the first line in insert mode moved the caret, leaving \"{Text(editor)}\"");
            Keys(window, "jAx");
            Ui.Press(window, "DOWN");
            Keys(window, "y<Esc>u");
            Ui.WaitFor(() => Text(editor) == "    alphaxy\nomega\n", () => $"u after Down on the last line in insert mode left \"{Text(editor)}\", the insert split or typed past the text's last line");
            Keys(window, "ggo");
            Ui.Press(window, "DOWN");
            Keys(window, "x<Esc>");
            Assert.True(Text(editor) == "    alphaxy\n\nomegxa\n", $"Down off a line o left blank in insert mode kept its indent, leaving \"{Text(editor)}\"");
            Keys(window, "u");
            Ui.WaitFor(() => Text(editor) == "    alphaxy\n\nomega\n", () => $"u after Down off a line o left blank put its indent back, leaving \"{Text(editor)}\"");
            Keys(window, "u");
            Ui.WaitFor(() => Text(editor) == "    alphaxy\nomega\n", () => $"u left \"{Text(editor)}\"");
            Keys(window, "gg0ia");
            Ui.Click(editor, editor.PointOf(editor.Document.Snapshot.GetLineStart(1) + 1) + new Vector(1, editor.LineHeight / 2));
            Keys(window, "b<Esc>u");
            Ui.WaitFor(() => Text(editor) == "a    alphaxy\nomega\n", () => $"u after a click in insert mode left \"{Text(editor)}\", not what came after the click alone taken back");
            Assert.Equal(("NORMAL", "2:2"), Status(window));
            Keys(window, ".");
            Assert.True(Text(editor) == "a    alphaxy\nobmega\n", $". after a click in insert mode typed more than what came after it, leaving \"{Text(editor)}\"");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>What insert mode types, Enter and Backspace included, is one step of undo however long it took, from the
    /// key that began it (o opening its line too) to Escape, an arrow that moves beginning another as Vim's does, Right at a
    /// line's end staying; the caret undo puts back stands where Vim's undo leaves the cursor, u's and the window's own
    /// alike; a change of nothing is a step of its own, and u and CTRL-R say what they took back or made again as Vim's do.</summary>
    private void An_insert_session_is_one_step_of_undo_and_undo_leaves_the_caret_on_a_character()
    {
        (MainWindow window, CodeEditor editor) = Open("alpha\nomega\n");
        try
        {
            window.ApplySettings(window.Settings with { VimMode = true });
            Ui.Settle();
            Key(window, "O", "o");
            foreach (char typed in "one two")
            {
                Key(window, typed == ' ' ? "SPACE" : char.ToUpperInvariant(typed).ToString(), typed.ToString());
            }
            Ui.Press(window, "ENTER");
            Key(window, "T", "t");
            Key(window, "X", "x");
            Ui.Press(window, "BACK_SPACE");
            Key(window, "O", "o");
            Ui.Press(window, "ESCAPE");
            Assert.Equal("alpha\none two\nto\nomega\n", Text(editor));
            Key(window, "U", "u");
            Ui.WaitFor(() => Text(editor) == "alpha\nomega\n", () => $"u took back only part of the insert session, leaving \"{Text(editor)}\"");
            Key(window, "shift A", "A");
            Key(window, "S", "s");
            Ui.Press(window, "ESCAPE");
            Key(window, "U", "u");
            Ui.WaitFor(() => Text(editor) == "alpha\nomega\n", () => $"u left \"{Text(editor)}\"");
            Assert.Equal(("NORMAL", "1:5"), Status(window));
            // The keymap's Right in insert mode begins a new insert, u taking back only what came after it; at a line's end it stays, the insert going on.
            Keys(window, "0ia");
            Ui.Press(window, "RIGHT");
            Keys(window, "b<Esc>u");
            Ui.WaitFor(() => Text(editor) == "aalpha\nomega\n", () => $"u after Right in insert mode left \"{Text(editor)}\", not what came after it alone taken back");
            Assert.Equal(("NORMAL", "1:3"), Status(window));
            Keys(window, "u");
            Ui.WaitFor(() => Text(editor) == "alpha\nomega\n", () => $"u left \"{Text(editor)}\"");
            Keys(window, "Ax");
            Ui.Press(window, "RIGHT");
            Keys(window, "y<Esc>");
            Assert.True(Text(editor) == "alphaxy\nomega\n", $"Right at a line's end in insert mode moved on, leaving \"{Text(editor)}\"");
            Keys(window, "u");
            Ui.WaitFor(() => Text(editor) == "alpha\nomega\n", () => $"u after Right at a line's end in insert mode left \"{Text(editor)}\", the insert split in two");
            // The window's undo and redo of a line put above mark ] as Vim's undo does, on the line after it.
            Keys(window, "yyPu`]");
            Assert.Equal(("NORMAL", "2:1"), Status(window));
            Ui.Press(window, "control R");
            Keys(window, "`]");
            Ui.WaitFor(() => Text(editor) == "alpha\nalpha\nomega\n", () => $"CTRL-R left \"{Text(editor)}\"");
            Assert.Equal(("NORMAL", "3:1"), Status(window));
            // A change of nothing is a step of undo all the same, as Vim's: u takes it back, not the change before, saying so as Vim does.
            Keys(window, "A!<Esc>0<<u");
            Ui.WaitFor(() => Text(editor) == "alpha\nalpha\nomega!\n", () => $"u after a shift of nothing took back the change before it, leaving \"{Text(editor)}\"");
            Assert.Matches(@"^1 change; before #\d+  \d+ seconds? ago$", StatusWords(window));
            Keys(window, "uuu");
            Ui.WaitFor(() => Text(editor) == "alpha\nomega\n", () => $"u left \"{Text(editor)}\"");
            Assert.Equal("Already at oldest change", StatusWords(window));
            Ui.Press(window, "control R");
            Ui.WaitFor(() => Text(editor) == "alpha\nalpha\nomega\n", () => $"CTRL-R left \"{Text(editor)}\"");
            Assert.Matches(@"^1 more line; after #\d+  \d+ seconds? ago$", StatusWords(window));
            // The window's own undo takes marks as u does: one on a line it takes away goes with it.
            Keys(window, "ggoX<Esc>ma");
            Ui.Press(window, Ui.Shortcut(Passenger.Editor.EditorActions.Undo));
            Ui.WaitFor(() => Text(editor) == "alpha\nalpha\nomega\n", () => $"the window's undo left \"{Text(editor)}\"");
            Keys(window, "`a");
            Assert.Equal("E20: Mark not set", StatusWords(window));
            // u and the window's own undo and redo leave the caret where Vim's leave the cursor: a line's delete in the column it began in, an opened line's redo on the line above.
            Keys(window, "gg2|ddu");
            Assert.Equal(("NORMAL", "1:2"), Status(window));
            Keys(window, "gg2|dd");
            Ui.Press(window, Ui.Shortcut(Passenger.Editor.EditorActions.Undo));
            Ui.WaitFor(() => Text(editor) == "alpha\nalpha\nomega\n", () => $"the window's undo left \"{Text(editor)}\"");
            Assert.Equal(("NORMAL", "1:2"), Status(window));
            Keys(window, "gg3|oX<Esc>u");
            Ui.Press(window, "control R");
            Ui.WaitFor(() => Text(editor) == "alpha\nX\nalpha\nomega\n", () => $"CTRL-R left \"{Text(editor)}\"");
            Assert.Equal(("NORMAL", "1:3"), Status(window));
            // An uppercase mark on a line deleted at the text's end stays past it, as Vim's, which a jump says.
            Keys(window, "GmAdd`A");
            Assert.Equal("E19: Mark has invalid line number", StatusWords(window));
            // The editor's own Backspace past where an insert began is Vim mode's to make again: . takes as much again before it types (#3352).
            Keys(window, "gg$a<BS><BS>Y<Esc>jj$.");
            Assert.Equal("alpY\nX\nalpY\n", Text(editor));
            // = over a line its layout leaves as it was is a step all the same, as Vim's: u takes back the =, not the r before it.
            string xml = Path.Combine(folder, "Two.xml");
            File.WriteAllText(xml, "<a>\n    <b>x</b>\n</a>\n");
            window.OpenFile(xml);
            Ui.Settle();
            CodeEditor laid = window.EditorArea.CodeEditor;
            laid.Focus();
            Keys(window, "jfxrXgg==");
            Ui.Settle();
            Keys(window, "u");
            Ui.WaitFor(() => Text(laid) == "<a>\n    <b>X</b>\n</a>\n", () => $"u after = that laid out nothing took back the change before it, leaving \"{Text(laid)}\"");
            Keys(window, "u");
            Ui.WaitFor(() => Text(laid) == "<a>\n    <b>x</b>\n</a>\n", () => $"u left \"{Text(laid)}\"");
            // = at two carets lays out both their lines as one step of undo, as every command of Vim mode is one.
            string three = Path.Combine(folder, "Three.xml");
            File.WriteAllText(three, "<a>\n<b>x</b>\n<c/>\n<d>y</d>\n</a>\n");
            window.OpenFile(three);
            Ui.Settle();
            CodeEditor two = window.EditorArea.CodeEditor;
            two.Focus();
            TextSnapshot flush = two.Document.Snapshot;
            two.Selections = SelectionSet.Create([Selection.At(flush.GetLineStart(1)), Selection.At(flush.GetLineStart(3))], 0);
            Keys(window, "==");
            Ui.WaitFor(() => Text(two).Split('\n') is [_, { } b, "<c/>", { } d, ..] && b.StartsWith(' ') && d.StartsWith(' '), () => $"= at two carets left \"{Text(two)}\"");
            Keys(window, "u");
            Ui.WaitFor(() => Text(two) == "<a>\n<b>x</b>\n<c/>\n<d>y</d>\n</a>\n", () => $"u after = at two carets took back one line's layout alone, leaving \"{Text(two)}\"");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A named register yanked into and appended to, then put; the black hole register keeping nothing; + reaching
    /// the system clipboard both ways; and insert mode's CTRL-R putting a named register's lines above the line, as Neovim's.</summary>
    private void Registers_keep_what_was_yanked_and_plus_is_the_system_clipboard()
    {
        (MainWindow window, CodeEditor editor) = Open("one\ntwo\nthree\n");
        try
        {
            window.ApplySettings(window.Settings with { VimMode = true });
            Ui.Settle();
            Keys(window, "\"ayyj\"Ayy\"_ddG\"ap");
            Assert.Equal("one\nthree\none\ntwo\n", Text(editor));
            Keys(window, "gg\"+yiw");
            Ui.WaitFor(() => Ui.Await(window.Clipboard!.TryGetTextAsync(), "the clipboard's text") == "one", () => "\"+yiw put nothing on the system clipboard");
            Ui.Await(window.Clipboard!.SetTextAsync("pasted\n"), "the clipboard written");
            Keys(window, "\"+P");
            Ui.WaitFor(() => Text(editor) == "pasted\none\nthree\none\ntwo\n", () => $"\"+P put \"{Text(editor)}\", not the clipboard's line above");
            // Neovim's CTRL-R puts a named register's lines above the line, the caret at its start, and . puts them again (#3352).
            Keys(window, "gg\"byjjjA ");
            Ui.Press(window, "control R");
            Keys(window, "bZ<Esc>j.");
            Assert.Equal("pasted\none\npasted\none\nZthree \npasted\none\nZone \ntwo\n", Text(editor));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A file shown read-only refuses Vim mode's every change as it refuses every other, the status bar saying
    /// so in Refusals' words: x, dd, an insert, u and :s leave its text as it was and normal mode as it was, while a motion
    /// and a yank work, saying nothing, the yank put in a file that takes changes.</summary>
    private void A_read_only_file_refuses_vims_every_change_saying_why()
    {
        string decompiled = Path.Combine(folder, "MetadataAsSource");
        Directory.CreateDirectory(decompiled);
        string other = Path.Combine(folder, "Two.txt");
        File.WriteAllText(other, "x\n");
        (MainWindow window, CodeEditor editor) = Open("one two\nthree\n", into: decompiled);
        try
        {
            Assert.True(window.EditorArea.Active!.IsReadOnly, "A file under MetadataAsSource was not shown read-only");
            window.ApplySettings(window.Settings with { VimMode = true });
            Ui.Settle();
            foreach (string keys in new[] { "x", "dd", "i", "u", ":s/one/1/<CR>" })
            {
                Keys(window, ":set ic?<CR>");
                Assert.Equal("noignorecase", StatusWords(window));
                Keys(window, keys);
                Assert.True(Text(editor) == "one two\nthree\n" && Status(window).Mode == "NORMAL",
                    $"{keys} on a read-only file left \"{Text(editor)}\" in {Status(window).Mode}");
                Assert.Equal("One.txt is read-only", StatusWords(window));
            }
            Keys(window, ":set ic?<CR>");
            Keys(window, "wyw");
            Assert.Equal(("NORMAL", "1:5"), Status(window));
            Assert.True(StatusWords(window) == "noignorecase", $"A motion and a yank in a read-only file said \"{StatusWords(window)}\", their keys' text taken for typing");
            window.OpenFile(other);
            Ui.Settle();
            Keys(window, "p");
            Assert.Equal("xtwo\n", Text(window.EditorArea.CodeEditor));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>:s over a range is one step of undo, which :red makes again and :u takes back, as u takes back all a macro
    /// changed; :m carries a line's mark with it, a mark J joins to the line above
    /// stays on its character there, its indent gone, whatever is taken before it later, : in visual mode names its lines,
    /// :w saves as Save does, :e opens a file and :q closes its tab as Close Tab does.</summary>
    private void Ex_commands_substitute_as_one_step_save_open_and_close()
    {
        string other = Path.Combine(folder, "Other.txt");
        File.WriteAllText(other, "other\n");
        (MainWindow window, CodeEditor editor) = Open("one two\nfoo two\ntwo three\n");
        try
        {
            window.ApplySettings(window.Settings with { VimMode = true });
            Ui.Settle();
            Keys(window, ":%s/two/2/g<CR>");
            Assert.Equal("one 2\nfoo 2\n2 three\n", Text(editor));
            Keys(window, "u");
            Ui.WaitFor(() => Text(editor) == "one two\nfoo two\ntwo three\n", () => $"u took back part of :s, leaving \"{Text(editor)}\"");
            Keys(window, ":red<CR>");
            Ui.WaitFor(() => Text(editor) == "one 2\nfoo 2\n2 three\n", () => $":red left \"{Text(editor)}\", not :s made again");
            Keys(window, ":u<CR>");
            Ui.WaitFor(() => Text(editor) == "one two\nfoo two\ntwo three\n", () => $":u left \"{Text(editor)}\", not :s taken back");
            // u takes back all a macro changed.
            Keys(window, "gg0qaxxqj0@au");
            Ui.WaitFor(() => Text(editor) == "e two\nfoo two\ntwo three\n", () => $"u after a macro left \"{Text(editor)}\", not all it changed taken back");
            Keys(window, "uuggma:1m$<CR>gg'a");
            Assert.Equal(("foo two\ntwo three\none two\n", "3:1"), (Text(editor), Status(window).Caret));
            Keys(window, "ugg");
            Ui.WaitFor(() => Text(editor) == "one two\nfoo two\ntwo three\n", () => $"u took back :m, leaving \"{Text(editor)}\"");
            Keys(window, "j>>wmakJ0x`a");
            Assert.Equal(("ne two foo two\ntwo three\n", "1:9"), (Text(editor), Status(window).Caret));
            Keys(window, "uuugg");
            Ui.WaitFor(() => Text(editor) == "one two\nfoo two\ntwo three\n", () => $"u took back >>, J and x, leaving \"{Text(editor)}\"");
            Keys(window, "Vj:");
            Assert.Equal((":'<,'>", "NORMAL"), (StatusWords(window), Status(window).Mode));
            Keys(window, "s/o/0/g<CR>");
            Assert.Equal("0ne tw0\nf00 tw0\ntwo three\n", Text(editor));
            Keys(window, ":w<CR>");
            Ui.WaitFor(() => File.ReadAllText(Path.Combine(folder, "One.txt")) == Text(editor), "the file :w saved on disk");
            Keys(window, ":e Other.txt<CR>");
            Ui.WaitFor(() => window.EditorArea.Active?.Path == PathNames.Canonical(other), () => $":e left {window.EditorArea.Active?.Path} shown, not Other.txt");
            Keys(window, ":q<CR>");
            Ui.WaitFor(() => window.EditorArea.Documents.All(d => d.Path != PathNames.Canonical(other)), ":q to close Other.txt's tab");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>:bufdo runs its commands, parted at '|', in each open file in turn as one command of the IDE's undo: :s over
    /// two files and :update saving each, a read-only file passed over and said, the last file left shown, and u there taking
    /// back both; :windo runs its command in each split's file, u taking back both again.</summary>
    private void Bufdo_and_windo_change_every_file_as_one_command_of_undo()
    {
        string decompiled = Path.Combine(folder, "MetadataAsSource");
        Directory.CreateDirectory(decompiled);
        string one = Path.Combine(folder, "One.txt");
        string two = Path.Combine(folder, "Two.txt");
        string three = Path.Combine(decompiled, "Three.txt");
        File.WriteAllText(two, "one more\n");
        File.WriteAllText(three, "one gone\n");
        (MainWindow window, CodeEditor editor) = Open("one two\nthree\n");
        try
        {
            window.OpenFile(three);
            window.OpenFile(two);
            window.OpenFile(one);
            List<string> asked = [];
            window.Confirm = (_, question, _) =>
            {
                asked.Add(question);
                return Task.FromResult(true);
            };
            window.ApplySettings(window.Settings with { VimMode = true });
            Ui.Settle();
            Keys(window, ":bufdo %s/one/1/ge | update<CR>");
            Assert.Equal(("1 two\nthree\n", "1 more\n", "one gone\n"), (Shown(window, one), Shown(window, two), Shown(window, three)));
            Ui.WaitFor(() => File.ReadAllText(one) == "1 two\nthree\n" && File.ReadAllText(two) == "1 more\n", "each file :update saved");
            Assert.Equal(("Two.txt", ":bufdo passed over 1 read-only file: Three.txt"), (window.EditorArea.Active!.Name, StatusWords(window)));
            Keys(window, "u");
            Ui.WaitFor(() => Shown(window, one) == "one two\nthree\n" && Shown(window, two) == "one more\n",
                () => $"u after :bufdo left \"{Shown(window, one)}\" and \"{Shown(window, two)}\", not both files as they were");
            Assert.Equal(["Undo :bufdo %s/one/1/ge | update? It changes One.txt and Two.txt."], asked);

            Assert.True(window.Perform(AppActions.SplitRight));
            window.OpenFile(one);
            Ui.Settle();
            Assert.Equal(["One.txt", "Two.txt"], window.EditorArea.Groups.Select(g => g.Active!.Name));
            Keys(window, ":windo 1s/^/> /<CR>");
            Assert.Equal(("> one two\nthree\n", "> one more\n"), (Shown(window, one), Shown(window, two)));
            Keys(window, "u");
            Ui.WaitFor(() => Shown(window, one) == "one two\nthree\n" && Shown(window, two) == "one more\n",
                () => $"u after :windo left \"{Shown(window, one)}\" and \"{Shown(window, two)}\", not both files as they were");
            Assert.Equal("Undo :windo 1s/^/> /? It changes One.txt and Two.txt.", asked[^1]);
        }
        finally
        {
            window.Close();
        }

        static string Shown(MainWindow window, string path) => window.EditorArea.Find(PathNames.Canonical(path))!.Text.Snapshot.ToString();
    }

    /// <summary>Vim mode's Ctrl keys are its own under every keymap preset, whatever the keymap binds to them: Ctrl+D and
    /// Ctrl+U scroll the view by half the rows it shows and take the caret as many lines on, its column kept as Neovim's
    /// 'nostartofline' keeps it; Ctrl+E and Ctrl+Y scroll a line, the caret kept on screen; Ctrl+F and Ctrl+B a page, two
    /// lines kept in sight, the caret on the top or bottom line; Ctrl+L, Ctrl+A and Ctrl+X do Vim's and nothing of the
    /// keymap's (Delete Line, Select All, Cut). Given back to the keymap in Settings, Ctrl+D no longer scrolls (#3248, #3345).</summary>
    private void Ctrl_D_and_Ctrl_U_scroll_half_the_view_under_every_keymap()
    {
        string lines = string.Concat(Enumerable.Range(1, 300).Select(i => $"    line {i}\n"));
        (MainWindow window, CodeEditor editor) = Open(lines);
        try
        {
            window.ApplySettings(window.Settings with { VimMode = true });
            Ui.Settle();
            double row = editor.ScrollOffset.Y;
            int rows = (int)Math.Floor(editor.Bounds.Height / editor.LineHeight);
            int half = Math.Max(1, rows / 2);
            int page = Math.Max(1, rows - 2);
            foreach (KeymapPreset preset in SettingsDialog.KeymapChoices)
            {
                window.ApplySettings(window.Settings with { Keymap = preset });
                Ui.Settle();
                // In the word, past the indent, so a column kept tells from the first non-blank.
                Keys(window, "gg0wl");
                Ui.Press(window, "control D");
                Assert.True(Status(window) == ("NORMAL", $"{half + 1}:6") && editor.ScrollOffset.Y > row,
                    $"Under the {preset} keymap Ctrl+D left the caret at {Status(window).Caret} and the view at {editor.ScrollOffset.Y}, where Vim mode scrolls half the view, {half} lines, to {half + 1}:6");
                Ui.Press(window, "control U");
                Assert.True(Status(window) == ("NORMAL", "1:6") && editor.ScrollOffset.Y == row,
                    $"Under the {preset} keymap Ctrl+U left the caret at {Status(window).Caret} and the view at {editor.ScrollOffset.Y}, where Vim mode scrolls back to 1:6 and the top");
                Scrolls("control E", "2:6", row + editor.LineHeight);
                Scrolls("control Y", "2:6", row);
                Scrolls("control F", $"{page + 1}:6", row + (page * editor.LineHeight));
                Scrolls("control B", $"{rows}:6", row);
                Keys(window, "gg");
                Ui.Press(window, "control L");
                Ui.Press(window, "control A");
                Assert.True(Text(editor).StartsWith("    line 2\n", StringComparison.Ordinal) && Status(window).Caret == "1:10",
                    $"Under the {preset} keymap Ctrl+A left the first line \"{Text(editor).Split('\n')[0]}\" and the caret at {Status(window).Caret}, where Vim adds one to its number");
                Ui.Press(window, "control X");
                Assert.True(Text(editor) == lines && Status(window).Caret == "1:10",
                    $"Under the {preset} keymap Ctrl+X after Ctrl+A left the caret at {Status(window).Caret} and the text changed, where Vim takes the one back");
                Keys(window, "u");
                Ui.WaitFor(() => Text(editor).StartsWith("    line 2\n", StringComparison.Ordinal), () => $"u after Ctrl+X left \"{Text(editor).Split('\n')[0]}\"");
                // Ctrl+Y scrolls (here nowhere), never making again what u took back.
                Ui.Press(window, "control Y");
                Assert.True(Text(editor).StartsWith("    line 2\n", StringComparison.Ordinal),
                    $"Under the {preset} keymap Ctrl+Y after u left the first line \"{Text(editor).Split('\n')[0]}\", where Vim scrolls and changes nothing");
                Keys(window, "u");
                Ui.WaitFor(() => Text(editor) == lines, () => $"u after Ctrl+A left \"{Text(editor).Split('\n')[0]}\"");

                void Scrolls(string key, string caret, double at)
                {
                    Ui.Press(window, key);
                    Assert.True(Status(window).Caret == caret && Math.Abs(editor.ScrollOffset.Y - at) < 0.5,
                        $"Under the {preset} keymap {key} left the caret at {Status(window).Caret} and the view at {editor.ScrollOffset.Y}, where Vim mode puts them at {caret} and {at}");
                }
            }
            window.ApplySettings(window.Settings with { VimKeysToKeymap = VimKeys.CtrlD });
            Ui.Settle();
            Ui.Press(window, "control D");
            Assert.True(Status(window).Caret != $"{half + 1}:6", "Ctrl+D given back to the keymap in Settings still scrolled as Vim mode's");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>:set relativenumber (rnu), its no, ! and ? forms, and number's (nu) are Settings' Line numbers, which the
    /// gutter shows: rnu numbers each line by how far it stands from the caret's, the caret's line by its own number, nornu
    /// numbers each by its own, rnu! turns it round, nonu takes the numbers away with relative numbering and nu brings them
    /// back; rnu? and nu? say what Settings has, a change there too, as Vim says an option. Visual mode counts from its
    /// cursor's line.</summary>
    private void Set_relativenumber_and_number_read_and_change_settings_line_numbers()
    {
        (MainWindow window, CodeEditor editor) = Open(string.Concat(Enumerable.Range(1, 30).Select(i => $"line {i}\n")));
        try
        {
            window.ApplySettings(window.Settings with { VimMode = true });
            Ui.Settle();
            Keys(window, "5G:set rnu?<CR>");
            Assert.Equal("norelativenumber", StatusWords(window));

            void Numbers(string keys, LineNumbering expected, int? second, int? fifth)
            {
                Keys(window, keys);
                Assert.True(window.Settings.LineNumbers == expected && editor.LineNumbers == expected && editor.NumberShown(1) == second && editor.NumberShown(4) == fifth,
                    $"{keys} with the caret on line 5 left Settings' line numbers {window.Settings.LineNumbers}, the gutter's {editor.LineNumbers}, lines 2 and 5 numbered "
                    + $"{editor.NumberShown(1)} and {editor.NumberShown(4)}, where Vim's options make them {expected}, {second} and {fifth}");
            }

            Numbers(":set rnu<CR>", LineNumbering.Relative, 3, 5);
            // Linewise visual mode's selection ends on the line after its cursor's, which the numbers count from all the same.
            Keys(window, "Vjj");
            Assert.True(editor.NumberShown(6) == 7 && editor.NumberShown(4) == 2 && editor.NumberShown(7) == 1,
                $"With V over lines 5 to 7, lines 5, 7 and 8 are numbered {editor.NumberShown(4)}, {editor.NumberShown(6)} and {editor.NumberShown(7)}, where Vim counts from its cursor on line 7: 2, 7 and 1");
            // The status bar and the gutter's caret line follow the cursor too, not the selection's end on line 8.
            Assert.True(Status(window).Caret == WindowWords.CaretSelected("7", "1", 21).Shown && editor.ShowsCaretLine(6) && !editor.ShowsCaretLine(7),
                $"With V over lines 5 to 7 the status bar says {Status(window).Caret} and the gutter marks line 7 {editor.ShowsCaretLine(6)}, line 8 {editor.ShowsCaretLine(7)}, where Vim's cursor is on line 7");
            Keys(window, "<Esc>5G:set relativenumber?<CR>");
            Assert.Equal("relativenumber", StatusWords(window));
            Numbers(":set norelativenumber<CR>", LineNumbering.On, 2, 5);
            Numbers(":set rnu!<CR>", LineNumbering.Relative, 3, 5);
            Numbers(":set nonu<CR>", LineNumbering.Off, null, null);
            Keys(window, ":set nu? rnu?<CR>");
            Assert.Equal("nonumber  norelativenumber", StatusWords(window));
            Numbers(":set nu<CR>", LineNumbering.On, 2, 5);
            window.ApplySettings(window.Settings with { LineNumbers = LineNumbering.Relative });
            Ui.Settle();
            Keys(window, ":set rnu? nu?<CR>");
            Assert.True(StatusWords(window) == "relativenumber  number", $"With Settings' line numbers Relative, :set rnu? nu? said \"{StatusWords(window)}\"");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The code's list is insert mode's: Ctrl+N opens it as Complete does, Ctrl+N and Ctrl+P choose its next and
    /// previous row as Down and Up do (#3352), leaving insert mode by a mapping, which no Escape closes the list for, lets
    /// go of the list as Escape does, and Ctrl+[ closes it as Escape does (#3327).</summary>
    private void Ctrl_N_and_P_walk_the_codes_list_and_leaving_insert_mode_lets_go_of_it()
    {
        string state = Path.Combine(folder, "state-list");
        Directory.CreateDirectory(state);
        File.WriteAllText(Path.Combine(state, "vimrc"), "inoremap jk <Esc>\n");
        string into = Path.Combine(folder, "config");
        Directory.CreateDirectory(into);
        (MainWindow window, CodeEditor editor) = Open("[*]\n", into: into, name: ".editorconfig", state: state);
        try
        {
            window.ApplySettings(window.Settings with { VimMode = true });
            Ui.WaitFor(() => window.VimMappings.All.Count == 1, "the mappings file read as Vim mode came on");
            foreach ((string keys, string leaving) in new[] { ("oindent_s", "jk"), ("A", "control OPEN_BRACKET") })
            {
                if (leaving == "jk")
                {
                    // Typed as one input, which opens no list, so Ctrl+N opens it.
                    Keys(window, keys[..1]);
                    window.KeyTextInput(keys[1..]);
                    Ui.Settle();
                    Assert.False(window.Assist.IsCompletionOpen, "The list opened as the key's name was typed, so Ctrl+N's opening of it goes untried");
                    Ui.Press(window, "control N");
                    Ui.WaitFor(() => window.Assist.IsCompletionOpen && window.Assist.CompletionLabels.Count > 1, "the .editorconfig's keys listed by Ctrl+N");
                    string first = window.Assist.CompletionChosen!;
                    List<string> labels = [.. window.Assist.CompletionLabels];
                    Ui.Press(window, "control N");
                    string next = window.Assist.CompletionChosen!;
                    Ui.Press(window, "control P");
                    Assert.True(first == labels[0] && next == labels[1] && window.Assist.CompletionChosen == first && Text(editor) == "[*]\nindent_s\n",
                        $"Ctrl+N opened [{string.Join(", ", labels)}] on {first}, then chose {next}, and Ctrl+P {window.Assist.CompletionChosen} over \"{Text(editor)}\", where they open the list on its first row and walk it as Down and Up do");
                }
                else
                {
                    Keys(window, keys);
                    Ui.Run(window, AppActions.Complete);
                }
                Ui.WaitFor(() => window.Assist.IsCompletionOpen, "the .editorconfig's keys listed");
                if (leaving == "jk")
                {
                    Keys(window, leaving, together: true);
                }
                else
                {
                    Ui.Press(window, leaving);
                }
                Assert.True(!window.Assist.IsCompletionOpen && Status(window).Mode == WindowWords.VimNormal.Shown && Text(editor) == "[*]\nindent_s\n",
                    $"After {leaving} the list is {(window.Assist.IsCompletionOpen ? "open" : "closed")} in {Status(window).Mode} over \"{Text(editor)}\", where leaving insert mode lets it go");
            }
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
        }
    }

    /// <summary>Keys in Vim's notation pressed in turn as a keyboard types them (a character with the key that types it,
    /// Escape, Enter and Backspace by name), each let land unless <paramref name="together"/>, where they come as fast as a
    /// person types a mapping's keys, the last alone let land.</summary>
    private static void Keys(TopLevel window, string keys, bool together = false)
    {
        for (int i = 0; i < keys.Length; i++)
        {
            string? named = keys[i] == '<' ? Array.Find(["<Esc>", "<CR>", "<BS>"], n => string.CompareOrdinal(keys, i, n, 0, n.Length) == 0) : null;
            bool settle = !together || i + (named?.Length ?? 1) >= keys.Length;
            if (named is not null)
            {
                Ui.Press(window, named switch { "<Esc>" => "ESCAPE", "<CR>" => "ENTER", _ => "BACK_SPACE" }, settle);
                i += named.Length - 1;
                continue;
            }
            char c = keys[i];
            string key = c switch
            {
                >= 'a' and <= 'z' => char.ToUpperInvariant(c).ToString(),
                >= 'A' and <= 'Z' => "shift " + c,
                >= '0' and <= '9' => c.ToString(),
                ' ' => "SPACE",
                '.' => "PERIOD",
                ',' => "COMMA",
                ';' => "SEMICOLON",
                '[' => "OPEN_BRACKET",
                ']' => "CLOSE_BRACKET",
                '{' => "shift OPEN_BRACKET",
                '}' => "shift CLOSE_BRACKET",
                '(' => "shift 9",
                ')' => "shift 0",
                '%' => "shift 5",
                '$' => "shift 4",
                '"' => "shift QUOTE",
                '>' => "shift PERIOD",
                '<' => "shift COMMA",
                '~' => "shift BACK_QUOTE",
                '_' => "shift MINUS",
                '-' => "MINUS",
                '=' => "EQUALS",
                '+' => "shift EQUALS",
                '!' => "shift 1",
                '/' => "SLASH",
                '?' => "shift SLASH",
                ':' => "shift SEMICOLON",
                '\'' => "QUOTE",
                '`' => "BACK_QUOTE",
                '&' => "shift 7",
                '@' => "shift 2",
                '|' => "shift BACK_SLASH",
                '^' => "shift 6",
                _ => throw new ArgumentException($"No key types '{c}' here", nameof(keys)),
            };
            Ui.Type(window, key, c.ToString(), settle);
        }
    }

    private (MainWindow Window, CodeEditor Editor) Open(string text, string? into = null, string name = "One.txt", string? state = null)
    {
        string path = Path.Combine(into ?? folder, name);
        File.WriteAllText(path, text);
        string stateFolder = state ?? Directory.CreateDirectory(Path.Combine(folder, "state")).FullName;
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = stateFolder };
        window.Show();
        window.OpenFolder(into ?? folder);
        window.OpenFile(path);
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Focus();
        return (window, editor);
    }

    /// <summary>A key that types pressed as a keyboard presses it, carrying its character.</summary>
    private static void Key(TopLevel window, string key, string typed) => Ui.Type(window, key, typed);

    private static (string Mode, string? Caret) Status(MainWindow window)
    {
        TextBlock mode = window.FindControl<TextBlock>("VimModeText")!;
        return (mode.IsVisible ? mode.Text ?? string.Empty : string.Empty, window.FindControl<TextBlock>("CaretText")!.Text);
    }

    private static string Text(CodeEditor editor) => editor.Document.Snapshot.ToString();

    /// <summary>What the status bar says on its left, where Vim mode's command line stands.</summary>
    private static string? StatusWords(MainWindow window) => window.FindControl<TextBlock>("StatusText")!.Text;
}
