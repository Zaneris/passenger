# Passenger.WindowsForms

Runs a Windows Forms app on macOS and Linux, with its forms, its code and its Windows build as they are.

```xml
<PropertyGroup>
  <EnableWindowsTargeting>true</EnableWindowsTargeting>
</PropertyGroup>
<ItemGroup>
  <PackageReference Include="Passenger.WindowsForms" Version="1.0.0-preview.1" />
</ItemGroup>
```

Add both to the app's own project, not only to a library it references. Then, on any system the .NET SDK runs on:

- `dotnet run` starts the app.
- `dotnet publish -r osx-arm64` (or `osx-x64`) makes `Your App.app`, which a Mac takes for any other app: with its name, its version and its icon, those your project gives the Windows one.
- `dotnet publish -r linux-x64` (or `linux-arm64`) makes a folder with an `install.sh`, which puts the app among a person's own on the desktop, and takes it out again with `--uninstall`.
- `--self-contained` with either makes one for people who have no .NET.
- `-p:PublishSingleFile=true` makes one file of it. .NET lays out what is in it in a folder of the person's at the first start; the app's own files stay beside it, as on Windows.
- `dotnet publish -r win-x64` makes the Windows app it always was: this package adds nothing to it.

Publish for each system on that system where you can, as a job of GitHub Actions does: only a Mac can seal an app for Macs, and Windows doesn't keep which files are programs. An app others download is best signed by you: Apple's `codesign` and `notarytool` take the `.app` as it is, each `.dylib` in it signed first. `-p:PassengerWindowsFormsBundle=false` leaves the files as they are, for a package of your own.

**This is an early preview**, for trying your app and telling us what doesn't work yet:

- It is for .NET 11. An app for another version builds for Windows as before; for macOS and Linux its build says that it can't.
- Not every control and not every function of Windows is there. The build warns where your code calls one it knows to be missing.
- Emoji are blank on macOS.

An app that uses WPF beside Windows Forms is for Windows alone, and its build says so.

Part of [Passenger](https://passenger-ide.net), an open-source .NET IDE. Its own licence is MIT; what it carries of others is named, with their licences, in `THIRD-PARTY-NOTICES.txt` in this package.
