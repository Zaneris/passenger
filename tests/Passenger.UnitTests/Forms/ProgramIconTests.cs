using System.Buffers.Binary;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>An app's own icon read out of its built file, where the compiler put it for Windows (#4313).</summary>
public sealed class ProgramIconTests
{
    [Fact]
    public void The_icon_comes_out_of_a_built_app_as_it_went_in() => Cases.All(
    [
        ("one picture", () => Assert.Equal(Icon(1), ProgramIcon.Of(Built(Icon(1))))),
        ("several sizes", () => Assert.Equal(Icon(4), ProgramIcon.Of(Built(Icon(4))))),
        ("an app without one", () => Assert.Null(ProgramIcon.Of(Built(null)))),
        ("a file that is no program", () => Assert.Null(ProgramIcon.Of(new MemoryStream(Icon(1))))),
        ("an empty file", () => Assert.Null(ProgramIcon.Of(new MemoryStream()))),
    ]);

    /// <summary>An .ico file of pictures whose lengths and bytes differ, 32 bits a pixel each.</summary>
    private static byte[] Icon(int pictures)
    {
        const int Head = 6, One = 16, HeaderSize = 40;
        List<byte> heads = [0, 0, 1, 0, (byte)pictures, 0], bodies = [];
        for (int i = 0; i < pictures; i++)
        {
            int side = 8 << i;
            byte[] body = new byte[HeaderSize + (side * side * 4) + (Math.Max(4, side / 8) * side)];
            Array.Fill(body, (byte)(i + 1), HeaderSize, body.Length - HeaderSize);
            BinaryPrimitives.WriteInt32LittleEndian(body, HeaderSize);
            BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(4), side);
            BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(8), side * 2);
            (body[12], body[14]) = (1, 32);
            heads.AddRange([(byte)side, (byte)side, 0, 0, 1, 0, 32, 0, .. BitConverter.GetBytes(body.Length), .. BitConverter.GetBytes(Head + (pictures * One) + bodies.Count)]);
            bodies.AddRange(body);
        }
        return [.. heads, .. bodies];
    }

    private static MemoryStream Built(byte[]? icon)
    {
        CSharpCompilation compilation = CSharpCompilation.Create("App", [], [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using Stream resources = compilation.CreateDefaultWin32Resources(versionResource: true, noManifest: false, manifestContents: null, icon is null ? null : new MemoryStream(icon));
        MemoryStream made = new();
        Assert.True(compilation.Emit(made, win32Resources: resources, cancellationToken: TestContext.Current.CancellationToken).Success);
        made.Position = 0;
        return made;
    }
}
