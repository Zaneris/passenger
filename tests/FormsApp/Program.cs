namespace FormsApp;

internal static class Program
{
    private static readonly Lock Writing = new();

    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.ThreadException += (_, thrown) => Say($"failed {thrown.Exception}");
        Application.Run(new MainForm());
        Say("Main ends");
    }

    public static void Say(string what)
    {
        lock (Writing)
        {
            Console.Out.WriteLine(what);
            Console.Out.Flush();
        }
    }
}
