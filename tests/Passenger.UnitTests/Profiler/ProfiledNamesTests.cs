using Passenger.Profiler;

namespace Passenger.UnitTests.Profiler;

/// <summary>What a trace names is written as C# writes it, on every page of the profiler: a method's types by their
/// keywords and own names, its namespace in its whole name alone, a constructor as the code calls it, an async method by
/// its own name, and a type parameter by the name its declaration gives it, where the method's metadata is at hand.</summary>
public class ProfiledNamesTests
{
    [Fact]
    public void What_a_trace_names_is_written_as_CSharp_writes_it() => Cases.All(
        ("a method by its type, its name and its parameters' types, its whole name with its namespace", () => Cases.Each(
        [
            ("Slow.Report.Add(class System.Collections.Generic.List`1<class System.String>)", "Report.Add(List<string>)", "Slow.Report.Add(List<string>)"),
            ("System.Text.RegularExpressions.Regex..ctor(class System.String,class System.Globalization.CultureInfo)", "new Regex(string, CultureInfo)",
                "new System.Text.RegularExpressions.Regex(string, CultureInfo)"),
            ("System.Text.RegularExpressions.RegexCharClass..cctor()", "static RegexCharClass()", "static System.Text.RegularExpressions.RegexCharClass()"),
            ("System.Buffer.Memmove(unsigned int8&,unsigned int8&,unsigned int)", "Buffer.Memmove(ref byte, ref byte, nuint)", "System.Buffer.Memmove(ref byte, ref byte, nuint)"),
            ("System.String.Concat(value class System.ReadOnlySpan`1<wchar>,value class System.ReadOnlySpan`1<wchar>)", "String.Concat(ReadOnlySpan<char>, ReadOnlySpan<char>)",
                "System.String.Concat(ReadOnlySpan<char>, ReadOnlySpan<char>)"),
            ("System.Environment.CallEntryPoint(int,class System.String[]*,int32*,bool,class System.Exception*)", "Environment.CallEntryPoint(nint, string[]*, int*, bool, Exception*)",
                "System.Environment.CallEntryPoint(nint, string[]*, int*, bool, Exception*)"),
            ("Shop.Till.Pay(value class System.Nullable`1<value class System.Decimal>,value class System.ValueTuple`2<int32,class Shop.Item>,float64[0...,0...])",
                "Till.Pay(decimal?, (int, Item), double[,])", "Shop.Till.Pay(decimal?, (int, Item), double[,])"),
            ("Shop.Money.op_Addition(value class Shop.Money,value class Shop.Money)", "Money.operator +(Money, Money)", "Shop.Money.operator +(Money, Money)"),
            ("Program.Main(String[])", "Program.Main(string[])", "Program.Main(string[])"),
        ], Written, row => row.Item2)),
        ("a generic type's arguments are those it ran with, and its parameters' names where its code is shared", () => Cases.Each(
        [
            ("System.Collections.Generic.List`1[System.__Canon].AddWithResize(!0)", "List<T>.AddWithResize(T)", "System.Collections.Generic.List<T>.AddWithResize(T)"),
            ("System.Collections.Generic.List`1[System.Int32].Add(!0)", "List<int>.Add(int)", "System.Collections.Generic.List<int>.Add(int)"),
            ("System.Collections.Generic.Dictionary`2+KeyCollection+Enumerator[System.Int32,System.Diagnostics.Tracing.EventSource+EventMetadata].MoveNext()",
                "Dictionary<int, EventMetadata>.KeyCollection.Enumerator.MoveNext()",
                "System.Collections.Generic.Dictionary<int, System.Diagnostics.Tracing.EventSource.EventMetadata>.KeyCollection.Enumerator.MoveNext()"),
            ("System.Collections.Generic.Dictionary`2[System.__Canon,System.Decimal].System.Collections.Generic.ICollection<System.Collections.Generic.KeyValuePair<TKey,TValue>>.CopyTo(value class System.Collections.Generic.KeyValuePair`2<!0,!1>[],int32)",
                "Dictionary<T1, decimal>.ICollection<KeyValuePair<TKey, TValue>>.CopyTo(KeyValuePair<T1, decimal>[], int)",
                "System.Collections.Generic.Dictionary<T1, decimal>.ICollection<KeyValuePair<TKey, TValue>>.CopyTo(KeyValuePair<T1, decimal>[], int)"),
            ("System.Linq.Enumerable.ToArray(class System.Collections.Generic.IEnumerable`1<!!0>)", "Enumerable.ToArray<T>(IEnumerable<T>)", "System.Linq.Enumerable.ToArray<T>(IEnumerable<T>)"),
        ], Written, row => row.Item2)),
        ("what the compiler made is named by the code it is made of", () => Cases.Each(
        [
            ("Shop.Store+<LoadAsync>d__3.MoveNext()", "Store.LoadAsync", "Shop.Store.LoadAsync"),
            ("Shop.Store+<>c+<<LoadAsync>b__3_0>d.MoveNext()", "Store.LoadAsync.lambda()", "Shop.Store.LoadAsync.lambda()"),
            ("Shop.Basket+<>c__DisplayClass0_0.<Total>b__0(int32)", "Basket.Total.lambda(int)", "Shop.Basket.Total.lambda(int)"),
            ("Shop.Basket+<>c..ctor()", "new Basket.lambda()", "new Shop.Basket.lambda()"),
            ("Shop.Basket+<>c..cctor()", "static Basket.lambda()", "static Shop.Basket.lambda()"),
            ("Shop.Basket+<>c__DisplayClass4_0..ctor()", "new Basket.lambda()", "new Shop.Basket.lambda()"),
            ("Shop.Basket+<Each>d__5..ctor(int32)", "new Basket.Each(int)", "new Shop.Basket.Each(int)"),
            ("Shop.Basket+Line..ctor(int32)", "new Basket.Line(int)", "new Shop.Basket.Line(int)"),
            ("Shop.Box`1+<Each>d__2[System.Int32].MoveNext()", "Box<int>.Each", "Shop.Box<int>.Each"),
        ], Written, row => row.Item2)),
        ("a type parameter has its own name where the method's metadata is at hand, and a trace of another build's keeps to the trace", () =>
        {
            using DeclaredMethods declared = new();
            DeclaredMethod? select = declared.Of(CodeOf(typeof(Enumerable).GetMethods().First(m => m.Name == nameof(Enumerable.ToArray))));
            DeclaredMethod? copied = declared.Of(CodeOf(typeof(Dictionary<,>).GetMethod(nameof(Dictionary<int, int>.ContainsValue))!));
            Assert.Equal("Enumerable.ToArray<TSource>(IEnumerable<TSource>)",
                ProfiledNames.Of("System.Linq.Enumerable.ToArray(class System.Collections.Generic.IEnumerable`1<!!0>)", select)?.Written.English);
            Assert.Equal("Dictionary<TKey, int>.ContainsValue(int)",
                ProfiledNames.Of("System.Collections.Generic.Dictionary`2[System.__Canon,System.Int32].ContainsValue(!1)", copied)?.Written.English);
            Assert.Equal("List<T>.Clear()", ProfiledNames.Of("System.Collections.Generic.List`1[System.__Canon].Clear()", copied)?.Written.English);
            Assert.Null(declared.Of(new MethodCode(Path.Combine(AppContext.BaseDirectory, "no such.dll"), 0x06000001)));
        }),
        ("the owner of a name is its type, none for a constructor, and a bar names it without its parameters", () => Cases.Each(
        [
            ("Slow.Report.Add(class System.String)", "Report.", "Report.Add"),
            ("System.Collections.Generic.Dictionary`2[System.Int32,System.Int32].Resize()", "Dictionary<int, int>.", "Dictionary<int, int>.Resize"),
            ("System.Text.StringBuilder..ctor(int32)", "", "new StringBuilder"),
            ("Shop.Till.Pay(value class System.ValueTuple`2<int32,int32>)", "Till.", "Till.Pay"),
        ], row =>
        {
            ProfiledName name = ProfiledNames.Of(row.Item1)!;
            Assert.Equal(row.Item2, name.Written.English[..name.Owner]);
            Assert.Equal(row.Item3, name.Named.English);
        }, row => row.Item3)),
        ("a type allocated is written as C# writes it", () => Cases.Each(
        [
            ("System.Collections.Generic.Dictionary`2[System.String,System.Collections.Generic.List`1[System.Byte]]", "System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<byte>>"),
            ("System.Char[]", "char[]"),
            ("Shop.Basket+Line[]", "Shop.Basket.Line[]"),
        ], row => Assert.Equal(row.Item2, ProfiledNames.TypeOf(row.Item1)), row => row.Item1)),
        ("a native frame has no code to name it by", () => Assert.Null(ProfiledNames.Of("[libcoreclr]"))));

    private static MethodCode CodeOf(System.Reflection.MethodInfo method) => new(method.Module.FullyQualifiedName, method.MetadataToken);

    private static void Written((string Traced, string Written, string Whole) row)
    {
        ProfiledName? name = ProfiledNames.Of(row.Traced);
        Assert.Equal(row.Written, name?.Written.English);
        Assert.Equal(row.Whole, name?.Whole.English);
    }
}
