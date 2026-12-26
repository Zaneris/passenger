using Microsoft.Data.SqlClient;
using SqlServerAsks;

const string Usage = "takes CASES TOLD [NAME...]: asks a server each file of cases in a database of its own, and writes what it told; or --letters FILE: writes the order of its letters; or --file SCRIPT INTO: has it make a database, and keeps its file and what is in it. The server's connection string is in PASSENGER_SQL_SERVER.";
string? server = Environment.GetEnvironmentVariable("PASSENGER_SQL_SERVER");
if (args.Length < 2 || string.IsNullOrEmpty(server))
{
    Console.Error.WriteLine(Usage);
    return 1;
}
if (args is ["--letters", { } letters])
{
    using SqlConnection one = new(server);
    one.Open();
    Weights.Write(one, letters);
    return 0;
}
if (args is ["--file", { } script, { } into])
{
    Filed.Make(server, script, into);
    return 0;
}
foreach (string file in Directory.GetFiles(args[0], "*.sql").Order(StringComparer.Ordinal))
{
    string name = Path.GetFileNameWithoutExtension(file);
    if (args.Length > 2 && !args[2..].Contains(name, StringComparer.Ordinal))
    {
        continue;
    }
    using SqlConnection connection = new(server);
    connection.Open();
    Telling.Tell(connection, "IF DB_ID('Cases') IS NOT NULL BEGIN ALTER DATABASE Cases SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE Cases; END");
    Telling.Tell(connection, "CREATE DATABASE Cases");
    connection.ChangeDatabase("Cases");
    using StreamWriter told = new(Path.Combine(args[1], name + ".txt")) { NewLine = "\n" };
    int count = 0;
    foreach (string batch in Telling.Batches(File.ReadAllText(file)))
    {
        count++;
        told.WriteLine(batch);
        Telling.Tell(connection, batch).ForEach(told.WriteLine);
    }
    connection.ChangeDatabase("master");
    Console.WriteLine($"{name}: {count} batches");
}
return 0;
