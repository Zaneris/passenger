using System.Runtime.CompilerServices;

/// <summary>Calls whose value comes back by reference, one a line, each beside the local that then holds it; a step over each
/// line goes to the next (#3817).</summary>
static class RefReturns
{
	private struct One { public int Value; }
	private struct Two { public string Name; public long Count; }
	private struct Tagged { public string Tag; public int Count; }
	private sealed class Held { public int Value = 3; }

	private static readonly int[] numbers = [4, 5];
	private static readonly double[] fractions = [1.5];
	private static readonly string[] words = ["first"];
	private static readonly Held[] held = [new()];
	private static readonly One[] ones = [new() { Value = 6 }, new() { Value = 7 }];
	private static readonly Two[] twos = [new() { Name = "two", Count = 8 }];
	private static readonly decimal[] prices = [9.5m];
	private static readonly Guid[] ids = [new("8f1d2c3b-0a49-4c58-9e67-112233445566")];
	private static readonly int?[] maybe = [10];
	private static readonly DayOfWeek[] days = [DayOfWeek.Friday];

	private static ref int Number() => ref numbers[1];
	private static ref double Fraction() => ref fractions[0];
	private static ref string Word() => ref words[0];
	private static ref Held Object() => ref held[0];
	private static ref One OfOne() => ref ones[0];
	private static ref Two OfTwo() => ref twos[0];
	private static ref readonly One Readonly() => ref ones[1];
	private static ref decimal Price() => ref prices[0];
	private static ref Guid Id() => ref ids[0];
	private static ref int? Maybe() => ref maybe[0];
	private static ref DayOfWeek Day() => ref days[0];
	private static ref T Of<T>(T[] all) => ref all[^1];
	private static ref One None() => ref Unsafe.NullRef<One>();
	private static Tagged Tag() => new() { Tag = "t", Count = 2 };
	private static T Same<T>(T value) => value;
	private static One ByValue() => ones[1];

	private sealed class Shelf
	{
		public ref One First => ref ones[0];
		public ref One this[int at] => ref ones[at];
	}

	public static void Run()
	{
		Shelf shelf = new();
		ref int number = ref Number();
		ref double fraction = ref Fraction();
		ref string word = ref Word();
		ref Held theObject = ref Object();
		ref One one = ref OfOne();
		ref Two two = ref OfTwo();
		ref readonly One readOnly = ref Readonly();
		ref decimal price = ref Price();
		ref Guid id = ref Id();
		ref int? perhaps = ref Maybe();
		ref DayOfWeek day = ref Day();
		One copied = OfOne();
		One byValue = ByValue();
		ref One uncalled = ref ones[1];
		ref One generic = ref Of(ones);
		ref int genericNumber = ref Of(numbers);
		ref One property = ref shelf.First;
		ref One indexer = ref shelf[1];
		Span<One> span = ones;
		ref One ofSpan = ref span[1];
		Span<int> ints = numbers;
		ref int ofInts = ref ints[1];
		int before = Number()++;
		Tagged tagged = Same(Tag());
		bool none = Unsafe.IsNullRef(ref None());
		Console.WriteLine(number + one.Value + two.Count + readOnly.Value + copied.Value + byValue.Value + uncalled.Value + generic.Value + genericNumber);
		Console.WriteLine($"{fraction} {word} {theObject.Value} {price} {id} {perhaps} {day} {property.Value} {indexer.Value} {ofSpan.Value} {ofInts} {before} {tagged.Tag} {none}");
	}
}
