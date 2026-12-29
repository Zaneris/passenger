# Passenger.AotLinker

Publishes a .NET app with [Native AOT](https://learn.microsoft.com/dotnet/core/deploying/native-aot/) for Windows on a machine without
Visual Studio's C++ tools.

```sh
dotnet add package Passenger.AotLinker --version 1.0.0-preview.1
dotnet publish -r win-x64
```

With the package in the app's project, `dotnet publish` links with what the package brings, on every machine alike: your own, one that has
Visual Studio, and a build server. A publish for another system, and every build, is left as it is.

**What it brings:** LLVM's linker, import libraries for Windows' own DLLs, and a small start-up library written for Passenger that stands for
Microsoft's static C++ runtime.

**It links** programs and libraries for `win-x64` and `win-arm64`, on Windows, with .NET 10 and later.

**The app it links** needs of Windows what .NET itself needs, and no C++ runtime installed beside it.

**This is an early preview**, for trying your app and telling us what doesn't work yet
[on GitHub](https://github.com/Zaneris/passenger/issues):

- an app that links with Visual Studio's tools and not with this package, with what the publish says
- an app that starts or runs differently from the one Visual Studio's tools link, with the Windows it runs on
- a virus scanner that takes the app for something it isn't, and which one

It is tested on Windows Server 2022 and 2025 and on Windows 11 on Arm: programs, libraries, a web API and an Avalonia app, and that Windows'
protections (stack checks, control flow guard, shadow stacks) stop what they should.

**It can't link:**

- C++ of your own that needs Microsoft's C++ library (exceptions, the standard library). C links.
- 32-bit apps (`win-x86`).
- DLLs loaded by the linker's `/DELAYLOAD`.
- The several programs of `IncludeInAggregateExecutable`.

The first is said by name as the app is linked, the others before.

Part of [Passenger](https://passenger-ide.net), an open-source .NET IDE. Its own licence is MIT; LLVM's and AotAnywhere's are in this package's
`licenses` folder.
