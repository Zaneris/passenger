using System.Reflection;
using System.Runtime.Loader;
using System.Security.Principal;

namespace Passenger.UnitTests.Forms;

/// <summary>Passenger's System.Security.Principal.Windows, which stands in the place of .NET's off Windows, beside .NET's own.</summary>
public sealed class IdentityTests
{
    private static readonly Lazy<Assembly> Ours = new(() => new AssemblyLoadContext("Passenger's identity").LoadFromAssemblyPath(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "Passenger.Identity",
        Path.GetFileName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)), "System.Security.Principal.Windows.dll"))));

    /// <summary>A program compiled against .NET's binds to each type and member by its name and what it takes, a constant by its number.</summary>
    [Fact]
    public void It_has_every_type_and_member_of_NETs_own()
    {
        string[] theirs = [.. Members(typeof(WindowsIdentity).Assembly)], ours = [.. Members(Ours.Value)];
        Assert.True(theirs.Length > 200, $"only {theirs.Length} members of .NET's were read");
        Assert.True(theirs.Except(ours).ToArray() is [] && ours.Except(theirs).ToArray() is [], $"lacks\n{string.Join('\n', theirs.Except(ours))}\nand has besides\n{string.Join('\n', ours.Except(theirs))}");
        Assert.Equal(typeof(WindowsIdentity).Assembly.GetName().GetPublicKeyToken(), Ours.Value.GetName().GetPublicKeyToken());
    }

    /// <summary>The file says whose it is, and claims a version past any .NET's own will have, by which .NET's host takes it.</summary>
    [Fact]
    public void Its_file_says_it_is_Passengers()
    {
        System.Diagnostics.FileVersionInfo told = System.Diagnostics.FileVersionInfo.GetVersionInfo(Ours.Value.Location);
        Assert.Equal(("Passenger", 9999), (told.ProductName, told.FileMajorPart));
    }

    /// <summary>A machine's SID is always the same and no other machine's, and doesn't hold the machine's id.</summary>
    [Fact]
    public void A_machines_SID_is_its_own_and_gives_its_id_away_to_nobody()
    {
        const string Id = "0123456789abcdef0123456789abcdef";
        MethodInfo of = Ours.Value.GetType("System.Security.Principal.Accounts", throwOnError: true)!.GetMethod("OfMachine", BindingFlags.Static | BindingFlags.NonPublic)!;
        string[] made = [.. new[] { Id, Id, Id[1..] + "0" }.Select(id => of.Invoke(null, [id])!.ToString()!)];
        Assert.True(made[0] == made[1] && made[0] != made[2] && made[0].StartsWith("S-1-5-21-", StringComparison.Ordinal), string.Join(' ', made));
        uint[] ofId = [.. Enumerable.Range(0, 4).SelectMany(i => new[] { Convert.ToUInt32(Id.Substring(i * 8, 8), 16), BitConverter.ToUInt32(Convert.FromHexString(Id.Substring(i * 8, 8))) })];
        Assert.DoesNotContain(made[0].Split('-').Skip(4), part => ofId.Contains(uint.Parse(part, System.Globalization.CultureInfo.InvariantCulture)));
    }

    private static IEnumerable<string> Members(Assembly assembly) => assembly.GetExportedTypes().SelectMany(type => type.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
        .Where(IsSeen).Select(member => $"{type} {(type.IsSealed ? "sealed" : string.Empty)} : {type.BaseType} {member.MemberType} {member}{(member is FieldInfo { IsLiteral: true } constant ? $" = {constant.GetRawConstantValue()}" : string.Empty)}"));

    private static bool IsSeen(MemberInfo member) => member switch
    {
        MethodBase method => method.IsPublic || method.IsFamily || method.IsFamilyOrAssembly,
        FieldInfo field => (field.IsPublic || field.IsFamily) && !field.IsSpecialName,
        PropertyInfo property => property.GetMethod is { } get && IsSeen(get),
        _ => false,
    };
}
