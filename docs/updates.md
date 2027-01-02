# How Passenger updates itself

For whoever wants to check it: what an update downloads, what is trusted and why, and what happens when something goes
wrong. The code is in `src/Passenger.App/Updates` and, for the patches, in `src/Passenger.Core` (`ReleasedFiles`,
`ReleasePatch`, `PatchedRelease`).

## In short

Passenger looks for a newer release, downloads it in the background, checks it and puts it in place when you restart or
close Passenger. Most releases change little of what you already have, so where it can, Passenger downloads only what
changed, a **patch** of some 15 to 25 MB, and puts the new version together from that and your installed files. What
you end up with is, file for file, the release as it was published. If a patch is missing, doesn't fit or fails for any
reason, Passenger downloads the whole release, some 290 MB, as it always did. You are never asked about it; the notice
says how much is being downloaded, and the log says why when it had to be the whole.

Only a copy that installs its own updates does this. One from a package manager is updated by that, and a portable one
by you. A copy for everyone on a Linux machine (`/opt/passenger`) always takes the whole release, because its installer
checks the archive again as root.

## What a release carries for it

For each system (`osx-arm64`, `osx-x64`, `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`), beside the whole package:

- **`Passenger-files-SYSTEM.json`**, the list of the release's files: each one's path, size and SHA-256, its mode on macOS and
  Linux, and on macOS the attributes that are its signature.
- **`Passenger-patch-SYSTEM-from-VERSION`**, one for each earlier version it can be made from.

Both are named in the release's `SHA256SUMS`, like every other file, the whole package too. On Windows its SHA-256 also stands
in Velopack's own feed, `releases.win-x64.json`: unless the two agree, there is no update.

There is always one patch straight from your version, never a chain of several. A stable release has one from each of
the last five stable releases, a preview from the last stable one, and both from the last two previews since then. The
first version that can take a patch is 1.0.0-preview.4. A patch of more than half the whole isn't published. If a release
has none from your version, you get the whole.

The release's workflow makes them (`tools/release-patches.py`) from the packages just built and the earlier ones as they
were published, and makes the release out of each patch once, as your Passenger would, before it is published.

## What happens, step by step

1. Passenger reads the release's `SHA256SUMS` over HTTPS, then downloads the list and the patch. Neither is read before its
   SHA-256 is the one `SHA256SUMS` gives.
2. The list has to be of the very version and system asked for, and every path in it a plain one that stays inside the
   release's folder. Sizes and counts have limits. Links are refused altogether: no release holds one.
3. Passenger checks that the disk has room, before the patch itself is downloaded.
4. It builds the new version in a folder of its own, from your installed files, which it only reads. A file that didn't
   change is copied. One that did is unpacked from the patch over your older one, which has to be exactly as it was
   released: the bytes checked are the bytes used. Each finished file has to have the SHA-256 in the list.
5. Then everything is checked once more, from the disk, by code that knows nothing of patches: each file of the list is
   there with its size, SHA-256, mode and signature, and nothing besides.
6. On macOS the app then goes through the same checks as one from a disk image: its version, its signature, and that it
   is signed by the same team as the one you run.
7. Only now does it get the name under which Passenger looks for an update to install. From here on all is as with a whole
   download: the new version takes the old one's place in one step as Passenger ends. On Windows that step is Velopack's,
   which is given a package made of the checked files.

## When something goes wrong

| What | What you end up with |
|---|---|
| There is no patch from your version | the whole release |
| The patch or the list is damaged, cut short or of another version | the whole release |
| One of your installed files isn't as it was released | the whole release |
| The finished version differs from the list anywhere | the whole release |
| The disk is full | what was begun is removed; if the whole doesn't fit either, no update, and Passenger says so |
| Passenger or the computer stops half-way | the half-built version is never used; the next start begins anew |
| The whole release can't be had either | your version stays, and Passenger says why |

Your installed version is untouched in every one of these. A patch that turned out wrong isn't tried again for that
release; one that only lacked room, or that the disk or the network failed, is. Where one of your installed files isn't as
it was released, no patch can fit, so Passenger doesn't ask for another until an update has put your files right.

## What is trusted

- **`SHA256SUMS`, as GitHub serves it over HTTPS for the release.** The list, the patch and the whole package all hang on it.
  Who could change a release's files on GitHub could change it too.
- **On macOS, also the signature.** The new app has to be signed by the same Apple developer team as the installed one,
  whatever `SHA256SUMS` says.
- **A patch is not trusted.** It can't say where to write or how large a file may become; the list does. And nothing it
  makes is used unless it matches the list.

Patches change nothing about what is trusted: a release made from one has passed every check a whole download passes, and
the comparison with the list besides.

## The patch's format

Eight bytes, `PSGPATCH`; the length of the header in four bytes, the lowest first; the header, as JSON; then the streams
it describes, one after another and nothing behind them. The header names the format (1), the system, the version it is from
and the one it makes, and the files that aren't simply the older release's of the same path: for each its path, the older
file it is made from with that one's size and SHA-256, and the length of its stream. A file without a length is an older
file under another path. Each stream is [Zstandard](https://github.com/facebook/zstd) with the older file as its prefix,
as `zstd --patch-from` makes one, in a window of at most 128 MB. On macOS a last stream holds all signatures, in the
list's order. A Passenger that doesn't know a format takes the whole release, so the format can change.

## Checking it yourself

With .NET's SDK and this repository, unpack two releases and:

```sh
dotnet run --project tools/Passenger.ReleasePatches -- check osx-arm64 Passenger-files-osx-arm64.json /Applications/Passenger.app
dotnet run --project tools/Passenger.ReleasePatches -- prove osx-arm64 OLDVERSION OLD Passenger-files-osx-arm64.json PATCH MADE
```

`check` says whether an app, a `passenger` folder or an unpacked package is the release the list describes. `prove` makes
the newer release from the older one and the patch, as Passenger does.
