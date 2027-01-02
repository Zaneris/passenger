extern alias FormsBuild;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.Win32;
using FormsBuild::Passenger.WindowsForms.Build;

namespace Passenger.UnitTests.Forms;

/// <summary>Which of Windows' functions an app's own import reaches off Windows where it says nothing of its letters, so that they are of one byte: the one of two, its texts turned by .NET,
/// unless the app takes one of them apart itself. Given the other, half of a text is read, and a place for one is written past its end (#4015).</summary>
public sealed class OneByteImportsTests
{
    private const string Structures = """
        [StructLayout(LayoutKind.Sequential)] struct Item { public uint Size, Asked, Type, State, Id; public IntPtr Opens, WhenChecked, WhenNot, Data; public IntPtr Text; public uint Length; public IntPtr Picture; }
        [StructLayout(LayoutKind.Sequential)] struct Named { public uint Size, Asked, Type, State, Id; public IntPtr Opens, WhenChecked, WhenNot, Data; public string Text; public uint Length; public IntPtr Picture; }
        [StructLayout(LayoutKind.Sequential)] struct Moved { public IntPtr Owner; public uint Kind; public string From, To; public ushort How; public bool Ended; public IntPtr Names; public string Title; }
        [StructLayout(LayoutKind.Sequential)] struct Font { public int A, B, C, D, E; public byte F, G, H, I, J, K, L, M; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] Name; }
        [StructLayout(LayoutKind.Sequential)] unsafe struct Fixed { public int A, B, C, D, E, F, G; public fixed byte Name[32]; }
        [StructLayout(LayoutKind.Sequential)] struct Face { public int A, B, C, D, E; public byte F, G, H, I, J, K, L, M; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; }
        [StructLayout(LayoutKind.Sequential)] struct Around { public Font In; }
        [StructLayout(LayoutKind.Sequential)] struct Bytes { public int A, B, C, D, E, F, G, H, I, J, K; public byte First, Last, Default, Break; }
        [StructLayout(LayoutKind.Sequential)] struct Letters { public int A, B, C, D, E, F, G, H, I, J, K; public char First, Last, Default, Break; }
        [StructLayout(LayoutKind.Sequential)] struct Screen { public int Size, A, B, C, D, E, F, G, H, I; }
        [StructLayout(LayoutKind.Sequential)] struct Shown { public IntPtr Icon; public int At; public uint How; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string Kind; }
        [StructLayout(LayoutKind.Sequential)] struct Told { public Face In; }
        delegate int Hears(ref Told font, IntPtr metrics, uint kind, IntPtr given);
        delegate int Takes(IntPtr font, IntPtr metrics, uint kind, IntPtr given);
        enum What : uint { Ever }
        """;

    /// <summary>An import as an app writes it, and the function it is to reach.</summary>
    private static readonly (string What, string Import, string Reached)[] Shapes =
    [
        ("an address to be filled", "[DllImport(\"kernel32\")] static extern uint GetPrivateProfileSectionNames(IntPtr into, uint room, string file);", "GetPrivateProfileSectionNamesA"),
        ("a native number for one", "[DllImport(\"user32\")] static extern int GetWindowText(nint window, nint into, int most);", "GetWindowTextA"),
        ("one without a sign", "[DllImport(\"user32\")] static extern int GetWindowText(IntPtr window, UIntPtr into, int most);", "GetWindowTextA"),
        ("a void*", "[DllImport(\"user32\")] static extern int GetWindowText(IntPtr window, void* into, int most);", "GetWindowTextA"),
        ("bytes", "[DllImport(\"user32\")] static extern int GetWindowText(IntPtr window, byte[] into, int most);", "GetWindowTextA"),
        ("a text .NET turns", "[DllImport(\"user32\")] static extern int GetWindowText(IntPtr window, StringBuilder into, int most);", "GetWindowTextW"),
        ("letters of two bytes at an address", "[DllImport(\"user32\")] static extern int GetWindowText(IntPtr window, char* into, int most);", "GetWindowTextW"),
        ("an address, and the system's letters", "[DllImport(\"user32\", CharSet = CharSet.Auto)] static extern int GetWindowText(IntPtr window, IntPtr into, int most);", "GetWindowTextW"),
        ("an address, and letters of two bytes", "[DllImport(\"user32\", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr window, IntPtr into, int most);", "GetWindowTextW"),
        ("the function of one byte by its name", "[DllImport(\"user32\")] static extern int GetWindowTextA(IntPtr window, IntPtr into, int most);", "GetWindowTextA"),
        ("that with a text .NET turns", "[DllImport(\"user32\")] static extern int GetWindowTextA(IntPtr window, StringBuilder into, int most);", "GetWindowTextW"),
        ("a window's handle alone", "[DllImport(\"user32\")] static extern int GetWindowTextLength(IntPtr window);", "GetWindowTextLengthW"),
        ("handles and numbers", "[DllImport(\"user32\")] static extern IntPtr SetWindowLongPtr(IntPtr window, int which, IntPtr value);", "SetWindowLongPtrW"),
        ("a message with an address, where a text may lie", "[DllImport(\"user32\")] static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr w, IntPtr l);", "SendMessageA"),
        ("a message with a number", "[DllImport(\"user32\")] static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr w, int l);", "SendMessageW"),
        ("a message with a text", "[DllImport(\"user32\")] static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr w, string l);", "SendMessageW"),
        ("a message with a structure", "[DllImport(\"user32\")] static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr w, ref Screen l);", "SendMessageW"),
        ("a value's bytes", "[DllImport(\"advapi32\")] static extern int RegQueryValueEx(IntPtr key, string name, IntPtr none, out uint kind, byte[] data, ref uint length);", "RegQueryValueExA"),
        ("an address within a structure", "[DllImport(\"user32\")] static extern bool GetMenuItemInfo(IntPtr menu, uint item, bool by, ref Item into);", "GetMenuItemInfoA"),
        ("a text within a structure", "[DllImport(\"user32\")] static extern bool GetMenuItemInfo(IntPtr menu, uint item, bool by, ref Named into);", "GetMenuItemInfoW"),
        ("a handle within a structure, beside its texts", "[DllImport(\"shell32\")] static extern int SHFileOperation(ref Moved asked);", "SHFileOperationW"),
        ("bytes in place within a structure", "[DllImport(\"gdi32\")] static extern IntPtr CreateFontIndirect(ref Font font);", "CreateFontIndirectA"),
        ("the same fixed", "[DllImport(\"gdi32\")] static extern IntPtr CreateFontIndirect(Fixed* font);", "CreateFontIndirectA"),
        ("bytes in place within a structure in another", "[DllImport(\"gdi32\")] static extern IntPtr CreateFontIndirect(ref Around font);", "CreateFontIndirectA"),
        ("a text in place within a structure", "[DllImport(\"gdi32\")] static extern IntPtr CreateFontIndirect(ref Face font);", "CreateFontIndirectW"),
        ("a structure by its address alone", "[DllImport(\"gdi32\")] static extern IntPtr CreateFontIndirect(IntPtr font);", "CreateFontIndirectA"),
        ("letters that are bytes", "[DllImport(\"gdi32\")] static extern bool GetTextMetrics(IntPtr context, out Bytes into);", "GetTextMetricsA"),
        ("letters that are letters", "[DllImport(\"gdi32\")] static extern bool GetTextMetrics(IntPtr context, out Letters into);", "GetTextMetricsW"),
        ("a structure without its text", "[DllImport(\"user32\")] static extern bool GetMonitorInfo(IntPtr screen, ref Screen into);", "GetMonitorInfoW"),
        ("a structure's text, which another import has at an address", "[DllImport(\"gdi32\")] static extern IntPtr CreateFontIndirect(ref Face font); [DllImport(\"gdi32\")] static extern int EnumFontFamiliesEx(IntPtr context, ref Face font, IntPtr each, IntPtr given, What none); [DllImport(\"user32\")] static extern bool GetMenuItemInfo(ref Face menu, uint item, bool by, ref Item into);",
            "CreateFontIndirectA EnumFontFamiliesExA GetMenuItemInfoA"),
        ("a key's name .NET turns, its class at an address", "[DllImport(\"advapi32.dll\")] static extern int RegEnumKeyEx(IntPtr key, uint index, StringBuilder name, ref uint nameRoom, IntPtr reserved, IntPtr lpClass, IntPtr lpcbClass, out long written);", "RegEnumKeyExA_2"),
        ("a value's name .NET turns, what it holds at an address", "[DllImport(\"advapi32.dll\")] static extern int RegEnumValue(IntPtr key, uint index, StringBuilder name, ref uint nameRoom, IntPtr reserved, IntPtr type, IntPtr data, IntPtr dataRoom);", "RegEnumValueA_2"),
        ("what it holds turned, its name in bytes", "[DllImport(\"advapi32.dll\")] static extern int RegEnumValue(IntPtr key, uint index, byte[] name, ref uint nameRoom, IntPtr reserved, IntPtr type, [Out] char[] data, IntPtr dataRoom);", "RegEnumValueA_6"),
        ("a text turned by the function of one byte's name, its file at an address", "[DllImport(\"kernel32\")] static extern uint GetPrivateProfileStringA(string section, string key, IntPtr otherwise, StringBuilder into, uint room, string file);", "GetPrivateProfileStringA_3"),
        ("texts in place within a structure, the file by its item", "[DllImport(\"shell32.dll\")] static extern IntPtr SHGetFileInfo(IntPtr item, uint attributes, ref Shown into, uint size, uint what);", "SHGetFileInfoA_2"),
        ("a font at an address, those found told in a structure", "[DllImport(\"gdi32\")] static extern int EnumFontFamiliesEx(IntPtr context, IntPtr font, Hears each, IntPtr given, What none);", "EnumFontFamiliesExA_2"),
        ("the same told at an address", "[DllImport(\"gdi32\")] static extern int EnumFontFamiliesEx(IntPtr context, IntPtr font, Takes each, IntPtr given, What none);", "EnumFontFamiliesExA"),
    ];

    private static readonly Answered Ours = new(File.ReadAllBytes(typeof(Answers).Assembly.Location));

    [Fact]
    public void An_import_keeps_one_byte_a_letter_where_the_app_takes_a_text_apart_itself() => Cases.Each(Shapes, row =>
        Assert.Equal(row.Reached, string.Join(' ', Reached(row.Import, Ours).Select(each => each.Name))), row => row.What);

    /// <summary>Every function of the layer with a text in its own declaration, reached with nothing but addresses, as any of them may be.</summary>
    [Fact]
    public void Every_function_with_a_text_is_there_for_one_byte_a_letter_too()
    {
        string[] functions = [.. OfTexts()];
        Assert.True(functions.Length > 70, $"only {functions.Length} functions are found to have a text");
        string imports = string.Concat(functions.Select(name => $"[DllImport(\"user32\")] static extern IntPtr {name[..^1]}({string.Join(", ", Enumerable.Range(0, Entry(name).GetParameters().Length).Select(at => $"IntPtr a{at}"))});\n"));
        Assert.Equal(functions.Select(name => name[..^1] + "A"), Reached(imports, Ours).Select(each => each.Left ?? each.Name));
    }

    /// <summary>One with no twin of one byte: nothing is renamed, as what the app gives would be written past its end, and the build says which it is.</summary>
    [Fact]
    public void An_import_whose_function_is_not_there_for_one_byte_is_named_and_left()
    {
        const string Lacking = """
            namespace Passenger.Win32 { internal static unsafe class Entries { [System.Runtime.InteropServices.UnmanagedCallersOnly] public static int GetWindowTextW(nint window, char* into, int most) => 0; } }
            """;
        Imports.Import[] left = Reached(Shapes[0].Import + Shapes[1].Import + "[DllImport(\"user32\", EntryPoint = \"GetWindowTextA\")] static extern int Named(IntPtr window, byte[] into, int most);", new Answered(Compiled(Lacking)));
        Assert.Equal(["GetWindowText", "GetWindowTextA"], left.Select(each => each.Name));
        Assert.All(left, each => Assert.StartsWith(each.Was, each.Left, StringComparison.Ordinal));
        Assert.DoesNotContain(left, each => each.IsWide);
    }

    /// <summary>What such a function wrote is read by an app as letters of one byte; what a library of macOS' or Linux' gives is UTF-8, by the same call.</summary>
    [Fact]
    public unsafe void A_text_at_an_address_is_read_in_the_letters_it_is_in() => Cases.Each([("UTF-8", "Gr\u00FC\u00DFe\0"u8.ToArray()), ("the page's own", [(byte)'G', (byte)'r', 0xFC, 0xDF, (byte)'e', 0])], row =>
    {
        fixed (byte* text = row.Item2)
        {
            Assert.Equal("Gr\u00FC\u00DFe", Passenger.WindowsForms.Letters.PtrToStringAnsi((nint)text));
            Assert.Equal("Gr", Passenger.WindowsForms.Letters.PtrToStringAnsi((nint)text, 2));
        }
        Assert.Null(Passenger.WindowsForms.Letters.PtrToStringAnsi(0));
    }, row => row.Item1);

    private static Imports.Import[] Reached(string imports, Answered answered)
    {
        using PEReader app = new(new MemoryStream(Compiled($"using System; using System.Text; using System.Runtime.InteropServices;\n{Structures}\nstatic unsafe class App\n{{\n{imports}\n}}")));
        MetadataReader metadata = app.GetMetadataReader();
        Dictionary<int, Imports.Import> changed = Imports.In(metadata, answered).ToDictionary(each => each.Row);
        MethodDefinitionHandle[] all = [.. metadata.MethodDefinitions.Where(each => !metadata.GetMethodDefinition(each).GetImport().Module.IsNil)];
        return [.. all.Select((handle, at) => changed.GetValueOrDefault(at + 1) ?? new Imports.Import(at + 1, handle, metadata.GetString(metadata.GetMethodDefinition(handle).GetImport().Name), metadata.GetString(metadata.GetMethodDefinition(handle).GetImport().Name), false, [], []))
            .Where(each => answered.Has(each.Name) || each.Left is not null)];
    }

    private static byte[] Compiled(string code)
    {
        CSharpCompilation compilation = CSharpCompilation.Create("App", [CSharpSyntaxTree.ParseText(code, new CSharpParseOptions(LanguageVersion.Latest), cancellationToken: TestContext.Current.CancellationToken)], [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));
        using MemoryStream made = new();
        Microsoft.CodeAnalysis.Emit.EmitResult emitted = compilation.Emit(made, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(emitted.Success, string.Join('\n', emitted.Diagnostics));
        return made.ToArray();
    }

    private static MethodInfo Entry(string name) => typeof(Entries).GetMethod(name, BindingFlags.Public | BindingFlags.Static)!;

    /// <summary>By reflection, apart from how the build reads them.</summary>
    private static IEnumerable<string> OfTexts() => typeof(Entries).GetMethods(BindingFlags.Public | BindingFlags.Static).Where(each => each.Name.EndsWith('W') && Ours.Has(each.Name)
        && each.GetParameters().Any(given => given.GetCustomAttribute<HasTextAttribute>() is not null || IsText(given.ParameterType))).Select(each => each.Name).Order(StringComparer.Ordinal);

    private static bool IsText(Type type) => type == typeof(char*) || (type.IsPointer && type.GetElementType() is { IsValueType: true, IsPrimitive: false, IsEnum: false } structure && Has(structure));

    private static bool Has(Type structure) => structure.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Any(field => field.FieldType == typeof(char*) || field.FieldType == typeof(char)
        || (field.FieldType is { IsValueType: true, IsPrimitive: false, IsEnum: false } within && Has(within)));
}
