#nullable disable
using System.Runtime.Serialization;

namespace System.Management;

/// <summary>What failed of a question, as .NET's class of the name says it.</summary>
[Serializable]
public partial class ManagementException : SystemException
{
    public ManagementException() : this(ManagementStatus.Failed, string.Empty)
    {
    }

    public ManagementException(string message) : this(ManagementStatus.Failed, message)
    {
    }

    public ManagementException(string message, Exception innerException) : base(message, innerException) => ErrorCode = ManagementStatus.Failed;

    [Obsolete("Formatters aren't answered here.", DiagnosticId = "SYSLIB0051")]
    protected ManagementException(SerializationInfo info, StreamingContext context) => throw Refusals.Of(nameof(ManagementException));

    internal ManagementException(ManagementStatus status, string message) : base(message) => (ErrorCode, HResult) = (status, (int)status);

    public ManagementStatus ErrorCode { get; }

    public ManagementBaseObject ErrorInformation => null;

    [Obsolete("Formatters aren't answered here.", DiagnosticId = "SYSLIB0051")]
    public override void GetObjectData(SerializationInfo info, StreamingContext context) => throw Refusals.Of(nameof(ManagementException));
}
