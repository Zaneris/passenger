Console.WriteLine($"started {Environment.ProcessId}"); // Main's first line
// Needs a real terminal, as Run and Debug start one in the Terminal window: it clears the screen, puts the cursor where
// it wants, writes in colour, reads a key and a line, tells its debugger a line through Debug and one through Trace,
// and ends with an exit code of its own. With "child" it first starts a program that runs until ended, and says its id.
Console.Clear();
if (args is ["child"])
{
    System.Diagnostics.ProcessStartInfo start = OperatingSystem.IsWindows()
        ? new("ping", ["-n", "600", "127.0.0.1"]) { RedirectStandardOutput = true }
        : new("/bin/sleep", ["600"]);
    System.Diagnostics.Process child = System.Diagnostics.Process.Start(start)!;
    Console.WriteLine($"child {child.Id}");
}
Console.SetCursorPosition(4, 2);
Console.ForegroundColor = ConsoleColor.Red;
Console.Write("red");
Console.ResetColor();
Console.WriteLine(" at the third row's fifth column");
Console.Write("key? ");
ConsoleKeyInfo key = Console.ReadKey(intercept: true);
Console.WriteLine($"key {key.KeyChar}");
Console.Write("line? ");
string? line = Console.ReadLine();
Console.WriteLine($"line {line}");
System.Diagnostics.Debug.WriteLine($"read {line}", "Debug");
System.Diagnostics.Trace.WriteLine("traced as it ends");
return 3;
