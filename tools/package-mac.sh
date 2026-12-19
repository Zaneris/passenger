#!/bin/sh
# Passenger's macOS disk image and portable build: `just package-mac [osx-arm64|osx-x64] [--dry-run]` makes
# artifacts/package/Passenger-macos-arm64.dmg (Apple Silicon) or -x64.dmg, the app zipped in a Passenger folder,
# Passenger-macos-arm64.zip, and DuckDB's engine, Passenger-duckdb-osx-arm64.tar.gz, names each release keeps. The
# Release publish (self-contained, ReadyToRun) becomes Passenger.app, signed under the hardened runtime with the
# entitlements below: by PASSENGER_SIGN_IDENTITY (a Developer ID Application identity), else ad hoc, which Apple Silicon
# needs to run it at all and which a person opens once through System Settings > Privacy & Security > Open Anyway. With
# PASSENGER_NOTARY_PROFILE (a notarytool keychain profile) the app is notarized and stapled before it is zipped, then the
# image signed, notarized and stapled too. --dry-run writes the Developer ID's and the notary's commands to a file
# instead of running them, and signs ad hoc. The image is then mounted read-only and checked, and the zip unpacked and
# run as a portable copy.
set -eu
. "$(dirname "$0")/release-common.sh"
rid=osx-arm64
dry_run=
for arg in "$@"; do
    case $arg in
        osx-arm64 | osx-x64) rid=$arg ;;
        --dry-run) dry_run=1 ;;
        *) fail "'$arg' is neither osx-arm64, osx-x64 nor --dry-run" ;;
    esac
done
arch=${rid#osx-}
# lipo's name for the processor, which every Mach-O file in the app must be built for.
machine=arm64
[ "$arch" = arm64 ] || machine=x86_64
identity=${PASSENGER_SIGN_IDENTITY:-}
profile=${PASSENGER_NOTARY_PROFILE:-}
if [ -n "$profile" ] && [ -z "$identity" ]; then
    fail "PASSENGER_NOTARY_PROFILE needs PASSENGER_SIGN_IDENTITY: the notary takes only what a Developer ID signed"
fi
if [ -n "$dry_run" ] && [ -z "$identity" ]; then
    fail "--dry-run shows what a Developer ID would run: set PASSENGER_SIGN_IDENTITY (and PASSENGER_NOTARY_PROFILE)"
fi
if [ -n "$identity" ] && [ -z "$dry_run" ]; then
    security find-identity -v -p codesigning | grep -qF "$identity" || fail "no code signing identity '$identity' in the keychains"
fi

root=$(checkout_root)
out="$root/artifacts/package"
work="$out/$rid"
publish="$work/publish"
# The image's top folder: the app is built where it is packed.
stage="$work/image"
app="$stage/Passenger.app"
mount="$work/mount"
commands="$work/dry-run.txt"
image="$out/Passenger-macos-$arch.dmg"
portable="$out/Passenger-macos-$arch.zip"
duckdb="$out/Passenger-duckdb-$rid.tar.gz"
version=$(release_version "$root")
# The build number counts the commits, so each rises.
if [ "$(git -C "$root" rev-parse --is-shallow-repository)" = true ]; then
    fail "a shallow clone cannot count its commits for the build number; fetch the whole history"
fi
build=$(git -C "$root" rev-list --count HEAD)

# The whole disk of each attachment of the image file $1, as hdiutil lists them.
disks_of() {
    hdiutil info -plist | python3 -I -c '
import os, plistlib, sys
for image in plistlib.loads(sys.stdin.buffer.read()).get("images", []):
    path = image.get("image-path", "")
    entries = [entity["dev-entry"] for entity in image.get("system-entities", []) if "dev-entry" in entity]
    if entries and os.path.exists(path) and os.path.samefile(path, sys.argv[1]):
        print(min(entries))
' "$1"
}
# Whether the image file $1 takes the shared lock a convert asks for: a read-write attachment's helper holds it whole.
unlocked() {
    python3 -I -c '
import os, sys
try:
    os.close(os.open(sys.argv[1], os.O_RDONLY | os.O_SHLOCK | os.O_NONBLOCK))
except BlockingIOError:
    sys.exit(1)
except FileNotFoundError:
    pass
' "$1"
}
# What has the disk $1's device nodes or the image file $2 open, as root sees it where sudo asks no password.
holders() {
    nodes=
    for node in "$1" "$1"s* "/dev/r${1#/dev/}" "/dev/r${1#/dev/}"s*; do
        if [ -e "$node" ]; then
            nodes="$nodes $node"
        fi
    done
    as=
    if sudo -n true 2>/dev/null; then
        as="sudo -n"
    fi
    $as lsof $nodes "$2" 2>/dev/null || true
}
# The image is attached under the work folder while it is made and checked, and never left attached, a failure included.
attached=
attach() {
    attached=$1
    mkdir -p "$mount"
    hdiutil attach "$@" -nobrowse -noautoopen -mountpoint "$mount" -quiet
}
# Detached is hdiutil listing the image no more and its file unlocked: a volume unmounted whose disk a process held open
# stays attached, its helper locking the file (every convert then "Resource temporarily unavailable", #1473), and its
# mount point answers each later detach "No such file or directory". So its disk is detached, for up to two minutes,
# forced from the fourth try (Spotlight or XProtect holding the volume); what held it is said, and failing, fails.
detach() {
    said="$work/detach-said.txt"
    : > "$said"
    try=0
    while disks=$(disks_of "$attached"); [ -n "$disks" ] || ! unlocked "$attached"; do
        try=$((try + 1))
        if [ "$try" -gt 1 ]; then
            if [ "$try" -gt 15 ]; then
                grep -v 'hdiutil: WARNING' "$said" >&2 || true
                fail "$attached could not be detached in two minutes"
            fi
            sleep $((try - 1))
        fi
        force=
        if [ "$try" -gt 3 ]; then
            force=-force
        fi
        for disk in $disks; do
            if ! hdiutil detach "$disk" $force >> "$said" 2>&1; then
                echo "package-mac: what had $disk or $(basename "$attached") open after try $try:" >> "$said"
                holders "$disk" "$attached" >> "$said"
            fi
        done
    done
    if [ "$try" -gt 1 ]; then
        echo "package-mac: $(basename "$attached") was detached on try $try, the tries before saying:" >&2
        grep -v 'hdiutil: WARNING' "$said" >&2 || true
    fi
    attached=
}
# hdiutil create and convert now and then fail ("Resource busy", the system's scanners on what was just written): tried
# three times, a moment apart, each try's words kept (-quiet closes stderr), the last failure saying what images the
# machine has attached and which process holds each. MADE is removed first.
retry_hdiutil() {
    made=$1
    shift
    said="$work/hdiutil-said.txt"
    for try in 1 2 3; do
        rm -f "$made"
        if hdiutil "$@" >"$said" 2>&1; then
            return
        fi
        echo "package-mac: hdiutil $1 failed (try $try): $(tail -n 5 "$said")" >&2
        if [ "$try" -lt 3 ]; then
            sleep $((try * 5))
        fi
    done
    hdiutil info >&2 || true
    fail "hdiutil $1 failed three times"
}
# The state of the copied app's runs (below).
settings=
# However the script ends, the image is detached and that state removed.
leave() {
    if [ -n "$attached" ]; then
        for disk in $(disks_of "$attached"); do
            hdiutil detach "$disk" -force -quiet || true
        done
    fi
    if [ -n "$settings" ]; then
        rm -rf "$settings"
    fi
}
trap leave EXIT
trap 'exit 1' HUP INT TERM
if [ -d "$mount" ]; then
    hdiutil detach "$mount" -force -quiet 2>/dev/null || true
fi
# A mount of the image being replaced reads the new file as its own and calls its app damaged, so it is ejected first.
if [ -f "$image" ]; then
    for disk in $(disks_of "$image"); do
        hdiutil detach "$disk" -quiet || fail "$image is mounted ($disk) and could not be ejected: eject it, then package again"
        echo "package-mac: ejected $disk, a mount of the image being replaced" >&2
    done
fi
rm -rf "$work" "$image" "$portable" "$duckdb"
mkdir -p "$work"

publish_app "$root" "$rid" "$version" -o "$publish" -nologo -v quiet
# The recorder a recorded program loads, which cargo builds for the package's processor (tools/recorder-rust.sh RID first).
[ -f "$publish/debugger/recorder/libpassenger_recorder.dylib" ] || fail "the publish has no debugger/recorder/libpassenger_recorder.dylib: cargo builds it for $rid"
check_processors "$root" "$publish"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp -R "$publish/." "$app/Contents/MacOS/"
# DuckDB's engine is a release file of its own, downloaded the first time a DuckDB connection opens.
duckdb_engine=$(duckdb_engine_of "$rid")
take_duckdb "$app/Contents/MacOS" "$duckdb_engine" "$work/duckdb"
# The web servers (their packages' archive, schemas and Passenger's scripts) go in Resources: data the app reads, no code of its own.
mv "$app/Contents/MacOS/web" "$app/Contents/Resources/web"
# The debug relays too, which Passenger copies out: Gatekeeper refuses a notarized app with an iOS simulator's code in it.
relays="$app/Contents/Resources/debugger/relay"
if [ -d "$app/Contents/MacOS/debugger/relay" ]; then
    mkdir -p "$(dirname "$relays")"
    mv "$app/Contents/MacOS/debugger/relay" "$relays"
fi
# The recorder too, which another program loads: what the app carries for others to load lives in its Resources.
recorder="$app/Contents/Resources/debugger/recorder"
if [ -d "$app/Contents/MacOS/debugger/recorder" ]; then
    mkdir -p "$(dirname "$recorder")"
    mv "$app/Contents/MacOS/debugger/recorder" "$recorder"
fi
# The passenger-ide command's script too, which Passenger links in ~/.local/bin when the person asks (PassengerCommand.cs).
mv "$app/Contents/MacOS/bin" "$app/Contents/Resources/bin"
# Nothing dotted may stay among the code, or codesign refuses the app's seal as a bundle it cannot read.
dotted_code() {
    dotted=$(find "$1/Contents/MacOS" -mindepth 1 -type d -name '*.*' | head -n 1)
    [ -z "$dotted" ] || fail "the app's code carries a dotted folder, which codesign takes for a bundle: ${dotted#"$1/"}"
}
dotted_code "$app"
cp "$root/src/Passenger.App/Assets/Passenger.icns" "$app/Contents/Resources/Passenger.icns"
# Each carried language's folder (tools/mac, by just words), so AppKit's panels speak it and Finder names the kinds in it.
localizations=
for folder in "$root"/tools/mac/*.lproj; do
    language=$(basename "$folder" .lproj)
    mkdir "$app/Contents/Resources/$language.lproj"
    plutil -convert binary1 -o "$app/Contents/Resources/$language.lproj/InfoPlist.strings" "$folder/InfoPlist.strings"
    localizations="$localizations<string>$language</string>"
done
[ -n "$localizations" ] || fail "tools/mac holds no language's folder: run just words"
# The document types Open With and the Dock offer Passenger: solutions, C# projects and folders, never as default.
cat > "$app/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleName</key><string>Passenger</string>
    <key>CFBundleDisplayName</key><string>Passenger</string>
    <key>CFBundleIdentifier</key><string>io.github.zaneris.passenger</string>
    <key>CFBundleExecutable</key><string>Passenger</string>
    <key>CFBundlePackageType</key><string>APPL</string>
    <key>CFBundleIconFile</key><string>Passenger</string>
    <key>CFBundleShortVersionString</key><string>$version</string>
    <key>CFBundleVersion</key><string>$build</string>
    <key>CFBundleDevelopmentRegion</key><string>en</string>
    <key>CFBundleLocalizations</key><array>$localizations</array>
    <key>LSMinimumSystemVersion</key><string>13.0</string>
    <key>NSHighResolutionCapable</key><true/>
    <key>LSApplicationCategoryType</key><string>public.app-category.developer-tools</string>
    <key>CFBundleDocumentTypes</key>
    <array>
        <dict>
            <key>CFBundleTypeName</key><string>Solution File</string>
            <key>CFBundleTypeExtensions</key><array><string>sln</string><string>slnx</string><string>slnf</string></array>
            <key>CFBundleTypeRole</key><string>Editor</string>
            <key>LSHandlerRank</key><string>Alternate</string>
        </dict>
        <dict>
            <key>CFBundleTypeName</key><string>C# Project File</string>
            <key>CFBundleTypeExtensions</key><array><string>csproj</string></array>
            <key>CFBundleTypeRole</key><string>Editor</string>
            <key>LSHandlerRank</key><string>Alternate</string>
        </dict>
        <dict>
            <key>CFBundleTypeName</key><string>Folder</string>
            <key>LSItemContentTypes</key><array><string>public.folder</string></array>
            <key>CFBundleTypeRole</key><string>Viewer</string>
            <key>LSHandlerRank</key><string>None</string>
        </dict>
    </array>
</dict>
</plist>
EOF
# Each document kind is named in every language by its English, the key InfoPlist.strings gives its words by.
plutil -convert json -o - "$app/Contents/Info.plist" | python3 -I -c '
import json, subprocess, sys
named = json.loads(subprocess.run(["plutil", "-convert", "json", "-o", "-", sys.argv[1]], capture_output=True, check=True).stdout)
for kind in [kind["CFBundleTypeName"] for kind in json.load(sys.stdin)["CFBundleDocumentTypes"]]:
    if kind not in named:
        sys.exit(f"package-mac: tools/mac/en.lproj names no document kind {kind!r}: name it in "
                 "src/Passenger.App/DesktopWords.resx and run just words")
' "$root/tools/mac/en.lproj/InfoPlist.strings"

# For the JIT and others' natives; no debugger entitlement (the adapter uses the runtime's pipes) nor get-task-allow.
entitlements="$work/entitlements.plist"
cat > "$entitlements" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>com.apple.security.cs.allow-jit</key><true/>
    <key>com.apple.security.cs.allow-unsigned-executable-memory</key><true/>
    <key>com.apple.security.cs.disable-library-validation</key><true/>
    <key>com.apple.security.cs.allow-dyld-environment-variables</key><true/>
</dict>
</plist>
EOF

# A Developer ID's or the notary's command: run, or in a dry run written to $commands, in the order it would run.
developer() {
    if [ -n "$dry_run" ]; then
        for word in "$@"; do
            printf "'%s' " "$(printf '%s' "$word" | sed "s/'/'\\\\''/g")"
        done >> "$commands"
        echo >> "$commands"
    else
        "$@"
    fi
}
# A Developer ID's or the notary's command that Apple's services answer (a signature's timestamp, the notary, a ticket),
# which now and then fail a while: apple_service FAILED COMMAND... runs it as developer does, and while it fails and the
# function FAILED finds in its answer ($apple_answer) or words ($apple_said) that the service failed it, tries it again,
# five tries at most, a growing pause apart. Any other failure is never tried again, so a real one is said at once; it
# returns the last try's status, each try's answer and words passed on as they came.
apple_service() {
    apple_failed=$1
    shift
    if [ -n "$dry_run" ]; then
        developer "$@"
        return
    fi
    apple_answer="$work/apple-answer.txt"
    apple_said="$work/apple-said.txt"
    apple_tool=$1
    [ "$1" != xcrun ] || apple_tool=$2
    apple_try=1
    until "$@" > "$apple_answer" 2> "$apple_said"; do
        apple_status=$?
        cat "$apple_answer"
        cat "$apple_said" >&2
        if ! "$apple_failed"; then
            return "$apple_status"
        fi
        if [ "$apple_try" -ge 5 ]; then
            echo "package-mac: Apple's service still failed $apple_tool after $apple_try tries" >&2
            return "$apple_status"
        fi
        echo "package-mac: Apple's service failed $apple_tool (try $apple_try), so it is tried again in $((apple_try * 30)) s" >&2
        sleep $((apple_try * 30))
        apple_try=$((apple_try + 1))
    done
    cat "$apple_answer"
    cat "$apple_said" >&2
}
# Whether codesign says Apple's timestamp service failed it (Security's errSecTimestampServiceNotAvailable,
# TimeNotAvailable, SystemFailure and Waiting, as codesign words them in English).
timestamp_failed() {
    grep -Eq 'The timestamp service is not available|The time source for the Timestamp Authority is not available|The timestamp request cannot be handled due to system failure|A timestamp transaction is waiting' "$apple_said"
}
# Whether notarytool says the notary failed it: no answer, the service's own failure (5xx) or its limit (429), or
# notarytool's own tries of a request or an upload run out. A verdict on what was sent is the answer's status instead.
notary_failed() {
    grep -Eq 'HTTP status code: (5[0-9][0-9]|429)([^0-9]|$)|Failed to receive a response from the server|retry attempts|resume attempts' "$apple_said"
}
# Whether stapler says Apple's ticketing service failed it, or has no ticket yet, as for a while after the notary accepts.
ticket_failed() {
    grep -Eq 'CloudKit query for .* (failed due to|did not return expected JSON data)|Could not establish secure connection to' "$apple_answer" "$apple_said"
}
# Under the hardened runtime: with the Developer ID, timestamped, else ad hoc the same way, so a package made here runs
# as the shipped one does. A dry run also signs ad hoc, so its package runs too.
sign() {
    if [ -n "$identity" ]; then
        apple_service timestamp_failed codesign --force --options runtime --timestamp --sign "$identity" "$@"
    fi
    if [ -z "$identity" ] || [ -n "$dry_run" ]; then
        codesign --force --options runtime --sign - "$@"
    fi
}
# Sends the app (zipped) or the image to Apple's notary and waits. The submission's status, not notarytool's exit, says
# whether the notary accepted it; its log says why not.
notarize() {
    apple_service notary_failed xcrun notarytool submit "$1" --keychain-profile "$profile" --wait --output-format json || true
    [ -z "$dry_run" ] || return 0
    status=$(plutil -extract status raw -o - "$apple_answer" 2>/dev/null || true)
    if [ "$status" != Accepted ]; then
        echo "package-mac: notarizing $(basename "$1") came back ${status:-with no verdict}" >&2
        if [ -n "$status" ]; then
            xcrun notarytool log "$(plutil -extract id raw -o - "$apple_answer")" --keychain-profile "$profile" >&2
        fi
        exit 1
    fi
}

# Inside out, then the bundle; its seal takes all of Contents/MacOS for code, so .NET's DLLs and PDBs are signed too.
find "$app/Contents/MacOS" -type f ! -path "$app/Contents/MacOS/Passenger" | while IFS= read -r file; do
    case $(file -b "$file") in
        Mach-O*executable*) sign --entitlements "$entitlements" "$file" ;;
        *) sign "$file" ;;
    esac
done
# The notary takes a relay's or the recorder's Mach-O only as the Developer ID signed it, though the bundle seals it as a resource.
for carried in "$relays" "$recorder"; do
    [ -d "$carried" ] || continue
    find "$carried" -type f | while IFS= read -r file; do
        case $(file -b "$file") in
            Mach-O*) sign "$file" ;;
        esac
    done
done
sign --entitlements "$entitlements" "$app"
codesign --verify --deep --strict "$app"
# DuckDB's engine for this processor alone (the driver's library holds both), signed as the app's code is.
engine="$work/duckdb/$duckdb_engine"
if [ "$(lipo -archs "$engine")" != "$machine" ]; then
    lipo "$engine" -thin "$machine" -output "$engine.thin"
    mv "$engine.thin" "$engine"
fi
sign "$engine"
codesign --verify --strict "$engine"
COPYFILE_DISABLE=1 tar -C "$work/duckdb" --no-xattrs --no-mac-metadata -czf "$duckdb" "$duckdb_engine"
# Stapled, the app opens with no Gatekeeper warning offline too, once copied out of the image.
if [ -n "$profile" ]; then
    ditto -c -k --keepParent "$app" "$work/Passenger.zip"
    notarize "$work/Passenger.zip"
    apple_service ticket_failed xcrun stapler staple "$app"
fi
# The portable build: the app as the image carries it in a Passenger folder, where a portable copy's data folder goes.
mkdir -p "$work/zip/Passenger"
ditto "$app" "$work/zip/Passenger/Passenger.app"
ditto -c -k --keepParent "$work/zip/Passenger" "$portable"
rm -rf "$work/zip"

# Beside the app: a link to /Applications and the volume's icon; its name carries the version, as the file's cannot.
volume_name="Passenger $version"
ln -s /Applications "$stage/Applications"
cp "$root/src/Passenger.App/Assets/Passenger.icns" "$stage/.VolumeIcon.icns"
# The window's picture at 1x and 2x in one TIFF; sips's exit status ignores a file it skipped, so its absence says it.
background="$root/tools/dmg-background.svg"
size=$(sed -n 's/^<svg [^>]*width="\([0-9]*\)" height="\([0-9]*\)".*/\1 \2/p' "$background")
[ -n "$size" ] || fail "tools/dmg-background.svg names no width and height in pixels on its <svg>"
width=${size% *}
height=${size#* }
mkdir "$stage/.background"
for scale in 1 2; do
    picture="$work/background@${scale}x.png"
    sips -s format png -z $((height * scale)) $((width * scale)) "$background" --out "$picture" >/dev/null || true
    [ -s "$picture" ] || fail "sips drew no ${scale}x picture of $background (does this macOS's sips read SVG?)"
done
tiffutil -cathidpicheck "$work/background@1x.png" "$work/background@2x.png" -out "$stage/.background/background.tiff"
# fseventsd logs nothing on a volume whose .fseventsd holds no_log, so the read-write mount leaves no log in the image.
mkdir "$stage/.fseventsd"
touch "$stage/.fseventsd/no_log"
retry_hdiutil "$work/image.dmg" create -volname "$volume_name" -srcfolder "$stage" -fs HFS+ -format UDRW -ov "$work/image.dmg"
attach "$work/image.dmg" -readwrite
# The volume's top folder says it has an icon of its own (Finder's kHasCustomIcon), which hdiutil does not copy.
xattr -wx com.apple.FinderInfo 0000000000000000040000000000000000000000000000000000000000000000 "$mount"
# Written on the volume itself: the picture's alias names its creation date and catalog IDs, which the image keeps.
python3 -I "$root/tools/dmg-layout.py" write "$mount" "$volume_name"
detach
# LZMA: about a quarter smaller than zlib or LZFSE (ULFO) to download; macOS reads it from 10.15, and the app needs 13.
retry_hdiutil "$image" convert "$work/image.dmg" -format ULMO -o "$image"
rm -f "$work/image.dmg"
if [ -n "$identity" ]; then
    apple_service timestamp_failed codesign --force --timestamp --sign "$identity" "$image"
fi
if [ -n "$profile" ]; then
    notarize "$image"
    apple_service ticket_failed xcrun stapler staple "$image"
fi

# Checked as a person gets it; every Mach-O file for its processor, or macOS runs it through Rosetta or not at all.
hdiutil verify -quiet "$image"
format=$(hdiutil imageinfo "$image" 2>/dev/null | sed -n 's/^Format: //p')
[ "$format" = ULMO ] || fail "the image's format is '$format', not ULMO"
attach "$image" -readonly
shipped="$mount/Passenger.app"
volume=$(diskutil info "$mount" | sed -n 's/^ *Volume Name: *//p')
[ "$volume" = "$volume_name" ] || fail "the image's volume is named '$volume', not '$volume_name'"
[ "$(readlink "$mount/Applications")" = /Applications ] || fail "the image has no link to /Applications beside the app"
xattr -px com.apple.FinderInfo "$mount" | grep -q '^00 00 00 00 00 00 00 00 04' || fail "the image's volume has no icon of its own"
# The .DS_Store's alias must name this volume and the picture's IDs and paths, for Finder to find it in /Volumes.
python3 -I "$root/tools/dmg-layout.py" check "$mount" "$volume_name"
[ "$(ls -A "$mount/.fseventsd")" = no_log ] || fail "the image carries the event log of its read-write mount"
codesign --verify --deep --strict "$shipped"
dotted_code "$shipped"
if codesign -d --entitlements - --xml "$shipped" 2>/dev/null | grep -q get-task-allow; then
    fail "the app's entitlements carry get-task-allow"
fi
plist="$shipped/Contents/Info.plist"
said=$(plutil -extract CFBundleShortVersionString raw -o - "$plist")
[ "$said" = "$version" ] || fail "the app's Info.plist says version $said, not $version"
said=$(plutil -extract CFBundleVersion raw -o - "$plist")
[ "$said" = "$build" ] || fail "the app's Info.plist says build $said, not $build"
for part in roslyn/Microsoft.CodeAnalysis.LanguageServer.dll roslyn-extension/Passenger.Roslyn.Extension.dll debugger/Passenger.DebugAdapter.dll \
    debugger/libdbgshim.dylib inspector/Passenger.Inspector.dll inspector/Avalonia.Headless.dll passenger-helper passenger-helper.dll \
    passenger-helper.deps.json passenger-helper.runtimeconfig.json LICENSE.txt THIRD-PARTY-NOTICES.txt; do
    [ -f "$shipped/Contents/MacOS/$part" ] || fail "the app has no $part"
done
for part in web/passenger/prettier.cjs web/passenger/docker-hub.cjs web/passenger/yaml-schemas.mjs web/passenger/bunfig.toml web/schemas/compose-spec.json \
    web/node_modules.tar.gz web/node_modules.tar.gz.sha256; do
    [ -f "$shipped/Contents/Resources/$part" ] || fail "the app has no $part in its Resources"
done
# The web servers' packages are one archive, which Passenger unpacks into its cache, never thousands of files in the app.
[ ! -e "$shipped/Contents/Resources/web/node_modules" ] || fail "the app carries the web servers' packages file by file, not as their archive"
[ -x "$shipped/Contents/Resources/bin/passenger-ide" ] || fail "the app has no passenger-ide command in its Resources"
[ ! -e "$shipped/Contents/MacOS/bin" ] || fail "the app carries its passenger-ide command among its code"
[ ! -e "$shipped/Contents/MacOS/libduckdb.dylib" ] || fail "the app carries DuckDB's engine, which a release downloads"
[ "$(tar -tzf "$duckdb")" = libduckdb.dylib ] || fail "$duckdb holds $(tar -tzf "$duckdb" | tr '\n' ' '), not DuckDB's engine alone"
# Every headless platform the inspector carries for an older Avalonia is the app's too.
for part in $(cd "$publish/inspector" && find avalonia -type f); do
    [ -f "$shipped/Contents/MacOS/inspector/$part" ] || fail "the app has no inspector/$part"
done
# Every relay the build carried is a resource of the app, none left among its code.
[ ! -e "$shipped/Contents/MacOS/debugger/relay" ] || fail "the app carries its debug relays among its code"
if [ -d "$publish/debugger/relay" ]; then
    for part in $(cd "$publish/debugger/relay" && find . -type f); do
        [ -f "$shipped/Contents/Resources/debugger/relay/$part" ] || fail "the app has no debug relay ${part#./} in its Resources"
    done
fi
# The recorder the build carried is a resource of the app too.
[ ! -e "$shipped/Contents/MacOS/debugger/recorder" ] || fail "the app carries its recorder among its code"
if [ -d "$publish/debugger/recorder" ]; then
    for part in $(cd "$publish/debugger/recorder" && find . -type f); do
        [ -f "$shipped/Contents/Resources/debugger/recorder/$part" ] || fail "the app has no recorder ${part#./} in its Resources"
    done
fi
find "$shipped/Contents/MacOS" -type f -exec file -F '|' {} + | grep '| *Mach-O' | cut -d'|' -f1 > "$work/mach-o"
for carried in relay recorder; do
    [ -d "$shipped/Contents/Resources/debugger/$carried" ] || continue
    find "$shipped/Contents/Resources/debugger/$carried" -type f -exec file -F '|' {} + | grep '| *Mach-O' | cut -d'|' -f1 >> "$work/mach-o"
done
[ -s "$work/mach-o" ] || fail "the app has no Mach-O file"
while IFS= read -r file; do
    lipo "$file" -verify_arch "$machine" || fail "${file#"$shipped/"} is built for $(lipo -archs "$file"), not $machine"
done < "$work/mach-o"
# Notarized, Gatekeeper takes both as a download: the image to open, the app to run.
if [ -n "$profile" ]; then
    apple_service ticket_failed xcrun stapler validate "$image"
    apple_service ticket_failed xcrun stapler validate "$shipped"
    developer spctl --assess --type open --context context:primary-signature --verbose "$image"
    developer spctl --assess --type execute --verbose "$shipped"
fi
# A run must write nothing inside the app, or its seal breaks and Gatekeeper calls it damaged: run twice, then verified.
check="$work/check"
mkdir -p "$check/Sample"
ditto "$shipped" "$check/Passenger.app"
detach
codesign --verify --deep --strict "$check/Passenger.app" || fail "the app copied out of the image does not verify before it runs"
# Under Rosetta the Intel app evaluates projects only with an Intel SDK: DOTNET_ROOT_X64's, as .NET's own host reads it.
evaluates=1
if [ "$machine" = x86_64 ] && [ "$(sysctl -n hw.optional.arm64 2>/dev/null || true)" = 1 ]; then
    if [ -n "${DOTNET_ROOT_X64:-}" ]; then
        DOTNET_ROOT=$DOTNET_ROOT_X64
        PATH="$DOTNET_ROOT_X64:$PATH"
        export DOTNET_ROOT PATH
    else
        evaluates=
        echo "package-mac: no DOTNET_ROOT_X64 names an Intel .NET SDK, so the check under Rosetta evaluates no project" >&2
    fi
fi
# The framework of the SDK the repository's global.json picks, which carries its own reference assemblies: nothing downloaded.
framework=net$(cd "$check/Sample" && dotnet --version | cut -d. -f1).0
cat > "$check/Sample/Sample.csproj" <<EOF
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>$framework</TargetFramework>
  </PropertyGroup>
</Project>
EOF
printf 'int unused = 1;\nSystem.Console.WriteLine("Hello");\n' > "$check/Sample/Program.cs"
# A short state folder of its own (a socket's path holds 104 bytes), never the person's.
settings=$(mktemp -d /tmp/passenger-package.XXXXXX)
for run in 1 2; do
    PASSENGER_SETTINGS="$settings" "$check/Passenger.app/Contents/MacOS/Passenger" "$check/Sample" --file Program.cs \
        --screenshot "$check/run-$run.png" --size 960x600 > "$check/run-$run.log" 2>&1 \
        || { cat "$check/run-$run.log" >&2; fail "the app copied out of the image failed its headless run $run"; }
    loaded=$(grep -c 'C# language server (process [0-9]*) loaded' "$settings/logs/passenger.log" 2>/dev/null || true)
    if [ "${loaded:-0}" -ne "$run" ]; then
        tail -n 20 "$settings/logs/passenger.log" >&2 || true
        fail "the C# language server of the app copied out of the image did not load the sample in run $run"
    fi
    if [ -n "$evaluates" ] && grep -E 'The project host could not (evaluate|build) the projects' "$settings/logs/passenger.log" >&2; then
        fail "the project host of the app copied out of the image could not read the sample in run $run"
    fi
done
ls "$settings"/cache/roslyn/*/cache/* > /dev/null 2>&1 \
    || fail "the C# language server of the app copied out of the image did not run from its copy in the state's cache"
codesign --verify --deep --strict "$check/Passenger.app" || fail "a run of the app wrote inside it, breaking its seal"
rm -rf "$settings" "$check"
settings=

# The portable build unpacked: the app alone, sealed (and notarized), run as a portable copy that writes nothing inside.
mkdir -p "$work/portable"
ditto -x -k "$portable" "$work/portable"
unpacked="$work/portable/Passenger"
[ "$(ls -A "$work/portable")" = Passenger ] && [ "$(ls -A "$unpacked")" = Passenger.app ] \
    || fail "the portable build holds $(cd "$work/portable" && find . -maxdepth 2 | tr '\n' ' ')rather than Passenger/Passenger.app alone"
codesign --verify --deep --strict "$unpacked/Passenger.app" || fail "the portable build's app does not verify"
if [ -n "$profile" ]; then
    apple_service ticket_failed xcrun stapler validate "$unpacked/Passenger.app"
    developer spctl --assess --type execute --verbose "$unpacked/Passenger.app"
fi
check_portable "$unpacked/Passenger.app/Contents/MacOS/Passenger" "$unpacked"
codesign --verify --deep --strict "$unpacked/Passenger.app" || fail "a portable copy's run wrote inside the app, breaking its seal"
rm -rf "$work/portable"

size=$(du -h "$image" | cut -f1 | tr -d ' ')
if [ -n "$dry_run" ]; then
    signed="signed ad hoc; what the Developer ID would run is in $commands"
elif [ -z "$identity" ]; then
    signed="signed ad hoc and not notarized: opened once through System Settings > Privacy & Security > Open Anyway"
elif [ -z "$profile" ]; then
    signed="signed by $identity, not notarized"
else
    signed="signed by $identity, notarized and stapled"
fi
echo "package: $image ($size, Passenger $version build $build for $rid, $signed)"
echo "package: $portable ($(du -h "$portable" | cut -f1 | tr -d ' '), the same app zipped, its portable build)"
echo "package: $duckdb ($(du -h "$duckdb" | cut -f1 | tr -d ' '), DuckDB's engine, downloaded the first time a DuckDB connection opens)"
