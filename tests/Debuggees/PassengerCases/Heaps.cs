// A priority queue made with a comparer of its own, as a program finds the last stone's weight.
internal static class Heaps
{
	public static void Run() => Console.WriteLine($"heaps {LastStoneWeight([2, 7, 4, 1, 8, 1])}");

	private static int LastStoneWeight(int[] stones)
	{
		PriorityQueue<int, int> maxHeap = new PriorityQueue<int, int>(Comparer<int>.Create((a, b) => b.CompareTo(a)));

		for (int i = 0; i < stones.Length; i++)
		{
			maxHeap.Enqueue(stones[i], stones[i]);
		}

		while (maxHeap.Count > 1)
		{
			int y = maxHeap.Dequeue();
			int x = maxHeap.Dequeue();

			int result = y - x;

			if (result != 0)
			{
				maxHeap.Enqueue(result, result);
			}
		}

		return maxHeap.Count == 0 ? 0 : maxHeap.Dequeue();
	}
}
