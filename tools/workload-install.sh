#!/usr/bin/env bash
# The workloads named, installed at the workload set .github/actions/dotnet gives (WORKLOAD_SET): every workflow's
# workload install comes through here. A feed's passing failure (a 5xx answer, a timeout, a dropped connection) is
# tried again after a wait that doubles, five tries in all; any other failure ends it at once (#3072).
#   tools/workload-install.sh WORKLOAD...     SUDO=sudo runs dotnet as root, for a .NET only root may write.
set -u -o pipefail
[ -n "${WORKLOAD_SET:-}" ] || { echo "workload-install: WORKLOAD_SET is not set: set .NET up through .github/actions/dotnet" >&2; exit 2; }
[ $# -gt 0 ] || { echo "workload-install: name the workloads to install" >&2; exit 2; }
dotnet=$(command -v dotnet)
log=$(mktemp)
trap 'rm -f "$log"' EXIT
wait=30
for try in 1 2 3 4 5; do
    ${SUDO:+"$SUDO"} "$dotnet" workload install "$@" --version "$WORKLOAD_SET" 2>&1 | tee "$log" && exit 0
    status=$?
    grep -qiE 'status code does not indicate success: 5[0-9][0-9]|could not be completed within the specified time|timed out|connection (was )?(reset|refused|closed)|error occurred while sending the request' "$log" || exit "$status"
    [ "$try" -lt 5 ] || break
    echo "workload-install: try $try of 5 met a feed's passing failure; trying again in $wait s" >&2
    sleep "$wait"
    wait=$((wait * 2))
done
echo "workload-install: the feed still failed after 5 tries" >&2
exit "$status"
