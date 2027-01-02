using System.Buffers.Binary;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Passenger.WindowsForms.Build;

/// <summary>An assembly of an app's changed so that it runs off Windows too. A call is five bytes, the last four the number of what
/// it calls: one that a helper stands in for is given the helper's number, added to the assembly's names. Where asked, the app
/// starts at a method added to it, which hands its own Main to Passenger.WindowsForms.dll. All else is what the compiler wrote,
/// where it wrote it, so its symbols match and a breakpoint stops where its line is.</summary>
public sealed class AppEdit
{
    private const string Runner = Helpers.Assembly + ".App", Run = "Run", SingleApartment = "System.STAThreadAttribute";
    private const int TinyHeader = 1, FatHeader = 12;
    private const byte ValueType = 0x11, Int32 = 0x08, String = 0x0E, Array = 0x1D;

    private readonly PEReader file;
    private readonly MetadataReader metadata;
    private readonly Image image;
    private readonly GrownMetadata grown;
    private readonly Helpers helpers;
    private readonly BuiltWith? builtWith;
    private readonly Dictionary<string, int> types = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> assemblies = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> named = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> made = new(StringComparer.Ordinal);
    private readonly SortedSet<string> through = new(StringComparer.Ordinal);

    private AppEdit(byte[] bytes, PEReader file, Helpers helpers, BuiltWith? builtWith)
    {
        (this.file, this.helpers, metadata) = (file, helpers, file.GetMetadataReader());
        // A library may be compiled for an older .NET than its app's, whose versions are not its own.
        this.builtWith = Basis() is var (_, home) && metadata.GetAssemblyReference(home) is var own && own.Version == builtWith?.VersionOf(metadata.GetString(own.Name)) ? builtWith : null;
        image = new Image(bytes, file.PEHeaders);
        grown = new GrownMetadata(file.GetMetadata().GetContent().ToArray(), metadata);
        foreach (AssemblyReferenceHandle each in metadata.AssemblyReferences)
        {
            assemblies.TryAdd(metadata.GetString(metadata.GetAssemblyReference(each).Name), MetadataTokens.GetRowNumber(each));
        }
        foreach (TypeReferenceHandle each in metadata.TypeReferences)
        {
            types.TryAdd(Names.Reference(metadata, each), MetadataTokens.GetRowNumber(each));
        }
    }

    /// <summary>What an assembly has that needs changing: the calls helpers stand in for, and how often each is made.</summary>
    public static IReadOnlyDictionary<string, int> CallsOf(string path, string helpers)
    {
        using PEReader file = new(File.OpenRead(path));
        using Helpers known = Helpers.Of(helpers);
        SortedDictionary<string, int> found = new(StringComparer.Ordinal);
        if (file.HasMetadata)
        {
            Each(file, file.GetMetadataReader(), known, (_, _, _, member, _) => found[Shown(member)] = found.GetValueOrDefault(Shown(member)) + 1);
            foreach ((_, _, TypeDefinitionHandle type) in MadeOfCom(file, file.GetMetadataReader()))
            {
                string shown = Shown(file.GetMetadataReader(), type);
                found[shown] = found.GetValueOrDefault(shown) + 1;
            }
        }
        return found;
    }

    /// <summary>Why an assembly is not to be changed at all; null for one that may be.</summary>
    public static string? WhyNot(string path)
    {
        using PEReader file = new(File.OpenRead(path));
        CorHeader? header = file.PEHeaders.CorHeader;
        if (header is null || !file.HasMetadata)
        {
            return "it is not .NET's";
        }
        MetadataReader metadata = file.GetMetadataReader();
        return (header.Flags & CorFlags.StrongNameSigned) != 0 || header.StrongNameSignatureDirectory.Size != 0 || (metadata.IsAssembly && !metadata.GetAssemblyDefinition().PublicKey.IsNil) ? "it is signed with a strong name, which a change would break"
            : (header.Flags & CorFlags.ILOnly) == 0 || (header.Flags & CorFlags.NativeEntryPoint) != 0 || header.VtableFixupsDirectory.Size != 0 ? "it holds native code of its own"
            : header.ManagedNativeHeaderDirectory.Size != 0 ? "it is compiled ahead of time already"
            : file.PEHeaders.PEHeader!.CertificateTableDirectory.Size != 0 ? "it is signed, which a change would break" : null;
    }

    /// <summary>Whether an assembly was changed so already.</summary>
    public static bool IsEdited(string path)
    {
        using PEReader file = new(File.OpenRead(path));
        return file.HasMetadata && file.GetMetadataReader() is var metadata && Helpers.AreIn(metadata);
    }

    /// <summary>The functions of Windows' an assembly imports by a name that only .NET on Windows completes, as they are answered elsewhere.</summary>
    /// <param name="answers">Passenger.Win32's assembly, which has an entry for each function answered.</param>
    internal static IReadOnlyList<Imports.Import> ImportsOf(string path, string? answers)
    {
        using PEReader file = new(File.OpenRead(path));
        return answers is null || !file.HasMetadata ? [] : [.. Imports.In(file.GetMetadataReader(), new Answered(File.ReadAllBytes(answers)))];
    }

    /// <summary>Changes an assembly, written whole to where it goes; what was done, null where it needs nothing and is not written.
    /// With <paramref name="names"/> it is given the name of every helper, used or not, as code edited while it runs may use any: of those for some apps alone, the
    /// ones whose types it has a reference to. What it names of .NET's is of the version the app is <paramref name="builtWith"/>.</summary>
    public static string? Make(string path, string into, string helpers, bool starts, bool names = false, string? answers = null, BuiltWith? builtWith = null)
    {
        byte[] bytes = File.ReadAllBytes(path);
        using PEReader file = new(new MemoryStream(bytes.ToArray()));
        using Helpers known = Helpers.Of(helpers);
        AppEdit edit = new(bytes, file, known, builtWith);
        edit.SwapCalls();
        edit.SwapNews();
        edit.SwapMark();
        IReadOnlyList<Imports.Import> imports = ImportsOf(path, answers);
        edit.NameWhole(imports);
        int? entry = starts ? edit.AddStart() : null;
        if (edit.made.Count == 0 && imports.Count == 0 && entry is null && !names)
        {
            return null;
        }
        foreach (Helpers.Helper helper in names ? known.InsteadOf.Values : [])
        {
            if (helper.In == known.First || NamedIn(helper).All(edit.assemblies.ContainsKey))
            {
                edit.NameOf(helper);
            }
        }
        byte[] metadata = edit.grown.ToArray();
        edit.image.Point(edit.image.Add(metadata), metadata.Length, entry);
        byte[] changed = edit.image.ToArray();
        edit.Check(changed, entry);
        string written = $"{into}.{Guid.NewGuid():N}.tmp";
        File.WriteAllBytes(written, changed);
        File.Move(written, into, overwrite: true);
        return string.Join("; ", new[] { entry is null ? null : "its Main runs beside its windows", edit.made.Count == 0 ? null : $"through {string.Join(" and ", edit.through.Select(each => each + ".dll"))} go {Told(edit.made)}", names ? "calls typed while it runs can go there too" : null,
            imports.All(each => each.Name == each.Was) ? null : $"by their whole names it calls {string.Join(", ", imports.Where(each => each.Name != each.Was).Select(each => each.Name).Distinct(StringComparer.Ordinal))}",
            imports.All(each => each.Left is null) ? null : $"left as written, so not found there: {string.Join(", ", imports.Select(each => each.Left).OfType<string>().Distinct(StringComparer.Ordinal))}" }.Where(each => each is not null));
    }

    /// <summary>Calls and how often each is made, as a person reads them.</summary>
    public static string Told(IEnumerable<KeyValuePair<string, int>> calls) => string.Join(", ", calls.Select(each => each.Value == 1 ? each.Key : $"{each.Key} ({each.Value} times)"));

    /// <summary>A member as a person names it: Thread.SetApartmentState.</summary>
    internal static string Shown(string member)
    {
        string named = member[..member.IndexOf('(', StringComparison.Ordinal)];
        (string type, string name) = (named[..named.LastIndexOf('.')], named[(named.LastIndexOf('.') + 1)..]);
        return type.EndsWith('.') ? $"new {type[(type.TrimEnd('.').LastIndexOf('.') + 1)..^1]}" : $"{type[(type.LastIndexOf('.') + 1)..]}.{name}";
    }

    /// <summary>Each use an assembly's own code makes of a member a helper stands in for: the method it is in, where in that, by which
    /// instruction, the member, and the helper.</summary>
    private static void Each(PEReader file, MetadataReader metadata, Helpers helpers, Action<int, int, OpCode, string, Helpers.Helper> found)
    {
        Dictionary<int, (string Member, Helpers.Helper Helper, bool IsStatic)> wanted = [];
        foreach (MemberReferenceHandle handle in metadata.MemberReferences)
        {
            if (Members.Of(metadata, handle) is { } member && helpers.InsteadOf.TryGetValue(member, out Helpers.Helper? helper))
            {
                wanted[MetadataTokens.GetToken(handle)] = (member, helper, !metadata.GetMemberReference(handle).DecodeMethodSignature(new Names(), null).Header.IsInstance);
            }
        }
        foreach (MethodDefinition method in wanted.Count == 0 ? [] : metadata.MethodDefinitions.Select(metadata.GetMethodDefinition).Where(method => method.RelativeVirtualAddress != 0 && (method.ImplAttributes & MethodImplAttributes.CodeTypeMask) == MethodImplAttributes.IL))
        {
            byte[] code = file.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!;
            foreach ((int at, OpCode does, int token, Helpers.Helper helper) in Swaps.In(code, token => wanted.TryGetValue(token, out (string, Helpers.Helper Helper, bool IsStatic) use) ? (use.Helper, use.IsStatic) : null))
            {
                found(method.RelativeVirtualAddress, at, does, wanted[token].Member, helper);
            }
        }
    }

    /// <summary>Where an assembly's own code makes an object of a class it declares as one of COM's ([ComImport]): the method, where in that, and the class.</summary>
    private static IEnumerable<(int Body, int At, TypeDefinitionHandle Class)> MadeOfCom(PEReader file, MetadataReader metadata)
    {
        Dictionary<int, TypeDefinitionHandle> makers = metadata.TypeDefinitions.Where(each => (metadata.GetTypeDefinition(each).Attributes & (TypeAttributes.Import | TypeAttributes.Interface)) == TypeAttributes.Import)
            .SelectMany(each => metadata.GetTypeDefinition(each).GetMethods().Where(method => metadata.StringComparer.Equals(metadata.GetMethodDefinition(method).Name, ConstructorInfo.ConstructorName)).Select(method => (Token: MetadataTokens.GetToken(method), Class: each)))
            .ToDictionary(each => each.Token, each => each.Class);
        foreach (int body in makers.Count == 0 ? [] : metadata.MethodDefinitions.Select(metadata.GetMethodDefinition).Where(method => method.RelativeVirtualAddress != 0 && (method.ImplAttributes & MethodImplAttributes.CodeTypeMask) == MethodImplAttributes.IL).Select(method => method.RelativeVirtualAddress))
        {
            byte[] code = file.GetMethodBody(body).GetILBytes()!;
            foreach ((int at, OpCode does) in Instructions.Of(code))
            {
                if (does == OpCodes.Newobj && makers.TryGetValue(BinaryPrimitives.ReadInt32LittleEndian(code.AsSpan(at + does.Size)), out TypeDefinitionHandle made))
                {
                    yield return (body, at, made);
                }
            }
        }
    }

    private static string Shown(MetadataReader metadata, TypeDefinitionHandle type) => $"new {metadata.GetString(metadata.GetTypeDefinition(type).Name)}";

    /// <summary>Has each such object asked of Passenger.WindowsForms' ComClasses.New, a method of any type, which is given the class for its type.</summary>
    private void SwapNews()
    {
        const byte OfAnyType = 0x10, ItsType = 0x1E, OneOf = 0x0A, Class = 0x12;
        int? maker = null;
        Dictionary<TypeDefinitionHandle, int> each = [];
        foreach ((int body, int at, TypeDefinitionHandle type) in MadeOfCom(file, metadata))
        {
            maker ??= Member(helpers.First, Helpers.Assembly + ".ComClasses", "New", [OfAnyType, 1, 0, ItsType, 0]);
            if (!each.TryGetValue(type, out int number))
            {
                int row = grown.Add(TableIndex.MethodSpec, row => row.To(Tables.MethodDefOrRef, TableIndex.MemberRef, MetadataTokens.GetRowNumber(MetadataTokens.MemberReferenceHandle(maker.Value & 0xFFFFFF)))
                    .Blob(grown.Blob([OneOf, 1, Class, .. SignatureCopy.Compressed(CodedIndex.TypeDefOrRef(type))])));
                each[type] = number = MetadataTokens.GetToken(MetadataTokens.MethodSpecificationHandle(row));
            }
            int start = image.At(body);
            start += (image.Bytes[start] & 3) == 2 ? TinyHeader : FatHeader;
            Swaps.Swap(image.Bytes.AsSpan(start), at, OpCodes.Newobj, number);
            through.Add(helpers.First.Name);
            string shown = Shown(metadata, type);
            made[shown] = made.GetValueOrDefault(shown) + 1;
        }
    }

    /// <summary>What NUnit's mark for a thread of one apartment is named, and Passenger.WindowsForms' type of the same shape that asks nothing of NUnit.</summary>
    private const string TestMark = "NUnit.Framework.ApartmentAttribute", OwnMark = "TestApartmentAttribute";

    /// <summary>Has a test marked with NUnit's [Apartment] carry a mark NUnit passes over: it skips one that asks for an apartment anywhere but on Windows. The name of the type is
    /// given to ours, so every use of it is.</summary>
    private void SwapMark()
    {
        foreach (TypeReferenceHandle each in metadata.TypeReferences.Where(each => Names.Reference(metadata, each) == TestMark))
        {
            int own = AssemblyOf(helpers.First.Name, helpers.First.Version, default);
            grown.Rewrite(TableIndex.TypeRef, MetadataTokens.GetRowNumber(each), row => row.To(Tables.ResolutionScope, TableIndex.AssemblyRef, own).String(grown.String(OwnMark)).String(grown.String(Helpers.Assembly)));
            through.Add(helpers.First.Name);
            made["[Apartment]"] = metadata.CustomAttributes.Count(attribute => Members.TypeOf(metadata, metadata.GetCustomAttribute(attribute)) == TestMark);
        }
    }

    private void SwapCalls() => Each(file, metadata, helpers, (body, at, does, member, helper) =>
    {
        int start = image.At(body);
        start += (image.Bytes[start] & 3) == 2 ? TinyHeader : FatHeader;
        Swaps.Swap(image.Bytes.AsSpan(start), at, does, NameOf(helper));
        through.Add(helper.In.Name);
        made[Shown(member)] = made.GetValueOrDefault(Shown(member)) + 1;
    });

    /// <summary>Gives each import the name of the function that is answered, and has .NET hand over letters of two bytes where that takes them: the import's own, its
    /// structures' and those of what says so itself.</summary>
    private void NameWhole(IReadOnlyList<Imports.Import> imports)
    {
        const int Exact = 0x1, Letters = 0x6, Wide = 0x4;
        const byte TwoBytes = 0x15;
        foreach (Imports.Import each in imports.Where(each => each.Left is null))
        {
            MethodImport was = metadata.GetMethodDefinition(each.Method).GetImport();
            int says = (int)was.Attributes | Exact, now = each.IsWide ? (says & ~Letters) | Wide : says;
            grown.Rewrite(TableIndex.ImplMap, each.Row, row => row.Short(now).To(Tables.MemberForwarded, TableIndex.MethodDef, MetadataTokens.GetRowNumber(each.Method)).String(grown.String(each.Name)).To(TableIndex.ModuleRef, MetadataTokens.GetRowNumber(was.Module)));
        }
        foreach (TypeDefinitionHandle type in imports.Where(each => each.IsWide).SelectMany(each => each.Structures).Concat(imports.Count > 0 ? Imports.OfTheSystem(metadata) : []).Distinct())
        {
            // The first of a type's numbers are what it is, its texts' letters among them.
            int isNow = (int)((metadata.GetTypeDefinition(type).Attributes & ~TypeAttributes.StringFormatMask) | TypeAttributes.UnicodeClass);
            grown.Rewrite(TableIndex.TypeDef, MetadataTokens.GetRowNumber(type), row => row.Long(isNow));
        }
        foreach (EntityHandle text in imports.Where(each => each.IsWide).SelectMany(each => each.Texts).Distinct())
        {
            int row = grown.RowOfMarshalling(text);
            grown.Rewrite(TableIndex.FieldMarshal, row, made => made.To(Tables.HasFieldMarshal, text.Kind == HandleKind.Parameter ? TableIndex.Param : TableIndex.Field, MetadataTokens.GetRowNumber(text)).Blob(grown.Blob([TwoBytes])));
        }
    }

    /// <summary>The assemblies a helper's own signature names types of.</summary>
    private static HashSet<string> NamedIn(Helpers.Helper helper)
    {
        MetadataReader metadata = helper.In.Metadata;
        HashSet<string> all = new(StringComparer.Ordinal);
        SignatureCopy.Of(metadata, metadata.GetMethodDefinition(helper.Method).Signature, type =>
        {
            EntityHandle scope = type;
            while (scope.Kind == HandleKind.TypeReference)
            {
                scope = metadata.GetTypeReference((TypeReferenceHandle)scope).ResolutionScope;
            }
            if (scope.Kind == HandleKind.AssemblyReference)
            {
                all.Add(metadata.GetString(metadata.GetAssemblyReference((AssemblyReferenceHandle)scope).Name));
            }
            return 0;
        });
        return all;
    }

    /// <summary>The number of a helper, its name added the first time.
    private int NameOf(Helpers.Helper helper)
    {
        if (!named.TryGetValue(helper.Written, out int number))
        {
            MetadataReader theirs = helper.In.Metadata;
            byte[] signature = SignatureCopy.Of(theirs, theirs.GetMethodDefinition(helper.Method).Signature, type => TypeOf(theirs, type));
            named[helper.Written] = number = Member(helper.In, helper.Type, helper.Member, signature);
        }
        return number;
    }

    private int Member(Helpers.Home of, string type, string member, byte[] signature)
    {
        int home = Type(type, () => (TableIndex.AssemblyRef, AssemblyOf(of.Name, of.Version, default)));
        int row = grown.Add(TableIndex.MemberRef, row => row.To(Tables.MemberRefParent, TableIndex.TypeRef, home).String(grown.String(member)).Blob(grown.Blob(signature)));
        return MetadataTokens.GetToken(MetadataTokens.MemberReferenceHandle(row));
    }

    /// <summary>A type a helper's signature names, as this assembly's signatures name it; its name added where it has none.</summary>
    private int TypeOf(MetadataReader theirs, EntityHandle handle)
    {
        return CodedIndex.TypeDefOrRef(MetadataTokens.TypeReferenceHandle(RowOf(handle)));

        int RowOf(EntityHandle type) => type.Kind != HandleKind.TypeReference ? throw new EditException("a helper takes or gives a type of its own")
            : Type(Names.Reference(theirs, (TypeReferenceHandle)type), () => ScopeOf(theirs.GetTypeReference((TypeReferenceHandle)type).ResolutionScope));

        (TableIndex, int) ScopeOf(EntityHandle scope)
        {
            if (scope.Kind != HandleKind.AssemblyReference)
            {
                return (TableIndex.TypeRef, RowOf(scope));
            }
            AssemblyReference assembly = theirs.GetAssemblyReference((AssemblyReferenceHandle)scope);
            string name = theirs.GetString(assembly.Name);
            return (TableIndex.AssemblyRef, AssemblyOf(name, builtWith?.VersionOf(name) ?? assembly.Version, theirs.GetBlobBytes(assembly.PublicKeyOrToken)));
        }
    }

    private int AssemblyOf(string name, Version version, byte[]? token)
    {
        if (!assemblies.TryGetValue(name, out int row))
        {
            assemblies[name] = row = grown.Add(TableIndex.AssemblyRef, made => made.Short(version.Major).Short(version.Minor).Short(version.Build).Short(version.Revision).Long(0)
                .Blob(token is { Length: > 0 } ? grown.Blob(token) : 0).String(grown.String(name)).String(0).Blob(0));
        }
        return row;
    }

    /// <summary>The number of a type by its full name, added in what its scope says where the assembly names none so.</summary>
    private int Type(string name, Func<(TableIndex Scope, int Row)> scope)
    {
        if (!types.TryGetValue(name, out int number))
        {
            (TableIndex table, int row) = scope();
            // One inside another type is named without the namespace, which is the other's.
            bool isNested = table == TableIndex.TypeRef;
            int dot = name.LastIndexOf(isNested ? '+' : '.');
            types[name] = number = grown.Add(TableIndex.TypeRef, made => made.To(Tables.ResolutionScope, table, row).String(grown.String(name[(dot + 1)..])).String(isNested || dot < 0 ? 0 : grown.String(name[..dot])));
        }
        return number;
    }

    /// <summary>System.Object and the assembly it has it of, System.Runtime of its .NET's version; null for one that names none.</summary>
    private (TypeReferenceHandle Object, AssemblyReferenceHandle Home)? Basis() =>
        metadata.TypeReferences.FirstOrDefault(each => Names.Reference(metadata, each) == "System.Object") is { IsNil: false } basis
            && metadata.GetTypeReference(basis).ResolutionScope is { Kind: HandleKind.AssemblyReference } home ? (basis, (AssemblyReferenceHandle)home) : null;

    /// <summary>Adds the method the app starts at, <c>static int Start(string[] arguments) => App.Run(Main's handle, arguments)</c>, on a
    /// thread of one apartment where its own Main asks for that; its number.</summary>
    private int AddStart()
    {
        const int SealedAbstract = 0x180, PrivateStatic = 0x91;
        int main = file.PEHeaders.CorHeader!.EntryPointTokenOrRelativeVirtualAddress;
        if (main == 0 || MetadataTokens.EntityHandle(main) is not { Kind: HandleKind.MethodDefinition } handle)
        {
            throw new EditException("it has no Main to start at");
        }
        if (Basis() is not var (basis, runtime))
        {
            throw new EditException("it names no System.Object of .NET's");
        }
        int handled = Type("System.RuntimeMethodHandle", () => (TableIndex.AssemblyRef, MetadataTokens.GetRowNumber(runtime)));
        int run = Member(helpers.First, Runner, Run, [0, 2, Int32, ValueType, .. SignatureCopy.Compressed(CodedIndex.TypeDefOrRef(MetadataTokens.TypeReferenceHandle(handled))), Array, String]);
        byte[] code = [(byte)OpCodes.Ldtoken.Value, .. BitConverter.GetBytes(main), (byte)OpCodes.Ldarg_0.Value, (byte)OpCodes.Call.Value, .. BitConverter.GetBytes(run), (byte)OpCodes.Ret.Value];
        int body = image.Add([(byte)((code.Length << 2) | 2), .. code]);
        int start = grown.Add(TableIndex.MethodDef, row => row.Long(body).Short(0).Short(PrivateStatic).String(grown.String("Start")).Blob(grown.Blob([0, 1, Int32, Array, String])).To(TableIndex.Param, metadata.GetTableRowCount(TableIndex.Param) + 1));
        grown.Add(TableIndex.TypeDef, row => row.Long(SealedAbstract).String(grown.String("<PassengerWindowsForms>")).String(0).To(Tables.TypeDefOrRef, TableIndex.TypeRef, MetadataTokens.GetRowNumber(basis))
            .To(TableIndex.Field, metadata.GetTableRowCount(TableIndex.Field) + 1).To(TableIndex.MethodDef, start));
        CustomAttributeHandle one = metadata.GetMethodDefinition((MethodDefinitionHandle)handle).GetCustomAttributes().FirstOrDefault(each => Members.TypeOf(metadata, metadata.GetCustomAttribute(each)) == SingleApartment);
        if (!one.IsNil)
        {
            (int kind, int value) = grown.AttributeOf(one);
            int on = start << Tables.HasCustomAttribute.Bits;
            grown.Add(TableIndex.CustomAttribute, row => row.Tagged(Tables.HasCustomAttribute, on).Tagged(Tables.CustomAttributeType, kind).Blob(value), grown.PlaceOfAttribute(on));
        }
        return MetadataTokens.GetToken(MetadataTokens.MethodDefinitionHandle(start));
    }

    /// <summary>Reads what was made as anyone would before it is kept: the module it was, every method where it was, and nothing left
    /// of the calls that go elsewhere now.</summary>
    private void Check(byte[] changed, int? entry)
    {
        using PEReader now = new(new MemoryStream(changed));
        MetadataReader read = now.GetMetadataReader();
        bool isSame = read.GetGuid(read.GetModuleDefinition().Mvid) == metadata.GetGuid(metadata.GetModuleDefinition().Mvid)
            && metadata.MethodDefinitions.All(each => metadata.GetMethodDefinition(each) is var was && read.GetMethodDefinition(each) is var isNow && was.RelativeVirtualAddress == isNow.RelativeVirtualAddress && metadata.GetString(was.Name) == read.GetString(isNow.Name))
            && metadata.MemberReferences.All(each => metadata.GetString(metadata.GetMemberReference(each).Name) == read.GetString(read.GetMemberReference(each).Name))
            && metadata.MethodDefinitions.All(each => metadata.GetMethodDefinition(each).GetCustomAttributes().Count == read.GetMethodDefinition(each).GetCustomAttributes().Count)
            && (entry is null || read.GetString(read.GetMethodDefinition((MethodDefinitionHandle)MetadataTokens.EntityHandle(entry.Value)).Name) == "Start");
        if (!isSame || (named.Count > 0 && !Helpers.AreIn(read)) || Helpers.NamedBy(read).Count < named.Count)
        {
            throw new EditException("what was made of it does not read as it should");
        }
    }
}
