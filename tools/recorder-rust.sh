#!/bin/sh
# Rust's standard parts for the recorder (src/Passenger.Recorder) of one system and processor, which a publish for that
# runtime builds with cargo (src/Cargo.targets): rustup's target for the runtime added, then the cargo found said. Linux
# on Arm built elsewhere needs a linker for it too, which CARGO_TARGET_AARCH64_UNKNOWN_LINUX_GNU_LINKER names.
#   tools/recorder-rust.sh RID
set -eu
. "$(dirname "$0")/release-common.sh"
case "${1:-}" in
    osx-arm64) target=aarch64-apple-darwin ;;
    osx-x64) target=x86_64-apple-darwin ;;
    win-x64) target=x86_64-pc-windows-msvc ;;
    win-arm64) target=aarch64-pc-windows-msvc ;;
    linux-x64) target=x86_64-unknown-linux-gnu ;;
    linux-arm64) target=aarch64-unknown-linux-gnu ;;
    *) fail "no recorder for '${1:-}': osx-arm64, osx-x64, win-x64, win-arm64, linux-x64 or linux-arm64" ;;
esac
rustup target add "$target"
cargo --version
