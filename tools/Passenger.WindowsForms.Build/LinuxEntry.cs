namespace Passenger.WindowsForms.Build;

/// <summary>What a Linux desktop lists an app by: a desktop entry, its icon, and install.sh, by which whoever is given the folder puts the app among theirs, where it lies, and
/// takes it out again.</summary>
internal static class LinuxEntry
{
    /// <summary>Writes the three into a folder.</summary>
    public static void Write(string into, AppFacts app, string identifier, IconPictures? icon)
    {
        string about = app.About.Length == 0 ? string.Empty : $"Comment={Text(app.About)}\n";
        File.WriteAllText(Path.Combine(into, identifier + ".desktop"), $"""
            [Desktop Entry]
            Type=Application
            Name={Text(app.Name)}
            {about}Exec="{Text(Quoted(app.Program))}"
            {(icon is null ? string.Empty : $"Icon={identifier}\n")}Terminal=false
            StartupWMClass={Text(app.Program)}

            """);
        if (icon is not null)
        {
            File.WriteAllBytes(Path.Combine(into, identifier + ".png"), icon.Png());
        }
        string script = Path.Combine(into, "install.sh");
        File.WriteAllText(script, Script.Replace("{id}", identifier, StringComparison.Ordinal).Replace("{name}", Word(app.Name), StringComparison.Ordinal).Replace("{program}", Word(app.Program), StringComparison.Ordinal)
            .Replace("{said}", StartWords.Branches(StartWords.NeedsNet, Said).ReplaceLineEndings("\n            "), StringComparison.Ordinal));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        }
    }

    /// <summary>A command's word between quotes, as an entry has it.</summary>
    private static string Quoted(string word) => string.Concat(word.Select(each => each switch { '"' or '`' or '$' or '\\' => $"\\{each}", _ => each.ToString() }));

    private static string Text(string text) => text.Replace("\\", "\\\\", StringComparison.Ordinal);

    /// <summary>Words with the app's name and .NET's number in them, which the script holds.</summary>
    private static string Said(string words) => $"said={Word(words).Replace("{name}", "'\"$name\"'", StringComparison.Ordinal).Replace("{version}", "'\"$version\"'", StringComparison.Ordinal)}";

    private static string Word(string text) => $"'{text.Replace("'", @"'\''", StringComparison.Ordinal)}'";

    private const string Script = """"
        #!/bin/sh
        # Puts this app among the apps of whoever runs it, where its folder lies: ./install.sh
        # Takes it out again, and leaves the folder: ./install.sh --uninstall
        # Where the folder has moved, run it again.
        set -eu
        name={name}
        program={program}
        here=$(CDPATH='' cd -- "$(dirname -- "$0")" && pwd -P)
        entry="${XDG_DATA_HOME:-$HOME/.local/share}/applications/{id}.desktop"

        # A text as an entry has it, and a command's word between its quotes.
        text() { printf '%s' "$1" | sed 's/\\/\\\\/g'; }
        quoted() { printf '%s' "$1" | sed 's/["`$\\]/\\&/g'; }

        # An app that needs the machine's own .NET is started by this script, as only a terminal hears otherwise that there is none.
        needs="$here/$program.runtimeconfig.json"
        if grep -Eq '"frameworks?"' "$needs" 2> /dev/null; then starts="$here/install.sh" how=' --start'; else starts="$here/$program" how=; fi

        case ${1-} in
            '')
                case $here in
                    *%*)
                        echo "GNOME starts nothing from a folder with a % in its path: rename or move $here, then run this again" >&2
                        exit 1
                        ;;
                esac
                mkdir -p "$(dirname "$entry")"
                # A folder made on Windows, or unpacked by what keeps no such right.
                chmod u+x "$here/$program" "$here/install.sh"
                while IFS= read -r line; do
                    case $line in
                        Exec=*) printf 'Exec="%s"%s\nPath=%s\n' "$(text "$(quoted "$starts")")" "$how" "$(text "$here")" ;;
                        Icon=*) printf 'Icon=%s\n' "$(text "$here/{id}.png")" ;;
                        *) printf '%s\n' "$line" ;;
                    esac
                done < "$here/{id}.desktop" > "$entry"
                echo "$name is among your apps, and starts from $here"
                ;;
            --uninstall)
                rm -f "$entry"
                echo "$name is no longer among your apps; its folder is still $here"
                ;;
            --start)
                shift
                code=0
                began=$(date +%s)
                "$here/$program" "$@" || code=$?
                # As .NET's own program ends where it finds none, and where none is of the version the app is for: at once. Later it's the app's own word.
                case $code in 131 | 150) ;; *) exit "$code" ;; esac
                [ $(($(date +%s) - began)) -le 5 ] || exit "$code"
                version=$(sed -n 's/.*"tfm": *"net\([0-9]*\)\..*/\1/p' "$needs" | head -n 1)
                case ${LC_ALL:-${LC_MESSAGES:-${LANG-}}} in
                    {said}
                esac
                if command -v zenity > /dev/null 2>&1; then
                    zenity --error --no-markup --title="$name" --text="$said" > /dev/null 2>&1 || true
                elif command -v kdialog > /dev/null 2>&1; then
                    kdialog --title "$name" --error "$said" > /dev/null 2>&1 || true
                elif command -v notify-send > /dev/null 2>&1; then
                    notify-send "$name" "$said" || true
                fi
                exit "$code"
                ;;
            *)
                echo "install.sh takes nothing, or --uninstall" >&2
                exit 2
                ;;
        esac
        if command -v update-desktop-database > /dev/null 2>&1; then
            update-desktop-database "$(dirname "$entry")" > /dev/null 2>&1 || true
        fi

        """";
}
