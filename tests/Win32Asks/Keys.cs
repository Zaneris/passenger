using System.Globalization;
using System.Text;
using Microsoft.Win32;

namespace Win32Asks;

/// <summary>What the registry does with an app's own keys, by .NET's classes for it: keys made, listed and taken away, every kind of value, names of all sorts,
/// and what fails and how. All of it under one key of its own, which is gone afterwards; nothing of the person's is read or told.</summary>
internal static class Keys
{
    private const string Own = @"Software\Win32Asks";

    public static void Ask()
    {
        Registry.CurrentUser.DeleteSubKeyTree(Own, throwOnMissingSubKey: false);
        try
        {
            Made();
            Values();
            Names();
            Gone();
            Refused();
            Paths();
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(Own, throwOnMissingSubKey: false);
        }
        Program.Tell("its own key afterwards", Registry.CurrentUser.OpenSubKey(Own) is null ? "gone" : "there");
    }

    private static void Tell(string asked, Func<object?> asks)
    {
        string told;
        try
        {
            told = Shown(asks());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or InvalidOperationException or FormatException or InvalidCastException)
        {
            told = $"{e.GetType().Name} {e.HResult:X}";
        }
        Program.Tell(asked, told);
    }

    private static string Shown(object? value) => value switch
    {
        null => "null",
        string text => $"\"{Escaped(text)}\"",
        byte[] bytes => $"bytes {bytes.Length} {Convert.ToHexString(bytes.AsSpan(0, Math.Min(16, bytes.Length)))}",
        string[] all => $"[{string.Join(", ", all.Select(Escaped))}]",
        _ => $"{value.GetType().Name} {Convert.ToString(value, CultureInfo.InvariantCulture)}",
    };

    private static string Escaped(string text) => string.Concat(text.Select(each => each is < ' ' or > '~' ? $"\\u{(int)each:X4}" : each.ToString()));

    private static RegistryKey Key(string below = "", bool writes = true) => Registry.CurrentUser.OpenSubKey(below.Length == 0 ? Own : $@"{Own}\{below}", writes)!;

    private static void Made()
    {
        Tell("a key that isn't there", () => Registry.CurrentUser.OpenSubKey(Own));
        Tell("made", () => Registry.CurrentUser.CreateSubKey(Own).Name);
        Tell("made with what lies between", () => Key().CreateSubKey(@"One\Two\Three").Name);
        Tell("what lies between", () => Key().GetSubKeyNames());
        Tell("made again in other letters", () => Key().CreateSubKey(@"ONE\two").Name);
        Tell("its names then", () => Key("one").GetSubKeyNames());
        Tell("several, listed", () =>
        {
            RegistryKey list = Key().CreateSubKey("List");
            foreach (string name in new[] { "zeta", "Alpha", "beta", "_x", "10", "9", "a b", "Äh", "alpha2", "ALPHA10", "a-b", "a_b", "aZ" })
            {
                list.CreateSubKey(name).Dispose();
            }
            return list.GetSubKeyNames();
        });
        Tell("how many", () => Key("List").SubKeyCount);
        Tell("a key seen through another handle", () =>
        {
            using RegistryKey one = Key("List"), two = Key("List");
            one.SetValue("seen", 1);
            return two.GetValue("seen");
        });
    }

    private static void Values()
    {
        RegistryKey values = Key().CreateSubKey("Values");
        Tell("a value that isn't there", () => values.GetValue("none"));
        Tell("with one given for it", () => values.GetValue("none", "given"));
        Tell("the key's own value before it has one", () => values.GetValue(null));
        foreach ((string name, object value, RegistryValueKind kind) in new (string, object, RegistryValueKind)[]
        {
            ("text", "words", RegistryValueKind.String), ("empty", "", RegistryValueKind.String), ("letters", "Grüße 你好 😀", RegistryValueKind.String), ("with a null", "a\0b", RegistryValueKind.String), ("lines", "a\r\nb\t\"c\" \\d", RegistryValueKind.String),
            ("number", 7, RegistryValueKind.DWord), ("less", -1, RegistryValueKind.DWord), ("long", 1L << 40, RegistryValueKind.QWord), ("bytes", new byte[] { 1, 2, 255 }, RegistryValueKind.Binary), ("no bytes", Array.Empty<byte>(), RegistryValueKind.Binary),
            ("many", new[] { "one", "", "three" }, RegistryValueKind.MultiString), ("none of many", Array.Empty<string>(), RegistryValueKind.MultiString), ("folder", "%SystemRoot%\\x", RegistryValueKind.ExpandString), ("of no kind", new byte[] { 9 }, RegistryValueKind.None),
        })
        {
            Tell($"{name} written and read", () => { values.SetValue(name, value, kind); return name == "folder" ? values.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) : values.GetValue(name); });
            Tell($"the kind of {name}", () => values.GetValueKind(name));
        }
        Tell("the key's own value", () => { values.SetValue(null, "own"); return values.GetValue(string.Empty); });
        Tell("their names", () => values.GetValueNames());
        Tell("a name in other letters", () => { values.SetValue("TEXT", "other"); return values.GetValue("text"); });
        Tell("their names after that", () => values.GetValueNames());
        Tell("one of another kind", () => { values.SetValue("text", 5); return values.GetValueKind("text"); });
        Tell("told by what it is", () => { values.SetValue("told", 5L); return values.GetValueKind("told"); });
        Tell("true", () => { values.SetValue("true", true); return values.GetValue("true"); });
        Tell("a fraction", () => { values.SetValue("fraction", 1.5); return values.GetValue("fraction"); });
        Tell("a number as text", () => { values.SetValue("wrong", "x", RegistryValueKind.DWord); return values.GetValue("wrong"); });
        Tell("null", () => { values.SetValue("null", null!); return "written"; });
        Tell("a hundred thousand bytes", () => { values.SetValue("large", new byte[100_000]); return values.GetValue("large"); });
        Tell("fifty thousand letters", () => { values.SetValue("long text", new string('x', 50_000)); return ((string)values.GetValue("long text")!).Length; });
        Tell("how many", () => values.ValueCount);
        Tell("one taken away", () => { values.DeleteValue("number"); return values.GetValue("number"); });
        Tell("one taken away that isn't there", () => { values.DeleteValue("number"); return "done"; });
        Tell("that said to be no matter", () => { values.DeleteValue("number", throwOnMissingValue: false); return "done"; });
        Tell("their names at the end", () => values.GetValueNames());
    }

    private static void Names()
    {
        RegistryKey names = Key().CreateSubKey("Names");
        foreach ((string what, string name) in new[] { ("a slash", "a/b"), ("dots", ".."), ("a space at its end", "end "), ("letters of others", "你好"), ("a star and a question", "a*?"), ("a colon", "c:d"), ("brackets", "[x]"), ("quotes", "\"q\""), ("255 letters", new string('n', 255)), ("256 letters", new string('n', 256)) })
        {
            Tell($"a key's name with {what}", () => { names.CreateSubKey(name).Dispose(); return names.OpenSubKey(name)?.Name[(names.Name.Length + 1)..].Length; });
        }
        Tell("a value's name with a backslash", () => { names.SetValue(@"a\b", 1); return names.GetValueNames(); });
        Tell("a value's name with 300 letters", () => { names.SetValue(new string('v', 300), 1); return names.ValueCount; });
        Tell("a key by a name that begins with a backslash", () => names.CreateSubKey(@"\lead").Name.Length - names.Name.Length);
        Tell("a key by a name with two", () => names.CreateSubKey(@"x\\y").Name.Length - names.Name.Length);
        Tell("their names", () => names.GetSubKeyNames().Select(name => name.Length > 20 ? $"{name.Length} long" : name).ToArray());
    }

    private static void Gone()
    {
        RegistryKey own = Key();
        Tell("a key with others below it taken away", () => { own.DeleteSubKey("One"); return "done"; });
        Tell("the last of them taken away", () => { own.DeleteSubKey(@"One\Two\Three"); return Key(@"One\Two").SubKeyCount; });
        Tell("all of it taken away", () => { own.DeleteSubKeyTree("One"); return own.OpenSubKey("One"); });
        Tell("taken away again", () => { own.DeleteSubKeyTree("One"); return "done"; });
        Tell("one taken away that isn't there", () => { own.DeleteSubKey("One"); return "done"; });
        RegistryKey held = own.CreateSubKey("Held");
        held.SetValue("a", 1);
        own.DeleteSubKeyTree("Held");
        Tell("read through a handle of a key that is gone", () => held.GetValue("a"));
        Tell("written through it", () => { held.SetValue("a", 2); return "done"; });
        Tell("listed through it", () => held.GetSubKeyNames());
        Tell("the key made anew", () => { using RegistryKey anew = own.CreateSubKey("Held"); return anew.ValueCount; });
        Tell("kept until the session ends", () => { using RegistryKey passing = own.CreateSubKey("Passing", writable: true, RegistryOptions.Volatile); passing.SetValue("a", 1); return own.OpenSubKey("Passing")!.GetValue("a"); });
        Tell("a lasting key below that", () => own.OpenSubKey("Passing", writable: true)!.CreateSubKey("Lasting").Name.Length);
        Tell("after it is closed", () => { held.Close(); return held.GetValue("a"); });
    }

    private static void Refused()
    {
        RegistryKey reads = Key(writes: false);
        Tell("written where it is only read", () => { reads.SetValue("a", 1); return "done"; });
        Tell("a key made there", () => reads.CreateSubKey("b").Name);
        Tell("taken away there", () => { reads.DeleteSubKeyTree("List"); return "done"; });
        Tell("the machine's software opened to write", () => Registry.LocalMachine.OpenSubKey("Software", writable: true)?.Name);
        Tell("a key made in the machine's software", () => Registry.LocalMachine.CreateSubKey(@"Software\Win32Asks").Name);
        Tell("a key of the machine's that isn't there", () => Registry.LocalMachine.OpenSubKey(@"Software\Win32Asks\Not there"));
        Tell("a kind of file that isn't there", () => Registry.ClassesRoot.OpenSubKey(".win32asks"));
        Tell("another view of the person's", () => { using RegistryKey person = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry32); return person.OpenSubKey($@"{Own}\List")?.SubKeyCount; });
    }

    private static void Paths()
    {
        const string Whole = $@"HKEY_CURRENT_USER\{Own}\Paths";
        Tell("by a whole path, not there", () => Registry.GetValue(Whole, "a", "given"));
        Tell("written by a whole path", () => { Registry.SetValue(Whole, "a", "b"); return Registry.GetValue(Whole, "a", "given"); });
        Tell("a value that isn't there by a whole path", () => Registry.GetValue(Whole, "none", "given"));
        Tell("by a path of no root", () => Registry.GetValue(@"HKCU\Software", "a", null));
        Tell("what a key says of itself", () => Key("Paths").ToString());
    }
}
