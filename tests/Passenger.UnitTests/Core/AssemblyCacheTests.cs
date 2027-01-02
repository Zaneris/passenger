using System.Reflection;
using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>.NET Framework's assembly cache read by its folders' names: which file of a bought library a program is given.</summary>
public sealed class AssemblyCacheTests
{
    private const string Key = "5bb2a467cbec794e", Another = "b77a5c561934e089";

    /// <summary>A folder laid out as Windows lays out its own.</summary>
    private static readonly string[] Held =
    [
        $"Microsoft.NET/assembly/GAC_MSIL/Vendor.Controls/v4.0_2012.1.100.40__{Key}/Vendor.Controls.dll",
        $"Microsoft.NET/assembly/GAC_MSIL/Vendor.Controls/v4.0_2012.2.608.40__{Key}/Vendor.Controls.dll",
        $"Microsoft.NET/assembly/GAC_MSIL/Vendor.Controls/v4.0_2013.1.100.40__{Key}/Vendor.Controls.dll",
        $"Microsoft.NET/assembly/GAC_MSIL/Vendor.Controls/v4.0_2012.2.608.40_de_{Key}/Vendor.Controls.dll",
        $"assembly/GAC_MSIL/Vendor.Controls/2012.2.608.20__{Key}/Vendor.Controls.dll",
        $"assembly/GAC/Vendor.Old/1.0.0.0__{Key}/Vendor.Old.dll",
        $"Microsoft.NET/assembly/GAC_32/Vendor.Native/v4.0_1.0.0.0__{Key}/Vendor.Native.dll",
        $"Microsoft.NET/assembly/GAC_64/Vendor.Native/v4.0_1.0.0.0__{Key}/Vendor.Native.dll",
        $"Microsoft.NET/assembly/GAC_MSIL/System.Web.Extensions/v4.0_4.0.0.0__31bf3856ad364e35/System.Web.Extensions.dll", "Microsoft.NET/Framework64/v4.0.30319/System.Web.Extensions.dll",
        $"Microsoft.NET/assembly/GAC_MSIL/PresentationCore/v4.0_4.0.0.0__31bf3856ad364e35/PresentationCore.dll", "Microsoft.NET/Framework/v4.0.30319/WPF/PresentationCore.dll",
        "Microsoft.NET/assembly/GAC_MSIL/Vendor.Torn/left behind/Vendor.Torn.dll",
    ];

    [Theory]
    [InlineData($"Vendor.Controls, Version=2012.2.608.40, Culture=neutral, PublicKeyToken={Key}", "v4.0_2012.2.608.40__")]
    [InlineData($"Vendor.Controls, Version=2012.2.608.20, Culture=neutral, PublicKeyToken={Key}", "assembly/GAC_MSIL/Vendor.Controls/2012.2.608.20__")]
    // One that isn't there any more: the next one up, never one before it.
    [InlineData($"Vendor.Controls, Version=2012.3.0.0, Culture=neutral, PublicKeyToken={Key}", "v4.0_2013.1.100.40__")]
    [InlineData($"Vendor.Controls, Version=2014.0.0.0, Culture=neutral, PublicKeyToken={Key}", null)]
    [InlineData("Vendor.Controls", "v4.0_2013.1.100.40__")]
    [InlineData($"Vendor.Controls, Version=2012.2.608.40, Culture=neutral, PublicKeyToken={Another}", null)]
    [InlineData($"Vendor.Controls, Version=2012.2.608.40, Culture=de, PublicKeyToken={Key}", null)]
    [InlineData($"Vendor.Old, Version=1.0.0.0, Culture=neutral, PublicKeyToken={Key}", "assembly/GAC/Vendor.Old/")]
    [InlineData($"Vendor.Native, Version=1.0.0.0, Culture=neutral, PublicKeyToken={Key}", "GAC_64/")]
    // .NET Framework's own are never given to another .NET.
    [InlineData("System.Web.Extensions, Version=4.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35", null)]
    [InlineData("PresentationCore, Version=4.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35", null)]
    [InlineData("Vendor.Torn", null)]
    [InlineData("Vendor.Nowhere", null)]
    public void A_library_is_found_by_its_key_and_version(string asked, string? held)
    {
        string windows = Directory.CreateTempSubdirectory("windows-").FullName;
        try
        {
            foreach (string file in Held.Select(f => Path.Combine(windows, f)))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, string.Empty);
            }
            string? found = new AssemblyCache(windows, "64").Find(new AssemblyName(asked))?.Replace('\\', '/');
            Assert.Equal(held is null, found is null);
            Assert.Contains(held ?? string.Empty, found ?? string.Empty, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(windows, recursive: true);
        }
    }

    /// <summary>Windows' own cache, only read: a library of its own that is none of .NET Framework's is found, and one of that isn't.</summary>
    [Fact]
    public void Windows_own_cache_is_read()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows has one");
        AssemblyCache cache = new(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "64");
        Assert.True(File.Exists(cache.Find(new AssemblyName("System.Management.Automation, Version=3.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35"))), "Windows PowerShell's library isn't found");
        Assert.Null(cache.Find(new AssemblyName("System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089")));
    }
}
