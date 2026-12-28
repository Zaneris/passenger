using System.Reflection;
using System.Text;
using Passenger.Core;

namespace Passenger.WpfPreview;

/// <summary>The assemblies the project references, as the app has them: the previewer runs in the copy of the build under the
/// app's configuration, so .NET Framework finds each as for the app. One a library's build names in a version no
/// configuration redirects is the one there, as the app that uses the library redirects it. Those that may declare XAML
/// namespaces are loaded before any XAML is read, as .NET's previewer does.</summary>
internal static class ProjectAssemblies
{
    private const string Definition = "XmlnsDefinitionAttribute";

    public static void Take(Assembly project, string folder)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (_, asked) =>
            Path.Combine(folder, new AssemblyName(asked.Name).Name + ".dll") is { } file && File.Exists(file) ? Assembly.LoadFrom(file) : null;
        foreach (string file in Directory.EnumerateFiles(folder, "*.dll"))
        {
            try
            {
                // Its name among an assembly's own is found with nothing of it loaded, Latin-1 keeping each byte a character.
                if (Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(file)).Contains(Definition))
                {
                    Assembly.Load(AssemblyName.GetAssemblyName(file));
                }
            }
            catch (Exception error) when (error is IOException or BadImageFormatException or UnauthorizedAccessException)
            {
                StandardOutput.Log.WriteLine($"{file}, which declares XAML namespaces, did not load: {error.Message}");
            }
        }
    }
}
