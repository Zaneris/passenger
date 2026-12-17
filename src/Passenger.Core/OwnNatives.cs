using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

namespace Passenger.Core;

/// <summary>A helper's own natives (a previewer's Skia and HarfBuzz), which its .deps.json names: the runtime looks for a
/// library beside the helper host first, where a published Passenger may carry the app's own of another version, and asks
/// the helper's resolver only where it finds none there. One the helper's build left out as the same as the app's is the
/// app's (<see cref="AppCopies"/>).</summary>
public static class OwnNatives
{
    /// <summary>Each assembly's libraries taken from the helper's own, else the app's it took, before any of them is called.</summary>
    public static void Use(params Assembly[] assemblies)
    {
        AssemblyDependencyResolver own = new((Assembly.GetEntryAssembly() ?? typeof(OwnNatives).Assembly).Location);
        AppCopies app = AppCopies.Given;
        foreach (Assembly assembly in assemblies)
        {
            NativeLibrary.SetDllImportResolver(assembly, (name, _, _) =>
                (own.ResolveUnmanagedDllToPath(name) ?? app.Native(name)) is { } path ? NativeLibrary.Load(path) : IntPtr.Zero);
        }
    }
}
