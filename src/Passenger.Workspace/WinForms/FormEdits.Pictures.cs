using System.Xml;
using System.Xml.Linq;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Workspace.WinForms;

/// <summary>A picture given to a component's property as the classic designer keeps one: in the form's .resx, as Windows
/// Forms' resource writer writes a picture's bytes, read by the form's resource manager, which the code makes first where it
/// makes none.</summary>
public static partial class FormEdits
{
    /// <summary>The bytes the kinds of picture Windows Forms reads begin with: an icon's, then the bitmaps' (PNG, JPEG, GIF, BMP
    /// and TIFF in either byte order).</summary>
    private static readonly byte[][] Bitmaps = [[0x89, 0x50, 0x4E, 0x47], [0xFF, 0xD8, 0xFF], [0x47, 0x49, 0x46, 0x38], [0x42, 0x4D], [0x49, 0x49, 0x2A, 0x00], [0x4D, 0x4D, 0x00, 0x2A]];

    private static readonly byte[] Icon = [0x00, 0x00, 0x01, 0x00];

    /// <summary>How a .resx marks a value kept as its type's bytes, and the types a picture is so kept as, each before its
    /// assembly's name.</summary>
    private const string TypesBytes = "application/x-microsoft.net.object.bytearray.base64";
    private const string BitmapType = "System.Drawing.Bitmap";
    private const string IconType = "System.Drawing.Icon";

    /// <summary>The name of the local the classic designer reads a form's resources through.</summary>
    private const string Resources = "resources";

    /// <summary>Whether <paramref name="bytes"/> begin as a picture the property takes: an icon's for an Icon, else a bitmap's
    /// of any kind Windows Forms reads (PNG, JPEG, GIF, BMP, TIFF).</summary>
    public static bool IsPicture(byte[] bytes, DesignProperty property) => IsPicture(bytes, property.Type == "Icon");

    /// <summary>A picture a file holds (<paramref name="bytes"/>) given to a component's picture property (<paramref name="property"/>
    /// as listed): its line reading it from the resources at its place by name, the form's resource manager made where the code
    /// makes none (after the form's container), and the picture kept in the .resx under its component's name and the property's
    /// ("$this" the form's), as a bitmap or, for an icon's property, an icon. Null for bytes of no picture its property takes,
    /// a property that takes no picture, and a localizable form.</summary>
    public static FormEdited? Picture(FormModel model, string cls, string component, DesignProperty property, byte[] bytes)
    {
        bool icon = property.Type == "Icon";
        if (Localized(model) || !property.Picture || property.TypeWritten is not { } type || !IsPicture(bytes, icon))
        {
            return null;
        }
        string key = $"{(component.Length == 0 ? "$this" : component)}.{property.Name}";
        DesignerValue read = new(DesignerValueKinds.Cast)
        {
            Type = type,
            Arguments = [new DesignerValue(DesignerValueKinds.Call) { Name = $"{Resources}.GetObject", Arguments = [Literal(key)] }],
        };
        List<DesignerChange> changes = [.. Given(model, component, property.Name, read), .. Managing(model, cls)];
        string kind = $"{(icon ? IconType : BitmapType)}, System.Drawing";
        string lines = string.Concat(Convert.ToBase64String(bytes).Chunk(80).Select(line => $"        {new string(line)}\n"));
        return new FormEdited(changes, component)
        {
            Resources =
            [
                new DesignResourceChange("assembly", "System.Drawing", "<assembly alias=\"System.Drawing\" name=\"System.Drawing, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a\" />"),
                new DesignResourceChange("data", key,
                    $"<data name=\"{XmlEntities.Encode(key, '"')}\" type=\"{kind}\" mimetype=\"{TypesBytes}\">\n    <value>\n{lines}</value>\n  </data>"),
            ],
        };
    }

    /// <summary>Whether a form's .resx can't be read whole, as far as its text tells where Windows Forms does not run to read
    /// it: it is no XML, or a picture it keeps is no bitmap's or icon's bytes. A value written beside such a one would stand in
    /// a file the form's resource manager reads nothing of.</summary>
    public static bool Misread(string? resx)
    {
        if (resx is null)
        {
            return false;
        }
        try
        {
            return (XDocument.Parse(resx).Root?.Elements("data") ?? []).Any(data => data.Attribute("mimetype")?.Value == TypesBytes
                && data.Attribute("type")?.Value.Split(',')[0] is (BitmapType or IconType) and var type
                && !IsPicture(Convert.FromBase64String(data.Element("value")?.Value ?? string.Empty), icon: type == IconType));
        }
        catch (Exception unread) when (unread is XmlException or FormatException)
        {
            return true;
        }
    }

    /// <summary>The form's resource manager made after the form's container, where the code makes none.</summary>
    private static IEnumerable<DesignerChange> Managing(FormModel model, string cls)
    {
        if (model.Statements.Any(s => s is { Act: DesignerAct.Other, Target: Resources }))
        {
            yield break;
        }
        int container = Enumerable.Range(0, model.Statements.Count).FirstOrDefault(i => model.Statements[i] is { Act: DesignerAct.Create, Target: FormModel.Container }, -1);
        yield return new DesignerChange(DesignerChangeKinds.Insert, container) { Text = model.Code.Statement(Manager(cls)) };
    }

    /// <summary>The form's resource manager as the designer makes it, over its class's resources.</summary>
    internal static DesignerStatement Manager(string cls) => new(DesignerAct.Other, Resources, null, 0)
    {
        Value = new DesignerValue(DesignerValueKinds.New)
        {
            Type = "System.ComponentModel.ComponentResourceManager",
            Arguments = [new DesignerValue(DesignerValueKinds.TypeOf) { Type = cls[(cls.LastIndexOfAny(['.', '+']) + 1)..] }],
        },
    };

    /// <summary>Whether bytes begin as a picture Windows Forms reads: an icon's, or a bitmap's of any of its kinds.</summary>
    private static bool IsPicture(byte[] bytes, bool icon) => icon ? Begins(bytes, Icon) : Bitmaps.Any(b => Begins(bytes, b));

    private static bool Begins(byte[] bytes, byte[] start) => bytes.AsSpan().StartsWith(start);
}
