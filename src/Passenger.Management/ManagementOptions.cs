#nullable disable
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.Serialization;
using System.Security;

namespace System.Management;

/// <summary>How something is asked. They are kept as they are given: a question is answered at once, whole, and in this process.</summary>
[TypeConverter(typeof(ExpandableObjectConverter))]
public abstract partial class ManagementOptions : ICloneable
{
    public static readonly TimeSpan InfiniteTimeout = TimeSpan.MaxValue;

    internal ManagementOptions()
    {
    }

    public ManagementNamedValueCollection Context { get; set; } = new();

    public TimeSpan Timeout { get; set; } = InfiniteTimeout;

    public abstract object Clone();

    private protected T Copied<T>() where T : ManagementOptions
    {
        T copy = (T)MemberwiseClone();
        copy.Context = Context?.Clone();
        return copy;
    }
}

public partial class ConnectionOptions : ManagementOptions
{
    public ConnectionOptions()
    {
    }

    public ConnectionOptions(string locale, string username, string password, string authority, ImpersonationLevel impersonation, AuthenticationLevel authentication, bool enablePrivileges, ManagementNamedValueCollection context, TimeSpan timeout) =>
        (Locale, Username, Authority, Impersonation, Authentication, EnablePrivileges, Context, Timeout) = (locale, username, authority, impersonation, authentication, enablePrivileges, context, timeout);

    public ConnectionOptions(string locale, string username, SecureString password, string authority, ImpersonationLevel impersonation, AuthenticationLevel authentication, bool enablePrivileges, ManagementNamedValueCollection context, TimeSpan timeout)
        : this(locale, username, (string)null, authority, impersonation, authentication, enablePrivileges, context, timeout)
    {
    }

    public AuthenticationLevel Authentication { get; set; } = AuthenticationLevel.Unchanged;

    public string Authority { get; set; } = string.Empty;

    public bool EnablePrivileges { get; set; }

    public ImpersonationLevel Impersonation { get; set; } = ImpersonationLevel.Impersonate;

    public string Locale { get; set; } = string.Empty;

    /// <summary>Kept nowhere: no other machine is asked, and this one asks for none.</summary>
    public string Password { set => _ = value; }

    public SecureString SecurePassword { set => _ = value; }

    public string Username { get; set; }

    public override object Clone() => Copied<ConnectionOptions>();
}

public partial class DeleteOptions : ManagementOptions
{
    public DeleteOptions()
    {
    }

    public DeleteOptions(ManagementNamedValueCollection context, TimeSpan timeout) => (Context, Timeout) = (context, timeout);

    public override object Clone() => Copied<DeleteOptions>();
}

public partial class EnumerationOptions : ManagementOptions
{
    public EnumerationOptions()
    {
    }

    public EnumerationOptions(ManagementNamedValueCollection context, TimeSpan timeout, int blockSize, bool rewindable, bool returnImmediatley, bool useAmendedQualifiers, bool ensureLocatable, bool prototypeOnly, bool directRead, bool enumerateDeep) =>
        (Context, Timeout, BlockSize, Rewindable, ReturnImmediately, UseAmendedQualifiers, EnsureLocatable, PrototypeOnly, DirectRead, EnumerateDeep) = (context, timeout, blockSize, rewindable, returnImmediatley, useAmendedQualifiers, ensureLocatable, prototypeOnly, directRead, enumerateDeep);

    public int BlockSize { get; set; } = 1;

    public bool DirectRead { get; set; }

    public bool EnsureLocatable { get; set; }

    public bool EnumerateDeep { get; set; }

    public bool PrototypeOnly { get; set; }

    public bool ReturnImmediately { get; set; } = true;

    public bool Rewindable { get; set; } = true;

    public bool UseAmendedQualifiers { get; set; }

    public override object Clone() => Copied<EnumerationOptions>();
}

public partial class EventWatcherOptions : ManagementOptions
{
    public EventWatcherOptions()
    {
    }

    public EventWatcherOptions(ManagementNamedValueCollection context, TimeSpan timeout, int blockSize) => (Context, Timeout, BlockSize) = (context, timeout, blockSize);

    public int BlockSize { get; set; } = 1;

    public override object Clone() => Copied<EventWatcherOptions>();
}

public partial class InvokeMethodOptions : ManagementOptions
{
    public InvokeMethodOptions()
    {
    }

    public InvokeMethodOptions(ManagementNamedValueCollection context, TimeSpan timeout) => (Context, Timeout) = (context, timeout);

    public override object Clone() => Copied<InvokeMethodOptions>();
}

public partial class ObjectGetOptions : ManagementOptions
{
    public ObjectGetOptions()
    {
    }

    public ObjectGetOptions(ManagementNamedValueCollection context) => Context = context;

    public ObjectGetOptions(ManagementNamedValueCollection context, TimeSpan timeout, bool useAmendedQualifiers) => (Context, Timeout, UseAmendedQualifiers) = (context, timeout, useAmendedQualifiers);

    public bool UseAmendedQualifiers { get; set; }

    public override object Clone() => Copied<ObjectGetOptions>();
}

public partial class PutOptions : ManagementOptions
{
    public PutOptions()
    {
    }

    public PutOptions(ManagementNamedValueCollection context) => Context = context;

    public PutOptions(ManagementNamedValueCollection context, TimeSpan timeout, bool useAmendedQualifiers, PutType putType) => (Context, Timeout, UseAmendedQualifiers, Type) = (context, timeout, useAmendedQualifiers, putType);

    public PutType Type { get; set; } = PutType.UpdateOrCreate;

    public bool UseAmendedQualifiers { get; set; }

    public override object Clone() => Copied<PutOptions>();
}

public partial class ManagementNamedValueCollection : NameObjectCollectionBase
{
    public ManagementNamedValueCollection()
    {
    }

    [Obsolete("Formatters aren't answered here.", DiagnosticId = "SYSLIB0051")]
    protected ManagementNamedValueCollection(SerializationInfo info, StreamingContext context) => throw Refusals.Of(nameof(ManagementNamedValueCollection));

    public object this[string name] => BaseGet(name);

    public void Add(string name, object value)
    {
        BaseRemove(name);
        BaseAdd(name, value);
    }

    public ManagementNamedValueCollection Clone()
    {
        ManagementNamedValueCollection copy = new();
        foreach (string name in this)
        {
            copy.Add(name, BaseGet(name) is ICloneable own ? own.Clone() : BaseGet(name));
        }
        return copy;
    }

    public void Remove(string name) => BaseRemove(name);

    public void RemoveAll() => BaseClear();
}
