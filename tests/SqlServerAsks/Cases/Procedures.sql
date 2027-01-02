CREATE TABLE goods (id int IDENTITY PRIMARY KEY, name nvarchar(20) NOT NULL UNIQUE, price money NULL)
CREATE PROCEDURE AddGoods @name nvarchar(20), @price money = 1.5 AS INSERT INTO goods(name, price) VALUES (@name, @price)
EXEC AddGoods N'bread', 2
EXEC AddGoods @price = 3, @name = 'milk'
EXECUTE dbo.AddGoods 'egg'
AddGoods 'salt', DEFAULT
SELECT * FROM goods
EXEC AddGoods
EXEC AddGoods 'a', 1, 2
EXEC AddGoods @nome = 'a'
EXEC AddGoods 'a', @name = 'b'
EXEC AddGoods @name = 'b', 1
EXEC AddGoods 'x', 'not money'
EXEC AddGoods 'bread'; SELECT 'after a double', @@ERROR
EXEC AddGoods NULL; SELECT 'after a NULL', @@ERROR
EXEC NoSuch
EXEC NoSuch; SELECT 'after no procedure'
EXEC dbo.NoSuch 1
EXEC Cases.dbo.AddGoods 'sugar', $4
EXEC Cases..AddGoods 'oil', -1
CREATE PROCEDURE AddGoods AS SELECT 1
CREATE PROCEDURE goods AS SELECT 1
CREATE TABLE AddGoods (a int)
-- Each part of a definition.
CREATE PROC p1 AS
  SET NOCOUNT ON
  SELECT COUNT(*) AS n FROM goods
EXEC p1
CREATE PROCEDURE p2 (@a int, @b varchar(5) = 'dflt') AS BEGIN SELECT @a AS a, @b AS b; SELECT @b + '!' END
EXEC p2 1
EXEC p2 1, NULL
EXEC p2 1, 'longer than five'
EXEC p2 '12'
EXEC p2 1.9
EXEC p2 'x'
EXEC p2 99999999999
CREATE PROCEDURE p3 @a int = NULL AS IF @a IS NULL SELECT 'none' ELSE SELECT @a
EXEC p3
EXEC p3 5
CREATE PROCEDURE p4 @a int AS RETURN @a * 2
DECLARE @r int; EXEC @r = p4 21; SELECT @r
DECLARE @r int; EXEC @r = p1; SELECT @r
DECLARE @r varchar(10); EXEC @r = p4 4; SELECT @r
CREATE PROCEDURE p5 @a int AS IF @a > 0 BEGIN SELECT 'positive'; RETURN 1 END; SELECT 'not'
DECLARE @r int; EXEC @r = p5 1; SELECT @r; EXEC @r = p5 0; SELECT @r
CREATE PROCEDURE p6 @a int, @b int OUTPUT, @c nvarchar(10) = N'c' OUT AS BEGIN SET @b = @a + 1; SET @c = @c + N'x'; SELECT @a = 100 END
DECLARE @x int, @y nvarchar(10); EXEC p6 1, @x OUTPUT, @y OUTPUT; SELECT @x, @y
DECLARE @x int = 7, @y nvarchar(10) = 'in'; EXEC p6 1, @x, @y OUT; SELECT @x, @y
DECLARE @x int = 7; EXEC p6 @a = @x, @b = @x OUTPUT; SELECT @x
DECLARE @x varchar(3); EXEC p6 1234, @x OUTPUT; SELECT @x
DECLARE @x int; EXEC p2 @x OUTPUT; SELECT @x
EXEC p6 1, 2
EXEC p6 1, 2 OUTPUT
EXEC p6 1
-- What is seen inside and after.
CREATE PROCEDURE p7 @name nvarchar(20) AS INSERT INTO goods(name) VALUES (@name); SELECT SCOPE_IDENTITY() AS inside, @@IDENTITY AS any_inside, @@ROWCOUNT AS counted
INSERT INTO goods(name) VALUES ('before'); EXEC p7 'inner'; SELECT SCOPE_IDENTITY(), @@IDENTITY, @@ROWCOUNT
DECLARE @v int = 5; EXEC p3; SELECT @v
CREATE PROCEDURE p8 AS SELECT @v
CREATE PROCEDURE p8 AS DECLARE @v int; SELECT @v AS mine
DECLARE @v int = 5; EXEC p8; SELECT @v
CREATE PROCEDURE p9 AS SET NOCOUNT ON; UPDATE goods SET price = 9 WHERE id = 1
EXEC p9; UPDATE goods SET price = 8 WHERE id = 1
CREATE PROCEDURE p10 AS UPDATE goods SET price = price WHERE id < 3; SELECT @@ROWCOUNT; DELETE FROM goods WHERE id = -1
EXEC p10
EXEC p10; SELECT @@ROWCOUNT
EXEC p9; SELECT @@ROWCOUNT
-- One that calls another, and itself.
CREATE PROCEDURE deep @n int, @sum int OUTPUT AS IF @n = 0 SET @sum = 0 ELSE BEGIN DECLARE @m int; SET @m = @n - 1; EXEC deep @m, @sum OUTPUT; SET @sum = @sum + @n END
DECLARE @s int; EXEC deep 10, @s OUTPUT; SELECT @s
DECLARE @s int; EXEC deep 31, @s OUTPUT; SELECT @s
DECLARE @s int; EXEC deep 32, @s OUTPUT; SELECT @s
SELECT 'after too deep', @@TRANCOUNT
CREATE PROCEDURE outer1 AS EXEC p1; EXEC NoSuch; SELECT 'after no such'
EXEC outer1
CREATE PROCEDURE level AS SELECT @@NESTLEVEL
SELECT @@NESTLEVEL; EXEC level
-- What isn't there as it is made.
CREATE PROCEDURE later AS SELECT 'first'; SELECT * FROM not_yet; SELECT 'last'
EXEC later
EXEC later; SELECT 'after later', @@ERROR
CREATE TABLE not_yet (a int); INSERT INTO not_yet VALUES (1)
EXEC later
CREATE PROCEDURE wrong AS SELECT nothing FROM goods
CREATE PROCEDURE wrong AS IF 1 = 0 SELECT nothing FROM goods
CREATE PROCEDURE wrong AS SELECT nothing FROM not_at_all
EXEC wrong
CREATE PROCEDURE wrong2 AS SELECT @a FROM goods
CREATE PROCEDURE wrong3 @a int, @a int AS SELECT 1
CREATE PROCEDURE wrong4 @a int AS DECLARE @a int; SELECT 1
CREATE PROCEDURE wrong5 AS SELEC 1
CREATE PROCEDURE wrong6 @a int = 'x' AS SELECT @a
EXEC wrong6
SELECT 1; CREATE PROCEDURE wrong7 AS SELECT 1
-- Errors inside one, and what follows them.
CREATE PROCEDURE bad1 AS SELECT 'one'; SELECT 1/0; SELECT 'two'; INSERT INTO goods(name) VALUES ('bread'); SELECT 'three', @@ERROR
EXEC bad1; SELECT 'outside', @@ERROR
DECLARE @r int = 77; EXEC @r = bad1; SELECT @r
CREATE PROCEDURE bad2 AS SELECT 'one'; SELECT CAST('x' AS int); SELECT 'two'
EXEC bad2; SELECT 'outside'
CREATE PROCEDURE bad3 AS INSERT INTO goods(name) VALUES ('bread')
DECLARE @r int = 77; EXEC @r = bad3; SELECT @r, @@ERROR
CREATE PROCEDURE bad4 AS INSERT INTO goods(name) VALUES (NULL)
DECLARE @r int = 77; EXEC @r = bad4; SELECT @r
CREATE PROCEDURE bad5 AS SELECT 1/0
DECLARE @r int = 77; EXEC @r = bad5; SELECT @r
CREATE PROCEDURE bad6 AS SELECT 1/0; RETURN 5
DECLARE @r int = 77; EXEC @r = bad6; SELECT @r
CREATE PROCEDURE bad7 AS SELECT 1/0; SELECT 'well'
DECLARE @r int = 77; EXEC @r = bad7; SELECT @r
DECLARE @r int = 77; EXEC @r = NoSuch; SELECT @r
CREATE PROCEDURE none1 AS RETURN NULL
DECLARE @r int = 77; EXEC @r = none1; SELECT @r
-- Transactions across one.
CREATE PROCEDURE opens AS BEGIN TRAN; INSERT INTO goods(name) VALUES ('opened')
EXEC opens; SELECT @@TRANCOUNT
ROLLBACK; SELECT COUNT(*) FROM goods WHERE name = 'opened'
CREATE PROCEDURE closes AS COMMIT
BEGIN TRAN; EXEC closes; SELECT @@TRANCOUNT
CREATE PROCEDURE undoes AS ROLLBACK
BEGIN TRAN; INSERT INTO goods(name) VALUES ('undone'); EXEC undoes; SELECT @@TRANCOUNT, COUNT(*) FROM goods WHERE name = 'undone'
CREATE PROCEDURE both @name nvarchar(20) AS BEGIN TRANSACTION; INSERT INTO goods(name) VALUES (@name); IF @@ERROR <> 0 BEGIN ROLLBACK; RETURN 1 END; COMMIT; RETURN 0
DECLARE @r int; EXEC @r = both 'both'; SELECT @r; EXEC @r = both 'both'; SELECT @r, @@TRANCOUNT
-- Changed, and taken away.
ALTER PROCEDURE p1 AS SELECT 'changed'
EXEC p1
ALTER PROCEDURE no_such AS SELECT 1
CREATE OR ALTER PROCEDURE p1 @a int AS SELECT @a, 'again'
EXEC p1 1
CREATE OR ALTER PROCEDURE p_new AS SELECT 'new'
EXEC p_new
DROP PROCEDURE p1
EXEC p1 1
DROP PROCEDURE p1
DROP PROC IF EXISTS p1
DROP PROCEDURE p2, no_such, p3
EXEC p3
DROP TABLE p4
DROP PROCEDURE goods
IF OBJECT_ID('p4', 'P') IS NOT NULL DROP PROCEDURE p4
SELECT OBJECT_ID('p4'), OBJECT_ID('goods', 'P'), CASE WHEN OBJECT_ID('dbo.p5') IS NULL THEN 'no' ELSE 'yes' END
IF EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[dbo].[p5]') AND type in (N'P', N'PC')) DROP PROCEDURE [dbo].[p5]
IF EXISTS (SELECT name FROM sysobjects WHERE name = 'p6' AND type = 'P') DROP PROCEDURE p6
SELECT name FROM sys.procedures WHERE name LIKE 'p%' ORDER BY name
SELECT name, type, type_desc FROM sys.objects WHERE name = 'p7'
SELECT name, xtype, type FROM sysobjects WHERE name = 'p7'
SELECT ROUTINE_SCHEMA, ROUTINE_NAME, ROUTINE_TYPE FROM INFORMATION_SCHEMA.ROUTINES WHERE ROUTINE_NAME = 'p7'
BEGIN TRAN; EXEC sp_executesql N'CREATE PROCEDURE in_tran AS SELECT 1'; ROLLBACK; SELECT OBJECT_ID('in_tran')
-- Kinds of values given and taken.
CREATE PROCEDURE kinds @a decimal(5,2), @b datetime, @c nvarchar(max), @d bit, @e varbinary(4), @f uniqueidentifier = NULL, @g float = 1e2, @h date = '2024-02-29', @i char(3) = 'x', @j int = -5 AS SELECT @a, @b, @c, @d, @e, @f, @g, @h, @i + '|', @j
EXEC kinds 1.005, '2024-01-02T03:04:05', N'žluť', 1, 0x0102
EXEC kinds 1234.5, '2024-01-02', '', 0, 0x
EXEC kinds 1, 'x', '', 0, 0x
EXEC kinds @a = 1, @b = '20240102', @c = 'c', @d = 'true', @e = 0x010203040506, @f = '6F9619FF-8B86-D011-B42D-00C04FC964FF'
DECLARE @n nvarchar(10) = N'5'; EXEC kinds @n, '20240102', @n, @n, 0x01
-- Text run as it is given.
EXEC ('SELECT 1 AS a')
DECLARE @t varchar(50) = 'SELECT COUNT(*) FROM '; EXEC (@t + 'goods')
EXEC sp_executesql N'SELECT @a + 1 AS b', N'@a int', @a = 4
EXEC sp_executesql N'SELECT @a AS b, @c', N'@a int, @c varchar(3)', 4, 'long'
DECLARE @o int; EXEC sp_executesql N'SET @x = 5', N'@x int OUTPUT', @x = @o OUTPUT; SELECT @o
DECLARE @v int = 1; EXEC ('SELECT @v')
EXEC sp_executesql N'SELECT 1/0'; SELECT 'after'
-- Called by its name, as a client does.
CREATE PROCEDURE called @a int, @b nvarchar(20) = N'preset', @c int = NULL OUTPUT AS SELECT @a AS a, @b AS b; SET @c = @a * 2; INSERT INTO goods(name) VALUES (@b); RETURN 3
CALL called | @a Int 5 | @b NVarChar(20) five | @c Int out | @r return
CALL called | @a Int 6
CALL dbo.called | @a Int 7 | @b NVarChar(20) seven
CALL [dbo].[called] | @a Int 8 | @b NVarChar(20) eight
CALL called
CALL called | @a Int
CALL called | @a Int 9 | @z Int 1
CALL called | @a NVarChar(10) x
CALL called | @a NVarChar(10) 10 | @b NVarChar(20) ten | @r return
CALL called | @a Int 5 | @b NVarChar(20) five | @c Int out | @r return
CALL nowhere | @a Int 5
CALL called | a Int 11 | b NVarChar(20) eleven | c Int NULL out
CALL kinds | @a Decimal 1.5 | @b DateTime 2024-05-06 | @c NVarChar(10) text | @d Bit true | @e VarBinary(4) NULL
CALL bad1 | @r return
CALL bad2 | @r return
CALL later | @r return
CALL opens | @r return
SELECT @@TRANCOUNT
ROLLBACK
-- What goes on after an error, which its client hears of only by what it leaves.
CREATE TABLE seen (n int IDENTITY PRIMARY KEY, what varchar(40), r int)
CREATE TABLE one (id int CONSTRAINT pk_one PRIMARY KEY)
INSERT INTO one VALUES (1)
CREATE PROCEDURE takes @a int, @b int = 1 AS INSERT INTO seen VALUES ('ran', @a)
DECLARE @r int = 77; EXEC @r = takes; INSERT INTO seen VALUES ('after 201', @r)
DECLARE @r int = 77; EXEC @r = takes 1, 2, 3; INSERT INTO seen VALUES ('after 8144', @r)
DECLARE @r int = 77; EXEC @r = takes 1, @z = 3; INSERT INTO seen VALUES ('after 8145', @r)
DECLARE @r int = 77; EXEC @r = takes 'x'; INSERT INTO seen VALUES ('after 8114', @r)
DECLARE @r int = 77, @o int; EXEC @r = takes @o OUTPUT; INSERT INTO seen VALUES ('after 8162', @r)
DECLARE @r int = 77; EXEC @r = no_such; INSERT INTO seen VALUES ('after 2812', @r)
CREATE PROCEDURE dup AS INSERT INTO one VALUES (1)
DECLARE @r int = 77; EXEC @r = dup; INSERT INTO seen VALUES ('dup', @r)
CREATE PROCEDURE dup_then AS INSERT INTO one VALUES (1); INSERT INTO seen VALUES ('in', @@ERROR)
DECLARE @r int = 77; EXEC @r = dup_then; INSERT INTO seen VALUES ('dup then', @r)
CREATE PROCEDURE dup_div AS INSERT INTO one VALUES (1); DECLARE @x int; SET @x = 1/0; INSERT INTO seen VALUES ('in 2', @@ERROR); INSERT INTO one VALUES (1)
DECLARE @r int = 77; EXEC @r = dup_div; INSERT INTO seen VALUES ('dup div', @r)
CREATE PROCEDURE div_bare AS INSERT INTO one VALUES (1); RETURN
DECLARE @r int = 77; EXEC @r = div_bare; INSERT INTO seen VALUES ('bare return', @r)
CREATE PROCEDURE missing AS INSERT INTO seen VALUES ('missing 1', 0); SELECT * FROM not_here; INSERT INTO seen VALUES ('missing 2', 0)
DECLARE @r int = 77; EXEC @r = missing; INSERT INTO seen VALUES ('missing', @r); INSERT INTO seen VALUES ('its error', @@ERROR)
CREATE PROCEDURE nests AS DECLARE @r int = 77; EXEC @r = missing; INSERT INTO seen VALUES ('nests', @r); EXEC @r = no_such; INSERT INTO seen VALUES ('nests 2', @r)
EXEC nests; INSERT INTO seen VALUES ('after nests', @@ERROR)
CREATE PROCEDURE converts AS INSERT INTO seen VALUES ('converts 1', CAST('x' AS int)); INSERT INTO seen VALUES ('converts 2', 0)
EXEC converts; INSERT INTO seen VALUES ('after converts', 0)
CREATE PROCEDURE raises AS RAISERROR('raised', 16, 1); INSERT INTO seen VALUES ('raises', @@ERROR)
DECLARE @r int = 77; EXEC @r = raises; INSERT INTO seen VALUES ('after raises', @r)
CREATE PROCEDURE raises_last AS RAISERROR('raised', 14, 1)
DECLARE @r int = 77, @e int; EXEC @r = raises_last; SET @e = @@ERROR; INSERT INTO seen VALUES ('raises last', @r); INSERT INTO seen VALUES ('its error', @e)
CREATE PROCEDURE throws AS THROW 50001, 'thrown', 1
DECLARE @r int = 77; EXEC @r = throws; INSERT INTO seen VALUES ('after throws', @r)
CREATE PROCEDURE opens2 AS BEGIN TRAN
DECLARE @r int = 77, @e int; EXEC @r = opens2; SET @e = @@ERROR; ROLLBACK; INSERT INTO seen VALUES ('opens', @r); INSERT INTO seen VALUES ('its error', @e)
DECLARE @r int = 77; BEGIN TRY EXEC @r = opens2; INSERT INTO seen VALUES ('not reached', @r) END TRY BEGIN CATCH INSERT INTO seen VALUES ('caught', ERROR_NUMBER()); SET @r = @@TRANCOUNT END CATCH; IF @@TRANCOUNT > 0 ROLLBACK; INSERT INTO seen VALUES ('its depth', @r)
CREATE PROCEDURE itself AS EXEC itself
BEGIN TRY EXEC itself END TRY BEGIN CATCH INSERT INTO seen VALUES ('too deep', ERROR_NUMBER()) END CATCH
DECLARE @r int = 77; EXEC @r = sp_executesql N'SELECT 1/0'; INSERT INTO seen VALUES ('sp_executesql', @r)
DECLARE @r int = 77; EXEC @r = sp_executesql N'SELEC 1'; INSERT INTO seen VALUES ('not a statement', @r)
EXEC ('SELECT * FROM not_here'); INSERT INTO seen VALUES ('after a text', @@ERROR)
EXEC ('SET NOCOUNT ON'); INSERT INTO seen VALUES ('still counted', 0)
BEGIN TRY EXEC takes END TRY BEGIN CATCH INSERT INTO seen VALUES ('caught', ERROR_NUMBER()) END CATCH
BEGIN TRY EXEC takes 'x' END TRY BEGIN CATCH INSERT INTO seen VALUES ('caught', ERROR_NUMBER()) END CATCH
CREATE PROCEDURE out_err @o int OUTPUT AS SET @o = 5; INSERT INTO one VALUES (1)
DECLARE @o int = 1; EXEC out_err @o OUTPUT; INSERT INTO seen VALUES ('out after error', @o)
CREATE PROCEDURE out_gone @o int OUTPUT AS SET @o = 5; SELECT * FROM not_here
DECLARE @o int = 1; EXEC out_gone @o OUTPUT; INSERT INTO seen VALUES ('out of one ended', @o)
DECLARE @i int = 0; WHILE @i < 3 BEGIN DECLARE @k int; SET @k = ISNULL(@k, 0) + 1; SET @i = @i + 1; IF @i = 3 INSERT INTO seen VALUES ('declared in a loop', @k) END
DECLARE @i int = 0; WHILE @i < 3 BEGIN DECLARE @k int = 0; SET @k = @k + 1; SET @i = @i + 1; IF @i = 3 INSERT INTO seen VALUES ('set in a loop', @k) END
IF 1 = 0 BEGIN DECLARE @late int = 5 END; INSERT INTO seen VALUES ('not declared yet', @late)
SELECT n, what, r FROM seen ORDER BY n
CREATE PROCEDURE noted WITH RECOMPILE AS SELECT 1
CREATE PROCEDURE noted2 WITH EXECUTE AS OWNER AS SELECT 1
EXEC noted WITH RECOMPILE
CREATE PROCEDURE ends AS BEGIN SELECT 1 END;
EXEC ends;
CREATE PROCEDURE [with space] AS SELECT 'space'
EXEC [with space]
EXEC "with space"
CREATE PROCEDURE empty_text @a varchar(10) = '' AS SELECT @a, LEN(@a)
EXEC empty_text
EXEC empty_text bread
CREATE PROCEDURE sys_like @p varchar(10) = NULL AS SELECT * FROM one WHERE id = COALESCE(@p, id)
EXEC sys_like
CREATE PROCEDURE uses_top @n int AS SELECT TOP (@n) name FROM goods ORDER BY id
EXEC uses_top 2
CREATE PROCEDURE searches @t nvarchar(20) AS SELECT name FROM goods WHERE name LIKE '%' + @t + '%' ORDER BY name
EXEC searches 'il'
CREATE PROCEDURE edits @id int, @name nvarchar(20) AS BEGIN UPDATE goods SET name = @name WHERE id = @id; SELECT @@ROWCOUNT AS changed END
EXEC edits 1, 'loaf'
EXEC edits -1, 'loaf'
EXEC sp_executesql N'SELECT 1', N'@a int'
EXEC sp_executesql N'SELECT @a', N'@a int', @b = 1
EXEC sp_executesql 'SELECT 1'
EXEC sp_executesql N'SELECT @a', N'@a int = 3'
-- What comes back, where the client's types are others.
CREATE PROCEDURE gives @a int OUTPUT, @b varchar(20) OUTPUT, @c decimal(9,3) OUTPUT, @d datetime OUTPUT AS SELECT @a = 5, @b = 'five', @c = 5.125, @d = '2024-05-06'
CALL gives | @a Int out | @b VarChar(20) out | @c Decimal out | @d DateTime out
CALL gives | @a VarChar(10) out | @b NVarChar(3) out | @c Float out | @d VarChar(30) out
CALL gives | @a BigInt out | @b VarChar(50) out | @c Money out | @d DateTime2 out
CREATE PROCEDURE says AS PRINT 'said'; RAISERROR('low', 10, 1); SELECT 1
CALL says | @r return
EXEC says
CREATE PROCEDURE ends_early AS SELECT 1; RETURN; SELECT 2
CALL ends_early | @r return
CALL dup | @r return
CALL throws | @r return
CALL takes | @a Int 1 | @r return
CALL takes | @r return
CALL no_such | @r return
-- One that isn't there is said once.
DROP PROCEDURE nowhere_at_all
CREATE TABLE after_that (id int)
DROP TABLE after_that; SELECT 'on'
-- What @@IDENTITY is after a statement whose trigger wrote rows of its own.
CREATE TABLE mains (id int IDENTITY PRIMARY KEY, v int); CREATE TABLE plains (v int); CREATE TABLE numbereds (id int IDENTITY(100,1), v int)
INSERT INTO mains (v) VALUES (1); SELECT SCOPE_IDENTITY() s, @@IDENTITY i
INSERT INTO plains VALUES (1); SELECT SCOPE_IDENTITY() s, @@IDENTITY i
INSERT INTO mains (v) SELECT 1 WHERE 1 = 0; SELECT SCOPE_IDENTITY() s, @@IDENTITY i
INSERT INTO mains (v) VALUES (1); INSERT INTO mains (v) SELECT 1 WHERE 1 = 0; SELECT SCOPE_IDENTITY() s, @@IDENTITY i
UPDATE mains SET v = 2; SELECT SCOPE_IDENTITY() s, @@IDENTITY i
CREATE TRIGGER mains1 ON mains AFTER INSERT AS INSERT INTO plains SELECT v FROM inserted
INSERT INTO mains (v) VALUES (5); SELECT SCOPE_IDENTITY() s, @@IDENTITY i
INSERT INTO mains (v) VALUES (5), (6); SELECT SCOPE_IDENTITY() s, @@IDENTITY i
ALTER TRIGGER mains1 ON mains AFTER INSERT AS INSERT INTO numbereds SELECT v FROM inserted
INSERT INTO mains (v) VALUES (5); SELECT SCOPE_IDENTITY() s, @@IDENTITY i
ALTER TRIGGER mains1 ON mains AFTER INSERT AS INSERT INTO numbereds SELECT v FROM inserted; INSERT INTO plains SELECT v FROM inserted
INSERT INTO mains (v) VALUES (5); SELECT SCOPE_IDENTITY() s, @@IDENTITY i
ALTER TRIGGER mains1 ON mains AFTER INSERT AS INSERT INTO plains SELECT v FROM inserted; INSERT INTO numbereds SELECT v FROM inserted
INSERT INTO mains (v) VALUES (5); SELECT SCOPE_IDENTITY() s, @@IDENTITY i
ALTER TRIGGER mains1 ON mains AFTER INSERT AS INSERT INTO numbereds SELECT v FROM inserted WHERE 1 = 0
INSERT INTO mains (v) VALUES (5); SELECT SCOPE_IDENTITY() s, @@IDENTITY i
ALTER TRIGGER mains1 ON mains AFTER INSERT AS INSERT INTO plains SELECT v FROM inserted; SELECT @@IDENTITY i, SCOPE_IDENTITY() s
INSERT INTO mains (v) VALUES (5); SELECT SCOPE_IDENTITY() s, @@IDENTITY i
CREATE PROCEDURE puts AS INSERT INTO plains VALUES (1)
DROP TRIGGER mains1
INSERT INTO mains (v) VALUES (5); EXEC puts; SELECT SCOPE_IDENTITY() s, @@IDENTITY i
ALTER PROCEDURE puts AS INSERT INTO numbereds (v) VALUES (1)
INSERT INTO mains (v) VALUES (5); EXEC puts; SELECT SCOPE_IDENTITY() s, @@IDENTITY i
DECLARE @t TABLE (v int); INSERT INTO mains (v) VALUES (5); INSERT INTO @t VALUES (1); SELECT SCOPE_IDENTITY() s, @@IDENTITY i
INSERT INTO plains VALUES (1); BEGIN TRY INSERT INTO mains (id) VALUES (1) END TRY BEGIN CATCH END CATCH; SELECT SCOPE_IDENTITY() s, @@IDENTITY i
CREATE TRIGGER plains2 ON plains AFTER INSERT AS SELECT 1 a
INSERT INTO mains (v) VALUES (5); INSERT INTO plains VALUES (3); SELECT SCOPE_IDENTITY() s, @@IDENTITY i
MERGE mains USING (VALUES (77)) s(v) ON mains.v = s.v WHEN NOT MATCHED THEN INSERT (v) VALUES (s.v); SELECT SCOPE_IDENTITY() s, @@IDENTITY i
MERGE mains USING (VALUES (77)) s(v) ON mains.v = s.v WHEN MATCHED THEN UPDATE SET v = 78; SELECT SCOPE_IDENTITY() s, @@IDENTITY i
