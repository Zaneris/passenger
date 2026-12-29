# Passenger.WindowsForms

Runs a Windows Forms app on macOS and Linux, with its forms, its code and its Windows build as they are.

```xml
<PropertyGroup>
  <EnableWindowsTargeting>true</EnableWindowsTargeting>
</PropertyGroup>
<ItemGroup>
  <PackageReference Include="Passenger.WindowsForms" Version="1.0.0-preview.6" />
</ItemGroup>
```

Add both to the app's own project, not only to a library it references. Then, on any system the .NET SDK runs on:

- `dotnet run` starts the app.
- `dotnet publish -r osx-arm64` (or `osx-x64`) makes `Your App.app`, which a Mac takes for any other app: with its name, its version and its icon, those your project gives the Windows one.
- `dotnet publish -r linux-x64` (or `linux-arm64`) makes a folder with an `install.sh`, which puts the app among a person's own on the desktop, and takes it out again with `--uninstall`.
- `--self-contained` with either makes one for people who have no .NET.
- `-p:PublishSingleFile=true` makes one file of it. .NET lays out what is in it in a folder of the person's at the first start; the app's own files stay beside it, as on Windows.
- What the app keeps beside itself, its settings, a log or a database, goes on in a folder of the person's where it may not write there, as in a Mac's `Your App.app`, and is there in its next version. One that uses SQL Server LocalDB has a file of SQLite's off Windows. [Where it all lies](https://github.com/Zaneris/passenger/blob/main/docs/windows-forms.md#where-an-app-keeps-its-data).
- `dotnet test` runs the app's tests, their forms on no screen, so a machine with no display runs them too.
- `dotnet publish -r win-x64` makes the Windows app it always was: this package adds nothing to it.

Publish for each system on that system where you can: only a Mac can seal an app for Macs. [The guide](https://github.com/Zaneris/passenger/blob/main/docs/windows-forms.md) has a GitHub Actions workflow that builds, tests and publishes for all three, and how to sign an app for Macs.

**This is an early preview**, for trying your app and telling us what doesn't work yet:

- It is for .NET 10 and .NET 11. An app for .NET 9 or older builds for Windows as before; for macOS and Linux its build says that it has to move to .NET 10 first.
- Not every control and not every function of Windows is there. The build warns where your code calls one it knows to be missing.
- A `WebBrowser` or a `WebView2` shows its pages in the system's own web view: WebKit on a Mac, and on Linux WebKitGTK 4.1, which has to be installed there. Going to pages, scripts, messages both ways, the program's objects, dialogs and pages your app answers for itself (`WebResourceRequested`, `SetVirtualHostNameToFolderMapping`) work with a `WebView2`; `CookieManager`, downloads and printing to PDF don't yet, and the build names each such call. [The guide](https://github.com/Zaneris/passenger/blob/main/docs/windows-forms.md#pages-your-app-answers-for-itself) says what is different about a page your app answers for.
- Chinese, Japanese and Korean are typed in place through the system's input method on Linux; in a grid's cell the first letters still go in raw. On a Mac it hasn't been tried yet.
- GNOME gives the title bar of every dialog a minimize button, a message box's too: it draws those itself and asks no app.
- A form mirrored whole for a language read from the right (`RightToLeftLayout`) is drawn unmirrored ([#3759](https://github.com/Zaneris/passenger/issues/3759)). Controls with `RightToLeft` alone are read from the right.

An app that uses WPF beside Windows Forms is for Windows alone, and its build says so.

Part of [Passenger](https://passenger-ide.net), an open-source .NET IDE. Its own licence is MIT; what it carries of others is named, with their licences, in `THIRD-PARTY-NOTICES.txt` in this package.
