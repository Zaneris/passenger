using System.CodeDom.Compiler;
using System.Globalization;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CSharp;
using Microsoft.VisualBasic;

namespace Passenger.Workspace.CustomTools;

/// <summary>The class a project reads its settings through, written of its .settings file as Visual Studio writes it, letter for
/// letter and with Windows' line breaks in a value on every system: one property a setting, over .NET's ApplicationSettingsBase.
/// What a file made before says of the tool and the .NET Framework that wrote it is kept, so a setting added is all that changes in
/// it.</summary>
public static partial class SettingsCode
{
    private const string Base = "System.Configuration.ApplicationSettingsBase";

    /// <summary>The C# class of the settings, its name and namespace given (an empty one for none).</summary>
    public static string CSharp(SettingsFile file, string named, string space, bool isPublic, string? before)
    {
        using CSharpCodeProvider language = new();
        CodeWriter code = new(language, "//");
        code.Header(before);
        code.Line();
        if (space.Length > 0)
        {
            code.Line($"namespace {string.Join('.', space.Split('.').Select(language.CreateEscapedIdentifier))} {{");
            code.Depth++;
        }
        code.Line();
        code.Line();
        string type = language.CreateEscapedIdentifier(named);
        code.Line("[global::System.Runtime.CompilerServices.CompilerGeneratedAttribute()]");
        code.Line($"[global::System.CodeDom.Compiler.GeneratedCodeAttribute({MadeBy(before)})]");
        code.Line($"{(isPublic ? "public" : "internal")} sealed partial class {type} : global::{Base} {{");
        code.Depth++;
        code.Line();
        code.Line($"private static {type} defaultInstance = (({type})(global::{Base}.Synchronized(new {type}())));");
        code.Line();
        code.Line($"public static {type} Default {{");
        code.Within("get {", "}", () => code.Line("return defaultInstance;"));
        code.Line("}");
        foreach (SettingEntry setting in file.Settings)
        {
            string its = TypeOf(setting, code);
            code.Line();
            foreach (string line in Documented(setting))
            {
                code.Line($"/// {line}");
            }
            foreach (string attribute in Attributes(setting, code, "global::", ".", type => $"typeof({type})"))
            {
                code.Line($"[{attribute}]");
            }
            code.Line($"public {its} {language.CreateEscapedIdentifier(setting.Name)} {{");
            code.Within("get {", "}", () => code.Line($"return (({its})(this[{code.Text(setting.Name)}]));"));
            if (setting.IsUser)
            {
                code.Within("set {", "}", () => code.Line($"this[{code.Text(setting.Name)}] = value;"));
            }
            code.Line("}");
        }
        while (code.Depth > 0)
        {
            code.Depth--;
            code.Line("}");
        }
        return code.ToString();
    }

    /// <summary>The Visual Basic class of the settings in its namespace, and for a project's own settings (<paramref name="own"/>, the
    /// full name code outside the project's root namespace has for the class) what saves them as a Windows Forms app ends and
    /// My.Settings.</summary>
    public static string VisualBasic(SettingsFile file, string named, string space, bool isPublic, string? own, string? before)
    {
        using VBCodeProvider language = new();
        CodeWriter code = new(language, "'");
        code.Header(before);
        code.Line();
        code.Line("Option Strict On");
        code.Line("Option Explicit On");
        code.Line();
        code.Line();
        if (space.Length > 0)
        {
            code.Line($"Namespace {string.Join('.', space.Split('.').Select(language.CreateEscapedIdentifier))}");
            code.Depth++;
            code.Line();
        }
        string type = language.CreateEscapedIdentifier(named);
        code.Attributes(["Global.System.Runtime.CompilerServices.CompilerGeneratedAttribute()", $"Global.System.CodeDom.Compiler.GeneratedCodeAttribute({MadeBy(before)})",
            .. own is null ? (string[])[] : ["Global.System.ComponentModel.EditorBrowsableAttribute(Global.System.ComponentModel.EditorBrowsableState.Advanced)"]]);
        code.Line($"Partial {(isPublic ? "Public" : "Friend")} NotInheritable Class {type}");
        code.Depth++;
        code.Line($"Inherits Global.{Base}");
        code.Line();
        code.Line($"Private Shared defaultInstance As {type} = CType(Global.{Base}.Synchronized(New {type}()),{type})");
        code.Line();
        if (own is not null)
        {
            code.Verbatim(SavedAtEnd(before));
            code.Line();
        }
        code.Line($"Public Shared ReadOnly Property [Default]() As {type}");
        code.Within("Get", "End Get", () =>
        {
            if (own is not null)
            {
                code.Line();
                code.Verbatim(SaveAsked);
            }
            code.Line("Return defaultInstance");
        });
        code.Line("End Property");
        foreach (SettingEntry setting in file.Settings)
        {
            string its = TypeOf(setting, code);
            code.Line();
            foreach (string line in Documented(setting))
            {
                code.Line($"'''{line}");
            }
            code.Attributes([.. Attributes(setting, code, "Global.", ".", type => $"GetType({type})")]);
            code.Line($"Public {(setting.IsUser ? string.Empty : "ReadOnly ")}Property {language.CreateEscapedIdentifier(setting.Name)}() As {its}");
            code.Within("Get", "End Get", () => code.Line($"Return CType(Me({code.Text(setting.Name)}),{its})"));
            if (setting.IsUser)
            {
                code.Within("Set", "End Set", () => code.Line($"Me({code.Text(setting.Name)}) = value"));
            }
            code.Line("End Property");
        }
        code.Depth--;
        code.Line("End Class");
        if (space.Length > 0)
        {
            code.Depth--;
            code.Line("End Namespace");
        }
        if (own is not null)
        {
            code.Line();
            code.Line("Namespace My");
            code.Depth++;
            code.Line();
            code.Attributes(["Global.Microsoft.VisualBasic.HideModuleNameAttribute()", "Global.System.Diagnostics.DebuggerNonUserCodeAttribute()",
                "Global.System.Runtime.CompilerServices.CompilerGeneratedAttribute()"]);
            code.Line("Friend Module MySettingsProperty");
            code.Depth++;
            code.Line();
            code.Attributes(["Global.System.ComponentModel.Design.HelpKeywordAttribute(\"My.Settings\")"]);
            code.Line($"Friend ReadOnly Property Settings() As Global.{own}");
            code.Within("Get", "End Get", () => code.Line($"Return Global.{own}.Default"));
            code.Line("End Property");
            code.Depth--;
            code.Line("End Module");
            code.Depth--;
            code.Line("End Namespace");
        }
        return code.ToString();
    }

    /// <summary>Whether Visual Basic's class made before stands in the project's own namespace, as an older Visual Studio left it
    /// where the item asks for none: the program's code names it so.</summary>
    public static bool HasNoNamespace(string? before) => before is not null && before.IndexOf("NotInheritable Class ", StringComparison.Ordinal) is > 0 and int named
        && !before[..named].Contains("\nNamespace ", StringComparison.Ordinal);

    /// <summary>The full name of the class made before, as the configuration names it; null where the file holds none. Visual Basic's stands
    /// in the project's <paramref name="root"/> namespace, which its file says for the project's own settings alone.</summary>
    public static string? NameOf(string code, string root)
    {
        if (OwnNamed().Match(code) is { Success: true } own)
        {
            return Bare(own.Groups[1].Value);
        }
        if (ClassNamed().Match(code) is not { Success: true } named)
        {
            return null;
        }
        string space = SpaceNamed().Match(code, 0, named.Index) is { Success: true } within ? within.Groups[1].Value : string.Empty;
        return Bare(string.Join('.', ((string[])[named.Value.StartsWith("Not", StringComparison.Ordinal) ? root : string.Empty, space, named.Groups[1].Value]).Where(p => p.Length > 0)));

        static string Bare(string written) => written.Replace("@", string.Empty, StringComparison.Ordinal).Replace("[", string.Empty, StringComparison.Ordinal).Replace("]", string.Empty, StringComparison.Ordinal);
    }

    [GeneratedRegex(@"Return Global\.([\w.\[\]]+)\.Default\b", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex OwnNamed();

    [GeneratedRegex(@"(?:sealed partial class|NotInheritable Class) ([\w@\[\]]+)", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex ClassNamed();

    [GeneratedRegex(@"^[Nn]amespace ([\w.@\[\]]+)", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking | RegexOptions.Multiline)]
    private static partial Regex SpaceNamed();

    /// <summary>The settings a class made before has, each with the default it states; null for one stating none.</summary>
    public static IReadOnlyDictionary<string, string?> Stated(string code)
    {
        const string Default = "DefaultSettingValueAttribute(";
        string setting = code.Contains("(Me(", StringComparison.Ordinal) ? "(Me(" : "(this[";
        bool basic = setting == "(Me(";
        Dictionary<string, string?> stated = [];
        string? value = null;
        int at = 0;
        while (at < code.Length)
        {
            ReadOnlySpan<char> rest = code.AsSpan(at);
            if (rest.StartsWith(Default, StringComparison.Ordinal))
            {
                at += Default.Length;
                value = Literal(code, basic, ref at);
            }
            else if (rest.StartsWith(setting, StringComparison.Ordinal))
            {
                at += setting.Length;
                if (Literal(code, basic, ref at) is { } name)
                {
                    stated.TryAdd(name, value);
                }
                value = null;
            }
            else
            {
                at++;
            }
        }
        return stated;
    }

    /// <summary>A text written in the code from a place on, its parts joined over as many lines as it takes; null where none begins
    /// there. The place is left after it.</summary>
    private static string? Literal(string code, bool basic, ref int at)
    {
        const string Character = "Global.Microsoft.VisualBasic.ChrW(";
        StringBuilder? read = null;
        while (at < code.Length)
        {
            char each = code[at];
            if (each == '"')
            {
                at++;
                read = Quoted(code, doubled: basic || at > 1 && code[at - 2] == '@', ref at, read ?? new StringBuilder());
            }
            else if (code.AsSpan(at).StartsWith(Character, StringComparison.Ordinal) && code.IndexOf(')', at) is > 0 and int end
                && int.TryParse(code.AsSpan(at + Character.Length, end - at - Character.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int number))
            {
                read = (read ?? new StringBuilder()).Append((char)number);
                at = end + 1;
            }
            else if (char.IsWhiteSpace(each) || each is '+' or '&' or '_' or '@')
            {
                at++;
            }
            else
            {
                break;
            }
        }
        return read?.ToString();
    }

    /// <summary>What stands between two quotes, from after the first: quotes doubled and nothing else escaped, or C#'s escapes.</summary>
    private static StringBuilder Quoted(string code, bool doubled, ref int at, StringBuilder read)
    {
        for (; at < code.Length; at++)
        {
            if (code[at] == '"')
            {
                at++;
                if (!doubled || at >= code.Length || code[at] != '"')
                {
                    return read;
                }
            }
            else if (code[at] == '\\' && !doubled && at + 1 < code.Length)
            {
                at++;
                if (code[at] == 'u' && at + 4 < code.Length && int.TryParse(code.AsSpan(at + 1, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int number))
                {
                    read.Append((char)number);
                    at += 4;
                    continue;
                }
                read.Append(code[at] switch { 'r' => '\r', 'n' => '\n', 't' => '\t', '0' => '\0', char itself => itself });
                continue;
            }
            read.Append(code[at]);
        }
        return read;
    }

    /// <summary>What stands on a setting's property, in both languages' order.</summary>
    private static IEnumerable<string> Attributes(SettingEntry setting, CodeWriter code, string root, string dot, Func<string, string> typeOf)
    {
        const string Configuration = "System.Configuration.";
        yield return $"{root}{Configuration}{(setting.IsUser ? "User" : "Application")}ScopedSettingAttribute()";
        if (setting.Provider is { } provider)
        {
            yield return $"{root}{Configuration}SettingsProviderAttribute({typeOf(code.TypeNamed(provider, global: false))})";
        }
        if (setting.Description is { } description)
        {
            yield return $"{root}{Configuration}SettingsDescriptionAttribute({code.Text(description)})";
        }
        yield return $"{root}System.Diagnostics.DebuggerNonUserCodeAttribute()";
        if (setting.Type is SettingEntry.ConnectionString or SettingEntry.WebServiceUrl)
        {
            yield return $"{root}{Configuration}SpecialSettingAttribute({root}{Configuration}SpecialSetting{dot}{(setting.Type == SettingEntry.ConnectionString ? "ConnectionString" : "WebServiceUrl")})";
        }
        if (setting.StatesDefault && (setting.Value is { Length: > 0 } || setting.Type == typeof(string).FullName))
        {
            yield return $"{root}{Configuration}DefaultSettingValueAttribute({code.Text((setting.Value ?? string.Empty).ReplaceLineEndings("\r\n"))})";
        }
        if (setting.Roams && setting.IsUser)
        {
            yield return $"{root}{Configuration}SettingsManageabilityAttribute({root}{Configuration}SettingsManageability{dot}Roaming)";
        }
    }

    private static string TypeOf(SettingEntry setting, CodeWriter code) =>
        code.TypeNamed(setting.Type is SettingEntry.ConnectionString or SettingEntry.WebServiceUrl ? "System.String" : setting.Type, global: true);

    private static IEnumerable<string> Documented(SettingEntry setting) => setting.Description is not { } description ? []
        : ["<summary>", .. SecurityElement.Escape(description).ReplaceLineEndings("\n").Split('\n'), "</summary>"];

    /// <summary>The tool a file says made it, with its version there, else Visual Studio 2022's: the name analyzers know the class by.</summary>
    private static string MadeBy(string? before) =>
        $"\"Microsoft.VisualStudio.Editors.SettingsDesigner.SettingsSingleFileGenerator\", \"{(before is not null && ToolVersion().Match(before) is { Success: true } said ? said.Groups[1].Value : "17.0.0.0")}\"";

    [GeneratedRegex("SettingsSingleFileGenerator\", \"([0-9.]{1,40})\"", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex ToolVersion();

    /// <summary>What saves a Visual Basic program's own settings as it ends, its arguments ByVal where the file had them so.</summary>
    private static string SavedAtEnd(string? before)
    {
        string byValue = before?.Contains("AutoSaveSettings(ByVal ", StringComparison.Ordinal) == true ? "ByVal " : string.Empty;
        return $"""
            #Region "My.Settings Auto-Save Functionality"
            #If _MyType = "WindowsForms" Then
                Private Shared addedHandler As Boolean

                Private Shared addedHandlerLockObject As New Object

                <Global.System.Diagnostics.DebuggerNonUserCodeAttribute(), Global.System.ComponentModel.EditorBrowsableAttribute(Global.System.ComponentModel.EditorBrowsableState.Advanced)> _
                Private Shared Sub AutoSaveSettings({byValue}sender As Global.System.Object, {byValue}e As Global.System.EventArgs)
                    If My.Application.SaveMySettingsOnExit Then
                        My.Settings.Save()
                    End If
                End Sub
            #End If
            #End Region
            """;
    }

    private const string SaveAsked = """
        #If _MyType = "WindowsForms" Then
                       If Not addedHandler Then
                            SyncLock addedHandlerLockObject
                                If Not addedHandler Then
                                    AddHandler My.Application.Shutdown, AddressOf AutoSaveSettings
                                    addedHandler = True
                                End If
                            End SyncLock
                        End If
        #End If
        """;
}
