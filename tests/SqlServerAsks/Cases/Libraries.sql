-- What Entity Framework 6 and Core say by themselves, and what stands beside it.
CREATE TABLE makers (id int IDENTITY CONSTRAINT pk_makers PRIMARY KEY, name nvarchar(20) NOT NULL)
CREATE TABLE goods (id int IDENTITY CONSTRAINT pk_goods PRIMARY KEY, name nvarchar(20) NULL, price decimal(18,2) NOT NULL DEFAULT 0, maker int NULL CONSTRAINT fk_goods REFERENCES makers(id), made datetime2 NULL)
INSERT INTO makers VALUES (N'Ann'), (N'Bob'), (N'Cyd')
INSERT INTO goods(name, price, maker) VALUES (N'a', 5, 1), (N'b', 3, 1), (N'c', 4, 2), (N'd', 3, 1), (N'e', 9, NULL)
-- Its edition.
SELECT CAST(SERVERPROPERTY('EngineEdition') AS int) / 100
SELECT CASE WHEN SERVERPROPERTY('EngineEdition') <> 5 THEN 'own' ELSE 'cloud' END
IF SERVERPROPERTY('EngineEdition') <> 5 SELECT 'own'
if serverproperty('EngineEdition') <> 5 execute sp_executesql N'SELECT 1 AS x'
SELECT SERVERPROPERTY('NoSuchThing')
SELECT CAST(SERVERPROPERTY('Collation') AS nvarchar(60)), CAST(SERVERPROPERTY('IsClustered') AS int), CAST(SERVERPROPERTY('IsIntegratedSecurityOnly') AS int)
-- Numbers over rows.
SELECT id, ROW_NUMBER() OVER (ORDER BY price DESC, id) AS n FROM goods ORDER BY id
SELECT id, row_number() OVER (PARTITION BY maker ORDER BY price, id) AS n FROM goods ORDER BY id
SELECT id, RANK() OVER (ORDER BY price) AS r, DENSE_RANK() OVER (ORDER BY price) AS d FROM goods ORDER BY id
SELECT id, ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) FROM goods WHERE id = 1
SELECT id, ROW_NUMBER() OVER (ORDER BY (SELECT 1)) FROM goods WHERE id = 1
SELECT id, ROW_NUMBER() OVER (ORDER BY name DESC) + 1 AS n FROM goods ORDER BY n
SELECT TOP (2) e.id, e.name FROM (SELECT g.id AS id, g.name AS name, row_number() OVER (ORDER BY g.id ASC) AS row_number FROM goods AS g) AS e WHERE e.row_number > 1 ORDER BY e.id ASC
SELECT m.name, g1.id, g1.name FROM makers AS m LEFT JOIN (SELECT g0.id, g0.maker, g0.name FROM (SELECT g.id, g.maker, g.name, ROW_NUMBER() OVER(PARTITION BY g.maker ORDER BY g.price) AS row FROM goods AS g WHERE g.id <> 4) AS g0 WHERE g0.row <= 1) AS g1 ON m.id = g1.maker ORDER BY m.id
SELECT ROW_NUMBER() FROM goods
SELECT ROW_NUMBER() OVER () FROM goods
SELECT ROW_NUMBER() OVER (PARTITION BY id) FROM goods
SELECT id FROM goods WHERE ROW_NUMBER() OVER (ORDER BY id) = 1
SELECT ROW_NUMBER() OVER (ORDER BY 1) FROM goods
SELECT maker, COUNT(*) AS c, ROW_NUMBER() OVER (ORDER BY COUNT(*) DESC, maker) AS n FROM goods GROUP BY maker ORDER BY n
SELECT id, COUNT(*) OVER () AS c FROM goods WHERE id < 3 ORDER BY id
SELECT id, COUNT(*) OVER (PARTITION BY maker) AS c FROM goods ORDER BY id
-- A query for each row of another.
SELECT m.name, x.id, x.price FROM makers AS m OUTER APPLY (SELECT TOP (1) g.id, g.price FROM goods AS g WHERE g.maker = m.id ORDER BY g.price DESC, g.id) AS x ORDER BY m.id
SELECT m.name, x.id, x.price FROM makers AS m CROSS APPLY (SELECT TOP (1) g.id, g.price FROM goods AS g WHERE g.maker = m.id ORDER BY g.price DESC, g.id) AS x ORDER BY m.id
SELECT m.name, x.id FROM makers AS m CROSS APPLY (SELECT TOP (2) g.id, g.price FROM goods AS g WHERE g.maker = m.id ORDER BY g.id) AS x WHERE x.price > 1 ORDER BY m.id, x.id
SELECT m.name, x.n, x.total FROM makers AS m OUTER APPLY (SELECT COUNT(*) AS n, SUM(g.price) AS total FROM goods AS g WHERE g.maker = m.id) AS x ORDER BY m.id
SELECT g.id, v.a, v.b FROM goods AS g CROSS APPLY (VALUES (g.price, N'one'), (g.price * 2, N'two')) AS v(a, b) WHERE g.id = 1 ORDER BY v.b
SELECT m.name, x.id, h.name FROM makers AS m OUTER APPLY (SELECT TOP (1) g.id FROM goods AS g WHERE g.maker = m.id ORDER BY g.id DESC) AS x LEFT JOIN goods AS h ON h.id = x.id ORDER BY m.id
SELECT m.name, y.id FROM makers AS m CROSS APPLY (SELECT g.id, g.maker FROM goods AS g WHERE g.maker = m.id) AS x OUTER APPLY (SELECT TOP (1) k.id FROM goods AS k WHERE k.maker = x.maker AND k.id > x.id ORDER BY k.id) AS y ORDER BY m.id, y.id
SELECT m.name, x.made, x.name FROM makers AS m OUTER APPLY (SELECT TOP (1) g.made, g.name FROM goods AS g WHERE g.maker = m.id) AS x WHERE m.id = 3
-- What a statement that writes gives back.
INSERT INTO makers (name) OUTPUT INSERTED.id VALUES (N'Dan')
INSERT INTO makers (name) OUTPUT INSERTED.id, INSERTED.name AS given, 1 AS one VALUES (N'Eve'), (N'Fay')
INSERT INTO makers (name) OUTPUT INSERTED.* VALUES (N'Gus')
SET IMPLICIT_TRANSACTIONS OFF; SET NOCOUNT ON; INSERT INTO makers (name) OUTPUT INSERTED.id VALUES (N'Hal'); SET NOCOUNT OFF
UPDATE goods SET price = 7 OUTPUT 1 WHERE id = 1
UPDATE goods SET price = price + 1 OUTPUT DELETED.price AS was, INSERTED.price AS now, INSERTED.id WHERE maker = 1
UPDATE goods SET price = 7 OUTPUT 1 WHERE id = 99
DELETE FROM goods OUTPUT 1 WHERE id = 5
DELETE FROM goods OUTPUT DELETED.id, DELETED.name WHERE id IN (4)
INSERT INTO goods(name) OUTPUT INSERTED.id, INSERTED.price, INSERTED.name SELECT name FROM makers WHERE id < 3
INSERT INTO goods(name, maker) OUTPUT INSERTED.id VALUES (N'x', 99)
INSERT INTO makers (name) OUTPUT DELETED.id VALUES (N'no')
UPDATE makers SET name = name OUTPUT nothing.id WHERE id = 1
INSERT INTO makers (name) OUTPUT INSERTED.id VALUES (N'Ida'); SELECT @@ROWCOUNT, SCOPE_IDENTITY()
DECLARE @new TABLE (id int); INSERT INTO makers (name) OUTPUT INSERTED.id INTO @new VALUES (N'Jo'); SELECT id FROM @new
-- Rows put in, changed and taken out by one statement.
MERGE makers USING (VALUES (N'Kim', 0), (N'Lea', 1)) AS i (name, _Position) ON 1 = 0 WHEN NOT MATCHED THEN INSERT (name) VALUES (i.name) OUTPUT INSERTED.id, i._Position;
MERGE goods USING (VALUES (N'm1', 1.5, 1, 0), (N'm2', 2.5, NULL, 1), (N'm3', 3.5, 2, 2)) AS i (name, price, maker, _Position) ON 1=0 WHEN NOT MATCHED THEN INSERT (name, price, maker) VALUES (i.name, i.price, i.maker) OUTPUT INSERTED.id, i._Position;
SELECT id, name, price, maker FROM goods ORDER BY id
MERGE INTO makers AS t USING (SELECT 1 AS id, N'Ann2' AS name UNION ALL SELECT 77, N'New') AS s ON t.id = s.id WHEN MATCHED THEN UPDATE SET name = s.name WHEN NOT MATCHED BY TARGET THEN INSERT (name) VALUES (s.name);
SELECT id, name FROM makers ORDER BY id
MERGE makers AS t USING (SELECT 77 AS id) AS s ON t.id = s.id WHEN NOT MATCHED THEN INSERT (name) VALUES (N'z') OUTPUT $action, INSERTED.name;
MERGE makers AS t USING (SELECT 2 AS id) AS s ON t.id = s.id WHEN MATCHED AND t.name = N'Bob' THEN DELETE;
MERGE makers AS t USING (SELECT 6 AS id UNION ALL SELECT 6) AS s ON t.id = s.id WHEN MATCHED THEN UPDATE SET name = N'twice';
MERGE makers AS t USING (SELECT 6 AS id) AS s ON t.id = s.id WHEN MATCHED THEN UPDATE SET name = N'once'
MERGE goods USING (VALUES (N'bad', 99, 0)) AS i (name, maker, _Position) ON 1=0 WHEN NOT MATCHED THEN INSERT (name, maker) VALUES (i.name, i.maker) OUTPUT INSERTED.id, i._Position;
-- A mark that is another each time a row is written.
CREATE TABLE stamped (id int IDENTITY PRIMARY KEY, name nvarchar(20) NULL, v rowversion NOT NULL)
INSERT INTO stamped (name) VALUES (N'one')
SELECT id, name, DATALENGTH(v), CASE WHEN v > 0x0000000000000000 THEN 'more' END FROM stamped
SELECT v FROM stamped WHERE id = 0
DECLARE @was binary(8); SELECT @was = v FROM stamped WHERE id = 1; UPDATE stamped SET name = N'two' WHERE id = 1 AND v = @was; SELECT @@ROWCOUNT; SELECT CASE WHEN v > @was THEN 'more' ELSE 'same' END FROM stamped
DECLARE @was binary(8) = 0x01; UPDATE stamped SET name = N'three' OUTPUT INSERTED.id WHERE id = 1 AND v = @was; SELECT @@ROWCOUNT
INSERT INTO stamped (name, v) VALUES (N'no', 0x01)
UPDATE stamped SET v = 0x01
INSERT INTO stamped DEFAULT VALUES; SELECT COUNT(DISTINCT v) FROM stamped
CREATE TABLE stamped2 (a int, v timestamp, w rowversion)
CREATE TABLE stamped3 (a int, timestamp)
SELECT name, max_length, is_nullable FROM sys.columns WHERE object_id = OBJECT_ID('stamped') ORDER BY column_id
-- How a database is made and moved on.
IF EXISTS (SELECT * FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_TYPE = 'BASE TABLE') SELECT 1 ELSE SELECT 0
IF EXISTS (SELECT * FROM [sys].[objects] o WHERE [o].[type] = 'U' AND [o].[is_ms_shipped] = 0 AND [o].[object_id] NOT IN (SELECT [ep].[major_id] FROM [sys].[extended_properties] AS [ep] WHERE [ep].[minor_id] = 0 AND [ep].[class] = 1 AND [ep].[name] = N'microsoft_database_tools_support')) SELECT 1 ELSE SELECT 0
DECLARE @result int; EXEC @result = sp_getapplock @Resource = '__EFMigrationsLock', @LockOwner = 'Session', @LockMode = 'Exclusive'; SELECT @result
DECLARE @result int; EXEC @result = sp_releaseapplock @Resource = '__EFMigrationsLock', @LockOwner = 'Session'; SELECT @result
IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'id', N'name') AND [object_id] = OBJECT_ID(N'[makers]')) SELECT 'has numbers'
SELECT name, is_identity FROM sys.identity_columns WHERE object_id = OBJECT_ID('makers')
CREATE TABLE few (id int PRIMARY KEY, name nvarchar(20) NULL, kind int NULL)
CREATE UNIQUE INDEX ix_few ON few (name) WHERE name IS NOT NULL
INSERT INTO few VALUES (1, NULL, 1), (2, NULL, 1), (3, N'a', 1)
INSERT INTO few VALUES (4, N'a', 1)
CREATE INDEX ix_few2 ON few (kind) INCLUDE (name) WHERE kind > 1 AND name IS NOT NULL
CREATE UNIQUE INDEX ix_few3 ON few (kind) WHERE name = N'a'
DECLARE @var nvarchar(max); SELECT @var = QUOTENAME(OBJECT_NAME([c].[default_object_id])) FROM [sys].[columns] [c] WHERE [c].[object_id] = OBJECT_ID(N'[goods]') AND [c].[name] = N'price'; SELECT LEFT(@var, 12); IF @var IS NOT NULL EXEC(N'ALTER TABLE [goods] DROP CONSTRAINT ' + @var + ';')
DECLARE @var sysname; SELECT @var = [d].[name] FROM [sys].[default_constraints] [d] INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id] WHERE ([d].[parent_object_id] = OBJECT_ID(N'[goods]') AND [c].[name] = N'price'); SELECT @var
ALTER TABLE goods ALTER COLUMN price decimal(18,3) NOT NULL
ALTER TABLE goods ADD DEFAULT 1.5 FOR price
INSERT INTO goods(name) OUTPUT INSERTED.price VALUES (N'preset')
SELECT OBJECT_NAME(OBJECT_ID('goods')), OBJECT_NAME(0), SCHEMA_NAME(1), SCHEMA_NAME()
SELECT is_read_committed_snapshot_on FROM sys.databases WHERE name = DB_NAME()
SELECT state_desc, state FROM sys.databases WHERE name = 'Cases'
SELECT Count(*) FROM INFORMATION_SCHEMA.TABLES AS t WHERE t.TABLE_SCHEMA + '.' + t.TABLE_NAME IN ('dbo.makers','dbo.goods') OR t.TABLE_NAME = 'EdmMetadata'
-- Tables of a batch's own.
DECLARE @t TABLE (id int PRIMARY KEY, name nvarchar(10) DEFAULT N'none', n int IDENTITY); INSERT INTO @t(id) VALUES (3), (1); INSERT INTO @t(id, name) VALUES (2, N'two'); UPDATE @t SET name = N'x' WHERE id = 3; DELETE FROM @t WHERE id = 1; SELECT t.id, t.name, t.n FROM @t AS t ORDER BY t.id
DECLARE @t TABLE (id int); INSERT INTO @t SELECT id FROM makers WHERE id < 3; SELECT m.name FROM makers m JOIN @t t ON t.id = m.id ORDER BY m.id
SELECT id FROM @t
BEGIN TRAN; DECLARE @t TABLE (id int); INSERT INTO @t VALUES (1); ROLLBACK; SELECT COUNT(*) FROM @t
-- Names given anew.
CREATE TABLE wrong_rule (a int, b int CHECK (b > a))
CREATE TABLE parts (id int IDENTITY CONSTRAINT pk_parts PRIMARY KEY, rate int NOT NULL CONSTRAINT df_rate DEFAULT 3, kind nvarchar(10) NULL, up int NULL CONSTRAINT fk_up REFERENCES parts(id), CONSTRAINT ck_kind CHECK (kind <> N'no' AND rate > 0))
CREATE INDEX ix_rate ON parts(rate, kind); CREATE UNIQUE INDEX ux_kind ON parts(kind) WHERE rate > 5
CREATE TABLE pieces (id int PRIMARY KEY, part int NOT NULL CONSTRAINT fk_part REFERENCES parts(id) ON DELETE CASCADE)
INSERT INTO parts(rate, kind) VALUES (1, N'a'), (9, N'b'); INSERT INTO pieces VALUES (1, 1), (2, 2)
EXEC sp_rename N'[parts].[rate]', N'weight', 'COLUMN'
EXEC sp_rename N'parts.id', N'number', N'COLUMN'
SELECT * FROM parts ORDER BY number
SELECT rate FROM parts
INSERT INTO parts(kind) VALUES (N'c'); SELECT number, weight FROM parts WHERE kind = N'c'
INSERT INTO parts(weight) VALUES (0)
INSERT INTO parts(weight, kind) VALUES (7, N'b')
INSERT INTO pieces VALUES (3, 99)
EXEC sp_rename N'[parts].[ix_rate]', N'ix_weight', N'INDEX'
SELECT name FROM sys.indexes WHERE object_id = OBJECT_ID('parts') ORDER BY name
EXEC sp_rename N'[dbo].[parts]', N'things'
SELECT COUNT(*) FROM parts
SELECT t.number, p.id FROM things t JOIN pieces p ON p.part = t.number ORDER BY p.id
DELETE FROM things WHERE number = 1; SELECT id, part FROM pieces
INSERT INTO pieces VALUES (3, 99)
INSERT INTO things(weight, kind) VALUES (7, N'b')
DROP INDEX ix_weight ON things
EXEC sp_rename N'[pk_parts]', N'pk_things', N'OBJECT'
EXEC sp_rename N'things.nothing', N'x', N'COLUMN'
EXEC sp_rename N'nowhere', N'x'
EXEC sp_rename N'things.weight', N'kind', N'COLUMN'
EXEC sp_rename N'things', N'pieces'
SELECT name FROM sys.objects WHERE name LIKE '%things%' ORDER BY name
-- Parts of a long text.
DECLARE @l nvarchar(max) = N'abcdef'; SELECT SUBSTRING(@l, 2, 3), LEFT(@l, 2), RIGHT(@l, 2), UPPER(@l), REPLACE(@l, N'a', N'b'), LTRIM(@l), STUFF(@l, 1, 1, N'x')
CREATE TABLE anew (id int CONSTRAINT pk_anew PRIMARY KEY, plain int NULL CONSTRAINT df_plain DEFAULT 3, held int NULL CONSTRAINT ck_held CHECK (held > 0), few int NULL, one int NULL CONSTRAINT uq_one UNIQUE)
CREATE INDEX ix_few3 ON anew(id) WHERE few > 5
INSERT INTO anew VALUES (1, 1, 1, 1, 1), (2, 2, 2, 2, 2)
EXEC sp_rename N'[anew].[plain]', N'weight', 'COLUMN'
EXEC sp_rename N'anew.held', N'kept', 'COLUMN'
EXEC sp_rename N'anew.few', N'any', 'COLUMN'
EXEC sp_rename @objname = N'dbo.anew.one', @newname = N'single', @objtype = N'COLUMN'
INSERT INTO anew(id, held) VALUES (3, 3); SELECT * FROM anew ORDER BY id
INSERT INTO anew(id, single) VALUES (4, 1)
EXEC sp_rename N'anew.weight', N'single', N'COLUMN'
EXEC sp_rename N'df_plain', N'df_weight', N'OBJECT'
EXEC sp_rename N'ck_held', N'ck_kept'
ALTER TABLE anew DROP CONSTRAINT df_weight, ck_kept
EXEC sp_rename N'anew.pk_anew', N'pk_new', N'INDEX'
EXEC sp_rename N'anew', N'Anew'
EXEC sp_rename N'Anew.ID', N'Id', N'COLUMN'
SELECT * FROM anew ORDER BY id
SELECT name FROM sys.indexes WHERE object_id = OBJECT_ID('anew') ORDER BY name
DECLARE @r int; EXEC @r = sp_rename N'nowhere', N'x'; SELECT @r
DECLARE @r int; EXEC @r = sp_rename N'Anew.weight', N'plain', N'COLUMN'; SELECT @r
EXEC sp_rename N'Anew.weight', N'plain'
EXEC sp_rename N'Anew.weight', NULL, N'COLUMN'
EXEC sp_rename N'Anew.weight', N'', N'COLUMN'
EXEC sp_rename N'Anew.weight', N'plain', N'SOMETHING'
EXEC sp_rename N'other.Anew.weight', N'plain', N'COLUMN'
EXEC sp_rename N'Anew', N'a b.c'
SELECT COUNT(*) FROM [a b.c]
CREATE PROCEDURE old_one AS SELECT 1 AS one
EXEC sp_rename N'old_one', N'new_one'
EXEC new_one
BEGIN TRAN; EXEC sp_rename N'[a b.c]', N'back'; ROLLBACK; SELECT COUNT(*) FROM [a b.c]
-- A mark that comes later, and one on a row that changes with another's.
CREATE TABLE late (id int IDENTITY PRIMARY KEY, n int); INSERT INTO late(n) VALUES (1), (2), (3)
ALTER TABLE late ADD v rowversion NOT NULL
SELECT COUNT(DISTINCT v), COUNT(*) FROM late
ALTER TABLE late ADD w rowversion
UPDATE late SET n = 5 WHERE id = 1; SELECT id FROM late WHERE v = (SELECT MAX(v) FROM late)
ALTER TABLE late DROP COLUMN v
ALTER TABLE late ADD v rowversion
INSERT INTO late(n) VALUES (4); SELECT id FROM late WHERE v = (SELECT MAX(v) FROM late)
CREATE TABLE late_kid (id int PRIMARY KEY, up int NULL REFERENCES late(id) ON DELETE SET NULL, v rowversion)
INSERT INTO late_kid(id, up) VALUES (1, 1), (2, 2)
DELETE FROM late WHERE id = 1; SELECT id, up FROM late_kid WHERE v = (SELECT MAX(v) FROM late_kid)
CREATE TABLE moving (id int PRIMARY KEY); CREATE TABLE moved (id int PRIMARY KEY, up int REFERENCES moving(id) ON UPDATE CASCADE, v rowversion)
INSERT INTO moving VALUES (1), (2); INSERT INTO moved(id, up) VALUES (1, 1), (2, 2)
UPDATE moving SET id = 9 WHERE id = 1; SELECT id, up FROM moved WHERE v = (SELECT MAX(v) FROM moved)
CREATE TABLE stamped4 (a int, v rowversion NULL)
INSERT INTO stamped4(a) VALUES (1); SELECT v FROM stamped4 WHERE v IS NULL
SELECT DATALENGTH(v), CAST(v AS bigint) - CAST(v AS bigint), CASE WHEN CONVERT(varbinary(8), v) = v THEN 1 END FROM stamped4
