using System;
using System.Collections.Generic;
using System.Linq;

namespace Passenger.WindowsForms.Analyzers;

/// <summary>What .NET has for Windows alone and whether Passenger has it off Windows as well (Passenger.Win32's Areas.txt, whose head says how a line is read).</summary>
internal static class Areas
{
    private const string Lacking = "no";

    private static readonly Lazy<Dictionary<string, bool>> Names = new(() => Answers.Lines("Areas.txt").Where(line => !line.StartsWith("#", StringComparison.Ordinal)).Select(line => line.Split('|'))
        .ToDictionary(parts => parts[0].Trim(), parts => parts[1].Trim() == Lacking, StringComparer.Ordinal));

    /// <summary>What an app with a WebView2 has it by, and which of its members nobody answers elsewhere.</summary>
    private const string WebView2 = "Microsoft.Web.WebView2.Core";

    private static readonly Lazy<HashSet<string>> OfWebView2 = new(() => new HashSet<string>(Answers.Lines("WebView2.txt"), StringComparer.Ordinal));

    /// <summary>Whether a member of WebView2's has a page of the program's own shown, which is not quite one of the web's elsewhere.</summary>
    public static bool IsOwnPage(string member, string assembly) => assembly == WebView2 && member is "CoreWebView2.WebResourceRequested" or "CoreWebView2.SetVirtualHostNameToFolderMapping";

    /// <summary>Whether a member is one of WebView2's that is lacking off Windows, named by its type's own name and its own.</summary>
    public static bool IsLackingInWebView2(string member, string assembly) => assembly == WebView2 && OfWebView2.Value.Contains(member);

    private static readonly Lazy<HashSet<string>> OfWebBrowser = new(() => new HashSet<string>(Answers.Lines("WebBrowser.txt").Where(line => !line.StartsWith("#", StringComparison.Ordinal)).Select(line => line.Split('|')[0].Trim()), StringComparer.Ordinal));

    /// <summary>Whether a member is one of WebBrowser's, or of a page's in it, that Internet Explorer alone has, named by its type's own name and its own.</summary>
    public static bool IsLackingInWebBrowser(string member, string assembly, bool isSet) => assembly == "System.Windows.Forms"
        && (OfWebBrowser.Value.Contains(member) || (isSet && OfWebBrowser.Value.Contains(member + " =")));

    /// <summary>Whether a member is lacking off Windows: by the longest line its name begins with, by whole parts, else by its assembly's. One under no line isn't .NET's.</summary>
    public static bool IsLacking(string member, string assembly)
    {
        Dictionary<string, bool> names = Names.Value;
        for (string name = member; name.Length > 0; name = name.LastIndexOf('.') is > 0 and var end ? name.Substring(0, end) : string.Empty)
        {
            if (names.TryGetValue(name, out bool isLacking))
            {
                return isLacking;
            }
        }
        return names.TryGetValue(assembly, out bool isLackingWhole) && isLackingWhole;
    }
}
