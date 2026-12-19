#!/bin/sh
# A pull request giving a package manager's repository a release's files, as the release workflow opens for Homebrew
# and WinGet: `tools/package-pr.sh UPSTREAM PACKAGE BRANCH TITLE FIRST FOLDER FILE...` puts each FILE into FOLDER on
# BRANCH of the fork of UPSTREAM (Homebrew/homebrew-cask) that GH_TOKEN's account has, made if it has none, and opens
# the request from it, titled FIRST while UPSTREAM has no PACKAGE yet (the cask, or the package's folder), else TITLE.
# The branch is one commit on the newest of UPSTREAM's the fork holds, made through Git's data API and the branch moved
# to it at once, so a request already open from it (the script run again) takes the files and stays open. With REPLACES
# set, the account's open requests from a branch REPLACES and an earlier version name (BRANCH being REPLACES and this
# version) are closed, each saying which request replaces it. All through GitHub's API by gh, cloning no repository.
set -eu
. "$(dirname "$0")/release-common.sh"
[ $# -ge 7 ] || fail "usage: [REPLACES=PREFIX] package-pr.sh UPSTREAM PACKAGE BRANCH TITLE FIRST FOLDER FILE..."
upstream=$1
package=$2
branch=$3
title=$4
first=$5
folder=$6
shift 6
replaces=${REPLACES:-}
case $branch in
    "$replaces"*) ;;
    *) fail "the branch $branch does not begin with REPLACES ($replaces)" ;;
esac

user=$(gh api user --jq .login)
fork=$user/${upstream#*/}
gh api "repos/$fork" --silent 2> /dev/null || gh repo fork "$upstream" --clone=false
# A fork just made answers a moment later.
tries=0
until gh api "repos/$fork" --silent 2> /dev/null; do
    tries=$((tries + 1))
    [ "$tries" -lt 20 ] || fail "$fork, the fork of $upstream, never came"
    sleep 3
done

# Synced first where GitHub lets a token that may not write workflows (not once the upstream changed one), then built on.
base=$(gh api "repos/$upstream" --jq .default_branch)
if synced=$(gh api -X POST "repos/$fork/merge-upstream" -f "branch=$base" --silent 2>&1); then
    refused=
else
    refused=$(printf '%s\n' "$synced" | sed -n 's/^gh: //p' | tail -n 1)
    [ -n "$refused" ] || refused=$(printf '%s\n' "$synced" | tail -n 1)
    [ -n "$refused" ] || refused="gh said nothing"
fi
[ -z "$synced" ] || printf '%s\n' "$synced" >&2
commit=$(gh api "repos/$upstream/compare/$base...$user:$base?per_page=1" --jq .merge_base_commit.sha)
if [ -n "$refused" ]; then
    note "$fork was not brought up to date with $upstream, as GitHub said: $refused. So $branch is made on $commit, the newest commit of $upstream the fork holds, and the request shows its files alone all the same."
fi
gh api "repos/$upstream/contents/$package?ref=$base" --silent 2> /dev/null || title=$first

entries='[]'
for file in "$@"; do
    [ -f "$file" ] || fail "no $file"
    path=$folder/$(basename "$file")
    blob=$(base64 < "$file" | tr -d '\n' | jq -Rs '{content: ., encoding: "base64"}' | gh api -X POST "repos/$fork/git/blobs" --input - --jq .sha)
    entries=$(printf '%s' "$entries" | jq -c --arg path "$path" --arg sha "$blob" '. + [{path: $path, mode: "100644", type: "blob", sha: $sha}]')
    echo "$fork@$branch: $path"
done
tree=$(jq -n --arg base "$(gh api "repos/$fork/git/commits/$commit" --jq .tree.sha)" --argjson entries "$entries" '{base_tree: $base, tree: $entries}' |
    gh api -X POST "repos/$fork/git/trees" --input - --jq .sha)
made=$(jq -n --arg message "$title" --arg tree "$tree" --arg parent "$commit" '{message: $message, tree: $tree, parents: [$parent]}' |
    gh api -X POST "repos/$fork/git/commits" --input - --jq .sha)
# Moved once, the branch never stands with no change, at which GitHub would close a request open from it.
if held=$(gh api "repos/$fork/git/ref/heads/$branch" --jq .object.sha 2> /dev/null); then
    gh api -X PATCH "repos/$fork/git/refs/heads/$branch" -f "sha=$made" -F force=true --silent
    echo "$fork@$branch moved from $held to $made"
else
    gh api "repos/$fork/git/refs" -f "ref=refs/heads/$branch" -f "sha=$made" --silent
    echo "$fork@$branch made at $made"
fi

request=$(gh pr list --repo "$upstream" --head "$branch" --author "$user" --state open --json url --jq '.[0].url // empty')
if [ -n "$request" ]; then
    echo "Already open, now holding the files: $request"
else
    request=$(gh pr create --repo "$upstream" --base "$base" --head "$user:$branch" --title "$title" \
        --body "Opened by Passenger's release workflow from the release's own files: https://github.com/${GITHUB_REPOSITORY:-Zaneris/passenger}/releases")
    echo "Opened $request"
fi

[ -n "$replaces" ] || exit 0
gh pr list --repo "$upstream" --author "$user" --state open --limit 100 --json url,headRefName,headRepositoryOwner |
    jq -r --arg user "$user" --arg prefix "$replaces" --arg branch "$branch" '
        def version: ltrimstr($prefix) | split(".") | map(tonumber? // -1);
        ($branch | version) as $now
        | .[] | select(.headRepositoryOwner.login == $user and (.headRefName | startswith($prefix)) and .headRefName != $branch)
        | select((.headRefName | version) < $now) | .url' |
    while read -r earlier; do
        gh pr close "$earlier" --repo "$upstream" --comment "Replaced by $request, which holds a later release's files."
        echo "Closed $earlier, replaced by $request"
    done
