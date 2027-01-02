using System.Reflection;
using System.Reflection.Emit;
using Microsoft.VisualBasic;
using Passenger.WindowsForms;

namespace Passenger.UnitTests.Forms;

/// <summary>Visual Basic's Dir, by which a loop goes through a folder and another call goes on: each thread and each assembly has its own. On Windows .NET itself answers.</summary>
public sealed class VisualBasicDirTests
{
    [Fact]
    public void Each_thread_goes_through_its_own_folder()
    {
        using Folders folders = new();
        List<string?> names = [VisualBasicFiles.Dir(Path.Combine(folders.One, "*"), FileAttribute.Normal)], others = [];
        Thread beside = new(() => others.AddRange([VisualBasicFiles.Dir(Path.Combine(folders.Other, "*"), FileAttribute.Normal), VisualBasicFiles.Dir()]));
        beside.Start();
        beside.Join();
        names.AddRange([VisualBasicFiles.Dir(), VisualBasicFiles.Dir(), VisualBasicFiles.Dir()]);
        Assert.Equal(["x.txt", "y.txt"], others);
        Assert.Equal(["a.txt", "b.txt", "c.txt", null], names);
    }

    [Fact]
    public void A_library_that_asks_inside_an_apps_loop_has_a_folder_of_its_own()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "On Windows all of it goes to Visual Basic's own through one assembly");
        using Folders folders = new();
        List<string?> names = [VisualBasicFiles.Dir(Path.Combine(folders.One, "*"), FileAttribute.Normal)];
        Assert.Equal("x.txt", Library()(Path.Combine(folders.Other, "*"), FileAttribute.Normal));
        names.AddRange([VisualBasicFiles.Dir(), VisualBasicFiles.Dir(), VisualBasicFiles.Dir()]);
        Assert.Equal(["a.txt", "b.txt", "c.txt", null], names);
    }

    [Fact]
    public void A_folder_that_is_not_there_leaves_the_loop_before_as_it_is()
    {
        using Folders folders = new();
        Assert.Equal("a.txt", VisualBasicFiles.Dir(Path.Combine(folders.One, "*"), FileAttribute.Normal));
        Assert.Equal(string.Empty, VisualBasicFiles.Dir(Path.Combine(folders.One, "none", "*"), FileAttribute.Normal));
        Assert.Equal("b.txt", VisualBasicFiles.Dir());
    }

    /// <summary>A method of another assembly that does nothing but ask.</summary>
    private static Func<string, FileAttribute, string?> Library()
    {
        Type[] takes = [typeof(string), typeof(FileAttribute)];
        TypeBuilder type = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("Library"), AssemblyBuilderAccess.Run).DefineDynamicModule("Library").DefineType("Asks", TypeAttributes.Public);
        MethodBuilder method = type.DefineMethod("Dir", MethodAttributes.Public | MethodAttributes.Static, typeof(string), takes);
        ILGenerator code = method.GetILGenerator();
        code.Emit(OpCodes.Ldarg_0);
        code.Emit(OpCodes.Ldarg_1);
        code.Emit(OpCodes.Call, typeof(VisualBasicFiles).GetMethod(nameof(VisualBasicFiles.Dir), takes)!);
        code.Emit(OpCodes.Ret);
        return type.CreateType().GetMethod("Dir")!.CreateDelegate<Func<string, FileAttribute, string?>>();
    }

    private sealed class Folders : IDisposable
    {
        private readonly string all = Directory.CreateTempSubdirectory("basic-dir-").FullName;

        public Folders()
        {
            foreach (string file in new[] { "one/a.txt", "one/b.txt", "one/c.txt", "other/x.txt", "other/y.txt" })
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(all, file))!);
                File.Create(Path.Combine(all, file)).Dispose();
            }
        }

        public string One => Path.Combine(all, "one");

        public string Other => Path.Combine(all, "other");

        public void Dispose() => Directory.Delete(all, recursive: true);
    }
}
