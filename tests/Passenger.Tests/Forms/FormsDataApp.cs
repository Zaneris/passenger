using System.IO.Compression;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Forms;

/// <summary>An app whose forms keep their data as Visual Studio's data designer has them do it: two typed data sets, real ones of Microsoft's samples (tests/Passenger.Tests/Designers), a connection string in the
/// project's settings, and a database's file SQL Server made, which goes along with the app and is attached from beside it.</summary>
internal static class FormsDataApp
{
    public const string Name = "Orders";

    private static string Designer(string file) => File.ReadAllText(Path.Combine(Debuggees.Root, "tests", "Passenger.Tests", "Designers", file));

    /// <summary>What makes the database the app brings: Shop.mdf.gz is SQL Server 2022's file of it.</summary>
    public static string Script => Designer("Shop.sql").TrimEnd();

    /// <summary>Writes the project into a folder of its own below <paramref name="folder"/>. Each start of it enters a customer and an order, changes two rows and saves all of it, and says
    /// what is there (<see cref="Told"/>).</summary>
    /// <param name="file">The database's file the app brings, where it isn't the one that is kept.</param>
    public static void Write(string folder, string version, string framework, string? file = null)
    {
        const string Older = "System.Data.SqlClient", Newer = "Microsoft.Data.SqlClient";
        string app = Path.Combine(folder, Name);
        Directory.CreateDirectory(Path.Combine(app, "Properties"));
        // The client the two were written for, by its assembly alone; on Windows the newer, as that one needs a library there whose licence isn't an open one.
        bool isWindows = OperatingSystem.IsWindows();
        string client = isWindows ? FormsPackage.Of(Newer) + FormsPackage.Of("Microsoft.Bcl.Cryptography") : $"<Reference Include=\"{Older}\" HintPath=\"{Path.Combine(AppContext.BaseDirectory, Older + ".dll")}\" />";
        File.WriteAllText(Path.Combine(app, Name + ".csproj"), FormsPackage.Project(version, framework, "<AssemblyTitle>Order Book</AssemblyTitle>",
            client + "<Content Include=\"Shop.mdf;settings.ini\" CopyToOutputDirectory=\"PreserveNewest\" />"));
        File.WriteAllText(Path.Combine(app, "NorthwindDataSet.Designer.cs"), For(Designer("NorthwindDataSet.Designer.cs.txt")));
        // Its table is in a schema of its sample's, and here in the one every database has.
        File.WriteAllText(Path.Combine(app, "AdventureWorksLT2008DataSet.Designer.cs"), For(Designer("adventureworkslt2008dataset.designer.cs.txt").Replace("[SalesLT]", "[dbo]", StringComparison.Ordinal).Replace("SalesLT.", "dbo.", StringComparison.Ordinal)));
        string brought = Path.Combine(app, "Shop.mdf");
        if (file is not null)
        {
            File.Copy(file, brought);
        }
        else
        {
            using GZipStream packed = new(File.OpenRead(Path.Combine(Debuggees.Root, "tests", "Passenger.Tests", "Designers", "Shop.mdf.gz")), CompressionMode.Decompress);
            using FileStream into = File.Create(brought);
            packed.CopyTo(into);
        }
        File.WriteAllText(Path.Combine(app, "settings.ini"), "sound=on");
        File.WriteAllText(Path.Combine(app, "App.config"), """
            <?xml version="1.0" encoding="utf-8" ?>
            <configuration>
                <configSections>
                    <sectionGroup name="userSettings" type="System.Configuration.UserSettingsGroup, System.Configuration.ConfigurationManager">
                        <section name="Orders.Properties.Settings" type="System.Configuration.ClientSettingsSection, System.Configuration.ConfigurationManager" allowExeDefinition="MachineToLocalUser" requirePermission="false" />
                    </sectionGroup>
                </configSections>
                <connectionStrings>
                    <add name="Orders.Properties.Settings.ShopConnectionString" connectionString="Data Source=(LocalDB)\MSSQLLocalDB;AttachDbFilename=|DataDirectory|\Shop.mdf;Integrated Security=True;Connect Timeout=30" providerName="System.Data.SqlClient" />
                </connectionStrings>
                <userSettings>
                    <Orders.Properties.Settings>
                        <setting name="Starts" serializeAs="String"><value>0</value></setting>
                    </Orders.Properties.Settings>
                </userSettings>
            </configuration>
            """);
        File.WriteAllText(Path.Combine(app, "Properties", "Settings.Designer.cs"), """
            namespace Orders.Properties {
                [global::System.Runtime.CompilerServices.CompilerGeneratedAttribute()]
                [global::System.CodeDom.Compiler.GeneratedCodeAttribute("Microsoft.VisualStudio.Editors.SettingsDesigner.SettingsSingleFileGenerator", "17.0.0.0")]
                internal sealed partial class Settings : global::System.Configuration.ApplicationSettingsBase {
                    private static Settings defaultInstance = ((Settings)(global::System.Configuration.ApplicationSettingsBase.Synchronized(new Settings())));
                    public static Settings Default { get { return defaultInstance; } }
                    [global::System.Configuration.ApplicationScopedSettingAttribute()]
                    [global::System.Diagnostics.DebuggerNonUserCodeAttribute()]
                    [global::System.Configuration.SpecialSettingAttribute(global::System.Configuration.SpecialSetting.ConnectionString)]
                    [global::System.Configuration.DefaultSettingValueAttribute("Data Source=(LocalDB)\\MSSQLLocalDB;AttachDbFilename=|DataDirectory|\\Shop.mdf;Integrated Security=True;Connect Timeout=30")]
                    public string ShopConnectionString { get { return ((string)(this["ShopConnectionString"])); } }
                    [global::System.Configuration.UserScopedSettingAttribute()]
                    [global::System.Diagnostics.DebuggerNonUserCodeAttribute()]
                    [global::System.Configuration.DefaultSettingValueAttribute("0")]
                    public int Starts { get { return ((int)(this["Starts"])); } set { this["Starts"] = value; } }
                }
            }
            // The two data sets ask for settings of the projects they are from.
            namespace WPFWithWFAndDatabinding.Properties { internal static class Settings { public static class Default { public static string NorthwindConnectionString => Orders.Properties.Settings.Default.ShopConnectionString; } } }
            namespace DataGrid_FrozenColumns.Properties { internal static class Settings { public static class Default { public static string AdventureWorksLT2008ConnectionString => Orders.Properties.Settings.Default.ShopConnectionString; } } }
            """);
        File.WriteAllText(Path.Combine(app, "Program.cs"), """
            using DataGrid_FrozenColumns;
            using WPFWithWFAndDatabinding;
            using WPFWithWFAndDatabinding.NorthwindDataSetTableAdapters;

            namespace Orders;

            internal static class Program
            {
                [STAThread]
                private static void Main()
                {
                    // In place of a dialog nobody would see.
                    Application.ThreadException += (_, thrown) => { Console.Error.WriteLine(thrown.Exception); Environment.Exit(4); };
                    Application.Run(new Book());
                }
            }

            internal sealed class Book : Form
            {
                private readonly NorthwindDataSet northwind = new();
                private readonly CustomersTableAdapter customersTableAdapter = new();
                private readonly OrdersTableAdapter ordersTableAdapter = new();
                private readonly AdventureWorksLT2008DataSet sales = new();
                private readonly DataGrid_FrozenColumns.AdventureWorksLT2008DataSetTableAdapters.TableAdapterManager tableAdapterManager = new() { SalesOrderDetailTableAdapter = new() };
                private readonly BindingSource customersBindingSource = new(), ordersBindingSource = new();
                private readonly DataGridView grid = new() { Dock = DockStyle.Fill };

                public Book()
                {
                    Text = "Orders";
                    customersBindingSource.DataSource = northwind;
                    customersBindingSource.DataMember = "Customers";
                    ordersBindingSource.DataSource = northwind;
                    ordersBindingSource.DataMember = "Orders";
                    grid.DataSource = customersBindingSource;
                    Controls.Add(grid);
                    Load += Book_Load;
                    Shown += (_, _) => { Enter(); customersBindingNavigatorSaveItem_Click(this, EventArgs.Empty); Tell(); BeginInvoke(Close); };
                }

                private void Book_Load(object? sender, EventArgs e)
                {
                    customersTableAdapter.Fill(northwind.Customers);
                    ordersTableAdapter.Fill(northwind.Orders);
                    tableAdapterManager.SalesOrderDetailTableAdapter.Fill(sales.SalesOrderDetail);
                }

                private new void Enter()
                {
                    customersBindingSource.AddNew();
                    DataGridViewRow added = grid.CurrentRow!;
                    (added.Cells["CustomerID"].Value, added.Cells["CompanyName"].Value) = ($"N{northwind.Customers.Count:0000}", "Entered");
                    customersBindingSource.EndEdit();
                    NorthwindDataSet.OrdersRow first = northwind.Orders[0];
                    (first.Freight, first.ShippedDate) = (first.Freight + 1, new DateTime(2024, 5, 7));
                    NorthwindDataSet.OrdersRow order = northwind.Orders.NewOrdersRow();
                    (order.CustomerID, order.Freight, order.OrderDate) = ((string)northwind.Customers[northwind.Customers.Count - 1]["CustomerID"], 10.05m, new DateTime(2024, 5, 8));
                    northwind.Orders.AddOrdersRow(order);
                    sales.SalesOrderDetail[0].OrderQty++;
                    sales.SalesOrderDetail.AddSalesOrderDetailRow(10248, 1, 8, 5m, 0m, 5m);
                }

                private void customersBindingNavigatorSaveItem_Click(object sender, EventArgs e)
                {
                    Validate();
                    customersBindingSource.EndEdit();
                    customersTableAdapter.Update(northwind.Customers);
                    ordersTableAdapter.Update(northwind.Orders);
                    tableAdapterManager.UpdateAll(sales);
                    Orders.Properties.Settings.Default.Starts++;
                    Orders.Properties.Settings.Default.Save();
                    File.AppendAllText(Path.Combine(Application.StartupPath, "log.txt"), "a start\r\n");
                }

                private void Tell()
                {
                    Book_Load(this, EventArgs.Empty);
                    Console.WriteLine($"customers {northwind.Customers.Count} orders {northwind.Orders.Count} last {northwind.Orders[northwind.Orders.Count - 1].OrderID} freight {northwind.Orders[0].Freight:0.00} sold {sales.SalesOrderDetail[0].OrderQty} lines {sales.SalesOrderDetail.Count} settings {Orders.Properties.Settings.Default.Starts} log {File.ReadAllLines(Path.Combine(Application.StartupPath, "log.txt")).Length} {File.ReadAllText("settings.ini").Trim()}");
                }
            }
            """);

        string For(string code) => isWindows ? code.Replace(Older, Newer, StringComparison.Ordinal) : code;
    }

    /// <summary>What the app says at its start of a number, with all that those before it saved.</summary>
    public static string Told(int start, string sound = "on") => $"customers {start + 2} orders {start + 1} last {10248 + start} freight {start + 32}.38 sold {start + 2} lines {start + 1} settings {start} log {start} sound={sound}";
}
