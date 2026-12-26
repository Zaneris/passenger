using System.Collections;
using System.ComponentModel;
using System.Reflection;
using Passenger.Win32;

namespace Passenger.FormsLayer;

/// <summary>The menu a program has given an icon of its (NotifyIcon.ContextMenuStrip), read off Windows Forms' own objects for a desktop
/// that shows such menus itself. The host has no Windows Forms to name in its code, so each is asked for by its name.</summary>
internal static class IconMenus
{
    private const string Forms = "System.Windows.Forms", Items = "Items", Held = "DropDownItems";

    /// <summary>The rows shown last, by their numbers, for a press on one.</summary>
    private static readonly Dictionary<int, object> Shown = [];

    /// <summary>The rows as they are now, the program having been told that the menu opens, as it may fill it only then; null where the icon has
    /// no menu. For the thread of the icon's window.</summary>
    public static IReadOnlyList<IconMenuRow>? Rows(nint window, bool opens)
    {
        if (StripOf(window) is not { } strip)
        {
            return null;
        }
        Shown.Clear();
        CancelEventArgs opening = new();
        if (opens)
        {
            Run(strip, "OnOpening", opening);
        }
        return opening.Cancel ? [] : RowsOf(strip, Items);
    }

    /// <summary>A person chose a row.</summary>
    public static void Chosen(int id)
    {
        if (Shown.TryGetValue(id, out object? item))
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

    private static List<IconMenuRow> RowsOf(object holder, string held)
    {
        List<IconMenuRow> rows = [];
        foreach (object item in Of<IEnumerable>(holder, held) ?? Array.Empty<object>())
        {
            if (Of<object>(item, "Available") is not true)
            {
                continue;
            }
            int id = Shown.Count + 1;
            Shown[id] = item;
            bool isRow = item.GetType().GetProperty("Checked") is not null;
            rows.Add(new IconMenuRow(id, Of<string>(item, "Text") ?? string.Empty)
            {
                IsEnabled = Of<object>(item, "Enabled") is true, IsChecked = isRow && (Of<object>(item, "Checked") is true || Of<object>(item, "CheckOnClick") is true) ? Of<object>(item, "Checked") is true : null,
                IsLine = item.GetType().Name == "ToolStripSeparator", Rows = isRow ? RowsOf(item, Held) : [],
            });
        }
        return rows;
    }

    private static T? Of<T>(object holder, string property) where T : class =>
        holder.GetType().GetProperties().Where(each => each.Name == property && each.GetIndexParameters().Length == 0).Select(each => each.GetValue(holder)).FirstOrDefault() as T;
}
