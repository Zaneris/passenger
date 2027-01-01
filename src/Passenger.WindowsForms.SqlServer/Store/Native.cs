using System.Reflection;
using System.Runtime.InteropServices;

namespace Passenger.WindowsForms.SqlServer.Store;

/// <summary>The functions of SQLite's own library this server calls (sqlite.org/c3ref), by their names there.</summary>
internal static unsafe partial class Native
{
    private const string Library = "e_sqlite3";

    static Native() => NativeLibrary.SetDllImportResolver(typeof(Native).Assembly, Found);

    /// <summary>Finds the library as .NET does, the app's own before ours, and else where a build for no one system has it for each.</summary>
    private static nint Found(string name, Assembly assembly, DllImportSearchPath? within)
    {
        if (name != Library)
        {
            return 0;
        }
        if (NativeLibrary.TryLoad(name, assembly, within, out nint found))
        {
            return found;
        }
        (string system, string ending) = OperatingSystem.IsMacOS() ? ("osx", "dylib") : ("linux", "so");
        string processor = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64";
        return NativeLibrary.Load(Path.Combine(Path.GetDirectoryName(assembly.Location) is { Length: > 0 } beside ? beside : AppContext.BaseDirectory, "runtimes", $"{system}-{processor}", "native", $"lib{Library}.{ending}"));
    }

    public const int Ok = 0, Failed = 1, Busy = 5, Interrupted = 9, Constraint = 19, NotADatabase = 26, Row = 100, Done = 101;

    /// <summary>What can be asked of a database's file, and of a connection.</summary>
    public const int HasMoved = 20, Deferred = 10;

    public const int ReadWrite = 0x2, Create = 0x4, NoMutex = 0x8000, Utf8 = 1, Deterministic = 0x800;

    public const int Integer = 1, Real = 2, Text = 3, Blob = 4;

    /// <summary>Has SQLite copy what it is given before the call comes back.</summary>
    public static readonly nint Copied = -1;

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int sqlite3_open_v2(string file, out nint database, int flags, nint system);

    [LibraryImport(Library)]
    public static partial int sqlite3_close_v2(nint database);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint sqlite3_backup_init(nint to, string toName, nint from, string fromName);

    [LibraryImport(Library)]
    public static partial int sqlite3_backup_step(nint backup, int pages);

    [LibraryImport(Library)]
    public static partial int sqlite3_backup_finish(nint backup);

    [LibraryImport(Library)]
    public static partial int sqlite3_extended_result_codes(nint database, int on);

    [LibraryImport(Library)]
    public static partial int sqlite3_extended_errcode(nint database);

    [LibraryImport(Library)]
    public static partial nint sqlite3_errmsg(nint database);

    [LibraryImport(Library)]
    public static partial long sqlite3_changes64(nint database);

    [LibraryImport(Library)]
    public static partial int sqlite3_get_autocommit(nint database);

    [LibraryImport(Library)]
    public static partial int sqlite3_file_control(nint database, nint name, int what, out int answer);

    [LibraryImport(Library)]
    public static partial int sqlite3_db_status(nint database, int what, out int now, out int most, int reset);

    [LibraryImport(Library)]
    public static partial int sqlite3_stmt_readonly(nint statement);

    [LibraryImport(Library)]
    public static partial int sqlite3_prepare_v2(nint database, byte* sql, int length, out nint statement, out byte* rest);

    [LibraryImport(Library)]
    public static partial int sqlite3_step(nint statement);

    [LibraryImport(Library)]
    public static partial int sqlite3_reset(nint statement);

    [LibraryImport(Library)]
    public static partial int sqlite3_clear_bindings(nint statement);

    [LibraryImport(Library)]
    public static partial int sqlite3_finalize(nint statement);

    [LibraryImport(Library)]
    public static partial int sqlite3_bind_int64(nint statement, int at, long value);

    [LibraryImport(Library)]
    public static partial int sqlite3_bind_double(nint statement, int at, double value);

    [LibraryImport(Library)]
    public static partial int sqlite3_bind_text(nint statement, int at, byte* text, int length, nint freed);

    [LibraryImport(Library)]
    public static partial int sqlite3_bind_blob(nint statement, int at, byte* bytes, int length, nint freed);

    [LibraryImport(Library)]
    public static partial int sqlite3_bind_null(nint statement, int at);

    [LibraryImport(Library)]
    public static partial int sqlite3_column_count(nint statement);

    [LibraryImport(Library)]
    public static partial nint sqlite3_column_value(nint statement, int at);

    [LibraryImport(Library)]
    public static partial int sqlite3_value_type(nint value);

    [LibraryImport(Library)]
    public static partial long sqlite3_value_int64(nint value);

    [LibraryImport(Library)]
    public static partial double sqlite3_value_double(nint value);

    [LibraryImport(Library)]
    public static partial byte* sqlite3_value_text(nint value);

    [LibraryImport(Library)]
    public static partial byte* sqlite3_value_blob(nint value);

    [LibraryImport(Library)]
    public static partial int sqlite3_value_bytes(nint value);

    [LibraryImport(Library)]
    public static partial void sqlite3_result_int64(nint context, long value);

    [LibraryImport(Library)]
    public static partial void sqlite3_result_double(nint context, double value);

    [LibraryImport(Library)]
    public static partial void sqlite3_result_text(nint context, byte* text, int length, nint freed);

    [LibraryImport(Library)]
    public static partial void sqlite3_result_blob(nint context, byte* bytes, int length, nint freed);

    [LibraryImport(Library)]
    public static partial void sqlite3_result_null(nint context);

    [LibraryImport(Library)]
    public static partial void sqlite3_result_error(nint context, byte* text, int length);

    [LibraryImport(Library)]
    public static partial nint sqlite3_user_data(nint context);

    [LibraryImport(Library)]
    public static partial nint sqlite3_aggregate_context(nint context, int bytes);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int sqlite3_create_function_v2(nint database, string name, int arguments, int flags, nint held, delegate* unmanaged<nint, int, nint*, void> called, delegate* unmanaged<nint, int, nint*, void> step, delegate* unmanaged<nint, void> final, delegate* unmanaged<nint, void> freed);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int sqlite3_create_collation_v2(nint database, string name, int flags, nint held, delegate* unmanaged<nint, int, byte*, int, byte*, int> compares, delegate* unmanaged<nint, void> freed);

    [LibraryImport(Library)]
    public static partial int sqlite3_busy_handler(nint database, delegate* unmanaged<nint, int, int> waits, nint held);

    [LibraryImport(Library)]
    public static partial void sqlite3_progress_handler(nint database, int steps, delegate* unmanaged<nint, int> asked, nint held);
}
