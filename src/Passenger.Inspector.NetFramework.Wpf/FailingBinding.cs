using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Data;

namespace Passenger.Inspector.Wpf;

/// <summary>The binding a line of WPF's binding trace is about. .NET Framework has no BindingDiagnostics, but its trace raises
/// an event of its own with a line's parts, the binding among them, right before it writes the line on the same thread. A
/// .NET Framework without that event leaves a failure its words alone.</summary>
[DebuggerNonUserCode]
internal static class FailingBinding
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    [ThreadStatic]
    private static BindingExpressionBase? next;

    private static Action? leave;

    public static void Follow()
    {
        if (typeof(Window).Assembly.GetType("MS.Internal.TraceData")?.GetField("_avTrace", Any)?.GetValue(null) is not { } trace
            || trace.GetType().GetEvent("TraceExtraMessages", Any) is not { EventHandlerType: { } handler } raised
            || Delegate.CreateDelegate(handler, typeof(FailingBinding).GetMethod(nameof(Told), Any)!, throwOnBindFailure: false) is not { } told)
        {
            InspectorTrace.Step("WPF's binding trace names no binding here: a failure is read from its words");
            return;
        }
        raised.GetAddMethod(nonPublic: true)!.Invoke(trace, [told]);
        leave = () => raised.GetRemoveMethod(nonPublic: true)!.Invoke(trace, [told]);
    }

    public static void Leave() => leave?.Invoke();

    /// <summary>The binding of the line written now, once.</summary>
    public static BindingExpressionBase? Taken()
    {
        BindingExpressionBase? taken = next;
        next = null;
        return taken;
    }

    private static void Told(object line, object?[]? parts, int from) => next = parts?.OfType<BindingExpressionBase>().FirstOrDefault();
}
