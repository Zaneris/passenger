extern alias FormsBuild;
using System.Reflection.PortableExecutable;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using FormsBuild::Passenger.WindowsForms.Build;

namespace Passenger.UnitTests.Forms;

/// <summary>Assemblies built for one of Windows' processors, which an app has with it on another (tools/Passenger.WindowsForms.Build).</summary>
public sealed class ProcessorsTests
{
    [Fact]
    public void An_assembly_marked_for_one_processor_is_loaded_on_any_once_it_is_freed()
    {
        foreach (Platform marked in new[] { Platform.X86, Platform.X64, Platform.Arm64 })
        {
            byte[] freed = Processors.ForAny(Compiled(marked)) ?? throw new InvalidOperationException($"One for {marked} is left as it is");
            Assert.Null(Processors.ForAny(freed));
            AssemblyLoadContext context = new(marked.ToString());
            Assert.Equal(7, context.LoadFromStream(new MemoryStream(freed)).GetType("Library")!.GetMethod("Seven")!.Invoke(null, null));
        }
    }

    [Fact]
    public void One_for_any_processor_one_with_code_of_its_own_and_what_is_no_assembly_are_left()
    {
        byte[] any = Compiled(Platform.AnyCpu), mixed = Compiled(Platform.X86);
        // As a compiler of C++ marks what has machine code beside its IL.
        mixed[new PEHeaders(new MemoryStream(mixed)).CorHeaderStartOffset + 16] &= 0xFE;
        Assert.Equal([null, null, null], new[] { any, mixed, "MZ nothing more"u8.ToArray() }.Select(Processors.ForAny));
    }

    private static byte[] Compiled(Platform platform)
    {
        MemoryStream made = new();
        CSharpCompilation library = CSharpCompilation.Create("Library", [CSharpSyntaxTree.ParseText("public static class Library { public static int Seven() => 7; }", cancellationToken: TestContext.Current.CancellationToken)],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, platform: platform));
        Assert.True(library.Emit(made, cancellationToken: TestContext.Current.CancellationToken).Success);
        return made.ToArray();
    }
}
