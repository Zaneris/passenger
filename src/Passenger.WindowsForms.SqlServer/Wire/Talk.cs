using System.Buffers.Binary;
using System.Globalization;
using System.Net.Sockets;
using System.Text;
using Passenger.WindowsForms.SqlServer.Language;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.Wire;

/// <summary>One connection from its first word to its last, on a thread of its own. Whatever goes wrong in answering is an error of the app's
/// statement, never the end of the app.</summary>
internal sealed class Talk(Door door, Socket client) : IHears
{
    private const int Head = 8;

    private readonly NetworkStream stream = new(client, ownsSocket: true);
    private Session? session;
    private Database? first;
    private Writer? answer;
    private IReadOnlyList<Field> fields = [];
    private ulong transaction;
    private byte done = Token.Done;
    private bool isSelect, isAnew, isSeveral;
    private Lanes? lanes;

    public void Run()
    {
        try
        {
            using (stream)
            {
                answer = new Writer(stream);
                while (Rested() && Message(out byte kind, out bool isReset) is { } body && InTurn(kind, body, isReset))
                {
                    answer.End();
                }
            }
        }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or InvalidDataException or SqliteFault)
        {
            // The app has let go of its connection, or says what nobody can read: there is nobody left to tell.
        }
        finally
        {
            session?.Dispose();
        }
    }

    /// <summary>Ends the connection under whoever writes to it: an answer its client has left unread would hold up who ends its session.</summary>
    private void Cut()
    {
        try
        {
            client.Shutdown(SocketShutdown.Both);
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException)
        {
            // Ended already.
        }
    }

    /// <summary>Waits a little for the app's next word, and puts what it has saved in its place once none comes.</summary>
    private bool Rested()
    {
        const int Moment = 1_000_000;
        if (session is not null && lanes?.HasMore != true && !client.Poll(Moment, SelectMode.SelectRead))
        {
            lock (session.Work)
            {
                session.Settle();
            }
        }
        return true;
    }

    /// <summary>Answers while no other connection ends this one.</summary>
    private bool InTurn(byte kind, byte[] body, bool isReset)
    {
        if (session is null)
        {
            return Answered(kind, body, isReset);
        }
        lock (session.Work)
        {
            return Answered(kind, body, isReset);
        }
    }

    private byte[]? Message(out byte kind, out bool isReset)
    {
        (kind, isReset) = (0, false);
        Stream from = stream;
        if (isSeveral && session is not null)
        {
            // From its login on, a client that asks several questions at once sends each in a lane of its own.
            lanes ??= new Lanes(stream, client);
            if (lanes.Next() is not { } next)
            {
                return null;
            }
            (from, answer) = (new MemoryStream(next.Question), next.Answer);
        }
        byte[] head = new byte[Head];
        using MemoryStream all = new();
        do
        {
            if (from.ReadAtLeast(head, Head, throwOnEndOfStream: false) < Head)
            {
                return null;
            }
            kind = head[0];
            isReset |= (head[1] & Token.Reset) != 0;
            byte[] part = new byte[Math.Max(0, BinaryPrimitives.ReadUInt16BigEndian(head.AsSpan(2)) - Head)];
            from.ReadExactly(part);
            all.Write(part);
        }
        while ((head[1] & Token.Last) == 0);
        return all.ToArray();
    }

    /// <summary>Writes a message's answer; false where the connection ends with it.</summary>
    private bool Answered(byte kind, byte[] body, bool isReset)
    {
        switch (kind)
        {
            case Token.PreLogin:
                // This version, no encryption, as what is said here never leaves the process, and several questions at once where the client asks for that.
                isSeveral = IsSeveral(body);
                answer!.Bytes(0, 0, 16, 0, 6, 1, 0, 22, 0, 1, 4, 0, 23, 0, 1, 0xFF, 16, 0, 0x03, 0xE8, 0, 0, 2, isSeveral ? (byte)1 : (byte)0);
                return true;
            case Token.Login:
                return LoggedIn(body);
            case Token.Attention:
                answer!.Done(Token.Done, Token.Stopped, 0, 0);
                return true;
        }
        if (session is null)
        {
            return false;
        }
        if (session.IsLetGo && !(isReset && File.Exists(first!.File)))
        {
            // One its client's pool gives to somebody new is opened anew, as they know nothing of its end.
            SqlFault killed = Session.IsKilled();
            answer!.Told(killed.Number, killed.Grade, killed.Message).Done(Token.Done, Token.Failed, 0, 0).End();
            return false;
        }
        if (!session.IsLetGo && session.IsGone)
        {
            // Grave enough for the client to let go of its connection: its next one looks for the file anew.
            answer!.Told(945, 21, $"Database '{session.Database}' cannot be opened due to inaccessible files or insufficient memory or disk space.  See the SQL Server errorlog for details.").Done(Token.Done, Token.Failed, 0, 0).End();
            return false;
        }
        if (isReset)
        {
            session.Reset(first!);
            if (transaction != 0)
            {
                // Left open by whoever had the connection before: its client names it once more here, and has to hear that it is gone.
                Undone();
            }
            answer!.Change(Token.WasReset, [], []);
        }
        isAnew = isReset;
        done = kind == Token.Call ? Token.DoneInProcedure : Token.Done;
        try
        {
            switch (kind)
            {
                case Token.Transaction:
                    Transact(body);
                    break;
                case Token.Batch:
                    Reader batch = new(body);
                    Meet(batch.Heads());
                    session.Execute(batch.Rest(), null, this);
                    break;
                case Token.Call:
                    Called(body);
                    return true;
                default:
                    throw Refusals.Unanswered($"0x{kind:X2}");
            }
        }
        catch (Exception e) when (e is not (IOException or SocketException or ObjectDisposedException))
        {
            session.Fail(e, this);
        }
        answer!.Done(Token.Done, 0, 0, 0);
        return true;
    }

    /// <summary>Whether a client means to ask several questions at once, as the list its first message begins with says.</summary>
    private static bool IsSeveral(ReadOnlySpan<byte> body)
    {
        const byte Several = 4, End = 0xFF;
        const int Each = 5;
        for (ReadOnlySpan<byte> list = body; list.Length >= Each && list[0] != End; list = list[Each..])
        {
            if (list[0] == Several)
            {
                int at = BinaryPrimitives.ReadUInt16BigEndian(list[1..]);
                return at < body.Length && body[at] != 0;
            }
        }
        return false;
    }

    private bool LoggedIn(byte[] body)
    {
        const int User = 40, Password = 44, Named = 68;
        string name = Encoding.Unicode.GetString(Part(body, User));
        // Each byte's halves are changed about, and it is turned by a number everybody knows.
        byte[] word = [.. Part(body, Password).ToArray().Select(each => (byte)((each ^ 0xA5) >> 4 | (each ^ 0xA5) << 4))];
        if (door.LetIn(name, word) is not { } wanted)
        {
            answer!.Told(18456, 14, $"Login failed for user '{name}'.").Done(Token.Done, Token.Failed, 0, 0).End();
            return false;
        }
        // Another database than the string was led here for, by a library that has made its own of it.
        string named = Encoding.Unicode.GetString(Part(body, Named));
        if (named.Length > 0 && !named.Equals(wanted.Name, StringComparison.OrdinalIgnoreCase))
        {
            wanted = (wanted.Instance, named, null);
        }
        try
        {
            first = wanted.Instance.Open(wanted.Name, wanted.File);
            door.Open(first);
            session = new Session(wanted.Instance, first) { IsStopped = () => lanes?.IsStopped() ?? client.Poll(0, SelectMode.SelectRead), Cut = Cut };
        }
        catch (Exception e) when (e is not (SocketException or ObjectDisposedException))
        {
            SqlFault fault = e as SqlFault ?? new SqlFault(5120, e.Message);
            answer!.Told(fault.Number, Math.Max((byte)11, fault.Grade), fault.Message).Done(Token.Done, Token.Failed, 0, 0).End();
            return false;
        }
        answer!.Welcome(first.Name);
        return true;

        static ReadOnlySpan<byte> Part(byte[] body, int at)
        {
            ReadOnlySpan<byte> all = body;
            return all.Slice(BinaryPrimitives.ReadUInt16LittleEndian(all[at..]), BinaryPrimitives.ReadUInt16LittleEndian(all[(at + 2)..]) * 2);
        }
    }

    /// <summary>Holds a client that asks something of a transaction to the one that is open: what it asks isn't done outside of one, or in another.</summary>
    private void Meet(ulong asked)
    {
        if (asked != 0 && asked != transaction && !isAnew)
        {
            throw new SqlFault(3971, $"The server failed to resume the transaction. Desc:{asked.ToString("x", CultureInfo.InvariantCulture)}.") { IsRunning = true };
        }
    }

    /// <summary>What SqlTransaction asks, which a client doesn't write as a statement.</summary>
    private void Transact(byte[] body)
    {
        Reader reader = new(body);
        Meet(reader.Heads());
        int what = reader.Short();
        switch (what)
        {
            case Token.Begin:
                const byte Repeatable = 3, Snapshot = 5;
                byte level = reader.Byte();
                session!.HoldsReads = level is >= Repeatable and <= Snapshot;
                string begun = reader.Text(reader.Byte() / 2);
                session.Begin(begun.Length == 0 ? null : begun);
                Begun();
                break;
            case Token.Commit:
                session!.Commit();
                if (session.Depth == 0)
                {
                    Committed();
                }
                break;
            case Token.Rollback:
                string name = reader.Text(reader.Byte() / 2);
                session!.Rollback(name.Length == 0 ? null : name);
                if (session.Depth == 0)
                {
                    Undone();
                }
                break;
            case Token.Save:
                session!.Save(reader.Text(reader.Byte() / 2));
                break;
            default:
                throw Refusals.Unanswered($"transaction request {what}");
        }
    }

    /// <summary>The calls of a message, one or several: each is answered by itself and the next is run whatever came of it, unless an error ended
    /// all there is to run.</summary>
    private void Called(byte[] body)
    {
        Reader reader = new(body);
        try
        {
            Meet(reader.Heads());
        }
        catch (Exception e) when (e is not (IOException or SocketException or ObjectDisposedException))
        {
            session!.Fail(e, this);
            answer!.Done(Token.DoneProcedure, 0, 0, 0);
            return;
        }
        while (Called(ref reader))
        {
        }
    }

    /// <summary>A procedure called by the client: one of the app's by its name, or sp_executesql, which is how a command with parameters is sent.
    /// Whether another is to be run after it.</summary>
    private bool Called(ref Reader reader)
    {
        List<Argument> given = [];
        List<Argument> back = [];
        long? status = null;
        bool isMore = false;
        try
        {
            int length = reader.Short(), number = 0;
            string procedure = string.Empty;
            if (length == 0xFFFF)
            {
                number = reader.Short();
            }
            else
            {
                procedure = reader.Text(length);
            }
            if (procedure.Length == 0 && number != Token.ExecuteSql)
            {
                throw Refusals.Unanswered($"procedure {number}");
            }
            _ = reader.Short();
            bool isOther = false;
            while (reader.HasMore && !(isOther = reader.Meets(Token.Another)))
            {
                string name = reader.Text(reader.Byte());
                byte how = reader.Byte();
                (SqlType type, object? value) = reader.Value();
                given.Add(new Argument(name.Length == 0 ? null : name, type, value) { IsBack = (how & Token.IsBack) != 0, IsPreset = (how & Token.IsPreset) != 0 });
            }
            // The statement, then what its parameters are declared as, which their own types say already.
            if (procedure.Length == 0)
            {
                back = [.. given.Skip(2).Where(each => each.IsBack)];
                session!.Execute((string)given[0].Value!, [.. given.Skip(2).Select(each => (each.Name!, each.Type, each.Value))], this);
                status = session.LastError;
                back = [.. back.Select(each => each with { Value = session.Variable(each.Name!).Value })];
            }
            else if (session!.Call(procedure, given, this) is { } ended)
            {
                status = ended.Status;
                back = [.. ended.Back.Select(each => each.Given with { Value = Conversions.To(each.Left.Value, each.Left.Type, each.Given.Type) })];
            }
            isMore = isOther && !session.IsEnded;
        }
        catch (Exception e) when (e is not (IOException or SocketException or ObjectDisposedException))
        {
            session!.Fail(e, this);
        }
        if (status is { } returned)
        {
            // Of one that an error ended nothing comes back, as a client tells by its not being there.
            answer!.Bytes(Token.ReturnStatus).Int(unchecked((uint)returned));
            for (int i = 0; i < back.Count; i++)
            {
                answer.Bytes(Token.ReturnValue).Short(i).Text(back[i].Name ?? string.Empty).Bytes(1).Int(0).Short(1).Type(back[i].Type, isNull: true).Value(back[i].Value, back[i].Type, isNull: true);
            }
        }
        answer!.Done(Token.DoneProcedure, isMore ? Token.More : 0, 0, 0);
        return isMore;
    }

    public void Fields(IReadOnlyList<Field> fields, bool withKeys)
    {
        const int Nullable = 0x01, Updatable = 0x08, Identity = 0x10;
        (this.fields, isSelect) = (fields, true);
        answer!.Bytes(Token.Columns).Short(fields.Count);
        foreach (Field each in fields)
        {
            bool isIdentity = each.From.IsIdentity;
            const uint IsStamp = 80;
            answer.Int(each.Type.Kind == SqlKind.RowVersion ? IsStamp : 0).Short((IsNull(each) ? Nullable : 0) | (isIdentity ? Identity : each.From.Column is not null ? Updatable : 0)).Kind(each).Text(each.Name);
        }
        if (!withKeys)
        {
            return;
        }
        List<Table> tables = [.. fields.Select(each => each.From.Table).OfType<Table>().Distinct()];
        if (tables.Count > 0)
        {
            answer.Whole(Token.TableNames, all => tables.ForEach(each => (each.Schema == InSchema.Usual ? all.Bytes(1) : all.Bytes(2).LongText(each.Schema)).LongText(each.Bare)));
        }
        answer.Whole(Token.ColumnInfo, all =>
        {
            for (int i = 0; i < fields.Count; i++)
            {
                Bound from = fields[i].From;
                bool isRenamed = from.Column is { } column && column.Name != fields[i].Name;
                all.Bytes((byte)(i + 1), (byte)(from.Table is null ? 0 : tables.IndexOf(from.Table) + 1), (byte)((from.Column is null ? Token.IsExpression : 0) | (from.Column is not null && from.Table!.IsKey(from.Column.Name) ? Token.IsKey : 0) | (fields[i].IsHidden ? Token.IsHidden : 0) | (isRenamed ? Token.IsRenamed : 0)));
                if (isRenamed)
                {
                    all.Text(from.Column!.Name);
                }
            }
        });
    }

    private static bool IsNull(Field field) => field.From.IsNull;

    public void Row(IReadOnlyList<object?> row)
    {
        answer!.Bytes(Token.Row);
        try
        {
            for (int i = 0; i < row.Count; i++)
            {
                if (fields[i].From.IsVariant)
                {
                    answer.Variant(row[i]);
                    continue;
                }
                answer.Value(row[i], fields[i].Type, IsNull(fields[i]));
            }
        }
        catch (Exception e) when (e is not IOException)
        {
            // Half a row is on its way: nothing said after it would be understood, so the connection ends.
            throw new IOException(e.Message, e);
        }
    }

    public void Done(long? count)
    {
        answer!.Done(done, Token.More | (count is null ? 0 : Token.Counts), isSelect ? Token.Selected : 0, count ?? 0);
        isSelect = false;
    }

    public void Fault(SqlFault fault)
    {
        const int Terminated = 3621;
        // One that stopped as its client asked is answered with that alone.
        if (fault.Number != SqlFault.Stopped)
        {
            answer!.Told(fault.Number, fault.Grade, fault.Message, fault.Line, fault.Procedure, fault.State);
            foreach (SqlFault then in fault.Then)
            {
                answer.Told(then.Number, then.Grade, then.Message, fault.Line);
            }
            if (fault.IsTerminated)
            {
                answer.Told(Terminated, 0, "The statement has been terminated.");
            }
        }
        answer!.Done(done, Token.More | Token.Failed, isSelect ? Token.Selected : 0, 0);
        isSelect = false;
    }

    public void Said(string text, int number = 0, byte grade = 0) => answer!.Told(number, grade, text);

    public void Begun()
    {
        transaction = transaction != 0 ? transaction : (ulong)Random.Shared.NextInt64(1, long.MaxValue);
        answer!.Change(Token.Begun, BitConverter.GetBytes(transaction), []);
    }

    public void Committed()
    {
        answer!.Change(Token.Committed, [], BitConverter.GetBytes(transaction));
        transaction = 0;
    }

    public void Undone()
    {
        answer!.Change(Token.RolledBack, [], BitConverter.GetBytes(transaction));
        transaction = 0;
    }
}
