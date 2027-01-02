using System.Data;
using Microsoft.Data.SqlClient;

namespace ShopApp;

/// <summary>Makes its database where there is none yet, adds a customer, and shows them all in a grid; says what the grid shows.</summary>
internal static class Program
{
    private const string Server = @"Data Source=(LocalDB)\MSSQLLocalDB;Integrated Security=True;Connect Timeout=30";

    [STAThread]
    private static void Main(string[] args)
    {
        if (args is ["--library"])
        {
            Library();
            return;
        }
        if (args is ["--pairs", { } who])
        {
            Pairs(who);
            return;
        }
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Shop");
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, "Shop.mdf");
        string shop = $"{Server};AttachDbFilename={file}";
        if (!File.Exists(file))
        {
            using SqlConnection server = new(Server);
            server.Open();
            Run(server, $"CREATE DATABASE [Shop] ON PRIMARY (NAME = Shop_Data, FILENAME = '{file}') LOG ON (NAME = Shop_Log, FILENAME = '{file.Replace(".mdf", "_log.ldf", StringComparison.Ordinal)}')");
            using SqlConnection made = new() { ConnectionString = shop };
            made.Open();
            Run(made, "CREATE TABLE customers (id INT PRIMARY KEY IDENTITY(1,1), name NVARCHAR(100) NOT NULL UNIQUE, spent DECIMAL(10,2) NOT NULL DEFAULT 0, joined DATE NOT NULL)");
            Console.WriteLine("made");
        }

        using SqlConnection connection = new(shop);
        connection.Open();
        using (SqlCommand add = new("INSERT INTO customers (name, spent, joined) VALUES (@name, @spent, @joined)", connection))
        {
            add.Parameters.AddWithValue("@name", args[0]);
            add.Parameters.AddWithValue("@spent", 19.99m);
            add.Parameters.AddWithValue("@joined", new DateTime(2024, 5, 6));
            Console.WriteLine($"added {add.ExecuteNonQuery()}");
        }

        using SqlDataAdapter adapter = new("SELECT name, spent, joined FROM customers ORDER BY name", shop);
        using DataTable customers = new();
        adapter.Fill(customers);
        using Form form = new() { ShowInTaskbar = false };
        using DataGridView grid = new() { DataSource = customers, AllowUserToAddRows = false };
        form.Controls.Add(grid);
        // A grid takes its rows as its window is made, shown or not.
        form.CreateControl();
        _ = grid.Handle;
        foreach (DataGridViewRow row in grid.Rows)
        {
            Console.WriteLine($"{row.Cells[0].Value} {row.Cells[1].Value} {row.Cells[2].Value:yyyy-MM-dd}");
        }
        Console.WriteLine($"its own string: {connection.ConnectionString == shop}");
    }

    /// <summary>Does as a library does whose own code no build of the app's changes, Entity Framework above all: connections made where nobody has turned
    /// their strings, and strings for other databases made of theirs.</summary>
    private static void Library()
    {
        const string Own = Server + ";Initial Catalog=Own;MultipleActiveResultSets=True";
        using SqlConnection own = Made(Own);
        try
        {
            own.Open();
        }
        catch (SqlException e)
        {
            Console.WriteLine(e.Number);
        }
        using (SqlConnection master = Made(new SqlConnectionStringBuilder(Text(own)) { InitialCatalog = "master" }.ConnectionString))
        {
            master.Open();
            Run(master, "CREATE DATABASE Own");
        }
        using SqlConnection again = Made(Own);
        again.Open();
        Run(again, "CREATE TABLE goods (id int); INSERT INTO goods VALUES (1), (2)");
        using SqlConnection beside = Made(new SqlConnectionStringBuilder(Text(again)) { ApplicationName = "beside" }.ConnectionString);
        beside.Open();
        using SqlCommand count = new("SELECT COUNT(*) FROM goods", beside);
        Console.WriteLine($"{count.ExecuteScalar()} in {beside.Database}");
        Console.WriteLine($"its own string: {again.ConnectionString == Own}");

        static string Text(SqlConnection of) => (string)typeof(SqlConnection).GetProperty("ConnectionString")!.GetValue(of)!;

        static SqlConnection Made(string text) => (SqlConnection)Activator.CreateInstance(typeof(SqlConnection), text)!;
    }

    /// <summary>Saves two rows and their count at a time, over and over, and says each once it is saved: until the program is ended.</summary>
    private static void Pairs(string who)
    {
        for (int turn = 1; ; turn++)
        {
            using SqlConnection connection = new($"{Server};Initial Catalog=Both");
            connection.Open();
            using SqlTransaction transaction = connection.BeginTransaction();
            foreach (string sql in (string[])["INSERT INTO pairs(who, turn) VALUES (@who, @turn)", "UPDATE turns SET n = n + 1 WHERE who = @who", "INSERT INTO pairs(who, turn) VALUES (@who, @turn)"])
            {
                using SqlCommand command = new(sql, connection, transaction);
                command.Parameters.AddWithValue("@who", who);
                command.Parameters.AddWithValue("@turn", turn);
                command.ExecuteNonQuery();
            }
            transaction.Commit();
            Console.WriteLine(turn);
        }
    }

    private static void Run(SqlConnection connection, string sql)
    {
        using SqlCommand command = new(sql, connection);
        command.ExecuteNonQuery();
    }
}
