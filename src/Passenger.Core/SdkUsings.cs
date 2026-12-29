namespace Passenger.Core;

/// <summary>The namespaces .NET's SDK uses in every file of a C# project with ImplicitUsings on, which no file then says.</summary>
public static class SdkUsings
{
    public static readonly IReadOnlyList<string> Every = ["System", "System.Collections.Generic", "System.IO", "System.Linq", "System.Net.Http", "System.Threading", "System.Threading.Tasks"];

    /// <summary>Those of a Windows Forms project.</summary>
    public static readonly IReadOnlyList<string> Forms = [.. Every, "System.Drawing", "System.Windows.Forms"];
}
