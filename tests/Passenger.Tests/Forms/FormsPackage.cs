using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Xml.Linq;
using Passenger.Core;
using Passenger.Text;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Forms;

/// <summary>The package Passenger.WindowsForms as this build makes it, for a test's app to restore from a folder.</summary>
internal static class FormsPackage
{
    public const string Id = "Passenger.WindowsForms";

    /// <summary>The newest .NET whose Windows Forms the package has (#3537), which these tests run on.</summary>
    public static string Framework => $"net{Environment.Version.Major}.0-windows";

    /// <summary>The oldest.</summary>
    public const string Oldest = "net10.0-windows";

    private static string Configuration => Path.GetFileName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory));

    /// <summary>This machine's system as the package names it.</summary>
    public static string Machine => $"{(OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux")}-{RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant()}";

    /// <summary>Packs what this build has made, into a folder below the test's that stands for a package source, and has the test's own restores take the package from there into a cache of their
    /// own, and all else from the run's; the version it has. With <paramref name="everySystem"/> an app is built for the others too, as with the published one: empty files stand
    /// for their libraries, which nothing here runs.</summary>
    public static async Task<string> PackAsync(string folder, bool everySystem = false)
    {
        string entries = Path.Combine(folder, "entries");
        foreach (string other in everySystem ? new[] { "osx-arm64", "osx-x64", "linux-x64", "linux-arm64" }.Where(system => system != Machine) : [])
        {
            Directory.CreateDirectory(Path.Combine(entries, other));
            File.WriteAllBytes(Path.Combine(entries, other, other.StartsWith("osx", StringComparison.Ordinal) ? "libpassenger_win32.dylib" : "libpassenger_win32.so"), []);
        }
        string feed = Path.Combine(folder, "feed"), project = Path.Combine(Debuggees.Root, "src", "Passenger.FormsPackage", "Passenger.FormsPackage.csproj");
        Directory.CreateDirectory(feed);
        ChildResult packed = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["pack", project, "-nologo", "--no-build", "-c", Configuration, "-o", feed, "-p:ContinuousIntegrationBuild=true", $"-p:GatheredIn={Path.Combine(folder, "gathered")}/", $"-p:NuspecOutputPath={Path.Combine(folder, "gathered")}/", $"-p:EntriesFor={(OperatingSystem.IsWindows() ? string.Empty : Machine)}", .. everySystem ? new[] { $"-p:EntriesFolder={entries}" } : []], folder), cancel: TestContext.Current.CancellationToken);
        Assert.True(packed.ExitCode == 0, packed.Output + packed.Error);
        File.WriteAllText(Path.Combine(folder, "nuget.config"), $"""
            <configuration>
              <packageSources><clear /><add key="feed" value="{XmlEntities.Encode(feed, '"')}" /></packageSources>
              <fallbackPackageFolders><clear /><add key="kept" value="{XmlEntities.Encode(TestRun.Packages, '"')}" /></fallbackPackageFolders>
              <config><add key="globalPackagesFolder" value="{XmlEntities.Encode(Path.Combine(folder, "cache"), '"')}" /></config>
            </configuration>
            """);
        return Path.GetFileNameWithoutExtension(Assert.Single(Directory.GetFiles(feed, "*.nupkg")))[(Id.Length + 1)..];
    }

    /// <summary>What a build or a publish of a project for Windows makes: each file and the sum of what is in it, for two ways of it in the same folder, whose path the symbols hold.</summary>
    public static async Task<IReadOnlyList<string>> WindowsFilesAsync(string app, string[] asked)
    {
        foreach (string made in (string[])["bin", "obj"])
        {
            if (Directory.Exists(Path.Combine(app, made)))
            {
                Directory.Delete(Path.Combine(app, made), recursive: true);
            }
        }
        ChildResult ran = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand([asked[0], app, "-nologo", .. asked[1..]], app), cancel: TestContext.Current.CancellationToken);
        Assert.True(ran.ExitCode == 0, ran.Output + ran.Error);
        string bin = Path.Combine(app, "bin");
        return [.. Directory.EnumerateFiles(bin, "*", SearchOption.AllDirectories).Select(file => $"{PathNames.Relative(file, bin)} {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)))}").Order(StringComparer.Ordinal)];
    }

    /// <summary>A reference to a package at the repository's own version, whose restore has it already.</summary>
    public static string Of(string package) => $"<PackageReference Include=\"{package}\" Version=\"{XDocument.Load(Path.Combine(Debuggees.Root, "Directory.Packages.props")).Descendants("PackageVersion")
        .Single(each => each.Attribute("Include")?.Value == package).Attribute("Version")!.Value}\" />";

    public static string Project(string version, string framework, string property, string items) => $"""
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <OutputType>WinExe</OutputType>
            <TargetFramework>{framework}</TargetFramework>
            <UseWindowsForms>true</UseWindowsForms>
            <EnableWindowsTargeting>true</EnableWindowsTargeting>
            <ImplicitUsings>enable</ImplicitUsings>
            {property}
          </PropertyGroup>
          <ItemGroup>
            <PackageReference Include="{Id}" Version="{version}" Condition="'$(Without)' != 'true'" />
            {items}
          </ItemGroup>
        </Project>
        """;
}
