using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>What the container tests run in a container: a .NET 10 console program built here in Debug and copied into an
/// image of .NET's runtime, labelled as the run's, and Passenger's container tools published where a dev build finds them
/// (artifacts/container-tools), as <c>just container-tools</c> makes them: some seconds when they are up to date. Made by
/// the container classes' fixtures, which await each.</summary>
internal static class ContainerPrograms
{
    /// <summary>The engine's processor, as .NET names it (x64, arm64): Podman's own docker has no server apart in its version,
    /// and words it in its info.</summary>
    public static async Task<string> ProcessorAsync() =>
        (await Docker.SaidAsync("version", "--format", "{{.Server.Arch}}") ?? await Docker.SaidAsync("info", "--format", "{{.Host.Arch}}")) == "arm64" ? "arm64" : "x64";

    /// <summary>Each system's publish, once a run: a second, as another test's IDE copies the tools into a container, would
    /// rewrite them under it, and the IDE would then look for them elsewhere (a download from the run's dead address).</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<Task<ChildResult>>> Published = new(StringComparer.Ordinal);

    /// <summary>Publishes the tools for a system into artifacts/container-tools, as tools/container-tools.sh does, once a run,
    /// and one run of the checkout at a time (<see cref="Publishing"/>): another's, beside it, finds them up to date and
    /// writes nothing under a container that is reading them.</summary>
    public static async Task PublishAsync(string rid)
    {
        string tools = Path.Combine(Debugging.Helpers.Debuggees.Root, "artifacts", "container-tools");
        string output = Path.Combine(tools, rid);
        ChildResult published = await Published.GetOrAdd(rid, _ => new Lazy<Task<ChildResult>>(() => Waiting.Apart(async () =>
        {
            using FileStream held = await PublishingAsync(tools);
            string? runCache = Environment.GetEnvironmentVariable("PASSENGER_TEST_RESTORE_CACHE");
            string? stamp = string.IsNullOrEmpty(runCache) ? null : Path.Combine(runCache, $"container-tools-{rid}.done");
            if (stamp is not null && File.Exists(stamp) && File.Exists(Path.Combine(output, "passenger-tools")))
            {
                return new ChildResult(0, string.Empty, string.Empty);
            }
            // The person's checkout, as the recipe publishes: their NuGet settings, and an artifacts root apart from their build's.
            ChildResult result = await Dotnet(["publish", Path.Combine(Debugging.Helpers.Debuggees.Root, "src", "Passenger.ContainerTools"),
                "-c", "Release", "-r", rid, "--self-contained", "--artifacts-path", Path.Combine(tools, "build"), "-o", output, "-nologo", "-v:q"],
                Debugging.Helpers.Debuggees.Root, persons: true);
            if (result.Succeeded && stamp is not null)
            {
                Directory.CreateDirectory(runCache!);
                File.WriteAllText(stamp, rid);
            }
            return result;
        }), LazyThreadSafetyMode.ExecutionAndPublication)).Value;
        Assert.True(published.Succeeded, $"Passenger's container tools for {rid} did not publish: {published.Output}{published.Error}");
    }

    /// <summary>The checkout's lock on publishing the tools, held open by one process at a time (the system lets it go with
    /// a process that ends without letting go), waited for while another test run of the checkout publishes.</summary>
    private static async Task<FileStream> PublishingAsync(string tools)
    {
        Directory.CreateDirectory(tools);
        string path = Path.Combine(tools, ".publishing");
        FileStream? held = null;
        Assert.True(await Waiting.UntilAsync(() => (held = Open()) is not null, TimeSpan.FromMinutes(10), every: TimeSpan.FromMilliseconds(250)),
            $"Another test run of this checkout held {path} for 10 minutes, publishing Passenger's container tools");
        return held!;

        FileStream? Open()
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException)
            {
                return null;
            }
        }
    }

    /// <summary>Serializes concurrent in-process builds of the same mapped cache entry.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, SemaphoreSlim> BuildGates = new(StringComparer.Ordinal);

    /// <summary>A program's project in <paramref name="folder"/>, built in Debug into <paramref name="output"/>, its paths
    /// mapped to <paramref name="mapped"/> (the PDB naming them so) when given. Mapped builds share an atomic output cache
    /// under <c>PASSENGER_TEST_RESTORE_CACHE/container-builds</c>.</summary>
    public static async Task BuildAsync(string folder, string project, string program, string output, string? mapped = null)
    {
        Directory.CreateDirectory(folder);
        string projectName = Path.GetFileName(folder);
        string projectFile = Path.Combine(folder, projectName + ".csproj");
        File.WriteAllText(projectFile, project);
        File.WriteAllText(Path.Combine(folder, "Program.cs"), program);
        if (mapped is not null)
        {
            string key = await BuildCacheKeyAsync(folder, projectName, project, program, mapped);
            string cacheBase = Environment.GetEnvironmentVariable("PASSENGER_TEST_RESTORE_CACHE") is { Length: > 0 } shared ? shared : TestRun.Root;
            string entry = Path.Combine(cacheBase, "container-builds", key);
            SemaphoreSlim gate = BuildGates.GetOrAdd(key, static _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync();
            try
            {
                if (TryCopyCachedBuild(entry, output))
                {
                    return;
                }
                await RestoreAndBuildAsync(folder, projectName, projectFile, output, mapped);
                TryStoreCachedBuild(entry, output);
                return;
            }
            finally
            {
                gate.Release();
            }
        }
        await RestoreAndBuildAsync(folder, projectName, projectFile, output, mapped: null);
    }

    private static async Task RestoreAndBuildAsync(string folder, string projectName, string projectFile, string output, string? mapped)
    {
        await Restore.RunAsync(projectFile);
        List<string> words = ["build", projectFile, "-c", "Debug", "-o", output, "--no-restore", "-nologo", "-v:q"];
        if (mapped is not null)
        {
            words.Add($"-p:PathMap={PathNames.Canonical(folder)}{Path.DirectorySeparatorChar}={mapped}");
        }
        ChildResult built = await Dotnet(words, folder);
        Assert.True(built.Succeeded, $"{projectName} did not build: {built.Output}{built.Error}");
    }

    private static async Task<string> BuildCacheKeyAsync(string folder, string projectName, string project, string program, string mapped)
    {
        string sdk = await Passenger.Core.Dotnet.SdkAsync(folder);
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Feed(string text) => hash.AppendData(Encoding.UTF8.GetBytes(text));
        Feed("v1\0");
        Feed(sdk);
        Feed("\0");
        Feed(RuntimeInformation.RuntimeIdentifier);
        Feed("\0");
        Feed(projectName);
        Feed("\0");
        Feed(mapped);
        Feed("\0");
        Feed(project);
        Feed("\0");
        Feed(program);
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static bool TryCopyCachedBuild(string entry, string output)
    {
        string cached = Path.Combine(entry, "out");
        if (!File.Exists(Path.Combine(entry, ".ready")) || !Directory.Exists(cached))
        {
            return false;
        }
        try
        {
            CopyFolder(cached, output);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static void TryStoreCachedBuild(string entry, string output)
    {
        if (File.Exists(Path.Combine(entry, ".ready")))
        {
            return;
        }
        string parent = Path.GetDirectoryName(entry)!;
        Directory.CreateDirectory(parent);
        string staging = $"{entry}.{Guid.NewGuid().ToString("N")[..8]}";
        try
        {
            CopyFolder(output, Path.Combine(staging, "out"));
            File.WriteAllText(Path.Combine(staging, ".ready"), "1");
            Directory.Move(staging, entry);
        }
        catch (IOException)
        {
            // Another process populated the same cache entry concurrently.
        }
        finally
        {
            if (Directory.Exists(staging))
            {
                TestFolders.Delete(staging);
            }
        }
    }

    /// <summary>An image of a build on a runtime image, running <paramref name="assembly"/> with dotnet, with sources at
    /// /src/NAME when given; its tag, labelled as the run's.</summary>
    public static async Task<string> ImageAsync(string context, string variant, string from, string build, string assembly, string? sources = null, string? sourcesAt = null)
    {
        Directory.CreateDirectory(context);
        CopyFolder(build, Path.Combine(context, "app"));
        StringBuilder dockerfile = new($"FROM {from}\nCOPY app/ /app/\n");
        if (sources is not null && sourcesAt is not null)
        {
            Directory.CreateDirectory(Path.Combine(context, "src"));
            File.Copy(Path.Combine(sources, "Program.cs"), Path.Combine(context, "src", "Program.cs"));
            dockerfile.Append($"COPY src/ {sourcesAt}\n");
        }
        dockerfile.Append($"ENTRYPOINT [\"dotnet\", \"/app/{assembly}.dll\"]\n");
        File.WriteAllText(Path.Combine(context, "Dockerfile"), dockerfile.ToString());
        string tag = $"ptest{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}-{assembly.ToLowerInvariant()}:{variant}";
        await Docker.RunAsync(["build", "-q", .. await Docker.LoadAsync(), "--label", Docker.RunLabel, "-t", tag, context]);
        return tag;
    }

    private static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            string into = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(into)!);
            File.Copy(file, into, overwrite: true);
        }
    }

    private static Task<ChildResult> Dotnet(IReadOnlyList<string> words, string folder, bool persons = false)
    {
        ProcessStartInfo start = ChildProcesses.DotnetCommand(words);
        start.WorkingDirectory = folder;
        if (persons)
        {
            TestRun.WithPersonsNuGet(start);
        }
        return ChildProcesses.RunAsync(start, null, TimeSpan.FromMinutes(10).Scaled(), CancellationToken.None);
    }
}
