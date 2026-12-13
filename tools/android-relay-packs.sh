#!/usr/bin/env bash
# The three packs of .NET's Android workload the debug relay is built with (tools/debug-relay.sh): this system's Android
# SDK pack, for its linker, and the CoreCLR runtime packs for android-arm64 and android-x64, at the version the workload
# set WORKLOAD_SET names, put into DOTNET_ROOT's packs as a workload install puts them. Each comes from nuget.org with
# its signature checked, a feed's passing failure tried again; a relay's job needs none of the workload's other packs,
# whose install rolls back whole at any one's failure (#3072).
#   tools/android-relay-packs.sh
set -eu -o pipefail
[ -n "${WORKLOAD_SET:-}" ] && [ -n "${DOTNET_ROOT:-}" ] || { echo "android-relay-packs: set .NET up through .github/actions/dotnet (WORKLOAD_SET, DOTNET_ROOT)" >&2; exit 2; }
host=Darwin
[ "$(uname -s)" != Linux ] || host=Linux
version=$(dotnet workload search version "$WORKLOAD_SET" --format json | python3 -I -c 'import json, sys; t = sys.stdin.read(); print(json.loads(t[t.index("{"):])["manifestVersions"]["microsoft.net.sdk.android"].split("/")[0])')
api=${version%%.*}
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
for id in "Microsoft.Android.Sdk.$host" "Microsoft.Android.Runtime.CoreCLR.$api.android-arm64" "Microsoft.Android.Runtime.CoreCLR.$api.android-x64"; do
    lower=$(printf %s "$id" | tr '[:upper:]' '[:lower:]')
    curl -fsSL --retry 5 --retry-delay 30 --retry-all-errors -o "$work/$lower.nupkg" "https://api.nuget.org/v3-flatcontainer/$lower/$version/$lower.$version.nupkg"
    dotnet nuget verify --all "$work/$lower.nupkg" > "$work/verify.log" || { cat "$work/verify.log" >&2; exit 1; }
    pack=$DOTNET_ROOT/packs/$id/$version
    rm -rf "$pack"
    mkdir -p "$pack"
    unzip -q "$work/$lower.nupkg" -d "$pack"
    # NuGet makes every file it extracts executable, the pack's linker and tools among them.
    find "$pack" -type f -exec chmod +x {} +
    echo "android-relay-packs: $id $version"
done
