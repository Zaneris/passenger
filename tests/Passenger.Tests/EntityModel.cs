using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests;

/// <summary>A small model of Entity Framework 6 (.edmx), an order and its lines, with the templates Entity Framework's tools put under one
/// and its library from the package cache.</summary>
internal static class EntityModel
{
    public static string Text { get; } = File.ReadAllText(Path.Combine(Debuggees.Root, "tests", "Passenger.Tests", "EntityFramework", "Shop.edmx"));

    public static string Library { get; } = Path.Combine(AvaloniaApp.Metadata("NuGetPackageRoot"), "entityframework", AvaloniaApp.Metadata("EntityFrameworkVersion"), "lib", "net45", "EntityFramework.dll");

    /// <summary>One of Entity Framework's templates, over Shop.edmx.</summary>
    public static string Template(string name) => File.ReadAllText(Path.Combine(Debuggees.Root, "tests", "Passenger.Tests", "EntityFramework", name)).Replace("$edmxInputFile$", "Shop.edmx", StringComparison.Ordinal);

    public static void CopyLibrary(string to)
    {
        Directory.CreateDirectory(to);
        File.Copy(Library, Path.Combine(to, Path.GetFileName(Library)));
    }
}
