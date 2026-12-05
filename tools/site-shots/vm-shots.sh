#!/usr/bin/env bash
# The site's scenes that need a window someone could see on Windows, taken in the Parallels Windows 11 VM, whose desktop
# is its own: vm-shots.sh IMAGES SCENE in each of SITE_SHOTS_THEMES (shots.sh runs it), html-preview (a page beside its
# markup) or winforms (a form in Windows Forms' designer). The git HEAD is built in a clone of its own there
# (passenger-site-shots, as vm-test.sh builds one); vm-scene.ps1, through the Mac's Documents folder the VM shares,
# prepares the scene's folder and each run's state under %USERPROFILE%\site-shots; Passenger is started from a batch
# file and placed, the scene's steps taken, its window's picture taken as it draws itself and scaled to the site's
# 2400 pixels; then the Passenger it started is ended.
set -euo pipefail

images=$1
scene=${2:-}
read -r -a themes <<< "${SITE_SHOTS_THEMES:-dark light}"
repo=$(cd "$(dirname "$0")/../.." && pwd -P)
work="$repo/artifacts/site-shots"
vm="Windows 11"
share="$HOME/Documents/passenger-vm/site-shots"
shared='C:\Mac\Home\Documents\passenger-vm\site-shots'
root='C:\Users\zaneris\site-shots'
clone=passenger-site-shots
exe="C:\\Users\\zaneris\\src\\$clone\\artifacts\\bin\\Passenger.App\\debug\\Passenger.exe"
mkdir -p "$share" "$work/png"
# The version whose What's New each state has shown, so none opens over the scene.
version=$(sed -n 's|.*<Version>\(.*\)</Version>.*|\1|p' "$repo/Directory.Build.props" | head -1)

# A command in the VM, bounded as prlctl exec can hang on what it started; Parallels sometimes answers 255 before
# anything runs, as vm-test.sh finds, so that alone is tried again.
in_vm() {
    local limit=$1 attempt status
    shift
    for attempt in 1 2 3; do
        status=0
        perl -e 'alarm shift; exec @ARGV' "$limit" prlctl exec "$vm" --current-user "$@" || status=$?
        [[ $status == 255 ]] || return 0
        sleep 15
    done
    echo "vm-shots: Parallels answered 255 three times" >&2
    return 1
}

# One step of vm-scene.ps1 in the VM, what it said printed.
step() {
    local name=$1
    shift
    rm -f "$share/$name.log"
    in_vm 1200 powershell -NoProfile -ExecutionPolicy Bypass -File "$shared\\vm-scene.ps1" -Step "$name" -Share "$shared" \
        -Root "$root" "$@" || true
    [[ -f "$share/$name.log" ]] || return 1
    sed "s/^/vm-shots: /" "$share/$name.log"
    ! grep -q '^failed:' "$share/$name.log"
}

# The HEAD built in the VM's clone, the commits origin/main lacks brought as a bundle, once a sitting.
built() {
    git -C "$repo" fetch -q origin main 2>/dev/null || true
    local fetch="rem HEAD is on origin/main"
    rm -f "$share/head.bundle"
    if [[ $(git -C "$repo" rev-list --count origin/main..HEAD) != 0 ]]; then
        git -C "$repo" bundle create -q "$share/head.bundle" HEAD ^origin/main
        fetch="git fetch -q $shared\\head.bundle HEAD || exit /b 1"
    fi
    cat > "$share/build.cmd" <<BATCH
@echo off
cd /d %USERPROFILE%\\src
if not exist $clone git clone -q passenger $clone
cd $clone || exit /b 1
git fetch -q https://github.com/Zaneris/passenger.git main || exit /b 1
$fetch
git checkout -q --detach $(git -C "$repo" rev-parse HEAD) || exit /b 1
set AVALONIA_TELEMETRY_OPTOUT=1
dotnet build Passenger.slnx -v quiet -nologo > $shared\\build.log 2>&1 || exit /b 1
BATCH
    rm -f "$share/build.log"
    in_vm 1800 cmd /c "$shared\\build.cmd" || true
    grep -q "Build succeeded" "$share/build.log" \
        || { tail -20 "$share/build.log"; echo "vm-shots: the VM's build failed" >&2; exit 1; }
}

# Each scene's sample, its first commit's message, what Passenger opens there and the Node.js it needs, if any.
node=
case $scene in
    html-preview)
        sample="$repo/tools/site-shots/html" folder="$root\\GreenhouseSite" message="The greenhouse's page"
        opened="--file index.html --caret 103:7"
        node=node-v26.13.1-win-arm64 ;;
    winforms)
        sample="$repo/tools/site-shots/winforms" folder="$root\\GreenhouseDesk" message="This morning's watering round"
        opened="--file WateringForm.cs" ;;
    *)
        echo "vm-shots: no scene '$scene'; the scenes are html-preview and winforms" >&2
        exit 2 ;;
esac
cp "$repo/tools/site-shots/vm-scene.ps1" "$share/"
rm -rf "${share:?}/sample"
cp -R "$sample" "$share/sample"
printf '%s\n' "$message" > "$share/message.txt"
with_node=()
if [[ -n $node ]]; then
    # Node.js for the HTML server, which the VM lacks: nodejs.org's Windows ARM64 zip, checked against its published hash.
    node_sha=181ebe431b90787113a9e4fc80d38ce86d37888a353a0386de44d2872e48cb97
    mkdir -p "$share/node"
    if ! echo "$node_sha  $share/node/$node.zip" | shasum -a 256 -c --status 2> /dev/null; then
        curl -fsSL -o "$share/node/$node.zip" "https://nodejs.org/dist/v26.13.1/$node.zip"
        echo "$node_sha  $share/node/$node.zip" | shasum -a 256 -c --status || { echo "vm-shots: $node.zip is not nodejs.org's" >&2; exit 1; }
    fi
    with_node=(-Node "$node")
fi
built
step stop
step prepare -Folder "$folder" ${with_node[@]+"${with_node[@]}"} || exit 1

# The scene's own steps once its window is placed, each waiting out what tells the desktop nothing as it finishes: first
# the folder trusted from its banner's Trust Folder and the question's Trust, as its person does at its first opening.
steps() {
    sleep 15
    step click -At 2235,107 || return 1
    sleep 3
    step click -At 1062,964 || return 1
    case $scene in
        html-preview)
            # The preview's page is drawn by the system's web view once the HTML server runs.
            sleep 20 ;;
        winforms)
            # The designer draws as the project loads; then Water now is chosen, its properties beside it.
            sleep 45
            step click -At 1328,1107 || return 1
            sleep 5 ;;
    esac
}

# One theme's picture: Passenger on the scene's folder, its steps taken.
take() {
    local theme=$1
    step state -Scene "$scene" -Theme "$theme" -Folder "$folder" -Version "$version" ${with_node[@]+"${with_node[@]}"}
    cat > "$share/start.cmd" <<BATCH
@echo off
set PASSENGER_SETTINGS=$root\\state-$scene-$theme
set AVALONIA_TELEMETRY_OPTOUT=1
set DOTNET_CLI_TELEMETRY_OPTOUT=1
start "" "$exe" "$folder" $opened
BATCH
    in_vm 20 cmd /c "$shared\\start.cmd" 2> /dev/null || true
    if ! step ready -Scene "$scene" -Theme "$theme" -Height 1468 || ! steps; then
        step stop
        exit 1
    fi
    step capture -Scene "$scene" -Theme "$theme" || { step stop; exit 1; }
    cp "$share/frames/$scene-$theme.png" "$work/png/"
    step stop
    sips --resampleWidth 2400 "$work/png/$scene-$theme.png" --out "$work/png/$scene-$theme.png" > /dev/null
    sips --cropToHeightWidth 1500 2400 --cropOffset 0 0 "$work/png/$scene-$theme.png" > /dev/null
    cwebp -quiet -q 82 -m 6 "$work/png/$scene-$theme.png" -o "$images/$scene-$theme.webp"
    if (($(wc -c < "$images/$scene-$theme.webp") > 150000)); then
        cwebp -quiet -size 150000 -pass 10 -m 6 "$work/png/$scene-$theme.png" -o "$images/$scene-$theme.webp"
    fi
    echo "vm-shots: $images/$scene-$theme.webp ($(($(wc -c < "$images/$scene-$theme.webp") / 1024)) KB)"
}

for theme in "${themes[@]}"; do
    take "$theme"
done
