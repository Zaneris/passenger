using System.Buffers.Binary;
using System.Reflection.PortableExecutable;
using System.Runtime.Versioning;
using Microsoft.Win32;
using Passenger.Core;

namespace Passenger.App.Run;

/// <summary>A program built for 32-bit x86 (PlatformTarget x86, which a win-x86 runtime identifier implies), as Windows runs
/// it: by its apphost, or the x86 dotnet where it has none, on the x86 .NET installation, which Windows keeps apart from its
/// 64-bit one, found where an x86 apphost finds it. A 64-bit .NET cannot load its assembly, and .NET runs it only on Windows.</summary>
public static class X86Programs
{
    /// <summary>The shared framework every program runs on, and two whose installers are others: the desktop runtime's
    /// carries the first, ASP.NET Core's does not.</summary>
    internal const string NetCore = "Microsoft.NETCore.App";
    internal const string AspNetCore = "Microsoft.AspNetCore.App";

    /// <summary>The key, in the registry's 32-bit view, under which .NET's installer for each processor writes its InstallLocation.</summary>
    private const string RegisteredKey = @"SOFTWARE\dotnet\Setup\InstalledVersions\";

    /// <summary>Whether a project's evaluation builds a program that runs as a 32-bit x86 process: its PlatformTarget x86.</summary>
    public static bool Builds(IReadOnlyDictionary<string, string> properties) =>
        string.Equals(properties.GetValueOrDefault(MSBuildNames.PlatformTarget), AppHosts.X86, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a built assembly loads only into a 32-bit x86 process, by its header: one built for x86 requires 32
    /// bits, where one built for AnyCPU preferring 32 bits requires and prefers them, and is no x86 build
    /// (<see cref="TakePreferenceOff(string)"/>). False for a file that is no assembly or could not be read.</summary>
    public static bool Requires(Stream assembly)
    {
        try
        {
            using PEReader read = new(assembly, PEStreamOptions.LeaveOpen);
            return read.PEHeaders.CorHeader is { } header && (header.Flags & (CorFlags.Requires32Bit | CorFlags.Prefers32Bit)) == CorFlags.Requires32Bit;
        }
        catch (BadImageFormatException)
        {
            return false;
        }
    }

    /// <summary>Has a copy of a build's programs say no preference for 32 bits, as an older .NET Framework project's do unless it says
    /// otherwise: Windows maps no such file into a 64-bit process of modern .NET's, whatever else is in it.</summary>
    public static void TakePreferenceOff(string copy)
    {
        foreach (string program in Directory.EnumerateFiles(copy, "*.exe"))
        {
            using FileStream file = new(program, FileMode.Open, FileAccess.ReadWrite);
            TakePreferenceOff(file);
        }
    }

    /// <summary><see cref="TakePreferenceOff(string)"/> of one program; what is no assembly is left as it is.</summary>
    public static void TakePreferenceOff(Stream program)
    {
        const int FlagsInHeader = 16;
        const CorFlags Preference = CorFlags.Requires32Bit | CorFlags.Prefers32Bit;
        long at;
        CorFlags flags;
        try
        {
            using PEReader read = new(program, PEStreamOptions.LeaveOpen);
            if (read.PEHeaders.CorHeader is not { } header || (header.Flags & Preference) != Preference)
            {
                return;
            }
            (at, flags) = (read.PEHeaders.CorHeaderStartOffset + FlagsInHeader, header.Flags & ~Preference);
        }
        catch (BadImageFormatException)
        {
            return;
        }
        Span<byte> written = stackalloc byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(written, (int)flags);
        program.Position = at;
        program.Write(written);
    }

    /// <summary><see cref="Requires(Stream)"/> of a built assembly's file; false where it could not be read.</summary>
    public static bool Requires(string assembly)
    {
        try
        {
            using FileStream file = File.OpenRead(assembly);
            return Requires(file);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The x86 .NET installation this machine's x86 apphost takes its runtime from, by a program's own variables
    /// (<paramref name="given"/>, its configuration's) over the IDE's (<see cref="Root(IReadOnlyDictionary{string,string},Func{string,string?},Func{string?},string)"/>).</summary>
    [SupportedOSPlatform("windows")]
    public static string Root(IReadOnlyDictionary<string, string> given) =>
        Root(given, Environment.GetEnvironmentVariable, () => Registered(AppHosts.X86), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));

    /// <summary>The x86 .NET installation an x86 apphost takes its runtime from: the folder the variable it reads first
    /// names, DOTNET_ROOT_X86, then DOTNET_ROOT(x86), each the program's own (<paramref name="given"/>) over the IDE's
    /// (<paramref name="inherited"/>), then the program's own DOTNET_ROOT (the IDE's names its 64-bit .NET); else the one
    /// <paramref name="registered"/> for x86, else dotnet in <paramref name="programFilesX86"/>.</summary>
    public static string Root(IReadOnlyDictionary<string, string> given, Func<string, string?> inherited, Func<string?> registered, string programFilesX86) =>
        Named([RuntimeVariables.RootFor(AppHosts.X86), RuntimeVariables.RootX86], given, inherited)
        ?? (registered() is { Length: > 0 } location ? location : Path.Combine(programFilesX86, "dotnet"));

    /// <summary>The installation the variables an apphost of another processor reads first name, in their order, each the
    /// program's own (<paramref name="given"/>) over the IDE's, then the program's own DOTNET_ROOT; null where none does.</summary>
    internal static string? Named(IReadOnlyList<string> variables, IReadOnlyDictionary<string, string> given, Func<string, string?> inherited)
    {
        foreach (string variable in variables)
        {
            if ((Given(variable) ?? inherited(variable)) is { Length: > 0 } named)
            {
                return named;
            }
        }
        return Given(RuntimeVariables.Root);

        string? Given(string variable) => given.FirstOrDefault(v => v.Key.Equals(variable, StringComparison.OrdinalIgnoreCase)).Value is { Length: > 0 } value ? value : null;
    }

    /// <summary>The InstallLocation .NET's installer for a processor registered, which an apphost of its reads; null for none.</summary>
    [SupportedOSPlatform("windows")]
    internal static string? Registered(string processor)
    {
        try
        {
            using RegistryKey machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
            using RegistryKey? installed = machine.OpenSubKey(RegisteredKey + processor);
            return installed?.GetValue("InstallLocation") as string;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }

    /// <summary>What the .NET in <paramref name="root"/>, the x86 one or another processor's, lacks to run the built <paramref name="assembly"/>: the shared
    /// frameworks its runtime configuration names that the installation has no version of to serve, each by the installer
    /// that brings it (<see cref="Installers"/>); none where it has them all, the build carries its runtime, or its
    /// configuration does not read. Its roll-forward is the program's own variable's (<paramref name="environment"/>), else
    /// the IDE's, else its configuration's.</summary>
    public static IReadOnlyList<(string Installer, string Version)> Lacking(string root, string assembly, IReadOnlyDictionary<string, string> environment)
    {
        if (RuntimeConfig.Read(assembly) is not { SelfContained: false } config)
        {
            return [];
        }
        return Installers(DotnetInstallation.Lacking(config, name => DotnetInstallation.Framework(root, name), DotnetInstallation.RollForward(config, environment)));
    }

    /// <summary>What a person installs for frameworks lacking, as .NET's downloads name each, with its major and minor
    /// version (".NET Desktop Runtime 8.0"): the desktop runtime alone where it lacks too, as it carries .NET's own.</summary>
    public static IReadOnlyList<(string Installer, string Version)> Installers(IReadOnlyList<(string Name, string Version)> lacking)
    {
        bool desktop = lacking.Any(f => FrameworkNames.IsWindowsDesktop(f.Name));
        return [.. lacking
            .Where(f => !(desktop && f.Name.Equals(NetCore, StringComparison.OrdinalIgnoreCase)))
            .Select(f => (Installer: f.Name switch
            {
                _ when FrameworkNames.IsWindowsDesktop(f.Name) => ".NET Desktop Runtime",
                _ when f.Name.Equals(AspNetCore, StringComparison.OrdinalIgnoreCase) => "ASP.NET Core Runtime",
                _ when f.Name.Equals(NetCore, StringComparison.OrdinalIgnoreCase) => ".NET Runtime",
                _ => f.Name,
            }, Version: string.Join('.', f.Version.Split('.', '-').Take(2))))];
    }
}
