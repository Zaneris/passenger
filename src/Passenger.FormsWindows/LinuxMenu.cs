using Passenger.Win32;
using Tmds.DBus.Protocol;

namespace Passenger.FormsWindows;

/// <summary>An icon's menu for a panel that shows such menus itself, as Ubuntu's does and tells the program of no right click: the rows of
/// the program's own, by the interface panels know (com.canonical.dbusmenu), asked of the program each time it opens.</summary>
internal sealed class LinuxMenu(IconKey icon) : IPathMethodHandler
{
    public const string At = "/MenuBar";

    private const string Menu = "com.canonical.dbusmenu", Properties = "org.freedesktop.DBus.Properties";

    private static readonly ReadOnlyMemory<byte> Described = """
        <interface name="com.canonical.dbusmenu">
          <method name="GetLayout"><arg type="i" direction="in"/><arg type="i" direction="in"/><arg type="as" direction="in"/><arg type="u" direction="out"/><arg type="(ia{sv}av)" direction="out"/></method>
          <method name="GetGroupProperties"><arg type="ai" direction="in"/><arg type="as" direction="in"/><arg type="a(ia{sv})" direction="out"/></method>
          <method name="Event"><arg type="i" direction="in"/><arg type="s" direction="in"/><arg type="v" direction="in"/><arg type="u" direction="in"/></method>
          <method name="AboutToShow"><arg type="i" direction="in"/><arg type="b" direction="out"/></method>
          <signal name="LayoutUpdated"><arg type="u"/><arg type="i"/></signal>
          <property name="Version" type="u" access="read"/><property name="Status" type="s" access="read"/><property name="TextDirection" type="s" access="read"/>
        </interface>
        """u8.ToArray();

    private IReadOnlyList<IconMenuRow> rows = [];
    private uint revision = 1;

    public string Path => At;

    public bool HandlesChildPaths => false;

    /// <summary>Reads the program's rows; whether there is a menu at all.</summary>
    public async Task<bool> ReadAsync(int? opens)
    {
        if (await Tray.MenuAsync(icon, opens) is not { } now)
        {
            return false;
        }
        if (Written(now) != Written(rows))
        {
            (rows, revision) = (now, revision + 1);
        }
        return true;
    }

    private static string Written(IEnumerable<IconMenuRow> of) => string.Join('\n', of.Select(row => $"{row.Id} {row.Text} {row.IsEnabled} {row.IsChecked} {row.IsLine} [{Written(row.Rows)}]"));

    public async ValueTask HandleMethodAsync(MethodContext context)
    {
        if (context.IsDBusIntrospectRequest)
        {
            context.ReplyIntrospectXml([Described], ReadOnlySpan<string>.Empty);
            return;
        }
        switch (context.Request.InterfaceAsString, context.Request.MemberAsString)
        {
            case (Menu, "GetLayout"):
                Layout(context);
                break;
            case (Menu, "GetGroupProperties"):
                Group(context);
                break;
            case (Menu, "AboutToShow"):
                uint before = revision;
                // A row's own menu is filled as it opens too.
                int opens = context.Request.GetBodyReader().ReadInt32();
                if (opens == 0 || Find(opens) is { Rows.Count: > 0 })
                {
                    await ReadAsync(opens);
                }
                using (MessageWriter shows = context.CreateReplyWriter("b"))
                {
                    shows.WriteBool(revision != before);
                    context.Reply(shows.CreateMessage());
                }
                break;
            case (Menu, "Event"):
                Happened(context);
                break;
            case (Properties, "Get"):
                Property(context);
                break;
            case (Properties, "GetAll"):
                using (MessageWriter all = context.CreateReplyWriter("a{sv}"))
                {
                    all.WriteDictionary(All);
                    context.Reply(all.CreateMessage());
                }
                break;
            default:
                context.ReplyUnknownMethodError();
                break;
        }
    }

    private static Dictionary<string, VariantValue> All => new() { ["Version"] = 3u, ["Status"] = "normal", ["TextDirection"] = "ltr" };

    private static void Property(MethodContext context)
    {
        Reader reader = context.Request.GetBodyReader();
        reader.ReadString();
        if (All.TryGetValue(reader.ReadString(), out VariantValue value))
        {
            using MessageWriter writer = context.CreateReplyWriter("v");
            writer.WriteVariant(value);
            context.Reply(writer.CreateMessage());
            return;
        }
        context.ReplyError("org.freedesktop.DBus.Error.UnknownProperty", "no such property");
    }

    private void Layout(MethodContext context)
    {
        IconMenuRow root = Find(context.Request.GetBodyReader().ReadInt32()) ?? Root;
        VariantValue[] held = [.. root.Rows.Select(Whole)];
        using MessageWriter writer = context.CreateReplyWriter("u(ia{sv}av)");
        writer.WriteUInt32(revision);
        writer.WriteStructureStart();
        writer.WriteInt32(root.Id);
        writer.WriteDictionary(Told(root));
        writer.WriteArray(held);
        context.Reply(writer.CreateMessage());
    }

    private void Group(MethodContext context)
    {
        IconMenuRow[] asked = [.. context.Request.GetBodyReader().ReadArrayOfInt32().Select(Find).OfType<IconMenuRow>()];
        using MessageWriter writer = context.CreateReplyWriter("a(ia{sv})");
        ArrayStart start = writer.WriteArrayStart(DBusType.Struct);
        foreach (IconMenuRow row in asked)
        {
            writer.WriteStructureStart();
            writer.WriteInt32(row.Id);
            writer.WriteDictionary(Told(row));
        }
        writer.WriteArrayEnd(start);
        context.Reply(writer.CreateMessage());
    }

    private void Happened(MethodContext context)
    {
        Reader reader = context.Request.GetBodyReader();
        (int id, string what) = (reader.ReadInt32(), reader.ReadString());
        if (what == "clicked")
        {
            Tray.Choose(icon, id);
        }
        using MessageWriter writer = context.CreateReplyWriter(null!);
        context.Reply(writer.CreateMessage());
    }

    private IconMenuRow Root => new(0, string.Empty) { Rows = rows };

    private IconMenuRow? Find(int id) => id == 0 ? Root : In(rows, id);

    private static IconMenuRow? In(IEnumerable<IconMenuRow> of, int id) => of.Select(row => row.Id == id ? row : In(row.Rows, id)).FirstOrDefault(row => row is not null);

    private static VariantValue Whole(IconMenuRow row) => VariantValue.Struct(row.Id, new Dict<string, VariantValue>(Told(row)).AsVariantValue(), new Array<VariantValue>(row.Rows.Select(Whole)).AsVariantValue());

    private static Dictionary<string, VariantValue> Told(IconMenuRow row)
    {
        Dictionary<string, VariantValue> told = [];
        if (row.IsLine)
        {
            told["type"] = "separator";
            return told;
        }
        (told["label"], told["enabled"], told["visible"]) = (Label(row.Text), row.IsEnabled, true);
        if (row.IsChecked is { } isChecked)
        {
            (told["toggle-type"], told["toggle-state"]) = ("checkmark", isChecked ? 1 : 0);
        }
        if (row.Rows.Count > 0 || row.Id == 0)
        {
            told["children-display"] = "submenu";
        }
        return told;
    }

    /// <summary>A text as these panels take it, an underline before its letter where Windows has a &amp;.</summary>
    private static string Label(string text)
    {
        const char Kept = '\u0001';
        return text.Replace("_", "__", StringComparison.Ordinal).Replace("&&", Kept.ToString(), StringComparison.Ordinal).Replace('&', '_').Replace(Kept, '&');
    }
}
