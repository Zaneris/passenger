using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Serialization;

namespace Passenger.WindowsForms;

/// <summary>XML and JSON an app has .NET write, their lines ended as the app's (<see cref="LineEnds"/>): each is the call it is marked for, made with a
/// writer or settings that have those ends. Where one also names a file it stands in <see cref="Documents"/>.</summary>
[DebuggerNonUserCode]
public static class XmlLines
{
    [InsteadOf(typeof(XmlWriterSettings), ".ctor")]
    public static XmlWriterSettings NewXmlWriterSettings() => new() { NewLineChars = LineEnds.New };

    [InsteadOf(typeof(XmlWriter), "Create")]
    public static XmlWriter CreateXmlWriter(Stream output) => XmlWriter.Create(output, NewXmlWriterSettings());

    [InsteadOf(typeof(XmlWriter), "Create")]
    public static XmlWriter CreateXmlWriter(TextWriter output) => XmlWriter.Create(output, NewXmlWriterSettings());

    [InsteadOf(typeof(XmlWriter), "Create")]
    public static XmlWriter CreateXmlWriter(StringBuilder output) => XmlWriter.Create(output, NewXmlWriterSettings());

    /// <summary>.NET's own over a writer to the stream. One given no encoding names none in what it writes, which it goes by the writer for.</summary>
    [InsteadOf(typeof(XmlTextWriter), ".ctor")]
    public static XmlTextWriter NewXmlTextWriter(Stream w, Encoding? encoding) => new(LineEnds.Windows(encoding is null ? new Unnamed(w) : new StreamWriter(w, encoding)));

    private sealed class Unnamed(Stream stream) : StreamWriter(stream)
    {
        public override Encoding Encoding => null!;
    }

    /// <summary>Indented XML to a stream, as .NET's own calls that write a whole document make it.</summary>
    private static XmlTextWriter Indented(Stream to)
    {
        XmlTextWriter writer = NewXmlTextWriter(to, null);
        writer.Formatting = Formatting.Indented;
        return writer;
    }

    private static FileStream Made(string path) => new(path, FileMode.Create, FileAccess.Write, FileShare.Read);

    internal static XmlTextWriter NewXmlTextWriter(string path, Encoding? encoding) => NewXmlTextWriter(Made(path), encoding);

    /// <summary>Data's XML as a whole file, as .NET's own calls that take its name write it.</summary>
    internal static void WriteFile(string path, Action<XmlWriter> write)
    {
        using XmlTextWriter to = Indented(Made(path));
        to.WriteStartDocument(standalone: true);
        write(to);
        to.WriteEndDocument();
    }

    [InsteadOf(typeof(XmlDocument), "Save", IsVirtual = true)]
    public static void Save(XmlDocument on, Stream outStream)
    {
        // A kind of document of its own may save itself its own way, and one that is empty is .NET's to refuse.
        if (on.GetType() != typeof(XmlDocument) || on.DocumentElement is null)
        {
            on.Save(outStream);
            return;
        }
        Encoding? encoding = on.FirstChild is XmlDeclaration { Encoding: { Length: > 0 } named } ? Encoding.GetEncoding(named) : null;
        Unprefixed to = new(LineEnds.Windows(encoding is null ? new Unnamed(outStream) : new StreamWriter(outStream, encoding))) { Formatting = on.PreserveWhitespace ? Formatting.None : Formatting.Indented };
        on.WriteTo(to);
        to.Flush();
    }

    internal static void Save(XmlDocument on, string path)
    {
        if (on.GetType() != typeof(XmlDocument) || on.DocumentElement is null)
        {
            on.Save(path);
            return;
        }
        using FileStream to = Made(path);
        Save(on, to);
    }

    /// <summary>Writes a prefix only for a name that is in a namespace, as a document's nodes may have one without.</summary>
    private sealed class Unprefixed(TextWriter to) : XmlTextWriter(to)
    {
        public override void WriteStartElement(string? prefix, string localName, string? ns) => base.WriteStartElement(Prefix(prefix, ns), localName, ns);

        public override void WriteStartAttribute(string? prefix, string localName, string? ns) => base.WriteStartAttribute(Prefix(prefix, ns), localName, ns);

        private static string? Prefix(string? prefix, string? ns) => string.IsNullOrEmpty(ns) && !string.IsNullOrEmpty(prefix) ? string.Empty : prefix;
    }

    [InsteadOf(typeof(XDocument), "Save")]
    public static void Save(XDocument on, Stream stream) => Save(on, stream, OptionsOf(on));

    [InsteadOf(typeof(XDocument), "Save")]
    public static void Save(XDocument on, Stream stream, SaveOptions options)
    {
        using XmlWriter to = XmlWriter.Create(stream, SettingsOf(on, options));
        on.Save(to);
    }

    [InsteadOf(typeof(XDocument), "Save")]
    public static void Save(XDocument on, TextWriter textWriter) => Save(on, textWriter, OptionsOf(on));

    [InsteadOf(typeof(XDocument), "Save")]
    public static void Save(XDocument on, TextWriter textWriter, SaveOptions options)
    {
        using XmlWriter to = XmlWriter.Create(textWriter, SettingsOf(on, options));
        on.Save(to);
    }

    [InsteadOf(typeof(XElement), "Save")]
    public static void Save(XElement on, Stream stream) => Save(on, stream, OptionsOf(on));

    [InsteadOf(typeof(XElement), "Save")]
    public static void Save(XElement on, Stream stream, SaveOptions options)
    {
        using XmlWriter to = XmlWriter.Create(stream, SettingsOf(on, options));
        on.Save(to);
    }

    [InsteadOf(typeof(XElement), "Save")]
    public static void Save(XElement on, TextWriter textWriter) => Save(on, textWriter, OptionsOf(on));

    [InsteadOf(typeof(XElement), "Save")]
    public static void Save(XElement on, TextWriter textWriter, SaveOptions options)
    {
        using XmlWriter to = XmlWriter.Create(textWriter, SettingsOf(on, options));
        on.Save(to);
    }

    internal static void Save(XDocument on, string path, SaveOptions? options)
    {
        using XmlWriter to = XmlWriter.Create(path, SettingsOf(on, options ?? OptionsOf(on)));
        on.Save(to);
    }

    internal static void Save(XElement on, string path, SaveOptions? options)
    {
        using XmlWriter to = XmlWriter.Create(path, SettingsOf(on, options ?? OptionsOf(on)));
        on.Save(to);
    }

    /// <summary>How an app has said a document of its own is written where the call does not: by a note on it or on what it is in.</summary>
    private static SaveOptions OptionsOf(XObject on)
    {
        for (XObject? each = on; each is not null; each = (XObject?)each.Parent ?? (each is XDocument ? null : each.Document))
        {
            if (each.Annotation(typeof(SaveOptions)) is SaveOptions said)
            {
                return said;
            }
        }
        return SaveOptions.None;
    }

    private static XmlWriterSettings SettingsOf(XObject on, SaveOptions options)
    {
        XmlWriterSettings settings = NewXmlWriterSettings();
        settings.Indent = !options.HasFlag(SaveOptions.DisableFormatting);
        settings.NamespaceHandling = options.HasFlag(SaveOptions.OmitDuplicateNamespaces) ? NamespaceHandling.OmitDuplicates : NamespaceHandling.Default;
        if (on is XDocument { Declaration.Encoding: { Length: > 0 } named })
        {
            try
            {
                settings.Encoding = Encoding.GetEncoding(named);
            }
            catch (ArgumentException)
            {
                // One .NET does not know is written in its own.
            }
        }
        return settings;
    }

    private static XmlWriterSettings SerializerSettings()
    {
        XmlWriterSettings settings = NewXmlWriterSettings();
        (settings.Encoding, settings.Indent) = (new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), true);
        return settings;
    }

    [InsteadOf(typeof(XmlSerializer), "Serialize")]
    public static void Serialize(XmlSerializer on, TextWriter textWriter, object? o) => on.Serialize(XmlWriter.Create(textWriter, SerializerSettings()), o);

    [InsteadOf(typeof(XmlSerializer), "Serialize")]
    public static void Serialize(XmlSerializer on, TextWriter textWriter, object? o, XmlSerializerNamespaces? namespaces) => on.Serialize(XmlWriter.Create(textWriter, SerializerSettings()), o, namespaces);

    [InsteadOf(typeof(XmlSerializer), "Serialize")]
    public static void Serialize(XmlSerializer on, Stream stream, object? o) => on.Serialize(XmlWriter.Create(stream, SerializerSettings()), o);

    [InsteadOf(typeof(XmlSerializer), "Serialize")]
    public static void Serialize(XmlSerializer on, Stream stream, object? o, XmlSerializerNamespaces? namespaces) => on.Serialize(XmlWriter.Create(stream, SerializerSettings()), o, namespaces);

    [InsteadOf(typeof(DataSet), "GetXml")]
    public static string GetXml(DataSet on)
    {
        StringWriter text = LineEnds.NewStringWriter(CultureInfo.InvariantCulture);
        on.WriteXml(text);
        return text.ToString();
    }

    [InsteadOf(typeof(DataSet), "GetXmlSchema")]
    public static string GetXmlSchema(DataSet on)
    {
        StringWriter text = LineEnds.NewStringWriter(CultureInfo.InvariantCulture);
        on.WriteXmlSchema(text);
        return text.ToString();
    }

    [InsteadOf(typeof(DataSet), "WriteXml")]
    public static void WriteXml(DataSet on, Stream? stream) => on.WriteXml(stream is null ? null : Indented(stream));

    [InsteadOf(typeof(DataSet), "WriteXml")]
    public static void WriteXml(DataSet on, Stream? stream, XmlWriteMode mode) => on.WriteXml(stream is null ? null : Indented(stream), mode);

    [InsteadOf(typeof(DataTable), "WriteXml")]
    public static void WriteXml(DataTable on, Stream? stream) => on.WriteXml(stream is null ? null : Indented(stream));

    [InsteadOf(typeof(DataTable), "WriteXml")]
    public static void WriteXml(DataTable on, Stream? stream, XmlWriteMode mode) => on.WriteXml(stream is null ? null : Indented(stream), mode);

    [InsteadOf(typeof(JsonSerializerOptions), ".ctor")]
    public static JsonSerializerOptions NewJsonSerializerOptions() => new() { NewLine = LineEnds.New };

    [InsteadOf(typeof(JsonSerializerOptions), ".ctor")]
    public static JsonSerializerOptions NewJsonSerializerOptions(JsonSerializerDefaults defaults) => new(defaults) { NewLine = LineEnds.New };
}
