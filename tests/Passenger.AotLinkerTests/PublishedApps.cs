using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

// Each app is published once for all the tests, one test after another: they run the programs, and time none.
[assembly: AssemblyFixture(typeof(Passenger.AotLinkerTests.PublishedApps))]
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Passenger.AotLinkerTests;

/// <summary>The tests' apps, each published once with the package for a .NET and this machine's processor, as a person would: the package named
/// in the project, on a machine that looks to have no Visual Studio.</summary>
public sealed class PublishedApps : IDisposable
{
    /// <summary>The package as packed, a .nupkg; without it nothing is tested.</summary>
    private const string PackageVariable = "PASSENGER_AOT_PACKAGE";

    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(10);

    private readonly ConcurrentDictionary<string, Lazy<string>> made = new(StringComparer.Ordinal);

    private readonly string folder = Directory.CreateTempSubdirectory("aot-linker-").FullName;

    public PublishedApps()
    {
        if (Environment.GetEnvironmentVariable(PackageVariable) is { Length: > 0 } package)
        {
            Feed = Directory.CreateDirectory(Path.Combine(folder, "feed")).FullName;
            File.Copy(package, Path.Combine(Feed, Path.GetFileName(package)));
            Version = Path.GetFileNameWithoutExtension(package)["Passenger.AotLinker.".Length..];
            Tools = Path.Combine(folder, "package", "tools");
            ZipFile.ExtractToDirectory(package, Path.Combine(folder, "package"));
        }
    }

    /// <summary>The .NET versions the package serves.</summary>
    public static string[] Frameworks => ["net10.0", "net11.0"];

    public static string Processor { get; } = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x64";

    public static string Runtime => "win-" + Processor;

    /// <summary>The package's tools, unpacked.</summary>
    public string Tools { get; } = string.Empty;

    private string Feed { get; } = string.Empty;

    private string Version { get; } = string.Empty;

    /// <summary>Skips the test where there is nothing to test.</summary>
    public void Needed()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The package links on Windows alone");
        Assert.SkipWhen(Tools.Length == 0, $"{PackageVariable} names no package");
    }

    /// <summary>The folder an app is published to, its properties added to its project; the test fails where it isn't.</summary>
    /// <param name="instead">Another folder of tools in the package's place, for a test that sees something missing.</param>
    public string Of(string app, string framework, string properties = "", string? instead = null) =>
        made.GetOrAdd($"{app} {framework} {properties} {instead}", _ => new Lazy<string>(() =>
        {
            (string to, Ran ran) = Publish(app, framework, Runtime, properties, instead);
            Assert.True(ran.Code == 0, $"{app} was not published for {framework}:\n{ran.Said}");
            Assert.Contains("Linking with Passenger.AotLinker", ran.Said, StringComparison.Ordinal);
            return to;
        })).Value;

    /// <summary>The same app published with its .NET beside it and compiled as it runs, for what it says then.</summary>
    public string WithoutAot(string app, string framework) => made.GetOrAdd($"{app} {framework} plain", _ => new Lazy<string>(() =>
    {
        (string to, Ran ran) = Publish(app, framework, Runtime, "<PublishAot>false</PublishAot><SelfContained>true</SelfContained>");
        Assert.True(ran.Code == 0 && !ran.Said.Contains("Linking with Passenger.AotLinker", StringComparison.Ordinal), $"{app} was not published plainly for {framework}:\n{ran.Said}");
        return to;
    })).Value;

    /// <summary>What a publish says, whether or not it succeeds.</summary>
    public (string To, Ran Ran) Publish(string app, string framework, string runtime, string properties, string? instead = null)
    {
        string at = Directory.CreateDirectory(Path.Combine(folder, $"{app}-{Guid.NewGuid():N}")).FullName, to = Path.Combine(at, "published");
        foreach (string file in Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "Apps", app)))
        {
            File.Copy(file, Path.Combine(at, Path.GetFileName(file)));
        }
        string? native = Directory.EnumerateFiles(at).Select(Path.GetFileName).FirstOrDefault(f => Path.GetExtension(f) is ".c" or ".cpp");
        if (native is not null)
        {
            Compile(at, native);
        }
        File.WriteAllText(Path.Combine(at, app + ".csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk{(app == "Web" ? ".Web" : "")}">
              <PropertyGroup>
                <OutputType>{(app switch { "Library" => "Library", "Window" => "WinExe", _ => "Exe" })}</OutputType>
                <TargetFramework>{framework}</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
                <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
                <PublishAot>true</PublishAot>
                {(instead is null ? "" : $"<PassengerAotTools>{instead}</PassengerAotTools>")}
                {(app == "Web" ? "<ServerGarbageCollection>true</ServerGarbageCollection><EventSourceSupport>true</EventSourceSupport>" : "")}
                {properties}
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="Passenger.AotLinker" Version="[{Version}]" />
                {(app == "Window" ? """<PackageReference Include="Avalonia.Desktop" Version="12.2.2" /><PackageReference Include="Avalonia.Themes.Fluent" Version="12.2.2" />""" : "")}
                {(native is null ? "" : $"""<DirectPInvoke Include="{Path.GetFileNameWithoutExtension(native)}" /><NativeLibrary Include="$(MSBuildProjectDirectory)\{Path.ChangeExtension(native, ".obj")}" />""")}
              </ItemGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(at, "nuget.config"), $"""
            <configuration>
              <packageSources><add key="packed" value="{Feed}" /></packageSources>
              <config><add key="globalPackagesFolder" value="{Path.Combine(folder, "packages")}" /></config>
            </configuration>
            """);
        // The SDK looks for Visual Studio below this folder, and one that is there would hide that it did.
        Ran ran = Run("dotnet", ["publish", at, "-r", runtime, "-o", to, "-nologo"], at, Limit, ("ProgramFiles(x86)", Path.Combine(folder, "nothing")));
        return (to, ran);
    }

    /// <summary>An app's own C or C++, compiled as a library of anybody's is: with the checks, and without the list of where its handlers go on.</summary>
    private static void Compile(string at, string native)
    {
        string setup = Directory.EnumerateDirectories(@"C:\Program Files\Microsoft Visual Studio", "*").Concat(Directory.EnumerateDirectories(@"C:\Program Files (x86)\Microsoft Visual Studio", "*"))
            .SelectMany(Directory.EnumerateDirectories).Select(e => Path.Combine(e, "VC", "Auxiliary", "Build", "vcvarsall.bat")).LastOrDefault(File.Exists)
            ?? throw new Xunit.Sdk.XunitException("The app holds native code of its own, and this machine has no compiler for it: Visual Studio's C++ tools");
        string batch = Path.Combine(at, "compile.cmd");
        File.WriteAllText(batch, $"@call \"{setup}\" {(Processor == "x64" ? "amd64" : "arm64")} >nul\r\n@cl /nologo /c /O2 /GS /guard:cf /EHsc /Zl /Z7 /W3 {native}\r\n");
        Ran ran = Run("cmd.exe", ["/c", batch], at, Limit);
        Assert.True(ran.Code == 0, $"{native} was not compiled:\n{ran.Said}");
    }

    /// <summary>A program run to its end, with what it wrote.</summary>
    public static Ran Run(string program, string[] arguments, string? at = null, TimeSpan? limit = null, params (string Name, string Value)[] variables)
    {
        ProcessStartInfo start = new(program, arguments)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = at ?? Path.GetTempPath(),
        };
        foreach ((string name, string value) in variables)
        {
            start.Environment[name] = value;
        }
        using Process process = Process.Start(start)!;
        StringBuilder said = new();
        void Hear(object _, DataReceivedEventArgs line)
        {
            lock (said)
            {
                said.AppendLine(line.Data);
            }
        }
        process.OutputDataReceived += Hear;
        process.ErrorDataReceived += Hear;
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        if (!process.WaitForExit(limit ?? TimeSpan.FromMinutes(2)))
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
            return new Ran(null, $"did not end in time:\n{said}");
        }
        process.WaitForExit();
        return new Ran(process.ExitCode, said.ToString());
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception held) when (held is IOException or UnauthorizedAccessException)
        {
            // A library loaded into this process can't be deleted by it; the machine is thrown away.
        }
    }
}

/// <summary>How a program ended (null where it was ended for not doing so itself) and all it wrote.</summary>
public sealed record Ran(int? Code, string Said);
