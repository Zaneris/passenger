using System.Globalization;
using System.Resources;

namespace Passenger.WindowsForms.SqlServer;

/// <summary>What this server refuses that SQL Server wouldn't, in the person's language (Refusals.resx, by their keys): an app shows an
/// error's message to whoever uses it.</summary>
internal static class Refusals
{
    public const string UnansweredKey = "Unanswered", NotMadeKey = "NotMade", NoFileKey = "NoFile", NotReadableKey = "NotReadable", UndoneKey = "Undone";

    private static readonly ResourceManager Held = new("Passenger.WindowsForms.SqlServer.Language.Refusals", typeof(Refusals).Assembly);

    public static SqlFault Unanswered(string what) => new(SqlFault.Unanswered, With(UnansweredKey, "{what}", what));

    /// <summary>The number SQL Server gives where a database can't be opened, which an app that makes its own looks for.</summary>
    public static SqlFault NotMade(string name) => new(4060, $"Cannot open database \"{name}\" requested by the login. The login failed. {With(NotMadeKey, "{name}", name)}", 11);

    public static SqlFault NoFile(string file) => new(5120, With(NoFileKey, "{file}", file));

    public static SqlFault NotReadable(string file) => new(5120, With(NotReadableKey, "{file}", file));

    public static SqlFault Undone() => new(SqlFault.Lost, With(UndoneKey)) { IsRunning = true };

    internal static string With(string key, string mark = "{}", string value = "") => (Held.GetString(key, CultureInfo.CurrentUICulture) ?? key).Replace(mark, value, StringComparison.Ordinal);
}
