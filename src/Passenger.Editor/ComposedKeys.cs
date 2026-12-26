using System.Reflection;
using System.Runtime.CompilerServices;

namespace Passenger.Editor;

/// <summary>Letters a dead key or the Compose key makes on Linux, where the desktop's input method is asked about each key, as IBus is, which GNOME
/// always runs. Xlib has composed them by then, by the person's own sequences too, and hands each on as a key of no code: IBus takes that and gives
/// nothing back, so it isn't asked about one. To go once a carried Avalonia doesn't ask either (AvaloniaUI/Avalonia#23155).</summary>
public static class ComposedKeys
{
    private const string Factories = "Avalonia.FreeDesktop.IX11InputMethodFactory, Avalonia.FreeDesktop";

    /// <summary>Stands before the input method Avalonia found as its platform started, if it found one; why it can't, else null.</summary>
    public static string? Keep() => OperatingSystem.IsLinux() ? Stand() : null;

    internal static string? Stand() =>
        Type.GetType(Factories) is { } factories && PlatformServices.Stand(factories, found => found is Before ? null : Over(factories, found)) ? null
            : "Letters made by dead keys may be lost where IBus runs: Avalonia keeps its input methods another way now";

    /// <summary>One of Avalonia's own interfaces, answered as the object behind it does but for a key of no code.</summary>
    public static object Over(Type answers, object found)
    {
        object before = DispatchProxy.Create(answers, typeof(Before));
        ((Before)before).Found = found;
        return before;
    }

    /// <summary>Stands before an input method, and before what makes one for each window.</summary>
    internal class Before : DispatchProxy
    {
        public object? Found { get; set; }

        protected override object? Invoke(MethodInfo? asked, object?[]? with)
        {
            if (asked is { Name: "HandleEventAsync" } && with is [_, _, 0])
            {
                return new ValueTask<bool>(false);
            }
            object? answer = asked!.Invoke(Found, BindingFlags.DoNotWrapExceptions, null, with, null);
            // A window's input method comes as two: what is told of the text, and what is asked of keys.
            return answer is ITuple { Length: 2 } both && both[1] is { } control
                ? Activator.CreateInstance(asked.ReturnType, both[0], Over(asked.ReturnType.GetGenericArguments()[1], control))
                : answer;
        }
    }
}
