using Passenger.App;
using Passenger.App.Database;
using Passenger.TestTables;

namespace Passenger.UnitTests;

/// <summary>A console's SQL split into what runs, as each database reads it: a semicolon inside a string, a quoted name, a
/// comment or a dollar quote ends nothing, a routine's body is one statement, and SQL Server's GO ends a batch; what each
/// run does to its database, which read-only and production connections hold it to; a DuckDB statement's relative paths
/// where it reads files made the open folder's; the parameters each database's driver
/// takes in it; the names its connection's schema does not hold; each database's plan read as one tree; its layout by
/// Reformat Code, comments and strings kept; rows written as each database's inserts; what an import makes of a file's
/// text: a new column's type, a value of a column's type, and which column each of the file's goes into; a tunnel's
/// host as ssh's configuration and known hosts files say of it; and two schemas compared into the script that makes one
/// as the other is, in each database's SQL, and a schema laid out as a diagram.</summary>
public sealed class SqlTextTests
{
    [Fact]
    public void Each_databases_statements_are_split_where_its_own_reader_ends_them()
    {
        Cases.Each(new (string Holds, DatabaseKind Kind, string Sql, string[] Runs)[]
        {
            ("statements end at their semicolons, blank ones passed over, the last with the string it ends in", DatabaseKind.Sqlite,
                "SELECT 1;\n;\n  SELECT 2 ;SELECT 3 = 'x' -- y", ["SELECT 1", "SELECT 2", "SELECT 3 = 'x'"]),
            ("a semicolon in a string, a quoted name or a comment ends nothing", DatabaseKind.Postgres,
                "SELECT 'a;b', \"c;d\" -- e;f\nFROM t /* g; /* nested; */ h; */; SELECT 2",
                ["SELECT 'a;b', \"c;d\" -- e;f\nFROM t /* g; /* nested; */ h; */", "SELECT 2"]),
            ("PostgreSQL's dollar quotes hold a function's body, a parameter's $1 does not", DatabaseKind.Postgres,
                "CREATE FUNCTION f() RETURNS int AS $body$ SELECT 1; $body$ LANGUAGE sql; SELECT $1;",
                ["CREATE FUNCTION f() RETURNS int AS $body$ SELECT 1; $body$ LANGUAGE sql", "SELECT $1"]),
            ("MySQL's # comments, backticks and backslash escapes, and a routine's BEGIN … END with its IF", DatabaseKind.MySql,
                "SELECT 'it\\'s;' # x;\n, `a;b`; CREATE PROCEDURE p() BEGIN IF 1 THEN SELECT 1; END IF; SELECT 2; END; SELECT 3",
                ["SELECT 'it\\'s;' # x;\n, `a;b`", "CREATE PROCEDURE p() BEGIN IF 1 THEN SELECT 1; END IF; SELECT 2; END", "SELECT 3"]),
            ("SQL Server runs each batch between GO lines whole, its brackets quoting, a GO in a word or a string no batch's end",
                DatabaseKind.SqlServer, "DECLARE @n int = 1;\nSELECT [a;GO], 'GO' AS x, @n;\nGO\nSELECT 2;\n  go  \n",
                ["DECLARE @n int = 1;\nSELECT [a;GO], 'GO' AS x, @n;", "SELECT 2;"]),
            ("a transaction's BEGIN opens no block", DatabaseKind.SqlServer,
                "CREATE PROCEDURE p AS BEGIN BEGIN TRAN; UPDATE t SET a = 1; COMMIT; END\nGO", ["CREATE PROCEDURE p AS BEGIN BEGIN TRAN; UPDATE t SET a = 1; COMMIT; END"]),
            ("ClickHouse's # comments, backticks with backslash escapes and backslash escapes in strings", DatabaseKind.ClickHouse,
                "SELECT 'a\\';b', `c\\`;d` # e;f\nFROM t; SELECT 2", ["SELECT 'a\\';b', `c\\`;d` # e;f\nFROM t", "SELECT 2"]),
            ("Snowflake's // comments and $$ strings", DatabaseKind.Snowflake,
                "SELECT $$a;b$$ // c;d\n; SELECT 'e\\';f'", ["SELECT $$a;b$$ // c;d", "SELECT 'e\\';f'"]),
            ("DuckDB's nested comments and a path read as a string", DatabaseKind.DuckDb,
                "SELECT * FROM 'data/a;b.csv' /* x; /* y; */ z; */; SELECT 2", ["SELECT * FROM 'data/a;b.csv' /* x; /* y; */ z; */", "SELECT 2"]),
            ("MongoDB's shell: a statement ends at its line unless the next goes on with a chained call, a string's or comment's semicolon ending nothing",
                DatabaseKind.MongoDb, "db.orders.find({ n: 'a;b' }) // c;d\n  .sort({ n: 1 })\ndb.orders.countDocuments({}); db.x.drop()",
                ["db.orders.find({ n: 'a;b' }) // c;d\n  .sort({ n: 1 })", "db.orders.countDocuments({})", "db.x.drop()"]),
            ("Redis's commands a line each, a # line a comment and a blank one passed over, a # in a word its own", DatabaseKind.Redis,
                "# seed\n  SET a \"x;y\"\n\nHSET h #f 1\n", ["SET a \"x;y\"", "HSET h #f 1"]),
            ("MySQL's -- begins a comment only before white space, and what its /*! */ holds is a statement's, run with it", DatabaseKind.MySql,
                "UPDATE accounts SET balance=10--1 WHERE id=1; -- note\n/*!40101 SET NAMES utf8 */;\nSELECT 1 /*! INTO OUTFILE 'x' */",
                ["UPDATE accounts SET balance=10--1 WHERE id=1", "/*!40101 SET NAMES utf8 */", "SELECT 1 /*! INTO OUTFILE 'x' */"]),
        }, row => Assert.Equal(row.Runs, SqlText.Runs(row.Sql, row.Kind)), row => row.Holds);
        // The statement at a long script's caret, read from a start standing before what changed, is the whole script's.
        foreach (DatabaseKind kind in (DatabaseKind[])[DatabaseKind.Postgres, DatabaseKind.MySql, DatabaseKind.SqlServer])
        {
            Random random = new(2406 + (int)kind);
            string[] parts = ["SELECT 1;", " -- a; b\n", "'c;d'", "/* e; */", "\n", "INSERT INTO t VALUES ('f');", " BEGIN", " END;", ";", "x", "\nGO\n", "# g;\n"];
            Passenger.Text.TextDocument script = new(string.Concat(Enumerable.Range(0, 2000).Select(_ => parts[random.Next(parts.Length)])));
            SqlPlaces places = SqlPlaces.Of(script);
            for (int step = 0; step < 400; step++)
            {
                if (step % 2 == 0)
                {
                    int at = random.Next(script.Snapshot.Length + 1);
                    script.Rewrite(at, Math.Min(random.Next(6), script.Snapshot.Length - at), parts[random.Next(parts.Length)]);
                }
                string whole = script.Snapshot.ToString();
                int caret = random.Next(whole.Length + 1);
                (int from, string read) = places.Around(caret, kind);
                (int Start, int End)? near = SqlText.At(read, kind, caret - from) is { } found ? (found.Start + from, found.End + from) : null;
                (int Start, int End)? wholeAt = SqlText.At(whole, kind, caret);
                Assert.True(whole.AsSpan(from).StartsWith(read) && near == wholeAt,
                    $"{kind}, seed {2406 + (int)kind}, step {step}: the statement at {caret} read from {from} is {near}, the whole script's {wholeAt}");
            }
        }
        Cases.Each(new (string Holds, string Sql, int Caret, string? At)[]
        {
            ("the statement the caret stands in", "SELECT 1;\nSELECT 2;\nSELECT 3;", 12, "SELECT 2;"),
            ("the one the caret follows on its line", "SELECT 1;  \nSELECT 2;", 11, "SELECT 1;"),
            ("else the next, past a blank line", "SELECT 1;\n\n  SELECT 2;", 10, "SELECT 2;"),
            ("the last where the caret is past it", "SELECT 1;\nSELECT 2;\n\n", 20, "SELECT 2;"),
            ("none in a file of comments", "-- nothing\n/* here */", 3, null),
        }, row => Assert.Equal(row.At, SqlText.At(row.Sql, DatabaseKind.Postgres, row.Caret) is { } at ? row.Sql[at.Start..at.End] : null), row => row.Holds);
        Cases.Each(new (string Holds, DatabaseKind Kind, string Sql, SqlEffect Effect)[]
        {
            ("a query reads, its keywords as names and a row lock changing nothing", DatabaseKind.Postgres,
                "SELECT comment, t.update, x AS delete FROM t WHERE copy = 'DROP' ORDER BY load DESC FOR UPDATE", SqlEffect.Reads),
            ("an UPDATE, DELETE or INSERT changes data, and a MySQL REPLACE() or INSERT() call does not", DatabaseKind.MySql,
                "SELECT REPLACE(name, 'a', 'b'), INSERT(name, 1, 1, 'x') FROM t; UPDATE t SET a = 1", SqlEffect.ChangesData),
            ("DDL and TRUNCATE change the schema", DatabaseKind.Sqlite, "CREATE TABLE t (a int); TRUNCATE t", SqlEffect.ChangesSchema),
            ("a data-modifying CTE changes data", DatabaseKind.Postgres, "WITH gone AS (DELETE FROM t RETURNING *) SELECT * FROM gone", SqlEffect.ChangesData),
            ("EXPLAIN reads, and runs what it ANALYZEs", DatabaseKind.Postgres, "EXPLAIN DELETE FROM t; EXPLAIN (ANALYZE, BUFFERS) SELECT 1", SqlEffect.Reads),
            ("EXPLAIN ANALYZE of a DELETE changes data", DatabaseKind.Postgres, "EXPLAIN ANALYZE DELETE FROM t", SqlEffect.ChangesData),
            ("a SQL Server batch's statements without semicolons, and SELECT INTO making a table", DatabaseKind.SqlServer,
                "DECLARE @n int = 1\nIF @n > 0 SELECT a INTO copied FROM t", SqlEffect.ChangesSchema),
            ("a SQL Server batch's UPDATE after a SELECT", DatabaseKind.SqlServer, "SELECT 1\nUPDATE t SET a = 2", SqlEffect.ChangesData),
            ("a session's SET and a transaction's statements change nothing", DatabaseKind.Postgres, "SET search_path TO app; BEGIN; COMMIT", SqlEffect.Transaction),
            ("MySQL's SET GLOBAL changes the server", DatabaseKind.MySql, "SET GLOBAL max_connections = 10", SqlEffect.ChangesSchema),
            ("a statement of a kind not known may change data", DatabaseKind.Postgres, "FROBNICATE t", SqlEffect.ChangesData),
            ("MongoDB's call on a collection named in a string reads as the call it makes, whatever its filter's words", DatabaseKind.MongoDb,
                "db.getCollection('orders').find({ op: 'deleteMany' })", SqlEffect.Reads),
            ("MongoDB's pipeline writing out with $out changes data", DatabaseKind.MongoDb, "db.orders.aggregate([{ $match: {} }, { \"$out\": 'copy' }])", SqlEffect.ChangesData),
            ("MongoDB's $out written with an escape is the stage its reader decodes", DatabaseKind.MongoDb, "db.orders.aggregate([{ \"\\u0024out\": \"archive\" }])",
                SqlEffect.ChangesData),
            ("MongoDB's pipeline writing nothing out reads", DatabaseKind.MongoDb, "db.orders.aggregate([{ $match: { qty: { $gt: 1 } } }, { $group: { _id: '$sku' } }])",
                SqlEffect.Reads),
            ("MongoDB's index made changes the schema", DatabaseKind.MongoDb, "db.orders.createIndex({ name: 1 })", SqlEffect.ChangesSchema),
            ("runCommand reads only for a command known to", DatabaseKind.MongoDb, "db.runCommand({ ping: 1 })", SqlEffect.Reads),
            ("Cosmos DB's SQL only reads", DatabaseKind.CosmosDb, "SELECT * FROM c WHERE c.op = 'DELETE'", SqlEffect.Reads),
            ("DynamoDB's PartiQL reads as SQL does: its UPDATE changes data", DatabaseKind.DynamoDb, "UPDATE \"orders\" SET qty = 0 WHERE id = '1'", SqlEffect.ChangesData),
            ("Cassandra's CQL reads as SQL does, a line after // a comment", DatabaseKind.Cassandra, "// DROP TABLE orders\nSELECT * FROM orders", SqlEffect.Reads),
            ("Redis's read of a key named as a command reads", DatabaseKind.Redis, "HGET DEL field", SqlEffect.Reads),
            ("Redis's write, and one it does not know, change data", DatabaseKind.Redis, "frobnicate x", SqlEffect.ChangesData),
            ("CONFIG GET reads and CONFIG SET or FLUSHDB change the server", DatabaseKind.Redis, "CONFIG SET maxmemory 1mb", SqlEffect.ChangesSchema),
            ("SLOWLOG GET reads and SLOWLOG RESET changes the server, as LATENCY RESET", DatabaseKind.Redis, "SLOWLOG RESET", SqlEffect.ChangesSchema),
            ("a sequence's next value taken changes data, which no rollback gives back", DatabaseKind.SqlServer, "SELECT NEXT VALUE FOR dbo.numbers", SqlEffect.ChangesData),
            ("PostgreSQL's nextval changes data", DatabaseKind.Postgres, "SELECT nextval('orders_id_seq')", SqlEffect.ChangesData),
            ("MySQL's executable comment runs: INTO OUTFILE in one writes a file", DatabaseKind.MySql, "SELECT 1 /*! INTO OUTFILE '/tmp/demo.txt' */ FROM DUAL",
                SqlEffect.ChangesData),
        }, row => Assert.Equal(row.Effect, SqlText.EffectOf(row.Sql, row.Kind)), row => row.Holds);
        // Each engine's queries as they are commonly written, which read; and what is none, however it stands in its text.
        Cases.Each(new (DatabaseKind Kind, string[] Reads, string[] Not)[]
        {
            (DatabaseKind.SqlServer,
                ["SELECT TOP (5) WITH TIES id, [update], \"delete\" FROM dbo.orders o WITH (NOLOCK) WHERE o.name LIKE N'DROP%' ORDER BY id DESC OFFSET 5 ROWS FETCH NEXT 10 ROWS ONLY",
                    "WITH a AS (SELECT 1 AS x) SELECT * FROM a INNER MERGE JOIN b ON a.x = b.x OPTION (MERGE JOIN, USE HINT('FORCE_LEGACY_CARDINALITY_ESTIMATION'), RECOMPILE)",
                    "SELECT comment, security, refresh, 1e5, 1.5E-3, 0x1F, $5, CASE WHEN a = 1 THEN 2 ELSE 3 END FROM t -- DELETE\r\nWHERE 1 = 1 /* DROP */",
                    "SELECT * FROM orders FOR SYSTEM_TIME FROM '2020' TO '2021' FOR JSON PATH", "(SELECT 1) UNION ALL (SELECT 2)"],
                ["SELECT 1 COMMIT SET NOCOUNT ON DELETE FROM dbo.t", "SELECT 1 a, 2 b DELETE t", "SELECT 1 AS a UPDATE t SET a = 1", "SELECT 1eDELETE FROM t", "SELECT 1.eDELETE FROM t",
                    "SELECT 1.DELETE FROM t", "SELECT 0xINSERT INTO t VALUES (1)", "SELECT 1\u200bDELETE\u200bt", "SELECT id ignore INTO copied FROM t", "SELECT 1 ROLLBACK", "SELECT 1 BEGIN TRAN",
                    "SELECT 1abc", "SELECT 1 EXEC sp_who", "sp_who", "[sp_who]", "dbo.clean", "EXEC ('DELETE FROM t') AT other", "SELECT 1 EXECUTE AS USER = 'dbo'", "SELECT 1 SET IDENTITY_INSERT t ON",
                    "SELECT * FROM OPENROWSET('SQLNCLI', 'x', 'DELETE FROM t')", "SELECT * FROM OPENQUERY(other, 'DELETE FROM t')", "SELECT * FROM OPENDATASOURCE('a', 'b').c.d.e",
                    "SELECT 1 DBCC FREEPROCCACHE", "SELECT 1 KILL 51", "SELECT 1 MERGE t USING s ON 1 = 1 WHEN MATCHED THEN DELETE;", "SELECT 1 DISABLE TRIGGER ALL ON t", "SELECT 1 WAITFOR DELAY '1:00'"]),
            (DatabaseKind.MySql,
                ["SELECT 'it''s' || \"a\" FROM `update` # DELETE\nWHERE a = 1 -- DROP", "SHOW FULL TABLES", "DESCRIBE orders", "EXPLAIN FORMAT=JSON SELECT 1", "SELECT /*+ MAX_EXECUTION_TIME(5) */ 10--1",
                    "SELECT INSERT(a, 1, 1, 'x'), REPLACE(a, 'b', 'c'), t.update FROM t FOR UPDATE", "SELECT a FROM t LOCK IN SHARE MODE"],
                ["SELECT 1 -- \r ' \n ; COMMIT; DELETE FROM t -- '", "SELECT 1 AS \"\\\"; COMMIT; DELETE FROM t; -- \"", "SELECT '\\'; COMMIT; DELETE FROM t; -- '", "SELECT /*! 1 */ 2",
                    "SELECT 1 /*M! INTO OUTFILE '/x' */", "SELECT 1 /* /* */ ' */ ; DELETE FROM t -- '", "SELECT 1 INTO OUTFILE '/x'",
                    "SELECT 1 -- \r ' \n INTO OUTFILE '/x' -- '", "SELECT 1 -- \r ' \n ; SET GLOBAL max_connections = 1 -- '", "CALL clean()", "SELECT a AS CALL FROM t", "SELECT a AS delete FROM t", "SELECT 1, UPDATE t SET a = 1", "SET GLOBAL max_connections = 1", "SELECT 'open", "SELECT LOAD_FILE('/etc/passwd')"]),
            (DatabaseKind.ClickHouse, ["SELECT count() FROM orders", "SHOW TABLES"],
                ["INSERT INTO FUNCTION file('x.csv') SELECT 1", "/* a */ INSERT INTO FUNCTION url('http://x') SELECT 1", "KILL QUERY WHERE 1 = 1", "SELECT 1 AS 'x' KILL QUERY WHERE 1 = 1"]),
            (DatabaseKind.Postgres,
                ["SELECT 'C:\\files', $$it's; DELETE$$ FROM t WHERE a ->> 'update' = 'x' /* DROP */", "SHOW server_version", "TABLE t", "EXPLAIN DELETE FROM t"],
                ["SELECT '\\', ' ; COMMIT; DELETE FROM t; --'", "SELECT pg_terminate_backend(1)", "SELECT \"pg_terminate_backend\"(1)", "SELECT U&\"pg\\005fterminate_backend\"(1)",
                    "SELECT * FROM dblink('x', 'DELETE FROM t') AS a(b int)", "SELECT set_config('transaction_read_only', 'off', true)", "CALL clean()", "SELECT id ignore INTO copied FROM t",
                    "SELECT pg_catalog.lo_export(1, '/x')", "SELECT pg_catalog.\"lo_export\" /* ( */ (1, '/x')", "SELECT pg_reload_conf\n-- a\n()", "SELECT dblink_exec('x', 'DELETE FROM t')",
                    "SELECT pg_read_file('/etc/passwd')", "SELECT a AS call FROM t", "SELECT call, a FROM t", "SELECT a, CALL clean()", "COPY t TO PROGRAM 'x'", "COPY (SELECT 1) TO '/x'", "COPY t FROM '/x'", "/* a */ COPY t TO PROGRAM 'x'", "DO $$ BEGIN DELETE FROM t; END $$"]),
            (DatabaseKind.Snowflake, ["SELECT 'it\\'s' -- DROP\nFROM t", "SHOW TABLES", "DESCRIBE TABLE t"],
                ["SELECT SYSTEM$CANCEL_QUERY('a')", "SHOW TABLES ->> UNDROP TABLE t", "WITH p AS PROCEDURE () RETURNS INT AS 'x' CALL p()", "WITH p AS PROCEDURE () RETURNS INT AS $$x$$ /* a */ CALL p()", "EXECUTE IMMEDIATE 'DELETE FROM t'", "PUT file:///x @~"]),
            (DatabaseKind.Redshift, ["SELECT a FROM t LIMIT 5", "SELECT comment, a AS delete, t.update, t.call, \"call\" FROM t"], ["SELECT '\\', ' ; DELETE FROM t; --'", "UNLOAD ('SELECT 1') TO 's3://x'", "CALL clean()"]),
            (DatabaseKind.Cassandra, ["SELECT * FROM orders // DROP\nWHERE id = 1"], ["BEGIN BATCH DELETE FROM t WHERE a = 1; APPLY BATCH", "SELECT 1 /* /* */ ' */ ; DELETE FROM t -- '"]),
            (DatabaseKind.DynamoDb, ["SELECT * FROM \"orders\" WHERE id = '1'"], ["INSERT INTO \"orders\" VALUE {'id': '1'}", "DELETE FROM \"orders\" WHERE id = '1'"]),
            (DatabaseKind.MongoDb,
                ["db.orders.find({ name: /\"drop\"/, 'op': 'deleteMany' }).sort({ a: 1 }).limit(5)", "show collections", "db.runCommand({ ping: 1 })",
                    "db.orders.aggregate([{ $lookup: { from: 'a', pipeline: [{ $match: {} }], as: 'b' } }, { $facet: { c: [{ $count: 'n' }] } }])"],
                ["db.c.aggregate([{ $match: { a: /\"/ } }, { $out: \"users\" }])", "db.c.aggregate([{ $match: { a: /'/ } }, { $merge: { into: 'users' } }])", "db.c.aggregate([{ '\\u0024out': 'users' }])",
                    "db.c.aggregate([{ $unionWith: { coll: 'a', pipeline: [{ $out: 'b' }] } }])", "db.c.aggregate([{ $facet: { a: [{ $newStage: 1 }] } }])", "db.c.aggregate([{ $match: {}, $out: 'b' }])",
                    "db.c.find({ $where: 'sleep(1)' })", "db.c.aggregate([{ $project: { a: { $function: { body: 'x', args: [], lang: 'js' } } } }])", "db.runCommand({ drop: 'c' })",
                    "db.runCommand({ count: 'c', query: { $where: 'x' } })", "db['c'].deleteMany({})", "db.getCollection('c').drop()", "db.c.find(/x/).deleteMany({})"]),
        }, row =>
        {
            Assert.Equal([], row.Reads.Where(read => !SqlText.Runs(read, row.Kind).All(run => SqlText.EffectOf(run, row.Kind) == SqlEffect.Reads)));
            Assert.Equal([], row.Not.Where(act => SqlText.Runs(act, row.Kind).All(run => SqlText.EffectOf(run, row.Kind) == SqlEffect.Reads)));
        }, row => $"{row.Kind}'s reads, and what is none");
        // A backslash before a quote, where the session's mode says what it is: surely read only once the mode is known.
        Cases.Each(new (DatabaseKind Kind, string Sql, bool Alone, bool Usual)[]
        {
            (DatabaseKind.MySql, "SELECT 'it\\'s' FROM t", false, true),
            (DatabaseKind.MySql, "SELECT '\\'; COMMIT; DELETE FROM t; -- '", false, true),
            (DatabaseKind.MySql, "SELECT '\\\\'; DELETE FROM t", false, false),
            (DatabaseKind.Postgres, "SELECT 'C:\\' FROM t", false, true),
            (DatabaseKind.Postgres, "SELECT E'it\\'s' FROM t", false, true),
            (DatabaseKind.Postgres, "SELECT a_E'\\'; DELETE FROM t; --'", false, false),
            (DatabaseKind.Postgres, "SELECT 1E'\\'; DELETE FROM t; --'", false, false),
            (DatabaseKind.Postgres, "SELECT 1 -- \r ' \n ; DELETE FROM t; --'", false, false),
        }, row => Assert.Equal((row.Alone, row.Usual), (Reads(row.Kind, row.Sql, false), Reads(row.Kind, row.Sql, true))), row => row.Sql);

        static bool Reads(DatabaseKind kind, string sql, bool usual) => SqlText.Runs(sql, kind).All(run => SqlText.EffectOf(run, kind, usual) == SqlEffect.Reads);
        // A table condition may neither leave the parentheses supplied by the grid nor hide the rest of its query.
        Cases.Each(new (DatabaseKind Kind, string Sql, bool Allowed)[]
        {
            (DatabaseKind.SqlServer, "DepartmentId = 3 AND ([Cancelled] = 0 OR [Cancelled] IS NULL)", true),
            (DatabaseKind.Sqlite, "Name IN ('a;b', 'x -- y', ')') AND Id BETWEEN 2 AND 5", true),
            (DatabaseKind.Postgres, "name LIKE $$a;--%$$", true),
            (DatabaseKind.MySql, "`order` IS NOT NULL", true),
            (DatabaseKind.ClickHouse, "item IN ('bolt', 'nut')", true),
            (DatabaseKind.DuckDb, "item IN (SELECT item FROM 'sales.csv' WHERE sold > 3)", true),
            (DatabaseKind.Netezza, "qty > 1 AND item IS NOT NULL", true),
            (DatabaseKind.Redshift, "qty BETWEEN 10 AND 20", true),
            (DatabaseKind.Snowflake, "name LIKE 'A%'", true),
            (DatabaseKind.Sqlite, "Id = 1; SELECT 2", false),
            (DatabaseKind.Sqlite, "Id = 1) UNION SELECT (2", false),
            (DatabaseKind.Sqlite, "Id = 1; DELETE FROM Products", false),
            (DatabaseKind.Sqlite, "Id = 1 --", false),
            (DatabaseKind.SqlServer, "Id = 1 /*", false),
            (DatabaseKind.SqlServer, "Id = 1\nGO\nSELECT 2", false),
            (DatabaseKind.SqlServer, "Id = NEXT VALUE FOR dbo.ids", false),
            (DatabaseKind.Postgres, "id = nextval('ids')", false),
            (DatabaseKind.MySql, "Id = 1 # trailing", false),
            (DatabaseKind.MySql, "Id = 1 /*! OR 2 */", false),
            (DatabaseKind.Snowflake, "Id = 1 // trailing", false),
            (DatabaseKind.Sqlite, "Name = 'unfinished", false),
            (DatabaseKind.MongoDb, "Id = 1", false),
            (DatabaseKind.Cassandra, "Id = 1", false),
            (DatabaseKind.DynamoDb, "Id = 1", false),
            (DatabaseKind.Redis, "Id = 1", false),
            (DatabaseKind.CosmosDb, "Id = 1", false),
        }, row => Assert.Equal(row.Allowed, SqlText.ReadCondition(row.Sql, row.Kind)), row => $"{row.Kind} table filter {row.Sql}");
        // Every kind of statement each engine running in Passenger's own process has, an agent's query taking the reads alone.
        Cases.Each(new (DatabaseKind Kind, SqlEffect Effect, string[] Statements)[]
        {
            (DatabaseKind.DuckDb, SqlEffect.Reads, ["SELECT 1", "WITH a AS (SELECT 1) SELECT * FROM a", "VALUES (1)", "TABLE t", "FROM t", "SUMMARIZE t",
                "PIVOT t ON x USING sum(y)", "UNPIVOT t ON a, b", "DESCRIBE t", "SHOW TABLES", "EXPLAIN SELECT 1", "PRAGMA table_info('t')", "PRAGMA show_tables",
                "PRAGMA version", "SELECT * FROM read_csv('/work/a.csv')", "SELECT * FROM query_table('t')"]),
            (DatabaseKind.DuckDb, SqlEffect.Session, ["SET threads = 1", "SET log_query_path = '/x'", "RESET threads", "SET VARIABLE v = 1", "USE memory",
                "PREPARE p AS SELECT 1", "DEALLOCATE p", "SELECT setseed(0.5)"]),
            (DatabaseKind.DuckDb, SqlEffect.Transaction, ["BEGIN", "BEGIN TRANSACTION", "COMMIT", "ROLLBACK", "ABORT"]),
            (DatabaseKind.DuckDb, SqlEffect.ChangesData, ["INSERT INTO t VALUES (1)", "UPDATE t SET a = 1", "DELETE FROM t", "MERGE INTO t USING s ON t.a = s.a WHEN MATCHED THEN DELETE",
                "COPY t TO '/x.csv'", "COPY t FROM '/x.csv'", "EXPORT DATABASE '/x'", "IMPORT DATABASE '/x'", "LOAD httpfs", "CALL pragma_version()", "EXECUTE p",
                "UPDATE EXTENSIONS", "FORCE CHECKPOINT", "SELECT * FROM query('SELECT 1')", "SELECT write_log('x')", "SELECT * FROM truncate_duckdb_logs()",
                "SELECT * FROM arrow_scan(1, 2, 3)", "SELECT * FROM json_execute_serialized_sql('x')", "SELECT nextval('s')"]),
            (DatabaseKind.DuckDb, SqlEffect.ChangesSchema, ["CREATE TABLE t (a INT)", "CREATE MACRO m(a) AS a", "CREATE SECRET s (TYPE s3)", "ALTER TABLE t ADD COLUMN b INT",
                "DROP TABLE t", "TRUNCATE t", "COMMENT ON TABLE t IS 'x'", "ATTACH '/x.duckdb' AS x", "DETACH x", "INSTALL httpfs", "FORCE INSTALL httpfs", "CHECKPOINT",
                "VACUUM", "ANALYZE", "SET GLOBAL threads = 1", "PRAGMA enable_profiling", "PRAGMA memory_limit = '1GB'", "PRAGMA import_database('/x')",
                "PRAGMA copy_database('a', 'b')", "SELECT * FROM enable_logging(storage := 'file')", "SELECT * FROM enable_profiling()", "SELECT * FROM checkpoint()",
                "SELECT * FROM disable_peg_parser()"]),
            (DatabaseKind.Sqlite, SqlEffect.Reads, ["SELECT 1", "WITH a AS (SELECT 1) SELECT * FROM a", "VALUES (1)", "EXPLAIN QUERY PLAN SELECT 1", "PRAGMA table_info(t)",
                "PRAGMA main.index_list(t)", "PRAGMA foreign_keys", "PRAGMA user_version", "PRAGMA integrity_check"]),
            (DatabaseKind.Sqlite, SqlEffect.Transaction, ["BEGIN", "BEGIN IMMEDIATE", "COMMIT", "END", "ROLLBACK", "SAVEPOINT a", "RELEASE a"]),
            (DatabaseKind.Sqlite, SqlEffect.ChangesData, ["INSERT INTO t VALUES (1)", "REPLACE INTO t VALUES (1)", "UPDATE t SET a = 1", "DELETE FROM t",
                "INSERT INTO t VALUES (1) ON CONFLICT DO NOTHING", "SELECT writefile('/x', 'y')", "SELECT readfile('/x')", "SELECT * FROM fsdir('/')", "SELECT edit('x')"]),
            (DatabaseKind.Sqlite, SqlEffect.ChangesSchema, ["CREATE TABLE t (a)", "CREATE VIRTUAL TABLE f USING fts5(a)", "ALTER TABLE t RENAME TO u", "DROP VIEW v",
                "ATTACH '/x.db' AS x", "DETACH x", "VACUUM", "VACUUM INTO '/x.db'", "REINDEX", "ANALYZE", "PRAGMA user_version = 7", "PRAGMA user_version(7)",
                "PRAGMA writable_schema(1)", "PRAGMA journal_mode(WAL)", "PRAGMA temp_store_directory('/tmp')", "PRAGMA optimize", "PRAGMA wal_checkpoint",
                "PRAGMA incremental_vacuum", "PRAGMA frobnicate", "SELECT load_extension('/x.dylib')", "SELECT fts3_tokenizer('t', x'00')"]),
        }, row => Assert.Equal([.. row.Statements.Select(_ => row.Effect)], row.Statements.Select(s => SqlText.EffectOf(s, row.Kind))),
            row => $"{row.Kind}'s statements that are {row.Effect}: {string.Join("; ", row.Statements.Where(s => SqlText.EffectOf(s, row.Kind) != row.Effect))} not");
        Cases.Each(new (string Holds, string Run, string[] Words)[]
        {
            ("redis-cli's words: a double quote's escapes read, a single quote's taken as written", "SET k \"a b\\n\\x41\" 'c\\d'", ["SET", "k", "a b\nA", "c\\d"]),
        }, row => Assert.Equal(row.Words, RedisCommands.Words(row.Run)), row => row.Holds);
        Cases.Each(new (string Holds, string Text, int Caret, (int, int) Word)[]
        {
            ("a key's word completion replaces runs to white space, its punctuation in it", "GET user:42 x", 8, (4, 11)),
        }, row => Assert.Equal(row.Word, RedisCommands.WordAt(row.Text, row.Caret)), row => row.Holds);
        Cases.Each(new (string Holds, DatabaseKind Kind, string Sql, SqlTransaction? Transaction)[]
        {
            ("COMMIT and its words", DatabaseKind.Postgres, "commit work;", SqlTransaction.Commit),
            ("PostgreSQL's END commits", DatabaseKind.Postgres, "END", SqlTransaction.Commit),
            ("SQL Server's ROLLBACK TRAN", DatabaseKind.SqlServer, "ROLLBACK TRAN", SqlTransaction.Rollback),
            ("a ROLLBACK TO a savepoint is no rollback of the transaction", DatabaseKind.Postgres, "ROLLBACK TO SAVEPOINT a", null),
            ("SQL Server's BEGIN opens a block, BEGIN TRAN a transaction", DatabaseKind.SqlServer, "BEGIN", null),
            ("START TRANSACTION", DatabaseKind.MySql, "START TRANSACTION", SqlTransaction.Begin),
            ("a COMMIT among other statements", DatabaseKind.Sqlite, "UPDATE t SET a = 1; COMMIT", null),
            ("Netezza's BEGIN begins and ROLLBACK rolls back a transaction", DatabaseKind.Netezza, "BEGIN", SqlTransaction.Begin),
            ("Netezza's ROLLBACK", DatabaseKind.Netezza, "ROLLBACK", SqlTransaction.Rollback),
            ("Netezza's END is no commit", DatabaseKind.Netezza, "END", null),
            ("SQL Server's BEGIN TRAN with its name", DatabaseKind.SqlServer, "BEGIN TRAN moves", SqlTransaction.Begin),
            ("SQL Server's BEGIN TRAN with a statement after it, nothing between them", DatabaseKind.SqlServer, "BEGIN TRAN\nUPDATE t SET a = 1", null),
        }, row => Assert.Equal(row.Transaction, SqlText.TransactionOf(row.Sql, row.Kind)), row => row.Holds);
        Cases.Each(new (string Holds, DatabaseKind Kind, string Sql, SqlTransaction? Unheld)[]
        {
            ("statements alone", DatabaseKind.Postgres, "UPDATE t SET a = 1; SELECT 1", null),
            ("a BEGIN with its COMMIT", DatabaseKind.MySql, "START TRANSACTION; UPDATE t SET a = 1; COMMIT", null),
            ("a BEGIN with PostgreSQL's END", DatabaseKind.Postgres, "BEGIN; UPDATE t SET a = 1; END", null),
            ("a BEGIN left open", DatabaseKind.Sqlite, "BEGIN; UPDATE t SET a = 1", SqlTransaction.Begin),
            ("a second BEGIN left open", DatabaseKind.Postgres, "BEGIN; DELETE FROM t; ROLLBACK; BEGIN; DELETE FROM t", SqlTransaction.Begin),
            ("a ROLLBACK to a savepoint ends nothing", DatabaseKind.Postgres, "BEGIN; SAVEPOINT s; DELETE FROM t; ROLLBACK TO s", SqlTransaction.Begin),
            ("a ROLLBACK with no BEGIN", DatabaseKind.MySql, "DELETE FROM t; ROLLBACK", SqlTransaction.Rollback),
            ("a COMMIT with no BEGIN loses nothing", DatabaseKind.Postgres, "DELETE FROM t; COMMIT", null),
            ("a transaction MySQL committed with a change of schema", DatabaseKind.MySql, "BEGIN; CREATE TABLE u (a INT)", null),
            ("a transaction a PREPARE TRANSACTION leaves for another session", DatabaseKind.Postgres, "BEGIN; DELETE FROM t; PREPARE TRANSACTION 'x'", null),
            ("SQL Server's batch left open", DatabaseKind.SqlServer, "BEGIN TRAN\nUPDATE t SET a = 1", SqlTransaction.Begin),
            ("SQL Server's batches, the last of them committing", DatabaseKind.SqlServer, "BEGIN TRAN\nGO\nUPDATE t SET a = 1\nGO\nCOMMIT", null),
            ("SQL Server's COMMIT or ROLLBACK, whichever it comes to", DatabaseKind.SqlServer,
                "BEGIN TRY BEGIN TRAN; DELETE FROM t; COMMIT; END TRY BEGIN CATCH IF @@TRANCOUNT > 0 ROLLBACK; END CATCH", null),
            ("SQL Server's BEGIN TRAN in another, ended once", DatabaseKind.SqlServer, "BEGIN TRAN; BEGIN TRAN; DELETE FROM t; COMMIT", SqlTransaction.Begin),
            ("a procedure made, whose transaction isn't run", DatabaseKind.SqlServer, "CREATE PROCEDURE p AS BEGIN TRAN; DELETE FROM t", null),
            ("ClickHouse has none", DatabaseKind.ClickHouse, "BEGIN; SELECT 1", null),
        }, row => Assert.Equal(row.Unheld, SqlText.Unheld(SqlText.Runs(row.Sql, row.Kind), row.Kind)), row => row.Holds);
        const string Folder = "/work/shop";
        static string In(string relative) => "'" + Path.Join(Folder, relative).Replace("'", "''", StringComparison.Ordinal) + "'";
        Cases.Each(new (string Holds, string Sql, string Rooted)[]
        {
            ("a string standing as a table, a join's and a subquery's, read in the folder", "SELECT * FROM 'data/sales.csv' s JOIN 'stock.parquet' k USING (item) WHERE item IN (SELECT item FROM 'more.csv')",
                $"SELECT * FROM {In("data/sales.csv")} s JOIN {In("stock.parquet")} k USING (item) WHERE item IN (SELECT item FROM {In("more.csv")})"),
            ("a reading function's first argument and list read in the folder, its options and a string elsewhere as written",
                "SELECT * FROM read_csv('a.csv', delim = ';'), read_parquet(['b.parquet', 'c/*.parquet']) WHERE name = 'a.csv'",
                $"SELECT * FROM read_csv({In("a.csv")}, delim = ';'), read_parquet([{In("b.parquet")}, {In("c/*.parquet")}]) WHERE name = 'a.csv'"),
            ("COPY's file read and written in the folder", "COPY (FROM 'in.csv') TO 'out.csv' (HEADER)", $"COPY (FROM {In("in.csv")}) TO {In("out.csv")} (HEADER)"),
            ("ATTACH's database in the folder", "ATTACH IF NOT EXISTS 'x.duckdb' AS x", $"ATTACH IF NOT EXISTS {In("x.duckdb")} AS x"),
            ("a full path, the home folder's and an address as written", "SELECT * FROM '/data/x.csv' JOIN '~/y.csv' USING (a) JOIN 's3://b/z.csv' USING (a)",
                "SELECT * FROM '/data/x.csv' JOIN '~/y.csv' USING (a) JOIN 's3://b/z.csv' USING (a)"),
            ("a function's FROM is no table's", "SELECT EXTRACT(YEAR FROM '2024-01-03'::DATE), TRIM(BOTH 'x' FROM 'xax') FROM t",
                "SELECT EXTRACT(YEAR FROM '2024-01-03'::DATE), TRIM(BOTH 'x' FROM 'xax') FROM t"),
            ("a quote in a path is doubled again", "FROM 'it''s.csv'", $"FROM {In("it's.csv")}"),
        }, row => Assert.Equal(row.Rooted, SqlText.Rooted(row.Sql, Folder)), row => row.Holds);
        Cases.Each(new (string Holds, DatabaseKind Kind, string[] Runs, string[] Asked)[]
        {
            ("SQL Server's @name, its batch's DECLAREd variables, @@ globals and a string's @ passed over", DatabaseKind.SqlServer,
                ["DECLARE @n int = 1, @m int; SELECT @n, @id, @@ROWCOUNT, @m FROM t WHERE x = '@no'"], ["@id"]),
            ("PostgreSQL's $n in their order and @name, a cast's :: and an operator's @> none", DatabaseKind.Postgres,
                ["SELECT $2::int, @name, a::text FROM t WHERE b @> '{}' AND c = $1"], ["@name", "$1", "$2"]),
            ("MySQL's ? each in turn across the statements and @name, a user variable they assign passed over", DatabaseKind.MySql,
                ["SET @a = 1", "SELECT ?, @a, @b FROM t WHERE c = ?"], ["@b", "?1", "?2"]),
            ("SQLite's ?, ?NNN, :name, @name and $name, none in a comment", DatabaseKind.Sqlite,
                ["SELECT ?, ?5, :a, @b, $c FROM t -- :no"], [":a", "@b", "$c", "?1", "?5"]),
            ("a routine's definition declares its own", DatabaseKind.SqlServer, ["CREATE PROCEDURE p @id int AS SELECT @id"], []),
            ("SQL Server's DECLAREd variable lives through its GO batch alone", DatabaseKind.SqlServer, ["DECLARE @x int = 1; SELECT @x", "SELECT @x"], ["@x"]),
            ("Netezza's @name in the order they stand, a string's @ passed over", DatabaseKind.Netezza,
                ["SELECT @cust, '@no' FROM t WHERE id = @id"], ["@cust", "@id"]),
        }, row => Assert.Equal(row.Asked, SqlParameters.Asked(SqlParameters.Of(row.Runs, row.Kind))), row => row.Holds);
        Cases.Each(new (string Holds, string[] Runs, string[] Places)[]
        {
            ("SQLite's numbered places are each run's own from its first, a name taking its place in turn, so none is skipped or shared",
                ["SELECT ?", "SELECT :a, ?, ?5, ?, ?5"], ["?1 at ?1", "?2 at ?2, ?5 at ?3, ?3 at ?4"]),
        }, row => Assert.Equal(row.Places, SqlParameters.Of(row.Runs, DatabaseKind.Sqlite).Select(found => string.Join(", ", SqlParameters.Places(found).Select(p => $"{p.Key} at {p.Value}")))),
            row => row.Holds);
        Cases.Each(new (string Holds, DatabaseKind Kind, string Written, object Value)[]
        {
            ("NULL is no value", DatabaseKind.MySql, " null ", DBNull.Value),
            ("a whole number", DatabaseKind.SqlServer, "42", 42L),
            ("quoted text, its doubled quote one", DatabaseKind.Sqlite, "'it''s'", "it's"),
            ("PostgreSQL's value is text it reads as its place's type", DatabaseKind.Postgres, "42", "42"),
        }, row => Assert.Equal(row.Value, SqlParameters.Value(row.Written, row.Kind)), row => row.Holds);
        SqlCatalog shop = new([new SqlTableInfo("", "Products", [("Id", "integer"), ("Name", "text"), ("Note", "text")]), new SqlTableInfo("", "Orders", [("Id", "integer"), ("Product", "integer")])]);
        SqlCatalog served = new([new SqlTableInfo("public", "products", [("id", "integer"), ("name", "text")]),
            new SqlTableInfo("public", "products_old", [("id", "integer")]) { IsPartition = true }]);
        Cases.Each(new (string Holds, DatabaseKind Kind, string Sql, string[] Marked)[]
        {
            ("an unknown table, and a known one's unknown column after its alias", DatabaseKind.Sqlite, "SELECT p.Nme FROM Products p JOIN Ordrs o ON o.Id = p.Id", ["Nme", "Ordrs"]),
            ("a column alone where the statement's tables are known, its case as the database reads it", DatabaseKind.Sqlite,
                "select name, nme from products where idd = 1 order by Name", ["nme", "idd"]),
            ("PostgreSQL folds a name not quoted to lower case and reads a quoted one as written", DatabaseKind.Postgres, "SELECT \"Name\", NAME FROM Products", ["\"Name\""]),
            ("an INSERT's columns and an UPDATE's SET", DatabaseKind.Sqlite, "INSERT INTO Orders (Id, Prodct) VALUES (1, 2); UPDATE Products SET Nam = 'x' WHERE Id = 1",
                ["Prodct", "Nam"]),
            ("a CTE's, a derived table's, a function's rows, an alias, a parameter and the system's own passed over", DatabaseKind.Sqlite,
                "WITH c AS (SELECT 1 AS x) SELECT x, n FROM c, (SELECT 2 AS n) d, pragma_table_info('Products') WHERE x = :x; "
                + "SELECT COUNT(*) AS total FROM Products ORDER BY total; SELECT name FROM sqlite_schema", []),
            ("a table the SQL makes, a schema the schema read holds none of, and the system's passed over", DatabaseKind.Postgres,
                "CREATE TABLE made (a int); SELECT a FROM made; SELECT * FROM information_schema.tables; SELECT relname FROM pg_class", []),
            ("an earlier statement's schema: a column added known after it, a table made known by its columns, a column dropped unknown", DatabaseKind.Sqlite,
                "SELECT Price FROM Products; ALTER TABLE Products ADD COLUMN Price numeric; SELECT Price FROM Products; "
                + "CREATE TABLE Shipments (Id int, Sent date, PRIMARY KEY (Id)); SELECT Sent, Lost FROM Shipments; ALTER TABLE Products DROP COLUMN Note; SELECT Note FROM Products",
                ["Price", "Lost", "Note"]),
            ("a column renamed, by PostgreSQL's folding", DatabaseKind.Postgres, "ALTER TABLE products RENAME COLUMN name TO title; SELECT title, name FROM products", ["name"]),
            ("a partition known by its columns, though completion offers it no more", DatabaseKind.Postgres, "SELECT id, nme FROM products_old", ["nme"]),
            ("a schema's table named whole, quoted", DatabaseKind.Postgres,
                "ALTER TABLE \"public\".\"products\" ADD COLUMN \"price\" numeric(6,2);\nCREATE VIEW \"public\".\"cheap\" AS SELECT products.id FROM products WHERE products.price < 3 AND price > 1", []),
        }, row => Assert.Equal(row.Marked, SqlChecks.Of(row.Sql, row.Kind, row.Kind == DatabaseKind.Postgres ? served : shop).Select(p => row.Sql[p.Start..p.End])), row => row.Holds);
        Cases.Each(new (DatabaseKind Kind, string Sql, string At, SqlChecks.ObjectName? Target)[]
        {
            (DatabaseKind.SqlServer, "EXEC [dbo].[Get Items] @id = 2", "Get Items", new(null, "dbo", "Get Items", true)),
            (DatabaseKind.SqlServer, "EXECUTE @result = sales.SubmitOrder", "SubmitOrder", new(null, "SALES", "SUBMITORDER", true)),
            (DatabaseKind.SqlServer, "SELECT dbo.GetBalance(c.Id) FROM Customers c", "GetBalance", new(null, "DBO", "GETBALANCE", true)),
            (DatabaseKind.SqlServer, "CREATE VIEW [dbo].[OpenInvoices] AS\nSELECT * FROM dbo.GetInvoices(NULL)\nGO", "GetInvoices", new(null, "DBO", "GETINVOICES", true)),
            (DatabaseKind.SqlServer, "SELECT * FROM [Shop].[dbo].[Order Details]", "Order Details", new("Shop", "dbo", "Order Details", false)),
            (DatabaseKind.Postgres, "SELECT * FROM Sales.\"Mixed Case\" AS m", "Mixed Case", new(null, "sales", "Mixed Case", false)),
            (DatabaseKind.MySql, "CALL `shop`.`rebuild`()", "rebuild", new(null, "shop", "rebuild", true)),
            (DatabaseKind.Sqlite, "SELECT * FROM products p JOIN cheap c ON p.Id=c.Id", "cheap", new(null, null, "CHEAP", false)),
            (DatabaseKind.DuckDb, "SELECT * FROM main.sales", "sales", new(null, "MAIN", "SALES", false)),
            (DatabaseKind.ClickHouse, "SELECT * FROM shop.OpenOrders", "OpenOrders", new(null, "shop", "OpenOrders", false)),
            (DatabaseKind.Netezza, "SELECT * FROM MYDB..ORDERS", "ORDERS", new("MYDB", null, "ORDERS", false)),
            (DatabaseKind.Redshift, "SELECT * FROM Sales.Orders", "Orders", new(null, "sales", "orders", false)),
            (DatabaseKind.Snowflake, "SELECT * FROM sales.orders", "orders", new(null, "SALES", "ORDERS", false)),
            (DatabaseKind.Sqlite, "WITH active AS (SELECT * FROM products) SELECT * FROM active a", "active a", null),
            (DatabaseKind.SqlServer, "SELECT c.Balance FROM Customers c", "Balance", null),
            (DatabaseKind.SqlServer, "EXEC @command", "command", null),
            (DatabaseKind.SqlServer, "SELECT * FROM products WHERE (id > 1)", "WHERE", null),
            (DatabaseKind.SqlServer, "SELECT 'EXEC dbo.Fake' -- FROM Ghost", "Fake", null),
            (DatabaseKind.SqlServer, "SELECT 1 -- FROM Ghost", "Ghost", null),
        }, row => Assert.Equal(row.Target, SqlChecks.ObjectAt(row.Sql, row.Sql.IndexOf(row.At, StringComparison.Ordinal) + 1, row.Kind)),
            row => $"{row.Kind} declaration of {row.At} in {row.Sql}");
        Cases.Each(new (DatabaseKind Kind, string Table, string? Other)[]
        {
            (DatabaseKind.SqlServer, "Shop.dbo.Orders", "Shop"),
            (DatabaseKind.SqlServer, "[Old Shop]..[Orders]", "Old Shop"),
            (DatabaseKind.SqlServer, "REPORTS.dbo.Orders", null),
            (DatabaseKind.SqlServer, "sales.Orders", null),
            (DatabaseKind.MySql, "Shop.Orders", "Shop"),
            (DatabaseKind.ClickHouse, "shop.Orders", "shop"),
            (DatabaseKind.Postgres, "sales.orders", null),
        }, row =>
        {
            string sql = $"SELECT * FROM {row.Table}";
            SqlChecks.ObjectName name = Assert.IsType<SqlChecks.ObjectName>(SqlChecks.ObjectAt(sql, sql.Length - 2, row.Kind));
            Assert.Equal(row.Other, name.OtherDatabase("Reports", row.Kind));
        }, row => $"{row.Kind} database of {row.Table} from Reports");
        SqlCatalog schemas = new([new SqlTableInfo("other", "orders", [("id", "integer")]), new SqlTableInfo("other", "items", [("id", "integer")]),
            new SqlTableInfo("public", "orders", [("id", "integer")]), new SqlTableInfo("public", "orders_2026", [("id", "integer")]) { IsPartition = true }]);
        Cases.Each(new (string Holds, string? Default, string[] Inserts)[]
        {
            ("the session's schema's table written bare, another schema's of its name with its schema, both offered, a partition not", "public", ["other.orders", "orders"]),
            ("where the session says no schema of several, each table written with its own", null, ["other.orders", "public.orders"]),
        }, row => Assert.Equal(row.Inserts, SqlCompletions.At("SELECT * FROM ord", 17, DatabaseKind.Postgres, schemas with { Default = row.Default }).Items
            .Where(i => i.Kind == SqlCompletions.Kind.Table && i.Label.StartsWith("orders", StringComparison.Ordinal)).Select(i => i.Insert)), row => row.Holds);
        SqlCatalog garden = new([new SqlTableInfo("main", "Trees", [("Id", "INTEGER"), ("Label", "TEXT")]), new SqlTableInfo("main", "Plots", [("Id", "INTEGER"), ("Length", "REAL")])]);
        Cases.Each(new (string Holds, string Sql, string[] Columns)[]
        {
            ("a SELECT with no table yet offers every table's columns that begin as typed", "SELECT Name, L", ["Label", "Length"]),
            ("a name two tables have is offered once", "SELECT i", ["Id"]),
            ("nothing typed offers no column", "SELECT ", []),
            ("no column stands after a star", "SELECT * L", []),
            ("a statement that is no SELECT offers none", "DROP L", []),
            ("a table named after FROM offers its own alone", "SELECT * FROM Trees WHERE L", ["Id", "Label"]),
        }, row => Assert.Equal(row.Columns, SqlCompletions.At(row.Sql, row.Sql.Length, DatabaseKind.Sqlite, garden).Items
            .Where(i => i.Kind == SqlCompletions.Kind.Column).Select(i => i.Label)), row => row.Holds);
        SqlCatalog netezza = new([new SqlTableInfo("ADMIN", "ORDERS", [("ID", "INTEGER"), ("TOTAL", "NUMERIC(10,2)")]),
            new SqlTableInfo("SALES", "CUSTOMERS", [("ID", "INTEGER")]), new SqlTableInfo("SALES", "ORDERS", [("ID", "INTEGER")])],
            Default: "SALES", Database: "MYDB", DatabaseDefaultSchema: "ADMIN");
        Cases.Each(new (string Holds, string Sql, SqlCompletions.Kind Kind, string[] Inserts)[]
        {
            ("Netezza's DB..TABLE offers only its default schema's tables, each written bare, where the session schema is another", "SELECT * FROM MYDB..", SqlCompletions.Kind.Table, ["ORDERS"]),
            ("Netezza's DB..TABLE with a table part typed offers the same tables", "SELECT * FROM MYDB..ORD", SqlCompletions.Kind.Table, ["ORDERS"]),
            ("Netezza's DB..TABLE in a database Passenger holds no catalog for offers nothing", "SELECT * FROM OTHERDB..ORD", SqlCompletions.Kind.Table, []),
            ("Netezza's DB. offers every schema, its default schema's too", "SELECT * FROM MYDB.", SqlCompletions.Kind.Schema, ["ADMIN", "SALES"]),
            ("Netezza's DB. with part of a schema typed still offers every schema for the popup to narrow", "SELECT * FROM MYDB.SA", SqlCompletions.Kind.Schema, ["ADMIN", "SALES"]),
            ("Netezza's SCHEMA.TABLE still offers that schema's tables", "SELECT * FROM SALES.CUST", SqlCompletions.Kind.Table, ["CUSTOMERS", "ORDERS"]),
        }, row => Assert.Equal(row.Inserts, SqlCompletions.At(row.Sql, row.Sql.Length, DatabaseKind.Netezza, netezza).Items
            .Where(i => i.Kind == row.Kind).Select(i => i.Insert)), row => row.Holds);
        Cases.Each(new (string Holds, string Sql, string[] Columns)[]
        {
            ("a table named DB..TABLE after FROM names its columns for what follows", "SELECT * FROM MYDB..ORDERS WHERE ", ["ID", "TOTAL"]),
            ("a table named DB.SCHEMA.TABLE after FROM still names its columns for what follows", "SELECT * FROM MYDB.ADMIN.ORDERS WHERE ", ["ID", "TOTAL"]),
        }, row => Assert.Equal(row.Columns, SqlCompletions.At(row.Sql, row.Sql.Length, DatabaseKind.Netezza, netezza).Items
            .Where(i => i.Kind == SqlCompletions.Kind.Column).Select(i => i.Label).Distinct()), row => row.Holds);
        Cases.Each(new (string Holds, string Sql, string Typed)[]
        {
            ("a name of Latin letters, digits and an underscore", "SELECT order_2", "order_2"),
            ("a name of Devanagari letters and their vowel signs joined by an underscore", "SELECT * FROM कुल_मूल्य", "कुल_मूल्य"),
            ("a PostgreSQL name going on through a dollar sign, not through a dot", "SELECT o.total$2", "total$2"),
        }, row => Assert.True(row.Sql[SqlCompletions.At(row.Sql, row.Sql.Length, DatabaseKind.Postgres, null).Start..] == row.Typed,
            $"Completion took \"{row.Sql[SqlCompletions.At(row.Sql, row.Sql.Length, DatabaseKind.Postgres, null).Start..]}\" of \"{row.Sql}\" for the name typed, not \"{row.Typed}\", "
            + "so what it writes leaves part of the name behind"), row => row.Holds);
        Cases.Each(new (string Holds, Func<PlanStep> Read, string[] Steps, string? Costliest)[]
        {
            ("PostgreSQL's JSON, a join's type with its node's, each step's cost its own less its steps'", () => SqlPlans.FromPostgres("""
                [{"Plan": {"Node Type": "Hash Join", "Join Type": "Inner", "Total Cost": 40.0, "Plan Rows": 10, "Hash Cond": "(o.product = p.id)", "Plans": [
                  {"Node Type": "Seq Scan", "Relation Name": "orders", "Alias": "o", "Total Cost": 30.0, "Plan Rows": 2000},
                  {"Node Type": "Hash", "Total Cost": 5.0, "Plan Rows": 3, "Plans": [{"Node Type": "Seq Scan", "Relation Name": "products", "Alias": "p", "Total Cost": 4.5, "Plan Rows": 3}]}]}}]
                """), ["Inner Hash Join", "Seq Scan", "Hash", "Seq Scan"], "Seq Scan on orders o"),
            ("MariaDB's JSON, its nested loop's tables", () => SqlPlans.FromMySql("""
                {"query_block": {"select_id": 1, "cost": 0.0123, "nested_loop": [{"table": {"table_name": "p", "access_type": "ALL", "rows": 3, "cost": 0.0101}},
                  {"table": {"table_name": "o", "access_type": "ref", "key": "product", "rows": 1, "cost": 0.0022}}]}}
                """), ["query block", "full scan", "key lookup"], "full scan on p"),
            ("MySQL's JSON, its costs as text in cost_info", () => SqlPlans.FromMySql("""
                {"query_block": {"select_id": 1, "cost_info": {"query_cost": "0.55"}, "table": {"table_name": "products", "access_type": "ALL", "rows_examined_per_scan": 3,
                  "cost_info": {"read_cost": "0.25", "eval_cost": "0.30", "prefix_cost": "0.55"}}}}
                """), ["query block", "full scan"], "full scan on products"),
            ("MySQL 9's second JSON format, each iterator's inputs under it, a table's access and a step's operation", () => SqlPlans.FromMySql("""
                {"query_plan": {"operation": "Sort: p.`name`", "access_type": "sort", "estimated_rows": 2.0, "estimated_total_cost": 0.45, "inputs": [
                  {"operation": "Filter: (p.price > 1.00)", "access_type": "filter", "condition": "(p.price > 1.00)", "estimated_rows": 2.0, "estimated_total_cost": 0.45,
                   "inputs": [{"alias": "p", "operation": "Table scan on p", "table_name": "products", "access_type": "table", "estimated_rows": 2.0,
                     "estimated_total_cost": 0.45}]}]}, "query_type": "select", "json_schema_version": "2.0"}
                """), ["Sort", "Filter", "full scan"], "full scan on products p"),
            ("SQL Server's showplan, each RelOp under the nearest above it", () => SqlPlans.FromSqlServer("""
                <ShowPlanXML xmlns="http://schemas.microsoft.com/sqlserver/2004/07/showplan"><BatchSequence><Batch><Statements><StmtSimple StatementType="SELECT">
                <QueryPlan><RelOp PhysicalOp="Nested Loops" LogicalOp="Inner Join" EstimateRows="1" EstimatedTotalSubtreeCost="0.0066"><NestedLoops>
                <RelOp PhysicalOp="Clustered Index Seek" LogicalOp="Clustered Index Seek" EstimateRows="1" EstimatedTotalSubtreeCost="0.0032"><IndexScan><Object Table="[products]" Index="[PK_products]" /></IndexScan></RelOp>
                <RelOp PhysicalOp="Table Scan" LogicalOp="Table Scan" EstimateRows="3" EstimatedTotalSubtreeCost="0.0033"><TableScan><Object Table="[orders]" /></TableScan></RelOp>
                </NestedLoops></RelOp></QueryPlan></StmtSimple></Statements></Batch></BatchSequence></ShowPlanXML>
                """), ["Nested Loops", "Clustered Index Seek", "Table Scan"], "Table Scan on orders"),
            ("SQLite's rows, each under its parent, with no costs", () => SqlPlans.FromSqlite([(2, 0, "SCAN Products"), (5, 0, "SEARCH Orders USING INTEGER PRIMARY KEY (rowid=?)")]),
                ["query plan", "SCAN Products", "SEARCH Orders USING INTEGER PRIMARY KEY (rowid=?)"], null),
            ("DuckDB's JSON, each operator's children under it", () => SqlPlans.FromDuckDb("""
                [{"name": "PROJECTION ", "children": [{"name": "SEQ_SCAN ", "children": [], "extra_info": {"Table": "stock", "Estimated Cardinality": "2"}}],
                  "extra_info": {"Projections": "item"}}]
                """), ["PROJECTION", "SEQ_SCAN"], null),
            ("Snowflake's JSON, each operation under the one its parent operators name", () => SqlPlans.FromSnowflake("""
                {"GlobalStats": {"partitionsTotal": 1}, "Operations": [[{"id": 0, "operation": "Result", "expressions": ["T.A"]},
                  {"id": 1, "parentOperators": [0], "operation": "TableScan", "objects": ["DB.PUBLIC.T"]}]]}
                """), ["query plan", "Result", "TableScan"], null),
            ("Redshift's text, each step under the one it is indented below, its details apart, its cost the total", () => SqlPlans.FromText([
                "XN Merge  (cost=1000000000000.04..1000000000000.04 rows=3 width=36)", "  Merge Key: placed", "  ->  XN Network  (cost=1000000000000.04..1000000000000.04 rows=3 width=36)",
                "        Send to leader", "        ->  XN Sort  (cost=1000000000000.04..1000000000000.04 rows=3 width=36)", "              Sort Key: placed",
                "              ->  XN Seq Scan on orders  (cost=0.00..0.03 rows=3 width=36)"]),
                ["XN Merge", "XN Network", "XN Sort", "XN Seq Scan on orders"], "XN Sort Sort Key: placed"),
            ("Netezza's notice, each step under the one it is indented below past its l:, its cost the total", () => SqlPlans.FromNetezza(["""
                QUERY PLAN:


                QUERY PLANTEXT:
                Sort (cost=55.6..55.6 rows=365 width=12 conf=0)
                   l: Materialize (cost=16.7..16.7 rows=365 width=12 conf=0)
                      l: Sequential Scan table "DIMDATE" (cost=0.0..15.5 rows=3652 width=4 conf=100)
                """]), ["Sort", "Materialize", "Sequential Scan table \"DIMDATE\""], "Sort"),
        }, row =>
        {
            PlanStep plan = row.Read();
            Assert.Equal(row.Steps, SqlPlans.Each(plan).Select(s => s.Operation.English));
            Assert.Equal(row.Costliest, SqlPlans.Costliest(plan) is { } costliest ? $"{costliest.Operation.English} {costliest.DetailSaid().English}".Trim() : null);
        }, row => row.Holds);
        Cases.Each(new (string Holds, DatabaseKind Kind, string Sql, string Laid)[]
        {
            ("a query's clauses each on a line, its items under the first, AND on a line of its own but BETWEEN's", DatabaseKind.Postgres,
                "select p.name, count(*) as n from products p join orders o on o.product = p.id where p.price between 1 and 5 and p.name like 'a%' "
                + "group by p.name order by n desc limit 10;",
                "SELECT p.name,\n       count(*) AS n\nFROM products p\nJOIN orders o ON o.product = p.id\nWHERE p.price BETWEEN 1 AND 5\n    AND p.name LIKE 'a%'\n"
                + "GROUP BY p.name\nORDER BY n DESC\nLIMIT 10;"),
            ("comments and strings kept as written, a line comment ending its line", DatabaseKind.Sqlite,
                "-- the cheap ones\nselect name, 'a;b' /* kept */ from Products -- trailing\nwhere Id<3;\n",
                "-- the cheap ones\nSELECT name,\n       'a;b' /* kept */\nFROM Products -- trailing\nWHERE Id < 3;\n"),
            ("MySQL's backticks and # comments", DatabaseKind.MySql, "select `a`.`b` from `t` # note\nwhere x = 1",
                "SELECT `a`.`b`\nFROM `t` # note\nWHERE x = 1"),
            ("SQL Server's GO lines, brackets and N'' strings, a SET's items under the first", DatabaseKind.SqlServer,
                "select top 5 [Name] from dbo.[Order Lines]\nGO\nupdate t set a = 1, b = N'x' where id = @id",
                "SELECT TOP 5 [Name]\nFROM dbo.[Order Lines]\nGO\nUPDATE t\nSET a = 1,\n    b = N'x'\nWHERE id = @id"),
            ("a routine's definition kept as written", DatabaseKind.Postgres, "create function f() returns int as $$ select 1 $$ language sql;\nselect 1",
                "create function f() returns int as $$ select 1 $$ language sql;\nSELECT 1"),
            ("Netezza's quoted names kept, its keywords upper-case", DatabaseKind.Netezza, "select \"Name\" from \"Orders\" where x = 1 limit 10",
                "SELECT \"Name\"\nFROM \"Orders\"\nWHERE x = 1\nLIMIT 10"),
            ("VALUES' rows one to a line and a subquery indented, a sign kept against its number", DatabaseKind.Postgres,
                "insert into t (a, b) values (1, 'x'), (2, 'y'); delete from t where a in (select a from u where b = -1);",
                "INSERT INTO t (a, b)\nVALUES (1, 'x'),\n       (2, 'y');\nDELETE FROM t\nWHERE a IN (\n    SELECT a\n    FROM u\n    WHERE b = -1\n);"),
            ("a table's columns one to a line", DatabaseKind.Sqlite, "create table t (id integer primary key, name text not null, price decimal(6,2))",
                "CREATE TABLE t (\n    id integer PRIMARY KEY,\n    name text NOT NULL,\n    price decimal(6, 2)\n)"),
            ("an operator of several characters kept whole, SQLite's == and the shifts", DatabaseKind.Sqlite, "select 4<<1, 8>>1 where 1==1", "SELECT 4 << 1,\n       8 >> 1\nWHERE 1 == 1"),
            ("PostgreSQL's operators read as its lexer reads them, a sign after one its number's", DatabaseKind.Postgres, "select a<<=b, c@-d where e=-1 and f<->g",
                "SELECT a <<= b,\n       c @- d\nWHERE e = -1\n    AND f <-> g"),
            ("an @ or # inside a name SQL Server's alone, MySQL's # a comment", DatabaseKind.MySql, "select a#b\nfrom t", "SELECT a #b\nFROM t"),
            ("SQL Server's name going on through @ and #", DatabaseKind.SqlServer, "select a@b, c#d from t", "SELECT a@b,\n       c#d\nFROM t"),
        }, row =>
        {
            Assert.Equal(row.Laid, SqlFormatter.Format(row.Sql, row.Kind));
            Assert.Equal(row.Laid, SqlFormatter.Format(row.Laid, row.Kind));
        }, row => row.Holds);
        Cases.Each(new (string Holds, SqlFormatOptions Options, string Sql, string Laid)[]
        {
            ("a level of the file's two spaces, keywords lower-case", new(new Passenger.Text.IndentOptions(2), SqlKeywordCase.Lower),
                "SELECT a, b FROM t WHERE x IN (SELECT y FROM u)", "select a,\n       b\nfrom t\nwhere x in (\n  select y\n  from u\n)"),
            ("a level of the file's tab, keywords as written", new(new Passenger.Text.IndentOptions(4, UseTabs: true, TabWidth: 4), SqlKeywordCase.AsWritten),
                "Select a from t where x = 1 and y = 2", "Select a\nfrom t\nwhere x = 1\n\tand y = 2"),
        }, row =>
        {
            Assert.Equal(row.Laid, SqlFormatter.Format(row.Sql, DatabaseKind.Postgres, row.Options));
            Assert.Equal(row.Laid, SqlFormatter.Format(row.Laid, DatabaseKind.Postgres, row.Options));
        }, row => row.Holds);
        // A vector is shown as its values, a float16's as exactly as it holds them, its type its column's, and inserted as their array.
        DatabaseVector vector = DatabaseVector.Of([(Half)0.1, (Half)1.25, (Half)(-2)]);
        Assert.Equal(("[0.099975586,1.25,-2]", "vector(3, float16)"), (vector.ToString(), vector.Type));
        // An array, a list, a struct, a map or a tuple is written as its database writes it, as it reads it back, and into JSON as its JSON.
        Cases.Each(new (string Holds, object Value, CompositeNotation Notation, string Text, string Json)[]
        {
            ("PostgreSQL quotes text holding white space, a delimiter or a quote, empty or NULL", new[] { "a", "b c", "", "NULL", null, "x\"y", "q,r", "back\\slash" },
                CompositeNotation.Postgres, "{a,\"b c\",\"\",\"NULL\",NULL,\"x\\\"y\",\"q,r\",\"back\\\\slash\"}", "[\"a\",\"b c\",\"\",\"NULL\",null,\"x\\\"y\",\"q,r\",\"back\\\\slash\"]"),
            ("PostgreSQL's array of two dimensions, its true as t, its bytea's hex and a time's space quoted",
                new object?[,] { { true, 1e-05 }, { new byte[] { 10, 255 }, new DateTime(2024, 5, 1, 13, 45, 0) } }, CompositeNotation.Postgres,
                "{{t,1e-05},{\"\\\\x0aff\",\"2024-05-01 13:45:00\"}}", "[[true,1E-05],[\"Cv8=\",\"2024-05-01T13:45:00\"]]"),
            ("DuckDB quotes text only where its list or struct would end it, a whole double keeping its point", new List<object?>
                {
                    new List<string?> { "a", "b c", "", "NULL", null, "x\"y", "q,r", "it's", "[x]" }, new List<double> { 1.5, 2 },
                    new Dictionary<string, object> { ["a"] = 1, ["b"] = "x" }, new Dictionary<string, int> { ["k"] = 1 },
                }, CompositeNotation.DuckDb, "[[a, b c, '', 'NULL', NULL, 'x\"y', 'q,r', 'it\\'s', '[x]'], [1.5, 2.0], {'a': 1, 'b': x}, {k=1}]",
                "[[\"a\",\"b c\",\"\",\"NULL\",null,\"x\\\"y\",\"q,r\",\"it's\",\"[x]\"],[1.5,2],{\"a\":1,\"b\":\"x\"},{\"k\":1}]"),
            ("ClickHouse quotes all its text, its Array(UInt8) read as bytes its numbers, a tuple in brackets and a map",
                new object[] { new[] { "b c", "x'y" }, new byte[] { 1, 2 }, Tuple.Create((byte)1, "a"), new Dictionary<string, byte> { ["k"] = 1 } }, CompositeNotation.ClickHouse,
                "[['b c','x\\'y'],[1,2],(1,'a'),{'k':1}]", "[[\"b c\",\"x'y\"],[1,2],[1,\"a\"],{\"k\":1}]"),
        }, row =>
        {
            DatabaseComposite composite = DatabaseComposite.Of(row.Value, row.Notation)!;
            Assert.Equal((row.Text, row.Json), (composite.ToString(), composite.Json));
        }, row => row.Holds);
        DatabaseComposite list = DatabaseComposite.Of(new[] { 1, 2 }, CompositeNotation.ClickHouse)!;
        Assert.Equal(("[1,2]", "'[1,2]'"), (SqlInserts.Literal(list, "Array(Int32)", DatabaseKind.ClickHouse), SqlInserts.Literal(list, "INTEGER[]", DatabaseKind.DuckDb)));
        object?[] values = [null, true, "it's a \\ path", new byte[] { 10, 255 }, new DateTime(2024, 5, 1, 13, 45, 0), 2.5m, vector];
        Passenger.App.Tables.RowColumn[] columns = [new("id"), new("ok"), new("note"), new("data"), new("at"), new("price"), new("v", "vector")];
        Cases.Each(new (string Holds, DatabaseKind Kind, string Table, string Inserts)[]
        {
            ("PostgreSQL's names double-quoted, TRUE, its bytea's hex", DatabaseKind.Postgres, "\"public\".\"t\"",
                "INSERT INTO \"public\".\"t\" (\"id\", \"ok\", \"note\", \"data\", \"at\", \"price\", \"v\") VALUES (NULL, TRUE, 'it''s a \\ path', '\\x0aff'::bytea, '2024-05-01 13:45:00', 2.5, "
                + "'[0.099975586,1.25,-2]');\n"),
            ("MySQL's backticks and a backslash doubled in its strings", DatabaseKind.MySql, "`t`",
                "INSERT INTO `t` (`id`, `ok`, `note`, `data`, `at`, `price`, `v`) VALUES (NULL, TRUE, 'it''s a \\\\ path', X'0AFF', '2024-05-01 13:45:00', 2.5, '[0.099975586,1.25,-2]');\n"),
            ("SQL Server's brackets, N'' text, 1 for true, 0x bytes and a vector as the array it converts", DatabaseKind.SqlServer, "[dbo].[t]",
                "INSERT INTO [dbo].[t] ([id], [ok], [note], [data], [at], [price], [v]) VALUES (NULL, 1, N'it''s a \\ path', 0x0AFF, N'2024-05-01 13:45:00', 2.5, "
                + "N'[0.099975586,1.25,-2]');\n"),
        }, row => Assert.Equal(row.Inserts, Passenger.App.Tables.RowWriter.Written(into => new SqlInserts(into, new InsertTarget(row.Kind, row.Table), "\n"), columns, [values])),
            row => row.Holds);
        Cases.Each(new (string Sql, string? Table)[]
        {
            ("SELECT * FROM public.\"Order Lines\" o WHERE o.id IN (SELECT id FROM x)", "public.\"Order Lines\""),
            ("SELECT a FROM t JOIN u ON u.id = t.id", null),
            ("SELECT a FROM t, u", null),
            ("WITH c AS (SELECT 1) SELECT * FROM c", null),
        }, row => Assert.Equal(row.Table, SqlText.OnlyTable(row.Sql, DatabaseKind.Postgres)), row => row.Sql);
        Cases.Each(new (string Holds, DatabaseKind Kind, string?[] Values, string Type)[]
        {
            ("true and false", DatabaseKind.Postgres, ["true", null, "FALSE"], "boolean"),
            ("whole numbers", DatabaseKind.SqlServer, ["1", "-20", ""], "bigint"),
            ("numbers with their digits and places", DatabaseKind.MySql, ["12.5", "-1234.25", "7"], "DECIMAL(6,2)"),
            ("dates", DatabaseKind.Sqlite, ["2024-05-01", "1999-12-31"], "DATE"),
            ("dates and times, one with its zone", DatabaseKind.Postgres, ["2024-05-01 13:45:00", "2024-05-01T13:45:00Z"], "timestamptz"),
            ("text where they agree on nothing else", DatabaseKind.SqlServer, ["1", "two"], "nvarchar(max)"),
            ("postal codes, whose zeros a number would drop", DatabaseKind.SqlServer, ["00501", "10001"], "nvarchar(max)"),
            ("phone numbers with their plus", DatabaseKind.Postgres, ["+420777123456"], "text"),
            ("fractions and zeros, numbers all the same", DatabaseKind.MySql, ["0", "0.5", "-0.25"], "DECIMAL(3,2)"),
        }, row => Assert.Equal(row.Type, ImportTypes.Proposed(row.Values, row.Kind)), row => row.Holds);
        Cases.Each(new (string Text, Type Type, object? Value)[]
        {
            ("yes", typeof(bool), true),
            ("On", typeof(bool), true),
            ("y", typeof(bool), true),
            ("off", typeof(bool), false),
            ("n", typeof(bool), false),
            ("tr", typeof(bool), null),
            (" 42 ", typeof(int), 42),
            ("2.50", typeof(decimal), 2.50m),
            ("2024-05-01 13:45:00 +02:00", typeof(DateTime), null),
            ("2024-05-01T13:45:00Z", typeof(DateTime), new DateTime(2024, 5, 1, 13, 45, 0, DateTimeKind.Utc)),
            ("2024-05-01 13:45:00", typeof(DateTime), new DateTime(2024, 5, 1, 13, 45, 0, DateTimeKind.Utc)),
            // Read one way: the year first, or the month a word. Any other is the database's to read.
            ("2024-5-1", typeof(DateOnly), new DateOnly(2024, 5, 1)),
            ("2024/05/01", typeof(DateTime), new DateTime(2024, 5, 1, 0, 0, 0, DateTimeKind.Utc)),
            ("1 May 2024", typeof(DateOnly), new DateOnly(2024, 5, 1)),
            ("May 1, 2024 13:45", typeof(DateTime), new DateTime(2024, 5, 1, 13, 45, 0, DateTimeKind.Utc)),
            ("2024-13-05", typeof(DateOnly), null),
            ("03.04.2025", typeof(DateTime), null),
            ("03/04/2025", typeof(DateOnly), null),
            ("03-04-2025 10:00", typeof(DateTimeOffset), null),
            ("25.04.2025", typeof(DateOnly), null),
            ("3 Apr 25", typeof(DateOnly), null),
            ("May 2024", typeof(DateTime), null),
            ("10:30", typeof(DateTime), null),
            ("12:30", typeof(TimeSpan), new TimeSpan(12, 30, 0)),
            ("9", typeof(TimeSpan), null),
            ("1130", typeof(TimeSpan), null),
            ("49:00:00", typeof(TimeSpan), null),
            ("AQL/", typeof(byte[]), new byte[] { 1, 2, 255 }),
            ("0x0aff", typeof(byte[]), new byte[] { 10, 255 }),
            ("forty", typeof(int), null),
            ("300", typeof(byte), null),
            ("1234567890123456789012345678.0123456789", typeof(decimal), null),
            ("0.0000000001234567890123456789", typeof(decimal), 0.0000000001234567890123456789m),
        }, row => Assert.Equal(row.Value, ImportTypes.TryConvert(row.Text, row.Type, out object value) ? value : null), row => $"{row.Text} as {row.Type.Name}");
        // A file's column is read in one order, told by any day past 12, asked where none is, and in none where its rows tell both.
        Cases.Each(new (string Holds, string?[] Column, bool? DayFirst, bool Asked, string?[] Read)[]
        {
            ("a day past 12 first", ["03.04.2025", null, "25.04.2025 10:30"], true, false, ["2025-04-03", null, "2025-04-25 10:30"]),
            ("a day past 12 second", ["03/04/2025", "04/25/2025"], false, false, ["2025-03-04", "2025-04-25"]),
            ("none", ["03.04.2025", "2025-04-25"], null, true, [null, null]),
            ("the same either way", ["03.03.2025"], null, false, [null]),
            ("both", ["25.04.2025", "04.25.2025", "03.04.2025"], null, false, [null, null, null]),
            ("no day at all", ["tomorrow", "", null], null, false, [null, null, null]),
            ("two kinds of separator", ["03.04/2025"], null, false, [null]),
            ("no day either way", ["00.05.2025", "01/02/0000"], null, false, [null, null]),
        }, row =>
        {
            DateOrder order = new();
            Array.ForEach(row.Column, order.See);
            Assert.Equal((row.DayFirst, row.Asked), (order.DayFirst, order.IsAsked));
            Assert.Equal(row.Read, row.Column.Select(text => order.DayFirst is { } first ? DatedText.YearBefore(text, first) : null));
        }, row => row.Holds);
        Cases.Each(new (DatabaseKind Kind, string Sql, bool May)[]
        {
            (DatabaseKind.MySql, "CREATE TABLE seen (id int)", true),
            (DatabaseKind.MySql, "LOCK TABLES seen WRITE", true),
            (DatabaseKind.MySql, "CALL tidy()", true),
            (DatabaseKind.MySql, "UPDATE seen SET id = 1", false),
            (DatabaseKind.MySql, "SAVEPOINT a", false),
            (DatabaseKind.MySql, "SELECT id FROM seen", false),
            (DatabaseKind.Postgres, "CREATE TABLE seen (id int)", false),
        }, row => Assert.Equal(row.May, SqlText.MayCommit(row.Sql, row.Kind)), row => $"{row.Kind}: {row.Sql}");
        // Sent as written, never taken for the console's own COMMIT.
        Assert.True(SqlText.Prepares("prepare transaction 'x'", DatabaseKind.Postgres) && SqlText.TransactionOf("PREPARE TRANSACTION 'x'", DatabaseKind.Postgres) is null);
        Assert.False(SqlText.Prepares("PREPARE transactions AS SELECT 1", DatabaseKind.Postgres));
        // What completion writes for a name is what the database reads as it: quoted where the word is reserved there, and nowhere else.
        Cases.Each(new (DatabaseKind Kind, string Name, string Written)[]
        {
            (DatabaseKind.SqlServer, "Order", "[Order]"), (DatabaseKind.SqlServer, "User", "[User]"), (DatabaseKind.SqlServer, "Key", "[Key]"), (DatabaseKind.SqlServer, "Status", "Status"),
            (DatabaseKind.MySql, "order", "`order`"), (DatabaseKind.MySql, "key", "`key`"), (DatabaseKind.MySql, "user", "user"),
            (DatabaseKind.Postgres, "order", "\"order\""), (DatabaseKind.Postgres, "user", "\"user\""), (DatabaseKind.Postgres, "key", "key"), (DatabaseKind.Postgres, "Status", "\"Status\""),
            (DatabaseKind.Sqlite, "Group", "\"Group\""), (DatabaseKind.Sqlite, "Key", "Key"), (DatabaseKind.DuckDb, "table", "\"table\""), (DatabaseKind.DuckDb, "name", "name"),
        }, row => Assert.Equal(row.Written, SqlCompletions.Quoted(row.Name, row.Kind)), row => $"{row.Kind}: {row.Name}");
        // The tables whose every row a text's statements reach, each named as written, one read beside others in brackets.
        Cases.Each(new (DatabaseKind Kind, string Sql, string Tables)[]
        {
            (DatabaseKind.Sqlite, "update Trees set Name = 'where'", "Trees"),
            (DatabaseKind.Sqlite, "UPDATE Trees SET Name = 'Oak' -- WHERE Id = 1", "Trees"),
            (DatabaseKind.Sqlite, "UPDATE Trees SET Name = 'Oak' WHERE Id = 1; DELETE FROM main.\"Old trees\"", "main.\"Old trees\""),
            (DatabaseKind.Sqlite, "UPDATE Trees SET Height = (SELECT max(h) FROM Seen WHERE Id = 1)", "Trees"),
            (DatabaseKind.Sqlite, "UPDATE OR IGNORE Trees SET Name = 'Oak'", "Trees"),
            (DatabaseKind.Sqlite, "INSERT INTO Trees VALUES (1) ON CONFLICT DO UPDATE SET Name = 'Oak'", ""),
            (DatabaseKind.Sqlite, "CREATE TRIGGER t AFTER UPDATE ON Trees BEGIN DELETE FROM Seen; END", ""),
            (DatabaseKind.Sqlite, "UPDATE Trees", ""),
            (DatabaseKind.Sqlite, "SELECT 'DELETE FROM Trees'", ""),
            (DatabaseKind.Postgres, "WITH gone AS (DELETE FROM trees RETURNING *) SELECT * FROM gone WHERE id = 1", "trees"),
            (DatabaseKind.Postgres, "WITH old AS (SELECT id FROM trees WHERE id < 3) UPDATE trees SET name = 'oak'", "trees"),
            (DatabaseKind.Postgres, "UPDATE ONLY public.trees SET name = s.name FROM seen s", "[public.trees]"),
            (DatabaseKind.Postgres, "EXPLAIN UPDATE trees SET name = 'oak'", ""),
            (DatabaseKind.Postgres, "EXPLAIN ANALYZE UPDATE trees SET name = 'oak'", "trees"),
            (DatabaseKind.Postgres, "SELECT * FROM trees FOR UPDATE", ""),
            (DatabaseKind.MySql, "DELETE FROM trees LIMIT 10", ""),
            (DatabaseKind.MySql, "UPDATE trees t JOIN seen s ON s.id = t.id SET t.name = s.name", ""),
            (DatabaseKind.MySql, "UPDATE `trees` SET name = 'oak' # WHERE id = 1", "`trees`"),
            (DatabaseKind.MySql, "INSERT INTO trees VALUES (1) ON DUPLICATE KEY UPDATE name = 'oak'", ""),
            (DatabaseKind.SqlServer, "UPDATE Trees SET Name = CASE WHEN Id = 1 THEN 'a' ELSE 'b' END WHERE Id < 3", ""),
            (DatabaseKind.SqlServer, "DELETE FROM dbo.Trees SELECT * FROM Seen WHERE Id = 1", "dbo.Trees"),
            (DatabaseKind.SqlServer, "DECLARE @n int SET @n = 1 UPDATE [Trees] SET Name = 'a' SET @n = 2", "[Trees]"),
            (DatabaseKind.SqlServer, "WITH d AS (SELECT * FROM Trees WHERE Id > 3) DELETE FROM d", ""),
            (DatabaseKind.SqlServer, "DELETE FROM Archive..Trees; DELETE far...Trees", "Archive..Trees, far...Trees"),
            (DatabaseKind.SqlServer, "DELETE TOP (10) FROM Trees", ""),
            (DatabaseKind.SqlServer, "DELETE FROM @seen", ""),
            (DatabaseKind.SqlServer, "UPDATE STATISTICS Trees", ""),
            (DatabaseKind.SqlServer, "MERGE Trees t USING Seen s ON t.Id = s.Id WHEN MATCHED THEN UPDATE SET Name = s.Name WHEN NOT MATCHED BY SOURCE THEN DELETE;", ""),
            (DatabaseKind.MongoDb, "db.trees.deleteMany({})", ""),
        }, row => Assert.Equal(row.Tables, string.Join(", ", SqlWholeTables.Of(row.Sql, row.Kind).Select(w => w.Alone ? w.Named : $"[{w.Named}]"))), row => $"{row.Kind}: {row.Sql}");
        // Its rows are counted apart only where nothing before it in its run may have its name mean another table.
        Cases.Each(new (DatabaseKind Kind, string Sql, bool Counts)[]
        {
            (DatabaseKind.SqlServer, "DELETE FROM Orders", true),
            (DatabaseKind.SqlServer, "-- all of them\nDELETE FROM dbo.Orders; PRINT 'done'", true),
            (DatabaseKind.SqlServer, "DELETE FROM Archive..Orders", true),
            (DatabaseKind.SqlServer, "DELETE FROM [other server].Archive.dbo.Orders", false),
            (DatabaseKind.SqlServer, "DELETE FROM far...Orders", false),
            (DatabaseKind.SqlServer, "USE Archive; DELETE FROM Orders", false),
            (DatabaseKind.SqlServer, "USE Archive DELETE FROM Orders", false),
            (DatabaseKind.SqlServer, "EXEC Chooses 'Archive' UPDATE Orders SET Paid = 1", false),
            (DatabaseKind.SqlServer, "INSERT INTO Orders SELECT * FROM New DELETE Orders", false),
            (DatabaseKind.SqlServer, "BEGIN TRAN; DELETE FROM Orders", false),
            (DatabaseKind.MySql, "DELETE FROM archive.orders", true),
            (DatabaseKind.MySql, "USE archive; DELETE FROM orders", false),
            (DatabaseKind.Postgres, "WITH made AS (INSERT INTO orders VALUES (1) RETURNING id) DELETE FROM orders", false),
            (DatabaseKind.Postgres, "DELETE FROM orders USING customers", false),
        }, row => Assert.Equal(row.Counts, Assert.Single(SqlWholeTables.Of(row.Sql, row.Kind)).Counts), row => $"{row.Kind}: {row.Sql}");
        Cases.Each(new (DatabaseKind Kind, string Sql, bool Commits)[]
        {
            (DatabaseKind.Postgres, "COMMIT", true),
            (DatabaseKind.Postgres, "CREATE TABLE seen (id int)", false),
            (DatabaseKind.MySql, "CREATE TABLE seen (id int)", true),
            (DatabaseKind.SqlServer, "DELETE FROM Trees COMMIT", true),
            (DatabaseKind.SqlServer, "DELETE FROM Trees -- COMMIT", false),
        }, row => Assert.Equal(row.Commits, SqlText.Commits(row.Sql, row.Kind)), row => $"{row.Kind}: {row.Sql}");
        // Only what is surely no value of the type doesn't fit: what a server may read, or a type unknown, is left to the database.
        Cases.Each(new (DatabaseKind Kind, string Type, string[] Fit, string[] Unfit)[]
        {
            (DatabaseKind.Sqlite, "REAL", ["2", " -2.5e3 ", ".5"], ["tall", "", "1,5", "NaN", "0x10", "true"]),
            (DatabaseKind.Sqlite, "INTEGER", ["2", "2.5"], ["two"]),
            (DatabaseKind.Sqlite, "DECIMAL(10,2)", ["2"], ["two"]),
            (DatabaseKind.Sqlite, "BOOLEAN", ["Y", "false", "1", "on", "off"], ["maybe", "tr", "o", "fal"]),
            (DatabaseKind.Postgres, "boolean", ["tr", "off", "n"], ["o", "maybe"]),
            (DatabaseKind.Sqlite, "DATE", ["soon", ""], []),
            (DatabaseKind.Sqlite, "STRING", ["tall"], []),
            (DatabaseKind.Sqlite, "", ["tall"], []),
            (DatabaseKind.Postgres, "integer", ["2", "1_000", "0x1F"], ["2.5", "two", ""]),
            (DatabaseKind.Postgres, "numeric(10,2)", ["2.5", "NaN", "-inf"], ["two"]),
            (DatabaseKind.Postgres, "timestamp(3) with time zone", ["now", "8 January 1999", "infinity"], ["soon", ""]),
            (DatabaseKind.Postgres, "uuid", ["{a0eebc999c0b4ef8bb6d6bb9bd380a11}", "a0ee-bc99-9c0b-4ef8-bb6d-6bb9-bd38-0a11"], ["a0eebc99"]),
            (DatabaseKind.Postgres, "integer[]", ["{1,2}", "two"], []),
            (DatabaseKind.Postgres, "positive_int", ["two"], []),
            (DatabaseKind.MySql, "int unsigned", ["2", "2.0", "1e3"], ["2.5", "two"]),
            (DatabaseKind.MySql, "tinyint(1)", ["true", "0", "5"], ["maybe"]),
            (DatabaseKind.MySql, "year", ["two"], []),
            (DatabaseKind.SqlServer, "bit", ["true", "0"], ["maybe"]),
            (DatabaseKind.SqlServer, "datetime2(7)", ["2024-05-01", "1 May 2024"], ["soon", ""]),
            (DatabaseKind.SqlServer, "money", ["$5", "five"], []),
            (DatabaseKind.DuckDb, "DECIMAL(18,3)", ["2.5"], ["two"]),
            (DatabaseKind.DuckDb, "UINTEGER", ["2"], ["2.5"]),
            (DatabaseKind.DuckDb, "DOUBLE[]", ["[1, 2]"], []),
            (DatabaseKind.MongoDb, "int", ["two"], []),
        }, row =>
        {
            ColumnFit fit = new(row.Kind, "c", row.Type);
            Assert.True(fit.Fits(null), "NULL doesn't fit");
            Assert.DoesNotContain(row.Fit, text => !fit.Fits(text));
            Assert.DoesNotContain(row.Unfit, text => fit.Fits(text));
        }, row => $"{row.Kind} {row.Type}");
        Assert.False(new ColumnFit(DatabaseKind.Postgres, "data", "bytea", inFile: true).Fits("not Base64!"), "A file's text that is no Base64 fits a column of bytes");
        Cases.Each(new (string Holds, string[] File, bool Named, int?[] Into)[]
        {
            ("by name, case aside, a column the table lacks passed over", ["NAME", "id", "extra"], true, [1, 0, null]),
            ("a file naming none by place, a name matched first", ["column1", "name", "column3"], false, [0, 1, 2]),
        }, row => Assert.Equal(row.Into, ImportTypes.Mapped(row.File, ["id", "name", "price"], row.Named)), row => row.Holds);
        Cases.Each(new (string Holds, string Alias, string Config, string System, string Said)[]
        {
            ("the first value wins, IdentityFile's add up, and %-tokens and ~ are expanded", "bastion",
                "Host bastion\n  HostName %h.example.com\n  Port=2200\n  IdentityFile ~/.ssh/one\nHost *\n  User everyone\n  Port 22\n  IdentityFile %d/.ssh/two_%r\n", "",
                "bastion.example.com:2200 as everyone; keys /h/.ssh/one, /h/.ssh/two_everyone; jumps ; agent ; proxy "),
            ("a pattern written with ! takes a host out, Match host reads its HostName, and a quoted value keeps its space; ssh's usual keys", "db.internal",
                "Host db.internal\n  HostName 10.0.0.5\nHost *.internal !db.internal\n  User inside\nMatch host 10.*\n  IdentityAgent \"/run/agent sock\"\n", "",
                "10.0.0.5:22 as me; keys /h/.ssh/id_rsa, /h/.ssh/id_ecdsa, /h/.ssh/id_ed25519; jumps ; agent /run/agent sock; proxy "),
            ("Include's files are read in place, relative to ~/.ssh, ProxyJump kept as written", "app",
                "# hosts\nInclude conf.d/*\n", "", "app:22 as me; keys /h/.ssh/id_rsa, /h/.ssh/id_ecdsa, /h/.ssh/id_ed25519; jumps alice@jump1:2201, jump2; agent ; proxy "),
            ("the person's file before the system's, Match user and localuser, one negated", "bastion", "Host bastion\n  User alice\n",
                "Match user alice !localuser me\n  Port 2200\nMatch user alice localuser me\n  Port 2201\nHost *\n  User root\n",
                "bastion:2201 as alice; keys /h/.ssh/id_rsa, /h/.ssh/id_ecdsa, /h/.ssh/id_ed25519; jumps ; agent ; proxy "),
            ("Match exec runs its command, tokens expanded, tagged follows Tag, and final reads the files again for ProxyCommand", "app",
                "Host app\n  Tag edge\nMatch tagged edge exec \"ping %h\"\n  HostName app.internal\nMatch final host app.internal\n  ProxyCommand ssh -W %h:%p jump\n", "",
                "app.internal:22 as me; keys /h/.ssh/id_rsa, /h/.ssh/id_ecdsa, /h/.ssh/id_ed25519; jumps ; agent ; proxy ssh -W app.internal:22 jump"),
        }, row =>
        {
            Dictionary<string, string> files = new() { ["/h/.ssh/config"] = row.Config, ["/h/.ssh/conf.d/a"] = "Host app\n  ProxyJump alice@jump1:2201,jump2\n" };
            static string Slashed(string path) => path.Replace('\\', '/');
            files["/etc/ssh/ssh_config"] = row.System;
            SshHost host = SshConfig.Resolve(row.Alias, [("/h/.ssh/config", "/h/.ssh"), ("/etc/ssh/ssh_config", "/etc/ssh")],
                new SshReading("/h", "me", path => files.GetValueOrDefault(Slashed(path)),
                    pattern => [.. files.Keys.Where(f => Path.GetDirectoryName(Slashed(f))!.Replace('\\', '/') == Path.GetDirectoryName(Slashed(pattern))!.Replace('\\', '/')
                        && SshConfig.Wildcard(Path.GetFileName(f), Path.GetFileName(Slashed(pattern))))])
                {
                    Exec = command => command == "ping app",
                });
            Assert.Equal(row.Said, Slashed($"{host.HostName}:{host.Port} as {host.User}; keys {string.Join(", ", host.IdentityFiles)}; jumps {string.Join(", ", host.Jumps)}; "
                + $"agent {host.IdentityAgent}; proxy {host.ProxyCommand}"));
        }, row => row.Holds);
        Cases.Each(new (string Written, string Host, string? User, int? Port)[]
        {
            ("alice@jump1:2201", "jump1", "alice", 2201),
            ("ssh://bob@[::1]:22", "::1", "bob", 22),
            ("plain", "plain", null, null),
        }, row => Assert.Equal((row.Host, row.User, row.Port), SshConfig.Jump(row.Written)), row => row.Written);
        byte[] key = [0, 0, 0, 11, .. "ssh-ed25519"u8, 0, 0, 0, 4, 1, 2, 3, 4];
        string known = Convert.ToBase64String(key);
        string other = Convert.ToBase64String([.. key[..^1], 9]);
        byte[] salt = [7, 7, 7, 7];
        string hashed = $"|1|{Convert.ToBase64String(salt)}|{Convert.ToBase64String(System.Security.Cryptography.HMACSHA1.HashData(salt, "[jump]:2222"u8))}";
        Cases.Each(new (string Holds, string Text, string Host, int Port, KnownHostKey Said)[]
        {
            ("a line's names on port 22 know its key", $"# keys\nother.example,10.0.0.1 ssh-ed25519 {known}\n", "10.0.0.1", 22, KnownHostKey.Known),
            ("a bracketed name off port 22 with another key of the kind is changed", $"[jump]:2222 ssh-ed25519 {other}", "jump", 2222, KnownHostKey.Changed),
            ("a hashed name knows its key", $"{hashed} ssh-ed25519 {known}", "jump", 2222, KnownHostKey.Known),
            ("a key revoked is refused, though a line knows it", $"j* ssh-ed25519 {known}\n@revoked * ssh-ed25519 {known}", "jump", 22, KnownHostKey.Revoked),
            ("another kind's key leaves the host unknown", $"jump ssh-rsa {other}", "jump", 22, KnownHostKey.Unknown),
        }, row => Assert.Equal(row.Said, KnownHosts.Judge(row.Text, row.Host, row.Port, "ssh-ed25519", key)), row => row.Holds);
        Cases.Each(new (string Holds, KnownHostKey[] Said, bool Trusted, KnownHostKey Verdict)[]
        {
            ("a key the person trusted before is refused once a file revokes it", [KnownHostKey.Unknown, KnownHostKey.Revoked], true, KnownHostKey.Revoked),
            ("a key the person trusted is taken where a file knows another, as ssh's own trust would", [KnownHostKey.Changed], true, KnownHostKey.Known),
        }, row => Assert.Equal(row.Verdict, KnownHosts.Verdict(row.Said, row.Trusted)), row => row.Holds);
        TableShape products = new("products", [new("id", "integer", false), new("name", "varchar(40)", false), new("price", "numeric(6,2)", true)], ["id"], [], []);
        TableShape orders = new("orders", [new("id", "integer", false), new("product_id", "integer", true)], ["id"],
            [new ForeignKeyShape("orders_product", ["product_id"], "products", ["id"])], []);
        TableShape had = new("products", [new("id", "integer", false), new("name", "varchar(20)", false), new("note", "text", true)], ["id"], [], [new IndexShape("named", false, ["name"])]);
        TableShape legacy = new("legacy", [new("id", "integer", false)], ["id"], [], []);
        Cases.Each(new (string Holds, DatabaseKind Kind, string Schema, string[] Statements)[]
        {
            ("PostgreSQL: keys dropped first, tables made, columns added, changed and dropped, indexes, keys added, views, tables dropped last",
                DatabaseKind.Postgres, "public",
                ["DROP INDEX \"public\".\"named\"", "CREATE TABLE \"public\".\"orders\" (\n  \"id\" integer NOT NULL,\n  \"product_id\" integer,\n  PRIMARY KEY (\"id\")\n)",
                    "ALTER TABLE \"public\".\"products\" ALTER COLUMN \"name\" TYPE varchar(40)", "ALTER TABLE \"public\".\"products\" ADD COLUMN \"price\" numeric(6,2)",
                    "ALTER TABLE \"public\".\"products\" DROP COLUMN \"note\"",
                    "ALTER TABLE \"public\".\"orders\" ADD CONSTRAINT \"orders_product\" FOREIGN KEY (\"product_id\") REFERENCES \"public\".\"products\" (\"id\")",
                    "CREATE VIEW \"public\".\"cheap\" AS SELECT id FROM products", "DROP TABLE \"public\".\"legacy\""]),
            ("MySQL: a column changed whole, its key's index dropped on its table, a view made or replaced", DatabaseKind.MySql, "shop",
                ["DROP INDEX `named` ON `shop`.`products`", "CREATE TABLE `shop`.`orders` (\n  `id` integer NOT NULL,\n  `product_id` integer,\n  PRIMARY KEY (`id`)\n)",
                    "ALTER TABLE `shop`.`products` MODIFY COLUMN `name` varchar(40) NOT NULL", "ALTER TABLE `shop`.`products` ADD COLUMN `price` numeric(6,2)",
                    "ALTER TABLE `shop`.`products` DROP COLUMN `note`",
                    "ALTER TABLE `shop`.`orders` ADD CONSTRAINT `orders_product` FOREIGN KEY (`product_id`) REFERENCES `shop`.`products` (`id`)",
                    "CREATE OR REPLACE VIEW `shop`.`cheap` AS SELECT id FROM products", "DROP TABLE `shop`.`legacy`"]),
            ("SQLite: what it cannot change in place said as a comment, a new table made with its foreign keys", DatabaseKind.Sqlite, "",
                ["DROP INDEX \"named\"", "CREATE TABLE \"orders\" (\n  \"id\" integer NOT NULL,\n  \"product_id\" integer,\n  PRIMARY KEY (\"id\"),\n"
                    + "  FOREIGN KEY (\"product_id\") REFERENCES \"products\" (\"id\")\n)",
                    "-- SQLite cannot change the column name in place: make the table again with it as the source has it", "ALTER TABLE \"products\" ADD COLUMN \"price\" numeric(6,2)",
                    "ALTER TABLE \"products\" DROP COLUMN \"note\"", "CREATE VIEW \"cheap\" AS SELECT id FROM products", "DROP TABLE \"legacy\""]),
        }, row =>
        {
            string view = row.Kind == DatabaseKind.Sqlite ? "CREATE VIEW cheap AS SELECT id FROM products" : "SELECT id FROM products";
            IReadOnlyList<SchemaDifference> found = SchemaCompare.Differences(new SchemaShape(row.Kind, row.Schema, [products, orders], [new ViewShape("cheap", view)]),
                new SchemaShape(row.Kind, row.Schema, [had, legacy], []));
            Assert.Equal(row.Statements, found.SelectMany(d => d.Statements));
            Assert.Empty(SchemaCompare.Differences(new SchemaShape(row.Kind, row.Schema, [products], []), new SchemaShape(row.Kind, row.Schema, [products with { Columns = [.. products.Columns.Reverse()] }], [])));
        }, row => row.Holds);
        // A view kept as the statement that made it is made again with all of it past its name, and told apart by it.
        Cases.Each(new (DatabaseKind Kind, string Source, string Target, string[] Statements)[]
        {
            (DatabaseKind.Sqlite, "CREATE VIEW v(a,b) AS SELECT x,y FROM t", "CREATE VIEW v AS SELECT x,y FROM t", ["DROP VIEW \"v\"", "CREATE VIEW \"v\"(a,b) AS SELECT x,y FROM t"]),
            (DatabaseKind.Sqlite, "CREATE VIEW v(a, b) AS SELECT x,y FROM t", "create view \"v\" (a,b)  as select x,y from t", ["DROP VIEW \"v\"", "CREATE VIEW \"v\"(a, b) AS SELECT x,y FROM t"]),
            (DatabaseKind.Sqlite, "CREATE VIEW v AS SELECT x FROM t", "create view \"v\"  as select x from t", []),
            (DatabaseKind.SqlServer, "CREATE VIEW dbo.v WITH SCHEMABINDING AS SELECT x FROM dbo.t", "CREATE VIEW dbo.v AS SELECT x FROM dbo.t",
                ["CREATE OR ALTER VIEW [dbo].[v] WITH SCHEMABINDING AS SELECT x FROM dbo.t"]),
            (DatabaseKind.SqlServer, "CREATE OR ALTER VIEW [dbo].[v] ([a], [b]) WITH SCHEMABINDING, VIEW_METADATA\nAS SELECT x, y FROM dbo.t", "CREATE VIEW v([a], [c]) AS SELECT x, y FROM dbo.t",
                ["CREATE OR ALTER VIEW [dbo].[v] ([a], [b]) WITH SCHEMABINDING, VIEW_METADATA\nAS SELECT x, y FROM dbo.t"]),
            (DatabaseKind.SqlServer, "CREATE VIEW dbo.v WITH SCHEMABINDING AS SELECT x FROM dbo.t", "create or alter view v with schemabinding as select x from dbo.t", []),
        }, row =>
        {
            string schema = row.Kind == DatabaseKind.Sqlite ? string.Empty : "dbo";
            Assert.Equal(row.Statements, SchemaCompare.Differences(new SchemaShape(row.Kind, schema, [], [new ViewShape("v", row.Source)]), new SchemaShape(row.Kind, schema, [], [new ViewShape("v", row.Target)]))
                .SelectMany(d => d.Statements));
        }, row => row.Source);
        TableShape keyed = new("notes", [new("id", "int", false), new("code", "varchar(10)", false), new("flag", "int", false, "((0))")], ["id"], [], []) { PrimaryKeyName = "PK_a" };
        TableShape keyedThere = new("notes", [new("id", "int", false), new("code", "varchar(10)", false), new("flag", "int", false, "((1))")], ["code"], [], [])
        {
            PrimaryKeyName = "PK_b",
            DefaultNames = new Dictionary<string, string> { ["flag"] = "DF_flag" },
        };
        Cases.Each(new (string Holds, DatabaseKind Kind, SchemaShape Source, SchemaShape Target, string[] Statements)[]
        {
            ("SQL Server: a default dropped by its constraint's name and added again, a primary key dropped and added, a sequence, routine and trigger made or altered",
                DatabaseKind.SqlServer,
                new SchemaShape(DatabaseKind.SqlServer, "dbo", [keyed], [])
                {
                    Sequences = [new SequenceShape("numbers", "bigint", "1000", "1", "1", "9999", false)],
                    Routines = [new RoutineShape("add_one", "FUNCTION", "CREATE FUNCTION add_one(@x int) RETURNS int AS BEGIN RETURN @x + 1 END")],
                    Triggers = [new TriggerShape("stamp", "notes", "CREATE TRIGGER stamp ON notes AFTER UPDATE AS SET NOCOUNT ON")],
                },
                new SchemaShape(DatabaseKind.SqlServer, "dbo", [keyedThere], [])
                {
                    Sequences = [new SequenceShape("numbers", "bigint", "1000", "2", "1", "9999", false)],
                    Triggers = [new TriggerShape("stamp", "notes", "CREATE OR ALTER TRIGGER [dbo].[stamp] ON notes AFTER UPDATE AS SET NOCOUNT ON")],
                },
                ["ALTER SEQUENCE [dbo].[numbers] INCREMENT BY 1 MINVALUE 1 MAXVALUE 9999 NO CYCLE",
                    "ALTER TABLE [dbo].[notes] DROP CONSTRAINT [DF_flag]", "ALTER TABLE [dbo].[notes] ADD DEFAULT ((0)) FOR [flag]",
                    "ALTER TABLE [dbo].[notes] DROP CONSTRAINT [PK_b]", "ALTER TABLE [dbo].[notes] ADD CONSTRAINT [PK_a] PRIMARY KEY ([id])",
                    "CREATE OR ALTER FUNCTION [dbo].[add_one](@x int) RETURNS int AS BEGIN RETURN @x + 1 END"]),
            ("PostgreSQL: a primary key dropped by its name and added in one statement, a routine replaced, a trigger replaced, a sequence made and one dropped",
                DatabaseKind.Postgres,
                new SchemaShape(DatabaseKind.Postgres, "public", [keyed with { Columns = [.. keyed.Columns.Take(2)] }], [])
                {
                    Sequences = [new SequenceShape("numbers", "bigint", "1000", "1", "1", "9999", false)],
                    Routines = [new RoutineShape("keep()", "FUNCTION", "CREATE OR REPLACE FUNCTION public.keep() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NEW; END $$")],
                    Triggers = [new TriggerShape("stamp", "notes", "CREATE TRIGGER stamp BEFORE UPDATE ON public.notes FOR EACH ROW EXECUTE FUNCTION keep()")],
                },
                new SchemaShape(DatabaseKind.Postgres, "public", [keyedThere with { Columns = [.. keyedThere.Columns.Take(2)] }], [])
                {
                    Sequences = [new SequenceShape("old", "bigint", "1", "1", "1", "9999", false)],
                },
                ["CREATE SEQUENCE \"public\".\"numbers\" AS bigint START WITH 1000 INCREMENT BY 1 MINVALUE 1 MAXVALUE 9999 NO CYCLE",
                    "ALTER TABLE \"public\".\"notes\" DROP CONSTRAINT \"PK_b\", ADD PRIMARY KEY (\"id\")",
                    "CREATE OR REPLACE FUNCTION public.keep() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NEW; END $$",
                    "CREATE OR REPLACE TRIGGER stamp BEFORE UPDATE ON public.notes FOR EACH ROW EXECUTE FUNCTION keep()", "DROP SEQUENCE \"public\".\"old\""]),
            ("SQLite: an index dropped before the column it holds, and of two tables dropped the one referring to the other first", DatabaseKind.Sqlite,
                new SchemaShape(DatabaseKind.Sqlite, string.Empty, [new TableShape("t", [new("id", "integer", false)], ["id"], [], [])], []),
                new SchemaShape(DatabaseKind.Sqlite, string.Empty, [new TableShape("t", [new("id", "integer", false), new("gone", "text", true)], ["id"], [], [new IndexShape("held", false, ["gone"])]),
                    new TableShape("parent", [new("id", "integer", false)], ["id"], [], []),
                    new TableShape("child", [new("id", "integer", false), new("parent_id", "integer", true)], ["id"], [new ForeignKeyShape("child_parent", ["parent_id"], "parent", ["id"])], [])], []),
                ["DROP INDEX \"held\"", "ALTER TABLE \"t\" DROP COLUMN \"gone\"", "DROP TABLE \"child\"", "DROP TABLE \"parent\""]),
            ("PostgreSQL: a key to another schema's table kept to it, a partial index's WHERE, and a view's string in its letter case", DatabaseKind.Postgres,
                new SchemaShape(DatabaseKind.Postgres, "sales", [new TableShape("orders", [new("id", "integer", false), new("customer_id", "integer", true), new("email", "text", true)], ["id"],
                    [new ForeignKeyShape("orders_customer", ["customer_id"], "customers", ["id"], "shared")], [new IndexShape("active_email", true, ["email"], "USING btree (email) WHERE active")])],
                    [new ViewShape("states", "SELECT 'OPEN'::text AS state")]),
                new SchemaShape(DatabaseKind.Postgres, "sales", [new TableShape("orders", [new("id", "integer", false), new("customer_id", "integer", true), new("email", "text", true)], ["id"],
                    [new ForeignKeyShape("orders_customer", ["customer_id"], "customers", ["id"])], [new IndexShape("active_email", true, ["email"], "USING btree (email)")])],
                    [new ViewShape("states", "SELECT 'open'::text AS state")]),
                ["ALTER TABLE \"sales\".\"orders\" DROP CONSTRAINT \"orders_customer\"", "DROP INDEX \"sales\".\"active_email\"",
                    "CREATE UNIQUE INDEX \"active_email\" ON \"sales\".\"orders\" USING btree (email) WHERE active",
                    "ALTER TABLE \"sales\".\"orders\" ADD CONSTRAINT \"orders_customer\" FOREIGN KEY (\"customer_id\") REFERENCES \"shared\".\"customers\" (\"id\")",
                    "DROP VIEW \"sales\".\"states\"", "CREATE VIEW \"sales\".\"states\" AS SELECT 'OPEN'::text AS state"]),
            ("MySQL: a primary key changed in one statement, a trigger said again from its parts under the target's names", DatabaseKind.MySql,
                new SchemaShape(DatabaseKind.MySql, "shop", [keyed with { Columns = [.. keyed.Columns.Take(2)] }], [])
                {
                    Triggers = [new TriggerShape("stamp", "notes", "BEFORE UPDATE FOR EACH ROW SET NEW.code = NEW.code")],
                },
                new SchemaShape(DatabaseKind.MySql, "shop", [keyedThere with { Columns = [.. keyedThere.Columns.Take(2)] }], []),
                ["ALTER TABLE `shop`.`notes` DROP PRIMARY KEY, ADD PRIMARY KEY (`id`)",
                    "CREATE TRIGGER `shop`.`stamp` BEFORE UPDATE ON `shop`.`notes` FOR EACH ROW SET NEW.code = NEW.code"]),
        }, row =>
        {
            Assert.Equal(row.Statements, SchemaCompare.Differences(row.Source, row.Target).SelectMany(d => d.Statements));
            Assert.Empty(SchemaCompare.Differences(row.Source, row.Source));
        }, row => row.Holds);
        (IReadOnlyList<DiagramBox> boxes, IReadOnlyList<DiagramLine> lines) = DiagramLayout.Place(new SchemaShape(DatabaseKind.Postgres, "public", [orders, products], []), _ => 100);
        Assert.Equal(["products 0,0", "orders 156,0"], boxes.Select(b => $"{b.Table.Name} {b.X},{b.Y}"));
        Assert.Equal([(156d, 61d), (128d, 61d), (128d, 37d), (100d, 37d)], Assert.Single(lines).Points);
        TableShape reviews = new("reviews", [new("id", "integer", false), new("product_id", "integer", true)], ["id"], [new ForeignKeyShape("reviews_product", ["product_id"], "products", ["id"])], []);
        (_, IReadOnlyList<DiagramLine> shared) = DiagramLayout.Place(new SchemaShape(DatabaseKind.Postgres, "public", [orders, products, reviews], []), _ => 100);
        Assert.Equal([125d, 131d], shared.Select(l => l.Points[1].X).Order());
        (IReadOnlyList<DiagramBox> left, IReadOnlyList<DiagramLine> moved) = DiagramLayout.Place(new SchemaShape(DatabaseKind.Postgres, "public", [orders, products], []), _ => 100,
            new Dictionary<string, (double X, double Y)> { ["orders"] = (400, 300) });
        Assert.Equal((400d, 300d), (left.Single(b => b.Table.Name == "orders").X, left.Single(b => b.Table.Name == "orders").Y));
        Assert.Equal([(400d, 361d), (128d, 361d), (128d, 37d), (100d, 37d)], Assert.Single(moved).Points);
        // The arrows go to the nearest row of boxes that way, then the one most in line; none chosen yet, to the first.
        (IReadOnlyList<DiagramBox> three, _) = DiagramLayout.Place(new SchemaShape(DatabaseKind.Postgres, "public", [orders, products, reviews], []), _ => 100);
        DiagramBox Box(string table) => three.Single(b => b.Table.Name == table);
        Assert.Equal(["products", "orders", "reviews", "orders", "products", null],
            new (DiagramBox? From, int Across, int Down)[] { (null, 1, 0), (Box("products"), 1, 0), (Box("orders"), 0, 1), (Box("reviews"), 0, -1), (Box("orders"), -1, 0), (Box("products"), -1, 0) }
                .Select(arrow => GraphNodes.Toward([.. three.Select(b => (b.Table.Name, new GraphBox(b.X, b.Y, b.Width, b.Height)))], arrow.From?.Table.Name, arrow.Across, arrow.Down)));
        // Copied as Mermaid, each table an entity, each key a line from the table it refers to, what Mermaid cannot read said as written.
        Assert.Equal("""
            erDiagram
                e0["orders"] {
                    integer id PK
                    integer product_id FK
                }
                e1["products"] {
                    integer id PK
                    varchar(40) name "not null"
                    numeric(6_2) price "numeric(6,2)"
                }
                e1 |o--o{ e0 : "orders_product"

            """.ReplaceLineEndings("\n"), DiagramLayout.MermaidOf(new SchemaShape(DatabaseKind.Postgres, "public", [orders, products], [])));
    }
}
