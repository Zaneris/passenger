using System.Globalization;

namespace FormsApp;

/// <summary>A time as the app writes it in the person's culture, on its own thread and on others, and in cultures it makes or sets itself; each space that isn't a plain one by its number.</summary>
internal static class Times
{
    private static readonly DateTime At = new(2027, 1, 2, 15, 4, 5);

    public static void Run()
    {
        Tell("short", At.ToShortTimeString());
        Tell("long", At.ToLongTimeString());
        Tell("full", At.ToString("F", CultureInfo.CurrentCulture).EndsWith(At.ToLongTimeString(), StringComparison.Ordinal) ? "ends as the long one" : "ends otherwise");
        Tell("plain", At.ToString(CultureInfo.CurrentCulture).EndsWith(At.ToLongTimeString(), StringComparison.Ordinal) ? "ends as the long one" : "ends otherwise");
        Tell("thread", On(() => At.ToShortTimeString()));
        Tell("pool", OnPool(() => At.ToShortTimeString()));
        Tell("named", At.ToString("t", new CultureInfo(CultureInfo.CurrentCulture.Name)));
        foreach (string space in new[] { " ", "\u202F", "\u00A0" })
        {
            Tell($"reads {(int)space[0]:X4}", DateTime.TryParse($"1/2/2027 3:04:05{space}PM", CultureInfo.CurrentCulture, out DateTime read) && read == At ? "yes" : "no");
        }
        Tell("the same as by its name", $"{CultureInfo.CurrentCulture.Equals(new CultureInfo(CultureInfo.CurrentCulture.Name))} {CultureInfo.CurrentCulture.IsReadOnly}");
        CultureInfo.CurrentCulture = new CultureInfo("en-GB") { DateTimeFormat = { ShortTimePattern = "h\u202Fmm\u202Ftt" } };
        Tell("its own", At.ToShortTimeString());
        using Form form = new();
        _ = form.Handle;
        Tell("its own, with a form", At.ToShortTimeString());
    }

    private static string OnPool(Func<string> says)
    {
        string said = string.Empty;
        using ManualResetEventSlim done = new();
        ThreadPool.UnsafeQueueUserWorkItem(_ =>
        {
            said = says();
            done.Set();
        }, null);
        done.Wait();
        return said;
    }

    private static string On(Func<string> says)
    {
        string said = string.Empty;
        Thread other = new(() => said = says());
        other.Start();
        other.Join();
        return said;
    }

    private static void Tell(string what, string text) => Program.Say($"{what} = {string.Concat(text.Select(letter => char.IsWhiteSpace(letter) && letter != ' ' ? $"<{(int)letter:X4}>" : $"{letter}"))}");
}
