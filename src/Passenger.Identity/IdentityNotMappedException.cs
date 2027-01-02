using System.ComponentModel;
using System.Runtime.Serialization;

namespace System.Security.Principal;

/// <summary>A name or a SID that is nobody's on this machine.</summary>
[Serializable]
public sealed class IdentityNotMappedException : SystemException
{
    private const string Nobodys = "Some or all identity references could not be translated.";

    private IdentityReferenceCollection? unmapped;

    public IdentityNotMappedException()
        : base(Nobodys)
    {
    }

    public IdentityNotMappedException(string? message)
        : base(message)
    {
    }

    public IdentityNotMappedException(string? message, Exception? inner)
        : base(message, inner)
    {
    }

    internal IdentityNotMappedException(params IEnumerable<IdentityReference> unmapped)
        : base(Nobodys)
    {
        foreach (IdentityReference each in unmapped)
        {
            UnmappedIdentities.Add(each);
        }
    }

    public IdentityReferenceCollection UnmappedIdentities => unmapped ??= [];

    [Obsolete("This API supports obsolete formatter-based serialization. It should not be called or extended by application code.", DiagnosticId = "SYSLIB0051", UrlFormat = "https://aka.ms/dotnet-warnings/{0}")]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override void GetObjectData(SerializationInfo serializationInfo, StreamingContext streamingContext) => base.GetObjectData(serializationInfo, streamingContext);
}
