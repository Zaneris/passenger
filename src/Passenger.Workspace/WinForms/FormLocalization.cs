using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Workspace.WinForms;

/// <summary>A localizable form as the model edits it: read as the plain form it stands for in a language, each value its .resx
/// keeps of a component (the neutral one's, the language's laid over them) the assignment a plain form's code makes
/// (<see cref="Expanded"/>), so every edit is a plain form's; and the plain form an edit leaves written back as Windows Forms'
/// localizing serializers write it (<see cref="Collapsed"/>): each localizable value in the .resx, read by the resource
/// manager's ApplyResources first in its component's section, a string one component gives another read by GetString, the
/// .resx keeping each component's name, type, holder and place among its holder's controls, and in another language only
/// what differs from the neutral .resx. What a kind localizes comes from the drawing as data (<see cref="LocalizedKind"/>).</summary>
public static class FormLocalization
{
    /// <summary>The name a form's .resx keeps the form's own values under.</summary>
    public const string Root = "$this";

    /// <summary>The name a localizable form's .resx says so by.</summary>
    public const string Localizable = "$this.Localizable";

    private const string Manager = "resources";

    private const string Applies = Manager + ".ApplyResources";

    private const string Strings = Manager + ".GetString";

    /// <summary>What Windows Forms' resource writer keeps a .resx localizable by.</summary>
    private const string LocalizableXml = "<metadata name=\"$this.Localizable\" type=\"System.Boolean, mscorlib, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089\">\n"
        + "    <value>True</value>\n  </metadata>";

    /// <summary>The type a component's place among its holder's controls is kept as.</summary>
    private const string Int32 = "System.Int32, mscorlib, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089";

    /// <summary>Whether a form's .resx says the form is localizable; false for none, and for one that does not read.</summary>
    public static bool IsLocalizable(string? resx) => Read(resx).Metadata.GetValueOrDefault(Localizable) == "True";

    /// <summary>A .resx's values, by name; none for no file, and for one that does not read.</summary>
    public static IReadOnlyDictionary<string, ResxValue> Values(string? resx) => Read(resx).Values;

    /// <summary>What only the designer reads of a .resx (a tray component's place, a control locked), each's text by its name.</summary>
    public static IReadOnlyDictionary<string, string> Metadata(string? resx) => Read(resx).Metadata;

    /// <summary>A language's values laid over the neutral ones.</summary>
    public static IReadOnlyDictionary<string, ResxValue> Overlaid(IReadOnlyDictionary<string, ResxValue> neutral, IReadOnlyDictionary<string, ResxValue>? spoken)
    {
        Dictionary<string, ResxValue> both = new(neutral, StringComparer.Ordinal);
        foreach ((string name, ResxValue value) in spoken ?? new Dictionary<string, ResxValue>())
        {
            both[name] = value;
        }
        return both;
    }

    /// <summary>The culture a form's Language names (its display name, English name, native name or culture name); null for
    /// none of them.</summary>
    public static string? CultureOf(string language) => CultureInfo.GetCultures(CultureTypes.AllCultures).FirstOrDefault(c => c.Name.Length > 0
        && (string.Equals(c.Name, language, StringComparison.OrdinalIgnoreCase) || string.Equals(c.DisplayName, language, StringComparison.OrdinalIgnoreCase)
            || string.Equals(c.EnglishName, language, StringComparison.OrdinalIgnoreCase) || string.Equals(c.NativeName, language, StringComparison.OrdinalIgnoreCase)))?.Name;

    /// <summary>The kinds a form's code makes its components of, as it names them.</summary>
    public static IReadOnlyList<string> KindsOf(FormModel model) =>
        [.. model.Components.Where(c => c.Length > 0 && !c.Contains('.')).Select(model.TypeOf).OfType<string>().Distinct(StringComparer.Ordinal)];

    /// <summary>A localizable form's statements as the plain form they stand for in <paramref name="values"/> (a language's laid
    /// over the neutral ones): each ApplyResources's values assigned at their places by name in its component's section (a
    /// picture read from the resources, one at its <see cref="LocalizedProperty.Always"/> left out), a string one component
    /// gives another written as read (none taken out), the resource manager gone where nothing reads it then. Null where a
    /// component's kind or a value is one the model does not know, the value's name then in <paramref name="unread"/>.</summary>
    public static IReadOnlyList<DesignerStatement>? Expanded(FormModel model, IReadOnlyDictionary<string, ResxValue> values, Func<string, LocalizedKind?> kindOf,
        out string? unread)
    {
        unread = null;
        List<Placed> placed = [];
        for (int i = 0; i < model.Statements.Count; i++)
        {
            DesignerStatement statement = model.Statements[i];
            if (AppliedTo(model, i) is { } applied)
            {
                placed.Add(new Placed(statement, applied.Component, string.Empty, Hook: false, Applies: true));
                continue;
            }
            if (model.Extending(i) is { } given && statement.Arguments is [var on, { Kind: DesignerValueKinds.Call, Name: Strings, Arguments: [{ Kind: DesignerValueKinds.Literal, Text: { } key }] }])
            {
                if (values.GetValueOrDefault(key)?.Text is { Length: > 0 } text)
                {
                    placed.Add(new Placed(statement with { Arguments = [on, Literal(text)] }, given, model.KeyOf(i), Hook: false, Applies: false));
                }
                continue;
            }
            string? holder = model.SectionHolder(i);
            placed.Add(new Placed(statement, holder, holder is null ? string.Empty : model.KeyOf(i), statement.Act == DesignerAct.Hook, Applies: false));
        }
        // What the code reads by name itself (a tool tip's text, a list's items) is no value ApplyResources gives.
        HashSet<string> read = [.. model.Statements.SelectMany(model.ResourcesRead)];
        foreach ((string component, string key) in Enumerable.Range(0, model.Statements.Count).Select(i => AppliedTo(model, i)).OfType<(string, string)>().ToList())
        {
            if (KindOf(model, component, kindOf) is not { } kind)
            {
                return null;
            }
            foreach ((string property, ResxValue kept) in values.Where(v => v.Key.StartsWith(key + ".", StringComparison.Ordinal) && !v.Key[(key.Length + 1)..].Contains('.') && !read.Contains(v.Key))
                .Select(v => (v.Key[(key.Length + 1)..], v.Value)).OrderBy(v => v.Item1, Comparer<string>.Create(FormModel.Compare)))
            {
                if (kind.Properties.FirstOrDefault(p => p.Property.Name == property) is not { } localized
                    || (kept.MimeType is not null ? Picture(localized, kept.Name) : FormValues.Of(localized.Property, kept.Text, model.Code.Qualified, CultureInfo.InvariantCulture)) is not { } value)
                {
                    unread = kept.Name;
                    return null;
                }
                if (kept.MimeType is null && localized.Always == kept.Text)
                {
                    continue;
                }
                Insert(placed, component, property, Assigned(component, property, value));
            }
        }
        List<DesignerStatement> expanded = [.. placed.Where(p => !p.Applies).Select(p => p.Statement)];
        return Reads(expanded) ? expanded : [.. expanded.Where(s => s is not { Act: DesignerAct.Other, Target: Manager })];
    }

    /// <summary>A plain form's statements written back as the localizable form, with what its .resx files keep then: in its default
    /// language (<paramref name="culture"/> none) the neutral one each value, as Windows Forms' serializers write it; in another
    /// the neutral one the values it has, the language's those that differ, each ApplyResources where <paramref name="before"/>,
    /// the file's own code, has it, so a language's edit leaves the code's lines alone. Null where a component's kind or a
    /// value is one the model does not know, the statement setting it in <paramref name="unread"/>.</summary>
    public static Collapsed? Collapsed(FormModel plain, string cls, IReadOnlyDictionary<string, ResxValue> neutral, IReadOnlyDictionary<string, ResxValue>? spoken,
        string? culture, FormModel before, Func<string, LocalizedKind?> kindOf, out int? unread)
    {
        unread = null;
        List<string> components = [.. plain.Components.Where(c => !c.Contains('.'))];
        Dictionary<string, LocalizedKind> kinds = new(StringComparer.Ordinal);
        foreach (string component in components)
        {
            if (KindOf(plain, component, kindOf) is not { } kind)
            {
                return null;
            }
            kinds[component] = kind;
        }
        // Each component's localizable values as written, by property; a picture read from the resources as it is kept there.
        Dictionary<string, SortedDictionary<string, (LocalizedProperty Property, string? Text)>> valued = components.ToDictionary(c => c,
            _ => new SortedDictionary<string, (LocalizedProperty, string?)>(Comparer<string>.Create(FormModel.Compare)), StringComparer.Ordinal);
        HashSet<int> moved = [];
        Dictionary<int, DesignerStatement> read = [];
        for (int i = 0; i < plain.Statements.Count; i++)
        {
            DesignerStatement statement = plain.Statements[i];
            string owner = plain.Owner(i);
            if (statement is { Act: DesignerAct.Assign, Value: { } value } && kinds.TryGetValue(owner, out LocalizedKind? kind) && plain.MemberOf(i) is var member && !member.Contains('.')
                && kind.Properties.FirstOrDefault(p => p.Property.Name == member) is { } localized)
            {
                bool picture = plain.ResourcesRead(statement).Any();
                if (!picture && FormValues.Text(localized.Property, value) is null)
                {
                    unread = i;
                    return null;
                }
                valued[owner][member] = (localized, picture ? null : FormValues.Text(localized.Property, value));
                moved.Add(i);
            }
            else if (plain.Extending(i) is { } given && kinds.TryGetValue(owner, out LocalizedKind? provider) && valued.ContainsKey(given)
                && Given(provider, plain.MemberOf(i)) is { } gives && statement.Arguments is [var on, { Kind: DesignerValueKinds.Literal, Type: "string", Text: { } text }])
            {
                valued[given][gives.Property.Name] = (gives, text);
                read[i] = statement with { Arguments = [on, Read(Key(given), gives.Property.Name)] };
            }
        }
        foreach (string component in components)
        {
            foreach (LocalizedProperty always in kinds[component].Properties.Where(p => p.Always is not null && !valued[component].ContainsKey(p.Property.Name)))
            {
                valued[component][always.Property.Name] = (always, always.Always);
            }
        }
        HashSet<string> live = [.. components.Select(Key)];
        // The components a .resx may keep values of: those the form has, and those the neutral .resx says it had.
        HashSet<string> known = [.. live, .. neutral.Keys.Where(n => n.StartsWith(">>", StringComparison.Ordinal) && n.EndsWith(".Name", StringComparison.Ordinal)).Select(n => n[2..^".Name".Length])];
        Dictionary<string, string> neutralKept = [];
        Dictionary<string, string> spokenKept = [];
        HashSet<(string Component, string Property, string Provider)> lines = [];
        foreach (string component in components)
        {
            string key = Key(component);
            foreach ((string property, (LocalizedProperty localized, string? text)) in valued[component])
            {
                if (text is null)
                {
                    continue;
                }
                string name = $"{key}.{property}";
                if (culture is null)
                {
                    neutralKept[name] = Data(name, localized.Resx, text);
                }
                else if ((neutral.GetValueOrDefault(name)?.Text ?? localized.Always) != text)
                {
                    spokenKept[name] = Data(name, localized.Resx, text);
                }
            }
            foreach ((string name, string text) in Structure(plain, cls, component, kinds[component]))
            {
                // A type named by another release of its library stays so: the project's own is not the one the design runs on.
                neutralKept[name] = neutral.GetValueOrDefault(name) is { Text: { } named } stands && name.EndsWith(".Type", StringComparison.Ordinal) && Unversioned(named) == Unversioned(text) ? stands.Xml
                    : Data(name, name.EndsWith(".ZOrder", StringComparison.Ordinal) ? Int32 : null, text);
            }
        }
        // In another language the neutral .resx keeps the values it has of the components the form still has.
        if (culture is not null)
        {
            foreach ((string name, ResxValue kept) in neutral.Where(v => !v.Key.StartsWith(">>", StringComparison.Ordinal) && Owned(v.Key, live)))
            {
                neutralKept[name] = kept.Xml;
            }
        }
        // A string a provider gives a control in the file's code is still read there where this language's is empty.
        if (culture is not null)
        {
            foreach (string provider in components.Where(c => kinds[c].Gives.Count > 0))
            {
                foreach (LocalizedProperty gives in kinds[provider].Gives.Where(g => g.Resx is null))
                {
                    foreach (string control in components.Where(c => before.Statements.Any(s => Gives(s, provider, gives.Property.Name, c))))
                    {
                        string name = $"{Key(control)}.{gives.Property.Name}";
                        string text = valued[control].GetValueOrDefault(gives.Property.Name).Text ?? string.Empty;
                        lines.Add((control, gives.Property.Name, provider));
                        if (neutral.GetValueOrDefault(name) is not { } kept || kept.Text != text)
                        {
                            spokenKept[name] = Data(name, null, text);
                        }
                    }
                }
            }
        }
        List<DesignResourceChange> resources = [.. Kept(string.Empty, neutral, neutralKept, known, plain), new DesignResourceChange("metadata", Localizable, LocalizableXml)];
        if (culture is not null)
        {
            resources.AddRange(Kept(culture, spoken ?? new Dictionary<string, ResxValue>(), spokenKept, known, plain));
        }
        // ApplyResources for each component a .resx keeps values of its own properties of (a picture's too).
        HashSet<string> applied = [.. components.Where(c => valued[c].Keys.Any(k => kinds[c].Properties.Any(p => p.Property.Name == k)))];
        // The resource manager first, which the statements reading it are then placed by.
        List<DesignerStatement> statements = Managed([.. Enumerable.Range(0, plain.Statements.Count).Where(i => !moved.Contains(i)).Select(i => read.GetValueOrDefault(i) ?? plain.Statements[i])], cls);
        foreach ((string control, string property, string provider) in lines.Where(l => !statements.Any(s => Gives(s, l.Provider, l.Property, l.Component))))
        {
            statements = Inserted(statements, plain, control, property, new DesignerStatement(DesignerAct.Call, provider, $"Set{property}", 0)
            {
                Arguments = [new DesignerValue(DesignerValueKinds.Name) { Name = control.Length == 0 ? FormModel.This : control }, Read(Key(control), property)],
            });
        }
        foreach (string component in components.Where(applied.Contains))
        {
            // Written where the first property the serializer keeps in the neutral .resx sorts.
            HashSet<string> own = [.. kinds[component].Properties.Select(p => p.Property.Name)];
            string first = valued[component].Keys.Where(own.Contains).Order(Comparer<string>.Create(FormModel.Compare)).First();
            statements = Applied(statements, plain, cls, component, (culture is null ? null : StandsAfter(before, component)) ?? first);
        }
        return new Collapsed(statements, resources);
    }

    /// <summary>The name the statement before a component's ApplyResources in its section is sorted by, empty where it stands
    /// first; null where the code has none.</summary>
    private static string? StandsAfter(FormModel before, string component)
    {
        int applied = Enumerable.Range(0, before.Statements.Count).FirstOrDefault(i => AppliedTo(before, i)?.Component == component, -1);
        int last = Enumerable.Range(0, Math.Max(0, applied)).LastOrDefault(i => before.SectionHolder(i) == component && before.Statements[i].Act != DesignerAct.Hook, -1);
        return applied < 0 ? null : last < 0 ? string.Empty : before.KeyOf(last);
    }

    /// <summary>What a localizable form's .resx files keep of it once it is no longer localizable: each value and component's
    /// structure a localizing serializer wrote taken out of each, and the neutral one no longer saying it is localizable.</summary>
    public static IReadOnlyList<DesignResourceChange> Unlocalized(FormModel plain, IReadOnlyDictionary<string, ResxValue> neutral)
    {
        HashSet<string> pictures = [.. plain.Statements.SelectMany(plain.ResourcesRead)];
        HashSet<string> known = [Root, .. neutral.Keys.Where(n => n.StartsWith(">>", StringComparison.Ordinal) && n.EndsWith(".Name", StringComparison.Ordinal)).Select(n => n[2..^".Name".Length])];
        return [.. neutral.Keys.Where(n => Owned(n, known) && !pictures.Contains(n)).Select(n => new DesignResourceChange("data", n, null)), new DesignResourceChange("metadata", Localizable, null)];
    }

    /// <summary>A value a language's own .resx keeps of a component's property taken out of it, so the neutral one's shows
    /// again; none where it keeps none.</summary>
    public static IReadOnlyList<DesignResourceChange> Unspoken(IReadOnlyDictionary<string, ResxValue> spoken, string culture, string component, string property) =>
        spoken.ContainsKey($"{Key(component)}.{property}") ? [new DesignResourceChange("data", $"{Key(component)}.{property}", null) { Culture = culture }] : [];

    /// <summary>The name a .resx keeps a component's values under: its own, the form's <see cref="Root"/>.</summary>
    private static string Key(string component) => component.Length == 0 ? Root : component;

    /// <summary>The names a form's code still has its .resx's values by, each with the component they are of now: one a rename gave another name alone, its
    /// values left behind. None that is another component's own.</summary>
    public static IReadOnlyList<(string Old, string Name)> LeftBehind(FormModel model) =>
        [.. Enumerable.Range(0, model.Statements.Count).Select(i => AppliedTo(model, i)).OfType<(string Component, string Key)>()
            .Where(a => a.Component.Length > 0 && a.Key != a.Component && a.Key != Root && !model.Components.Contains(a.Key)).Select(a => (a.Key, a.Component)).DistinctBy(a => a.Key)];

    /// <summary>The component an ApplyResources applies the .resx to and the name it reads it by; null for any other statement.</summary>
    public static (string Component, string Key)? AppliedTo(FormModel model, int statement) =>
        model.Statements[statement] is { Act: DesignerAct.Call, Target.Length: 0, Member: Applies, Arguments: [{ Kind: DesignerValueKinds.Name, Name: { } on }, { Kind: DesignerValueKinds.Literal, Text: { } key }] }
            ? (on == FormModel.This ? string.Empty : on, key)
            : null;

    private static LocalizedKind? KindOf(FormModel model, string component, Func<string, LocalizedKind?> kindOf) =>
        component.Length == 0 ? kindOf(string.Empty) : model.TypeOf(component) is { } type ? kindOf(type) : null;

    /// <summary>The localizable property a provider's call gives (<c>SetToolTip</c>'s ToolTip); null for any other call.</summary>
    private static LocalizedProperty? Given(LocalizedKind provider, string member) =>
        member.StartsWith("Set", StringComparison.Ordinal) ? provider.Gives.FirstOrDefault(g => g.Property.Name == member["Set".Length..]) : null;

    /// <summary>Whether a statement is a provider's call giving a component a property.</summary>
    private static bool Gives(DesignerStatement statement, string provider, string property, string component) =>
        statement is { Act: DesignerAct.Call, Arguments: [{ Kind: DesignerValueKinds.Name, Name: { } on }, _] } && statement.Target == provider && statement.Member == $"Set{property}"
        && on == (component.Length == 0 ? FormModel.This : component);

    /// <summary>A picture's property read from the resources, as a plain form's code reads one.</summary>
    private static DesignerValue? Picture(LocalizedProperty property, string name) => property.Property.TypeWritten is { } type
        ? new DesignerValue(DesignerValueKinds.Cast) { Type = type, Arguments = [new DesignerValue(DesignerValueKinds.Call) { Name = $"{Manager}.GetObject", Arguments = [Literal(name)] }] }
        : null;

    private static DesignerValue Read(string key, string property) => new(DesignerValueKinds.Call) { Name = Strings, Arguments = [Literal($"{key}.{property}")] };

    private static DesignerValue Literal(string text) => new(DesignerValueKinds.Literal) { Type = "string", Text = text };

    private static DesignerStatement Assigned(string component, string property, DesignerValue value)
    {
        int dot = component.IndexOf('.');
        return dot < 0 ? new DesignerStatement(DesignerAct.Assign, component, property, 0) { Value = value }
            : new DesignerStatement(DesignerAct.Assign, component[..dot], $"{component[(dot + 1)..]}.{property}", 0) { Value = value };
    }

    /// <summary>A type's name with its assembly's alone.</summary>
    private static string Unversioned(string type) => string.Join(',', type.Split(',').Take(2).Select(part => part.Trim()));

    /// <summary>What the .resx keeps of a component's structure: its name and type, and a control's holder and place among the
    /// holder's controls; the form's own name and type, as its class and base.</summary>
    private static IEnumerable<(string Name, string Text)> Structure(FormModel plain, string cls, string component, LocalizedKind kind)
    {
        string key = Key(component);
        yield return ($">>{key}.Name", component.Length == 0 ? cls[(cls.LastIndexOfAny(['.', '+']) + 1)..] : component);
        yield return ($">>{key}.Type", kind.Type);
        if (kind.Control && plain.ParentOf(component) is { } holder)
        {
            yield return ($">>{key}.Parent", Key(holder));
            yield return ($">>{key}.ZOrder", plain.ControlsOf(holder).ToList().IndexOf(component).ToString(CultureInfo.InvariantCulture));
        }
    }

    /// <summary>Whether a value of a form's .resx is one a localizing serializer writes of a component: its structure, or a value
    /// of the form's or of a component of <paramref name="known"/>, by the name the .resx keeps it under.</summary>
    private static bool Owned(string name, IReadOnlySet<string> known) => name.StartsWith(">>", StringComparison.Ordinal)
        || name.LastIndexOf('.') is > 0 and var dot && name.IndexOf('.') == dot && (name[..dot] == Root || known.Contains(name[..dot]));

    /// <summary>The changes that leave a .resx keeping <paramref name="kept"/> of what a localizing serializer writes: each element
    /// put in where it holds another, those of <paramref name="known"/> components it no longer keeps taken out (a picture the
    /// code reads left as it is), and the assemblies their types name by alias.</summary>
    private static IEnumerable<DesignResourceChange> Kept(string culture, IReadOnlyDictionary<string, ResxValue> values, IReadOnlyDictionary<string, string> kept,
        IReadOnlySet<string> known, FormModel plain)
    {
        HashSet<string> pictures = [.. plain.Statements.SelectMany(plain.ResourcesRead)];
        foreach ((string alias, string assembly) in kept.Values.Select(Aliasing).OfType<(string, string)>().Distinct())
        {
            yield return new DesignResourceChange("assembly", alias, assembly) { Culture = culture };
        }
        foreach ((string name, string xml) in kept)
        {
            if (values.GetValueOrDefault(name)?.Xml is not { } was || !Same(was, xml))
            {
                yield return new DesignResourceChange("data", name, xml) { Culture = culture };
            }
        }
        foreach (string name in values.Keys.Where(n => Owned(n, known) && !kept.ContainsKey(n) && !pictures.Contains(n)))
        {
            yield return new DesignResourceChange("data", name, null) { Culture = culture };
        }
    }

    /// <summary>The assembly a value's type names by its alias (<c>System.Drawing</c>), as Windows Forms' resource writer
    /// declares it: its alias and its element; null for a value of no type, or of one of another assembly.</summary>
    private static (string Alias, string Element)? Aliasing(string xml)
    {
        if (XElement.Parse(xml).Attribute("type")?.Value is not { } type || type.Split(',') is not [_, var alias])
        {
            return null;
        }
        string named = alias.Trim();
        string? whole = named switch
        {
            "mscorlib" => "mscorlib, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089",
            "System.Drawing" => "System.Drawing, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a",
            "System.Windows.Forms" => "System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089",
            _ => null,
        };
        return whole is null ? null : (named, $"<assembly alias=\"{named}\" name=\"{whole}\" />");
    }

    /// <summary>A value as Windows Forms' resource writer writes it, its type by alias (a string's none), its spaces kept for a
    /// string or a character.</summary>
    private static string Data(string name, string? type, string text)
    {
        string typed = type is null ? " xml:space=\"preserve\""
            : $" type=\"{Aliased(type)}\"{(type.StartsWith("System.Char,", StringComparison.Ordinal) ? " xml:space=\"preserve\"" : string.Empty)}";
        string value = text.Length == 0 ? "<value />" : $"<value>{XmlEntities.Encode(text)}</value>";
        return $"<data name=\"{XmlEntities.Encode(name, '"')}\"{typed}>\n    {value}\n  </data>";
    }

    /// <summary>A type's full name with its assembly's as a .resx names it: by the assembly's alias, its first name.</summary>
    private static string Aliased(string type)
    {
        int assembly = type.IndexOf(", ", StringComparison.Ordinal);
        if (assembly < 0)
        {
            return type;
        }
        string named = type[(assembly + 2)..];
        int version = named.IndexOf(',');
        return $"{type[..assembly]}, {(version < 0 ? named : named[..version])}";
    }

    /// <summary>Whether two elements of a .resx keep one value of one type, however each is laid out and whatever a person noted on it.</summary>
    private static bool Same(string was, string xml)
    {
        (XElement held, XElement written) = (Parsed(was), Parsed(xml));
        return Kept(held) == Kept(written);

        static XElement Parsed(string xml) => XElement.Parse(xml.ReplaceLineEndings("\n"), LoadOptions.PreserveWhitespace);

        static (string? Value, string? Type, string? Bytes) Kept(XElement element) =>
            (element.Element("value")?.Value, element.Attribute("type")?.Value is { } type ? Aliased(type) : null, element.Attribute("mimetype")?.Value);
    }

    /// <summary>A statement put among a component's in its section at its place by name, its section's as written there.</summary>
    private static List<DesignerStatement> Inserted(List<DesignerStatement> statements, FormModel plain, string component, string key, DesignerStatement statement)
    {
        FormModel now = plain.With(statements, plain.Fields);
        List<int> own = [.. Enumerable.Range(0, statements.Count).Where(i => now.SectionHolder(i) == component && statements[i].Act != DesignerAct.Hook)];
        int at = own.FirstOrDefault(i => FormModel.Compare(now.KeyOf(i), key) > 0, -1);
        int place = at >= 0 ? at : own.Count > 0 ? own[^1] + 1 : -1;
        if (place < 0)
        {
            return statements;
        }
        string? section = statements[at >= 0 ? at : own[^1]].Section;
        return [.. statements[..place], statement with { Section = section }, .. statements[place..]];
    }

    /// <summary>A component's ApplyResources in its section at the place by name of the first property it reads
    /// (<paramref name="property"/>), as Windows Forms' serializer writes it there; before its events where every property of
    /// its section sorts first; the section begun under its comment where its code has none.</summary>
    private static List<DesignerStatement> Applied(List<DesignerStatement> statements, FormModel plain, string cls, string component, string property)
    {
        DesignerStatement applying = new(DesignerAct.Call, string.Empty, Applies, 0)
        {
            Arguments = [new DesignerValue(DesignerValueKinds.Name) { Name = component.Length == 0 ? FormModel.This : component }, Literal(Key(component))],
        };
        List<DesignerStatement> placed = Inserted(statements, plain, component, property, applying);
        if (placed != statements)
        {
            return placed;
        }
        FormModel now = plain.With(statements, plain.Fields);
        int first = Enumerable.Range(0, statements.Count).FirstOrDefault(i => now.SectionHolder(i) == component, -1);
        if (first >= 0)
        {
            return [.. statements[..first], applying with { Section = statements[first].Section }, .. statements[first..]];
        }
        // A section of its own after those of the components made before it.
        HashSet<string> before = [.. now.Components.TakeWhile(c => c != component)];
        int after = Enumerable.Range(0, statements.Count).LastOrDefault(i => now.SectionHolder(i) is { } held && before.Contains(held), -1);
        string section = component.Length == 0 ? cls[(cls.LastIndexOfAny(['.', '+']) + 1)..] : component;
        return [.. statements[..(after + 1)], applying with { Section = section }, .. statements[(after + 1)..]];
    }

    /// <summary>The form's resource manager made, where the code makes none, after the form's container (else first).</summary>
    private static List<DesignerStatement> Managed(List<DesignerStatement> statements, string cls)
    {
        if (statements.Any(s => s is { Act: DesignerAct.Other, Target: Manager }))
        {
            return statements;
        }
        int container = statements.FindIndex(s => s is { Act: DesignerAct.Create, Target: FormModel.Container });
        return [.. statements[..(container + 1)], FormEdits.Manager(cls), .. statements[(container + 1)..]];
    }

    /// <summary>Whether statements read the resource manager.</summary>
    private static bool Reads(IReadOnlyList<DesignerStatement> statements) => statements.Any(s => s.Act != DesignerAct.Other && FormModel.Reads(s, Manager));

    /// <summary>A form's .resx read for what a designer keeps there: its values by name, its metadata's texts by name.</summary>
    private static (IReadOnlyDictionary<string, ResxValue> Values, IReadOnlyDictionary<string, string> Metadata) Read(string? resx)
    {
        Dictionary<string, ResxValue> values = new(StringComparer.Ordinal);
        Dictionary<string, string> metadata = new(StringComparer.Ordinal);
        if (resx is null)
        {
            return (values, metadata);
        }
        try
        {
            foreach (XElement element in XDocument.Parse(resx.ReplaceLineEndings("\n"), LoadOptions.PreserveWhitespace).Root?.Elements() ?? [])
            {
                if (element.Attribute("name")?.Value is not { } name)
                {
                    continue;
                }
                string text = element.Element("value")?.Value ?? string.Empty;
                if (element.Name.LocalName == "data")
                {
                    values[name] = new ResxValue(name, text, element.ToString(SaveOptions.DisableFormatting)) { MimeType = element.Attribute("mimetype")?.Value };
                }
                else if (element.Name.LocalName == "metadata")
                {
                    metadata[name] = text;
                }
            }
        }
        catch (XmlException)
        {
            // A .resx that does not read keeps nothing the model reads; the drawing says why.
        }
        return (values, metadata);
    }

    /// <summary>A statement of the expanded form with what places it: the component whose section it stands in, the name it
    /// is sorted by there, whether it is an event's, and whether it is an ApplyResources to be taken out.</summary>
    private sealed record Placed(DesignerStatement Statement, string? Holder, string Key, bool Hook, bool Applies);

    /// <summary>An assignment put among a component's statements at its place by name: before the first of its properties
    /// that sorts after it, else after the last, else after its ApplyResources, its section's as written there.</summary>
    private static void Insert(List<Placed> placed, string component, string key, DesignerStatement statement)
    {
        List<int> own = [.. Enumerable.Range(0, placed.Count).Where(i => placed[i].Holder == component && !placed[i].Hook && !placed[i].Applies)];
        int at = own.FirstOrDefault(i => FormModel.Compare(placed[i].Key, key) > 0, -1);
        int place = at >= 0 ? at : own.Count > 0 ? own[^1] + 1 : placed.FindIndex(p => p.Applies && p.Holder == component) + 1;
        string? section = placed[at >= 0 ? at : own.Count > 0 ? own[^1] : place - 1].Statement.Section;
        placed.Insert(place, new Placed(statement with { Section = section }, component, key, Hook: false, Applies: false));
    }
}

/// <summary>A value of a form's .resx: its name, its text as written, the element as Windows Forms' resource writer wrote it,
/// and the kind of bytes it holds (a picture's), none for a value its type converter reads.</summary>
public sealed record ResxValue(string Name, string Text, string Xml)
{
    public string? MimeType { get; init; }
}

/// <summary>A localizable form's code as Windows Forms' localizing serializers write it, and the elements of its .resx files
/// that change with it.</summary>
public sealed record Collapsed(IReadOnlyList<DesignerStatement> Statements, IReadOnlyList<DesignResourceChange> Resources);
