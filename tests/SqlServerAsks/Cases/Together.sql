-- Several commands in one message, as a data adapter and SqlBatch send them: each answered by itself, whatever came of the one before it, but for what ends a batch.
CREATE TABLE sent (id int IDENTITY PRIMARY KEY, n int UNIQUE, t nvarchar(20))
TOGETHER INSERT INTO sent (n, t) VALUES (@n, @t) | @n Int 1 | @t NVarChar(20) a || INSERT INTO sent (n, t) VALUES (@n, @t) | @n Int 2 | @t NVarChar(20) b || UPDATE sent SET t = @t WHERE n < @n | @n Int 9 | @t NVarChar(20) c
SELECT * FROM sent
TOGETHER INSERT INTO sent (n) VALUES (3); SELECT SCOPE_IDENTITY() || SELECT * FROM sent WHERE n = @n | @n Int 3 || DELETE FROM sent WHERE n = @n | @n Int 3
TOGETHER INSERT INTO sent (n) VALUES (@n) | @n Int 4 || INSERT INTO sent (n) VALUES (@n) | @n Int 1 || INSERT INTO sent (n) VALUES (@n) | @n Int 5
SELECT n FROM sent ORDER BY n
TOGETHER INSERT INTO sent (n) VALUES (@n) | @n Int 6 || SELECT CAST('x' AS int) || INSERT INTO sent (n) VALUES (@n) | @n Int 7
SELECT n FROM sent ORDER BY n
TOGETHER INSERT INTO sent (n) VALUES (@n) | @n Int 8 || SELECT nope FROM sent || INSERT INTO sent (n) VALUES (@n) | @n Int 9
SELECT n FROM sent ORDER BY n
TOGETHER INSERT INTO sent (n) VALUES (@n) | @n Int 10 || SELEC || INSERT INTO sent (n) VALUES (@n) | @n Int 11
SELECT n FROM sent ORDER BY n
BEGIN TRAN; INSERT INTO sent (n) VALUES (20)
TOGETHER INSERT INTO sent (n) VALUES (21) || SELECT CAST('x' AS int) || SELECT @@TRANCOUNT || INSERT INTO sent (n) VALUES (22)
SELECT @@TRANCOUNT; IF @@TRANCOUNT > 0 ROLLBACK
SELECT n FROM sent ORDER BY n
SET XACT_ABORT ON
TOGETHER INSERT INTO sent (n) VALUES (31) || INSERT INTO sent (n) VALUES (1) || INSERT INTO sent (n) VALUES (32)
SELECT n FROM sent ORDER BY n
TOGETHER BEGIN TRAN || INSERT INTO sent (n) VALUES (41) || INSERT INTO sent (n) VALUES (1) || INSERT INTO sent (n) VALUES (42) || SELECT @@TRANCOUNT
SELECT @@TRANCOUNT; IF @@TRANCOUNT > 0 ROLLBACK
SET XACT_ABORT OFF
SELECT n FROM sent ORDER BY n
CREATE PROCEDURE adds @n int, @id int OUTPUT AS INSERT INTO sent (n) VALUES (@n); SET @id = SCOPE_IDENTITY(); SELECT @id AS made; RETURN 7
TOGETHER CALL adds | @n Int 51 | @id Int out | @r return || CALL adds | @n Int 52 | @id Int out | @r return
TOGETHER CALL adds | @n Int 51 | @id Int out | @r return || CALL adds | @n Int 53 | @id Int out | @r return
TOGETHER SET NOCOUNT ON; INSERT INTO sent (n) VALUES (61) || INSERT INTO sent (n) VALUES (62) || SELECT @@ROWCOUNT, @@ERROR
TOGETHER DECLARE @a int = 5; SELECT @a || SELECT @a
TOGETHER PRINT 'one' || RAISERROR('two', 16, 1) || PRINT 'three'
TOGETHER SELECT 1
TOGETHER SELECT 1 || SELECT 2
-- What a command with parameters sets is over with it, and what it leaves open is told.
DELETE FROM sent
TOGETHER SET NOCOUNT ON; INSERT INTO sent (n) VALUES (@n) | @n Int 1
INSERT INTO sent (n) VALUES (2)
TOGETHER SET XACT_ABORT ON; SELECT @n | @n Int 1
BEGIN TRAN; INSERT INTO sent (n) VALUES (1); SELECT @@TRANCOUNT; ROLLBACK
TOGETHER SET IDENTITY_INSERT sent ON; INSERT INTO sent (id, n) VALUES (@n, @n) | @n Int 100
INSERT INTO sent (id, n) VALUES (200, 200)
INSERT INTO sent (n) VALUES (201)
SET IDENTITY_INSERT sent OFF
TOGETHER EXEC sp_executesql N'SET IDENTITY_INSERT sent ON' || INSERT INTO sent (id, n) VALUES (@n, @n) | @n Int 300
SET IDENTITY_INSERT sent OFF
CREATE PROCEDURE onn AS SET IDENTITY_INSERT sent ON
EXEC onn; INSERT INTO sent (id, n) VALUES (400, 400)
SET IDENTITY_INSERT sent OFF
TOGETHER BEGIN TRAN; SELECT @n | @n Int 1
SELECT @@TRANCOUNT; IF @@TRANCOUNT > 0 ROLLBACK
TOGETHER BEGIN TRAN; SELECT CAST('x' AS int), @n | @n Int 1
SELECT @@TRANCOUNT; IF @@TRANCOUNT > 0 ROLLBACK
BEGIN TRAN
TOGETHER COMMIT; SELECT @n | @n Int 1
SELECT @@TRANCOUNT; IF @@TRANCOUNT > 0 ROLLBACK
TOGETHER BEGIN TRAN; SELECT @n; COMMIT | @n Int 1
TOGETHER RETURN; SELECT @n | @n Int 1
TOGETHER DECLARE @t TABLE (id int IDENTITY, v int); INSERT INTO @t (v) VALUES (@n); SELECT * FROM @t | @n Int 1
TOGETHER SELECT @@ROWCOUNT, @n | @n Int 1
TOGETHER SELECT @@ROWCOUNT r, @@ERROR e, @n n | @n Int 1
TOGETHER SELECT SCOPE_IDENTITY() s, @@IDENTITY i, @n n | @n Int 1
TOGETHER INSERT INTO sent (n) VALUES (@n); SELECT SCOPE_IDENTITY() s, @@IDENTITY i | @n Int 500
SELECT SCOPE_IDENTITY() s, @@IDENTITY i
TOGETHER SELECT @n = @n + 1, @t = N'longer than that' | @n Int 5 out | @t NVarChar(6) x out
TOGETHER SET @d = 1.23456 | @d Decimal 0 out
TOGETHER SELECT @n + 1 | @n Int NULL
TOGETHER UPDATE sent SET t = @t WHERE n = 1 | @t NVarChar(50) aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa
TOGETHER THROW 50001, 'mine', 1 || SELECT 1
TOGETHER BEGIN TRAN; SELECT @n; EXEC('SELECT * FROM nothere') | @n Int 1
SELECT @@TRANCOUNT; IF @@TRANCOUNT > 0 ROLLBACK
TOGETHER BEGIN TRAN; SELECT @n; SELECT * FROM nothere | @n Int 1
SELECT @@TRANCOUNT; IF @@TRANCOUNT > 0 ROLLBACK
TOGETHER BEGIN TRAN; SELECT @n; INSERT INTO sent (n) VALUES (1) | @n Int 1
SELECT @@TRANCOUNT; IF @@TRANCOUNT > 0 ROLLBACK
SELECT * FROM nothere
SELECT @@ROWCOUNT
SELECT 5 UNION SELECT 6
SELECT nope
SELECT @@ROWCOUNT r, @@ERROR e
SELECT 1/0
SELECT @@ROWCOUNT r, @@ERROR e
-- Parameters of every kind beside columns of every kind.
CREATE TABLE kinds (id int IDENTITY PRIMARY KEY, v varchar(10), n nvarchar(10), c char(5), d datetime, d2 datetime2(3), da date, t time(0), m money, dc decimal(9,2), f float, r real, b varbinary(4), g uniqueidentifier, bt bit, s smallint)
TOGETHER INSERT INTO kinds (v, n, c, d, d2, da, t, m, dc, f, r, b, bt, s) VALUES (@v, @v, @v, @d, @d, @d, @d, @m, @m, @f, @f, 0x0102, @bt, @s) | @v NVarChar(10) Čau | @d DateTime 2024-02-29T23:59:59.997 | @m Decimal 12.345 | @f Float 0.1 | @bt Bit true | @s Int 5
SELECT * FROM kinds
TOGETHER SELECT id FROM kinds WHERE v = @v AND n = @v AND c = @v | @v NVarChar(10) čau
TOGETHER SELECT id FROM kinds WHERE c = @v | @v VarChar(10) Cau
TOGETHER SELECT id FROM kinds WHERE d = @d | @d DateTime 2024-02-29T23:59:59.997
TOGETHER SELECT id FROM kinds WHERE d = @d | @d DateTime2 2024-02-29T23:59:59.997
TOGETHER SELECT id FROM kinds WHERE d >= @d | @d DateTime2 2024-02-29T23:59:59.997
TOGETHER SELECT id FROM kinds WHERE d2 = @d | @d DateTime 2024-02-29T23:59:59.997
TOGETHER SELECT id FROM kinds WHERE da = @d | @d DateTime 2024-02-29
TOGETHER SELECT id FROM kinds WHERE d = @d | @d Date 2024-02-29
TOGETHER SELECT id FROM kinds WHERE m = @m | @m Decimal 12.345
TOGETHER SELECT id FROM kinds WHERE dc = @m | @m Decimal 12.345
TOGETHER SELECT id FROM kinds WHERE f = @m | @m Decimal 0.1
TOGETHER SELECT id FROM kinds WHERE r = @m | @m Float 0.1
TOGETHER SELECT id FROM kinds WHERE r = @m | @m Real 0.1
TOGETHER SELECT id FROM kinds WHERE id = @v | @v NVarChar(10) 1
TOGETHER SELECT id FROM kinds WHERE id = @v | @v NVarChar(10) x
TOGETHER SELECT id FROM kinds WHERE v = @i | @i Int 1
TOGETHER SELECT @m * 2 a, @m / 3 b, @f * @m c | @m Decimal 12.345 | @f Float 0.1
TOGETHER SELECT @a + @b a, @a + 1 b, @b + N'x' c | @a Int 1 | @b NVarChar(5) 2
TOGETHER SELECT TOP (@n) id FROM kinds ORDER BY id | @n Int 1
TOGETHER SELECT id FROM kinds ORDER BY id OFFSET @o ROWS FETCH NEXT @n ROWS ONLY | @o Int 0 | @n Int 5
TOGETHER SELECT id FROM kinds WHERE (@v IS NULL OR v = @v) | @v NVarChar(10) NULL
TOGETHER INSERT INTO kinds (d) VALUES (@d) | @d DateTime2 2024-12-31T23:59:59.9999999
TOGETHER INSERT INTO kinds (d2) VALUES (@d) | @d DateTime2 2024-12-31T23:59:59.9996
TOGETHER INSERT INTO kinds (v) VALUES (@v) | @v NVarChar(20) 12345678901
TOGETHER INSERT INTO kinds (c) VALUES (@v) | @v NVarChar(20) 123456
TOGETHER INSERT INTO kinds (dc) VALUES (@v) | @v Float 1234567.005
TOGETHER INSERT INTO kinds (dc) VALUES (@v) | @v Float 12345678.5
TOGETHER INSERT INTO kinds (m) VALUES (@v) | @v Float 1.23455
TOGETHER INSERT INTO kinds (s) VALUES (@v) | @v Int 40000
TOGETHER INSERT INTO kinds (s) VALUES (@v) | @v Float 3.7
TOGETHER INSERT INTO kinds (bt) VALUES (@v) | @v Int 7
TOGETHER INSERT INTO kinds (bt) VALUES (@v) | @v NVarChar(5) True
TOGETHER INSERT INTO kinds (b) VALUES (@v) | @v NVarChar(5) ab
TOGETHER INSERT INTO kinds (g) VALUES (@v) | @v NVarChar(50) 6f9619ff-8b86-d011-b42d-00c04fc964ff
TOGETHER INSERT INTO kinds (g) VALUES (@v) | @v UniqueIdentifier 6f9619ff-8b86-d011-b42d-00c04fc964ff
TOGETHER INSERT INTO kinds (t) VALUES (@v) | @v Time 23:59:59.6
TOGETHER INSERT INTO kinds (da) VALUES (@v) | @v NVarChar(30) 2024-02-30
TOGETHER INSERT INTO kinds (d) VALUES (@v) | @v NVarChar(30) 2024-02-29~12:30
TOGETHER INSERT INTO kinds (r, f) VALUES (@v, @v) | @v Real 3.14159
TOGETHER INSERT INTO kinds (v, n) VALUES (@v, @v) | @v VarChar(20) a~~
SELECT * FROM kinds WHERE id > 1 ORDER BY id
TOGETHER SELECT @v a, LEN(@v) b, DATALENGTH(@v) c | @v Char(5) ab
TOGETHER SELECT @v a, LEN(@v) b, DATALENGTH(@v) c | @v NChar(5) ab
TOGETHER SELECT @v a | @v SmallMoney 1.23456
TOGETHER SELECT @v a | @v SmallDateTime 2024-01-01T12:30:31
TOGETHER SELECT @v a, DATEADD(day, 1, @v) b | @v Date 2024-02-28
CREATE TABLE asked (id int, d2 datetime2(3), d0 datetime2(0), t0 time(0)); INSERT INTO asked VALUES (1, '2024-02-29 23:59:59.997', '2024-02-29 23:59:59', '23:59:59')
TOGETHER SELECT 1 a FROM asked WHERE d0 = @d | @d DateTime 2024-02-29T23:59:59.400
TOGETHER SELECT 1 a FROM asked WHERE d0 = @d | @d DateTime 2024-02-29T23:59:59
TOGETHER SELECT 1 a FROM asked WHERE d2 >= @d | @d DateTime 2024-02-29T23:59:59.997
TOGETHER SELECT 1 a FROM asked WHERE t0 = @d | @d Time 23:59:59.4
TOGETHER SELECT @v + 'x' a, CASE WHEN 'ab' LIKE @v THEN 1 ELSE 0 END b, CASE WHEN 'ab' = @v THEN 1 ELSE 0 END c, CASE WHEN 'abc' LIKE @v + '%' THEN 1 ELSE 0 END e | @v Char(5) ab
TOGETHER SELECT @v a, DATALENGTH(@v) b | @v Binary(4) 0102
TOGETHER SELECT @v a, DATALENGTH(@v) b | @v Char ab
TOGETHER SELECT @v = 'x' | @v Char(5) ab out
TOGETHER SELECT @v = N'x' | @v NChar(5) out
CREATE PROCEDURE pc @v char(5), @w varchar(5) OUTPUT AS SELECT @v + '|' a; SET @w = @v
CALL pc | @v Char(3) ab | @w VarChar(5) out
CALL pc | @v VarChar(3) ab | @w Char(5) zz out
TOGETHER SELECT 1 a, @v b WHERE '' = @v | @v NVarChar(5) ~
