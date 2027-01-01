using System.Text;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input.Platform;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.CSharp;
using Passenger.App.DependencyMap;
using Passenger.App.Editors;
using Passenger.Roslyn.Extension;
using Passenger.App.Navigation;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>The language server's help through the whole window, on a real project: completion as you type, go to
/// definition, rename. Each test opens its own window, on the server the last one left running, warm, and on the
/// project as written (<see cref="SharedProject"/>); what it counts (the UI thread's allocations, the server's
/// requests) a busy machine leaves as it is.</summary>
public sealed class CodeAssistTests : IClassFixture<CodeAssistTests.Project>
{
    private readonly Project project;

    public CodeAssistTests(Project project)
    {
        this.project = project;
        project.Reset();
    }

    /// <summary>Opens one warm window on <paramref name="firstFile"/> and runs each step, resetting the window between
    /// them.</summary>
    private void RunGateFlow(string firstFile, params (string Name, Action<MainWindow> Step)[] steps)
    {
        MainWindow window = project.Open(firstFile);
        AppSettings defaults = window.Settings;
        try
        {
            for (int i = 0; i < steps.Length; i++)
            {
                if (i > 0)
                {
                    ResetWindow(window, defaults);
                }
                Flow.Step(steps[i].Name, () => steps[i].Step(window));
            }
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The gate's completion, undo/redo, parameter info and error stripe of C#, as one flow.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_completion_edits_and_cards_hold_as_one_flow() => RunGateFlow("Program.cs",
        ("a member chosen from the list a dot opened with nothing typed leaves the caret after it", A_member_chosen_from_the_list_a_dot_opened_with_nothing_typed_leaves_the_caret_after_it),
        ("choosing await in a method not yet async makes the method async as well", Choosing_await_in_a_method_not_yet_async_makes_the_method_async_as_well),
        ("Undo and Redo of a paste at a file's end keep their steps and the server's copy, with an input method following", Undo_and_redo_of_a_paste_at_a_files_end_keep_their_steps_and_the_servers_copy_with_an_input_method_following),
        ("parameter info keeps a sentence apart from a parameter its documentation names straight after it", Parameter_info_keeps_a_sentence_apart_from_a_parameter_its_documentation_names_straight_after_it),
        ("the error stripe marks a problem in its colour, says what it is, and a click goes there", The_error_stripe_marks_a_problem_in_its_colour_says_what_it_is_and_a_click_goes_there));

    /// <summary>The gate's navigation, decompilation, hierarchies and code cleanup of C#, as one flow.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_navigation_and_hierarchies_hold_as_one_flow() => RunGateFlow("Program.cs",
        ("Go to Declaration, Back and Forward land where the code is, and a library type opens its decompiled source read-only", Go_to_declaration_back_and_forward_land_where_the_code_is_and_a_library_type_opens_its_decompiled_source_read_only),
        ("call and type hierarchies show who calls a method and what derives from a type", Call_and_type_hierarchies_show_who_calls_a_method_and_what_derives_from_a_type),
        ("Code Cleanup removes unused usings, sorts the rest and reformats", Code_cleanup_removes_unused_usings_sorts_the_rest_and_reformats));

    /// <summary>The gate's refactorings, fixes and context-menu rename of C#, as one flow.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_refactorings_and_fixes_hold_as_one_flow() => RunGateFlow("Loop.cs",
        ("Extract Method asks each new method's name and keeps the next statement on its line, and Refactor This lists only what fits", Extract_method_asks_each_new_methods_name_and_keeps_the_next_statement_on_its_line_and_refactor_this_lists_only_what_fits),
        ("a fix with choices offers them as a second list and makes the one chosen", A_fix_with_choices_offers_them_as_a_second_list_and_makes_the_one_chosen),
        ("Fix All offers its scopes and fixes every occurrence in the one chosen", Fix_all_offers_its_scopes_and_fixes_every_occurrence_in_the_one_chosen),
        ("a right click on a call puts the caret there, and its menu renames it in every file that uses it and goes to an implementation", A_right_click_on_a_call_puts_the_caret_there_and_its_menu_renames_it_in_every_file_that_uses_it_and_goes_to_an_implementation));

    /// <summary>Completion writes the item chosen as C# needs it: a named argument's colon or an attribute's equals
    /// sign, one separator after a declaration keyword, an extension method's using, a method called with the caret in
    /// its brackets in the name's step of Undo or alone with brackets turned off, the item before a commit character
    /// with its documentation beside the list, CamelHumps' names, the members to override after a space, and a Unity
    /// script's messages; the names of the type the place takes listed first, and a list still asked for let go by an Escape.</summary>
    [AvaloniaFact]
    public void Completion_writes_the_item_chosen_with_its_separator_brackets_using_and_step_of_undo()
    {
        MainWindow window = project.Open("Program.cs");
        AppSettings defaults = window.Settings;
        try
        {
            Flow.Step("a named argument chosen by Enter writes its colon", () =>
            {
                Choosing_a_named_argument_writes_its_colon(window, "ENTER", false);
                ResetWindow(window, defaults);
            });
            Flow.Step("an attribute's named argument chosen by Tab before an equals sign keeps one", () =>
            {
                Choosing_an_attributes_named_argument_keeps_its_equals_sign(window, "TAB", true);
                ResetWindow(window, defaults);
            });
            Flow.Step("a declaration keyword chosen leaves the caret after one separator", () =>
            {
                Declaration_completion_leaves_the_caret_after_one_separator(window, "ENTER", " ");
                ResetWindow(window, defaults);
            });
            Flow.Step("completion lists first the names of the type the place takes, keeping the rest", () =>
            {
                Completion_lists_first_the_names_of_the_type_the_place_takes_keeping_the_rest(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("an extension method chosen after a dot adds its using above and leaves the caret after the method", () =>
            {
                An_extension_method_chosen_after_a_dot_adds_its_using_above_and_leaves_the_caret_after_the_method(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a method chosen from the list is written called, the caret inside its brackets when it takes arguments", () =>
            {
                A_method_chosen_from_the_list_is_written_called_the_caret_inside_its_brackets_when_it_takes_arguments(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a method chosen is written at once, its brackets following in its step of Undo unless typed on before they came", () =>
            {
                A_method_chosen_is_written_at_once_its_brackets_following_in_its_step_of_undo_unless_typed_on_before_they_came(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("with parentheses turned off a method chosen from the list is written as its name alone", () =>
            {
                With_parentheses_turned_off_a_method_chosen_from_the_list_is_written_as_its_name_alone(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("typing after a dot completes, filtered as you type, its item's card asked again where the server cancelled the question, and Enter commits it", () =>
            {
                Typing_after_a_dot_completes_filtered_as_you_type_and_enter_commits_it_without_the_visual_studio_assemblies_passenger_leaves_out(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("CamelHumps typed offer the names they start after the prefix matches, and Enter writes the one chosen", () =>
            {
                CamelHumps_typed_offer_the_names_they_start_after_the_prefix_matches_and_enter_writes_the_one_chosen(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a space after override lists the members to override and no template, and Enter writes one", () =>
            {
                A_space_after_override_lists_the_members_to_override_and_no_template_and_Enter_writes_one(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a Unity message's name typed in a script offers the message, and Enter writes it whole with the caret in its body", () =>
            {
                A_Unity_messages_name_typed_in_a_script_offers_the_message_and_Enter_writes_it_whole_with_the_caret_in_its_body(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a template typed on before the server's list or its later part comes is offered first and written by Tab", () =>
            {
                A_template_typed_on_before_the_servers_list_or_its_later_part_comes_is_offered_first_and_written_by_tab(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a list closes as Undo or Backspace takes back its word, so Enter breaks the line, and as the keys leave the editor", () =>
            {
                A_list_closes_as_Undo_or_Backspace_takes_back_its_word_and_as_the_keys_leave_the_editor(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("where a number is wanted and no member of the type's own fits, its own lead the four every object has", () =>
            {
                Where_a_number_is_wanted_a_types_own_members_lead_the_four_every_object_has(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a list still asked for is let go by an Escape or the caret moved out of its name", () =>
            {
                A_list_still_asked_for_is_let_go_by_an_escape_or_the_caret_moved_out_of_its_name(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a Tab pressed before the list has come writes its first item once it does, and is a tab where the name matches nothing or another key follows, in the order typed", () =>
            {
                A_tab_pressed_before_the_list_has_come_waits_for_it_and_keeps_its_place_among_the_keys(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a commit character types the chosen item before it, and the item's documentation shows beside the list", () =>
                A_commit_character_types_the_chosen_item_before_it_and_the_items_documentation_shows_beside_the_list(window));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A completion list as the window keeps it: its first rows laid out as the window opened, narrowed off
    /// the window's thread laying out only the rows that came or went, held to the rows a short editor has room for, its
    /// item's long card settling inside the editor over a tool window clear of the line typed and the list, or waiting for
    /// room, a statement's in-scope rows before the types of namespaces not imported which join them, its whole list
    /// narrowed here asking the server nothing, and one of more than 10,000 in the server's order.</summary>
    [AvaloniaFact]
    public void A_completion_list_is_laid_out_ahead_narrowed_off_the_window_and_comes_in_its_parts_in_the_servers_order()
    {
        MainWindow window = project.Open("Program.cs");
        AppSettings defaults = window.Settings;
        try
        {
            Flow.Step("a window's first completion list shows in the rows laid out as the window opened", () =>
            {
                A_windows_first_completion_list_shows_in_the_rows_laid_out_as_the_window_opened(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("typing into a completion list narrows it off the window's thread, in the rows it shows", () =>
            {
                Typing_into_a_completion_list_narrows_it_off_the_UI_thread_in_the_rows_it_shows(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a key that changes how many rows the completion list shows lays out only the rows that came or went", () =>
            {
                A_key_that_changes_how_many_rows_the_completion_list_shows_lays_out_only_the_rows_that_came_or_went(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a list with no room for its ten rows under or over its line shows those that fit, the row chosen among them", () =>
            {
                A_completion_list_with_no_room_for_its_ten_rows_shows_those_that_fit_the_row_chosen_among_them(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("an item's card taller than the editor beside the list over a tool window settles where it shows most of itself, clear of the line typed and the list, and Escape closes it", () =>
            {
                An_items_card_taller_than_the_editor_beside_the_list_over_a_tool_window_settles_where_it_shows_most_of_itself_clear_of_the_line_and_list_and_escape_closes_it(window, defaults);
                ResetWindow(window, defaults);
            });
            Flow.Step("an item's card stands beside the list where only the parts of its signature stand apart, and elsewhere where it shows most of itself", () =>
            {
                An_items_card_stands_beside_the_list_where_only_the_parts_of_its_signature_stand_apart_and_else_where_it_shows_most_of_itself(window, defaults);
                ResetWindow(window, defaults);
            });
            Flow.Step("a statement's first rows show before the types of namespaces not imported, which join them leaving the choice", () =>
            {
                A_statements_first_rows_show_before_the_types_of_namespaces_not_imported_which_join_them_leaving_the_choice(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a statement's whole list narrows here as its name is typed, asking the server nothing", () =>
                A_statements_whole_list_narrows_here_as_its_name_is_typed_asking_the_server_nothing(window));
        }
        finally
        {
            window.Close();
        }
        Flow.Step("a statement's list of more than ten thousand lists the names found alike in the server's order", A_statements_list_of_more_than_ten_thousand_lists_the_names_found_alike_in_the_servers_order);
    }

    /// <summary>What the window says of the code around the caret: the status bar's path, a hover card and File Structure, once
    /// the server has the file; the structure and syntax tree windows following the editor; Go to Symbol's generated declarations;
    /// parameter info's overloads, those the arguments no longer fit set back, its card off the line typed; documentation as its tags
    /// write it in every card, Quick Documentation's whole and read by the keys, which a hover card grows into; a hover's
    /// signature with the attributes declared on what it names; and the peeks at the caret.</summary>
    [AvaloniaFact]
    public void The_code_around_the_caret_is_named_and_its_overloads_shown_as_the_server_has_it()
    {
        MainWindow window = project.Open("AttributeUses.cs");
        AppSettings defaults = window.Settings;
        try
        {
            Flow.Step("a hover's signature shows the attributes declared on the symbol and its parameters, those out of reach or the compiler's left out, and what trimming requires after its documentation", () =>
            {
                A_hovers_signature_shows_the_attributes_declared_on_the_symbol_and_its_parameters_those_out_of_reach_or_the_compilers_left_out_and_what_trimming_requires_after_its_documentation(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("the path, a hover card, File Structure and Go to Symbol name the code and go to it", () =>
            {
                The_path_a_hover_card_file_structure_and_go_to_symbol_name_the_code_and_go_to_it(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("the links in a wrapped hover signature go to their own declarations", () =>
            {
                Hover_signature_links_go_to_their_own_declarations(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("File Structure finds members by their kind's words beside their names, alone or before a name, and an agent's outline names the same kinds", () =>
            {
                File_structure_finds_members_by_their_kinds_words_beside_their_names_alone_or_before_a_name_and_an_agents_outline_names_the_same_kinds(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a method breakpoint names a parameter of a global alias by the type the server says it stands for", () =>
            {
                A_method_breakpoint_names_a_parameter_of_a_global_alias_by_the_type_the_server_says_it_stands_for(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("Go to Symbol lists a generated method's own declaration alone, and what only a generator wrote after", () =>
            {
                Go_to_Symbol_lists_a_generated_methods_own_declaration_alone_and_what_only_a_generator_wrote_after(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("parameter info shows every overload, setting back those the arguments no longer fit", () =>
            {
                Parameter_info_shows_every_overload_setting_back_those_the_arguments_no_longer_fit(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("Go to Declaration on the declaration goes to its usages", () =>
            {
                Go_to_declaration_on_the_declaration_goes_to_its_usages(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("parameter info of a call stays away from the statements of a lambda in it", () =>
            {
                Parameter_info_of_a_call_stays_away_from_the_statements_of_a_lambda_in_it(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("parameter info typed mid-editor stands off the line typed, its parameter strong", () =>
            {
                Parameter_info_typed_mid_editor_stands_off_the_line_typed_its_parameter_strong(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("parameter info of many overloads gives way clear of its line inside the window, its chosen overload in sight", () =>
            {
                Parameter_info_of_many_overloads_gives_way_clear_of_its_line_inside_the_window_its_chosen_overload_in_sight(window, defaults);
                ResetWindow(window, defaults);
            });
            Flow.Step("parameter info and the completion list at one line never cover each other, a card at the editor's foot keeps the window's gap, and stepped overloads keep the card's left edge", () =>
            {
                Parameter_info_and_the_completion_list_at_one_line_never_cover_each_other_a_card_at_the_editors_foot_keeps_the_windows_gap_and_stepped_overloads_keep_the_cards_left_edge(window, defaults);
                ResetWindow(window, defaults);
            });
            Flow.Step("parameter info at an editor's top rows stays in sight beside the completion list, given way to its signature", () =>
            {
                Parameter_info_at_an_editors_top_rows_stays_in_sight_beside_the_completion_list_given_way_to_its_signature(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("the completion list and its cards show code at the code's size, their rows following, and take the display scale", () =>
            {
                The_completion_list_and_its_cards_show_code_at_the_codes_size_their_rows_following_and_take_the_display_scale(window, defaults);
                ResetWindow(window, defaults);
            });
            Flow.Step("Quick Documentation of a long description stands inside the editor, and pressed again gives its card the keys to read it and follow a link", () =>
            {
                Quick_documentation_of_a_long_description_stands_inside_the_editor_and_pressed_again_gives_its_card_the_keys_to_read_it_and_follow_a_link(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("the peeks show an interface member's implementation, the caret line's problem, an expression's type and the file's folders", () =>
            {
                The_peeks_show_an_interface_members_implementation_the_caret_lines_problem_an_expressions_type_and_the_files_folders(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("an error names its types without their namespaces in its card and Problems, and whole at the card's link and in a copy", () =>
            {
                An_error_names_its_types_without_their_namespaces_in_its_card_and_problems_and_whole_at_the_cards_link_and_in_a_copy(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("paste from history pastes a line copied before the one the clipboard holds now", () =>
            {
                Paste_from_history_pastes_a_line_copied_before_the_one_the_clipboard_holds_now(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("copy reference names the symbol at the caret whole and elsewhere the file's place", () =>
            {
                Copy_reference_names_the_symbol_at_the_caret_whole_and_elsewhere_the_files_place(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("smart type completion lists only what fits the type expected at the caret", () =>
            {
                Smart_type_completion_lists_only_what_fits_the_type_expected_at_the_caret(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("documentation shows bold, emphasis, underline, code and links in the hover, completion and parameter cards, tags written escaped too", () =>
            {
                Documentation_shows_its_tags_in_the_hover_completion_and_parameter_cards_tags_written_escaped_too(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("Quick Documentation says a method's whole documentation, each part under its heading, which the hover card grows into at its link or by Settings", () =>
            {
                Quick_documentation_says_a_methods_whole_documentation_each_part_under_its_heading_which_the_hover_card_grows_into_at_its_link_or_by_settings(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a documentation comment's tags, attributes' names and values and words take colours of their own and a cref's names keep those of what they name", () =>
                A_documentation_comments_tags_attributes_names_and_values_and_words_take_colours_of_their_own_and_a_crefs_names_keep_those_of_what_they_name(window));
        }
        finally
        {
            window.Close();
        }
        Flow.Step("a file shown before its folder's server has it names the member the caret is in once it does", A_file_shown_before_its_folders_server_has_it_names_the_member_the_caret_is_in_once_it_does);
        Flow.Step("the structure window shows the shown file's outline whenever it is shown, once the server has the file, and follows the editor", The_structure_window_shows_the_shown_files_outline_whenever_it_is_shown_and_once_the_server_has_the_file_and_follows_the_editor);
        Flow.Step("the syntax tree window shows the shown C# file's syntax at the selection, follows its unsaved edits and the file shown, and a row chosen selects its code", The_syntax_tree_window_shows_the_shown_files_syntax_at_the_selection_follows_its_unsaved_edits_and_the_file_shown_and_a_row_chosen_selects_its_code);
        Flow.Step("Search Everywhere lists the lines of text that hold what was typed after its symbols and files, as Find in Files finds them", Search_everywhere_lists_the_lines_of_text_that_hold_what_was_typed_after_its_symbols_and_files_as_find_in_files_finds_them);
    }

    /// <summary>Find Usages groups, previews and keeps each search, lists each place once and gives its results the
    /// keys; Show Usages hands them to the Find window; a file another program has just written lists its caller; the
    /// call hierarchy finds callers at a use in another file and a record's positional property; and the signposts above
    /// each type and member count what uses and implements it, and say how complex each function is.</summary>
    [AvaloniaFact]
    public void Usages_and_callers_are_listed_once_each_given_the_keys_and_followed_into_a_file_just_written()
    {
        Flow.Step("Find Usages groups them, previews the chosen one, keeps each search and lists each place once at its line", Find_usages_groups_them_previews_the_chosen_one_keeps_each_search_and_lists_each_place_once_at_its_line);
        Flow.Step("usages are of the file asked in though another is shown by the time they come", Usages_are_of_the_file_asked_in_though_another_is_shown_by_the_time_they_come);
        MainWindow window = project.Open("Loop.cs", seen: true);
        AppSettings defaults = window.Settings;
        try
        {
            Flow.Step("Show Usages lists them in a popup under the caret, goes to the one chosen and hands them to the Find window", () =>
            {
                Show_usages_lists_them_in_a_popup_under_the_caret_goes_to_the_one_chosen_and_hands_them_to_the_find_window(window, defaults);
                ResetWindow(window, defaults);
            });
            Flow.Step("Structure opened by its shortcut the first time takes the arrows once its members come", () =>
            {
                Structure_opened_by_its_shortcut_the_first_time_takes_the_arrows_once_its_members_come(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("Find Usages gives its results the keys, so Down and Enter open the next usage", () =>
            {
                Find_usages_gives_its_results_the_keys_so_Down_and_Enter_open_the_next_usage(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("the call hierarchy at a use in another file and at a record's positional property shows its callers", () =>
            {
                Call_hierarchy_at_a_use_in_another_file_and_at_a_records_positional_property_shows_its_callers(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("Inspect This offers what the caret's symbol has to inspect and follows where its value comes from and goes", () =>
            {
                Inspect_this_offers_what_the_carets_symbol_has_to_inspect_and_follows_where_its_value_comes_from_and_goes(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("signposts above each type and member count what uses and implements it, a press shows them and Settings turns them off", () =>
            {
                Signposts_above_each_type_and_member_count_what_uses_and_implements_it_a_press_shows_them_and_settings_turns_them_off(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a symbol's usages count alike in its signpost, Show Usages and Highlight Usages in File, through its hierarchy too", () =>
            {
                A_symbols_usages_count_alike_in_its_signpost_show_usages_and_highlight_usages_in_file_through_its_hierarchy_too(window);
                What_is_called_from_outside_the_code_never_says_it_has_no_usages(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a function's cognitive complexity shows in its signpost in its colour, a press showing what each line adds", () =>
            {
                Complexity_signposts_toggle_the_increments_at_the_line_ends_and_follow_edits(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a class diagram in the map lists its types' members and lines, adds derived and held types, saves as a .cd and reopens as saved, keeps a Visual Studio .cd whole but for a move, and renames a member through Rename", () =>
            {
                A_class_diagram_lists_its_types_members_and_lines_adds_related_types_saves_as_a_cd_and_keeps_a_visual_studio_cd_whole_but_for_a_move_and_renames_a_member_through_rename(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("the dependency map opens at the caret and reads its nodes and edges as the compiler binds them", () =>
            {
                The_dependency_map_opens_at_the_caret_and_reads_its_nodes_and_edges_as_the_compiler_binds_them(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("Find Usages in a file another program has just written lists the caller it wrote beside it", () =>
                Find_usages_in_a_file_another_program_has_just_written_lists_the_caller_it_wrote_beside_it(window, defaults));
        }
        finally
        {
            window.Close();
        }
        Flow.Step("a file in no project the server loaded says its usages are not counted, asking the server once, and an agent's usages there say why",
            A_file_in_no_project_the_server_loaded_says_its_usages_are_not_counted_asking_the_server_once_and_an_agents_usages_there_say_why);
        Flow.Step("a member a project that failed to load may use says its usages are not counted, naming that project, and counts them once it loads",
            A_member_a_project_that_failed_to_load_may_use_says_its_usages_are_not_counted_naming_that_project_and_counts_them_once_it_loads);
        Flow.Step("Find Usages and Show Usages of a member a project that failed to load may use say they are without its uses, naming it and why",
            Find_and_show_usages_of_a_member_a_project_that_failed_to_load_may_use_say_they_are_without_its_uses_naming_it_and_why);
        Flow.Step("Safe Delete of a member a project that failed to load may use asks first, naming it and why, and a rename says whose uses it did not reach",
            Safe_delete_and_rename_of_a_member_a_project_that_failed_to_load_may_use_say_whose_uses_they_cant_see);
        Flow.Step("the Hierarchy window over a member's callers and an interface's subtypes says what they are without where a project that may add to them failed to load",
            The_hierarchy_window_over_callers_and_subtypes_says_what_they_are_without_where_a_project_that_may_add_to_them_failed_to_load);
        Flow.Step("Go to Implementation of an interface a project that failed to load may implement says in its list and the status bar what it is without",
            Go_to_implementation_of_an_interface_a_project_that_failed_to_load_may_implement_says_in_its_list_and_the_status_bar_what_it_is_without);
    }

    /// <summary>Reformat Code of a method, on save as one step of Undo or turned off, changes only its own file and
    /// never a letter typed meanwhile; and what a reformat, a completion, a template or a fix writes takes the file's
    /// line breaks and indents as its .editorconfig says, else as the file's own lines; an .editorconfig is read as
    /// Roslyn's server and the projects' analyzers read it.</summary>
    [AvaloniaFact]
    public void Reformat_and_what_a_completion_or_fix_writes_keep_the_files_indent_and_line_breaks_and_only_their_own_file()
    {
        MainWindow window = project.Open("Messy.cs");
        AppSettings defaults = window.Settings;
        try
        {
            Flow.Step("a reformat started before switching tabs changes only its own file and breaks lines as the file does", () =>
            {
                A_reformat_started_before_switching_tabs_changes_only_its_own_file_and_breaks_lines_as_the_file_does(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("Reformat Code with a method selected reformats that method alone and leaves the code around it", () =>
            {
                Reformat_code_with_a_method_selected_reformats_that_method_alone_and_leaves_the_code_around_it(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a letter typed at the start of what a reformat is about to change stays once the reformat lands", () =>
            {
                A_letter_typed_at_the_start_of_what_a_reformat_is_about_to_change_stays_once_the_reformat_lands(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a tab-indented .editorconfig has Enter, Tab, a template, a completion and a fix indent with tabs", () =>
            {
                A_tab_indented_editorconfig_has_enter_tab_a_template_a_completion_and_a_fix_indent_with_tabs(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("where no .editorconfig says, completions and reformatting indent as the file's own lines", () =>
            {
                Where_no_editorconfig_says_completions_and_reformatting_indent_as_the_files_own_lines(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("an .editorconfig marks what nothing reads, says what a key does and completes Roslyn's options and their values", () =>
            {
                An_editorconfig_marks_what_nothing_reads_says_what_a_key_does_and_completes_roslyns_options_and_their_values(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("what a completion or a fix writes takes the file's line breaks, whichever the server writes", () =>
            {
                What_a_completion_or_a_fix_writes_takes_the_files_line_breaks_whichever_the_server_writes(window, defaults);
                ResetWindow(window, defaults);
            });
            Flow.Step("Reformat Code over a folder and Code Cleanup over the project from the Explorer each change every file as one step of Undo", () =>
                Reformat_code_over_a_folder_and_code_cleanup_over_the_project_from_the_explorer_each_change_every_file_as_one_step_of_undo(window));
        }
        finally
        {
            window.Close();
        }
        Flow.Step("Reformat on Save lays a file out before writing it as one step of Undo, and without the server or turned off saves it as typed", Reformat_on_save_lays_a_file_out_before_writing_it_as_one_step_of_undo_and_without_the_server_or_turned_off_saves_it_as_typed);
    }

    /// <summary>Edits keep the language server in step below line breaks only Roslyn counts, between a CRLF's halves
    /// and past what Passenger reads: code typed there squiggled, coloured and reformatted in place, Go to Symbol,
    /// Declaration, Implementation and a refactoring's lines landing on the editor's, and a paste too deep said and
    /// kept from the server until undone.</summary>
    [AvaloniaFact]
    public void Edits_keep_the_server_in_step_below_line_breaks_only_roslyn_counts_and_past_what_passenger_reads()
    {
        MainWindow window = project.Open("Separators.cs");
        AppSettings defaults = window.Settings;
        try
        {
            Flow.Step("code typed below a comment holding line breaks only Roslyn counts is squiggled, coloured and reformatted in place", () =>
            {
                Code_typed_below_a_comment_holding_line_breaks_only_roslyn_counts_is_squiggled_coloured_and_reformatted_in_place(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("edits that make and unmake line breaks only Roslyn counts, or fall between a CRLF's halves, keep the server in step", () =>
            {
                Edits_that_make_and_unmake_line_breaks_only_roslyn_counts_or_fall_between_a_crlfs_halves_keep_the_server_in_step(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a paste past what Passenger reads is said and kept from the server until it is undone", () =>
            {
                A_paste_past_what_passenger_reads_is_said_and_kept_from_the_server_until_it_is_undone(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("Go to Symbol, Declaration, Implementation and a refactoring's changed lines are the editor's below line breaks only Roslyn counts", () =>
                Go_to_symbol_declaration_implementation_and_a_refactorings_changed_lines_are_the_editors_below_line_breaks_only_roslyn_counts(window));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A library type's decompiled source refuses every change, is marked with no problem and stays as another
    /// window's server decompiles one; a rename keeps a line typed while it is out and a file's unsaved edits; and an agent
    /// opening the open folder again keeps its language server.</summary>
    [AvaloniaFact]
    public void Decompiled_code_refuses_changes_and_renames_keep_the_persons_typing_and_unsaved_edits()
    {
        MainWindow window = project.Open("Program.cs");
        AppSettings defaults = window.Settings;
        try
        {
            Flow.Step("every action of the Code and Refactor menus that would change a decompiled file greys, saying it is read-only", () =>
            {
                Every_action_of_the_code_and_refactor_menus_that_would_change_a_decompiled_file_greys_saying_it_is_read_only(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a library type's source decompiled for one window stays as another window's server decompiles one", () =>
            {
                A_library_types_source_decompiled_for_one_window_stays_as_another_windows_server_decompiles_one(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("opening the open folder again through MCP keeps the open file's language server", () =>
            {
                Opening_the_open_folder_again_through_mcp_keeps_the_open_files_language_server(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a library type's decompiled source is marked with no problem, and Problems lists none of it", () =>
            {
                A_library_types_decompiled_source_is_marked_with_no_problem_and_problems_lists_none_of_it(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a line typed while a rename is out still leaves the new name on the symbol", () =>
                A_line_typed_while_a_rename_is_out_still_leaves_the_new_name_on_the_symbol(window));
        }
        finally
        {
            window.Close();
        }
        Flow.StepApart("renaming a file to match its type with unsaved edits leaves one file of the new name holding them", () => new CodeAssistTests(project), t => t.Renaming_a_file_to_match_its_type_with_unsaved_edits_leaves_one_file_of_the_new_name_holding_them());
    }

    /// <summary>Fixes and context actions are offered where they are (the light bulb, a problem's card) and do what they offer:
    /// Fix All undone in every file at once, one the server will not make saying why, an extension method's using, an agent's
    /// action with choices; Escape closes their lists wherever the keys are; templates expand and end as their editor moves
    /// on; Extend Selection grows and shrinks; and type and parameter hints show and go with Settings.</summary>
    [AvaloniaFact]
    public void Fixes_context_actions_templates_and_selection_do_what_they_offer_and_take_back_whole()
    {
        MainWindow window = project.Open("Bare.cs");
        AppSettings defaults = window.Settings;
        try
        {
            Flow.Step("a light bulb stands beside the caret's line where Show Fixes and Refactorings lists something, lit for a fix of a problem there, and a click on it opens the list", () =>
            {
                A_light_bulb_stands_beside_the_carets_line_where_fixes_and_refactorings_are_listed_lit_for_a_fix_and_a_click_on_it_opens_the_list(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("Show Fixes and Refactorings before the project has compiled opens at once on the kept using, what binds nothing joins, and the server's own answer replaces it", () =>
            {
                Show_fixes_before_the_project_has_compiled_opens_at_once_on_the_kept_using_what_binds_nothing_joins_and_the_servers_own_answer_replaces_it(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("Show Fixes and Refactorings pressed again while its list is asked for asks the server once", () =>
            {
                Show_fixes_pressed_again_while_its_list_is_asked_for_asks_the_server_once(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("Show Fixes and Refactorings pressed at three places while the server's answers are held opens one list, at the last place", () =>
            {
                Show_fixes_pressed_at_three_places_while_the_servers_answers_are_held_opens_one_list_at_the_last(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("Show Fixes and Refactorings lists what the server finds first while the rest is held, and the rest joins without the chosen row moving", () =>
            {
                Show_fixes_lists_what_the_server_finds_first_and_the_rest_joins_without_the_chosen_row_moving(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("Choose Color… at an unresolved colour stands after the error's fixes, the list opening on them", () =>
            {
                Choose_color_at_an_unresolved_colour_stands_after_the_errors_fixes_the_list_opening_on_them(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("Show Fixes and Refactorings takes over the question the light bulb has in flight", () =>
            {
                Show_fixes_takes_over_the_question_the_light_bulb_has_in_flight(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a problem's hover card offers its first fix by name and the whole list, and one with no fix its message alone", () =>
            {
                A_problems_hover_card_offers_its_first_fix_by_name_and_the_whole_list_and_one_with_no_fix_its_message_alone(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a problem's card holds still as its fixes come, under its line, over it and at the editor's foot", () =>
            {
                A_problems_card_holds_still_as_its_fixes_come_under_its_line_over_it_and_at_the_editors_foot(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a long fix's title ends within its problem's card, alone and in a split, the fixes away from the card's line", () =>
            {
                A_long_fixs_title_ends_within_its_problems_card_alone_and_in_a_split_the_fixes_away_from_the_cards_line(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("Fix All in the solution reaching a file not open is undone in every file it changed at once", () =>
            {
                Fix_all_in_the_solution_reaching_a_file_not_open_is_undone_in_every_file_it_changed_at_once(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("letters typed on the list of fixes narrow it to what holds them, Backspace and Escape taking them back before Escape closes it", () =>
            {
                Letters_typed_on_the_list_of_fixes_narrow_it_and_are_taken_back_before_it_closes(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("Implement Interface selects the first body it leaves to write, Undo putting the caret back, each Fix All listed after the fixes", () =>
            {
                Implement_interface_selects_the_first_body_it_leaves_to_write_and_undo_puts_the_caret_back(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a fix the language server will not make, once chosen, says why in the status bar", () =>
            {
                A_fix_the_language_server_will_not_make_once_chosen_says_why_in_the_status_bar(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a call bound only to another receiver's extension method is offered the using of one that takes its own", () =>
            {
                A_call_bound_only_to_another_receivers_extension_method_is_offered_the_using_of_one_that_takes_its_own(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("Escape closes the lists of choices and the rename box wherever the keys are", () =>
            {
                Escape_closes_the_lists_of_choices_and_the_rename_box_wherever_the_keys_are(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("Rename offers names from the declaration, asked again where the server cancelled the question, filters them as typed, every one for the name it opened on, and commits the editable name in one undo step", () =>
            {
                Rename_offers_names_filters_them_and_commits_the_editable_name(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("live and postfix templates expand where they belong, fill their variables and wrap what they follow", () =>
            {
                Live_and_postfix_templates_expand_where_they_belong_fill_their_variables_and_wrap_what_they_follow(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a live template ends when its editor shows another file, and Enter there breaks the line", () =>
            {
                A_live_template_ends_when_its_editor_shows_another_file_and_enter_there_breaks_the_line(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("Extend Selection grows through the code around the caret, and Shrink takes it back", () =>
            {
                Extend_selection_grows_through_the_code_around_the_caret_and_shrink_takes_it_back(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("type and parameter name hints show, make room, step as one place and go with Settings", () =>
            {
                Type_and_parameter_name_hints_show_where_Rider_shows_them_make_room_step_as_one_place_and_go_with_Settings(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("with both kinds of hint off no hints are asked for, and turning one on brings its hints at once", () =>
            {
                With_both_kinds_of_hint_off_no_hints_are_asked_for_and_turning_one_on_brings_its_hints_at_once(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("through MCP an action with choices lists them, asks for one and applies the one named", () =>
                Through_mcp_an_action_with_choices_lists_them_asks_for_one_and_applies_the_one_named(window, defaults));
        }
        finally
        {
            window.Close();
        }
        Flow.StepApart("a file renamed from plain text into C# gets its light bulb, the caret where it was", () => new CodeAssistTests(project),
            t => t.A_file_renamed_from_plain_text_into_csharp_gets_its_light_bulb_the_caret_where_it_was());
    }

    /// <summary>What the window says of the code around the caret, in one window on Program.cs: the status bar's path names
    /// the file and the member the caret is in; resting the pointer on a method shows a card with its signature, which the
    /// pointer reaches and copies from; File Structure lists the file's members, opens on the caret's and filters keeping
    /// their type; and Go to Symbol finds a member in another file by name and goes to it.</summary>
    private void The_path_a_hover_card_file_structure_and_go_to_symbol_name_the_code_and_go_to_it(MainWindow window)
    {
        WithoutNavigationBar(window);
        Open(window, "Program.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "Helper.Tw");
        Ui.WaitFor(() => window.Breadcrumbs.Count == 3, "the member the caret is in");
        Assert.Equal(["Program.cs", "Program", "Main()"], window.Breadcrumbs);
        editor.GoTo(new TextPosition(1, 0));
        Ui.Settle();
        Assert.Equal(["Program.cs", "Program"], window.Breadcrumbs);

        int at = editor.Document.Snapshot.ToString().IndexOf("Twice", StringComparison.Ordinal) + 2;
        Point point = Ui.RestOn(editor, at);
        Ui.WaitFor(() => window.Assist.HoverText is not null, "the hover card");
        Assert.Contains("int Helper.Twice(int value)", window.Assist.HoverText, StringComparison.Ordinal);
        TheCardIsReachedSelectedAndCopied(window, editor, point);
        window.MouseMove(new Point(1, 1), Avalonia.Input.RawInputModifiers.None);
        Ui.Settle();

        editor.GoTo(new TextPosition(4, 8));
        Ui.Run(window, AppActions.FileStructure);
        SymbolPopup structure = Assert.IsType<SymbolPopup>(window.Popup);
        Ui.WaitFor(() => structure.IsSettled && structure.Rows.Count > 0, "the file's outline");
        Assert.Equal([("Program", 0), ("Main()", 1)], structure.Rows.Select(r => (r.Name, r.Depth)));
        Assert.Equal(": void", structure.Rows[1].Detail?.English);
        Assert.Equal("Main()", structure.Selected?.Name);
        window.KeyTextInput("Ma");
        Ui.WaitFor(() => structure.IsSettled && structure.Rows.Count == 2, "the filtered outline");
        Ui.Press(window, "Enter");
        Assert.Equal(2, editor.CaretPosition.Line);

        Ui.Run(window, AppActions.GoToSymbol);
        SymbolPopup popup = Assert.IsType<SymbolPopup>(window.Popup);
        window.KeyTextInput("Twic");
        Ui.WaitFor(() => popup.Rows.Any(r => r.Name.StartsWith("Twice", StringComparison.Ordinal)), "the server's symbols for what was typed");
        SymbolRow twice = popup.Rows.First(r => r.Name.StartsWith("Twice", StringComparison.Ordinal));
        Assert.Equal("Helper", twice.Detail?.English);
        Assert.Equal("Helper.cs:3", twice.Where?.English);

        Ui.Press(window, "Enter");
        Assert.Null(window.Popup);
        Assert.Equal(PathNames.Canonical(project.PathOf("Helper.cs")), window.EditorArea.Active?.Path);
        Assert.Equal(2, window.EditorArea.CodeEditor.CaretPosition.Line);
    }

    /// <summary>Toggle Method Breakpoint on a method taking a type by a global alias another file declares sets the breakpoint
    /// at once, then names the parameter by the type the server says the alias stands for, which the debugger's metadata has;
    /// toggled again there, the breakpoint so named goes.</summary>
    private void A_method_breakpoint_names_a_parameter_of_a_global_alias_by_the_type_the_server_says_it_stands_for(MainWindow window)
    {
        Open(window, "Ledger.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.WaitFor(() => window.CSharpService?.IsReady == true, () => $"the language server, {window.CSharpService?.State}");
        Ui.PlaceAfter(editor, "Po");
        Assert.True(window.Perform(AppActions.ToggleMethodBreakpoint), $"Toggle Method Breakpoint did not run: {Ui.Said(window)}");
        string Named() => string.Join(", ", window.Debugger.Breakpoints.Methods.Select(m => m.Name));
        Ui.WaitFor(() => Named() == "Ledger.Post(global::System.Guid, int)", () => $"the breakpoint named by the alias's type, not [{Named()}]");
        Assert.Equal(2, Assert.Single(window.Debugger.Breakpoints.Methods).Line);
        Assert.True(window.Perform(AppActions.ToggleMethodBreakpoint), $"Toggle Method Breakpoint did not run again: {Ui.Said(window)}");
        Assert.True(window.Debugger.Breakpoints.Methods.Count == 0, $"Toggle Method Breakpoint again left [{Named()}]");
    }

    /// <summary>File Structure finds members by their kind's words as well as their names: ctor a constructor, prop a property,
    /// meth (a method's word begun) the methods, and a kind's word before a name that kind's of that name, each under its type;
    /// an agent's outline of the file calls each member what File Structure does, the constructor a constructor.</summary>
    private void File_structure_finds_members_by_their_kinds_words_beside_their_names_alone_or_before_a_name_and_an_agents_outline_names_the_same_kinds(MainWindow window)
    {
        WithoutNavigationBar(window);
        Open(window, "Worker.cs");
        (string Typed, Passenger.Lsp.SymbolKind Kind, int Count)[] asked = [("ctor", Passenger.Lsp.SymbolKind.Constructor, 1),
            ("prop", Passenger.Lsp.SymbolKind.Property, 1), ("meth", Passenger.Lsp.SymbolKind.Method, 2), ("method Re", Passenger.Lsp.SymbolKind.Method, 1)];
        foreach ((string typed, Passenger.Lsp.SymbolKind kind, int count) in asked)
        {
            Ui.Run(window, AppActions.FileStructure);
            SymbolPopup structure = Assert.IsType<SymbolPopup>(window.Popup);
            Ui.WaitFor(() => structure.IsSettled && structure.Rows.Count > 0, "the file's outline");
            window.KeyTextInput(typed);
            string Listed() => string.Join(", ", structure.Rows.Select(r => $"{r.Name} ({r.Kind})"));
            Ui.WaitFor(() => structure.IsSettled && structure.Rows.Count == count + 1, () => $"File Structure for '{typed}' to list {count} under Worker, not [{Listed()}]");
            Assert.True(structure.Rows[0] is { Name: "Worker", Depth: 0 } && structure.Rows.Skip(1).All(r => r.Kind == kind),
                $"File Structure for '{typed}' listed [{Listed()}], not Worker's {kind} members under it");
            Ui.Press(window, "ESCAPE");
        }

        string outline = Await(new Passenger.App.Mcp.PassengerTools(window).Outline("Worker.cs"), "the outline an agent asks for");
        Assert.True(outline.Contains("\n  Worker() (constructor, line 3)\n", StringComparison.Ordinal) && outline.Contains("\n  Run(int) : void (method, line 11)\n", StringComparison.Ordinal),
            $"An agent's outline of Worker.cs did not call its constructor a constructor and Run a method, as File Structure does:\n{outline}");
    }

    /// <summary>The hover card under the word at <paramref name="word"/> takes the pointer: crossed to from its word, it
    /// stays past the pause it waits before going; its code dragged over is selected and Copy's keys copy that, its menu
    /// offers Copy while the card stays, and Escape takes the card away, the editor having its keys back (#2259).</summary>
    private static void TheCardIsReachedSelectedAndCopied(MainWindow window, CodeEditor editor, Point word)
    {
        Border card = window.Assist.HoverCard!;
        SelectableTextBlock code = card.GetVisualDescendants().OfType<ColouredCode>().Single(c => c.Code.Contains("Twice", StringComparison.Ordinal))
            .GetVisualDescendants().OfType<SelectableTextBlock>().Single();
        Point from = code.TranslatePoint(new Point(1, code.Bounds.Height / 2), window)!.Value;
        Point to = code.TranslatePoint(new Point(code.Bounds.Width - 1, code.Bounds.Height / 2), window)!.Value;
        // Along its word the card neither goes nor is placed again (#2415).
        Point placed = card.TranslatePoint(default, window)!.Value;
        window.MouseMove(word + new Point(4, 0), Avalonia.Input.RawInputModifiers.None);
        Ui.Hold(TimeSpan.FromMilliseconds(400), "past the pause a card waits once the pointer left its word");
        Assert.True(window.Assist.HoverCard == card, "The hover card went as the pointer moved along the word it is of, so it can never be reached");
        Ui.Hold(TimeSpan.FromMilliseconds(300), "past the rest that asks for a card");
        Assert.True(window.Assist.HoverCard == card && card.TranslatePoint(default, window) == placed,
            $"The hover card was placed again from {placed} to {card.TranslatePoint(default, window)} as the pointer rested on along the word it is of");
        // Across the gap between the word's line and the card, onto it.
        window.MouseMove(new Point(word.X, card.TranslatePoint(default, window)!.Value.Y - 1), Avalonia.Input.RawInputModifiers.None);
        window.MouseMove(from, Avalonia.Input.RawInputModifiers.None);
        Ui.Hold(TimeSpan.FromMilliseconds(600), "past the pause a card waits once the pointer left its word");
        Assert.True(window.Assist.HoverCard == card, "The hover card went as the pointer crossed from its word onto it, so nothing on it can be selected");

        Ui.Drag(window, from, to);
        string selected = code.SelectedText;
        Assert.True(selected.Length > 0 && "int Helper.Twice(int value)".Contains(selected, StringComparison.Ordinal) && window.Assist.HoverCard == card,
            $"A drag over the card's code selected [{selected}], the card {(window.Assist.HoverCard == card ? "still" : "no longer")} shown");
        Ui.Press(window, Ui.Command("C"));
        Assert.True(Ui.Clipboard(window) == selected, $"Copy's keys on the card's selected [{selected}] left [{Ui.Clipboard(window)}] on the clipboard");

        Ui.RightClick(code, new Point(code.Bounds.Width / 2, code.Bounds.Height / 2));
        MenuFlyout menu = Assert.IsType<MenuFlyout>(code.ContextFlyout);
        Assert.True(menu.IsOpen && menu.Items.OfType<MenuItem>().Any(item => item.Header as string == "Copy" && item.IsEffectivelyEnabled),
            $"A right click on the card's selected code opened [{string.Join(", ", menu.Items.OfType<MenuItem>().Select(i => $"{i.Header}{(i.IsEffectivelyEnabled ? string.Empty : " (greyed)")}"))}], open: {menu.IsOpen}");
        Ui.Hold(TimeSpan.FromMilliseconds(600), "past the pause a card waits once the pointer and the keys left it");
        Assert.True(window.Assist.HoverCard == card, "The hover card went while its menu was open");
        menu.Hide();
        Ui.Settle();
        Ui.Press(window, "ESCAPE");
        Ui.WaitFor(() => window.Assist.HoverCard is null, "the card gone at Escape");
        Assert.True(editor.IsKeyboardFocusWithin, $"Escape on the hover card left the editor without its keys, which {window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"} has");
    }

    private void A_hovers_signature_shows_the_attributes_declared_on_the_symbol_and_its_parameters_those_out_of_reach_or_the_compilers_left_out_and_what_trimming_requires_after_its_documentation(MainWindow window)
    {
        WithoutNavigationBar(window);
        CodeEditor editor = window.EditorArea.CodeEditor;
        string text = editor.Document.Snapshot.ToString();

        Assert.Contains("[CachePolicy(\"cache\")]", Hover("Cache cache", "Cache"), StringComparison.Ordinal);
        Assert.StartsWith("[CachePolicy(\"cache\")]\nCache.Cache([CachePolicy(\"capacity\")] int capacity)",
            Hover("new Cache(2)", "Cache"), StringComparison.Ordinal);
        Assert.Contains("[CachePolicy(\"property\")]", Hover("cache.Count", "Count"), StringComparison.Ordinal);
        string field = Hover("cache.Capacity", "Capacity");
        Assert.Contains("[CachePolicy(\"field\", Slots = new int[]", field, StringComparison.Ordinal);
        Assert.Contains("[CachePolicy(\"event\")]", Hover("cache.Changed", "Changed"), StringComparison.Ordinal);

        string first = Hover("cache.Clear(1)", "Clear");
        const string declaration = "[CachePolicy(\"short\", Priority = 2)]\n[Description(\"Evicts entries\")]\n"
            + "void Cache.Clear([CachePolicy(\"count\", Priority = 1)] int count, [CachePolicy(\"scope\")] [string scope = \"default\"])";
        ColouredCode code = Assert.Single(window.Assist.HoverCard!.GetVisualDescendants().OfType<ColouredCode>());
        Assert.StartsWith(declaration, code.Code, StringComparison.Ordinal);
        Assert.True(code.TryFindResource(TokenKeys.Syntax_String, code.ActualThemeVariant, out object? stringBrush));
        Assert.True(code.TryFindResource(TokenKeys.Syntax_Number, code.ActualThemeVariant, out object? numberBrush));
        IBrush stringColour = Assert.IsAssignableFrom<IBrush>(stringBrush);
        IBrush numberColour = Assert.IsAssignableFrom<IBrush>(numberBrush);
        Assert.Contains(code.Runs, run => run.Text == "\"short\"" && run.Foreground == stringColour);
        Assert.Contains(code.Runs, run => run.Text == "\"count\"" && run.Foreground == stringColour);
        Assert.Contains(code.Runs, run => run.Text == "2" && run.Foreground == numberColour);
        Assert.Contains("Clears the requested number of entries.", first, StringComparison.Ordinal);
        Assert.DoesNotContain("[CachePolicy(\"named\")]", first, StringComparison.Ordinal);

        string second = Hover("cache.Clear(\"key\")", "Clear");
        Assert.StartsWith("[CachePolicy(\"named\")]\nvoid Cache.Clear([CachePolicy(\"key\")] string key)", second, StringComparison.Ordinal);

        Assert.StartsWith("void Cache.Set([CachePolicy(\"value\", Slots = new int[] { 1, 2 })] int @class)",
            Hover("cache.Set(3)", "Set"), StringComparison.Ordinal);
        Assert.StartsWith("(int value, int size) Cache.Pair([CachePolicy(\"pair\")] (int, int) value)",
            Hover("cache.Pair((1, 2))", "Pair"), StringComparison.Ordinal);
        Assert.StartsWith("[CachePolicy(\"extend\")]\n(extension) void Cache.Extend([CachePolicy(\"size\")] int size)",
            Hover("cache.Extend(3)", "Extend"), StringComparison.Ordinal);

        string plain = Hover("cache.Reset()", "Reset");
        Assert.True(plain.StartsWith("void Cache.Reset()", StringComparison.Ordinal) && !plain.Contains("[CachePolicy", StringComparison.Ordinal),
            $"A method's hover shows an attribute its caller could not name, a private one of its class:\n{plain}");

        string load = Hover("cache.Load()", "Load");
        Assert.True(load.StartsWith("[RequiresAssemblyFiles]\nvoid Cache.Load()", StringComparison.Ordinal)
            && load.EndsWith($")\n{Headed(App.CSharp.AssistWords.RequiredTrimmed)}\n  Reads every type https://example.invalid/trimming", StringComparison.Ordinal),
            $"A method's hover loses what its trimming warning says or links to, or a requirement given no words:\n{load}");
        // Its address is a link, opened as every link the window opens is.
        MarkdownText warned = window.Assist.HoverCard!.GetVisualDescendants().OfType<MarkdownText>().Last();
        Uri address = new("https://example.invalid/trimming");
        Assert.Equal([("https://example.invalid/trimming", address)], warned.Links);
        Ui.Click(warned, warned.PointOf(address));
        Assert.Equal([address], window.Browsed);
        Ui.Press(window, "ESCAPE");

        // A library's method (#3093): the hover card heads what it requires as the server heads its own parts, in one text.
        string card = AssertSaidAfter(Hover("JsonSerializer.Deserialize", "Deserialize"), "hover card", Headed);
        Assert.True(card.Contains("\n\nExceptions:\n  ", StringComparison.Ordinal) && card.Contains($"\n\n{Headed(App.CSharp.AssistWords.RequiredTrimmed)}\n  JSON", StringComparison.Ordinal)
            && window.Assist.HoverCard!.GetVisualDescendants().OfType<MarkdownText>().Count() == 1
            && !window.Assist.HoverCard!.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Classes.Contains(StyleClasses.Strong)),
            $"The hover card heads what trimming requires otherwise than the server heads its exceptions:\n{card}");
        window.MouseMove(new Point(1, 1), Avalonia.Input.RawInputModifiers.None);
        Ui.WaitFor(() => window.Assist.HoverText is null, "the hover card closed");
        Ui.PlaceAfter(editor, "JsonSerializer.Deser");
        editor.Focus();
        Ui.Run(window, AppActions.QuickDocumentation);
        Ui.WaitFor(() => window.Assist.HoverText?.Contains(App.CSharp.AssistWords.DocumentedParameters.Shown, StringComparison.Ordinal) == true,
            () => $"Deserialize's whole documentation at Quick Documentation, not {window.Assist.HoverText ?? "no card"}");
        string whole = AssertSaidAfter(window.Assist.HoverText!, "Quick Documentation", heading => heading.Shown);
        Assert.True(whole.IndexOf(App.CSharp.AssistWords.DocumentedExceptions.Shown, StringComparison.Ordinal) < whole.IndexOf(App.CSharp.AssistWords.RequiredTrimmed.Shown, StringComparison.Ordinal),
            $"Quick Documentation says what trimming requires ahead of the documentation's own parts:\n{whole}");

        static string Headed(Words heading) => App.CSharp.AssistWords.HoverHeading(heading).Shown;

        // The card's words: the signature first, no compiler's attribute, then each requirement once after the summary.
        string AssertSaidAfter(string said, string card, Func<Words, string> heading)
        {
            int summary = said.IndexOf("Parses the text representing a single JSON value", StringComparison.Ordinal);
            int trimmed = said.IndexOf(heading(App.CSharp.AssistWords.RequiredTrimmed) + "\n", StringComparison.Ordinal);
            int native = said.IndexOf(heading(App.CSharp.AssistWords.RequiredAheadOfTime) + "\n", StringComparison.Ordinal);
            Assert.True(said.StartsWith("int[]? System.Text.Json.JsonSerializer.Deserialize<int[]>(", StringComparison.Ordinal) && !said.Contains("[Nullable", StringComparison.Ordinal)
                && !said.Contains("[Requires", StringComparison.Ordinal), $"The {card} on a library's method leads with or lists the attributes its compiler wrote:\n{said}");
            Assert.True(summary > 0 && summary < trimmed && trimmed < native
                && Count("Use the overload that takes a JsonTypeInfo") == 1 && Count("might need runtime code generation") == 1,
                $"The {card} says what trimming and native AOT require ahead of the method's documentation, or more than once:\n{said}");
            return said;

            int Count(string words) => said.Split(words).Length - 1;
        }

        string Hover(string usage, string name)
        {
            window.MouseMove(new Point(1, 1), Avalonia.Input.RawInputModifiers.None);
            Ui.WaitFor(() => window.Assist.HoverText is null, "the previous hover card has closed");
            int offset = text.IndexOf(usage, StringComparison.Ordinal) + usage.IndexOf(name, StringComparison.Ordinal) + 1;
            Ui.RestOn(editor, offset);
            Ui.WaitFor(() => window.Assist.HoverText is not null, $"the hover for {usage}");
            return window.Assist.HoverText!;
        }
    }

    private void Hover_signature_links_go_to_their_own_declarations(MainWindow window)
    {
        WithoutNavigationBar(window);
        Open(window, "OrderCall.cs");
        foreach ((string name, string file, TextPosition declaration) in new (string, string, TextPosition)[]
        {
            ("Order", "Order.cs", new TextPosition(0, 13)),
            ("GetOrder", "OrderService.cs", new TextPosition(3, 24)),
            ("Customer", "Customer.cs", new TextPosition(0, 13)),
        })
        {
            window.OpenFile(project.PathOf("OrderCall.cs"));
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            int at = editor.Document.Snapshot.ToString().IndexOf("GetOrder", StringComparison.Ordinal) + 2;
            Point word = Ui.RestOn(editor, at);
            Ui.WaitFor(() => window.Assist.HoverText?.Contains("GetOrder(Customer", StringComparison.Ordinal) == true, "the chosen overload in the hover card");

            Border card = window.Assist.HoverCard!;
            ColouredCode code = card.GetVisualDescendants().OfType<ColouredCode>().Single();
            SelectableTextBlock text = code.GetVisualDescendants().OfType<SelectableTextBlock>().Single();
            Assert.Contains('\n', code.Shown);
            Assert.DoesNotContain(code.Runs, run => run.TextDecorations?.Count > 0);
            Rect hit = BoundsOf(name);
            Point link = hit.Center;
            Point[] underline = InkBelow(hit);
            Point[] neighbour = InkBelow(BoundsOf(name == "Order" ? "GetOrder" : "Order"));
            Color[] resting = Ui.Pixels(window, underline);
            Color[] neighbourResting = Ui.Pixels(window, neighbour);
            window.MouseMove(new Point(word.X, card.TranslatePoint(default, window)!.Value.Y - 1), Avalonia.Input.RawInputModifiers.None);
            window.MouseMove(text.TranslatePoint(link, window)!.Value, Avalonia.Input.RawInputModifiers.None);
            Ui.Settle();
            Assert.Same(card, window.Assist.HoverCard);
            Assert.False(resting.SequenceEqual(Ui.Pixels(window, underline)), $"There was no underline while pointing at {name}");
            Assert.Equal(neighbourResting, Ui.Pixels(window, neighbour));
            window.MouseMove(text.TranslatePoint(BoundsOf("(").Center, window)!.Value, Avalonia.Input.RawInputModifiers.None);
            Ui.Settle();
            Assert.Equal(resting, Ui.Pixels(window, underline));

            if (name == "Order")
            {
                Point from = text.TranslatePoint(new Point(hit.Left + 1, hit.Center.Y), window)!.Value;
                Point to = text.TranslatePoint(new Point(hit.Right - 1, hit.Center.Y), window)!.Value;
                Ui.Drag(window, from, to);
                Assert.Same(card, window.Assist.HoverCard);
                Assert.NotEmpty(text.SelectedText);
                Assert.Contains(text.SelectedText, name, StringComparison.Ordinal);
                Ui.Press(window, Ui.Command("C"));
                Assert.Equal(text.SelectedText, Ui.Clipboard(window));
            }

            Ui.Click(text, link);
            Ui.WaitFor(() => window.EditorArea.Active?.Path == PathNames.Canonical(project.PathOf(file)), $"the declaration of {name}");
            Assert.Equal(declaration, window.EditorArea.CodeEditor.CaretPosition);

            Rect BoundsOf(string label)
            {
                int start = code.Shown.IndexOf(label, StringComparison.Ordinal);
                return text.TextLayout.HitTestTextRange(start, label.Length).First().Translate(new Vector(text.Padding.Left, text.Padding.Top));
            }

            Point[] InkBelow(Rect bounds) => [.. new double[] { 0.5, 1, 1.5 }.Select(inset =>
                text.TranslatePoint(new Point(bounds.Center.X, bounds.Bottom - inset), window)!.Value)];
        }
    }

    /// <summary>Where the status bar's path is drawn.</summary>
    private static Control PathHost(MainWindow window) => window.GetVisualDescendants().OfType<Control>().First(c => c.Name == "BreadcrumbHost");

    /// <summary>A window with the navigation bar turned off, so the status bar's path names the type and member the caret is
    /// in, which these tests read there.</summary>
    private static MainWindow WithoutNavigationBar(MainWindow window)
    {
        window.ApplySettings(window.Settings with { ShowNavigationBar = false });
        Ui.Settle();
        return window;
    }

    /// <summary>What marks a part of the path its edge cuts, as <see cref="DrawnPath"/> reads it.</summary>
    private const string CutMark = " (cut by the path's edge)";

    /// <summary>The status bar's path as it draws it, part by part: each part's words as laid out, those the path's edge cuts
    /// marked so, those it lays outside its room left out.</summary>
    private static string[] DrawnPath(MainWindow window)
    {
        Control host = PathHost(window);
        return [.. host.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.FindAncestorOfType<Button>() is not null)
            .Select(t => (Text: Ui.Drawn(t), At: t.TranslatePoint(default, host) ?? default, t.Bounds.Width))
            .Where(t => t.At.X + t.Width > 0.5 && t.At.X < host.Bounds.Width - 0.5)
            .Select(t => t.At.X < -0.5 || t.At.X + t.Width > host.Bounds.Width + 0.5 ? t.Text + CutMark : t.Text)];
    }

    /// <summary>A file shown before its folder's language server has it names the member the caret is in once the server
    /// does, though nothing changes after: here a file opened alone, its folder opened after, on a server already loaded
    /// (the one the class's last window left), which is ready before the file is opened in it.</summary>
    private void A_file_shown_before_its_folders_server_has_it_names_the_member_the_caret_is_in_once_it_does()
    {
        MainWindow first = project.Open(file: null);
        int warm = first.CSharpService!.Session!.Server.ProcessId;
        first.Close();
        MainWindow window = new() { Width = 1200, Height = 800, Autosaves = false, WarmServer = project.Server, StateFolder = TestFolders.Create("assist-state-") };
        window.Show();
        WithoutNavigationBar(window);
        window.OpenFile(project.PathOf("Program.cs"));
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "Helper.Tw");
        Ui.Settle();
        Assert.Equal(["Program.cs"], window.Breadcrumbs);

        window.OpenFolder(project.Folder);
        Ui.WaitFor(() => window.CSharpService is { IsReady: true } && window.CSharpService.For(window.EditorArea.Active!)?.Lsp is not null,
            "the language server to have the file");
        Assert.Equal(warm, window.CSharpService!.Session!.Server.ProcessId);
        Ui.Settle();
        Assert.True(window.Breadcrumbs.SequenceEqual(["Program.cs", "Program", "Main()"]),
            $"Once the language server had the file, the status bar's path named [{string.Join(" › ", window.Breadcrumbs)}], not the member the caret is in");
        window.Close();
    }

    /// <summary>Go to Symbol lists the solution's own declarations first, never a source generator's part of one of them: a
    /// [GeneratedRegex] method is found in its own file alone, the name typed whole first, its type named by its start next,
    /// and what only the generator declares comes after, said to be generated, nothing at a path no file is at; Go to
    /// Everything ranks the name typed whole first too, before the type and the file named by its start (#2642).</summary>
    private void Go_to_Symbol_lists_a_generated_methods_own_declaration_alone_and_what_only_a_generator_wrote_after(MainWindow window)
    {
        Open(window, "Words.cs");
        Ui.Run(window, AppActions.GoToSymbol);
        SymbolPopup popup = Assert.IsType<SymbolPopup>(window.Popup);
        window.KeyTextInput("Word");
        Ui.WaitFor(() => popup.IsSettled && popup.Rows.Any(r => r.Where?.English.StartsWith("Words.cs:", StringComparison.Ordinal) == true),
            () => $"Word's own declaration among the server's symbols: [{string.Join(", ", popup.Rows.Select(r => $"{r.Name} {r.Where}"))}]");
        SymbolRow[] rows = [.. popup.Rows];
        string Listed() => string.Join(", ", rows.Select(r => $"{r.Name} {r.Where}"));
        Assert.True(rows.Count(r => r.Name.StartsWith("Word(", StringComparison.Ordinal) || r.Name == "Word") == 1
            && rows.SkipWhile(r => r.Generated is null).All(r => r.Generated is not null && r.Where?.English.Contains(".g.cs (generated):", StringComparison.Ordinal) == true),
            $"Go to Symbol listed the method more than once, or a generator's symbol before the person's or unsaid: {Listed()}");
        Assert.DoesNotContain(rows, r => r.Where is { } where && where.English.StartsWith('/'));
        Assert.True(rows is [{ Name: "Word" or "Word()" }, { Name: "Words" }, ..], $"Go to Symbol did not list the method typed whole first and its type after it: {Listed()}");
        Ui.Press(window, "ESCAPE");

        Ui.Run(window, AppActions.GoToEverything);
        SymbolPopup everything = Assert.IsType<SymbolPopup>(window.Popup);
        window.KeyTextInput("Word");
        Ui.WaitFor(() => everything.IsSettled && everything.Rows.Any(r => r.Kind == SymbolRow.FileKind && r.Name == "Words.cs") && everything.Rows.Any(r => r.Name == "Words"),
            () => $"Words.cs and its symbols in Go to Everything: [{string.Join(", ", everything.Rows.Select(r => $"{r.Name} {r.Where}"))}]");
        string[] ranked = [.. everything.Rows.Select(r => r.Name)];
        Assert.True(ranked is ["Word" or "Word()", "Words", "Words.cs", ..], $"Go to Everything ranked [{string.Join(", ", ranked)}], where the method typed whole comes first, then its type and its file by their length");
        Ui.Settle();
        double[] starts = [.. everything.GetVisualDescendants().OfType<FoundName>().Where(n => n.IsEffectivelyVisible && n.Text is "Words" or "Words.cs")
            .Select(n => n.TranslatePoint(default, everything)!.Value.X).Distinct()];
        Assert.True(starts.Length == 1, $"In Go to Everything a type's name and a file's begin at {string.Join(" and ", starts)}, where the names line up (#3568)");
    }

    /// <summary>Search Everywhere lists, from three columns on (two wide characters), the lines holding what was typed after
    /// its symbols and files, as Find in Files finds them: a string's and a .resx value's, never a dependency's, a match far
    /// along its line drawn in its row there and in Find in Files, a file of another's name told apart as its symbols are; the
    /// heading is passed over by the keys, a line chosen opens with its match selected, and the keymap's Find in Files keys
    /// carry the query on to Find in Files, which lists the same lines (#3077).</summary>
    private void Search_everywhere_lists_the_lines_of_text_that_hold_what_was_typed_after_its_symbols_and_files_as_find_in_files_finds_them()
    {
        const string said = "Shipping label printed at the depot";
        foreach (string folder in (string[])[Path.Combine("node_modules", "courier"), "Billing", "Catalog"])
        {
            Directory.CreateDirectory(project.PathOf(folder));
        }
        project.Write(
        [
            ("Shipping.cs", $"static class Shipping\n{{\n    public const string Note = \"{said}\";\n}}\n"),
            ("Strings.resx", $"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<root>\n  <data name=\"Printed\" xml:space=\"preserve\">\n    <value>{said}.</value>\n  </data>\n</root>\n"),
            (Path.Combine("node_modules", "courier", "index.js"), $"module.exports = \"{said}\";\n"),
            ("Far.cs", $"static class Far\n{{\n    public static readonly string[] Steps = [\"weigh the goods\", \"count the goods\", \"declare what the crate holds\", \"seal the crate\", \"{said}\"];\n}}\n"),
            (Path.Combine("Billing", "Pricing.cs"), "namespace Billing;\n\npublic static class Pricing\n{\n    // 注文の値段\n}\n"),
            (Path.Combine("Catalog", "Pricing.cs"), "namespace Catalog;\n\npublic static class Pricing\n{\n}\n"),
        ]);
        MainWindow window = project.Open("Program.cs");
        try
        {
            Ui.Run(window, AppActions.GoToEverything);
            SymbolPopup popup = Assert.IsType<SymbolPopup>(window.Popup);
            string Listed() => string.Join(", ", popup.Rows.Select(r => $"{r.Kind}:{(r.Kind == SymbolRow.TextKind ? r.Where?.English : r.Name)}"));
            window.KeyTextInput("la");
            Ui.Settle();
            Assert.True(!popup.Rows.Any(r => r.Kind is SymbolRow.TextKind or SymbolRow.GroupKind), $"Two characters typed searched the text: {Listed()}");

            TaskCompletionSource searched = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Task searching = window.HoldNextEverywhereSearch(searched.Task);
            window.KeyTextInput("bel printed");
            Ui.PumpUntil(() => searching.IsCompleted && popup.Rows.Count > 0, "the text's search, held as it begins, said under the Text heading");
            string? meanwhile = popup.Rows is [{ Kind: SymbolRow.GroupKind } only] ? $"{only.Detail?.English}: {only.Where?.English}" : Listed();
            searched.SetResult();
            Assert.True(meanwhile == "Text: Searching…" && popup.Said is null, $"While the text was searched, nothing else found, the popup listed [{meanwhile}] and said '{popup.Said}', where the Text heading says it searches");
            Ui.WaitFor(() => popup.Rows.Any(r => r.Kind == SymbolRow.TextKind), () => $"the lines holding the label's words: [{Listed()}]");
            string[] lines = [.. popup.Rows.Where(r => r.Kind == SymbolRow.TextKind).Select(r => r.Where!.English)];
            Assert.True(lines.Order(StringComparer.Ordinal).SequenceEqual(["Far.cs:3", "Shipping.cs:3", "Strings.resx:4"]),
                $"The Text group listed [{string.Join(", ", lines)}], where a string's line and a .resx value's are found and a dependency's folder is passed over as Find in Files passes it");
            Assert.True(DrawnLine(popup, row => row is SymbolRow { Kind: SymbolRow.TextKind } line && line.Path.EndsWith("Far.cs", StringComparison.Ordinal)) is var far && far.Contains("label printed", StringComparison.Ordinal),
                $"The line holding the label far along it drew '{far}', where its row is cut around the match so it stands in sight");
            Assert.True(popup.Rows is [{ Kind: SymbolRow.GroupKind }, ..] && popup.Rows[^1] is { Kind: SymbolRow.FindAllKind } carry && carry.Where?.Shown == ActionTips.Keys(AppActions.FindInFiles)?.Shown,
                $"The lines did not stand under their heading, then a row on to Find in Files naming the keymap's keys for it: [{Listed()}]");
            Assert.Equal(SymbolRow.TextKind, popup.Selected?.Kind);

            popup.Query = "Shipping";
            Ui.WaitFor(() => popup.IsSettled && popup.Rows.Any(r => r.Kind == SymbolRow.FileKind) && popup.Rows.Any(r => r.Kind == SymbolRow.TextKind),
                () => $"Shipping's symbol, its file and its lines: [{Listed()}]");
            int heading = popup.Rows.ToList().FindIndex(r => r.Kind == SymbolRow.GroupKind);
            Assert.True(heading > 0 && popup.Rows.Take(heading).All(r => r.Kind is not (SymbolRow.TextKind or SymbolRow.FindAllKind)) && popup.Rows.Take(heading).Any(r => r.Name == "Shipping"),
                $"The text matched came before the symbols and files ranked, or the type went missing: [{Listed()}]");
            popup.Selected = popup.Rows[heading - 1];
            Ui.Press(window, "DOWN");
            Assert.True(popup.Selected == popup.Rows[heading + 1], $"Down from the last symbol or file chose {popup.Selected?.Kind}, where it passes over the heading to the first line");
            SearchMatch match = popup.Selected!.Matched!.First;
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => window.EditorArea.Active?.Path == PathNames.Canonical(match.Path), $"{match.Name} opened at its line");
            CodeEditor editor = window.EditorArea.CodeEditor;
            string selected = editor.Document.Snapshot.GetText(editor.Selections.Primary.Start, editor.Selections.Primary.Length);
            Assert.True(selected == "Shipping" && editor.CaretPosition.Line == match.Line,
                $"The line chosen opened with '{selected}' selected on line {editor.CaretPosition.Line + 1}, where its match is selected on line {match.Line + 1}");

            Ui.Run(window, AppActions.GoToEverything);
            SymbolPopup again = Assert.IsType<SymbolPopup>(window.Popup);
            // It opens on the word the line chosen selected, whose lines may land first.
            again.Query = "label printed";
            Ui.WaitFor(() => again.Rows.Where(r => r.Kind == SymbolRow.TextKind).ToList() is { Count: > 0 } lines && lines.All(r => r.Matched!.LineText.Contains("label printed", StringComparison.Ordinal)),
                "the label's lines again");
            int listed = again.Rows.Count(r => r.Kind == SymbolRow.TextKind);
            Ui.Press(window, Ui.Shortcut(AppActions.FindInFiles));
            FindInFilesPopup find = Assert.IsType<FindInFilesPopup>(window.Popup);
            Ui.WaitFor(() => find.Searching.IsCompleted && find.Lines.Count > 0, () => $"Find in Files' lines; it says '{find.Status}'");
            Assert.True(find.Text == "label printed" && find.ScopeKind == SearchScopeKind.Solution && find.Lines.Count == listed,
                $"The keymap's Find in Files keys opened it on '{find.Text}' in {find.ScopeKind} with {find.Lines.Count} lines, where it takes the query over the whole solution and lists the {listed} the Text group did");
            Ui.Settle();
            Assert.True(DrawnLine(find, row => row is SearchLine line && line.Path.EndsWith("Far.cs", StringComparison.Ordinal)) is var found && found.Contains("label printed", StringComparison.Ordinal),
                $"Find in Files drew the line holding the label far along it as '{found}', where its row is cut around the match so it stands in sight");
            Ui.Press(window, "ESCAPE");

            // A file of another's name is told apart the one way, whether its symbol or its line is listed.
            Ui.Run(window, AppActions.GoToEverything);
            SymbolPopup named = Assert.IsType<SymbolPopup>(window.Popup);
            named.Query = "Pricing";
            Ui.WaitFor(() => named.IsSettled && named.Rows.Count(r => r.Name == "Pricing") == 2 && named.Rows.Count(r => r.Kind == SymbolRow.TextKind) == 2,
                () => $"both Pricing types and their lines: [{string.Join(", ", named.Rows.Select(r => $"{r.Kind}:{r.Name} {r.Where?.English}"))}]");
            // The two types ranked alike go by their places, whichever the server found first.
            string[] symbols = [.. named.Rows.Where(r => r.Name == "Pricing").Select(r => r.Where!.English)];
            string[] texts = [.. named.Rows.Where(r => r.Kind == SymbolRow.TextKind).Select(r => r.Where!.English).Order(StringComparer.Ordinal)];
            Assert.True(symbols.SequenceEqual(["Pricing.cs:3 (Billing)", "Pricing.cs:3 (Catalog)"]) && texts.SequenceEqual(symbols),
                $"The two Pricing.cs were told apart as [{string.Join(", ", symbols)}] among the symbols and [{string.Join(", ", texts)}] among the lines, where every row naming a line names it alike");
            named.Query = "注文";
            Ui.WaitFor(() => named.Rows.Any(r => r.Kind == SymbolRow.TextKind && r.Path.EndsWith("Pricing.cs", StringComparison.Ordinal)),
                () => $"the line two wide characters find, as three narrow ones do: [{string.Join(", ", named.Rows.Select(r => $"{r.Kind}:{r.Name} {r.Where?.English}"))}]");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The words a list's row of code draws for the item <paramref name="of"/> takes, as laid out in its room.</summary>
    private static string DrawnLine(Control list, Func<object?, bool> of) =>
        Ui.Drawn(list.GetVisualDescendants().OfType<TextBlock>().First(t => t.Classes.Contains(StyleClasses.Code) && t.IsEffectivelyVisible && of(t.DataContext)));

    /// <summary>The Syntax Tree window, at the right's top, shows the shown C# file's syntax as parsed: the node, token or
    /// trivia the selection is in is chosen a moment after it moves, the editor keeping the keys; a row clicked, or moved to
    /// by the keys, selects its code; a kind's description is its tip and its Properties' row; unsaved edits and another file
    /// are followed, an opened row staying open through an edit, the divider kept where dragged; a deep, long row reads whole
    /// once the tree is scrolled sideways to it; a file of no C# says so.</summary>
    private void The_syntax_tree_window_shows_the_shown_files_syntax_at_the_selection_follows_its_unsaved_edits_and_the_file_shown_and_a_row_chosen_selects_its_code()
    {
        const string code = "class Calculator\n{\n    int Combine(int left, int right)\n    {\n        // Combine the values.\n        return left + right;\n    }\n}\n";
        const string expression = "left + right";
        string folder = TestFolders.Create("syntax-tree-");
        string source = TestFolders.Write(folder, "Calculator.cs", code);
        TestFolders.Write(folder, "Other.cs", "record Other;\n");
        TestFolders.Write(folder, "Notes.txt", "plain text");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false, autosaves: false);
        try
        {
            window.OpenFile("Calculator.cs");
            Ui.Settle();
            Passenger.App.Docking.ToolWindow tool = Assert.Single(window.DockHost.Windows, w => w.Title.English == "Syntax Tree");
            Assert.Equal(Passenger.App.Docking.ToolAnchor.RightTop, tool.Anchor);
            CodeEditor editor = window.EditorArea.CodeEditor;
            int start = code.IndexOf(expression, StringComparison.Ordinal);
            editor.Selections = SelectionSet.Single(start + 1);
            Assert.True(window.Perform(AppActions.ShowSyntaxTree));
            Ui.Settle();
            Assert.Single(window.DockHost.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>(), b => Equals(b.Tag, tool.Id));
            Assert.Equal(Selection.At(start + 1), editor.Selections.Primary);
            TreeList tree = Assert.Single(tool.Content.GetVisualDescendants().OfType<TreeList>());
            PaneSplit panes = Assert.Single(tool.Content.GetVisualDescendants().OfType<PaneSplit>());
            Assert.True(panes.IsStacked);
            editor.Focus();
            Ui.WaitFor(() => SelectedKind(tree, "IdentifierToken"), "the identifier token at the caret");
            Assert.Same(editor, window.FocusManager?.GetFocusedElement());

            ListBoxItem identifierName = Assert.IsAssignableFrom<ListBoxItem>(tree.ContainerFromIndex(tree.SelectedIndex - 1));
            Assert.Contains(identifierName.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "IdentifierName");
            Ui.Click(identifierName);
            Ui.WaitFor(() => editor.Selections.Primary.Range == new TextRange(start, "left".Length), "the source span chosen from the identifier name");
            Ui.Settle();
            Assert.True(SelectedKind(tree, "IdentifierName"));

            editor.Focus();
            editor.Selections = SelectionSet.Single(new Selection(start + expression.Length, start));
            Ui.WaitFor(() => SelectedKind(tree, "AddExpression"), "the addition covering the backward selection");
            Assert.Equal(start, editor.Selections.Primary.Caret);
            Assert.Contains(tool.Content.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "BinaryExpressionSyntax");
            Assert.Contains(tool.Content.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == expression);
            const string description = "A binary + expression.";
            Assert.Contains(tool.Content.GetVisualDescendants().OfType<SelectableWords>(), text => text.Text == description);
            ListBoxItem addition = Assert.IsAssignableFrom<ListBoxItem>(tree.ContainerFromIndex(tree.SelectedIndex));
            AssertTip(addition, $"{description}\n{new Microsoft.CodeAnalysis.Text.TextSpan(start, expression.Length)}");
            Assert.True(tree.ContainerFromIndex(0)?.GetVisualDescendants().OfType<RowGlyphs>().Single().Turned);

            // From a row clicked the keys move on, each row they reach selecting its code: past the name's token to the plus.
            int operation = start + "left ".Length;
            ListBoxItem leftName = Assert.IsAssignableFrom<ListBoxItem>(tree.ContainerFromIndex(tree.SelectedIndex + 1));
            Ui.Click(leftName);
            Ui.Press(window, "down");
            Ui.Press(window, "down");
            Ui.WaitFor(() => editor.Selections.Primary.Start == operation && editor.Selections.Primary.Length == 1, "the plus operator selected in the editor by the keys");
            Assert.True(SelectedKind(tree, "PlusToken"));
            Assert.DoesNotContain(tool.Content.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "Description");
            ListBoxItem plus = Assert.IsAssignableFrom<ListBoxItem>(tree.ContainerFromIndex(tree.SelectedIndex));
            AssertTip(plus, new Microsoft.CodeAnalysis.Text.TextSpan(operation, 1).ToString());

            double initialTreeHeight = tree.Bounds.Height;
            Point divider = Ui.Centre(panes.Divider.Splitter, window);
            Ui.Drag(window, divider, divider - new Vector(0, 60));
            Ui.WaitFor(() => tree.Bounds.Height < initialTreeHeight - 40, "the lower property pane made taller by dragging");
            double resizedTreeHeight = tree.Bounds.Height;

            int comment = code.IndexOf("Combine the values", StringComparison.Ordinal);
            editor.Selections = SelectionSet.Single(comment);
            Ui.WaitFor(() => SelectedKind(tree, "SingleLineCommentTrivia"), "the comment trivia at the caret");

            // The parameters' row opened by the person, off the caret's path, stays open through an edit's new parse.
            ListBoxItem RowOf(string kind) => tree.GetVisualDescendants().OfType<ListBoxItem>()
                .First(item => item.GetVisualDescendants().OfType<TextBlock>().Any(text => text.Text == kind));
            bool Opened(string kind) => RowOf(kind).GetVisualDescendants().OfType<RowGlyphs>().Single().Turned;
            Ui.Click(RowOf("ParameterList"));
            Ui.Press(window, "right");
            Ui.WaitFor(() => Opened("ParameterList"), "the parameters' row opened by the keys");

            editor.Focus();
            editor.Selections = SelectionSet.Single(new Selection(operation, operation + 1));
            window.KeyTextInput("*");
            editor.Selections = SelectionSet.Single(new Selection(start, start + "left * right".Length));
            Ui.WaitFor(() => SelectedKind(tree, "MultiplyExpression"), "multiplication before saving");
            Assert.True(Opened("ParameterList"), "The parameters' row the person opened closed as the edit's new parse came, where it stays open");
            Assert.Contains(tool.Content.GetVisualDescendants().OfType<SelectableWords>(), text => text.Text == "A binary * expression.");
            Assert.Equal(code, File.ReadAllText(source));

            window.KeyTextInput("0");
            window.OpenFile("Other.cs");
            CodeEditor other = window.EditorArea.CodeEditor;
            other.Selections = SelectionSet.Single(1);
            Ui.WaitFor(() => SelectedKind(tree, "RecordKeyword"), "the record keyword in the newly active file");
            Ui.Settle();
            Assert.True(SelectedKind(tree, "RecordKeyword"));
            Assert.Equal(resizedTreeHeight, tree.Bounds.Height, precision: 1);

            window.DockHost.Hide(ToolWindowIds.SyntaxTree);
            window.OpenFile("Calculator.cs");
            window.EditorArea.CodeEditor.Selections = SelectionSet.Single(1);
            Assert.Equal(0, tree.ItemCount);
            Assert.True(window.Perform(AppActions.ShowSyntaxTree));
            Ui.WaitFor(() => SelectedKind(tree, "ClassKeyword"), "the active file's syntax after reopening the pane");
            Assert.Equal(resizedTreeHeight, tree.Bounds.Height, precision: 1);

            // A row deeper and longer than the narrowed tree is wide scrolls it sideways, and reads whole once scrolled to.
            Passenger.App.Docking.DockLayout standing = window.DockHost.Capture();
            window.DockHost.Apply(standing with { RightWidth = 200, Wide = null });
            window.EditorArea.CodeEditor.Selections = SelectionSet.Single(comment);
            Ui.WaitFor(() => SelectedKind(tree, "SingleLineCommentTrivia"), "the comment trivia at the caret in the narrowed tree");
            TextBlock commentKind = tree.ContainerFromIndex(tree.SelectedIndex)!.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == "SingleLineCommentTrivia");
            ScrollViewer rowsView = tree.GetVisualDescendants().OfType<ScrollViewer>().First();
            Avalonia.Controls.Presenters.ScrollContentPresenter rowsShown = rowsView.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ScrollContentPresenter>().First();
            Assert.True(rowsView.Extent.Width > rowsView.Viewport.Width + 0.5 && KindShown().Right > rowsShown.Bounds.Width + 0.5,
                $"The tree's rows run {rowsView.Extent.Width:0.#} wide in its {rowsView.Viewport.Width:0.#}, the comment's kind at {KindShown()}, so its row is cut rather than scrolled to");
            Point over = Ui.Centre(tree, window);
            for (int turn = 0; turn < 20 && KindShown().Right > rowsShown.Bounds.Width + 0.5; turn++)
            {
                window.MouseWheel(over, new Vector(-1, 0));
                Ui.Settle();
            }
            Assert.True(KindShown() is { Left: >= -0.5 } shown && shown.Right <= rowsShown.Bounds.Width + 0.5,
                $"Scrolled sideways to {rowsView.Offset.X:0.#}, the comment's row shows its kind at {KindShown()} in the tree's {rowsShown.Bounds.Width:0.#}, not whole");
            window.DockHost.Apply(standing);

            Rect KindShown() => new(commentKind.TranslatePoint(default, rowsShown) ?? default, new Size(commentKind.TextLayout.Width, commentKind.Bounds.Height));

            window.OpenFile("Notes.txt");
            Ui.WaitFor(() => !tree.IsEffectivelyVisible && tree.ItemCount == 0, "the empty state for a non-C# file");
        }
        finally
        {
            window.Close();
            TestFolders.Delete(folder);
        }

        static void AssertTip(Control row, string text) => Assert.Contains(row.GetVisualDescendants().OfType<Control>(), child => Equals(ToolTip.GetTip(child), text));

        static bool SelectedKind(TreeList tree, string kind) => tree.SelectedIndex >= 0
            && tree.ContainerFromIndex(tree.SelectedIndex)?.GetVisualDescendants().OfType<TextBlock>().Any(text => text.Text == kind) == true;
    }

    private void The_structure_window_shows_the_shown_files_outline_whenever_it_is_shown_and_once_the_server_has_the_file_and_follows_the_editor()
    {
        // A server started after the file opened, as a folder reopened with its files starts one.
        MainWindow window = new() { Width = 1200, Height = 800, Autosaves = false };
        window.Show();
        ClickStripe(window, ToolWindowIds.Structure);
        window.OpenFolder(project.Folder);
        window.OpenFile("Program.cs");
        Ui.WaitFor(() => window.CSharpService?.IsReady == true, "the language server to load the project", TimeSpan.FromMinutes(2));
        Ui.Settle();
        Assert.True(window.StructureView.Rows.Select(r => r.Name).SequenceEqual(["Program", "Main()"]),
            $"Structure, open as the folder opened, still showed [{string.Join(", ", window.StructureView.Rows.Select(r => r.Name))}] once the server had the file, not its members");
        window.Close();

        // Opened from its stripe once the server has the file: the class's warm server is as good as any for that.
        window = project.Open("Program.cs");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(4, 8));
        ClickStripe(window, ToolWindowIds.Structure);
        Assert.True(window.DockHost.IsShown(ToolWindowIds.Structure));
        Passenger.App.ToolWindows.StructureView structure = window.StructureView;
        Assert.True(structure.Rows.Select(r => r.Name).SequenceEqual(["Program", "Main()"]),
            $"Structure opened from its stripe showed [{string.Join(", ", structure.Rows.Select(r => r.Name))}], not the file's members");
        Assert.Equal("Main()", structure.Selected?.Name);

        window.OpenFile("Helper.cs");
        Ui.WaitFor(() => structure.Rows.FirstOrDefault()?.Name == "Helper", "the other file's outline");
        Assert.Contains(structure.Rows, r => r.Name == "Twice(int)");

        ClickStripe(window, ToolWindowIds.Structure);
        window.OpenFile("Program.cs");
        ClickStripe(window, ToolWindowIds.Structure);
        Assert.True(structure.Rows.FirstOrDefault()?.Name == "Program",
            $"Structure opened again showed [{string.Join(", ", structure.Rows.Select(r => r.Name))}], not Program.cs's members");
        window.Close();
    }

    /// <summary>Clicks a tool window's stripe button, as a person opens or closes it.</summary>
    private static void ClickStripe(MainWindow window, string id)
    {
        Avalonia.Controls.Primitives.ToggleButton button = window.DockHost.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().First(b => Equals(b.Tag, id));
        Ui.Click(button);
    }

    /// <summary>A named argument chosen by either key writes its colon where none follows the caret (the first) or takes the
    /// one there (the second), so the caret stands after one colon.</summary>
    private void Choosing_a_named_argument_writes_its_colon(MainWindow window, string key, bool existingColon)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "Helper.Twice(");
        editor.Focus();
        if (existingColon)
        {
            window.KeyTextInput(":");
            Ui.Press(window, "LEFT");
        }
        else
        {
            Ui.Press(window, "DELETE");
        }
        Ui.Run(window, AppActions.Complete);
        window.KeyTextInput("val");
        Ui.WaitFor(() => window.Assist.CompletionNarrowedBy == "val" && window.Assist.CompletionLabels.Contains("value:"), "the value: named argument in the narrowed list");
        foreach (string _ in window.Assist.CompletionLabels.TakeWhile(label => label != "value:"))
        {
            Ui.Press(window, "DOWN");
        }
        Assert.Equal("value:", window.Assist.CompletionChosen);
        Ui.Press(window, key);
        Ui.Settle();
        string line = editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line);
        Assert.Equal(existingColon ? "        int result = Helper.Twice(value:2);" : "        int result = Helper.Twice(value:);", line);
        Assert.Equal(line.IndexOf(':', StringComparison.Ordinal) + 1, editor.CaretPosition.Column);
    }

    /// <summary>An attribute's named argument chosen by either key keeps its " =": written after the name where none follows
    /// the caret, the caret after it (the first); where one follows, the list offers the name alone, which goes in before
    /// it (the second), so one " =" stands after the name either way.</summary>
    private void Choosing_an_attributes_named_argument_keeps_its_equals_sign(MainWindow window, string key, bool existingEquals)
    {
        Open(window, "Program.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "class Program\n{");
        editor.Focus();
        Ui.Press(window, "ENTER");
        window.KeyTextInput(existingEquals ? "[System.Obsolete( = \"Old\")]" : "[System.Obsolete()]");
        Ui.PlaceAfter(editor, "Obsolete(");
        editor.Focus();
        Ui.Run(window, AppActions.Complete);
        window.KeyTextInput("Diag");
        string named = existingEquals ? "DiagnosticId" : "DiagnosticId =";
        Ui.WaitFor(() => window.Assist.CompletionNarrowedBy == "Diag" && window.Assist.CompletionLabels.Contains(named),
            () => $"the {named} named argument in the narrowed list: {string.Join(", ", window.Assist.CompletionLabels.Take(8))}");
        foreach (string _ in window.Assist.CompletionLabels.TakeWhile(label => label != named))
        {
            Ui.Press(window, "DOWN");
        }
        Assert.Equal(named, window.Assist.CompletionChosen);
        Ui.Press(window, key);
        Ui.Settle();
        string line = editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line);
        Assert.Equal(existingEquals ? "    [System.Obsolete(DiagnosticId = \"Old\")]" : "    [System.Obsolete(DiagnosticId =)]", line);
        Assert.Equal(line.IndexOf("DiagnosticId", StringComparison.Ordinal) + named.Length, editor.CaretPosition.Column);
    }

    /// <summary>A declaration keyword chosen by either key takes the separator already after the caret (the first) or
    /// writes a space where none is (the next two), so the caret stands after one separator.</summary>
    private void Declaration_completion_leaves_the_caret_after_one_separator(MainWindow window, string key, string existing)
    {
        Open(window, "Program.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.ApplyEdits([new TextEdit(0, 0, existing + "\n")]);
        Ui.Settle();
        editor.Focus();
        editor.GoTo(new TextPosition(0, 0));
        Type("pu");
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "public", "public offered");
        string before = editor.Document.Snapshot.ToString();
        Ui.Press(window, key);
        Ui.Settle();
        string prefix = "public" + existing;
        Assert.StartsWith(prefix + "\nclass Program", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Equal(prefix.Length, editor.Selections.Primary.Caret);

        Ui.Press(window, Ui.Shortcut(EditorActions.Undo));
        Assert.Equal(before, editor.Document.Snapshot.ToString());
        Ui.Press(window, Ui.Shortcut(EditorActions.Redo));
        Assert.StartsWith(prefix + "\nclass Program", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Equal(prefix.Length, editor.Selections.Primary.Caret);

        Type("sta");
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "static", "static offered after public");
        Ui.Press(window, key);
        Ui.Settle();
        prefix += "static ";
        Assert.StartsWith(prefix + "\nclass Program", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Equal(prefix.Length, editor.Selections.Primary.Caret);
        Type("cla");
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "class", "class offered after static");
        Ui.Press(window, key);
        Ui.Settle();
        prefix += "class ";
        Assert.StartsWith(prefix + "\nclass Program", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Equal(prefix.Length, editor.Selections.Primary.Caret);
        window.KeyTextInput("Example {}");
        Ui.Settle();
        Assert.StartsWith(prefix + "Example {}", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);

        void Type(string letters)
        {
            foreach (char letter in letters)
            {
                window.KeyTextInput(letter.ToString());
                Ui.Settle();
            }
        }
    }

    /// <summary>Where the code takes a type, the name typed lists first what is of that type, as Roslyn's own matching says
    /// it fits, ahead of a name that begins as well, which stays listed: in an if's condition, an argument and a return.</summary>
    private void Completion_lists_first_the_names_of_the_type_the_place_takes_keeping_the_rest(MainWindow window)
    {
        Open(window, "Fits.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Focus();
        Fits(window, editor, "if (", "a", "aef", "abc", "an if's condition takes a bool");
        Fits(window, editor, "Name(", "c", "caption", "count", "Name takes a string");
        Fits(window, editor, "return ", "a", "aef", "abc", "Check returns a bool");
        Assert.True(editor.Document.Snapshot.ToString() == FitsCode, "Completion changed the file it only listed names for");
    }

    /// <summary>Types a letter after some text, where the list first shows <paramref name="fitting"/>, keeps
    /// <paramref name="other"/> (a name that begins as well, of another type) and lets the letter go again.</summary>
    private static void Fits(MainWindow window, CodeEditor editor, string after, string letter, string fitting, string other, string why)
    {
        Ui.PlaceAfter(editor, after);
        Ui.Settle();
        window.KeyTextInput(letter);
        Ui.WaitFor(() => window.Assist.CompletionNarrowedBy == letter && window.Assist.CompletionLabels.Contains(other), $"the list after '{after}{letter}'");
        IReadOnlyList<string> labels = window.Assist.CompletionLabels;
        Assert.True(labels.FirstOrDefault() == fitting,
            $"After '{after}{letter}' the list showed [{string.Join(", ", labels.Take(5))}] first, not {fitting}, though {why}: the name meant would be a key further down");
        Ui.Press(window, "ESCAPE");
        Ui.Press(window, "BACK");
        Ui.Settle();
    }

    /// <summary>A method whose places each take a type, one local of that type and one of another type beginning as its
    /// name does.</summary>
    private const string KindsCode = "using System.Linq;\n\nstatic class Kinds\n{\n    public static int Totalled(int first, string label)\n    {\n"
        + "        var count = label.Length;\n        double half = first / 2.0;\n        int Doubled(int value, bool loud) => loud ? value * 2 : value;\n"
        + "        _ = label;\n        _ = Described(label, label, first);\n        _ = System.Math.Max(1, 2);\n        return Doubled(count, false) + (int)half;\n    }\n\n"
        + "    public static string Described(string firstName, string lastName, int yearOfBirth, bool includeTheMiddleInitial = false) => firstName;\n}\n";

    /// <summary>Quick Implementations, Error Description and Expression Type Info each show their card at the caret from their
    /// keys where the keymap in force has some, and Show File Path lists the file and its folders, the one chosen shown in
    /// the file manager.</summary>
    private void The_peeks_show_an_interface_members_implementation_the_caret_lines_problem_an_expressions_type_and_the_files_folders(MainWindow window)
    {
        Open(window, "Gauges.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Focus();
        void Run(string action)
        {
            if (window.Actions.Keymap.ShortcutsFor(action) is [var key, ..])
            {
                Ui.Press(window, key.Notation());
            }
            else
            {
                Assert.Null(window.Actions.Run(action)?.Shown);
                Ui.Settle();
            }
        }

        Ui.PlaceAfter(editor, "any.Re");
        Run(AppActions.QuickImplementations);
        Ui.WaitFor(() => window.Assist.HoverText?.Contains("public int Read() => 1;", StringComparison.Ordinal) == true,
            () => $"Dial's Read in the Quick Implementations card, which says [{window.Assist.HoverText}] ({window.Status})");
        Assert.Contains("Gauges.cs:8", window.Assist.HoverText, StringComparison.Ordinal);
        Ui.Press(window, "ESCAPE");

        Ui.PlaceAfter(editor, "dial.Read()");
        Run(AppActions.ExpressionTypeInfo);
        Ui.WaitFor(() => window.Assist.HoverText?.Trim() == "int", () => $"int in the Expression Type Info card, which says [{window.Assist.HoverText}] ({window.Status})");
        Ui.Press(window, "ESCAPE");

        Ui.PlaceAfter(editor, "any.Read();");
        window.KeyTextInput(" static int Wrong() => \"text\";");
        Ui.WaitFor(() => editor.Markers.Any(m => m.Kind == MarkerKind.Error), () => "the error of a string returned as an int marked");
        Run(AppActions.ErrorDescription);
        Ui.WaitFor(() => window.Assist.HoverText?.Contains("string", StringComparison.Ordinal) == true,
            () => $"the error in the Error Description card, which says [{window.Assist.HoverText}] ({window.Status})");
        Ui.Press(window, "ESCAPE");
        Ui.Press(window, Ui.Command("Z"));

        string folder = Path.GetDirectoryName(window.EditorArea.Active!.Path)!;
        Run(AppActions.ShowFilePath);
        Ui.WaitFor(() => window.Assist.Offered.Count > 1, "the file and its folders listed");
        Assert.Equal(["Gauges.cs", Path.GetFileName(folder)], window.Assist.Offered.Take(2));
        Ui.Press(window, "DOWN");
        Ui.Press(window, "ENTER");
        Assert.Equal([folder], window.ShownInFileManager);
    }

    /// <summary>An error over types of two namespaces is read short wherever it is shown, once .NET's own namespaces are known; its
    /// card's one link writes it as the compiler did, and the mark and Problems keep that for a copy and an agent.</summary>
    private void An_error_names_its_types_without_their_namespaces_in_its_card_and_problems_and_whole_at_the_cards_link_and_in_a_copy(MainWindow window)
    {
        const string Named = "System.Collections.Generic";
        Open(window, "Gauges.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Focus();
        Ui.PlaceAfter(editor, "any.Read();");
        window.KeyTextInput($" static {Named}.List<int> Wrong() => new {Named}.Dictionary<int, string>();");
        Ui.WaitFor(() => editor.Markers.Any(m => m.IsShort), () => $"the error of a dictionary returned as a list shown short, among [{string.Join("; ", editor.Markers.Select(m => m.Shown))}]");
        Marker wrong = editor.Markers.First(m => m.IsShort);
        Assert.Contains($"{Named}.List<int>", wrong.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Named, wrong.Shown, StringComparison.Ordinal);
        Problem listed = window.BottomPanel.Problems.Rows.Select(r => r.Problem).OfType<Problem>().First(p => wrong.Says(p.Message));
        Assert.DoesNotContain(Named, listed.Shown, StringComparison.Ordinal);
        Assert.Equal(listed.Message, listed.Copied);

        Assert.Null(window.Actions.Run(AppActions.ErrorDescription)?.Shown);
        Ui.WaitFor(() => window.Assist.HoverText?.Contains(wrong.Shown, StringComparison.Ordinal) == true,
            () => $"the error in the Error Description card, which says [{window.Assist.HoverText}] ({window.Status})");
        Button whole = Assert.Single(window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible),
            b => b.Content as string == AssistWords.ShowFullNames.Shown);
        Ui.Click(whole);
        Assert.Contains(wrong.Message, window.Assist.HoverText, StringComparison.Ordinal);
        // Kept though the press left the pointer off it, the card still goes once the pointer came onto it and left.
        Ui.Hover(window.Assist.HoverCard!);
        Ui.RawMouseMove(window, new Point(1, 1));
        Ui.WaitFor(() => window.Assist.HoverText is null, "the card gone once the pointer left it");
        Ui.Press(window, "ESCAPE");
        Ui.Press(window, Ui.Command("Z"));
    }

    /// <summary>Two lines copied in turn: Paste from History lists both, newest first, each by its text, and the older chosen
    /// goes above the caret's line as the whole line it was copied as, then stands first in the history.</summary>
    private void Paste_from_history_pastes_a_line_copied_before_the_one_the_clipboard_holds_now(MainWindow window)
    {
        Open(window, "Gauges.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        string before = editor.Document.Snapshot.ToString();
        editor.Focus();
        Ui.PlaceAfter(editor, "int Read();");
        Ui.Press(window, Ui.Shortcut(EditorActions.Copy));
        Ui.PlaceAfter(editor, "public int Read() => 1;");
        Ui.Press(window, Ui.Shortcut(EditorActions.Copy));
        Ui.Press(window, Ui.Shortcut(AppActions.PasteFromHistory));
        Ui.Landed(() => window.Popup is Passenger.App.Vcs.ChoicePopup, "Paste from History's list");
        Passenger.App.Vcs.ChoicePopup popup = (Passenger.App.Vcs.ChoicePopup)window.Popup!;
        Assert.True(popup.Rows.Take(2).Select(r => r.Label.English).SequenceEqual(["public int Read() => 1;", "/* Read */ int Read();"]),
            $"Paste from History listed [{string.Join("; ", popup.Rows.Select(r => r.Label))}], not the two lines copied, newest first");
        // What was copied is code, shown as every list shows code.
        TextBlock copied = popup.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "public int Read() => 1;");
        Assert.True(copied.Classes.Contains(StyleClasses.Code), "Paste from History shows the code copied in the window's words' face, where every list shows code in the code class");
        Ui.Press(window, "DOWN");
        Ui.Press(window, "ENTER");
        Ui.Settle();
        Assert.Contains("    /* Read */ int Read();\n    public int Read() => 1;", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Equal("    /* Read */ int Read();\n", window.Copied[0].Text);
        Ui.Press(window, Ui.Command("Z"));
        Assert.Equal(before, editor.Document.Snapshot.ToString());

        // #3803: asked for in a field, what is chosen goes there, never into the code; on a list's row, which takes none, it greys.
        Ui.Press(window, Ui.Shortcut(AppActions.IncrementalSearch));
        TextBox query = window.EditorArea.FindBar.FindControl<TextBox>("Query")!;
        Ui.WaitFor(() => query.IsKeyboardFocusWithin, "the find bar's field to have the keys");
        window.KeyTextInput("a");
        Ui.Press(window, Ui.Shortcut(AppActions.PasteFromHistory));
        Ui.Landed(() => window.Popup is Passenger.App.Vcs.ChoicePopup, "Paste from History's list over the find bar");
        string first = window.Copied[0].Text.Trim();
        Ui.Press(window, "ENTER");
        Ui.Settle();
        Assert.True(editor.Document.Snapshot.ToString() == before, $"Paste from History asked for in the find bar's field wrote the code:\n{editor.Document.Snapshot}");
        Assert.True(query.Text!.StartsWith('a') && query.Text.Contains(first, StringComparison.Ordinal), $"Paste from History left '{query.Text}' in the field it was asked for in, without '{first}'");
        Ui.Press(window, "ESCAPE");
        Ui.ClickRow(window, window.ExplorerView.Tree.Rows[0]);
        Assert.True(window.Actions.WhyNot(AppActions.PasteFromHistory, window.Actions.Context()) is not null, "Paste from History is offered on a row of the Explorer, where it would write the code");
        editor.Focus();

        // What a tool window's row copies is in the history too.
        string row = window.ExplorerView.Selected!.Path!;
        Ui.Await(ClipboardText.CopyAsync(window.ExplorerView, row), "a row's path copied");
        Ui.Settle();
        Assert.True(window.Copied[0].Text == row, $"Copied from a tool window's row, {row} is not in Paste from History, which starts [{window.Copied[0].Text}]");
    }

    /// <summary>Copy Reference on Dial's Read puts Dial.Read on the clipboard, as C# names it whole, and on an extension method
    /// called on its receiver the class declaring it (#3380); on a blank line, where no symbol stands, the file's path in the
    /// folder and the line. Copy Path with Line there copies the path and the line, and of Dial's lines selected their
    /// range (#3382).</summary>
    private void Copy_reference_names_the_symbol_at_the_caret_whole_and_elsewhere_the_files_place(MainWindow window)
    {
        Open(window, "Gauges.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Focus();
        Ui.PlaceAfter(editor, "dial.Re");
        Ui.Press(window, Ui.Shortcut(AppActions.CopyReference));
        Ui.WaitFor(() => window.Copied.FirstOrDefault().Text == "Dial.Read", () => $"Dial.Read copied, where the history starts [{window.Copied.FirstOrDefault().Text}] ({window.Status})");
        Assert.True(window.Perform(AppActions.CopyPathWithLine), "Copy Path with Line did not run on Dial's Read");
        Ui.WaitFor(() => window.Copied.FirstOrDefault().Text == "Gauges.cs:13", () => $"Gauges.cs:13 copied, where the history starts [{window.Copied.FirstOrDefault().Text}] ({window.Status})");
        string gauges = editor.Document.Snapshot.ToString();
        int dial = gauges.IndexOf("class Dial", StringComparison.Ordinal);
        editor.Selections = SelectionSet.Single(new Selection(dial, gauges.IndexOf("\n\nstatic class", StringComparison.Ordinal) + 1));
        Assert.True(window.Perform(AppActions.CopyPathWithLine), "Copy Path with Line did not run on Dial's lines selected");
        Ui.WaitFor(() => window.Copied.FirstOrDefault().Text == "Gauges.cs:6-9", () => $"Gauges.cs:6-9 copied, where the history starts [{window.Copied.FirstOrDefault().Text}] ({window.Status})");
        editor.Selections = SelectionSet.Single(editor.Document.Snapshot.ToString().IndexOf("\n\nclass Dial", StringComparison.Ordinal) + 1);
        Ui.Press(window, Ui.Shortcut(AppActions.CopyReference));
        Ui.WaitFor(() => window.Copied.FirstOrDefault().Text == "Gauges.cs:5", () => $"Gauges.cs:5 copied, where the history starts [{window.Copied.FirstOrDefault().Text}] ({window.Status})");
        Open(window, "AttributeUses.cs");
        editor = window.EditorArea.CodeEditor;
        editor.Focus();
        Ui.PlaceAfter(editor, "cache.Ext");
        Ui.Press(window, Ui.Shortcut(AppActions.CopyReference));
        Ui.WaitFor(() => window.Copied.FirstOrDefault().Text == "CacheExtensions.Extend",
            () => $"CacheExtensions.Extend copied, the class declaring the extension method cache.Extend calls, where the history starts [{window.Copied.FirstOrDefault().Text}] ({window.Status})");
    }

    /// <summary>Smart Type Completion after a method's arrow returning int lists what fits int there (the int parameter, the
    /// methods returning int) and none of the rest (a string parameter, a Dial).</summary>
    private void Smart_type_completion_lists_only_what_fits_the_type_expected_at_the_caret(MainWindow window)
    {
        Open(window, "Gauges.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        string before = editor.Document.Snapshot.ToString();
        editor.Focus();
        Ui.PlaceAfter(editor, "dial.Read() + any.Read();");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("static int Count(Dial dial, int number, string label) => ");
        Ui.Press(window, "ESCAPE");
        Ui.Settle();
        Ui.Press(window, Ui.Shortcut(AppActions.SmartTypeCompletion));
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("number"), () => $"the int parameter offered, where the list holds [{string.Join(", ", window.Assist.CompletionLabels.Take(20))}] ({window.Status})");
        IReadOnlyList<string> offered = window.Assist.CompletionLabels;
        Assert.True(offered.Contains("Both") && !offered.Contains("label") && !offered.Contains("dial"),
            $"Smart Type Completion for an int offered [{string.Join(", ", offered)}], not what returns or holds an int alone");
        Ui.Press(window, "ESCAPE");
        for (int i = 0; i < 5 && editor.Document.Snapshot.ToString() != before; i++)
        {
            Ui.Press(window, Ui.Command("Z"));
        }
        Assert.Equal(before, editor.Document.Snapshot.ToString());
    }

    /// <summary>Parameter Info at a call of several overloads shows each, those the arguments no longer fit set back (their
    /// words, never their ground: one stepped to is drawn chosen, #3310), the caret's parameter strong in each that fits: an
    /// argument only one takes sets the other back until it is gone, one not typed yet, or empty brackets, is no evidence
    /// against any. Arguments fit as C# converts them: a constant a smaller number, strings a params span, an interpolated
    /// string its handler. A call closed inside another hands the card back to the outer, whose close ends it.</summary>
    private void Parameter_info_shows_every_overload_setting_back_those_the_arguments_no_longer_fit(MainWindow window)
    {
        Open(window, "Kinds.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "_ = label;");
        editor.Focus();
        Ui.Press(window, "ENTER");
        window.KeyTextInput("_ = new System.ArgumentNullException(label, );");
        Ui.Press(window, "LEFT");
        Ui.Press(window, "LEFT");
        Ui.Run(window, AppActions.ParameterInfo);
        const string Message = "(string? paramName, string? message)";
        const string Inner = "(string? message, System.Exception? innerException)";
        Ui.WaitFor(() => Overloads().Count == 4, () => $"the four constructors after the comma: {window.Assist.SignatureText}");
        Assert.Equal([("()", false, null), ("(string? paramName)", false, null), (Message, true, "string? message"), (Inner, true, "System.Exception? innerException")],
            Overloads().OrderBy(o => o.Code.Length).Select(o => (o.Code[o.Code.IndexOf('(', StringComparison.Ordinal)..], o.Fits, o.Strong)));

        // Next and Previous Overload step the chosen one, on the keys the keymap in force gives them there.
        string chosen = Chosen();
        List<string> order = [.. Overloads().Select(o => o.Code)];
        int OverloadAt(string code) => order.IndexOf(code) + 1;
        Ui.Press(window, Keys(AppActions.NextOverload));
        Ui.WaitFor(() => Chosen() != chosen, () => $"another overload chosen after Next Overload's keys: {window.Assist.SignatureText}");
        Assert.Contains("Overload ", window.Assist.SignatureText, StringComparison.Ordinal);
        Ui.Press(window, Keys(AppActions.PreviousOverload));
        Ui.WaitFor(() => Chosen() == chosen, () => $"the first overload chosen again after Previous Overload's keys: {window.Assist.SignatureText}");
        Assert.Equal("        _ = new System.ArgumentNullException(label, );", editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line));

        // While the completion list shows, the one chosen stands alone, saying which of them it is (#3563).
        window.KeyTextInput("l");
        window.KeyTextInput("a");
        Ui.WaitFor(() => window.Assist.IsCompletionOpen && Overloads().Count == 1,
            () => $"one overload beside the completion list, not {string.Join(" | ", Overloads())}");
        Assert.True(chosen == Overloads()[0].Code && window.Assist.SignatureText?.Contains(Passenger.App.CSharp.AssistWords.OverloadOf(at: OverloadAt(chosen), count: 4).Shown, StringComparison.Ordinal) == true,
            $"Beside the completion list Parameter Info says {window.Assist.SignatureText}, where {chosen} was chosen");
        Ui.Press(window, "ESCAPE");
        Ui.WaitFor(() => Overloads().Count == 4 && Chosen() == chosen, () => $"every overload again once the list closed, not {string.Join(" | ", Overloads())}");
        Ui.Press(window, "BACK_SPACE");
        Ui.Press(window, "BACK_SPACE");
        Ui.Press(window, "ESCAPE");

        window.KeyTextInput("new System.Exception()");
        Ui.Run(window, AppActions.ParameterInfo);
        Ui.WaitFor(() => Overloads().Any(o => o.Code.EndsWith(Message, StringComparison.Ordinal) && !o.Fits),
            () => $"the message overload set back after an exception argument: {string.Join(" | ", Overloads())}");
        Assert.Contains(Overloads(), o => o.Code.EndsWith(Inner, StringComparison.Ordinal) && o.Fits && o.Strong == "System.Exception? innerException");

        foreach (char _ in "new System.Exception()")
        {
            Ui.Press(window, "shift LEFT");
        }
        Ui.Press(window, "BACKSPACE");
        Assert.Equal("        _ = new System.ArgumentNullException(label, );", editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line));
        Ui.Run(window, AppActions.ParameterInfo);
        Ui.WaitFor(() => Overloads().Count(o => o.Fits) == 2, () => $"both two-argument overloads fitting once the argument is gone: {string.Join(" | ", Overloads())}");

        Ui.PlaceAfter(editor, "System.Math.Max(1, 2");
        Ui.Run(window, AppActions.ParameterInfo);
        Ui.WaitFor(() => Overloads().Any(o => o.Code.EndsWith("(byte val1, byte val2)", StringComparison.Ordinal)), () => $"Math.Max's overloads: {window.Assist.SignatureText}");
        Assert.True(Overloads().All(o => o.Fits), $"Two constants set back the overloads of the numbers they convert to: {string.Join(" | ", Overloads().Where(o => !o.Fits))}");
        Ui.Press(window, "END");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("_ = string.Join(\",\", label, label);");
        Ui.Press(window, "LEFT");
        Ui.Press(window, "LEFT");
        Ui.Run(window, AppActions.ParameterInfo);
        Ui.WaitFor(() => Overloads().Any(o => o.Code.Contains("ReadOnlySpan<string?>", StringComparison.Ordinal)), () => $"string.Join's overloads: {window.Assist.SignatureText}");
        Assert.True(Overloads().Any(o => o.Code.Contains("ReadOnlySpan<string?>", StringComparison.Ordinal) && o.Fits),
            $"Strings set back the overload whose params span of strings takes them: {string.Join(" | ", Overloads())}");
        Ui.Press(window, "END");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("System.Diagnostics.Debug.Assert(true, $\"{label}\");");
        Ui.Press(window, "LEFT");
        Ui.Press(window, "LEFT");
        Ui.Run(window, AppActions.ParameterInfo);
        Ui.WaitFor(() => Overloads().Any(o => o.Code.EndsWith("AssertInterpolatedStringHandler message)", StringComparison.Ordinal)), () => $"Debug.Assert's overloads: {window.Assist.SignatureText}");
        Assert.True(Overloads().Any(o => o.Code.EndsWith("AssertInterpolatedStringHandler message)", StringComparison.Ordinal) && o.Fits),
            $"An interpolated string set back the overload whose handler takes it: {string.Join(" | ", Overloads())}");

        Ui.Press(window, "END");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("_ = System.Math.Max(");
        window.KeyTextInput("System.Math.Abs(");
        window.KeyTextInput("1");
        Ui.WaitFor(() => Overloads().Any(o => o.Code.Contains(".Abs(", StringComparison.Ordinal)), () => $"Math.Abs's overloads inside Max's call: {window.Assist.SignatureText}");
        window.KeyTextInput(")");
        Ui.WaitFor(() => Overloads().Any(o => o.Code.EndsWith("(byte val1, byte val2)", StringComparison.Ordinal)),
            () => $"Math.Max's overloads again once Abs's call closed inside it, not {window.Assist.SignatureText ?? "no card"}");
        window.KeyTextInput(")");
        Ui.WaitFor(() => window.Assist.SignatureCard is null, () => $"the card gone once Max's call closed, not {window.Assist.SignatureText}");

        // Brackets closed with nothing in them fit every overload, the one the call binds to chosen, until an argument is typed.
        Ui.Press(window, "END");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("System.Console.WriteLine");
        window.KeyTextInput("(");
        Ui.WaitFor(() => Chosen().EndsWith("WriteLine()", StringComparison.Ordinal),
            () => $"WriteLine() chosen as its brackets close, not {(Chosen() is { Length: > 0 } chosenNow ? chosenNow : window.Assist.SignatureText ?? "no card")}");
        Assert.True(Overloads().Count > 1 && Overloads().All(o => o.Fits),
            $"Empty brackets set back overloads they fit, the one they bind to among them: {string.Join(" | ", Overloads().Where(o => !o.Fits))}");
        window.KeyTextInput("1");
        Ui.WaitFor(() => Chosen().EndsWith("(int value)", StringComparison.Ordinal), () => $"WriteLine(int) chosen once 1 is typed, not {Chosen()}: {window.Assist.SignatureText}");
        Assert.True(Overloads().Any(o => !o.Fits) && Overloads().Where(o => o.Code.EndsWith("()", StringComparison.Ordinal) || o.Code.EndsWith("(bool value)", StringComparison.Ordinal)).All(o => !o.Fits)
            && Overloads().Where(o => o.Code.EndsWith("(long value)", StringComparison.Ordinal) || o.Code.EndsWith("(double value)", StringComparison.Ordinal)).All(o => o.Fits),
            $"The first argument typed, 1, set back none or the wrong ones: {string.Join(" | ", Overloads())}");
        for (int i = 0; i < 30 && !Chosen().EndsWith("WriteLine()", StringComparison.Ordinal); i++)
        {
            Ui.Press(window, Keys(AppActions.PreviousOverload));
        }
        Assert.True(Chosen().EndsWith("WriteLine()", StringComparison.Ordinal) && Overloads().Any(o => o.Code == Chosen() && !o.Fits),
            $"WriteLine() stepped to and set back once 1 is typed, not {Chosen()}: {string.Join(" | ", Overloads())}");
        Border setBack = window.Assist.SignatureCard!.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains(StyleClasses.Chosen));
        Assert.True(setBack.GetVisualDescendants().OfType<ColouredCode>().Single().Child is { Opacity: < 1 },
            "WriteLine() stepped to shows its words whole though 1 no longer fits it, set back no more than an overload that fits");
        AssertDrawnChosen(window, setBack, "WriteLine() stepped to though 1 no longer fits it,");

        // The overload the card marks chosen.
        string Chosen() => window.Assist.SignatureCard?.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains(StyleClasses.Chosen))
            .SelectMany(b => b.GetVisualDescendants().OfType<ColouredCode>()).Select(c => c.Code).FirstOrDefault() ?? string.Empty;

        // Each overload the card shows: its code, whether the arguments still fit it, and the parameter drawn strong.
        List<(string Code, bool Fits, string? Strong)> Overloads() =>
            window.Assist.SignatureCard?.GetVisualDescendants().OfType<ColouredCode>()
                .Select(c => (c.Code, !c.Classes.Contains(StyleClasses.Unfit), c.Marked is { } m ? c.Code.Substring(m.Start, m.Length) : null)).ToList() ?? [];
    }

    /// <summary>Go to Declaration asked on the declaration itself goes the other way (#3871): straight to the one place that uses
    /// it, to a list of several, the declaration counted as none, and says so where nothing does; from a use it goes to the
    /// declaration as ever.</summary>
    private void Go_to_declaration_on_the_declaration_goes_to_its_usages(MainWindow window)
    {
        Open(window, "Kinds.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Focus();
        string Line() => editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line).Trim();

        Ui.PlaceAfter(editor, "var cou");
        Ui.Run(window, AppActions.GoToDeclaration);
        Ui.WaitFor(() => Line().StartsWith("return Doubled(count", StringComparison.Ordinal), () => $"count's one use, where the caret is on '{Line()}' ({window.Status})");
        Assert.False(window.Assist.AtLine is UsagesPopup, "A variable used once opened a list of its usages");
        Ui.Run(window, AppActions.GoToDeclaration);
        Ui.WaitFor(() => Line().StartsWith("var count", StringComparison.Ordinal), () => $"count's declaration from its use, where the caret is on '{Line()}' ({window.Status})");

        Ui.PlaceAfter(editor, "int first, string lab");
        Ui.Run(window, AppActions.GoToDeclaration);
        Ui.WaitFor(() => window.Assist.AtLine is UsagesPopup { Rows.Count: > 1 }, () => $"label's usages listed ({window.Status})");
        Assert.True(Line().StartsWith("public static int Totalled", StringComparison.Ordinal), $"A parameter used several times moved the caret to '{Line()}'");
        Ui.Press(window, "ESCAPE");

        Ui.PlaceAfter(editor, "bool includeTheMiddle");
        Ui.Run(window, AppActions.GoToDeclaration);
        Ui.WaitFor(() => window.Status == Passenger.App.CSharp.AssistWords.NoUsagesFound.Shown, () => $"the status bar to say that nothing uses the parameter, where it says {window.Status}");
        Assert.True(window.Assist.AtLine is not UsagesPopup && Line().StartsWith("public static string Described", StringComparison.Ordinal), $"A parameter nothing uses moved the caret to '{Line()}', or opened a list");

        // By the clicks: a class of two parts, whose other part is no use of it, and an override, whose base is none.
        Open(window, "Wares.cs");
        editor = window.EditorArea.CodeEditor;
        void On(string before) => Ui.PlaceAfter(editor, before);
        Point At(string before) => editor.PointOf(editor.Document.Snapshot.ToString().IndexOf(before, StringComparison.Ordinal) + before.Length);
        On("class Tin");
        Ui.Click(editor, At("Price => 1;\n}\n\npartial class Wa"), Ui.Raw(Keystroke.Command));
        Ui.WaitFor(() => Line().StartsWith("class Tin", StringComparison.Ordinal), () => $"the one use of a class of two parts, where the caret is on '{Line()}' ({window.Status})");
        On("Price => 1");
        // The middle click where the keymap in force gives it the action: macOS's default begins a column with it.
        if (window.Actions.Keymap.ActionFor(MouseShortcut.Parse("button2")) == AppActions.GoToDeclaration)
        {
            Ui.MiddleClick(editor, At("public override int Wei"));
        }
        else
        {
            Ui.Click(editor, At("public override int Wei"), Ui.Raw(Keystroke.Command));
        }
        Ui.WaitFor(() => window.Assist.AtLine is UsagesPopup || Line().StartsWith("public static int Of", StringComparison.Ordinal), () => $"the override's one call, where the caret is on '{Line()}' ({window.Status})");
        Assert.True(window.Assist.AtLine is not UsagesPopup, "An override called once opened a list");
    }

    /// <summary>Among the statements of a lambda in a call's arguments (a minimal API's endpoint, #3870), the brackets and
    /// commas typed never bring that call's Parameter Info: a call closed there leaves no card, and a comma in no call shows
    /// none. The person's own ask shows it there still, and an expression a lambda gives hands the card on as any argument.</summary>
    private void Parameter_info_of_a_call_stays_away_from_the_statements_of_a_lambda_in_it(MainWindow window)
    {
        const string Outer = "Task.Run(";
        Open(window, "Kinds.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "_ = label;");
        editor.Focus();
        Ui.Press(window, "ENTER");
        window.KeyTextInput("System.Threading.Tasks.Task.Run(() => System.Math.Abs());");
        Ui.PlaceAfter(editor, "() => System.Math.Abs(");
        Ui.Run(window, AppActions.ParameterInfo);
        Ui.WaitFor(() => Shown().Contains(".Abs(", StringComparison.Ordinal), () => $"Math.Abs's overloads in the lambda's expression, not {Shown()}");
        window.KeyTextInput("1");
        window.KeyTextInput(")");
        Ui.WaitFor(() => Shown().Contains(Outer, StringComparison.Ordinal), () => $"Task.Run's overloads again once the call its lambda gives closed, not {Shown()}");
        Ui.Press(window, "ESCAPE");

        Ui.Press(window, "END");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("System.Threading.Tasks.Task.Run(() => { });");
        Ui.PlaceAfter(editor, "Task.Run(() => {");
        window.KeyTextInput(" _ = System.Math.Abs(");
        window.KeyTextInput("1");
        Ui.WaitFor(() => Shown().Contains(".Abs(", StringComparison.Ordinal), () => $"Math.Abs's overloads inside the lambda, not {Shown()}");
        window.KeyTextInput(")");
        Ui.WaitFor(() => window.Assist.SignatureCard is null, () => $"the card gone once the call among the lambda's statements closed, not {Shown()}");
        window.KeyTextInput(";");
        window.KeyTextInput(" if ");
        window.KeyTextInput("(");
        Ui.Settle();
        Assert.True(window.Assist.SignatureCard is null, $"The bracket of an if, among the statements of a lambda, shows {Shown()}");
        window.KeyTextInput("true");
        window.KeyTextInput(")");
        window.KeyTextInput(" _ = new { label };");
        for (int i = 0; i < " };".Length; i++)
        {
            Ui.Press(window, "LEFT");
        }
        window.KeyTextInput(",");
        Ui.Settle();
        Assert.Equal("System.Threading.Tasks.Task.Run(() => { _ = System.Math.Abs(1); if (true) _ = new { label, }; });", editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line).Trim());
        Assert.True(window.Assist.SignatureCard is null, $"A comma in no call, among the statements of a lambda, shows {Shown()}");

        Ui.Run(window, AppActions.ParameterInfo);
        Ui.WaitFor(() => Shown().Contains(Outer, StringComparison.Ordinal), () => $"Task.Run's overloads where the person asks for them inside its lambda, not {Shown()}");
        Ui.Press(window, "ESCAPE");

        string Shown() => window.Assist.SignatureText ?? "no card";
    }

    /// <summary>Parameter Info typed mid-editor at a call documented at length stands over or under the line typed, never
    /// on it (#2543): under its signature, the parameter's own words where it has them, else the method's first paragraph
    /// alone; a parameter's own words longer than the room either side scrolled under a signature kept whole, wrapping
    /// clear of the bar (#2548). The parameter the caret's argument fills is strong at each argument: of a call of one
    /// overload, by its name, and in a params list.</summary>
    private void Parameter_info_typed_mid_editor_stands_off_the_line_typed_its_parameter_strong(MainWindow window)
    {
        window.Height = 600;
        Open(window, "Scenes.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "// Typed here.");
        editor.ScrollTo(new Vector(0, editor.ScrollOffset.Y + editor.PointOf(editor.Selections.Primary.Caret).Y - (editor.Bounds.Height / 2)));
        editor.Focus();
        Ui.Press(window, "ENTER");
        window.KeyTextInput("child.AddChild(");
        Ui.WaitFor(() => Strong() is ["Node node"], () => $"AddChild's node strong as its bracket is typed, not {string.Join(", ", Strong())}: {window.Assist.SignatureText}");
        string said = window.Assist.SignatureText!;
        Assert.True(said.Contains("Adds a child node.", StringComparison.Ordinal) && !said.Contains("readability", StringComparison.Ordinal)
            && !said.Contains("GetChild(0)", StringComparison.Ordinal), $"Parameter Info shows more of the method's documentation than its first paragraph:\n{said}");
        AssertOffTheLine("AddChild's card at its node");

        window.KeyTextInput("other,");
        Ui.WaitFor(() => Strong() is ["bool forceReadableName = false"], () => $"forceReadableName strong after a comma, not {string.Join(", ", Strong())}");
        window.KeyTextInput(" @internal: ");
        Ui.WaitFor(() => Strong() is ["InternalMode @internal = InternalMode.Disabled"],
            () => $"internal strong once its name and colon are typed, with no bracket or comma to ask again at, not {string.Join(", ", Strong())}");
        AssertOffTheLine("AddChild's card at a named argument");
        window.KeyTextInput("InternalMode.Front);");
        Ui.WaitFor(() => window.Assist.SignatureCard is null, () => $"the card gone once AddChild's call closed, not {window.Assist.SignatureText}");

        Ui.Press(window, "END");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("Out.Print(\"a\", 1,");
        Ui.WaitFor(() => Strong() is ["params object[] what"] && window.Assist.SignatureText?.Contains("in the order they were added", StringComparison.Ordinal) == true,
            () => $"the params list strong at its third value, its own words under it, not {string.Join(", ", Strong())}: {window.Assist.SignatureText}");
        AssertOffTheLine("Print's card at a value of its params list");
        ScrollViewer below = window.Assist.SignatureCard!.GetVisualDescendants().OfType<ScrollViewer>().Last(s => s.Content is StackPanel);
        Assert.True(below.Extent.Height > below.Viewport.Height + 1,
            $"The list's words, taller than the room over or under the line, show whole ({below.Extent.Height:0.#} in {below.Viewport.Height:0.#}), so the room was not short");
        Avalonia.Controls.Primitives.ScrollBar bar = below.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ScrollBar>()
            .Single(b => b.Orientation == Avalonia.Layout.Orientation.Vertical && b.IsEffectivelyVisible);
        Control words = below.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ScrollContentPresenter>().First(p => p.TemplatedParent == below);
        double wordsEnd = words.TranslatePoint(new Point(words.Bounds.Width, 0), window)!.Value.X;
        double barStart = bar.TranslatePoint(default, window)!.Value.X;
        Assert.True(wordsEnd <= barStart + 0.5, $"The list's words, scrolled, run under the card's scroll bar, to {wordsEnd:0.#} past its edge at {barStart:0.#}, where they wrap before it");

        // The stretch of each signature drawn strong.
        string[] Strong() => [.. window.Assist.SignatureCard?.GetVisualDescendants().OfType<ColouredCode>().Where(c => c.Marked is not null)
            .Select(c => c.Code.Substring(c.Marked!.Value.Start, c.Marked.Value.Length)) ?? []];

        // The card clear of the caret's line, its signatures whole and none of them scrolled.
        void AssertOffTheLine(string what)
        {
            Ui.Settle();
            Border card = window.Assist.SignatureCard!;
            double top = editor.TranslatePoint(editor.PointOf(editor.Selections.Primary.Caret), window)!.Value.Y;
            Rect at = new(card.TranslatePoint(default, window) ?? default, card.Bounds.Size);
            Assert.True(at.Bottom <= top + 0.5 || at.Top >= top + editor.LineHeight - 0.5,
                $"{what} at {at} stands over the line typed, from {top:0.#} to {top + editor.LineHeight:0.#}, hiding what is typed");
            foreach (ColouredCode signature in card.GetVisualDescendants().OfType<ColouredCode>().Where(c => c.Marked is not null))
            {
                Rect shown = new(signature.TranslatePoint(default, window) ?? default, signature.Bounds.Size);
                Assert.True(at.Inflate(0.5).Contains(shown) && !card.GetVisualDescendants().OfType<ScrollViewer>()
                    .Any(s => s.IsVisualAncestorOf(signature) && s.Extent.Height > s.Viewport.Height + 0.5),
                    $"{what}: its signature at {shown} is cut short or scrolled in the card at {at}");
            }
        }
    }

    /// <summary>An argument's first letter typed opens the completion list at the line Parameter Info's card stands at: the
    /// card takes the other side of the line, or waits unseen while the list shows and comes back as it closes, in a short
    /// editor and in the lower rows of a 1400x880 one, so neither covers the other, the list's card or the line. A card at the
    /// editor's foot, with no tool window under it, keeps the window's gap from the status bar; a call's overloads stepped
    /// through keep the card's left edge where it is (#3097).</summary>
    private void Parameter_info_and_the_completion_list_at_one_line_never_cover_each_other_a_card_at_the_editors_foot_keeps_the_windows_gap_and_stepped_overloads_keep_the_cards_left_edge(MainWindow window, AppSettings defaults)
    {
        foreach ((double width, double height, bool run, bool low) in new[] { (MainWindow.SmallestWidth, MainWindow.SmallestHeight, true, false), (1400.0, 880.0, false, true) })
        {
            string at = $"{width}x{height}{(run ? " with the Run window open" : "")}{(low ? " in its lower rows" : "")}";
            window.Width = width;
            window.Height = height;
            Open(window, "Scenes.cs");
            if (run)
            {
                window.DockHost.Show(ToolWindowIds.Run);
            }
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            Ui.PlaceAfter(editor, "// Typed here.");
            double rows = low ? editor.Bounds.Height - (editor.LineHeight * 4) : editor.Bounds.Height / 2;
            editor.ScrollTo(new Vector(0, editor.ScrollOffset.Y + editor.PointOf(editor.Selections.Primary.Caret).Y - rows));
            editor.Focus();
            Ui.Press(window, "ENTER");
            window.KeyTextInput("child.AddChild(");
            Ui.WaitFor(() => window.Assist.SignatureText?.Contains("Node node", StringComparison.Ordinal) == true, () => $"AddChild's card at {at}: {window.Assist.SignatureText}");
            window.KeyTextInput("o");
            Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("other"), () => $"other offered at {at}, where the list holds [{string.Join(", ", window.Assist.CompletionLabels.Take(10))}]");
            Ui.Settle();
            Rect list = window.Assist.CompletionPlace!.Value;
            AssertOffTheLine(list, "the completion list");
            AssertAboveTheFoot(list, "the completion list");
            Border card = window.Assist.SignatureCard!;
            if (!window.Assist.SignatureGivesWay)
            {
                Rect shown = Where(card);
                Assert.False(shown.Intersects(list), $"At {at} Parameter Info at {shown} stands over the completion list at {list}, hiding one of them");
                if (window.Assist.ItemCard is { IsVisible: true } item)
                {
                    Assert.False(shown.Intersects(Where(item)), $"At {at} Parameter Info at {shown} stands over the list's card at {Where(item)}");
                }
                AssertOffTheLine(shown, "Parameter Info");
                AssertAboveTheFoot(shown, "Parameter Info");
            }
            else
            {
                Assert.True(card.Opacity == 0 && !card.IsHitTestVisible, $"At {at} Parameter Info gives way to the completion list, yet shows over it");
                Assert.True(ControlAutomationPeer.CreatePeerForElement(card).IsOffscreen(), $"At {at} Parameter Info waits unseen under the completion list, yet a screen reader is told it is on screen");
            }
            Ui.Press(window, "ESCAPE");
            Ui.WaitFor(() => !window.Assist.IsCompletionOpen, () => $"the completion list closed by Escape at {at}");
            Ui.WaitFor(() => window.Assist.SignatureCard is { } back && !window.Assist.SignatureGivesWay && back.Opacity == 1,
                () => $"Parameter Info back as the list closed at {at}, not {(window.Assist.SignatureCard is null ? "gone" : "waiting unseen")}");
            Ui.Settle();
            AssertOffTheLine(Where(window.Assist.SignatureCard!), "Parameter Info back");
            AssertAboveTheFoot(Where(window.Assist.SignatureCard!), "Parameter Info back");
            ResetWindow(window, defaults);

            Rect Where(Control control) => new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

            void AssertOffTheLine(Rect shown, string what)
            {
                double top = editor.TranslatePoint(editor.PointOf(editor.Selections.Primary.Caret), window)!.Value.Y;
                Assert.True(shown.Bottom <= top + 0.5 || shown.Top >= top + editor.LineHeight - 0.5,
                    $"At {at} {what} at {shown} stands over the line typed, from {top:0.#} to {top + editor.LineHeight:0.#}");
            }

            void AssertAboveTheFoot(Rect shown, string what)
            {
                double status = Where(window.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains(StyleClasses.StatusBar))).Top;
                Assert.True(shown.Bottom <= status - Gaps.Normal + 0.5,
                    $"At {at} {what} at {shown} reaches {status - shown.Bottom:0.#} from the status bar at {status:0.#}, closer than the window's gap of {Gaps.Normal}");
            }
        }

        window.Width = MainWindow.SmallestWidth;
        window.Height = MainWindow.SmallestHeight;
        Open(window, "Scenes.cs");
        CodeEditor footEditor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(footEditor, "// Typed here.");
        footEditor.ScrollTo(new Vector(0, footEditor.ScrollOffset.Y + footEditor.PointOf(footEditor.Selections.Primary.Caret).Y - (footEditor.Bounds.Height / 3)));
        footEditor.Focus();
        Ui.Press(window, "ENTER");
        window.KeyTextInput("Out.Print(\"a\", 1,");
        Ui.WaitFor(() => window.Assist.SignatureText?.Contains("in the order they were added", StringComparison.Ordinal) == true, () => $"Print's card with its params list's words: {window.Assist.SignatureText}");
        Ui.Settle();
        Border tall = window.Assist.SignatureCard!;
        Rect lowered = new(tall.TranslatePoint(default, window)!.Value, tall.Bounds.Size);
        double statusTop = window.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains(StyleClasses.StatusBar)).TranslatePoint(default, window)!.Value.Y;
        double editorFoot = footEditor.TranslatePoint(new Point(0, footEditor.Bounds.Height), window)!.Value.Y;
        Assert.True(statusTop - editorFoot < Gaps.Normal, $"The editor's foot at {editorFoot:0.#} stands {statusTop - editorFoot:0.#} from the status bar at {statusTop:0.#}, so no card there was near it");
        Assert.True(lowered.Bottom <= statusTop - Gaps.Normal + 0.5,
            $"Print's card, lowered under its line to the editor's foot, at {lowered} reaches {statusTop - lowered.Bottom:0.#} from the status bar at {statusTop:0.#}, closer than the window's gap of {Gaps.Normal}");
        ResetWindow(window, defaults);

        window.Width = 1400;
        window.Height = 880;
        Open(window, "Scenes.cs");
        CodeEditor code = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(code, "// Typed here.");
        code.ScrollTo(new Vector(0, code.ScrollOffset.Y + code.PointOf(code.Selections.Primary.Caret).Y - (code.Bounds.Height / 2)));
        code.Focus();
        Ui.Press(window, "ENTER");
        window.KeyTextInput("System.Math.Max(");
        Ui.WaitFor(() => window.Assist.StepsOverloads, () => $"Math.Max's overloads to step through: {window.Assist.SignatureText}");
        Ui.Settle();
        double left = window.Assist.SignatureCard!.TranslatePoint(default, window)!.Value.X;
        double widest = window.Assist.SignatureCard!.Bounds.Width;
        for (int i = 0; i < 12; i++)
        {
            string before = window.Assist.SignatureText!;
            Ui.Press(window, Keys(AppActions.NextOverload));
            Ui.WaitFor(() => window.Assist.SignatureText != before, () => $"another overload chosen at step {i + 1}: {window.Assist.SignatureText}");
            Ui.Settle();
            Border stepped = window.Assist.SignatureCard!;
            double now = stepped.TranslatePoint(default, window)!.Value.X;
            Assert.True(Math.Abs(now - left) < 0.5 && stepped.Bounds.Width >= widest - 0.5,
                $"Parameter Info stepped to its overload {i + 2} moved its left edge from {left:0.#} to {now:0.#}, or narrowed from {widest:0.#} to {stepped.Bounds.Width:0.#}");
            widest = Math.Max(widest, stepped.Bounds.Width);
        }
    }

    /// <summary>Parameter Info at an editor's top rows, where its whole card fits clear of the completion list on neither side
    /// of its line, stays in sight once the list opens (#3308): at 1400x880 with Problems open, the room over the caret's
    /// line holding its signature but not its whole card, the list opens under the line and the card stands over it, lower
    /// than alone, its signature whole in sight, covering neither the list, the list's card nor the line; and back whole
    /// as the list closes.</summary>
    private void Parameter_info_at_an_editors_top_rows_stays_in_sight_beside_the_completion_list_given_way_to_its_signature(MainWindow window)
    {
        window.Width = 1400;
        window.Height = 880;
        Open(window, "Scenes.cs");
        window.ShowToolWindow(ToolWindowIds.Problems);
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "// Typed here.");
        editor.ScrollTo(new Vector(0, editor.ScrollOffset.Y + editor.PointOf(editor.Selections.Primary.Caret).Y - (editor.Bounds.Height / 2)));
        editor.Focus();
        Ui.Press(window, "ENTER");
        window.KeyTextInput("child.AddChild(");
        Ui.WaitFor(() => window.Assist.SignatureText?.Contains("Node node", StringComparison.Ordinal) == true, () => $"AddChild's card mid-editor: {window.Assist.SignatureText}");
        Ui.Settle();
        Border alone = window.Assist.SignatureCard!;
        double whole = alone.Bounds.Height;
        double head = Head(alone).Bounds.Height + alone.Padding.Top + alone.Padding.Bottom + alone.BorderThickness.Top + alone.BorderThickness.Bottom;
        Assert.True(whole - head > editor.LineHeight, $"AddChild's card at {whole:0.#} is little more than its signature at {head:0.#}, so nothing here shows it giving way");

        // The caret's line where the room over it holds the signature but not the whole card.
        Ui.Press(window, "ESCAPE");
        Ui.WaitFor(() => window.Assist.SignatureCard is null, () => $"Parameter Info closed by Escape, not {window.Assist.SignatureText}");
        double over = (head + whole) / 2;
        editor.ScrollTo(new Vector(0, editor.ScrollOffset.Y + editor.PointOf(editor.Selections.Primary.Caret).Y - over - Gaps.Hair));
        Ui.Settle();
        Ui.Press(window, "BACK");
        window.KeyTextInput("(");
        Ui.WaitFor(() => window.Assist.SignatureCard is not null, () => "AddChild's card at the editor's top rows");
        window.KeyTextInput("o");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("other") && window.Assist.SignatureCard is not null,
            () => $"other offered beside AddChild's card, where the list holds [{string.Join(", ", window.Assist.CompletionLabels.Take(10))}]");
        Ui.Settle();
        Rect list = window.Assist.CompletionPlace!.Value;
        double line = editor.TranslatePoint(editor.PointOf(editor.Selections.Primary.Caret), window)!.Value.Y;
        Assert.True(list.Top >= line + editor.LineHeight - 0.5, $"The completion list at {list} stands over the line at {line:0.#}, where the top rows leave it no room");
        Border card = window.Assist.SignatureCard!;
        Assert.False(window.Assist.SignatureGivesWay, $"Parameter Info waits unseen beside the completion list at {list}, though its signature, {head:0.#} tall, fits in the {over:0.#} over its line");
        Assert.True(card.Opacity == 1 && card.IsHitTestVisible, "Parameter Info stands over its line, yet is drawn unseen or takes no pointer");
        Rect shown = Where(card);
        Assert.True(shown.Bottom <= line + 0.5 && shown.Top >= line - over - Gaps.Hair - 0.5,
            $"Parameter Info at {shown} stands elsewhere than in the {over:0.#} over its line at {line:0.#}");
        Assert.True(shown.Height < whole - 0.5, $"Parameter Info at {shown} stands {shown.Height:0.#} tall, as tall as alone at {whole:0.#}, where over its line it gives way");
        Rect signature = Where(Head(card));
        Assert.True(Head(card).IsEffectivelyVisible && signature.Top >= shown.Top - 0.5 && signature.Bottom <= shown.Bottom + 0.5,
            $"Parameter Info's signature at {signature} is cut short or hidden in its card at {shown}");
        Assert.False(shown.Intersects(list), $"Parameter Info at {shown} stands over the completion list at {list}");
        if (window.Assist.ItemCard is { IsVisible: true } item)
        {
            Assert.False(shown.Intersects(Where(item)), $"Parameter Info at {shown} stands over the list's card at {Where(item)}");
            Assert.True(Where(item).Top >= line + editor.LineHeight - 0.5, $"The list's card at {Where(item)} stands on Parameter Info's side of the line at {line:0.#}, where it gives way to it");
        }

        Ui.Press(window, "ESCAPE");
        Ui.WaitFor(() => !window.Assist.IsCompletionOpen, () => "the completion list closed by Escape");
        Ui.WaitFor(() => window.Assist.SignatureCard is { } back && !window.Assist.SignatureGivesWay && Math.Abs(back.Bounds.Height - whole) < 0.5,
            () => $"Parameter Info back whole, {whole:0.#} tall, as the list closed, not {window.Assist.SignatureCard?.Bounds.Height:0.#}");

        Rect Where(Control control) => new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

        static Control Head(Border card) => card.GetVisualDescendants().OfType<ColouredCode>().First();
    }

    /// <summary>The completion list and its cards show code at the code's size in force and take the display scale, as the
    /// editor does (#3317): at 18 and 125% each row's name stands whole at the editor's size, its row as tall as it takes,
    /// its detail at the caption's step; the cards' code at it, their words at the caption's step; at 960 the list's card is
    /// never narrowed past where its code reads; and a card with the room holds a line of code at twice the size as well.</summary>
    private void The_completion_list_and_its_cards_show_code_at_the_codes_size_their_rows_following_and_take_the_display_scale(MainWindow window, AppSettings defaults)
    {
        window.Width = 1400;
        window.Height = 880;
        Open(window, "Scenes.cs");
        try
        {
            window.ApplySettings(window.Settings with { EditorFontSize = 18, DisplayScale = 1.25 });
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            Assert.Equal(18, editor.FontSize);
            Ui.PlaceAfter(editor, "// Typed here.");
            editor.ScrollTo(new Vector(0, editor.ScrollOffset.Y + editor.PointOf(editor.Selections.Primary.Caret).Y - (editor.Bounds.Height / 3)));
            editor.Focus();
            Ui.Press(window, "ENTER");
            window.KeyTextInput("child.");
            Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("AddChild") && window.Assist.ItemCard is not null,
                () => $"Node's members listed with the chosen one's card: [{string.Join(", ", window.Assist.CompletionLabels.Take(10))}]");
            Ui.Settle();
            IReadOnlyList<Control> rows = window.Assist.CompletionRowControls;
            Assert.NotEmpty(rows);
            foreach (Control row in rows)
            {
                TextBlock name = row.GetVisualDescendants().OfType<TextBlock>().First(t => t.Classes.Contains(StyleClasses.Code));
                ListBoxItem band = row.FindAncestorOfType<ListBoxItem>()!;
                Assert.True(name.FontSize == editor.FontSize, $"The completion row '{name.Text}' is at {name.FontSize}, where the editor's code is at {editor.FontSize}");
                Assert.True(!name.TextLayout.TextLines.Any(l => l.HasCollapsed) && name.Bounds.Height >= name.TextLayout.Height - 0.5,
                    $"The completion row '{name.Text}' is cut short at {editor.FontSize}");
                Assert.True(band.Bounds.Height > ListRow.Height && band.Bounds.Height >= name.Bounds.Height + name.Margin.Top + name.Margin.Bottom - 0.5,
                    $"The completion row '{name.Text}' is {band.Bounds.Height:0.#} tall, short of its name {name.Bounds.Height:0.#} tall at {editor.FontSize}");
                foreach (TextBlock detail in row.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains(StyleClasses.Caption)))
                {
                    Assert.True(detail.FontSize == TypeRamp.Caption, $"The completion row '{name.Text}' has its detail at {detail.FontSize}, not the caption's {TypeRamp.Caption}");
                }
            }
            AssertCodeAtSize(window.Assist.ItemCard!, "The list's card");
            Assert.True(Scale(rows[0]) == 1.25 && Scale(window.Assist.ItemCard!) == 1.25 && Scale(editor) == 1.25,
                $"At 125% the completion list is drawn at {Scale(rows[0])}, its card at {Scale(window.Assist.ItemCard!)} and the editor at {Scale(editor)}");

            Ui.Press(window, "ESCAPE");
            Ui.WaitFor(() => !window.Assist.IsCompletionOpen, () => "the completion list closed by Escape");
            window.KeyTextInput("AddChild(");
            Ui.WaitFor(() => window.Assist.SignatureText?.Contains("Node node", StringComparison.Ordinal) == true, () => $"AddChild's card: {window.Assist.SignatureText}");
            Ui.Settle();
            AssertCodeAtSize(window.Assist.SignatureCard!, "Parameter Info");
            Assert.True(Scale(window.Assist.SignatureCard!) == 1.25, $"At 125% Parameter Info is drawn at {Scale(window.Assist.SignatureCard!)}");
        }
        finally
        {
            ResetWindow(window, defaults);
        }

        // At 960 the room beside the list is narrower than its card of a short signature: the card stands where it reads whole.
        window.Width = MainWindow.SmallestWidth;
        window.Height = 700;
        Open(window, "Scenes.cs");
        try
        {
            window.ApplySettings(window.Settings with { EditorFontSize = 18, DisplayScale = 1.25 });
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            Ui.PlaceAfter(editor, "// Typed here.");
            editor.ScrollTo(new Vector(0, editor.ScrollOffset.Y + editor.PointOf(editor.Selections.Primary.Caret).Y - (editor.Bounds.Height / 2)));
            editor.Focus();
            Ui.Press(window, "ENTER");
            window.KeyTextInput("child.AddChild(o");
            Ui.WaitFor(() => window.Assist.CompletionChosen == "other" && window.Assist.ItemCard is not null,
                () => $"other chosen at 960 with its card, where the list holds [{string.Join(", ", window.Assist.CompletionLabels.Take(10))}]");
            Ui.Settle();
            Border card = window.Assist.ItemCard!;
            ColouredCode[] code = [.. card.GetVisualDescendants().OfType<ColouredCode>().Where(c => c.IsEffectivelyVisible)];
            Assert.NotEmpty(code);
            Assert.True(code.All(c => c.LinesBroken == 0),
                $"other's card at {window.Assist.ItemCardPlace?.Card} beside the list at {window.Assist.ItemCardPlace?.List} breaks its short code into "
                + $"{string.Join(", ", code.Select(c => c.LinesBroken))} lines more than it lays out, narrowed past where it reads");
        }
        finally
        {
            ResetWindow(window, defaults);
        }

        // A card with the room holds as much code to a line however large the code is, its words as wide as ever (#4314).
        window.Width = 1400;
        window.Height = 880;
        Open(window, "Captures.cs");
        try
        {
            foreach (double size in new[] { AppSettings.OwnCodeSize, AppSettings.OwnCodeSize * 2 })
            {
                window.ApplySettings(window.Settings with { EditorFontSize = size });
                Ui.Settle();
                Ui.PlaceAfter(window.EditorArea.CodeEditor, "Counts.Cou");
                window.EditorArea.CodeEditor.Focus();
                Ui.Run(window, AppActions.QuickDocumentation);
                Ui.WaitFor(() => window.Assist.HoverCard is not null, () => $"Counted's card at {size}");
                Ui.Settle();
                Border card = window.Assist.HoverCard!;
                ColouredCode signature = card.GetVisualDescendants().OfType<ColouredCode>().First();
                Assert.True(signature.Shown == signature.Code && signature.LinesBroken == 0,
                    $"At {size} the card, {card.Bounds.Width:0.#} wide, breaks a signature it holds on one line at {AppSettings.OwnCodeSize}:\n{signature.Shown}");
                AssertCodeAtSize(card, $"Quick Documentation at {size}");
                Ui.Press(window, "ESCAPE");
            }
        }
        finally
        {
            ResetWindow(window, defaults);
        }

        void AssertCodeAtSize(Border card, string what)
        {
            ColouredCode[] code = [.. card.GetVisualDescendants().OfType<ColouredCode>().Where(c => c.IsEffectivelyVisible)];
            Assert.NotEmpty(code);
            foreach (ColouredCode shown in code)
            {
                TextBlock words = shown.GetVisualDescendants().OfType<TextBlock>().First();
                Assert.True(words.FontSize == window.EditorArea.CodeEditor.FontSize, $"{what} draws its code at {words.FontSize}, where the editor's is at {window.EditorArea.CodeEditor.FontSize}");
            }
            TextBlock[] prose = [.. card.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Classes.Contains(StyleClasses.Caption))];
            Assert.True(prose.All(t => t.FontSize == TypeRamp.Caption), $"{what} has words at [{string.Join(", ", prose.Select(t => t.FontSize))}], not the caption's {TypeRamp.Caption}");
            Assert.True(prose.All(t => t.Bounds.Width <= PopupFrame.CardWords + 0.5), $"{what} has words {prose.Max(t => t.Bounds.Width):0.#} wide, past the {PopupFrame.CardWords} they read at");
        }

        static double Scale(Visual shown) => shown.TransformToVisual(TopLevel.GetTopLevel(shown)!)!.Value.M11;
    }

    /// <summary>Parameter Info of a call of forty overloads, taller than the room over or under its line, gives way: its
    /// overloads scroll with the one chosen in sight, the first and one stepped to, the card clear of the line typed and the
    /// caret and inside the window, at 960x700 with and without the Run window open and at 960x500 (#3092); the one chosen
    /// drawn as a chosen row is, its mark beside its ground, round its code on the editor's ground, in Passenger's look and
    /// Cubicle's, dark and light (#3310).</summary>
    private void Parameter_info_of_many_overloads_gives_way_clear_of_its_line_inside_the_window_its_chosen_overload_in_sight(MainWindow window, AppSettings defaults)
    {
        foreach ((double height, bool run) in new[] { (700.0, false), (700.0, true), (MainWindow.SmallestHeight, true) })
        {
            string at = $"{MainWindow.SmallestWidth}x{height}{(run ? " with the Run window open" : "")}";
            window.Width = MainWindow.SmallestWidth;
            window.Height = height;
            Open(window, "Scenes.cs");
            if (run)
            {
                window.DockHost.Show(ToolWindowIds.Run);
            }
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            try
            {
                Ui.PlaceAfter(editor, "// Typed here.");
                editor.ScrollTo(new Vector(0, editor.ScrollOffset.Y + editor.PointOf(editor.Selections.Primary.Caret).Y - (editor.Bounds.Height / 2)));
                editor.Focus();
                Ui.Press(window, "ENTER");
                window.KeyTextInput("System.Text.Json.JsonSerializer.Deserialize(");
                Ui.WaitFor(() => Chosen() is not null, () => $"Deserialize's overloads listed at {at}, where the card says {window.Assist.SignatureText ?? "nothing"}");
                AssertPlaced("its first overload");
                for (int i = 0; i < 3; i++)
                {
                    Ui.Press(window, Keys(AppActions.NextOverload));
                }
                Ui.WaitFor(() => window.Assist.SignatureText?.Contains(Passenger.App.CSharp.AssistWords.OverloadOf(at: 4, count: 40).Shown, StringComparison.Ordinal) == true,
                    () => $"the fourth overload chosen at {at} after Next Overload's keys three times: {window.Assist.SignatureText}");
                AssertPlaced("its fourth overload, stepped to");
                if (!run)
                {
                    AssertChosenAsARow();
                }
            }
            finally
            {
                ResetWindow(window, defaults);
            }

            Border? Chosen() => window.Assist.SignatureCard?.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.Classes.Contains(StyleClasses.Chosen));

            // The card clear of the line typed, inside the window, its overloads scrolling with the one chosen in sight.
            void AssertPlaced(string chosenOne)
            {
                Ui.Settle();
                Border card = window.Assist.SignatureCard!;
                Rect shown = new(card.TranslatePoint(default, window)!.Value, card.Bounds.Size);
                double top = editor.TranslatePoint(editor.PointOf(editor.Selections.Primary.Caret), window)!.Value.Y;
                Assert.True(shown.Bottom <= top + 0.5 || shown.Top >= top + editor.LineHeight - 0.5,
                    $"At {at} Parameter Info at {chosenOne}, at {shown}, stands over the line typed, from {top:0.#} to {top + editor.LineHeight:0.#}, hiding what is typed and the caret");
                Assert.True(new Rect(window.Bounds.Size).Inflate(0.5).Contains(shown), $"At {at} Parameter Info at {chosenOne}, at {shown}, runs out of the window at {window.Bounds.Size}");
                Border chosen = Chosen()!;
                ScrollViewer rows = chosen.FindAncestorOfType<ScrollViewer>()!;
                Rect view = new(rows.TranslatePoint(default, window)!.Value, rows.Bounds.Size);
                Rect row = new(chosen.TranslatePoint(default, window)!.Value, chosen.Bounds.Size);
                Assert.True(rows.Extent.Height > rows.Viewport.Height + 1 && view.Inflate(0.5).Contains(row),
                    $"At {at} the overloads at {chosenOne} show whole ({rows.Extent.Height:0.#} in {rows.Viewport.Height:0.#}) or the one chosen at {row} lies out of their sight at {view}");
            }

            // The overload chosen drawn as a chosen row is in each look, dark and light (#3310).
            void AssertChosenAsARow()
            {
                try
                {
                    foreach (SourcedTheme? look in new[] { null, SourcedTheme.BuiltIn("Cubicle") })
                    {
                        window.ApplySettings(window.Settings with { Look = look });
                        foreach (ThemeVariant variant in new[] { ThemeVariant.Dark, ThemeVariant.Light })
                        {
                            window.RequestedThemeVariant = variant;
                            Ui.Settle();
                            AssertDrawnChosen(window, Chosen()!, $"At {at} in {look?.Name ?? "Passenger"}'s {variant} look");
                        }
                    }
                }
                finally
                {
                    window.RequestedThemeVariant = null;
                    window.ApplySettings(window.Settings with { Look = null });
                }
            }
        }
    }

    /// <summary>Quick Documentation of a member documented at length stands inside the editor's rows and clear of the line
    /// it is of, its words scrolling in the card where they are taller than the room. Pressed again it gives the card the
    /// keys (#2859): Down and Page Down read it to its end, Home back, Tab steps to a link, ringed on every side (#3110), and
    /// Enter follows it, the code unchanged; and a card the caret moves off the word of is gone.</summary>
    private void Quick_documentation_of_a_long_description_stands_inside_the_editor_and_pressed_again_gives_its_card_the_keys_to_read_it_and_follow_a_link(MainWindow window)
    {
        window.Height = 500;
        Open(window, "Scenes.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        string code = editor.Document.Snapshot.ToString();
        Ui.PlaceAfter(editor, "public void AddCh");
        editor.Focus();
        Ui.Run(window, AppActions.QuickDocumentation);
        Ui.WaitFor(() => window.Assist.HoverCard is not null, "AddChild's card at Quick Documentation");
        Ui.Settle();
        Border card = window.Assist.HoverCard!;
        Rect at = new(card.TranslatePoint(default, window)!.Value, card.Bounds.Size);
        Rect room = new(editor.TranslatePoint(default, window)!.Value, editor.Bounds.Size);
        double line = editor.TranslatePoint(editor.PointOf(editor.Selections.Primary.Caret), window)!.Value.Y;
        Assert.True(room.Inflate(0.5).Contains(at) && (at.Bottom <= line + 0.5 || at.Top >= line + editor.LineHeight - 0.5),
            $"AddChild's card of many paragraphs lies at {at}, past the editor's rows at {room} or over its own line at {line:0.#}: its last words are cut off");
        ScrollViewer words = Assert.Single(card.GetVisualDescendants().OfType<ScrollViewer>(), s => s.Content is StackPanel);
        Assert.True(words.Extent.Height > words.Viewport.Height + 1,
            $"The card's words show whole ({words.Extent.Height:0.#} in {words.Viewport.Height:0.#}), so the room was not short for them");

        Ui.Run(window, AppActions.QuickDocumentation);
        Assert.True(card.IsKeyboardFocusWithin, "Quick Documentation pressed again left the keys in the editor, not the card");
        Ui.Press(window, "DOWN");
        Assert.True(words.Offset.Y > 0, "Down in the card moved nothing of its words");
        for (int i = 0; i < 30 && words.Offset.Y < words.Extent.Height - words.Viewport.Height - 0.5; i++)
        {
            Ui.Press(window, "PAGE_DOWN");
        }
        Control last = card.GetVisualDescendants().OfType<TextBlock>().Last(t => t.IsEffectivelyVisible && t.Bounds.Height > 0);
        Rect end = new(last.TranslatePoint(default, window)!.Value, last.Bounds.Size);
        Assert.True(end.Bottom <= at.Bottom + 0.5 && end.Bottom > at.Top, $"Paged to its end, the card at {at} shows its last words at {end}, not inside it");
        Ui.Press(window, "HOME");
        Assert.True(words.Offset.Y == 0, $"Home in the card left its words {words.Offset.Y:0.#} down");

        AssertLinesFilled(card);
        Color focus = ((ISolidColorBrush)Tokens.Brush(card, TokenKeys.Focus)!).Color;
        for (int i = 0; i < 40 && window.Assist.HoverLink != "Disabled"; i++)
        {
            Ui.Press(window, "TAB");
            AssertRinged();
        }
        Assert.True(window.Assist.HoverLink == "Disabled", $"Tab in the card never stepped to InternalMode.Disabled's link, stopping at {window.Assist.HoverLink ?? "none"}");
        Ui.Press(window, "ENTER");
        TextSnapshot text = editor.Document.Snapshot;
        int disabled = text.GetLineFromOffset(code.IndexOf("Disabled,", StringComparison.Ordinal));
        Ui.WaitFor(() => editor.CaretPosition.Line == disabled, () => $"the caret at InternalMode.Disabled's line once Enter followed its link, not at line {editor.CaretPosition.Line + 1}");
        Assert.Null(window.Assist.HoverCard);
        Assert.True(editor.Document.Snapshot.ToString() == code, "The keys given the card reached the code, which changed");

        Ui.PlaceAfter(editor, "bool forceRead");
        Ui.Run(window, AppActions.QuickDocumentation);
        Ui.WaitFor(() => window.Assist.HoverCard is not null, "forceReadableName's card at Quick Documentation");
        Ui.Press(window, "RIGHT");
        Assert.True(window.Assist.HoverCard is not null, "A card went as the caret moved within the word it is of");
        Ui.Press(window, "END");
        Ui.WaitFor(() => window.Assist.HoverCard is null, "the card gone once the caret moved off the word it is of");

        // Asked again, the caret off the word before the server's answer comes (#3392): no card opens where it no longer is.
        Ui.PlaceAfter(editor, "bool forceRead");
        TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task held = window.CSharpService!.Session!.Server.HoldNextAnswer(window.CSharpService.For(window.EditorArea.Active!)!.Lsp!.HoverMethod, static _ => true, released.Task);
        try
        {
            Ui.Run(window, AppActions.QuickDocumentation, settle: false);
            Ui.PumpUntil(() => held.IsCompleted, "the server's description of forceReadableName at Quick Documentation, held");
            Ui.Press(window, "END", settle: false);
        }
        finally
        {
            released.TrySetResult();
        }
        Ui.Settle();
        Assert.True(window.Assist.HoverCard is null, "A card opened for forceReadableName once its answer came, the caret long gone from its word");

        // The link stepped to is ringed on each side of it, at a line's start and end and the card's top as anywhere (#3110).
        void AssertRinged()
        {
            foreach (SelectableWords ringed in card.GetVisualDescendants().OfType<SelectableWords>().Where(w => w.Stepped is not null))
            {
                Rect[] runs = [.. ringed.TextLayout.HitTestTextRange(ringed.Stepped!.Value.Start, ringed.Stepped.Value.End - ringed.Stepped.Value.Start)];
                Rect run = runs[0].Translate(new Vector(ringed.Padding.Left, ringed.Padding.Top));
                Rect middle = run.Inflate(FocusRing.Gap + (FocusRing.RingWidth / 2));
                Point[] sides = [new(run.Center.X, middle.Top), new(run.Center.X, middle.Bottom), new(middle.Left, run.Center.Y), new(middle.Right, run.Center.Y)];
                Color[] drawn = Ui.Pixels(window, [.. sides.Select(side => ringed.TranslatePoint(side, window)!.Value)]);
                Assert.True(runs.Length > 1 || drawn.All(colour => colour == focus),
                    $"The ring round {ringed.TextOf(ringed.Stepped.Value)}'s link, at {run} of words {ringed.Bounds.Width:0.#} wide, is drawn {string.Join(", ", drawn)} at its top, foot, start and end, not {focus} all round");
            }
        }
    }

    /// <summary>Fails unless Parameter Info's overload chosen is drawn as a chosen row is (#3310): the chosen mark at its start
    /// beside the chosen row's ground round its code, the code on the editor's current line laid over the editor's ground,
    /// which every colour of the code is read on.</summary>
    private static void AssertDrawnChosen(MainWindow window, Border chosen, string where)
    {
        Thickness inset = chosen.Padding;
        Color[] drawn = Ui.Pixels(window, [.. new[] { new Point(1, chosen.Bounds.Height / 2), new Point(chosen.Bounds.Width / 2, inset.Top / 2),
            new Point(inset.Left + ChosenMark.Breadth, chosen.Bounds.Height / 2) }.Select(p => chosen.TranslatePoint(p, window)!.Value)]);
        Color line = Token(TokenKeys.Editor_CurrentLine);
        Color editor = Token(TokenKeys.Editor_Background);
        Color[] wanted = [Token(TokenKeys.ChosenMark), Token(TokenKeys.RowSelected),
            Color.FromRgb(Over(line.R, editor.R), Over(line.G, editor.G), Over(line.B, editor.B))];
        Assert.True(inset.Top >= 2 && drawn.Zip(wanted).All(pair => Math.Abs(pair.First.R - pair.Second.R) <= 3 && Math.Abs(pair.First.G - pair.Second.G) <= 3
            && Math.Abs(pair.First.B - pair.Second.B) <= 3),
            $"{where} the overload chosen, inset {inset}, draws {drawn[0]} at its start, {drawn[1]} round its code and {drawn[2]} under it, where a chosen row draws "
            + $"the chosen mark's {wanted[0]} beside its ground's {wanted[1]}, its code on the editor's current line, {wanted[2]}");

        Color Token(string key) => window.TryFindResource(key, window.ActualThemeVariant, out object? found) && found is ISolidColorBrush brush ? brush.Color : default;

        byte Over(byte top, byte under) => (byte)Math.Round(((top * line.A) + (under * (255 - line.A))) / 255.0);
    }

    /// <summary>The keys an action runs from where it is pressed, as the keymap in force has them.</summary>
    private static string Keys(string action) =>
        AppActions.Keymap().ShortcutsFor(AppActions.KeysIn(action)).First(s => s.Second is null).Notation();

    /// <summary>A call documented as Godot documents its own: a summary of many paragraphs, a note and an example, its
    /// parameters named in it rather than given words of their own; and a print of a string or of a params list, the
    /// list's words long. The call is typed among lines enough for the caret to stand mid-editor.</summary>
    private static readonly string ScenesCode = $$"""
        namespace Scenes;

        public enum InternalMode
        {
            Disabled,
            Front,
            Back,
        }

        public class Node
        {
            /// <summary>
            /// <para>Adds a child <paramref name="node"/>. Nodes can have any number of children, but every child must have a unique name. Child nodes are automatically deleted when the parent node is deleted, so an entire scene can be removed by deleting its topmost node.</para>
            /// <para>If <paramref name="forceReadableName"/> is <see langword="true"/>, improves the readability of the added <paramref name="node"/>. If not named, the <paramref name="node"/> is renamed to its type, and if it shares a name with a sibling, a number is suffixed more appropriately. This operation is very slow.</para>
            /// <para>If <paramref name="internal"/> is different than <see cref="InternalMode.Disabled"/>, the child will be added as internal node. These nodes are ignored by methods that list children, unless asked for them. It also prevents these nodes being duplicated with their parent.</para>
            /// <para><b>Note:</b> If <paramref name="node"/> already has a parent, this method will fail. Remove it from its current parent first. For example:</para>
            /// <para><code>
            /// Node childNode = GetChild(0);
            /// if (childNode.GetParent() != null)
            /// {
            ///     childNode.GetParent().RemoveChild(childNode);
            /// }
            /// AddChild(childNode);
            /// </code></para>
            /// <para>If you need the child node to be added below a specific node in the list of children, add it as a sibling instead of this method.</para>
            /// </summary>
            public void AddChild(Node node, bool forceReadableName = false, InternalMode @internal = InternalMode.Disabled)
            {
            }
        }

        public static class Out
        {
            /// <summary>Prints the words as they are.</summary>
            /// <param name="what">The words.</param>
            public static void Print(string what)
            {
            }

            /// <summary>Prints each value in turn.</summary>
            /// <param name="what">
            /// <para>The values printed one after another on one line, with no space between them, each as it reads as text.</para>
            /// <para>A node reads as its name and its kind, a vector as its parts in brackets, and a colour as its four channels.</para>
            /// <para>A value that is null reads as the word null, never as nothing, so a line still says how many values it printed.</para>
            /// <para>A list reads as its items in square brackets, each as it reads alone, a comma and a space between them.</para>
            /// <para>A dictionary reads as its pairs in braces, each key and value with a colon between them, in the order they were added.</para>
            /// <para>A value of a type of the program's own reads as its text, which the type may give, else as its kind in angle brackets.</para>
            /// </param>
            public static void Print(params object[] what)
            {
            }
        }

        static class Scene
        {
            static void Build(Node child, Node other)
            {
        {{string.Concat(Enumerable.Range(1, 30).Select(i => $"        int before{i} = {i};\n"))}}        // Typed here.
        {{string.Concat(Enumerable.Range(1, 30).Select(i => $"        int after{i} = {i};\n"))}}    }
        }
        """;

    private const string FitsCode = "static class Fits\n{\n    public static bool Check()\n    {\n        int abc = 1;\n        bool aef = true;\n"
        + "        int count = 2;\n        string caption = \"\";\n        if ()\n        {\n        }\n        Name();\n        return ;\n    }\n\n"
        + "    private static void Name(string text)\n    {\n    }\n}\n";

    private void CamelHumps_typed_offer_the_names_they_start_after_the_prefix_matches_and_enter_writes_the_one_chosen(MainWindow window)
    {
        Open(window, "Program.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "static void Main()\n    {");
        editor.Focus();
        Ui.Press(window, "ENTER");
        window.KeyTextInput("var built = new System.Text.");
        Ui.Settle();
        Type("SB");
        Assert.True(window.Assist.CompletionLabels.FirstOrDefault() == "StringBuilder",
            $"Typing SB offered [{string.Join(", ", window.Assist.CompletionLabels.Take(5))}], not StringBuilder first");
        Ui.Press(window, "ENTER");
        Ui.Settle();
        Assert.Contains("new System.Text.StringBuilder", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);

        // A lower-case hump then capitals, as gTOD names GetTypeOrDefault.
        window.KeyTextInput("();");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("int at = \"text\".");
        Ui.Settle();
        Type("lIO");
        Assert.True(window.Assist.CompletionLabels.Take(2).SequenceEqual(["LastIndexOf", "LastIndexOfAny"]),
            $"Typing lIO offered [{string.Join(", ", window.Assist.CompletionLabels.Take(5))}], not LastIndexOf then LastIndexOfAny");
        Ui.Press(window, "ENTER");
        Ui.Settle();
        Assert.Contains("int at = \"text\".LastIndexOf()", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);

        // A name the humps start comes after every name the letters begin.
        window.KeyTextInput("'x'");
        window.KeyTextInput(")");
        window.KeyTextInput(";");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("bool plain = \"text\".");
        Ui.Settle();
        Type("IN");
        IReadOnlyList<string> labels = window.Assist.CompletionLabels;
        int humps = labels.ToList().IndexOf("IsNormalized");
        Assert.True(humps > 0 && labels.Take(humps).All(l => l.StartsWith("IN", StringComparison.OrdinalIgnoreCase))
            && !labels.Skip(humps).Any(l => l.StartsWith("IN", StringComparison.OrdinalIgnoreCase)),
            $"Typing IN offered [{string.Join(", ", labels.Take(8))}], not IsNormalized after every name beginning with In");
        Ui.Press(window, "ESCAPE");

        // An acronym's last capital before lower case starts a word, as IPAddress is IP + Address.
        window.KeyTextInput(";");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("var address = System.Net.");
        Ui.Settle();
        Type("IA");
        Assert.True(window.Assist.CompletionLabels.Contains("IPAddress"),
            $"Typing IA offered [{string.Join(", ", window.Assist.CompletionLabels.Take(5))}], not IPAddress");
        Ui.Press(window, "ESCAPE");

        void Type(string letters)
        {
            foreach (char letter in letters)
            {
                window.KeyTextInput(letter.ToString());
                Ui.Settle();
            }
        }
    }

    /// <summary>The templates are offered however quickly their name is typed: "prop" typed on between a type's members
    /// before the server's list for its first letter comes, or before the list's later part does, is the template, which Tab
    /// writes, where the list opened on PropertyInfo and Tab wrote that with its using (#3556).</summary>
    private void A_template_typed_on_before_the_servers_list_or_its_later_part_comes_is_offered_first_and_written_by_tab(MainWindow window)
    {
        Open(window, "Point.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Passenger.Lsp.LanguageServer server = window.CSharpService!.Session!.Server;
        string[] parts = server.ExtensionProblem is null ? [Passenger.Roslyn.Extension.ExtensionMethods.Completion, Passenger.Roslyn.Extension.ExtensionMethods.LaterCompletion]
            : [Passenger.Lsp.LspMethods.Completion];
        string before = editor.Document.Snapshot.ToString();
        foreach (string part in parts)
        {
            Ui.PlaceAfter(editor, "public int X { get; }");
            editor.Focus();
            Ui.Press(window, "ENTER");
            TaskCompletionSource answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Task held = server.HoldNextAnswer(part, _ => true, answered.Task);
            try
            {
                window.KeyTextInput("p");
                Ui.AwaitPumped(held, $"{part}'s answer for the name's first letter, held");
                foreach (char letter in "rop")
                {
                    window.KeyTextInput(letter.ToString());
                }
            }
            finally
            {
                answered.SetResult();
            }
            Ui.WaitFor(() => window.Assist.CompletionLabels.Count > 0, $"the list of prop, once {part} is answered");
            Ui.Settle();
            Assert.True(window.Assist.CompletionLabels[0] == "prop", $"prop typed before {part} was answered lists [{string.Join(", ", window.Assist.CompletionLabels.Take(5))}], its template not first");
            Ui.Press(window, "TAB");
            Assert.True(editor.IsInSnippet && editor.Document.Snapshot.ToString() == before.Replace("public int X { get; }", "public int X { get; }\n    public int Name { get; set; }", StringComparison.Ordinal),
                $"Tab on prop typed before {part} was answered wrote:\n{editor.Document.Snapshot}");
            Ui.Press(window, "ESCAPE");
            while (editor.Document.Snapshot.ToString() != before)
            {
                Assert.True(editor.Document.CanUndo, $"Undo did not bring the file back:\n{editor.Document.Snapshot}");
                Ui.Run(window, EditorActions.Undo);
            }
        }
    }

    /// <summary>An Undo or a Backspace that takes back the word a list was opened for closes the list, so the Enter after it
    /// breaks the line, where it wrote the template the list chose then (#3572), and a list opened at a dot stays as the
    /// name after it is taken back; and a list goes as the keys leave the editor for a tool window.</summary>
    private void A_list_closes_as_Undo_or_Backspace_takes_back_its_word_and_as_the_keys_leave_the_editor(MainWindow window)
    {
        Open(window, "Loop.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "int total = 0;");
        editor.Focus();
        Ui.Press(window, "ENTER");
        foreach ((string by, Action takeBack) in ((string, Action)[])[("Undo", () => Ui.Run(window, EditorActions.Undo)), ("Backspace", () => Ui.Press(window, "BACK_SPACE"))])
        {
            TextSnapshot before = editor.Document.Snapshot;
            TypeC();
            takeBack();
            Assert.False(window.Assist.IsCompletionOpen, $"{by} took back the c and left its list: {string.Join(", ", window.Assist.CompletionLabels.Take(5))}");
            Assert.Equal(before.ToString(), editor.Document.Snapshot.ToString());
            Ui.Press(window, "ENTER");
            Assert.True(editor.Document.Snapshot.LineCount == before.LineCount + 1 && !editor.Document.Snapshot.ToString().Contains("Console", StringComparison.Ordinal),
                $"Enter after {by} did not break the line alone:\n{editor.Document.Snapshot}");
        }

        window.KeyTextInput("total.");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("CompareTo"), "an int's members after its dot");
        window.KeyTextInput("C");
        Ui.Press(window, "BACK_SPACE");
        Assert.True(window.Assist.IsCompletionOpen, "The members listed at the dot went with a letter typed after it and taken back");
        Ui.Press(window, "ESCAPE");
        Ui.Press(window, "ENTER");

        TypeC();
        Ui.Run(window, AppActions.ShowStructure);
        Assert.False(window.Assist.IsCompletionOpen, "The list stayed over the code once Structure had the keys");
        Ui.Run(window, AppActions.HideToolWindow);

        void TypeC()
        {
            window.KeyTextInput("c");
            Ui.WaitFor(() => window.Assist.IsCompletionOpen && window.Assist.CompletionLabels.Count > 0, "the list for c");
        }
    }

    /// <summary>After a value's dot where an int is wanted, a member of its type's own whose type fits comes first, and where
    /// none fits its own lead all the same: GetHashCode, an int as every object's is, came first and Enter put it in
    /// (#3557).</summary>
    private void Where_a_number_is_wanted_a_types_own_members_lead_the_four_every_object_has(MainWindow window)
    {
        Open(window, "Loop.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        foreach ((string value, string[] own, string first) in ((string, string[], string)[])[("new Disc()", ["Describe", "Perimeter", "Radius"], "Describe"), ("new Point()", ["X", "Y"], "X")])
        {
            Ui.PlaceAfter(editor, "int total = 0;");
            editor.Focus();
            Ui.Press(window, "ENTER");
            window.KeyTextInput($"int many = {value}");
            Ui.Press(window, "ESCAPE");
            window.KeyTextInput(".");
            Ui.WaitFor(() => own.All(window.Assist.CompletionLabels.Contains), () => $"{value}'s members, where the list shows [{string.Join(", ", window.Assist.CompletionLabels)}]");
            Ui.Settle();
            string[] members = [.. window.Assist.CompletionLabels.Where(l => own.Contains(l) || l is "Equals" or "GetHashCode" or "GetType" or "ToString")];
            Assert.True(window.Assist.CompletionLabels[0] == first && members.SequenceEqual([.. own, "Equals", "GetHashCode", "GetType", "ToString"]),
                $"Where an int is wanted, {value}'s members are listed {string.Join(", ", window.Assist.CompletionLabels.Take(10))}, not its own first and then the four every object has");
            Ui.Press(window, "ESCAPE");
        }
    }

    /// <summary>A list the server is still answering is let go by an Escape, and by the caret moved back over the dot that
    /// asked for it: its answer, held until then, opens nothing, where System's members opened after the Escape, or at the
    /// caret before the dot.</summary>
    private void A_list_still_asked_for_is_let_go_by_an_escape_or_the_caret_moved_out_of_its_name(MainWindow window)
    {
        Open(window, "Program.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Passenger.Lsp.LanguageServer server = window.CSharpService!.Session!.Server;
        string method = server.ExtensionProblem is null ? Passenger.Roslyn.Extension.ExtensionMethods.Completion : Passenger.Lsp.LspMethods.Completion;
        Ui.PlaceAfter(editor, "static void Main()\n    {\n");
        window.KeyTextInput("        System");
        Ui.Settle();
        foreach (string away in (string[])["ESCAPE", "LEFT"])
        {
            TaskCompletionSource answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Task held = server.HoldNextAnswer(method, _ => true, answered.Task);
            try
            {
                window.KeyTextInput(".");
                Ui.AwaitPumped(held, "System's members, answered and held");
                Ui.Press(window, away, settle: false);
            }
            finally
            {
                answered.SetResult();
            }
            Ui.Settle();
            Assert.False(window.Assist.IsCompletionOpen,
                $"System's members asked for and let go by {away} opened once their answer came: {string.Join(", ", window.Assist.CompletionLabels.Take(5))}");
            Ui.Press(window, away == "LEFT" ? "DELETE" : "BACK_SPACE");
        }
    }

    /// <summary>#3580: Tab after a name whose list is still asked for writes the list's first item once it comes, where it
    /// put a tab inside the word; it is a tab once the list matches nothing, and at the next key, which goes in after it.</summary>
    private void A_tab_pressed_before_the_list_has_come_waits_for_it_and_keeps_its_place_among_the_keys(MainWindow window)
    {
        Open(window, "Program.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Passenger.Lsp.LanguageServer server = window.CSharpService!.Session!.Server;
        string method = server.ExtensionProblem is null ? Passenger.Roslyn.Extension.ExtensionMethods.Completion : Passenger.Lsp.LspMethods.Completion;
        foreach ((string typed, string? next, string written) in ((string, string?, string)[])[("Helpe", null, "Helper;"), ("Qqzz", null, "Qqzz    ;"), ("Helpe", "x", "Helpe    x;")])
        {
            Ui.PlaceAfter(editor, "static void Main()\n    {");
            editor.Focus();
            Ui.Press(window, "ENTER");
            window.KeyTextInput(";");
            Ui.Press(window, "LEFT");
            TaskCompletionSource answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Task held = server.HoldNextAnswer(method, _ => true, answered.Task);
            try
            {
                // Asked for at the first letter, and by none after it.
                window.KeyTextInput(typed[..1]);
                Ui.AwaitPumped(held, "the list for the name's first letter, answered and held");
                foreach (char letter in typed[1..])
                {
                    window.KeyTextInput(letter.ToString());
                }
                Ui.Press(window, "TAB", settle: false);
                Assert.True(window.Assist.HoldsTab && Line() == $"{typed};", $"Tab before the list had come left '{Line()}'");
                if (next is not null)
                {
                    window.KeyTextInput(next);
                    Assert.False(window.Assist.HoldsTab, $"'{next}' typed after a Tab held for the list left it held");
                }
            }
            finally
            {
                answered.SetResult();
            }
            Ui.Settle();
            string tabbed = System.Text.RegularExpressions.Regex.Replace(Line(), " +", "    ");
            Assert.True(tabbed == written, $"{typed}, Tab{(next is null ? string.Empty : $", {next}")} before the list had come wrote '{Line()}', not '{written}'");
            Ui.Press(window, "ESCAPE");
        }

        string Line()
        {
            LineSpan line = editor.Document.Snapshot.GetLine(editor.CaretPosition.Line);
            return editor.Document.Snapshot.GetText(line.Start, line.Length).Trim();
        }
    }

    private void A_commit_character_types_the_chosen_item_before_it_and_the_items_documentation_shows_beside_the_list(MainWindow window)
    {
        Assert.SkipWhen(project.ReferencePackDownloaded,
            $"No installed .NET SDK has the {TestProjects.Framework} reference pack the newest SDK targets, so restore took it from NuGet, whose "
            + "package carries no documentation for completion to show (install the .NET 10 SDK of that version)");
        Open(window, "Program.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "static void Main()\n    {\n");
        window.KeyTextInput("        System.");
        Ui.Settle();
        window.KeyTextInput("C");
        Ui.Settle();
        window.KeyTextInput("onso");
        Ui.Settle();
        Assert.Equal("Console", window.Assist.CompletionLabels.FirstOrDefault());
        Ui.WaitFor(() => window.Assist.ItemDocumentation?.Contains("standard input", StringComparison.Ordinal) == true, "the chosen item's documentation");

        window.KeyTextInput(".");
        Ui.Settle();
        Assert.True(editor.Document.Snapshot.ToString().Contains("System.Console.", StringComparison.Ordinal), editor.Document.Snapshot.ToString());
        Ui.WaitFor(() => window.Assist.IsCompletionOpen, "Console's members");
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "BackgroundColor" && window.Assist.ItemDocumentation?.Contains("BackgroundColor", StringComparison.Ordinal) == true,
            () => $"the card of BackgroundColor, first of the members the dot listed, before the choice moves (the card says {window.Assist.ItemDocumentation ?? "nothing"})");
        window.KeyTextInput("WriteL");
        Ui.Settle();
        window.KeyTextInput("(");
        Ui.Settle();
        Assert.Contains("System.Console.WriteLine(", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.False(window.Assist.IsCompletionOpen);
        Assert.Null(window.Assist.ItemDocumentation);
    }

    private void A_member_chosen_from_the_list_a_dot_opened_with_nothing_typed_leaves_the_caret_after_it(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "int result = Helper.Twice(2);");
        editor.Focus();
        Ui.Press(window, "ENTER");
        window.KeyTextInput("System.Console");
        window.KeyTextInput(".");
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "BackgroundColor", "Console's members after its dot, BackgroundColor first");

        Ui.Press(window, "ENTER");
        Ui.Settle();
        window.KeyTextInput(" = System.ConsoleColor.DarkBlue;");
        string line = editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line);
        Assert.True(line == "        System.Console.BackgroundColor = System.ConsoleColor.DarkBlue;",
            $"What was typed after choosing BackgroundColor with nothing typed after the dot did not follow it: '{line}'");
        Assert.Equal(line.Length, editor.CaretPosition.Column);
    }

    private void An_extension_method_chosen_after_a_dot_adds_its_using_above_and_leaves_the_caret_after_the_method(MainWindow window)
    {
        Open(window, "Program.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "int result = Helper.Twice(2);");
        editor.Focus();
        Ui.Press(window, "ENTER");
        window.KeyTextInput("int[] numbers = [3, 1, 2];");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("int largest = numbers");
        // One dot: the list's later part waits for Roslyn's index of the namespaces not imported, never answering without it.
        window.KeyTextInput(".");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Max"), "LINQ's Max, of a namespace Program.cs does not import, among the array's members after one dot");
        for (int down = window.Assist.CompletionLabels.ToList().IndexOf("Max"); down > 0; down--)
        {
            Ui.Press(window, "DOWN");
        }

        Ui.Press(window, "ENTER");
        Ui.Settle();
        // Max's overloads taking a selector put the caret between its call's brackets, which ')' types over.
        window.KeyTextInput(")");
        window.KeyTextInput(";");
        string text = editor.Document.Snapshot.ToString();
        Assert.True(text.StartsWith("using System.Linq;\n", StringComparison.Ordinal), $"Choosing Max did not add the using it needs above:\n{text}");
        string line = editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line);
        Assert.True(line == "        int largest = numbers.Max();",
            $"What was typed after choosing Max, its using added above, did not follow it: '{line}'\n{text}");
        Assert.Equal(line.Length, editor.CaretPosition.Column);
    }

    /// <summary>A method chosen by Enter is written with its call's brackets: the caret between them where an overload
    /// takes arguments, its signature shown, and after them where none does, its name typed whole too, a '(' or ')' typed
    /// straight after as a hand used to typing them does taken as typed already, never doubling them; a method given where
    /// a delegate is asked for (an Action, a System.Delegate) stays a method group, without them.</summary>
    private void A_method_chosen_from_the_list_is_written_called_the_caret_inside_its_brackets_when_it_takes_arguments(MainWindow window)
    {
        Open(window, "Program.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        string Line() => editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line);
        Ui.PlaceAfter(editor, "int result = Helper.Twice(2);");
        editor.Focus();

        Ui.Press(window, "ENTER");
        window.KeyTextInput("int doubled = Helper.");
        Ui.Settle();
        window.KeyTextInput("Tw");
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "Twice", "Helper.Twice among its members");
        Ui.Press(window, "ENTER");
        Ui.Settle();
        Assert.True(Line() == "        int doubled = Helper.Twice()" && editor.CaretPosition.Column == Line().Length - 1,
            $"Twice, which takes a value, was not written called with the caret between its brackets: '{Line()}', the caret at {editor.CaretPosition.Column}");
        window.KeyTextInput("(");
        Assert.True(Line() == "        int doubled = Helper.Twice()" && editor.CaretPosition.Column == Line().Length - 1,
            $"A '(' typed straight after Twice's own was not taken as typed already: '{Line()}', the caret at {editor.CaretPosition.Column}");
        Ui.WaitFor(() => window.Assist.SignatureText?.Contains("int value", StringComparison.Ordinal) == true, "Twice's signature");
        window.KeyTextInput("3");
        window.KeyTextInput(")");
        window.KeyTextInput(";");
        Assert.Equal("        int doubled = Helper.Twice(3);", Line());

        Ui.Press(window, "ENTER");
        window.KeyTextInput("System.Console.");
        Ui.Settle();
        window.KeyTextInput("Clea");
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "Clear", "Console.Clear among the members");
        Ui.Press(window, "ENTER");
        Ui.Settle();
        Assert.True(Line() == "        System.Console.Clear()" && editor.CaretPosition.Column == Line().Length,
            $"Clear, which takes nothing, was not written called with the caret after its brackets: '{Line()}', the caret at {editor.CaretPosition.Column}");
        window.KeyTextInput("(");
        window.KeyTextInput(")");
        window.KeyTextInput(";");
        Assert.True(Line() == "        System.Console.Clear();", $"'()' typed straight after Clear's own were not taken as typed already: '{Line()}'");

        Ui.Press(window, "ENTER");
        window.KeyTextInput("System.Action clear = System.Console.");
        Ui.Settle();
        window.KeyTextInput("Clea");
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "Clear", "Console.Clear among the members");
        Ui.Press(window, "ENTER");
        Ui.Settle();
        Assert.True(Line() == "        System.Action clear = System.Console.Clear" && editor.CaretPosition.Column == Line().Length,
            $"Clear given to an Action was written as a call rather than the method itself: '{Line()}'");
        window.KeyTextInput(";");

        Ui.Press(window, "ENTER");
        window.KeyTextInput("System.Delegate any = System.Console.");
        Ui.Settle();
        window.KeyTextInput("Clea");
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "Clear", "Console.Clear among the members");
        Ui.Press(window, "ENTER");
        Ui.Settle();
        Assert.True(Line() == "        System.Delegate any = System.Console.Clear",
            $"Clear given to a System.Delegate was written as a call rather than the method itself: '{Line()}'");
        window.KeyTextInput(";");

        // A name typed whole changes nothing as it goes in, and is called all the same.
        Ui.Press(window, "ENTER");
        window.KeyTextInput("System.Console.");
        Ui.Settle();
        window.KeyTextInput("Clear");
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "Clear", "Console.Clear among the members");
        Ui.Press(window, "ENTER");
        Ui.Settle();
        Assert.True(Line() == "        System.Console.Clear()" && editor.CaretPosition.Column == Line().Length,
            $"Clear, typed whole and chosen, was not written called with the caret after its brackets: '{Line()}', the caret at {editor.CaretPosition.Column}");
        window.KeyTextInput(")");
        window.KeyTextInput(")");
        Assert.True(Line() == "        System.Console.Clear())", $"A ')' typed straight after Clear's own was not taken as typed already, or the next one was too: '{Line()}'");
    }

    /// <summary>A method chosen by Enter is written at once, its brackets following as the server says it is called there,
    /// and one Undo takes back both; a key typed before that answer came is what follows the name, and no brackets come.</summary>
    private void A_method_chosen_is_written_at_once_its_brackets_following_in_its_step_of_undo_unless_typed_on_before_they_came(MainWindow window)
    {
        Open(window, "Program.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        string Line() => editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line);
        Ui.PlaceAfter(editor, "int result = Helper.Twice(2);");
        editor.Focus();

        Ui.Press(window, "ENTER");
        window.KeyTextInput("int tripled = Helper.");
        Ui.Settle();
        window.KeyTextInput("Tw");
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "Twice", "Helper.Twice among its members");
        TaskCompletionSource answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task held = window.CSharpService!.Session!.Server.HoldNextAnswer(Passenger.Lsp.LspMethods.DispatchDocumentExtensionMessage, AsksCall, answered.Task);
        try
        {
            Ui.Press(window, "ENTER", settle: false);
            Ui.PumpUntil(() => held.IsCompleted, "the server's answer whether Twice is called there, held");
            Assert.True(Line() == "        int tripled = Helper.Twice" && editor.CaretPosition.Column == Line().Length,
                $"Twice was not written at once, before the server said whether it is called there: '{Line()}', the caret at {editor.CaretPosition.Column}");
            window.KeyTextInput("(");
            window.KeyTextInput("3");
            window.KeyTextInput(")");
            window.KeyTextInput(";");
        }
        finally
        {
            answered.SetResult();
        }
        Ui.Settle();
        Assert.Equal("        int tripled = Helper.Twice(3);", Line());

        Ui.Press(window, "ENTER");
        window.KeyTextInput("int doubled = Helper.");
        Ui.Settle();
        window.KeyTextInput("Tw");
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "Twice", "Helper.Twice among its members");
        Ui.Press(window, "ENTER");
        Ui.Settle();
        Assert.Equal("        int doubled = Helper.Twice()", Line());
        Ui.Press(window, Ui.Shortcut(EditorActions.Undo));
        Assert.True(Line() == "        int doubled = Helper.Tw",
            $"One Undo after Twice was written called left '{Line()}', where it takes back the name and its brackets together");
    }

    /// <summary>How Passenger's extension is asked whether a method just written is called.</summary>
    private static bool AsksCall(object parameters) =>
        parameters is Passenger.Lsp.RoslynExtension.DispatchExtensionMessageParams { MessageName: Passenger.Roslyn.Extension.Handlers.CompletionCall };

    /// <summary>With Settings' parentheses for a method chosen from completion turned off, a method chosen by Enter is
    /// written as its name alone, the caret after it.</summary>
    private void With_parentheses_turned_off_a_method_chosen_from_the_list_is_written_as_its_name_alone(MainWindow window)
    {
        Open(window, "Program.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        string Line() => editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line);
        void Change(Func<AppSettings, AppSettings> change) => window.ApplySettings(change(window.Settings));
        try
        {
            Change(s => s with { CompletionParentheses = false });
            Ui.PlaceAfter(editor, "int result = Helper.Twice(2);");
            editor.Focus();
            Ui.Press(window, "ENTER");
            window.KeyTextInput("int doubled = Helper.");
            Ui.Settle();
            window.KeyTextInput("Tw");
            Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "Twice", "Helper.Twice among its members");
            Ui.Press(window, "ENTER");
            Ui.Settle();
            Assert.True(Line() == "        int doubled = Helper.Twice" && editor.CaretPosition.Column == Line().Length,
                $"With parentheses turned off, Twice was not written as its name alone with the caret after it: '{Line()}', the caret at {editor.CaretPosition.Column}");
        }
        finally
        {
            Change(s => s with { CompletionParentheses = true });
        }
    }

    /// <summary>What Roslyn's server package carries under Visual Studio's terms rather than an open-source licence and
    /// Passenger.Lsp.csproj leaves out of roslyn/ (RoslynServerLeftOut), since nothing Passenger asks of the server loads them.</summary>
    private static readonly string[] LeftOut =
    [
        "Microsoft.ServiceHub.Client", "Microsoft.VisualStudio.Debugger.Contracts", "Microsoft.VisualStudio.RemoteControl",
        "Microsoft.VisualStudio.RpcContracts",
    ];

    /// <summary>Typing after a dot opens completion, filtered as one types, its card listing an item's first overloads and
    /// how many more before its words, and Enter commits the item chosen, from a language server that has none of the
    /// Visual Studio assemblies Passenger leaves out.</summary>
    private void Typing_after_a_dot_completes_filtered_as_you_type_and_enter_commits_it_without_the_visual_studio_assemblies_passenger_leaves_out(MainWindow window)
    {
        string roslyn = Path.Combine(AppContext.BaseDirectory, "roslyn");
        string[] carried = [.. Directory.EnumerateFiles(roslyn, "*.dll", SearchOption.AllDirectories)
            .Where(file => LeftOut.Any(name => Path.GetFileName(file).StartsWith(name + ".", StringComparison.Ordinal)))];
        Assert.True(carried.Length == 0, $"Passenger carries Visual Studio's own assemblies beside the language server, whose terms are not open source:\n{string.Join('\n', carried)}");

        Open(window, "Program.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "static void Main()\n    {\n");
        window.KeyTextInput("        System.Console.");
        Ui.Settle();
        window.KeyTextInput("W");
        Ui.Settle();
        // The first question for WriteLine's card is cancelled, as the server cancels one a change it took in made stale; the card still comes.
        Task cancelled = window.CSharpService!.Session!.Server.HoldNextAnswer(window.CSharpService.For(window.EditorArea.Active!)!.Lsp!.ResolveMethod,
            p => p is Passenger.Lsp.CompletionItem { Label: "WriteLine" }, Task.FromCanceled(new CancellationToken(canceled: true)));
        window.KeyTextInput("riteL");
        Ui.Settle();
        Assert.True(window.Assist.IsCompletionOpen);
        Assert.Equal("WriteLine", window.Assist.CompletionLabels.FirstOrDefault());
        Ui.WaitFor(() => window.Assist.ItemDocumentation is { Length: > 0 }, "WriteLine's documentation, asked again where the server cancelled the question");
        Assert.True(cancelled.IsCompleted, "No question for WriteLine's card was cancelled, so the step no longer holds the card to asking again");
        string card = window.Assist.ItemDocumentation!;
        int listed = window.Assist.ItemCard!.GetVisualDescendants().OfType<ColouredCode>().Count();
        Assert.True(listed == 8 && card.Contains(" more overloads", StringComparison.Ordinal) && card.Contains("Writes", StringComparison.Ordinal),
            $"WriteLine's card lists {listed} overloads, not the first eight and how many more, its words after them out of the editor's room: {card}");

        Ui.Press(window, "ENTER");
        Ui.Settle();
        Assert.False(window.Assist.IsCompletionOpen);
        Assert.Contains("System.Console.WriteLine", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);

        // Razor's start is where the server first loads Visual Studio's assemblies; a failed load logs the name.
        string path = window.CSharpService!.Session!.Server.LogPath;
        string log = string.Empty;
        Ui.WaitFor(() => (log = Ui.Shared(path)).Contains("Razor extension startup finished.", StringComparison.Ordinal), "the language server's Razor support to start");
        string[] looked = [.. log.Split('\n').Where(line => LeftOut.Any(name => line.Contains(name, StringComparison.Ordinal)))];
        Assert.True(looked.Length == 0, $"The language server looked for an assembly Passenger leaves out, so something it does needs it:\n{string.Join('\n', looked)}");
    }

    /// <summary>Find Usages and Show Usages answer of the file they were asked in though the person is in another, shorter one by the time
    /// the server does: the list goes by the name asked of and keeps that symbol, no popup opens over the other file, and no error
    /// is met (#3894).</summary>
    private void Usages_are_of_the_file_asked_in_though_another_is_shown_by_the_time_they_come()
    {
        MainWindow window = project.Open("Loop.cs");
        string asked = window.EditorArea.Active!.Path;
        string brief = Path.Combine(window.Folder!, "Brief.txt");
        File.WriteAllText(brief, "b");
        foreach (string action in (string[])[AppActions.FindUsages, AppActions.ShowUsages])
        {
            window.OpenFile(asked);
            Ui.PlaceAfter(window.EditorArea.CodeEditor, "int tot");
            window.EditorArea.CodeEditor.Focus();
            TaskCompletionSource answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Task held = window.CSharpService!.Session!.Server.HoldNextAnswer(Passenger.Lsp.LspMethods.References, _ => true, answered.Task);
            try
            {
                Assert.Null(window.Actions.Run(action)?.Shown);
                Ui.AwaitPumped(held, $"{action}'s answer, held");
                window.OpenFile(brief);
                Ui.PumpUntil(() => window.EditorArea.Active?.Path == brief, "the other file shown");
            }
            finally
            {
                answered.SetResult();
            }
            Ui.WaitFor(() => window.Find.Shown == App.CSharp.AssistWords.UsagesOf(Words.Verbatim("total")).English, () => $"{action} to list the usages of the name asked of, where the Find window shows {window.Find.Shown}");
            Ui.Settle();
            Assert.True(window.Find.Symbol is { Name: "total" } of && of.Path == asked, $"{action}'s list is of {window.Find.Symbol?.Name} in {window.Find.Symbol?.Path}, so Rename from it would rename that");
            Assert.True(window.Popup is null && window.EditorArea.Active?.Path == brief, $"{action}'s answer opened over the file the person went to");
        }
        window.Close();
        File.Delete(brief);
    }

    /// <summary>Find Usages says so with no search yet and shows nothing else; it groups usages by what they do,
    /// project and file, previews the chosen one beside a divider that drags, keeps each search, a tab in the window's
    /// header, goes to a usage on Enter, lists a usage in a closed UTF-16 file at its line with its code, and lists a
    /// declaration once where a primary constructor or a record's property is declared with it.</summary>
    private void Find_usages_groups_them_previews_the_chosen_one_keeps_each_search_and_lists_each_place_once_at_its_line()
    {
        MainWindow window = project.Open("Loop.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        FindView find = window.Find;
        Ui.Run(window, AppActions.ShowFind);
        Avalonia.Controls.Border[] Rules() => [.. find.GetVisualDescendants().OfType<Avalonia.Controls.Border>().Where(b => b.IsEffectivelyVisible && b.BorderThickness.Bottom > 0 && b.TemplatedParent is null)];
        Assert.True(Rules().Length == 0, "The empty Find window shows a row with a rule under it, before any search has a tab there");
        Ui.PlaceAfter(editor, "int tot");
        Ui.FindUsagesAtCaret(window);
        Ui.WaitFor(() => find.Rows.Count > 0, "the usages in the Find window");
        Assert.True(find.Tabs.IsEffectivelyVisible && !find.Tabs.GetVisualAncestors().Contains(find) && Rules().Length == 0,
            "A search's tab stands somewhere other than the Find window's header, or a bar of its own stands over the usages");
        Assert.True(window.DockHost.IsShown(ToolWindowIds.Find));
        Assert.Equal(["Write access", "Read access", "Declaration"], find.Rows.Where(r => r.Depth == 0).Select(r => r.Label));
        Assert.All(find.Rows.Where(r => r.Depth == 1), r => Assert.Equal("Sample", r.Label));
        Assert.All(find.Rows.Where(r => r.Depth == 2), r => Assert.Equal("Loop.cs", r.Label));
        Assert.Equal(["total += i * 2;", "return total;", "int total = 0;"], find.Rows.Where(r => r.Usage is not null).Select(r => r.Label));

        Assert.Equal("total += i * 2;", find.Selected?.Label);
        Assert.Contains("for (int i = 0", find.Preview.Document.Snapshot.ToString(), StringComparison.Ordinal);
        TextRange marked = Assert.Single(find.Preview.Highlights);
        Assert.Equal("total", find.Preview.Document.Snapshot.GetText(marked.Start, marked.Length));

        Avalonia.Controls.ListBox usageList = find.GetVisualDescendants().OfType<Avalonia.Controls.ListBox>().Single();
        (double usagesWidth, double previewWidth) = (usageList.Bounds.Width, find.Preview.Bounds.Width);
        Avalonia.Controls.Control divider = find.GetVisualDescendants().OfType<Passenger.App.ToolWindows.PaneSplit>().Single().Divider;
        Point grip = divider.TranslatePoint(new Point(divider.Bounds.Width / 2, divider.Bounds.Height / 2), window)!.Value;
        window.MouseDown(grip, Avalonia.Input.MouseButton.Left);
        for (int step = 1; step <= 10; step++)
        {
            window.MouseMove(grip - new Point(15 * step, 0), Avalonia.Input.RawInputModifiers.LeftMouseButton);
        }
        window.MouseUp(grip - new Point(150, 0), Avalonia.Input.MouseButton.Left);
        Ui.Settle();
        Assert.True(Math.Abs(usageList.Bounds.Width - (usagesWidth - 150)) < 2 && Math.Abs(find.Preview.Bounds.Width - (previewWidth + 150)) < 2,
            $"The usages and the preview were {usagesWidth} and {previewWidth} wide, and {usageList.Bounds.Width} and {find.Preview.Bounds.Width} once the divider between them was dragged 150 px left");

        window.OpenFile(project.PathOf("Program.cs"));
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "Helper.Twi");
        Ui.FindUsagesAtCaret(window);
        Ui.WaitFor(() => find.Shown == "Usages of Twice", "the second search");
        Assert.Equal(["Usages of total", "Usages of Twice"], find.Searches);
        Assert.Equal(["Invocation", "Declaration"], find.Rows.Where(r => r.Depth == 0).Select(r => r.Label));

        // Declared by an interface and by what implements it: those stand closed under the uses, the first use chosen (#3588).
        window.OpenFile(project.PathOf("Gauges.cs"));
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "int Rea");
        Ui.FindUsagesAtCaret(window);
        Ui.WaitFor(() => find.Shown == "Usages of Read", "the usages of an interface's method");
        FindRow last = find.Rows.Last(r => r.Depth == 0);
        Assert.True(last is { Label: "Declaration", IsExpanded: false } && last.Children.SelectMany(p => p.Children).Sum(f => f.Children.Count) > 1 && find.Rows[^1] == last && find.Selected?.Usage is { Uses: > 0 },
            $"Find Usages of IGauge.Read opens on {find.Selected?.Label}: {string.Join("; ", find.Rows.Select(r => $"{new string(' ', r.Depth * 2)}{r.Label} ({r.Detail})"))}");
        find.ShowSearch("Usages of total");
        Assert.Equal(3, find.Rows.Count(r => r.Usage is not null));

        find.Selected = find.Rows.Single(r => r.Label == "return total;");
        find.FocusRows();
        Ui.Press(window, "ENTER");
        Assert.Equal("Loop.cs", window.EditorArea.Active?.Name);
        Assert.Equal(new TextPosition(9, 15), window.EditorArea.CodeEditor.CaretPosition);

        string wide = project.PathOf("Wide.cs");
        Assert.True(File.ReadAllBytes(wide) is [0xFF, 0xFE, ..], "Wide.cs is not written in UTF-16");
        window.OpenFile(project.PathOf("Area.cs"));
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "static int O");
        Ui.FindUsagesAtCaret(window);
        Ui.WaitFor(() => find.Shown == "Usages of Of" && find.Rows.Any(r => r.Usage?.Path == PathNames.Canonical(wide)), "the usage in the UTF-16 file");
        Usage usage = find.Rows.Select(r => r.Usage).OfType<Usage>().Single(u => u.Path == PathNames.Canonical(wide));
        Assert.True((usage.Line, usage.Column, usage.LineText) == (4, 20, "        return Area.Of(2, 2);"),
            $"Find Usages listed the UTF-16 file's usage at {usage.Line + 1}:{usage.Column + 1} as '{usage.LineText}', not where it is with its line of code");

        window.OpenFile(project.PathOf("Pairs.cs"));
        Ui.Settle();
        editor = window.EditorArea.CodeEditor;
        // Each declared where another symbol is, which the server names once for each.
        foreach ((string at, string title, string declaration) in new[]
        {
            ("class Coun", "Usages of Counter", "class Counter(int start)"),
            ("record Pa", "Usages of Pair", "record Pair(int Left, int Right)"),
            ("pair.Lef", "Usages of Left", "record Pair(int Left, int Right)"),
        })
        {
            Ui.PlaceAfter(editor, at);
            Ui.FindUsagesAtCaret(window);
            Ui.WaitFor(() => find.Shown == title, $"the {title}");
            List<FindRow> declared = [.. Visible(find, "Declaration").Where(r => r.Usage is not null)];
            Assert.True(declared.Count == 1 && declared[0].Label == declaration,
                $"The Find window lists the declaration of {title[10..]} {declared.Count} times, where Rider lists each place once: {string.Join("; ", declared.Select(r => $"{r.Label} ({r.Detail})"))}");
            List<Usage> usages = [.. find.Rows.Select(r => r.Usage).OfType<Usage>()];
            Assert.True(usages.DistinctBy(u => (u.Path, u.Line, u.Column)).Count() == usages.Count,
                $"The Find window lists a place of {title[10..]} more than once: {string.Join("; ", usages.Select(u => $"{u.Line + 1}:{u.Column + 1} {u.LineText.Trim()}"))}");
        }
        TreeKeysCheck.Press(window, find.Rows, find.Rows[0], "the Find window");
        window.Close();

        // The rows under a group of what usages do, to the next group.
        static IEnumerable<FindRow> Visible(FindView find, string group) =>
            find.Rows.SkipWhile(r => r.Depth != 0 || r.Label != group).Skip(1).TakeWhile(r => r.Depth != 0);
    }

    /// <summary>Signposts above each type and member count what uses and implements it, a press on a count showing what it
    /// counts; a use another program writes into a closed file, or takes out, is counted with nothing typed; a member typed
    /// in gets its own and recounts what it uses, the rest standing as they were; they speak the language put in force, and
    /// Settings turns them, or their usages, off.</summary>
    private void Signposts_above_each_type_and_member_count_what_uses_and_implements_it_a_press_shows_them_and_settings_turns_them_off(MainWindow window)
    {
        Open(window, "Shapes.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        string Said(int line) => string.Join(" / ", editor.RowsAbove.Where(r => editor.Document.Snapshot.GetLineFromOffset(r.Offset) == line).SelectMany(r => r.Words).Select(w => w.Text));
        Ui.WaitFor(() => Said(0) == "1 usage / 1 implementation" && Said(2) == "no usages / 1 implementation",
            () => $"the signposts counted: IShape's says '{Said(0)}' and Sides' '{Said(2)}', where they say '1 usage / 1 implementation' and 'no usages / 1 implementation' "
                + $"(the language server {(window.CSharpService is { } csharp ? $"{(csharp.IsReady ? "ready" : "not ready")}, '{csharp.State}', the file {(csharp.For(window.EditorArea.Active!)?.Lsp is null ? "not " : string.Empty)}opened in it" : "not started")})");
        Assert.True(Said(5) == "no usages" && Said(7) == "no usages", $"Square's signpost says '{Said(5)}' and its Sides' '{Said(7)}', where nothing uses either");
        Assert.True(Math.Abs(editor.PointOf(0).Y + editor.ScrollOffset.Y - editor.LineHeight) < 0.5, "IShape's declaration is not a row lower for its signpost");

        Ui.Click(editor, editor.RowAbovePoint(2, 0, 1) ?? throw new InvalidOperationException("Sides' signpost is not drawn"));
        Ui.WaitFor(() => editor.CaretPosition.Line == 7, () => $"Go to Implementation from Sides' signpost: the caret is on line {editor.CaretPosition.Line + 1}");
        Ui.Click(editor, editor.RowAbovePoint(0, 0, 0) ?? throw new InvalidOperationException("IShape's signpost is not drawn"));
        Ui.WaitFor(() => window.Assist.AtLine is UsagesPopup, () => $"Show Usages' popup from IShape's signpost ({window.Status})");
        Assert.True(((UsagesPopup)window.Assist.AtLine!).Rows is [{ Line: 5 }], $"Show Usages from IShape's signpost lists {((UsagesPopup)window.Assist.AtLine!).Rows.Count} places, where its signpost counts Square's 1 use");
        Ui.Press(window, "ESCAPE");

        // A right-click on a word opens the actions about what it says, on its declaration, and the way to the signposts' settings (#3803).
        Ui.RightClick(editor, editor.RowAbovePoint(2, 0, 1));
        Assert.Equal(new TextPosition(2, 8), editor.CaretPosition);
        Ui.Choose(window.OpenContextMenu, ActionTitles.GoToImplementation.Shown);
        Ui.WaitFor(() => editor.CaretPosition.Line == 7, () => $"Go to Implementation from the menu of Sides' signpost: the caret is on line {editor.CaretPosition.Line + 1}");
        Ui.RightClick(editor, editor.RowAbovePoint(0, 0, 0));
        Ui.Choose(window.OpenContextMenu, ActionTitles.FindUsages.Shown);
        Ui.WaitFor(() => window.Find.Shown == Passenger.App.CSharp.AssistWords.UsagesOf(Words.Verbatim("IShape")).English, () => $"IShape's usages in the Find window from its signpost's menu, which shows '{window.Find.Shown}'");
        window.DockHost.Hide(ToolWindowIds.Find);
        Ui.RightClick(editor, editor.RowAbovePoint(0, 0, 0));
        Ui.Choose(window.OpenContextMenu, Passenger.App.CSharp.AssistWords.SignpostSettings.Shown);
        SettingsDialog dialog = Assert.Single(window.OwnedWindows.OfType<SettingsDialog>());
        Assert.Equal(SettingsDialog.AnalysisPage, dialog.Page);
        dialog.Close();
        Ui.Settle();

        // A use another program writes into a closed file is counted with nothing typed, and so is its going (#3124).
        string pointPath = project.PathOf("Point.cs");
        string point = File.ReadAllText(pointPath);
        try
        {
            File.WriteAllText(pointPath, point + "\nstatic class SidesOf\n{\n    public static int Count(Square square) => square.Sides;\n}\n");
            Ui.WaitFor(() => Said(7) == "1 usage", () => $"Square's Sides, used in Point.cs as another program wrote it, says '{Said(7)}' with nothing typed, where it says '1 usage'");
            File.WriteAllText(pointPath, point);
            Ui.WaitFor(() => Said(7) == "no usages", () => $"Square's Sides, its use taken out of Point.cs by another program, says '{Said(7)}' with nothing typed, where it says 'no usages'");
        }
        finally
        {
            if (File.ReadAllText(pointPath) != point)
            {
                File.WriteAllText(pointPath, point);
            }
        }

        // A member typed in gets its row and recounts the one it uses, the others standing as they were, and its Undo takes both back.
        string shapes = editor.Document.Snapshot.ToString();
        Ui.PlaceAfter(editor, "public int Sides => 4;");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("public int Corners => Sides;");
        Ui.WaitFor(() => Said(7) == "1 usage" && Said(8) == "no usages",
            () => $"Square's Sides, used by the Corners typed below it, says '{Said(7)}' and Corners' signpost '{Said(8)}', where they say '1 usage' and 'no usages'");
        Assert.True(Said(0) == "1 usage / 1 implementation" && Said(5) == "no usages", $"With Corners typed, IShape's signpost says '{Said(0)}' and Square's '{Said(5)}'");
        for (int undone = 0; undone < 4 && editor.Document.Snapshot.ToString() != shapes; undone++)
        {
            Ui.Run(window, EditorActions.Undo);
        }
        Assert.Equal(shapes, editor.Document.Snapshot.ToString());
        Ui.WaitFor(() => Said(7) == "no usages" && Said(8) == string.Empty, () => $"Corners undone, Square's Sides says '{Said(7)}' and the line below it '{Said(8)}'");

        // An interface member, its name in a comment before it, whose implementation is called too: its list is what its count counts.
        window.NavigateTo(project.PathOf("Gauges.cs"), new TextPosition(12, 4));
        Ui.Settle();
        Ui.WaitFor(() => Said(2) == "2 usages / 1 implementation", () => $"IGauge.Read's signpost says '{Said(2)}', where it is called once itself and once through its implementation");
        Ui.WaitFor(() => Said(12) == "no usages", () => $"Both's signpost says '{Said(12)}', where nothing calls it");
        // Gone to at its last code, the file fits the view, which stays at its top as the signposts land above its lines (#2642).
        Assert.True(editor.ScrollOffset.Y == 0 && editor.CaretPosition == new TextPosition(12, 4),
            $"Going to line 13 of Gauges.cs, which fits the view, left it scrolled {editor.ScrollOffset.Y / editor.LineHeight:0.#} rows down once its signposts landed, the caret at {editor.CaretPosition}");
        Ui.Click(editor, editor.RowAbovePoint(2, 0, 0) ?? throw new InvalidOperationException("IGauge.Read's signpost is not drawn"));
        Ui.WaitFor(() => window.Assist.AtLine is UsagesPopup, () => $"Show Usages' popup from IGauge.Read's signpost ({window.Status})");
        IReadOnlyList<Usage> read = ((UsagesPopup)window.Assist.AtLine!).Rows;
        Assert.True(read is [{ Line: 12, Marked.Count: 2 } only] && only.LineText.Contains("any.Read()", StringComparison.Ordinal),
            $"Show Usages from IGauge.Read's signpost, which counts 2 uses on one line, lists {string.Join("; ", read.Select(u => $"line {u.Line + 1}: {u.LineText.Trim()}"))}");
        Ui.Press(window, "ESCAPE");
        window.OpenFile(project.PathOf("Shapes.cs"));
        Ui.Settle();

        // Under another language the signposts count in its words, said again as the language changes.
        UiLanguage.Put(UiLanguage.Of(UiLanguage.PseudoTag, LanguageSetting.Carried)!);
        try
        {
            string pseudo = $"{Passenger.Languages.CSharp.SignpostWords.Usages(0).Shown} / {Passenger.Languages.CSharp.SignpostWords.Implementations(1).Shown}";
            Assert.True(pseudo != "no usages / 1 implementation", $"The signposts' words under the pseudo-locale are the English '{pseudo}'");
            Ui.WaitFor(() => Said(2) == pseudo, () => $"Sides' signpost under the pseudo-locale says '{Said(2)}', not '{pseudo}' in its words");
        }
        finally
        {
            UiLanguage.Put(LanguageSetting.InForce(null));
        }
        Ui.WaitFor(() => Said(2) == "no usages / 1 implementation", () => $"Sides' signpost back in English says '{Said(2)}'");

        Assert.True(window.Settings.Signposts, "Signposts are off by default");
        Passenger.App.Settings.SettingsDialog settingsDialog = window.ShowSettings();
        Ui.Settle();
        settingsDialog.Query = "signposts";
        Ui.Settle();
        Assert.Contains("Show signposts above types and members", settingsDialog.Shown);
        settingsDialog.Change(s => s with { Signposts = false });
        Ui.Settle();
        Assert.True(editor.RowsAbove.Count == 0 && window.Settings.Signposts, "Turned off in Settings, not yet applied, the signposts still stood above the code");
        settingsDialog.Close();
        Ui.WaitFor(() => Said(0) == "1 usage / 1 implementation", () => $"IShape's signpost back as Settings closed: '{Said(0)}'");

        AppSettings before = window.Settings;
        try
        {
            window.ApplySettings(before with { SignpostUsages = false });
            Ui.WaitFor(() => Said(0) == "1 implementation", () => $"IShape's signpost without its usages says '{Said(0)}'");
            window.ApplySettings(before with { Signposts = false });
            Ui.Settle();
            Assert.True(editor.RowsAbove.Count == 0 && Math.Abs(editor.PointOf(0).Y + editor.ScrollOffset.Y) < 0.5, "Signposts turned off left rows above the code");
        }
        finally
        {
            window.ApplySettings(before);
        }
    }

    /// <summary>A symbol's usages count alike in its signpost, Show Usages' title and Highlight Usages in File: a class made
    /// by a new(), an interface member with two implementations and one of them, a virtual member with an override, each
    /// member's uses through its hierarchy counted (a call made on an implementation, or through the interface an
    /// implementation stands for), the declarations listed or highlighted but none counted (#2964).</summary>
    private void A_symbols_usages_count_alike_in_its_signpost_show_usages_and_highlight_usages_in_file_through_its_hierarchy_too(MainWindow window)
    {
        Open(window, "Meters.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        string Counted(int line) => editor.RowsAbove.Where(r => editor.Document.Snapshot.GetLineFromOffset(r.Offset) == line).SelectMany(r => r.Words).Select(w => w.Text).FirstOrDefault() ?? string.Empty;
        foreach ((string at, int line, string name, int uses) in new[] { ("class Cra", 15, "Crate", 4), ("int Rea", 2, "Read", 2), ("public int Rea", 7, "Read", 2), ("virtual int Si", 17, "Size", 2) })
        {
            string said = Passenger.Languages.CSharp.SignpostWords.Usages(uses).English;
            Ui.WaitFor(() => Counted(line) == said, () => $"the signpost over {at}… saying '{said}', where it says '{Counted(line)}'");
            Ui.PlaceAfter(editor, at);
            Ui.Run(window, AppActions.ShowUsages);
            Ui.WaitFor(() => window.Assist.AtLine is UsagesPopup, () => $"Show Usages of {at}… ({window.Status})");
            string title = ((UsagesPopup)window.Assist.AtLine!).Title.English;
            Ui.Press(window, "ESCAPE");
            Ui.PlaceAfter(editor, at);
            Ui.Run(window, AppActions.HighlightUsages);
            Ui.WaitFor(() => editor.UsagesKept, () => $"Highlight Usages in File of {at}… ({window.Status})");
            string highlighted = window.Status ?? string.Empty;
            Ui.Run(window, AppActions.HighlightUsages);
            Assert.True(title == $"Usages of {name}  {Plural.Of(uses, "usage")}" && highlighted.StartsWith($"{Plural.Of(uses, "usage")} of {name} found", StringComparison.Ordinal),
                $"{at}…'s signpost counts {said}, where Show Usages' title says '{title}' and Highlight Usages in File '{highlighted}'");
        }
    }

    /// <summary>A test, its class and what a runner calls there have no row while nothing in the code uses them, never "no
    /// usages" (#3604), and one once something does; an override of .NET's own says it is called from outside, its tip why;
    /// and a method nothing calls says "no usages" as ever.</summary>
    private void What_is_called_from_outside_the_code_never_says_it_has_no_usages(MainWindow window)
    {
        Open(window, "Checks.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        string written = editor.Document.Snapshot.ToString();
        RowAboveWord? Word(string code)
        {
            TextSnapshot text = editor.Document.Snapshot;
            int line = text.GetLineFromOffset(text.ToString().IndexOf(code, StringComparison.Ordinal));
            return editor.RowsAbove.Where(r => text.GetLineFromOffset(r.Offset) == line).SelectMany(r => r.Words).Cast<RowAboveWord?>().FirstOrDefault();
        }
        string none = Passenger.Languages.CSharp.SignpostWords.Usages(0).Shown;
        Ui.WaitFor(() => Word("public void Helper")?.Text == none, () => $"Helper, which nothing calls, to say '{none}', where it says '{Word("public void Helper")?.Text}'");
        foreach (string called in new[] { "class Checks", "public Checks()", "[Fact]", "[SetsUp]" })
        {
            Assert.True(Word(called) is null, $"{called}, which a test runner calls, says '{Word(called)?.Text}' above it");
        }
        RowAboveWord given = Word("public override string ToString").GetValueOrDefault();
        Words? tip = window.Assist.AboveWords!(given);
        Assert.True(given.Text == Passenger.Languages.CSharp.SignpostWords.CalledFromOutside.Shown && tip is not null, $"ToString, which .NET calls, says '{given.Text}' above it, its tip '{tip?.Shown}'");

        Typing.Replace(window, "public void Helper() { }", "public void Helper() => new Checks().Adds();");
        string one = Passenger.Languages.CSharp.SignpostWords.Usages(1).Shown;
        Ui.WaitFor(() => Word("[Fact]")?.Text == one, () => $"the test, called by Helper now, to say '{one}', where it says '{Word("[Fact]")?.Text}'");
        for (int undone = 0; undone < 4 && editor.Document.Snapshot.ToString() != written; undone++)
        {
            Ui.Run(window, EditorActions.Undo);
        }
        Assert.Equal(written, editor.Document.Snapshot.ToString());
    }

    /// <summary>A C# file in no project the language server loaded, which the server holds where Passenger's extension never
    /// answers and sees nothing but the file itself, counts no usages from there (#3375): each signpost says its usages are not
    /// counted, a press saying why, the server refusing once and asked no more as the file is typed in; an agent asking its
    /// usages is refused for the same reason, never answered with the file's own as if they were all, and one asking what a
    /// symbol is told it, its documentation id said not to be had. An interface's implementations say the same, shown alone too.</summary>
    private void A_file_in_no_project_the_server_loaded_says_its_usages_are_not_counted_asking_the_server_once_and_an_agents_usages_there_say_why()
    {
        string folder = TestFolders.Create("assist-loose-");
        Directory.CreateDirectory(Path.Combine(folder, "App"));
        Directory.CreateDirectory(Path.Combine(folder, "Loose"));
        File.WriteAllText(Path.Combine(folder, "App", "App.csproj"), TestProjects.Console());
        File.WriteAllText(Path.Combine(folder, "App", "Program.cs"), "class Program\n{\n    static void Main()\n    {\n    }\n}\n");
        File.WriteAllText(Path.Combine(folder, "Loose.slnx"), "<Solution>\n  <Project Path=\"App/App.csproj\" />\n</Solution>\n");
        string loose = Path.Combine(folder, "Loose", "Outside.cs");
        File.WriteAllText(loose, "namespace Loose;\n\npublic static class Outside\n{\n    public static int Thrice(int value) => value * 3;\n\n    public static int Nine() => Thrice(3);\n}\n"
            + "\npublic interface IShape\n{\n    int Sides { get; }\n}\n");
        Restore.Run(Path.Combine(folder, "App"));
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            window.OpenFile(loose);
            CodeEditor editor = window.EditorArea.CodeEditor;
            string Said(int line) => string.Join(" / ", editor.RowsAbove.Where(r => editor.Document.Snapshot.GetLineFromOffset(r.Offset) == line).SelectMany(r => r.Words).Select(w => w.Text));
            string uncounted = Passenger.Languages.CSharp.SignpostDeclarations.Uncounted.Shown;
            Ui.WaitFor(() => Said(2) == uncounted && Said(4) == uncounted && Said(6) == uncounted,
                () => $"the signposts of a file in no project to say '{uncounted}', where Outside's says '{Said(2)}', Thrice's (used in the file) '{Said(4)}' and Nine's '{Said(6)}' "
                    + $"(C# {window.CSharpService?.State})", TimeSpan.FromMinutes(3));
            Ui.Settle();

            // Typed in, the file is said not counted again with nothing more asked of the server, which refused it.
            string uri = window.CSharpService!.For(window.EditorArea.Active!)!.Lsp!.Uri;
            Task asked = window.CSharpService.Session!.Server.HoldNext(Passenger.Lsp.LspMethods.DispatchDocumentExtensionMessage,
                parameters => parameters is Passenger.Lsp.RoslynExtension.DispatchExtensionMessageParams { MessageName: Passenger.Roslyn.Extension.Handlers.Signposts } message
                    && message.TextDocument.Uri == uri, Task.CompletedTask);
            Ui.PlaceAfter(editor, "=> Thrice(3);");
            Ui.Press(window, "ENTER");
            window.KeyTextInput("public static int Twelve() => Thrice(4);");
            Ui.WaitFor(() => Said(7) == uncounted, () => $"the member typed into a file in no project to say '{uncounted}', where it says '{Said(7)}'");
            Ui.Settle();
            Assert.False(asked.IsCompleted, "Typed into a file in no project, whose counts the language server refused, the signposts asked the server for them again");

            Ui.Click(editor, editor.RowAbovePoint(4, 0, 0) ?? throw new InvalidOperationException("Thrice's signpost is not drawn"));
            string why = Refusals.UsagesUnread("Thrice", Passenger.Lsp.LspWords.InNoProject).Shown;
            Ui.WaitFor(() => window.Status == why, () => $"a press on Thrice's '{uncounted}' to say '{why}', where the window says '{window.Status}'");

            Passenger.App.Mcp.PassengerTools agent = new(window);
            ModelContextProtocol.McpException refused = Assert.Throws<ModelContextProtocol.McpException>(() => Ui.Await(
                agent.CodeUsages(Path.Combine("Loose", "Outside.cs"), 5, 23), "usages' answer on a method of a file in no project"));
            Assert.Equal(new Passenger.Lsp.LanguageServerFailed(Passenger.Lsp.LspWords.InNoProject).Message, refused.Message);
            // What the symbol is stands, its documentation id said not to be had and why (#3377).
            string card = Ui.Await(agent.SymbolInfo(Path.Combine("Loose", "Outside.cs"), 5, 23), "code_symbol's answer on a method of a file in no project");
            Assert.True(card.Contains("Thrice(int value)", StringComparison.Ordinal) && card.Contains(Passenger.Lsp.LspWords.InNoProject.English, StringComparison.Ordinal),
                $"code_symbol on Thrice in a file in no project answered '{card}', not its card and why its documentation id can't be had");

            // An interface says its implementations are not counted beside its usages, and alone with usages turned off (#3377).
            int shape = Enumerable.Range(0, editor.Document.Snapshot.LineCount).First(line => editor.Document.Snapshot.GetLineText(line).Contains("interface IShape", StringComparison.Ordinal));
            string implementations = Passenger.Languages.CSharp.SignpostDeclarations.InheritingUncounted(Passenger.Languages.CSharp.Heritage.Implementations).Shown;
            Ui.WaitFor(() => Said(shape) == $"{uncounted} / {implementations}", () => $"IShape's signpost to say '{uncounted} / {implementations}', where it says '{Said(shape)}'");
            AppSettings before = window.Settings;
            try
            {
                window.ApplySettings(before with { SignpostUsages = false });
                Ui.WaitFor(() => Said(shape) == implementations, () => $"IShape's signpost with usages turned off to say '{implementations}', where it says '{Said(shape)}'");
                Ui.Click(editor, editor.RowAbovePoint(shape, 0, 0) ?? throw new InvalidOperationException("IShape's signpost is not drawn"));
                string unread = Refusals.InheritingUnread("IShape", Passenger.Lsp.LspWords.InNoProject).Shown;
                Ui.WaitFor(() => window.Status == unread, () => $"a press on IShape's '{implementations}' to say '{unread}', where the window says '{window.Status}'");
            }
            finally
            {
                window.ApplySettings(before);
            }
        }
        finally
        {
            window.Close();
            TestFolders.Delete(folder);
        }
    }

    /// <summary>A member of a project that loaded, used by one that failed to load (#3371): the server sees none of that one's code,
    /// so its count would be of the loaded project's uses alone, read as all of them. Each signpost says its usages are not
    /// counted, a press naming the project that did not load and why, and once that project loads its uses are counted.</summary>
    private void A_member_a_project_that_failed_to_load_may_use_says_its_usages_are_not_counted_naming_that_project_and_counts_them_once_it_loads()
    {
        (string folder, string web, string service) = UnloadedUser();
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            window.OpenFile(service);
            CodeEditor editor = window.EditorArea.CodeEditor;
            string Said(int line) => string.Join(" / ", editor.RowsAbove.Where(r => editor.Document.Snapshot.GetLineFromOffset(r.Offset) == line).SelectMany(r => r.Words).Select(w => w.Text));
            string uncounted = Passenger.Languages.CSharp.SignpostDeclarations.Uncounted.Shown;
            Ui.WaitFor(() => window.CSharpService?.FailedLoadOf(web) is not null && Said(4) == uncounted && Said(6) == uncounted,
                () => $"the signposts of Lib's Service, which Web uses but did not load, to say '{uncounted}', where Twice's says '{Said(4)}' and Four's '{Said(6)}' "
                    + $"(C# {window.CSharpService?.State}; Web's load {window.CSharpService?.FailedLoadOf(web)?.Message ?? "did not fail"})", TimeSpan.FromMinutes(3));

            Ui.Click(editor, editor.RowAbovePoint(4, 0, 0) ?? throw new InvalidOperationException("Twice's signpost is not drawn"));
            string why = Refusals.UsagesUnread("Twice", Refusals.NotLoadedIntoServer("Web", window.CSharpService!.FailedLoadOf(web)!.Said)).Shown;
            Ui.WaitFor(() => window.Status == why, () => $"a press on Twice's '{uncounted}' to say '{why}', where the window says '{window.Status}'");

            // Mended, Web loads, and its use of Twice is counted with Four's.
            File.WriteAllText(web, TestProjects.Console().With(UsesLib));
            string counted = Passenger.Languages.CSharp.SignpostDeclarations.Usages(2).Shown;
            Ui.WaitFor(() => Said(4) == counted, () => $"Twice's signpost to say '{counted}' once Web loads, where it says '{Said(4)}' (C# {window.CSharpService?.State})", TimeSpan.FromMinutes(3));
        }
        finally
        {
            window.Close();
            TestFolders.Delete(folder);
        }
    }

    /// <summary>Web's reference to Lib, as its project file writes it.</summary>
    private const string UsesLib = "  <ItemGroup>\n    <ProjectReference Include=\"../Lib/Lib.csproj\" />\n  </ItemGroup>\n";

    /// <summary>A solution of Lib, whose Service.Twice its own Four uses and whose IShape its Square and Triangle implement,
    /// and Web, which uses Twice and implements IShape too but whose design-time build meets an error, so the C# language
    /// server takes nothing of it though MSBuild reads it whole (#3371): the folder, Web's project file and Service.cs.</summary>
    private static (string Folder, string Web, string Service) UnloadedUser()
    {
        string folder = PathNames.Canonical(TestFolders.Create("assist-unloaded-"));
        string web = Path.Combine(folder, "Web", "Web.csproj");
        TestFolders.Write(folder, Path.Combine("Lib", "Lib.csproj"), TestProjects.Library());
        string service = TestFolders.Write(folder, Path.Combine("Lib", "Service.cs"),
            "namespace Lib;\n\npublic static class Service\n{\n    public static int Twice(int value) => value * 2;\n\n    public static int Four() => Twice(2);\n\n    private static int Six() => 6;\n}\n");
        TestFolders.Write(folder, Path.Combine("Lib", "Shapes.cs"), "namespace Lib;\n\npublic interface IShape\n{\n    int Sides { get; }\n}\n\npublic sealed class Square : IShape\n{\n    public int Sides => 4;\n}\n\npublic sealed class Triangle : IShape\n{\n    public int Sides => 3;\n}\n");
        TestFolders.Write(folder, Path.Combine("Web", "Program.cs"), "System.Console.WriteLine(Lib.Service.Twice(3));\n");
        TestFolders.Write(folder, Path.Combine("Web", "Circle.cs"), "sealed class Circle : Lib.IShape\n{\n    public int Sides => 0;\n}\n");
        File.WriteAllText(web, TestProjects.Console().With(UsesLib + "  <Target Name=\"Broken\" BeforeTargets=\"CoreCompile\">\n    <Error Text=\"Web is broken on purpose\" />\n  </Target>\n"));
        TestFolders.Write(folder, "Shop.slnx", "<Solution>\n  <Project Path=\"Lib/Lib.csproj\" />\n  <Project Path=\"Web/Web.csproj\" />\n</Solution>\n");
        Restore.Run(Path.Combine(folder, "Web"));
        return (folder, web, service);
    }

    /// <summary>Find Usages and Show Usages of a member Web may use, which did not load (#3371): what they find, Lib's use
    /// alone, is listed with what the search went without, the uses in Web, naming it and why, in the Find window, the popup
    /// and the status bar alike, never as if it were all of them.</summary>
    private void Find_and_show_usages_of_a_member_a_project_that_failed_to_load_may_use_say_they_are_without_its_uses_naming_it_and_why()
    {
        (string folder, string web, string service) = UnloadedUser();
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            window.OpenFile(service);
            CodeEditor editor = window.EditorArea.CodeEditor;
            Ui.WaitFor(() => window.CSharpService is { IsReady: true } csharp && csharp.FailedLoadOf(web) is not null,
                () => $"Web's load to fail as Lib loads (C# {window.CSharpService?.State})", TimeSpan.FromMinutes(3));
            string without = Refusals.WithoutUnloaded("Web", window.CSharpService!.FailedLoadOf(web)!.Said).Uncapitalized().Shown;

            // Its one use in Lib is gone to, the status bar saying that Web may have more (#4253).
            Ui.PlaceAfter(editor, "int Twi");
            Ui.Run(window, AppActions.GoToDeclaration);
            Ui.WaitFor(() => editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line).Contains("Four()", StringComparison.Ordinal), () => $"Go to Declaration on Twice to go to its one use: {window.Status}");
            Ui.WaitFor(() => window.Status == Refusals.WithoutUnloaded("Web", window.CSharpService!.FailedLoadOf(web)!.Said).Shown, () => $"what the search went without said, where the status bar says '{window.Status}'");

            Ui.PlaceAfter(editor, "int Twi");
            Ui.FindUsagesAtCaret(window);
            Ui.WaitFor(() => window.Find.Rows.Any(r => r.Usage is not null), () => $"Find Usages of Twice in the Find window ({window.Status})");
            Assert.True(window.Status?.EndsWith(without, StringComparison.Ordinal) == true,
                $"Find Usages of Twice, which Web may use but did not load, said '{window.Status}', not that it went without Web's uses: '{without}'");

            window.EditorArea.CodeEditor.Focus();
            Ui.PlaceAfter(editor, "int Twi");
            Ui.Run(window, AppActions.ShowUsages);
            Ui.WaitFor(() => window.Assist.AtLine is Passenger.App.Navigation.UsagesPopup, () => $"Show Usages of Twice ({window.Status})");
            Assert.True(window.Status?.EndsWith(without, StringComparison.Ordinal) == true,
                $"Show Usages of Twice, which Web may use but did not load, said '{window.Status}', not that it went without Web's uses: '{without}'");
            Ui.Press(window, "ESCAPE");
        }
        finally
        {
            window.Close();
            TestFolders.Delete(folder);
        }
    }

    /// <summary>What goes by every use of a member Web may use, which did not load (#4268): Safe Delete of Four, which Lib uses nowhere, asks
    /// with what its search went without and leaves it, a private member is deleted unasked, and a rename of Four
    /// says after what it did that it went without Web's uses.</summary>
    private void Safe_delete_and_rename_of_a_member_a_project_that_failed_to_load_may_use_say_whose_uses_they_cant_see()
    {
        (string folder, string web, string service) = UnloadedUser();
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            window.OpenFile(service);
            CodeEditor editor = window.EditorArea.CodeEditor;
            Ui.WaitFor(() => window.CSharpService is { IsReady: true } csharp && csharp.FailedLoadOf(web) is not null,
                () => $"Web's load to fail as Lib loads (C# {window.CSharpService?.State})", TimeSpan.FromMinutes(3));
            Words unseen = Refusals.WithoutUnloaded("Web", window.CSharpService!.FailedLoadOf(web)!.Said);
            string without = unseen.Uncapitalized().Shown;
            string Code() => editor.Document.Snapshot.ToString();
            editor.Focus();
            Ui.PlaceAfter(editor, "int Fou");
            Ui.Run(window, AppActions.SafeDelete, settle: false);
            ConfirmDialog asked = CodeEditsTests.Asked(window);
            Assert.Contains(asked.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains(unseen.Shown, StringComparison.Ordinal) == true);
            Ui.Press(asked, "ESCAPE");
            Ui.Settle();
            Assert.Contains("int Four()", Code(), StringComparison.Ordinal);

            Ui.PlaceAfter(editor, "int Si");
            Ui.Run(window, AppActions.SafeDelete);
            Ui.WaitFor(() => !Code().Contains("Six", StringComparison.Ordinal), () => $"Six, which no other project can use, deleted at once: {window.Status}");

            Ui.PlaceAfter(editor, "int Fou");
            Ui.Run(window, AppActions.Rename);
            Ui.Settle();
            window.KeyTextInput("Fourth");
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => Code().Contains("int Fourth()", StringComparison.Ordinal) && window.Status?.EndsWith(without, StringComparison.Ordinal) == true,
                () => $"the rename to say that it went without Web's uses, not '{window.Status}'");
        }
        finally
        {
            window.Close();
            TestFolders.Delete(folder);
        }
    }

    /// <summary>The Hierarchy window over a member Web may call and an interface Web may implement, Web not loaded (#3371):
    /// over Twice's callers it says they are without Web's uses, over IShape's subtypes that they are without what Web
    /// declares, each naming Web and why, and over supertypes, which no project of Web's adds to, nothing.</summary>
    private void The_hierarchy_window_over_callers_and_subtypes_says_what_they_are_without_where_a_project_that_may_add_to_them_failed_to_load()
    {
        (string folder, string web, string service) = UnloadedUser();
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            window.OpenFile(service);
            CodeEditor editor = window.EditorArea.CodeEditor;
            Ui.WaitFor(() => window.CSharpService is { IsReady: true } csharp && csharp.FailedLoadOf(web) is not null,
                () => $"Web's load to fail as Lib loads (C# {window.CSharpService?.State})", TimeSpan.FromMinutes(3));
            Words failed = window.CSharpService!.FailedLoadOf(web)!.Said;

            Ui.PlaceAfter(editor, "int Twi");
            Ui.Run(window, AppActions.CallHierarchy);
            Ui.WaitFor(() => window.Hierarchy.Rows.Count >= 2, () => $"Twice's callers in the Hierarchy window ({window.Status})");
            string uses = Refusals.WithoutUnloaded("Web", failed).Shown;
            Assert.True(window.Hierarchy.Summary == uses, $"The Hierarchy window over Twice's callers says '{window.Hierarchy.Summary}', not that they are without Web's uses: '{uses}'");

            window.OpenFile(Path.Combine(folder, "Lib", "Shapes.cs"));
            Ui.Settle();
            Ui.PlaceAfter(window.EditorArea.CodeEditor, "interface ISha");
            Ui.Run(window, AppActions.TypeHierarchy);
            Ui.WaitFor(() => window.Hierarchy.Rows.Count >= 3, () => $"IShape's subtypes in the Hierarchy window ({window.Status})");
            string declared = Refusals.WithoutUnloadedDeclared("Web", failed).Shown;
            Assert.True(window.Hierarchy.Summary == declared, $"The Hierarchy window over IShape's subtypes says '{window.Hierarchy.Summary}', not that they are without what Web declares: '{declared}'");
            Ui.Await(window.Hierarchy.ChooseAsync(first: true), "IShape's supertypes");
            Assert.True(window.Hierarchy.Summary is null, $"The Hierarchy window over IShape's supertypes, which Web adds none to, says '{window.Hierarchy.Summary}'");
        }
        finally
        {
            window.Close();
            TestFolders.Delete(folder);
        }
    }

    /// <summary>Go to Implementation of IShape, which Web may implement but did not load (#3371): its list of Lib's two
    /// implementations says under its rows, and the status bar says, that it is without what Web declares, naming Web and why.</summary>
    private void Go_to_implementation_of_an_interface_a_project_that_failed_to_load_may_implement_says_in_its_list_and_the_status_bar_what_it_is_without()
    {
        (string folder, string web, _) = UnloadedUser();
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            window.OpenFile(Path.Combine(folder, "Lib", "Shapes.cs"));
            CodeEditor editor = window.EditorArea.CodeEditor;
            Ui.WaitFor(() => window.CSharpService is { IsReady: true } csharp && csharp.FailedLoadOf(web) is not null,
                () => $"Web's load to fail as Lib loads (C# {window.CSharpService?.State})", TimeSpan.FromMinutes(3));
            string declared = Refusals.WithoutUnloadedDeclared("Web", window.CSharpService!.FailedLoadOf(web)!.Said).Shown;

            Ui.PlaceAfter(editor, "interface ISha");
            Ui.Run(window, AppActions.GoToImplementation);
            Ui.WaitFor(() => window.Assist.Offered.Count == 2, () => $"Lib's two implementations of IShape to choose from ({window.Status})");
            Passenger.App.CSharp.ChoicePopup list = Assert.IsType<Passenger.App.CSharp.ChoicePopup>(window.Assist.AtLine);
            Assert.True(list.Under == declared && window.Status == declared,
                $"Go to Implementation of IShape says '{list.Under}' under its list and '{window.Status}' in the status bar, not that it is without what Web declares: '{declared}'");
            Ui.Press(window, "ESCAPE");
        }
        finally
        {
            window.Close();
            TestFolders.Delete(folder);
        }
    }

    private void Complexity_signposts_toggle_the_increments_at_the_line_ends_and_follow_edits(MainWindow window)
    {
        Open(window, "Complexity.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        AppSettings before = window.Settings;
        try
        {
            AppSettings complexityOnly = before with
            {
                SignpostUsages = false, SignpostInheriting = false, SignpostAuthors = false,
                SignpostComplexity = true, SignpostComplexityMinimum = 3, SignpostComplexityYellowFrom = 8, SignpostComplexityRedFrom = 16,
            };
            window.ApplySettings(complexityOnly);
            IEnumerable<(string Text, string? DotBrush)> Scores() => editor.RowsAbove.SelectMany(r => r.Words).Select(w => (w.Text, w.DotBrush));
            IEnumerable<(int Line, string Text)> Increments() => editor.LineAnnotations
                .Where(a => a.Text.English.StartsWith('+')).Select(a => (a.Line, a.Text.English));
            Ui.WaitFor(() => editor.RowsAbove.Count == 2, () => $"Complexity signposts: {string.Join(", ", Scores())}");
            // Each score says what it counts, as the usages beside it do.
            Assert.Equal([("cognitive complexity 8", TokenKeys.Editor_Warning), ("cognitive complexity 21", TokenKeys.Editor_Error)], Scores());
            Assert.Empty(Increments());

            window.ApplySettings(complexityOnly with { SignpostComplexityMinimum = 0, SignpostComplexityYellowFrom = 9, SignpostComplexityRedFrom = 22 });
            Assert.Equal([("cognitive complexity 0", TokenKeys.Editor_Fine), ("cognitive complexity 8", TokenKeys.Editor_Fine), ("cognitive complexity 21", TokenKeys.Editor_Warning)], Scores());
            window.ApplySettings(complexityOnly);

            LineAnnotation debuggerValue = new(2, "value: 1", LineAnnotationLook.Muted);
            window.EditorArea.Active!.LineAnnotations = [debuggerValue];
            ClickScore(3);
            Assert.Equal([(5, "+6"), (6, "+2")], Increments());
            Assert.Contains(debuggerValue, editor.LineAnnotations);
            Assert.True(window.Popup is null && window.Assist.AtLine is null, "A complexity score's click opened a popup, where it shows the increments alone");

            // The chosen function keeps its show state as the contributing lines move.
            editor.ApplyEdits([new TextEdit(editor.Document.Snapshot.GetLineStart(5), 0, "\n")]);
            Ui.WaitFor(() => Increments().SequenceEqual([(6, "+6"), (7, "+2")]), () => "Complexity increments follow the edit");
            ClickScore(3);
            Assert.Empty(Increments());
            Assert.Contains(debuggerValue, editor.LineAnnotations);

            // Its menu shows them and hides them as a click does.
            Ui.RightClick(editor, editor.RowAbovePoint(3, 0, 0));
            Ui.Choose(window.OpenContextMenu, Passenger.App.CSharp.AssistWords.SignpostShowComplexity.Shown);
            Assert.Equal([(6, "+6"), (7, "+2")], Increments());
            Ui.RightClick(editor, editor.RowAbovePoint(3, 0, 0));
            Ui.Choose(window.OpenContextMenu, Passenger.App.CSharp.AssistWords.SignpostHideComplexity.Shown);
            Assert.Empty(Increments());

            ClickScore(3);
            ClickScore(10);
            Assert.Equal([(12, "+21")], Increments());

            window.ApplySettings(complexityOnly with { SignpostComplexityMinimum = 22 });
            Assert.Empty(editor.RowsAbove);
            Assert.Equal([debuggerValue], editor.LineAnnotations);

            window.ApplySettings(complexityOnly);
            Ui.WaitFor(() => editor.RowsAbove.Count == 2, () => "Complexity scores return when the minimum is restored");
            ClickScore(10);
            window.ApplySettings(complexityOnly with { SignpostComplexity = false });
            Assert.Empty(editor.RowsAbove);
            Assert.Equal([debuggerValue], editor.LineAnnotations);
        }
        finally
        {
            window.ApplySettings(before);
        }

        void ClickScore(int line) => Ui.Click(editor, editor.RowAbovePoint(line, 0, 0) ?? throw new InvalidOperationException("Complexity score is not drawn"));
    }

    private void Show_usages_lists_them_in_a_popup_under_the_caret_goes_to_the_one_chosen_and_hands_them_to_the_find_window(MainWindow window, AppSettings defaults)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "int tot");
        Point caret = editor.TranslatePoint(editor.PointOf(editor.Selections.Primary.Caret), window)!.Value;
        Ui.Press(window, window.Actions.Keymap.ShortcutsFor(AppActions.ShowUsages)[0].Notation());
        Ui.WaitFor(() => window.Assist.AtLine is UsagesPopup { Rows.Count: 3 }, () => $"the usages of total in Show Usages' popup ({window.Status})");
        UsagesPopup usages = (UsagesPopup)window.Assist.AtLine!;
        Assert.Equal("Usages of total  2 usages", usages.Title.English);
        Assert.Equal([(7, "total += i * 2;"), (9, "return total;"), (4, "int total = 0;")], usages.Rows.Select(u => (u.Line, u.LineText.Trim())));
        Assert.Equal(Languages.CSharp.UsageKind.Declaration, usages.Rows[^1].Kind);
        Border frame = PopupFrame.FrameOf(usages)!;
        UiRulesTests.HoldsToPopupRules("Show Usages", frame);
        Point top = frame.TranslatePoint(default, window)!.Value;
        Assert.True(top.Y > caret.Y && Math.Abs(top.X - caret.X) < PopupFrame.Wide,
            $"Show Usages' popup opened at {top}, not under the caret at {caret}");
        Assert.False(window.Find.Searches.Contains("Usages of total"), "Show Usages listed the usages in the Find window as well as its popup");

        Ui.Press(window, "DOWN");
        Ui.Press(window, "ENTER");
        Assert.True(window.Assist.AtLine is null, "Show Usages' popup stayed open once a usage was chosen");
        Assert.Equal(new TextPosition(9, 15), editor.CaretPosition);

        Ui.PlaceAfter(editor, "int tot");
        Ui.Run(window, AppActions.ShowUsages);
        Ui.WaitFor(() => window.Assist.AtLine is UsagesPopup { Rows.Count: 3 }, "Show Usages' popup again");
        Ui.Click(((UsagesPopup)window.Assist.AtLine!).FindWindow);
        Ui.WaitFor(() => window.Find.Shown == "Usages of total", "Open in Find Window to list the usages there");
        Assert.True(window.Assist.AtLine is null, "Show Usages' popup stayed open once its usages went to the Find window");
        Assert.Equal(3, window.Find.Rows.Count(r => r.Usage is not null));

        // A type's usages: where it is named or a new() makes one, a line one row, its declaration none, as its signpost counts (#2956).
        window.OpenFile(project.PathOf("Greeters.cs"));
        Ui.Settle();
        editor = window.EditorArea.CodeEditor;
        string Signpost() => string.Join(" / ", editor.RowsAbove.Where(r => editor.Document.Snapshot.GetLineFromOffset(r.Offset) == 0).SelectMany(r => r.Words).Select(w => w.Text));
        Ui.WaitFor(() => Signpost() == "3 usages", () => $"Greeter's signpost counting its return type, its local and the new() making it: it says '{Signpost()}'; "
            + (window.Session.WhyUsesUncounted(project.PathOf("Greeters.cs"))?.English ?? "every project that may use it has loaded by now"));
        Ui.Settle();
        // The view at the file's top stays there as the signpost lands over its first line (#2965).
        Assert.True(editor.ScrollOffset.Y == 0 && editor.RowAbovePoint(0, 0, 0) is not null,
            $"Greeter's signpost, over the file's first line, landed out of view: the view scrolled {editor.ScrollOffset.Y} px down from the top");
        Ui.Click(editor, editor.RowAbovePoint(0, 0, 0)!.Value);
        Ui.WaitFor(() => window.Assist.AtLine is UsagesPopup, () => $"Show Usages' popup from Greeter's signpost ({window.Status})");
        UsagesPopup pressed = (UsagesPopup)window.Assist.AtLine!;
        Assert.True(pressed.Title.English == "Usages of Greeter  3 usages" && Marked(pressed.Rows).SequenceEqual(["7: Greeter", "9: Greeter new"]),
            $"Greeter's signpost, which counts 3 usages, shows '{pressed.Title.English}': {string.Join("; ", Marked(pressed.Rows))}");
        Ui.Press(window, "ESCAPE");
        Ui.PlaceAfter(editor, "class Gree");
        Ui.Run(window, AppActions.ShowUsages);
        Ui.WaitFor(() => window.Assist.AtLine is UsagesPopup, () => $"Show Usages of Greeter ({window.Status})");
        UsagesPopup shown = (UsagesPopup)window.Assist.AtLine!;
        Assert.True(shown.Title.English == "Usages of Greeter  3 usages" && Marked(shown.Rows).SequenceEqual(["7: Greeter", "9: Greeter new", "1: Greeter"]) && shown.Rows[^1].Uses == 0,
            $"Show Usages of Greeter, whose signpost counts 3 usages, shows '{shown.Title.English}': {string.Join("; ", Marked(shown.Rows))}");
        Ui.Click(shown.FindWindow);
        Ui.WaitFor(() => window.Find.Shown == "Usages of Greeter", "Open in Find Window to list Greeter's usages there");
        Assert.Equal([("Usage", "3 usages"), ("Declaration", "1 declaration")], window.Find.Rows.Where(r => r.Depth == 0).Select(r => (r.Label, r.Detail)));
        Assert.Equal(["7: Greeter", "9: Greeter new", "1: Greeter"], Marked(window.Find.Rows.Select(r => r.Usage).OfType<Usage>()));

        // In the narrowest window it is held to the editor as every popup at a line is, clear of the right stripe (#3097).
        ResetWindow(window, defaults, MainWindow.SmallestWidth, MainWindow.SmallestHeight);
        Open(window, "Loop.cs");
        CodeEditor narrowEditor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(narrowEditor, "return tot");
        Ui.Run(window, AppActions.ShowUsages);
        Ui.WaitFor(() => window.Assist.AtLine is UsagesPopup { Rows.Count: 3 }, () => $"Show Usages' popup {MainWindow.SmallestWidth} wide ({window.Status})");
        Ui.Settle();
        Rect held = new(narrowEditor.TranslatePoint(default, window)!.Value, narrowEditor.Bounds.Size);
        Border narrowFrame = PopupFrame.FrameOf(window.Assist.AtLine!)!;
        Rect framed = new(narrowFrame.TranslatePoint(default, window)!.Value, narrowFrame.Bounds.Size);
        double stripe = window.DockHost.Children.First(c => Grid.GetColumn(c) == 6).TranslatePoint(default, window)!.Value.X;
        Assert.True(framed.Left >= held.Left - 0.5 && framed.Right <= held.Right + 0.5 && framed.Right <= stripe,
            $"Show Usages' popup {MainWindow.SmallestWidth} wide stands at {framed}, out of the editor at {held} or over the right stripe from {stripe:0.#}");
        List<string> faults = LayoutFaults.Of(window, narrowFrame, "Show Usages, narrowed");
        Assert.True(faults.Count == 0, string.Join("\n", faults));
        Ui.Press(window, "ESCAPE");
        Assert.True(window.Assist.AtLine is null && narrowEditor.IsFocused, "Escape left Show Usages' popup open, or the keys out of the editor");

        // Each row's line and the usages it marks in bold.
        static IEnumerable<string> Marked(IEnumerable<Usage> rows) =>
            rows.Select(u => $"{u.Line + 1}: {string.Join(" ", u.Marked.Select(m => u.LineText.Substring(m.Start, m.Length)))}");
    }

    private void The_error_stripe_marks_a_problem_in_its_colour_says_what_it_is_and_a_click_goes_there(MainWindow window)
    {
        Open(window, "Loop.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Assert.Equal((0, 0), editor.ProblemCount);
        Ui.PlaceAfter(editor, "        return total;");
        window.KeyTextInput(" int wrong = \"text\";");
        Ui.WaitFor(() => editor.ProblemCount.Errors == 1, "the error's diagnostic");
        CodeEditor.StripeMark error = Assert.Single(editor.StripeMarks, m => m.Kind == StripeMarkKind.Error);
        Assert.Contains("convert", error.Message, StringComparison.Ordinal);
        Assert.Contains(editor.StripeMarks, m => m.Kind == StripeMarkKind.Caret);

        Point at = editor.TranslatePoint(editor.StripePoint(error), window)!.Value;

        editor.GoTo(new TextPosition(0, 0));
        Ui.Settle();
        window.MouseDown(at, Avalonia.Input.MouseButton.Left);
        window.MouseUp(at, Avalonia.Input.MouseButton.Left);
        Ui.Settle();
        Assert.Equal(editor.Document.Snapshot.GetLineFromOffset(error.Offset), editor.CaretPosition.Line);

        Avalonia.Media.Color colour = Ui.Pixel(window, at);
        Assert.True(colour.R > 180 && colour.G < 140 && colour.B < 140, $"The error's mark is {colour}, not the error colour");
    }

    private void A_right_click_on_a_call_puts_the_caret_there_and_its_menu_renames_it_in_every_file_that_uses_it_and_goes_to_an_implementation(MainWindow window)
    {
        Open(window, "Program.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        int call = editor.Document.Snapshot.ToString().IndexOf("Twice", StringComparison.Ordinal) + 2;
        Ui.RightClick(editor, editor.PointOf(call) + new Vector(1, editor.LineHeight / 2));
        Assert.InRange(editor.Selections.Primary.Caret, call - 1, call + 1);
        Ui.Choose(window.OpenContextMenu, "Refactor", "Rename…");
        window.KeyTextInput("Double");
        Ui.Press(window, "ENTER");
        Ui.Settle();
        Assert.Contains("Helper.Double(", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Contains("public static int Double(", File.ReadAllText(project.PathOf("Helper.cs")), StringComparison.Ordinal);

        window.OpenFile(project.PathOf("Shapes.cs"));
        Ui.Settle();
        int sides = editor.Document.Snapshot.ToString().IndexOf("Sides", StringComparison.Ordinal) + 1;
        Ui.RightClick(editor, editor.PointOf(sides) + new Vector(1, editor.LineHeight / 2));
        Ui.Choose(window.OpenContextMenu, "Go To", "Go to Implementation");
        Ui.WaitFor(() => editor.CaretPosition.Line == 7, "the implementation in Square");
        Assert.Null(window.OpenContextMenu);
    }

    private void A_reformat_started_before_switching_tabs_changes_only_its_own_file_and_breaks_lines_as_the_file_does(MainWindow window)
    {
        string helper = File.ReadAllText(project.PathOf("Helper.cs"));
        window.Perform(AppActions.Reformat);
        window.OpenFile(project.PathOf("Helper.cs"));
        Ui.Settle();
        Passenger.App.Workspace.OpenDocument messy = window.EditorArea.Documents.First(d => d.Name == "Messy.cs");
        Ui.WaitFor(() => messy.Text.Snapshot.ToString().Contains("        List<string> names = [];", StringComparison.Ordinal), "Messy.cs reformatted");
        Assert.Equal("Helper.cs", window.EditorArea.Active!.Name);
        Assert.Equal(helper, window.EditorArea.CodeEditor.Document.Snapshot.ToString());

        // Roslyn writes the system's line break into whatever file it formats.
        window.OpenFile(project.PathOf("Crlf.cs"));
        Ui.Settle();
        Ui.Run(window, AppActions.Reformat);
        const string Formatted = "static class Crlf\r\n{\r\n    public static int One()\r\n    {\r\n        return 1;\r\n    }\r\n}\r\n";
        Ui.WaitFor(() => window.EditorArea.CodeEditor.Document.Snapshot.ToString() == Formatted, "Crlf.cs reformatted with its own line breaks");
    }

    private void Reformat_code_with_a_method_selected_reformats_that_method_alone_and_leaves_the_code_around_it(MainWindow window)
    {
        Open(window, "Ragged.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        int start = Ragged.IndexOf("    public static int Chosen()", StringComparison.Ordinal);
        int end = Ragged.LastIndexOf("    }", StringComparison.Ordinal) + "    }".Length;
        editor.Selections = SelectionSet.Single(new Selection(start, end));
        Ui.Run(window, AppActions.Reformat);
        Ui.WaitFor(() => window.Status is not null && window.Status.Contains("formatted", StringComparison.Ordinal), () => $"the reformat; the status says '{window.Status}'");
        string chosen = "    public static int Chosen()\n    {\n        int two = 2;\n        return two;\n    }\n}\n";
        Assert.True(editor.Document.Snapshot.ToString() == Ragged[..start] + chosen,
            $"Reformat Code with Chosen() selected left the file as:\n{editor.Document.Snapshot}");
        Assert.Equal("Reformatted", window.Status);
    }

    /// <summary>The Explorer's Code menu: Reformat Code over a folder lays out the file open in its editor and the one not
    /// open on disk, and Code Cleanup over the project tidies every file of it with no list of fixes asked, each as one
    /// command that one Undo in the Explorer takes back whole, saying what it changed; with dotnet format as the C#
    /// formatter, the folder's open file is saved first and takes what dotnet format wrote, one Undo taking all of it back
    /// too, the folder's watcher having taken it first.</summary>
    private void Reformat_code_over_a_folder_and_code_cleanup_over_the_project_from_the_explorer_each_change_every_file_as_one_step_of_undo(MainWindow window)
    {
        string crooked = project.PathOf("Tidy/Crooked.cs");
        string spaced = project.PathOf("Tidy/Spaced.cs");
        Open(window, "Tidy/Crooked.cs");
        List<string> asked = [];
        window.Confirm = (_, text, _) =>
        {
            asked.Add(text);
            return Task.FromResult(true);
        };
        Passenger.App.Workspace.OpenDocument shown = window.EditorArea.Active!;
        Passenger.App.Explorer.ExplorerNode folder = ExplorerRow(window, project.PathOf("Tidy"), Passenger.App.Explorer.NodeKind.Folder);
        Ui.ChooseFromRowMenu(window, folder, "Code", "Reformat Code");
        Ui.WaitFor(() => window.Status?.StartsWith("Reformat Code changed", StringComparison.Ordinal) == true, () => $"the folder's reformat; the status says '{window.Status}'");
        Assert.Equal("Reformat Code changed 2 of the 2 files of Tidy", window.Status);
        Assert.True(shown.Text.Snapshot.ToString() == CrookedLaid, $"Reformat Code over Tidy left Crooked.cs, open, as:\n{shown.Text.Snapshot}");
        Assert.True(File.ReadAllText(spaced) == SpacedLaid, $"Reformat Code over Tidy left Spaced.cs, not open, as:\n{File.ReadAllText(spaced)}");

        Ui.ClickRow(window, ExplorerRow(window, project.PathOf("Tidy"), Passenger.App.Explorer.NodeKind.Folder));
        Ui.Run(window, EditorActions.Undo);
        Ui.Settle();
        Assert.Equal("Undo Reformat Code? It changes Crooked.cs and Spaced.cs.", asked.LastOrDefault());
        Assert.True(shown.Text.Snapshot.ToString() == Crooked && File.ReadAllText(spaced) == Spaced,
            $"One Undo in the Explorer left Crooked.cs as:\n{shown.Text.Snapshot}\nand Spaced.cs as:\n{File.ReadAllText(spaced)}");

        string messy = project.PathOf("Messy.cs");
        string messyBefore = File.ReadAllText(messy);
        // The folder of Sample.csproj alone opens as that project, whose row heads the Explorer's project view.
        Passenger.App.Explorer.ExplorerNode sample = ExplorerRow(window, project.PathOf("Sample.csproj"), Passenger.App.Explorer.NodeKind.Project);
        // Each file's usings tidied in one request, never through lists of every fix at a line: one asked is refused (#3047).
        Passenger.Lsp.LanguageServer server = window.CSharpService!.Session!.Server;
        string[] lists = [Passenger.Lsp.LspMethods.CodeAction, Passenger.Roslyn.Extension.ExtensionMethods.CodeAction];
        foreach (string list in lists)
        {
            IdeErrors.Observe(server.RefuseNext(list, int.MaxValue));
        }
        try
        {
            Ui.ChooseFromRowMenu(window, sample, "Code", "Code Cleanup");
            Ui.WaitFor(() => window.Status?.StartsWith("Code Cleanup changed", StringComparison.Ordinal) == true, () => $"the project's cleanup; the status says '{window.Status}'");
        }
        finally
        {
            foreach (string list in lists)
            {
                IdeErrors.Observe(server.RefuseNext(list, 0));
            }
        }
        string cleaned = File.ReadAllText(messy);
        Assert.True(cleaned.StartsWith("using System;\nusing System.Collections.Generic;\n", StringComparison.Ordinal) && !cleaned.Contains("System.Text", StringComparison.Ordinal)
            && cleaned.Contains("\n        return names.Count;\n", StringComparison.Ordinal) && File.ReadAllText(spaced) == SpacedLaid && shown.Text.Snapshot.ToString() == CrookedLaid,
            $"Code Cleanup over Sample ({window.Status}) left Messy.cs as:\n{cleaned}\nSpaced.cs as:\n{File.ReadAllText(spaced)}\nand Crooked.cs as:\n{shown.Text.Snapshot}");
        Ui.ClickRow(window, ExplorerRow(window, project.PathOf("Sample.csproj"), Passenger.App.Explorer.NodeKind.Project));
        Ui.Run(window, EditorActions.Undo);
        Ui.Settle();
        Assert.StartsWith("Undo Code Cleanup? It changes ", asked.LastOrDefault(), StringComparison.Ordinal);
        Assert.True(File.ReadAllText(messy) == messyBefore && File.ReadAllText(spaced) == Spaced && shown.Text.Snapshot.ToString() == Crooked,
            $"One Undo of the project's Code Cleanup left Messy.cs as:\n{File.ReadAllText(messy)}\nSpaced.cs as:\n{File.ReadAllText(spaced)}\nand Crooked.cs as:\n{shown.Text.Snapshot}");

        // dotnet format as the C# formatter: it reads the disk, so the open file is saved first and takes what it wrote.
        window.ApplySettings(window.Settings with { CSharpFormatter = CSharpFormatter.DotnetFormat });
        // The folder's watcher takes what dotnet format wrote into the open file before the run hands it back, as it may.
        Func<IReadOnlyList<string>, bool, CancellationToken, Task<Words?>> format = window.Assist.DotnetFormat!;
        try
        {
            window.Assist.DotnetFormat = async (files, whitespace, cancel) =>
            {
                TaskCompletionSource taken = new(TaskCreationOptions.RunContinuationsAsynchronously);
                void Taken(object? sender, DocumentChangedEventArgs change) => taken.TrySetResult();
                shown.Text.Changed += Taken;
                try
                {
                    Words? failed = await format(files, whitespace, cancel);
                    return failed ?? (await Waiting.Within(taken.Task, TimeSpan.FromSeconds(30)) ? null : Words.Verbatim("the folder's watcher never took what dotnet format wrote into Crooked.cs"));
                }
                finally
                {
                    shown.Text.Changed -= Taken;
                }
            };
            Ui.ChooseFromRowMenu(window, ExplorerRow(window, project.PathOf("Tidy"), Passenger.App.Explorer.NodeKind.Folder), "Code", "Reformat Code");
            Ui.WaitFor(() => window.Status?.StartsWith("Reformat Code ", StringComparison.Ordinal) == true && window.Status != "Reformat Code: finding the files of Tidy…",
                () => $"the folder's reformat by dotnet format; the status says '{window.Status}'");
            Assert.Equal("Reformat Code changed 2 of the 2 files of Tidy", window.Status);
            Assert.True(shown.Text.Snapshot.ToString() == CrookedLaid && !shown.IsModified && File.ReadAllText(crooked) == CrookedLaid && File.ReadAllText(spaced) == SpacedLaid,
                $"dotnet format over Tidy left Crooked.cs, open, {(shown.IsModified ? "unsaved" : "saved")} as:\n{shown.Text.Snapshot}\non disk:\n{File.ReadAllText(crooked)}\nand Spaced.cs as:\n{File.ReadAllText(spaced)}");
            Ui.ClickRow(window, ExplorerRow(window, project.PathOf("Tidy"), Passenger.App.Explorer.NodeKind.Folder));
            Ui.Run(window, EditorActions.Undo);
            Ui.Settle();
            Assert.True(shown.Text.Snapshot.ToString() == Crooked && File.ReadAllText(spaced) == Spaced,
                $"One Undo of dotnet format's run left Crooked.cs as:\n{shown.Text.Snapshot}\nand Spaced.cs as:\n{File.ReadAllText(spaced)}");

            // A file read in an encoding chosen for it keeps its letters, its breaks made one kind again (#4278).
            FileEncoding cyrillic = new("windows-1251", 1251);
            File.WriteAllBytes(crooked, cyrillic.Encoding.GetBytes("class  Имя\n{\n\n}\r\n"));
            shown.Reload(overUnsaved: true);
            shown.ReloadIn(cyrillic);
            window.Assist.DotnetFormat = (_, _, _) =>
            {
                File.WriteAllBytes(crooked, cyrillic.Encoding.GetBytes("class Имя\n{\n\n}\r\n"));
                return Task.FromResult<Words?>(null);
            };
            Ui.ChooseFromRowMenu(window, ExplorerRow(window, project.PathOf("Tidy"), Passenger.App.Explorer.NodeKind.Folder), "Code", "Reformat Code");
            Ui.WaitFor(() => File.ReadAllBytes(crooked).AsSpan().SequenceEqual(cyrillic.Encoding.GetBytes("class Имя\n{\n\n}\n")),
                () => $"the letters kept in their encoding, not {cyrillic.Encoding.GetString(File.ReadAllBytes(crooked))}");
            Assert.Equal("class Имя\n{\n\n}\n", shown.Text.Snapshot.ToString());
            File.WriteAllText(crooked, Crooked);
            shown.Reload(overUnsaved: true);
        }
        finally
        {
            window.Assist.DotnetFormat = format;
            shown.Save();
            window.ApplySettings(window.Settings with { CSharpFormatter = CSharpFormatter.Passenger });
        }
    }

    /// <summary>A row of the Explorer, shown, by its kind and path.</summary>
    private static Passenger.App.Explorer.ExplorerNode ExplorerRow(MainWindow window, string path, Passenger.App.Explorer.NodeKind kind)
    {
        string full = PathNames.Canonical(path);
        window.ExplorerView.Reveal(full);
        Ui.Settle();
        return window.ExplorerView.Tree.Rows.FirstOrDefault(r => r.Kind == kind && r.Path == full)
            ?? throw new InvalidOperationException($"The Explorer does not show the {kind} {path}: [{string.Join(", ", window.ExplorerView.Tree.Rows.Select(r => $"{r.Kind} {r.Name}"))}]");
    }

    private const string Crooked = "class Crooked\n{\n    public static int One()\n    {\n          return 1;\n    }\n}\n";
    private const string CrookedLaid = "class Crooked\n{\n    public static int One()\n    {\n        return 1;\n    }\n}\n";
    private const string Spaced = "class Spaced\n{\n    public static int Two( )\n    {\n        return   2;\n    }\n}\n";
    private const string SpacedLaid = "class Spaced\n{\n    public static int Two()\n    {\n        return 2;\n    }\n}\n";

    /// <summary>Settings' Reformat on save: the person's first Reformat Code of a C# file in the folder's repository asks
    /// whether each save does it, a Yes turning on that setting alone; then File, Save lays the changed file out as Reformat Code does before writing it, and one Undo takes
    /// the layout back; a language server that does not answer in time leaves the file saved as typed, saying why; turned
    /// off, the file is saved as typed; and Optimize imports on save removes the unused usings and sorts the rest.</summary>
    private void Reformat_on_save_lays_a_file_out_before_writing_it_as_one_step_of_undo_and_without_the_server_or_turned_off_saves_it_as_typed()
    {
        const string Laid = "using System.Text;\nusing System;\nusing System.Collections.Generic;\n\nstatic class Messy\n{\n    public static int Count()\n    {\n"
            + "        List<string> names = [];\n        Console.WriteLine(names.Count);\n        int extra = names.Count;\n        return names.Count;\n    }\n}\n";
        // Seen, as only a window the person sees asks them.
        MainWindow window = project.Open("Tabs/Tabbed.cs", seen: true);
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument tabbed = window.EditorArea.Active!;
        string written = tabbed.Text.Snapshot.ToString();
        // Its .editorconfig decides only the final line break, so the first Reformat Code asks whether each save does it.
        editor.ApplyEdits([new TextEdit(written.Length, 0, "\n\n")]);
        Ui.Run(window, AppActions.Reformat);
        Ui.WaitFor(() => window.Questions.Showing(Declared.SaveFormatting) is not null, () => $"the question whether a save reformats C# files, after the first Reformat Code of one; the status bar says {window.Status}");
        Ui.Click(window.Questions.Showing(Declared.SaveFormatting)!.Yes);
        Assert.True(window.Settings is { ReformatOnSave: true, OptimizeImportsOnSave: false, EnsureFinalLineBreak: false },
            $"Yes did not turn on Reformat on save alone: {window.Settings.ReformatOnSave}, Optimize imports on save {window.Settings.OptimizeImportsOnSave}, a final line break {window.Settings.EnsureFinalLineBreak}");
        editor.ApplyEdits([new TextEdit(0, tabbed.Text.Snapshot.Length, written)]);
        Ui.Run(window, AppActions.Save);
        Ui.WaitFor(() => !tabbed.IsModified, "Tabbed.cs saved as it was");
        Assert.True(File.ReadAllText(project.PathOf("Tabs/Tabbed.cs")) == written, $"Tabbed.cs was not saved back as it was:\n{File.ReadAllText(project.PathOf("Tabs/Tabbed.cs"))}");

        window.OpenFile(project.PathOf("Messy.cs"));
        OpenDocument document = window.EditorArea.Active!;
        string path = project.PathOf("Messy.cs");
        editor.ApplyEdits([new TextEdit(editor.Document.Snapshot.ToString().IndexOf("      return", StringComparison.Ordinal), 0, "        int  extra=names.Count;\n")]);
        string typed = editor.Document.Snapshot.ToString();
        Ui.Run(window, AppActions.Save);
        Ui.WaitFor(() => !document.IsModified, "Messy.cs saved");
        Assert.True(File.ReadAllText(path) == Laid, $"Save with Reformat on save on did not write the file laid out:\n{File.ReadAllText(path)}");
        Ui.Run(window, EditorActions.Undo);
        Assert.True(editor.Document.Snapshot.ToString() == typed, $"One Undo did not take the save's layout back:\n{editor.Document.Snapshot}");

        // The server held from answering: the save goes on with the text as typed once the save's limit has passed.
        TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task held = window.CSharpService!.Session!.Server.HoldNext(Passenger.Lsp.LspMethods.Formatting, _ => true, released.Task);
        Ui.Run(window, AppActions.Save, settle: false);
        Ui.PumpUntil(() => !document.IsModified, "Messy.cs saved with no answer from its language server", TimeSpan.FromMinutes(1));
        released.SetResult();
        Assert.True(held.IsCompleted, "The save did not ask the language server for its layout");
        Assert.True(File.ReadAllText(path) == typed, $"A save the server gave no layout in time did not write the file as typed:\n{File.ReadAllText(path)}");
        Assert.True(window.Status?.StartsWith("Reformat on save was not applied to Messy.cs: its language server did not answer within", StringComparison.Ordinal) == true,
            $"The status bar did not say why the file was saved as typed: {window.Status}");

        window.ApplySettings(window.Settings with { ReformatOnSave = false });
        editor.ApplyEdits([new TextEdit(editor.Document.Snapshot.ToString().IndexOf("      return", StringComparison.Ordinal), 0, "        int  more=1;\n")]);
        string kept = editor.Document.Snapshot.ToString();
        Ui.Run(window, AppActions.Save);
        Ui.WaitFor(() => !document.IsModified, "Messy.cs saved again");
        Assert.True(File.ReadAllText(path) == kept, $"Save with Reformat on save off did not write the file as typed:\n{File.ReadAllText(path)}");

        window.ApplySettings(window.Settings with { OptimizeImportsOnSave = true });
        editor.ApplyEdits([new TextEdit(editor.Document.Snapshot.ToString().IndexOf("      return", StringComparison.Ordinal), 0, "        int  most=2;\n")]);
        string optimized = editor.Document.Snapshot.ToString().Replace("using System.Text;\nusing System;\n", "using System;\n", StringComparison.Ordinal);
        Ui.Run(window, AppActions.Save);
        Ui.WaitFor(() => !document.IsModified, "Messy.cs saved with its imports optimized");
        Assert.True(File.ReadAllText(path) == optimized, $"Save with Optimize imports on save on did not write the file with its unused using gone:\n{File.ReadAllText(path)}");
        window.ApplySettings(window.Settings with { OptimizeImportsOnSave = false });
        window.Close();
    }

    /// <summary>Text pasted past what Passenger reads would end the C# language server if it read it: the file says so where
    /// it goes too deep and is taken from the server, and once the paste is undone the file goes back to it, its error marked.</summary>
    private void A_paste_past_what_passenger_reads_is_said_and_kept_from_the_server_until_it_is_undone(MainWindow window)
    {
        Open(window, "Separators.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        Passenger.App.CSharp.CSharpService server = window.CSharpService!;
        Ui.PlaceAfter(editor, "int total = 1;");
        window.KeyTextInput(" int wrong = \"text\";");
        Ui.WaitFor(() => document.Markers.Any(m => m.Kind == MarkerKind.Error), "the squiggle under the error typed");

        // The caret moved first, so the paste is a step of Undo of its own.
        Ui.PlaceAfter(editor, "\"text\";");
        window.KeyTextInput(" int deep = " + new string('(', 2_000) + "1" + new string(')', 2_000) + ";");
        Ui.WaitFor(() => document.Markers is [{ Kind: MarkerKind.Info }], "the note where the paste goes too deep");
        Assert.Equal(Passenger.App.CSharp.AssistWords.CSharpTooDeep.English, document.Markers[0].Message);
        Assert.Equal('(', editor.Document.Snapshot[document.Markers[0].Range.Start]);
        Assert.Null(server.For(document)?.Lsp);

        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => server.For(document)?.Lsp is not null && document.Markers.Any(m => m.Kind == MarkerKind.Error), "the file back at the server, its error marked");
        Assert.DoesNotContain(document.Markers, m => m.Message == Passenger.App.CSharp.AssistWords.CSharpTooDeep.English);
    }

    private void Code_typed_below_a_comment_holding_line_breaks_only_roslyn_counts_is_squiggled_coloured_and_reformatted_in_place(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        string before = editor.Document.Snapshot.ToString();
        Ui.PlaceAfter(editor, "int total = 1;");
        window.KeyTextInput(" int wrong = \"text\";");

        Ui.WaitFor(() => document.Markers.Any(m => m.Kind == MarkerKind.Error), "the squiggle under the error typed");
        TextSnapshot text = editor.Document.Snapshot;
        Marker error = Assert.Single(document.Markers, m => m.Kind == MarkerKind.Error);
        Assert.Equal("\"text\"", text.GetText(error.Range));
        Assert.Equal(5, text.GetLineFromOffset(error.Range.Start));

        // A use of the local is coloured as one only by the server, whose colours must land on the editor's line.
        int use = text.ToString().IndexOf("return total", StringComparison.Ordinal) + "return ".Length;
        Ui.WaitFor(() => document.Highlighter!.GetSpans(editor.Document.Snapshot, use, 1).Any(s => s.Start == use && s.Kind == TokenKind.Local),
            "the server's colour on the local's use");

        Ui.Run(window, AppActions.Reformat);
        Ui.WaitFor(() => window.Status is "Reformatted" or "Already formatted", "the reformat");
        Assert.Equal(before.Replace("int total = 1;\n          return", "int total = 1; int wrong = \"text\";\n        return", StringComparison.Ordinal),
            editor.Document.Snapshot.ToString());
    }

    /// <summary>Edits that make and unmake the line breaks only Roslyn counts (a lone '\r', a '\r' parted from its '\n'
    /// or given one, the Unicode separators, edits that meet at a break) keep the server's lines of the file in step
    /// without reading it again, so code typed below them afterwards is squiggled and coloured on its own words. So do
    /// changes that begin or end between a "\r\n"'s halves (text put between them, a line's end replaced up to its
    /// '\r', a '\n' taken with what follows it); and the server never ends over a change it cannot place.</summary>
    private void Edits_that_make_and_unmake_line_breaks_only_roslyn_counts_or_fall_between_a_crlfs_halves_keep_the_server_in_step(MainWindow window)
    {
        string separator = ((char)0x2028).ToString();
        string paragraph = ((char)0x2029).ToString();
        string next = ((char)0x85).ToString();
        Open(window, "Mixed.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        List<string> ended = [];
        EventHandler<Words> onStopped = (_, why) => ended.Add(why.English);
        window.CSharpService!.Stopped += onStopped;
        try
        {
            Ui.Settle();
            int At(string text) => document.Text.Snapshot.ToString().IndexOf(text, StringComparison.Ordinal);
            void Edit(string what, params TextEdit[] edits)
            {
                long before = Passenger.Lsp.ServerLines.CharactersRead;
                document.Text.Edit(edits, editor.Selections, editor.Selections);
                TextSnapshot text = document.Text.Snapshot;
                Passenger.Lsp.ServerLines carried = Passenger.Lsp.ServerLines.Of(text);
                long read = Passenger.Lsp.ServerLines.CharactersRead - before;
                Assert.True(read < text.Length, $"{what}: {read} characters were read to find the server's lines, the whole file again");
                Passenger.Lsp.ServerLines fresh = Passenger.Lsp.ServerLines.Of(TextSnapshot.From(text.ToString()));
                Assert.True(fresh.LineCount == carried.LineCount,
                    $"{what}: the server's lines as they were carried are {carried.LineCount}, the file's are {fresh.LineCount}: every position sent from here on is off");
                for (int offset = 0; offset <= text.Length; offset++)
                {
                    Assert.True(carried.PositionOf(offset) == fresh.PositionOf(offset),
                        $"{what}: offset {offset} is at {carried.PositionOf(offset)} on the server's lines as they were carried, at {fresh.PositionOf(offset)} on the file's: every position sent from here on is off");
                }
                Ui.Hold(TimeSpan.FromMilliseconds(10), "a frame between edits, as keys come");
            }

            Edit("A lone carriage return put in", new TextEdit(At("one,"), 0, "\r"));
            Edit("A line feed given to it", new TextEdit(At("one,"), 0, "\n"));
            Edit("Text put between a CR and its LF, and more further on", new TextEdit(At("\r\ntwo,") + 1, 0, "y"), new TextEdit(At("three."), 0, "x"));
            Edit("The line feed taken from after a CR", new TextEdit(At("\r\none,") + 1, 1, string.Empty));
            Edit("Separators pasted", new TextEdit(At("Pasted:"), 0, $"a{paragraph}b\r\nc\rd{separator}"));
            Edit("A separator replaced", new TextEdit(At(separator + "\rone,"), 1, " "));
            Edit("Edits meeting at a break", new TextEdit(At("xthree."), 1, "\r"), new TextEdit(At("xthree.") + 1, 0, "\n"));
            Edit("Text ending in a CR put before a LF", new TextEdit(At("y\ntwo,") + 1, 0, "end\r"));
            Edit("A CR at the end of the text", new TextEdit(document.Text.Snapshot.Length, 0, "\r"));
            Random random = new(7);
            string[] pieces = ["\r", "\n", "\r\n", separator, paragraph, next, "a", "bc"];
            for (int batch = 0; batch < 150; batch++)
            {
                int from = At("/*") + 2;
                int to = At("*/");
                int[] cuts = [.. Enumerable.Range(0, random.Next(1, 4) * 2).Select(_ => random.Next(from, to + 1)).Order()];
                TextEdit[] edits = [.. Enumerable.Range(0, cuts.Length / 2).Select(i => new TextEdit(cuts[2 * i], random.Next(3) == 0 ? cuts[2 * i + 1] - cuts[2 * i] : 0,
                    string.Concat(Enumerable.Range(0, random.Next(0, 4)).Select(_ => pieces[random.Next(pieces.Length)]))))];
                Edit($"Random batch {batch + 1} ({string.Join("; ", edits.Select(e => $"{e.Start}+{e.Length} '{e.Text.Replace("\r", "\\r").Replace("\n", "\\n")}'"))})", edits);
            }
            Edit("Everything after the comment replaced", new TextEdit(At("*/") + 2, document.Text.Snapshot.Length - At("*/") - 2,
                "\n    public static int Value()\n    {\n        int total = 1;\n          return total;\n    }\n}\n"));

            Ui.PlaceAfter(editor, "int total = 1;");
            window.KeyTextInput(" int wrong = \"text\";");
            Ui.WaitFor(() => document.Markers.Any(m => m.Kind == MarkerKind.Error), "the squiggle under the error typed");
            // A server that ended (a change it could not place) is started again with the whole file, which hides a drift.
            Assert.True(ended.Count == 0, $"The language server ended as the edits went to it ({string.Join("; ", ended)}): a change "
                + "reached it where its copy of the file has no such place, and only a server started again with the whole file had the file's lines");
            TextSnapshot after = editor.Document.Snapshot;
            Marker error = Assert.Single(document.Markers, m => m.Kind == MarkerKind.Error);
            Assert.Equal("\"text\"", after.GetText(error.Range));
            int use = after.ToString().IndexOf("return total", StringComparison.Ordinal) + "return ".Length;
            Ui.WaitFor(() => document.Highlighter!.GetSpans(editor.Document.Snapshot, use, 1).Any(s => s.Start == use && s.Kind == TokenKind.Local),
                "the server's colour on the local's use");

            window.OpenFile(project.PathOf("Halves.cs"));
            Ui.Settle();
            OpenDocument halves = window.EditorArea.Active!;
            Assert.Equal("Halves.cs", halves.Name);
            int Within(string text) => halves.Text.Snapshot.ToString().IndexOf(text, StringComparison.Ordinal);
            void Change(TextEdit edit)
            {
                halves.Text.Edit([edit], editor.Selections, editor.Selections);
                Ui.Settle();
            }

            Change(new TextEdit(Within("one,\r\n") + "one,\r".Length, 0, "x"));
            Change(new TextEdit(Within("two,\r\n"), "two,\r".Length, "deux,\r"));
            Change(new TextEdit(Within("deux,\r\n") + "deux,\r".Length, "\nthree".Length, string.Empty));
            Assert.Contains("/* one,\rx\ndeux,\r. */\n", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);

            Ui.PlaceAfter(editor, "int total = 1;");
            window.KeyTextInput(" int wrong = \"text\";");
            Ui.WaitFor(() => halves.Markers.Any(m => m.Kind == MarkerKind.Error), "the squiggle under the error typed below the halves");
            Assert.True(ended.Count == 0, $"The language server ended as the changes went to it ({string.Join("; ", ended)}): one reached it "
                + "where its copy of the file has no such place");
            TextSnapshot changed = editor.Document.Snapshot;
            Marker[] errors = [.. halves.Markers.Where(m => m.Kind == MarkerKind.Error)];
            Assert.True(errors is [{ } only] && changed.GetText(only.Range) == "\"text\"",
                $"The errors are {string.Join("; ", errors.Select(e => $"'{changed.GetText(e.Range)}' at {e.Range.Start}: {e.Message}"))}, not one under the "
                + "string typed: the server's copy of the file is not the editor's");
            int below = changed.ToString().IndexOf("return total", StringComparison.Ordinal) + "return ".Length;
            Ui.WaitFor(() => halves.Highlighter!.GetSpans(editor.Document.Snapshot, below, 1).Any(s => s.Start == below && s.Kind == TokenKind.Local),
                "the server's colour on the local's use below the halves");
        }
        finally
        {
            window.CSharpService!.Stopped -= onStopped;
        }
    }

    /// <summary>A letter typed where Reformat Code's answer is about to delete a space, before the answer comes: the answer
    /// still lands, and deletes only the space it was made for, never the letter typed at its start.</summary>
    private void A_letter_typed_at_the_start_of_what_a_reformat_is_about_to_change_stays_once_the_reformat_lands(MainWindow window)
    {
        Open(window, "Program.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "int result");
        window.KeyTextInput(" ");
        Ui.Settle();
        Assert.Contains("int result  = Helper.Twice(2);", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);

        Assert.Null(window.Actions.Run(AppActions.Reformat)?.Shown);
        window.KeyTextInput("s");
        Ui.WaitFor(() => window.Status is "Reformatted" or "Already formatted" || window.Status?.Contains("not applied", StringComparison.Ordinal) == true,
            "the reformat's answer");
        string text = editor.Document.Snapshot.ToString();
        Assert.True(window.Status == "Reformatted" && text.Contains("int result s= Helper.Twice(2);", StringComparison.Ordinal),
            $"Once Reformat Code's answer came ({window.Status}), the line is not the letter typed with the space after it deleted:\n{text}");
    }

    /// <summary>Undo and Redo of a paste at a file's end, the platform's input method following the editor as a
    /// desktop's does: each changes the text and keeps its step for the other, and the language server holds the
    /// editor's text.</summary>
    private void Undo_and_redo_of_a_paste_at_a_files_end_keep_their_steps_and_the_servers_copy_with_an_input_method_following(MainWindow window)
    {
        Open(window, "Program.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument program = window.EditorArea.Active!;
        Ui.WaitFor(() => program.FoldRegions.Count > 0, "the file's folds");
        Ui.WaitFor(() => window.CSharpService?.For(program)?.Lsp is not null, "the server to have the file");
        editor.Focus();
        // Asked of the focused control by Avalonia on a platform with an input method (macOS's, Windows'), as headless has none.
        Avalonia.Input.TextInput.TextInputMethodClientRequestedEventArgs asked = new() { RoutedEvent = Avalonia.Input.InputElement.TextInputMethodClientRequestedEvent };
        editor.RaiseEvent(asked);
        Avalonia.Input.TextInput.TextInputMethodClient client = asked.Client ?? throw new InvalidOperationException("The editor gave no input method client");
        List<string> told = [];
        EventHandler onSurrounding = (_, _) => told.Add(client.SurroundingText);
        EventHandler onSelection = (_, _) => told.Add($"{client.Selection.Start}:{client.Selection.End}");
        client.SurroundingTextChanged += onSurrounding;
        client.SelectionChanged += onSelection;
        try
        {
            // Pasted at the end, its caret is past where the text ends once it is undone.
            string before = editor.Document.Snapshot.ToString();
            editor.Selections = SelectionSet.Single(before.Length);
            Task copied = window.Clipboard!.SetTextAsync("\nstatic class Pasted { }");
            Ui.WaitFor(() => copied.IsCompleted, "the clipboard to take the text");
            Ui.Press(window, Ui.Shortcut(EditorActions.Paste));
            string pasted = editor.Document.Snapshot.ToString();
            string pastedLine = pasted[(pasted.LastIndexOf('\n') + 1)..];
            Assert.Contains("static class Pasted { }", pastedLine, StringComparison.Ordinal);

            told.Clear();
            Ui.Run(window, EditorActions.Undo);
            Assert.Equal(before, editor.Document.Snapshot.ToString());
            Assert.True(editor.Document.CanRedo, "Undo of the paste left nothing to redo: its step was lost");
            Assert.Equal(before.Length, editor.Selections.Primary.Caret);
            Assert.True(told.Contains(string.Empty), $"The input method was not told the caret's line, empty at the end, once the paste was undone: [{string.Join(" | ", told)}]");
            ServerHolds(window, program, "the paste undone");

            told.Clear();
            Ui.Run(window, EditorActions.Redo);
            Assert.Equal(pasted, editor.Document.Snapshot.ToString());
            Assert.True(editor.Document.CanUndo, "Redo of the paste left nothing to undo: its step was lost");
            Assert.True(told.Contains(pastedLine), $"The input method was not told the caret's line, the pasted one, once the paste was redone: [{string.Join(" | ", told)}]");
            ServerHolds(window, program, "the paste redone");
        }
        finally
        {
            client.SurroundingTextChanged -= onSurrounding;
            client.SelectionChanged -= onSelection;
        }
    }

    /// <summary>Waits for the language server's copy of an open file to be the editor's text.</summary>
    private static void ServerHolds(MainWindow window, OpenDocument document, string after)
    {
        string expected = Passenger.Roslyn.Extension.TextHash.Of(document.Text.Snapshot.ToString());
        Task<IReadOnlyList<Passenger.Roslyn.Extension.TextHeld>>? asking = null;
        Ui.WaitFor(() =>
        {
            if (asking is { IsCompletedSuccessfully: true } done && done.Result is [{ Hash: { } hash }] && hash == expected)
            {
                return true;
            }
            if (asking is null || asking.IsCompleted)
            {
                asking = window.CSharpService!.For(document)!.Lsp!.HeldTextsAsync([document.Path]);
            }
            return false;
        }, $"the language server to hold the editor's text after {after}");
    }

    private void A_line_typed_while_a_rename_is_out_still_leaves_the_new_name_on_the_symbol(MainWindow window)
    {
        Open(window, "Program.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "Helper.Tw");
        Ui.Run(window, AppActions.Rename);
        window.KeyTextInput("Double");
        Ui.Settle();
        window.KeyPress(Avalonia.Input.Key.Enter, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.None, null);
        editor.ApplyEdits([new TextEdit(0, 0, "// typed meanwhile\n")]);
        Ui.Settle();
        string text = editor.Document.Snapshot.ToString();
        Assert.StartsWith("// typed meanwhile\nclass Program", text, StringComparison.Ordinal);
        Assert.Contains("int result = Helper.Double(2);", text, StringComparison.Ordinal);
    }

    private void Rename_offers_names_filters_them_and_commits_the_editable_name(MainWindow window)
    {
        Open(window, "RenameOffers.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        string original = editor.Document.Snapshot.ToString();

        string[] Suggestions() => [.. window.GetVisualDescendants().OfType<ListBoxItem>()
            .Where(item => item.IsEffectivelyVisible && item.Content is string)
            .Where(item => item.FindAncestorOfType<Passenger.App.CSharp.RenameBox>() is not null)
            .Select(item => (string)item.Content!)];

        void RenameAt(string after, string first)
        {
            Ui.PlaceAfter(editor, after);
            Ui.Run(window, AppActions.Rename);
            Ui.WaitFor(() => Suggestions().FirstOrDefault() == first, () => $"Rename to offer {first}, where it offered [{string.Join(", ", Suggestions())}]");
        }

        void AssertOffers(string after, params string[] candidates)
        {
            RenameAt(after, candidates[0]);
            Assert.Equal(candidates, Suggestions());
            Ui.Press(window, "ESCAPE");
        }

        // On a keyword there is nothing to rename: no box opens, and the status bar says why.
        foreach (string keyword in (string[])["List<int", "var"])
        {
            Ui.PlaceAfter(editor, keyword);
            Ui.Run(window, AppActions.Rename);
            Assert.True(window.Assist.Renaming is null && window.Status == App.CSharp.AssistWords.CannotBeRenamed.Shown,
                $"Rename after \"{keyword}\" opened a box on \"{window.Assist.Renaming}\", the status bar saying \"{window.Status}\"");
        }

        string[] fromInitializer = ["pendingOrders", "orders", "pendingOrderArray", "orderArray"];
        // The first question for the names is cancelled, as the server cancels one a change it took in made stale; they still come.
        Task cancelled = window.CSharpService!.Session!.Server.HoldNextAnswer(Passenger.Lsp.LspMethods.DispatchDocumentExtensionMessage, AsksNames,
            Task.FromCanceled(new CancellationToken(canceled: true)));
        RenameAt("var draft", "pendingOrders");
        Assert.True(cancelled.IsCompleted, "No question for Rename's names was cancelled, so the step no longer holds the box to asking again");
        Assert.Equal(fromInitializer, Suggestions());
        window.KeyTextInput("ord");
        Ui.WaitFor(() => Suggestions() is ["orders", "orderArray", "pendingOrders", "pendingOrderArray"],
            "the names ord matches, those it begins first, as completion narrows its names");
        Assert.Equal("ord", window.Assist.Renaming);
        Ui.Press(window, "DOWN");
        Assert.Equal("orders", window.Assist.Renaming);
        Assert.Equal(original, editor.Document.Snapshot.ToString());
        window.KeyTextInput("ToReview");
        Ui.WaitFor(() => Suggestions().Length == 0, "the list to hide for a custom name");
        Assert.Equal("ordersToReview", window.Assist.Renaming);
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("return ordersToReview.Length;", StringComparison.Ordinal), "Rename to use the edited name");
        Assert.Contains("var ordersToReview =", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);
        Ui.Run(window, EditorActions.Undo);
        Assert.Equal(original, editor.Document.Snapshot.ToString());

        RenameAt("return draft", "pendingOrders");
        Assert.Equal(fromInitializer, Suggestions());
        // The name the box opened on, typed back, offers every name, as when the box's word of it comes after the names.
        Ui.Press(window, "END");
        window.KeyTextInput("s");
        Ui.WaitFor(() => Suggestions().Length == 0, "the list to hide for drafts, which no name offered matches");
        Ui.Press(window, "BACK_SPACE");
        Ui.WaitFor(() => Suggestions().SequenceEqual(fromInitializer), () => $"every name offered again for draft, where it offered [{string.Join(", ", Suggestions())}]");
        Ui.Click(OfferedRow(window, "pendingOrders"));
        Assert.Equal("pendingOrders", window.Assist.Renaming);
        Assert.Equal(original, editor.Document.Snapshot.ToString());
        Assert.IsType<TextBox>(window.FocusManager?.GetFocusedElement());
        Ui.Press(window, "ESCAPE");
        Assert.Null(window.Assist.Renaming);
        Assert.Equal(original, editor.Document.Snapshot.ToString());

        AssertOffers("var other", "pendingOrders", "pendingOrderArray", "orderArray");
        AssertOffers("void With(Order target", "order");
        AssertOffers("IEnumerable<Order> sequence", "orders");
        AssertOffers("Order Item", "Order");
        AssertOffers("CustomerOrderRepository service", "customerOrderRepository", "orderRepository", "repository");
        AssertOffers("IRepository<CustomerOrder> storage", "customerOrderRepository", "orderRepository", "repository");
        AssertOffers("List<CustomerOrder> buffer", "customerOrders", "orders", "customerOrderList", "orderList");
        AssertOffers("List<int> counts", "numbers", "numberList");
        AssertOffers("IReadOnlyDictionary<CustomerId, CustomerOrder> table",
            "customerOrdersByCustomerId", "customerOrdersById", "customerOrderMap", "orderMap", "customerOrders", "orders");

        const string First = "pendingInventoryAdjustmentRequests";
        const string Last = "inventoryAdjustmentRequestList";
        RenameAt("var overflow", First);
        Assert.Equal([First, "inventoryAdjustmentRequests", "adjustmentRequests", "requests", "pendingInventoryAdjustmentRequestList", Last], Suggestions());
        window.KeyTextInput("requestL");
        Ui.WaitFor(() => Suggestions() is ["requestList", ..], "a name requestL begins, outside the first six, to come first");
        Ui.Press(window, "ESCAPE");

        window.OpenFile(project.PathOf("RenameReader.cs"));
        Ui.Settle();
        AssertOffers("RenameOffers.stash", "s_order");

        window.OpenFile(project.PathOf("RenameOffers.cs"));
        window.Width = MainWindow.SmallestWidth;
        window.Height = 600;
        window.ShowToolWindow(ToolWindowIds.Problems);
        Ui.Settle();
        editor.Focus();
        RenameAt("var overflow", First);
        ScrollViewer scroll = OfferedRow(window, First).FindAncestorOfType<ScrollViewer>()!;
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height, "The six candidates should scroll in the shortened editor");
        Ui.Press(window, "UP");
        Assert.Equal(Last, window.Assist.Renaming);
        Ui.WaitFor(() => scroll.Offset.Y > 0, "the last candidate to scroll into view");

        window.Height = MainWindow.SmallestHeight;
        Ui.Settle();
        Ui.Press(window, "ESCAPE");
        RenameAt("var overflow", First);
        Ui.Click(OfferedRow(window, First));
        Assert.Equal(First, window.Assist.Renaming);
        Ui.Press(window, "ESCAPE");
    }

    /// <summary>How Passenger's extension is asked for the names Rename offers.</summary>
    private static bool AsksNames(object parameters) =>
        parameters is Passenger.Lsp.RoslynExtension.DispatchExtensionMessageParams { MessageName: Passenger.Roslyn.Extension.Handlers.RenameSuggestions };

    private void Opening_the_open_folder_again_through_mcp_keeps_the_open_files_language_server(MainWindow window)
    {
        Open(window, "Program.cs");
        Passenger.App.Workspace.OpenDocument program = window.EditorArea.Active!;
        Passenger.App.CSharp.CSharpService server = window.CSharpService!;
        Passenger.App.Mcp.PassengerTools tools = new(window);

        // Agents open the workspace first, often the one already open.
        Task<Passenger.App.Mcp.Workspace> opened = tools.Open(Path.GetDirectoryName(project.PathOf("Program.cs"))!);
        Ui.WaitFor(() => opened.IsCompleted, "the open", TimeSpan.FromSeconds(10));
        Assert.Same(server, window.CSharpService);
        Assert.NotNull(server.For(program));
        Task<object> found = tools.Diagnostics("Program.cs");
        Ui.WaitFor(() => found.IsCompleted, "the diagnostics of the file open before", TimeSpan.FromSeconds(15));
        Assert.True(found.IsCompletedSuccessfully, found.Exception?.Message);
    }

    /// <summary>The server counts a line at each break in Separators.cs's and Separated.cs's comments that the editor does
    /// not, so a place it names is read in the file's own text, a file not open as it is on disk: Go to Symbol's rows, Go to
    /// Declaration and Implementation, what an agent asks of the code (an outline's code metrics too), and the lines an agent's
    /// refactoring changed.</summary>
    private void Go_to_symbol_declaration_implementation_and_a_refactorings_changed_lines_are_the_editors_below_line_breaks_only_roslyn_counts(MainWindow window)
    {
        Open(window, "Separated.cs");
        Ui.Run(window, AppActions.GoToSymbol);
        SymbolPopup popup = Assert.IsType<SymbolPopup>(window.Popup);
        window.KeyTextInput("Separated");
        Ui.WaitFor(() => popup.IsSettled && popup.Rows.Any(r => r.Name == "SecondSeparated"), "the server's symbols for what was typed");
        Assert.Equal("Separated.cs:7", popup.Rows.First(r => r.Name == "FirstSeparated").Where?.English);
        Assert.Equal("Separated.cs:12", popup.Rows.First(r => r.Name == "SecondSeparated").Where?.English);
        Ui.Press(window, "ESCAPE");
        Ui.Run(window, AppActions.GoToSymbol);
        popup = Assert.IsType<SymbolPopup>(window.Popup);
        window.KeyTextInput("Value");
        Ui.WaitFor(() => popup.IsSettled && popup.Rows.Any(r => r.Where?.English.StartsWith("Separators.cs", StringComparison.Ordinal) == true), "the closed file's Value");
        Assert.Equal("Separators.cs:4", popup.Rows.First(r => r.Where?.English.StartsWith("Separators.cs", StringComparison.Ordinal) == true).Where?.English);
        Assert.Null(popup.SaidUnder);
        Ui.Press(window, "ESCAPE");

        CodeEditor editor = window.EditorArea.CodeEditor;
        // An indexer, by this[ as C# writes it (#3802).
        string unindexed = editor.Document.Snapshot.ToString();
        editor.ApplyEdits([new TextEdit(unindexed.IndexOf("    public int Value() => 1;", StringComparison.Ordinal), 0, "    public int this[string key] => 1;\n")]);
        Ui.Settle();
        Ui.Run(window, AppActions.GoToSymbol);
        popup = Assert.IsType<SymbolPopup>(window.Popup);
        window.KeyTextInput("this[");
        Ui.WaitFor(() => popup.IsSettled && popup.Rows.Any(r => r.Name.StartsWith("this[string", StringComparison.Ordinal)), () => $"FirstSeparated's indexer, where {string.Join(", ", popup.Rows.Select(r => r.Name))} is listed ({popup.Said})");
        Ui.Press(window, "ESCAPE");
        Ui.Run(window, EditorActions.Undo);
        Assert.Equal(unindexed, editor.Document.Snapshot.ToString());
        Ui.PlaceAfter(editor, "=> Separators.Va");
        Ui.Run(window, AppActions.GoToDeclaration);
        Ui.Settle();
        Assert.Equal("Separators.cs", window.EditorArea.Active?.Name);
        Assert.True(editor.CaretPosition == new TextPosition(3, 22),
            $"Go to Declaration landed on line {editor.CaretPosition.Line + 1} ('{editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line)}'), not on Value's name on line 4");

        window.OpenFile(project.PathOf("Separated.cs"));
        Ui.Settle();
        Ui.PlaceAfter(editor, "    int Val");
        Ui.Run(window, AppActions.GoToImplementation);
        Ui.WaitFor(() => window.Assist.Offered.Count == 2, "the two implementations to choose from");
        Assert.Equal(["Separated.cs:14", "Separated.cs:9"], window.Assist.Offered.Order(StringComparer.Ordinal));
        Assert.Contains("public int Value() => 1;", window.Assist.OfferedDetails);
        int second = window.Assist.Offered.ToList().IndexOf("Separated.cs:14");
        for (int i = 0; i < second; i++)
        {
            Ui.Press(window, "DOWN");
        }
        Ui.Press(window, "ENTER");
        Ui.Settle();
        Assert.Equal("    public int |Value() => Separators.Value();", XamlTests.CaretLine(editor));

        Passenger.App.Mcp.PassengerTools tools = new(window);
        Passenger.App.Mcp.Place declared = Assert.Single(Await(tools.Definition("Separated.cs", 14, 39), "the declaration an agent asks for"));
        Assert.Equal(("Separators.cs", 4, 23, "public static int Value()"), (declared.Path, declared.Line, declared.Column, declared.Text));
        Assert.Contains("14:38 public int Value() => Separators.Value();",
            Assert.Single(Assert.IsType<Passenger.App.Mcp.UsagesFound>(Await(tools.CodeUsages("Separators.cs", 4, 23), "the usages an agent asks for")).Files, f => f.Path == "Separated.cs").Places!);
        ModelContextProtocol.Protocol.CallToolResult symbols = Await(tools.FindSymbol("FirstSeparated"), "the symbol an agent looks for");
        Assert.Contains(System.Text.Json.JsonDocument.Parse(((ModelContextProtocol.Protocol.TextContentBlock)symbols.Content[0]).Text).RootElement.EnumerateArray(),
            s => s.GetProperty("line").GetInt32() == 7);
        Assert.Contains("FirstSeparated (class, line 7)", Await(tools.Outline("Separated.cs"), "the outline an agent asks for"), StringComparison.Ordinal);
        // Its code metrics, asked with it, stand on the editor's lines too.
        string[] measured = Await(tools.Outline("Separated.cs", metrics: true), "the outline an agent asks for with its code metrics").Split('\n');
        Assert.True(measured.Any(l => System.Text.RegularExpressions.Regex.IsMatch(l, @"^FirstSeparated \(class, line 7; maintainability \d+, complexity \d+, inheritance \d+, coupling \d+, \d+ source lines, \d+ executable\)$"))
            && measured.Count(l => l.Contains("(method, line ", StringComparison.Ordinal) && l.Contains("; maintainability ", StringComparison.Ordinal)) == 3,
            $"The outline with metrics had none on FirstSeparated's line or the three Value methods':\n{string.Join('\n', measured)}");

        // A parameter added to Separators.Value: its declaration on the editor's line 4, its call in Separated.cs on 14.
        System.Text.Json.JsonElement options = System.Text.Json.JsonDocument.Parse("{\"parameters\": [{\"type\": \"int\", \"name\": \"extra\", \"callValue\": \"0\"}]}").RootElement;
        Passenger.App.Mcp.RefactorAnswer changed = Await(tools.Refactor("change_signature", "Separators.cs", 4, 23, options: options), "the agent's Change Signature");
        Assert.Equal(["Separated.cs changed on 14", "Separators.cs changed on 4"],
            changed.Files.Select(f => $"{f.Path} {f.Change} on {string.Join(", ", f.Lines)}").Order(StringComparer.Ordinal));
        Assert.Contains("public int Value() => Separators.Value(0);", File.ReadAllText(project.PathOf("Separated.cs")), StringComparison.Ordinal);
    }

    /// <summary>Go to Declaration opens the other file at the method, and Forward after Back goes there again when the caret
    /// moved in between; Back lands on the call it left after a line is added above it; Go to Declaration on a library type
    /// opens its decompiled source, read-only, a framework type's from the runtime's own assembly though the project is
    /// restored, its cards documented as the reference pack documents what it calls and what it declares, from which Go to
    /// Declaration goes on to the next library type's, and Find Usages of the type lists the project's own uses of it.</summary>
    private void Go_to_declaration_back_and_forward_land_where_the_code_is_and_a_library_type_opens_its_decompiled_source_read_only(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "Helper.Tw");
        Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
        Ui.Settle();
        Assert.Equal("Helper.cs", window.EditorArea.Active?.Name);
        Assert.Equal(2, editor.CaretPosition.Line);
        TextPosition definition = editor.CaretPosition;

        Ui.Press(window, Ui.Shortcut(AppActions.Back));
        Assert.Equal("Program.cs", window.EditorArea.Active?.Name);
        Ui.Press(window, "RIGHT");
        Ui.Press(window, "DOWN");
        Ui.Press(window, Ui.Shortcut(AppActions.Forward));

        Assert.True(window.EditorArea.Active?.Name == "Helper.cs", "a caret moved after Back lost Forward's way to the definition");
        Assert.Equal(definition, editor.CaretPosition);

        window.OpenFile(project.PathOf("Area.cs"));
        Ui.Settle();
        Ui.PlaceAfter(editor, "=> O");
        TextPosition call = editor.CaretPosition;
        Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
        Ui.Settle();
        Assert.True(editor.CaretPosition.Line < call.Line, "go to declaration never reached Of, above its call");

        Ui.Press(window, "END");
        Ui.Press(window, "ENTER");
        Ui.Press(window, Ui.Shortcut(AppActions.Back));

        Assert.Equal("    public static int Room() => Of(3, 4);", editor.Document.Snapshot.GetLineText(call.Line + 1));
        Assert.True(new TextPosition(call.Line + 1, call.Column) == editor.CaretPosition,
            $"Back landed at {editor.CaretPosition}, not on the call it left, which a line added above moved to {new TextPosition(call.Line + 1, call.Column)}");

        window.OpenFile(project.PathOf("Program.cs"));
        Ui.Settle();
        Passenger.App.Workspace.OpenDocument decompiled = Decompiled(window, "        in");
        Assert.Equal("Int32.cs", decompiled.Name);
        // Off Windows, in the server's own temporary folder, among those of the person's own.
        if (Passenger.Lsp.RoslynServerFolder.TemporariesNamed(Passenger.App.CSharp.CSharpService.ServerCache) is { } own)
        {
            Assert.True(PathNames.IsUnder(decompiled.Path, PathNames.Canonical(own)), $"The language server wrote {decompiled.Path}, outside the temporary folders of the person's own its servers are given, {own}");
        }
        Assert.Contains("struct Int32", decompiled.Text.Snapshot.GetLineText(editor.CaretPosition.Line), StringComparison.Ordinal);
        // The restored project's from the runtime's own assembly, with its bodies, never the reference pack's signatures.
        string code = decompiled.Text.Snapshot.ToString();
        Assert.True(code.Contains("System.Private.CoreLib", StringComparison.Ordinal) && code.Contains("m_value", StringComparison.Ordinal),
            $"Go to Declaration on int in the restored project opened {decompiled.Path}, not Int32's code from the runtime's own assembly: {code[..Math.Min(code.Length, 300)]}");
        // Documented by the reference pack, though the runtime's own assembly ships no documentation.
        foreach ((string after, string documented) in new[]
        {
            ("return Math.BigM", "Produces the full product of two 32-bit numbers."),
            ("public static int Pars", "Converts the string representation of a number to its 32-bit signed integer equivalent."),
        })
        {
            Ui.PlaceAfter(editor, after);
            Ui.Run(window, AppActions.QuickDocumentation);
            Ui.WaitFor(() => window.Assist.HoverText is not null, $"the card after {after} in Int32's code");
            Assert.True(window.Assist.HoverText!.Contains(documented, StringComparison.Ordinal),
                $"The card after {after} in Int32's code from the runtime's own assembly says {window.Assist.HoverText}, not the reference pack's \"{documented}\"");
            Ui.Press(window, "ESCAPE");
            Ui.WaitFor(() => window.Assist.HoverText is null, "the card to close");
        }

        string before = decompiled.Text.Snapshot.ToString();
        window.KeyTextInput("x");
        Ui.Settle();
        Assert.Equal(before, decompiled.Text.Snapshot.ToString());
        Assert.True(editor.IsReadOnly);

        // From inside the decompiled code as from the person's own.
        Ui.PlaceAfter(editor, "public TypeCo");
        Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
        Ui.WaitFor(() => window.EditorArea.Active is { Name: "TypeCode.cs", IsDecompiled: true },
            () => $"Go to Declaration from Int32's decompiled source to open TypeCode's, where the window shows {window.EditorArea.Active?.Path}, saying {window.Status}");
        Assert.Contains("enum TypeCode", editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line), StringComparison.Ordinal);
        Ui.Press(window, Ui.Shortcut(AppActions.Back));
        Assert.Equal("Int32.cs", window.EditorArea.Active?.Name);
        Ui.PlaceAfter(editor, "struct In");
        Ui.FindUsagesAtCaret(window);
        string program = PathNames.Canonical(project.PathOf("Program.cs"));
        Ui.WaitFor(() => window.Find.Rows.Any(r => r.Usage?.Path == program),
            () => $"Find Usages of Int32 in its decompiled source to list Program.cs's int, where it lists {string.Join(", ", window.Find.Rows.Select(r => r.Usage?.Path).OfType<string>().Distinct().Select(p => Path.GetFileName(p)))}, saying {window.Status}");
    }

    /// <summary>On a library type's decompiled source, every action of the Code and Refactor menus that would change the file
    /// greys saying it is read-only (another language's files' saying that instead), those that only fold it, find its
    /// clones, inspect or measure the solution or act on the language server stay enabled, as do Go to Declaration and Find
    /// Usages, and Create Fake, which writes a test project's file, greys only for its own reasons; Code Cleanup's and
    /// Rename's keys there say so and change nothing.</summary>
    private void Every_action_of_the_code_and_refactor_menus_that_would_change_a_decompiled_file_greys_saying_it_is_read_only(MainWindow window)
    {
        Passenger.App.Workspace.OpenDocument decompiled = Decompiled(window, "        in");
        string before = decompiled.Text.Snapshot.ToString();
        string readOnly = $"{decompiled.Name} is read-only";
        HashSet<string> reading = [EditorActions.Unfold, EditorActions.UnfoldAll, EditorActions.Fold, EditorActions.FoldToDefinitions, EditorActions.FoldAll,
            EditorActions.UnfoldDocComments, EditorActions.FoldDocComments, EditorActions.ToggleFold, EditorActions.UnfoldRecursively, EditorActions.FoldRecursively,
            .. EditorActions.UnfoldToLevels, .. EditorActions.UnfoldAllToLevels, AppActions.ToggleSolutionAnalysis, AppActions.RestartCSharpServer,
            AppActions.FindClones, AppActions.FindClonesOfSelection, AppActions.RunInspectionByName, AppActions.CalculateCodeMetrics];
        HashSet<string> elsewhere = [AppActions.CreateFake];
        HashSet<string> otherLanguage = [AppActions.OrderScriptParts, AppActions.ExtractResource, AppActions.ExtractStyle];

        ActionContext context = window.Actions.Context();
        List<string> offered = [];
        List<string> greyed = [];
        foreach (string id in MainMenu.Build(window.Actions.All).Where(m => m.Title is "Code" or "Refactor").SelectMany(ActionsIn))
        {
            string? why = window.Actions.WhyNot(id, context)?.Shown;
            if (reading.Contains(id) ? why is not null : otherLanguage.Contains(id) ? why is null : elsewhere.Contains(id) ? why == readOnly : why != readOnly)
            {
                (reading.Contains(id) ? greyed : offered).Add($"{id} ({why ?? "enabled"})");
            }
        }
        foreach (string id in new[] { AppActions.GoToDeclaration, AppActions.FindUsages })
        {
            if (window.Actions.WhyNot(id, context)?.Shown is { } why)
            {
                greyed.Add($"{id} ({why})");
            }
        }
        Assert.True(offered.Count == 0, $"On the decompiled {decompiled.Name}, which nothing can change, these are offered or greyed for another reason: {string.Join(", ", offered)}");
        Assert.True(greyed.Count == 0, $"On the decompiled {decompiled.Name}, these only read it but are greyed: {string.Join(", ", greyed)}");

        LiveText status = window.GetVisualDescendants().OfType<LiveText>().Single(t => t.Name == "StatusText");
        foreach (string id in new[] { AppActions.CodeCleanup, AppActions.Rename })
        {
            // Each key's own word, never the one before it.
            status.Text = null;
            Ui.Run(window, id);
            Assert.True(window.Status == readOnly, $"{id}'s keys on the decompiled {decompiled.Name} said {window.Status}, not that it is read-only");
            Assert.Equal(before, decompiled.Text.Snapshot.ToString());
        }

        static IEnumerable<string> ActionsIn(MenuEntry menu) => menu.Action is { } id ? [id] : (menu.Items ?? []).SelectMany(ActionsIn);
    }

    /// <summary>A library type's decompiled source, which nobody can put right, is marked with no problem, and Problems lists
    /// none of it, in the File tab with it shown nor the Solution tab with solution-wide analysis on: held by the server that
    /// wrote it, and opened again in one that never did, as Restart C# Language Server or the next start's tabs open it,
    /// where the server reads it as a file of no project and its own rules find much to suggest (#3049). Its signposts ask
    /// the server to count nothing (#3375), and the server restarted takes its own temporary folder with it (#3376).</summary>
    private void A_library_types_decompiled_source_is_marked_with_no_problem_and_problems_lists_none_of_it(MainWindow window)
    {
        Open(window, "Program.cs");
        ProblemsTests.AnalyseSolution(window);
        Task counted = window.CSharpService!.Session!.Server.HoldNext(Passenger.Lsp.LspMethods.DispatchDocumentExtensionMessage,
            parameters => parameters is Passenger.Lsp.RoslynExtension.DispatchExtensionMessageParams { MessageName: Passenger.Roslyn.Extension.Handlers.Signposts } message
                && Passenger.Lsp.MetadataAsSource.HoldsDocument(message.TextDocument.Uri), Task.CompletedTask);
        OpenDocument decompiled = Decompiled(window, "        in");
        Ui.Settle();
        Assert.False(counted.IsCompleted, $"The signposts of {decompiled.Name}, a library's code no project compiles, asked the language server for their counts, which it refuses");
        // Off Windows each server has a temporary folder of its own, where it wrote the code.
        string? written = Passenger.Lsp.RoslynServerFolder.TemporariesNamed(Passenger.App.CSharp.CSharpService.ServerCache) is { } own
            && PathNames.Relative(decompiled.Path, PathNames.Canonical(own))?.Split('/') is [var first, _, ..] ? Path.Combine(PathNames.Canonical(own), first) : null;
        ProblemsModel problems = window.BottomPanel.Problems;
        foreach (string server in new[] { "the server that wrote it", "a server that never did" })
        {
            if (server != "the server that wrote it")
            {
                Assert.True(window.Perform(AppActions.RestartCSharpServer), $"Restart C# Language Server did not run: {window.Status}");
                if (written is not null)
                {
                    Ui.WaitFor(() => !Directory.Exists(written), () => $"the temporary folder of the language server restarted, {written}, to go with it");
                }
            }
            Ui.WaitFor(() => window.CSharpService is { IsReady: true } && window.CSharpService.For(decompiled)?.Lsp is not null,
                () => $"{server} to hold {decompiled.Name}, saying {window.Status}", TimeSpan.FromMinutes(2));
            Ui.Await(window.CSharpService!.For(decompiled)!.RefreshDiagnosticsAsync(), $"{decompiled.Name}'s diagnostics");
            Ui.WaitFor(() => window.CSharpService is { IsAnalysing: false } && problems.SolutionProblems is not null, "the solution's analysis to end");
            Marker[] marked = [.. decompiled.Markers.Where(m => m.Kind is MarkerKind.Error or MarkerKind.Warning or MarkerKind.Info)];
            Passenger.App.Run.Problem[] listed = [.. (problems.SolutionProblems ?? []).Where(p => p.Path is { } at && PathNames.Same(at, decompiled.Path))];
            Assert.True(marked.Length == 0 && problems.FileProblems.Count == 0 && listed.Length == 0,
                $"{decompiled.Name}, a library's code nobody can put right, in {server} is marked with {marked.Length} problems "
                + $"({string.Join("; ", marked.Take(3).Select(m => $"{m.Code} {m.Said}"))}), the File tab lists {problems.FileProblems.Count} and the Solution tab {listed.Length}");
        }
    }

    /// <summary>A library type's source the language server decompiled for one window stays where it was written, and Go
    /// to Declaration there opens it again, after another window's server, a program of its own, decompiles one too.</summary>
    private void A_library_types_source_decompiled_for_one_window_stays_as_another_windows_server_decompiles_one(MainWindow window)
    {
        Open(window, "Program.cs");
        string written = Decompiled(window, "        in").Path;
        string other = TestFolders.Create("assist-beside-");
        File.WriteAllText(Path.Combine(other, "Beside.csproj"), TestProjects.Console());
        File.WriteAllText(Path.Combine(other, "Program.cs"), "class Program\n{\n    static void Main()\n    {\n        string text = \"\";\n    }\n}\n");
        Restore.Run(other);
        MainWindow beside = Ui.OpenFolder(other);
        try
        {
            beside.OpenFile("Program.cs");
            Ui.WaitFor(() => beside.CSharpService is { IsReady: true }, () => $"the other window's language server to load its project ({beside.CSharpService?.State})", TimeSpan.FromMinutes(3));
            string besides = Decompiled(beside, "        str").Path;
            Assert.True(File.Exists(written), $"{written}, the source of Int32 the first window's server decompiled, was deleted as the other window's server decompiled {besides}");
        }
        finally
        {
            beside.Close();
        }
        Passenger.App.Workspace.OpenDocument shown = window.EditorArea.Active!;
        Assert.True(window.EditorArea.CloseTab(window.EditorArea.Groups.First(g => g.Has(shown)), shown), $"{shown.Name}'s tab did not close");
        window.OpenFile(project.PathOf("Program.cs"));
        Ui.Settle();
        Assert.Equal(written, Decompiled(window, "        in").Path);
    }

    /// <summary>Go to Declaration from the first keyword after <paramref name="before"/> in the file shown, a library type
    /// the language server decompiles, and the file it opens once the editor shows it.</summary>
    private static Passenger.App.Workspace.OpenDocument Decompiled(MainWindow window, string before)
    {
        Ui.PlaceAfter(window.EditorArea.CodeEditor, before);
        Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
        Ui.WaitFor(() => window.EditorArea.Active?.IsDecompiled == true,
            () => $"the decompiled source to open: the window shows {window.EditorArea.Active?.Path}, saying {window.Status}, C# {window.CSharpService?.State}{Ui.IdeLogTail()}{Ui.ServerLogTail()}");
        return window.EditorArea.Active!;
    }

    private void Code_cleanup_removes_unused_usings_sorts_the_rest_and_reformats(MainWindow window)
    {
        Open(window, "Messy.cs");
        Passenger.App.Workspace.OpenDocument messy = window.EditorArea.Active!;
        Ui.WaitFor(() => window.CSharpService!.For(messy)!.Diagnostics.Any(d => d.Code?.ToString() == "IDE0005"), "the unused using to be found");
        Ui.Run(window, AppActions.CodeCleanup);
        Ui.WaitFor(() => window.Status?.StartsWith("Code cleanup", StringComparison.Ordinal) == true, "the cleanup to finish");
        string text = messy.Text.Snapshot.ToString();
        Assert.StartsWith("using System;\nusing System.Collections.Generic;\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("System.Text", text, StringComparison.Ordinal);
        Assert.Contains("\n        List<string> names = [];\n", text, StringComparison.Ordinal);
        Assert.Contains("\n        return names.Count;\n", text, StringComparison.Ordinal);
    }

    /// <summary>Refactor This lists only the refactorings at the selection, the server's Extract method as Passenger's own
    /// Extract Method; Extract Method asks for each new method's name at
    /// once, its rename box at the call offering the method just made, not the one before; and lines selected down to the
    /// next statement leave that statement on its own line.</summary>
    private void Extract_method_asks_each_new_methods_name_and_keeps_the_next_statement_on_its_line_and_refactor_this_lists_only_what_fits(MainWindow window)
    {
        Open(window, "Loop.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        string text = editor.Document.Snapshot.ToString();
        int from = text.IndexOf("for (", StringComparison.Ordinal);
        int to = text.IndexOf("        }\n        return", StringComparison.Ordinal) + "        }".Length;
        editor.Selections = SelectionSet.Single(new Selection(from, to));
        Ui.Run(window, AppActions.RefactorThis);
        Ui.WaitFor(() => window.Assist.Offered.Count > 0, "the refactorings");
        IReadOnlyList<string> offered = window.Assist.Offered;
        Assert.True(offered.Contains("Extract Method…") && !offered.Contains("Extract method"),
            $"Refactor This lists the server's Extract method other than as Extract Method…, which names the method it makes: {string.Join("; ", offered)}");
        Assert.DoesNotContain(offered, t => t.StartsWith("Suppress", StringComparison.Ordinal));
        Ui.Press(window, "ESCAPE");

        editor.Selections = SelectionSet.Single(new Selection(from, to));
        int version = editor.Document.Version;
        Ui.Run(window, AppActions.ExtractMethod);
        Ui.WaitFor(() => editor.Document.Version != version, "the loop to be extracted");
        Ui.Settle();
        string first = window.Assist.Renaming ?? throw new Xunit.Sdk.XunitException("No rename was offered for the method the loop became");
        string extracted = editor.Document.Snapshot.ToString();
        Assert.True(extracted.Contains($"total = {first}(total);", StringComparison.Ordinal), $"The rename offered {first}, not the method the loop became:\n{extracted}");
        // The suggested name is kept, so the method extracted next needs another.
        Ui.Press(window, "ESCAPE");

        int product = extracted.IndexOf("i * 2", StringComparison.Ordinal);
        editor.Selections = SelectionSet.Single(new Selection(product, product + "i * 2".Length));
        version = editor.Document.Version;
        Ui.Run(window, AppActions.ExtractMethod);
        Ui.WaitFor(() => editor.Document.Version != version, "the product to be extracted");
        Ui.Settle();
        string second = window.Assist.Renaming ?? throw new Xunit.Sdk.XunitException("No rename was offered for the method the product became");
        Assert.True(editor.Document.Snapshot.ToString().Contains($"total += {second}(i);", StringComparison.Ordinal),
            $"The rename offered {second}, not the method just made:\n{editor.Document.Snapshot}");
        window.KeyTextInput("Double");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("Double(", StringComparison.Ordinal), "the second method to take its name");
        string named = editor.Document.Snapshot.ToString();
        Assert.Contains("total += Double(i);", named, StringComparison.Ordinal);
        Assert.Contains($"total = {first}(total);", named, StringComparison.Ordinal);
        Assert.DoesNotContain(second, named, StringComparison.Ordinal);
        Assert.Matches(@"static \w+ Double\(int i\)", named);

        window.OpenFile(project.PathOf("Average.cs"));
        Ui.Settle();
        editor.GoTo(new TextPosition(8, 8));
        for (int i = 0; i < 5; i++)
        {
            Ui.Press(window, "shift Down");
        }
        version = editor.Document.Version;
        Ui.Run(window, AppActions.ExtractMethod);
        Ui.WaitFor(() => editor.Document.Version != version, "the average's loop to be extracted");
        Ui.Settle();
        Ui.Press(window, "ESCAPE");
        string after = editor.Document.Snapshot.ToString();
        Assert.True(after.Contains("        return total / count;\n", StringComparison.Ordinal), $"The return after the loop was joined to the call that replaced it:\n{after}");
    }

    /// <summary>Choosing an override from completion writes the overriding method with the caret in its body, and what a
    /// completion or a fix writes takes the file's line breaks, whichever the server writes.</summary>
    private void What_a_completion_or_a_fix_writes_takes_the_files_line_breaks_whichever_the_server_writes(MainWindow window, AppSettings defaults)
    {
        string lfPath = project.PathOf("Breaks/LfFile.cs");
        string lfFile = File.ReadAllText(lfPath);
        try
        {
            Open(window, "Breaks/CrlfFile.cs");
            CodeEditor editor = window.EditorArea.CodeEditor;
            OverrideToString(window, editor);
            AssertBreaks(editor.Document.Snapshot.ToString(), "\r\n", "    }\r\n\r\n    static void Make()", "the override in the CRLF file");
            OpenDocument crlf = window.EditorArea.Active!;
            Ui.PlaceAfter(editor, "int made = 0;");
            window.KeyTextInput(" int twice = LfFile.Twice(made);");
            Ui.WaitFor(() => window.CSharpService!.For(crlf)!.Diagnostics.Any(d => d.Code?.ToString() == "CS0117"), "Twice's error");
            Ui.PlaceAfter(editor, "LfFile.Tw");
            Ui.Run(window, AppActions.QuickFix);
            Ui.WaitFor(() => window.Assist.Offered.Contains("Generate method 'Twice'"), "the offer to generate Twice");
            Choose(window, "Generate method 'Twice'");
            Ui.WaitFor(() => File.ReadAllText(lfPath).Contains("Twice", StringComparison.Ordinal), "Twice to be made in LfFile.cs");
            AssertBreaks(File.ReadAllText(lfPath), "\n", "Twice(int made)\n    {\n", "the method made in the LF file on disk");

            ResetWindow(window, defaults);
            File.WriteAllText(lfPath, lfFile);
            WaitHeld(window, lfPath, lfFile);
            Open(window, "Breaks/LfFile.cs");
            editor = window.EditorArea.CodeEditor;
            OverrideToString(window, editor);
            string overridden = editor.Document.Snapshot.ToString();
            Assert.True(overridden.Contains("    public int X { get; }\n    public override string ToString()\n    {\n        return base.ToString();\n    }\n", StringComparison.Ordinal),
                $"Choosing ToString() did not write the overriding method:\n{overridden}");
            AssertBreaks(overridden, "\n", "    }\n\n    static void Make()", "the override in the LF file");
            OpenDocument lf = window.EditorArea.Active!;
            Ui.PlaceAfter(editor, "int made = 0;");
            window.KeyTextInput(" Foo gadget = null;");
            Ui.WaitFor(() => window.CSharpService!.For(lf)!.Diagnostics.Any(d => d.Code?.ToString() == "CS0246"), "Foo's error");
            Ui.PlaceAfter(editor, "Fo");
            Ui.Run(window, AppActions.QuickFix);
            Ui.WaitFor(() => window.Assist.Offered.Contains("Generate nested class 'Foo'"), "the offer to nest Foo");
            Choose(window, "Generate nested class 'Foo'");
            Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("class Foo", StringComparison.Ordinal), "Foo to be generated");
            AssertBreaks(editor.Document.Snapshot.ToString(), "\n", "    }\n\n    private class Foo\n    {\n    }\n}\n", "the nested type in the LF file");
        }
        finally
        {
            if (File.ReadAllText(lfPath) != lfFile)
            {
                File.WriteAllText(lfPath, lfFile);
            }
        }

        static void OverrideToString(MainWindow window, CodeEditor editor)
        {
            Ui.PlaceAfter(editor, "public int X { get; }");
            editor.Focus();
            Ui.Press(window, "ENTER");
            window.KeyTextInput("override ");
            window.KeyTextInput("T");
            Ui.Settle();
            window.KeyTextInput("oS");
            Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "ToString()", "ToString offered to override");
            Ui.Press(window, "ENTER");
            Ui.Settle();
            string text = editor.Document.Snapshot.ToString();
            Assert.True(text.IndexOf("return base.ToString();", StringComparison.Ordinal) + "return base.ToString();".Length == editor.Selections.Primary.Caret,
                $"The caret is at {editor.CaretPosition}, not after the call to the base method in the new body");
        }

        // The text with its line breaks shown, and whether each is the file's own.
        static void AssertBreaks(string text, string eol, string written, string what)
        {
            string shown = text.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n\n", StringComparison.Ordinal);
            string name = eol == "\n" ? "LF" : "CRLF";
            Assert.True(text.Contains(written, StringComparison.Ordinal), $"{what} is not written with the file's {name} line breaks:\n{shown}");
            bool mixed = eol == "\n" ? text.Contains('\r', StringComparison.Ordinal) : text.Replace("\r\n", "", StringComparison.Ordinal).AsSpan().IndexOfAny('\r', '\n') >= 0;
            Assert.False(mixed, $"After {what} the {name} file has another line break among its own:\n{shown}");
        }
    }

    private void A_tab_indented_editorconfig_has_enter_tab_a_template_a_completion_and_a_fix_indent_with_tabs(MainWindow window)
    {
        Open(window, "Tabs/Tabbed.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Assert.Equal("Tab, from .editorconfig", IndentShown(window));

        Ui.PlaceAfter(editor, "public int X { get; }");
        editor.Focus();
        Ui.Press(window, "ENTER");
        Ui.Press(window, "TAB");
        window.KeyTextInput("// note");
        Assert.Contains("\tpublic int X { get; }\n\t\t// note\n", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);
        Ui.Press(window, "shift TAB");
        Assert.Contains("\tpublic int X { get; }\n\t// note\n", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);

        OverrideAfter(window, editor, "// note");
        AssertTabbed(editor, "\t// note\n\tpublic override string ToString()\n\t{\n\t\treturn base.ToString();\n\t}\n", "the override");

        Ui.PlaceAfter(editor, "int made = 0;");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("if");
        Ui.Settle();
        Ui.Press(window, "TAB");
        Ui.Press(window, "ESCAPE");
        AssertTabbed(editor, "\t\tint made = 0;\n\t\tif (true)\n\t\t{\n\t\t\t\n\t\t}\n", "the if template");

        OpenDocument tabbed = window.EditorArea.Active!;
        Ui.PlaceAfter(editor, "int made = 0;");
        window.KeyTextInput(" Foo gadget = null;");
        Ui.WaitFor(() => window.CSharpService!.For(tabbed)!.Diagnostics.Any(d => d.Code?.ToString() == "CS0246"), "Foo's error");
        Ui.PlaceAfter(editor, "Fo");
        Ui.Run(window, AppActions.QuickFix);
        Ui.WaitFor(() => window.Assist.Offered.Contains("Generate nested class 'Foo'"), "the offer to nest Foo");
        Choose(window, "Generate nested class 'Foo'");
        Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("class Foo", StringComparison.Ordinal), "Foo to be generated");
        AssertTabbed(editor, "\t}\n\n\tprivate class Foo\n\t{\n\t}\n}\n", "the nested type");
    }

    private void An_editorconfig_marks_what_nothing_reads_says_what_a_key_does_and_completes_roslyns_options_and_their_values(MainWindow window)
    {
        Open(window, "Keys/.editorconfig");
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument keys = window.EditorArea.Active!;
        string[] marked = ["ZZ9999 = No analyzer Sample runs reports ZZ9999", "csharp_unread_option = Nothing reads csharp_unread_option: no option of Roslyn's is named so",
            "sometimes = Roslyn does not read sometimes as csharp_space_after_cast: it takes true or false", "lfx = end_of_line takes lf, crlf or cr, not lfx"];
        Ui.WaitFor(() => Marked().SequenceEqual(marked), () => $"The .editorconfig's marks are {string.Join("; ", Marked())}");

        editor.Focus();
        int key = editor.Document.Snapshot.ToString().IndexOf("csharp_style_var_elsewhere", StringComparison.Ordinal) + 1;
        Ui.RestOn(editor, key);
        Ui.WaitFor(() => window.Assist.HoverText is not null, "the key's hover card");
        string card = window.Assist.HoverText!;
        Assert.True(card.Contains(PlacePath.Of("C# Coding Conventions", "var preferences").English, StringComparison.Ordinal) && card.Contains("Takes true or false", StringComparison.Ordinal)
            && card.Contains("Default: ", StringComparison.Ordinal), $"The card on csharp_style_var_elsewhere does not say its feature and group as the window writes a place, its values and default: {card}");
        window.MouseMove(new Point(1, 1), Avalonia.Input.RawInputModifiers.None);

        Ui.PlaceAfter(editor, "end_of_line = lfx");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("csharp_style_var_wh");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "csharp_style_var_when_type_is_apparent",
            () => $"Completion lists {string.Join(", ", window.Assist.CompletionLabels.Take(5))} for csharp_style_var_wh");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => window.Assist.CompletionLabels.SequenceEqual(["true", "false"]), () => $"The key chosen lists {string.Join(", ", window.Assist.CompletionLabels)} for its value");
        Ui.Press(window, "ENTER");
        Assert.EndsWith("\ncsharp_style_var_when_type_is_apparent = true\n", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);

        IEnumerable<string> Marked() => keys.Markers.Select(m => $"{keys.Text.Snapshot.GetText(m.Range.Start, m.Range.Length)} = {m.Message}");
    }

    private void Where_no_editorconfig_says_completions_and_reformatting_indent_as_the_files_own_lines(MainWindow window)
    {
        Open(window, "Detected/TwoSpaces.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Assert.Equal("2 spaces, detected", IndentShown(window));
        OverrideAfter(window, editor, "public int X { get; }");
        string text = editor.Document.Snapshot.ToString();
        Assert.True(text.Contains("  public int X { get; }\n  public override string ToString()\n  {\n    return base.ToString();\n  }\n", StringComparison.Ordinal),
            $"The override in a file of two spaces is not indented with two:\n{text}");
        Ui.Run(window, AppActions.Reformat);
        Ui.WaitFor(() => window.Status is "Reformatted" or "Already formatted", "the reformat");
        Assert.True(editor.Document.Snapshot.ToString().Contains("\n    if (made > 0)\n    {\n      made--;\n", StringComparison.Ordinal),
            $"Reformatting a file of two spaces indented it otherwise:\n{editor.Document.Snapshot}");

        window.OpenFile(project.PathOf("Detected/TabsOwn.cs"));
        Ui.Settle();
        Assert.Equal("Tab, detected", IndentShown(window));
        OverrideAfter(window, editor, "public int X { get; }");
        AssertTabbed(editor, "\tpublic int X { get; }\n\tpublic override string ToString()\n\t{\n\t\treturn base.ToString();\n\t}\n", "the override in a file of tabs");
    }

    /// <summary>A space typed after override in a class lists the members it may override, with no live template among
    /// them, and Enter writes the one chosen as an override calling the base's.</summary>
    private void A_space_after_override_lists_the_members_to_override_and_no_template_and_Enter_writes_one(MainWindow window)
    {
        Open(window, "Figures.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "public double Radius { get; set; }");
        editor.Focus();
        Ui.Press(window, "ENTER");
        window.KeyTextInput("override ");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Perimeter()"), () => $"the members to override after a space, where the list shows [{string.Join(", ", window.Assist.CompletionLabels)}]");
        IReadOnlyList<string> labels = window.Assist.CompletionLabels;
        Assert.True(labels.Contains("Describe(string prefix)") && labels.Contains("ToString()"), $"After override the list shows [{string.Join(", ", labels)}], not Figure's and object's members");
        string[] templates = [.. labels.Where(l => l is "ctor" or "prop" or "propg" or "svm" or "sim")];
        Assert.True(templates.Length == 0, $"After override the list offers the live templates [{string.Join(", ", templates)}], which write a member over the modifier");
        window.KeyTextInput("Per");
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "Perimeter()", "Perimeter offered first once Per is typed");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("base.Perimeter()", StringComparison.Ordinal), () => $"the override written; the file reads:\n{editor.Document.Snapshot}");
        string text = editor.Document.Snapshot.ToString();
        Assert.True(text.Contains("public override double Perimeter()", StringComparison.Ordinal) && !text.Contains("override public", StringComparison.Ordinal),
            $"Enter after override wrote:\n{text}");
    }

    /// <summary>A Unity message's name typed where a script's member begins offers the message (Passenger's extension's
    /// completion), and Enter writes its declaration whole, private as the file's style leaves it, the caret in its body.</summary>
    private void A_Unity_messages_name_typed_in_a_script_offers_the_message_and_Enter_writes_it_whole_with_the_caret_in_its_body(MainWindow window)
    {
        Open(window, "Scripts.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "public int Turns;");
        editor.Focus();
        Ui.Press(window, "ENTER");
        window.KeyTextInput("U");
        Ui.Settle();
        window.KeyTextInput("pd");
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "Update()", () => $"Update offered first once Upd is typed in a MonoBehaviour, where the list shows [{string.Join(", ", window.Assist.CompletionLabels)}]");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("private void Update()", StringComparison.Ordinal), () => $"the message written; the file reads:\n{editor.Document.Snapshot}");
        string text = editor.Document.Snapshot.ToString();
        Assert.True(text.Contains("    public int Turns;\n    private void Update()\n    {\n", StringComparison.Ordinal) && !text.Contains("Upd\n", StringComparison.Ordinal),
            $"Enter on Update wrote:\n{text}");
        string line = editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line);
        string above = editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line - 1);
        Assert.True(above.Trim() == "{" && line.Trim().Length == 0 && editor.CaretPosition.Column > above.IndexOf('{', StringComparison.Ordinal),
            $"The caret stands at {editor.CaretPosition.Line + 1}:{editor.CaretPosition.Column + 1} ('{line}' under '{above}'), not indented in Update's body");
    }

    /// <summary>Chooses ToString() from completion on a new line after some text, which overrides it there.</summary>
    private static void OverrideAfter(MainWindow window, CodeEditor editor, string after)
    {
        Ui.PlaceAfter(editor, after);
        editor.Focus();
        Ui.Press(window, "ENTER");
        window.KeyTextInput("override ");
        window.KeyTextInput("T");
        Ui.Settle();
        window.KeyTextInput("oS");
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "ToString()", "ToString offered to override");
        Ui.Press(window, "ENTER");
        Ui.Settle();
    }

    /// <summary>That the text holds what was written, and that no line of it is indented with a space.</summary>
    private static void AssertTabbed(CodeEditor editor, string written, string what)
    {
        string text = editor.Document.Snapshot.ToString();
        string shown = text.Replace("\t", "→", StringComparison.Ordinal);
        Assert.True(text.Contains(written, StringComparison.Ordinal), $"{what} is not indented with tabs:\n{shown}");
        Assert.False(text.Split('\n').Any(line => line.StartsWith(' ')), $"After {what} a line of the tab-indented file starts with a space:\n{shown}");
    }

    private static string? IndentShown(MainWindow window) => Avalonia.Controls.ControlExtensions.FindControl<Avalonia.Controls.TextBlock>(window, "IndentText")!.Text;

    private void Choosing_await_in_a_method_not_yet_async_makes_the_method_async_as_well(MainWindow window)
    {
        Open(window, "Loop.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "int total = 0;");
        editor.Focus();
        Ui.Press(window, "ENTER");
        window.KeyTextInput("a");
        Ui.Settle();
        window.KeyTextInput("wa");
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "await", "await offered");

        Ui.Press(window, "ENTER");
        Ui.Settle();
        string text = editor.Document.Snapshot.ToString();
        Assert.Matches(@"public static async [\w.<>]+ Sum\(\)\n    \{\n        int total = 0;\n        await\n", text);
        Assert.True(text.IndexOf("await", StringComparison.Ordinal) + "await".Length == editor.Selections.Primary.Caret,
            $"The caret is at {editor.CaretPosition}, not after the await:\n{text}");
    }

    /// <summary>A class with nothing wrong at its name, an unresolved type on one line, a problem nothing fixes on another, and
    /// one of each on a third.</summary>
    private const string Unfixed = """
        static class Unfixed
        {
            public static string Total()
            {
                StringBuilder words = new();
                return words.ToString();
            }

            public static System.Func<int, object> Half => whole => whole * "half";
            public static object Both(int one) => (one * "both", new Unknown());
            // Nothing is offered here.
        }

        """;

    /// <summary>The file's text typed over with <see cref="Unfixed"/>, unsaved, once its problems are marked.</summary>
    private CodeEditor OpenUnfixed(MainWindow window)
    {
        Open(window, "Bare.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.ApplyEdits([new TextEdit(0, editor.Document.Snapshot.Length, Unfixed.ReplaceLineEndings(editor.Document.LineEnding))], SelectionSet.Single(0));
        editor.Focus();
        Ui.WaitFor(() => editor.Markers.Any(m => m.Code == "CS0246") && editor.Markers.Any(m => m.Code == "CS0019"), () => $"the unresolved type's error and the operator's no type takes, not [{string.Join(", ", editor.Markers.Select(m => m.Message))}]");
        return editor;
    }

    /// <summary>The bulb beside the caret's line (#3114): lit on a line with an unresolved type, at the type and past its
    /// squiggle alike, where Alt+Enter lists its using first; unlit on a clean line's class name, which has refactorings alone; none in a
    /// comment, while completion is open, in a library's code or with the setting off. It goes at the first move to another
    /// line and is asked for once the caret rests; it stands in the bookmarks' strip, and no text moves for it. Lit, it covers
    /// a bookmark there whole; unlit, it leaves the bookmark; one toggled at the caret shows at once, until the caret moves.</summary>
    private void A_light_bulb_stands_beside_the_carets_line_where_fixes_and_refactorings_are_listed_lit_for_a_fix_and_a_click_on_it_opens_the_list(MainWindow window)
    {
        CodeEditor editor = OpenUnfixed(window);
        string Marked() => window.Assist.FixMark is var (_, line, lit) ? $"{(lit ? "lit" : "unlit")} at {line + 1}" : "none";
        void Rests(string after, string expected)
        {
            Ui.PlaceAfter(editor, after);
            Ui.WaitFor(() => Marked() == expected, () => $"the bulb {expected} with the caret after '{after}', not {Marked()}");
        }

        IReadOnlyList<string> kinds = [];
        IReadOnlyList<string> Listed()
        {
            Ui.Run(window, AppActions.QuickFix);
            Ui.WaitFor(() => window.Assist.Offered.Count > 0, "Show Fixes and Refactorings' own list");
            IReadOnlyList<string> listed = window.Assist.Offered;
            kinds = window.Assist.OfferedDetails;
            Ui.Press(window, "ESCAPE");
            return listed;
        }

        Rests("static class Unf", "unlit at 1");
        double text = editor.PointOf(0).X;
        foreach (string place in (string[])["StringBui", "= new("])
        {
            Rests(place, "lit at 5");
            Assert.True(editor.PointOf(0).X == text, $"The text stands at {editor.PointOf(0).X} beside the lit bulb, and at {text} beside the unlit one");
            Control mark = window.Assist.FixMark!.Value.Mark;
            Rect at = new(mark.TranslatePoint(default, editor)!.Value, mark.Bounds.Size);
            Point bookmarks = editor.GutterColumnPoint(editor.Gutter!.Bookmarks, 4);
            double half = Passenger.App.Navigation.BookmarkColumn.StripWidth / 2;
            Assert.True(at.X >= bookmarks.X - half && at.Right <= bookmarks.X + half && Math.Abs(at.Center.Y - bookmarks.Y) < 1,
                $"The bulb stands at {at}, out of the bookmarks' strip, whose middle at its line is {bookmarks}");
            Assert.Equal($"Show Fixes and Refactorings ({ActionTips.Keys(AppActions.QuickFix)})", ToolTip.GetTip(mark) as string);
            Ui.Click(mark);
            Ui.WaitFor(() => window.Assist.Offered.Count > 0, $"the list at the click on the bulb, the caret after '{place}'");
            Point opened = window.GetVisualDescendants().OfType<Passenger.App.CSharp.ChoicePopup>().Single().TranslatePoint(default, editor)!.Value;
            Assert.True(Math.Abs(opened.X - at.X) <= 8 && opened.Y >= at.Bottom - 1 && opened.Y <= at.Bottom + 8, $"The list a click on the bulb opens stands at {opened}, not under the bulb at {at}");
            Assert.False(ToolTip.GetIsOpen(mark) || ToolTip.GetServiceEnabled(mark), "The bulb's tip shows, or may, beside the list its click opened");
            Assert.True(window.Assist.Offered[0] == "using System.Text;", $"The bulb's list with the caret after '{place}' begins with {window.Assist.Offered[0]}, not the using the line lacks");
            IReadOnlyList<string> clicked = window.Assist.Offered;
            Ui.Press(window, "ESCAPE");
            Assert.True(ToolTip.GetServiceEnabled(mark), "The bulb's tip stays away once the list its click opened has closed");
            Assert.Equal(clicked, Listed());
        }
        // Leave the pointer off line 5's bulb so later pixel checks compare the bulb itself rather than hover state.
        window.MouseMove(new Point(1, 1), Avalonia.Input.RawInputModifiers.None);

        Ui.Press(window, "DOWN");
        Assert.True(window.Assist.FixMark is null, $"The bulb stands {Marked()} as the caret goes to another line, where it goes at the first move");
        // An error nothing fixes leaves the bulb unlit, though the server offers quick-fixes of suggestions it shows no one.
        Rests("whole * \"ha", "unlit at 9");
        Assert.Contains("Make anonymous function static", Listed());
        Assert.Contains("Refactoring", kinds);
        // Beside it on its line stands one with a fix, so the line has the bulb.
        Rests("(one * \"bo", "lit at 10");
        Rests("Nothing is", "none");
        Rests("string To", "unlit at 3");
        Rests("StringBui", "lit at 5");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.IsCompletionOpen, "the completion list");
        Ui.Settle();
        Assert.True(window.Assist.FixMark is null, $"The bulb stands {Marked()} while the completion list is open over the caret");
        Ui.Press(window, "ESCAPE");
        Ui.WaitFor(() => Marked() == "lit at 5", () => $"the bulb back once the completion list closed, not {Marked()}");

        Rests("string To", "unlit at 3");

        // A bookmark set at the caret shows at once and stays shown while the caret rests, and after, beside refactorings alone.
        Ui.Run(window, AppActions.ToggleBookmark);
        Ui.Settle();
        Assert.True(window.Assist.FixMark is null, $"The bulb stands {Marked()} over the bookmark just set at the caret");
        Rests("static class Unf", "unlit at 1");
        Rests("string To", "none");
        Rests("StringBui", "lit at 5");
        byte[] plain = Strip();
        Ui.Run(window, AppActions.ToggleBookmark);
        Ui.Settle();
        Assert.True(window.Assist.FixMark is null && !Strip().AsSpan().SequenceEqual(plain), $"The bulb stands {Marked()}, the bookmark set at its line not showing at once");
        Rests("static class Unf", "unlit at 1");
        Rests("StringBui", "lit at 5");
        Assert.True(Strip().AsSpan().SequenceEqual(plain), "Something of the bookmark shows round the lit bulb over it");
        Ui.Press(window, "DOWN");
        Assert.True(window.Assist.FixMark is null && !Strip().AsSpan().SequenceEqual(plain), "The bookmark the lit bulb covered is not back as the caret leaves its line");
        // Taken off, one leaves the lit bulb over it be and lets an unlit one back at once, the caret where it is.
        Rests("StringBui", "lit at 5");
        Ui.Run(window, AppActions.ToggleBookmark);
        Ui.Settle();
        Assert.True(Marked() == "lit at 5" && Strip().AsSpan().SequenceEqual(plain), $"With the bookmark under it taken off the lit bulb stands {Marked()}");
        Rests("string To", "none");
        Ui.Run(window, AppActions.ToggleBookmark);
        Ui.WaitFor(() => Marked() == "unlit at 3", () => $"the bulb back as the bookmark at the caret is taken off, not {Marked()}");

        // The bulb's own tip alone shows over it, where the line's breakpoint has a card beside its number.
        Rests("StringBui", "lit at 5");
        Ui.Run(window, AppActions.ToggleBreakpoint);
        Ui.WaitFor(() => Marked() == "lit at 5", () => $"the bulb beside the breakpoint, not {Marked()}");
        Control bulb = window.Assist.FixMark!.Value.Mark;
        Point over = bulb.TranslatePoint(new Rect(bulb.Bounds.Size).Center, window)!.Value;
        window.MouseMove(over + new Vector(BookmarkColumn.StripWidth, 0), Avalonia.Input.RawInputModifiers.None);
        Ui.WaitFor(() => window.Assist.HoverText is not null, "the breakpoint's card beside its line's number");
        window.MouseMove(over, Avalonia.Input.RawInputModifiers.None);
        Ui.WaitFor(() => window.Assist.HoverText is null, "the breakpoint's card gone as the pointer goes to the bulb");
        Ui.Hold(TimeSpan.FromMilliseconds(800), "the pointer resting on the bulb past the time a card takes to show");
        Assert.True(window.Assist.HoverText is null, $"Over the bulb the line's own card shows beside its tip: {window.Assist.HoverText}");
        Ui.Run(window, AppActions.ToggleBreakpoint);
        Rests("string To", "unlit at 3");

        window.ApplySettings(window.Settings with { MarkFixes = FixesMarked.Fixes });
        Rests("StringBui", "lit at 5");
        Rests("string To", "none");
        window.ApplySettings(window.Settings with { MarkFixes = FixesMarked.Never });
        Ui.Settle();
        Assert.True(window.Assist.FixMark is null && editor.PointOf(0).X == text, $"With its setting off the bulb stands {Marked()}, the text at {editor.PointOf(0).X}, not {text}");
        window.ApplySettings(window.Settings with { MarkFixes = FixesMarked.FixesAndRefactorings });
        Ui.WaitFor(() => Marked() == "unlit at 3", () => $"the bulb back with its setting, not {Marked()}");

        Ui.PlaceAfter(editor, "static str");
        Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
        Ui.WaitFor(() => window.EditorArea.Active is { IsDecompiled: true }, () => $"a library's code, not {window.EditorArea.Active?.Path}");
        Ui.Settle();
        Assert.True(window.Assist.FixMark is null, $"The bulb stands {Marked()} in a library's code, which takes no change");

        // The bookmarks' strip beside line 5, as it is drawn.
        byte[] Strip()
        {
            Point middle = editor.TranslatePoint(editor.GutterColumnPoint(editor.Gutter!.Bookmarks, 4), window)!.Value;
            double across = Passenger.App.Navigation.BookmarkColumn.StripWidth;
            return [.. Ui.Pixels(window, [.. Enumerable.Range(0, (int)editor.LineHeight).SelectMany(y => Enumerable.Range(0, (int)across)
                .Select(x => new Point(middle.X - (across / 2) + x + 0.5, middle.Y - (editor.LineHeight / 2) + y + 0.5)))]).SelectMany(c => (byte[])[c.R, c.G, c.B])];
        }
    }

    /// <summary>The card over a problem (#3114): under its message the first fix by its own title, which a click makes, and Show
    /// Fixes and Refactorings with its keys, which opens the whole list there; Tab and Enter reach both, as any of a card's
    /// links; a problem nothing fixes is its message alone.</summary>
    private void A_problems_hover_card_offers_its_first_fix_by_name_and_the_whole_list_and_one_with_no_fix_its_message_alone(MainWindow window)
    {
        CodeEditor editor = OpenUnfixed(window);
        string Links() => string.Join(" | ", window.Assist.HoverCard?.GetVisualDescendants().OfType<Button>().Select(b => b.Content as string) ?? []);
        void Over(string after)
        {
            window.MouseMove(new Point(1, 1), Avalonia.Input.RawInputModifiers.None);
            Ui.WaitFor(() => window.Assist.HoverCard is null, "the card before gone");
            Ui.RestOn(editor, editor.Document.Snapshot.ToString().IndexOf(after, StringComparison.Ordinal) + after.Length - 1);
        }

        string both = $"using System.Text; | Show Fixes and Refactorings ({ActionTips.Keys(AppActions.QuickFix)})";
        Over("StringB");
        Ui.WaitFor(() => Links() == both, () => $"the fixes of StringBuilder's error in its card, not '{Links()}' under {window.Assist.HoverText}");
        Assert.StartsWith("CS0246", window.Assist.HoverText, StringComparison.Ordinal);
        Assert.Single(window.Assist.HoverCard!.GetVisualDescendants().OfType<RowIcon>(), icon => icon.DataKey == IconKeys.Fix);
        Ui.Click(window.Assist.HoverCard!.GetVisualDescendants().OfType<Button>().Last());
        Ui.WaitFor(() => window.Assist.Offered.Count > 1, "the whole list at the card's second link");
        Assert.True(window.Assist.Offered[0] == "using System.Text;" && editor.CaretPosition.Line == 4 && window.Assist.HoverCard is null,
            $"The card's list begins with {window.Assist.Offered[0]}, at line {editor.CaretPosition.Line + 1}, its card {(window.Assist.HoverCard is null ? "gone" : "still shown")}");
        Ui.Press(window, "ESCAPE");

        // By the keys: Quick Documentation at the error, again to give its card the keys, Tab to the fix and Enter.
        Ui.PlaceAfter(editor, "StringB");
        Ui.Run(window, AppActions.QuickDocumentation);
        Ui.WaitFor(() => Links() == both, () => $"the fixes in the card Quick Documentation shows, not '{Links()}'");
        Ui.Run(window, AppActions.QuickDocumentation);
        Ui.Press(window, "TAB");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => editor.Document.Snapshot.ToString().StartsWith("using System.Text;", StringComparison.Ordinal), () => $"the using written at Enter on the card's fix, not\n{editor.Document.Snapshot}");
        Ui.Press(window, Ui.Command("Z"));
        Ui.WaitFor(() => editor.Markers.Any(m => m.Code == "CS0246"), "the error back as the using is undone");

        Over("StringB");
        Ui.WaitFor(() => Links() == both, () => $"the fixes of StringBuilder's error in its card again, not '{Links()}'");
        Ui.Click(window.Assist.HoverCard!.GetVisualDescendants().OfType<Button>().First());
        Ui.WaitFor(() => editor.Document.Snapshot.ToString().StartsWith("using System.Text;", StringComparison.Ordinal), "the using written at a click on the card's first link");
        Assert.True(window.Assist.HoverCard is null, "The card stayed once its fix was made");

        // The second one's line has a fix for another problem, which is none of this one's.
        foreach (string problem in (string[])["whole * \"ha", "(one * \"bo"])
        {
            Over(problem);
            Ui.WaitFor(() => window.Assist.HoverText?.Contains("CS0019", StringComparison.Ordinal) == true, () => $"the card of the operator no type takes, not {window.Assist.HoverText}");
            Ui.Settle();
            Assert.True(Links().Length == 0, $"The card of a problem nothing fixes offers '{Links()}' over '{problem}'");
        }
    }

    /// <summary>A problem's card whose fixes come after it shows, the server's answer held back: its message stands where it
    /// stood as they come, under its line with room there, over it with none, and over it where the room holds the message
    /// but not the fixes too, the side chosen with them counted in.</summary>
    private void A_problems_card_holds_still_as_its_fixes_come_under_its_line_over_it_and_at_the_editors_foot(MainWindow window)
    {
        (CodeEditor editor, int at) = OpenLow(window, "new Unknown()", "CS0246");
        int line = editor.Document.Snapshot.GetLineFromOffset(at);
        double alone = 0;
        foreach ((string place, bool over) in new[] { ("under its line", false), ("over its line", true), ("at the editor's foot", true) })
        {
            double under = place switch { "under its line" => editor.Bounds.Height / 2, "over its line" => editor.LineHeight, _ => alone + 6 };
            StandUp(editor, at, under);
            TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Task held = window.CSharpService!.Session!.Server.HoldNext(Passenger.Roslyn.Extension.ExtensionMethods.CodeAction,
                asked => ((Passenger.Lsp.CodeActionParams)asked).Range.Start.Line == line, released.Task);
            try
            {
                Ui.RestOn(editor, at);
                Ui.PumpUntil(() => held.IsCompleted && window.Assist.HoverCard is { Bounds.Height: > 0 }, $"the problem's card {place}, its fixes yet to come");
                Control card = window.Assist.HoverCard!;
                alone = card.Bounds.Height;
                Point stood = Message(card);
                Assert.True(stood.Y < editor.TranslatePoint(editor.PointOf(at), window)!.Value.Y == over, $"The card {place} says its message at {stood}, its line at {editor.TranslatePoint(editor.PointOf(at), window)}");
                released.TrySetResult();
                Ui.WaitFor(() => card.GetVisualDescendants().OfType<RowIcon>().Any(), $"the fixes in the card {place}");
                Assert.True(Message(card) == stood, $"As its fixes came the card {place} moved its message from {stood} to {Message(card)}");
                Assert.True(card.Bounds.Height > alone, $"The card {place} shows none of the fixes that came: it is {card.Bounds.Height} tall as it was");
            }
            finally
            {
                released.TrySetResult();
            }
            window.MouseMove(new Point(1, 1), Avalonia.Input.RawInputModifiers.None);
            Ui.WaitFor(() => window.Assist.HoverCard is null, $"the card {place} gone with the pointer");
        }

        Point Message(Control card) => card.GetVisualDescendants().OfType<SelectableWords>().First(w => w.Text?.StartsWith("CS0246", StringComparison.Ordinal) == true).TranslatePoint(default, window)!.Value;
    }

    /// <summary>A problem's card whose fix has a title wider than any card: the title ends in an ellipsis within the card,
    /// whole in its words, alone and in a split, and the fixes stand at the card's foot under its line and at its head over
    /// it, so its message is what stands beside the code.</summary>
    private void A_long_fixs_title_ends_within_its_problems_card_alone_and_in_a_split_the_fixes_away_from_the_cards_line(MainWindow window)
    {
        const string Long = "ComputeTheTotalOfEveryOutstandingInvoiceLineIncludingTaxesAndShippingForTheCustomer";
        (CodeEditor editor, int at) = OpenLow(window, $"{Long}(2)", "CS0103");
        foreach (bool split in (bool[])[false, true])
        {
            if (split)
            {
                Assert.True(window.Perform(AppActions.SplitRight), "Split Right did not run");
                Ui.Settle();
                editor = window.EditorArea.CodeEditor;
            }
            foreach (bool over in (bool[])[false, true])
            {
                string place = $"{(over ? "over" : "under")} its line{(split ? ", in a split" : string.Empty)}";
                StandUp(editor, at, over ? editor.LineHeight : editor.Bounds.Height / 2);
                Ui.RestOn(editor, at);
                Ui.WaitFor(() => window.Assist.HoverCard?.GetVisualDescendants().OfType<RowIcon>().Any() == true, $"the fixes in the card {place}");
                Control card = window.Assist.HoverCard!;
                Control[] past = [.. card.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.TranslatePoint(new Point(c.Bounds.Width, 0), card)!.Value.X > card.Bounds.Width + 0.5)];
                Assert.True(past.Length == 0, $"The card {place}, {card.Bounds.Width} wide, draws past its edge: {string.Join(", ", past.Select(c => $"{c.GetType().Name} {c.TranslatePoint(new Point(c.Bounds.Width, 0), card)}"))}");
                Button fix = card.GetVisualDescendants().OfType<Button>().First();
                Assert.True(Ui.WordsOf(fix).Contains(Long, StringComparison.Ordinal) && TrimmedTip.IsCutShort(fix.GetVisualDescendants().OfType<TextBlock>().Single()),
                    $"The card {place} offers '{Ui.WordsOf(fix)}' uncut in {fix.Bounds.Width}, or without its whole title");
                double said = card.GetVisualDescendants().OfType<SelectableWords>().First().TranslatePoint(default, card)!.Value.Y;
                Assert.True(fix.TranslatePoint(default, card)!.Value.Y < said == over, $"The card {place} has its fixes between its message and the line");
                window.MouseMove(new Point(1, 1), Avalonia.Input.RawInputModifiers.None);
                Ui.WaitFor(() => window.Assist.HoverCard is null, $"the card {place} gone with the pointer");
            }
        }
    }

    /// <summary>Plain text has no light bulb, nothing being offered there; renamed into C#, the file has one at the caret, which
    /// never moved, once its server has it: unlit at a clean class's name, and lit at a problem with a fix.</summary>
    private void A_file_renamed_from_plain_text_into_csharp_gets_its_light_bulb_the_caret_where_it_was()
    {
        string path = project.Write("Turned.txt", "static class Turned\n{\n    static readonly StringBuilder words = new();\n}\n");
        MainWindow window = project.Open("Turned.txt");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Focus();
        Ui.PlaceAfter(editor, "class Tur");
        Ui.Settle();
        Assert.True(window.Assist.FixMark is null, $"The bulb stands {window.Assist.FixMark} in plain text");
        // Nor does what asks the C# server of the caret run there (#3802).
        Assert.Equal(Refusals.NotCSharp.Shown, window.Actions.WhyNot(AppActions.CallHierarchy, window.Actions.Context())?.Shown);
        Assert.Null(Ui.Await(window.RenameAsync(path, "Turned.cs"), "the rename into C#"));
        Ui.WaitFor(() => window.Assist.FixMark is { Line: 0, Lit: false }, () => $"the bulb at the class's name once the file is C#, the caret never moved, not {window.Assist.FixMark}");
        Assert.Null(window.Actions.WhyNot(AppActions.CallHierarchy, window.Actions.Context()));
        Ui.PlaceAfter(editor, "StringBui");
        Ui.WaitFor(() => window.Assist.FixMark is { Line: 2, Lit: true }, () => $"the bulb lit at the unresolved type of the file renamed into C#, not {window.Assist.FixMark}");
        Assert.Null(Ui.Await(window.RenameAsync(Path.ChangeExtension(path, ".cs"), "Turned.txt"), "the rename back"));
        Ui.WaitFor(() => window.Assist.FixMark is null, () => $"no bulb once the file is plain text again, not {window.Assist.FixMark}");
        window.Close();
    }

    /// <summary>Bare.cs typed over with a class far down whose field is given <paramref name="value"/>, once its problem is marked
    /// with <paramref name="code"/>, and the offset two characters into what names nothing there.</summary>
    private (CodeEditor Editor, int At) OpenLow(MainWindow window, string value, string code)
    {
        Open(window, "Bare.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        string filler = string.Concat(Enumerable.Repeat("// Nothing here.\n", 80));
        string text = $"{filler}static class Low\n{{\n    static readonly object low = {value};\n}}\n{filler}";
        editor.ApplyEdits([new TextEdit(0, editor.Document.Snapshot.Length, text.ReplaceLineEndings(editor.Document.LineEnding))], SelectionSet.Single(0));
        editor.Focus();
        Ui.WaitFor(() => editor.Markers.Any(m => m.Code == code), $"{code} on {value}");
        return (editor, editor.Markers.First(m => m.Code == code).Range.Start + 2);
    }

    /// <summary>Show Fixes and Refactorings pressed three times while the server's answer is held (#3122): the later
    /// presses wait for the first one's question, so the server answers one for the caret, not a second, and one list
    /// opens once the answer comes; pressed after that, it asks again.</summary>
    private void Show_fixes_pressed_again_while_its_list_is_asked_for_asks_the_server_once(MainWindow window)
    {
        CodeEditor editor = OpenUnfixed(window);
        Ui.PlaceAfter(editor, "StringBui");
        // The bulb lights at the first part of its answer; a press before the last shares that question, and sends none.
        Ui.WaitFor(() => window.Assist.FixMark is var (_, _, lit) && lit && !window.Assist.IsAskingOffers, "the lit bulb beside the unresolved type, its own question answered whole");
        Passenger.Lsp.LanguageServer server = window.CSharpService!.Session!.Server;
        (int line, int column) = (editor.CaretPosition.Line, editor.CaretPosition.Column);
        bool AtCaret(object asked) => FirstPartAt(asked, line, column);
        TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task first = server.HoldNextAnswer(Passenger.Roslyn.Extension.ExtensionMethods.CodeAction, AtCaret, released.Task);
        Task second = server.HoldNextAnswer(Passenger.Roslyn.Extension.ExtensionMethods.CodeAction, AtCaret, released.Task);
        try
        {
            for (int press = 0; press < 3; press++)
            {
                Ui.Run(window, AppActions.QuickFix, settle: false);
            }
            Ui.PumpUntil(() => first.IsCompleted, "the server's answer to Show Fixes and Refactorings' question, held");
            Ui.Hold(TimeSpan.FromSeconds(1), "past the answers to the questions the second and third press would have sent");
            Assert.False(second.IsCompleted, "Show Fixes and Refactorings pressed three times asked the server again for the caret's fixes while its first question waited");
            // The file's project has compiled, as its marks show: the list waits for the server, never opening early on nothing.
            Assert.True(!window.GetVisualDescendants().OfType<Passenger.App.CSharp.ChoicePopup>().Any(), $"A list opened before the server answered: {string.Join("; ", window.Assist.Offered)}");
        }
        finally
        {
            released.TrySetResult();
        }
        Ui.WaitFor(() => window.Assist.Offered.Count > 0, "the one list of the three presses, once the server answered");
        Assert.True(window.Assist.Offered[0] == "using System.Text;", $"The list begins with {window.Assist.Offered[0]}, not the using the line lacks");
        Assert.Single(window.GetVisualDescendants().OfType<Passenger.App.CSharp.ChoicePopup>());
        Ui.Press(window, "ESCAPE");
        Ui.Run(window, AppActions.QuickFix);
        Ui.WaitFor(() => second.IsCompleted && window.Assist.Offered.Count > 0, "the list asked for again at a press after the answer");
        Ui.Press(window, "ESCAPE");
    }

    /// <summary>Choose Color… at a colour whose type is unresolved (#3390) stands at the list's end, after the server's fixes
    /// of the error and all that joins them, so the list opens with the error's first fix chosen, which Enter makes.</summary>
    private void Choose_color_at_an_unresolved_colour_stands_after_the_errors_fixes_the_list_opening_on_them(MainWindow window)
    {
        Open(window, "Bare.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.ApplyEdits([new TextEdit(0, editor.Document.Snapshot.Length, "static class Tinted\n{\n    public static object Tint => Colors.RoyalBlue;\n}\n".ReplaceLineEndings(editor.Document.LineEnding))],
            SelectionSet.Single(0));
        editor.Focus();
        Ui.WaitFor(() => editor.Markers.Any(m => m.Code == "CS0103"), () => $"the unresolved Colors' error, not [{string.Join(", ", editor.Markers.Select(m => m.Message))}]");
        Ui.PlaceAfter(editor, "Colors.Roy");
        string choose = App.WindowWords.ChooseColour.Shown;
        Ui.Run(window, AppActions.QuickFix);
        Ui.WaitFor(() => window.Assist.Offered.Contains(choose), () => $"'{choose}' among the fixes offered: {string.Join("; ", window.Assist.Offered)}");
        IReadOnlyList<string> listed = window.Assist.Offered;
        Assert.True(listed.Count > 1 && listed[^1] == choose, $"Once all has joined, the list at the colour offers [{string.Join("; ", listed)}], '{choose}' not after the error's fixes");
        Assert.True(window.GetVisualDescendants().OfType<Passenger.App.CSharp.ChoicePopup>().Single().ChosenAt == 0, "The list at the colour opened with a row chosen below its first, the error's fix");
        Ui.Press(window, "ESCAPE");
    }

    /// <summary>Show Fixes and Refactorings pressed at three places in turn, the server's answer at each held (#3392): let go
    /// the last first, one list opens, at the last place, and the earlier places' answers, let go after it, open none over
    /// it, as a later list asked lets the one waiting go and no list opens where its caret has left.</summary>
    private void Show_fixes_pressed_at_three_places_while_the_servers_answers_are_held_opens_one_list_at_the_last(MainWindow window)
    {
        CodeEditor editor = OpenUnfixed(window);
        Passenger.Lsp.LanguageServer server = window.CSharpService!.Session!.Server;
        List<TaskCompletionSource> releases = [];
        try
        {
            foreach (string place in (string[])["static class Unf", "new Unkn", "StringBui"])
            {
                Ui.PlaceAfter(editor, place);
                (int line, int column) = (editor.CaretPosition.Line, editor.CaretPosition.Column);
                TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
                releases.Add(released);
                Task held = server.HoldNextAnswer(Passenger.Roslyn.Extension.ExtensionMethods.CodeAction, asked => FirstPartAt(asked, line, column), released.Task);
                Ui.Run(window, AppActions.QuickFix, settle: false);
                Ui.PumpUntil(() => held.IsCompleted, $"the server's answer to Show Fixes and Refactorings after '{place}', held");
            }
            releases[2].TrySetResult();
            Ui.WaitFor(() => window.Assist.Offered.Count > 0, "the list at the last place, once its answer came");
            Passenger.App.CSharp.ChoicePopup popup = window.GetVisualDescendants().OfType<Passenger.App.CSharp.ChoicePopup>().Single();
            IReadOnlyList<string> last = window.Assist.Offered;
            Assert.True(last[0] == "using System.Text;", $"The list after StringBui offers [{string.Join("; ", last)}], not the using its line lacks");
            releases[1].TrySetResult();
            releases[0].TrySetResult();
            Ui.Settle();
            Assert.True(window.GetVisualDescendants().OfType<Passenger.App.CSharp.ChoicePopup>().SingleOrDefault() == popup && window.Assist.Offered.Take(last.Count).SequenceEqual(last),
                $"An earlier place's list opened over the last one's once its answer came: [{string.Join("; ", window.Assist.Offered)}]");
            Ui.Press(window, "ESCAPE");
        }
        finally
        {
            releases.ForEach(r => r.TrySetResult());
        }
    }

    /// <summary>Whether a request asks for the first part of a C# file's fixes and refactorings at a caret's place
    /// (<see cref="Passenger.Roslyn.Extension.CodeActionParts"/>), from zero.</summary>
    private static bool FirstPartAt(object asked, int line, int column) =>
        asked is Passenger.Lsp.CodeActionParams { Range: var range, Part: Passenger.Roslyn.Extension.CodeActionParts.First }
        && range.Start == range.End && range.Start.Line == line && range.Start.Character == column;

    private const string Unused = """
        static class Unused
        {
            public static int Total()
            {
                int unused = 1;
                return 2;
            }
        }

        """;

    /// <summary>The list of fixes at a warning, the answer to its last part held (#3122): the list opens with what the
    /// server finds first, the fix, while the rest is held; the rest, the suppressions among it, joins at its end with the
    /// list where it stood, its rows where they were and the row chosen still chosen; and one of them, chosen, is made.</summary>
    private void Show_fixes_lists_what_the_server_finds_first_and_the_rest_joins_without_the_chosen_row_moving(MainWindow window)
    {
        Open(window, "Bare.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.ApplyEdits([new TextEdit(0, editor.Document.Snapshot.Length, Unused.ReplaceLineEndings(editor.Document.LineEnding))], SelectionSet.Single(0));
        editor.Focus();
        Ui.WaitFor(() => editor.Markers.Any(m => m.Code == "CS0219"), () => $"the unused variable's warning, not [{string.Join(", ", editor.Markers.Select(m => m.Message))}]");
        Ui.PlaceAfter(editor, "int unu");
        Ui.WaitFor(() => window.Assist.FixMark is var (_, _, lit) && lit && !window.Assist.IsAskingOffers, "the lit bulb beside the unused variable, its own question answered whole");
        Passenger.Lsp.LanguageServer server = window.CSharpService!.Session!.Server;
        TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task held = server.HoldNextAnswer(Passenger.Roslyn.Extension.ExtensionMethods.CodeAction,
            asked => asked is Passenger.Lsp.CodeActionParams { Part: Passenger.Roslyn.Extension.CodeActionParts.Last }, released.Task);
        Passenger.App.CSharp.ChoicePopup popup;
        IReadOnlyList<string> first;
        Point stood;
        Point row;
        Control Chosen() => popup.GetVisualDescendants().OfType<ListBoxItem>().Single(i => i.IsSelected);
        try
        {
            Ui.Run(window, AppActions.QuickFix, settle: false);
            Ui.PumpUntil(() => held.IsCompleted && window.Assist.Offered.Count > 0, "the list of what the server found first, the answer to the rest held");
            popup = window.GetVisualDescendants().OfType<Passenger.App.CSharp.ChoicePopup>().Single();
            first = window.Assist.Offered;
            Assert.True(first[0] == "Remove unused variable" && !first.Any(t => t.StartsWith("Suppress", StringComparison.Ordinal)),
                $"With the rest held the list shows: {string.Join("; ", first)}");
            Assert.True(first.Count > 1, $"The list has one row, so no other to choose: {string.Join("; ", first)}");
            Ui.Press(window, "DOWN", settle: false);
            Ui.PumpUntil(() => popup.ChosenAt == 1, "the second row chosen by Down");
            stood = popup.TranslatePoint(default, window)!.Value;
            row = Chosen().TranslatePoint(default, window)!.Value;
        }
        finally
        {
            released.TrySetResult();
        }
        Ui.WaitFor(() => window.Assist.Offered.Count > first.Count, () => $"the rest joined to the open list, which shows: {string.Join("; ", window.Assist.Offered)}");
        List<string> whole = [.. window.Assist.Offered];
        Assert.True(window.GetVisualDescendants().OfType<Passenger.App.CSharp.ChoicePopup>().SingleOrDefault() == popup, "The rest came in another list than the one open");
        Assert.True(whole.Take(first.Count).SequenceEqual(first) && whole.Skip(first.Count).Contains("Suppress or configure issues"),
            $"The list showed [{string.Join("; ", first)}] and with the rest [{string.Join("; ", whole)}]");
        Assert.True(popup.ChosenAt == 1 && Chosen().TranslatePoint(default, window)!.Value == row && popup.TranslatePoint(default, window)!.Value == stood,
            $"As the rest joined, the chosen row went from the 2nd at {row} to the {popup.ChosenAt + 1}. at {Chosen().TranslatePoint(default, window)}, the list from {stood} to {popup.TranslatePoint(default, window)}");
        // One of the rest, found again by the part it came in: its choices, and the one chosen made.
        for (int at = popup.ChosenAt; at < whole.IndexOf("Suppress or configure issues"); at++)
        {
            Ui.Press(window, "DOWN");
        }
        Ui.Press(window, "ENTER");
        const string InSource = "Suppress CS0219 → in Source";
        Ui.WaitFor(() => window.Assist.Offered.Contains(InSource), () => $"where to suppress the warning, not: {string.Join("; ", window.Assist.Offered)}");
        for (int at = 0, source = window.Assist.Offered.ToList().IndexOf(InSource); at < source; at++)
        {
            Ui.Press(window, "DOWN");
        }
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("#pragma warning disable CS0219", StringComparison.Ordinal),
            () => $"the warning suppressed in the source ({window.Status}):\n{editor.Document.Snapshot}");
    }

    /// <summary>Show Fixes and Refactorings pressed while the light bulb's question of the same place waits for its answer
    /// (#3122): the list takes that question over, so the server answers one for the caret, never a second, and the list
    /// opens as that one answer comes.</summary>
    private void Show_fixes_takes_over_the_question_the_light_bulb_has_in_flight(MainWindow window)
    {
        CodeEditor editor = OpenUnfixed(window);
        Ui.PlaceAfter(editor, "StringBui");
        Ui.WaitFor(() => window.Assist.FixMark is var (_, _, lit) && lit, "the lit bulb beside the unresolved type, its own question answered");
        Passenger.Lsp.LanguageServer server = window.CSharpService!.Session!.Server;
        (int line, int column) = (editor.CaretPosition.Line, editor.CaretPosition.Column + 1);
        bool active = true;
        bool AtCaret(object asked) => Volatile.Read(ref active) && FirstPartAt(asked, line, column);
        TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task first = server.HoldNextAnswer(Passenger.Roslyn.Extension.ExtensionMethods.CodeAction, AtCaret, released.Task);
        Task second = server.HoldNextAnswer(Passenger.Roslyn.Extension.ExtensionMethods.CodeAction, AtCaret, released.Task);
        try
        {
            // The caret goes a letter on in the type's name: the bulb asks again once it rests, and its answer is held.
            Ui.Press(window, "RIGHT", settle: false);
            Ui.PumpUntil(() => first.IsCompleted, "the server's answer to the light bulb's question at the caret, held");
            Ui.Run(window, AppActions.QuickFix, settle: false);
            Ui.Hold(TimeSpan.FromSeconds(1), "past the answer to a question of its own that Show Fixes and Refactorings would have sent");
            Assert.False(second.IsCompleted, "Show Fixes and Refactorings asked the server again for the caret's fixes while the light bulb's question of them waited");
            // The file's project has compiled, as its marks show: the list waits for the server, never opening early on nothing.
            Assert.True(!window.GetVisualDescendants().OfType<Passenger.App.CSharp.ChoicePopup>().Any(), $"A list opened before the server answered: {string.Join("; ", window.Assist.Offered)}");
        }
        finally
        {
            Volatile.Write(ref active, false);
            released.TrySetResult();
        }
        Ui.WaitFor(() => window.Assist.Offered.Count > 0, "the list, once the server answered the one question");
        Assert.True(window.Assist.Offered[0] == "using System.Text;", $"The list begins with {window.Assist.Offered[0]}, not the using the line lacks");
        Assert.Single(window.GetVisualDescendants().OfType<Passenger.App.CSharp.ChoicePopup>());
        Ui.Press(window, "ESCAPE");
    }

    /// <summary>Show Fixes and Refactorings asked as though the file's project had yet to compile (#3307), the server's first
    /// part held each time: the list opens at once on the kept types' using for the name at the caret, saying what is coming,
    /// the refactorings that bind nothing held there too; as the server answers, a kept using it does not offer goes, its own
    /// rows join, none twice, and the types are kept again; a kept using chosen is made by the server's own fix; and at a
    /// call, the refactorings that bind nothing join before the server's first part.</summary>
    private void Show_fixes_before_the_project_has_compiled_opens_at_once_on_the_kept_using_what_binds_nothing_joins_and_the_servers_own_answer_replaces_it(MainWindow window)
    {
        CodeEditor editor = OpenUnfixed(window);
        OpenDocument file = window.EditorArea.Active!;
        string project = window.ProjectOf(file.Path)!.Path;
        string kept = Passenger.App.CSharp.ImportIndex.PathOf(project);
        Directory.CreateDirectory(Path.GetDirectoryName(kept)!);
        // As a last session kept them: Unknown is a namespace's the project has not.
        File.WriteAllText(kept, System.Text.Json.JsonSerializer.Serialize(new Importables(project, [], [], false, [], [new ImportableNamespace("Kept.Elsewhere", ["Unknown"])])));
        Passenger.Lsp.LanguageServer server = window.CSharpService!.Session!.Server;
        Passenger.App.CSharp.ChoicePopup? popup = null;
        Passenger.App.Settings.AppSettings lit = window.Settings;
        // The list would take over a question of the light bulb's still under way, its first part come already, so nothing to hold.
        window.ApplySettings(lit with { MarkFixes = Passenger.App.Settings.FixesMarked.Never });
        Passenger.Lsp.LspDocument.AsIfUncompiled = true;
        try
        {
            void HeldAt(string after, Action whileHeld, Action answered, bool unboundHeld = false)
            {
                Ui.PlaceAfter(editor, after);
                Ui.Settle();
                (int line, int column) = (editor.CaretPosition.Line, editor.CaretPosition.Column);
                TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
                Task held = server.HoldNextAnswer(ExtensionMethods.CodeAction, asked => FirstPartAt(asked, line, column), released.Task);
                Task? unbound = unboundHeld ? server.HoldNextAnswer(ExtensionMethods.UnboundCodeAction,
                    static asked => asked is Passenger.Lsp.CodeActionParams { Part: Passenger.Roslyn.Extension.CodeActionParts.Unbound }, released.Task) : null;
                try
                {
                    Ui.Run(window, AppActions.QuickFix, settle: false);
                    Ui.PumpUntil(() => window.GetVisualDescendants().OfType<Passenger.App.CSharp.ChoicePopup>().SingleOrDefault() is { } open && (popup = open) is not null,
                        $"the list after {after} opened before the server's first part came{(unboundHeld ? ", nor its refactorings that bind nothing" : "")}");
                    Assert.True(popup!.Coming?.English == App.CSharp.AssistWords.ComingOnceCompiled.English, $"The list opened before the project compiled says '{popup.Coming?.English}' of what is coming");
                    whileHeld();
                }
                finally
                {
                    released.TrySetResult();
                }
                Ui.WaitFor(() => popup!.Coming is null && unbound is not { IsCompleted: false }, $"the server's parts after {after} all come");
                Assert.True(window.Assist.Offered.Distinct().Count() == window.Assist.Offered.Count, $"The list after {after} lists a row twice: {string.Join("; ", window.Assist.Offered)}");
                answered();
            }

            HeldAt("new Unkn", () => Assert.True(window.Assist.Offered.FirstOrDefault() == "using Kept.Elsewhere;", $"Before the server answered, the list at Unknown offers [{string.Join("; ", window.Assist.Offered)}]"),
                () => Assert.True(!window.Assist.Offered.Contains("using Kept.Elsewhere;") && window.Assist.Offered.Count > 0,
                    $"Once the server answered at Unknown, the list offers [{string.Join("; ", window.Assist.Offered)}], the kept using no fix of its own"), unboundHeld: true);
            Ui.Press(window, "ESCAPE");
            Ui.WaitFor(() => File.ReadAllText(kept).Contains("\"System.Text\"", StringComparison.Ordinal) && !File.ReadAllText(kept).Contains("Kept.Elsewhere", StringComparison.Ordinal),
                "the project's types kept again from the server once its first part came");

            HeldAt("StringBui", () => Assert.True(window.Assist.Offered.FirstOrDefault() == "using System.Text;", $"Before the server answered, the list at StringBuilder offers [{string.Join("; ", window.Assist.Offered)}]"),
                () => Assert.True(window.Assist.Offered.FirstOrDefault() == "using System.Text;" && window.Assist.Offered.Count > 1,
                    $"Once the server answered at StringBuilder, the list offers [{string.Join("; ", window.Assist.Offered)}]"));
            Choose(window, "using System.Text;");
            Ui.WaitFor(() => editor.Document.Snapshot.ToString().StartsWith("using System.Text;", StringComparison.Ordinal), () => $"the kept using made by the server's fix ({window.Status})");

            editor.ApplyEdits([new TextEdit(0, editor.Document.Snapshot.Length, "static class Calls\n{\n    static int Larger() => System.Math.Max(1, 2);\n}\n".ReplaceLineEndings(editor.Document.LineEnding))],
                SelectionSet.Single(0));
            HeldAt("Max(1", () => Ui.PumpUntil(() => window.Assist.Offered.Count > 0, "the refactorings that bind nothing joining the list at a call's arguments before the server's first part"),
                () => { });
            Ui.Press(window, "ESCAPE");
        }
        finally
        {
            Passenger.Lsp.LspDocument.AsIfUncompiled = false;
            window.ApplySettings(lit);
            File.Delete(kept);
        }
    }

    /// <summary>An editor scrolled so a line stands with as much room <paramref name="under"/> it to the editor's foot.</summary>
    private static void StandUp(CodeEditor editor, int at, double under)
    {
        editor.ScrollTo(new Vector(0, editor.ScrollOffset.Y + editor.PointOf(at).Y + editor.LineHeight + under - editor.Bounds.Height));
        Ui.Settle();
    }

    /// <summary>A name two namespaces declare: the list holds their usings before Generate type's part comes, more than three
    /// actions, so its choices are a second list, and the one chosen there is made.</summary>
    private void A_fix_with_choices_offers_them_as_a_second_list_and_makes_the_one_chosen(MainWindow window)
    {
        Open(window, "Program.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument program = window.EditorArea.Active!;
        Ui.PlaceAfter(editor, "Helper.Twice(2);");
        window.KeyTextInput(" Timer gadget = null;");
        Ui.WaitFor(() => window.CSharpService!.For(program)!.Diagnostics.Any(d => d.Code?.ToString() == "CS0246"), "Timer's error");
        Ui.PlaceAfter(editor, "Tim");
        Ui.Run(window, AppActions.QuickFix);
        Ui.WaitFor(() => window.Assist.Offered.Contains("Generate type 'Timer'"), () => $"the offer to generate Timer, not: {string.Join("; ", window.Assist.Offered)}");
        Choose(window, "Generate type 'Timer'");

        Ui.WaitFor(() => window.Assist.Offered.Contains("Generate class 'Timer'"), "the choices Generate type offers");
        Assert.Contains("Generate nested class 'Timer'", window.Assist.Offered);
        Choose(window, "Generate class 'Timer'");
        Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("class Timer", StringComparison.Ordinal), "Timer to be generated");
        string text = editor.Document.Snapshot.ToString();
        Assert.True(text.Contains("}\n\ninternal class Timer\n{\n}", StringComparison.Ordinal), $"Timer was not generated beside Program:\n{text}");
    }

    /// <summary>Under System.Linq's using, FirstOrDefaultAsync on an IQueryable binds to .NET's AsyncEnumerable, which takes
    /// no IQueryable (CS0411), as EF Core's does without its using: Quick Fix offers the using of the namespace whose
    /// extension method takes it, and choosing it ends the error.</summary>
    private void A_call_bound_only_to_another_receivers_extension_method_is_offered_the_using_of_one_that_takes_its_own(MainWindow window)
    {
        Open(window, "Queried.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument queried = window.EditorArea.Active!;
        Ui.PlaceAfter(editor, "n > 1).FirstOrDefault");
        window.KeyTextInput("Async");
        bool Uninferred() => window.CSharpService!.For(queried)!.Diagnostics.Any(d => d.Code?.ToString() == "CS0411");
        Ui.WaitFor(Uninferred, "FirstOrDefaultAsync's error, AsyncEnumerable's taking no IQueryable");
        Ui.Run(window, AppActions.QuickFix);
        Ui.WaitFor(() => window.Assist.Offered.Contains("using Queries;"),
            () => $"Quick Fix to offer Queries' using, whose FirstOrDefaultAsync takes an IQueryable, where it offers only {string.Join("; ", window.Assist.Offered)}");
        Choose(window, "using Queries;");
        Ui.WaitFor(() => editor.Document.Snapshot.ToString().StartsWith("using System.Linq;\nusing Queries;\n", StringComparison.Ordinal),
            () => $"Queries' using to be written under System.Linq's:\n{editor.Document.Snapshot}");
        Ui.WaitFor(() => !Uninferred(), "the call to bind to Queries' FirstOrDefaultAsync once its using is written");
    }

    private const string ShelfFix = "Implement interface";

    /// <summary>Show Fixes and Refactorings open after the name of an interface a class typed at Program.cs's end has yet to
    /// implement, once it offers that and its Fix All.</summary>
    private CodeEditor FixesOfAnUnimplementedInterface(MainWindow window)
    {
        Open(window, "Program.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Selections = SelectionSet.Single(editor.Document.Snapshot.Length);
        editor.ApplyEdits([new TextEdit(editor.Document.Snapshot.Length, 0, "\ninterface IPricing\n{\n    int Price(int of);\n    string Name { get; }\n}\n\nclass Shelf : IPricing\n{\n}\n")]);
        Ui.PlaceAfter(editor, "class Shelf : IPricing");
        Ui.ShowFixes(window);
        Ui.WaitFor(() => window.Assist.Offered.Contains(ShelfFix) && window.Assist.Offered.Contains($"Fix All: {ShelfFix}"),
            () => $"the offers to implement IPricing, where it offers {string.Join("; ", window.Assist.Offered)}");
        Ui.Settle();
        return editor;
    }

    /// <summary>#3587: letters typed on the list of fixes leave the rows that hold them, the first chosen; Backspace takes one
    /// back, Escape all of them, the list still open, and the next Escape closes it; one no row holds leaves none, and typing
    /// goes on.</summary>
    private void Letters_typed_on_the_list_of_fixes_narrow_it_and_are_taken_back_before_it_closes(MainWindow window)
    {
        CodeEditor editor = FixesOfAnUnimplementedInterface(window);
        string[] all = [.. window.Assist.Offered];
        string text = editor.Document.Snapshot.ToString();
        string[] Holding(string typed) => [.. all.Where(title => title.Contains(typed, StringComparison.OrdinalIgnoreCase))];
        window.KeyTextInput("expl");
        Ui.Settle();
        Assert.True(Holding("expl").Length is > 0 and var few && few < all.Length && window.Assist.Offered.SequenceEqual(Holding("expl")),
            $"'expl' typed on [{string.Join("; ", all)}] leaves [{string.Join("; ", window.Assist.Offered)}]");
        // An emoji of four characters, which no row holds and one Backspace takes back.
        window.KeyTextInput("\U0001F44D\U0001F3FD");
        Ui.Settle();
        Assert.Empty(window.Assist.Offered);
        Ui.Press(window, "BACK_SPACE");
        Assert.Equal(Holding("expl"), window.Assist.Offered);
        Ui.Press(window, "ESCAPE");
        Assert.Equal(all, window.Assist.Offered);
        Ui.Press(window, "ESCAPE");
        Assert.True(window.Assist.Offered.Count == 0 && editor.IsFocused && editor.Document.Snapshot.ToString() == text,
            $"Escape with no letters typed left the list {(window.Assist.Offered.Count == 0 ? "closed" : "open")}, the file:\n{editor.Document.Snapshot}");
    }

    /// <summary>#3571: once Implement Interface is made the first body it wrote is selected, so what is typed takes the
    /// throw's place, and Undo puts the caret back after the interface's name; the list's Fix Alls stand after its fixes.</summary>
    private void Implement_interface_selects_the_first_body_it_leaves_to_write_and_undo_puts_the_caret_back(MainWindow window)
    {
        CodeEditor editor = FixesOfAnUnimplementedInterface(window);
        int caret = editor.Selections.Primary.Caret;
        string before = editor.Document.Snapshot.ToString();
        int wide = window.Assist.Offered.ToList().FindIndex(title => title.StartsWith("Fix All", StringComparison.Ordinal));
        Assert.True(wide > window.Assist.Offered.ToList().FindLastIndex(title => title.StartsWith("Implement", StringComparison.Ordinal)),
            $"A Fix All stands among the fixes: {string.Join("; ", window.Assist.Offered)}");
        Choose(window, ShelfFix);
        Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("NotImplementedException", StringComparison.Ordinal), "IPricing to be implemented");
        Ui.Settle();
        Selection chosen = editor.Selections.Primary;
        string written = editor.Document.Snapshot.ToString();
        string body = editor.Document.Snapshot.GetText(chosen.Start, chosen.Length);
        Assert.True(body.StartsWith("throw new", StringComparison.Ordinal) && body.TrimEnd(';').EndsWith("NotImplementedException()", StringComparison.Ordinal)
            && written.IndexOf("throw", StringComparison.Ordinal) == chosen.Start, $"Implement Interface left '{body}' selected in:\n{written}");
        Ui.Run(window, EditorActions.Undo);
        Assert.True(editor.Document.Snapshot.ToString() == before && editor.Selections.Primary == Selection.At(caret),
            $"Undo of Implement Interface left {editor.Selections.Primary}, not the caret at {caret}, in:\n{editor.Document.Snapshot}");
    }

    private void A_fix_the_language_server_will_not_make_once_chosen_says_why_in_the_status_bar(MainWindow window)
    {
        Open(window, "Program.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument program = window.EditorArea.Active!;
        Ui.PlaceAfter(editor, "Helper.Twice(2);");
        window.KeyTextInput(" int more = Helper.Thrice(2);");
        Ui.WaitFor(() => window.CSharpService!.For(program)!.Diagnostics.Any(d => d.Code?.ToString() == "CS0117"), "Thrice's error");
        Ui.PlaceAfter(editor, "Helper.Thr");
        Ui.Run(window, AppActions.QuickFix);
        Ui.WaitFor(() => window.Assist.Offered.Contains("Generate method 'Thrice'"), "the offer to generate Thrice");

        // The call is changed under the open list, so the server no longer has the fix it offered when it is chosen.
        int at = editor.Document.Snapshot.ToString().IndexOf("Thrice", StringComparison.Ordinal);
        editor.ApplyEdits([new TextEdit(at, "Thrice".Length, "Twice")]);
        Choose(window, "Generate method 'Thrice'");
        Ui.WaitFor(() => window.Status?.StartsWith("Generate method 'Thrice' was not applied", StringComparison.Ordinal) == true,
            $"the status bar to say the fix was not made (it says {window.Status})");
        Assert.StartsWith("Generate method 'Thrice' was not applied: the language server refused it: ", window.Status, StringComparison.Ordinal);
        Assert.DoesNotContain("Thrice(", File.ReadAllText(project.PathOf("Helper.cs")), StringComparison.Ordinal);
    }

    private void Fix_all_offers_its_scopes_and_fixes_every_occurrence_in_the_one_chosen(MainWindow window)
    {
        Open(window, "Loop.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument loop = window.EditorArea.Active!;
        Ui.PlaceAfter(editor, "int total = 0;");
        window.KeyTextInput(" int one = (int)1; int two = (int)2;");
        Ui.WaitFor(() => window.CSharpService!.For(loop)!.Diagnostics.Count(d => d.Code?.ToString() == "IDE0004") == 2, "both casts found redundant");
        Ui.PlaceAfter(editor, "(in");
        Ui.Run(window, AppActions.QuickFix);
        Ui.WaitFor(() => window.Assist.Offered.Contains("Fix All: Remove Unnecessary Cast"), "the offer to remove every such cast");
        Choose(window, "Fix All: Remove Unnecessary Cast");

        Ui.WaitFor(() => window.Assist.Offered.Contains("Document"), "the scopes Fix All may cover");
        Assert.Contains("Project", window.Assist.Offered);
        Assert.Contains("Solution", window.Assist.Offered);
        Choose(window, "Document");
        Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("int one = 1; int two = 2;", StringComparison.Ordinal), "both casts removed");
    }

    private void Fix_all_in_the_solution_reaching_a_file_not_open_is_undone_in_every_file_it_changed_at_once(MainWindow window)
    {
        string closed = project.PathOf("Casts.cs");
        string casts = File.ReadAllText(closed);
        Open(window, "Loop.cs");
        List<string> asked = [];
        window.Confirm = (title, _, _) =>
        {
            asked.Add(title);
            return Task.FromResult(true);
        };
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument loop = window.EditorArea.Active!;
        Ui.PlaceAfter(editor, "int total = 0;");
        window.KeyTextInput(" int one = (int)1;");
        string typed = editor.Document.Snapshot.ToString();
        Ui.WaitFor(() => window.CSharpService!.For(loop)!.Diagnostics.Any(d => d.Code?.ToString() == "IDE0004"), "the cast found redundant");
        Ui.PlaceAfter(editor, "(in");
        Ui.Run(window, AppActions.QuickFix);
        Ui.WaitFor(() => window.Assist.Offered.Contains("Fix All: Remove Unnecessary Cast"), "the offer to remove every such cast");
        Choose(window, "Fix All: Remove Unnecessary Cast");
        Ui.WaitFor(() => window.Assist.Offered.Contains("Solution"), "the scopes Fix All may cover");
        Choose(window, "Solution");
        Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("int one = 1;", StringComparison.Ordinal)
            && File.ReadAllText(closed).Contains("=> 3;", StringComparison.Ordinal), "the cast removed in the open file and in the one not open");

        editor.Focus();
        Ui.Run(window, EditorActions.Undo);
        Assert.Equal(["Undo"], asked);
        Assert.Equal(typed, editor.Document.Snapshot.ToString());
        string after = File.ReadAllText(closed);
        Assert.True(after == casts, $"Undo left the Fix All's change in Casts.cs, which was not open, with no way back but Local History:\n{after}");
        WaitHeld(window, closed, casts);
    }

    private void Through_mcp_an_action_with_choices_lists_them_asks_for_one_and_applies_the_one_named(MainWindow window, AppSettings defaults)
    {
        string programPath = project.PathOf("Program.cs");
        string source = File.ReadAllText(programPath);
        Open(window, "Program.cs");
        try
        {
            CodeEditor editor = window.EditorArea.CodeEditor;
            OpenDocument program = window.EditorArea.Active!;
            Ui.PlaceAfter(editor, "Helper.Twice(2);");
            window.KeyTextInput(" Foo gadget = null;");
            Ui.WaitFor(() => window.CSharpService!.For(program)!.Diagnostics.Any(d => d.Code?.ToString() == "CS0246"), "Foo's error");
            Passenger.App.Mcp.PassengerTools tools = new(window);
            int column = editor.Document.Snapshot.GetLineText(4).IndexOf("Foo", StringComparison.Ordinal) + 2;

            IReadOnlyList<string> offered = Await(tools.CodeActions("Program.cs", 5, column), "the actions");
            Assert.Contains("Generate type 'Foo' [quickfix], choices: Generate class 'Foo'; Generate nested class 'Foo'", offered);
            Task<string> unnamed = tools.ApplyCodeAction("Program.cs", 5, column, "Generate type 'Foo'");
            Ui.WaitFor(() => unnamed.IsCompleted, "the refusal");
            Assert.Contains("Generate nested class 'Foo'", Assert.IsType<ModelContextProtocol.McpException>(unnamed.Exception?.InnerException).Message, StringComparison.Ordinal);

            string applied = Await(tools.ApplyCodeAction("Program.cs", 5, column, "Generate type 'Foo'", choice: "Generate nested class 'Foo'"), "the action");
            Assert.Equal("Applied 'Generate type 'Foo'' (Generate nested class 'Foo') to 1 file", applied);
            string saved = File.ReadAllText(programPath);
            Assert.True(saved.Contains("    private class Foo\n    {\n    }\n}", StringComparison.Ordinal), $"Foo was not nested in Program, and saved:\n{saved}");
        }
        finally
        {
            ResetWindow(window, defaults);
            File.WriteAllText(programPath, source);
        }
    }

    /// <summary>Escape closes the code's lists of choices and its rename box wherever in the window the keys are: Show
    /// Fixes and Refactorings' list and the rename box once Find Action, closed, has given them back the keys they had, and
    /// Generate's once the Explorer has them, which keeps them; Generate's list and the rename box close on a click away
    /// too, renaming nothing.</summary>
    private void Escape_closes_the_lists_of_choices_and_the_rename_box_wherever_the_keys_are(MainWindow window)
    {
        Open(window, "Program.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "int res");
        editor.Focus();
        Ui.Run(window, AppActions.QuickFix);
        Ui.WaitFor(() => window.Assist.Offered.Count > 0, "Show Fixes and Refactorings' list for result");
        Ui.Run(window, AppActions.FindAction);
        Assert.NotNull(window.Popup);
        Ui.Press(window, "ESCAPE");
        Assert.True(window.Popup is null && window.Assist.Offered.Count > 0 && OfferedRow(window, window.Assist.Offered[0]).IsFocused,
            $"Find Action closed did not give Show Fixes and Refactorings' list back the keys on its chosen row (Find Action {(window.Popup is null ? "closed" : "open")}, "
            + $"the keys with {window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"}, the list offering {window.Assist.Offered.Count})");
        Ui.Press(window, "ESCAPE");
        Assert.True(window.Assist.Offered.Count == 0,
            $"Escape with the keys back in Show Fixes and Refactorings' list left it open: [{string.Join("; ", window.Assist.Offered)}]");

        window.OpenFile(project.PathOf("Point.cs"));
        Ui.Settle();
        string point = editor.Document.Snapshot.ToString();
        // Past the type, Generate says it has nothing to make in words of its own, never Refactor This's.
        editor.Selections = SelectionSet.Single(point.Length);
        Ui.Run(window, AppActions.Generate);
        Ui.WaitFor(() => window.Status == Passenger.App.CSharp.AssistWords.NothingToGenerateHere.Shown, () => $"Generate past the type to say it has nothing to generate, where the status bar says {window.Status}");
        Ui.PlaceAfter(editor, "public int X");
        Ui.Run(window, AppActions.Generate);
        Ui.WaitFor(() => window.Assist.Offered.Count > 0, "what can be generated");
        Ui.Run(window, AppActions.FocusExplorer);
        Assert.True(window.ExplorerView.Rows().IsKeyboardFocusWithin && window.Assist.Offered.Count > 0,
            $"Focus Explorer left the keys with {window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"} and Generate's list offering {window.Assist.Offered.Count}");
        Ui.Press(window, "ESCAPE");
        Assert.True(window.Assist.Offered.Count == 0, $"Escape in the Explorer left Generate's list open: [{string.Join("; ", window.Assist.Offered)}]");
        Assert.True(window.ExplorerView.Rows().IsKeyboardFocusWithin,
            $"Escape that closed Generate's list took the Explorer's keys to {window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"}");

        editor.Focus();
        Ui.Run(window, AppActions.Generate);
        Ui.WaitFor(() => window.Assist.Offered.Count > 0, "what can be generated, again");
        Ui.Click(editor, editor.PointOf(0) + new Point(1, editor.LineHeight / 2));
        Assert.True(window.Assist.Offered.Count == 0, $"A click in the editor away from Generate's list left it open: [{string.Join("; ", window.Assist.Offered)}]");

        Ui.PlaceAfter(editor, "public int Y");
        Ui.Run(window, AppActions.Rename);
        Ui.WaitFor(() => window.Assist.Renaming == "Y", "the rename box");
        window.KeyTextInput("Height");
        Ui.Click(editor, editor.PointOf(0) + new Point(1, editor.LineHeight / 2));
        Assert.True(window.Assist.Renaming is null, $"A click in the editor away from the rename box left it open, holding {window.Assist.Renaming}");
        Ui.PlaceAfter(editor, "public int Y");
        Ui.Run(window, AppActions.Rename);
        Ui.WaitFor(() => window.Assist.Renaming == "Y", "the rename box again");
        Ui.Run(window, AppActions.FindAction);
        Ui.Press(window, "ESCAPE");
        Assert.True(window.FocusManager?.GetFocusedElement() is TextBox && window.Assist.Renaming == "Y",
            $"Find Action closed did not give the rename box back the keys (the keys with {window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"}, the box holding {window.Assist.Renaming ?? "nothing"})");
        Ui.Press(window, "ESCAPE");
        Assert.True(window.Assist.Renaming is null, $"Escape with the keys back in the rename box left it open, holding {window.Assist.Renaming}");
        Ui.Settle();
        Assert.True(editor.Document.Snapshot.ToString() == point, $"The rename box closed by a click away or Escape renamed Y:\n{editor.Document.Snapshot}");
    }

    /// <summary>The row of the open list of choices that shows these words.</summary>
    private static ListBoxItem OfferedRow(MainWindow window, string title) =>
        window.GetVisualDescendants().OfType<ListBoxItem>().FirstOrDefault(row => row.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == title))
        ?? throw new Xunit.Sdk.XunitException($"No row of the list of choices shows {title}");

    /// <summary>Where the editor's layer of popups lies in its window.</summary>
    internal static Rect Layer(MainWindow window)
    {
        Canvas assist = window.EditorArea.AssistLayer;
        return new Rect(assist.TranslatePoint(default, window) ?? default, assist.Bounds.Size);
    }

    /// <summary>A card shown in the editor whole: inside its layer, every block of its words laid out across inside the card
    /// (a list of rows in it scrolls up and down); its blocks of words, in order.</summary>
    internal static IReadOnlyList<TextBlock> WholeInEditor(MainWindow window, Control card, string what)
    {
        Rect layer = Layer(window);
        Rect at = new(card.TranslatePoint(default, window) ?? default, card.Bounds.Size);
        Assert.True(layer.Inflate(0.5).Contains(at), $"{what} runs past the editor's edge, cut there: it lies at {at} in the editor at {layer}");
        List<TextBlock> words = [.. card.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && Said(t).Length > 0)];
        foreach (TextBlock said in words)
        {
            Rect lies = new(said.TranslatePoint(default, window) ?? default, said.Bounds.Size);
            Assert.True(lies.X >= at.X - 0.5 && lies.Right <= at.Right + 0.5 && said.TextLayout.Width <= said.Bounds.Width + 0.5,
                $"'{Said(said)}' runs past {what} at {at}: it lies at {lies}, {said.TextLayout.Width:0.#} wide");
        }
        return words;
    }

    /// <summary>A block's words: its text, or its runs' where it is drawn in runs (a card's code).</summary>
    private static string Said(TextBlock block) =>
        block.Text is { Length: > 0 } text ? text : string.Concat(block.Inlines?.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text) ?? []);

    private void Parameter_info_keeps_a_sentence_apart_from_a_parameter_its_documentation_names_straight_after_it(MainWindow window)
    {
        Open(window, "Joins.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "=> Join(");
        Ui.Run(window, AppActions.ParameterInfo);
        Ui.WaitFor(() => window.Assist.SignatureText?.Contains("is put between", StringComparison.Ordinal) == true, "Join's parameter info with its separator's documentation");
        string said = window.Assist.SignatureText!;
        Assert.True(said.Contains("The string to use as a separator. separator is put between values only.", StringComparison.Ordinal),
            $"Parameter Info runs the sentence into the parameter its documentation names after it, as though a word were missing:\n{said}");

        // .NET's own, when the reference pack has its documentation.
        if (!project.ReferencePackDownloaded)
        {
            Ui.Press(window, "ESCAPE");
            Ui.PlaceAfter(editor, "+ string.Join(");
            Ui.Run(window, AppActions.ParameterInfo);
            Ui.WaitFor(() => window.Assist.SignatureText?.Contains("IEnumerable<string?> values", StringComparison.Ordinal) == true, "String.Join's parameter info");
            said = window.Assist.SignatureText!;
            Assert.True(said.Contains("separator. separator is included", StringComparison.Ordinal) && !said.Contains("separator.separator", StringComparison.Ordinal),
                $"String.Join's Parameter Info reads 'separator.separator':\n{said}");
        }
    }

    /// <summary>A documentation comment's /// and tags, its attributes' names, their values and its words each take a colour
    /// of their own from the file's parse, four colours apart in either look; and the names a cref holds take the server's
    /// colours of what they name, as their declarations and calls have them.</summary>
    private void A_documentation_comments_tags_attributes_names_and_values_and_words_take_colours_of_their_own_and_a_crefs_names_keep_those_of_what_they_name(MainWindow window)
    {
        Open(window, "Worker.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        string text = editor.Document.Snapshot.ToString();
        TokenKind? KindAt(int offset) => editor.Highlighter!.GetSpans(editor.Document.Snapshot, offset, 1)
            .Where(s => s.Start <= offset && offset < s.End).Cast<SyntaxSpan?>().FirstOrDefault()?.Kind;
        int At(string code, int into = 0) => text.IndexOf(code, StringComparison.Ordinal) + into;
        (string Part, int Offset, TokenKind Kind)[] parts =
        [
            ("///", At("/// <summary>"), TokenKind.DocCommentTag), ("<summary>", At("<summary>Calls", 1), TokenKind.DocCommentTag),
            ("Calls", At("Calls <see"), TokenKind.DocComment), ("cref", At("cref="), TokenKind.DocCommentAttributeName),
            ("cref's quote", At("\"Worker.Reset"), TokenKind.DocCommentAttributeValue), ("/>", At("/> with"), TokenKind.DocCommentTag),
            ("name", At("name=\"count\""), TokenKind.DocCommentAttributeName), ("The reset count", At("The reset count"), TokenKind.DocComment),
        ];
        foreach ((string part, int offset, TokenKind kind) in parts)
        {
            Assert.True(KindAt(offset) == kind, $"The documentation comment's {part} is coloured as {KindAt(offset)}, not as {kind}");
        }
        foreach (ThemeVariant look in (ThemeVariant[])[ThemeVariant.Dark, ThemeVariant.Light])
        {
            Color[] colours = [.. ((string[])[TokenKeys.Syntax_DocComment, TokenKeys.Syntax_DocCommentTag, TokenKeys.Syntax_DocCommentAttributeName,
                TokenKeys.Syntax_DocCommentAttributeValue]).Select(key => editor.TryFindResource(key, look, out object? brush) && brush is ISolidColorBrush solid ? solid.Color : default)];
            Assert.True(colours.Distinct().Count() == 4, $"In {look} a documentation comment's words, tags, attributes' names and values share colours: {string.Join(", ", colours)}");
        }

        int worker = At("cref=\"Worker", "cref=\"".Length);
        int reset = worker + "Worker.".Length;
        Ui.WaitFor(() => KindAt(worker) == TokenKind.Class && KindAt(reset) == TokenKind.Method,
            () => $"the server's colours on the cref's names, which are {KindAt(worker)} and {KindAt(reset)}");
        Assert.Equal(KindAt(At("class Worker", "class ".Length)), KindAt(worker));
        Assert.Equal(KindAt(At("=> Reset", "=> ".Length)), KindAt(reset));
    }

    private void Documentation_shows_its_tags_in_the_hover_completion_and_parameter_cards_tags_written_escaped_too(MainWindow window)
    {
        Open(window, "Documented.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Uri guide = new("https://example.test/guide?x=1&y=2");

        Ui.PlaceAfter(editor, "return Documented.Ec");
        Ui.Run(window, AppActions.QuickDocumentation);
        Ui.WaitFor(() => window.Assist.HoverText?.Contains("Use the", StringComparison.Ordinal) == true, "Echo's documentation in hover");
        MarkdownText hover = AssertDocumentation(window.Assist.HoverCard!, "quantity", "guide", guide);
        string shown = hover.Shown.Replace('\u00A0', ' ');
        Assert.Contains("Related", hover.Shown, StringComparison.Ordinal);
        Assert.Contains("or null.", shown, StringComparison.Ordinal);
        Assert.Matches(@"Echo a value of type (?:T|int)\.\nSecond line\.", shown);
        Assert.Contains("• First step", window.Assist.HoverText, StringComparison.Ordinal);
        Assert.Contains("1. Return the input", window.Assist.HoverText, StringComparison.Ordinal);
        AssertExamples(window.Assist.HoverCard!);
        Assert.Contains(hover.Inlines!.OfType<Avalonia.Controls.Documents.Run>(), run => run.Text == "any value" && run.FontStyle == FontStyle.Italic);
        Assert.Contains(hover.Inlines!.OfType<Avalonia.Controls.Documents.Run>(), run => run.Text == "unchanged" && run.TextDecorations == TextDecorations.Underline);
        Assert.Contains(hover.Inlines!.OfType<Avalonia.Controls.Documents.Run>(), run => run.Text == "<b>literal</b>");
        Ui.Click(hover, hover.PointOf(guide));
        Assert.Equal(guide, window.Browsed.LastOrDefault());
        Ui.Press(window, "ESCAPE");

        // What the documentation names is a link to it, a keyword it names alone code (#2415).
        Ui.Run(window, AppActions.QuickDocumentation);
        Ui.WaitFor(() => window.Assist.HoverText?.Contains("Use the", StringComparison.Ordinal) == true, "Echo's documentation in hover again");
        MarkdownText[] blocks = [.. window.Assist.HoverCard!.GetVisualDescendants().OfType<MarkdownText>()];
        (string Words, Uri Target)[] symbols = [.. blocks.SelectMany(b => b.Links).Where(l => l.Target.Scheme == Passenger.Roslyn.Extension.SymbolLinks.Scheme)];
        string[] named = [.. symbols.Select(l => l.Words)];
        // The cref is written as its minimal name, Documented.Related(), each name in it a link to its own symbol, then the parameter given words.
        Assert.True(named.Length == 5 && named[0] == "Documented" && named[1] == "Related" && named[2] == "value" && named[3] is "T" or "int" && named[4] == "value",
            $"The documentation's cref, paramref, typeparamref and the parameter it gives words to are links [{string.Join(", ", named)}]");
        Avalonia.Controls.Documents.Run[] runs = [.. blocks.SelectMany(b => b.Inlines!.OfType<Avalonia.Controls.Documents.Run>())];
        FontFamily code = runs.First(run => run.Text == "<b>literal</b>").FontFamily;
        Assert.Contains(runs, run => run.Text == "null" && run.FontFamily == code);
        MarkdownText related = blocks.First(b => b.Links.Any(l => l.Words == "Related"));
        Ui.Click(related, related.PointOf(symbols[1].Target));
        Ui.WaitFor(() => editor.CaretPosition.Line == editor.Document.Snapshot.GetLineFromOffset(editor.Document.Snapshot.ToString().IndexOf("int Related()", StringComparison.Ordinal)),
            "the caret at Related's declaration");
        Assert.Null(window.Assist.HoverCard);

        Ui.PlaceAfter(editor, "public static int Run()\n    {\n");
        window.KeyTextInput("        Documented");
        window.KeyTextInput(".");
        Ui.WaitFor(() => window.Assist.IsCompletionOpen, "members of Documented");
        window.KeyTextInput("Ech");
        Ui.WaitFor(() => window.Assist.ItemDocumentation?.Contains("Use the", StringComparison.Ordinal) == true, "Echo's documentation in completion");
        AssertDocumentation(window.Assist.ItemCard!, "quantity", "guide", guide);
        AssertExamples(window.Assist.ItemCard!);
        Ui.Press(window, "ESCAPE");

        Ui.PlaceAfter(editor, "return Documented.Echo(");
        Ui.Run(window, AppActions.ParameterInfo);
        Ui.WaitFor(() => window.Assist.SignatureText?.Contains("The value", StringComparison.Ordinal) == true, "Echo's parameter documentation");
        AssertDocumentation(window.Assist.SignatureCard!, "value", "parameter guide", guide);
        AssertRows(window.Assist.SignatureText!, "T", "The input type");

        // A table's row: its term, a dash and its description, a line of their own.
        static void AssertRows(string said, params string[] cells)
        {
            for (int i = 0; i < cells.Length; i += 2)
            {
                Assert.Matches($@"(?m)^{System.Text.RegularExpressions.Regex.Escape(cells[i])} *– *{System.Text.RegularExpressions.Regex.Escape(cells[i + 1])}$", said.Replace('\u00A0', ' '));
            }
        }

        static void AssertExamples(Border card)
        {
            ColouredCode[] blocks = [.. card.GetVisualDescendants().OfType<ColouredCode>()];
            ColouredCode example = Assert.Single(blocks, block => block.Code == "string text = Echo(\"hello\");");
            IBrush keyword = Tokens.Brush(card, TokenKeys.Syntax_Keyword);
            IBrush text = Tokens.Brush(card, TokenKeys.Syntax_String);
            Ui.WaitFor(() => example.Runs.Any(run => run.Text == "string" && run.Foreground == keyword)
                && example.Runs.Any(run => run.Text == "\"hello\"" && run.Foreground == text), "the example's C# keyword and string colours");

            ColouredCode log = Assert.Single(blocks, block => block.Code == "[INFO] Worker ready");
            Assert.Null(log.Language);
            Assert.Empty(log.Runs);
            AssertRows(string.Join('\n', card.GetVisualDescendants().OfType<MarkdownText>().Select(words => words.Shown)),
                "Input", "Result", "hello", "The same string", "42", "The same integer");
        }

        static MarkdownText AssertDocumentation(Border card, string bold, string label, Uri target)
        {
            MarkdownText words = Assert.Single(card.GetVisualDescendants().OfType<MarkdownText>(), block => block.Links.Contains((label, target)));
            Assert.Contains(words.Inlines!.OfType<Avalonia.Controls.Documents.Run>(), run => run.Text == bold && run.FontWeight == FontWeight.Bold);
            Assert.DoesNotContain("<see", words.Shown, StringComparison.Ordinal);
            return words;
        }
    }

    /// <summary>Each line of a card's words ends only where the next word would run past it, before a name the server links
    /// too, whose space it writes as a no-break one (#3110).</summary>
    private static void AssertLinesFilled(Border card)
    {
        foreach (MarkdownText block in card.GetVisualDescendants().OfType<MarkdownText>().Where(b => b.IsEffectivelyVisible))
        {
            string shown = block.Shown;
            foreach (TextLine line in block.TextLayout.TextLines)
            {
                int next = line.FirstTextSourceIndex + line.Length;
                if (next >= shown.Length || shown[next - 1] == '\n')
                {
                    continue;
                }
                int length = shown.AsSpan(next).IndexOfAny(' ', '\u00A0', '\n') is var end and >= 0 ? end : shown.Length - next;
                double word = block.TextLayout.HitTestTextRange(next, length).Sum(run => run.Width);
                Assert.True(line.WidthIncludingTrailingWhitespace + word > block.Bounds.Width - 1,
                    $"A line of the card ends {line.Width:0.#} along its {block.Bounds.Width:0.#}, where its next word '{shown.Substring(next, length)}', {word:0.#} wide, still fits:\n{shown}");
            }
        }
    }

    /// <summary>Quick Documentation says a method's whole documentation (#2860): its type parameter's and each parameter's
    /// words, what it returns, its exception's words, its remarks, its example drawn as C# and what it says to see also, each
    /// part under its heading in that order, a parameter's name a link. The pointer's card grows into it at its Show Full
    /// Documentation link, clicked or reached by Tab, the keys kept, or at once by Settings (#2963); one whose whole says no
    /// more than a hover offers none. Each writes an exception's type as C# does (#2973).</summary>
    private void Quick_documentation_says_a_methods_whole_documentation_each_part_under_its_heading_which_the_hover_card_grows_into_at_its_link_or_by_settings(MainWindow window)
    {
        Open(window, "Documented.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "public static int Sca");
        Ui.Run(window, AppActions.QuickDocumentation);
        Ui.WaitFor(() => window.Assist.HoverText?.Contains("Rounds toward zero.", StringComparison.Ordinal) == true,
            () => $"Scale's whole documentation at Quick Documentation, not {window.Assist.HoverText ?? "no card"}");
        string said = window.Assist.HoverText!.Replace('\u00A0', ' ');
        string[] parts = ["Scales a value.", "Type parameters", "TUnit – The unit it is measured in.", "Parameters", "value – The value to scale.",
            "factor – How many times over.", "Returns", "The value scaled.", "Exceptions", "ArgumentOutOfRangeException – The factor is below zero.",
            "Remarks", "Rounds toward zero.", "Example", "int twice = Scale<int>(2, 2);", "See also", "Related"];
        int[] at = [.. parts.Select(part => said.IndexOf(part, StringComparison.Ordinal))];
        Assert.True(at.All(i => i >= 0) && at.SequenceEqual(at.Order()),
            $"Quick Documentation says Scale's documentation otherwise than [{string.Join(" | ", parts)}], in that order:\n{said}");
        Border card = window.Assist.HoverCard!;
        ColouredCode example = Assert.Single(card.GetVisualDescendants().OfType<ColouredCode>(), c => c.Code == "int twice = Scale<int>(2, 2);");
        Assert.True(example.Language == Passenger.Languages.Language.CSharp.Name, $"The example is drawn as {example.Language ?? "plain text"}, not C#");
        MarkdownText factor = Assert.Single(card.GetVisualDescendants().OfType<MarkdownText>(), b => b.Shown.StartsWith("factor", StringComparison.Ordinal));
        Assert.True(factor.Links.Any(l => l.Words == "factor") && factor.Inlines!.OfType<Avalonia.Controls.Documents.Run>().Any(run => run.Text == "over" && run.FontWeight == FontWeight.Bold),
            $"factor's words show without its name's link or their bold: {factor.Shown}");
        AssertThrown(card, "Quick Documentation");
        MarkdownText remarks = Assert.Single(card.GetVisualDescendants().OfType<MarkdownText>(), b => b.Shown.StartsWith("Rounds toward zero.", StringComparison.Ordinal));
        Assert.True(remarks.TextLayout.TextLines.Count > 1 && remarks.Shown.Contains("ConfiguredValueTaskAwaiter", StringComparison.Ordinal),
            $"Scale's remarks show on {remarks.TextLayout.TextLines.Count} line, so they hold no wrapping before a long name: {remarks.Shown}");
        AssertLinesFilled(card);
        Ui.Press(window, "ESCAPE");

        int name = editor.Document.Snapshot.ToString().IndexOf("Scale<TUnit>", StringComparison.Ordinal) + 2;
        Ui.RestOn(editor, name);
        Ui.WaitFor(() => window.Assist.HoverText?.Contains("Scales a value.", StringComparison.Ordinal) == true, "Scale's hover card under the pointer");
        string hovered = window.Assist.HoverText!;
        Assert.True(!hovered.Contains("How many times over", StringComparison.Ordinal) && !hovered.Contains("The factor is below zero", StringComparison.Ordinal)
            && !hovered.Contains("int twice", StringComparison.Ordinal), $"The hover card says the whole documentation, as only Quick Documentation does:\n{hovered}");
        Border compact = window.Assist.HoverCard!;
        Button expand = Assert.Single(compact.GetVisualDescendants().OfType<Button>(), IsExpandButton);
        Ui.Click(expand);
        Ui.WaitFor(() => window.Assist.HoverText?.Contains("int twice", StringComparison.Ordinal) == true, "the clicked hover's example");
        Assert.Same(compact, window.Assist.HoverCard);
        Assert.Single(compact.GetVisualDescendants().OfType<ColouredCode>(), c => c.Code == "int twice = Scale<int>(2, 2);");
        Assert.DoesNotContain(compact.GetVisualDescendants().OfType<Button>(), IsExpandButton);
        AssertThrown(compact, "the grown hover card");
        Assert.True(compact.IsKeyboardFocusWithin || editor.IsKeyboardFocusWithin,
            $"The keys went nowhere as Show Full Documentation's link left the grown card, but to {window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"}");
        Ui.Press(window, "ESCAPE");
        Ui.WaitFor(() => window.Assist.HoverCard is null, "the grown card gone at Escape");

        Assert.False(window.Settings.FullDocumentationOnHover);
        HoverAgain();
        Ui.WaitFor(() => window.Assist.HoverCard?.GetVisualDescendants().OfType<Button>().Any(IsExpandButton) == true, "the next hover's expand button");
        Assert.DoesNotContain("int twice", window.Assist.HoverText, StringComparison.Ordinal);
        Border keyed = window.Assist.HoverCard!;
        MarkdownText summary = keyed.GetVisualDescendants().OfType<MarkdownText>().First(words => words.Shown.Contains("Scales a value.", StringComparison.Ordinal));
        Ui.Click(summary, new Point(4, summary.TextLayout.TextLines[0].Height / 2));
        Button stepped = Assert.Single(keyed.GetVisualDescendants().OfType<Button>(), IsExpandButton);
        for (int i = 0; i < 20 && !stepped.IsFocused; i++)
        {
            Ui.Press(window, "TAB");
        }
        Assert.True(stepped.IsFocused, $"Tab in the card never stepped to Show Full Documentation, stopping at {window.Assist.HoverLink ?? "no link"}");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => window.Assist.HoverText?.Contains("int twice", StringComparison.Ordinal) == true, "the hover grown whole at Enter");
        Assert.True(keyed.IsKeyboardFocusWithin, "The card grown whole at Enter let go of the keys it had, which went nowhere");
        Ui.Press(window, "ESCAPE");
        Ui.WaitFor(() => window.Assist.HoverCard is null, "the card grown by keys gone at Escape");
        HoverAgain(editor.Document.Snapshot.ToString().IndexOf("Doubled(int", StringComparison.Ordinal) + 2);
        Ui.WaitFor(() => window.Assist.HoverText?.Contains("Twice the value.", StringComparison.Ordinal) == true, "Doubled's hover card, its summary and what it returns");
        Assert.DoesNotContain(window.Assist.HoverCard!.GetVisualDescendants().OfType<Button>(), IsExpandButton);

        window.ApplySettings(window.Settings with { FullDocumentationOnHover = true });
        HoverAgain();
        Ui.WaitFor(() => window.Assist.HoverText?.Contains("int twice", StringComparison.Ordinal) == true, "the automatic hover's example");
        Border automatic = window.Assist.HoverCard!;
        Assert.Single(automatic.GetVisualDescendants().OfType<ColouredCode>(), c => c.Code == "int twice = Scale<int>(2, 2);");
        Assert.DoesNotContain(automatic.GetVisualDescendants().OfType<Button>(), IsExpandButton);

        void HoverAgain(int? at = null)
        {
            window.MouseMove(new Point(1, 1), Avalonia.Input.RawInputModifiers.None);
            Ui.WaitFor(() => window.Assist.HoverCard is null, "the previous hover dismissed");
            Ui.RestOn(editor, at ?? name);
        }

        static bool IsExpandButton(Button button) => ShownWords.Of(button, ContentControl.ContentProperty)?.English == "Show Full Documentation";

        // The exception's type written as C# writes it, its own name a link to it, with nothing of its namespace (#2973).
        static void AssertThrown(Border card, string where)
        {
            MarkdownText thrown = Assert.Single(card.GetVisualDescendants().OfType<MarkdownText>(), b => b.Shown.Contains("The factor is below zero", StringComparison.Ordinal));
            Assert.True(thrown.Shown.Replace('\u00A0', ' ') == "ArgumentOutOfRangeException – The factor is below zero." && thrown.Links.Any(l => l.Words == "ArgumentOutOfRangeException"),
                $"{where} writes Scale's exception otherwise than C# writes its type, a link to it: {thrown.Shown}");
        }
    }

    private static T Await<T>(Task<T> task, string what) => Ui.Await(task, what, TimeSpan.FromSeconds(30));

    /// <summary>Chooses an item of the open list of choices by its words, with the keys a person would press.</summary>
    private static void Choose(MainWindow window, string item)
    {
        int at = window.Assist.Offered.ToList().IndexOf(item);
        Assert.True(at >= 0, $"{item} is not offered: {string.Join("; ", window.Assist.Offered)}");
        Ui.Settle();
        for (int i = 0; i < at; i++)
        {
            Ui.Press(window, "DOWN");
        }
        Ui.Press(window, "ENTER");
    }

    private void Renaming_a_file_to_match_its_type_with_unsaved_edits_leaves_one_file_of_the_new_name_holding_them()
    {
        string foo = project.PathOf("Foo.cs");
        string bar = project.PathOf("Bar.cs");
        project.Write("Foo.cs", "class Bar\n{\n}\n");
        MainWindow window = project.Open("Foo.cs");
        try
        {
            CodeEditor editor = window.EditorArea.CodeEditor;
            OpenDocument document = window.EditorArea.Active!;
            Ui.PlaceAfter(editor, "{");
            window.KeyTextInput(" public int Edited; ");
            Ui.PlaceAfter(editor, "class B");
            Ui.Run(window, AppActions.QuickFix);
            Ui.WaitFor(() => window.Assist.Offered.Contains("Rename file to Bar.cs"), "the offer to rename the file");
            for (int i = window.Assist.Offered.ToList().IndexOf("Rename file to Bar.cs"); i > 0; i--)
            {
                Ui.Press(window, "DOWN");
            }
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => !File.Exists(foo), "Foo.cs to be renamed");

            Assert.True(File.ReadAllText(bar) == "class Bar\n{ public int Edited; \n}\n", "Bar.cs does not hold the edits made before the rename");
            Assert.True(ReferenceEquals(document, Assert.Single(window.EditorArea.Documents)), "The renamed file's tab did not move to Bar.cs");
            Assert.Equal(PathNames.Canonical(bar), document.Path);
            Assert.Equal("Bar.cs", window.EditorArea.Active?.Name);
            Assert.EndsWith("/Bar.cs", window.CSharpService?.For(document)?.Lsp?.Uri, StringComparison.Ordinal);

            window.KeyTextInput("// ");
            window.EditorArea.SaveAll();
            Assert.False(File.Exists(foo), "Saving the moved file wrote Foo.cs back");
            Assert.StartsWith("class B// ar", File.ReadAllText(bar), StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
            File.Delete(foo);
            File.Delete(bar);
        }
    }

    /// <summary>The hints in one window: types the code leaves out show after their names, a hint's card says what its
    /// type is, from the data each hint keeps as the bytes the server gave and nothing more, and Settings turns type name
    /// hints off and on again, parameter name hints staying; the caret steps
    /// across a hint as one place and typing at a name keeps its type after it; and a literal argument shows its
    /// parameter's name before it, the text after making room, until Settings turns them off.</summary>
    private void Type_and_parameter_name_hints_show_where_Rider_shows_them_make_room_step_as_one_place_and_go_with_Settings(MainWindow window)
    {
        Open(window, "Inferred.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        string code = editor.Document.Snapshot.ToString();
        int After(string text) => code.IndexOf(text, StringComparison.Ordinal) + text.Length;
        Ui.WaitFor(() => editor.InlayHints.Any(h => h.Kind == InlayHintKind.Type), "the type name hints");
        Assert.DoesNotContain(editor.InlayHints, h => h.Data is Passenger.App.CSharp.CSharpDocument.InterceptedCall);

        // None where the code shows the type: new List<int>(), a declared Func, a declared List.
        Assert.Equal(
            [
                (":int", After("var total")),
                (":int", After("ForEach(item")),
                ("List<int>", After("Count(new")),
                (":int", After("var (first")),
                (":string", After("var (first, second")),
            ],
            editor.InlayHints.Where(h => h.Kind == InlayHintKind.Type).Select(h => (h.Label, h.Offset)));
        Assert.Equal(["width:", "height:"], editor.InlayHints.Where(h => h.Kind == InlayHintKind.Parameter).Select(h => h.Label));

        double Step(int offset) => editor.PointOf(offset + 1).X - editor.PointOf(offset).X;
        double character = Step(After("var tot"));
        Assert.True(Step(After("var total")) > character * 3, $"'total' and ' =' stand {Step(After("var total"))} apart against a character's {character}");

        Point hint = editor.PointOf(After("var total")) + new Point(character * 1.5, editor.LineHeight / 2);
        window.MouseMove(editor.TranslatePoint(hint, window)!.Value, Avalonia.Input.RawInputModifiers.None);
        Ui.WaitFor(() => window.Assist.HoverText is not null, "the hint's hover card");
        Assert.Contains("Int32", window.Assist.HoverText, StringComparison.Ordinal);
        Passenger.Lsp.LspInlayHint[] given = [.. editor.InlayHints.Select(h => h.Data).OfType<Passenger.Lsp.LspInlayHint>()];
        (long held, string most) = HeldBytes.Of(given, _ => false);
        long data = given.Sum(h => (long)(h.Data?.Utf8.Length ?? 0));
        Assert.True(held - data < 300L * given.Length, $"Each of the server's {given.Length} hints holds {(held - data) / given.Length:N0} bytes beside its data's own "
            + $"{data / given.Length:N0} ({most}), where its place, its words and its data's bytes alone take under 300: a file of a thousand calls holds a thousand");
        window.MouseMove(new Point(1, 1), Avalonia.Input.RawInputModifiers.None);
        Ui.Settle();

        int name = After("var total");
        int argument = code.IndexOf("Of(3", StringComparison.Ordinal) + "Of(".Length;
        Assert.True(window.Settings.TypeHints, "Type name hints are not on by default");
        SettingsDialog dialog = window.ShowSettings();
        Ui.Settle();
        dialog.Query = "type name hints";
        Ui.Settle();
        Assert.Equal(SettingsDialog.AnalysisPage, dialog.Page);
        Assert.Contains("Show type name hints", dialog.Shown);
        dialog.Change(s => s with { TypeHints = false });
        dialog.Ok();
        Ui.Settle();
        Assert.Equal(character, Step(name), 3);
        Assert.True(Step(argument - 1) > character * 4, "Turning type name hints off took the parameter name hints too");
        dialog = window.ShowSettings();
        Ui.Settle();
        dialog.Change(s => s with { TypeHints = true });
        dialog.Ok();
        Ui.Settle();
        Assert.True(Step(name) > character * 3, "Type name hints turned on again did not come back");

        Ui.WaitFor(() => editor.InlayHints.Any(h => h.Kind == InlayHintKind.Type && h.Offset == name), "the hint after 'total'");
        double nameEnd = editor.PointOf(name - 1).X + character;
        double Caret() => editor.PointOf(editor.Selections.Primary.Caret).X;
        Ui.PlaceAfter(editor, "var tota");

        Ui.Press(window, "Right");
        Assert.Equal(name, editor.Selections.Primary.Caret);
        Assert.Equal(nameEnd, Caret(), 1);
        Ui.Press(window, "Right");
        Assert.Equal(name, editor.Selections.Primary.Caret);
        double pastHint = Caret();
        Assert.True(pastHint > nameEnd + 20, $"Right from before the hint left the caret at {pastHint}, the name ending at {nameEnd}");
        Ui.Press(window, "Right");
        Assert.Equal(name + 1, editor.Selections.Primary.Caret);

        Ui.Press(window, "Left");
        Assert.Equal((name, pastHint), (editor.Selections.Primary.Caret, Caret()));
        Ui.Press(window, "Left");
        Assert.Equal(name, editor.Selections.Primary.Caret);
        Assert.Equal(nameEnd, Caret(), 1);
        Ui.Press(window, "Left");
        Assert.Equal(name - 1, editor.Selections.Primary.Caret);

        Ui.PlaceAfter(editor, "Area.Of");
        double parenthesis = Caret();
        Ui.Press(window, "Right");
        Assert.Equal(argument, editor.Selections.Primary.Caret);
        double beforeWidth = Caret();
        Assert.True(beforeWidth - parenthesis < 20, $"Right past the parenthesis left the caret {beforeWidth - parenthesis} on, past 'width:'");
        Ui.Press(window, "Right");
        Assert.Equal(argument, editor.Selections.Primary.Caret);
        Assert.True(Caret() - beforeWidth > 20, "Right before 'width:' did not step the caret past it");

        editor.Selections = SelectionSet.Single(name);
        window.KeyTextInput("s");
        Assert.Contains(editor.InlayHints, h => h.Kind == InlayHintKind.Type && h.Offset == name + 1 && h.Label == ":int");
        Assert.Equal(name + 1, editor.Selections.Primary.Caret);
        Assert.Equal(nameEnd + character, Caret(), 1);

        window.OpenFile(project.PathOf("Area.cs"));
        Ui.Settle();
        int literal = editor.Document.Snapshot.ToString().IndexOf("Of(3, 4)", StringComparison.Ordinal) + "Of(".Length;
        Ui.WaitFor(() => editor.InlayHints.Count == 2, "the parameter name hints");
        Assert.Equal([("width:", literal), ("height:", literal + "3, ".Length)], editor.InlayHints.Select(h => (h.Label, h.Offset)));

        character = Step(literal);
        Assert.True(Step(literal - 1) > character * 4, $"{Step(literal - 1)} against a character's {character}");

        editor.ShowParameterHints = false;
        Assert.Equal(character, Step(literal - 1), 3);
    }

    /// <summary>With Settings showing neither kind of hint, typing with pauses asks the server for none, though each pause
    /// still pulls the file's diagnostics; turning parameter name hints on brings them at once, the server asked for that
    /// kind alone, and turning type name hints on brings those too. Counted in the protocol's own trace.</summary>
    private void With_both_kinds_of_hint_off_no_hints_are_asked_for_and_turning_one_on_brings_its_hints_at_once(MainWindow window)
    {
        Open(window, "Inferred.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        string code = editor.Document.Snapshot.ToString();
        int name = code.IndexOf("var total", StringComparison.Ordinal) + "var total".Length;
        Ui.WaitFor(() => editor.InlayHints.Any(h => h.Kind == InlayHintKind.Type), "the type name hints");
        int server = window.CSharpService!.Session!.Server.ProcessId;
        int hintsAsked = 0;
        int pulls = 0;
        void Count() => Passenger.Lsp.LanguageServer.Trace = (from, message) =>
        {
            if (from == server && message.StartsWith("-->", StringComparison.Ordinal))
            {
                if (message.Contains($"\"{Passenger.Lsp.LspMethods.InlayHint}\"", StringComparison.Ordinal))
                {
                    Interlocked.Increment(ref hintsAsked);
                }
                else if (message.Contains($"\"{Passenger.Lsp.LspMethods.DocumentDiagnostic}\"", StringComparison.Ordinal))
                {
                    Interlocked.Increment(ref pulls);
                }
            }
        };
        void Change(Func<AppSettings, AppSettings> change) => window.ApplySettings(change(window.Settings));
        try
        {
            Change(s => s with { ParameterHints = false, TypeHints = false });
            Count();
            Ui.Settle();
            Assert.True(editor.InlayHints.Count == 0, $"With both kinds of hint off the file still holds {editor.InlayHints.Count} hints");

            Ui.PlaceAfter(editor, "var total = Area.Of(3, 4);");
            editor.Focus();
            for (int i = 0; i < 3; i++)
            {
                int pulled = Volatile.Read(ref pulls);
                window.KeyTextInput($" total += Area.Of({i}, 2);");
                Ui.Settle();
                Assert.True(Volatile.Read(ref pulls) > pulled, $"The pause after statement {i + 1} pulled no diagnostics");
            }
            Assert.True(Volatile.Read(ref hintsAsked) == 0, $"With both kinds of hint off, three pauses in typing asked the server for hints {hintsAsked} times");
            Assert.True(editor.InlayHints.Count == 0, $"With both kinds of hint off the file holds {editor.InlayHints.Count} hints");

            Change(s => s with { ParameterHints = true });
            Ui.WaitFor(() => editor.InlayHints.Count(h => h.Label == "width:") == 4, "the four calls' parameter name hints, once they were turned on");
            Assert.True(Volatile.Read(ref hintsAsked) > 0, "Parameter name hints came without the server being asked for them");
            Assert.True(editor.InlayHints.All(h => h.Kind == InlayHintKind.Parameter),
                $"With type name hints off the server still made {string.Join(", ", editor.InlayHints.Where(h => h.Kind != InlayHintKind.Parameter).Select(h => h.Label))}");

            Change(s => s with { TypeHints = true });
            Ui.WaitFor(() => editor.InlayHints.Any(h => h.Kind == InlayHintKind.Type && h.Offset == name && h.Label == ":int"),
                "the type name hint after 'total', once they were turned on");
        }
        finally
        {
            Passenger.Lsp.LanguageServer.Trace = null;
        }
    }

    private void Extend_selection_grows_through_the_code_around_the_caret_and_shrink_takes_it_back(MainWindow window)
    {
        Open(window, "Loop.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "            to");
        string Selected() => editor.Document.Snapshot.GetText(editor.Selections.Primary.Start, editor.Selections.Primary.Length);
        List<string> grown = [];
        for (int i = 0; i < 6; i++)
        {
            Ui.Run(window, AppActions.ExtendSelection);
            grown.Add(Selected());
        }
        Assert.Equal("total", grown[0]);
        Assert.Equal("total += i * 2", grown[1]);
        Assert.Equal("total += i * 2;", grown[2]);
        Assert.StartsWith("{", grown[3], StringComparison.Ordinal);
        Assert.StartsWith("for (", grown[4], StringComparison.Ordinal);
        Assert.StartsWith("int total = 0;", grown[5], StringComparison.Ordinal);
        Assert.EndsWith("return total;", grown[5], StringComparison.Ordinal);

        Ui.Run(window, AppActions.ShrinkSelection);
        Ui.Run(window, AppActions.ShrinkSelection);
        Assert.Equal(grown[3], Selected());
        for (int i = 0; i < 4; i++)
        {
            Ui.Run(window, AppActions.ShrinkSelection);
        }
        Assert.True(editor.Selections.Primary.IsEmpty);
    }

    /// <summary>Live and postfix templates in one window: an abbreviation and Tab become a live template where it
    /// belongs (prop in a type's body, cw in a method's); a live template fills every place of a variable at once, Tab
    /// goes on and back, and a caret moved away ends it; and a postfix template after an expression and a dot wraps it
    /// where it fits, asking which expression when more than one could be meant.</summary>
    private void Live_and_postfix_templates_expand_where_they_belong_fill_their_variables_and_wrap_what_they_follow(MainWindow window)
    {
        Open(window, "Point.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        string Text() => editor.Document.Snapshot.ToString();
        string Selected() => editor.Document.Snapshot.GetText(editor.Selections.Primary.Start, editor.Selections.Primary.Length);
        Ui.PlaceAfter(editor, "public int Y { get; }");
        editor.Focus();
        Ui.Press(window, "ENTER");
        window.KeyTextInput("prop");
        Ui.Settle();
        Ui.Press(window, "TAB");
        Assert.True(editor.IsInSnippet);
        Assert.Contains("    public int Name { get; set; }", Text(), StringComparison.Ordinal);
        Assert.Equal("int", Selected());
        window.KeyTextInput("string");
        Ui.Press(window, "TAB");
        window.KeyTextInput("Label");
        Ui.Press(window, "TAB");
        Assert.False(editor.IsInSnippet);
        Assert.Contains("    public string Label { get; set; }\n}", Text(), StringComparison.Ordinal);

        window.OpenFile(project.PathOf("Loop.cs"));
        Ui.Settle();
        Ui.PlaceAfter(editor, "int total = 0;");
        editor.Focus();
        Ui.Press(window, "ENTER");
        window.KeyTextInput("cw");
        Ui.Settle();
        Ui.Press(window, "TAB");
        Assert.Contains("        Console.WriteLine();\n", Text(), StringComparison.Ordinal);
        Assert.Equal(Text().IndexOf("Console.WriteLine(", StringComparison.Ordinal) + "Console.WriteLine(".Length, editor.Selections.Primary.Caret);
        Ui.Press(window, "ESCAPE");

        Ui.PlaceAfter(editor, "int total = 0;");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("for");
        Ui.Settle();
        Ui.Press(window, "TAB");
        Assert.True(editor.IsInSnippet);
        Assert.Equal(3, editor.Selections.Count);
        window.KeyTextInput("row");
        Assert.Contains("        for (int row = 0; row < length; row++)\n        {\n", Text(), StringComparison.Ordinal);
        Ui.Press(window, "TAB");
        Assert.Equal("length", Selected());
        window.KeyTextInput("rows");
        Ui.Press(window, "shift TAB");
        Assert.Equal(3, editor.Selections.Count);
        Ui.Press(window, "TAB");
        Ui.Press(window, "TAB");
        Assert.False(editor.IsInSnippet);
        string loop = "        for (int row = 0; row < rows; row++)\n        {\n            \n        }\n";
        Assert.Contains(loop, Text(), StringComparison.Ordinal);
        Assert.Equal(Text().IndexOf(loop, StringComparison.Ordinal) + loop.IndexOf("            \n", StringComparison.Ordinal) + 12, editor.Selections.Primary.Caret);

        Ui.Press(window, "ENTER");
        window.KeyTextInput("thr");
        Ui.Settle();
        Ui.Press(window, "TAB");
        Assert.True(editor.IsInSnippet);
        Ui.Press(window, "UP");
        Assert.False(editor.IsInSnippet, "The template went on with the caret off its variables");
        Assert.Contains("throw new InvalidOperationException();", Text(), StringComparison.Ordinal);

        Ui.PlaceAfter(editor, "int total = 0;");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("Enumerable.Range(0, 3).foreach");
        Ui.Settle();
        Ui.Press(window, "TAB");
        Assert.Contains("        foreach (var item in Enumerable.Range(0, 3))\n        {\n", Text(), StringComparison.Ordinal);
        Assert.Equal("item", Selected());
        Ui.Press(window, "ESCAPE");

        Ui.PlaceAfter(editor, "int total = 0;");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("total.var");
        Ui.Settle();
        Ui.Press(window, "TAB");
        Assert.Contains("        var value = total;", Text(), StringComparison.Ordinal);
        window.KeyTextInput("copy");
        Ui.Press(window, "TAB");
        Assert.Contains("        var copy = total;", Text(), StringComparison.Ordinal);

        Ui.PlaceAfter(editor, "var copy = total;");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("int doubled = 2 * total.par");
        Ui.Settle();
        Ui.Press(window, "TAB");
        Assert.Equal(["total", "2 * total"], window.Assist.Offered);
        Ui.Press(window, "ENTER");
        Assert.Contains("        int doubled = 2 * (total)\n", Text(), StringComparison.Ordinal);
        Ui.Press(window, "ESCAPE");
        window.KeyTextInput(" + total.if");
        Ui.Settle();
        Ui.Press(window, "ESCAPE");
        Ui.Press(window, "TAB");
        Assert.DoesNotContain("if (", Text(), StringComparison.Ordinal);
    }

    private void A_live_template_ends_when_its_editor_shows_another_file_and_enter_there_breaks_the_line(MainWindow window)
    {
        Open(window, "Helper.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "value * 2;");
        string helper = editor.Document.Snapshot.ToString();
        window.OpenFile(project.PathOf("Loop.cs"));
        Ui.Settle();
        Ui.PlaceAfter(editor, "int total = 0;");
        editor.Focus();
        Ui.Press(window, "ENTER");
        window.KeyTextInput("for");
        Ui.Settle();
        Ui.Press(window, "TAB");
        Assert.True(editor.IsInSnippet);
        string loop = editor.Document.Snapshot.ToString();

        Ui.Run(window, AppActions.NextTab);
        Assert.Equal(PathNames.Canonical(project.PathOf("Helper.cs")), window.EditorArea.Active?.Path);
        Ui.Press(window, "ENTER");
        int end = helper.IndexOf("value * 2;", StringComparison.Ordinal) + "value * 2;".Length;
        Assert.True(editor.Document.Snapshot.ToString() == helper.Insert(end, "\n    "),
            $"Enter in Helper.cs stepped through Loop.cs's template instead of breaking the line:\n{editor.Document.Snapshot}");
        Assert.Equal(new TextPosition(3, 4), editor.CaretPosition);
        Assert.False(editor.IsInSnippet, "Helper.cs is drawn with boxes at the places of Loop.cs's template");

        Ui.Run(window, AppActions.NextTab);
        Assert.False(editor.IsInSnippet, "Loop.cs's template took up again after its file was left");
        Assert.Equal(loop, editor.Document.Snapshot.ToString());
    }

    /// <summary>A class and its caller another program wrote a moment ago (an agent in the terminal), heard by the window but
    /// not yet taken into the project by the language server: Find Usages on the class's method, opened at once, lists the
    /// caller too, where an answer from the server's Miscellaneous Files lists the declaration alone.</summary>
    private void Find_usages_in_a_file_another_program_has_just_written_lists_the_caller_it_wrote_beside_it(MainWindow window, AppSettings defaults)
    {
        string triangle = project.PathOf("Triangle.cs");
        string useTriangle = project.PathOf("UseTriangle.cs");
        Open(window, "Program.cs");
        HashSet<string> heard = new(StringComparer.Ordinal);
        EventHandler<FolderChanges> hear = (_, changes) => heard.UnionWith(changes.Paths.Select(Path.GetFileName).OfType<string>());
        window.FolderWatcher!.Changed += hear;
        try
        {
            File.WriteAllText(triangle, "class Triangle\n{\n    public static Triangle Make() => new();\n}\n");
            File.WriteAllText(useTriangle, "static class UseTriangle\n{\n    public static Triangle Run() => Triangle.Make();\n}\n");
            Ui.PumpUntil(() => heard.Contains("Triangle.cs") && heard.Contains("UseTriangle.cs"), "the folder's watcher to hear of both files");
            window.FolderWatcher.Changed -= hear;
            window.OpenFile(triangle);
            Ui.PlaceAfter(window.EditorArea.CodeEditor, "Triangle Ma");
            int searchesBefore = window.Find.Searches.Count;
            Ui.FindUsagesAtCaret(window);
            Ui.WaitFor(() => window.Find.Searches.Count > searchesBefore && window.Find.Rows.Any(r => r.Usage is not null), "the usages in the Find window");
            string[] usages = [.. window.Find.Rows.Where(r => r.Usage is not null).Select(r => r.Label)];
            Assert.True(usages.Contains("public static Triangle Run() => Triangle.Make();"),
                $"Find Usages on a method just written missed the caller written beside it, so a rename would leave it behind: [{string.Join("; ", usages)}] ({window.Status})");
            ResetWindow(window, defaults);
            File.Delete(triangle);
            File.Delete(useTriangle);
            WaitDropped(window, [triangle, useTriangle]);
        }
        finally
        {
            window.FolderWatcher.Changed -= hear;
            if (File.Exists(triangle))
            {
                File.Delete(triangle);
            }
            if (File.Exists(useTriangle))
            {
                File.Delete(useTriangle);
            }
        }
    }

    /// <summary>Structure opened by its shortcut takes the arrows the first time, its list filled after it had the keys: they
    /// pass on to the row it chose, and Enter goes where Down went (#3574).</summary>
    private void Structure_opened_by_its_shortcut_the_first_time_takes_the_arrows_once_its_members_come(MainWindow window)
    {
        Open(window, "Shapes.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Select(new Passenger.Text.TextRange(0, 0));
        editor.Focus();
        Assert.False(window.DockHost.IsShown(ToolWindowIds.Structure), "Structure stood open before its shortcut opened it");
        Ui.Run(window, AppActions.ShowStructure);
        ListBox list = window.StructureView.GetVisualDescendants().OfType<ListBox>().First();
        Ui.WaitFor(() => list.ItemCount > 1 && list.IsKeyboardFocusWithin, () => $"Structure's list of {list.ItemCount} members to take the keys, on {window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"}");
        int chosen = list.SelectedIndex;
        Ui.Press(window, "DOWN");
        Assert.True(list.SelectedIndex == chosen + 1, $"Down in Structure went from row {chosen} to {list.SelectedIndex}");
        Ui.Press(window, "ENTER");
        Assert.True(editor.CaretPosition.Line > 0, "Enter on Structure's row went to no member");
        window.DockHost.Hide(ToolWindowIds.Structure);
    }

    /// <summary>Find Usages' keys put the keys on its results, the first usage chosen, so Down goes on to the next usage
    /// and Enter opens it, where the keys stayed in the editor and Down moved its caret.</summary>
    private void Find_usages_gives_its_results_the_keys_so_Down_and_Enter_open_the_next_usage(MainWindow window)
    {
        Open(window, "Loop.cs");
        FindView find = window.Find;
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "int tot");
        int searchesBefore = find.Searches.Count;
        Ui.FindUsagesAtCaret(window);
        Ui.WaitFor(() => find.Searches.Count > searchesBefore && find.Rows.Count(r => r.Usage is not null) == 3, "the usages in the Find window");
        Avalonia.Controls.ListBox list = find.GetVisualDescendants().OfType<Avalonia.Controls.ListBox>().Single();
        Assert.True(window.FocusManager?.GetFocusedElement() is Avalonia.Visual focused && list.IsVisualAncestorOf(focused),
            $"Find Usages left the keys on {window.FocusManager?.GetFocusedElement()?.GetType().Name}, not its results");
        List<FindRow> uses = [.. find.Rows.Where(r => r.Usage is not null)];
        Assert.Same(uses[0], find.Selected);
        List<FindRow> rows = [.. find.Rows];
        for (int at = rows.IndexOf(uses[0]); at < rows.IndexOf(uses[1]); at++)
        {
            Ui.Press(window, "DOWN");
        }
        Assert.Same(uses[1], find.Selected);
        Ui.Press(window, "ENTER");
        Usage second = uses[1].Usage!;
        Assert.True(window.EditorArea.CodeEditor.CaretPosition == new TextPosition(second.Line, second.Column) && window.EditorArea.CodeEditor.IsFocused,
            $"Down and Enter in Find Usages' results left the caret at {window.EditorArea.CodeEditor.CaretPosition}, not at the second usage {second.Line}:{second.Column}");
        Assert.Equal(File.ReadAllText(project.PathOf("Loop.cs")), window.EditorArea.Active!.Text.Snapshot.ToString());
    }

    /// <summary>With the keys on a usage in the Find window, or a caller in the Hierarchy window, Rename renames the symbol the
    /// list was asked for, or the caller chosen, the caret in the code standing on another name; the list then goes by the new
    /// name, its rows of files not open too, and by the old one once that is taken back. A text search's rows name none.</summary>
    [AvaloniaFact]
    public void Rename_in_a_list_of_a_symbols_usages_or_callers_renames_the_symbol()
    {
        MainWindow window = project.Open("Helper.cs");
        FindView find = window.Find;
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "static int Tw");
        Ui.FindUsagesAtCaret(window);
        Ui.WaitFor(() => find.Shown == Passenger.App.CSharp.AssistWords.UsagesOf("Twice").English && find.IsKeyboardFocusWithin, "Twice's usages, with the keys");
        Ui.PlaceAfter(editor, "class Hel");
        Assert.True(find.IsKeyboardFocusWithin, "The caret put elsewhere in the code took the keys from the usages");
        foreach (string id in (string[])[AppActions.Rename, AppActions.SafeDelete, AppActions.Move, AppActions.ChangeSignature, AppActions.FindUsages])
        {
            Assert.True(window.Actions.WhyNot(id, window.Actions.Context()) is null, $"{id} on a usage is greyed: {window.Actions.WhyNot(id, window.Actions.Context())?.English}");
        }
        RenameTo("Twice", "Doubled");
        Assert.Contains("static int Doubled(int value)", window.EditorArea.Active!.Text.Snapshot.ToString(), StringComparison.Ordinal);
        Ui.WaitFor(() => find.Shown == Passenger.App.CSharp.AssistWords.UsagesOf("Doubled").English && find.Rows.All(r => r.Usage?.LineText.Contains("Twice", StringComparison.Ordinal) != true),
            () => $"the usages under the new name, where the tab is {find.Shown} over {string.Join(" | ", find.Rows.Select(r => r.Label))}");
        FindRow use = find.Rows.Single(r => r.Usage is { } usage && usage.Path == PathNames.Canonical(project.PathOf("Program.cs")));
        Assert.Equal("Doubled", use.Usage!.LineText.Substring(use.Usage.Column, use.Usage.Length));

        // Safe Delete asks of the same symbol from the list as it stands now, and Undo gives the list its old name back.
        find.FocusRows();
        Ui.Run(window, AppActions.SafeDelete);
        Ui.WaitFor(() => window.OwnedWindows.OfType<ConfirmDialog>().Any(), "Safe Delete to list the usages of Doubled");
        Ui.ClickButton(window.OwnedWindows.OfType<ConfirmDialog>().Single(), "Cancel");
        CommandHistory.Command renamed = window.EditorArea.Commands.ToUndo(null) ?? throw new Xunit.Sdk.XunitException("The rename left Undo no command");
        Assert.Null(Ui.Await(window.EditorArea.Commands.PutAsync(renamed, redo: false, put => put()), "the rename taken back").Why?.English);
        Ui.WaitFor(() => find.Shown == Passenger.App.CSharp.AssistWords.UsagesOf("Twice").English && find.Rows.Any(r => r.Usage?.LineText.Contains("Helper.Twice", StringComparison.Ordinal) == true),
            () => $"the usages under the old name again, where the tab is {find.Shown}");

        // A caller chosen is renamed itself, the hierarchy standing on it by its new name.
        editor.Focus();
        Ui.PlaceAfter(editor, "static int Tw");
        Assert.Null(Ui.Await(window.ShowCallHierarchyAsync(), "the call hierarchy")?.English);
        ListBox callers = window.Hierarchy.GetVisualDescendants().OfType<ListBox>().First();
        callers.SelectedItem = window.Hierarchy.Rows.Single(r => r.Depth == 1);
        ListKeys.Hold(callers);
        Assert.Equal("Main", window.Hierarchy.Symbol?.Name);
        callers.SelectedItem = window.Hierarchy.Rows[0];
        ListKeys.Hold(callers);
        RenameTo("Twice", "Doubled");
        Ui.WaitFor(() => window.Hierarchy.Asked?.Name == "Doubled" && window.Hierarchy.Rows.Count == 2 && window.Hierarchy.Rows[0].Node.Item.Name.Contains("Doubled", StringComparison.Ordinal),
            () => $"the hierarchy under the new name, where it lists {string.Join(" | ", window.Hierarchy.Rows.Select(r => r.Node.Item.Name))}");

        // A search of text's rows name no symbol.
        find.ShowMatches(Words.Verbatim("text"), [new Usage(PathNames.Canonical(project.PathOf("Helper.cs")), 0, 0, 6, "static class Helper", Passenger.Languages.CSharp.UsageKind.Other, "Sample")]);
        window.ShowToolWindow(ToolWindowIds.Find);
        find.FocusRows();
        Assert.Equal(Refusals.KeysInWindow(ToolWindowTitles.Find), window.Actions.WhyNot(AppActions.Rename, window.Actions.Context()));
        window.Close();

        void RenameTo(string name, string to)
        {
            Ui.Run(window, AppActions.Rename);
            Ui.WaitFor(() => window.Assist.Renaming == name, () => $"the rename box on {name}, asked for in its list, where it is on {window.Assist.Renaming} ({window.Status})");
            window.KeyTextInput(to);
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => window.EditorArea.Active?.Text.Snapshot.ToString().Contains($"static int {to}(", StringComparison.Ordinal) == true, () => $"{name} renamed ({window.Status})");
        }
    }

    private void Call_and_type_hierarchies_show_who_calls_a_method_and_what_derives_from_a_type(MainWindow window)
    {
        Open(window, "Helper.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "static int Tw");
        Assert.Null(Ui.Await(window.ShowCallHierarchyAsync(), "the call hierarchy"));
        Assert.True(window.DockHost.IsShown(ToolWindowIds.Hierarchy));
        Assert.Equal(2, window.Hierarchy.Rows.Count);
        Assert.Contains("Twice", window.Hierarchy.Rows[0].Node.Item.Name, StringComparison.Ordinal);
        Assert.Contains("Main", window.Hierarchy.Rows[1].Node.Item.Name, StringComparison.Ordinal);
        HierarchyRow caller = window.Hierarchy.Rows[1];
        Assert.Equal(PathNames.Canonical(project.PathOf("Program.cs")), caller.Node.Path);
        Assert.Equal(4, caller.Node.Where.Line);
        TreeKeysCheck.Press(window, window.Hierarchy.Rows, window.Hierarchy.Rows[0], "the Hierarchy window", enterOpens: false);
        Ui.Press(window, "Right");
        Ui.Press(window, "Down");
        Ui.Press(window, "Enter");
        Assert.True(window.EditorArea.Active?.Path == caller.Node.Path, "Enter on a caller in the Hierarchy window did not go to its call");

        Task callees = window.Hierarchy.ChooseAsync(first: false);
        Ui.WaitFor(() => callees.IsCompleted, "the callees");
        Assert.False(window.Hierarchy.IsFirst);

        window.OpenFile(project.PathOf("Shapes.cs"));
        Ui.Settle();
        Ui.PlaceAfter(editor, "interface ISh");
        Task<Words?> types = window.ShowTypeHierarchyAsync();
        Ui.WaitFor(() => types.IsCompleted, "the type hierarchy");
        // An interface has no base but object: it opens on what implements it, a type with a base on its bases.
        Assert.False(window.Hierarchy.IsFirst, "Type Hierarchy of an interface opened on its supertypes, where it has none");
        Assert.Contains(window.Hierarchy.Rows, r => r.Depth == 1 && r.Node.Item.Name.Contains("Square", StringComparison.Ordinal));
        Ui.PlaceAfter(editor, "class Squ");
        Task<Words?> square = window.ShowTypeHierarchyAsync();
        Ui.WaitFor(() => square.IsCompleted, "Square's type hierarchy");
        Assert.True(window.Hierarchy.IsFirst && window.Hierarchy.Rows.Any(r => r.Depth == 1 && r.Node.Item.Name.Contains("IShape", StringComparison.Ordinal)),
            "Type Hierarchy of a class implementing an interface was to open on its supertypes, IShape among them");
    }

    /// <summary>Call Hierarchy at a use of a method declared in another file shows it and its callers as at its declaration,
    /// and at a record's positional property, from a use in another file or at its declaration, shows the property with the
    /// members that read or set it, as for any property, by file then line on every ask, two calls of one caller told apart by
    /// their lines in a narrow pane; what the property calls is nothing, as an auto-property's.</summary>
    private void Call_hierarchy_at_a_use_in_another_file_and_at_a_records_positional_property_shows_its_callers(MainWindow window)
    {
        Open(window, "Program.cs");
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "Helper.Tw");
        Assert.Null(Ui.Await(window.ShowCallHierarchyAsync(), "the call hierarchy at a use of Twice"));
        Assert.Equal(["Helper.Twice(int) Helper.cs:3", "  Program.Main() Program.cs:5"], Listed());

        foreach ((string file, string at) in new[] { ("ReleaseReaders.cs", "release.Vers"), ("Releases.cs", "record Release(string Vers") })
        {
            window.OpenFile(project.PathOf(file));
            Ui.Settle();
            Ui.PlaceAfter(window.EditorArea.CodeEditor, at);
            Assert.Null(Ui.Await(window.ShowCallHierarchyAsync(), $"the call hierarchy after {at}"));
            Assert.Equal("Calls of Release.Version", window.Hierarchy.Title);
            // Each ask lists its callers by file, then line (#2800).
            Assert.Equal(["Release.Version Releases.cs:1", "  ReleaseReaders.Of(Release) ReleaseReaders.cs:3", "  ReleaseReaders.Next(Release) ReleaseReaders.cs:5",
                "  Release.Headline Releases.cs:4", "  Release.Headline Releases.cs:5"], Listed());
        }

        // #2788: in the smallest window's narrowed side, Headline's two calls each read their own line, what they are in giving way first.
        Passenger.App.Docking.DockLayout standing = window.DockHost.Capture();
        try
        {
            window.Width = MainWindow.SmallestWidth;
            window.DockHost.Apply(standing with { RightWidth = 200, Wide = null });
            Ui.Settle();
            string[] places = [.. window.Hierarchy.GetVisualDescendants().OfType<ListBoxItem>().Where(row => row.DataContext is HierarchyRow { Node.Item.Name: "Release.Headline" })
                .SelectMany(row => row.GetVisualDescendants().OfType<TextBlock>().Where(text => text.Text?.StartsWith("Releases.cs:", StringComparison.Ordinal) == true
                    && !text.TextLayout.TextLines.Any(line => line.HasCollapsed))).Select(text => text.Text!)];
            Assert.True(places.SequenceEqual(["Releases.cs:4", "Releases.cs:5"]), $"Headline's two calls read [{string.Join("; ", places)}] whole in a narrow Hierarchy window, not each its line");
            Task callees = window.Hierarchy.ChooseAsync(first: false);
            Ui.WaitFor(() => callees.IsCompleted, "what Release.Version calls");
            Assert.Equal(["Release.Version Releases.cs:1"], Listed());
        }
        finally
        {
            window.DockHost.Apply(standing);
        }

        string[] Listed() => [.. window.Hierarchy.Rows.Select(r => $"{new string(' ', r.Depth * 2)}{r.Node.Item.Name} {Path.GetFileName(r.Node.Path)}:{r.Node.Where.Line + 1}")];
    }

    /// <summary>Inspect This, from its keys, offers at the caret what its symbol has to inspect: at a method its value's origins
    /// and destinations beside its callers and callees, at a local its value's alone. The method's value goes where each call
    /// of it lands whole (Main's local) and comes from what it returns; the local's comes from its declaration.</summary>
    private void Inspect_this_offers_what_the_carets_symbol_has_to_inspect_and_follows_where_its_value_comes_from_and_goes(MainWindow window)
    {
        Open(window, "Helper.cs");
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "static int Tw");
        Inspect(["Value Origins", "Value Destinations", "Callers", "Callees"], "Value Destinations");
        Ui.WaitFor(() => window.Hierarchy.Title == "Value of Twice" && window.Hierarchy.Rows.Count > 1, () => $"where Twice's value goes; the Hierarchy window shows "
            + $"{window.Hierarchy.Title}: [{string.Join("; ", Listed())}], the window saying {window.Status}");
        Assert.False(window.Hierarchy.IsFirst);
        Assert.Equal(["Twice Helper.cs:3", "  int result = Helper.Twice(2); Program.cs:5"], Listed());
        Assert.Equal("local result", window.Hierarchy.Rows[1].Node.Item.Detail);

        Task origins = window.Hierarchy.ChooseAsync(first: true);
        Ui.WaitFor(() => origins.IsCompleted, "where Twice's value comes from");
        Assert.True(Listed() is ["Twice Helper.cs:3", .. var returned] && returned.Length > 0 && returned.All(r => r == "  public static int Twice(int value) => value * 2; Helper.cs:3"),
            $"Twice's value comes from [{string.Join("; ", Listed())}], not what it returns");

        window.OpenFile(project.PathOf("Program.cs"));
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "int resu");
        Inspect(["Value Origins", "Value Destinations"], "Value Origins");
        Ui.WaitFor(() => window.Hierarchy.Title == "Value of result" && window.Hierarchy.Rows.Count > 1, () => $"where result's value comes from; the Hierarchy window shows "
            + $"{window.Hierarchy.Title}: [{string.Join("; ", Listed())}], the window saying {window.Status}");
        Assert.Equal(["result Program.cs:5", "  int result = Helper.Twice(2); Program.cs:5"], Listed());

        void Inspect(string[] offered, string chosen)
        {
            window.EditorArea.CodeEditor.Focus();
            Ui.Press(window, Ui.Shortcut(AppActions.InspectThis));
            Ui.WaitFor(() => window.Assist.OfferedTitle == "Inspect This", () => $"Inspect This's choices; the window says {window.Status}");
            Assert.Equal(offered, window.Assist.Offered);
            for (int i = 0; i < Array.IndexOf(offered, chosen); i++)
            {
                Ui.Press(window, "DOWN");
            }
            Ui.Press(window, "ENTER");
        }

        string[] Listed() => [.. window.Hierarchy.Rows.Select(r => $"{new string(' ', r.Depth * 2)}{r.Node.Item.Name} {Path.GetFileName(r.Node.Path)}:{r.Node.Where.Line + 1}")];
    }

    /// <summary>Show Dependency Map in a method opens the map among the editors down to it (project, namespace, type, method),
    /// in the tree as in the picture; its edges say what it uses by kind as the compiler binds the code, an open node counting
    /// what crosses it from below, a row cut short whole in its tip; the types beside it say what they implement; a kind
    /// hidden leaves its edges out; Enter and a double click go to a row's code; an edit's new call shows once typing rests;
    /// a closed file opens it at its first type; its work tells what it came to.</summary>
    private void The_dependency_map_opens_at_the_caret_and_reads_its_nodes_and_edges_as_the_compiler_binds_them(MainWindow window)
    {
        Open(window, "Gauges.cs");
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "static int Bo");
        // Its work is held until the map is read, and tells what it came to, as ide_action answers.
        Hearing heard = ActionWork.Hear();
        Assert.Null(window.Actions.Run(AppActions.ShowDependencyMap)?.Shown);
        heard.Ran();
        Ui.Await(heard.DoneAsync(default), "Show Dependency Map's work to end");
        Assert.Equal((false, "The dependency map shows the solution as its code stands"), (heard.Outcome?.Failed, heard.Outcome?.Said.English));
        DependencyMapView map = window.DependencyMapWindow;
        Ui.WaitFor(() => map.Chosen?.Name == "Both(Dial, IGauge)" && !map.IsReading, () => $"the map chosen at Readings.Both, not {map.Chosen?.Name ?? "nothing"} ({map.Said})");
        Assert.True(window.DockHost.IsShown(ToolWindowIds.CodeQuality) && map.IsEffectivelyVisible, "the map is not the tab of Code Quality its action opened");
        Assert.Equal(["Sample project", "  <global namespace> namespace", "    Readings class", "      Both(Dial, IGauge) method"],
            [.. map.Rows.Where(r => r.Node.Name is "Sample" or "<global namespace>" or "Readings" || r.Node.Parent?.Name == "Readings")
                .Select(r => $"{new string(' ', r.Depth * 2)}{r.Node.Name} {r.Node.Kind}")]);
        Assert.Equal(["Uses Dial: calls 1, parameter types 1", "Uses IGauge: calls 1, parameter types 1"], [.. map.EdgeRows.Select(e => e.Words.English)]);
        Assert.True(map.Picture.Boxes.ContainsKey(map.Chosen!), "the method chosen stands in the picture");
        // Its zoom is shown as every zoomed view's is, and Read Dependency Map Again is one of the window's actions.
        Assert.Equal(Numbers.Percent(map.Picture.Zoom * 100, 0).Shown, map.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "ZoomShown").Text);
        Assert.Null(window.Actions.WhyNot(AppActions.DependencyMapReadAgain, window.Actions.Context()));
        // Copied as Mermaid, as every graph is: its nodes, an open one around those in it, and the arrows between them.
        window.Actions.Run(AppActions.DependencyMapMermaid);
        string flowchart = window.Copied.FirstOrDefault().Text ?? string.Empty;
        Assert.True(flowchart.StartsWith("flowchart LR\n", StringComparison.Ordinal) && flowchart.Contains(" --> ", StringComparison.Ordinal)
            && flowchart.Contains("subgraph ", StringComparison.Ordinal), $"The map copied as Mermaid: {flowchart}");
        // Each edge passes through no closed box but its ends', within what the boxes span.
        Rect spanned = map.Picture.Boxes.Values.Select(b => new Rect(b.X, b.Y, b.Width, b.Height)).Aggregate((all, box) => all.Union(box)).Inflate(Gaps.Page);
        foreach (MapEdge edge in map.Picture.Edges)
        {
            EdgeWay way = map.Picture.WayOf(edge) ?? throw new Xunit.Sdk.XunitException($"{edge.From.Name} → {edge.To.Name} is drawn along no way");
            string[] crossed = [.. map.Picture.Boxes.Where(b => !b.Key.IsOpen && b.Key != edge.From && b.Key != edge.To && way.Crosses(new Rect(b.Value.X, b.Value.Y, b.Value.Width, b.Value.Height)))
                .Select(b => b.Key.Name)];
            Assert.True(crossed.Length == 0 && spanned.Contains(way.Bounds), $"{edge.From.Name} → {edge.To.Name} runs through {string.Join(", ", crossed)} "
                + $"or out to {way.Bounds}, past the boxes' {spanned}");
        }
        // Up from the method passes over the type and namespace it stands in.
        map.Picture.Focus();
        MapNode method = map.Chosen!;
        Ui.Press(window, "UP");
        Assert.True(map.Chosen is { } above && !Holds(above, method), $"Up from {method.Name} chose {map.Chosen?.Name}, which holds it");
        map.Choose(method, fromPicture: false);

        static bool Holds(MapNode outer, MapNode inner)
        {
            for (MapNode? up = inner.Parent; up is not null; up = up.Parent)
            {
                if (up == outer)
                {
                    return true;
                }
            }
            return false;
        }
        // A row the side pane's width cuts short says itself whole in its tip.
        Assert.Equal("Both(Dial, IGauge): method · uses 2 · used by 0", TipOf(Ui.Row(map.Tree, map.Rows.Single(r => r.Node == map.Chosen))));
        Assert.Equal("Uses Dial: calls 1, parameter types 1", TipOf(Ui.Row(map.EdgeList, map.EdgeRows[0])));
        MapNode readings = map.Chosen!.Parent!;
        map.Choose(readings, fromPicture: false);
        Assert.Equal(["Both(Dial, IGauge) uses Dial: calls 1, parameter types 1", "Both(Dial, IGauge) uses IGauge: calls 1, parameter types 1"],
            [.. map.EdgeRows.Select(e => e.Words.English)]);

        MapNode dial = map.Graph.Roots[0].Children!.Single(n => n.Name == "<global namespace>").Children!.Single(n => n.Name == "Dial");
        map.Choose(dial, fromPicture: false);
        Assert.Contains("Uses IGauge: implements 1", map.EdgeRows.Select(e => e.Words.English));
        Assert.Contains(map.ShownEdges, e => e.From == dial && e.To.Name == "IGauge" && e.Kinds.ContainsKey(DependencyKinds.Implements));

        Ui.Click(map.Kinds.Button);
        Ui.WaitFor(() => map.Kinds.OpenMenu is not null, "the map's kinds menu");
        Ui.Click(map.Kinds.OpenMenu!.Items.OfType<MenuItem>().Single(i => i.Header as string == "Implements"));
        Ui.WaitFor(() => !map.ShownEdges.Any(e => e.Kinds.ContainsKey(DependencyKinds.Implements)), "the implements edges hidden");
        Assert.Contains(map.ShownEdges, e => e.Kinds.ContainsKey(DependencyKinds.Calls));

        Ui.Click(Ui.Row(map.Tree, map.Rows.Single(r => r.Node == dial)));
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => window.EditorArea.Active?.Name == "Gauges.cs" && window.EditorArea.CodeEditor.CaretPosition.Line == 5,
            () => $"Enter on Dial's row going to its declaration, not {window.EditorArea.Active?.Name}:{window.EditorArea.CodeEditor.CaretPosition.Line + 1}");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(0, 0));
        window.ShowCodeQuality(CodeQualityTab.Map);
        Ui.Settle();
        Ui.DoubleClick(map.Picture, map.Picture.Shown(dial)!.Value.Center);
        Ui.WaitFor(() => window.EditorArea.Active?.Name == "Gauges.cs" && window.EditorArea.CodeEditor.CaretPosition.Line == 5,
            () => $"a double click on Dial going to its declaration, not {window.EditorArea.Active?.Name}:{window.EditorArea.CodeEditor.CaretPosition.Line + 1}");

        // The map in the smallest window keeps its chosen node in view, where a click reaches it.
        (double width, double height) = (window.Width, window.Height);
        window.Width = MainWindow.SmallestWidth;
        window.Height = MainWindow.SmallestHeight;
        window.ShowCodeQuality(CodeQualityTab.Map);
        Ui.Settle();
        Rect small = map.Picture.Shown(dial)!.Value;
        Assert.True(new Rect(map.Picture.Bounds.Size).Contains(small.Center), $"Dial stands at {small} in the smallest window's map of {map.Picture.Bounds.Size}");
        Ui.Click(map.Picture, small.Center);
        Assert.Same(dial, map.Chosen);
        window.Width = width;
        window.Height = height;
        window.OpenFile(project.PathOf("Gauges.cs"));
        Ui.Settle();

        // The map follows an edit made while it was out of sight: Both made to call Area.Of, read again as the map shows.
        map.Choose(map.Rows.Single(r => r.Node.Name == "Both(Dial, IGauge)").Node, fromPicture: false);
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "any.Read()");
        window.KeyTextInput(" + Area.Of(1, 1)");
        window.ShowCodeQuality(CodeQualityTab.Map);
        Ui.WaitFor(() => map.EdgeRows.Any(e => e.Words.English == "Uses Area: calls 1"),
            () => $"the map following Both's call of Area.Of, its edges [{string.Join("; ", map.EdgeRows.Select(e => e.Words))}]");
        window.OpenFile(project.PathOf("Gauges.cs"));
        Ui.Press(window, "meta Z");

        // A C# file chosen in the Explorer opens the map at its first type closed as it is open.
        Assert.DoesNotContain(window.EditorArea.Documents, d => d.Name == "Shapes.cs");
        Passenger.App.Explorer.ExplorerNode shapes = window.ExplorerView.Tree.Reveal(project.PathOf("Shapes.cs")) ?? throw new InvalidOperationException("Shapes.cs is not in the Explorer");
        Ui.Await(window.ShowDependencyMapAsync(new ActionContext(window.EditorArea.Active, window.EditorArea.CodeEditor, null, null, null) { ExplorerRow = shapes }),
            "the map of the closed Shapes.cs");
        Ui.WaitFor(() => map.Chosen?.Name == "IShape" && !map.IsReading, () => $"the map chosen at closed Shapes.cs's first type, not {map.Chosen?.Name ?? "nothing"} ({map.Said})");
        AnswersOutOfTurn();

        static string? TipOf(Control row) => row.GetVisualDescendants().Prepend(row).OfType<Control>().Select(c => ToolTip.GetTip(c)).OfType<string>().FirstOrDefault();
    }

    /// <summary>Show in Class Diagram at Figure lists its methods with their types; Add Derived Types adds Disc by inheritance,
    /// Add Held Types the Point Disc holds an array of, which Undo takes back before it is saved; the .cd saved, closed and
    /// opened from the Explorer shows the diagram as it was, its XML a bar's button away. Visual Studio's .cd shows its types
    /// where it places them, the one gone said, its compartments in the language in force, a drag or Alt and an arrow
    /// moving a place alone; an agent reads it; Rename renames a member at its declaration, its uses and the diagram too.</summary>
    private void A_class_diagram_lists_its_types_members_and_lines_adds_related_types_saves_as_a_cd_and_keeps_a_visual_studio_cd_whole_but_for_a_move_and_renames_a_member_through_rename(MainWindow window)
    {
        // Among the editors, as a person gives a large drawing the room.
        window.DockHost.SetMode(window.DockHost[ToolWindowIds.CodeQuality], Passenger.App.Docking.ToolMode.Editor);
        Open(window, "Figures.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        // Disc made to hold Points, which the diagram shows as a collection's line.
        const string corners = " public Point[] Corners = new Point[0];";
        Ui.PlaceAfter(editor, "public double Radius { get; set; }");
        window.KeyTextInput(corners);
        Ui.Settle();
        Ui.PlaceAfter(editor, "class Fig");
        Hearing heard = ActionWork.Hear();
        Assert.Null(window.Actions.Run(AppActions.ShowInClassDiagram)?.Shown);
        heard.Ran();
        Ui.Await(heard.DoneAsync(default), "Show in Class Diagram's work to end");
        Assert.Equal((false, "Figure is shown in the class diagram"), (heard.Outcome?.Failed, heard.Outcome?.Said.English));
        DependencyMapView map = window.DependencyMapWindow;
        Ui.WaitFor(() => map.Diagram is { Read: true } && !map.IsReading, () => $"the class diagram read, not {map.Said}");
        Assert.Equal(["Figure class", "  Methods compartment", "    Perimeter() method · double · public", "    Describe(string) method · string · public"], Rows());
        Assert.Equal("Figure", map.Chosen?.Name);
        Assert.True(map.Picture.Boxes.ContainsKey(map.Graph.Roots[0].Children![0].Children![0]), "Perimeter's row stands in the picture");

        // Its derived types, then what Disc holds, each added by one action and joined to what it was added beside.
        Run(AppActions.DiagramAddDerived, "1 type added to the class diagram");
        map.Choose(map.Graph.Roots.Single(r => r.Name == "Disc"), fromPicture: false);
        Run(AppActions.DiagramAddHeld, "1 type added to the class diagram");
        Assert.Equal(["Figure", "Disc", "Point"], map.Graph.Roots.Select(r => r.Name));
        Assert.Equal(["Disc -> Figure: inherits", "Corners -> Point: fieldType many"], Lines());
        Assert.Contains("    Corners field · Point[] · public", Rows());
        Assert.Null(map.MissingSaid);

        // Not yet saved, the diagram's add is one command Undo in the diagram takes back and Redo makes again.
        Assert.Equal("Change New class diagram", window.EditorArea.Commands.ToUndo(null)?.Name.English);
        Func<string, string, string, Task<bool>> asks = window.Confirm;
        window.Confirm = (_, _, _) => Task.FromResult(true);
        try
        {
            Rect figure = map.Picture.Shown(map.Graph.Roots.Single(r => r.Name == "Figure"))!.Value;
            Ui.Click(map.Picture, new Point(figure.X + (figure.Width / 2), figure.Y + (10 * map.Picture.Zoom)));
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => map.Graph.Roots.Select(r => r.Name).SequenceEqual(["Figure", "Disc"]) && !map.IsReading,
                () => $"Undo to take Point out of the new diagram, not [{string.Join(", ", map.Graph.Roots.Select(r => r.Name))}]: {window.Status}");
            Ui.Run(window, EditorActions.Redo);
            Ui.WaitFor(() => map.Graph.Roots.Select(r => r.Name).SequenceEqual(["Figure", "Disc", "Point"]) && map.Diagram is { Read: true } && !map.IsReading,
                () => $"Redo to put Point back, not [{string.Join(", ", map.Graph.Roots.Select(r => r.Name))}]: {window.Status}");
        }
        finally
        {
            window.Confirm = asks;
        }
        Ui.Settle();
        Assert.Equal(["Disc -> Figure: inherits", "Corners -> Point: fieldType many"], Lines());

        // In no file yet, it goes by no click that doesn't ask: not its close, the map shown in its place, the folder left or the window closed.
        foreach ((string leaving, Action leave) in ((string, Action)[])[("Close Diagram", () => window.Actions.Run(AppActions.DiagramClose)),
            ("Show Dependency Map", () => window.Actions.Run(AppActions.ShowDependencyMap)), ("Close Solution", () => window.CloseSolution()), ("closing the window", window.Close)])
        {
            leave();
            Ui.Press(DialogButtonsTests.Check(Unsaved(leaving)), "ESCAPE");
            Ui.Settle();
            Assert.True(window.IsVisible && map.Diagram is { Path: null } && map.Graph.Roots.Count == 3, $"{leaving}, called off, let the new class diagram go");
        }

        // Saved as a .cd in the project's folder, where an agent's tools reach, put away, and opened again as it was.
        string folder = Directory.CreateDirectory(project.PathOf("Diagrams")).FullName;
        string saved = Path.Combine(folder, "Figures.cd");
        window.PickDiagramSave = () => Task.FromResult<string?>(saved);
        window.Actions.Run(AppActions.DiagramSaveAs);
        Ui.WaitFor(() => map.Diagram?.Path is { } at && PathNames.Same(at, saved) && File.Exists(saved), () => $"the diagram saved as {saved}");
        Dictionary<string, Rect> placed = Placed();
        string[] rows = Rows();
        window.Actions.Run(AppActions.DiagramClose);
        Ui.WaitFor(() => map.Diagram is null, "the diagram closed");
        // A double click on it in the Explorer shows its diagram, never its XML, which the diagram's bar opens.
        window.ExplorerView.Reveal(saved);
        Ui.Settle();
        Ui.DoubleClick(Ui.Row(window.ExplorerView, window.ExplorerView.Tree.Rows.First(r => r.Path is { } path && PathNames.Same(path, saved))));
        Ui.WaitFor(() => map.Diagram is { Read: true, Path: { } opened } && PathNames.Same(opened, saved) && !map.IsReading, () => $"Figures.cd opened as its diagram: {window.Status}");
        Ui.Settle();
        Assert.DoesNotContain(window.EditorArea.Documents, d => PathNames.Same(d.Path, saved));
        Assert.Equal(rows, Rows());
        Assert.Equal(placed, Placed());
        window.Actions.Run(AppActions.DiagramText);
        Ui.WaitFor(() => window.EditorArea.Active?.Path is { } shown && PathNames.Same(shown, saved), () => $"Figures.cd's XML in the editor: {window.Status}");
        Assert.StartsWith("<?xml", window.EditorArea.Active!.Text.Snapshot.ToString(), StringComparison.Ordinal);

        // A .cd as Visual Studio writes it: its types where it places them, the one no longer in the code said.
        string designed = "﻿<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<ClassDiagram MajorVersion=\"1\" MinorVersion=\"1\">\r\n"
            + "  <Comment CommentText=\"Shapes &amp; more\">\r\n    <Position X=\"6.5\" Y=\"0.5\" Height=\"0.75\" Width=\"1.7\" />\r\n  </Comment>\r\n"
            + "  <Class Name=\"Square\">\r\n    <Position X=\"2.5\" Y=\"0.5\" Width=\"1.5\" />\r\n    <TypeIdentifier>\r\n"
            + "      <HashCode>AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=</HashCode>\r\n      <FileName>Shapes.cs</FileName>\r\n    </TypeIdentifier>\r\n  </Class>\r\n"
            + "  <Class Name=\"Hexagon\">\r\n    <Position X=\"4.5\" Y=\"0.5\" Width=\"1.5\" />\r\n    <TypeIdentifier>\r\n"
            + "      <HashCode>AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=</HashCode>\r\n      <FileName>Hexagon.cs</FileName>\r\n    </TypeIdentifier>\r\n  </Class>\r\n"
            + "  <Interface Name=\"IShape\">\r\n    <Position X=\"0.5\" Y=\"0.5\" Width=\"1.5\" />\r\n    <TypeIdentifier>\r\n"
            + "      <HashCode>AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=</HashCode>\r\n      <FileName>Shapes.cs</FileName>\r\n    </TypeIdentifier>\r\n  </Interface>\r\n"
            + "  <Font Name=\"Segoe UI\" Size=\"9\" />\r\n</ClassDiagram>";
        string shapes = Path.Combine(folder, "Shapes.cd");
        File.WriteAllBytes(shapes, Encoding.UTF8.GetBytes(designed));
        Ui.Await(window.OpenDiagramAsync(shapes), "Shapes.cd opened");
        Ui.WaitFor(() => map.Diagram is { Read: true } && !map.IsReading, "Shapes.cd read");
        Ui.Settle();
        MapNode square = map.Graph.Roots.Single(r => r.Name == "Square");
        MapNode shape = map.Graph.Roots.Single(r => r.Name == "IShape");
        Assert.Equal((ClassDiagramLayout.Margin + 240, ClassDiagramLayout.Margin + 48, 144.0), (map.Picture.Boxes[square].X, map.Picture.Boxes[square].Y, map.Picture.Boxes[square].Width));
        Assert.Equal((ClassDiagramLayout.Margin + 48, ClassDiagramLayout.Margin + 48), (map.Picture.Boxes[shape].X, map.Picture.Boxes[shape].Y));
        Assert.Equal(["Hexagon"], map.Diagram!.Missing);
        Assert.Equal("No longer in the code: Hexagon. The diagram keeps it until removed", map.MissingSaid);
        Assert.Contains("Hexagon class · not in the code", Rows());
        Assert.Equal(["Square -> IShape: implements"], Lines());

        // The picture's compartments are named in the language put in force, as the rows beside them are (#2996).
        MapNode properties = shape.Children!.Single(c => c.Name == MapDiagram.Properties);
        UiLanguage.Put(UiLanguage.Of("de", LanguageSetting.Carried)!);
        try
        {
            Ui.Settle();
            string german = MapWords.NameOf(properties).Shown;
            Assert.True(german != MapDiagram.Properties && map.Picture.NameDrawn(properties) == german,
                $"The diagram drew IShape's Properties compartment as \"{map.Picture.NameDrawn(properties)}\" once German was put in force, where its row says \"{german}\"");
        }
        finally
        {
            UiLanguage.Put(UiLanguage.English);
        }
        Ui.Settle();

        // Square dragged half an inch to the right: its place in the file changes, and nothing else.
        Rect box = map.Picture.Shown(square)!.Value;
        Point from = map.Picture.TranslatePoint(new Point(box.X + (box.Width / 2), box.Y + (10 * map.Picture.Zoom)), window)!.Value;
        Ui.Drag(window, from, from + new Vector(48 * map.Picture.Zoom, 0));
        string moved = designed.Replace("<Position X=\"2.5\" Y=\"0.5\" Width=\"1.5\" />", "<Position X=\"3\" Y=\"0.5\" Width=\"1.5\" />", StringComparison.Ordinal);
        // Its mark of UTF-8 kept too, which ReadAllText leaves out.
        byte[] expected = Encoding.UTF8.GetBytes(moved);
        Ui.WaitFor(() => File.ReadAllBytes(shapes).AsSpan().SequenceEqual(expected), () => $"Shapes.cd with Square moved half an inch and nothing else changed, not:\n{File.ReadAllText(shapes)}");
        Ui.WaitFor(() => map.Diagram?.File.Shapes.Single(s => s.Name == "Square").Place?.X == 3, "the diagram following its file");

        // Dropped under an eighth of an inch from where it stood, it stands there again and writes nothing.
        CommandHistory.Command dragged = window.EditorArea.Commands.ToUndo(null) ?? throw new Xunit.Sdk.XunitException("The drag left no command for Undo to take back");
        Assert.Equal("Change Shapes.cd", dragged.Name.English);
        square = map.Graph.Roots.Single(r => r.Name == "Square");
        MapBox stood = map.Picture.Boxes[square];
        map.Picture.ActualSize();
        map.Picture.Reveal(square);
        box = map.Picture.Shown(square)!.Value;
        from = map.Picture.TranslatePoint(new Point(box.X + (box.Width / 2), box.Y + 10), window)!.Value;
        Ui.Drag(window, from, from + new Vector(10, 0));
        Ui.Settle();
        MapBox back = map.Picture.Boxes[map.Graph.Roots.Single(r => r.Name == "Square")];
        Assert.Equal((stood.X, stood.Y), (back.X, back.Y));
        Assert.Same(dragged, window.EditorArea.Commands.ToUndo(null));
        Assert.True(File.ReadAllBytes(shapes).AsSpan().SequenceEqual(expected), "Shapes.cd left as it was by a type dropped where it stood");
        // Alt with an arrow moves it a quarter inch, whatever the keymap gives the keys elsewhere, which Undo there takes back.
        Ui.Click(map.Picture, new Point(box.X + (box.Width / 2), box.Y + 10));
        Ui.Press(window, "alt RIGHT");
        byte[] stepped = Encoding.UTF8.GetBytes(moved.Replace("<Position X=\"3\" Y=\"0.5\" Width=\"1.5\" />", "<Position X=\"3.25\" Y=\"0.5\" Width=\"1.5\" />", StringComparison.Ordinal));
        Ui.WaitFor(() => File.ReadAllBytes(shapes).AsSpan().SequenceEqual(stepped), () => $"Shapes.cd with Square a quarter inch to the right, not:\n{File.ReadAllText(shapes)}");
        Assert.NotSame(dragged, window.EditorArea.Commands.ToUndo(null));
        asks = window.Confirm;
        window.Confirm = (_, _, _) => Task.FromResult(true);
        try
        {
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => File.ReadAllBytes(shapes).AsSpan().SequenceEqual(expected), () => $"Undo in the diagram to put Square back, not:\n{File.ReadAllText(shapes)}");
            Ui.WaitFor(() => map.Diagram?.File.Shapes.Single(s => s.Name == "Square").Place?.X == 3, "the diagram following its file put back");
        }
        finally
        {
            window.Confirm = asks;
        }

        // An agent reads the diagram's types, members and lines.
        Passenger.App.Mcp.DependencyLevel level = Ui.Await(new Passenger.App.Mcp.PassengerTools(window).Dependencies(shapes), "an agent's read of Shapes.cd");
        Assert.Equal(["Square class", "Sides property public int", "Hexagon class missing", "IShape interface", "Sides property public int"],
            level.Nodes.Select(n => $"{n.Name} {n.Kind}{(n.Detail is { } detail ? $" {detail}" : string.Empty)}{(n.Missing == true ? " missing" : string.Empty)}"));
        Assert.Equal([$"{MapDiagram.IdOf("Square")} -> {MapDiagram.IdOf("IShape")}: implements"], level.Edges.Select(e => $"{e.From} -> {e.To}: {string.Join(", ", e.Kinds.Keys)}"));

        // Sides renamed by Rename's keys in the diagram, as the editor renames it at its declaration; a field's refactoring greys.
        string shapesCode = File.ReadAllText(project.PathOf("Shapes.cs"));
        MapNode sides = map.Graph.Roots.Single(r => r.Name == "IShape").Children!.Single().Children!.Single();
        Ui.Click(Ui.Row(map.Tree, map.Rows.Single(r => r.Node == sides)));
        Assert.Equal("Encapsulate Field acts on a field", window.Actions.WhyNot(AppActions.EncapsulateField, window.Actions.Context())?.English);
        Ui.Run(window, AppActions.Rename);
        Ui.WaitFor(() => window.Assist.Renaming == "Sides", () => $"the rename box at IShape's Sides, not {window.Assist.Renaming ?? "none"}: {window.Status}");
        Assert.True(window.EditorArea.Active?.Path is { } declared && PathNames.Same(declared, project.PathOf("Shapes.cs")), "Rename asked in the diagram opens Sides' declaration");
        window.KeyTextInput("Edges");
        Ui.Press(window, "ENTER");
        string renamed = shapesCode.Replace("Sides", "Edges", StringComparison.Ordinal);
        Ui.WaitFor(() => ShapesCode() == renamed, () => $"Shapes.cs with both Sides renamed Edges, not:\n{ShapesCode()}");
        window.ShowCodeQuality(CodeQualityTab.Map);
        Ui.WaitFor(() => Rows().Count(r => r == "    Edges property · int · public") == 2 && !Rows().Any(r => r.Contains("Sides", StringComparison.Ordinal)) && !map.IsReading,
            () => $"the diagram following the rename, its rows [{string.Join("; ", Rows())}]");
        window.OpenFile(project.PathOf("Shapes.cs"));
        asks = window.Confirm;
        window.Confirm = (_, _, _) => Task.FromResult(true);
        try
        {
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => ShapesCode() == shapesCode, () => $"Undo in Shapes.cs to put Sides back, not:\n{ShapesCode()}");
        }
        finally
        {
            window.Confirm = asks;
        }
        window.ShowCodeQuality(CodeQualityTab.Map);
        Ui.WaitFor(() => Rows().Count(r => r == "    Sides property · int · public") == 2 && !map.IsReading, () => $"the diagram following Undo, its rows [{string.Join("; ", Rows())}]");
        // The row's menu greys a field's refactoring as the keys do, and runs the same Rename, which Escape leaves undone.
        MapRow again = map.Rows.First(r => r.Node.Name == "Sides" && MapDiagram.TypeOf(r.Node).Name == "IShape");
        Ui.RightClick(Ui.Row(map.Tree, again));
        MenuItem encapsulate = map.Tree.ContextMenu!.Items.OfType<MenuItem>().Single(m => m.Header as string == ActionTitles.EncapsulateField.English);
        Assert.True(!encapsulate.IsEnabled && ToolTip.GetTip(encapsulate) as string == "Encapsulate Field acts on a field",
            $"The row's menu left Encapsulate Field of a property {(encapsulate.IsEnabled ? "enabled" : $"greyed saying {ToolTip.GetTip(encapsulate)}")}");
        Ui.Choose(map.Tree.ContextMenu, ActionTitles.Rename.English);
        Ui.WaitFor(() => window.Assist.Renaming == "Sides", () => $"the rename box from the row's menu, not {window.Assist.Renaming ?? "none"}: {window.Status}");
        Ui.Press(window, "ESCAPE");
        Ui.Settle();
        Assert.Equal(shapesCode, ShapesCode());

        // A type of the project holding the .cd, added to it, names its file from the project's folder, as Class Designer's does.
        window.OpenFile(project.PathOf("Figures.cs"));
        Ui.PlaceAfter(editor, "class Fig");
        Assert.Null(window.Actions.Run(AppActions.ShowInClassDiagram)?.Shown);
        Ui.WaitFor(() => File.ReadAllText(shapes).Contains("<FileName>Figures.cs</FileName>", StringComparison.Ordinal),
            () => $"Figure added to Shapes.cd naming Figures.cs, not:\n{File.ReadAllText(shapes)}");

        // Its file renamed, the diagram is of it under its new name, and its changes go there; its file gone, it closes (#4289).
        string renamedTo = Path.Combine(folder, "Forms.cd");
        Assert.Null(Ui.Await(window.RenameAsync(shapes, "Forms.cd"), "the rename of Shapes.cd"));
        Assert.True(map.Diagram?.Path is { } named && PathNames.Same(named, renamedTo), $"The diagram shown is of {map.Diagram?.Path} once its file is Forms.cd");
        string beforeStep = File.ReadAllText(renamedTo);
        window.ShowCodeQuality(CodeQualityTab.Map);
        Ui.WaitFor(() => map.Diagram is { Read: true } && !map.IsReading, "Forms.cd's diagram read");
        Ui.Settle();
        box = map.Picture.Shown(map.Graph.Roots.Single(r => r.Name == "Square"))!.Value;
        Ui.Click(map.Picture, new Point(box.X + (box.Width / 2), box.Y + 10));
        Ui.Press(window, "alt RIGHT");
        Ui.WaitFor(() => File.ReadAllText(renamedTo) != beforeStep, () => $"a type moved in the renamed diagram to be written: {window.Status}");
        Assert.False(File.Exists(shapes), "The renamed diagram's change was written under its old name");
        File.Delete(renamedTo);
        Ui.WaitFor(() => map.Diagram is null, () => $"the diagram to close with its file: {window.Status}");

        // One made by Show in Class Diagram alone closes unasked; one built on is let go of by Discard.
        foreach (bool built in (bool[])[false, true])
        {
            window.OpenFile(project.PathOf("Figures.cs"));
            Ui.PlaceAfter(editor, "class Fig");
            Run(AppActions.ShowInClassDiagram, MapWords.TypeShown(Words.Verbatim("Figure")).English);
            if (built)
            {
                Run(AppActions.DiagramAddDerived, MapWords.TypesAdded(1).English);
            }
            window.Actions.Run(AppActions.DiagramClose);
            if (built)
            {
                Ui.ClickButton(Unsaved("Close Diagram"), MapWords.DiscardDiagram.Shown);
            }
            Ui.WaitFor(() => map.Diagram is null, "the new class diagram closed");
        }
        Directory.Delete(folder, recursive: true);
        window.OpenFile(project.PathOf("Figures.cs"));
        int at = editor.Document.Snapshot.ToString().IndexOf(corners, StringComparison.Ordinal);
        editor.Select(new TextRange(at, corners.Length));
        Ui.Press(window, "BACK");
        Ui.Settle();

        ChoiceDialog Unsaved(string leaving)
        {
            Ui.WaitFor(() => window.OwnedWindows.OfType<ChoiceDialog>().Any(d => d.IsVisible), () => $"the question of the new class diagram as {leaving} would end it: {window.Status}");
            return window.OwnedWindows.OfType<ChoiceDialog>().Single(d => d.IsVisible);
        }

        void Run(string action, string told)
        {
            Hearing work = ActionWork.Hear();
            Assert.Equal((string?)null, window.Actions.Run(action)?.Shown);
            work.Ran();
            Ui.Await(work.DoneAsync(default), $"{action}'s work to end");
            Assert.Equal((false, told), (work.Outcome?.Failed, work.Outcome?.Said.English));
            Ui.WaitFor(() => map.Diagram is { Read: true } && !map.IsReading, () => $"the class diagram read after {action}");
            Ui.Settle();
        }

        string[] Rows() => [.. map.Rows.Select(r => $"{new string(' ', r.Depth * 2)}{MapWords.NameOf(r.Node).Shown} {r.Node.Kind}{RowDetail(r.Node)}")];

        string RowDetail(MapNode node) => map.Diagram?.MemberOf(node) is { } member ? $" · {member.Type} · {member.Access}"
            : map.Diagram?.IsMissing(node) == true ? " · not in the code" : string.Empty;

        string[] Lines() => [.. map.Diagram!.Lines.Select(l => $"{Name(l.From)} -> {Name(l.To)}: {l.Kind}{(l.Many ? " many" : string.Empty)}")];

        string Name(string id) => map.Graph[id]?.Name ?? id;

        string? ShapesCode() => window.EditorArea.Documents.FirstOrDefault(d => d.Path is { } open && PathNames.Same(open, project.PathOf("Shapes.cs")))?.Text.Snapshot.ToString();

        Dictionary<string, Rect> Placed() => map.Graph.Roots.ToDictionary(r => r.Name, r => map.Picture.Boxes[r] is var b ? new Rect(b.X, b.Y, b.Width, b.Height) : default);
    }

    /// <summary>A map's answers taken as they stand when they come: an older read of the projects after a newer one passed
    /// over, a level of a node a refresh put another in the place of taken under the node there now, and a node chosen that a
    /// refresh took away no longer chosen.</summary>
    private static void AnswersOutOfTurn()
    {
        List<(string? Of, TaskCompletionSource<DependenciesFound> Answer)> asks = [];
        DependencyMapView probe = new();
        Task shown = probe.ShowAsync(of =>
        {
            TaskCompletionSource<DependenciesFound> answer = new();
            asks.Add((of, answer));
            return answer.Task;
        });
        asks[0].Answer.SetResult(Projects("Stale", "Kept"));
        Ui.Await(shown, "the map's projects");

        Task older = probe.RefreshAsync();
        Task newer = probe.RefreshAsync();
        asks[2].Answer.SetResult(Projects("Latest", "Kept"));
        Ui.Await(newer, "the newer read of the projects");
        asks[1].Answer.SetResult(Projects("Stale", "Kept"));
        Ui.Await(older, "the older read of the projects");
        Assert.True(probe.Graph.Roots.Select(r => r.Name).SequenceEqual(["Latest", "Kept"]),
            $"the map shows {string.Join(", ", probe.Graph.Roots.Select(r => r.Name))}, an older read taken over the newer");

        Task opening = probe.OpenAsync(probe.Graph["p|Kept"]!);
        Task replacing = probe.RefreshAsync();
        asks[4].Answer.SetResult(Projects("Latest", "Kept", "New"));
        Ui.Await(replacing, "the read of the projects putting Kept's node in its place");
        asks[3].Answer.SetResult(new DependenciesFound([new DependencyNode("n|Kept|Inside", "Inside", "namespace", null, null, Expands: false)], []));
        Ui.Await(opening, "Kept's level");
        Assert.True(probe.Graph["p|Kept"] is { IsOpen: true, Children: [{ Name: "Inside" }] },
            "Kept's level was taken under the node a refresh put in its place, which shows nothing of it");

        probe.Choose(probe.Graph["p|New"]!, fromPicture: false);
        Task taking = probe.RefreshAsync();
        asks[5].Answer.SetResult(Projects("Latest", "Kept"));
        Ui.WaitFor(() => asks.Count == 7, "Kept's level asked again");
        asks[6].Answer.SetResult(new DependenciesFound([new DependencyNode("n|Kept|Inside", "Inside", "namespace", null, null, Expands: false)], []));
        Ui.Await(taking, "the read of the projects taking New away");
        Assert.True(probe.Chosen is null && probe.EdgeRows.Count == 0, $"New, gone, is still chosen as {probe.Chosen?.Name} with {probe.EdgeRows.Count} edges");

        static DependenciesFound Projects(params string[] names) =>
            new([.. names.Select(n => new DependencyNode($"p|{n}", n, "project", null, null, Expands: true))], []);
    }

    /// <summary>Typing on into an open completion list narrows it off the UI thread in the rows the list has: as each letter
    /// narrows a class's members, the controls on screen are the ones that showed it before; and a key into a list of four
    /// times the items costs the UI thread what it does in the shorter one, counted rather than timed. The lists differ in
    /// length alone: a class's members after its dot, listed whole by the server, its fields named alike, so both hold as
    /// many rows narrowed and show the same ones.</summary>
    private void Typing_into_a_completion_list_narrows_it_off_the_UI_thread_in_the_rows_it_shows(MainWindow window)
    {
        (int fewItems, long fewKey) = Narrowed(window, project.PathOf("Pantry.cs"));
        (int manyItems, long manyKey) = Narrowed(window, project.PathOf("Granary.cs"));
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"A key narrowing a list of {fewItems} members allocated {fewKey / 1024} KB on the UI thread; of {manyItems} members, {manyKey / 1024} KB");
        Assert.True(manyItems >= fewItems * 4, $"Granary's members listed {manyItems} items, against Pantry's {fewItems}");
        // Less than the least object for each item the longer list has more: whatever is made of an item is made off it.
        Assert.True(manyKey - fewKey < (manyItems - fewItems) * 24L,
            $"A key narrowing a list of {manyItems} items allocated {manyKey / 1024} KB on the UI thread, against {fewKey / 1024} KB for {fewItems} items, "
            + $"{(manyKey - fewKey) / (manyItems - fewItems)} bytes for each item more: it scored them or made their rows there");
    }

    /// <summary>A class's members, listed after its dot typed in its own method, and narrowed a letter at a time: how many
    /// items the list has, and the least the UI thread allocates from a key to the narrower list shown; each key's rows
    /// shown in the controls the list showed before it.</summary>
    private static (int Items, long Key) Narrowed(MainWindow window, string path)
    {
        string type = Path.GetFileNameWithoutExtension(path);
        window.OpenFile(path);
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "        int total = 0;");
        editor.Focus();
        Ui.Press(window, "ENTER");
        window.KeyTextInput($"total += {type}");
        Ui.Settle();
        window.KeyTextInput(".");
        Ui.WaitFor(() => window.Assist.IsCompletionOpen, $"{type}'s members after its dot");
        Passenger.Lsp.LspDocument lsp = window.CSharpService!.For(window.EditorArea.Active!)!.Lsp!;
        int caret = editor.Selections.Primary.Caret;
        int items = Ui.Await(Waiting.Apart(() => lsp.CompletionAsync(caret, ".")), $"{type}'s members").List?.Items.Count ?? 0;
        window.KeyTextInput("R");
        Ui.WaitFor(() => window.Assist.CompletionNarrowedBy == "R", $"{type}'s members narrowed by R");
        string typed = "R";
        long key = long.MaxValue;
        foreach (string letter in new[] { "a", "t", "i" })
        {
            IReadOnlyList<Avalonia.Controls.Control> shown = window.Assist.CompletionRowControls;
            Assert.True(shown.Count > 0, $"No row of the list is on screen narrowed by '{typed}'");
            typed += letter;
            long before = GC.GetAllocatedBytesForCurrentThread();
            window.KeyTextInput(letter);
            Ui.Pumped(() => window.Assist.CompletionNarrowedBy == typed, TimeSpan.FromSeconds(30));
            key = Math.Min(key, GC.GetAllocatedBytesForCurrentThread() - before);
            Assert.True(window.Assist.CompletionNarrowedBy == typed, $"The list never showed its rows for '{typed}'");
            Assert.True(window.Assist.CompletionLabels.FirstOrDefault() == "Ration000",
                $"Narrowed by '{typed}' the list shows {string.Join(", ", window.Assist.CompletionLabels.Take(5))} first");
            Ui.Settle();
            IReadOnlyList<Avalonia.Controls.Control> now = window.Assist.CompletionRowControls;
            Assert.True(now.Count > 0 && now.All(row => shown.Contains(row)),
                $"Narrowed by '{typed}', {now.Count(row => !shown.Contains(row))} of the list's {now.Count} rows on screen are controls made for the key");
        }
        Ui.Press(window, "ESCAPE");
        return (items, key);
    }

    /// <summary>The completion list shows its rows in ten places kept for good, so a key that changes how many rows it
    /// shows lays out only those that came onto the screen or left it: narrowing a class's members from 200 rows to 100, 10
    /// and 1 and widening them back costs the UI thread, key for key, less than a key that hands every row on screen another
    /// member does, counted rather than timed; so does each Down once the list scrolls, which hands each row the next member.</summary>
    private void A_key_that_changes_how_many_rows_the_completion_list_shows_lays_out_only_the_rows_that_came_or_went(MainWindow window)
    {
        Open(window, "Pantry.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "        int total = 0;");
        editor.Focus();
        Ui.Press(window, "ENTER");
        window.KeyTextInput("total += Pantry");
        Ui.Settle();
        window.KeyTextInput(".");
        Ui.WaitFor(() => window.Assist.IsCompletionOpen, "Pantry's members after its dot");
        window.KeyTextInput("Ration");
        Ui.WaitFor(() => window.Assist.CompletionNarrowedBy == "Ration" && window.Assist.CompletionLabels.Count == 200,
            () => $"Pantry's members narrowed by Ration to the 200 shown, where the list shows {window.Assist.CompletionLabels.Count}");
        string typed = "Ration";
        long reworded = long.MaxValue;
        Dictionary<string, long> changed = [];
        for (int round = 0; round < 3; round++)
        {
            // Ration100 to Ration109 in place of Ration000 to Ration009: every row on screen another member.
            reworded = Math.Min(reworded, Key("1", 100));
            Key("BACK_SPACE", 200);
            foreach ((string key, int rows, string what) in new[]
            {
                ("0", 100, "200 rows to 100, the same on screen"), ("0", 10, "100 rows to 10, the same on screen"), ("0", 1, "10 rows to 1, 9 leaving the screen"),
                ("BACK_SPACE", 10, "1 row to 10, 9 coming back"), ("BACK_SPACE", 100, "10 rows to 100, the same on screen"), ("BACK_SPACE", 200, "100 rows to 200, the same on screen"),
            })
            {
                long cost = Key(key, rows);
                changed[what] = Math.Min(changed.GetValueOrDefault(what, long.MaxValue), cost);
            }
        }
        // Past the rows first on screen, the list scrolled.
        for (int i = 0; i < 12; i++)
        {
            Ui.Press(window, "DOWN");
        }
        Assert.Equal("Ration012", window.Assist.CompletionChosen);
        long scrolled = long.MaxValue;
        for (int i = 0; i < 3; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            Ui.Press(window, "DOWN", settle: false);
            Ui.Draw();
            scrolled = Math.Min(scrolled, GC.GetAllocatedBytesForCurrentThread() - before);
            Ui.Settle();
        }
        Assert.Equal("Ration015", window.Assist.CompletionChosen);
        TestContext.Current.TestOutputHelper?.WriteLine($"A key handing every row on screen another member: {reworded / 1024} KB on the UI thread; "
            + string.Join("; ", changed.Select(c => $"{c.Key}: {c.Value / 1024} KB")) + $"; a Down scrolling the list: {scrolled / 1024} KB");
        foreach ((string what, long cost) in changed)
        {
            Assert.True(cost < reworded,
                $"A key taking Pantry's members from {what} allocated {cost / 1024} KB on the UI thread, against {reworded / 1024} KB for a key handing every row on screen another member: "
                + "it laid out rows that neither came nor went, or made their places anew");
        }
        Assert.True(scrolled < reworded,
            $"A Down scrolling the completion list a row allocated {scrolled / 1024} KB on the UI thread, against {reworded / 1024} KB for a key handing every row on screen another member: "
            + "the scroll laid its rows out anew");
        Ui.Press(window, "ESCAPE");

        // The least the UI thread allocates from a key to the list it leaves drawn, the list then showing as many rows.
        long Key(string key, int rows)
        {
            typed = key == "BACK_SPACE" ? typed[..^1] : typed + key;
            long before = GC.GetAllocatedBytesForCurrentThread();
            if (key == "BACK_SPACE")
            {
                Ui.Press(window, key, settle: false);
            }
            else
            {
                window.KeyTextInput(key);
            }
            Ui.Pumped(() => window.Assist.CompletionNarrowedBy == typed, TimeSpan.FromSeconds(30));
            Ui.Draw();
            long cost = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.True(window.Assist.CompletionNarrowedBy == typed && window.Assist.CompletionLabels.Count == rows,
                $"Narrowed by '{typed}' the list shows {window.Assist.CompletionLabels.Count} rows, not {rows}");
            Ui.Settle();
            return cost;
        }
    }

    /// <summary>A completion list with room for fewer than its ten rows under its line and over it shows the rows the
    /// larger room has, inside the editor and clear of the line typed, and Down past them scrolls it, the row chosen
    /// still in sight.</summary>
    private void A_completion_list_with_no_room_for_its_ten_rows_shows_those_that_fit_the_row_chosen_among_them(MainWindow window)
    {
        window.Height = 500;
        Open(window, "Scenes.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "// Typed here.");
        editor.ScrollTo(new Vector(0, editor.ScrollOffset.Y + editor.PointOf(editor.Selections.Primary.Caret).Y - (editor.Bounds.Height / 2)));
        editor.Focus();
        Ui.Press(window, "ENTER");
        window.KeyTextInput("b");
        Ui.Settle();
        window.KeyTextInput("efore");
        Ui.WaitFor(() => window.Assist.CompletionNarrowedBy == "before" && window.Assist.CompletionLabels.Count >= 30,
            () => $"the thirty locals named before, where the list shows {window.Assist.CompletionLabels.Count} narrowed by {window.Assist.CompletionNarrowedBy}");
        Ui.Settle();
        InSight("as it opens");
        int rows = window.Assist.CompletionRowControls.Count;
        Assert.True(rows is >= 3 and < 10, $"The list shows {rows} rows mid-editor in a window 500 high, so the room was not short for its ten");
        for (int i = 0; i < 12; i++)
        {
            Ui.Press(window, "DOWN");
        }
        Ui.Settle();
        InSight("its thirteenth row chosen");
        Ui.Press(window, "ESCAPE");

        // The list inside the editor's rows and clear of the line typed, the row chosen one of those it shows.
        void InSight(string when)
        {
            Rect list = window.Assist.CompletionPlace!.Value;
            Rect room = new(editor.TranslatePoint(default, window)!.Value, editor.Bounds.Size);
            double line = editor.TranslatePoint(editor.PointOf(editor.Selections.Primary.Caret), window)!.Value.Y;
            Assert.True(room.Inflate(0.5).Contains(list) && (list.Bottom <= line + 0.5 || list.Top >= line + editor.LineHeight - 0.5),
                $"The completion list {when} lies at {list}, past the editor's rows at {room} or over the line typed at {line:0.#}: its last rows are cut off");
            string chosen = window.Assist.CompletionChosen!;
            Control? row = window.Assist.CompletionRowControls.FirstOrDefault(r => r.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == chosen));
            Rect? at = row is null ? null : new Rect(row.TranslatePoint(default, window)!.Value, row.Bounds.Size);
            Assert.True(at is { } stands && list.Inflate(0.5).Contains(stands),
                $"{when}, the row chosen, {chosen}, {(at is null ? "is none of the rows the list shows" : $"lies at {at}, outside the list at {list}")}: the person cannot see what Enter would write");
        }
    }

    /// <summary>A completion item's card of long overloads, taller than the editor's rows over the Run window, settles once
    /// where it shows most of itself, clear of the line typed and the list: 1920 wide beside the list, 1400 wide on its
    /// other side, 960 wide over or under the list and its line, at 960x500 past the editor with its list, and Serialize's
    /// card, at the editor's foot and near its top, never at its least beside the list (#3062); over the window a gap from
    /// its edges and bars. Escape closes both and the editor takes the next key.</summary>
    private void An_items_card_taller_than_the_editor_beside_the_list_over_a_tool_window_settles_where_it_shows_most_of_itself_clear_of_the_line_and_list_and_escape_closes_it(MainWindow window, AppSettings defaults)
    {
        foreach ((double width, double height, string filter, double from) in new[]
        {
            (1920.0, 1040.0, "", 0.5), (1400.0, 880.0, "", 0.5), (MainWindow.SmallestWidth, 700.0, "", 0.5), (MainWindow.SmallestWidth, MainWindow.SmallestHeight, "", 0.5),
            (MainWindow.SmallestWidth, 700.0, "Ser", 0.9), (MainWindow.SmallestWidth, 700.0, "Ser", 0.25),
        })
        {
            bool past = height == MainWindow.SmallestHeight;
            string item = filter.Length == 0 ? "Deserialize" : "Serialize";
            window.Width = width;
            window.Height = height;
            Open(window, "Scenes.cs");
            window.DockHost.Show(ToolWindowIds.Run);
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            // Each size a popup at a line is laid out at, counted; one laid out without end is hidden, so the step fails rather than hangs.
            Dictionary<Control, int> sizes = [];
            List<(Control Popup, EventHandler<SizeChangedEventArgs> Handler)> watching = [];
            foreach (Control popup in window.EditorArea.AssistLayer.Children.ToList())
            {
                EventHandler<SizeChangedEventArgs> handler = (_, _) =>
                {
                    sizes[popup] = sizes.GetValueOrDefault(popup) + 1;
                    if (sizes[popup] > EndlessSizes)
                    {
                        popup.IsVisible = false;
                    }
                };
                popup.SizeChanged += handler;
                watching.Add((popup, handler));
            }
            try
            {
                Ui.PlaceAfter(editor, "// Typed here.");
                editor.ScrollTo(new Vector(0, editor.ScrollOffset.Y + editor.PointOf(editor.Selections.Primary.Caret).Y - (editor.Bounds.Height * from)));
                editor.Focus();
                Ui.Press(window, "ENTER");
                window.KeyTextInput("System.Text.Json.JsonSerializer.");
                if (filter.Length > 0)
                {
                    Ui.WaitFor(() => window.Assist.IsCompletionOpen, "JsonSerializer's members listed");
                    window.KeyTextInput(filter);
                }
                Ui.WaitFor(() => sizes.Values.Any(n => n > EndlessSizes)
                    || (window.Assist.CompletionChosen == item && window.Assist.ItemCard?.GetVisualDescendants().OfType<ColouredCode>().Count() >= 8),
                    () => $"{item}'s card of overloads beside JsonSerializer's members, where it says {window.Assist.ItemDocumentation ?? "nothing"} at {width}x{height}");
                Ui.Settle();
                Border? card = window.Assist.ItemCard;
                int laidOut = card is null ? sizes.Values.Max() : sizes.GetValueOrDefault(card);
                Assert.True(card is not null && laidOut <= SettledSizes,
                    $"At {width}x{height} {item}'s card was laid out at another size {laidOut} times as it showed: placed again at every size it took, it never settles, and the window takes no key meanwhile");
                Ui.Hold(TimeSpan.FromMilliseconds(250), "frames for a card placed again to show it");
                Assert.True(sizes.GetValueOrDefault(card) == laidOut,
                    $"At {width}x{height} {item}'s card was laid out at another size {sizes.GetValueOrDefault(card) - laidOut} times once the window was quiet: it is placed again and again");
                Rect room = new(editor.TranslatePoint(default, window)!.Value, editor.Bounds.Size);
                (Rect list, Rect at) = window.Assist.ItemCardPlace!.Value;
                Rect held = window.Assist.ItemCardRoom!.Value;
                bool over = !room.Inflate(0.5).Contains(held);
                Assert.True(held.Inflate(0.5).Contains(at) && (over || !past),
                    $"At {width}x{height} {item}'s card lies at {at}, past {(over ? $"its room over the window at {held}" : $"the editor's rows at {room}: its foot stands over the Run window")}");
                Assert.True(new Rect(window.Bounds.Size).Deflate(Gaps.Normal - 0.5).Contains(at),
                    $"At {width}x{height} {item}'s card at {at} touches the window's edge or bars at {window.Bounds.Size}, where a popup over the window keeps a gap from them");
                Rect typed = new(room.X, editor.TranslatePoint(editor.PointOf(editor.Selections.Primary.Caret), window)!.Value.Y, room.Width, editor.LineHeight);
                Assert.False(at.Deflate(0.5).Intersects(typed) || at.Deflate(0.5).Intersects(list),
                    $"At {width}x{height} {item}'s card lies at {at}, over the {(at.Deflate(0.5).Intersects(typed) ? $"line typed at {typed}" : $"list and its filters at {list}")}: the person cannot see what they type or choose");
                ScrollViewer scrolled = Assert.Single(card.GetVisualDescendants().OfType<ScrollViewer>(), s => s.Content is StackPanel);
                if (!past && filter.Length == 0)
                {
                    Assert.True(scrolled.Extent.Height > scrolled.Viewport.Height + 1,
                        $"At {width}x{height} {item}'s card shows whole ({scrolled.Extent.Height:0.#} in {scrolled.Viewport.Height:0.#}), so the editor's room was not short for it");
                }
                // A card at its least beside the list is about a fifth of the narrowest window; anywhere else it shows more.
                Assert.True(scrolled.Extent.Height <= scrolled.Viewport.Height + 1 || at.Width > MainWindow.SmallestWidth / 4,
                    $"At {width}x{height} {item}'s card stands {at.Width:0.#} wide beside its list, at its least, scrolling {scrolled.Extent.Height:0.#} in {scrolled.Viewport.Height:0.#}, where over or under them it would show more of itself");
                // Its code broken only where it lays itself out, between tokens, never by the words' own wrapping inside a name.
                string? within = card.GetVisualDescendants().OfType<ColouredCode>()
                    .FirstOrDefault(code => code.Child is TextBlock words && words.TextLayout.TextLines.Count > code.Shown.Split('\n').Length)?.Shown;
                Assert.True(within is null, $"At {width}x{height} {item}'s card breaks its code inside a name:\n{within}");

                Ui.Press(window, "ESCAPE");
                Assert.True(!window.Assist.IsCompletionOpen && window.Assist.ItemCard is null,
                    $"At {width}x{height} Escape left the {(window.Assist.IsCompletionOpen ? "list" : "card")} open");
                Ui.Press(window, "BACK_SPACE");
                string line = editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line);
                Assert.True(line.TrimStart() == ("System.Text.Json.JsonSerializer." + filter)[..^1],
                    $"At {width}x{height} Backspace after Escape left the line '{line}': the editor did not take the key");
            }
            finally
            {
                foreach ((Control popup, EventHandler<SizeChangedEventArgs> handler) in watching)
                {
                    popup.SizeChanged -= handler;
                }
                ResetWindow(window, defaults);
            }
        }
    }

    /// <summary>A card of a long signature beside the completion list (#4314): at Passenger's own size it stands beside it, its
    /// signature a part a line and none broken; at a size so large that no place holds each part whole, it stands where it
    /// shows all of itself, its parts broken, rather than over the list, scrolled to a few lines.</summary>
    private void An_items_card_stands_beside_the_list_where_only_the_parts_of_its_signature_stand_apart_and_else_where_it_shows_most_of_itself(MainWindow window, AppSettings defaults)
    {
        foreach (double size in new[] { AppSettings.OwnCodeSize, 30 })
        {
            window.Width = 1400;
            window.Height = 880;
            Open(window, "Captures.cs");
            try
            {
                window.ApplySettings(window.Settings with { EditorFontSize = size });
                Ui.Settle();
                CodeEditor editor = window.EditorArea.CodeEditor;
                Ui.PlaceAfter(editor, "// Typed here.");
                editor.ScrollTo(new Vector(0, editor.ScrollOffset.Y + editor.PointOf(editor.Selections.Primary.Caret).Y - (editor.Bounds.Height * 0.75)));
                editor.Focus();
                Ui.Press(window, "ENTER");
                window.KeyTextInput("Captures.");
                Ui.WaitFor(() => window.Assist.CompletionChosen == "ReadEveryAsync<>" && window.Assist.ItemCard is not null,
                    () => $"ReadEveryAsync chosen with its card, where the list holds [{string.Join(", ", window.Assist.CompletionLabels.Take(10))}]");
                Ui.Settle();
                Border card = window.Assist.ItemCard!;
                int broken = card.GetVisualDescendants().OfType<ColouredCode>().Where(code => code.IsEffectivelyVisible).Sum(code => code.LinesBroken);
                (Rect list, Rect at) = window.Assist.ItemCardPlace!.Value;
                if (size == AppSettings.OwnCodeSize)
                {
                    Assert.True(at.X >= list.Right || at.Right <= list.X, $"At {size} the card at {at} stands over or under the list at {list}, over the code, though beside it each part of its signature stands whole");
                    Assert.True(broken == 0, $"At {size} the card at {at} breaks {broken} parts of its signature");
                    continue;
                }
                Assert.True(broken > 0, $"At {size} the card at {at} holds each part of its signature whole, so nothing here had to give way");
                double shown = card.GetVisualDescendants().OfType<ScrollViewer>().Where(s => s.Content is StackPanel).Select(s => Math.Min(1, s.Viewport.Height / s.Extent.Height)).FirstOrDefault(1);
                Assert.True(shown > 0.9, $"At {size} the card at {at} by the list at {list} shows {shown:P0} of itself, where beside the list it would show all but all of it");
            }
            finally
            {
                ResetWindow(window, defaults);
            }
        }
    }

    /// <summary>The sizes a card placed beside the list is laid out at past which it is taken to be placed without end.</summary>
    private const int EndlessSizes = 40;

    /// <summary>The most sizes a card placed beside the list is laid out at as it shows and settles: a few for its placing.</summary>
    private const int SettledSizes = 8;

    /// <summary>A window's completion list is laid out once as the window opens, off screen: its first list shows in row
    /// controls made then, so the first list a person asks for waits for no control to be made, styled or shaped.</summary>
    private void A_windows_first_completion_list_shows_in_the_rows_laid_out_as_the_window_opened(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.Settle();
        IReadOnlyList<Avalonia.Controls.Control> ahead = window.Assist.CompletionRowsLaidOut;
        Assert.True(ahead.Count >= 10 && !window.Assist.IsCompletionOpen,
            $"The window opened with {ahead.Count} completion rows laid out, the list {(window.Assist.IsCompletionOpen ? "showing" : "hidden")}: its first list would make its own");
        Ui.PlaceAfter(editor, "int result = Helper.Twice(2);");
        editor.Focus();
        Ui.Press(window, "ENTER");
        window.KeyTextInput("S");
        Ui.WaitFor(() => window.Assist.CompletionNarrowedBy == "S", "a statement's list narrowed by S");
        IReadOnlyList<Avalonia.Controls.Control> shown = window.Assist.CompletionRowControls;
        Assert.True(shown.Count > 0 && shown.All(ahead.Contains),
            $"The window's first list showed {shown.Count(row => !ahead.Contains(row))} of its {shown.Count} rows in controls it made then, not those laid out as the window opened");
        Ui.Press(window, "ESCAPE");
    }

    /// <summary>A statement's first letters show what is in scope while the server's types of namespaces not imported, held
    /// unanswered, are still to come; once they come they join the list, the row chosen meanwhile still chosen and the
    /// caret where it was, and typing on asks the server for no list. A name nothing in scope fits shows no list until
    /// they come, then theirs.</summary>
    private void A_statements_first_rows_show_before_the_types_of_namespaces_not_imported_which_join_them_leaving_the_choice(MainWindow window)
    {
        Open(window, "Program.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "int result = Helper.Twice(2);");
        editor.Focus();
        Ui.Press(window, "ENTER");
        Ui.Settle();
        // Roslyn lists the types of namespaces not imported once it has indexed them, so the name is typed again until it has.
        Ui.WaitFor(() =>
        {
            Typed("Str");
            bool indexed = window.Assist.CompletionLabels.Contains("StringBuilder");
            Ui.Press(window, "ESCAPE");
            Erased(3);
            if (!indexed)
            {
                Ui.Hold(TimeSpan.FromMilliseconds(250), "a pause before the name is typed again, as a person retries");
            }
            return indexed;
        }, "StringBuilder, of a namespace Program.cs does not import, in a statement's list");
        Passenger.Lsp.LanguageServer server = window.CSharpService!.Session!.Server;
        Passenger.Lsp.LspDocument lsp = window.CSharpService!.For(window.EditorArea.Active!)!.Lsp!;

        TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task held = server.HoldNextAnswer(Passenger.Roslyn.Extension.ExtensionMethods.LaterCompletion, _ => true, released.Task);
        bool watching = true;
        try
        {
            TypedPumped("St");
            Ui.AwaitPumped(held, "the types of namespaces not imported, come and held unanswered");
            IReadOnlyList<string> inScope = window.Assist.CompletionLabels;
            Assert.True(inScope.Count > 1 && inScope.Contains("string") && !inScope.Contains("String"),
                $"Narrowed by 'St' before the types of namespaces not imported came, the list showed [{string.Join(", ", inScope)}]");
            Ui.Press(window, "DOWN", settle: false);
            Ui.PumpUntil(() => window.Assist.CompletionChosen == inScope[1], $"{inScope[1]}, the second row, chosen");
            int caret = editor.Selections.Primary.Caret;
            released.SetResult();
            Ui.WaitFor(() => window.Assist.CompletionLabels.Any(label => !inScope.Contains(label)), "the types of namespaces not imported joining the list as they came");
            IReadOnlyList<string> joined = window.Assist.CompletionLabels;
            Assert.True(window.Assist.CompletionChosen == inScope[1] && editor.Selections.Primary.Caret == caret && window.Assist.CompletionNarrowedBy == "St",
                $"As the types of namespaces not imported joined the list, the chosen row went from {inScope[1]} to {window.Assist.CompletionChosen}, the caret from {caret} "
                + $"to {editor.Selections.Primary.Caret}: Enter would put in another name than the one chosen");
            Assert.True(inScope.Where(joined.Contains).SequenceEqual(joined.Where(inScope.Contains)),
                $"What was in scope showed [{string.Join(", ", inScope)}], and joined by the rest [{string.Join(", ", joined.Take(12))}…]: one list in two orders");

            Task asked = server.HoldNext(lsp.CompletionMethod, _ => Volatile.Read(ref watching), Task.CompletedTask);
            Typed("r");
            Assert.True(window.Assist.CompletionLabels.Contains("StringBuilder"), $"Narrowed by 'Str' the list joined showed [{string.Join(", ", window.Assist.CompletionLabels.Take(12))}…]");
            Assert.False(asked.IsCompleted, "Typing on into the list joined by the types of namespaces not imported asked the server for the list again");
            Ui.Press(window, "ESCAPE");
            Erased(3);
        }
        finally
        {
            Volatile.Write(ref watching, false);
            released.TrySetResult();
        }

        // Until the person moves, the first row is the one chosen, at the list's top, whatever joins it (#3579).
        TaskCompletionSource unmoved = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task heldFirst = server.HoldNextAnswer(Passenger.Roslyn.Extension.ExtensionMethods.LaterCompletion, _ => true, unmoved.Task);
        try
        {
            TypedPumped("S");
            Ui.AwaitPumped(heldFirst, "the types of namespaces not imported, come and held unanswered");
            IReadOnlyList<string> inScope = window.Assist.CompletionLabels;
            unmoved.SetResult();
            Ui.WaitFor(() => window.Assist.CompletionLabels.Any(label => !inScope.Contains(label)), "the types of namespaces not imported joining the list unmoved");
            IReadOnlyList<string> joined = window.Assist.CompletionLabels;
            // Those written as typed come first, in scope before the rest.
            string[] capitals = [.. inScope.TakeWhile(l => l[0] == 'S')];
            Assert.True(window.Assist.CompletionChosen == joined[0] && joined[0] == inScope[0] && joined.Take(capitals.Length).SequenceEqual(capitals),
                $"In scope for S were [{string.Join(", ", inScope.Take(6))}], and joined by the rest [{string.Join(", ", joined.Take(6))}] with {window.Assist.CompletionChosen} chosen, not the first with the rest after them");
            Ui.Press(window, "ESCAPE");
            Erased(1);
        }
        finally
        {
            unmoved.TrySetResult();
        }

        TaskCompletionSource releasedAgain = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task heldAgain = server.HoldNextAnswer(Passenger.Roslyn.Extension.ExtensionMethods.LaterCompletion, _ => true, releasedAgain.Task);
        try
        {
            TypedPumped("String");
            window.KeyTextInput("B");
            window.KeyTextInput("u");
            Ui.AwaitPumped(heldAgain, "the types of namespaces not imported, come and held unanswered");
            Ui.PumpUntil(() => !window.Assist.IsCompletionOpen, "the list closed on 'StringBu', which nothing in scope fits");
            releasedAgain.SetResult();
            Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "StringBuilder", "StringBuilder listed as the types of namespaces not imported came");
            Assert.Equal("StringBu", window.Assist.CompletionNarrowedBy);
            Ui.Press(window, "ESCAPE");
        }
        finally
        {
            releasedAgain.TrySetResult();
        }

        void Typed(string letters)
        {
            foreach (char letter in letters)
            {
                window.KeyTextInput(letter.ToString());
                Ui.Settle();
            }
        }

        void Erased(int letters)
        {
            for (int i = 0; i < letters; i++)
            {
                Ui.Press(window, "BACK_SPACE");
            }
        }

        // Each letter's rows awaited without waiting for the IDE to be quiet, which it is not while an answer is held.
        void TypedPumped(string letters)
        {
            string typed = string.Empty;
            foreach (char letter in letters)
            {
                typed += letter;
                window.KeyTextInput(letter.ToString());
                Ui.PumpUntil(() => window.Assist.CompletionNarrowedBy == typed, $"the list narrowed by '{typed}'");
            }
        }
    }

    /// <summary>A statement's list is the server's whole list, asked for once for the name: each key typed on narrows it here
    /// with no word to the server, and costs the UI thread what a key into a far shorter list does, counted rather than
    /// timed. The lists differ in length alone: a statement in Pantry's method and in Silo's lists each class's fields
    /// and the same rest, Silo's thousands more than the thousand the server cuts a list it is let cut to.</summary>
    private void A_statements_whole_list_narrows_here_as_its_name_is_typed_asking_the_server_nothing(MainWindow window)
    {
        (int fewItems, long fewKey) = StatementNarrowed(window, project.PathOf("Pantry.cs"));
        (int manyItems, long manyKey) = StatementNarrowed(window, project.PathOf("Silo.cs"));
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"A key narrowing a statement's list of {fewItems} items allocated {fewKey / 1024} KB on the UI thread; of {manyItems} items, {manyKey / 1024} KB");
        Assert.True(manyItems > 1000 && manyItems >= fewItems + 3700,
            $"A statement in Silo listed {manyItems} items and one in Pantry {fewItems}: the server cut the longer list");
        // Less than the least object for each item the longer list has more: whatever is made of an item is made off it.
        Assert.True(manyKey - fewKey < (manyItems - fewItems) * 24L,
            $"A key narrowing a statement's list of {manyItems} items allocated {manyKey / 1024} KB on the UI thread, against {fewKey / 1024} KB for {fewItems} "
            + $"items, {(manyKey - fewKey) / (manyItems - fewItems)} bytes for each item more: it scored them or made their rows there");
    }

    /// <summary>A statement's list of more than 10,000 items, a class's 13,500 fields among the types in reach, lists the
    /// 12,000 the name typed finds alike in the server's order, from its 1,000s on: none of those past its 10,000th item
    /// ahead of one before; and the server still describes the list's last item, which it finds by its sort text.</summary>
    private void A_statements_list_of_more_than_ten_thousand_lists_the_names_found_alike_in_the_servers_order()
    {
        string folder = PathNames.Canonical(TestFolders.Create("assist-lots-"));
        TestFolders.Write(folder, "Lots.csproj", TestProjects.Console());
        string yard = TestFolders.Write(folder, "Yard.cs", "static class Yard\n{\n" + string.Concat(Enumerable.Range(0, 1_500).Select(i => $"    public static int Bin{i:0000};\n"))
            + string.Concat(Enumerable.Range(0, 12_000).Select(i => $"    public static int Lot{i:00000};\n"))
            + "\n    public static int Tally()\n    {\n        int total = 0;\n        return total;\n    }\n}\n");
        Restore.Run(Path.Combine(folder, "Lots.csproj"));
        MainWindow window = Ui.OpenFolder(folder, autosaves: false);
        try
        {
            window.OpenFile(yard);
            Ui.Settle();
            Assert.True(window.CSharpService?.IsReady, window.CSharpService?.State.English);
            CodeEditor editor = window.EditorArea.CodeEditor;
            Ui.PlaceAfter(editor, "        int total = 0;");
            editor.Focus();
            Ui.Press(window, "ENTER");
            Ui.Settle();
            string typed = string.Empty;
            foreach (string letter in new[] { "L", "o", "t" })
            {
                typed += letter;
                window.KeyTextInput(letter);
                Ui.WaitFor(() => window.Assist.CompletionNarrowedBy == typed, $"a statement's list narrowed by {typed}");
            }
            Passenger.Lsp.LspDocument lsp = window.CSharpService!.For(window.EditorArea.Active!)!.Lsp!;
            int caret = editor.Selections.Primary.Caret;
            Passenger.Lsp.CompletionList whole = Ui.Await(Waiting.Apart(() => lsp.CompletionAsync(caret, null)), "a statement's list").List!;
            List<string> served = [.. whole.Items.Select(i => i.Label).Where(l => l.StartsWith("Lot", StringComparison.Ordinal))];
            int first = whole.Items.FindIndex(i => i.Label.StartsWith("Lot", StringComparison.Ordinal));
            Assert.True(first >= 1_000 && whole.Items.Count > 10_000 && whole.Items.Skip(10_000).Any(i => i.Label.StartsWith("Lot", StringComparison.Ordinal)),
                $"A statement's list of {whole.Items.Count} items has the fields from its {first}th, not from its 1,000s to past its 10,000th, which this test is about");
            IReadOnlyList<string> shown = window.Assist.CompletionLabels;
            Assert.True(shown.Count > 0 && shown.SequenceEqual(served.Take(shown.Count)),
                $"Narrowed by 'Lot' the list shows {string.Join(", ", shown.Take(5))} first, where the server lists {string.Join(", ", served.Take(5))} first: "
                + "names the server lists past its 10,000th item go ahead of those it lists before them");
            Passenger.Lsp.CompletionItem last = whole.Items[^1];
            Passenger.Lsp.CompletionItem? described = Ui.Await(Waiting.Apart(() => lsp.ResolveAsync(last)), $"{last.Label} described");
            Assert.True(described?.Documentation is not null,
                $"The server described nothing of {last.Label}, the list's last item, sorted by {last.SortText}: it found no item of its list that sorts so");
            Ui.Press(window, "ESCAPE");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A statement begun in a class's own method and its name typed a letter at a time: how many items the list
    /// has, whole, and the least the UI thread allocates from a key to the narrower list shown, the server asked nothing
    /// after the list's first letter.</summary>
    private static (int Items, long Key) StatementNarrowed(MainWindow window, string path)
    {
        string type = Path.GetFileNameWithoutExtension(path);
        window.OpenFile(path);
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "        int total = 0;");
        editor.Focus();
        Ui.Press(window, "ENTER");
        Ui.Settle();
        window.KeyTextInput("R");
        Ui.WaitFor(() => window.Assist.CompletionNarrowedBy == "R" && window.Assist.CompletionLabels.Contains("Ration000"), $"a statement's list in {type} narrowed by R");
        Passenger.Lsp.LspDocument lsp = window.CSharpService!.For(window.EditorArea.Active!)!.Lsp!;
        int caret = editor.Selections.Primary.Caret;
        Passenger.Lsp.CompletionList? whole = Ui.Await(Waiting.Apart(() => lsp.CompletionAsync(caret, null)), $"a statement's list in {type}").List;
        Assert.True(whole is { IsIncomplete: false }, $"The server said a statement's list of {whole?.Items.Count} items in {type} left items out");
        TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool watching = true;
        Task asked = window.CSharpService!.Session!.Server.HoldNext(lsp.CompletionMethod, _ => Volatile.Read(ref watching), released.Task);
        string typed = "R";
        long key = long.MaxValue;
        try
        {
            foreach (string letter in new[] { "a", "t", "i", "o", "n" })
            {
                typed += letter;
                long before = GC.GetAllocatedBytesForCurrentThread();
                window.KeyTextInput(letter);
                Ui.Pumped(() => window.Assist.CompletionNarrowedBy == typed, TimeSpan.FromSeconds(30));
                key = Math.Min(key, GC.GetAllocatedBytesForCurrentThread() - before);
                Assert.True(window.Assist.CompletionNarrowedBy == typed, $"The list never showed its rows for '{typed}'");
                Ui.Settle();
                Assert.False(asked.IsCompleted, $"Typing '{letter}' into a statement's whole list in {type} asked the server for the list again");
            }
            Assert.True(window.Assist.CompletionLabels.FirstOrDefault() == "Ration000",
                $"Narrowed by '{typed}' the list shows {string.Join(", ", window.Assist.CompletionLabels.Take(5))} first");
        }
        finally
        {
            Volatile.Write(ref watching, false);
            released.TrySetResult();
        }
        Ui.Press(window, "ESCAPE");
        return (whole!.Items.Count, key);
    }

    private void Open(MainWindow window, string file)
    {
        Assert.Null(window.OpenFile(project.PathOf(file)));
        window.EditorArea.CodeEditor.Focus();
        Ui.Settle();
    }

    /// <summary>Dismisses popups, resets settings, window size and tool panes, and discards unsaved tabs on a shared window.</summary>
    private void ResetWindow(MainWindow window, AppSettings defaults, double width = 1200, double height = 800)
    {
        window.Confirm = null!;
        window.PickDiagramSave = null!;
        window.MouseMove(new Point(1, 1), Avalonia.Input.RawInputModifiers.None);
        window.Assist.Dismiss(window);
        for (int i = 0; i < 4 && (window.IsPopupOpen || window.OpenContextMenu is not null || window.Assist.AtLine is not null || window.Assist.IsCompletionOpen
            || window.Assist.HoverCard is not null || window.Assist.SignatureCard is not null || window.Assist.Offered.Count > 0 || window.Assist.Renaming is not null); i++)
        {
            Ui.Press(window, "ESCAPE");
        }
        window.DockHost.Hide(ToolWindowIds.Find);
        window.DockHost.Hide(ToolWindowIds.Hierarchy);
        window.DockHost.Hide(ToolWindowIds.Structure);
        window.DockHost.Hide(ToolWindowIds.Problems);
        window.DockHost.Hide(ToolWindowIds.Run);
        window.DockHost.Hide(ToolWindowIds.CodeQuality);
        window.DockHost.SetMode(window.DockHost[ToolWindowIds.CodeQuality], Passenger.App.Docking.ToolMode.Docked);
        List<(string Path, string Text)> dirty = [];
        foreach (OpenDocument open in window.EditorArea.Documents.ToList())
        {
            if (open.Text.IsModified && open.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
                && PathNames.IsUnder(open.Path, project.Folder) && File.Exists(open.Path))
            {
                dirty.Add((open.Path, File.ReadAllText(open.Path)));
            }
            window.EditorArea.CloseDeleted(open);
        }
        window.EditorArea.CloseAll();
        window.RequestedThemeVariant = null;
        if (window.Settings != defaults)
        {
            window.ApplySettings(defaults);
            if (!defaults.SolutionWideAnalysis)
            {
                Ui.WaitFor(() => (window.CSharpService is null || !window.CSharpService.IsAnalysing) && window.BottomPanel.Problems.SolutionProblems is null,
                    "solution-wide analysis to stop");
            }
        }
        window.EditorArea.CodeEditor.ShowParameterHints = true;
        if (Math.Abs(window.Width - width) > 0.5 || Math.Abs(window.Height - height) > 0.5)
        {
            window.Width = width;
            window.Height = height;
        }
        Ui.Settle();
        if (dirty.Count > 0 && window.CSharpService is { IsReady: true, Session: not null })
        {
            WaitHeld(window, dirty);
        }
    }

    private static void WaitHeld(MainWindow window, string path, string text) => WaitHeld(window, [(path, text)]);

    private static void WaitHeld(MainWindow window, IReadOnlyList<(string Path, string Text)> files)
    {
        Dictionary<string, string> hashes = files.ToDictionary(
            f => PathNames.Canonical(f.Path),
            f => TextHash.Of(f.Text),
            PathNames.Comparer);
        string[] served = [.. hashes.Keys];
        Task<IReadOnlyList<TextHeld>>? asking = null;
        Ui.WaitFor(() =>
        {
            if (asking is { IsCompletedSuccessfully: true } done
                && hashes.All(want => done.Result.FirstOrDefault(h => PathNames.SameFile(h.Path, want.Key))?.Hash == want.Value))
            {
                return true;
            }
            if (asking is null || asking.IsCompleted)
            {
                asking = window.CSharpService!.Session!.HeldTextsAsync(served);
            }
            return false;
        }, $"the language server to hold {string.Join(", ", files.Select(f => Path.GetFileName(f.Path)))} as written");
    }

    private static void WaitDropped(MainWindow window, IReadOnlyList<string> paths)
    {
        string[] served = [.. paths.Select(PathNames.Canonical)];
        Task<IReadOnlyList<TextHeld>>? asking = null;
        Ui.WaitFor(() =>
        {
            if (asking is { IsCompletedSuccessfully: true } done && done.Result.All(h => h.Hash is null))
            {
                return true;
            }
            if (asking is null || asking.IsCompleted)
            {
                asking = window.CSharpService!.Session!.HeldTextsAsync(served);
            }
            return false;
        }, "the language server to drop the deleted files");
    }

    /// <summary>Two methods laid out wrongly, the second's first line indented two spaces too far.</summary>
    private const string SelectedLines = "static class Selected\n{\n    public static int First( int a,int b )\n    {\n        return a+b;\n    }\n\n"
        + "      public static int Second(int a, int b)\n    {\n        return a * b;\n    }\n}\n";

    /// <summary>A method with a line indented a level too far, in six spaces as the file has them.</summary>
    private const string Sixes = "static class Sixes\n{\n      public static int Value()\n      {\n            int total = 1;\n                  return total;\n      }\n}\n";

    /// <summary>Two methods each with a line as badly indented as the other's, in four spaces as the file has them.</summary>
    private const string Ragged = "static class Ragged\n{\n    public static int Untouched()\n    {\n        int one = 1;\n            return one;\n    }\n\n"
        + "    public static int Chosen()\n    {\n        int two = 2;\n            return two;\n    }\n}\n";

    /// <summary>A small console project on disk, restored once for every test, and the warm server they share on it.</summary>
    public sealed class Project : SharedProject
    {
        public Project()
            : base("assist-")
        {
            File.WriteAllText(PathOf("Sample.csproj"),
                TestProjects.Console());
            File.WriteAllText(PathOf("Program.cs"), "class Program\n{\n    static void Main()\n    {\n        int result = Helper.Twice(2);\n    }\n}\n");
            File.WriteAllText(PathOf(".editorconfig"), """
                root = true

                [RenameOffers.cs]
                dotnet_naming_rule.static_fields.symbols = static_fields
                dotnet_naming_rule.static_fields.style = static_style
                dotnet_naming_rule.static_fields.severity = suggestion
                dotnet_naming_symbols.static_fields.applicable_kinds = field
                dotnet_naming_symbols.static_fields.required_modifiers = static
                dotnet_naming_style.static_style.required_prefix = s_
                dotnet_naming_style.static_style.capitalization = camel_case
                """);
            File.WriteAllText(PathOf("RenameOffers.cs"), """
                using System.Collections.Generic;
                using System.Threading.Tasks;

                namespace Renaming;

                sealed class Order;
                sealed class CustomerOrder;
                sealed class CustomerOrderRepository;
                sealed class InventoryAdjustmentRequest;
                readonly record struct CustomerId(int Value);
                interface IRepository<T>;

                sealed class RenameOffers
                {
                    public static readonly Order stash = new();
                    public Order Item { get; } = new();
                    public void With(Order target) { }
                    public void WithAll(IEnumerable<Order> sequence) { }
                    public void WithConcrete(CustomerOrderRepository service) { }
                    public void WithGeneric(IRepository<CustomerOrder> storage) { }
                    public void WithList(List<CustomerOrder> buffer) { }
                    public void WithNumbers(List<int> counts) { }
                    public void WithDictionary(IReadOnlyDictionary<CustomerId, CustomerOrder> table) { }

                    public async Task<int> CountAsync()
                    {
                        var draft = await GetPendingOrdersAsync();
                        return draft.Length;
                    }

                    public async Task<int> CountWithConflictAsync()
                    {
                        Order[] orders = [];
                        var other = await GetPendingOrdersAsync();
                        return other.Length + orders.Length;
                    }

                    public static int CountInventory()
                    {
                        var overflow = GetPendingInventoryAdjustmentRequests();
                        return overflow.Count;
                    }

                    private static List<InventoryAdjustmentRequest> GetPendingInventoryAdjustmentRequests() => [];
                    private static Task<Order[]> GetPendingOrdersAsync() => Task.FromResult<Order[]>([]);
                }
                """);
            File.WriteAllText(PathOf("RenameReader.cs"), "namespace Renaming;\n\nstatic class RenameReader { public static Order Read() => RenameOffers.stash; }\n");
            File.WriteAllText(PathOf("Helper.cs"), "static class Helper\n{\n    public static int Twice(int value) => value * 2;\n}\n");
            File.WriteAllText(PathOf("AttributeUses.cs"), """
                static class AttributeUses
                {
                    public static void Run()
                    {
                        Cache cache = new Cache(2);
                        _ = cache.Count;
                        _ = cache.Capacity;
                        cache.Changed += static () => { };
                        cache.Clear(1);
                        cache.Clear("key");
                        cache.Set(3);
                        _ = cache.Pair((1, 2));
                        cache.Extend(3);
                        cache.Reset();
                        cache.Load();
                        _ = System.Text.Json.JsonSerializer.Deserialize<int[]>("[1]");
                    }
                }
                """);
            File.WriteAllText(PathOf("AttributedCache.cs"), """
                using System;
                using System.ComponentModel;

                [CachePolicy("cache")]
                sealed class Cache
                {
                    private const int DefaultPriority = 2;
                    public Cache([CachePolicy("capacity")] int capacity) => Capacity = capacity;
                    [CachePolicy("property")] public int Count { get; }
                    [CachePolicy("field", Slots = new int[] { })] public int Capacity = 8;
                    [CachePolicy("event")] public event Action? Changed;

                    /// <summary>Clears the requested number of entries.</summary>
                    [CachePolicy("short", Priority = DefaultPriority)]
                    [Description("Evicts entries")]
                    public void Clear([CachePolicy("count", Priority = 1)] int count, [CachePolicy("scope")] string scope = "default") => Changed?.Invoke();

                    [CachePolicy("named")]
                    public void Clear([CachePolicy("key")] string key) { }
                    public void Set([CachePolicy("value", Slots = new int[] { 1, 2 })] int @class) { }
                    public (int value, int size) Pair([CachePolicy("pair")] (int, int) value) => value;
                    [Kept] public void Reset() { }
                    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reads every type", Url = "https://example.invalid/trimming")]
                    [System.Diagnostics.CodeAnalysis.RequiresAssemblyFiles]
                    public void Load() { }

                    private sealed class KeptAttribute : Attribute;
                }

                static class CacheExtensions
                {
                    [CachePolicy("extend")]
                    public static void Extend([CachePolicy("receiver")] this Cache cache, [CachePolicy("size")] int size) { }
                }

                sealed class CachePolicyAttribute(string name) : Attribute
                {
                    public string Name { get; } = name;
                    public int Priority { get; set; }
                    public int[]? Slots { get; set; }
                }
                """);
            File.WriteAllText(PathOf("Complexity.cs"), """
                class ComplexityFixture
                {
                    int Plain() => 0;
                    int Medium(bool a)
                    {
                        if (a) { if (a) { if (a) { } } }
                        if (a && a) { }
                        return 0;
                    }
                    int High(bool a)
                    {
                        if (a) { if (a) { if (a) { if (a) { if (a) { if (a) { } } } } } }
                        return 0;
                    }
                }
                """);
            File.WriteAllText(PathOf("Shapes.cs"), "interface IShape\n{\n    int Sides { get; }\n}\n\nclass Square : IShape\n{\n    public int Sides => 4;\n}\n");
            File.WriteAllText(PathOf("Gauges.cs"), "interface IGauge\n{\n    /* Read */ int Read();\n}\n\nclass Dial : IGauge\n{\n    public int Read() => 1;\n}\n\n"
                + "static class Readings\n{\n    static int Both(Dial dial, IGauge any) => dial.Read() + any.Read();\n}\n");
            File.WriteAllText(PathOf("Meters.cs"), "interface IMeter\n{\n    int Read();\n}\n\nclass Analog : IMeter\n{\n    public int Read() => 1;\n}\n\n"
                + "class Digital : IMeter\n{\n    public int Read() => 2;\n}\n\nclass Crate\n{\n    public virtual int Size() => 0;\n}\n\nclass Chest : Crate\n{\n"
                + "    public override int Size() => 1;\n}\n\nstatic class Meters\n{\n"
                + "    static int Sum(IMeter any, Analog analog, Crate crate, Chest chest) => any.Read() + analog.Read() + crate.Size() + chest.Size();\n\n"
                + "    static Crate Made() => new();\n}\n");
            File.WriteAllText(PathOf("Checks.cs"), "using System;\n\nclass Checks\n{\n    public Checks() { }\n\n    [Fact]\n    public void Adds() { }\n\n    [SetsUp]\n    public void Ready() { }\n\n"
                + "    public void Helper() { }\n\n    public override string ToString() => \"checks\";\n}\n\nclass FactAttribute : Attribute { }\n\nclass SetsUpAttribute : Attribute { }\n");
            File.WriteAllText(PathOf("Area.cs"), "static class Area\n{\n    public static int Of(int width, int height) => width * height;\n    public static int Room() => Of(3, 4);\n}\n");
            File.WriteAllText(PathOf("Point.cs"), "class Point\n{\n    public int X { get; }\n    public int Y { get; }\n}\n");
            File.WriteAllText(PathOf("Selected.cs"), SelectedLines);
            // A Unity script, its engine stood in for by the one class its messages are known by.
            File.WriteAllText(PathOf("Scripts.cs"), "namespace UnityEngine\n{\n    public class MonoBehaviour\n    {\n    }\n}\n\nclass Spinner : UnityEngine.MonoBehaviour\n{\n    public int Turns;\n}\n");
            File.WriteAllText(PathOf("Figures.cs"), "class Figure\n{\n    public virtual double Perimeter() => 0;\n    public virtual string Describe(string prefix) => prefix;\n}\n\n"
                + "class Disc : Figure\n{\n    public double Radius { get; set; }\n}\n");
            File.WriteAllText(PathOf("Loop.cs"), "static class Loop\n{\n    public static int Sum()\n    {\n        int total = 0;\n        for (int i = 0; i < 10; i++)\n        {\n            total += i * 2;\n        }\n        return total;\n    }\n}\n");
            // Roslyn ends a line at each of these in the comment; the editor's lines end only at '\n'.
            File.WriteAllText(PathOf("Separators.cs"), "static class Separators\n{\n    /* Pasted:\u2028a line separator,\u2029a paragraph separator,\u0085a next line,\ra carriage return. */\n    public static int Value()\n    {\n        int total = 1;\n          return total;\n    }\n}\n");
            File.WriteAllText(PathOf("Separated.cs"), $"interface ISeparated\n{{\n    int Value();\n}}\n\n/* Pasted:{(char)0x2028}a{(char)0x2029}b{(char)0x85}c\rd */\n"
                + "class FirstSeparated : ISeparated\n{\n    public int Value() => 1;\n}\n\nclass SecondSeparated : ISeparated\n{\n    public int Value() => Separators.Value();\n}\n");
            File.WriteAllText(PathOf("Crlf.cs"), "static class Crlf\r\n{\r\n    public static int One()\r\n    {\r\n          return 1;\r\n    }\r\n}\r\n");
            // Each file under Breaks the server writes with the other line break than its own, on any system.
            Directory.CreateDirectory(PathOf("Breaks"));
            File.WriteAllText(PathOf("Breaks/.editorconfig"), "root = true\n\n[LfFile.cs]\nend_of_line = crlf\n\n[CrlfFile.cs]\nend_of_line = lf\n");
            File.WriteAllText(PathOf("Breaks/LfFile.cs"), "class LfFile\n{\n    public int X { get; }\n\n    static void Make()\n    {\n        int made = 0;\n    }\n}\n");
            File.WriteAllText(PathOf("Breaks/CrlfFile.cs"), "class CrlfFile\r\n{\r\n    public int X { get; }\r\n\r\n    static void Make()\r\n    {\r\n        int made = 0;\r\n    }\r\n}\r\n");
            // Tabs: an .editorconfig asks for tabs. Detected: no .editorconfig says, and each file's own lines do.
            Directory.CreateDirectory(PathOf("Tabs"));
            File.WriteAllText(PathOf("Tabs/.editorconfig"), "[*.cs]\nindent_style = tab\ninsert_final_newline = true\n");
            File.WriteAllText(PathOf("Tabs/Tabbed.cs"), "class Tabbed\n{\n\tpublic int X { get; }\n\n\tstatic void Make()\n\t{\n\t\tint made = 0;\n\t}\n}\n");
            // Keys: an .editorconfig setting what Roslyn reads, and what nothing reads.
            Directory.CreateDirectory(PathOf("Keys"));
            File.WriteAllText(PathOf("Keys/.editorconfig"), "[*.cs]\ncsharp_style_var_elsewhere = true:warning\ndotnet_diagnostic.IDE0008.severity = suggestion\n"
                + "dotnet_diagnostic.ZZ9999.severity = warning\ncsharp_unread_option = true\ncsharp_space_after_cast = sometimes\nend_of_line = lfx\n");
            Directory.CreateDirectory(PathOf("Detected"));
            File.WriteAllText(PathOf("Detected/TwoSpaces.cs"), "class TwoSpaces\n{\n  public int X { get; }\n\n  static void Make()\n  {\n    int made = 0;\n    if (made > 0)\n    {\n      made--;\n    }\n  }\n}\n");
            File.WriteAllText(PathOf("Detected/Sixes.cs"), Sixes);
            File.WriteAllText(PathOf("Detected/TabsOwn.cs"), "class TabsOwn\n{\n\tpublic int X { get; }\n\n\tstatic void Make()\n\t{\n\t\tint made = 0;\n\t}\n}\n");
            File.WriteAllText(PathOf("Inferred.cs"), "using System;\nusing System.Collections.Generic;\n\nstatic class Inferred\n{\n    public static int Run()\n    {\n"
                + "        var list = new List<int>();\n        var total = Area.Of(3, 4);\n        Func<int, int> square = n => n * n;\n"
                + "        list.ForEach(item => total += square(item));\n        List<int> kept = new();\n        total += Count(new());\n"
                + "        var (first, second) = (total, \"two\");\n        return first + second.Length + kept.Count;\n    }\n\n"
                + "    private static int Count(List<int> values) => values.Count;\n}\n");
            // Tidy: laid out from the Explorer, one file open and one not.
            Directory.CreateDirectory(PathOf("Tidy"));
            File.WriteAllText(PathOf("Tidy/Crooked.cs"), Crooked);
            File.WriteAllText(PathOf("Tidy/Spaced.cs"), Spaced);
            File.WriteAllText(PathOf("Messy.cs"), "using System.Text;\nusing System;\nusing System.Collections.Generic;\n\nstatic class Messy\n{\n    public static int Count()\n    {\n          List<string> names = [];\n        Console.WriteLine(names.Count);\n      return names.Count;\n    }\n}\n");
            // Each one test's own, which no other file uses: written by the test, it cost the warm server before and after it.
            File.WriteAllText(PathOf("Pairs.cs"), "class Counter(int start)\n{\n    public int Start => start;\n}\n\nrecord Pair(int Left, int Right)\n{\n"
                + "    public static int Sum(Pair pair) => pair.Left + new Counter(pair.Right).Start;\n}\n");
            File.WriteAllText(PathOf("Greeters.cs"), "class Greeter(string name, int times)\n{\n    public string Name => name;\n\n    public int Times => times;\n\n"
                + "    public static Greeter Of(string name)\n    {\n        Greeter made = new(name, 2);\n        return made;\n    }\n}\n");
            File.WriteAllText(PathOf("Releases.cs"), "record Release(string Version, int Downloads)\n{\n    public string Headline =>\n        Version\n        + \" \" + Version;\n}\n");
            File.WriteAllText(PathOf("Queried.cs"), "using System.Linq;\n\nnamespace Queries\n{\n    public static class QueryFirsts\n    {\n"
                + "        public static T FirstOrDefaultAsync<T>(this IQueryable<T> source) => source.FirstOrDefault();\n    }\n}\n\n"
                + "static class Queried\n{\n    public static int First(IQueryable<int> numbers) => numbers.Where(n => n > 1).FirstOrDefault();\n}\n");
            File.WriteAllText(PathOf("ReleaseReaders.cs"), "static class ReleaseReaders\n{\n    public static string Of(Release release) => release.Version;\n\n"
                + "    public static Release Next(Release release) => release with { Version = \"2.0\" };\n}\n");
            File.WriteAllText(PathOf("Mixed.cs"), "static class Mixed\n{\n    /* Pasted:\u2028one,\r\ntwo,\u0085three. */\n    public static int Value()\n    {\n        int total = 1;\n          return total;\n    }\n}\n");
            File.WriteAllText(PathOf("Halves.cs"), "static class Halves\n{\n    /* one,\r\ntwo,\r\nthree. */\n    public static int Value()\n    {\n        int total = 1;\n        return total;\n    }\n}\n");
            File.WriteAllText(PathOf("Average.cs"), "using System.Collections.Generic;\n\nstatic class Average\n{\n    public static double Of(IEnumerable<int> values)\n    {\n"
                + "        int total = 0;\n        int count = 0;\n        foreach (int value in values)\n        {\n            total += value;\n            count++;\n        }\n"
                + "        return total / count;\n    }\n}\n");
            File.WriteAllText(PathOf("Casts.cs"), "static class Casts\n{\n    public static int Three() => (int)3;\n}\n");
            File.WriteAllText(PathOf("Kinds.cs"), KindsCode);
            File.WriteAllText(PathOf("Wares.cs"), "partial class Ware\n{\n    public int Price => 1;\n}\n\npartial class Ware\n{\n    public virtual int Weight() => Price;\n}\n\n"
                + "class Tin : Ware\n{\n    public override int Weight() => 2;\n\n    public static int Of(Tin tin) => tin.Weight();\n}\n");
            File.WriteAllText(PathOf("Ragged.cs"), Ragged);
            File.WriteAllText(PathOf("Fits.cs"), FitsCode);
            File.WriteAllText(PathOf("Marks.cs"), "static class Marks\n{\n    public static int Greet()\n    {\n        int नमस्ते = 1;\n        int twice = ;\n        return ;\n    }\n}\n");
            File.WriteAllText(PathOf("Wide.cs"), "static class Wide\n{\n    public static int Four()\n    {\n        return Area.Of(2, 2);\n    }\n}\n", Encoding.Unicode);
            File.WriteAllText(PathOf("Actions.cs"), "static class Actions\n{\n    public static int Go()\n    {\n        int half = Half(4);\n"
                + "        Missing gone = null;\n        return half;\n    }\n\n    private static int Half(int value) => value / 2;\n}\n");
            File.WriteAllText(PathOf("Scenes.cs"), ScenesCode);
            // Documented as .NET documents String.Join(String, IEnumerable<String>): no space between the full stop and the paramref.
            File.WriteAllText(PathOf("Joins.cs"), "using System.Collections.Generic;\n\nstatic class Joins\n{\n"
                + "    /// <summary>Joins the values.</summary>\n"
                + "    /// <param name=\"separator\">The string to use as a separator.<paramref name=\"separator\"/> is put between values only.</param>\n"
                + "    /// <param name=\"values\">The values to join.</param>\n"
                + "    public static string Join(string separator, IEnumerable<string> values) => string.Join(separator, values);\n\n"
                + "    public static string Both(List<string> names) => Join(\", \", names) + string.Join(\", \", names);\n}\n");
            // Documentation naming a path in its words and as code, and quoting a word.
            File.WriteAllText(PathOf("Paths.cs"), "static class Paths\n{\n"
                + "    /// <summary>Keeps its logs under <c>C:\\temp</c>, in C:\\temp\\logs, &quot;never&quot; elsewhere.</summary>\n"
                + "    public static int Keep() => 1;\n}\n");
            // A global alias the project's other files take, which only the server reads for a method breakpoint.
            File.WriteAllText(PathOf("Captures.cs"), "using System;\nusing System.Collections.Generic;\nusing System.Threading;\nusing System.Threading.Tasks;\n\n"
                + "static class Captures\n{\n    /// <summary>Reads every capture whose key is wanted and gives each under its key, in the order the keys were given; a key no capture has is left out.</summary>\n"
                + "    public static Task<IReadOnlyDictionary<string, TCapture>> ReadEveryAsync<TCapture>(IEnumerable<string> keys, Func<string, bool> wanted, CancellationToken cancel = default) => null!;\n\n"
                + "    public static void Use()\n    {\n        // Typed here.\n        Counts.Counted();\n    }\n}\n\n"
                + "static class Counts\n{\n    /// <summary>How often each key was captured since the last time it was asked, those never captured left out, whoever asks and however often.</summary>\n"
                + "    public static Dictionary<string, int> Counted() => [];\n}\n");
            File.WriteAllText(PathOf("LedgerKeys.cs"), "global using LedgerKey = System.Guid;\n");
            File.WriteAllText(PathOf("Ledger.cs"), "static class Ledger\n{\n    public static int Post(LedgerKey key, int count) => count;\n}\n");
            File.WriteAllText(PathOf("Worker.cs"), """
                public sealed class Worker
                {
                    public Worker()
                    {
                    }

                    public int Count { get; private set; }

                    /// <summary>Calls <see cref="Worker.Reset(int)"/> with the requested count.</summary>
                    /// <param name="count">The reset count.</param>
                    public void Run(int count) => Reset(count);

                    private void Reset(int count)
                    {
                    }
                }
                """);
            File.WriteAllText(PathOf("Documented.cs"), """
                static class Documented
                {
                    /// <summary>
                    /// Use the &lt;b&gt;quantity&lt;/b&gt; in the &lt;see href=&quot;https://example.test/guide?x=1&amp;y=2&quot;&gt;guide&lt;/see&gt;.
                    /// See <see cref="Related"/> or type <c>&lt;b&gt;literal&lt;/b&gt;</c>. Pass <i>any value</i> or <see langword="null"/>. It comes back <u>unchanged</u>.
                    /// <para>Echo a <paramref name="value"/> of type <typeparamref name="T"/>.<br/>Second line.</para>
                    /// <list type="bullet"><item><description>First step</description></item></list>
                    /// <list type="number"><item><description>Return the input</description></item></list>
                    /// <list type="table">
                    /// <listheader><term>Input</term><description>Result</description></listheader>
                    /// <item><term><c>hello</c></term><description>The same string</description></item>
                    /// <item><term><c>42</c></term><description>The same integer</description></item>
                    /// </list>
                    /// <code>string text = Echo("hello");</code>
                    /// <code>[INFO] Worker ready</code>
                    /// </summary>
                    /// <param name="value">The <b>value</b> in the <see href="https://example.test/guide?x=1&amp;y=2">parameter guide</see>.
                    /// <list type="table"><item><term><c>T</c></term><description>The input type</description></item></list>
                    /// </param>
                    public static T Echo<T>(T value) => value;
                    public static int Related() => 0;

                    /// <summary>Scales a value.</summary>
                    /// <typeparam name="TUnit">The unit it is measured in.</typeparam>
                    /// <param name="value">The value to scale.</param>
                    /// <param name="factor">How many times <b>over</b>.</param>
                    /// <returns>The value scaled.</returns>
                    /// <exception cref="System.ArgumentOutOfRangeException">The factor is below zero.</exception>
                    /// <remarks>Rounds toward zero. A scale asked for later is none until its awaiter, a <see cref="System.Runtime.CompilerServices.ConfiguredValueTaskAwaitable{TResult}.ConfiguredValueTaskAwaiter"/>, has ended.</remarks>
                    /// <example><code>int twice = Scale&lt;int&gt;(2, 2);</code></example>
                    /// <seealso cref="Related"/>
                    public static int Scale<TUnit>(int value, int factor) => value * factor;

                    /// <summary>Doubles a value.</summary>
                    /// <returns>Twice the value.</returns>
                    public static int Doubled(int value) => value * 2;
                }

                static class Reader
                {
                    public static int Run()
                    {

                        return Documented.Echo(1);
                    }
                }
                """);
            // A statement's completion with no usings, and with the usings a project's implicit ones bring.
            const string Statement = "\nstatic class Statement\n{\n    public static int Sum()\n    {\n        int total = 0;\n        return total;\n    }\n}\n";
            File.WriteAllText(PathOf("Bare.cs"), Statement.Replace("Statement", "Bare", StringComparison.Ordinal));
            File.WriteAllText(PathOf("Used.cs"), "using System;\nusing System.Collections.Generic;\nusing System.IO;\nusing System.Linq;\nusing System.Net.Http;\n"
                + "using System.Threading;\nusing System.Threading.Tasks;\n" + Statement.Replace("Statement", "Used", StringComparison.Ordinal));
            // Two classes alike but for how many members they have, every one named alike, fewer than the server's thousand.
            File.WriteAllText(PathOf("Pantry.cs"), Rations("Pantry", 220));
            File.WriteAllText(PathOf("Granary.cs"), Rations("Granary", 980));
            // A class of thousands of fields, whose statements list far more than the server's thousand.
            File.WriteAllText(PathOf("Silo.cs"), Rations("Silo", 4000));
            File.WriteAllText(PathOf("Order.cs"), "sealed class Order { }");
            File.WriteAllText(PathOf("Customer.cs"), "sealed class Customer { }");
            File.WriteAllText(PathOf("OrderService.cs"), """
                static class OrderService
                {
                    public static Order GetOrder(int id) => new();
                    public static Order GetOrder(Customer customer, string noteForTheOrderConfirmation = "Thank you for your order") => new();
                }
                """);
            File.WriteAllText(PathOf("OrderCall.cs"), """
                static class OrderCall
                {
                    public static void Run(Customer customer) => OrderService.GetOrder(customer);
                }
                """);
            File.WriteAllText(PathOf("Words.cs"), "using System.Text.RegularExpressions;\n\nstatic partial class Words\n{\n"
                + "    [GeneratedRegex(@\"\\w+\")]\n    public static partial Regex Word();\n}\n");
            // The first build makes bin, which a reset would take for a file the test added: made now, the folder stays as reset.
            Directory.CreateDirectory(PathOf("bin"));
        }

        /// <summary>A class of <paramref name="count"/> fields named Ration000 on, and a method to type its name into.</summary>
        private static string Rations(string type, int count) =>
            $"static class {type}\n{{\n" + string.Concat(Enumerable.Range(0, count).Select(i => $"    public static int Ration{i:000};\n"))
            + "\n    public static int Tally()\n    {\n        int total = 0;\n        return total;\n    }\n}\n";

        /// <summary>Whether restore downloaded .NET's reference pack, as it does when no installed SDK has the version the
        /// newest SDK targets for net10.0: the package has no IntelliSense files beside its assemblies, which the SDK's own
        /// copy has, so no documentation shows for .NET's types.</summary>
        public bool ReferencePackDownloaded =>
            File.ReadAllText(PathOf("obj/project.assets.json")).Contains("\"name\": \"Microsoft.NETCore.App.Ref\"", StringComparison.Ordinal);
    }
}

/// <summary>What reading the language server's completion costs, counted on every thread: the class runs alone, as whatever a
/// class beside the window tests allocates meanwhile would count as the read's.</summary>
[Collection(ProcessAlone.Name)]
public sealed class CodeAssistBytesTests : IClassFixture<CodeAssistTests.Project>
{
    private readonly CodeAssistTests.Project project;

    public CodeAssistBytesTests(CodeAssistTests.Project project)
    {
        this.project = project;
        project.Reset();
    }

    /// <summary>C#'s longest answers: a completion list costs the UI thread little of its reading, and ten thousand usages
    /// and four thousand implementations are listed whole.</summary>
    [AvaloniaFact]
    public void Csharps_longest_answers_are_read_off_the_UI_thread_and_listed_whole()
    {
        Flow.StepApart("a statement's completion list is read off the UI thread", () => new CodeAssistBytesTests(project),
            t => t.A_statements_completion_list_is_read_off_the_UI_thread());
        Flow.StepApart("Find Usages lists ten thousand usages and Derived Symbols four thousand implementations", () => new CodeAssistResponsivenessTests(project),
            t => t.Find_usages_lists_ten_thousand_usages_and_derived_symbols_four_thousand_implementations());
    }

    /// <summary>The server's completion list is read where its answer arrives, never on the UI thread: a list of
    /// hundreds more items (a file with the usings a project's implicit ones bring, against one with none) costs the UI
    /// thread, from the key to the list open, less than a third of what reading those items takes, counted rather than
    /// timed. The window starts a server of its own: a warm server, once a test had it index the types of namespaces not
    /// imported, lists them whole in both files, which leaves the two lists near enough alike.</summary>
    private void A_statements_completion_list_is_read_off_the_UI_thread()
    {
        string bare = project.PathOf("Bare.cs");
        string used = project.PathOf("Used.cs");
        project.Drop();
        MainWindow window = project.Open("Bare.cs");
        (int fewItems, long fewRead, long fewFrame) = StatementCompletion(window, bare);
        (int manyItems, long manyRead, long manyFrame) = StatementCompletion(window, used);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{fewItems} items: read in {fewRead / 1024} KB, opened from the key in {fewFrame / 1024} KB; {manyItems} items: {manyRead / 1024} KB, {manyFrame / 1024} KB");
        Assert.True(manyItems > fewItems + 300, $"With the usings a statement's completion listed {manyItems} items, against {fewItems} without");
        Assert.True(manyFrame - fewFrame < (manyRead - fewRead) / 3,
            $"A list of {manyItems} items opened with {manyFrame / 1024} KB allocated on the UI thread from the key, against {fewFrame / 1024} KB for {fewItems} items: "
            + $"a third or more of the {(manyRead - fewRead) / 1024} KB reading the extra items takes, so they were read there");
        window.Close();
    }

    /// <summary>A statement's completion in a file: how many items it lists, what reading its answer allocates (the
    /// same list asked for from the thread pool, the window's thread waiting), and what the UI thread allocates from the
    /// key until the list is open, whichever of its frames the answer lands in; the least of three. Its later part is
    /// held in each round until Escape: one joined before it leaves the popup, for the next round, rows to lay out again
    /// (200 for 54), which the UI thread pays as though it read the items.</summary>
    private static (int Items, long Read, long Frame) StatementCompletion(MainWindow window, string path)
    {
        window.OpenFile(path);
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "        int total = 0;");
        window.KeyTextInput(" ");
        editor.Focus();
        Ui.Settle();
        Passenger.Lsp.LspDocument lsp = window.CSharpService!.For(window.EditorArea.Active!)!.Lsp!;
        int caret = editor.Selections.Primary.Caret;
        long read = long.MaxValue;
        int items = 0;
        for (int i = 0; i < 3; i++)
        {
            long before = GC.GetTotalAllocatedBytes(precise: true);
            Passenger.Lsp.CompletionList? list = Ui.Idle(Waiting.Apart(() => lsp.CompletionAsync(caret, null)), "the statement's completion asked from the thread pool").List;
            read = Math.Min(read, GC.GetTotalAllocatedBytes(precise: true) - before);
            items = list?.Items.Count ?? 0;
            if (list?.Later is { } later)
            {
                // Asked for as the list came: landed, it is no answer a round below would hold in place of its own.
                Ui.Await(later, "the later part of the statement's completion asked from the thread pool");
            }
        }
        Passenger.Lsp.LanguageServer server = window.CSharpService!.Session!.Server;
        long frame = long.MaxValue;
        for (int round = 0; round < 3; round++)
        {
            TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Task held = server.HoldNextAnswer(Passenger.Roslyn.Extension.ExtensionMethods.LaterCompletion, _ => true, released.Task);
            try
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                window.KeyTextInput("S");
                Ui.Pumped(() => window.Assist.IsCompletionOpen, TimeSpan.FromSeconds(60));
                frame = Math.Min(frame, GC.GetAllocatedBytesForCurrentThread() - before);
                Assert.True(window.Assist.IsCompletionOpen, $"Completion never opened for a statement in {Path.GetFileName(path)}");
                Ui.AwaitPumped(held, $"the later part of a statement's completion in {Path.GetFileName(path)}, come and held unanswered");
                Ui.Press(window, "ESCAPE");
                Ui.Press(window, "BACK_SPACE");
            }
            finally
            {
                released.TrySetResult();
            }
        }
        return (items, read, frame);
    }
}

/// <summary>The language server's longest lists, on the code help's project with thousands of usages and implementations
/// written into it: a step of <see cref="CodeAssistBytesTests"/>' flow.</summary>
public sealed class CodeAssistResponsivenessTests
{
    private readonly CodeAssistTests.Project project;

    public CodeAssistResponsivenessTests(CodeAssistTests.Project project)
    {
        this.project = project;
        project.Reset();
    }

    /// <summary>Find Usages lists ten thousand usages and Derived Symbols four thousand implementations, each with its line
    /// of code read from its closed file. Both lists' files are written at once, so one server loads them.</summary>
    internal void Find_usages_lists_ten_thousand_usages_and_derived_symbols_four_thousand_implementations()
    {
        List<(string, string)> files = [];
        for (int file = 0; file < 4; file++)
        {
            StringBuilder text = new($"static class Uses{file}\n{{\n    public static int All()\n    {{\n        int total = 0;\n");
            for (int call = 0; call < 2500; call++)
            {
                text.Append("        total += Helper.Twice(").Append(call).Append(");\n");
            }
            files.Add(($"Uses{file}.cs", text.Append("        return total;\n    }\n}\n").ToString()));
        }
        files.Add(("Notes.txt", string.Empty));
        files.Add(("Measure.cs", "interface IMeasure\n{\n    int Size();\n}\n"));
        for (int file = 0; file < 4; file++)
        {
            StringBuilder text = new();
            for (int type = 0; type < 1000; type++)
            {
                text.Append("sealed class Measure").Append(file).Append('_').Append(type).Append(" : IMeasure\n{\n    public int Size() => ").Append(type).Append(";\n}\n");
            }
            files.Add(($"Measures{file}.cs", text.ToString()));
        }
        project.Write(files);
        MainWindow window = project.Open("Helper.cs");
        window.OpenFile(project.PathOf("Notes.txt"));
        window.OpenFile(project.PathOf("Helper.cs"));
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "Twi");
        // The server has the folder loaded before the window is timed, which is the server's work, not the window's.
        Ui.WaitFor(() => window.CSharpService is { IsReady: true }, "the language server");
        Ui.Settle();
        FindView find = window.Find;
        Ui.FindUsagesAtCaret(window);
        Ui.PumpUntil(() => find.Shown == "Usages of Twice" && find.Rows.Count(r => r.Usage is not null) == 10_002, "the usages in the Find window", TimeSpan.FromMinutes(2));

        window.OpenFile(project.PathOf("Measure.cs"));
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "int Si");
        Ui.Settle();
        Ui.Run(window, AppActions.DerivedSymbols);
        Ui.PumpUntil(() => window.Assist.Offered.Count == 4000, "the four thousand implementations to choose from", TimeSpan.FromMinutes(2));
        Ui.Press(window, "ESCAPE");
        window.Close();
    }
}
