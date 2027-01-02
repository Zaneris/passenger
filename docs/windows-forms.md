# Windows Forms apps on macOS and Linux

A Windows Forms app runs on macOS and Linux with one NuGet package, [Passenger.WindowsForms](https://www.nuget.org/packages/Passenger.WindowsForms):
its forms, its code and its Windows build stay as they are. The .NET SDK builds, runs, tests and publishes it, with or without Passenger.

```xml
<PropertyGroup>
  <EnableWindowsTargeting>true</EnableWindowsTargeting>
</PropertyGroup>
<ItemGroup>
  <PackageReference Include="Passenger.WindowsForms" Version="1.0.0-preview.12" />
</ItemGroup>
```

It is for apps of .NET 10 and .NET 11. One for .NET 9 or older moves to .NET 10 first (`TargetFramework`); until then it builds for Windows as before. Passenger's
command below moves it, with its tests and with what Windows Forms has asked of a control's properties since .NET 9.

Both go in the app's own project; its libraries need only `EnableWindowsTargeting`, which a `Directory.Build.props` can say for all.

In Passenger, **Tools › Run Windows Forms Apps on macOS and Linux…** does it for a whole solution. It looks first and writes nothing: each project shows what would
change in it, with its diff, and each place in the code that works only on Windows is listed with its line. What you agree to is one step, which one Undo takes back; the
places stay in Problems until you have seen to them.

## What a publish makes

| `dotnet publish` with | makes |
| --- | --- |
| `-r win-x64` | the Windows app, the very files it is without the package |
| `-r osx-arm64`, `-r osx-x64` | `Your App.app` |
| `-r linux-x64`, `-r linux-arm64` | a folder with the app, its icon, a desktop entry and `install.sh` |
| `-p:PublishSingleFile=true` | one file, and beside it what the app itself keeps there |

`--self-contained` makes one for people who have no .NET. Without it the app needs the .NET it is made for: .NET 11 alone doesn't run an app for .NET 10, unless its project
has `<RollForward>Major</RollForward>`. Somebody who lacks it is told so by Windows, and on Linux where the app is opened from the menu; on a Mac they see nothing happen.

The name people see is the project's `AssemblyTitle`, with its version, company and copyright; the icon is its `ApplicationIcon`. What the systems tell the app
from others by is made of the company and the assembly's name, or is the project's `ApplicationId`: keep it as it is once people have the app.

On Linux, `./install.sh` puts the app in the person's own menu from wherever its folder lies, and `./install.sh --uninstall` takes it out. No rights are needed, and
nothing is copied: a folder that moved is told of by running it again.

`-p:PassengerWindowsFormsBundle=false` leaves the files as the SDK lays them, for a package of your own.

## Where an app keeps its data

Many an app keeps its settings, a log or its database beside itself. It goes on doing so, with nothing in it changed:

| The app lies | What it keeps beside itself lies |
| --- | --- |
| in the build's output folder | beside it, as on Windows |
| in a folder on Linux the person may write to | beside it, as on Windows. A new version is unpacked over the old one: that brings back each file you publish, and leaves alone what the app made |
| in `Your App.app` on a Mac, or in a folder the person may not write to | in a folder of the person's, which the app takes for its own |

That folder is `Beside the app`, in `~/Library/Application Support/<assembly name>` on a Mac and `~/.local/share/<assembly name>` on Linux. The files you publish beside the
app are copied into it once for each version, and the app is told that folder wherever it asks for its own: `Application.StartupPath`, `Application.ExecutablePath`,
`AppContext.BaseDirectory`, `Assembly.Location`, `|DataDirectory|`, `App.config`, and a file it names without a folder. So nothing breaks the seal of a Mac's app, and a new
version put in the old one's place has all that the person entered:

- What the app changed stays as it is, and what it left alone is the new version's. Where both have changed a file, the app's stays, and its log says where the new one lies.
- What the app made stays, and what it deleted stays deleted.
- A second copy of the app beside the first, such as your own publish beside the installed one, has a folder of its own: `Beside the app 2`. One that was moved keeps its
  folder. Two different apps are told apart by `ApplicationId`, or else by their company and assembly name, in whatever script, so give an app one of the two.

What the app says of this, its folder among it, is in the terminal it is started from; started otherwise, it is in `passenger-forms.log` in the same folder of the person's.

### SQL Server LocalDB

An app that keeps its data in LocalDB uses LocalDB on Windows, and a file of SQLite's on macOS and Linux, through the same code, connection string and typed data sets.

| Its connection string | on macOS and Linux its data lies |
| --- | --- |
| attaches a file (`AttachDbFilename=\|DataDirectory\|\shop.mdf`) | beside that file, as `shop.mdf.db` |
| attaches a file by a folder of your own machine (`C:\Users\Ann\shop.mdf`) | the same, beside the `shop.mdf` that lies beside the app |
| names a database alone (`Initial Catalog=Shop`) | in `~/Library/Application Support/Passenger.WindowsForms/Databases` or `~/.local/share/Passenger.WindowsForms/Databases`, one place for all of a person's apps, as LocalDB has it |

An `.mdf` file SQL Server made is only read: put it in the project with *Copy to Output Directory*, and what is in it is brought over at the first start.

## What works only on Windows

Code that only Windows can run stays in the app and works there as before. A build for macOS or Linux names each such place with its line (warnings PWF1001 to PWF1401), and
an editor offers a change for most: run it on Windows only, with another way elsewhere, or turn its button off there. A timer turned off that
way still runs once the app starts it later. Code already guarded by `OperatingSystem.IsWindows()`, or marked `[SupportedOSPlatform("windows")]`, isn't named. A call that is made all the same fails with an exception that says which it was, and the app goes on.

| What an app uses | On macOS and Linux |
| --- | --- |
| Office, or another program through COM | isn't there. A project that references one by `COMReference` is built on Windows, by Passenger or Visual Studio; with `dotnet build` alone, and on macOS and Linux, once it references the `Interop` assembly instead (PWF1004) |
| an ActiveX control on a form (a class derived from `AxHost`, as `aximp` and the designer write them) | isn't there, and its place on the form says which one is missing. The form opens, and the rest of it works. What the app calls of the control throws `AxHost.InvalidActiveXStateException`, and its events never come. A method of yours that catches the `COMException` as the control is made gets it, as on Windows, and shows what it likes instead. To ask beforehand: `Type.GetTypeFromProgID("WMPlayer.OCX") is null`, or `!OperatingSystem.IsWindows()` |
| a DLL its vendor made for Windows | isn't loaded: bring the vendor's build for macOS and Linux with the app, where there is one. The functions of Windows' own that apps call by hand are mostly answered, and the build names those that aren't |
| WPF beside Windows Forms (`UseWPF`, `ElementHost`) | the app is built for Windows alone (PWF0006) |
| an Access or an Excel file through OLE DB | isn't opened. SQL Server LocalDB and other databases work |
| Windows' voices (`System.Speech`), making a WMF or EMF picture, writing to the event log, Windows services | isn't there |
| keys it sends (`SendKeys`), a picture of the screen (`Graphics.CopyFromScreen`), which keys are held (`GetAsyncKeyState`) | reach its own windows alone. Keys sent to another program are let go, and a key held in one reads as up. Other programs' windows are in the picture on a plain X desktop; on a Mac and under Wayland they aren't |
| one of Windows' own programs by its name (`cmd.exe`, `regedit`) | isn't started. A folder, a document and a web address open with the system's own programs |
| `WebBrowser` | shows pages with the system's web view, and the app reads, changes and calls them as before. Pages made for Internet Explorer alone (VBScript, ActiveX) don't work; its print and save dialogs, and a page's frames, aren't there |
| `WebView2` | works for pages, scripts, messages and [pages your app answers for itself](#pages-your-app-answers-for-itself). Its `CookieManager`, downloads, printing, the developer tools and the events of a page's frames aren't there |
| a serial port by Windows' name (`COM3`) | has another name, such as `/dev/ttyUSB0`: offer what `SerialPort.GetPortNames()` lists |
| a SQL Server on another machine, with the Windows account | takes a Kerberos ticket of that account's domain. With a SQL Server user and password it works as it is |

An app built for x86 alone (`PlatformTarget`) needs no change, unless it is so for a DLL of its vendor's. On Linux, both web controls need WebKitGTK 4.1 on the person's machine
(`libwebkit2gtk-4.1-0` on Ubuntu and Debian); where it is missing, the control says so in its place.

## Shortcuts

On a Mac, a Ctrl shortcut of the app's is pressed with Command, and its menus show it so: `Ctrl+Shift+S` stands there as ⇧⌘S. Ctrl+Tab and Ctrl+F6 stay with Control. Text
you give yourself (`ShortcutKeyDisplayString`) stands as you wrote it, and `KeysConverter` answers your code as on Windows. On Linux nothing changes.

macOS keeps some keys for itself, ⇧⌘3 for one, so a Ctrl+Shift+3 never reaches the app there. An Alt shortcut goes by Option, but where a person writes in a text box, Option
with a letter types a sign, as in every Mac app.

## Quitting

On a Mac, Quit in the app's menu or the Dock, and Command with Q, ask the app's windows to close one after another, as their own close buttons do
(`CloseReason.UserClosing`), and the first that stays keeps the app. Where the app has a Ctrl+Q of its own, Command with Q is that. When the person signs out, or the
app is told to end by `SIGTERM`, on macOS and Linux, all its windows are asked as at the end of a Windows session (`CloseReason.WindowsShutDown`), and one that refuses
keeps the app. What your `Main` does after `Application.Run`, as saving settings, is done in each case: it has 30 seconds, after which the app is ended.

An app started by `dotnet` stands in a Mac's Dock as "dotnet"; a published one is an app of its own. Its picture there is your project's `ApplicationIcon` either way, or
macOS' picture for any app where the project names none.

## Tests

`dotnet test` runs a test project of the app on every system. Off Windows its forms are made, shown, clicked and drawn as in the app, but on no screen, so a machine
with no display runs them too (`-p:PassengerWindowsFormsSeen=true` shows them). MSTest, NUnit and xunit find it by themselves, and
NUnit's tests marked `[Apartment(ApartmentState.STA)]` run too, which NUnit alone would skip there.

## GitHub Actions

Builds, tests and publishes the app for the three systems, each on its own. Put it in `.github/workflows/build.yml`, with your app's project in place of
`App/App.csproj`, and `10.0.x` in place of `11.0.x` where the app is for .NET 10:

```yaml
name: Build
on: [push, pull_request]
permissions:
  contents: read
jobs:
  build:
    strategy:
      fail-fast: false
      matrix:
        include:
          - { os: windows-latest, for: win-x64 }
          - { os: ubuntu-latest, for: linux-x64 }
          - { os: macos-latest, for: osx-arm64 }
    runs-on: ${{ matrix.os }}
    steps:
      - uses: actions/checkout@v7
      - uses: actions/setup-dotnet@v6
        with:
          dotnet-version: 11.0.x
      - run: dotnet test
      - run: dotnet publish App/App.csproj -c Release -r ${{ matrix.for }} --self-contained -o out
      # A zip made by upload-artifact forgets which files are programs; a .tar.gz doesn't.
      - run: tar -czf App-${{ matrix.for }}.tar.gz -C out .
      - uses: actions/upload-artifact@v7
        with:
          name: App-${{ matrix.for }}
          path: App-${{ matrix.for }}.tar.gz
```

It has run so, word for word, on GitHub's Windows, Ubuntu and macOS machines, with an app, its library and its tests.

An app for Macs is best made on a Mac, as only a Mac seals it: one that isn't sealed is called damaged by the Mac that downloads it. Made on Windows, an app for
Macs or Linux has also lost which of its files are programs.

## Signing for Macs

As published, the app is sealed by nobody's name. A Mac that downloaded it opens it only once the person agrees to that in System Settings. With a Developer ID of your
own it opens as any other; `App.app` below is yours, and `entitlements.plist` says what .NET needs:

```xml
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>com.apple.security.cs.allow-jit</key><true/>
  <key>com.apple.security.cs.disable-library-validation</key><true/>
</dict>
</plist>
```

```sh
sign() { codesign --force --options runtime --timestamp --sign "Developer ID Application: You (TEAM)" "$@"; }
find App.app -name '*.dylib' | while read -r library; do sign "$library"; done
find App.app -name createdump | while read -r program; do sign "$program"; done
sign --entitlements entitlements.plist App.app
ditto -c -k --keepParent App.app App.zip
xcrun notarytool submit App.zip --keychain-profile PROFILE --wait
xcrun stapler staple App.app
```

## Keys for the whole desktop

`RegisterHotKey` works as on Windows on a Mac and in an X11 session: your app hears of the key whichever program is in front.
On a Mac it is the key that the keyboard layout in use as your app asks has the letter or the digit on; one the person changes to later isn't followed until the app asks again.
In an X11 session a key that locks (Caps Lock, Num Lock), and one that the keyboard doesn't have, reaches it only while one of its windows is in front.

A Wayland desktop, as Ubuntu's is, gives such keys only once the person agrees. It asks them in a dialog of its own, once for all the keys your app has asked for as it
starts, and they may choose others there; `WM_HOTKEY` still comes with your own id and key. Until they agree, and after a no, the keys reach your app while one of its
windows is in front.

- `RegisterHotKey` answers yes at once, as it can't wait for a person.
- The desktop asks only for an app among the person's own, so `install.sh` has to have run. One that runs from a build or an unpacked folder has its keys in front alone.
- A yes holds for the next starts. So does a no: the person is asked again once your app wants other keys, or once `install.sh` has run again.
- Another key than before brings the dialog again, with all of them. So does one that your app let go of and asks for again, while it kept others.

## Pages your app answers for itself

A `WebView2` that shows pages of the app's own, from a folder (`SetVirtualHostNameToFolderMapping`) or by answering each request (`WebResourceRequested`), does so on
macOS and Linux too. Your code sees the same addresses as on Windows, and so do `fetch`, `XMLHttpRequest` and `EventSource` in the page, relative or in full. The system's
web views let no app answer for https itself, though, so there such a page has the scheme `passenger-https`. What is different by that:

- `location`, `document.baseURI` and an element's `src` or `href` read back show that scheme.
- An element that names the page's own files in full (`<img src="https://app.example/a.png">`) gets what the web has there. Write `/a.png`.
- On Linux, a link pressed inside a frame opens in the whole page and not in the frame, where it leads to an address your app answers for.
- What a page from the web itself asks for isn't told to your app: only the pages it answers for are, and what they ask for.

Where a page is (`Source`, and that of a message) your app is told by the system's web view and never by the page, as on Windows. On Linux the web view doesn't say
which frame opens a dialog: while the page has a frame of another site, `ScriptDialogOpening` gives an empty `Uri`.

Cookies and `localStorage` work, and are still there when the app next starts: your app has the cookies in `Cookie` with each request, and sets them with `Set-Cookie`.
It counts as a secure page on both systems, so `crypto.subtle` is there. The build says where your code shows such a page (`PWF1102`); once you have seen to it, a
`NoWarn` for that id ends it.

Texts, numbers, lists and objects that `ExecuteScriptAsync` gives your app of any page come as on Windows. One with a function in it doesn't on macOS: a list comes back as
`{}`, and before macOS 27 an object does too. Have the script give `JSON.stringify(…)` of it, and the other values come.

## A project that names a build for Windows

A project that names a system of Windows' itself (`RuntimeIdentifier` win-x64) keeps it. Passenger runs such an app built for the system it is on; with the SDK alone,
name yours: `dotnet run -r osx-arm64`, and `dotnet publish -r` as for any app. One for a processor alone (`PlatformTarget` x86) needs nothing.

## Edits while it runs

Passenger's Hot Reload applies an edit to the running app, and what the edited code calls goes to the package as it does in a build. `dotnet watch` applies its edits
past the package: an edited method calls Windows itself until the next build, which Ctrl+R there makes, and the app says so as it starts.
