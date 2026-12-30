using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;

if (args is ["child"])
{
	Console.WriteLine("child ran");
	return;
}
if (args is ["appcontext"])
{
	// What the runtime was given of each property this program's runtimeconfig.template.json sets.
	foreach (string name in (string[])["Passenger.Cases.Text", "Passenger.Cases.On", "Passenger.Cases.Count", "Passenger.Cases.Object", "Passenger.Cases.List", "Passenger.Cases.Null"])
	{
		Console.WriteLine($"{name}={AppContext.GetData(name) ?? "(not given)"}");
	}
	return;
}
if (args is ["throws"])
{
	Throws.Run();
	return;
}
if (args is ["changes"])
{
	Changes.Run();
	return;
}
if (args is ["changes", string seed])
{
	Changes.Random(int.Parse(seed));
	return;
}
if (args is ["refreturns"])
{
	RefReturns.Run();
	return;
}
if (args is ["flood"])
{
	// 64 KB on standard output, more than a pipe holds unread, then an exit code of its own.
	for (int i = 0; i < 1024; i++)
	{
		Console.Out.Write($"{i:D5} {new string((char)('a' + i % 26), 57)}\n");
	}
	Environment.ExitCode = 42;
	return;
}
if (args is ["unloads"])
{
	// An assembly of some megabytes loaded into a collectible context of its own and unloaded with it, as a plugin's, a hundred times.
	for (int i = 0; i < 100; i++)
	{
		WeakReference context = LoadAndLetGo();
		for (int round = 0; context.IsAlive && round < 50; round++)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
		}
	}
	Console.WriteLine("unloads done");
	return;

	[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
	static WeakReference LoadAndLetGo()
	{
		System.Runtime.Loader.AssemblyLoadContext context = new("plugin", isCollectible: true);
		context.LoadFromAssemblyPath(typeof(System.Xml.XmlReader).Assembly.Location).GetType(typeof(System.Xml.XmlReader).FullName!);
		context.Unload();
		return new WeakReference(context);
	}
}
if (args is ["chatter"])
{
	// Numbered lines on standard output and standard error, without pause, until it is ended.
	for (long line = 0; ; line++)
	{
		Console.Out.WriteLine($"chatter {line}");
		Console.Error.WriteLine($"chatter {line}");
	}
}
if (args is ["--server", "--client-host", var host, "--client-port", var port])
{
	// A test host that connects, writes more than a pipe holds and a last line, and ends at once, answering nothing.
	using System.Net.Sockets.TcpClient client = new(host, int.Parse(port, System.Globalization.CultureInfo.InvariantCulture));
	for (int line = 0; line < 2000; line++)
	{
		Console.Out.Write($"{line:D5} {new string('w', 58)}\n");
	}
	Console.Out.Write("the test host's last words\n");
	Console.Out.Flush();
	Environment.Exit(3);
}
if (args is ["busy"])
{
	Busy.Spin(TimeSpan.FromMilliseconds(800));
	Console.WriteLine($"allocated {Busy.Allocate(60_000)}");
	Children.Run();
	return;
}
if (args is ["emitted"])
{
	Emitted.Run();
	return;
}
if (args is ["reads"])
{
	Reads.Run();
	return;
}
if (args is ["corelib"])
{
	CoreLibCalls.Run();
	return;
}
if (args is ["turns"])
{
	Turns.Run();
	return;
}
if (args is ["leaving"] or ["leaving", "waits"])
{
	Leaving.Run(waits: args.Length > 1);
	return;
}
if (args is ["stays"])
{
	Leaving.Stay();
	return;
}
if (args is ["dispatches"])
{
	Dispatches.Run();
	return;
}
if (args is ["leaves"])
{
	Leaves.Run();
	return;
}
if (args is ["lets go"])
{
	LetsGo.Run();
	return;
}
if (args is ["lets go", "then reads"])
{
	LetsGo.Run(readsFirst: true);
	return;
}
if (args is ["locks"])
{
	Locks.Run();
	return;
}
if (args is ["finally"])
{
	Finally.Run();
	return;
}
if (args is ["setting"])
{
	Setting.Run();
	return;
}
if (args is ["reckoning"])
{
	Reckoning.Run();
	return;
}
if (args is ["rows"])
{
	Rows.Run();
	return;
}
if (args is ["presented"])
{
	Library.Presented.Run();
	return;
}
if (args is ["linked"])
{
	Linking.Run();
	return;
}
if (args is ["contexts"])
{
	Contexts.Run();
	return;
}
if (args is ["refs"])
{
	Refs.Run();
	return;
}
if (args is ["generic"])
{
	Console.WriteLine($"generic {Typed<int>.Make(4, "four")}");
	Console.WriteLine($"wrapped {Typed<int>.Wrap(5, 2.5)}");
	return;
}
if (args is ["culture"])
{
	Cultured.Run();
	return;
}
if (args is ["implemented"])
{
	Implemented.Run();
	return;
}
if (args is ["traces"])
{
	Traces.Run();
	return;
}
if (args is ["targeted"])
{
	Targeted.Run();
	return;
}
if (args is ["heaps"])
{
	Heaps.Run();
	return;
}
if (args is ["wrapped"])
{
	Traces.Wrapped();
	return;
}
if (args is ["unread", var how])
{
	Unread.Run(how);
	return;
}
if (args is ["hidden frames", "crash"])
{
	// On a thread of its own: under an async Main the compiler's catch would take it.
	Thread crashing = new(() => HiddenFrames.Crash(3));
	crashing.Start();
	crashing.Join();
	return;
}
if (args is ["hidden frames"])
{
	HiddenFrames.RunAsync().GetAwaiter().GetResult();
	return;
}
if (args is ["named main"])
{
	// Main's thread named as an app may name its UI thread: the debugger still knows it for Main's.
	Thread.CurrentThread.Name = "UI";
	Threads.Run();
	return;
}
if (args is ["walks"])
{
	Walks.Run();
	return;
}
if (args is ["from memory", var library, var type, var method])
{
	// A library loaded from its bytes, as an engine's editor loads its scripts: its module has no file.
	Console.WriteLine($"from memory {Assembly.Load(File.ReadAllBytes(library)).GetType(type)!.GetMethod(method)!.Invoke(null, [1])}");
	return;
}
Wrapper.CallWithCatch(() => throw new InvalidOperationException("thrown in user code"));
Attributed.StepThrough();
Attributed.NonUser();
Attributed.Hidden();
Console.WriteLine("end");
Captures.Outer(41);
Captures.InBlockAsync(2).GetAwaiter().GetResult();
Nested.Throw();
Displays.Show();
Unions.Show();
Pointers.Show();
Interpreter.Run();
Reading.Run();
Jumps.Run();
Threads.Run();
Children.Run();

// The cases Passenger's own debugger tests add to upstream's. Tests find their lines by the code on them.
// Code of the user's own that says it is not theirs: Just My Code passes over it, and a catch in it
// leaves an exception unhandled by the user.
[DebuggerNonUserCode]
internal static class Wrapper
{
	public static void CallWithCatch(Action callback)
	{
		try { callback(); } catch { }
	}
}

internal static class Attributed
{
	[DebuggerStepThrough] public static void StepThrough() => Console.WriteLine("1");
	[DebuggerNonUserCode] public static void NonUser() => Console.WriteLine("2");
	[DebuggerHidden] public static void Hidden() => Console.WriteLine("3");
}

internal static class Slow
{
	// A getter that never returns: the debugger must stop evaluating it, and go on.
	public static int Forever { get { while (true) { } } }
}

internal static class Captures
{
	public static void Outer(int captured)
	{
		Func<int> f = () => captured + 1;
		Console.WriteLine(f());
	}

	// A variable a block of an async method captures: the state machine holds a closure for the block apart from its own.
	public static async Task InBlockAsync(int given)
	{
		await Task.Yield();
		if (given > 0)
		{
			int inBlock = given * 2;
			Func<int> twice = () => inBlock + given;
			Console.WriteLine(twice());
		}
	}
}

internal static class Nested
{
	public static void Throw()
	{
		try
		{
			try { throw new Exception("Message1"); }
			catch (Exception e1) { throw new InvalidOperationException("Message2", e1); }
		}
		catch { }
	}
}

// [DebuggerDisplay] as upstream's #51 and #53 spell out what it should show.
internal static class Displays
{
	public static void Show()
	{
		Money money = new() { Amount = 12.5m, Currency = "USD" };
		QuotedMoney quoted = new() { Amount = 12.5m, Currency = "USD" };
		Braced braced = new();
		DoubleBraced doubled = new();
		Missing missing = new();
		Link tail = new("tail", null);
		Link head = new("head", tail);
		Labelled labelled = new();
		Holder holder = new();
		Derived derived = new();
		Box<Money> box = new() { Value = new Money { Amount = 1m, Currency = "EUR" } };
		Dictionary<string, Point> byName = new() { ["origin"] = new Point(0, 0) };
		LiftedObject lifted = new();
		Angry angry = new();
		Unprintable unprintable = new();
		Tally tally = new();
		Console.WriteLine("displays");
	}
}

// C# 15's unions, each case held and none, as Variables shows them.
internal static class Unions
{
	public static void Show()
	{
		Pet cat = new Cat("Tom");
		Pet dog = new Dog("Rex");
		Pet bird = new Bird("Tweety");
		Pet none = default;
		Console.WriteLine($"unions {cat.Value} {dog.Value} {bird.Value} {none.Value}");
	}
}

// A pointer, as Variables shows it.
internal static class Pointers
{
	public static unsafe void Show()
	{
		int number = 42;
		int* pointer = &number;
		Console.WriteLine($"pointers {*pointer}");
		Managed();
	}

	private static unsafe void Managed()
	{
		Payload? item = new(0x12345678);
		Payload replacement = new(0x23456789);
		byte[] buffer = [0xd1, 0xe2, 0xf3, 0xa4];
		string label = "managed memory";
		fixed (byte* data = buffer)
		{
			Console.WriteLine($"managed memory {item.Number} {label} {buffer.Length} {data[0]}");
			item = replacement;
			item = null;
			GC.KeepAlive(item);
		}
	}

	private sealed class Payload(int number)
	{
		public int Number = number;
	}
}

internal sealed record Cat(string Name);
internal sealed record Dog(string Name);
internal sealed record Bird(string Name);
internal union Pet(Cat, Dog, Bird);

[DebuggerDisplay("{Amount} {Currency,nq}")]
internal sealed class Money { public decimal Amount; public string Currency = ""; }

[DebuggerDisplay("{Amount} {Currency}")]
internal sealed class QuotedMoney { public decimal Amount; public string Currency = ""; }

[DebuggerDisplay("\\{{Value}\\}")]
internal sealed class Braced { public int Value = 3; }

// A brace written twice, as a format string writes one, where a display writes \{.
[DebuggerDisplay("{{Count = {Items.Count}}}")]
internal sealed class DoubleBraced { public List<int> Items = [1, 2]; }

[DebuggerDisplay("Value={Value} Bad={NoSuchMember}")]
internal sealed class Missing { public int Value = 2; }

[DebuggerDisplay("{_name,nq} -> {Next._name,nq}")]
internal sealed class Link(string name, Link? next) { private string _name = name; public Link? Next = next; }

[DebuggerDisplay("{Value}", Name = "renamed", Type = "RetypedThing")]
internal sealed class Labelled { public int Value = 11; }

internal sealed class Holder { public Labelled Item = new(); }

[DebuggerDisplay("base {Tag,nq}")]
internal class Base { public string Tag = "b"; }
internal sealed class Derived : Base { public int Extra = 9; }

[DebuggerDisplay("({X}, {Y})")]
internal readonly struct Point(int x, int y) { public int X { get; } = x; public int Y { get; } = y; }

[DebuggerDisplay("box of {Value}")]
internal sealed class Box<T> { public T? Value; }

internal sealed class LiftedObject
{
	[DebuggerBrowsable(DebuggerBrowsableState.RootHidden)]
	public Inner Part = new();
}

internal sealed class Inner { public int A = 1; public string B = "b"; }

[DebuggerTypeProxy(typeof(AngryProxy))]
internal sealed class Angry { public int Real = 1; }

internal sealed class AngryProxy
{
	public AngryProxy(Angry target) => throw new InvalidOperationException("no");
	public int Doubled => 2;
}

// A display naming a property implemented explicitly by its full name, its names holding marks.
[DebuggerDisplay("गिनती = {Iगिनती.गिनती}")]
internal sealed class Tally : Iगिनती { int Iगिनती.गिनती => 7; }

internal interface Iगिनती { int गिनती { get; } }

// A ToString that throws, as one under debugging may: the value is still there to open.
internal sealed class Unprintable
{
	public int Kept = 5;
	public override string ToString() => throw new InvalidOperationException("no text");
}

// What the debugger's IL interpreter must get right (upstream #30).
internal static class Interpreter
{
	public static void Run()
	{
		int myInt = 5;
		uint myUInt = 7;
		SignedEnum minusOne = SignedEnum.MinusOne;
		WideEnum wide = WideEnum.Max;
		Pair<int> pairOfInt = new() { Value = 1 };
		object boxedPair = pairOfInt;
		Counter counter = new();
		decimal price = 12.5m;
		int[,] grid = { { 1, 2 }, { 3, 4 }, { 5, 6 } };
		Pair<int>[,] pairGrid = new Pair<int>[2, 2];
		Bumper.Work(new Bumped());
		Console.WriteLine("interpreter");
		Console.WriteLine($"interpreter read {myInt}, {myUInt}, {minusOne}, {wide}, {counter.Count} and {price}");
	}
}

// What Set Value writes, each into what it names: an object holding a box another local shares, an int's and a float's
// element whose index moves past it, strings holding a NUL, inside and last, and pointers to two ints.
internal static class Setting
{
	public static unsafe void Run()
	{
		object boxed = 42;
		object shared = boxed;
		int[] values = [10, 20, 30];
		int i = 1;
		float[] ratios = [0.5f, 1.5f];
		int j = 0;
		string text = "x";
		string ended = "A\0";
		int first = 1, second = 2;
		int* p = &first;
		int* q = &second;
		int[,] grid = new int[200000, 1];
		Console.WriteLine("setting");
		Console.WriteLine($"boxed {boxed ?? "null"}, shared {shared}, same {ReferenceEquals(boxed, shared)}");
		Console.WriteLine($"values {string.Join(" ", values)}, i {i}, ratios {ratios[0] * 10}, j {j}");
		Console.WriteLine($"text {text.Length}");
		Console.WriteLine($"ended {ended.Length}");
		Console.WriteLine($"set pointers {first} {second} {p == null} {q == &second}");
		Console.WriteLine($"grid {grid[100007, 0]}");
	}
}

// What the debugger must reckon as the program's runtime does, its values' rows and its evaluations alike.
internal static class Reckoning
{
	public static void Run()
	{
		Wide wide = Wide.Low | Wide.Big;
		Wide big = Wide.Big;
		DateTime date = new(2026, 10, 30, 13, 45, 0);
		Names names = new();
		Counted counted = new();
		Unproxied unproxied = new();
		Access access = Access.Read | Access.Write;
		Console.WriteLine("reckoning");
		Console.WriteLine($"reckoned {wide & big}, {date:yyyy-MM}, {names.First}, {counted.Count}, {unproxied.Raw}, {access}");
	}
}

[Flags] internal enum Wide : long { Low = 1, Big = 1L << 41 }
[Flags] internal enum Access { None = 0, Read = 1, Write = 2, Run = 4, All = -1 }

internal class Listed<T>
{
	private readonly List<T> _items = [];
	public int Count => _items.Count;
	public T? First => _items.Count > 0 ? _items[0] : default;
	public void Add(T item) => _items.Add(item);
}

internal sealed class Names : Listed<string>
{
	public Names() => Add("Ada");
}

[DebuggerTypeProxy(typeof(PassengerCasesProxies.CountedProxy))]
internal sealed class Counted : PassengerCasesProxies.ICounted
{
	public int Count => 21;
}

[DebuggerTypeProxy("Nowhere.MissingProxy, Nowhere")]
internal sealed class Unproxied { public int Raw = 4; }

// Values whose calls go through the generic interfaces and bases their types implement: a dictionary through
// IDictionary and IReadOnlyDictionary, a string through IComparable, and a class through a base of other type arguments;
// and a list, in a program that has called no LINQ method, so has not loaded System.Linq.
internal static class Implemented
{
	public static void Run()
	{
		Dictionary<string, int> ages = new() { ["Ada"] = 36, ["Bob"] = 40 };
		IReadOnlyDictionary<string, int> readOnly = ages;
		string text = "hello";
		Tagged<string, int> tagged = new() { Tag = "one", Value = 1 };
		List<int> list = [1, 2, 3];
		Console.WriteLine("implemented");
		Console.WriteLine($"implemented {ages.Count}, {readOnly.Count}, {text}, {tagged.Describe()}, {list.Count}");
	}
}

internal class Valued<T>
{
	public T? Value;
	public string Describe() => $"valued {typeof(T).Name}";
}

internal sealed class Tagged<TTag, TValue> : Valued<TValue> { public TTag? Tag; }

// The rows of a stop's values: a class with an indexer beside collections, a tuple and a nullable struct, collections held
// as object or an interface, names that are keywords, a local only a local function captures, read in the frame declaring
// it and in the local function's, and an iterator's frame.
internal static class Rows
{
	public static void Run()
	{
		Shelf shelf = new();
		List<string> names = ["Ada", "Grace"];
		HashSet<int> set = [7, 9];
		Dictionary<string, int> ages = new() { ["Ada"] = 36 };
		(int, string) pair = (1, "one");
		Spot? place = new Spot(3, 4);
		object boxedList = new List<string> { "boxed" };
		object boxedArray = new[] { "arrayed" };
		IEnumerable<string> setAsEnumerable = new HashSet<string> { "held" };
		IEnumerable<string> listAsEnumerable = new List<string> { "listed" };
		string @class = "keyword";
		Keyworded holder = new("happened");
		Console.WriteLine($"rows {shelf[0]} {names.Count} {set.Count} {ages.Count} {pair} {place?.X}");
		Console.WriteLine($"held {boxedList} {boxedArray} {string.Join(",", setAsEnumerable)} {string.Join(",", listAsEnumerable)} {@class} {holder.@event}");
		int captive = 5;
		int Call(int x)
		{
			int called = x + captive;
			return called;
		}
		Console.WriteLine($"called {Call(1)}");
		foreach (int step in Steps(2))
		{
			Console.WriteLine($"stepped {step}");
		}
		Closed();
	}

	// A method of its own, so Run's locals share no closure with its lambda and Call stays a local function of a struct closure.
	private static void Closed()
	{
		List<string> outerList = ["grown"];
		for (int round = 0; round < 1; round++)
		{
			List<string> innerList = ["watered"];
			Func<string> closes = () =>
			{
				string seen = $"{outerList.Count} {innerList.Count} {round}";
				return seen;
			};
			Console.WriteLine($"closed {closes()}");
		}
	}

	private static IEnumerable<int> Steps(int count)
	{
		for (int taken = 0; taken < count; taken++)
		{
			yield return taken;
		}
	}
}

internal sealed class Keyworded(string happened)
{
	public static int @static = 4;
	public string @event = happened;
}

internal sealed class Shelf
{
	public static int Reads;
	private readonly string[] _items = ["a", "b"];
	public int Count => _items.Length;
	public string this[int index] { get { Reads++; return _items[index]; } }
}

// What an evaluation reads and leaves as it was: a record struct and a tuple a with copies, a char joined to a string,
// a box a pattern takes apart, read again each round, native integers wider than an int, and floats cast to integers
// they do not fit, with what the runtime makes of each cast, and what the exceptions the program catches say.
internal static class Reading
{
	public static void Run()
	{
		Spot spot = new(3, 4);
		(int, string) tuple = (1, "x");
		string word = "hello";
		char letter = 'A';
		object boxed = 42;
		nint native = unchecked((nint)5_000_000_000L);
		nuint unsignedNative = 7;
		double huge = 1e19, negOne = -1.0, d300 = 300.7;
		string[] casts = [$"{(int)huge}", $"{(int)-huge}", $"{(uint)negOne}", $"{(uint)(d300 * 1e8)}", $"{(byte)(d300 * 1e8)}", $"{(sbyte)-d300}",
			$"{(ushort)(negOne * -70000)}", $"{(nint)huge}"];
		string outOfRange = "";
		try
		{
			_ = new string(letter, -1);
		}
		catch (ArgumentOutOfRangeException thrown)
		{
			outOfRange = thrown.Message;
		}
		string outsideArray = "";
		try
		{
			_ = casts[casts.Length + 2];
		}
		catch (IndexOutOfRangeException thrown)
		{
			outsideArray = thrown.Message;
		}
		int[]? none = null;
		Labelled? nobody = null;
		string nullArray = "";
		try
		{
			_ = none![0];
		}
		catch (NullReferenceException thrown)
		{
			nullArray = thrown.Message;
		}
		for (int round = 0; round < 3; round++)
		{
			Console.WriteLine($"reading round {round}");
			Console.WriteLine($"read round {round}");
		}
		Console.WriteLine("reading");
		Console.WriteLine($"read {spot}, {tuple}, {word}{letter}, {boxed}, {native}, {unsignedNative}, {string.Join(", ", casts)}, {outOfRange}, {outsideArray}, {none?.Length}{nobody?.Value} and {nullArray}");
	}
}

internal record struct Spot(int X, int Y);

internal enum SignedEnum : sbyte { MinusOne = -1 }
internal enum WideEnum : ushort { Max = 65535 }
internal struct Pair<T> { public T Value; }
internal struct Counter { public int Count; public void Increment() => Count++; }
internal interface IBump { void Bump(); }
internal struct Bumped : IBump { public int N; public void Bump() => N++; }

internal static class Bumper
{
	public static void Work<T>(T item) where T : IBump
	{
		Console.WriteLine("bumper");
	}
}

// Upstream's #59: two workers waiting while Main stops.
internal static class Threads
{
	private static readonly ManualResetEventSlim Gate = new(false);
	private static readonly CountdownEvent Started = new(2);

	public static void Run()
	{
		Thread named = new(Wait) { Name = "worker-named" };
		Thread unnamed = new(Wait);
		named.Start();
		unnamed.Start();
		Started.Wait();
		Console.WriteLine("both workers are waiting");
		Gate.Set();
		named.Join();
		unnamed.Join();
	}

	private static void Wait()
	{
		Started.Signal();
		Gate.Wait();
	}
}

// Set Next Statement's case: three additions to skip over or go back to.
internal static class Jumps
{
	public static void Run()
	{
		int jumps = 0;
		jumps += 1;
		jumps += 10;
		jumps += 100;
		Console.WriteLine($"jumps {jumps}");
	}
}

// A program being debugged that starts a .NET program of its own, which must run as it would undebugged.
internal static class Children
{
	public static void Run()
	{
		using Process child = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, [typeof(Children).Assembly.Location, "child"]) { RedirectStandardOutput = true })!;
		bool ended = child.WaitForExit(15000);
		string said = ended ? child.StandardOutput.ReadToEnd().Trim() : "nothing, held at its start";
		if (!ended)
		{
			child.Kill();
		}
		Console.WriteLine($"child said: {said}");
	}
}

// Code the program makes as it runs (System.Reflection.Emit), in a module with no file, calling back into the user's.
public static class Emitted
{
	public static void Run()
	{
		AssemblyBuilder assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("EmittedAtRunTime"), AssemblyBuilderAccess.Run);
		TypeBuilder type = assembly.DefineDynamicModule("EmittedAtRunTime").DefineType("EmittedCaller", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed);
		MethodBuilder call = type.DefineMethod("CallBack", MethodAttributes.Public | MethodAttributes.Static, typeof(void), [typeof(int)]);
		ILGenerator il = call.GetILGenerator();
		il.Emit(OpCodes.Ldarg_0);
		il.Emit(OpCodes.Call, typeof(Emitted).GetMethod(nameof(CalledBack))!);
		il.Emit(OpCodes.Ret);
		Action<int> callBack = type.CreateType().GetMethod("CallBack")!.CreateDelegate<Action<int>>();
		callBack(7);
	}

	public static void CalledBack(int value)
	{
		Console.WriteLine($"called back with {value}");
	}
}

// A getter blocked in a read of input, outside the runtime: an evaluation of it cannot be stopped until the program has a
// line. A worker passes a line of its own meanwhile.
internal static class Reads
{
	public static string Input => Console.ReadLine() ?? "none";

	// Past the 3 s the tests give an evaluation, sleeping, where no abort takes, and within the looks that follow.
	public static string Late
	{
		get
		{
			Thread.Sleep(3500);
			return "late";
		}
	}

	// As Late, its value made in a finally, where no abort is asked, so it ends of itself however busy the machine.
	public static string LateFinally
	{
		get
		{
			string value = "";
			try
			{
			}
			finally
			{
				Thread.Sleep(3500);
				value = "late";
			}
			return value;
		}
	}

	public static void Run()
	{
		Thread worker = new(() =>
		{
			Thread.Sleep(1500);
			Console.WriteLine("worker ran");
		});
		int before = 1;
		worker.Start();
		Console.WriteLine($"before {before}");
		Console.WriteLine($"read {Input}");
		worker.Join();
	}
}

// The profiler's case: a method that keeps the thread busy, so its samples stand out.
internal static class Busy
{
	public static double Spin(TimeSpan time)
	{
		Stopwatch clock = Stopwatch.StartNew();
		double total = 0;
		while (clock.Elapsed < time)
		{
			for (int i = 1; i < 10000; i++)
			{
				total += Math.Sqrt(i);
			}
		}
		Console.WriteLine($"spun {total > 0}");
		return total;
	}

	/// <summary>About 60 MB of short-lived kilobyte arrays: allocation ticks and young collections.</summary>
	public static long Allocate(int count)
	{
		long kept = 0;
		for (int i = 0; i < count; i++)
		{
			byte[] block = new byte[1024];
			block[i % 1024] = 1;
			kept += block.Length;
		}
		return kept;
	}
}

// Code of the user's that CoreLib calls back: the frame below it is CoreLib's, which ships without symbols, so the
// debugger decompiles it (the largest assembly a program loads) to show it with source.
internal static class CoreLibCalls
{
	public static void Run()
	{
		List<int> each = [7];
		each.ForEach(value =>
		{
			Console.WriteLine($"called by CoreLib with {value}");
		});
	}
}

// Lambdas a library calls one after another, each a step off the one before lands in: ForEach's next call, and the next
// lambda of a LINQ pipeline, called by an iterator a frame below or by one the pipeline calls anew for the next element.
internal static class Turns
{
	public static void Run()
	{
		List<int> each = [1, 2, 3];
		each.ForEach(value =>
		{
			Console.WriteLine($"each {value}");
		});
		int[] kept = [.. each.Select(selected =>
		{
			return selected * 10;
		}).Where(filtered =>
		{
			return filtered > 10;
		})];
		foreach (int shown in each.Where(tested =>
		{
			return tested != 2;
		}).Select(mapped =>
		{
			return mapped + 1;
		}))
		{
			Console.WriteLine($"shown {shown}");
		}
		Console.WriteLine($"kept {kept.Length}");
	}
}

// A loop of code that is not the user's, as a window's or a dispatcher's is, which waits for each line of input and hands
// it through frames of its own to the user's handler: a step off the handler never stops in its call for the next line.
internal static class Dispatches
{
	private static int handled;

	public static void Run()
	{
		Loop.Run(Handle);
		Console.WriteLine($"handled {handled} lines");
	}

	private static void Handle(string line)
	{
		handled++;
		Console.WriteLine($"handling {line}");
	}

	[DebuggerNonUserCode]
	private static class Loop
	{
		public static void Run(Action<string> handler)
		{
			while (Console.ReadLine() is { } line)
			{
				Dispatch(line, handler);
			}
		}

		private static void Dispatch(string line, Action<string> handler) => Raise(line.Trim(), handler);

		private static void Raise(string line, Action<string> handler) => handler(line);
	}
}

// A stop whose values are slow to read: a getter that says it runs and never returns, and one that counts its evaluations,
// which a stop the program has left must never run.
internal static class Leaves
{
	public static int Counted;

	public static int Count => ++Counted;

	public static int Endless
	{
		get
		{
			Console.WriteLine("evaluating");
			while (true)
			{
			}
		}
	}

	public static void Run()
	{
		int turn = 1;
		Console.WriteLine($"turn {turn}");
		Console.WriteLine($"counted {Counted}");
	}
}

// A program let go a moment after a read of its stop began an evaluation: the let-go waits for that evaluation's end, and
// the program runs on to its own.
internal static class LetsGo
{
	public static string Slow
	{
		get
		{
			Console.WriteLine("evaluating");
			Thread.Sleep(500);
			return "slow";
		}
	}

	// Until the program is given a line, which a test gives once the evaluation is where it wants it.
	public static string Held
	{
		get
		{
			Console.WriteLine("evaluating");
			return Console.ReadLine() ?? "none";
		}
	}

	// With readsFirst, it ends only once given a line, so a let-go it outlives waits for no end of its.
	public static void Run(bool readsFirst = false)
	{
		for (int turn = 1; turn <= 100; turn++)
		{
			Thread.Sleep(10); // each turn of the program let go
		}
		if (readsFirst)
		{
			Console.ReadLine();
		}
		Console.WriteLine("ran on");
	}
}

// A stop while another thread holds a lock: an evaluation that takes it waits there, the holder paused with the program,
// and cannot end until the program goes on and the holder lets it go, once the evaluation has waited 5 s, longer than the
// tests give an evaluation. Then the lock is every thread's to take again: another thread's evaluation takes it, and so
// does that thread.
internal static class Locks
{
	private static readonly object Gate = new();
	private static readonly ManualResetEventSlim Holding = new();
	private static long waitingSince;
	private static int turns;

	// Works a while inside the lock, where an abort left on its thread would find it holding the lock.
	public static int Taken
	{
		get
		{
			Interlocked.CompareExchange(ref waitingSince, Stopwatch.GetTimestamp(), 0);
			Console.WriteLine("taking the lock");
			lock (Gate)
			{
				Thread.SpinWait(100_000);
				return ++turns;
			}
		}
	}

	private static bool WaitedLongEnough() => Volatile.Read(ref waitingSince) is var since && since != 0 && Stopwatch.GetElapsedTime(since) > TimeSpan.FromSeconds(5);

	public static void Run()
	{
		Thread holder = new(() =>
		{
			lock (Gate)
			{
				Holding.Set();
				Stopwatch held = Stopwatch.StartNew();
				while (!WaitedLongEnough() && held.Elapsed < TimeSpan.FromSeconds(60))
				{
					Thread.Sleep(20);
				}
			}
		});
		holder.Start();
		Holding.Wait();
		Console.WriteLine("the lock is held"); // stop while another thread holds the lock
		holder.Join();
		Thread later = new(() =>
		{
			Console.WriteLine("a later thread"); // stop on another thread once the program has gone on
			lock (Gate)
			{
				turns++;
			}
		});
		later.Start();
		Console.WriteLine(later.Join(TimeSpan.FromSeconds(20)) ? $"taken again, {turns} turns" : "the lock was never let go");
	}
}

// A stop at which an evaluation spins, or sleeps, in a finally block until another thread, paused with the program, lets
// it out once it has been in the block 5 s, longer than the tests give an evaluation: the runtime puts an abort off until
// the block is left, by then after the program has gone on. That thread is in its loop by the stop, past the
// initialization of every type the evaluation uses (Finally's statics, Stopwatch, Thread): paused inside one, it would
// hold the evaluation short of its finally.
internal static class Finally
{
	private static readonly ManualResetEventSlim Looping = new();
	private static long heldSince;
	private static int letOut;
	public static int Turns;

	public static int Spins
	{
		get
		{
			try
			{
				Interlocked.CompareExchange(ref heldSince, Stopwatch.GetTimestamp(), 0);
			}
			finally
			{
				while (Volatile.Read(ref letOut) == 0)
				{
				}
			}
			return ++Turns;
		}
	}

	public static int Sleeps
	{
		get
		{
			try
			{
				Interlocked.CompareExchange(ref heldSince, Stopwatch.GetTimestamp(), 0);
			}
			finally
			{
				while (Volatile.Read(ref letOut) == 0)
				{
					Thread.Sleep(10);
				}
			}
			return ++Turns;
		}
	}

	private static bool HeldLongEnough() => Volatile.Read(ref heldSince) is var since && since != 0 && Stopwatch.GetElapsedTime(since) > TimeSpan.FromSeconds(5);

	public static void Run()
	{
		Thread freer = new(() =>
		{
			Stopwatch waited = Stopwatch.StartNew();
			while (!HeldLongEnough() && waited.Elapsed < TimeSpan.FromSeconds(60))
			{
				Looping.Set();
				Thread.Sleep(20);
			}
			Volatile.Write(ref letOut, 1);
		});
		freer.Start();
		Looping.Wait();
		Console.WriteLine("a finally next"); // stop before an evaluation spins or sleeps in a finally block
		freer.Join();
		Console.WriteLine($"let out, {Turns} turns"); // stop once the evaluation has been let out
	}
}

// One file, LinkedLibrary's Linked.cs, compiled into this program and into LinkedLibrary: each calls its own copy.
internal static class Linking
{
	public static void Run()
	{
		int own = Linked.Twice(2);
		int library = LinkedLibrary.Entry.Twice(3);
		Console.WriteLine($"linked {own} {library}");
	}
}

// LinkedLibrary loaded into two load contexts of its own, one image and two modules, each context's code called in turn.
internal static class Contexts
{
	public static void Run()
	{
		string path = Path.Combine(AppContext.BaseDirectory, "LinkedLibrary.dll");
		MethodInfo[] twices = new MethodInfo[2];
		for (int i = 0; i < twices.Length; i++)
		{
			System.Runtime.Loader.AssemblyLoadContext context = new($"context {i + 1}");
			twices[i] = context.LoadFromAssemblyPath(path).GetType("LinkedLibrary.Entry")!.GetMethod("Twice")!;
		}
		Console.WriteLine("contexts loaded");
		int first = (int)twices[0].Invoke(null, [10])!;
		int second = (int)twices[1].Invoke(null, [11])!;
		Console.WriteLine($"contexts {first} {second}");
	}
}

// By-ref slots an evaluation reads and writes through: ref, out and in parameters (a struct's among them), a ref local, a
// struct method's this; and ref and in parameters of a struct with a [DebuggerDisplay], a record struct and a DateTime,
// and that struct's this in its property, shown beside copies of them.
internal static class Refs
{
	private static readonly int[] Firsts = [1];

	public static void Run()
	{
		int counted = 1;
		IncrementByRef(ref counted);
		AssignOut(out int assigned);
		Tile tile = new() { X = 3, Y = 4 };
		int added = AddOneIn(in counted, in tile);
		int height = 0;
		for (int i = 0; i < 4; i++)
		{
			Climb(ref height);
		}
		tile.Grow(2);
		Console.WriteLine($"refs {counted} {assigned} {added} {Firsts[0]} {height} {tile.X} {tile.Y}");
		Dial dial = new() { Level = 7 };
		Spot spot = new(1, 2);
		DateTime moment = new(2026, 11, 20, 10, 30, 0, DateTimeKind.Utc);
		int shown = Shown(ref dial, in spot, ref moment, out int sum);
		Console.WriteLine($"shown {shown} {sum} {dial.Doubled}");
	}

	private static int Shown(ref Dial dial, in Spot spot, ref DateTime moment, out int sum)
	{
		Dial dialCopy = dial;
		Spot spotCopy = spot;
		DateTime momentCopy = moment;
		sum = dialCopy.Level + spotCopy.X + momentCopy.Day;
		return sum;
	}

	private static int IncrementByRef(ref int value)
	{
		ref int first = ref Firsts[0];
		value += 3;
		return value + first;
	}

	private static void AssignOut(out int value)
	{
		value = 42;
		Console.WriteLine($"assigned {value}");
	}

	private static int AddOneIn(in int value, in Tile iv)
	{
		int one = 1;
		return value + one;
	}

	private static void Climb(ref int value)
	{
		value += 40;
	}
}

// Numbers in a culture of their own, whose separators an evaluation's interpolation must write as the program does.
internal static class Cultured
{
	public static void Run()
	{
		System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
		double d = 1234.5;
		int below = -1234;
		Console.WriteLine($"cultured {d} {d:N1} {d:P0} {below:N0}");
	}
}

// Variables typed by type parameters, the class's (int here) and the method's own (string, and double, a struct), alone and
// in larger types.
internal static class Typed<T>
{
	public static string Make<U>(T t, U u)
	{
		T copy = t;
		U other = u;
		return $"{copy} {t} {other} {u}";
	}

	public static string Wrap<V>(T t, V v) where V : struct
	{
		List<T> list = [t];
		V? maybe = v;
		return FormattableString.Invariant($"{list.Count} {list[0]} {maybe}");
	}
}

[DebuggerDisplay("Dial at {Level}")]
internal struct Dial
{
	public int Level;

	public int Doubled
	{
		get
		{
			int doubled = Level * 2;
			return doubled;
		}
	}
}

internal struct Tile
{
	public int X;
	public int Y;

	public void Grow(int by)
	{
		X += by;
		Y += by;
	}
}

namespace System.Runtime.CompilerServices
{
	// What .NET 11 gives C# 15's unions, which this .NET 10 program declares itself.
	public interface IUnion
	{
		object? Value { get; }
	}

	[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
	public sealed class UnionAttribute : Attribute;
}

// An exception whose Message never returns, spinning (which an abort stops) or sleeping (which none does), around an inner
// exception of its own: a stop names both by the type and the message each was made with.
internal static class Unread
{
	public static void Run(string how)
	{
		try
		{
			throw new UnreadMessageException(how, "made with this message", new InvalidOperationException("and this inner one"));
		}
		catch (UnreadMessageException)
		{
			Console.WriteLine("caught");
		}
	}
}

internal sealed class UnreadMessageException(string how, string message, Exception inner) : Exception(message, inner)
{
	public override string Message
	{
		get
		{
			while (how == "spins")
			{
			}
			Thread.Sleep(Timeout.Infinite);
			return how;
		}
	}
}

// A library's walk of a record's properties from the user's code, as a serializer's is: a frame of its own reads each
// property in turn through a method it calls for each, so a step off the first getter meets that method's call of the next.
internal static class Walks
{
	public static void Run()
	{
		Order order = new("A-1", 3);
		string written = Walker.Write(order);
		Console.WriteLine($"walked {written}");
	}

	public sealed record Order(string Id, int Count)
	{
		public int Doubled
		{
			get
			{
				return Count * 2;
			}
		}
	}

	[DebuggerNonUserCode]
	private static class Walker
	{
		public static string Write(Order order) => $"{Read(order, 0)},{Read(order, 1)}";

		private static object Read(Order order, int which) => which == 0 ? order.Id : order.Doubled;
	}
}
