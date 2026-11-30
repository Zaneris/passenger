using System.Buffers.Binary;
using System.Text;

namespace Passenger.App.Unity;

/// <summary>A message's kind as the Visual Studio Editor package (com.unity.ide.visualstudio, MIT) numbers it.</summary>
public enum UnityMessageType
{
    None = 0,
    Ping,
    Pong,
    Play,
    Stop,
    Pause,
    Unpause,
    Build,
    Refresh,
    Info,
    Error,
    Warning,
    Open,
    Opened,
    Version,
    UpdatePackage,
    ProjectPath,
    Tcp,
    RunStarted,
    RunFinished,
    TestStarted,
    TestFinished,
    TestListRetrieved,
    RetrieveTestList,
    ExecuteTests,
    ShowUsage,
}

/// <summary>A message to or from a Unity editor's messenger: its kind and its value (a version, a path, JSON).</summary>
public readonly record struct UnityMessage(UnityMessageType Type, string Value = "");

/// <summary>The messages a Unity editor's Visual Studio Editor package takes and answers, as that package writes them: a
/// datagram over UDP to its port, 56000 and the editor's process id's last three digits, then 2; in it the kind as a
/// little-endian 32-bit number, then the value as its UTF-8 length in the same and its bytes. Its messenger listens only
/// while the editor's External Script Editor is Visual Studio or Visual Studio Code, whose package it is.</summary>
public static class UnityEditorMessages
{
    /// <summary>The largest datagram the package reads; a longer message goes over TCP, which nothing Passenger sends needs.</summary>
    public const int Largest = 8192;

    /// <summary>The port an editor's messenger listens on, by its process id.</summary>
    public static int PortOf(int editor) => 56000 + editor % 1000 + 2;

    /// <summary>A message as the package reads it.</summary>
    public static byte[] Written(UnityMessage message)
    {
        int length = Encoding.UTF8.GetByteCount(message.Value);
        byte[] datagram = new byte[8 + length];
        BinaryPrimitives.WriteInt32LittleEndian(datagram, (int)message.Type);
        BinaryPrimitives.WriteInt32LittleEndian(datagram.AsSpan(4), length);
        Encoding.UTF8.GetBytes(message.Value, datagram.AsSpan(8));
        return datagram;
    }

    /// <summary>A message the package wrote, or null for bytes that are not one.</summary>
    public static UnityMessage? Read(ReadOnlySpan<byte> datagram)
    {
        if (datagram.Length < 8)
        {
            return null;
        }
        int type = BinaryPrimitives.ReadInt32LittleEndian(datagram);
        int length = BinaryPrimitives.ReadInt32LittleEndian(datagram[4..]);
        if (!Enum.IsDefined((UnityMessageType)type) || length < 0 || length > datagram.Length - 8)
        {
            return null;
        }
        return new UnityMessage((UnityMessageType)type, Encoding.UTF8.GetString(datagram.Slice(8, length)));
    }
}
