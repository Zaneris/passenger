/// <summary>A till whose total changes in calls a recording holds, for When Did This Change? (#3795): the last call seen with
/// another total is the one that changed it.</summary>
sealed class Changes
{
	private struct Tally { public int Sold; public int Returned; }

	[System.Runtime.CompilerServices.InlineArray(2000)]
	private struct Long { private long first; }

	// Its last field lies past what a recording copies of an object.
	private struct Wide { public Long Ground; public int Last; }

	private sealed class Item { public string Name = ""; public int Price; }

	private int total;
	private string last = "none";
	private Tally tally;
	private Item? best;
	private readonly long[] past = new long[40];
	private Wide wide;

	public int Total { get; private set; }

	private void Add(int price, string name)
	{
		total += price;
		last = name;
		tally.Sold++;
		Total = total;
		if (best is null || price > best.Price)
		{
			best = new Item { Name = name, Price = price };
		}
		wide.Ground[0] = wide.Last = total;
	}

	private void TakeBack()
	{
		tally.Returned++;
	}

	private int Look(int quantity)
	{
		return total * quantity;
	}

	private int Shown(Item? item, int quantity)
	{
		int local = quantity + 1;
		quantity += 5;
		past[0] = local;
		return quantity; // shown
	}

	private int Collected()
	{
		GC.Collect();
		int now = Look(2);
		return now; // collected
	}

	private static IEnumerable<int> Counted(int first)
	{
		yield return first;
		yield return first + 5;
		yield return first + 5;
	}

	public static void Run()
	{
		foreach (int each in Counted(4))
		{
			Console.WriteLine($"counted {each}");
		}
		Changes till = new();
		till.TakeBack();
		till.Add(3, "tea");
		till.Look(1);
		till.Add(12, "cake");
		till.Look(1);
		int looked = till.Look(1);
		till.Shown(till.best, 2);
		till.Shown(till.best, 4);
		looked += till.Look(2);
		till.Collected();
		Console.WriteLine($"looked {looked}");
	}

	private readonly List<string> said = [];

	private void Take(int price)
	{
		said.Add($"Take({price}) {total}");
		total -= price;
	}

	private void Pass(int price)
	{
		said.Add($"Pass({price}) {total}");
		total += 0;
	}

	/// <summary>Three tills called at random, a collection now and then, each saying of itself what its total was as each of its
	/// calls began: what is asked of the recording must agree with it.</summary>
	public static void Random(int seed)
	{
		Random random = new(seed);
		Changes a = new(), b = new(), c = new();
		for (int i = 0; i < 60; i++)
		{
			Changes till = random.Next(3) switch { 0 => a, 1 => b, _ => c };
			int price = random.Next(4);
			switch (random.Next(40))
			{
				case < 20:
					till.Take(price);
					break;
				case < 39:
					till.Pass(price);
					break;
				default:
					GC.Collect();
					a.said.Clear();
					b.said.Clear();
					c.said.Clear();
					break;
			}
		}
		foreach (Changes till in (Changes[])[a, b, c])
		{
			Console.WriteLine($"{till.total}|{string.Join('|', till.said)}");
		}
		Console.WriteLine("asked");
	}
}
