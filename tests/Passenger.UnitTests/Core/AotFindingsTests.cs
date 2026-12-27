using Passenger.TestTables;
using Passenger.Workspace;

namespace Passenger.UnitTests.Core;

/// <summary>What the native AOT compiler writes read as findings, in the forms it writes them: at a line of the project's
/// code, in a package with symbols of its own or without, a generic's member; any other line none.</summary>
public sealed class AotFindingsTests
{
    [Fact]
    public void A_line_of_the_compilers_is_read_with_its_member_and_place_and_any_other_is_none() => Cases.Each<(string Line, AotFinding? Read)>(
    [
        ("/app/Program.cs(2): Trim analysis warning IL2026: Program.<Main>$(String[]): Using member 'A.B(Object)' which has 'RequiresUnreferencedCodeAttribute': see it",
            new("IL2026", "Program.<Main>$(String[])", "Using member 'A.B(Object)' which has 'RequiresUnreferencedCodeAttribute': see it", "/app/Program.cs", 2)),
        (@"G:\src\Pack(1)\Resolver.cs(95): AOT analysis error IL3050: Pack.Resolver.Cache`1..cctor(): Using it", new("IL3050", "Pack.Resolver.Cache`1..cctor()", "Using it", @"G:\src\Pack(1)\Resolver.cs", 95)),
        ("ILC: Trim analysis warning IL2070: Jint.Native.JsValue.<>c.<To>b__50_0(Type): 'this' argument", new("IL2070", "Jint.Native.JsValue.<>c.<To>b__50_0(Type)", "'this' argument", null, 0)),
        ("ILC: warning IL3000: Mvc.Parts.Load(Assembly,Func`2<String,Boolean>): 'Location' is empty", new("IL3000", "Mvc.Parts.Load(Assembly,Func`2<String,Boolean>)", "'Location' is empty", null, 0)),
        ("ILC: Method '[pkg]Trial.Program.Main()' will always throw because: Failed to load assembly 'Microsoft.Data.Sqlite'", null),
        ("System.OutOfMemoryException: Insufficient memory to continue the execution of the program.", null),
        ("", null),
    ], row => Assert.Equal(row.Read, AotFindings.Read(row.Line)));
}
