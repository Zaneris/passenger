using System.ComponentModel.Design;
using System.IO;
using System.Reflection;
using Passenger.Core;

namespace Passenger.WinFormsDesigner;

/// <summary>The licences of controls as a design asks for them, here and through the surface's own context, which asks
/// <see cref="Designer"/>'s type resolution. A library's licence files lie beside its copy as Passenger starts the designer
/// (<see cref="LicenceFiles"/>), where .NET's own provider looks on Windows; elsewhere, as it joins folder and file with a backslash,
/// it is told of a folder that names them so.</summary>
internal sealed class DesignLicences : DesigntimeLicenseContext, ITypeResolutionService
{
    /// <summary>Where a provider looks for the licence of a control of an assembly; null for beside the assembly itself.</summary>
    public static string? PathOf(AssemblyName name, string? location) => !OperatingSystem.IsWindows() && Path.GetDirectoryName(location) is { Length: > 0 } folder
        && Directory.EnumerateFiles(folder, LicenceFiles.Elsewhere + "*.lic").Any() ? Path.Combine(folder, LicenceFiles.Folder, name.Name + ".dll") : null;

    public override object? GetService(Type type) => type == typeof(ITypeResolutionService) ? this : base.GetService(type);

    public string? GetPathOfAssembly(AssemblyName name) =>
        PathOf(name, AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => !a.IsDynamic && a.GetName().Name == name.Name)?.Location);

    public Assembly? GetAssembly(AssemblyName name) => null;

    public Assembly? GetAssembly(AssemblyName name, bool throwOnError) => null;

    public Type? GetType(string name) => null;

    public Type? GetType(string name, bool throwOnError) => null;

    public Type? GetType(string name, bool throwOnError, bool ignoreCase) => null;

    public void ReferenceAssembly(AssemblyName name)
    {
    }
}
