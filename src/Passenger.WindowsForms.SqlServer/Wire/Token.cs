namespace Passenger.WindowsForms.SqlServer.Wire;

/// <summary>The numbers of [MS-TDS] this server speaks by, under their names there.</summary>
internal static class Token
{
    /// <summary>What a message is, in the first byte of its packets.</summary>
    public const byte Batch = 0x01, Call = 0x03, Answer = 0x04, Attention = 0x06, Transaction = 0x0E, Login = 0x10, PreLogin = 0x12;

    /// <summary>What a packet's second byte says: the message's last, and that its connection is given to somebody new.</summary>
    public const byte Last = 0x01, Reset = 0x08;

    public const byte Columns = 0x81, TableNames = 0xA4, ColumnInfo = 0xA5, Error = 0xAA, Info = 0xAB, ReturnValue = 0xAC, LoggedIn = 0xAD, Row = 0xD1, ReturnStatus = 0x79, Change = 0xE3, Done = 0xFD, DoneProcedure = 0xFE, DoneInProcedure = 0xFF;

    /// <summary>What a Done says: that more comes, that there was an error, that it counts rows, and that what was asked to stop has.</summary>
    public const int More = 0x01, Failed = 0x02, Counts = 0x10, Stopped = 0x20;

    /// <summary>What has changed about a connection.</summary>
    public const byte Database = 1, PacketSize = 4, Letters = 7, Begun = 8, Committed = 9, RolledBack = 10, WasReset = 18;

    /// <summary>What a client asks of a transaction.</summary>
    public const int Begin = 5, Commit = 7, Rollback = 8, Save = 9;

    /// <summary>The kinds of a SELECT, as a Done names them.</summary>
    public const int Selected = 0xC1;

    /// <summary>sp_executesql's number among the procedures a client calls by one.</summary>
    public const int ExecuteSql = 10;

    /// <summary>What stands between two calls of one message, where a parameter's name would begin.</summary>
    public const byte Another = 0xFF;

    /// <summary>How a parameter is given: what is in it as the procedure ends is asked back, or what the procedure has for it is to be taken.</summary>
    public const byte IsBack = 0x01, IsPreset = 0x02;

    /// <summary>What a column of an answer is, for a client that asked for keys: worked out, part of a key, not asked for, and called otherwise than in its table.</summary>
    public const byte IsExpression = 0x04, IsKey = 0x08, IsHidden = 0x10, IsRenamed = 0x20;
}
