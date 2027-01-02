using System.Globalization;
using System.Resources;

namespace Passenger.WindowsForms.SqlServer;

/// <summary>What this server refuses that SQL Server wouldn't, in the person's language (Refusals.resx, by their keys): an app shows an
/// error's message to whoever uses it.</summary>
internal static class Refusals
{
    public const string UnansweredKey = "Unanswered", NotMadeKey = "NotMade", NoFileKey = "NoFile", NotReadableKey = "NotReadable", FileOfVersionKey = "FileOfVersion", FileNotClosedKey = "FileNotClosed", FileDamagedKey = "FileDamaged", FileHoldsKey = "FileHolds", FileHoldsOfVersionKey = "FileHoldsOfVersion", UndoneKey = "Undone", ScriptLeftKey = "ScriptLeft", ScriptRefusedKey = "ScriptRefused", SeveralScriptsKey = "SeveralScripts";

    private static readonly ResourceManager Held = new("Passenger.WindowsForms.SqlServer.Language.Refusals", typeof(Refusals).Assembly);

    public static SqlFault Unanswered(string what, int line = 0) => new(SqlFault.Unanswered, With(UnansweredKey, ("{what}", what))) { Line = line };

    /// <summary>The number SQL Server gives where a database can't be opened, which an app that makes its own looks for.</summary>
    public static SqlFault NotMade(string name) => Unopened(name, With(NotMadeKey, ("{name}", name)));

    /// <summary>The script that makes a database has a part that isn't run here.</summary>
    public static SqlFault ScriptRefused(string name, string file, int line, string why) => Unopened(name, With(ScriptRefusedKey, ("{file}", file), ("{line}", line.ToString(CultureInfo.InvariantCulture)), ("{why}", why)));

    /// <summary>The script that makes a database is one the app's publish left out.</summary>
    public static SqlFault ScriptLeft(string name, string file) => Unopened(name, With(ScriptLeftKey, ("{name}", name), ("{file}", file)));

    public static SqlFault SeveralScripts(string name, string files) => Unopened(name, With(SeveralScriptsKey, ("{files}", files)));

    private static SqlFault Unopened(string name, string why) => new(4060, $"Cannot open database \"{name}\" requested by the login. The login failed. {why}", 11);

    public static SqlFault NoFile(string file) => new(5120, With(NoFileKey, ("{file}", file)));

    public static SqlFault NotReadable(string file, string why) => new(5120, With(NotReadableKey, ("{file}", file), ("{why}", why)));

    public static SqlFault Undone() => new(SqlFault.Lost, With(UndoneKey)) { IsRunning = true };

    internal static string With(string key, params ReadOnlySpan<(string Mark, string Value)> values)
    {
        string text = Held.GetString(key, CultureInfo.CurrentUICulture) ?? key;
        foreach ((string mark, string value) in values)
        {
            text = text.Replace(mark, value, StringComparison.Ordinal);
        }
        return text;
    }
}
