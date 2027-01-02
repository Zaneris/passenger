using Passenger.Core;
using Passenger.Xaml.Pages;
using Passenger.Xaml.Projects;

namespace Passenger.UnitTests.Xaml;

/// <summary>What ASP.NET compiles the code of a web site of no project file into, by its folders and its Web.config.</summary>
public sealed class SitePartsTests : IDisposable
{
    private readonly string site = PathNames.Canonical(Directory.CreateTempSubdirectory("site-").FullName);

    public void Dispose() => Directory.Delete(site, recursive: true);

    [Fact]
    public void Each_folder_the_configuration_names_is_compiled_first_and_the_rest_is_given_it()
    {
        Write("App_Code/Shop.cs");
        Write("App_Code/Kept/Deep.cs");
        Write("App_Code/First/Order.cs");
        Write("App_Code/Second/Old.vb");
        Write("Default.aspx.cs");
        SiteParts parts = Of("<compilation><codeSubDirectories><add directoryName=\"First\" /><add directoryName=\"Second\" /><add directoryName=\"../Bin\" /><add directoryName=\"None\" /></codeSubDirectories></compilation>");
        Assert.Equal(["App_SubCode_First", "App_SubCode_Second", "App_Code"], parts.Parts.Select(p => p.Assembly));
        Assert.Equal([false, true, false], parts.Parts.Select(p => p.IsBasic));
        Assert.Equal(["Kept/Deep.cs", "Shop.cs"], parts.Parts[^1].Files.Select(f => PathNames.Relative(f, Path.Combine(site, "App_Code"))).Order(StringComparer.Ordinal));
        Assert.Equal(["App_SubCode_First", "App_SubCode_Second"], parts.Parts[^1].Uses);
    }

    [Fact]
    public void A_site_is_written_in_the_framework_compilers_language_unless_it_names_another() => Assert.All((IEnumerable<(string Compiler, string Version)>)
    [
        ("", "5"), ("<compiler language=\"c#;cs;csharp\" extension=\".cs\" compilerOptions=\"/langversion:6 /nowarn:1659\" />", "6"),
        ("<compiler language=\"c#;cs;csharp\" extension=\".cs\" compilerOptions=\"/langversion:default\" />", "7.3"), ("<compiler language=\"vb\" compilerOptions=\"/langversion:14\" />", "5"),
    ], each => Assert.Contains($"/langversion:{each.Version}", Of("", $"<system.codedom><compilers>{each.Compiler}</compilers></system.codedom>").Arguments));

    /// <summary>An assembly of the framework's that ASP.NET isn't given is given to no part, as what it holds would be refused as the site runs.</summary>
    [Fact]
    public void A_part_is_given_the_assemblies_aspnet_is_given()
    {
        Assert.Equal(["System.Web", "Vendor", "mscorlib"], Given(""));
        Assert.Equal(["System.Web", "System.Windows.Forms", "Vendor", "mscorlib"], Given("<compilation><assemblies><add assembly=\"System.Windows.Forms, Version=4.0.0.0\" /></assemblies></compilation>"));
        Assert.Equal(["Vendor", "mscorlib"], Given("<compilation><assemblies><remove assembly=\"System.Web\" /></assemblies></compilation>"));

        IEnumerable<string> Given(string web) => Of(web).Arguments.Where(a => a.StartsWith("/reference:", StringComparison.Ordinal)).Select(a => Path.GetFileNameWithoutExtension(a)).Order(StringComparer.Ordinal);
    }

    private void Write(string path)
    {
        string full = Path.Combine(site, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, string.Empty);
    }

    private SiteParts Of(string web, string beside = "")
    {
        string config = Path.Combine(site, "Web.config");
        File.WriteAllText(config, $"<configuration><system.web>{web}</system.web>{beside}</configuration>");
        string framework = Path.Combine(site, "..", "net48");
        return SiteParts.Of(new ProjectInputs(config, "App_Code", "net48", [Path.Combine(framework, "mscorlib.dll"), Path.Combine(framework, "System.Web.dll"), Path.Combine(framework, "System.Windows.Forms.dll"), Path.Combine(site, "bin", "Vendor.dll")], [], [], [], null, []));
    }
}
