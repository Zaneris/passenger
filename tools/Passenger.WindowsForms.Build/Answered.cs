using System.Globalization;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Passenger.WindowsForms.Build;

/// <summary>The functions answered, as Passenger.Win32 has an entry for each, and where their own declarations say that a text is: an app's may say only that there is an
/// address, which is a handle's or a number's as well.</summary>
internal sealed class Answered
{
    private const string Entries = "Passenger.Win32.Entries", Entry = "System.Runtime.InteropServices.UnmanagedCallersOnlyAttribute", HasText = "HasTextAttribute", GivesText = "GivesTextAttribute";

    private readonly MetadataReader metadata;
    private readonly Dictionary<string, MethodDefinition> entries;
    private readonly Shapes shapes;

    /// <summary>By the bytes of Passenger.Win32.dll, which it reads from for as long as it is asked.</summary>
    public Answered(byte[] answers)
    {
        metadata = new PEReader(new MemoryStream(answers)).GetMetadataReader();
        shapes = new Shapes(metadata);
        TypeDefinition type = metadata.TypeDefinitions.Select(metadata.GetTypeDefinition).FirstOrDefault(type => $"{metadata.GetString(type.Namespace)}.{metadata.GetString(type.Name)}" == Entries);
        entries = type.GetMethods().Select(metadata.GetMethodDefinition).Where(method => method.GetCustomAttributes().Any(each => Members.TypeOf(metadata, metadata.GetCustomAttribute(each)) == Entry))
            .ToDictionary(method => metadata.GetString(method.Name), StringComparer.Ordinal);
    }

    public IReadOnlyCollection<string> Names => entries.Keys;

    public bool Has(string name) => entries.ContainsKey(name);

    /// <summary>Whether an app hands a function a place for a text, or a text, that it takes apart itself: bytes, or an address alone, opposite what is a text in the function's own
    /// declaration. So too in a structure, and where a text is given back.</summary>
    public bool TakesApart(string function, MetadataReader app, MethodDefinition import)
    {
        MethodDefinition own = entries[function];
        MethodSignature<Shape> ours = own.DecodeSignature(shapes, null), theirs = import.DecodeSignature(new Shapes(app), null);
        IReadOnlyList<int> told = Marked(own, HasText);
        return IsApart(ours.ReturnType, false, app, theirs.ReturnType)
            || ours.ParameterTypes.Zip(theirs.ParameterTypes).Index().Any(each => IsApart(each.Item.First, told.Contains(each.Index), app, each.Item.Second));
    }

    /// <summary>A function of one byte a letter as it is there for an import whose texts at some places .NET reads back itself: by its name alone where it gives none there.</summary>
    public string For(string function, IReadOnlyCollection<int> turned) =>
        function + string.Concat(Marked(entries[function], GivesText).Where(turned.Contains).Select(at => string.Create(CultureInfo.InvariantCulture, $"_{at}")));

    /// <summary>The places of the parameters with a mark, which is a type of Passenger.Win32's own.</summary>
    private IReadOnlyList<int> Marked(MethodDefinition own, string mark)
    {
        return [.. own.GetParameters().Select(metadata.GetParameter).Where(each => each.GetCustomAttributes().Any(IsIt)).Select(each => each.SequenceNumber - 1)];

        bool IsIt(CustomAttributeHandle handle) => metadata.GetCustomAttribute(handle).Constructor is { Kind: HandleKind.MethodDefinition } made
            && metadata.GetString(metadata.GetTypeDefinition(metadata.GetMethodDefinition((MethodDefinitionHandle)made).GetDeclaringType()).Name) == mark;
    }

    private bool IsApart(Shape ours, bool isTold, MetadataReader app, Shape theirs)
    {
        IReadOnlyList<Place> texts = ours is { Kind: ShapeKind.Pointer, To: { Kind: ShapeKind.Structure } structure } ? [.. shapes.PlacesOf(structure.Own).Where(IsText)] : [];
        if (theirs.Kind == ShapeKind.Address || theirs is { Kind: ShapeKind.Pointer, To.Kind: ShapeKind.Byte })
        {
            return isTold || texts.Count > 0 || ours is { Kind: ShapeKind.Pointer, To.Kind: ShapeKind.Letter };
        }
        Shape given = theirs.Kind == ShapeKind.Pointer ? theirs.To! : theirs;
        return given.Kind == ShapeKind.Structure && texts.Count > 0 && new Shapes(app).PlacesOf(given.Own).Any(part => texts.Any(text => text.At == part.At && IsOpposite(text, part)));

        static bool IsText(Place place) => place.Kind == ShapeKind.Letter || place is { Kind: ShapeKind.Pointer, To.Kind: ShapeKind.Letter };

        static bool IsOpposite(Place text, Place part) => text.Kind == ShapeKind.Letter ? part.Kind == ShapeKind.Byte
            : part.Kind == ShapeKind.Address || part is { Kind: ShapeKind.Pointer, To.Kind: ShapeKind.Byte };
    }
}
