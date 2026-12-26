using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Passenger.Tests.Debugging.Helpers;
using SqlServerAsks;

namespace Passenger.Tests.Forms;

/// <summary>What stands for SQL Server LocalDB in a Windows Forms app off Windows (src/Passenger.WindowsForms.SqlServer) held to what a server
/// told of the same questions (tests/SqlServerAsks): each batch's types, rows, counts and errors, over Microsoft's own client. What
/// isn't answered is refused as such, and Told/Refused.txt lists it.</summary>
[Collection(Beside.Name)]
public sealed partial class SqlServerAnswersTests
{
    private static string Asks(params string[] parts) => Path.Combine([Debuggees.Root, "tests", "SqlServerAsks", .. parts]);

    [Fact]
    public void Every_answer_is_SQL_Servers()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), SqlServerRig.OnWindows);
        HashSet<string> listed = [.. File.ReadLines(Asks("Told", "Refused.txt"))];
        List<string> refused = [], unlike = [];
        foreach (string file in Directory.GetFiles(Asks("Cases"), "*.sql").Order(StringComparer.Ordinal))
        {
            // A server of its own for each, as each begins with an empty database.
            using SqlConnection connection = (SqlConnection)new SqlServerRig().Made(SqlServerRig.Newer, "Cases");
            Queue<string> told = new(File.ReadLines(Asks("Told", Path.GetFileNameWithoutExtension(file) + ".txt")));
            foreach (string batch in Telling.Batches(File.ReadAllText(file)))
            {
                Assert.True(batch.Split('\n').All(line => told.TryDequeue(out string? known) && known == line), $"{Path.GetFileName(file)} has changed since a server was asked: {batch}");
                List<string> wanted = [];
                while (told.TryPeek(out string? next) && next.StartsWith("  ", StringComparison.Ordinal))
                {
                    wanted.Add(told.Dequeue());
                }
                List<string> got = Telling.Tell(connection, batch);
                if (Alike(wanted).SequenceEqual(Alike(got)))
                {
                    continue;
                }
                // The number of an error the app raises itself as well, which is then told alike.
                if (got.Exists(line => line.StartsWith("  error 50000,", StringComparison.Ordinal)))
                {
                    refused.Add(batch);
                }
                else
                {
                    unlike.Add($"{batch}\nSQL Server:\n{string.Join('\n', wanted)}\nhere:\n{string.Join('\n', got)}");
                }
            }
        }
        Assert.True(unlike.Count == 0, $"{unlike.Count} answers are not SQL Server's:\n{string.Join("\n\n", unlike.Take(10))}");
        Assert.True(listed.SetEquals(refused), $"Told/Refused.txt lists other batches than are refused: {string.Join("\n", listed.Except(refused).Concat(refused.Except(listed)))}");
    }

    /// <summary>Whether a value that is worked out may be NULL isn't told alike: a server says of some that they can't, which no
    /// app's column is named by.</summary>
    private static IEnumerable<string> Alike(IEnumerable<string> lines) => lines.Select(line => WorkedOut().Replace(line, "$1"));

    [GeneratedRegex(@"(\? [a-z0-9]+(\([^)]*\))?) not null", RegexOptions.CultureInvariant)]
    private static partial Regex WorkedOut();
}
