namespace Microsoft.Web.WebView2.Core;

/// <summary>What of WebView2 is not here: named to whoever runs the program (Passenger.WindowsForms' App.TellsData), once each, and the program goes on wherever it can.</summary>
internal static class Lacking
{
    private const string Tells = "Passenger.Forms.Tells";

    public static void Say(string member) => Tell($"WebView2's {member} does nothing on this system");

    public static void Tell(string limit) => (AppContext.GetData(Tells) as Action<string>)?.Invoke(limit);

    /// <summary>What a member gives that nobody answers: nothing, for a number or a text; for an object, which a program would go on to use, the failure WebView2 itself
    /// has for what a browser is too old for.</summary>
    public static T Given<T>(string member)
    {
        Say(member);
        return typeof(T) == typeof(string) ? (T)(object)string.Empty : typeof(T).IsValueType ? default! : throw new NotImplementedException($"WebView2's {member} is not there on this system.");
    }
}
