-- A database with one of everything that is read out of a file SQL Server has made (SqlServerAsks --file).
GO
SET QUOTED_IDENTIFIER ON;
GO
CREATE TABLE Kinds (id int IDENTITY(5,3) CONSTRAINT PK_Kinds PRIMARY KEY, b bit, b2 bit, ti tinyint, si smallint, i int, bi bigint, d5 decimal(5,2), d18 decimal(18,4), d28 numeric(28,10), d38 decimal(38,0), m money, sm smallmoney, f float, r real,
  da date, dt datetime, sd smalldatetime, t0 time(0), t3 time(3), t7 time, d2 datetime2, d20 datetime2(0), d24 datetime2(4), c char(5), vc varchar(20), nc nchar(5), nv nvarchar(20), vm varchar(max), nm nvarchar(max), tx text, nt ntext, im image, bn binary(4), vb varbinary(20), vbm varbinary(max), g uniqueidentifier);
INSERT INTO Kinds VALUES (1,0,255,32767,2147483647,9223372036854775807,999.99,12345678901234.5678,123456789012345678.0123456789,99999999999999999999999999999999999999,922337203685477.5807,214748.3647,1.7976931348623157E308,3.4E38,
  '9999-12-31','9999-12-31T23:59:59.997','2079-06-06T23:59:00','23:59:59','23:59:59.999','23:59:59.9999999','9999-12-31T23:59:59.9999999','9999-12-31T23:59:59','2024-02-29T12:34:56.1234','abc','žluťoučký',N'žlu',N'žluťoučký 日本 😀','long','long ž日本','text','ntext ž日本',0x010203,0x0102,0x0A0B,0x0C,'6F9619FF-8B86-D011-B42D-00C04FC964FF');
INSERT INTO Kinds VALUES (0,1,0,-32768,-2147483648,-9223372036854775808,-999.99,-0.0001,-0.0000000001,-99999999999999999999999999999999999999,-922337203685477.5808,-214748.3648,-1.7976931348623157E308,-1.18E-38,
  '0001-01-01','1753-01-01T00:00:00','1900-01-01T00:00:00','00:00:00','00:00:00.001','00:00:00.0000001','0001-01-01T00:00:00','0001-01-01T00:00:00','0001-01-01T00:00:00.0001','','',N'',N'','',N'','',N'',0x,0x,0x,0x,'00000000-0000-0000-0000-000000000000');
INSERT INTO Kinds DEFAULT VALUES;
INSERT INTO Kinds(vm, nm, tx, nt, im, vbm) VALUES (REPLICATE(CAST('0123456789' AS varchar(max)), 5000), REPLICATE(CAST(N'žluť日本😀x' AS nvarchar(max)), 9000), REPLICATE(CAST('ab' AS varchar(max)), 300000), REPLICATE(CAST(N'ž' AS nvarchar(max)), 4000), CAST(REPLICATE(CAST('q' AS varchar(max)), 1000000) AS varbinary(max)), CAST(REPLICATE(CAST('z' AS varchar(max)), 8001) AS varbinary(max)));
INSERT INTO Kinds(vm, nm, tx) VALUES (REPLICATE('a', 8000), REPLICATE(N'b', 4000), REPLICATE('c', 63));
GO
-- A heap whose rows are moved, deleted and grown.
CREATE TABLE Heap (a int, t varchar(4000), u nvarchar(2000));
DECLARE @i int = 0; WHILE @i < 400 BEGIN SET @i += 1; INSERT INTO Heap VALUES (@i, REPLICATE('x', @i % 50), NULL) END;
UPDATE Heap SET t = REPLICATE('y', 3000) WHERE a % 7 = 0;
DELETE FROM Heap WHERE a % 5 = 0;
UPDATE Heap SET u = REPLICATE(N'ž', a % 1900), t = LEFT(t, 10) WHERE a % 3 = 0;
UPDATE Heap SET t = REPLICATE('w', 3990), u = REPLICATE(N'v', 1990) WHERE a % 31 = 0;
GO
-- Columns that came and went.
CREATE TABLE Grown (id int NOT NULL PRIMARY KEY, a varchar(10), gone int, b int, gone2 varchar(20));
INSERT INTO Grown VALUES (1, 'one', 5, 6, 'x'), (2, NULL, NULL, NULL, NULL);
ALTER TABLE Grown DROP COLUMN gone;
ALTER TABLE Grown ADD c int NOT NULL CONSTRAINT DF_c DEFAULT 42, d varchar(10) NULL, e nvarchar(10) NOT NULL CONSTRAINT DF_e DEFAULT N'žlutý', f datetime2(3) NOT NULL CONSTRAINT DF_f DEFAULT '2024-01-02T03:04:05.678', g decimal(9,2) NOT NULL DEFAULT 1.5, h bit NOT NULL DEFAULT 1, i nvarchar(max) NOT NULL DEFAULT N'max', j money NOT NULL DEFAULT 5;
INSERT INTO Grown(id, a, b, gone2) VALUES (3, 'three', 7, 'y');
ALTER TABLE Grown DROP COLUMN gone2;
ALTER TABLE Grown ALTER COLUMN a varchar(50);
ALTER TABLE Grown ALTER COLUMN b bigint;
UPDATE Grown SET a = 'grown to more than ten' WHERE id = 1;
INSERT INTO Grown(id, a, b) VALUES (4, 'four', 5000000000);
GO
-- Keys, rules and what leads where.
CREATE TABLE Makers (code char(3) NOT NULL, year int NOT NULL, name nvarchar(50) NOT NULL CONSTRAINT UQ_name UNIQUE, CONSTRAINT PK_Makers PRIMARY KEY NONCLUSTERED (code, year));
CREATE TABLE Goods (id bigint IDENTITY(-10,-5) PRIMARY KEY, code char(3) NULL, year int NULL, price money NOT NULL CONSTRAINT CK_price CHECK (price > 0 AND price < 1000), made datetime NOT NULL CONSTRAINT DF_made DEFAULT GETDATE(), state varchar(10) NOT NULL CONSTRAINT DF_state DEFAULT 'new' CHECK (state IN ('new', 'old')),
  parent bigint NULL CONSTRAINT FK_parent REFERENCES Goods(id), CONSTRAINT FK_maker FOREIGN KEY (code, year) REFERENCES Makers(code, year) ON DELETE CASCADE ON UPDATE CASCADE);
CREATE INDEX IX_price ON Goods(price DESC, made); CREATE UNIQUE INDEX UX_made ON Goods(code, id); CREATE INDEX IX_with ON Goods(state) INCLUDE (price);
INSERT INTO Makers VALUES ('abc', 2024, N'Žižkov'), ('de', 2023, N'Other');
INSERT INTO Goods(code, year, price, made) VALUES ('abc', 2024, 10, '2024-01-01'), ('de', 2023, 20.5, '2024-01-02'), (NULL, 2024, 30, '2024-01-03');
UPDATE Goods SET parent = -10 WHERE id = -15; DELETE FROM Goods WHERE id = -20;
CREATE TABLE Never (id smallint IDENTITY(7,2) PRIMARY KEY, x int);
CREATE TABLE Empty_one (a int NULL);
CREATE TABLE [odd ]] name] ([a b] int, [select] nvarchar(5), [č] int);
INSERT INTO [odd ]] name] VALUES (1, N'x', 2);
CREATE TABLE Reseeded (id int IDENTITY PRIMARY KEY, x int); INSERT INTO Reseeded VALUES (1),(2),(3); DELETE FROM Reseeded WHERE id = 3;
GO
CREATE TABLE Big (id int NOT NULL PRIMARY KEY, name varchar(30), v float);
WITH n AS (SELECT TOP (6000) ROW_NUMBER() OVER (ORDER BY (SELECT 1)) i FROM sys.all_columns a CROSS JOIN sys.all_columns b) INSERT INTO Big SELECT i, 'row ' + CAST(i AS varchar(10)), i / 7.0 FROM n;
DELETE FROM Big WHERE id % 11 = 0;
GO
-- Rows as they are written once readers don't wait for writers, which Entity Framework has a database do.
ALTER DATABASE CURRENT SET ALLOW_SNAPSHOT_ISOLATION ON
GO
ALTER DATABASE CURRENT SET READ_COMMITTED_SNAPSHOT ON
GO
CREATE TABLE Seen (id int PRIMARY KEY, name nvarchar(20), n int); INSERT INTO Seen VALUES (1, N'one', 1), (2, N'two', NULL), (3, NULL, 3); UPDATE Seen SET n = 10 WHERE id = 1; UPDATE Seen SET name = N'longer than it was' WHERE id = 2; DELETE FROM Seen WHERE id = 3; UPDATE Kinds SET i = 1 WHERE id = 8; UPDATE Heap SET t = REPLICATE('z', 3500) WHERE a = 11;
GO
CREATE PROCEDURE Priced @most money = 25 AS BEGIN SET NOCOUNT ON; SELECT id, price FROM Goods WHERE price < @most ORDER BY id END
GO
CREATE VIEW Cheap AS SELECT id, price FROM Goods WHERE price < 15
GO
-- What runs by itself, in force and out of it, in another's place and under another name; marks, and a key over some rows.
CREATE TABLE Marked (id int IDENTITY CONSTRAINT PK_Marked PRIMARY KEY, n int NULL, w nvarchar(9) NULL, r rowversion);
INSERT INTO Marked(n, w) VALUES (1, N'one'), (7, N'two'), (NULL, NULL), (NULL, N'x'); UPDATE Marked SET w = N'more' WHERE id = 2;
CREATE UNIQUE INDEX UX_few ON Marked(n) WHERE n IS NOT NULL; CREATE INDEX IX_some ON Marked(w) WHERE w = N'žlutý' AND n > 5;
CREATE TABLE Noted (id int IDENTITY PRIMARY KEY, what nvarchar(50));
GO
CREATE TRIGGER z_first ON Marked AFTER INSERT AS SET NOCOUNT ON; INSERT INTO Noted(what) SELECT N'first ' + ISNULL(w, N'-') FROM inserted
GO
CREATE TRIGGER a_second ON Marked FOR INSERT, DELETE AS SET NOCOUNT ON; INSERT INTO Noted(what) SELECT N'second ' + ISNULL(w, N'-') FROM inserted; INSERT INTO Noted(what) SELECT N'gone ' + ISNULL(w, N'-') FROM deleted
GO
CREATE TRIGGER off_one ON Marked AFTER INSERT AS THROW 50001, 'never', 1
GO
CREATE TRIGGER in_place ON Noted INSTEAD OF UPDATE NOT FOR REPLICATION AS PRINT 'in place'
GO
DISABLE TRIGGER off_one ON Marked; EXEC sp_rename 'z_first', 'renamed_first';
GO
CREATE PROCEDURE Old_one AS SELECT COUNT(*) FROM Noted
GO
EXEC sp_rename 'Old_one', 'New_one'
GO
-- Defaults made by themselves and bound to columns, or to a type, and indexes that hold nobody to anything any more.
CREATE DEFAULT zero AS 0
GO
CREATE DEFAULT word AS 'it''s' + N' ž'
GO
CREATE TYPE priced FROM decimal(9,2) NOT NULL
GO
EXEC sp_bindefault 'zero', 'priced'
GO
CREATE TABLE Older (id int NOT NULL CONSTRAINT PK_Older PRIMARY KEY, a int NOT NULL, b nvarchar(10) NULL, c int NULL, own int CONSTRAINT DF_own DEFAULT 7, price priced, spare int CONSTRAINT UQ_off UNIQUE, spare2 int);
CREATE UNIQUE INDEX UX_off ON Older(spare2); CREATE INDEX IX_off ON Older(a);
ALTER INDEX UQ_off ON Older DISABLE; ALTER INDEX UX_off ON Older DISABLE; ALTER INDEX IX_off ON Older DISABLE;
EXEC sp_bindefault 'zero', 'Older.a'; EXEC sp_bindefault 'zero', 'Older.c'; EXEC sp_bindefault 'word', 'Older.b';
INSERT INTO Older(id, spare, spare2) VALUES (1, 5, 5), (2, 5, 5)
GO
