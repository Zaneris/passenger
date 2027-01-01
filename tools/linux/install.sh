#!/bin/sh
# Installs Passenger from the passenger/ folder this script is in (an unpacked Passenger-linux-<arch>.tar.gz) for this
# user, or with --system for everyone, or removes it again; ./install.sh --help says each way. Installing a newer
# release's folder the same way replaces the old files and keeps the settings, a portable copy's own data folder too; the
# installed script run again refreshes the menu entry, icons and command.
set -eu

app=io.github.zaneris.passenger
# The command on the PATH, named after the site (passenger-ide.net): Phusion Passenger's is passenger.
command_name=passenger-ide
# The least .NET a project may target, tools/supported-versions.json's, written in as the archive is made.
dotnet_least=@DOTNET_LEAST@
# Where Passenger looks for .NET past DOTNET_ROOT and the PATH, in its order (dotnetup's, Dotnet.LinuxFolders, then ~/.dotnet).
dotnet_folders='~/.local/share/dotnetup/dotnet /usr/share/dotnet /usr/lib/dotnet /usr/lib64/dotnet ~/.dotnet'

fail() {
    echo "install.sh: $*" >&2
    exit 1
}

usage() {
    cat <<'EOF'
Installs Passenger from the passenger/ folder this script is in (an unpacked Passenger-linux-<arch>.tar.gz), or
removes it again:
  ./install.sh                         for you alone: ~/.local/opt/passenger, ~/.local/bin/passenger-ide, and Passenger
                                       in your applications menu with its icon and file types (~/.local/share)
  sudo ./install.sh --system           for everyone: /opt/passenger, /usr/local/bin/passenger-ide, /usr/share/applications
  ./install.sh --uninstall [--system]  removes what that install added, and leaves the settings (~/.local/share/Passenger,
                                       or the data folder of an install made portable)
  ./install.sh --from FOLDER [--system] installs the unpacked passenger/ folder FOLDER rather than this script's own
  ./install.sh --archive FILE --sha256 SUM [--system]  installs the archive FILE, only where its SHA-256 is SUM,
                                       copied and unpacked where only this user writes
  ./install.sh --from FOLDER --keep-replaced  also keeps the release it replaces beside FOLDER (or FILE) until the next start
Installing a newer release's folder the same way replaces the old files and keeps the settings; the installed script
run again refreshes the menu entry, icons and command.
EOF
}

system=
uninstall=
from=
archive=
sha256=
keep_replaced=
while [ $# -gt 0 ]; do
    case $1 in
        --system) system=1 ;;
        --uninstall) uninstall=1 ;;
        --from)
            [ $# -gt 1 ] || fail "--from names the unpacked passenger/ folder to install: --from FOLDER"
            from=$2
            shift
            ;;
        --archive)
            [ $# -gt 1 ] || fail "--archive names the Passenger-linux-*.tar.gz to install: --archive FILE --sha256 SUM"
            archive=$2
            shift
            ;;
        --sha256)
            [ $# -gt 1 ] || fail "--sha256 gives the archive's SHA-256 as its release's SHA256SUMS does: --sha256 SUM"
            sha256=$2
            shift
            ;;
        --keep-replaced) keep_replaced=1 ;;
        -h | --help)
            usage
            exit 0
            ;;
        *) fail "'$1' is neither --system, --uninstall, --from FOLDER, --archive FILE, --sha256 SUM, --keep-replaced nor --help" ;;
    esac
    shift
done

if [ -n "$from" ] && [ -n "$archive" ]; then
    fail "--from and --archive each name what to install: give one"
fi
if [ -n "$archive" ] || [ -n "$sha256" ]; then
    [ -n "$archive" ] && [ -n "$sha256" ] || fail "--archive is installed only where its SHA-256 is the one --sha256 gives: --archive FILE --sha256 SUM"
    case $sha256 in
        *[!0-9a-f]*) fail "--sha256 takes 64 lowercase hexadecimal digits, as SHA256SUMS gives them, not '$sha256'" ;;
    esac
    [ ${#sha256} -eq 64 ] || fail "--sha256 takes 64 lowercase hexadecimal digits, as SHA256SUMS gives them, not '$sha256'"
    command -v sha256sum > /dev/null 2>&1 || fail "sha256sum is not installed, so $archive's SHA-256 cannot be checked"
fi
if [ -n "$keep_replaced" ] && [ -z "$from" ] && [ -z "$archive" ]; then
    fail "--keep-replaced keeps the release replaced beside what --from or --archive names: --from FOLDER --keep-replaced"
fi
unpacking=
if [ -n "$from" ]; then
    here=$(readlink -f "$from") || fail "$from is no folder to install from"
    beside=$(dirname "$here")
elif [ -n "$archive" ]; then
    given=$(readlink -f "$archive") && [ -f "$given" ] || fail "$archive is no archive to install"
    beside=$(dirname "$given")
else
    here=$(dirname "$(readlink -f "$0")")
    beside=$(dirname "$here")
fi
if [ -n "$system" ]; then
    [ "$(id -u)" = 0 ] || fail "--system installs for everyone, under /opt and /usr: run it with sudo"
    dest=/opt/passenger
    bin=/usr/local/bin
    data=/usr/share
else
    if [ "$(id -u)" = 0 ] && [ -n "${SUDO_USER:-}" ]; then
        fail "under sudo this would install for root alone: run it as yourself, or add --system to install for everyone"
    fi
    [ -n "${HOME:-}" ] || fail "HOME is not set, so there is no home to install into"
    dest=$HOME/.local/opt/passenger
    bin=$HOME/.local/bin
    data=${XDG_DATA_HOME:-$HOME/.local/share}
fi
link=$bin/$command_name
# The command's name before it was passenger-ide: its link moves to the new name only where it leads to a Passenger.
former=$bin/passenger
entry=$data/applications/$app.desktop
icon_png=$data/icons/hicolor/256x256/apps/$app.png
icon_svg=$data/icons/hicolor/scalable/apps/$app.svg
types=$data/mime/packages/$app.xml

# A folder Passenger was installed to, or unpacked as: never anything else of the same name, which is left alone.
is_passenger() {
    [ -x "$1/app/Passenger" ] && [ -f "$1/install.sh" ] && [ -f "$1/$app.desktop" ]
}

# Whether a folder holds the data folder that makes a copy portable, with its settings and history in it (ThisCopy.Data):
# the person's, never removed and never copied into another install.
holds_data() {
    [ -e "$1/data" ] || [ -L "$1/data" ]
}

# Whether a folder holds that data folder and nothing else, as an uninstall leaves one.
holds_data_alone() {
    holds_data "$1" && [ "$(ls -A "$1")" = data ]
}

# Whether a link leads to this install's launcher, or to the launcher of another Passenger folder.
leads_to_passenger() {
    [ -L "$1" ] || return 1
    to=$(readlink "$1")
    led=$(readlink -f "$1" || true)
    [ "$to" = "$dest/passenger" ] || { [ "${led##*/}" = passenger ] && is_passenger "${led%/*}"; }
}

# Whether fontconfig, or else the font folders, know a font: Passenger draws in installed fonts what its own faces (Inter,
# JetBrains Mono) lack, which fontconfig names.
has_font() {
    if command -v fc-list > /dev/null 2>&1; then
        lists_font
        return
    fi
    font_files
}

lists_font() {
    [ -n "$(fc-list : family 2> /dev/null | head -n 1)" ]
}

# Whether a font file is in the folders fonts are installed in, whatever fontconfig's cache says of them.
font_files() {
    for fonts in /usr/share/fonts /usr/local/share/fonts "${XDG_DATA_HOME:-${HOME:-/root}/.local/share}/fonts" "${HOME:-/root}/.fonts"; do
        if [ -d "$fonts" ] && [ -n "$(find "$fonts" -type f \( -name '*.ttf' -o -name '*.otf' -o -name '*.ttc' \) 2> /dev/null | head -n 1)" ]; then
            return 0
        fi
    done
    return 1
}

# Whether a .NET installation's folder holds an SDK, which Passenger builds and runs projects with.
holds_sdk() {
    for sdk in "$1"/sdk/[0-9]*; do
        [ -d "$sdk" ] && return 0
    done
    return 1
}

# Whether Passenger finds a .NET SDK: DOTNET_ROOT's, the PATH's dotnet's folder, or one where it looks, ~ the home of
# the person installing (the one who ran sudo, for everyone).
finds_sdk() {
    if [ -n "${DOTNET_ROOT:-}" ] && holds_sdk "$DOTNET_ROOT"; then
        return 0
    fi
    if host=$(command -v dotnet 2> /dev/null) && holds_sdk "$(dirname "$(readlink -f "$host")")"; then
        return 0
    fi
    home=${HOME:-}
    if [ "$(id -u)" = 0 ] && [ -n "${SUDO_USER:-}" ]; then
        home=$(getent passwd "$SUDO_USER" 2> /dev/null | cut -d : -f 6)
    fi
    for folder in $dotnet_folders; do
        case $folder in
            \~/*) [ -n "$home" ] && holds_sdk "$home/${folder#\~/}" && return 0 ;;
            *) holds_sdk "$folder" && return 0 ;;
        esac
    done
    return 1
}

# The command that installs a common font on this distribution, read from /etc/os-release's ID and ID_LIKE (not run as a
# script); nothing for a distribution it does not know.
font_command() {
    [ -r /etc/os-release ] || return 0
    for id in $(sed -n 's/^ID=//p; s/^ID_LIKE=//p' /etc/os-release | tr -d '"'); do
        case $id in
            debian | ubuntu) echo "sudo apt install fonts-dejavu-core" && return 0 ;;
            fedora | rhel | centos) echo "sudo dnf install dejavu-sans-fonts" && return 0 ;;
            arch) echo "sudo pacman -S ttf-dejavu" && return 0 ;;
            opensuse* | suse | sles) echo "sudo zypper install dejavu-fonts" && return 0 ;;
            alpine) echo "sudo apk add font-dejavu" && return 0 ;;
        esac
    done
}

# The loader Passenger's programs name, and where nix-ld finds the real one and the libraries it gives them, as it reads.
case $(uname -m) in
    aarch64) interpreter=/lib/ld-linux-aarch64.so.1 ;;
    *) interpreter=/lib64/ld-linux-x86-64.so.2 ;;
esac
nix_ld_loader=${NIX_LD:-/run/current-system/sw/share/nix-ld/lib/ld.so}
nix_ld_path=${NIX_LD_LIBRARY_PATH:-/run/current-system/sw/share/nix-ld/lib}

# Whether nix-ld stands in for that loader, as NixOS runs a program built for any Linux only through it, giving it the
# libraries its configuration lists: NixOS's own stub refuses the program otherwise.
nix_ld_on() {
    case $(readlink -f "$interpreter" 2> /dev/null) in
        */nix-ld*) [ -e "$nix_ld_loader" ] ;;
        *) return 1 ;;
    esac
}

# The libraries a Passenger folder's list names (its libraries file, tools/linux/libraries), as "file package" lines,
# each one Passenger loads: a package of "-" marks one it never does.
listed_libraries() {
    [ -f "$1/libraries" ] || return 0
    sed 's/#.*//' "$1/libraries" | while read -r library package _; do
        if [ -n "$library" ] && [ "$package" != - ]; then
            echo "$library $package"
        fi
    done
}

# Those of the list nix-ld gives no program, a file of that name, or of a later version, in none of its folders.
nix_ld_lacks() {
    listed_libraries "$1" | while read -r library package; do
        found=
        old_ifs=$IFS
        IFS=:
        for folder in $nix_ld_path; do
            for file in "$folder/$library" "$folder/$library".*; do
                [ -e "$file" ] && found=1
            done
        done
        IFS=$old_ifs
        [ -n "$found" ] || echo "$library $package"
    done
}

# The packages of "file package" lines, once each, as nix-ld's libraries take them in a NixOS configuration.
nix_packages() {
    printf 'with pkgs; [ %s]' "$(while read -r _ package; do echo "$package"; done | LC_ALL=C sort -u | tr '\n' ' ')"
}

# The desktop's caches of entries, file types and icons, where the system has the tools: a cache it has no tool for
# is one it does not keep.
refresh() {
    if command -v update-desktop-database > /dev/null 2>&1 && [ -d "$data/applications" ]; then
        update-desktop-database -q "$data/applications" || true
    fi
    if command -v update-mime-database > /dev/null 2>&1 && [ -d "$data/mime/packages" ]; then
        update-mime-database "$data/mime" > /dev/null 2>&1 || true
    fi
    if command -v gtk-update-icon-cache > /dev/null 2>&1 && [ -f "$data/icons/hicolor/icon-theme.cache" ]; then
        gtk-update-icon-cache -q -t -f "$data/icons/hicolor" || true
    fi
}

# On the way out of the swap below: the installed folder put back until the new one is in place, only then removed.
settle() {
    if [ -z "$swapped" ] && [ -e "$old" ]; then
        if [ -e "$dest" ] || ! mv "$old" "$dest"; then
            echo "install.sh: the Passenger installed before is left in $old" >&2
        fi
    fi
    rm -rf "$new" || true
    if [ -n "$swapped" ] && carry_data; then
        rm -rf "$old" || true
    fi
    unpacked
}

stays=
# The data folder of the install replaced moved into the new one, a link as the link it is; where it can't be, it stays
# where it is, which is said once. What a move that had to copy left unfinished (a disk filled up) is never taken for it.
carry_data() {
    [ -z "$stays" ] || return 1
    if holds_data "$old" && ! mv "$old/data" "$dest/data"; then
        stays=1
        if holds_data "$dest"; then
            mv "$dest/data" "$dest/data.unfinished" || true
        fi
        echo "install.sh: the data folder of the Passenger installed before, its settings, is left in $old/data: move it to $dest/data" >&2
        return 1
    fi
}

# The archive's copy and what came out of it, on the way out.
unpacked() {
    if [ -n "$unpacking" ]; then
        rm -rf "$unpacking" || true
    fi
}

if [ -n "$uninstall" ]; then
    if [ -e "$dest" ] && ! is_passenger "$dest"; then
        fail "$dest is not a Passenger install, so it is left as it is"
    fi
    # The links only when they lead to this install, the menu entry and the rest by their names, which are Passenger's.
    for named in "$link" "$former"; do
        if [ -L "$named" ] && [ "$(readlink "$named")" = "$dest/passenger" ]; then
            rm -f "$named"
        fi
    done
    rm -f "$entry" "$icon_png" "$icon_svg" "$types"
    refresh
    # What an update keeps beside one person's install until the next start (UpdateFolders.Prefix): there may be none.
    if [ -z "$system" ]; then
        for kept in "${dest%/*}"/.passenger.update-*; do
            if [ -d "$kept" ] && [ ! -L "$kept" ]; then
                rm -rf "$kept"
            fi
        done
    fi
    # The folder last: this script may be the installed copy, which the shell goes on reading once it is gone.
    if holds_data "$dest"; then
        find "$dest" -mindepth 1 -maxdepth 1 ! -name data -exec rm -rf {} +
        echo "Passenger is uninstalled. This copy's settings stay in $dest/data; delete that folder to remove them too."
        exit 0
    fi
    rm -rf "$dest"
    if [ -n "$system" ]; then
        echo "Passenger is uninstalled. Each person's settings stay in their ~/.local/share/Passenger."
    else
        echo "Passenger is uninstalled. Your settings stay in $data/Passenger; delete that folder to remove them too."
    fi
    exit 0
fi

# Checked as a copy only this user writes, so what is unpacked is what was checked, whoever can write where it was.
if [ -n "$archive" ]; then
    mkdir -p "$(dirname "$dest")"
    unpacking=$(mktemp -d "$(dirname "$dest")/.passenger-archive.XXXXXX") || fail "no folder could be made in $(dirname "$dest") to unpack $archive in"
    trap unpacked EXIT
    trap 'exit 1' HUP INT TERM
    cp -- "$given" "$unpacking/archive.tar.gz" || fail "$archive could not be read"
    actual=$(sha256sum < "$unpacking/archive.tar.gz" | cut -d ' ' -f 1)
    if [ "$actual" != "$sha256" ]; then
        fail "$archive's SHA-256 is $actual, not $sha256, the one its release gives: it changed after it was checked, so nothing was installed"
    fi
    mkdir "$unpacking/out"
    tar -C "$unpacking/out" -xzf "$unpacking/archive.tar.gz" || fail "$archive does not unpack as a gzipped tar archive"
    [ "$(ls -A "$unpacking/out")" = passenger ] || fail "$archive holds more than one passenger folder"
    here=$unpacking/out/passenger
fi

is_passenger "$here" || fail "$here holds no Passenger: run the install.sh of an unpacked Passenger-linux-*.tar.gz"
# Without nix-ld nothing of Passenger starts on NixOS: the setting is said before anything is installed.
nixos=
if [ -e /etc/NIXOS ]; then
    nixos=1
    if ! nix_ld_on; then
        cat >&2 <<EOF
install.sh: NixOS runs Passenger, which is built for any Linux, only through nix-ld, which is off. Add this to your
NixOS configuration, run sudo nixos-rebuild switch, then run $0 again:

  programs.nix-ld.enable = true;
  programs.nix-ld.libraries = $(listed_libraries "$here" | nix_packages);
EOF
        exit 1
    fi
fi
# The menu entry names the launcher in a quoted string, in which the desktop entry spec gives these characters meanings.
case $dest in
    *[\"\`\$\\%]*) fail "$dest has a character a desktop entry cannot name (\" \` \$ \\ %)" ;;
esac
# The command's link goes only where nothing is or a link leads to a Passenger: another program of its name stays.
if [ -L "$link" ]; then
    if ! leads_to_passenger "$link"; then
        fail "$link is there, a link to $(readlink "$link"), which is not Passenger: move it away first"
    fi
elif [ -d "$link" ]; then
    fail "$link is there, a folder: move it away first"
elif [ -x "$link" ]; then
    fail "$link is there, another program of that name: move it away first"
elif [ -e "$link" ]; then
    fail "$link is there, a file: move it away first"
fi

# The new files beside the old, then swapped in, so a Passenger still running keeps the files it has open.
if [ "$here" != "$(readlink -f "$dest" 2> /dev/null || echo "$dest")" ]; then
    if [ -e "$dest" ] && ! is_passenger "$dest" && ! holds_data_alone "$dest"; then
        fail "$dest is there and is not a Passenger install: move it away first"
    fi
    mkdir -p "$(dirname "$dest")"
    new=$dest.new-$$
    old=$dest.old-$$
    swapped=
    trap settle EXIT
    trap 'exit 1' HUP INT TERM
    rm -rf "$new"
    if [ -n "$unpacking" ]; then
        mv "$here" "$new"
    else
        cp -R "$here" "$new"
        if holds_data "$new"; then
            rm -rf "$new/data"
            echo "$here is a portable copy: its settings stay with it, in $here/data."
        fi
    fi
    if [ -n "$system" ]; then
        chmod -R u+rwX,go+rX,go-w "$new"
    fi
    if [ -e "$dest" ]; then
        mv "$dest" "$old"
    fi
    mv "$new" "$dest"
    swapped=1
    carry_data || exit 1
    # Kept for the release's next start to remove, which runs as the folder's owner, not as root: else removed now.
    kept=$beside/replaced
    if [ -n "$keep_replaced" ] && [ -e "$old" ] && rm -rf "$kept" && mv "$old" "$kept"; then
        chown -R "$(stat -c %u:%g "$beside" 2> /dev/null)" "$kept" 2> /dev/null || true
    else
        rm -rf "$old"
    fi
fi

mkdir -p "$bin" "$(dirname "$entry")" "$(dirname "$icon_png")" "$(dirname "$icon_svg")" "$(dirname "$types")"
ln -sfn "$dest/passenger" "$link"
# An earlier install's link of the former name moves to the new one; Phusion Passenger's passenger, or anyone's, stays.
if leads_to_passenger "$former"; then
    rm -f "$former"
fi
# The template's Exec and TryExec name the launcher on the PATH; the installed entry names this install's.
while IFS= read -r line; do
    case $line in
        Exec=*) printf 'Exec="%s" %%f\n' "$dest/passenger" ;;
        TryExec=*) printf 'TryExec=%s\n' "$dest/passenger" ;;
        *) printf '%s\n' "$line" ;;
    esac
done < "$dest/$app.desktop" > "$entry"
cp "$dest/$app.png" "$icon_png"
cp "$dest/$app.svg" "$icon_svg"
cp "$dest/$app.xml" "$types"
if [ -n "$system" ]; then
    chmod 644 "$entry" "$icon_png" "$icon_svg" "$types"
fi
refresh

echo "Passenger is installed in $dest, and is in the applications menu."
case ":${PATH:-}:" in
    *":$bin:"*) echo "Start it from a shell with: $command_name [folder or solution]" ;;
    *) echo "$bin is not on your PATH yet: add it, then start Passenger from a shell with: $command_name [folder or solution]" ;;
esac

# What Passenger needs and this system lacks, said now, not as a window that never opens (ldconfig may be in /sbin).
missing=
ldconfig=$(command -v ldconfig || echo /sbin/ldconfig)
if [ -n "$nixos" ]; then
    # On NixOS, the libraries of its list that nix-ld gives no program, with the line that adds them.
    lacking=$(nix_ld_lacks "$dest")
    if [ -n "$lacking" ]; then
        named=$(echo "$lacking" | { comma=; while read -r library _; do printf '%s%s' "$comma" "$library"; comma=", "; done; })
        cat >&2 <<EOF
nix-ld gives Passenger no $named. Add their packages to your NixOS configuration, run sudo nixos-rebuild switch,
then start Passenger:

  programs.nix-ld.libraries = $(echo "$lacking" | nix_packages);
EOF
    fi
elif [ -x "$ldconfig" ]; then
    known=$("$ldconfig" -p 2> /dev/null || true)
    for library in libX11.so.6 libICE.so.6 libSM.so.6 libfontconfig.so.1; do
        case $known in
            *"$library "*) ;;
            *) missing="$missing $library" ;;
        esac
    done
fi
if [ -n "$missing" ]; then
    echo "Passenger's window needs$missing, which this system lacks: see https://passenger-ide.net/linux" >&2
fi
if ! has_font; then
    if command -v fc-list > /dev/null 2>&1 && font_files; then
        # Fonts installed that fontconfig's cache leaves out (out of date): built again, the user's own unless root's.
        if command -v fc-cache > /dev/null 2>&1 && fc-cache -f > /dev/null 2>&1 && lists_font; then
            echo "fontconfig listed none of the fonts installed, its cache being out of date: refreshed it with fc-cache -f."
        else
            echo "Fonts are installed, but fontconfig lists none, its cache being out of date: refresh it with fc-cache -f (sudo fc-cache -f for every user's), then start Passenger." >&2
        fi
    else
        hint=$(font_command)
        if [ -n "$hint" ]; then
            echo "No font is installed, so Passenger draws in the fonts it carries alone, which lack most scripts and emoji: install one, as with: $hint" >&2
        else
            echo "No font is installed, so Passenger draws in the fonts it carries alone, which lack most scripts and emoji: install one, such as your distribution's DejaVu Sans." >&2
        fi
    fi
fi
if ! finds_sdk; then
    echo "No .NET SDK found in DOTNET_ROOT, on the PATH or in $(echo "$dotnet_folders" | sed 's/ /, /g'): Passenger builds and runs your projects with one, .NET $dotnet_least or later. Its own language server runs on the .NET it carries." >&2
fi
if ! command -v git > /dev/null 2>&1; then
    echo "Git is not installed: Passenger's version control needs it." >&2
fi
