using Passenger.Text;

namespace Passenger.UnitTests.Text;

/// <summary>Where a place is among a JSON file's members, read from its tokens up to it, each named as the JSON language
/// server names its symbols (a property by its key, an item by its index), and an object's or array's members read as
/// they are asked for; what a place costs is the text before it, never what the file holds after.</summary>
public class JsonPathTests
{
    [Fact]
    public void The_members_holding_a_place_are_read_from_the_tokens_before_it() => Cases.Each(
    [
        ("{\"a\": {\"b\": [1, {\"c\": ^true}]}}", "a:Object › b:Array › 1:Object › c:Boolean"),
        ("{\"a\": 1, ^\"b\": \"x\"}", "b:String"),
        ("{\"a\": 1,^ \"b\": 2}", ""),
        ("{\"a\": {^}}", "a:Object"),
        ("{\"k\\\"ey\\n\": ^null}", "k\"ey↵:Null"),
        ("{\" \": ^0}", "\" \":Number"),
        ("[{\"k\":0,\"v\":\"w0\"},{\"k\":1,\"v\":\"w^1\"}]", "1:Object › v:String"),
        ("{\n  // \"a\": {\n  /* \"b\": [ */\n  \"c\": [\"}\", \"]\", ^\"{\"]\n}", "c:Array › 2:String"),
        ("{\"a\": [1, 2]}^", ""),
        ("{\"a\": {\"b\": 1}, \"c\": ^2}", "c:Number"),
    ], row =>
    {
        (string marked, string expected) = row;
        int caret = marked.IndexOf('^', StringComparison.Ordinal);
        TextSnapshot text = TextSnapshot.From(marked.Remove(caret, 1));
        string path = string.Join(" › ", JsonPath.At(text, caret).Select(m => $"{m.Name}:{m.Kind}"));
        Assert.True(path == expected, $"At the caret of {marked} the path read is [{path}], not [{expected}]");
    }, row => row.Item1);

    [Fact]
    public void An_objects_or_arrays_members_are_read_with_their_values_words_as_their_list_opens() => Cases.All(
        ("the top's members, a scalar's value as its words and an empty container as {} or []", () =>
        {
            TextSnapshot text = TextSnapshot.From("{\"name\": \"Shop\", \"n\": 1.50, \"on\": false, \"none\": null, \"tags\": [], \"deps\": {\"a\": 1}, \"o\": {}}");
            Assert.Equal(["name:String: Shop", "n:Number: 1.50", "on:Boolean: false", "none:Null: null", "tags:Array: []", "deps:Object: ", "o:Object: {}"],
                JsonPath.In(text, null).Select(m => $"{m.Name}:{m.Kind}: {m.Detail}"));
        }),
        ("a property's object's and an item's members, each by where it begins", () =>
        {
            const string Json = "{\"deps\": {\"a\": 1, \"b\": [10, {\"x\": 2}]}}";
            TextSnapshot text = TextSnapshot.From(Json);
            Assert.Equal(["a", "b"], JsonPath.In(text, Json.IndexOf("\"deps\"", StringComparison.Ordinal)).Select(m => m.Name));
            IReadOnlyList<JsonMember> items = JsonPath.In(text, Json.IndexOf("\"b\"", StringComparison.Ordinal));
            Assert.Equal(["0", "1"], items.Select(m => m.Name));
            Assert.Equal(["x"], JsonPath.In(text, items[1].Start).Select(m => m.Name));
            Assert.Equal([Json.IndexOf("\"a\"", StringComparison.Ordinal), Json.IndexOf("\"b\"", StringComparison.Ordinal)],
                JsonPath.In(text, Json.IndexOf("\"deps\"", StringComparison.Ordinal)).Select(m => m.Start));
        }));

    /// <summary>A place near the end of a file a thousand times as long allocates what a place in the short one does: the
    /// members it passes over make nothing.</summary>
    [Fact]
    public void A_place_costs_what_its_path_holds_whatever_the_file_holds_before_it()
    {
        static (TextSnapshot Text, int Caret) File(int items)
        {
            string json = "{\"items\": [" + string.Join(",\n", Enumerable.Range(0, items).Select(i => $"{{\"k\": {i}, \"v\": \"w{i}\", \"tags\": [\"a\", \"b\"]}}")) + "]}\n";
            return (TextSnapshot.From(json), json.LastIndexOf("\"w", StringComparison.Ordinal) + 2);
        }
        (TextSnapshot small, int nearSmallEnd) = File(10);
        (TextSnapshot large, int nearLargeEnd) = File(10_000);
        Assert.Equal(["items", "9", "v"], JsonPath.At(small, nearSmallEnd).Select(m => m.Name));
        Assert.Equal(["items", "9999", "v"], JsonPath.At(large, nearLargeEnd).Select(m => m.Name));
        long Allocated(TextSnapshot text, int caret)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            _ = JsonPath.At(text, caret);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        long least = Enumerable.Range(0, 3).Min(_ => Allocated(small, nearSmallEnd));
        long most = Enumerable.Range(0, 3).Min(_ => Allocated(large, nearLargeEnd));
        Assert.True(most <= least + 256, $"A place in a file a thousand times as long allocated {most:N0} bytes where the short file's took {least:N0}: reading the path makes something of each member it passes");
    }
}
