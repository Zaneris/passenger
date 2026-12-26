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
- `dotnet publish -r osx-arm64` (`osx-x64`, `linux-x64`, `linux-arm64`) makes it for another system, with `--self-contained` for one without .NET.
- `-p:PublishSingleFile=true` makes one file of it. .NET lays out what is in it in a folder of the person's at the first start; the app's own files stay beside it, as on Windows.
- `dotnet publish -r win-x64` makes the Windows app it always was: this package adds nothing to it.

**This is an early preview**, for trying your app and telling us what doesn't work yet:

- It is for .NET 11. An app for another version builds for Windows as before; for macOS and Linux its build says that it can't.
- Not every control and not every function of Windows is there. The build warns where your code calls one it knows to be missing.
- Emoji are blank on macOS.

An app that uses WPF beside Windows Forms is for Windows alone, and its build says so.

Part of [Passenger](https://passenger-ide.net), an open-source .NET IDE. Its own licence is MIT; what it carries of others is named, with their licences, in `THIRD-PARTY-NOTICES.txt` in this package.
