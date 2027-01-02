using System.Globalization;
using System.Text;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.Language;

/// <summary>The .sql scripts an app brings along: where a person on Windows runs one by hand to make the app's database, it is run here as
/// the app first asks for that. Only the one script that says CREATE DATABASE for it, only where there is none, and whole: with a part
/// that is refused here nothing of it stays. What SQL Server refuses too is passed over, as a person's tool does.</summary>
internal static class Scripts
{
    /// <summary>The folder beside the app its build puts them in.</summary>
    public const string FolderName = "Passenger.WindowsForms.SqlServer.scripts";

    /// <summary>The file beside a published app that names the databases it lacks the scripts for, each with its script's name after a tab.</summary>
    public const string LeftName = "Passenger.WindowsForms.SqlServer.left";

    private static readonly Lock Running = new();

    /// <summary>The database made by the script for it; null where no script makes it.</summary>
    public static Database? Make(Instance instance, string name)
    {
        string folder = Path.Combine(instance.Beside, FolderName);
        List<Script> making = !Directory.Exists(folder) ? [] : [.. Directory.EnumerateFiles(folder, "*.sql", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(Script.Read).Where(each => each.Makes(name))];
        if (making.Count > 1)
        {
            throw Refusals.SeveralScripts(name, string.Join(", ", making.Select(each => Path.GetRelativePath(folder, each.File))));
        }
        if (making is not [var script])
        {
            string left = Path.Combine(instance.Beside, LeftName);
            if (File.Exists(left) && File.ReadLines(left).Select(each => each.Split('\t')).FirstOrDefault(each => each is [{ } lacked, _] && lacked.Equals(name, StringComparison.OrdinalIgnoreCase)) is [_, { } file])
            {
                throw Refusals.ScriptLeft(name, file);
            }
            return null;
        }
        lock (Running)
        {
            // Another program of the person's may be at it at this moment: the second waits, and finds what the first has made.
            using FileStream alone = Alone(Path.Combine(instance.Folder, "scripts.lock"));
            return instance.Find(name) ?? Run(script, instance, name);
        }
    }

    /// <summary>Held by one program at a time, whoever's process it is.</summary>
    public static FileStream Alone(string file)
    {
        const int Apart = 50;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        for (TimeSpan left = TimeSpan.FromSeconds(60); ; left -= TimeSpan.FromMilliseconds(Apart))
        {
            try
            {
                return new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (left > TimeSpan.Zero)
            {
                Thread.Sleep(Apart);
            }
        }
    }

    /// <summary>Runs a script in an instance of its own beside the app's, whose databases are the app's only once it has ended.</summary>
    private static Database? Run(Script script, Instance instance, string name)
    {
        Instance apart = instance.Apart();
        try
        {
            Hearing hearing = new();
            using (Session session = new(apart, apart.Find(Instance.First)!))
            {
                foreach ((string batch, int line, int times) in script.Batches)
                {
                    for (int i = 0; i < times; i++)
                    {
                        hearing.From = line;
                        session.Execute(batch, null, hearing);
                        if (hearing.Refused is { } refused)
                        {
                            throw Refusals.ScriptRefused(name, Path.GetFileName(script.File), line + Math.Max(0, refused.Line - 1), refused.Message);
                        }
                    }
                }
            }
            instance.Adopt(apart);
            Database? made = instance.Find(name);
            if (made is not null)
            {
                string passed = hearing.Passed switch
                {
                    0 => string.Empty,
                    var count => $". {count.ToString(CultureInfo.InvariantCulture)} of its statements were refused as SQL Server refuses them too, the first in line {hearing.First.Line.ToString(CultureInfo.InvariantCulture)}: {hearing.First.Why}",
                };
                ConnectionText.Tell($"the app's script {Path.GetFileName(script.File)} made its database {name} in {made.File}{passed}");
            }
            return made;
        }
        finally
        {
            Directory.Delete(apart.Folder, recursive: true);
        }
    }

    /// <summary>Hears what a script is answered with, of which only its errors matter.</summary>
    internal sealed class Hearing : IHears
    {
        public SqlFault? Refused { get; private set; }

        /// <summary>How many errors were SQL Server's own.</summary>
        public int Passed { get; private set; }

        /// <summary>The first of those, by its line in the script.</summary>
        public (int Line, string Why) First { get; private set; }

        /// <summary>The line the part begins in that runs now.</summary>
        public int From { get; set; }

        public void Fields(IReadOnlyList<Field> fields, bool withKeys)
        {
        }

        public void Row(IReadOnlyList<object?> row)
        {
        }

        public void Done(long? count)
        {
        }

        public void Fault(SqlFault fault)
        {
            Refused ??= fault.IsRefusal || fault.IsLost ? fault : null;
            First = Passed++ == 0 ? (From + Math.Max(0, fault.Line - 1), fault.Message) : First;
        }

        public void Said(string text, int number = 0, byte grade = 0)
        {
        }

        public void Begun()
        {
        }

        public void Committed()
        {
        }

        public void Undone()
        {
        }
    }
}

/// <summary>A script's file, in the parts a person's tool sends one after another: those between its lines of GO.</summary>
/// <param name="File">Where it is.</param>
/// <param name="Batches">Each part, the line it begins in and how often it is sent (GO 5).</param>
/// <param name="Made">The databases it makes, by their names.</param>
internal sealed record Script(string File, IReadOnlyList<(string Text, int Line, int Times)> Batches, IReadOnlyList<string> Made)
{
    public bool Makes(string name) => Made.Contains(name, StringComparer.OrdinalIgnoreCase);

    public static Script Read(string file)
    {
        IList<TSqlParserToken> tokens = new TSql160Parser(initialQuotedIdentifiers: true).GetTokenStream(new StringReader(Text(file)), out _);
        List<string> made = [];
        for (int i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].TokenType == TSqlTokenType.Create && After(i) is var kind && Is(kind, TSqlTokenType.Database) && After(kind) is var name && (Is(name, TSqlTokenType.Identifier) || Is(name, TSqlTokenType.QuotedIdentifier)))
            {
                made.Add(Identifier.DecodeIdentifier(tokens[name].Text, out _));
            }
        }
        List<(string, int, int)> batches = [];
        for (int from = 0, i = 0; i <= tokens.Count; i++)
        {
            if (i < tokens.Count && tokens[i].TokenType != TSqlTokenType.Go)
            {
                continue;
            }
            string text = string.Concat(Enumerable.Range(from, i - from).Select(at => tokens[at].Text));
            bool isCounted = i < tokens.Count && Is(After(i), TSqlTokenType.Integer) && tokens[After(i)].Line == tokens[i].Line;
            if (!string.IsNullOrWhiteSpace(text))
            {
                batches.Add((text, tokens[from].Line, isCounted ? int.Parse(tokens[After(i)].Text, CultureInfo.InvariantCulture) : 1));
            }
            i = isCounted ? After(i) : i;
            from = i + 1;
        }
        return new Script(file, batches, made);

        bool Is(int at, TSqlTokenType type) => at < tokens.Count && tokens[at].TokenType == type;

        int After(int at)
        {
            do
            {
                at++;
            }
            while (at < tokens.Count && tokens[at].TokenType is TSqlTokenType.WhiteSpace or TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment);
            return at;
        }
    }

    /// <summary>A script's text: in the encoding its first bytes tell, else UTF-8, and Windows' Western letters where it isn't that.</summary>
    private static string Text(string file)
    {
        byte[] bytes = System.IO.File.ReadAllBytes(file);
        try
        {
            using StreamReader reader = new(new MemoryStream(bytes), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true), detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }
        catch (DecoderFallbackException)
        {
            return Collation.Western.GetString(bytes);
        }
    }
}
