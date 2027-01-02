using System.Reflection;
using Avalonia;

namespace Passenger.Editor;

/// <summary>The services Avalonia's platform registered as it started, in the registry its reference assemblies leave out,
/// which is reached by its members' names.</summary>
public static class PlatformServices
{
    /// <summary>Puts what <paramref name="before"/> makes of a service in its place, leaving it where that gives none, or where
    /// the platform has no such service; false where Avalonia keeps its services another way now.</summary>
    public static bool Stand(Type service, Func<object, object?> before)
    {
        Type kept = typeof(AvaloniaLocator);
        if (kept.GetProperty("CurrentMutable")?.GetValue(null) is not { } services || kept.GetMethod("GetService", [typeof(Type)]) is not { } gives
            || kept.GetMethod("Bind")?.MakeGenericMethod(service) is not { } binds)
        {
            return false;
        }
        if (gives.Invoke(services, [service]) is { } found && before(found) is { } standing)
        {
            object binding = binds.Invoke(services, null)!;
            binding.GetType().GetMethod("ToConstant")!.MakeGenericMethod(service).Invoke(binding, [standing]);
        }
        return true;
    }
}
