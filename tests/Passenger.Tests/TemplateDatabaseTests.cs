using System.IO.Pipes;
using Microsoft.Win32;
using Passenger.Core;
using Passenger.Workspace.CustomTools;

namespace Passenger.Tests;

/// <summary>A T4 template that makes a class of a database's table, which most were written for, over SQL Server on this Windows PC by the
/// Windows account, in each way a template names one: LocalDB, a pipe, and a server of this machine, with no port open.</summary>
[Collection(Beside.Name)]
public sealed class TemplateDatabaseTests : IDisposable
{
    private const string Reads = """
        <#@ template language="C#" #>
        <#@ output extension=".cs" #>
        <#@ assembly name="System.Data" #>
        <#@ import namespace="System.Data" #>
        <#@ import namespace="System.Data.SqlClient" #>
        <#
            using (IDbConnection connection = OPENED)
            {
                connection.Open();
                Func<string, IDataReader> read = sql => { IDbCommand command = connection.CreateCommand(); command.CommandText = sql; return command.ExecuteReader(); };
                read("create table tempdb.dbo.NAMED (Id int not null, Title nvarchar(50))").Close();
                try
                {
                    using (IDataReader who = read("select suser_sname(), cast(serverproperty('InstanceName') as nvarchar(200))"))
                    {
                        who.Read();
        #>
        // <#= who[0] #>
        // <#= who[1] #>
        <#
                    }
        #>
        public class NAMED
        {
        <#
                    using (IDataReader columns = read("select COLUMN_NAME, DATA_TYPE from tempdb.INFORMATION_SCHEMA.COLUMNS where TABLE_NAME = 'NAMED' order by ORDINAL_POSITION"))
                    {
                        while (columns.Read())
                        {
        #>
            public <#= (string)columns[1] == "int" ? "int" : "string" #> <#= columns[0] #> { get; set; }
        <#
                        }
                    }
        #>
        }
        <#
                }
                finally
                {
                    read("drop table tempdb.dbo.NAMED").Close();
                }
            }
        #>

        """;

    private readonly string folder = PathNames.Canonical(TestFolders.Create("template-data-"));

    public void Dispose() => TestFolders.Delete(folder);

    [Fact]
    public async Task A_template_makes_a_class_of_a_table_of_SQL_Server_on_this_PC()
    {
        Assert.SkipUnless(HasLocalDb(), "SQL Server LocalDB is not on this machine");
        string standing = $"PASSENGER{Environment.ProcessId}", localDb = await MadeAsync("LocalDb", @"(localdb)\MSSQLLocalDB");
        using CancellationTokenSource ending = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        Task serving = ServeAsync($@"MSSQL${standing}\sql\query", $@"{localDb}\tsql\query", ending.Token);
        await Cases.EachAsync<(string Name, string Server)>(
        [
            ("ItsPipe", $@"np:\\.\pipe\{localDb}\tsql\query"),
            ("NamedInstance", $@".\{standing}"),
            ("ThisMachine", $@"{Environment.MachineName}\{standing}"),
        ], async row => Assert.Equal(localDb, await MadeAsync(row.Name, row.Server)), row => row.Name);
        await ending.CancelAsync();
        await serving.Ended();
    }

    /// <summary>The class made over a server, by the client's own connection and by its factory; the server's instance, which says that it
    /// was the one asked.</summary>
    private async Task<string> MadeAsync(string name, string server)
    {
        string instance = string.Empty;
        // A factory's connection is given its server once it is made.
        foreach ((string way, string opened) in new[]
        {
            ("Own", $"new SqlConnection(@\"Server={server};Integrated Security=True;Connect Timeout=60\"))\n    {{\n"),
            ("Factory", $"System.Data.Common.DbProviderFactories.GetFactory(\"System.Data.SqlClient\").CreateConnection())\n    {{\n        connection.ConnectionString = @\"Server={server};Integrated Security=True\";\n"),
        })
        {
            string table = $"Made{name}{way}{Environment.ProcessId}";
            string text = Reads.ReplaceLineEndings("\n").Replace("NAMED", table, StringComparison.Ordinal).Replace("OPENED)\n    {\n", opened, StringComparison.Ordinal);
            Assert.DoesNotContain("OPENED", text, StringComparison.Ordinal);
            string[] made = Assert.Single((await TemplateToolTests.MadeAsync(folder, $"{table}.tt", text)).Files).Text.ReplaceLineEndings("\n").Split('\n');
            Assert.Equal([$"public class {table}", "{", "    public int Id { get; set; }", "    public string Title { get; set; }", "}"], made.Skip(2).Take(5));
            Assert.EndsWith($"\\{Environment.UserName}", made[0], StringComparison.OrdinalIgnoreCase);
            instance = made[1][3..];
        }
        return instance;
    }

    private static bool HasLocalDb()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }
        using RegistryKey? versions = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Microsoft SQL Server Local DB\Installed Versions");
        return versions is { SubKeyCount: > 0 };
    }

    /// <summary>Stands for a server of this machine whose port is closed: a pipe named as such a server's, over LocalDB's own.</summary>
    private static async Task ServeAsync(string pipe, string over, CancellationToken ending)
    {
        List<Task> serving = [];
        while (!ending.IsCancellationRequested)
        {
            NamedPipeServerStream asked = new(pipe, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            await asked.WaitForConnectionAsync(ending);
            serving.Add(CarryAsync(asked));
        }
        await Task.WhenAll(serving);

        async Task CarryAsync(NamedPipeServerStream from)
        {
            await using NamedPipeServerStream one = from;
            await using NamedPipeClientStream other = new(".", over, PipeDirection.InOut, PipeOptions.Asynchronous);
            await other.ConnectAsync(ending);
            await Task.WhenAny(one.CopyToAsync(other, ending), other.CopyToAsync(one, ending));
        }
    }
}
