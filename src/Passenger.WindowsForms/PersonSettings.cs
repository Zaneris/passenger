using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;

namespace Passenger.WindowsForms;

/// <summary>A person's settings (Properties.Settings), which .NET keeps in a folder named by the place the app lies in: brought along where the app takes another folder for its own.</summary>
[DebuggerNonUserCode]
internal static class PersonSettings
{
    private const string Assembly = "System.Configuration.ConfigurationManager";

    /// <summary>The folder of them, of all the app's versions, for the place .NET has the app in now; null where that can't be asked. By an assembly of its own each time, as it
    /// asks once and keeps the answer.</summary>
    /// <param name="ours">The folder of what the app runs over.</param>
    public static string? Folder(string ours)
    {
        const string PerUser = "PerUserRoamingAndLocal";
        string file = Path.Combine(ours, "winforms", Assembly + ".dll");
        if (!File.Exists(file))
        {
            return null;
        }
        AssemblyLoadContext apart = new(Assembly, isCollectible: true);
        try
        {
            Assembly asked = apart.LoadFromAssemblyPath(file);
            object level = Enum.Parse(asked.GetType("System.Configuration.ConfigurationUserLevel", throwOnError: true)!, PerUser);
            object opened = asked.GetType("System.Configuration.ConfigurationManager", throwOnError: true)!.GetMethod("OpenExeConfiguration", [level.GetType()])!.Invoke(null, BindingFlags.DoNotWrapExceptions, null, [level], null)!;
            return Path.GetDirectoryName(Path.GetDirectoryName(opened.GetType().GetProperty("FilePath")!.GetValue(opened) as string));
        }
        // The app's own file of settings may be one nobody can read, which the app hears as it asks.
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException || unread.GetType().Name == "ConfigurationErrorsException")
        {
            return null;
        }
        finally
        {
            apart.Unload();
        }
    }

    /// <summary>Copies a person's settings to where the app looks for them now, where it has none there.</summary>
    public static void Bring(string from, string to)
    {
        if (from == to || !Directory.Exists(from) || Directory.Exists(to))
        {
            return;
        }
        string taking = to + ".taking";
        try
        {
            if (Directory.Exists(taking))
            {
                Directory.Delete(taking, recursive: true);
            }
            foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
            {
                string into = Path.Join(taking, file[from.Length..]);
                Directory.CreateDirectory(Path.GetDirectoryName(into)!);
                File.Copy(file, into);
            }
            Directory.Move(taking, to);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            App.Tell($"the person's settings in {from} couldn't be brought to {to}, so the app begins with its own: {refused.Message}");
        }
    }
}
