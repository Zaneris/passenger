using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Passenger.Core;
using Passenger.Debugger;

namespace Passenger.UnitTests.Debugger;

/// <summary>A module's symbols are read from the PDB beside it whichever system built it: its image names the PDB by the path that system
/// gave it, so one built on Windows is debugged in a Linux container (#3866).</summary>
public sealed class SymbolsBesideTests
{
    [Fact]
    public void A_modules_PDB_is_found_beside_it_by_the_name_any_system_gave_it() => Cases.Each(
        ["Named.pdb", "/home/ann/Api/obj/Debug/net10.0/Named.pdb", @"C:\Users\ann\Api\obj\Debug\net10.0\Named.pdb", @"\\build\Api\obj\Named.pdb", @"C:\Api/obj\Debug/Named.pdb"], named =>
    {
        string folder = Directory.CreateTempSubdirectory("passenger-unit-").FullName;
        try
        {
            string assembly = Path.Combine(folder, "Named.dll"), beside = Path.Combine(folder, "Named.pdb");
            using (FileStream image = File.Create(assembly), symbols = File.Create(beside))
            {
                CSharpCompilation compilation = CSharpCompilation.Create("Named", [CSharpSyntaxTree.ParseText("class C { int M() { return 1; } }", path: "C.cs", encoding: System.Text.Encoding.UTF8,
                    cancellationToken: TestContext.Current.CancellationToken)], [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
                EmitResult made = compilation.Emit(image, symbols, options: new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb, pdbFilePath: named),
                    cancellationToken: TestContext.Current.CancellationToken);
                Assert.True(made.Success, string.Join("\n", made.Diagnostics));
            }
            Assert.Equal("Named.pdb", PortablePdbs.FileNamed(named));
            using ModuleMetadataReader? reader = ModuleMetadataReader.TryLoad(assembly);
            Assert.True(reader is { HasSymbols: true } && reader.SymbolsFrom == beside, $"A module whose image names its PDB {named} has {reader?.SymbolsFrom ?? "no symbols"}, where {beside} lies beside it");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    });
}
