using System.Collections;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Reflection;
using Passenger.Win32;

namespace Passenger.FormsLayer;

/// <summary>The menu a program has given an icon of its (NotifyIcon.ContextMenuStrip), read off Windows Forms' own objects for a desktop
/// that shows such menus itself. The host has no Windows Forms to name in its code, so each is asked for by its name.</summary>
internal static class IconMenus
{
    private const string Forms = "System.Windows.Forms", Items = "Items", Held = "DropDownItems";

    /// <summary>The rows of an icon's menu shown last, by their numbers, for a press on one: a row keeps its number for as long as it is there.</summary>
    private sealed class Shown
    {
        private int last;

        public Dictionary<int, object> Items { get; private set; } = [];

        private Dictionary<object, int> numbers = new(ReferenceEqualityComparer.Instance);

        /// <summary>Numbers rows, of which those not met again are forgotten.</summary>
        public T Read<T>(Func<Func<object, int>, T> reads)
        {
            (Dictionary<object, int> before, Items, numbers) = (numbers, [], new(ReferenceEqualityComparer.Instance));
            return reads(item =>
            {
                int id = before.TryGetValue(item, out int held) ? held : ++last;
                (Items[id], numbers[item]) = (item, id);
                return id;
            });
        }
    }

    /// <summary>Those of each icon, by its window.</summary>
    private static readonly ConcurrentDictionary<nint, Shown> Icons = new();

    /// <summary>The rows as they are now, the program having been told that the menu <paramref name="opens"/> (0), or that of the row of that number, as it may fill it only then; null where
    /// the icon has no menu. For the thread of the icon's window.</summary>
    public static IReadOnlyList<IconMenuRow>? Rows(nint window, int? opens)
    {
        if (StripOf(window) is not { } strip)
        {
            Icons.TryRemove(window, out _);
            return null;
        }
        Shown shown = Icons.GetOrAdd(window, _ => new Shown());
        CancelEventArgs opening = new();
        if (opens == 0)
        {
            Run(strip, "OnOpening", opening);
        }
        else if (opens is int id && shown.Items.TryGetValue(id, out object? row))
        {
            // As Windows Forms does before it shows one: the row is told, then its menu.
            Run(row, "OnDropDownShow", EventArgs.Empty);
            if (Of<object>(row, "DropDown") is { } menu)
            {
                Run(menu, "OnOpening", new CancelEventArgs());
            }
        }
        return opening.Cancel ? [] : shown.Read(number => RowsOf(strip, Items, number));
    }

    /// <summary>A person chose a row of an icon's menu.</summary>
    public static void Chosen(nint window, int id)
    {
        if (Icons.TryGetValue(window, out Shown? shown) && shown.Items.TryGetValue(id, out object? item))
        {
            Run(item, "PerformClick");
        }
    }

    /// <summary>Runs code of the program's; what it throws goes where Windows Forms takes what a handler throws.</summary>
    private static void Run(object on, string method, params object[] with)
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        try
        {
            on.GetType().GetMethod(method, Any, [.. with.Select(each => each.GetType())])?.Invoke(on, BindingFlags.DoNotWrapExceptions, null, with, null);
        }
        catch (Exception e)
        {
            Type.GetType($"{Forms}.Application, {Forms}")?.GetMethod("OnThreadException")?.Invoke(null, BindingFlags.DoNotWrapExceptions, null, [e], null);
        }
    }

    /// <summary>The window of an icon is one Windows Forms made for it, which knows the icon.</summary>
    private static object? StripOf(nint window)
    {
        object? made = Type.GetType($"{Forms}.NativeWindow, {Forms}")?.GetMethod("FromHandle", [typeof(nint)])?.Invoke(null, [window]);
        object? icon = made?.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic).Select(field => field.GetValue(made)).FirstOrDefault(held => held?.GetType().Name == "NotifyIcon");
        return icon is null ? null : Of<object>(icon, "ContextMenuStrip");
    }

    private static List<IconMenuRow> RowsOf(object holder, string held, Func<object, int> number)
    {
        List<IconMenuRow> rows = [];
        foreach (object item in Of<IEnumerable>(holder, held) ?? Array.Empty<object>())
        {
            if (Of<object>(item, "Available") is not true)
            {
                continue;
            }
            int id = number(item);
            bool isRow = item.GetType().GetProperty("Checked") is not null;
            rows.Add(new IconMenuRow(id, Of<string>(item, "Text") ?? string.Empty)
            {
                IsEnabled = Of<object>(item, "Enabled") is true, IsChecked = isRow && (Of<object>(item, "Checked") is true || Of<object>(item, "CheckOnClick") is true) ? Of<object>(item, "Checked") is true : null,
                IsLine = item.GetType().Name == "ToolStripSeparator", Rows = isRow ? RowsOf(item, Held, number) : [],
            });
        }
        return rows;
    }

    private static T? Of<T>(object holder, string property) where T : class =>
        holder.GetType().GetProperties().Where(each => each.Name == property && each.GetIndexParameters().Length == 0).Select(each => each.GetValue(holder)).FirstOrDefault() as T;
}
