# Passenger.AotLinker

Publishes a .NET app with [Native AOT](https://learn.microsoft.com/dotnet/core/deploying/native-aot/) for Windows on a machine without
Visual Studio's C++ tools.

```sh
dotnet add package Passenger.AotLinker --prerelease
dotnet publish -r win-x64
```

With the package in the app's project, `dotnet publish` links with what the package brings, on every machine alike: your own, one that has
Visual Studio, and a build server. A publish for another system, and every build, is left as it is.

**What it brings:** LLVM's linker, import libraries for Windows' own DLLs, and a small start-up library written for Passenger that stands for
Microsoft's static C++ runtime.

**It links** programs and libraries for `win-x64` and `win-arm64`, on Windows, with .NET 10 and later.

**It can't link:**

- C++ of your own that needs Microsoft's C++ library (exceptions, the standard library). C links.
- 32-bit apps (`win-x86`).
- DLLs loaded by the linker's `/DELAYLOAD`.
- The several programs of `IncludeInAggregateExecutable`.

The first is said by name as the app is linked, the others before.

Part of [Passenger](https://passenger-ide.net), an open-source .NET IDE.
