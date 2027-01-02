using System.Data;
using System.Diagnostics;
using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Xml.XPath;
using System.Xml.Xsl;

namespace Passenger.WindowsForms;

/// <summary>What reads or writes a file it is given by a path, which an app wrote for Windows: each is the call it is marked for, asked of where the path is here (<see cref="Here"/>).</summary>
[DebuggerNonUserCode]
public static class Documents
{
    [InsteadOf(typeof(XmlDocument), "Load", IsVirtual = true)]
    public static void Load(XmlDocument on, string filename) => on.Load(Here.At(filename));

    [InsteadOf(typeof(XmlDocument), "Save", IsVirtual = true)]
    public static void Save(XmlDocument on, string filename) => XmlLines.Save(on, Here.Into(filename));

    [InsteadOf(typeof(XmlReader), "Create")]
    public static XmlReader CreateXmlReader(string inputUri) => XmlReader.Create(Here.AtUri(inputUri));

    [InsteadOf(typeof(XmlReader), "Create")]
    public static XmlReader CreateXmlReader(string inputUri, XmlReaderSettings? settings) => XmlReader.Create(Here.AtUri(inputUri), settings);

    [InsteadOf(typeof(XmlReader), "Create")]
    public static XmlReader CreateXmlReader(string inputUri, XmlReaderSettings? settings, XmlParserContext? inputContext) => XmlReader.Create(Here.AtUri(inputUri), settings, inputContext);

    [InsteadOf(typeof(XmlWriter), "Create")]
    public static XmlWriter CreateXmlWriter(string outputFileName) => XmlWriter.Create(Here.Into(outputFileName), XmlLines.NewXmlWriterSettings());

    [InsteadOf(typeof(XmlWriter), "Create")]
    public static XmlWriter CreateXmlWriter(string outputFileName, XmlWriterSettings? settings) => XmlWriter.Create(Here.Into(outputFileName), settings);

    [InsteadOf(typeof(XmlTextReader), ".ctor")]
    public static XmlTextReader NewXmlTextReader(string url) => new(Here.AtUri(url));

    [InsteadOf(typeof(XmlTextReader), ".ctor")]
    public static XmlTextReader NewXmlTextReader(string url, Stream input) => new(Here.AtUri(url), input);

    [InsteadOf(typeof(XmlTextReader), ".ctor")]
    public static XmlTextReader NewXmlTextReader(string url, Stream input, XmlNameTable nt) => new(Here.AtUri(url), input, nt);

    [InsteadOf(typeof(XmlTextReader), ".ctor")]
    public static XmlTextReader NewXmlTextReader(string url, TextReader input) => new(Here.AtUri(url), input);

    [InsteadOf(typeof(XmlTextReader), ".ctor")]
    public static XmlTextReader NewXmlTextReader(string url, TextReader input, XmlNameTable nt) => new(Here.AtUri(url), input, nt);

    [InsteadOf(typeof(XmlTextReader), ".ctor")]
    public static XmlTextReader NewXmlTextReader(string url, XmlNameTable nt) => new(Here.AtUri(url), nt);

    [InsteadOf(typeof(XmlTextWriter), ".ctor")]
    public static XmlTextWriter NewXmlTextWriter(string filename, Encoding? encoding) => XmlLines.NewXmlTextWriter(Here.Into(filename), encoding);

    [InsteadOf(typeof(XPathDocument), ".ctor")]
    public static XPathDocument NewXPathDocument(string uri) => new(Here.AtUri(uri));

    [InsteadOf(typeof(XPathDocument), ".ctor")]
    public static XPathDocument NewXPathDocument(string uri, XmlSpace space) => new(Here.AtUri(uri), space);

    [InsteadOf(typeof(XslCompiledTransform), "Load")]
    public static void LoadXslCompiledTransform(XslCompiledTransform on, string stylesheetUri) => on.Load(Here.AtUri(stylesheetUri));

    [InsteadOf(typeof(XslCompiledTransform), "Load")]
    public static void LoadXslCompiledTransform(XslCompiledTransform on, string stylesheetUri, XsltSettings? settings, XmlResolver? stylesheetResolver) => on.Load(Here.AtUri(stylesheetUri), settings, stylesheetResolver);

    [InsteadOf(typeof(XslCompiledTransform), "Transform")]
    public static void Transform(XslCompiledTransform on, string inputUri, string resultsFile) => on.Transform(Here.AtUri(inputUri), Here.Into(resultsFile));

    [InsteadOf(typeof(XslCompiledTransform), "Transform")]
    public static void Transform(XslCompiledTransform on, string inputUri, XmlWriter results) => on.Transform(Here.AtUri(inputUri), results);

    [InsteadOf(typeof(XslCompiledTransform), "Transform")]
    public static void Transform(XslCompiledTransform on, string inputUri, XsltArgumentList? arguments, Stream results) => on.Transform(Here.AtUri(inputUri), arguments, results);

    [InsteadOf(typeof(XslCompiledTransform), "Transform")]
    public static void Transform(XslCompiledTransform on, string inputUri, XsltArgumentList? arguments, TextWriter results) => on.Transform(Here.AtUri(inputUri), arguments, results);

    [InsteadOf(typeof(XslCompiledTransform), "Transform")]
    public static void Transform(XslCompiledTransform on, string inputUri, XsltArgumentList? arguments, XmlWriter results) => on.Transform(Here.AtUri(inputUri), arguments, results);

    [InsteadOf(typeof(XDocument), "Load")]
    public static XDocument LoadXDocument(string uri) => XDocument.Load(Here.AtUri(uri));

    [InsteadOf(typeof(XDocument), "Load")]
    public static XDocument LoadXDocument(string uri, LoadOptions options) => XDocument.Load(Here.AtUri(uri), options);

    [InsteadOf(typeof(XDocument), "Save")]
    public static void Save(XDocument on, string fileName) => XmlLines.Save(on, Here.Into(fileName), null);

    [InsteadOf(typeof(XDocument), "Save")]
    public static void Save(XDocument on, string fileName, SaveOptions options) => XmlLines.Save(on, Here.Into(fileName), options);

    [InsteadOf(typeof(XElement), "Load")]
    public static XElement LoadXElement(string uri) => XElement.Load(Here.AtUri(uri));

    [InsteadOf(typeof(XElement), "Load")]
    public static XElement LoadXElement(string uri, LoadOptions options) => XElement.Load(Here.AtUri(uri), options);

    [InsteadOf(typeof(XElement), "Save")]
    public static void Save(XElement on, string fileName) => XmlLines.Save(on, Here.Into(fileName), null);

    [InsteadOf(typeof(XElement), "Save")]
    public static void Save(XElement on, string fileName, SaveOptions options) => XmlLines.Save(on, Here.Into(fileName), options);

    [InsteadOf(typeof(DataSet), "InferXmlSchema")]
    public static void InferXmlSchema(DataSet on, string fileName, string[]? nsArray) => on.InferXmlSchema(Here.At(fileName), nsArray);

    [InsteadOf(typeof(DataSet), "ReadXml")]
    public static XmlReadMode ReadXml(DataSet on, string fileName) => on.ReadXml(Here.At(fileName));

    [InsteadOf(typeof(DataSet), "ReadXml")]
    public static XmlReadMode ReadXml(DataSet on, string fileName, XmlReadMode mode) => on.ReadXml(Here.At(fileName), mode);

    [InsteadOf(typeof(DataSet), "ReadXmlSchema")]
    public static void ReadXmlSchema(DataSet on, string fileName) => on.ReadXmlSchema(Here.At(fileName));

    [InsteadOf(typeof(DataSet), "WriteXml")]
    public static void WriteXml(DataSet on, string fileName) => XmlLines.WriteFile(Here.Into(fileName), on.WriteXml);

    [InsteadOf(typeof(DataSet), "WriteXml")]
    public static void WriteXml(DataSet on, string fileName, XmlWriteMode mode) => XmlLines.WriteFile(Here.Into(fileName), to => on.WriteXml(to, mode));

    [InsteadOf(typeof(DataSet), "WriteXmlSchema")]
    public static void WriteXmlSchema(DataSet on, string fileName) => XmlLines.WriteFile(Here.Into(fileName), on.WriteXmlSchema);

    [InsteadOf(typeof(DataSet), "WriteXmlSchema")]
    public static void WriteXmlSchema(DataSet on, string fileName, Converter<Type, string> multipleTargetConverter) => XmlLines.WriteFile(Here.Into(fileName), to => on.WriteXmlSchema(to, multipleTargetConverter));

    [InsteadOf(typeof(DataTable), "ReadXml")]
    public static XmlReadMode ReadXml(DataTable on, string fileName) => on.ReadXml(Here.At(fileName));

    [InsteadOf(typeof(DataTable), "ReadXmlSchema")]
    public static void ReadXmlSchema(DataTable on, string fileName) => on.ReadXmlSchema(Here.At(fileName));

    [InsteadOf(typeof(DataTable), "WriteXml")]
    public static void WriteXml(DataTable on, string fileName) => XmlLines.WriteFile(Here.Into(fileName), on.WriteXml);

    [InsteadOf(typeof(DataTable), "WriteXml")]
    public static void WriteXml(DataTable on, string fileName, bool writeHierarchy) => XmlLines.WriteFile(Here.Into(fileName), to => on.WriteXml(to, writeHierarchy));

    [InsteadOf(typeof(DataTable), "WriteXml")]
    public static void WriteXml(DataTable on, string fileName, XmlWriteMode mode) => XmlLines.WriteFile(Here.Into(fileName), to => on.WriteXml(to, mode));

    [InsteadOf(typeof(DataTable), "WriteXml")]
    public static void WriteXml(DataTable on, string fileName, XmlWriteMode mode, bool writeHierarchy) => XmlLines.WriteFile(Here.Into(fileName), to => on.WriteXml(to, mode, writeHierarchy));

    [InsteadOf(typeof(DataTable), "WriteXmlSchema")]
    public static void WriteXmlSchema(DataTable on, string fileName) => XmlLines.WriteFile(Here.Into(fileName), on.WriteXmlSchema);

    [InsteadOf(typeof(DataTable), "WriteXmlSchema")]
    public static void WriteXmlSchema(DataTable on, string fileName, bool writeHierarchy) => XmlLines.WriteFile(Here.Into(fileName), to => on.WriteXmlSchema(to, writeHierarchy));

    [InsteadOf(typeof(Assembly), "LoadFile")]
    public static Assembly LoadFile(string path) => Assembly.LoadFile(Here.At(path));

    [InsteadOf(typeof(Assembly), "LoadFrom")]
    public static Assembly LoadFromAssembly(string assemblyFile) => Assembly.LoadFrom(Here.At(assemblyFile));

    [InsteadOf(typeof(Assembly), "UnsafeLoadFrom")]
    public static Assembly UnsafeLoadFrom(string assemblyFile) => Assembly.UnsafeLoadFrom(Here.At(assemblyFile));

    [InsteadOf(typeof(AssemblyName), "GetAssemblyName")]
    public static AssemblyName GetAssemblyNameAssemblyName(string assemblyFile) => AssemblyName.GetAssemblyName(Here.At(assemblyFile));

    [InsteadOf(typeof(AssemblyLoadContext), "GetAssemblyName")]
    public static AssemblyName GetAssemblyNameAssemblyLoadContext(string assemblyPath) => AssemblyLoadContext.GetAssemblyName(Here.At(assemblyPath));

    [InsteadOf(typeof(AssemblyLoadContext), "LoadFromAssemblyPath")]
    public static Assembly LoadFromAssemblyPath(AssemblyLoadContext on, string assemblyPath) => on.LoadFromAssemblyPath(Here.At(assemblyPath));

    [InsteadOf(typeof(AssemblyLoadContext), "LoadFromNativeImagePath")]
    public static Assembly LoadFromNativeImagePath(AssemblyLoadContext on, string nativeImagePath, string? assemblyPath) => on.LoadFromNativeImagePath(Here.At(nativeImagePath), Here.At(assemblyPath));

    [InsteadOf(typeof(FileVersionInfo), "GetVersionInfo")]
    public static FileVersionInfo GetVersionInfo(string fileName) => FileVersionInfo.GetVersionInfo(Here.At(fileName));

    [InsteadOf(typeof(Attachment), ".ctor")]
    public static Attachment NewAttachment(string fileName) => new(Here.At(fileName));

    [InsteadOf(typeof(Attachment), ".ctor")]
    public static Attachment NewAttachment(string fileName, ContentType contentType) => new(Here.At(fileName), contentType);

    [InsteadOf(typeof(Attachment), ".ctor")]
    public static Attachment NewAttachment(string fileName, string? mediaType) => new(Here.At(fileName), mediaType);

    [InsteadOf(typeof(WebClient), "DownloadFile")]
    public static void DownloadFile(WebClient on, string address, string fileName) => on.DownloadFile(address, Here.Into(fileName));

    [InsteadOf(typeof(WebClient), "DownloadFile")]
    public static void DownloadFile(WebClient on, Uri address, string fileName) => on.DownloadFile(address, Here.Into(fileName));

    [InsteadOf(typeof(WebClient), "DownloadFileAsync")]
    public static void DownloadFileAsync(WebClient on, Uri address, string fileName) => on.DownloadFileAsync(address, Here.Into(fileName));

    [InsteadOf(typeof(WebClient), "DownloadFileAsync")]
    public static void DownloadFileAsync(WebClient on, Uri address, string fileName, object? userToken) => on.DownloadFileAsync(address, Here.Into(fileName), userToken);

    [InsteadOf(typeof(WebClient), "DownloadFileTaskAsync")]
    public static Task DownloadFileTaskAsync(WebClient on, string address, string fileName) => on.DownloadFileTaskAsync(address, Here.Into(fileName));

    [InsteadOf(typeof(WebClient), "DownloadFileTaskAsync")]
    public static Task DownloadFileTaskAsync(WebClient on, Uri address, string fileName) => on.DownloadFileTaskAsync(address, Here.Into(fileName));

    [InsteadOf(typeof(WebClient), "UploadFile")]
    public static byte[] UploadFile(WebClient on, string address, string fileName) => on.UploadFile(address, Here.At(fileName));

    [InsteadOf(typeof(WebClient), "UploadFile")]
    public static byte[] UploadFile(WebClient on, string address, string? method, string fileName) => on.UploadFile(address, method, Here.At(fileName));

    [InsteadOf(typeof(WebClient), "UploadFile")]
    public static byte[] UploadFile(WebClient on, Uri address, string fileName) => on.UploadFile(address, Here.At(fileName));

    [InsteadOf(typeof(WebClient), "UploadFile")]
    public static byte[] UploadFile(WebClient on, Uri address, string? method, string fileName) => on.UploadFile(address, method, Here.At(fileName));

    [InsteadOf(typeof(WebClient), "UploadFileAsync")]
    public static void UploadFileAsync(WebClient on, Uri address, string fileName) => on.UploadFileAsync(address, Here.At(fileName));

    [InsteadOf(typeof(WebClient), "UploadFileAsync")]
    public static void UploadFileAsync(WebClient on, Uri address, string? method, string fileName) => on.UploadFileAsync(address, method, Here.At(fileName));

    [InsteadOf(typeof(WebClient), "UploadFileAsync")]
    public static void UploadFileAsync(WebClient on, Uri address, string? method, string fileName, object? userToken) => on.UploadFileAsync(address, method, Here.At(fileName), userToken);

    [InsteadOf(typeof(WebClient), "UploadFileTaskAsync")]
    public static Task<byte[]> UploadFileTaskAsync(WebClient on, string address, string fileName) => on.UploadFileTaskAsync(address, Here.At(fileName));

    [InsteadOf(typeof(WebClient), "UploadFileTaskAsync")]
    public static Task<byte[]> UploadFileTaskAsync(WebClient on, string address, string? method, string fileName) => on.UploadFileTaskAsync(address, method, Here.At(fileName));

    [InsteadOf(typeof(WebClient), "UploadFileTaskAsync")]
    public static Task<byte[]> UploadFileTaskAsync(WebClient on, Uri address, string fileName) => on.UploadFileTaskAsync(address, Here.At(fileName));

    [InsteadOf(typeof(WebClient), "UploadFileTaskAsync")]
    public static Task<byte[]> UploadFileTaskAsync(WebClient on, Uri address, string? method, string fileName) => on.UploadFileTaskAsync(address, method, Here.At(fileName));

    [InsteadOf(typeof(X509CertificateLoader), "LoadCertificateFromFile")]
    public static X509Certificate2 LoadCertificateFromFile(string path) => X509CertificateLoader.LoadCertificateFromFile(Here.At(path));

    [InsteadOf(typeof(X509CertificateLoader), "LoadPkcs12CollectionFromFile")]
    public static X509Certificate2Collection LoadPkcs12CollectionFromFile(string path, ReadOnlySpan<char> password, X509KeyStorageFlags keyStorageFlags, Pkcs12LoaderLimits? loaderLimits) => X509CertificateLoader.LoadPkcs12CollectionFromFile(Here.At(path), password, keyStorageFlags, loaderLimits);

    [InsteadOf(typeof(X509CertificateLoader), "LoadPkcs12CollectionFromFile")]
    public static X509Certificate2Collection LoadPkcs12CollectionFromFile(string path, string? password, X509KeyStorageFlags keyStorageFlags, Pkcs12LoaderLimits? loaderLimits) => X509CertificateLoader.LoadPkcs12CollectionFromFile(Here.At(path), password, keyStorageFlags, loaderLimits);

    [InsteadOf(typeof(X509CertificateLoader), "LoadPkcs12FromFile")]
    public static X509Certificate2 LoadPkcs12FromFile(string path, ReadOnlySpan<char> password, X509KeyStorageFlags keyStorageFlags, Pkcs12LoaderLimits? loaderLimits) => X509CertificateLoader.LoadPkcs12FromFile(Here.At(path), password, keyStorageFlags, loaderLimits);

    [InsteadOf(typeof(X509CertificateLoader), "LoadPkcs12FromFile")]
    public static X509Certificate2 LoadPkcs12FromFile(string path, string? password, X509KeyStorageFlags keyStorageFlags, Pkcs12LoaderLimits? loaderLimits) => X509CertificateLoader.LoadPkcs12FromFile(Here.At(path), password, keyStorageFlags, loaderLimits);
}
