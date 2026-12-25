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

    private static void Run(SqlConnection connection, string sql)
    {
        using SqlCommand command = new(sql, connection);
        command.ExecuteNonQuery();
    }
}
