using System.Globalization;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using ICSharpCode.Decompiler;
using ICSharpCode.Decompiler.CSharp.OutputVisitor;
using ICSharpCode.Decompiler.CSharp.Syntax;
using ICSharpCode.Decompiler.Disassembler;
using ICSharpCode.Decompiler.Documentation;
using ICSharpCode.Decompiler.Metadata;
using ICSharpCode.Decompiler.TypeSystem;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App.IlViewer;

/// <summary>A symbol the low-level C# links: its assembly and module, its token there, its name as written, and its
/// documentation id where the decompiler gave its entity (<c>M:System.Console.WriteLine(System.String)</c>).</summary>
internal sealed record CompiledSymbol(string Assembly, Guid Module, EntityHandle Token, string Name, string? Id = null);

/// <summary>Where a library's symbol is written in the code of it Passenger decompiles: its outermost type by its metadata
/// name, the type the symbol is declared in by its metadata name, the symbol's member name and kind as a documentation id's
/// letter (P, F, M or E; none for the type itself), and the name its declaration is found by.</summary>
internal sealed record LibrarySymbol(string Outermost, string Type, string? Member, string? Kind, string Name, bool EnumMember);

internal static class LowLevelSymbols
{
    public static string Render(SyntaxTree tree, DecompilerSettings settings, int offset, List<TextLink> links)
    {
        using StringWriter writer = new(CultureInfo.InvariantCulture);
        TokenWriter tokens = TokenWriter.InsertRequiredSpaces(new TextTokenWriter(new LinkedOutput(writer, offset, links), settings));
        tree.AcceptVisitor(new CSharpOutputVisitor(tokens, settings.CSharpFormattingOptions));
        return writer.ToString().TrimEnd();
    }

    /// <summary>Where a compiled symbol is written in its own source, where its PDB names one on this machine (asked of the disk
    /// only where it may be, <see cref="FoundPaths.File"/>); else, for a library's, what it is in the library's code
    /// (<see cref="LibrarySymbol"/>). A worker's, as it reads the assembly.</summary>
    public static (FileLink? Source, LibrarySymbol? Library) Definition(CompiledSymbol symbol)
    {
        try
        {
            using PEReader image = new(OpenShared(symbol.Assembly));
            MetadataReader metadata = image.GetMetadataReader();
            if (metadata.GetGuid(metadata.GetModuleDefinition().Mvid) != symbol.Module)
            {
                return (null, null);
            }
            return SourceOf(image, symbol) is { } source ? (source, null) : (null, Declared(metadata, symbol.Token));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException
            or InvalidOperationException or MetadataFileNotSupportedException)
        {
            return (null, null);
        }
    }

    /// <summary>A library's symbol in its code: the type declaring it and its outermost, its member, and the name its declaration
    /// is found by (a constructor's its type's, an accessor's the property or event it is of); null for no such symbol.</summary>
    private static LibrarySymbol? Declared(MetadataReader metadata, EntityHandle token)
    {
        (TypeDefinitionHandle type, string? member, string? kind) = token.Kind switch
        {
            HandleKind.TypeDefinition => ((TypeDefinitionHandle)token, null, null),
            HandleKind.MethodDefinition => (metadata.GetMethodDefinition((MethodDefinitionHandle)token).GetDeclaringType(),
                metadata.GetString(metadata.GetMethodDefinition((MethodDefinitionHandle)token).Name), "M"),
            HandleKind.FieldDefinition => (metadata.GetFieldDefinition((FieldDefinitionHandle)token).GetDeclaringType(),
                metadata.GetString(metadata.GetFieldDefinition((FieldDefinitionHandle)token).Name), "F"),
            HandleKind.PropertyDefinition when metadata.GetPropertyDefinition((PropertyDefinitionHandle)token) is var property
                && (property.GetAccessors().Getter.IsNil ? property.GetAccessors().Setter : property.GetAccessors().Getter) is { IsNil: false } accessor =>
                (metadata.GetMethodDefinition(accessor).GetDeclaringType(), metadata.GetString(property.Name), "P"),
            HandleKind.EventDefinition when metadata.GetEventDefinition((EventDefinitionHandle)token) is var happening
                && happening.GetAccessors().Adder is { IsNil: false } adder =>
                (metadata.GetMethodDefinition(adder).GetDeclaringType(), metadata.GetString(happening.Name), "E"),
            _ => (default, null, null),
        };
        if (type.IsNil)
        {
            return null;
        }
        TypeDefinition declaring = metadata.GetTypeDefinition(type);
        string typeName = metadata.GetString(declaring.Name);
        string shownType = typeName.Split('`')[0];
        string name = member switch
        {
            null or ".ctor" or ".cctor" => shownType,
            _ when kind == "M" && metadata.GetMethodDefinition((MethodDefinitionHandle)token).Attributes.HasFlag(System.Reflection.MethodAttributes.SpecialName)
                && member.IndexOf('_') is > 0 and int accessed && member[..accessed] is "get" or "set" or "add" or "remove" => member[(accessed + 1)..],
            _ => member,
        };
        // A nested type's metadata name is its outermost's, then each type down to it after a '+'.
        TypeDefinition top = declaring;
        List<string> nested = [];
        while (!top.GetDeclaringType().IsNil)
        {
            nested.Insert(0, metadata.GetString(top.Name));
            top = metadata.GetTypeDefinition(top.GetDeclaringType());
        }
        string topName = top.Namespace.IsNil || metadata.GetString(top.Namespace).Length == 0
            ? metadata.GetString(top.Name) : $"{metadata.GetString(top.Namespace)}.{metadata.GetString(top.Name)}";
        return new LibrarySymbol(topName, string.Join('+', [topName, .. nested]), member is ".ctor" or ".cctor" ? null : member,
            member is ".ctor" or ".cctor" ? null : kind, name, kind == "F" && IsEnum(metadata, declaring));
    }

    /// <summary>Whether a type is an enum: one deriving from System.Enum.</summary>
    private static bool IsEnum(MetadataReader metadata, TypeDefinition type) => type.BaseType.Kind == HandleKind.TypeReference
        && metadata.GetTypeReference((TypeReferenceHandle)type.BaseType) is var based
        && metadata.GetString(based.Namespace) == "System" && metadata.GetString(based.Name) == "Enum";

    private static FileLink? SourceOf(PEReader image, CompiledSymbol symbol)
    {
        if (symbol.Token.Kind != HandleKind.MethodDefinition
            || !image.TryOpenAssociatedPortablePdb(symbol.Assembly, path => FoundPaths.File(path) is { } pdb ? OpenShared(pdb) : null,
                out MetadataReaderProvider? provider, out _) || provider is null)
        {
            return null;
        }
        using (provider)
        {
            MetadataReader symbols = provider.GetMetadataReader();
            foreach (SequencePoint point in symbols.GetMethodDebugInformation((MethodDefinitionHandle)symbol.Token).GetSequencePoints())
            {
                if (!point.IsHidden && !point.Document.IsNil)
                {
                    string path = symbols.GetString(symbols.GetDocument(point.Document).Name);
                    if (Path.IsPathFullyQualified(path) && FoundPaths.File(path) is { } file)
                    {
                        return new FileLink(file, new TextPosition(point.StartLine - 1, Math.Max(0, point.StartColumn - 1))) { CompiledLines = true };
                    }
                }
            }
        }
        return null;
    }

    private static FileStream OpenShared(string path) => File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    /// <summary>Records the symbol references emitted by ILSpy at the offsets where they are written.</summary>
    private sealed class LinkedOutput(StringWriter writer, int offset, List<TextLink> links) : ITextOutput
    {
        private readonly PlainTextOutput output = new(writer);

        public string IndentationString { get => output.IndentationString; set => output.IndentationString = value; }
        public void Indent() => output.Indent();
        public void Unindent() => output.Unindent();
        public void Write(char ch) => output.Write(ch);
        public void Write(string text) => output.Write(text);
        public void WriteLine() => output.WriteLine();
        public void MarkFoldStart(string collapsedText, bool defaultCollapsed, bool isDefinition) { }
        public void MarkDefinitionStart() { }
        public void MarkFoldEnd() { }
        public void WriteLocalReference(string text, object reference, bool isDefinition, bool isHoverOnly) => Write(text);
        public void WriteReference(OpCodeInfo opCode, bool omitSuffix) => output.WriteReference(opCode, omitSuffix);

        public void WriteReference(IType type, string text, bool isDefinition) => WriteEntity(type.GetDefinition(), text);

        public void WriteReference(IMember member, string text, bool isDefinition) => WriteEntity(member.MemberDefinition, text);

        public void WriteReference(MetadataFile metadata, Handle handle, string text, string protocol, bool isDefinition)
        {
            Write(text);
            if (handle.Kind is HandleKind.TypeDefinition or HandleKind.MethodDefinition or HandleKind.FieldDefinition
                or HandleKind.PropertyDefinition or HandleKind.EventDefinition)
            {
                Link(metadata, (EntityHandle)handle, text, text);
            }
        }

        private void WriteEntity(IEntity? entity, string text)
        {
            Write(text);
            if (entity is { MetadataToken.IsNil: false, ParentModule.MetadataFile: { } metadata })
            {
                Link(metadata, entity.MetadataToken, entity.Name, text, IdStringProvider.GetIdString(entity));
            }
        }

        private void Link(MetadataFile metadata, EntityHandle token, string name, string text, string? id = null)
        {
            if (text.Length > 0 && Path.IsPathFullyQualified(metadata.FileName))
            {
                Guid mvid = metadata.Metadata.GetGuid(metadata.Metadata.GetModuleDefinition().Mvid);
                links.Add(new TextLink(new TextRange(offset + writer.GetStringBuilder().Length - text.Length, text.Length),
                    new CompiledSymbol(metadata.FileName, mvid, token, name, id)));
            }
        }
    }
}
