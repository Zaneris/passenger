using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Passenger.WindowsForms;

/// <summary>COM's classes by their numbers, as an app asks for Excel or another program's: none is registered here, which it learns as on a Windows where that program isn't
/// installed. There is a type for any number, and making one of it fails; .NET gives no type at all here, which no app looks for.</summary>
[DebuggerNonUserCode]
public static class ComClasses
{
    [InsteadOf(typeof(Type), nameof(Type.GetTypeFromCLSID))]
    public static Type? GetTypeFromCLSID(Guid clsid) => OperatingSystem.IsWindows() ? Type.GetTypeFromCLSID(clsid) : new Unregistered(clsid);

    [InsteadOf(typeof(Type), nameof(Type.GetTypeFromCLSID))]
    public static Type? GetTypeFromCLSID(Guid clsid, bool throwOnError) => OperatingSystem.IsWindows() ? Type.GetTypeFromCLSID(clsid, throwOnError) : new Unregistered(clsid);

    [InsteadOf(typeof(Type), nameof(Type.GetTypeFromCLSID))]
    public static Type? GetTypeFromCLSID(Guid clsid, string? server) => OperatingSystem.IsWindows() ? Type.GetTypeFromCLSID(clsid, server) : new Unregistered(clsid);

    [InsteadOf(typeof(Type), nameof(Type.GetTypeFromCLSID))]
    public static Type? GetTypeFromCLSID(Guid clsid, string? server, bool throwOnError) => OperatingSystem.IsWindows() ? Type.GetTypeFromCLSID(clsid, server, throwOnError) : new Unregistered(clsid);

    /// <summary>What C# writes for "new" of a class of COM's whose types are built into the app.</summary>
    [InsteadOf(typeof(Marshal), nameof(Marshal.GetTypeFromCLSID))]
    public static Type? OfMarshal(Guid clsid) => OperatingSystem.IsWindows() ? Marshal.GetTypeFromCLSID(clsid) : new Unregistered(clsid);

    [InsteadOf(typeof(Activator), nameof(Activator.CreateInstance))]
    public static object? CreateInstance(Type type) => Missing(type) is { } missing ? throw missing.Fails() : Activator.CreateInstance(type);

    [InsteadOf(typeof(Activator), nameof(Activator.CreateInstance))]
    public static object? CreateInstance(Type type, bool nonPublic) => Missing(type) is { } missing ? throw missing.Fails() : Activator.CreateInstance(type, nonPublic);

    [InsteadOf(typeof(Activator), nameof(Activator.CreateInstance))]
    public static object? CreateInstance(Type type, params object?[]? args) => Missing(type) is { } missing ? throw missing.Fails() : Activator.CreateInstance(type, args);

    /// <summary>"new" of a class the app declares as one of COM's ([ComImport]), which its build has call this: .NET would say here that COM isn't supported, and not of what.</summary>
    public static T New<T>() where T : class => Missing(typeof(T)) is { } missing ? throw missing.Fails() : Activator.CreateInstance<T>();

    private static Unregistered? Missing(Type type) => type as Unregistered ?? (type.IsImport && !OperatingSystem.IsWindows() ? new Unregistered(type.GUID, type.FullName) : null);

    /// <summary>The type of a class nobody has registered, as Windows' .NET has it: an object of COM's with the number asked for.</summary>
    /// <param name="declared">What the app calls it, where it does.</param>
    private sealed class Unregistered(Guid number, string? declared = null) : TypeDelegator(typeof(object))
    {
        private const string Kind = "__ComObject";

        public override Guid GUID => number;

        public override string Name => Kind;

        public override string FullName => $"{Namespace}.{Kind}";

        protected override bool IsCOMObjectImpl() => true;

        /// <summary>What making one ends in, in the words of .NET on Windows.</summary>
        public COMException Fails()
        {
            const int NotRegistered = unchecked((int)0x80040154);
            string asked = number.ToString("B", CultureInfo.InvariantCulture).ToUpperInvariant();
            App.Tell($"the class {(declared is null ? asked : $"{declared} {asked}")} of COM's isn't here, as no program's is: making one fails, as on a Windows without the program it is of");
            return new COMException($"Retrieving the COM class factory for component with CLSID {asked} failed due to the following error: 80040154 Class not registered (0x80040154 (REGDB_E_CLASSNOTREG)).", NotRegistered);
        }
    }
}
