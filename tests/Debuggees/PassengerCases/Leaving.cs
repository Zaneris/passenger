using System.Diagnostics;

/// <summary>A program that ends, or waits to be ended, while a process it started runs on for a few seconds, which on macOS and
/// Linux has whatever pipes its runtime left open to it, the debugger's among them.</summary>
static class Leaving
{
	public static void Run(bool waits)
	{
		string program = Environment.ProcessPath!;
		string own = typeof(Leaving).Assembly.Location;
		bool byHost = Path.GetFileNameWithoutExtension(program) == "dotnet";
		using Process left = Process.Start(new ProcessStartInfo(program, byHost ? [own, "stays"] : ["stays"]) { UseShellExecute = false })!;
		Console.WriteLine($"left {left.Id}");
		if (waits)
		{
			Thread.Sleep(Timeout.Infinite);
		}
		Environment.ExitCode = 7;
	}

	public static void Stay() => Thread.Sleep(TimeSpan.FromSeconds(4));
}
