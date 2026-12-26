using System.Globalization;

namespace System.Management;

/// <summary>A kind of question of Windows Management answered here (Win32_...): its properties as Windows has them (Questions.txt), and what is known of each thing it
/// is of. A property nothing is known of is null, as on a Windows machine that doesn't know it.</summary>
internal sealed class Question
{
    /// <summary>Stands for what the system keeps to itself: a serial number, mostly. To read it is refused by its name.</summary>
    public static readonly object Secret = new();

    private static readonly Lazy<Dictionary<string, Question>> All = new(Read);

    private readonly string[] keys;

    /// <summary>What there is of it now, each by the names of what is known.</summary>
    private readonly Func<IEnumerable<Dictionary<string, object?>>> now;

    private Question(string name, Property[] properties, string[] keys, Func<IEnumerable<Dictionary<string, object?>>> now) => (Name, Properties, this.keys, this.now) = (name, properties, keys, now);

    /// <summary>A property as Windows has it, and whether it had a value for it of every thing it was asked of: a program goes by that, and has never seen it empty.</summary>
    public sealed record Property(string Name, CimType Type, bool IsArray, bool IsAlways);

    public string Name { get; }

    public Property[] Properties { get; }

    /// <exception cref="ManagementException">It isn't answered here.</exception>
    public static Question Of(string name) => Find(name) ?? throw Refusals.OfClass(name.Length == 0 ? "A question of no class" : name);

    /// <summary>A class a program names by itself, which Windows says is not found where a question of it is invalid.</summary>
    public static Question OfPath(string name) => Find(name) ?? throw new ManagementException(ManagementStatus.NotFound, Refusals.OfClass(name).Message);

    private static Question? Find(string name) => All.Value.GetValueOrDefault(name);

    /// <summary>What there is that a condition holds for, with the properties asked for or all of them.</summary>
    public IEnumerable<ManagementObject> Ask(ManagementScope scope, Func<Func<string, object?>, bool> holds, string[] asked)
    {
        Property[] shown = asked.Length == 0 ? Properties : [.. asked.Select(name => Array.Find(Properties, each => each.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? throw new ManagementException(ManagementStatus.InvalidQuery, $"{Name} has no {name}."))];
        foreach (Dictionary<string, object?> known in now())
        {
            foreach (Property each in Properties.Where(each => each.IsAlways && known.GetValueOrDefault(each.Name) is null))
            {
                known[each.Name] = Facts.OfAny(Name, each.Name, known);
            }
            string[] lacking = [.. Properties.Where(each => each.IsAlways && known.GetValueOrDefault(each.Name) is null).Select(each => each.Name)];
            PropertyDataCollection all = new(Name, [.. Properties.Select(each => new PropertyData(Name, each, known.GetValueOrDefault(each.Name), each.IsAlways ? lacking : null))]);
            if (holds(name => all.Cast<PropertyData>().FirstOrDefault(each => each.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } one ? one.Compared : throw new ManagementException(ManagementStatus.InvalidQuery, $"{Name} has no {name}.")))
            {
                string key = keys.Length == 0 ? "=@" : "." + string.Join(',', keys.Select(name => $"{name}=\"{Convert.ToString(all[name].Compared, CultureInfo.InvariantCulture)?.Replace(@"\", @"\\", StringComparison.Ordinal)}\""));
                yield return new ManagementObject(scope, this, ManagementPath.Of(Name, key), asked.Length == 0 ? all : new PropertyDataCollection(Name, [.. Properties.Intersect(shown).Select(each => all[each.Name])]));
            }
        }
    }

    /// <summary>What a path's keys ask for: <c>Class="value"</c> for the one key there is, <c>Class.Key='value',Other=1</c>, <c>Class=@</c> for the only one.</summary>
    public Func<Func<string, object?>, bool> Reads(string path)
    {
        string rest = path[Name.Length..];
        if (rest is "=@")
        {
            return _ => true;
        }
        string condition = rest.StartsWith('=') && keys.Length > 0 ? keys[0] + rest : rest.TrimStart('.').Replace("',", "' AND ", StringComparison.Ordinal).Replace("\",", "\" AND ", StringComparison.Ordinal);
        return condition.Length == 0 ? throw new ManagementException(ManagementStatus.InvalidObjectPath, $"{path} names none.") : WqlSelect.Read($"SELECT * FROM {Name} WHERE {condition}").Holds;
    }

    /// <summary>Each class in a line of its own with its keys, and below it its properties.</summary>
    private static Dictionary<string, Question> Read()
    {
        using StreamReader lines = new(typeof(Question).Assembly.GetManifestResourceStream("Questions.txt")!);
        Dictionary<string, Question> read = new(StringComparer.OrdinalIgnoreCase);
        (string Name, string[] Keys)? at = null;
        List<Property> properties = [];
        while (lines.ReadLine() is { } line)
        {
            string[] words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (line.StartsWith('#') || words.Length == 0)
            {
                continue;
            }
            if (!line.StartsWith(' '))
            {
                Add();
                (at, properties) = ((words[0], words[1..]), []);
                continue;
            }
            properties.Add(new Property(words[0], Enum.Parse<CimType>(words[1].TrimEnd('[', ']')), words[1].EndsWith(']'), words is [_, _, "always" or "missing"]));
        }
        Add();
        return read;

        void Add()
        {
            if (at is var (name, keys))
            {
                read[name] = new Question(name, [.. properties], keys, Facts.Of(name));
            }
        }
    }
}
