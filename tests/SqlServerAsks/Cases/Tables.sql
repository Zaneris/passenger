CREATE TABLE members (id INT PRIMARY KEY IDENTITY(1,1), name NVARCHAR(100) NOT NULL UNIQUE, secret NVARCHAR(100) NOT NULL, joined DATE NOT NULL)
INSERT INTO members(name,secret,joined) VALUES ('one','x','2024-01-02')
INSERT INTO members(name,secret,joined) VALUES ('ONE','x','2024-01-02')
INSERT INTO members(name,secret,joined) VALUES ('two',NULL,'2024-01-02')
INSERT INTO members(name,secret) VALUES ('two','y')
INSERT INTO members(name,secret,joined) VALUES ('two','y','2024-02-30')
INSERT INTO members(name,secret,joined) VALUES ('two','y','03/04/2024'); SELECT * FROM members WHERE id = SCOPE_IDENTITY()
SELECT SCOPE_IDENTITY(), @@IDENTITY, IDENT_CURRENT('members')
INSERT INTO members VALUES ('three','z',GETDATE())
INSERT INTO members VALUES (9,'four','z',GETDATE())
INSERT INTO members(id,name,secret,joined) VALUES (9,'four','z','2024-01-01')
INSERT INTO members(name,secret,joined) VALUES ('a','b')
INSERT INTO members(name,nothing) VALUES ('a','b')
INSERT INTO nowhere(name) VALUES ('a')
SELECT * FROM members WHERE nothing = 1
SELECT id, name FROM members ORDER BY id
SELECT COUNT(*) FROM members WHERE name = 'TWO ' AND secret = 'Y'
UPDATE members SET secret = 'new' WHERE name = 'one'; SELECT @@ROWCOUNT
UPDATE members SET secret = NULL WHERE id = 1
UPDATE members SET name = 'two' WHERE id = 1
UPDATE members SET id = 5 WHERE id = 1
DELETE FROM members WHERE id = 99
DELETE FROM members WHERE name LIKE 't%'
SELECT id, name, secret, joined FROM members
SET IDENTITY_INSERT members ON; INSERT INTO members(id,name,secret,joined) VALUES (50,'fifty','z','2024-01-01'); SET IDENTITY_INSERT members OFF; INSERT INTO members(name,secret,joined) VALUES ('next','z','2024-01-01'); SELECT id FROM members ORDER BY id
CREATE TABLE members (id int)
CREATE TABLE [dbo].[Teams] ([Id] INT IDENTITY (1, 1) NOT NULL, [name] NVARCHAR (50) NULL, [points] INT NULL, PRIMARY KEY CLUSTERED ([Id] ASC))
CREATE TABLE [dbo].[Team Players] ([Id] INT IDENTITY (1, 1) NOT NULL, [name] VARCHAR (10) NOT NULL, [id_team] INT NULL, [fee] DECIMAL (10, 2) NULL, [active] BIT DEFAULT ((1)) NOT NULL, [since] DATETIME DEFAULT (getdate()) NOT NULL, [note] VARCHAR(MAX) NULL, PRIMARY KEY CLUSTERED ([Id] ASC), CONSTRAINT [FK_Players_Teams] FOREIGN KEY ([id_team]) REFERENCES [dbo].[Teams] ([Id]), CONSTRAINT [CK_Fee] CHECK ([fee] >= 0))
INSERT INTO Teams(name,points) VALUES (N'Žižkov',3),(N'Real',NULL),(N'Ajax',0)
INSERT INTO [Team Players]([name],id_team,fee) VALUES ('Novák',1,1200.505),('Smith',2,'0.10'),('Lee',NULL,NULL)
SELECT Id, name, id_team, fee, active FROM [dbo].[Team Players]
INSERT INTO [Team Players]([name],id_team) VALUES ('Nobody',99)
INSERT INTO [Team Players]([name],fee) VALUES ('Debt',-1)
INSERT INTO [Team Players]([name]) VALUES ('Far too long a name')
INSERT INTO [Team Players]([name]) VALUES ('trailing             ')
INSERT INTO [Team Players]([name],fee) VALUES ('Rich',123456789.12)
INSERT INTO [Team Players]([name],fee) VALUES ('Text','abc')
DELETE FROM Teams WHERE Id = 1
UPDATE Teams SET Id = 9 WHERE Id = 2
UPDATE [Team Players] SET id_team = 77 WHERE Id = 1
INSERT INTO [Team Players]([name]) VALUES ('id'); SELECT SCOPE_IDENTITY()
SELECT name, LEN(name), DATALENGTH(name) FROM [Team Players] WHERE name LIKE 'trail%'
UPDATE Teams SET points = points + '1' WHERE name = N'žižkov'; SELECT points FROM Teams WHERE Id = 1
UPDATE Teams SET points = points + 1; SELECT Id, points FROM Teams
UPDATE Teams SET points += 5, name = name + '!' WHERE Id = 3; SELECT * FROM Teams WHERE Id = 3
UPDATE Teams SET points = 'x' WHERE Id = 1
UPDATE Teams SET nothing = 1
CREATE TABLE Plain (a int, b varchar(5) DEFAULT 'dflt', c int UNIQUE, d AS a*2)
CREATE TABLE Plain2 (a int, b varchar(5) DEFAULT 'dflt', c int UNIQUE)
INSERT INTO Plain2 DEFAULT VALUES; SELECT * FROM Plain2
INSERT INTO Plain2(a,c) VALUES (1,NULL)
INSERT INTO Plain2(a,b,c) VALUES (1,DEFAULT,5),(2,NULL,6); SELECT * FROM Plain2 ORDER BY c
INSERT INTO Plain2(a,c) SELECT Id, Id+100 FROM Teams; SELECT a, b, c FROM Plain2 WHERE c > 100 ORDER BY c
CREATE TABLE Pairs (a int NOT NULL, b varchar(10) NOT NULL, v money, PRIMARY KEY (a, b))
INSERT INTO Pairs VALUES (2,'b',1),(1,'z',2.5),(1,'A',3)
INSERT INTO Pairs VALUES (1,'a',9)
SELECT * FROM Pairs
CREATE TABLE Kinds (i int, bi bigint, si smallint, ti tinyint, b bit, d decimal(18,4), n numeric(5,1), m money, sm smallmoney, f float, r real, dt datetime, d2 datetime2(3), da date, t time(0), sd smalldatetime, c char(5), nc nchar(5), v varchar(20), nv nvarchar(20), vm varchar(max), nvm nvarchar(max), x text, nx ntext, bn binary(3), vb varbinary(10), im image, g uniqueidentifier)
INSERT INTO Kinds VALUES (1,2,3,4,1,5.55555,6.66,7.77777,8.8,9.9,1.1,'2024-05-06T07:08:09.123','2024-05-06T07:08:09.123456','2024-05-06','07:08:09','2024-05-06T07:08:40','ab',N'ž','v',N'ň','vm',N'ď','x',N'ť',0x01,0x0203,0x04,'6F9619FF-8B86-D011-B42D-00C04FC964FF')
INSERT INTO Kinds(i) VALUES (NULL)
SELECT * FROM Kinds
SELECT i+bi, d+n, d*n, m+d, m*i, f+i, f+r, d/3, si+ti, b+1, n-1, -d, i/2, i/2.0, dt+1 FROM Kinds
SELECT c+'|', nc+'|', v+nv, vm+'x', LEN(c), LEN(vm), CAST(x AS varchar(5)), UPPER(v) FROM Kinds
SELECT x+'a' FROM Kinds
SELECT COUNT(*) FROM Kinds WHERE x = 'x'
SELECT COUNT(*) FROM Kinds WHERE x LIKE '%X%'
SELECT COUNT(*), COUNT(i), SUM(i), SUM(bi), SUM(d), SUM(n), SUM(m), SUM(sm), SUM(f), SUM(r), AVG(d), AVG(m), MAX(dt), MAX(v), MIN(g) FROM Kinds
SELECT COUNT(*) FROM Kinds WHERE d = 5.5556 AND m = 7.7778 AND f = 9.9 AND r = CAST(1.1 AS real) AND da = '2024-05-06' AND dt >= '20240506' AND g = '6F9619FF-8B86-D011-B42D-00C04FC964FF' AND b = 1 AND b = 'true' AND c = 'ab'
SELECT COUNT(*) FROM Kinds WHERE r = 1.1
CREATE TABLE Kids (id int PRIMARY KEY, team int NOT NULL REFERENCES Teams(Id) ON DELETE CASCADE)
INSERT INTO Kids VALUES (1,3); DELETE FROM Teams WHERE Id = 3; SELECT * FROM Kids
ALTER TABLE Teams ADD founded int NULL, city nvarchar(30) NOT NULL DEFAULT N'Praha', grade int DEFAULT 5; SELECT * FROM Teams
ALTER TABLE Teams ADD again int NOT NULL
INSERT INTO Teams(name) VALUES (N'New'); SELECT name, founded, city, grade FROM Teams WHERE name = N'New'
ALTER TABLE Teams ADD name int
ALTER TABLE nowhere ADD x int
ALTER TABLE Teams DROP COLUMN founded; SELECT * FROM Teams
CREATE INDEX ix_team ON Teams(name); CREATE UNIQUE INDEX ux_team ON Teams(city, name)
INSERT INTO Teams(name) VALUES (N'New')
TRUNCATE TABLE Pairs; SELECT COUNT(*) FROM Pairs
DROP TABLE Pairs; SELECT * FROM Pairs
DROP TABLE Pairs
DROP TABLE IF EXISTS Pairs
DROP TABLE Teams
CREATE TABLE Numbered (n int IDENTITY(10,5), x int); INSERT INTO Numbered VALUES (1),(2),(3); SELECT * FROM Numbered; TRUNCATE TABLE Numbered; INSERT INTO Numbered VALUES (4); SELECT * FROM Numbered
CREATE TABLE BadKind (a nothing)
CREATE TABLE TwoOfAName (a int, A int)
-- NULL written out, into a column of every kind.
CREATE TABLE empties (id int, a date, b datetime, c datetime2, d time, e ntext, f text, g image, h uniqueidentifier, i varbinary(5), j bit, k money, l decimal(5,2), m float, n nvarchar(5), o char(2), p smalldatetime)
INSERT INTO empties VALUES (1, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL)
INSERT INTO empties(id, a, e, h) VALUES (2, NULL, NULL, NULL), (3, NULL, NULL, NULL); INSERT INTO empties(id, a, e, h) VALUES (4, NULL, N'x', NULL), (5, '2024-05-06', NULL, NULL); INSERT INTO empties(id, a, h) SELECT 6, NULL, NULL
UPDATE empties SET a = NULL, h = NULL, g = NULL WHERE id = 5; SELECT * FROM empties ORDER BY id
INSERT INTO empties(id, a) VALUES (7, 1)
INSERT INTO empties(id, a) VALUES (8, NULL), (9, 1)
SELECT x, y FROM (VALUES (NULL, 1), (NULL, 2)) v(x, y)
SELECT COALESCE(x, 'none') FROM (VALUES (NULL), (NULL)) v(x)
-- Tables in variables: their numbers begin anew with each, and no transaction takes them back.
DECLARE @t TABLE (id int IDENTITY(5,2), v int); INSERT INTO @t (v) VALUES (1), (2); BEGIN TRAN; INSERT INTO @t (v) VALUES (3); ROLLBACK; INSERT INTO @t (v) VALUES (4); SELECT *, SCOPE_IDENTITY() s, @@IDENTITY i FROM @t
DECLARE @t TABLE (id int IDENTITY(5,2), v int); INSERT INTO @t (v) VALUES (1); SELECT * FROM @t
DECLARE @i int = 0; WHILE @i < 3 BEGIN DECLARE @t TABLE (id int IDENTITY, v int); INSERT INTO @t (v) VALUES (@i); SET @i += 1; END; SELECT * FROM @t
DECLARE @t TABLE (id int IDENTITY, v int); MERGE @t t USING (VALUES (1), (2)) s(v) ON t.v = s.v WHEN NOT MATCHED THEN INSERT (v) VALUES (s.v); INSERT INTO @t DEFAULT VALUES; SELECT * FROM @t
DECLARE @t TABLE (id int IDENTITY, v int NOT NULL); INSERT INTO @t (v) VALUES (1); INSERT INTO @t (v) VALUES (2), (NULL); INSERT INTO @t (v) VALUES (3); SELECT * FROM @t
DECLARE @t TABLE (id int NOT NULL, v varchar(3), CHECK (id > 0)); INSERT INTO @t (v) VALUES ('a')
DECLARE @t TABLE (id int NOT NULL PRIMARY KEY, v varchar(3)); INSERT INTO @t VALUES (1, 'abc'); UPDATE @t SET id = NULL
DECLARE @t TABLE (id int NOT NULL, v varchar(3)); INSERT INTO @t (nope) VALUES (1)
DECLARE @t TABLE (id int NOT NULL, v varchar(3)); INSERT INTO @t VALUES (1)
DECLARE @t TABLE (id int IDENTITY, v varchar(3)); INSERT INTO @t VALUES (1, 'a')
DECLARE @t TABLE (id int IDENTITY, v varchar(3)); INSERT INTO @t (id, v) VALUES (1, 'a')
DECLARE @t TABLE (id int, id int)
