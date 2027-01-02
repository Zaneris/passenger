using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using Passenger.Win32;

namespace Passenger.FormsBrowser;

/// <summary>Which of Internet Explorer's ways a page is read back in. A program's pages come in those of version 7 unless the program is set to others in the registry, under its own name, or the page asks for others
/// itself: before version 9 an element's markup is written in capitals, its blocks each on a line, and programs look for "&lt;P&gt;" in it.</summary>
internal static unsafe class PageWays
{
    private const string Key = @"Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_BROWSER_EMULATION";

    private const int Unset = 7000;

    /// <summary>What the program is set to: a version's thousandfold, and some of them for every page, whatever its doctype.</summary>
    public static int OfProgram()
    {
        const nint OfPerson = unchecked((int)0x80000001), OfMachine = unchecked((int)0x80000002);
        string?[] names = [Path.GetFileName(Answers.ProgramPath()), Process.GetCurrentProcess().ProcessName, Assembly.GetEntryAssembly()?.GetName().Name];
        IEnumerable<string> written = names.OfType<string>().SelectMany(name => name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? new[] { name } : [name + ".exe", name]).Distinct(StringComparer.OrdinalIgnoreCase);
        return written.SelectMany(name => new[] { Read(OfPerson, name), Read(OfMachine, name) }).FirstOrDefault(value => value is not null) ?? Unset;
    }

    private static int? Read(nint root, string name)
    {
        const int Reads = 0x20019, Number = 4;
        nint key;
        fixed (char* path = Key)
        {
            if (RegistryCalls.RegOpenKeyExW(root, path, 0, Reads, &key) != 0)
            {
                return null;
            }
        }
        int kind, value = 0;
        uint length = sizeof(int);
        fixed (char* asked = name)
        {
            int answer = RegistryCalls.RegQueryValueExW(key, asked, null, &kind, (byte*)&value, &length);
            RegistryCalls.RegCloseKey(key);
            return answer == 0 && kind == Number ? value : null;
        }
    }

    /// <summary>Whether a page is read back in the older ways, as a script asks it: the highest version the page names counts, and "Emulate" before one counts only for a page with a doctype.</summary>
    public static string AreOld(int ofProgram)
    {
        int[] always = [8888, 9999, 10001, 11001];
        int version = ofProgram / 1000;
        string program = always.Contains(ofProgram) ? version.ToString(CultureInfo.InvariantCulture) : $"(quirks?5:{version.ToString(CultureInfo.InvariantCulture)})";
        return $$"""
            (function(){var quirks=document.compatMode==='BackCompat',asked=0,all=document.getElementsByTagName('meta');
            for(var i=0;i<all.length&&!asked;i++)if(/^x-ua-compatible$/i.test(all[i].httpEquiv))all[i].content.split(/[,;]/).forEach(function(one){
            var said=/^\s*ie\s*=\s*(?:(edge)|(emulateie)?(\d+))\s*$/i.exec(one);if(said)asked=Math.max(asked,said[1]?11:said[2]&&quirks?5:+said[3]);});
            return (asked||{{program}})<9;})()
            """;
    }
}
