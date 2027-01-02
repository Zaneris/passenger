using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Windows.Forms;
using Passenger.Core;

namespace Passenger.WinFormsDesigner;

/// <summary>Windows Forms as the project is compiled against it, by its reference assembly: the design may run on a newer
/// one, which has kinds of control, properties and events the project's has not, and its code would not compile with. What
/// the project's lacks, or lists none of, is not offered.</summary>
internal sealed class OwnForms
{
    private static readonly Assembly Running = typeof(Form).Assembly;

    /// <summary>Whether the project's Windows Forms is .NET Framework's.</summary>
    public static bool IsFrameworks { get; private set; }

    /// <summary>The project's, read as the designer starts; none where it is the one the design runs on, or unknown.</summary>
    private static OwnForms? own;

    /// <summary>The public types of the assembly by their full names, each with the properties, events and constants it declares,
    /// and what each one's [Browsable] says, null where it has none.</summary>
    private readonly Dictionary<string, Dictionary<string, bool?>> types = new(StringComparer.Ordinal);

    private OwnForms(MetadataReader read)
    {
        foreach (TypeDefinition type in read.TypeDefinitions.Select(read.GetTypeDefinition).Where(t => (t.Attributes & TypeAttributes.VisibilityMask) == TypeAttributes.Public))
        {
            Dictionary<string, bool?> members = new(StringComparer.Ordinal);
            foreach (PropertyDefinition property in type.GetProperties().Select(read.GetPropertyDefinition))
            {
                members[read.GetString(property.Name)] = Browsed(read, property.GetCustomAttributes());
            }
            foreach (EventDefinition raised in type.GetEvents().Select(read.GetEventDefinition))
            {
                members[read.GetString(raised.Name)] = Browsed(read, raised.GetCustomAttributes());
            }
            foreach (FieldDefinition named in type.GetFields().Select(read.GetFieldDefinition).Where(f => (f.Attributes & FieldAttributes.Literal) != 0))
            {
                members[read.GetString(named.Name)] = null;
            }
            types[$"{read.GetString(type.Namespace)}.{read.GetString(type.Name)}"] = members;
        }
    }

    /// <summary>Takes the project's Windows Forms from its reference assembly at a path.</summary>
    public static void Read(string path)
    {
        try
        {
            using PEReader file = new(File.OpenRead(path));
            MetadataReader read = file.GetMetadataReader();
            // By what it is built on: .NET Core 3's says the same version as .NET Framework's.
            IsFrameworks = read.AssemblyReferences.Any(r => read.StringComparer.Equals(read.GetAssemblyReference(r).Name, "mscorlib"));
            own = read.GetAssemblyDefinition().Version == Running.GetName().Version ? null : new OwnForms(read);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or BadImageFormatException)
        {
            StandardOutput.Log.WriteLine($"The project's Windows Forms, {path}, did not read, so what its release lacks is offered too: {unread.Message}");
        }
    }

    /// <summary>Whether the project can name a type.</summary>
    public static bool Has(Type type) => own is null || type.Assembly != Running || own.types.ContainsKey(type.FullName!);

    /// <summary>Whether the project can name a value: it can't one of an enum's newer members (DialogResult.TryAgain), nor the one colour .NET Framework has not.</summary>
    public static bool Names(object? value) => value switch
    {
        Color { IsKnownColor: true } colour => !IsFrameworks || colour.ToKnownColor() != KnownColor.RebeccaPurple,
        Enum when own is not null && value.GetType() is var type && type.Assembly == Running && own.types.TryGetValue(type.FullName!, out Dictionary<string, bool?>? members) =>
            Enum.GetName(type, value) is null || Enum.GetNames(type).Any(name => members.ContainsKey(name) && Enum.Parse(type, name).Equals(value)),
        _ => true,
    };

    /// <summary>A component begun as the project's Windows Forms begins it: on .NET Framework a list view hides its selection where its code says nothing of it.</summary>
    public static void Begin(IComponent made)
    {
        if (IsFrameworks && made is ListView list)
        {
            list.HideSelection = true;
        }
    }

    /// <summary>What a property is where the code says nothing of it, which its attribute says, but for what <see cref="Begin"/> changes.</summary>
    public static object? Default(PropertyDescriptor property, object? said) =>
        IsFrameworks && property.ComponentType == typeof(ListView) && property.Name == nameof(ListView.HideSelection) ? true : said;

    /// <summary>Whether the project's Windows Forms lists a property or an event of a component's, or of a value's, as the one the
    /// design runs on does: one of its own types', or one only the designer gives, always.</summary>
    public static bool Lists(Type component, string member)
    {
        if (own is null)
        {
            return true;
        }
        bool running = false, has = false;
        bool? listed = null, shown = null;
        for (Type? type = component; type is not null; type = type.BaseType)
        {
            MemberInfo? declared = type.GetMember(member, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).FirstOrDefault(m => m is PropertyInfo or EventInfo);
            if (type.Assembly != Running)
            {
                if (declared is not null && !running)
                {
                    return true;
                }
                continue;
            }
            running |= declared is not null;
            shown ??= declared?.GetCustomAttribute<BrowsableAttribute>(inherit: false)?.Browsable;
            if (own.types.TryGetValue(type.FullName!, out Dictionary<string, bool?>? members) && members.TryGetValue(member, out bool? says))
            {
                has = true;
                listed ??= says;
            }
        }
        return !running || (has && (listed ?? true) == (shown ?? true));
    }

    private static bool? Browsed(MetadataReader read, CustomAttributeHandleCollection attributes)
    {
        foreach (CustomAttribute attribute in attributes.Select(read.GetCustomAttribute))
        {
            if (attribute.Constructor.Kind == HandleKind.MemberReference && read.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent is { Kind: HandleKind.TypeReference } parent
                && read.StringComparer.Equals(read.GetTypeReference((TypeReferenceHandle)parent).Name, nameof(BrowsableAttribute)))
            {
                // Its value: a prolog of two bytes, then the one it was made with.
                BlobReader value = read.GetBlobReader(attribute.Value);
                value.Offset = 2;
                return value.ReadBoolean();
            }
        }
        return null;
    }
}
