extern alias FormsBuild;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.Loader;
using System.Security.Cryptography;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using FormsBuild::Passenger.WindowsForms.Build;

namespace Passenger.UnitTests.Forms;

/// <summary>The step a Windows Forms app's build takes so that it runs off Windows (tools/Passenger.WindowsForms.Build), over programs
/// compiled in memory: the calls it changes run through what stands in for them, everything else stays as the compiler wrote it,
/// where it wrote it, and an assembly it can't surely change it leaves alone.</summary>
[Collection(Alone.Name)]
public sealed class AppEditTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("app-edit-").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    /// <summary>What stands in for the calls in the programs here, one of each kind: an instance's method, a static one's, a constructor.</summary>
    private const string Helpers = """
        [assembly: System.Reflection.AssemblyVersion("1.2.3.4")]
        namespace Passenger.WindowsForms
        {
            [System.AttributeUsage(System.AttributeTargets.Method, AllowMultiple = true)]
            public sealed class InsteadOfAttribute(System.Type type, string member) : System.Attribute { public System.Type Type => type; public string Member => member; public bool IsVirtual { get; init; } }

            public static class Stands
            {
                public static readonly System.Collections.Generic.List<string> Asked = new();

                [InsteadOf(typeof(System.Threading.Thread), "SetApartmentState")]
                public static void State(System.Threading.Thread thread, System.Threading.ApartmentState state) => Asked.Add("state " + state);

                [InsteadOf(typeof(System.IO.File), "Exists")]
                public static bool Exists(string path) { Asked.Add("exists " + path); return true; }

                [InsteadOf(typeof(System.IO.FileInfo), ".ctor")]
                public static System.IO.FileInfo Info(string path) { Asked.Add("info " + path); return new System.IO.FileInfo("other"); }

                [InsteadOf(typeof(System.IO.FileInfo), "CopyTo")]
                public static System.IO.FileInfo Copy(System.IO.FileInfo info, string path, bool over) { Asked.Add("copy " + path + over); return info; }

                [InsteadOf(typeof(System.IO.TextWriter), "WriteLine", IsVirtual = true)]
                public static void Line(System.IO.TextWriter writer, string text) { Asked.Add("line " + text); if (Asked.Count < 9) writer.WriteLine(text); }

                [InsteadOf(typeof(System.Environment), "GetFolderPath")]
                public static string Folder(System.Environment.SpecialFolder folder) { Asked.Add("folder " + folder); return "there"; }
            }

            public static class ComClasses
            {
                public static T New<T>() where T : class { Stands.Asked.Add($"com {typeof(T).Name} {typeof(T).GUID}"); return null; }
            }

            public static class App
            {
                public static int Run(System.RuntimeMethodHandle main, string[] arguments)
                {
                    Stands.Asked.Add("run");
                    return (int)System.Reflection.MethodBase.GetMethodFromHandle(main).Invoke(null, new object[] { arguments });
                }
            }
        }
        """;

    private const string App = """
        using System; using System.IO; using System.Threading;
        [assembly: System.Reflection.AssemblyTitle("title")]
        public static class Program
        {
            [Obsolete] public static string First() => "first";

            [STAThread]
            public static int Main(string[] arguments)
            {
                Thread thread = new(() => { });
                thread.SetApartmentState(ApartmentState.STA);
                bool there = File.Exists("a\\b");
                FileInfo info = new("c"), copied = info.CopyTo("d", true);
                int count = Of(arguments.Length);
                return there && copied.Name == "other" ? count : -1;
            }

            private static int Of(int count) { int all = 0; for (int i = 0; i <= count; i++) { all += i switch { 0 => 40, 1 => 1, 2 => 1, _ => 5 }; } return all; }

            [Obsolete("last"), System.ComponentModel.Description("d")] public static T Last<T>(T value) where T : class => value;
        }
        """;

    private static CSharpCompilation Compilation(string name, string code, OutputKind kind = OutputKind.ConsoleApplication, Func<CSharpCompilationOptions, CSharpCompilationOptions>? options = null)
    {
        CSharpCompilationOptions asked = new CSharpCompilationOptions(kind).WithOptimizationLevel(OptimizationLevel.Debug).WithDeterministic(true);
        return CSharpCompilation.Create(name, [CSharpSyntaxTree.ParseText(code, new CSharpParseOptions(LanguageVersion.Latest), $"{name}.cs", System.Text.Encoding.UTF8, TestContext.Current.CancellationToken)], PlatformReferences.System, options?.Invoke(asked) ?? asked);
    }

    private string Compiled(string name, string code, OutputKind kind = OutputKind.ConsoleApplication, Func<CSharpCompilationOptions, CSharpCompilationOptions>? options = null, params string[] references)
    {
        CSharpCompilation compilation = Compilation(name, code, kind, options).AddReferences(references.Select(each => MetadataReference.CreateFromFile(each)));
        string path = Path.Combine(folder, name + ".dll");
        using FileStream assembly = File.Create(path), symbols = File.Create(Path.ChangeExtension(path, ".pdb"));
        EmitResult emitted = compilation.Emit(assembly, symbols, options: new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb, pdbFilePath: Path.ChangeExtension(path, ".pdb")), cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(emitted.Success, string.Join('\n', emitted.Diagnostics));
        return path;
    }

    /// <summary>Each way code uses a member that isn't a plain call of it: another's constructor calling it for its own, an override
    /// calling the one it overrides, and a method given as a delegate.</summary>
    private const string Uses = """
        using System; using System.IO; using System.Linq; using System.Text;
        public sealed class Quiet : TextWriter
        {
            public int Lines;
            public override Encoding Encoding => Encoding.UTF8;
            public override void WriteLine(string text) { Lines++; base.WriteLine(text); }
        }
        public class Named(string name) : Exception(name);
        public static class Program
        {
            public static int Main(string[] arguments)
            {
                Quiet quiet = new();
                TextWriter writer = quiet;
                writer.WriteLine("line");
                bool all = new[] { "e", "f" }.All(File.Exists);
                return new Named("n").Message == "n" && all ? quiet.Lines : -1;
            }
        }
        """;

    private string HelpersBuilt() => Compiled("Passenger.WindowsForms", Helpers, OutputKind.DynamicallyLinkedLibrary);

    /// <summary>Runs an assembly's start as .NET would, with the helpers beside it: what it returned, and what they were asked.</summary>
    private (int Code, string[] Asked) Run(string path, params string[] arguments)
    {
        AssemblyLoadContext context = new("edited", isCollectible: true);
        try
        {
            using MemoryStream helpers = new(File.ReadAllBytes(Path.Combine(folder, "Passenger.WindowsForms.dll")));
            using MemoryStream app = new(File.ReadAllBytes(path));
            Assembly stands = context.LoadFromStream(helpers);
            int code = (int)context.LoadFromStream(app).EntryPoint!.Invoke(null, [arguments])!;
            return (code, [.. (List<string>)stands.GetType("Passenger.WindowsForms.Stands")!.GetField("Asked")!.GetValue(null)!]);
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact]
    public void An_app_built_to_run_off_windows_is_changed_where_it_must_be_and_nowhere_else() => Cases.All(
        ("the calls that need it go through what stands in for them, and the app starts there", The_calls_go_through_their_helpers),
        ("every method, name, attribute and line stays where the compiler put it", Everything_else_stays),
        ("a member goes through its helper however code uses it, but for a constructor or an override using its own", A_use_that_is_no_plain_call_is_known),
        ("every helper is named where code is edited as it runs, one taking a type inside another too", Every_helper_is_named_where_asked),
        ("what is named of .NET's is of the version the app is compiled with", What_is_named_is_as_the_app_is_compiled),
        ("an edit made while the app runs has its calls go there too, and one numbered after other names is refused", Edits_go_where_the_calls_go),
        ("a program whose build changed nothing is not read at each edit to find that out", A_program_with_nothing_changed_is_not_read),
        ("bytes that only look like a call are left", Bytes_that_look_like_a_call_are_left),
        ("one changed already or needing nothing is not written again", One_needing_nothing_is_not_written),
        ("an import of Windows' names the function that is answered, with the letters that takes", Imports_name_the_functions_answered),
        ("a structure another library reads too stays as written, and the import that hands it over reaches the function of its letters", A_structure_another_library_reads_stays),
        ("a second assembly of helpers has the calls it stands in for, and an app without its library names nothing of it", Two_assemblies_of_helpers_have_their_own_calls),
        ("an object of a class declared as one of COM's is asked for by that class", A_class_of_com_is_made_by_its_name),
        ("one signed with a strong name is left, and says why", One_signed_is_left),
        ("one whose names all but fill what they are numbered by is changed whole or not at all", One_nearly_full_is_whole));

    /// <summary>The compiler takes no edit of an app that names one assembly in two versions, so a .NET newer than the helpers' own is named as the
    /// app names it; a library compiled for another .NET keeps the helpers' names.</summary>
    private void What_is_named_is_as_the_app_is_compiled()
    {
        const string Versioned = """[assembly: System.Reflection.AssemblyVersion("{0}")] public class Part { }""", Taking = """

            public static class Parts
            {
                [Passenger.WindowsForms.InsteadOf(typeof(System.IO.File), "Delete")]
                public static void Delete(string path, Part part) { }
            }
            """;
        Directory.CreateDirectory(Path.Combine(folder, "newer"));
        string older = Compiled("Parts.Own", Versioned.Replace("{0}", "15.0.0.0", StringComparison.Ordinal), OutputKind.DynamicallyLinkedLibrary);
        string helpers = Compiled("Passenger.WindowsForms", Helpers + Taking, OutputKind.DynamicallyLinkedLibrary, null, older);
        string newer = Path.Combine(folder, "newer", "Parts.Own.dll");
        File.Move(Compiled("Parts.Newer", Versioned.Replace("{0}", "16.0.0.0", StringComparison.Ordinal), OutputKind.DynamicallyLinkedLibrary), newer);
        string listed = Path.Combine(folder, "references"), runtime = typeof(object).Assembly.Location;
        foreach ((string name, string[] references, string version) in new[] { ("Same", new[] { newer, runtime }, "16.0.0.0"), ("Another", [newer], "15.0.0.0") })
        {
            File.WriteAllLines(listed, references);
            string app = Compiled(name, App, OutputKind.ConsoleApplication, null, older);
            Assert.NotNull(AppEdit.Make(app, app, helpers, starts: true, names: true, builtWith: new BuiltWith(listed)));
            using PEReader file = new(File.OpenRead(app));
            MetadataReader metadata = file.GetMetadataReader();
            Assert.Equal(version, Assert.Single(metadata.AssemblyReferences.Select(metadata.GetAssemblyReference), each => metadata.GetString(each.Name) == "Parts.Own").Version.ToString());
        }
    }

    private void The_calls_go_through_their_helpers()
    {
        string helpers = HelpersBuilt();
        string path = Compiled("Calls", App);
        Assert.NotNull(AppEdit.Make(path, path, helpers, starts: true));
        (int code, string[] asked) = Run(path, "x", "y");
        Assert.Equal(42, code);
        Assert.Equal(["run", "state STA", "exists a\\b", "info c", "copy dTrue"], asked);
        using PEReader file = new(File.OpenRead(path));
        MetadataReader metadata = file.GetMetadataReader();
        MethodDefinition start = metadata.GetMethodDefinition((MethodDefinitionHandle)MetadataTokens.EntityHandle(file.PEHeaders.CorHeader!.EntryPointTokenOrRelativeVirtualAddress));
        Assert.True(start.GetCustomAttributes().Count == 1, "the app's start is not of one apartment, as its Main is, so on Windows its forms fail");
    }

    /// <summary>Imports as programs write them, each as .NET reads it once changed: the function's whole name, the letters it is handed, and those of its structures.</summary>
    private void Imports_name_the_functions_answered()
    {
        const string Calls = """
            using System; using System.Text; using System.Runtime.InteropServices;
            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)] public struct Inner { [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 8)] public string Text; }
            [StructLayout(LayoutKind.Sequential)] public struct Told { public Inner In; [MarshalAs(UnmanagedType.LPStr)] public string Name; }
            [StructLayout(LayoutKind.Sequential)] public struct Other { public int X; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 8)] public string Text; }
            [StructLayout(LayoutKind.Sequential)] public struct Font { public int High; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Face; }
            public delegate int Each(ref Font font, Ping about, uint kind, IntPtr given);
            public delegate int Ping(Pong next);
            public delegate int Pong(Ping next);
            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)] public struct Read { [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 8)] public string Text; }
            public static class Program
            {
                [DllImport("user32.dll")] static extern int GetWindowText(IntPtr window, StringBuilder into, int most);
                [DllImport("user32", CharSet = CharSet.Auto, SetLastError = true)] static extern uint RegisterWindowMessage(string name);
                [DllImport("USER32.DLL", EntryPoint = "SetWindowTextA")] static extern bool Name(IntPtr window, [MarshalAs(UnmanagedType.LPStr)] string text);
                [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, char[] into, int most);
                [DllImport("user32.dll", EntryPoint = "GetClassName")] static extern int Raw(IntPtr window, byte[] into, int most);
                [DllImport("user32.dll")] static extern bool ReleaseCapture();
                [DllImport("kernel32.dll")] static extern IntPtr GetProcAddress(IntPtr module, string name);
                [DllImport("user32.dll")] static extern int SendMessage(IntPtr window, int message, int one, ref Told other);
                [DllImport("user32.dll", EntryPoint = "SendMessageW")] static extern int Whole(IntPtr window, int message, int one, ref Other other);
                [DllImport("mine.dll")] static extern int GetWindowTextLength(IntPtr window);
                [DllImport("uxtheme.dll", CharSet = CharSet.Auto)] static extern int SetWindowTheme(IntPtr window, string name, string part);
                [DllImport("user32.dll", ExactSpelling = true)] static extern int GetWindowTextLengthA(IntPtr window);
                [DllImport("user32.dll", EntryPoint = "GetWindowTextLength", ExactSpelling = true)] static extern int None(IntPtr window);
                [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int kind, Each each, IntPtr module, uint thread);
                [DllImport("user32.dll")] static extern int NothingAnswersThis(string text);
                public static int Main(string[] arguments) => 7;
            }
            """;
        const string Untouched = "Ansi";
        string answers = typeof(global::Passenger.Win32.Answers).Assembly.Location, path = Compiled("Imports", Calls), helpers = HelpersBuilt();
        Assert.Contains("GetWindowTextW", AppEdit.Make(path, path, helpers, starts: false, answers: answers), StringComparison.Ordinal);
        AssemblyLoadContext context = new("imports", isCollectible: true);
        try
        {
            using MemoryStream app = new(File.ReadAllBytes(path));
            Assembly read = context.LoadFromStream(app);
            Type program = read.GetType("Program")!;
            Assert.Equal(["GetWindowTextW Unicode", "RegisterWindowMessageW Unicode, says what failed", "SetWindowTextW Unicode", "GetClassNameW Unicode", $"GetClassNameA {Untouched}", $"ReleaseCapture {Untouched}", $"GetProcAddress {Untouched}", "SendMessageW Unicode",
                $"SendMessageW {Untouched}", $"GetWindowTextLength {Untouched}", "SetWindowTheme Unicode", "GetWindowTextLengthW Unicode", $"GetWindowTextLength {Untouched}", "SetWindowsHookExW Unicode", $"NothingAnswersThis {Untouched}"], program.GetMethods(BindingFlags.NonPublic | BindingFlags.Static).Select(method => method.GetCustomAttribute<System.Runtime.InteropServices.DllImportAttribute>())
                .OfType<System.Runtime.InteropServices.DllImportAttribute>().Select(import => $"{import.EntryPoint} {(import.CharSet is 0 or System.Runtime.InteropServices.CharSet.None ? Untouched : import.CharSet)}{(import.SetLastError ? ", says what failed" : string.Empty)}"));
            Assert.Equal([true, true, false, true, true], new[] { "Inner", "Told", "Other", "Font", "Read" }.Select(name => read.GetType(name)!.IsUnicodeClass));
            Assert.Equal([System.Runtime.InteropServices.UnmanagedType.LPWStr, System.Runtime.InteropServices.UnmanagedType.LPWStr], new[]
            {
                program.GetMethod("Name", BindingFlags.NonPublic | BindingFlags.Static)!.GetParameters()[1].GetCustomAttribute<System.Runtime.InteropServices.MarshalAsAttribute>()!.Value,
                read.GetType("Told")!.GetField("Name")!.GetCustomAttribute<System.Runtime.InteropServices.MarshalAsAttribute>()!.Value,
            });
        }
        finally
        {
            context.Unload();
        }
        Assert.True(AppEdit.Make(path, path, helpers, starts: false, answers: answers) is null, "an assembly changed already is changed again");
    }

    /// <summary>A structure whose texts another maker's library reads too: its letters and its size are that library's, and stay, every import that hands it over being given the function of such letters.</summary>
    private void A_structure_another_library_reads_stays()
    {
        const string Shared = """
            using System; using System.Runtime.InteropServices;
            [StructLayout(LayoutKind.Sequential)] public struct Font { public int High; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Face; }
            [StructLayout(LayoutKind.Sequential)] public struct Around { public Font In; }
            [StructLayout(LayoutKind.Sequential)] public struct Place { public int X; }
            public static class Program
            {
                [DllImport("mine.dll")] static extern int Print(ref Around around, ref Place at);
                [DllImport("gdi32.dll")] static extern IntPtr CreateFontIndirect(ref Font font);
                [DllImport("user32.dll")] static extern int SendMessage(IntPtr window, int message, int one, ref Place other);
                public static int Main(string[] arguments) => 7;
            }
            """;
        string answers = typeof(global::Passenger.Win32.Answers).Assembly.Location, path = Compiled("Shared", Shared), told = AppEdit.Make(path, path, HelpersBuilt(), starts: false, answers: answers)!;
        Assert.All(["CreateFontIndirectA", "SendMessageW"], name => Assert.Contains(name, told, StringComparison.Ordinal));
        using PEReader file = new(File.OpenRead(path));
        MetadataReader metadata = file.GetMetadataReader();
        Assert.Equal(["CreateFontIndirectA", "Print", "SendMessageW"], metadata.MethodDefinitions.Select(metadata.GetMethodDefinition).Where(each => (each.Attributes & MethodAttributes.PinvokeImpl) != 0).Select(each => metadata.GetString(each.GetImport().Name)).Order(StringComparer.Ordinal));
        Assert.Equal(["Around", "Font"], metadata.TypeDefinitions.Select(metadata.GetTypeDefinition).Where(each => (each.Attributes & TypeAttributes.LayoutMask) == TypeAttributes.SequentialLayout && (each.Attributes & TypeAttributes.StringFormatMask) == TypeAttributes.AnsiClass)
            .Select(each => metadata.GetString(each.Name)).Order(StringComparer.Ordinal));
    }

    /// <summary>Helpers for a library only some apps have: their own assembly takes those calls, the first the others, and a build that names all of them names these
    /// only where the app has that library.</summary>
    private void Two_assemblies_of_helpers_have_their_own_calls()
    {
        const string Client = "public sealed class Client(string text) { public string Text { get; set; } = text; }", More = """
            [assembly: System.Reflection.AssemblyVersion("5.6.7.8")]
            public static class More
            {
                [Passenger.WindowsForms.InsteadOf(typeof(Client), ".ctor")]
                public static Client Made(string text) => new("made of " + text);
            }
            """, With = """
            public static class Program { public static int Main(string[] arguments) => new Client("words").Text == "made of words" && System.IO.File.Exists("none") ? 5 : -1; }
            """;
        const string Second = "Passenger.WindowsForms.More";
        string first = HelpersBuilt(), client = Compiled("Client", Client, OutputKind.DynamicallyLinkedLibrary), more = Compiled(Second, More, OutputKind.DynamicallyLinkedLibrary, null, first, client), both = $"{first};{more}";
        string with = Compiled("With", With, OutputKind.ConsoleApplication, null, client), without = Compiled("Without", App);
        Assert.Contains(Second, AppEdit.Make(with, with, both, starts: true, names: true), StringComparison.Ordinal);
        Assert.DoesNotContain(Second, AppEdit.Make(without, without, both, starts: true, names: true), StringComparison.Ordinal);
        Assert.Equal([["Passenger.WindowsForms", Second], ["Passenger.WindowsForms"]], new[] { with, without }.Select(HelpersIn));
        AssemblyLoadContext context = new("two", isCollectible: true);
        try
        {
            foreach (string each in new[] { first, client, more })
            {
                using MemoryStream bytes = new(File.ReadAllBytes(each));
                context.LoadFromStream(bytes);
            }
            using MemoryStream app = new(File.ReadAllBytes(with));
            Assert.Equal(5, (int)context.LoadFromStream(app).EntryPoint!.Invoke(null, [Array.Empty<string>()])!);
        }
        finally
        {
            context.Unload();
        }
        string twice = Compiled(Second + ".Twice", More, OutputKind.DynamicallyLinkedLibrary, null, first, client);
        Assert.Contains(Second + ".Twice", Assert.Throws<EditException>(() => AppEdit.CallsOf(with, $"{both};{twice}")).Message, StringComparison.Ordinal);

        static string[] HelpersIn(string path)
        {
            using PEReader file = new(File.OpenRead(path));
            return [.. FormsBuild::Passenger.WindowsForms.Build.Helpers.In(file.GetMetadataReader()).Order(StringComparer.Ordinal)];
        }
    }

    /// <summary>.NET says of any of them that COM isn't supported and not of which, so each is handed over with its class, one inside another type and one made twice too.</summary>
    private void A_class_of_com_is_made_by_its_name()
    {
        const string One = "00024500-0000-0000-c000-000000000046", Two = "000209ff-0000-0000-c000-000000000046";
        string path = Compiled("Coms", $$"""
            using System.Runtime.InteropServices;
            [ComImport, Guid("{{One}}")] public class Sheets { }
            public static class Program
            {
                [ComImport, Guid("{{Two}}")] public class Words { }
                public class Plain { }
                public static int Main(string[] arguments) => new Sheets() is null && new Words() is null && new Sheets() is null && new Plain() is not null ? 6 : -1;
            }
            """);
        string helpers = HelpersBuilt();
        Assert.Equal(["new Sheets 2", "new Words 1"], AppEdit.CallsOf(path, helpers).Select(each => $"{each.Key} {each.Value}"));
        Assert.NotNull(AppEdit.Make(path, path, helpers, starts: true));
        (int code, string[] asked) = Run(path);
        Assert.Equal(6, code);
        Assert.Equal(["run", $"com Sheets {One}", $"com Words {Two}", $"com Sheets {One}"], asked);
        Assert.Empty(AppEdit.CallsOf(path, helpers));
    }

    private void Everything_else_stays()
    {
        string path = Compiled("Stays", App);
        byte[] before = File.ReadAllBytes(path);
        AppEdit.Make(path, path, HelpersBuilt(), starts: true);
        byte[] after = File.ReadAllBytes(path);
        using PEReader was = new(new MemoryStream(before)), now = new(new MemoryStream(after));
        (MetadataReader old, MetadataReader read) = (was.GetMetadataReader(), now.GetMetadataReader());
        SectionHeader code = was.PEHeaders.SectionHeaders[0];
        int changed = Enumerable.Range(code.PointerToRawData, code.SizeOfRawData).Count(at => before[at] != after[at]);
        const int CallsTimesBytes = 4 * 5, Header = 12;
        Assert.True(changed is > 0 and <= CallsTimesBytes + Header, $"{changed} bytes of the code's section are others for four calls and a start");
        Assert.Equal(old.GetGuid(old.GetModuleDefinition().Mvid), read.GetGuid(read.GetModuleDefinition().Mvid));
        foreach (MethodDefinitionHandle handle in old.MethodDefinitions)
        {
            (MethodDefinition one, MethodDefinition other) = (old.GetMethodDefinition(handle), read.GetMethodDefinition(handle));
            Assert.True(one.RelativeVirtualAddress == other.RelativeVirtualAddress && old.GetString(one.Name) == read.GetString(other.Name)
                && one.GetCustomAttributes().Select(each => old.GetCustomAttribute(each).Value).Select(old.GetBlobBytes).SelectMany(each => each).SequenceEqual(other.GetCustomAttributes().Select(each => read.GetCustomAttribute(each).Value).Select(read.GetBlobBytes).SelectMany(each => each)),
                $"{old.GetString(one.Name)} is not what it was");
        }
        Assert.True(was.ReadDebugDirectory().SequenceEqual(now.ReadDebugDirectory()), "its symbols are said to be others, so no breakpoint in it stops");
    }

    private void A_use_that_is_no_plain_call_is_known()
    {
        // A helper for Exception's constructor, which Named calls for its own object.
        string helpers = Compiled("Passenger.WindowsForms", Helpers.Replace("[InsteadOf(typeof(System.Environment)", "[InsteadOf(typeof(System.Exception), \".ctor\")] public static System.Exception Made(string text) { Asked.Add(\"made\"); return new System.Exception(text); }\n\n[InsteadOf(typeof(System.Environment)", StringComparison.Ordinal), OutputKind.DynamicallyLinkedLibrary);
        string path = Compiled("Uses", Uses);
        AppEdit.Make(path, path, helpers, starts: true);
        (int code, string[] asked) = Run(path);
        // An override whose own call of the one it overrides went to the helper would come back to itself for ever.
        Assert.Equal(["run", "line line", "exists e", "exists f"], asked);
        Assert.Equal(1, code);
    }

    private void Every_helper_is_named_where_asked()
    {
        string helpers = HelpersBuilt();
        string path = Compiled("Names", App);
        AppEdit.Make(path, path, helpers, starts: true, names: true);
        Assert.Equal(42, Run(path, "x", "y").Code);
        AssemblyLoadContext context = new("named", isCollectible: true);
        try
        {
            using MemoryStream stands = new(File.ReadAllBytes(helpers)), app = new(File.ReadAllBytes(path));
            Assembly standing = context.LoadFromStream(stands);
            Module module = context.LoadFromStream(app).ManifestModule;
            using PEReader file = new(File.OpenRead(path));
            // Resolved as the runtime resolves a call: by the name, in the assembly it says, with the very types it takes.
            string[] named = [.. FormsBuild::Passenger.WindowsForms.Build.Helpers.NamedBy(file.GetMetadataReader()).Values.Select(token => module.ResolveMethod(token)!.Name).Order(StringComparer.Ordinal)];
            Assert.Equal([.. standing.GetType("Passenger.WindowsForms.Stands")!.GetMethods(BindingFlags.Public | BindingFlags.Static).Select(method => method.Name).Append("Run").Order(StringComparer.Ordinal)], named);
        }
        finally
        {
            context.Unload();
        }
        string plain = Compiled("PlainNamed", "public static class C { public static int Two => 2; }", OutputKind.DynamicallyLinkedLibrary);
        Assert.True(AppEdit.Make(plain, plain, helpers, starts: false, names: true) is not null && AppEdit.IsEdited(plain), "a library that calls nothing of the kind is given no names, so a call typed into it as it runs goes to Windows");
    }

    /// <summary>A mark says whether its member is virtual, on which it depends where an override's own call goes; and a helper is no code
    /// of the person's, whose Step Into at the call they wrote goes past it.</summary>
    [Fact]
    public void Every_helper_says_rightly_what_it_stands_in_for_and_is_stepped_over()
    {
        List<string> wrong = [];
        foreach (MethodInfo helper in typeof(global::Passenger.WindowsForms.InsteadOfAttribute).Assembly.GetTypes().SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)))
        {
            foreach (global::Passenger.WindowsForms.InsteadOfAttribute mark in helper.GetCustomAttributes<global::Passenger.WindowsForms.InsteadOfAttribute>())
            {
                Type[] taken = [.. helper.GetParameters().Select(each => each.ParameterType)];
                MethodBase? member = mark.Member == ".ctor" ? mark.Type.GetConstructor(taken) : mark.Type.GetMethod(mark.Member, BindingFlags.Public | BindingFlags.Static, taken)
                    ?? (taken is [{ } first, .. Type[] rest] && first == mark.Type ? mark.Type.GetMethod(mark.Member, BindingFlags.Public | BindingFlags.Instance, rest) : null);
                bool isVirtual = member is MethodInfo { IsVirtual: true, IsFinal: false } && !mark.Type.IsSealed;
                if (member is null || isVirtual != mark.IsVirtual)
                {
                    wrong.Add($"{helper.Name} for {mark.Type}.{mark.Member}: {(member is null ? "no such member takes that" : $"virtual is {isVirtual}")}");
                }
                if (helper.DeclaringType!.GetCustomAttribute<System.Diagnostics.DebuggerNonUserCodeAttribute>() is null)
                {
                    wrong.Add($"{helper.DeclaringType} is not marked [DebuggerNonUserCode]");
                }
            }
        }
        Assert.True(wrong.Count == 0, string.Join('\n', wrong));
    }

    /// <summary>Edits as the compiler works them out while an app runs, one after another: the calls in their code go where the build has
    /// the app's go, each name told by its number across every edit before it.</summary>
    private void Edits_go_where_the_calls_go()
    {
        const string First = "public static class P { public static bool Ask(string path) => path.Length > 0; public static int Main(string[] a) => Ask(\"a\") ? 1 : 0; }";
        string second = First.Replace("path.Length > 0;", "Once(path); static bool Once(string path) => System.IO.File.Exists(path);", StringComparison.Ordinal);
        string third = second.Replace("Once(path); static", "Twice(path).Length > 0 && Once(path); static string Twice(string path) => System.Environment.GetFolderPath(System.Environment.SpecialFolder.Desktop) + path; static", StringComparison.Ordinal);
        string helpers = HelpersBuilt();
        string compiled = Compiled("Edits", First), path = Path.Combine(folder, "changed", "Edits.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.Copy(helpers, Path.Combine(folder, "changed", Path.GetFileName(helpers)));
        AppEdit.Make(compiled, path, helpers, starts: true, names: true);
        using PEReader file = new(new MemoryStream(File.ReadAllBytes(path)));
        Dictionary<string, int> named = FormsBuild::Passenger.WindowsForms.Build.Helpers.NamedBy(file.GetMetadataReader());
        int exists = named.Single(each => each.Key.Contains(".Exists(", StringComparison.Ordinal)).Value, known = named.Single(each => each.Key.Contains(".Folder(", StringComparison.Ordinal)).Value;
        Guid module = file.GetMetadataReader().GetGuid(file.GetMetadataReader().GetModuleDefinition().Mvid);
        ChangedAssembly changed = ChangedAssembly.Of(path, module)!;

        CSharpCompilation was = Compilation("Edits", First), now = Compilation("Edits", second), last = Compilation("Edits", third);
        (byte[] metadata, byte[] code, EmitBaseline next) = Difference(Baseline(was, path), was, now);
        byte[] through = changed.Through([.. metadata], [.. code]);
        Assert.True(Calls(through, exists) == 1 && Calls(code, exists) == 0, "the first edit's call goes to Windows' own");
        changed.Commit();
        (metadata, code, _) = Difference(next, now, last);
        through = changed.Through([.. metadata], [.. code]);
        // Of the first edit's method, unchanged since, the compiler gives nothing again.
        Assert.True(Calls(through, exists) == 0 && Calls(through, known) == 1, "the second edit's call goes to Windows' own, or another's goes in its place");
        const int BytesOfOne = 5;
        Assert.True(through.Zip(code).Count(each => each.First != each.Second) <= BytesOfOne, "more than the call is changed");

        // One the program never took: what comes after it is numbered as if it had.
        changed.Discard();
        ChangedAssembly without = ChangedAssembly.Of(path, module)!;
        Assert.Throws<EditException>(() => without.Through([.. metadata], [.. code]));
        // One worked out against the assembly as it was compiled, whose tables end before the names the build added.
        (metadata, code, _) = Difference(Baseline(was, compiled), was, now);
        Assert.Throws<EditException>(() => without.Through([.. metadata], [.. code]));

        static int Calls(byte[] code, int token) => Enumerable.Range(0, code.Length - 4).Count(at => code[at] == 0x28 && BitConverter.ToInt32(code, at + 1) == token);
    }

    /// <summary>Hot Reload asks at every edit of every program, a web app's of many megabytes too, whether its build changed it.</summary>
    private void A_program_with_nothing_changed_is_not_read()
    {
        const int Size = 8 << 20, Edits = 20;
        string own = Path.Combine(folder, "ordinary"), app = Path.Combine(own, "App.dll");
        Directory.CreateDirectory(own);
        File.WriteAllBytes(app, new byte[Size]);
        Guid module = Guid.NewGuid();
        (int asked, long read) = Asked();
        Assert.True(asked == 0 && read < Size / 8, $"{Edits} edits to a program without the helpers asked for its module {asked} times and allocated {read:N0} bytes");
        // One that has them, its assembly left as it was all the same: read once.
        File.Copy(HelpersBuilt(), Path.Combine(own, "Passenger.WindowsForms.dll"));
        (_, read) = Asked();
        Assert.True(read < 2 * Size, $"{Edits} edits to an assembly the build left as it was allocated {read:N0} bytes");

        (int, long) Asked()
        {
            ChangedAssemblies changed = new();
            int modules = 0;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < Edits; i++)
            {
                changed.Take([own]);
                Assert.Null(changed.Of(app, () => { modules++; return module; }));
                Assert.Null(changed.Known(module));
            }
            return (modules, GC.GetAllocatedBytesForCurrentThread() - before);
        }
    }

    private static EmitBaseline Baseline(CSharpCompilation compilation, string path) =>
        EmitBaseline.CreateInitialBaseline(compilation, ModuleMetadata.CreateFromImage(File.ReadAllBytes(path)), _ => default, _ => default, hasPortableDebugInformation: true);

    /// <summary>What the compiler gives for an edit to P.Ask.</summary>
    private static (byte[] Metadata, byte[] Code, EmitBaseline Next) Difference(EmitBaseline baseline, CSharpCompilation before, CSharpCompilation after)
    {
        SemanticEdit edit = new(SemanticEditKind.Update, Asks(before), Asks(after));
        using MemoryStream metadata = new(), code = new(), symbols = new();
        EmitDifferenceResult made = after.EmitDifference(baseline, [edit], _ => false, metadata, code, symbols, TestContext.Current.CancellationToken);
        Assert.True(made.Success, string.Join('\n', made.Diagnostics));
        return (metadata.ToArray(), code.ToArray(), made.Baseline!);

        static ISymbol Asks(CSharpCompilation compilation) => compilation.GetTypeByMetadataName("P")!.GetMembers("Ask").Single();
    }

    private void Bytes_that_look_like_a_call_are_left()
    {
        const string Holds = "using System.Threading; public static class P { public static long L() => 0x{0:X}L; public static int Main(string[] a) { new Thread(() => { }).SetApartmentState(ApartmentState.MTA); return L() == 0x{0:X}L ? 7 : 8; } }";
        string helpers = HelpersBuilt();
        string path = Compiled("Looks", Holds.Replace("{0:X}", "7000000000000001", StringComparison.Ordinal));
        long call;
        using (PEReader file = new(File.OpenRead(path)))
        {
            MetadataReader metadata = file.GetMetadataReader();
            MemberReferenceHandle called = metadata.MemberReferences.Single(each => metadata.GetString(metadata.GetMemberReference(each).Name) == "SetApartmentState");
            const byte CallVirtual = 0x6F;
            call = 0x7000000000000000 | ((long)MetadataTokens.GetToken(called) << 8) | CallVirtual;
        }
        path = Compiled("Looks", Holds.Replace("{0:X}", call.ToString("X", System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal));
        AppEdit.Make(path, path, helpers, starts: true);
        (int code, string[] asked) = Run(path);
        Assert.True(code == 7 && asked is ["run", "state MTA"], $"a number of the app's own was taken for a call: {code}, {string.Join(", ", asked)}");
    }

    private void One_needing_nothing_is_not_written()
    {
        string helpers = HelpersBuilt();
        string path = Compiled("Twice", App);
        AppEdit.Make(path, path, helpers, starts: true);
        Assert.True(AppEdit.IsEdited(path) && AppEdit.CallsOf(path, helpers).Count == 0, "one changed is not known for it");
        string plain = Compiled("Plain", "public static class C { public static int Two => 2; }", OutputKind.DynamicallyLinkedLibrary);
        byte[] before = File.ReadAllBytes(plain);
        Assert.True(AppEdit.Make(plain, plain, helpers, starts: false) is null && File.ReadAllBytes(plain).SequenceEqual(before), "a library with nothing to change was written again");
    }

    private void One_signed_is_left()
    {
        using RSACryptoServiceProvider key = new(1024);
        byte[] pair = key.ExportCspBlob(includePrivateParameters: false);
        // A public key as an assembly holds it: the algorithms of its signature and its hash before the key itself.
        byte[] held = [0x00, 0x24, 0x00, 0x00, 0x04, 0x80, 0x00, 0x00, .. BitConverter.GetBytes(pair.Length), .. pair];
        string path = Compiled("Signed", App, options: options => options.WithCryptoPublicKey([.. held]).WithPublicSign(true));
        Assert.NotNull(AppEdit.WhyNot(path));
        Assert.Null(AppEdit.WhyNot(Compiled("Unsigned", App)));
        Assert.NotEmpty(AppEdit.CallsOf(path, HelpersBuilt()));
    }

    private void One_nearly_full_is_whole()
    {
        // Names of a thousand letters, as many as nearly fill 64 KB, and one that takes the last of them past it from try to try.
        const int Names = 64, Longest = 1000, Shortest = 300, Step = 50, Tries = 14;
        string most = string.Join(", ", Enumerable.Range(0, Names).Select(each => $"n{each:00}".PadRight(Longest, 'n')));
        string helpers = HelpersBuilt();
        int refused = 0;
        for (int i = 0; i < Tries; i++)
        {
            string path = Compiled($"Full{i}", App + $"public class Long {{ public int {most}, {new string('m', Shortest + (i * Step))}; }}");
            try
            {
                AppEdit.Make(path, path, helpers, starts: true);
            }
            catch (EditException)
            {
                refused++;
            }
            if (AppEdit.IsEdited(path))
            {
                Assert.Equal(41, Run(path, "x").Code);
            }
        }
        Assert.True(refused is > 0 and < Tries, $"{refused} of {Tries} were refused: none of them stands at the edge this is about");
    }
}
