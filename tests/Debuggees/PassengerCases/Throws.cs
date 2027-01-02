/// <summary>A program that throws a thousand times and catches each itself, ten thousand calls between: what recording its calls
/// costs at an exception, which stops nothing, is no reading of them.</summary>
static class Throws
{
	public const int Rounds = 1_000, CallsBetween = 10_000;

	private static int Add(int sum, int i)
	{
		return (sum + i) % 1_000;
	}

	private static void Fail(int round) => throw new InvalidOperationException("round");

	public static void Run()
	{
		int sum = 0;
		for (int round = 0; round < Rounds; round++)
		{
			for (int i = 0; i < CallsBetween; i++)
			{
				sum = Add(sum, i);
			}
			try
			{
				Fail(round);
			}
			catch (InvalidOperationException)
			{
				sum++;
			}
		}
		Console.WriteLine($"threw {sum}");
	}
}
