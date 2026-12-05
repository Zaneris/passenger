using System.Diagnostics;

if (args is ["child"])
{
	// The child runs until its parent closes its input.
	Console.In.ReadToEnd();
	return;
}
if (args is ["throws"])
{
	// The pool's threads started and gone round once, so no stop below catches one starting, holding what an evaluation needs.
	Task.WaitAll([.. Enumerable.Range(0, Environment.ProcessorCount).Select(_ => Task.Run(() => Thread.Sleep(50)))]);
	Thread.Sleep(200);
	try
	{
		await ThrowsLaterAsync(2);
	}
	catch (Exception e)
	{
		Console.WriteLine($"caught {e.GetType().Name}");
	}
	return;
}
if (args is ["fails"])
{
	// Main awaits, then throws from its last line's call, so it never returns.
	int price = await PriceAsync(3);
	Console.WriteLine($"price {price}");
	Fail();
}
if (args is ["iterates"])
{
	await TakeTensAsync();
	return;
}
int total = await OuterAsync(3);
Console.WriteLine($"total {total}");
int ran = await Task.Run(RunAsync);
Console.WriteLine($"ran {ran}");
int[] both = await Task.WhenAll(TwiceAsync(1), TwiceAsync(2));
Console.WriteLine($"both {both[0]} {both[1]}");
int tripled = await TripleAsync(4);
Console.WriteLine($"tripled {tripled}");
await WaitForChildAsync();

static async Task<int> OuterAsync(int n)
{
	int sum = 0;
	for (int i = 0; i < n; i++)
	{
		sum += await InnerAsync(i);
		Console.WriteLine($"after {i} sum {sum}");
	}
	int done = await DoneAsync(n);
	sum += done;
	return sum;
}

static async Task<int> InnerAsync(int i)
{
	int before = i;
	await Task.Delay(10);
	int doubled = before * 2;
	return doubled;
}

static async Task<int> DoneAsync(int n)
{
	await Task.CompletedTask;
	int result = n + 1;
	return result;
}

static async Task<int> RunAsync()
{
	int started = 1;
	await Task.Delay(20);
	int ended = started + 1;
	return ended;
}

// Two runs at once, each with a chain of its own once it yields: the second goes on after its delay first.
static async Task<int> TwiceAsync(int which)
{
	await Task.Yield();
	int first = which;
	await Task.Delay(which == 1 ? 200 : 10);
	int second = first * 10;
	return second;
}

// A ValueTask's run, which goes on after its await.
static async ValueTask<int> TripleAsync(int n)
{
	await Task.Delay(10);
	int product = n * 3;
	return product;
}

// .NET 11's own Process.WaitForExitAsync is runtime-async: its await waits for the child, which ends once its input is
// closed. A step into Id first has the debugger decompile Process's module.
static async Task WaitForChildAsync()
{
	ProcessStartInfo start = new(Environment.ProcessPath!, [Environment.GetCommandLineArgs()[0], "child"]) { RedirectStandardInput = true };
	using Process child = Process.Start(start)!;
	int id = child.Id;
	Task exited = child.WaitForExitAsync();
	child.StandardInput.Close();
	await exited;
	Console.WriteLine($"child ended with {child.ExitCode}");
}

// An exception thrown after awaits, through runtime-async callers going on, for its stack trace.
static async Task ThrowsLaterAsync(int depth)
{
	await Task.Yield();
	if (depth > 0)
	{
		await ThrowsLaterAsync(depth - 1);
	}
	throw new InvalidOperationException($"from runtime async at {depth}");
}

static async Task<int> PriceAsync(int quantity)
{
	await Task.Yield();
	return quantity * 12;
}

static void Fail() => throw new InvalidOperationException("no price");

// Each item of an async iterator taken as it comes: the first given at once, each after it once the iterator's await
// goes on, its consumer waiting for it.
static async Task TakeTensAsync()
{
	int taken = 0;
	await foreach (int item in TensAsync(3))
	{
		taken += item;
	}
	Console.WriteLine($"taken {taken}");
}

static async IAsyncEnumerable<int> TensAsync(int count)
{
	for (int i = 1; i <= count; i++)
	{
		yield return i * 10;
		await Task.Yield(); // where the iterator waits after an item
	}
}
