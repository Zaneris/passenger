#!/bin/bash
# run.sh ROOT INTO: one comparison on a runner (never to land): the two published packages, their digests checked, the repository tools/compare/run.env
# names, its packages fetched before anything is timed, then compare.py. Whatever fails is in INTO/run.txt, and the run ends green.
root=$1; into=$2
exec > "$into/run.txt" 2>&1
set -x
. "$root/tools/compare/run.env"
began=$(date +%s)
unset NUGET_HTTP_CACHE_PATH NUGET_SCRATCH DOTNET_CLI_HOME TMPDIR
export HOME=/home/runner NUGET_PACKAGES=/home/runner/.nuget/packages
mkdir -p /tmp/compared/packages && cd /tmp/compared || exit 0
get() { # LABEL TAG SHA256
    curl -sSfL -o "packages/$1.tar.gz" "https://github.com/Zaneris/passenger/releases/download/$2/Passenger-linux-x64.tar.gz"
    echo "$3  packages/$1.tar.gz" | sha256sum -c - || return 1
    mkdir -p "app/$1" && tar -xzf "packages/$1.tar.gz" -C "app/$1"
    dirname "$(find "app/$1" -name Passenger -type f | head -1)"
}
old=$(get 0.5.14 v0.5.14 c61732a2d1b174af938e3be4e03533a43f13e06679d5a85bb898c29be6ef0e94 | tail -1)
new=$(get 1.0.0-preview.4 v1.0.0-preview.4 51a46e37168473b9fc35b3615b2c69e1e8a623dfc2b60270ce6b6dc6487568f0 | tail -1)
ls "$old/Passenger" "$new/Passenger" || exit 0
cp -r "$root/tools/compare/Meter" /tmp/compared/meter-source
# Nothing of these two untimed steps stays for the timed ones.
MSBUILDDISABLENODEREUSE=1 UseSharedCompilation=false dotnet build /tmp/compared/meter-source/Meter.csproj -c Release -v q -nologo "-p:App=/tmp/compared/$old" -o /tmp/compared/meter
if [ "$REPO" = jellyfin ]; then
    git clone -q https://github.com/jellyfin/jellyfin.git source
    commit=208076efc56bcabe0168e56a6fca7d0262cf08dd
    names=jellyfin,$commit,/tmp/compared/source,Jellyfin.slnx,Emby.Server.Implementations/Library/LibraryManager.cs,Emby.Server.Implementations/Library/LibraryManager.cs,MediaBrowser.Model/Extensions/StringHelper.cs
else
    git clone -q --no-hardlinks "$root" source
    commit=1df0c54c44e09f588e5d90bf179e88ce8cb59a4e
    names=passenger,$commit,/tmp/compared/source,Passenger.slnx,src/Passenger.App/CSharp/CodeAssist.cs,src/Passenger.App/Mcp/PassengerTools.cs,src/Passenger.Core/Sizes.cs
fi
git clone -q --no-hardlinks source warm && git -C warm checkout -q --detach $commit
(cd warm && MSBUILDDISABLENODEREUSE=1 dotnet restore "$(echo "$names" | cut -d, -f4)" -v q)
rm -rf warm
which import Xvfb
minutes=$((49 - ($(date +%s) - began) / 60))
python3 -I "$root/tools/compare/compare.py" --build "0.5.14,16acc42973,/tmp/compared/$old" --build "1.0.0-preview.4,0ed0c93775,/tmp/compared/$new" --repo "$names" \
    --into "$into" --do "$DO" --runs "$RUNS" --minutes "$minutes" --meter /tmp/compared/meter/Meter.dll --note "$NOTE"
dotnet build-server shutdown
exit 0
