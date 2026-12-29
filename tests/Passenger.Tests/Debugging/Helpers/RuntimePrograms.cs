using System.Reflection.PortableExecutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.CodeAnalysis.Text;

namespace Passenger.Tests.Debugging.Helpers;

/// <summary>Programs a test compiles itself for each .NET installed, by Roslyn alone, with no project built.</summary>
internal static class RuntimePrograms
{
    /// <summary>The newest runtime installed of each .NET from 9 to 11, by its folder.</summary>
    public static string[] Installed { get; } = [.. Directory.EnumerateDirectories(Path.Combine(MachineNeeds.Installation, "shared", "Microsoft.NETCore.App"))
        .Where(path => Version.TryParse(Path.GetFileName(path), out Version? version) && version.Major is >= 9 and <= 11)
        .GroupBy(path => Version.Parse(Path.GetFileName(path)).Major).Select(of => of.MaxBy(path => Version.Parse(Path.GetFileName(path)))!)];

    public static SyntaxTree Parsed(string text, string path, params string[] defined) =>
        CSharpSyntaxTree.ParseText(SourceText.From(text, Encoding.UTF8), new CSharpParseOptions(LanguageVersion.Preview, preprocessorSymbols: defined), path);

    /// <summary>The program <paramref name="name"/> compiled from <paramref name="source"/> for the runtime in
    /// <paramref name="runtime"/>, beside it, unoptimized, ready to run: its compilation, image and symbols.</summary>
    public static (CSharpCompilation Compilation, byte[] Image, byte[] Symbols) Make(string runtime, string name, string source, params string[] defined) =>
        Make(runtime, name, source, OptimizationLevel.Debug, defined);

    /// <summary>The same, optimized as a Release build is where asked.</summary>
    public static (CSharpCompilation Compilation, byte[] Image, byte[] Symbols) Make(string runtime, string name, string source, OptimizationLevel optimized, params string[] defined)
    {
        string folder = Path.GetDirectoryName(source)!;
        CSharpCompilation compilation = CSharpCompilation.Create(name, [Parsed(File.ReadAllText(source), source, defined)],
            Directory.EnumerateFiles(runtime, "*.dll").Where(IsManaged).Select(path => MetadataReference.CreateFromFile(path)),
            new CSharpCompilationOptions(OutputKind.ConsoleApplication, optimizationLevel: optimized, allowUnsafe: true, nullableContextOptions: NullableContextOptions.Enable));
        string symbolsAt = Path.Combine(folder, name + ".pdb");
        using MemoryStream image = new(), symbols = new();
        EmitResult made = compilation.Emit(image, symbols, options: new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb, pdbFilePath: symbolsAt));
        Assert.True(made.Success, string.Join("\n", made.Diagnostics));
        Version version = Version.Parse(Path.GetFileName(runtime));
        TestFolders.Write(folder, name + ".runtimeconfig.json",
            $$"""{ "runtimeOptions": { "tfm": "net{{version.Major}}.0", "rollForward": "LatestPatch", "framework": { "name": "Microsoft.NETCore.App", "version": "{{version}}" } } }""");
        using FileStream program = File.Create(Path.Combine(folder, name + ".dll")), pdb = File.Create(symbolsAt);
        program.Write(image.ToArray());
        pdb.Write(symbols.ToArray());
        return (compilation, image.ToArray(), symbols.ToArray());
    }

    private static bool IsManaged(string path)
    {
        using FileStream file = File.OpenRead(path);
        using PEReader reader = new(file);
        return reader.HasMetadata;
    }
}
