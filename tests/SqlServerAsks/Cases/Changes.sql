-- Tables changed after they were made, as a script written by SQL Server's own tools and an app's updates do.
SET ANSI_NULLS ON
SET QUOTED_IDENTIFIER ON
CREATE TABLE [dbo].[makers]([id] [int] IDENTITY(1,1) NOT NULL, [name] [nvarchar](50) NOT NULL, [text] [ntext] NULL, CONSTRAINT [PK_makers] PRIMARY KEY CLUSTERED ([id] ASC)WITH (PAD_INDEX = OFF, STATISTICS_NORECOMPUTE = OFF, IGNORE_DUP_KEY = OFF, ALLOW_ROW_LOCKS = ON, ALLOW_PAGE_LOCKS = ON) ON [PRIMARY]) ON [PRIMARY] TEXTIMAGE_ON [PRIMARY]
CREATE TABLE [dbo].[goods]([id] [int] NOT NULL, [maker] [int] NULL, [name] [varchar](10) NULL, [price] [int] NULL, [state] [varchar](10) NULL, [code] [char](3) NOT NULL) ON [PRIMARY]
SET IDENTITY_INSERT [dbo].[makers] ON; INSERT [dbo].[makers] ([id], [name], [text]) VALUES (1, N'Ann', N'x'), (4, N'Bob', NULL); SET IDENTITY_INSERT [dbo].[makers] OFF
INSERT [dbo].[goods] ([id], [maker], [name], [price], [code]) VALUES (1, 1, N'Pen', 5, 'a'), (2, 4, N'Ink', 7, 'b'), (3, NULL, NULL, NULL, 'c')
ALTER TABLE [dbo].[goods] ADD CONSTRAINT [DF_goods_state] DEFAULT (N'new') FOR [state]
ALTER TABLE [dbo].[goods] WITH CHECK ADD CONSTRAINT [FK_goods_makers] FOREIGN KEY([maker]) REFERENCES [dbo].[makers] ([id])
ALTER TABLE [dbo].[goods] CHECK CONSTRAINT [FK_goods_makers]
ALTER TABLE goods ADD CONSTRAINT PK_goods PRIMARY KEY (id)
ALTER TABLE goods ADD CONSTRAINT CK_goods_price CHECK (price > 0)
INSERT INTO goods(id, code) VALUES (4, 'd'); SELECT * FROM goods ORDER BY id
INSERT INTO goods(id, code) VALUES (4, 'e')
INSERT INTO goods(id, maker, code) VALUES (5, 9, 'e')
INSERT INTO goods(id, price, code) VALUES (5, 0, 'e')
DELETE FROM makers WHERE id = 1
SELECT name, type FROM sys.objects WHERE parent_object_id = OBJECT_ID('goods') ORDER BY name
ALTER TABLE goods ADD CONSTRAINT PK_again PRIMARY KEY (code)
ALTER TABLE goods ADD CONSTRAINT CK_goods_price CHECK (price > 1)
ALTER TABLE goods ADD CONSTRAINT CK_goods_dear CHECK (price > 6)
ALTER TABLE goods WITH NOCHECK ADD CONSTRAINT CK_goods_dear CHECK (price > 6); UPDATE goods SET name = 'Pens' WHERE id = 1; UPDATE goods SET price = 8 WHERE id = 1; SELECT name, price FROM goods WHERE id = 1
ALTER TABLE goods ADD CONSTRAINT FK_none FOREIGN KEY (price) REFERENCES makers(id)
ALTER TABLE goods ADD CONSTRAINT FK_nowhere FOREIGN KEY (price) REFERENCES nowhere(id)
ALTER TABLE goods ADD CONSTRAINT FK_notkey FOREIGN KEY (price) REFERENCES goods(price)
CREATE TABLE doubles (a int NOT NULL, b int NULL); INSERT INTO doubles VALUES (1,1),(1,2); ALTER TABLE doubles ADD CONSTRAINT PK_doubles PRIMARY KEY (a)
ALTER TABLE doubles ADD PRIMARY KEY (b)
ALTER TABLE doubles ADD CONSTRAINT UQ_doubles UNIQUE (a)
SELECT * FROM doubles
-- Taken away again.
ALTER TABLE goods DROP CONSTRAINT CK_goods_dear; UPDATE goods SET price = 2 WHERE id = 1; SELECT price FROM goods WHERE id = 1
ALTER TABLE goods DROP CONSTRAINT FK_goods_makers, DF_goods_state; INSERT INTO goods(id, maker, code) VALUES (5, 9, 'e'); SELECT maker, state FROM goods WHERE id = 5
ALTER TABLE goods DROP CONSTRAINT nothing
ALTER TABLE goods DROP CONSTRAINT IF EXISTS nothing
ALTER TABLE goods DROP CONSTRAINT PK_goods; INSERT INTO goods(id, code) VALUES (5, 'f'); SELECT COUNT(*) FROM goods WHERE id = 5
CREATE TABLE keyed (a int NOT NULL CONSTRAINT PK_keyed PRIMARY KEY, b varchar(5) CONSTRAINT UQ_keyed UNIQUE); INSERT INTO keyed VALUES (1,'x'),(2,'y'); CREATE TABLE refers (a int CONSTRAINT FK_refers REFERENCES keyed(a))
ALTER TABLE keyed DROP CONSTRAINT PK_keyed
DROP TABLE refers; ALTER TABLE keyed DROP CONSTRAINT PK_keyed, UQ_keyed; INSERT INTO keyed VALUES (1,'x'); SELECT * FROM keyed ORDER BY a, b
CREATE TABLE wordy (w nvarchar(10) NOT NULL CONSTRAINT PK_wordy PRIMARY KEY, n int); INSERT INTO wordy VALUES (N'b',1),(N'a',2); ALTER TABLE wordy DROP CONSTRAINT PK_wordy; INSERT INTO wordy VALUES (N'a',3); SELECT * FROM wordy ORDER BY n
-- A column made another.
ALTER TABLE goods ALTER COLUMN name nvarchar(100) NOT NULL
UPDATE goods SET name = 'none' WHERE name IS NULL; ALTER TABLE goods ALTER COLUMN name nvarchar(100) NOT NULL; INSERT INTO goods(id, code) VALUES (6, 'g')
SELECT id, name FROM goods ORDER BY id; SELECT name, max_length, is_nullable FROM sys.columns WHERE object_id = OBJECT_ID('goods') ORDER BY column_id
ALTER TABLE goods ALTER COLUMN name varchar(3)
ALTER TABLE goods ALTER COLUMN price decimal(9,2)
ALTER TABLE goods DROP CONSTRAINT CK_goods_price; ALTER TABLE goods ALTER COLUMN price decimal(9,2) NULL; UPDATE goods SET price = price + 0.25; SELECT id, price FROM goods ORDER BY id
ALTER TABLE goods ALTER COLUMN price varchar(20); SELECT id, price FROM goods ORDER BY id
ALTER TABLE goods ALTER COLUMN price int
UPDATE goods SET price = '12'; ALTER TABLE goods ALTER COLUMN price int; SELECT id, price + 1 FROM goods ORDER BY id
UPDATE goods SET state = '2024-05-06'; ALTER TABLE goods ALTER COLUMN state datetime; SELECT state FROM goods WHERE id = 1
ALTER TABLE goods ALTER COLUMN code char(1); SELECT code + '|' FROM goods WHERE id = 1; ALTER TABLE goods ALTER COLUMN code char(5) NOT NULL; SELECT code + '|' FROM goods WHERE id = 1
ALTER TABLE goods ALTER COLUMN nothing int
ALTER TABLE makers ALTER COLUMN id bigint
ALTER TABLE makers ALTER COLUMN name nvarchar(80); INSERT INTO makers(name) VALUES (NULL); SELECT id, name FROM makers
CREATE INDEX by_name ON makers(name); ALTER TABLE makers ALTER COLUMN name nvarchar(90); ALTER TABLE makers ALTER COLUMN name nvarchar(20); ALTER TABLE makers ALTER COLUMN name int
CREATE TABLE preset (a int NOT NULL DEFAULT 5, b int); ALTER TABLE preset ALTER COLUMN a bigint; ALTER TABLE preset ALTER COLUMN a int NOT NULL; INSERT INTO preset(b) VALUES (1); SELECT a, b FROM preset
-- Columns that bring a rule with them, over rows that are there.
CREATE TABLE rows (a int PRIMARY KEY); INSERT INTO rows VALUES (1),(2); ALTER TABLE rows ADD b int NOT NULL CONSTRAINT DF_b DEFAULT 7, c varchar(5) NULL CONSTRAINT CK_c CHECK (c <> 'no'), d int NULL CONSTRAINT FK_d REFERENCES rows(a)
INSERT INTO rows(a, d) VALUES (3, 1); SELECT * FROM rows ORDER BY a
INSERT INTO rows(a, c) VALUES (4, 'no')
INSERT INTO rows(a, d) VALUES (4, 9)
ALTER TABLE rows ADD CONSTRAINT CK_b CHECK (b > 0); ALTER TABLE rows DROP CONSTRAINT DF_b; SELECT * FROM rows ORDER BY a; INSERT INTO rows(a) VALUES (4)
ALTER TABLE rows DROP COLUMN b
ALTER TABLE rows DROP CONSTRAINT CK_b; ALTER TABLE rows DROP COLUMN b; SELECT * FROM rows ORDER BY a
BEGIN TRAN; ALTER TABLE rows ADD CONSTRAINT UQ_c UNIQUE (c, a); ALTER TABLE rows ADD CONSTRAINT CK_a CHECK (a < 3); SELECT @@TRANCOUNT; ROLLBACK
INSERT INTO rows(a) VALUES (9); SELECT a FROM rows ORDER BY a
BEGIN TRAN; ALTER TABLE rows ALTER COLUMN c nvarchar(9); ALTER TABLE rows DROP CONSTRAINT CK_c; INSERT INTO rows(a, c) VALUES (10, 'no'); ROLLBACK; INSERT INTO rows(a, c) VALUES (10, 'no')
CREATE TABLE up (id int PRIMARY KEY, team int CONSTRAINT FK_up REFERENCES up(id) ON DELETE CASCADE)
CREATE TABLE teams (id int PRIMARY KEY); CREATE TABLE folk (id int PRIMARY KEY, team int); INSERT INTO teams VALUES (1),(2); INSERT INTO folk VALUES (1,1),(2,2),(3,1); ALTER TABLE folk ADD CONSTRAINT FK_folk FOREIGN KEY (team) REFERENCES teams(id) ON DELETE CASCADE ON UPDATE CASCADE; ALTER TABLE teams ADD name varchar(9); ALTER TABLE teams ALTER COLUMN name nvarchar(9); SELECT COUNT(*) FROM folk; UPDATE teams SET id = 5 WHERE id = 2; DELETE FROM teams WHERE id = 1; SELECT id, team FROM folk
-- What each change that fails ends, and what it leaves open.
CREATE TABLE a (id int NOT NULL CONSTRAINT akey PRIMARY KEY, n int NOT NULL); CREATE TABLE b (x int NULL, y int NULL CONSTRAINT ck CHECK (y > 0), w varchar(5) NULL, r int CONSTRAINT br REFERENCES a(id)); INSERT INTO a VALUES (1,1),(2,1); INSERT INTO b VALUES (7,1,'ab',1),(NULL,2,'ab',2)
BEGIN TRAN; INSERT INTO a VALUES (3,3); ALTER TABLE b ADD CONSTRAINT f FOREIGN KEY (x) REFERENCES a(id); SELECT @@TRANCOUNT
SELECT @@TRANCOUNT, COUNT(*) FROM a; IF @@TRANCOUNT > 0 ROLLBACK
BEGIN TRAN; INSERT INTO a VALUES (3,3); ALTER TABLE b ADD CONSTRAINT c CHECK (x < 5); SELECT @@TRANCOUNT
SELECT @@TRANCOUNT, COUNT(*) FROM a; IF @@TRANCOUNT > 0 ROLLBACK
BEGIN TRAN; INSERT INTO a VALUES (3,3); ALTER TABLE b ADD CONSTRAINT ck CHECK (y > 0); SELECT @@TRANCOUNT
SELECT @@TRANCOUNT, COUNT(*) FROM a; IF @@TRANCOUNT > 0 ROLLBACK
BEGIN TRAN; INSERT INTO a VALUES (3,3); ALTER TABLE b DROP CONSTRAINT nothing; SELECT @@TRANCOUNT
SELECT @@TRANCOUNT, COUNT(*) FROM a; IF @@TRANCOUNT > 0 ROLLBACK
BEGIN TRAN; INSERT INTO a VALUES (3,3); ALTER TABLE b ALTER COLUMN y bigint; SELECT @@TRANCOUNT
SELECT @@TRANCOUNT, COUNT(*) FROM a; IF @@TRANCOUNT > 0 ROLLBACK
BEGIN TRAN; INSERT INTO a VALUES (3,3); ALTER TABLE b ADD CONSTRAINT u UNIQUE (w); SELECT @@TRANCOUNT
SELECT @@TRANCOUNT, COUNT(*) FROM a; IF @@TRANCOUNT > 0 ROLLBACK
BEGIN TRAN; INSERT INTO a VALUES (3,3); ALTER TABLE b ALTER COLUMN x int NOT NULL; SELECT @@TRANCOUNT
SELECT @@TRANCOUNT, COUNT(*) FROM a; IF @@TRANCOUNT > 0 ROLLBACK
BEGIN TRAN; INSERT INTO a VALUES (3,3); ALTER TABLE b ALTER COLUMN w varchar(1); SELECT @@TRANCOUNT
SELECT @@TRANCOUNT, COUNT(*) FROM a; IF @@TRANCOUNT > 0 ROLLBACK
BEGIN TRAN; INSERT INTO a VALUES (3,3); ALTER TABLE b ALTER COLUMN w int; SELECT @@TRANCOUNT
SELECT @@TRANCOUNT, COUNT(*) FROM a; IF @@TRANCOUNT > 0 ROLLBACK
BEGIN TRAN; INSERT INTO a VALUES (3,3); ALTER TABLE b ALTER COLUMN nothing int; SELECT @@TRANCOUNT
SELECT @@TRANCOUNT, COUNT(*) FROM a; IF @@TRANCOUNT > 0 ROLLBACK
BEGIN TRAN; INSERT INTO a VALUES (3,3); ALTER TABLE a ADD CONSTRAINT again PRIMARY KEY (n); SELECT @@TRANCOUNT
SELECT @@TRANCOUNT, COUNT(*) FROM a; IF @@TRANCOUNT > 0 ROLLBACK
BEGIN TRAN; INSERT INTO a VALUES (3,3); ALTER TABLE b DROP COLUMN y; SELECT @@TRANCOUNT
SELECT @@TRANCOUNT, COUNT(*) FROM a; IF @@TRANCOUNT > 0 ROLLBACK
BEGIN TRAN; INSERT INTO a VALUES (3,3); ALTER TABLE b DROP COLUMN nothing; SELECT @@TRANCOUNT
SELECT @@TRANCOUNT, COUNT(*) FROM a; IF @@TRANCOUNT > 0 ROLLBACK
BEGIN TRAN; INSERT INTO a VALUES (3,3); ALTER TABLE nothing ADD x int; SELECT @@TRANCOUNT
SELECT @@TRANCOUNT, COUNT(*) FROM a; IF @@TRANCOUNT > 0 ROLLBACK
BEGIN TRAN; INSERT INTO a VALUES (3,3); CREATE UNIQUE INDEX i ON b(w); SELECT @@TRANCOUNT
SELECT @@TRANCOUNT, COUNT(*) FROM a; IF @@TRANCOUNT > 0 ROLLBACK
BEGIN TRAN; INSERT INTO a VALUES (3,3); CREATE TABLE loops (id int PRIMARY KEY, up int REFERENCES loops(id) ON DELETE CASCADE); SELECT @@TRANCOUNT
SELECT @@TRANCOUNT, COUNT(*) FROM a; IF @@TRANCOUNT > 0 ROLLBACK
BEGIN TRAN; INSERT INTO a VALUES (3,3); ALTER TABLE a DROP CONSTRAINT akey; SELECT @@TRANCOUNT
SELECT @@TRANCOUNT, COUNT(*) FROM a; IF @@TRANCOUNT > 0 ROLLBACK
BEGIN TRAN; INSERT INTO a VALUES (3,3); DROP TABLE a; SELECT @@TRANCOUNT
SELECT @@TRANCOUNT, COUNT(*) FROM a; IF @@TRANCOUNT > 0 ROLLBACK
BEGIN TRAN; INSERT INTO a VALUES (3,3); DROP TABLE nothing; SELECT @@TRANCOUNT
SELECT @@TRANCOUNT, COUNT(*) FROM a; IF @@TRANCOUNT > 0 ROLLBACK
BEGIN TRAN; INSERT INTO a VALUES (3,3); CREATE TABLE a (x int); SELECT @@TRANCOUNT
SELECT @@TRANCOUNT, COUNT(*) FROM a; IF @@TRANCOUNT > 0 ROLLBACK
BEGIN TRAN; INSERT INTO a VALUES (3,3); CREATE INDEX bi ON b(z); SELECT @@TRANCOUNT
SELECT @@TRANCOUNT, COUNT(*) FROM a; IF @@TRANCOUNT > 0 ROLLBACK
BEGIN TRAN; INSERT INTO a VALUES (3,3); DROP INDEX bi ON b; SELECT @@TRANCOUNT
SELECT @@TRANCOUNT, COUNT(*) FROM a; IF @@TRANCOUNT > 0 ROLLBACK
BEGIN TRAN; INSERT INTO a VALUES (3,3); ALTER TABLE b ADD z int NOT NULL; SELECT @@TRANCOUNT
SELECT @@TRANCOUNT, COUNT(*) FROM a; IF @@TRANCOUNT > 0 ROLLBACK
-- What still depends on a column that is made another.
CREATE TABLE deps (k varchar(5) NOT NULL CONSTRAINT dk PRIMARY KEY, u varchar(5) NULL CONSTRAINT du UNIQUE, c varchar(5) NULL CONSTRAINT dc CHECK (c <> 'x'), d varchar(5) NULL CONSTRAINT dd DEFAULT 'y', i varchar(5) NULL, m int CONSTRAINT dm DEFAULT 1); CREATE INDEX di ON deps(i); CREATE TABLE refd (k varchar(5) CONSTRAINT rk REFERENCES deps(k)); INSERT INTO deps(k) VALUES ('a')
ALTER TABLE deps ALTER COLUMN k varchar(9) NOT NULL
ALTER TABLE deps ALTER COLUMN u varchar(9)
ALTER TABLE deps ALTER COLUMN u varchar(3)
ALTER TABLE deps ALTER COLUMN u varchar(9) NOT NULL
ALTER TABLE deps ALTER COLUMN c varchar(9)
ALTER TABLE deps ALTER COLUMN c nvarchar(9)
ALTER TABLE deps ALTER COLUMN d varchar(9)
ALTER TABLE deps ALTER COLUMN d varchar(3)
ALTER TABLE deps ALTER COLUMN d varchar(9) NOT NULL
ALTER TABLE deps ALTER COLUMN i varchar(9)
ALTER TABLE deps ALTER COLUMN i varchar(9) NOT NULL
ALTER TABLE deps ALTER COLUMN i nvarchar(9)
ALTER TABLE deps ALTER COLUMN m int NOT NULL
ALTER TABLE deps ALTER COLUMN m int
ALTER TABLE refd ALTER COLUMN k varchar(9)
DROP TABLE refd; ALTER TABLE deps ALTER COLUMN k varchar(9) NOT NULL
ALTER TABLE deps DROP COLUMN d
ALTER TABLE deps DROP COLUMN i
ALTER TABLE deps DROP COLUMN k
SELECT name, max_length, is_nullable FROM sys.columns WHERE object_id = OBJECT_ID('deps') ORDER BY column_id
ALTER TABLE deps DROP CONSTRAINT dd, COLUMN d, CONSTRAINT dc; ALTER TABLE deps DROP COLUMN c, m
SELECT * FROM deps
-- Keys that don't fit what they lead to, and paths that would meet.
CREATE TABLE p1 (id int PRIMARY KEY, n nvarchar(5) UNIQUE, a int, b int, UNIQUE (a, b)); CREATE TABLE c1 (id int PRIMARY KEY, p bigint, n varchar(5), a int, b int, t int)
ALTER TABLE c1 ADD CONSTRAINT fp FOREIGN KEY (p) REFERENCES p1(id)
ALTER TABLE c1 ADD CONSTRAINT fn FOREIGN KEY (n) REFERENCES p1(n)
ALTER TABLE c1 ADD CONSTRAINT fab FOREIGN KEY (a, b) REFERENCES p1(a, b)
ALTER TABLE c1 ADD CONSTRAINT fba FOREIGN KEY (b, a) REFERENCES p1(b, a)
ALTER TABLE c1 ADD CONSTRAINT ft FOREIGN KEY (t) REFERENCES p1
ALTER TABLE c1 ADD CONSTRAINT fa FOREIGN KEY (a) REFERENCES p1(a)
ALTER TABLE c1 ADD CONSTRAINT fcount FOREIGN KEY (a, b) REFERENCES p1(id)
ALTER TABLE c1 ADD CONSTRAINT fwhat FOREIGN KEY (nothing) REFERENCES p1(id)
ALTER TABLE c1 ADD CONSTRAINT fwhat FOREIGN KEY (a) REFERENCES p1(nothing)
CREATE TABLE heaped (a int); ALTER TABLE c1 ADD CONSTRAINT fh FOREIGN KEY (a) REFERENCES heaped
CREATE TABLE top1 (id int PRIMARY KEY); CREATE TABLE mid1 (id int PRIMARY KEY, t int REFERENCES top1(id) ON DELETE CASCADE); CREATE TABLE low1 (id int PRIMARY KEY, t int, m int)
ALTER TABLE low1 ADD CONSTRAINT lm FOREIGN KEY (m) REFERENCES mid1(id) ON DELETE CASCADE; ALTER TABLE low1 ADD CONSTRAINT lt FOREIGN KEY (t) REFERENCES top1(id) ON DELETE CASCADE
ALTER TABLE low1 ADD CONSTRAINT lt FOREIGN KEY (t) REFERENCES top1(id)
ALTER TABLE top1 ADD l int NULL; ALTER TABLE top1 ADD CONSTRAINT tl FOREIGN KEY (l) REFERENCES low1(id) ON DELETE SET NULL
INSERT INTO top1(id) VALUES (1); INSERT INTO mid1 VALUES (1,1); INSERT INTO low1 VALUES (1,NULL,1); DELETE FROM top1; SELECT COUNT(*) FROM low1
-- Keys that lead to a column that may be NULL, and one table's changes seen through another's.
CREATE TABLE codes (id int PRIMARY KEY, code varchar(5) NULL CONSTRAINT codes_code UNIQUE); CREATE TABLE uses (id int PRIMARY KEY, code varchar(5) NULL CONSTRAINT uses_code REFERENCES codes(code) ON UPDATE CASCADE ON DELETE SET NULL); INSERT INTO codes VALUES (1,'a'),(2,'b'),(3,NULL); INSERT INTO uses VALUES (1,'a'),(2,'B'),(3,NULL)
INSERT INTO uses VALUES (4,'c')
UPDATE codes SET code = 'x' WHERE id = 1; DELETE FROM codes WHERE id = 2; SELECT id, code FROM uses ORDER BY id; INSERT INTO codes VALUES (4,NULL)
ALTER TABLE codes ADD note varchar(9) NOT NULL DEFAULT 'none'
ALTER TABLE codes ADD CONSTRAINT codes_note CHECK (note <> ''); SELECT * FROM codes ORDER BY id; UPDATE codes SET code = 'y' WHERE id = 1; SELECT id, code FROM uses ORDER BY id
ALTER TABLE uses DROP CONSTRAINT uses_code; INSERT INTO uses VALUES (4,'c'); ALTER TABLE codes DROP CONSTRAINT codes_code; INSERT INTO codes(id, code) VALUES (5,'y'); SELECT id, code, note FROM codes ORDER BY id
CREATE TABLE [Order Details] ([Order ID] int NOT NULL, [Line No] int NOT NULL, [Unit Price] money NULL, CONSTRAINT [PK Order Details] PRIMARY KEY CLUSTERED ([Order ID], [Line No])); INSERT INTO [Order Details] VALUES (1,1,5),(1,2,6),(2,1,7); ALTER TABLE [Order Details] ADD CONSTRAINT [Price is fair] CHECK ([Unit Price] >= 0 AND [Line No] > 0)
INSERT INTO [Order Details] VALUES (1,2,8)
INSERT INTO [Order Details] VALUES (3,1,-8)
ALTER TABLE [Order Details] DROP CONSTRAINT [PK Order Details]; INSERT INTO [Order Details] VALUES (1,2,8); SELECT * FROM [Order Details] ORDER BY [Order ID], [Line No], [Unit Price]
ALTER TABLE [Order Details] ALTER COLUMN [Unit Price] decimal(9,2) NOT NULL
ALTER TABLE [Order Details] DROP CONSTRAINT [Price is fair]; ALTER TABLE [Order Details] ALTER COLUMN [Unit Price] decimal(9,2) NOT NULL
ALTER TABLE [Order Details] ADD CONSTRAINT [PK Order Details] PRIMARY KEY ([Order ID], [Line No], [Unit Price])
INSERT INTO [Order Details] VALUES (1,2,8)
SELECT * FROM [Order Details] ORDER BY [Order ID], [Line No], [Unit Price]; UPDATE [Order Details] SET [Unit Price] = 9 WHERE [Unit Price] = 8; DELETE FROM [Order Details] WHERE [Order ID] = 1; SELECT * FROM [Order Details] ORDER BY [Order ID]
CREATE TABLE plenty (id int IDENTITY(1,1) CONSTRAINT PK_plenty PRIMARY KEY NONCLUSTERED, n int CONSTRAINT UQ_plenty UNIQUE CLUSTERED); INSERT INTO plenty(n) VALUES (3),(1),(2); ALTER TABLE plenty DROP CONSTRAINT PK_plenty; INSERT INTO plenty(n) VALUES (9); SELECT * FROM plenty ORDER BY id; ALTER TABLE plenty ADD CONSTRAINT PK_plenty PRIMARY KEY (id); SELECT * FROM plenty WHERE id = 4
-- Tables all of whose columns are in their key, and rows a rule let be as others of their columns change.
CREATE TABLE allkey (a int NOT NULL); INSERT INTO allkey VALUES (1),(2); ALTER TABLE allkey ADD c int NOT NULL DEFAULT 1
ALTER TABLE allkey ADD CONSTRAINT allkey_key PRIMARY KEY (a, c); ALTER TABLE allkey ADD CONSTRAINT allkey_rule CHECK (a > 0)
INSERT INTO allkey VALUES (1, 1)
INSERT INTO allkey VALUES (0, 1)
INSERT INTO allkey(a) VALUES (3); SELECT a, c FROM allkey ORDER BY a
ALTER TABLE allkey DROP CONSTRAINT allkey_rule; ALTER TABLE allkey DROP CONSTRAINT allkey_key; INSERT INTO allkey VALUES (1, 1); SELECT a, c FROM allkey ORDER BY a
CREATE TABLE keptall (a int NOT NULL, b int NOT NULL, CONSTRAINT keptall_key PRIMARY KEY (a, b)); INSERT INTO keptall VALUES (1, 1),(0, 2); ALTER TABLE keptall WITH NOCHECK ADD CONSTRAINT keptall_rule CHECK (a > 0)
INSERT INTO keptall VALUES (0, 3)
ALTER TABLE keptall ADD c int NOT NULL DEFAULT 5
ALTER TABLE keptall ADD CONSTRAINT keptall_c CHECK (c > 0); ALTER TABLE keptall ADD CONSTRAINT keptall_unique UNIQUE (c, b); SELECT a, b, c FROM keptall ORDER BY b
ALTER TABLE keptall DROP CONSTRAINT keptall_key; SELECT a, b, c FROM keptall ORDER BY b; INSERT INTO keptall(a, b) VALUES (0, 9)
CREATE TABLE lone (a int NOT NULL CONSTRAINT lone_key PRIMARY KEY); INSERT INTO lone VALUES (1); ALTER TABLE lone ADD CONSTRAINT lone_rule CHECK (a < 9); ALTER TABLE lone ADD b int NOT NULL DEFAULT 2
ALTER TABLE lone ADD CONSTRAINT lone_b CHECK (b < 9); SELECT a, b FROM lone
CREATE TABLE lenient (id int NOT NULL CONSTRAINT lenient_key PRIMARY KEY, price int NULL, size int NULL, note varchar(9) NULL, maker int NULL); INSERT INTO lenient VALUES (1, -5, 3, 'x', 77),(2, 5, 4, 'y', NULL); ALTER TABLE lenient WITH NOCHECK ADD CONSTRAINT lenient_price CHECK (price > 0); ALTER TABLE lenient WITH NOCHECK ADD CONSTRAINT lenient_maker FOREIGN KEY (maker) REFERENCES lenient(id)
ALTER TABLE lenient ALTER COLUMN size decimal(9,2) NOT NULL
ALTER TABLE lenient ALTER COLUMN note int
ALTER TABLE lenient ALTER COLUMN note nvarchar(20)
SELECT id, price, size, note, maker FROM lenient ORDER BY id
UPDATE lenient SET size = 9 WHERE id = 1; UPDATE lenient SET price = -6 WHERE id = 1
ALTER TABLE lenient ADD more int NOT NULL DEFAULT 1
ALTER TABLE lenient ADD CONSTRAINT lenient_size CHECK (size > 0); SELECT id, price, more FROM lenient ORDER BY id
ALTER TABLE lenient DROP CONSTRAINT lenient_maker; ALTER TABLE lenient DROP CONSTRAINT lenient_key; SELECT id, price, more FROM lenient ORDER BY id
-- Keys that change places, with the rows that refer to them, and batches that are long and not deep.
CREATE TABLE places (code varchar(5) PRIMARY KEY, n int); CREATE TABLE stays (id int PRIMARY KEY, code varchar(5) REFERENCES places(code) ON UPDATE CASCADE); INSERT INTO places VALUES ('a', 1), ('b', 2); INSERT INTO stays VALUES (1, 'a'), (2, 'b'), (3, 'a')
UPDATE places SET code = CASE code WHEN 'a' THEN 'b' ELSE 'a' END
SELECT places.code, places.n, stays.id FROM places JOIN stays ON stays.code = places.code ORDER BY stays.id
CREATE TABLE swaps (a int PRIMARY KEY, n int UNIQUE, t varchar(3)); CREATE TABLE swaplings (id int PRIMARY KEY, a int REFERENCES swaps(a) ON UPDATE CASCADE ON DELETE CASCADE, n int REFERENCES swaps(n)); INSERT INTO swaps VALUES (1, 10, 'x'), (2, 20, 'y'), (3, 30, 'z'); INSERT INTO swaplings VALUES (1, 1, 10), (2, 2, 20), (3, 1, 30), (4, 3, NULL)
UPDATE swaps SET a = CASE a WHEN 1 THEN 2 WHEN 2 THEN 3 ELSE 1 END
SELECT * FROM swaps ORDER BY a; SELECT * FROM swaplings ORDER BY id
UPDATE swaps SET n = CASE n WHEN 10 THEN 20 WHEN 20 THEN 10 ELSE n END
SELECT * FROM swaps ORDER BY a; SELECT * FROM swaplings ORDER BY id
UPDATE swaps SET a = a + 1
UPDATE swaps SET a = 5 - a WHERE a IN (2, 3)
SELECT * FROM swaps ORDER BY a; SELECT * FROM swaplings ORDER BY id
UPDATE swaps SET a = CASE a WHEN 2 THEN 3 ELSE 2 END WHERE a < 5
SELECT * FROM swaps ORDER BY a; SELECT * FROM swaplings ORDER BY id
UPDATE swaps SET a = CASE a WHEN 2 THEN 3 WHEN 3 THEN 2 ELSE 2 END
SELECT * FROM swaps ORDER BY a; SELECT * FROM swaplings ORDER BY id
CREATE TABLE pairs (k varchar(5), l decimal(20,0), c int CHECK (c > 0), PRIMARY KEY (k, l), UNIQUE (c)); CREATE TABLE pairlings (id int PRIMARY KEY, k varchar(5), l decimal(20,0), FOREIGN KEY (k, l) REFERENCES pairs (k, l) ON UPDATE SET NULL); INSERT INTO pairs VALUES ('a', 1, 1), ('a', 2, 2); INSERT INTO pairlings VALUES (1, 'a', 1), (2, 'a', 2)
UPDATE pairs SET c = 3 - c
SELECT * FROM pairs ORDER BY k, l; SELECT * FROM pairlings ORDER BY id
UPDATE pairs SET l = 3 - l
SELECT * FROM pairs ORDER BY k, l; SELECT * FROM pairlings ORDER BY id
UPDATE pairs SET c = 2 - c
CREATE TABLE tops (a int PRIMARY KEY); CREATE TABLE middles (a int, b int, PRIMARY KEY (a, b), FOREIGN KEY (a) REFERENCES tops(a) ON UPDATE CASCADE); CREATE TABLE ends (id int PRIMARY KEY, a int, b int, FOREIGN KEY (a, b) REFERENCES middles(a, b) ON UPDATE CASCADE); INSERT INTO tops VALUES (1), (2); INSERT INTO middles VALUES (1, 1), (2, 1), (1, 2); INSERT INTO ends VALUES (1, 1, 1), (2, 2, 1), (3, 1, 2)
UPDATE tops SET a = 3 - a
SELECT * FROM middles ORDER BY a, b; SELECT * FROM ends ORDER BY id
CREATE TABLE kinds (g uniqueidentifier PRIMARY KEY, d datetime UNIQUE, f float UNIQUE, n int); INSERT INTO kinds VALUES ('00000000-0000-0000-0000-000000000001', '2020-01-01', 1, 1), ('00000000-0000-0000-0000-000000000002', '2020-01-02', 2, 2)
UPDATE kinds SET g = CASE n WHEN 1 THEN '00000000-0000-0000-0000-000000000002' ELSE '00000000-0000-0000-0000-000000000001' END, d = CASE n WHEN 1 THEN '20200102' ELSE '20200101' END, f = 3 - f
SELECT * FROM kinds ORDER BY g
DECLARE @s varchar(max) = 'DECLARE @x int = 0; ' + REPLICATE(CAST('IF 1 = 1 SET @x += 1 ELSE SET @x = 0 ' AS varchar(max)), 1500) + 'SELECT @x'; EXEC(@s)
DECLARE @s varchar(max) = 'DECLARE @x int = 0; ' + REPLICATE(CAST('BEGIN TRANSACTION; SET @x += 1; COMMIT; ' AS varchar(max)), 1500) + 'SELECT @x'; EXEC(@s)
DECLARE @s varchar(max) = 'DECLARE @x int = 0; ' + REPLICATE(CAST('IF 1 = 2 SELECT 1 ELSE IF 1 = 1 SET @x += 1 ' AS varchar(max)), 1500) + 'SELECT @x'; EXEC(@s)
DECLARE @s varchar(max) = 'DECLARE @x int = 0; ' + REPLICATE(CAST('SET @x = @x + CASE WHEN @x = -1 THEN 0 ELSE 1 END; ' AS varchar(max)), 1500) + 'SELECT @x'; EXEC(@s)
DECLARE @s varchar(max) = 'DECLARE @x int = 0; ' + REPLICATE(CAST('IF 1 = 1 BEGIN SET @x += 1 END ELSE BEGIN SET @x = 0 END ' AS varchar(max)), 1500) + 'SELECT @x'; EXEC(@s)
DECLARE @s varchar(max) = REPLICATE(CAST('IF 1 = 1 ' AS varchar(max)), 100) + 'SELECT 1'; EXEC(@s)
DECLARE @s varchar(max) = REPLICATE(CAST('IF 1 = 1 ' AS varchar(max)), 900) + 'SELECT 1'; EXEC(@s)
DECLARE @s varchar(max) = REPLICATE(CAST('IF 1 = 1 ' AS varchar(max)), 5000) + 'SELECT 1'; EXEC(@s)
DECLARE @s varchar(max) = REPLICATE(CAST('IF 1 = 2 SELECT 0 ELSE ' AS varchar(max)), 5000) + 'SELECT 1'; EXEC(@s)
