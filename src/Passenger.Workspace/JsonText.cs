using System.Diagnostics.CodeAnalysis;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Passenger.Core;
using Passenger.Text;
using System.Runtime.CompilerServices;

namespace Passenger.Workspace;

/// <summary>A JSON file changed as text where its values stand (launchSettings.json's profiles, an AppHost's appsettings.json
/// and user secrets, a solution filter's projects): a value replaced where it is, a member added after its object's last
/// and an item after its array's last, indented as they are, one taken out with its line, the comments and trailing commas
/// .NET's readers take kept, every other character as it was.</summary>
public static partial class JsonText
{
    internal static readonly JsonSerializerOptions Written = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Whether a text reads as JSON: its document, else where and why it does not.</summary>
    internal static bool TryRead(string text, [NotNullWhen(true)] out Node? root, [NotNullWhen(false)] out Words? problem)
    {
        try
        {
            (root, problem) = (new Reader(text).Document(), null);
            return true;
        }
        catch (MalformedException unreadable)
        {
            (root, problem) = (null, unreadable.Why);
            return false;
        }
    }

    /// <summary>A text's document whose root is an object; null with why where it does not read as JSON or its root is no
    /// object.</summary>
    private static (Node? Root, Words? Problem) ObjectRoot(string text) =>
        !TryRead(text, out Node? root, out Words? unread) ? (null, NotJson(unread))
        : root.Kind != Kind.Object ? (null, RootNotObject)
        : (root, null);

    /// <summary>A text's document; null where it does not read as JSON.</summary>
    internal static Node? Read(string text) => TryRead(text, out Node? root, out _) ? root : null;

    /// <summary>The line (from 1) a member stands on, at its path from the root, or the nearest member holding it that the
    /// text has; the first where the text does not read as JSON or has none.</summary>
    public static int LineOf(string text, IReadOnlyList<string> path)
    {
        int at = 0;
        Node? holder = Read(text);
        foreach (string name in path)
        {
            if (holder?.Member(name) is not { } member)
            {
                break;
            }
            (at, holder) = (member.Start, member.Value);
        }
        return new LineStarts(text).LineOf(at) + 1;
    }

    /// <summary>The text with an entry of an object member of its root set (appsettings.json's <c>Parameters</c>'
    /// <c>password</c>), the member made when the root has none, or with a member of the root set when no entry is given;
    /// null with why when the text does not read as JSON or its root is no object.</summary>
    public static (string? Text, Words? Problem) SetInRoot(string text, string property, string? entry, JsonNode? value)
    {
        (Node? root, Words? problem) = ObjectRoot(text);
        if (root is null)
        {
            return (null, problem);
        }
        Layout layout = new(text, Unit(text, root));
        return (entry is null ? layout.Set(root, property, value) : layout.SetEntry(root, property, entry, value), null);
    }

    /// <summary>The text with a configuration key set (appsettings.json's <c>Payments</c> → <c>ApiKey</c>): each section the
    /// text holds as an object followed (its name's letter case aside, as configuration reads keys), a key written whole at a
    /// level (<c>"Payments:ApiKey"</c>, as user secrets keep them) set where it stands, the first section it lacks made with
    /// the rest under it, a level in each, as the file indents, a section given as an object laid out (<see cref="Laid"/>);
    /// null with why when the text does not read as JSON, its root is no object or a section is a value.</summary>
    public static (string? Text, Words? Problem) SetKey(string text, IReadOnlyList<string> path, JsonNode? value)
    {
        (Node? root, Words? problem) = ObjectRoot(text);
        if (root is null)
        {
            return (null, problem);
        }
        Layout layout = new(text, Unit(text, root));
        Node holder = root;
        for (int i = 0; i < path.Count; i++)
        {
            string rest = string.Join(':', path.Skip(i));
            if (holder.Members.LastOrDefault(m => m.Name.Equals(rest, StringComparison.OrdinalIgnoreCase)) is { } whole)
            {
                return (value is JsonObject ? layout.RewriteLaid(whole.Value, value) : layout.Set(holder, whole.Name, value), null);
            }
            if (i == path.Count - 1 || holder.Members.LastOrDefault(m => m.Name.Equals(path[i], StringComparison.OrdinalIgnoreCase)) is not { } section)
            {
                return (value is JsonObject ? layout.Add(holder, path[i], Within(path, i, value)) : layout.SetNested(holder, [.. path.Skip(i)], value), null);
            }
            if (section.Value.Kind != Kind.Object)
            {
                return (null, KeyIsValue(Words.Verbatim(string.Join(':', path.Take(i + 1)))));
            }
            holder = section.Value;
        }
        return (text, null);
    }

    /// <summary>The text with a member a path of members from its root names set (an agent's <c>mcpServers</c>,
    /// <c>passenger</c>), names taken as written: its value laid out (<see cref="Laid"/>) where one stands, else added after
    /// its object's last, each object the path lacks made around it; a null value takes the member out with its line, and
    /// changes nothing where the path does not reach one. Null with why when the text does not read as JSON, or its root or a
    /// member on the path is no object.</summary>
    public static (string? Text, Words? Problem) SetMember(string text, IReadOnlyList<string> path, JsonNode? value)
    {
        (Node? root, Words? problem) = ObjectRoot(text);
        if (root is null)
        {
            return (null, problem);
        }
        Layout layout = new(text, Unit(text, root));
        Node holder = root;
        for (int i = 0; i < path.Count; i++)
        {
            if (holder.Member(path[i]) is not { } member)
            {
                if (value is null)
                {
                    return (text, null);
                }
                return (layout.Add(holder, path[i], Within(path, i, value)), null);
            }
            if (i == path.Count - 1)
            {
                return (value is null ? layout.Set(holder, path[i], null) : layout.RewriteLaid(member.Value, value), null);
            }
            if (member.Value.Kind != Kind.Object)
            {
                return (null, MemberNotObject(Words.Verbatim(path[i])));
            }
            holder = member.Value;
        }
        return (text, null);
    }

    /// <summary>A value within an object for each name of a path after the one at <paramref name="at"/>.</summary>
    private static JsonNode Within(IReadOnlyList<string> path, int at, JsonNode value)
    {
        JsonNode made = value.DeepClone();
        for (int j = path.Count - 1; j > at; j--)
        {
            made = new JsonObject { [path[j]] = made };
        }
        return made;
    }

    /// <summary>The text with an item put after the last of an array a path of members from its root names (a solution
    /// filter's <c>solution</c>, <c>projects</c>), as its items are laid out; a member the path lacks made, with the rest under
    /// it, as the file indents. Null with why when the text does not read as JSON, its root or a member on the path is no
    /// object, or the last no array.</summary>
    public static (string? Text, Words? Problem) AddToArray(string text, IReadOnlyList<string> path, JsonNode item)
    {
        (Node? root, Node? holder, int reached, Words? problem) = ArrayAt(text, path);
        if (root is null || holder is null)
        {
            return (null, problem);
        }
        Layout layout = new(text, Unit(text, root));
        if (reached == path.Count)
        {
            return (layout.Append(holder, item), null);
        }
        return (layout.Add(holder, path[reached], Within(path, reached, new JsonArray(item.DeepClone()))), null);
    }

    /// <summary>The text with each item of an array a path of members from its root names (a solution filter's
    /// <c>solution</c>, <c>projects</c>) as <paramref name="change"/> answers for it: the item it was given kept as written,
    /// another written where it stands, null taken out with its line. A null item, or one .NET does not read, is kept
    /// unasked, and an array the path does not reach changes nothing. Null with why when the text does not read as JSON,
    /// its root or a member on the path is no object, or the last no array.</summary>
    public static (string? Text, Words? Problem) ChangeItems(string text, IReadOnlyList<string> path, Func<JsonNode, JsonNode?> change)
    {
        (Node? root, Node? array, int reached, Words? problem) = ArrayAt(text, path);
        if (root is null || array is null)
        {
            return (null, problem);
        }
        if (reached < path.Count)
        {
            return (text, null);
        }
        List<(int Index, JsonNode? Value)> changes = [];
        for (int i = 0; i < array.Items.Count; i++)
        {
            Node item = array.Items[i];
            if (Read(text[item.Start..item.End]) is { } read && change(read) is var now && !ReferenceEquals(now, read))
            {
                changes.Add((i, now));
            }
        }
        string unit = Unit(text, root);
        // From the last to the first, each read again where it stands now: those before it are where they were.
        for (int c = changes.Count - 1; c >= 0; c--)
        {
            Node items = ArrayAt(text, path).Holder!;
            Layout layout = new(text, unit);
            text = changes[c].Value is { } value ? layout.Rewrite(items.Items[changes[c].Index], value) : layout.Remove(items, changes[c].Index);
        }
        return (text, null);

        static JsonNode? Read(string item)
        {
            try
            {
                return JsonNode.Parse(item, documentOptions: LenientJson.Document);
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }

    /// <summary>The text with the array a path of members names (the root for none) holding these items in order, each with
    /// its place as read (-1 for new): one read kept where it <paramref name="holds"/> its value, else written in its place,
    /// one left out taken out where <paramref name="isItem"/> takes it for one of the list, a new one put last, each laid out
    /// as the file lays its items; the array written anew where those read come in another order, made where the path lacks
    /// it. Null with why for a text that does not read as JSON or whose path is no array.</summary>
    public static (string? Text, Words? Problem) ItemsInPlace(string text, IReadOnlyList<string> path, IReadOnlyList<(int Read, JsonObject Value)> items,
        Func<string, bool> isItem, Func<string, JsonObject, bool> holds)
    {
        (Node? root, Node? array, int reached, Words? problem) = Located(text, path);
        if (root is null || array is null)
        {
            return (null, problem);
        }
        string eol = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        string unit = path.Count == 0 ? ItemUnit(text, array) : Unit(text, root);
        JsonArray Whole() => new([.. items.Select(i => (JsonNode)i.Value.DeepClone())]);
        if (reached < path.Count)
        {
            JsonNode made = Whole();
            for (int j = path.Count - 1; j > reached; j--)
            {
                made = new JsonObject { [path[j]] = made };
            }
            return (new Layout(text, unit).Add(array, path[reached], made), null);
        }
        Dictionary<int, JsonObject> byIndex = [];
        List<int> read = [];
        bool[] taken = new bool[items.Count];
        for (int p = 0; p < items.Count; p++)
        {
            if (items[p].Read is >= 0 and int at && at < array.Items.Count && byIndex.TryAdd(at, items[p].Value))
            {
                read.Add(at);
                taken[p] = true;
            }
        }
        // A new item goes after the last read: one before an item read, or those read in another order, is another order.
        if (!read.SequenceEqual(read.Order()) || !taken.SkipWhile(t => t).All(t => !t))
        {
            return path.Count == 0 ? (Laid(Whole(), unit, eol), null) : (new Layout(text, unit).RewriteLaid(array, Whole()), null);
        }
        string written = text;
        // From the last item to the first, each read again where it stands now: those before it are where they were.
        for (int i = array.Items.Count - 1; i >= 0; i--)
        {
            Node now = Located(written, path).Holder!;
            Layout layout = new(written, unit);
            Node item = now.Items[i];
            string itemText = written[item.Start..item.End];
            if (!byIndex.TryGetValue(i, out JsonObject? value))
            {
                if (isItem(itemText))
                {
                    written = layout.Remove(now, i);
                }
            }
            else if (!holds(itemText, value))
            {
                written = layout.RewriteLaid(item, value);
            }
        }
        for (int p = read.Count; p < items.Count; p++)
        {
            // Those read are the first, in order: the rest are new here.
            written = new Layout(written, unit).AppendLaid(Located(written, path).Holder!, items[p].Value);
        }
        return (written, null);
    }

    /// <summary>The array a path of members names as <see cref="ArrayAt"/> finds it, or for no path the root, which is to be one.</summary>
    private static (Node? Root, Node? Holder, int Reached, Words? Problem) Located(string text, IReadOnlyList<string> path)
    {
        if (path.Count > 0)
        {
            return ArrayAt(text, path);
        }
        if (!TryRead(text, out Node? root, out Words? unread))
        {
            return (null, null, 0, NotJson(unread));
        }
        return root.Kind == Kind.Array ? (root, root, 0, null) : (null, null, 0, RootNotList);
    }

    /// <summary>The text's root and the array a path of members from it names, or the object holding the first member the
    /// path lacks, with how many of the path's members it reached; no root, with why, when the text does not read as JSON,
    /// its root or a member on the path is no object, or the last no array.</summary>
    private static (Node? Root, Node? Holder, int Reached, Words? Problem) ArrayAt(string text, IReadOnlyList<string> path)
    {
        (Node? root, Words? problem) = ObjectRoot(text);
        if (root is null)
        {
            return (null, null, 0, problem);
        }
        Node holder = root;
        for (int i = 0; i < path.Count; i++)
        {
            if (holder.Member(path[i]) is not { } member)
            {
                return (root, holder, i, null);
            }
            if (i == path.Count - 1)
            {
                return member.Value.Kind == Kind.Array ? (root, member.Value, path.Count, null) : (null, null, i, MemberNotList(Words.Verbatim(path[i])));
            }
            if (member.Value.Kind != Kind.Object)
            {
                return (null, null, i, MemberNotObject(Words.Verbatim(path[i])));
            }
            holder = member.Value;
        }
        return (null, null, 0, RootNotList);
    }

    /// <summary>A value written as dotnet new lays out launchSettings.json: each member and item of an object or array on a
    /// line of its own, a level of <paramref name="unit"/> in from the line holding it (which stands at <paramref name="indent"/>).</summary>
    public static string Laid(JsonNode? value, string unit = "  ", string eol = "\n", string indent = "") => value switch
    {
        JsonObject { Count: > 0 } members => "{" + string.Concat(members.Select((member, i) =>
            $"{eol}{indent}{unit}{JsonSerializer.Serialize(member.Key, Written)}: {Laid(member.Value, unit, eol, indent + unit)}{(i < members.Count - 1 ? "," : string.Empty)}"))
            + $"{eol}{indent}}}",
        JsonArray { Count: > 0 } items => "[" + string.Concat(items.Select((item, i) =>
            $"{eol}{indent}{unit}{Laid(item, unit, eol, indent + unit)}{(i < items.Count - 1 ? "," : string.Empty)}")) + $"{eol}{indent}]",
        _ => value?.ToJsonString(Written) ?? "null",
    };

    /// <summary>One level of the file's indentation: what its root's first property stands in from the root's own line,
    /// else two spaces, as dotnet new writes launchSettings.json.</summary>
    internal static string Unit(string text, Node root) => UnitBelow(text, root.Start, root.Members.FirstOrDefault()?.Start);

    /// <summary>One level of the indentation of a file whose root is an array: what its first item stands in from the
    /// array's own line, else two spaces.</summary>
    internal static string ItemUnit(string text, Node array) => UnitBelow(text, array.Start, array.Items.FirstOrDefault()?.Start);

    /// <summary>What a container's first entry stands in from the container's own line, else two spaces.</summary>
    private static string UnitBelow(string text, int container, int? first)
    {
        if (first is { } start && !Layout.SameLine(text, container, start))
        {
            string inner = TextNavigation.IndentOf(text, start);
            string outer = TextNavigation.IndentOf(text, container);
            if (inner.Length > outer.Length && inner.StartsWith(outer, StringComparison.Ordinal))
            {
                return inner[outer.Length..];
            }
        }
        return "  ";
    }

    /// <summary>The changes made in the text as it is laid out: its line break, its unit of indentation, and each object's
    /// own way of holding its members (each on a line of its own, or on the object's line).</summary>
    internal sealed class Layout
    {
        private readonly string eol;
        private readonly string unit;
        private string text;

        public Layout(string text, string unit)
        {
            this.text = text;
            this.unit = unit;
            eol = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        }

        public string Set(Node holder, string name, JsonNode? value)
        {
            Member? member = holder.Member(name);
            if (value is null)
            {
                return member is null ? text : Remove(holder, member);
            }
            string written = value.ToJsonString(Written);
            return member is null ? Insert(holder, name, written) : Replace(member.Value.Start, member.Value.End, written);
        }

        /// <summary>A member set whose value is the rest of a key's sections, each an object a level in from the one holding it.</summary>
        public string SetNested(Node holder, IReadOnlyList<string> names, JsonNode? value)
        {
            if (names.Count == 1)
            {
                return Set(holder, names[0], value);
            }
            string indent = MemberIndent(holder);
            string written = value?.ToJsonString(Written) ?? "null";
            for (int i = names.Count - 1; i >= 1; i--)
            {
                string inner = indent + string.Concat(Enumerable.Repeat(unit, i));
                written = $"{{{eol}{inner}{Quoted(names[i])}: {written}{eol}{indent}{string.Concat(Enumerable.Repeat(unit, i - 1))}}}";
            }
            return Insert(holder, names[0], written);
        }

        public string SetEntry(Node holder, string name, string entry, JsonNode? value)
        {
            Member? member = holder.Member(name);
            if (member?.Value is { Kind: Kind.Object } entries)
            {
                return Set(entries, entry, value);
            }
            if (value is null)
            {
                return text;
            }
            string one = $"{Quoted(entry)}: {value.ToJsonString(Written)}";
            string written = Lined(holder)
                ? $"{{{eol}{MemberIndent(holder)}{unit}{one}{eol}{MemberIndent(holder)}}}"
                : $"{{ {one} }}";
            return member is null ? Insert(holder, name, written) : Replace(member.Value.Start, member.Value.End, written);
        }

        /// <summary>A member added after the object's last, its value laid out (<see cref="Laid"/>) a level in from it where
        /// the object holds its members on lines of their own or holds none, else written on the object's line as the
        /// others are.</summary>
        public string Add(Node holder, string name, JsonNode value)
        {
            if (holder.Members.Count == 0 && SameLine(text, holder.Start, holder.Close) && IsBlank(holder.Start + 1, holder.Close))
            {
                string outer = TextNavigation.IndentOf(text, holder.Start);
                return Replace(holder.Start + 1, holder.Close, $"{eol}{outer}{unit}{Quoted(name)}: {Laid(value, unit, eol, outer + unit)}{eol}{outer}");
            }
            return Insert(holder, name, Lined(holder) ? Laid(value, unit, eol, MemberIndent(holder)) : value.ToJsonString(Written));
        }

        /// <summary>An item put after the array's last, on a line of its own indented as the others where they have lines
        /// of their own, else on the array's line; the last's trailing comma, if it has one, kept as the new one's. An empty
        /// array on one line holds it on a line of its own, a level in from the array's line.</summary>
        public string Append(Node array, JsonNode item) => Put(array, item.ToJsonString(Written));

        /// <summary>A member put after the object's last, on a line of its own indented as the others where they have
        /// lines of their own, else on the object's line; the last's trailing comma, if it has one, kept as the new one's.</summary>
        private string Insert(Node holder, string name, string written)
        {
            string member = $"{Quoted(name)}: {written}";
            if (holder.Members.Count == 0)
            {
                return SameLine(text, holder.Start, holder.Close)
                    ? IsBlank(holder.Start + 1, holder.Close) ? Replace(holder.Start + 1, holder.Close, $" {member} ") : Replace(holder.Close, holder.Close, $"{member} ")
                    : Replace(holder.Start + 1, holder.Start + 1, $"{eol}{TextNavigation.IndentOf(text, holder.Start)}{unit}{member}");
            }
            Member last = holder.Members[^1];
            return PutAfter(last.Value.End, last.Comma, Lined(holder), TextNavigation.IndentOf(text, last.Start), member);
        }

        /// <summary>An entry's text put after the last, which ends at <paramref name="end"/>, its comma at <paramref name="comma"/>
        /// (-1 for none), on a line of its own where the others have one: past the comments on the last's line, which are the
        /// last's, and so on a line of its own after a "//" in any case.</summary>
        private string PutAfter(int end, int comma, bool lined, string indent, string written)
        {
            int after = comma >= 0 ? comma + 1 : end;
            int told = PastComments(after, out bool toLineEnd);
            string between = comma >= 0 ? string.Empty : ",";
            string trailing = comma >= 0 ? "," : string.Empty;
            return lined || toLineEnd
                ? Replace(after, told, $"{between}{text[after..told]}{eol}{(lined ? indent : indent + unit)}{written}{trailing}")
                : Replace(told, told, $"{between} {written}{trailing}");
        }

        /// <summary>The end of the last comment that starts on a place's line with nothing but white space before it, the place
        /// itself where none does; <paramref name="toLineEnd"/> where it is a "//", which takes the rest of its line.</summary>
        private int PastComments(int from, out bool toLineEnd)
        {
            toLineEnd = false;
            int past = from;
            int at = from;
            while (at < text.Length)
            {
                if (text[at] is ' ' or '\t')
                {
                    at++;
                }
                else if (string.CompareOrdinal(text, at, "//", 0, 2) == 0)
                {
                    toLineEnd = true;
                    return text.AsSpan(at).IndexOfAny('\r', '\n') is >= 0 and int line ? at + line : text.Length;
                }
                else if (string.CompareOrdinal(text, at, "/*", 0, 2) == 0)
                {
                    past = at = text.IndexOf("*/", at + 2, StringComparison.Ordinal) + 2;
                }
                else
                {
                    break;
                }
            }
            return past;
        }

        /// <summary>Whether a stretch of the text holds white space alone, no comment.</summary>
        private bool IsBlank(int from, int to) => text.AsSpan(from, to - from).IsWhiteSpace();

        /// <summary>An array's item written in its place.</summary>
        public string Rewrite(Node item, JsonNode value) => Replace(item.Start, item.End, value.ToJsonString(Written));

        /// <summary>An array's item written in its place, laid out (<see cref="Laid"/>) from the line it stands on.</summary>
        public string RewriteLaid(Node item, JsonNode value) => Replace(item.Start, item.End, Laid(value, unit, eol, TextNavigation.IndentOf(text, item.Start)));

        /// <summary>An item put after the array's last as <see cref="Append"/> puts one, laid out (<see cref="Laid"/>) from the
        /// line it is put on where it has a line of its own.</summary>
        public string AppendLaid(Node array, JsonNode item)
        {
            (bool lined, string indent) = Placing(array);
            return Put(array, lined ? Laid(item, unit, eol, indent) : item.ToJsonString(Written));
        }

        /// <summary>Whether an item put after an array's last goes on a line of its own, and the indentation it takes there.</summary>
        private (bool Lined, string Indent) Placing(Node array) => array.Items.Count > 0
            ? (!SameLine(text, array.Start, array.Items[0].Start), TextNavigation.IndentOf(text, array.Items[^1].Start))
            : (true, TextNavigation.IndentOf(text, array.Start) + unit);

        /// <summary>An item's text put after the array's last (<see cref="Append"/>).</summary>
        private string Put(Node array, string written)
        {
            (bool lined, string indent) = Placing(array);
            if (array.Items.Count == 0)
            {
                string outer = TextNavigation.IndentOf(text, array.Start);
                return SameLine(text, array.Start, array.Close)
                    ? IsBlank(array.Start + 1, array.Close) ? Replace(array.Start + 1, array.Close, $"{eol}{indent}{written}{eol}{outer}") : Replace(array.Close, array.Close, $"{written} ")
                    : Replace(array.Start + 1, array.Start + 1, $"{eol}{indent}{written}");
            }
            Node last = array.Items[^1];
            return PutAfter(last.End, last.Comma, lined, indent, written);
        }

        /// <summary>An array's item taken out as <see cref="Cut"/> takes one.</summary>
        public string Remove(Node array, int index)
        {
            Node item = array.Items[index];
            return Cut(array, array.Items.Count, item.Start, item.End, item.Comma, index > 0 ? array.Items[index - 1].Comma : -1);
        }

        private string Remove(Node holder, Member member)
        {
            int index = holder.Members.IndexOf(member);
            return Cut(holder, holder.Members.Count, member.Start, member.Value.End, member.Comma, index > 0 ? holder.Members[index - 1].Comma : -1);
        }

        /// <summary>A member or item (from <paramref name="start"/> to <paramref name="end"/>) taken out with its comma, and where
        /// it has a line of its own, with that line; the last without a comma of its own takes the one before it
        /// (<paramref name="before"/>); the only one leaves its object or array empty. Every comment stays, those above it and
        /// on its line too, as none says which entry it is about.</summary>
        private string Cut(Node holder, int count, int start, int end, int comma, int before)
        {
            int past = comma >= 0 ? comma + 1 : end;
            if (count == 1 && IsBlank(holder.Start + 1, start) && IsBlank(past, holder.Close))
            {
                return Replace(holder.Start + 1, holder.Close, string.Empty);
            }
            bool takesBefore = comma < 0 && before >= 0;
            if (takesBefore && IsBlank(before + 1, start) && PastComments(end, out _) == end)
            {
                return Replace(before, end, string.Empty);
            }
            (start, end) = WithItsLine(start, past);
            Replace(start, end, string.Empty);
            return takesBefore ? Replace(before, before + 1, string.Empty) : text;
        }

        /// <summary>The stretch to take out for an entry: its whole line with the line's break where it is alone there, else the
        /// entry and the blanks after it.</summary>
        private (int Start, int End) WithItsLine(int start, int end)
        {
            int lineStart = TextNavigation.LineStart(text, start);
            if (text.AsSpan(lineStart, start - lineStart).IsWhiteSpace())
            {
                int rest = end;
                while (rest < text.Length && text[rest] is ' ' or '\t')
                {
                    rest++;
                }
                if (rest == text.Length || text[rest] is '\r' or '\n')
                {
                    return (lineStart, rest < text.Length && text[rest] == '\r' && rest + 1 < text.Length && text[rest + 1] == '\n' ? rest + 2 : Math.Min(rest + 1, text.Length));
                }
            }
            while (end < text.Length && text[end] is ' ' or '\t')
            {
                end++;
            }
            return (start, end);
        }

        private string Replace(int start, int end, string with) => text = string.Concat(text.AsSpan(0, start), with, text.AsSpan(end));

        /// <summary>Whether an object holds its members on lines of their own (its first is not on its brace's line).</summary>
        private bool Lined(Node holder) => holder.Members.Count > 0 ? !SameLine(text, holder.Start, holder.Members[0].Start) : !SameLine(text, holder.Start, holder.Close);

        /// <summary>Where a member of an object stands: as its others do, else a level in from the object's line.</summary>
        private string MemberIndent(Node holder) => holder.Members.Count > 0 ? TextNavigation.IndentOf(text, holder.Members[^1].Start) : TextNavigation.IndentOf(text, holder.Start) + unit;

        public static bool SameLine(string text, int from, int to) => text.AsSpan(from, to - from).IndexOfAny('\r', '\n') < 0;

        private static string Quoted(string name) => JsonSerializer.Serialize(name, Written);
    }

    internal enum Kind
    {
        Object,
        Array,
        Other,
    }

    /// <summary>A value where the text holds it: from its first character to just past its last, an object's members and
    /// closing brace.</summary>
    internal sealed class Node(Kind kind, int start)
    {
        public Kind Kind { get; } = kind;

        public int Start { get; } = start;

        public int End { get; set; }

        public int Close { get; set; }

        public List<Member> Members { get; } = [];

        /// <summary>An array's items, in order.</summary>
        public List<Node> Items { get; } = [];

        /// <summary>Where the comma after it stands, as an array's item; -1 for none.</summary>
        public int Comma { get; set; } = -1;

        /// <summary>The last member of that name, the one a reader takes.</summary>
        public Member? Member(string name) => Members.LastOrDefault(m => m.Name == name);
    }

    /// <summary>An object's member: its name, where its name's quote stands, its value and the comma after it (-1 for none).</summary>
    internal sealed class Member(string name, int start, Node value)
    {
        public string Name { get; } = name;

        public int Start { get; } = start;

        public Node Value { get; } = value;

        public int Comma { get; set; } = -1;
    }

    /// <summary>JSON as dotnet run reads launchSettings.json (comments and trailing commas allowed), into where each value
    /// stands; a text that does not read is a <see cref="FormatException"/>.</summary>
    internal sealed class Reader(string text)
    {
        /// <summary>How deep values are read inside one another: past what any file written by hand reaches, and short of
        /// what this reader and a walk of what it read reach on a thread's stack.</summary>
        private const int DeepestNesting = 256;

        private int at;
        private int nesting;

        public Node Document()
        {
            if (text.Length > 0 && text[0] == '﻿')
            {
                at = 1;
            }
            Node root = Value();
            Trivia();
            return at < text.Length ? throw new MalformedException(MoreFollows(at)) : root;
        }

        private Node Value()
        {
            Trivia();
            if (at >= text.Length)
            {
                throw new MalformedException(EndsWhereValue);
            }
            if (++nesting > DeepestNesting || !RuntimeHelpers.TryEnsureSufficientExecutionStack())
            {
                throw new MalformedException(NestedTooDeeply(at));
            }
            Node value = text[at] switch
            {
                '{' => Object(),
                '[' => Array(),
                '"' => String(),
                _ => Literal(),
            };
            nesting--;
            return value;
        }

        private Node Object()
        {
            Node node = new(Kind.Object, at++);
            while (true)
            {
                Trivia();
                if (at >= text.Length)
                {
                    throw new MalformedException(ObjectNotClosed);
                }
                if (text[at] == '}')
                {
                    node.Close = at++;
                    node.End = at;
                    return node;
                }
                if (text[at] != '"')
                {
                    throw new MalformedException(NameNotQuoted(at));
                }
                int start = at;
                Node key = String();
                string name;
                try
                {
                    name = JsonSerializer.Deserialize<string>(text.AsSpan(key.Start, key.End - key.Start)) ?? string.Empty;
                }
                catch (JsonException unreadable)
                {
                    throw new MalformedException(NameUnread(start), unreadable);
                }
                Trivia();
                if (at >= text.Length || text[at] != ':')
                {
                    throw new MalformedException(NameNoColon(at));
                }
                at++;
                Member member = new(name, start, Value());
                node.Members.Add(member);
                member.Comma = Comma('}', property: true);
            }
        }

        private Node Array()
        {
            Node node = new(Kind.Array, at++);
            while (true)
            {
                Trivia();
                if (at >= text.Length)
                {
                    throw new MalformedException(ListNotClosed);
                }
                if (text[at] == ']')
                {
                    node.Close = at++;
                    node.End = at;
                    return node;
                }
                Node item = Value();
                node.Items.Add(item);
                item.Comma = Comma(']', property: false);
            }
        }

        /// <summary>Where the comma after an object's or an array's entry is, past the white space and comments before it;
        /// -1 where <paramref name="close"/> ends the collection next instead, which is left to read.</summary>
        private int Comma(char close, bool property)
        {
            Trivia();
            if (at < text.Length && text[at] == ',')
            {
                return at++;
            }
            if (at >= text.Length || text[at] != close)
            {
                throw new MalformedException(property ? PropertyNotFollowed(Words.Verbatim(close.ToString()), at) : ItemNotFollowed(Words.Verbatim(close.ToString()), at));
            }
            return -1;
        }

        private Node String()
        {
            Node node = new(Kind.Other, at++);
            while (at < text.Length && text[at] != '"')
            {
                at += text[at] == '\\' ? 2 : 1;
            }
            if (at >= text.Length)
            {
                throw new MalformedException(StringNotClosed);
            }
            node.End = ++at;
            return node;
        }

        private Node Literal()
        {
            Node node = new(Kind.Other, at);
            while (at < text.Length && !char.IsWhiteSpace(text[at]) && text[at] is not (',' or '}' or ']' or '/'))
            {
                at++;
            }
            if (at == node.Start)
            {
                throw new MalformedException(NoValue(at));
            }
            node.End = at;
            return node;
        }

        /// <summary>Passes over whitespace and comments.</summary>
        private void Trivia()
        {
            while (at < text.Length)
            {
                if (char.IsWhiteSpace(text[at]))
                {
                    at++;
                }
                else if (text[at] == '/' && at + 1 < text.Length && text[at + 1] == '/')
                {
                    while (at < text.Length && text[at] is not ('\r' or '\n'))
                    {
                        at++;
                    }
                }
                else if (text[at] == '/' && at + 1 < text.Length && text[at + 1] == '*')
                {
                    int end = text.IndexOf("*/", at + 2, StringComparison.Ordinal);
                    at = end < 0 ? throw new MalformedException(CommentNotClosed) : end + 2;
                }
                else
                {
                    return;
                }
            }
        }
    }
}
