using System.Reflection;
using System.Security.Cryptography;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Run;
using Passenger.App.WinForms;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>A form with a control of a library its maker's setup put into Windows' assembly cache, of which a build copies nothing (#4361). A library of the test's own is put there and taken out again, which takes
/// an administrator and changes the machine meanwhile, so only on a runner, which is thrown away.</summary>
public sealed class WinFormsInstalledTests
{
    private const string Library = "PassengerTrial.Gauges";

    [AvaloniaFact]
    public void A_control_of_a_library_installed_into_windows_assembly_cache_is_listed_and_drawn()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows() && TestRun.OnRunner && Environment.IsPrivilegedProcess, "A library is put into the machine's assembly cache, which only a runner's administrator does here");
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        string made = PathNames.Canonical(TestFolders.Create("installed-")), folder = PathNames.Canonical(TestFolders.Create("installing-"));
        string library = Signed(made);
        string token = string.Concat(AssemblyName.GetAssemblyName(library).GetPublicKeyToken()!.Select(b => b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture)));
        string held = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Microsoft.NET", "assembly", "GAC_MSIL", Library);
        Cache("GacInstall", library);
        try
        {
            Assert.True(File.Exists(Path.Combine(held, $"v4.0_1.2.3.4__{token}", $"{Library}.dll")), $"Windows didn't take the library into its cache at {held}");
            Write(folder, token);
            MainWindow window = Ui.OpenFolder(folder, languageServer: false);
            try
            {
                BuildOutcome built = Ui.Await(window.BuildAsync(), "the project's build", TimeSpan.FromMinutes(4));
                Assert.True(built.Succeeded, string.Join("\n", built.Output));
                Assert.Empty(Directory.EnumerateFiles(Path.Combine(folder, "Old", "bin"), $"{Library}.dll", SearchOption.AllDirectories));
                window.OpenFile(Path.Combine(folder, "Old", "Form1.cs"));
                FormDesignPane pane = WinFormsDesignerTests.Drawn(window);
                Ui.WaitFor(() => pane.Design.DrawnFrom is not null, () => $"the form drawn from its build, not \"{pane.Design.Status}\"", TimeSpan.FromMinutes(2));
                Assert.Null(WinFormsDesignerTests.Component(pane, "gauge1").Stopped);
                Ui.WaitFor(() => pane.Design.Toolbox.Any(e => e.Name == "Gauge"), "the installed library's control in the Toolbox");
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            Cache("GacRemove", library);
        }
        Assert.False(Directory.Exists(held) && Directory.EnumerateFiles(held, "*.dll", SearchOption.AllDirectories).Any(), $"The library is still in Windows' cache at {held}");
    }

    /// <summary>Puts a library into the cache or takes it out, by .NET Framework's own (System.EnterpriseServices), which Windows PowerShell runs on.</summary>
    private static void Cache(string does, string library)
    {
        ChildResult done = Ui.Await(ChildProcesses.RunAsync(ChildProcesses.Command("powershell.exe", ["-NoProfile", "-Command",
            $"Add-Type -AssemblyName System.EnterpriseServices; (New-Object System.EnterpriseServices.Internal.Publish).{does}('{library}')"])), $"{does} of {library}");
        Assert.True(done.Succeeded, done.Output + done.Error);
    }

    /// <summary>The library, signed with a key made for it, as the cache takes no other.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static string Signed(string folder)
    {
        using (RSACryptoServiceProvider key = new(2048))
        {
            File.WriteAllBytes(Path.Combine(folder, "own.snk"), key.ExportCspBlob(includePrivateParameters: true));
        }
        string project = TestFolders.Write(folder, $"{Library}.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net48</TargetFramework>\n    <OutputType>Library</OutputType>\n    <UseWindowsForms>true</UseWindowsForms>\n"
            + "    <AssemblyVersion>1.2.3.4</AssemblyVersion>\n    <SignAssembly>true</SignAssembly>\n    <AssemblyOriginatorKeyFile>own.snk</AssemblyOriginatorKeyFile>\n  </PropertyGroup>\n</Project>\n");
        TestFolders.Write(folder, "Gauge.cs", "namespace PassengerTrial.Gauges\n{\n    public class Gauge : System.Windows.Forms.Control\n    {\n    }\n}\n");
        ChildResult built = Ui.Await(ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["build", project, "-nologo"], folder), limit: Restore.Limit), "the library's build");
        Assert.True(built.Succeeded, built.Output);
        return Path.Combine(folder, "bin", "Debug", "net48", $"{Library}.dll");
    }

    /// <summary>A project of the older format that names the library as Visual Studio does, with no path.</summary>
    private static void Write(string folder, string token)
    {
        TestFolders.Write(folder, "Old/Old.csproj", OldFrameworkProjectsTests.Project("Old", "Library", ["System", "System.Drawing", "System.Windows.Forms", $"{Library}, Version=1.2.3.4, Culture=neutral, PublicKeyToken={token}"],
            "<Compile Include=\"Form1.cs\"><SubType>Form</SubType></Compile>", "<Compile Include=\"Form1.Designer.cs\"><DependentUpon>Form1.cs</DependentUpon></Compile>"));
        TestFolders.Write(folder, "Old/Form1.cs", "namespace Old\n{\n    public partial class Form1 : System.Windows.Forms.Form\n    {\n        public Form1()\n        {\n            InitializeComponent();\n        }\n    }\n}\n");
        TestFolders.Write(folder, "Old/Form1.Designer.cs", $"namespace Old\n{{\n    partial class Form1\n    {{\n        private void InitializeComponent()\n        {{\n            this.gauge1 = new {Library}.Gauge();\n            this.SuspendLayout();\n"
            + "            this.gauge1.Location = new System.Drawing.Point(12, 12);\n            this.gauge1.Name = \"gauge1\";\n            this.gauge1.Size = new System.Drawing.Size(80, 20);\n"
            + "            this.ClientSize = new System.Drawing.Size(200, 100);\n            this.Controls.Add(this.gauge1);\n            this.Name = \"Form1\";\n            this.ResumeLayout(false);\n        }\n\n"
            + $"        private {Library}.Gauge gauge1;\n    }}\n}}\n");
    }
}
