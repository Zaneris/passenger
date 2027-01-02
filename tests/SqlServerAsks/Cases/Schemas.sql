CREATE TABLE goods (id int CONSTRAINT pk_goods PRIMARY KEY, name nvarchar(20) NOT NULL)
INSERT INTO goods VALUES (1, N'ours')
CREATE TABLE Sales.Orders (id int)
SELECT * FROM Sales.Orders
CREATE SCHEMA Sales
CREATE SCHEMA sales
CREATE SCHEMA dbo
CREATE SCHEMA sys
CREATE SCHEMA [Human Resources] AUTHORIZATION dbo
SELECT name, principal_id FROM sys.schemas WHERE name IN ('dbo', 'Sales', 'Human Resources', 'INFORMATION_SCHEMA', 'sys') ORDER BY name
SELECT SCHEMA_ID('dbo'), SCHEMA_ID(), SCHEMA_ID('nobody'), SCHEMA_ID(NULL), CASE WHEN SCHEMA_ID(N'sales') > 4 THEN 1 END, SCHEMA_NAME(SCHEMA_ID('SALES')), SCHEMA_NAME(99), SCHEMA_NAME(4)
IF SCHEMA_ID(N'Sales') IS NULL EXEC(N'CREATE SCHEMA [Sales];')
IF SCHEMA_ID(N'Stock') IS NULL EXEC(N'CREATE SCHEMA [Stock];')
IF NOT EXISTS (SELECT * FROM sys.schemas WHERE name = N'Sales') EXEC(N'CREATE SCHEMA [Sales]')
SELECT 1; CREATE SCHEMA Late
-- Two tables of one name.
CREATE TABLE Sales.goods (id int IDENTITY CONSTRAINT pk_sales PRIMARY KEY, name nvarchar(20) NOT NULL CONSTRAINT df_name DEFAULT N'none', n int NULL CONSTRAINT ck_n CHECK (n > 0))
CREATE TABLE sales.GOODS (id int)
INSERT INTO Sales.goods(name, n) VALUES (N'theirs', 1), (N'more', 2); SELECT SCOPE_IDENTITY(), IDENT_CURRENT('Sales.goods')
SELECT * FROM goods
SELECT * FROM dbo.goods
SELECT * FROM Sales.goods
SELECT goods.id, goods.name FROM [Sales].[Goods]
SELECT Sales.goods.name FROM Sales.goods
SELECT a.name, b.name FROM goods a JOIN Sales.goods b ON a.id = b.id
SELECT dbo.goods.name, Sales.goods.name FROM dbo.goods JOIN Sales.goods ON dbo.goods.id = Sales.goods.id
SELECT Cases.Sales.goods.name FROM Cases.Sales.goods
SELECT id FROM dbo.goods, Sales.goods
SELECT Sales.goods.name FROM goods
SELECT * FROM Stock.goods
SELECT * FROM nobody.goods
UPDATE Sales.goods SET name = N'changed' WHERE id = 1; SELECT name FROM goods
UPDATE Sales.goods SET Sales.goods.name = N'again' WHERE Sales.goods.id = 1; SELECT name FROM Sales.goods
SELECT dbo.goods.name FROM Sales.goods
SELECT Sales.goods.* FROM Sales.goods
SELECT dbo.goods.* FROM Sales.goods
SELECT (SELECT COUNT(*) FROM Sales.goods WHERE Sales.goods.id = dbo.goods.id) FROM dbo.goods
SELECT COUNT(*) FROM goods, goods
SELECT COUNT(*) FROM goods a, Sales.goods a
SELECT COUNT(*) FROM goods, Sales.goods goods
UPDATE goods SET name = N'which' FROM Sales.goods WHERE goods.id = 1; SELECT name FROM goods; SELECT name FROM Sales.goods
UPDATE goods SET name = N'ours'; UPDATE Sales.goods SET name = N'again' WHERE id = 1
SELECT name FROM goods UNION ALL SELECT name FROM Sales.goods
UPDATE g SET name = N'by its other name' FROM Sales.goods g WHERE g.id = 2; SELECT name FROM Sales.goods
DELETE FROM Sales.goods WHERE id = 2; SELECT (SELECT COUNT(*) FROM goods), (SELECT COUNT(*) FROM Sales.goods)
SET IDENTITY_INSERT Sales.goods ON; INSERT INTO Sales.goods(id, name) VALUES (7, N'seven'); SET IDENTITY_INSERT Sales.goods OFF; SELECT MAX(id) FROM Sales.goods
INSERT INTO Sales.goods(id, name) VALUES (8, N'eight')
MERGE Sales.goods AS t USING goods AS s ON t.id = s.id WHEN MATCHED THEN UPDATE SET name = s.name; SELECT id, name FROM Sales.goods
-- What each error calls it.
INSERT INTO Sales.goods(name, n) VALUES (N'x', 0)
INSERT INTO Sales.goods(name) VALUES (NULL)
INSERT INTO Sales.goods(name) VALUES (N'much too long a name for that column')
SET IDENTITY_INSERT Sales.goods ON; INSERT INTO Sales.goods(id, name) VALUES (1, N'twice')
SET IDENTITY_INSERT Sales.goods OFF
CREATE UNIQUE INDEX ix_name ON Sales.goods(name)
CREATE UNIQUE INDEX ix_name ON goods(name)
INSERT INTO Sales.goods(name) VALUES (N'seven')
CREATE INDEX ix_name ON Sales.goods(n)
CREATE INDEX ix_other ON Stock.goods(n)
INSERT INTO Sales.goods VALUES (N'one')
SELECT nothing FROM Sales.goods
-- Names of keys are each schema's own.
CREATE TABLE Stock.goods (id int CONSTRAINT pk_goods PRIMARY KEY, name nvarchar(20))
CREATE TABLE Stock.two (id int CONSTRAINT pk_goods PRIMARY KEY)
CREATE TABLE Stock.three (id int, CONSTRAINT goods UNIQUE (id))
-- Keys that lead from one schema to another.
CREATE TABLE Sales.lines (id int PRIMARY KEY, good int NOT NULL CONSTRAINT fk_good FOREIGN KEY REFERENCES Sales.goods(id) ON DELETE CASCADE, ours int NULL CONSTRAINT fk_ours REFERENCES dbo.goods(id))
CREATE TABLE Sales.wrong (id int CONSTRAINT fk_none REFERENCES Sales.nothing(id))
CREATE TABLE Sales.plain (id int CONSTRAINT fk_plain REFERENCES lines(id))
CREATE TABLE Sales.plain (id int CONSTRAINT fk_plain REFERENCES goods(id)); SELECT OBJECT_SCHEMA_NAME(referenced_object_id), OBJECT_NAME(referenced_object_id) FROM sys.foreign_keys WHERE name = 'fk_plain'
INSERT INTO Sales.lines VALUES (1, 7, 1), (2, 7, NULL)
INSERT INTO Sales.lines VALUES (3, 99, NULL)
INSERT INTO Sales.lines VALUES (3, 7, 99)
DELETE FROM goods WHERE id = 1
DELETE FROM Sales.goods WHERE id = 7; SELECT COUNT(*) FROM Sales.lines
DROP TABLE Sales.goods
TRUNCATE TABLE Sales.goods
DROP TABLE Sales.nothing
DROP TABLE IF EXISTS Sales.nothing
DROP TABLE nobody.goods
ALTER TABLE Sales.goods ADD more int NULL
SELECT more FROM Sales.goods WHERE id = 1
ALTER TABLE Sales.nothing ADD more int NULL
ALTER TABLE Sales.goods ADD CONSTRAINT uq_more UNIQUE (n, more)
ALTER TABLE Sales.goods DROP CONSTRAINT uq_more
ALTER TABLE Sales.goods DROP COLUMN more
DROP INDEX ix_name ON Sales.goods
DROP INDEX ix_name ON Sales.goods
DROP INDEX ix_name ON dbo.goods
-- What a script asks before it makes one.
SELECT CASE WHEN OBJECT_ID('Sales.goods') IS NULL THEN 0 ELSE 1 END, CASE WHEN OBJECT_ID('Sales.goods') = OBJECT_ID('goods') THEN 1 ELSE 0 END, OBJECT_ID('Stock.lines'), CASE WHEN OBJECT_ID(N'[Sales].[lines]', N'U') IS NULL THEN 0 ELSE 1 END, OBJECT_ID('lines')
SELECT OBJECT_NAME(OBJECT_ID('Sales.lines')), OBJECT_SCHEMA_NAME(OBJECT_ID('Sales.lines')), OBJECT_SCHEMA_NAME(OBJECT_ID('goods')), OBJECT_SCHEMA_NAME(0)
SELECT s.name, t.name FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id ORDER BY s.name, t.name
SELECT s.name, o.name, o.type FROM sys.objects o JOIN sys.schemas s ON s.schema_id = o.schema_id WHERE o.name IN ('pk_goods', 'pk_sales', 'df_name', 'ck_n', 'fk_good') ORDER BY s.name, o.name
SELECT SCHEMA_NAME(schema_id), name FROM sys.tables WHERE schema_id = SCHEMA_ID('Sales') ORDER BY name
SELECT c.name FROM sys.columns c WHERE c.object_id = OBJECT_ID('Sales.goods') ORDER BY c.column_id
SELECT TABLE_SCHEMA, TABLE_NAME FROM INFORMATION_SCHEMA.TABLES ORDER BY TABLE_SCHEMA, TABLE_NAME
SELECT TABLE_SCHEMA, COLUMN_NAME FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = 'goods' ORDER BY TABLE_SCHEMA, ORDINAL_POSITION
SELECT COL_LENGTH('Sales.goods', 'name'), COL_LENGTH('Stock.lines', 'id')
SELECT OBJECT_NAME(f.parent_object_id), SCHEMA_NAME(f.schema_id), OBJECT_NAME(f.referenced_object_id) FROM sys.foreign_keys f WHERE f.name = 'fk_ours'
-- Procedures and triggers of a schema's.
CREATE PROCEDURE Sales.told @n int = 1 AS SELECT N'theirs', @n, (SELECT COUNT(*) FROM goods)
CREATE PROCEDURE told AS SELECT N'ours', (SELECT COUNT(*) FROM goods)
CREATE PROCEDURE Sales.told AS SELECT 1
CREATE PROCEDURE Nobody.told AS SELECT 1
EXEC Sales.told
EXEC [Sales].[told] 5
EXEC told
EXEC dbo.told
EXEC Stock.told
EXEC Sales.told 1, 2
EXEC Sales.told @m = 2
SELECT ROUTINE_SCHEMA, ROUTINE_NAME FROM INFORMATION_SCHEMA.ROUTINES ORDER BY ROUTINE_SCHEMA
CREATE PROCEDURE Sales.own AS SELECT COUNT(*) FROM lines
EXEC Sales.own
CREATE PROCEDURE Sales.outer_one AS EXEC own; EXEC told
EXEC Sales.outer_one
CREATE PROCEDURE Sales.by_text AS EXEC('SELECT COUNT(*) FROM goods'); EXEC sp_executesql N'SELECT COUNT(*) FROM lines'
EXEC Sales.by_text
CREATE PROCEDURE Sales.makes AS CREATE TABLE made (id int); INSERT INTO made VALUES (1); SELECT OBJECT_SCHEMA_NAME(OBJECT_ID('Sales.made')), OBJECT_SCHEMA_NAME(OBJECT_ID('dbo.made')), OBJECT_ID('lines'), OBJECT_SCHEMA_NAME(@@PROCID)
EXEC Sales.makes
SELECT SCHEMA_NAME(schema_id) FROM sys.tables WHERE name = 'made'
CREATE PROCEDURE Sales.alters AS ALTER TABLE lines ADD more int NULL
EXEC Sales.alters
CREATE PROCEDURE Sales.empties AS TRUNCATE TABLE lines; SELECT 'emptied'
EXEC Sales.empties
CREATE PROCEDURE Sales.drops AS DROP TABLE lines
EXEC Sales.drops
CREATE PROCEDURE Sales.nowhere AS SELECT * FROM nothing
EXEC Sales.nowhere
CREATE PROCEDURE Sales.fails AS RAISERROR('it fails', 16, 1)
EXEC Sales.fails
BEGIN TRY EXEC Sales.fails END TRY BEGIN CATCH SELECT ERROR_PROCEDURE() END CATCH
ALTER PROCEDURE Sales.told AS SELECT N'altered'
EXEC Sales.told
DROP PROCEDURE Sales.told; EXEC told
DROP PROCEDURE Sales.told
CREATE TRIGGER Sales.added ON Sales.lines AFTER INSERT AS SELECT COUNT(*) FROM inserted
CREATE TRIGGER added ON Sales.goods AFTER INSERT AS SELECT N'a good', COUNT(*) FROM inserted
CREATE TRIGGER Sales.tells ON Sales.plain AFTER INSERT AS SELECT COUNT(*) FROM lines; SELECT OBJECT_NAME(@@PROCID); BEGIN TRY RAISERROR('it', 16, 1) END TRY BEGIN CATCH SELECT ERROR_PROCEDURE() END CATCH
INSERT INTO Sales.plain VALUES (1)
SELECT SCHEMA_NAME(o.schema_id), o.name FROM sys.objects o WHERE o.type = 'TR' ORDER BY o.name
CREATE TRIGGER Sales.wrong ON goods AFTER INSERT AS SELECT 1
CREATE TRIGGER also ON Sales.goods AFTER INSERT AS SELECT N'also'
INSERT INTO Sales.goods(name) VALUES (N'told of')
DISABLE TRIGGER Sales.also ON Sales.goods
INSERT INTO Sales.goods(name) VALUES (N'told of once')
DROP TRIGGER also
DROP TRIGGER Sales.also
-- Other names, and other schemas.
EXEC sp_rename 'Sales.lines', 'parts'
SELECT COUNT(*) FROM Sales.parts
EXEC sp_rename 'Sales.goods.n', 'number', 'COLUMN'
SELECT number FROM Sales.goods WHERE id = 1
EXEC sp_rename 'Sales.parts', 'goods'
EXEC sp_rename 'Nobody.parts', 'pieces'
ALTER SCHEMA Stock TRANSFER Sales.parts
SELECT COUNT(*) FROM Stock.parts
SELECT COUNT(*) FROM Sales.parts
ALTER SCHEMA Stock TRANSFER Sales.goods
ALTER SCHEMA Stock TRANSFER Sales.nothing
ALTER SCHEMA Nobody TRANSFER Sales.goods
ALTER SCHEMA dbo TRANSFER Stock.parts
SELECT COUNT(*) FROM parts
CREATE SCHEMA One
CREATE PROCEDURE One.only AS SELECT 1
DROP SCHEMA One
DROP PROCEDURE One.only; DROP SCHEMA one; SELECT SCHEMA_ID('One')
DROP SCHEMA sys
DROP SCHEMA guest
CREATE TABLE sys.t (id int)
ALTER SCHEMA Sales TRANSFER dbo.told
EXEC Sales.told
ALTER SCHEMA Stock TRANSFER goods
ALTER TABLE Stock.goods DROP CONSTRAINT pk_goods; EXEC sp_rename 'Stock.goods', 'other'
ALTER SCHEMA Stock TRANSFER goods
SELECT SCHEMA_NAME(schema_id), name FROM sys.objects WHERE type IN ('U ', 'PK', 'P ') AND name NOT LIKE 'PK[_][_]%' ORDER BY SCHEMA_NAME(schema_id), name
INSERT INTO Stock.goods VALUES (1, N'twice')
INSERT INTO parts VALUES (1, 1, 99)
SELECT name, schema_id, principal_id FROM sys.schemas WHERE schema_id < 5 OR schema_id > 16383 ORDER BY schema_id
DROP SCHEMA Nobody
DROP SCHEMA IF EXISTS Nobody
DROP SCHEMA dbo
DROP SCHEMA [Human Resources]; SELECT SCHEMA_ID('Human Resources')
BEGIN TRAN; EXEC('CREATE SCHEMA Undone'); CREATE TABLE Undone.t (id int); ROLLBACK; SELECT SCHEMA_ID('Undone'), OBJECT_ID('Undone.t')
CREATE TABLE [Sales.dotted] (id int); INSERT INTO [Sales.dotted] VALUES (5); SELECT * FROM [Sales.dotted]
SELECT * FROM Sales.dotted
-- What else is said of a table by its name.
CREATE TABLE Sales.kinds (id int, id int)
CREATE TABLE Sales.stamps (a timestamp, b timestamp)
CREATE TABLE Sales.keys (id int PRIMARY KEY, other int PRIMARY KEY)
CREATE TABLE Sales.codes (code varchar(9), id int NOT NULL PRIMARY KEY)
CREATE TABLE Sales.refers (id int, CONSTRAINT fk_type FOREIGN KEY (id) REFERENCES Sales.codes(code))
CREATE TABLE Sales.refers (id varchar(9), CONSTRAINT fk_key FOREIGN KEY (id) REFERENCES Sales.codes(code))
CREATE TABLE Sales.refers (id int, CONSTRAINT fk_column FOREIGN KEY (id) REFERENCES Sales.codes(nothing))
CREATE TABLE Sales.refers (id int, CONSTRAINT fk_mine FOREIGN KEY (nothing) REFERENCES Sales.codes(id))
CREATE TABLE Sales.refers (id int, CONSTRAINT fk_count FOREIGN KEY (id) REFERENCES Sales.codes(id, code))
CREATE TABLE Sales.refers (id int CONSTRAINT fk_heap REFERENCES Sales.stock)
CREATE TABLE Sales.refers (id int CONSTRAINT ck_wrong CHECK (other > 1), other int)
CREATE TABLE Sales.self (id int PRIMARY KEY, up int CONSTRAINT fk_self REFERENCES Sales.self(id) ON DELETE CASCADE)
CREATE TABLE Sales.self (id int PRIMARY KEY, up int CONSTRAINT fk_self REFERENCES Sales.self(id))
INSERT INTO Sales.self VALUES (1, 5)
INSERT INTO Sales.codes VALUES ('a', 1); INSERT INTO Sales.codes VALUES ('a', 2)
ALTER TABLE Sales.codes ADD more int NOT NULL
ALTER TABLE Sales.codes ALTER COLUMN nothing int
ALTER TABLE Sales.codes ALTER COLUMN code int
ALTER TABLE Sales.codes ADD CONSTRAINT uq_code UNIQUE (code)
CREATE UNIQUE INDEX ix_code ON Sales.codes(code)
ALTER TABLE Sales.codes ADD CONSTRAINT ck_id CHECK (id > 1)
ALTER TABLE Sales.codes ADD CONSTRAINT fk_code FOREIGN KEY (id) REFERENCES Sales.self(id)
ALTER TABLE Sales.codes ADD CONSTRAINT pk_two PRIMARY KEY (code)
SELECT code FROM Sales.codes GROUP BY id
INSERT INTO Sales.codes(nothing) VALUES (1)
INSERT INTO Sales.goods VALUES (1, N'x', 1)
CREATE TRIGGER Sales.of_codes ON Sales.codes AFTER INSERT AS SELECT 1
INSERT INTO Sales.codes OUTPUT inserted.id VALUES ('b', 3)
CREATE TRIGGER Sales.instead_one ON Sales.codes INSTEAD OF DELETE AS SELECT 1
CREATE TRIGGER Sales.instead_two ON Sales.codes INSTEAD OF DELETE AS SELECT 1
ALTER TRIGGER Sales.of_codes ON Sales.goods AFTER INSERT AS SELECT 1
ALTER TRIGGER Sales.nothing ON Sales.codes AFTER INSERT AS SELECT 1
ALTER TABLE Sales.codes DISABLE TRIGGER nothing
ALTER TABLE Sales.codes DISABLE TRIGGER ALL
DROP TABLE Sales.told
DROP PROCEDURE Sales.codes
DROP TABLE dbo.parts, Sales.nothing
UPDATE Sales.codes SET id = c.id FROM Sales.codes c, Sales.codes d
SELECT (SELECT MAX(id) FROM goods WHERE dbo.goods.id < Sales.goods.id) FROM Sales.goods
SELECT id FROM Sales.goods WHERE EXISTS (SELECT 1 FROM Stock.goods WHERE goods.id = Sales.goods.id)
ALTER PROCEDURE Sales.nothing AS SELECT 1
CREATE TRIGGER nowhere ON Sales.nothing AFTER INSERT AS SELECT 1
CREATE PROCEDURE Sales.returns AS RETURN NULL
EXEC Sales.returns
CREATE PROCEDURE Sales.again @n int AS IF @n > 0 BEGIN SET @n = @n - 1; EXEC Sales.again @n END ELSE SELECT @@NESTLEVEL
EXEC Sales.again 3
EXEC Sales.again
CREATE TABLE Sales.refers (id varchar(9) CONSTRAINT fk_type REFERENCES Sales.codes(id))
CREATE TABLE Sales.tree (id int PRIMARY KEY, a int CONSTRAINT fk_a REFERENCES Sales.codes(id) ON DELETE CASCADE, b int CONSTRAINT fk_b REFERENCES Sales.codes(id) ON DELETE CASCADE)
CREATE TABLE Sales.free (id int NULL)
ALTER TABLE Sales.free ADD CONSTRAINT pk_free PRIMARY KEY (id)
ALTER TABLE Sales.free ADD id int
DROP TABLE dbo.goods
DROP TABLE dbo.nothing
CREATE TABLE dbo.goods (id int NOT NULL PRIMARY KEY, code int)
SELECT code FROM dbo.goods GROUP BY id
CREATE INDEX ix_g ON dbo.goods(code)
CREATE INDEX ix_g ON dbo.goods(code)
UPDATE dbo.goods SET id = c.id FROM dbo.goods c, dbo.goods d
CREATE TABLE dbo.refers (id int, CONSTRAINT fk_dbo FOREIGN KEY (id) REFERENCES dbo.goods(code))
