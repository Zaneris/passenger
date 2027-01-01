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
