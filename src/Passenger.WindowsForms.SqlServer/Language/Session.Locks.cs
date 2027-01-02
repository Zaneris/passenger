using System.Security.Cryptography;
using System.Text;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace Passenger.WindowsForms.SqlServer.Language;

/// <summary>Locks an app names itself (sp_getapplock), by which one of several programs at a time does what the others wait for, as Entity Framework
/// brings a database up to date: each a file held open, which its process lets go of however it ends.</summary>
internal sealed partial class Session
{
    private const string GetLock = "sp_getapplock", LetGoOfLock = "sp_releaseapplock";

    private readonly Dictionary<string, (FileStream File, int Times)> locks = new(StringComparer.Ordinal);

    private static bool IsOfLocks(string procedure) => procedure.Equals(GetLock, StringComparison.OrdinalIgnoreCase) || procedure.Equals(LetGoOfLock, StringComparison.OrdinalIgnoreCase);

    /// <summary>Takes one or lets it go; what the procedure returns: 0 for one had at once, 1 for one waited for, -1 for one not had in time.</summary>
    private long Lock(string procedure, IReadOnlyList<Argument> given)
    {
        string? Given(string name) => given.FirstOrDefault(each => name.Equals(each.Name, StringComparison.OrdinalIgnoreCase))?.Value?.ToString();
        bool isTaken = procedure.Equals(GetLock, StringComparison.OrdinalIgnoreCase);
        if (Given("@Resource") is not { Length: > 0 } resource || !"Session".Equals(Given("@LockOwner"), StringComparison.OrdinalIgnoreCase) || isTaken && !"Exclusive".Equals(Given("@LockMode"), StringComparison.OrdinalIgnoreCase)
            || given.Any(each => each.Name?.ToUpperInvariant() is not ("@RESOURCE" or "@LOCKOWNER" or "@LOCKMODE" or "@LOCKTIMEOUT")))
        {
            throw Refusals.Unanswered(procedure);
        }
        string name = $"{Database.ToUpperInvariant()}/{resource}";
        bool isHeld = locks.TryGetValue(name, out (FileStream File, int Times) held);
        if (!isTaken)
        {
            if (!isHeld)
            {
                throw new SqlFault(1223, $"Cannot release the application lock (Database Principal: 'public', Resource: '{resource}') because it is not currently held.") { IsRunning = true };
            }
            LetGo(name, held);
            return 0;
        }
        if (isHeld)
        {
            locks[name] = held with { Times = held.Times + 1 };
            return 0;
        }
        const int Apart = 50;
        string file = Path.Combine(instance.Folder, $"{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name)))[..16]}.lock");
        long left = long.TryParse(Given("@LockTimeout"), out long most) && most >= 0 ? most : long.MaxValue;
        for (bool isWaited = false; ; isWaited = true)
        {
            try
            {
                locks[name] = (new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None), 1);
                return isWaited ? 1 : 0;
            }
            catch (IOException) when (left > 0)
            {
                store.Heed();
                Thread.Sleep(Apart);
                left -= Apart;
            }
            catch (IOException)
            {
                return -1;
            }
        }
    }

    private void LetGo(string name, (FileStream File, int Times) held)
    {
        if (held.Times > 1)
        {
            locks[name] = held with { Times = held.Times - 1 };
            return;
        }
        held.File.Dispose();
        _ = locks.Remove(name);
    }

    private void LetGoOfAll()
    {
        foreach ((FileStream file, _) in locks.Values)
        {
            file.Dispose();
        }
        locks.Clear();
    }
}
