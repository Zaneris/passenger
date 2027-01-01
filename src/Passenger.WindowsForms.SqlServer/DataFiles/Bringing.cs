using System.Globalization;
using System.Security.Cryptography;
using Passenger.WindowsForms.SqlServer.Language;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.DataFiles;

/// <summary>Brings what is in a file SQL Server made over to one of this server's beside it, once, and whole or not at all: its tables are made by
/// the very statements a script would make them by. The file itself is only read. Where it is another later, as a build has put a newer one
/// there, it is brought over anew if the app has written nothing since, and else let be, which is said.</summary>
internal static class Bringing
{
    private const string Extension = ".db", Note = "~brought";

    /// <summary>The file of this server's that has what is in one of SQL Server's.</summary>
    public static string Over(Instance instance, string from)
    {
        using FileStream alone = Scripts.Alone(Path.Combine(instance.Folder, "scripts.lock"));
        string to = Place(instance, from), sum = Sum(from);
        if (File.Exists(to))
        {
            using Sqlite known = new(to);
            if (IsKept(known))
            {
                return to;
            }
        }
        Instance apart = instance.Apart();
        try
        {
            string made = Make(apart, from, sum);
            instance.Between?.Invoke();
            if (File.Exists(to))
            {
                using Sqlite old = new(to) { Patience = TimeSpan.Zero };
                // Looked at again with nobody else in it: the app may have written while the new one was made.
                if (!old.IsAlone() || IsKept(old))
                {
                    return to;
                }
                instance.Between?.Invoke();
                using Sqlite whole = new(made);
                old.TakeIn(whole);
            }
            else
            {
                Instance.Settle(made);
                File.Move(made, to);
            }
        }
        finally
        {
            Directory.Delete(apart.Folder, recursive: true);
        }
        ConnectionText.Tell($"the data of {from} is brought over to {to}, where the app reads and writes it: SQL Server's own file is only read, and stays as it is");
        return to;

        // Whether the copy there stays: it is of this very file, or the app has written to it since, which is told once.
        bool IsKept(Sqlite known)
        {
            object?[] note = known.Ask($"SELECT sum, written, told FROM {Catalog.Quoted(Note)}").Single();
            if (note[0] as string == sum)
            {
                return true;
            }
            if (note[1] is not 1L)
            {
                return false;
            }
            if (note[2] as string != sum)
            {
                ConnectionText.Tell($"{from} is another file than the one its data was brought over from. The app has written to {to} since, which stays as it is; without that file the new one is brought over");
                known.Run($"UPDATE {Catalog.Quoted(Note)} SET told=?1", sum);
            }
            return true;
        }
    }

    /// <summary>Beside the file, or among the person's databases where that folder isn't to be written in.</summary>
    private static string Place(Instance instance, string from)
    {
        string beside = from + Extension;
        if (File.Exists(beside))
        {
            return beside;
        }
        // Of an app that had no folder of its own for it yet (OwnFolder).
        if (OwnFolder.Before(from) is { } before && Among(before) is var kept && File.Exists(kept))
        {
            return kept;
        }
        try
        {
            using FileStream tried = new(beside + ".new", FileMode.Create, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            return beside;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Among(from);
        }

        string Among(string file) => Path.Combine(instance.Folder, $"{Path.GetFileNameWithoutExtension(file)}-{Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(file)))[..12]}.mdf{Extension}");
    }

    /// <summary>What is in the file, in a few letters: a copy of the same one, whenever it was made, has the same.</summary>
    private static string Sum(string from)
    {
        using FileStream stream = new(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static string Make(Instance apart, string from, string sum)
    {
        const string Name = "brought";
        using DataFile file = new(from);
        file.Check();
        Contents contents = new(file);
        Scripts.Hearing hearing = new();
        using (Session session = new(apart, apart.Find(Instance.First)!))
        {
            Run($"CREATE DATABASE {Name}");
            session.Move(Name);
            contents.Schemas.ForEach(each => Run($"CREATE SCHEMA {Named(each)}"));
            foreach (FileTable table in contents.Tables)
            {
                Run(Made(table));
                session.Fill(table.Name, [.. table.Columns.Select(each => each.Name)], contents.RowsOf(table), table.Columns.Select(each => each.Numbers).FirstOrDefault(each => each is not null));
            }
            foreach (FileTable table in contents.Tables)
            {
                foreach (FileIndex index in table.Indexes.Where(each => !each.IsPrimary && !each.IsRule))
                {
                    Run($"CREATE {(index.IsUnique ? "UNIQUE " : string.Empty)}INDEX {Named(index.Name)} ON {Whole(table.Name)} {Listed(index)}{(index.Where is null ? string.Empty : $" WHERE {index.Where}")}");
                }
                // One that is switched off holds nobody to anything; one that rows already there break is held to from now on, as before.
                foreach (FileLink link in table.Links.Where(each => !each.IsOff))
                {
                    Run($"ALTER TABLE {Whole(table.Name)} WITH NOCHECK ADD CONSTRAINT {Named(link.Name)} FOREIGN KEY ({Joined(link.Columns)}) REFERENCES {Whole(link.To)} ({Joined(link.Theirs)}) ON DELETE {link.OnDelete} ON UPDATE {link.OnUpdate}");
                }
            }
            foreach ((string name, string kind, string text) in contents.Written)
            {
                if (kind == "P")
                {
                    session.KeepProcedure(name, text);
                }
                else
                {
                    session.KeepOther(name, text);
                }
            }
            // Last, so that none runs of what is brought over.
            contents.Triggers.ForEach(session.KeepTrigger);

            void Run(string sql)
            {
                session.Execute(sql, null, hearing);
                if (hearing.First.Why is { } why)
                {
                    throw UnreadException.Holds(why);
                }
            }
        }
        string made = apart.Find(Name)!.File;
        using (Sqlite store = new(made))
        {
            store.Run($"CREATE TABLE {Catalog.Quoted(Note)}(sum TEXT, written INTEGER, told TEXT) STRICT");
            store.Run($"INSERT INTO {Catalog.Quoted(Note)} VALUES (?1,0,NULL)", sum);
            store.Run("PRAGMA wal_checkpoint(TRUNCATE)");
        }
        return made;
    }

    private static string Named(string name) => $"[{name.Replace("]", "]]", StringComparison.Ordinal)}]";

    private static string Whole(string kept) => $"{Named(InSchema.Schema(kept))}.{Named(InSchema.Bare(kept))}";

    private static string Joined(IEnumerable<string> names) => string.Join(',', names.Select(Named));

    private static string Listed(FileIndex index) => $"({string.Join(',', index.Columns.Select(each => $"{Named(each.Column)}{(each.IsDown ? " DESC" : string.Empty)}"))})";

    private static string Made(FileTable table)
    {
        IEnumerable<string> parts = table.Columns.Select(each =>
        {
            string numbers = each.Numbers is { } own ? string.Create(CultureInfo.InvariantCulture, $" IDENTITY({own.Seed},{own.Step})") : string.Empty;
            string preset = table.Presets.FirstOrDefault(one => one.Column == each.Name) is { } rule ? $" CONSTRAINT {Named(rule.Name)} DEFAULT {rule.Text}" : string.Empty;
            return $"{Named(each.Name)} {each.Type}{numbers}{preset}{(each.IsNull ? " NULL" : " NOT NULL")}";
        });
        parts = parts.Concat(table.Indexes.Where(each => each.IsPrimary || each.IsRule).Select(each => $"CONSTRAINT {Named(each.Name)} {(each.IsPrimary ? "PRIMARY KEY" : "UNIQUE")} {(each.IsClustered ? "CLUSTERED" : "NONCLUSTERED")} {Listed(each)}"));
        parts = parts.Concat(table.Checks.Where(each => !each.IsOff).Select(each => $"CONSTRAINT {Named(each.Name)} CHECK {each.Text}"));
        return $"CREATE TABLE {Whole(table.Name)} ({string.Join(", ", parts)})";
    }
}
