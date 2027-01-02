#nullable disable
using System.ComponentModel;

namespace System.Management;

/// <summary>Where something is: <c>\\machine\root\cimv2:Class.Key="value"</c>, any part of it left out.</summary>
public partial class ManagementPath : ICloneable
{
    private const string Usual = @"root\cimv2", Here = ".";

    private string server = string.Empty, space = string.Empty, relative = string.Empty;

    public ManagementPath()
    {
    }

    public ManagementPath(string path) => Path = path;

    public static ManagementPath DefaultPath { get; set; } = new($@"\\{Here}\{Usual}");

    [RefreshProperties(RefreshProperties.All)]
    public string ClassName
    {
        get => relative[..ClassEnds];
        set => relative = value ?? string.Empty;
    }

    private int ClassEnds => relative.IndexOfAny(['.', '=']) is >= 0 and int at ? at : relative.Length;

    public bool IsClass => relative.Length > 0 && ClassEnds == relative.Length;

    public bool IsInstance => ClassEnds < relative.Length;

    public bool IsSingleton => relative.EndsWith("=@", StringComparison.Ordinal);

    [RefreshProperties(RefreshProperties.All)]
    public string NamespacePath
    {
        get => space;
        set => space = value ?? string.Empty;
    }

    [RefreshProperties(RefreshProperties.All)]
    public string Path
    {
        get => (server.Length > 0 && space.Length > 0 ? $@"\\{server}\" : string.Empty) + space + (space.Length > 0 && relative.Length > 0 ? ":" : string.Empty) + relative;
        set
        {
            string path = (value ?? string.Empty).Replace('/', '\\');
            (server, space, relative) = (path.Length == 0 ? string.Empty : Here, string.Empty, string.Empty);
            if (path.StartsWith(@"\\", StringComparison.Ordinal))
            {
                int ends = path.IndexOf('\\', 2);
                (server, path) = ends < 0 ? (path[2..], string.Empty) : (path[2..ends], path[(ends + 1)..]);
            }
            int colon = path.IndexOf(':', StringComparison.Ordinal), key = path.IndexOfAny(['.', '=', '"']);
            if (colon >= 0 && (key < 0 || colon < key))
            {
                (space, relative) = (path[..colon], path[(colon + 1)..]);
            }
            else if (path.Contains('\\', StringComparison.Ordinal) && key < 0 || path.Equals("root", StringComparison.OrdinalIgnoreCase))
            {
                space = path;
            }
            else
            {
                relative = path;
            }
        }
    }

    [RefreshProperties(RefreshProperties.All)]
    public string RelativePath
    {
        get => relative;
        set => relative = value ?? string.Empty;
    }

    [RefreshProperties(RefreshProperties.All)]
    public string Server
    {
        get => server;
        set => server = value ?? string.Empty;
    }

    public ManagementPath Clone() => (ManagementPath)MemberwiseClone();

    object ICloneable.Clone() => Clone();

    public void SetAsClass() => relative = ClassName;

    public void SetAsSingleton() => relative = ClassName + "=@";

    public override string ToString() => Path;

    /// <summary>Refuses a place nothing here is asked at: another machine, or another space of names than the usual one.</summary>
    internal void Hold()
    {
        if (server.Length > 0 && server != Here && !server.Equals("localhost", StringComparison.OrdinalIgnoreCase) && !server.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase))
        {
            throw new ManagementException(ManagementStatus.NotSupported, $"{server} can't be asked: Windows Management of another machine isn't answered on this system.");
        }
        if (space.Length > 0 && !space.Equals(Usual, StringComparison.OrdinalIgnoreCase))
        {
            throw new ManagementException(ManagementStatus.InvalidNamespace, $"{space} isn't answered on this system.");
        }
    }

    internal static ManagementPath Of(string className, string key) => new($@"\\{Environment.MachineName}\{Usual}:{className}{key}");
}

/// <summary>Where questions are asked: this machine's usual space of names, or a refusal.</summary>
public partial class ManagementScope : ICloneable
{
    public ManagementScope() : this(ManagementPath.DefaultPath)
    {
    }

    public ManagementScope(ManagementPath path) : this(path, null)
    {
    }

    public ManagementScope(string path) : this(new ManagementPath(path), null)
    {
    }

    public ManagementScope(string path, ConnectionOptions options) : this(new ManagementPath(path), options)
    {
    }

    public ManagementScope(ManagementPath path, ConnectionOptions options)
    {
        Path = path ?? ManagementPath.DefaultPath;
        Path = new ManagementPath { Server = Path.Server, NamespacePath = Path.NamespacePath };
        Options = options ?? new ConnectionOptions();
    }

    public bool IsConnected { get; private set; }

    public ConnectionOptions Options { get; set; }

    public ManagementPath Path { get; set; }

    public ManagementScope Clone() => new(Path.Clone(), (ConnectionOptions)Options.Clone());

    object ICloneable.Clone() => Clone();

    public void Connect()
    {
        Path.Hold();
        IsConnected = true;
    }
}
