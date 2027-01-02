using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Passenger.AotLinker.Build;

/// <summary>What the .NET SDK starts in the place of Microsoft's linker and library manager: `link PARTS @FILE` and `lib PARTS @FILE`, with
/// PARTS the package's folder for the app's processor. `start LIBRARY OUT`, for the package's own build, takes the start-up code out of
/// what cargo made.</summary>
internal static class Program
{
    /// <summary>What every message begins with, in MSBuild's own form for a tool's.</summary>
    private const string By = "Passenger.AotLinker";

    private const string NeedsCpp = "is C++ that needs Microsoft's C++ library, which this package has nothing in the place of: C links, and C++ that uses no exceptions and nothing of the standard library";

    private static int Main(string[] arguments)
    {
        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            return arguments switch
            {
                ["link", string parts, ['@', .. string file]] => Link(parts, file),
                ["lib", string parts, ['@', .. string file]] => Run(parts, ["/lib", "/nologo", "@" + file]),
                ["start", string library, string to] => Start(library, to),
                _ => throw new NotLinked("PAL0001", "takes link PARTS @FILE, lib PARTS @FILE or start LIBRARY OUT"),
            };
        }
        catch (NotLinked refused)
        {
            Say(refused.Code, refused.Message);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Say("PAL0009", error.Message);
        }
        return 1;
    }

    private static int Link(string parts, string file)
    {
        string beside = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(file))!, "passenger");
        Directory.CreateDirectory(beside);
        string[] given = File.ReadAllLines(file);
        // .NET's own libraries list all that is needed, and are too many megabytes to read for it.
        string? own = given.Select(l => l.Trim('"')).FirstOrDefault(l => Path.GetFileName(l) is "bootstrapper.obj" or "bootstrapperdll.obj") is { } start ? Path.GetDirectoryName(start) : null;
        // The app's own code is what the SDK names first.
        string app = given[0].Trim('"');
        if (Array.Exists(given, l => l.StartsWith("/guard:cf", StringComparison.OrdinalIgnoreCase)) && File.Exists(app) && NativeObject.Read(File.ReadAllBytes(app)) is { IsGuarded: false })
        {
            // Linked so, Windows would end the app at its first thread, as nothing lists what may be called.
            throw new NotLinked("PAL0006", "The app is linked with control flow guard and was not compiled with it: set ControlFlowGuard to Guard in its project in the place of the linker's /guard:cf");
        }
        int made = 0;
        string Listed(string path) => Path.GetDirectoryName(path) is { Length: > 0 } folder && folder.Equals(own, StringComparison.OrdinalIgnoreCase) || !File.Exists(path) ? path
            : WithHandlers(parts, path, Path.Combine(beside, $"{made++}-{Path.GetFileName(path)}"));
        string list = Path.Combine(beside, "link.rsp");
        File.WriteAllLines(list, new LinkFile(parts, Path.GetFileName(parts.TrimEnd('\\', '/')) == "arm64").For(given, Listed), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return Run(parts, ["@" + list]);
    }

    /// <summary>A file of the app's own native code with its handlers listed, at <paramref name="to"/>, or the file itself where nothing is missing.</summary>
    private static string WithHandlers(string parts, string path, string to)
    {
        byte[] bytes = File.ReadAllBytes(path);
        if (path.EndsWith(".obj", StringComparison.OrdinalIgnoreCase))
        {
            if (NativeObject.Read(bytes) is not { } read)
            {
                return path;
            }
            if (read.Asked.Any(IsOfCpp))
            {
                throw new NotLinked("PAL0002", $"{path} {NeedsCpp}");
            }
            return read.WithHandlersListed() is { } listed ? Written(listed, to) : path;
        }
        byte[][] members = [.. NativeLibrary.Members(bytes)];
        byte[]?[] changed = [.. members.Select(m => NativeObject.Read(m)?.WithHandlersListed())];
        if (Array.TrueForAll(changed, c => c is null))
        {
            return path;
        }
        // The library's objects apart, each in a file, and one library made of them again.
        Directory.CreateDirectory(to + ".parts");
        string list = Path.Combine(to + ".parts", "lib.rsp");
        File.WriteAllLines(list, [$"\"/out:{to}\"", .. members.Select((m, i) => $"\"{Written(changed[i] ?? m, Path.Combine(to + ".parts", $"{i}.obj"))}\"")], new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return Run(parts, ["/lib", "/nologo", "@" + list]) == 0 ? to : throw new NotLinked("PAL0004", $"{path} could not be written with its exception handlers listed");
    }

    private static string Written(byte[] bytes, string to)
    {
        File.WriteAllBytes(to, bytes);
        return to;
    }

    /// <summary>What only Microsoft's C++ library gives: exceptions, and names of the standard library.</summary>
    private static bool IsOfCpp(string name) =>
        name.StartsWith("__CxxFrameHandler", StringComparison.Ordinal) || name == "_CxxThrowException" || (name.StartsWith('?') && name.Contains("@std@@", StringComparison.Ordinal) && !name.Contains("nothrow", StringComparison.Ordinal));

    /// <summary>LLVM's linker for this machine's processor, what it says handed on, each error in MSBuild's form.</summary>
    private static int Run(string parts, string[] arguments)
    {
        string system = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "win-arm64" : "win-x64";
        ProcessStartInfo start = new(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(parts.TrimEnd('\\', '/')))!, system, "lld-link.exe"))
        {
            UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true, StandardErrorEncoding = Encoding.UTF8, StandardOutputEncoding = Encoding.UTF8,
        };
        Array.ForEach(arguments, start.ArgumentList.Add);
        using Process linker = Process.Start(start)!;
        bool cpp = false;
        void Hear(string? line)
        {
            if (line is null)
            {
                return;
            }
            const string Error = "lld-link: error: ", Undefined = "undefined symbol: ";
            if (!line.StartsWith(Error, StringComparison.Ordinal))
            {
                Console.WriteLine(line);
                return;
            }
            Say("PAL0005", line[Error.Length..]);
            // Named here as C++ writes it, no longer as the object has it.
            cpp |= line.Contains(Undefined, StringComparison.Ordinal) && (line.Contains("std::", StringComparison.Ordinal) || line.Contains("_CxxThrowException", StringComparison.Ordinal) || line.Contains("__CxxFrameHandler", StringComparison.Ordinal));
        }
        linker.OutputDataReceived += (_, said) => Hear(said.Data);
        linker.ErrorDataReceived += (_, said) => Hear(said.Data);
        linker.BeginOutputReadLine();
        linker.BeginErrorReadLine();
        linker.WaitForExit();
        if (cpp)
        {
            Say("PAL0002", $"A library the app links {NeedsCpp}");
        }
        return linker.ExitCode;
    }

    /// <summary>The one object of cargo's library that is the crate's own: the rest is Rust's, of which the crate asks nothing.</summary>
    private static int Start(string library, string to)
    {
        byte[] own = NativeLibrary.Members(File.ReadAllBytes(library)).Single(m => NativeObject.Read(m)?.Given.Contains("wmainCRTStartup") == true);
        File.WriteAllBytes(to, own);
        return 0;
    }

    private static void Say(string code, string message) => Console.WriteLine($"{By} : error {code}: {message}");
}
