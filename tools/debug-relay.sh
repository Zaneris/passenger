#!/bin/sh
# Passenger's debug relay (src/Passenger.DebugRelay, Rust), the native piece a Debug app on a device loads as its
# runtime's profiler, built by its project (Passenger.DebugRelay.proj, cargo through src/Cargo.targets) into
# artifacts/debug-relay/<rid>/, which the app carries under debugger/relay/<rid>/. Android's with two packs of .NET's
# Android workload (its SDK pack's linker, its CoreCLR runtime pack's C runtime objects and stubs; no NDK, Android SDK or
# Java), on macOS or Linux; iOS's and Mac Catalyst's with Xcode's SDKs, on macOS. Rust's standard parts for each target
# come from rustup: rustup target add aarch64-linux-android x86_64-linux-android (android), aarch64-apple-ios
# aarch64-apple-ios-sim aarch64-apple-ios-macabi x86_64-apple-ios-macabi (apple).
#   tools/debug-relay.sh [android] [apple]
set -e
. "$(dirname "$0")/release-common.sh"
root=$(checkout_root)
out=$root/artifacts/debug-relay
# This system's Android SDK pack, in DOTNET_ROOT's .NET, the dotnet on PATH's or ~/.dotnet, the first with it.
host=Darwin
[ "$(uname -s)" != Linux ] || host=Linux
on_path=$(command -v dotnet || true)
[ -z "$on_path" ] || on_path=$(dirname "$(realpath "$on_path")")
for dotnet_root in ${DOTNET_ROOT:+"$DOTNET_ROOT"} ${on_path:+"$on_path"} "$HOME/.dotnet"; do
  packs=$dotnet_root/packs
  bin=$(ls -d "$packs"/Microsoft.Android.Sdk.$host/*/tools/$host/binutils/bin 2>/dev/null | tail -1)
  [ -z "$bin" ] || break
done
targets=${*:-android apple}
set --
relays=
for target in $targets; do
  case $target in
    android)
      [ -n "$bin" ] || fail "no Android workload in DOTNET_ROOT's .NET, the dotnet on PATH's or ~/.dotnet: dotnet workload install android"
      set -- "$@" "-p:AndroidLinker=$bin/ld"
      for abi in arm64:Arm64 x64:X64; do
        rid=${abi%%:*}
        libs=$(ls -d "$packs"/Microsoft.Android.Runtime.CoreCLR.*.android-$rid/*/runtimes/android-$rid/native 2>/dev/null | tail -1)
        [ -n "$libs" ] || fail "no CoreCLR runtime pack for android-$rid in $packs: dotnet workload install android"
        set -- "$@" "-p:AndroidNative${abi##*:}=$libs"
      done ;;
    apple) ;;
    *) echo "No relay target $target: android or apple" >&2; exit 2 ;;
  esac
  relays="$relays${relays:+ }$target"
done
cd "$root"
dotnet msbuild src/Passenger.DebugRelay/Passenger.DebugRelay.proj -nologo -v:minimal -nodeReuse:false "-p:Relays=$relays" "$@"
ls -la "$out"/*/libpassenger-debug.*
