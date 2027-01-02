# What the release scripts and the recipes beside them share, sourced by each (package-mac.sh, package-win.sh,
# package-linux.sh, package-pr.sh, container-tools.sh, debug-relay.sh, recorder-rust.sh, release-notes.sh, app-icon.sh),
# by `just publish` after their `set -eu` and by the release workflow: a failure or a note said under the script's name,
# the checkout's root, the version a release is, a project's Release publish, the checks of what it carries and of a
# portable copy, and a command an outside service answers, tried again while the service fails it. A function given the
# checkout's root takes it first.

# Says why on stderr, under the name of the script that sourced this ($0 without .sh), and ends it.
fail() {
    echo "$(basename "$0" .sh): $*" >&2
    exit 1
}

# Says what a script did otherwise than asked, under its name, under GitHub Actions as a notice in the run's summary.
note() {
    if [ "${GITHUB_ACTIONS:-}" = true ]; then
        echo "::notice title=$(basename "$0" .sh)::$(printf '%s' "$*" | sed 's/%/%25/g')"
    else
        echo "$(basename "$0" .sh): $*"
    fi
}

# Prints the checkout's root, the folder above the sourcing script's own, taken as root=$(checkout_root).
checkout_root() {
    cd "$(dirname "$0")/.." && pwd
}

# Prints what a version is a release of, stable (X.Y.Z in numbers) or preview (X.Y.Z-preview.N, N from 1), and fails on
# any other, whose label no Passenger would find (Releases.cs).
release_kind() {
    numbers='(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)'
    if echo "$1" | grep -Eq "^$numbers\$"; then
        echo stable
    elif echo "$1" | grep -Eq "^$numbers-preview\.[1-9][0-9]*\$"; then
        echo preview
    else
        return 1
    fi
}

# Prints the release tag a checkout, ROOT, is of, or nothing: the tag the release workflow runs from, else the one on the
# commit, a stable release's before a preview's, the newest first.
release_tag() {
    if [ "${GITHUB_REF_TYPE:-}" = tag ]; then
        echo "$GITHUB_REF_NAME"
        return
    fi
    git -C "$1" tag --points-at HEAD --list 'v[0-9]*' --sort=-version:refname | awk '!/-/ { print; found = 1; exit } !first { first = $0 } END { if (!found && first) print first }'
}

# Prints the version, taken as version=$(release_version ROOT): its release tag's (release_tag), else Directory.Build.props'
# Version; anything but a release's version (release_kind) fails.
release_version() {
    version=$(release_tag "$1" | sed 's/^v//')
    [ -n "$version" ] || version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$1/Directory.Build.props" | head -n 1)
    release_kind "$version" > /dev/null \
        || fail "the version '$version' is not X.Y.Z in numbers nor X.Y.Z-preview.N (a tag on the commit with a v before it, or Version in Directory.Build.props)"
    echo "$version"
}

# A project of src/ self-contained for one system: publish_project ROOT PROJECT RID VERSION [more of dotnet publish's
# arguments]. Only the packages the lock files pin, and no MSBuild node left running once it is done.
publish_project() {
    publish_root=$1
    publish_path=$2
    publish_rid=$3
    publish_version=$4
    shift 4
    AVALONIA_TELEMETRY_OPTOUT=1 dotnet publish "$publish_root/src/$publish_path" -c Release -r "$publish_rid" --self-contained \
        -p:Version="$publish_version" -p:RestoreLockedMode=true -nodeReuse:false "$@"
}

# DuckDB's engine's file for a system, as its driver's package names it: duckdb_engine=$(duckdb_engine_of RID).
duckdb_engine_of() {
    case $1 in
        win-*) echo duckdb.dll ;;
        osx-*) echo libduckdb.dylib ;;
        *) echo libduckdb.so ;;
    esac
}

# DuckDB's engine taken out of an app's folder of files (APP), which no release carries, into the folder TO, for a release
# file of its own that Passenger downloads the first time a DuckDB connection opens: take_duckdb APP ENGINE TO.
take_duckdb() {
    [ -f "$1/$2" ] || fail "the app has no $2, DuckDB's engine, in $1"
    mkdir -p "$3"
    mv "$1/$2" "$3/$2"
}

# The App, ReadyToRun: publish_app ROOT RID VERSION [more of dotnet publish's arguments].
publish_app() {
    publish_root=$1
    shift
    publish_project "$publish_root" Passenger.App "$@" -p:PublishReadyToRun=true
}

# The files a publish carries for programs of other processors, each checked to be built for them (tools/processors.py):
# check_processors ROOT APP [HOST...], each HOST a debugger's host for another processor the package has taken out of APP.
check_processors() {
    processors_tool="$1/tools/processors.py"
    shift
    case $(uname -s) in
        MINGW* | MSYS* | CYGWIN*) python -I "$processors_tool" "$@" ;;
        *) python3 -I "$processors_tool" "$@" ;;
    esac || fail "a program of another processor cannot load what the publish carries for it"
}

# A portable copy as a person makes one of a build unpacked: check_portable PROGRAM COPY runs the copy's PROGRAM as a
# person's window with nobody at it (--headless) on an empty folder, a data folder made in the copy's folder COPY and its
# HOME a fresh one, until its log names the folder it opened, two minutes at most, then ends it with its input. It fails
# unless that log is in data, the HOME is still empty, and on Windows, whose folders follow no HOME, the local
# application data's Passenger is as it was. What it made goes after, its data folder too.
check_portable() {
    portable_program=$1
    portable_data="$2/data"
    portable_work=$(mktemp -d "${TMPDIR:-/tmp}/passenger-portable.XXXXXX")
    portable_installed="$portable_work/none/Passenger"
    # Git's sh on Windows: paths a Windows program reads as given.
    if command -v cygpath > /dev/null 2>&1; then
        portable_work=$(cygpath -m "$portable_work")
        portable_installed="$(cygpath -m "$LOCALAPPDATA")/Passenger"
    fi
    portable_log="$portable_data/logs/passenger.log"
    [ ! -e "$portable_data" ] || fail "$portable_data is there before the portable copy's check"
    mkdir -p "$portable_data" "$portable_work/home" "$portable_work/opened"
    portable_before=$(find "$portable_installed" 2>/dev/null | LC_ALL=C sort || true)
    {
        tries=0
        until grep -q '] Opened ' "$portable_log" 2>/dev/null || [ "$tries" -ge 240 ]; do
            tries=$((tries + 1))
            sleep 0.5
        done
    } | env -u PASSENGER_SETTINGS -u XDG_CONFIG_HOME -u XDG_DATA_HOME -u XDG_CACHE_HOME HOME="$portable_work/home" \
        "$portable_program" --headless "$portable_work/opened" > "$portable_work/run.log" 2>&1 \
        || { cat "$portable_work/run.log" >&2; fail "the portable copy $portable_program failed its run"; }
    grep -q '] Opened ' "$portable_log" 2>/dev/null \
        || { cat "$portable_work/run.log" >&2; fail "the portable copy $portable_program kept no log in its data folder, $portable_data"; }
    portable_written=$(find "$portable_work/home" -mindepth 1 | head -n 5)
    [ -z "$portable_written" ] || fail "the portable copy wrote in its HOME: $portable_written"
    [ "$(find "$portable_installed" 2>/dev/null | LC_ALL=C sort || true)" = "$portable_before" ] \
        || fail "the portable copy wrote in the local application data's state, $portable_installed"
    rm -rf "$portable_data" "$portable_work"
    echo "$(basename "$0" .sh): $portable_program ran as a portable copy, its state in its data folder and nothing written outside"
}

# A command an outside service answers, which now and then fails it a while (a signature's timestamp, Apple's notary and
# ticketing): outside_service FOLDER FAILED COMMAND... runs it, its answer and words passed on as they come and kept in
# FOLDER ($service_answer, $service_said), and while it fails and the function FAILED finds in them that the service
# failed it, tries it again, five tries at most, a growing pause apart. Any other failure is never tried again, so a
# real one is said at once; it returns the last try's status.
outside_service() {
    mkdir -p "$1"
    service_answer="$1/service-answer.txt"
    service_said="$1/service-said.txt"
    service_status="$1/service-status.txt"
    service_failed=$2
    shift 2
    service_tool=$1
    case $1 in
        xcrun | dotnet) service_tool=$2 ;;
    esac
    service_try=1
    while :; do
        rm -f "$service_status"
        # Each stream passed on as it comes and kept, the command's status beside them.
        {
            { if "$@"; then echo 0 > "$service_status"; else echo "$?" > "$service_status"; fi; } 2>&1 1>&3 3>&- | tee "$service_said" >&2
        } 3>&1 | tee "$service_answer"
        service_code=$(cat "$service_status" 2> /dev/null || echo 1)
        if [ "$service_code" = 0 ] || ! "$service_failed"; then
            return "$service_code"
        fi
        if [ "$service_try" -ge 5 ]; then
            echo "$service_tool: the service it asks failed every one of $service_try tries" >&2
            return "$service_code"
        fi
        echo "$service_tool: the service it asks failed (try $service_try of 5), so it runs again in $((service_try * 30)) s" >&2
        sleep $((service_try * 30))
        service_try=$((service_try + 1))
    done
}
# Whether codesign says Apple's timestamp service failed it (Security's errSecTimestampServiceNotAvailable,
# TimeNotAvailable, SystemFailure and Waiting, as codesign words them in English).
timestamp_failed() {
    grep -Eq 'The timestamp service is not available|The time source for the Timestamp Authority is not available|The timestamp request cannot be handled due to system failure|A timestamp transaction is waiting' "$service_said"
}
# Whether notarytool says the notary failed it: no answer, the service's own failure (5xx) or its limit (429), or
# notarytool's own tries of a request or an upload run out. A verdict on what was sent is the answer's status instead.
notary_failed() {
    grep -Eq 'HTTP status code: (5[0-9][0-9]|429)([^0-9]|$)|Failed to receive a response from the server|retry attempts|resume attempts' "$service_answer" "$service_said"
}
# Whether stapler says Apple's ticketing service failed it, or has no ticket yet, as for a while after the notary accepts.
ticket_failed() {
    grep -Eq 'CloudKit query for .* (failed due to|did not return expected JSON data)|Could not establish secure connection to' "$service_answer" "$service_said"
}
# Whether signtool, run itself or by vpk (whose failure passes its words on), says the timestamp server /tr names failed
# it: never reached, or no answer it could read.
signtool_timestamp_failed() {
    grep -q 'The specified timestamp server either could not be reached or returned an invalid response' "$service_answer" "$service_said"
}
