using System.Data;
using System.IO.Compression;
using System.Text;
using Microsoft.Data.SqlClient;

namespace SqlServerAsks;

/// <summary>Asks a server where each letter stands among the others, and writes it as Passenger.WindowsForms.SqlServer's Collation reads
/// it: a weight and an accent's for every letter of Unicode's first plane, then for every byte of a varchar, and the letters that
/// are two. A letter that counts for nothing has neither, one that counts last of all (a hyphen) an accent's alone, and a mark that
/// joins the letter before it <see cref="Joins"/> for a weight and what it adds to that one's accent.</summary>
internal static class Weights
{
    private const int All = char.MaxValue + 1, Bytes = 256;
    private const ushort Joins = ushort.MaxValue;

    /// <summary>The mark that adds one to an accent, so that any other's weight is how often this one makes the same letter (U+3099).</summary>
    private const string One = "NCHAR(12441)";

    private const string Order = "SQL_Latin1_General_CP1_CI_AS";

    public static void Write(SqlConnection connection, string file)
    {
        ushort[] weights = new ushort[All], accents = new ushort[All], byteWeights = new ushort[Bytes], byteAccents = new ushort[Bytes];
        Load(connection, "nchar(1)", Enumerable.Range(1, char.MaxValue).Where(each => !char.IsSurrogate((char)each)).Select(each => (each, ((char)each).ToString())));
        foreach (object[] row in Ask(connection, $"""
            SELECT n, DENSE_RANK() OVER (ORDER BY x COLLATE {Order}), DENSE_RANK() OVER (ORDER BY x COLLATE Latin1_General_CI_AI),
                CASE WHEN N'a'+x+N'b' COLLATE {Order} = N'ab' THEN 1 ELSE 0 END,
                CASE WHEN N'a'+x+N'b' COLLATE {Order} > N'ab' AND N'a'+x+N'b' COLLATE {Order} < N'ac' AND N'a'+x+N'c' COLLATE {Order} > N'ac' THEN 1 ELSE 0 END,
                CASE WHEN N'e'+x COLLATE {Order} LIKE N'_' THEN 1 ELSE 0 END
            FROM #letters
            """))
        {
            (int letter, bool isNothing, bool isLast, bool isJoined) = ((int)row[0], (int)row[3] == 1, (int)row[4] == 1, (int)row[5] == 1);
            accents[letter] = isNothing ? (ushort)0 : (ushort)(long)row[1];
            weights[letter] = isNothing ? (ushort)0 : isLast ? isJoined ? Joins : (ushort)0 : (ushort)(long)row[2];
        }
        ushort[][] pairs = [.. Ask(connection, $"""
            WITH plain AS (SELECT n, x FROM #letters WHERE n BETWEEN 97 AND 122 OR n BETWEEN 224 AND 382)
            SELECT t.n, a.n, b.n FROM #letters t JOIN plain a CROSS JOIN plain b ON t.x COLLATE {Order} = a.x+b.x WHERE t.n > 127 ORDER BY t.n, a.n, b.n
            """).Select(row => row.Select(each => (ushort)(int)each).ToArray()).DistinctBy(each => each[0])];
        Accents(connection, weights, accents, [.. pairs.Select(each => (int)each[0])]);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Encoding western = Encoding.GetEncoding(1252);
        Load(connection, "varchar(1)", Enumerable.Range(1, Bytes - 1).Select(each => (each, western.GetString([(byte)each]))));
        foreach (object[] row in Ask(connection, $"SELECT n, DENSE_RANK() OVER (ORDER BY x COLLATE {Order}) FROM #letters"))
        {
            byteAccents[(int)row[0]] = byteWeights[(int)row[0]] = (ushort)(long)row[1];
        }
        // In a varchar's order a letter with an accent, and one that is two, weighs what its plain one does.
        for (int each = 'A'; each < Bytes; each++)
        {
            char letter = western.GetString([(byte)each])[0];
            char plain = letter switch { 'Æ' or 'æ' => 'A', 'Ø' or 'ø' => 'O', 'ß' => 'S', _ => char.ToUpperInvariant(letter.ToString().Normalize(NormalizationForm.FormD)[0]) };
            if (char.IsAsciiLetterUpper(plain) && byteAccents[each] >= byteAccents['A'])
            {
                byteWeights[each] = byteAccents[plain];
            }
        }
        using GZipStream packed = new(File.Create(file), CompressionLevel.SmallestSize);
        foreach (ushort number in (IEnumerable<ushort>)[.. Steps(weights), .. Steps(accents), .. byteWeights, .. byteAccents, (ushort)pairs.Length, .. pairs.SelectMany(each => each)])
        {
            packed.Write([(byte)number, (byte)(number >> 8)]);
        }
    }

    /// <summary>Puts what each accent weighs in place of where it stands: how often the smallest mark makes it, from the least letter of the
    /// same weight on. A letter none of those marks make of that one differs by more, as a small kana from a large, and begins anew above.</summary>
    private static void Accents(SqlConnection connection, ushort[] weights, ushort[] accents, HashSet<int> pairs)
    {
        const int Times = 256;
        ushort[] ranks = [.. accents];
        List<int> left = [.. Enumerable.Range(1, char.MaxValue).Where(each => weights[each] != 0 && !pairs.Contains(each))];
        for (int step = 0; left.Count > 0; step += Times)
        {
            Dictionary<ushort, char> least = left.GroupBy(each => weights[each]).ToDictionary(each => each.Key, each => (char)each.MinBy(letter => ranks[letter]));
            Load(connection, "nvarchar(3)", left.Select(each => (each, weights[each] == Joins ? $"xx{(char)each}" : $"{least[weights[each]]}{(char)each}")));
            foreach (object[] row in Ask(connection, $"""
                WITH times AS (SELECT TOP {Times} ROW_NUMBER() OVER (ORDER BY (SELECT 1)) - 1 AS k FROM sys.all_columns)
                SELECT n, MIN(k) FROM #letters JOIN times ON SUBSTRING(x, 2, 2) COLLATE {Order} = LEFT(x, 1) + REPLICATE({One}, k) GROUP BY n
                """))
            {
                accents[(int)row[0]] = (ushort)(step + (long)row[1]);
                left.Remove((int)row[0]);
            }
        }
        foreach (IGrouping<ushort, int> letters in Enumerable.Range(1, char.MaxValue).Where(each => weights[each] != 0 && !pairs.Contains(each)).GroupBy(each => weights[each]))
        {
            int[] order = [.. letters.OrderBy(each => ranks[each])];
            for (int i = 1; i < order.Length; i++)
            {
                (int one, int other) = (order[i - 1], order[i]);
                if (accents[one] > accents[other] || ranks[one] == ranks[other] != (accents[one] == accents[other]))
                {
                    throw new InvalidDataException($"U+{other:X4} stands otherwise by its marks than by itself");
                }
            }
        }
    }

    private static IEnumerable<ushort> Steps(ushort[] numbers) => numbers.Select((each, i) => (ushort)(each - (i == 0 ? 0 : numbers[i - 1])));

    private static void Load(SqlConnection connection, string type, IEnumerable<(int Number, string Text)> letters)
    {
        new SqlCommand($"DROP TABLE IF EXISTS #letters; CREATE TABLE #letters (n int PRIMARY KEY, x {type} COLLATE Latin1_General_BIN2)", connection).ExecuteNonQuery();
        using DataTable all = new();
        all.Columns.Add("n", typeof(int));
        all.Columns.Add("x", typeof(string));
        foreach ((int number, string text) in letters)
        {
            all.Rows.Add(number, text);
        }
        using SqlBulkCopy copy = new(connection) { DestinationTableName = "#letters", BulkCopyTimeout = 300 };
        copy.WriteToServer(all);
    }

    private static List<object[]> Ask(SqlConnection connection, string query)
    {
        List<object[]> rows = [];
        using SqlCommand command = new(query, connection) { CommandTimeout = 300 };
        using SqlDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            object[] row = new object[reader.FieldCount];
            reader.GetValues(row);
            rows.Add(row);
        }
        return rows;
    }
}
