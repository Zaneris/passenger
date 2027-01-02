# What agents see, and the names of Passenger's tools

## What an agent can see

Ask your agent how something looks and it sees what you would, by its file or its name: "how does the order page look in
the dark?", "is anything cut off on the pay form?". It gets a picture, and beside it in words each element's name, text,
place and line, then what is cut off, covered or too faint to read. It sees:

- **Pages and forms as their text stands**, unsaved edits too: XAML pages of Avalonia, WPF and .NET MAUI, and Windows
  Forms forms and controls
- **Files:** SVG, HTML, Markdown with its Mermaid diagrams, pictures, fonts and class diagrams
- **Graphs:** how a solution's projects depend on each other, a database's tables, the Git graph, an AppHost's resources
- **Passenger's own windows:** each tool window and its pages (the profiler's flame graph, a program's metrics), the pages
  of Settings, and a file's changes side by side
- **Your running app**

Where the view allows it, the agent can ask for another theme, size, scale or language. Your own window stays as it is: no
tab opens and nothing takes your keys.

A Godot scene and a query's plan are told in words, not drawn. A WinUI page is drawn only in its running app. A page or
form needs a folder you trust, as its preview runs the project's code.

An agent can also change a Windows Forms form by its controls' names (move them, size them, line them up, set their
properties), each change one step of Undo.

## The names of the tools

Connect a coding agent to Passenger and it works through tools, each called by its name. Most of them have another name
since 1.0.0 (preview 4 on), one that begins with its area (`code_rename`, `debug_start`), and some took over the work of
several. An agent gets the new names the next time it starts, and one that still calls an old name is told the new one.

## Rules you wrote in an agent

A rule in the agent's own settings goes by a tool's name, so **one written for an old name matches nothing any more**. An
agent doesn't say so: a rule that allowed a tool has the agent ask you again, and a rule that blocked one blocks nothing.

In Claude Code, for one, `mcp__passenger__vcs_commit` has to say `mcp__passenger__git_commit`. A rule for every tool of
Passenger's (`mcp__passenger__*`) holds as before, but one for some of them (`mcp__passenger__vcs_*`) does not.

As you open a folder, Passenger looks for such rules in the settings of Claude Code, Codex, GitHub Copilot, Antigravity's
CLI, Grok Build's terminal, OpenCode and Pi, for every folder and for the project. It names those it finds in a bar over
the editors and in Settings › Agents, and Write Rules Anew… shows you each file's change before it makes it. With Offer
to connect installed agents off in Settings › Agents, it doesn't look.

- A tool that took over several is blocked whole, so more may be blocked than before.
- It is allowed only where you allowed each of them.
- Two kept their name and do more, so a rule for them covers more too: `debug_start` also attaches to a running program,
  and `debug_step` also continues, pauses and jumps to another line.

Where Passenger can't read an agent's rules, change them yourself: in Claude Desktop, Antigravity's app, a team's Grok
dashboard, a company's managed settings, a command line or a hook.

What you always allowed in Passenger itself (Settings › Agents) goes on with no change, each for the work you allowed.

## Old name, new name

| Before | Now | In a call |
| --- | --- | --- |
| `app_binding_errors` | `code_problems` | bindings true; app as before |
| `app_click` | `ui_use` | action click; the rest as before |
| `app_details` | `ui_element` | all as before |
| `app_key` | `ui_use` | action key; the rest as before |
| `app_screenshot` | `ui_show` | all as before, control as element, and no path |
| `app_scroll` | `ui_use` | action scroll; the rest as before |
| `app_tree` | `ui_tree` | all as before |
| `app_type` | `ui_use` | action type; the rest as before |
| `app_windows` | `ui_tree` | no control, as its answer begins with the windows; app as before |
| `apply_code_action` | `code_apply_fix` | all as before |
| `breakpoint_set` | `debug_breakpoint` | all as before |
| `build` | `project_build` | all as before |
| `clones` | `code_duplicates` | all as before |
| `code_actions` | `code_fixes` | all as before |
| `container_action` | `container_act` | all as before |
| `container_exec` | `container_act` | action exec; the rest as before |
| `containers` | `container_list` | all as before |
| `database` | `database_read` | all as before |
| `debug_attach` | `debug_start` | attach true; the rest as before |
| `debug_continue` | `debug_step` | kind continue; the rest as before |
| `debug_input` | `run_input` | all as before |
| `debug_pause` | `debug_step` | kind pause; the rest as before |
| `debug_set_next_statement` | `debug_step` | kind jump; the rest as before |
| `definition` | `code_definition` | all as before |
| `dependencies` | `code_dependencies` | all as before |
| `diagnostics` | `code_problems` | all as before, but that severity takes in what is severer |
| `edit` | `code_edit` | all as before |
| `editor_text` | `code_read` | all as before |
| `engine_editor` | `engine_edit` | all as before |
| `find_in_files` | `code_find_text` | all as before |
| `find_symbol` | `code_find_symbol` | all as before |
| `format` | `code_refactor` | kind reformat; path as before |
| `godot_editor` | `engine_edit` | all as before |
| `hierarchy` | `code_usages` | direction callers, which was what it did unasked, callees, supertypes, subtypes or implementations; the rest as before |
| `hot_reload` | `run_hot_reload` | all as before |
| `ide_actions` | `ide_find` | all as before |
| `local_history` | `history_list` | all as before |
| `local_history_label` | `history_label` | all as before |
| `local_history_revert` | `history_revert` | all as before |
| `open` | `ide_open` | all as before |
| `outline` | `code_outline` | all as before |
| `output` | `run_output` | all as before |
| `profile` | `run_profile` | all as before |
| `refactor` | `code_refactor` | all as before |
| `rename` | `code_rename` | all as before |
| `replace_in_files` | `code_edit` | everywhere true, text as oldText and replacement as newText; the rest as before |
| `request_full_access` | `ide_full_access` | all as before |
| `run` | `run_start` | all as before |
| `save_all` | `code_save_all` | all as before |
| `settings` | `ide_find` | what settings |
| `settings_set` | `ide_set` | all as before |
| `stop` | `run_stop` | all as before |
| `symbol_info` | `code_symbol` | all as before |
| `telemetry` | `run_telemetry` | all as before |
| `tests_list` | `test_list` | all as before |
| `tests_run` | `test_run` | all as before |
| `usages` | `code_usages` | all as before |
| `vcs_checkout` | `git_act` | action checkout; the rest as before |
| `vcs_commit` | `git_commit` | all as before |
| `vcs_log` | `git_status` | what log; the rest as before |
| `vcs_resolve` | `git_act` | action resolve; the rest as before |
| `vcs_stash` | `git_act` | action stash for push, pop, apply or drop, the rest as before; git_status lists them, what stashes |
| `vcs_status` | `git_status` | all as before |
| `workspace` | `ide_workspace` | all as before |
