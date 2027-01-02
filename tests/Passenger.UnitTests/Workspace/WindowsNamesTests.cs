using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>What an app names that is there under Windows alone: told at its line, and nothing told that works as it is.</summary>
public sealed class WindowsNamesTests
{
    private const string Uses = "using System.IO.Ports;\nSerialPort port = new();\n";

    private static readonly (string Told, string Text, (int Line, string Named)[] At)[] Rows =
    [
        ("a port in code", Uses + "port.PortName = \"COM3\";", [(3, "COM3")]),
        ("a port in a setting's value", Uses + "<Value Profile=\"(Default)\">COM12</Value>", [(3, "COM12")]),
        ("a port whose number is joined on", Uses + "port.PortName = \"COM\" + number;\nport.PortName = $\"COM{number}\";", [(3, "COM"), (4, "COM")]),
        ("no port in a program without one", "string kind = \"COM3\";", []),
        ("no other word that begins so", Uses + "string mark = \"COMMA\"; string all = \"COM\";", []),
        ("no comment", Uses + "// \"COM3\"", []),
        ("a server elsewhere that takes the Windows account", @"var at = @""Data Source=SHOP\SQLEXPRESS;Initial Catalog=Stock;Integrated Security=True"";", [(1, @"SHOP\SQLEXPRESS")]),
        ("the same as others write it", "<add connectionString=\"Trusted_Connection=yes;Server=tcp:sql.example.com,1433\" />", [(1, "tcp:sql.example.com,1433")]),
        ("no server that takes a password", "var at = \"Server=sql.example.com;User Id=ann;Integrated Security=False\";", []),
        ("no server of this machine", "var at = @\"Server=.\\SQLEXPRESS;Trusted_Connection=True\";\nvar b = \"Server=(local);Integrated Security=SSPI\";\nvar c = \"Data Source=localhost,1433;Integrated Security=true\";", []),
        ("no LocalDB", @"var at = @""Data Source=(LocalDB)\MSSQLLocalDB;Integrated Security=True"";", []),
    ];

    [Fact]
    public void Each_is_told_at_its_line() => Cases.All([.. Rows.Select(row => (row.Told, (Action)(() => Assert.Equal(row.At, WindowsNames.In(["Shop.cs"], _ => row.Text).Select(n => (n.Line, n.Named!))))))]);
}
