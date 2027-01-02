CREATE TABLE goods (id int IDENTITY PRIMARY KEY, code varchar(20), kind nvarchar(30), price decimal(10,2), stock int, added date)
CREATE TABLE sales (id int IDENTITY PRIMARY KEY, buyer int, code varchar(20), qty int, total decimal(12,2), at datetime)
INSERT INTO goods(code,kind,price,stock,added) VALUES ('A1',N'food',1.50,10,'2024-01-01'),('B2',N'Food',2.25,0,'2024-02-01'),('C3',N'tools',99.99,5,'2024-03-01'),('D4',NULL,NULL,NULL,NULL)
INSERT INTO sales(buyer,code,qty,total,at) VALUES (1,'a1',2,3.00,'2024-05-06T10:00:00'),(1,'C3',1,99.99,'2024-05-06T23:59:59.997'),(2,'A1',5,7.50,'2024-05-07'),(3,'none',1,1,'2024-05-08')
SELECT * FROM goods
SELECT * FROM goods WHERE kind = 'FOOD' AND stock > 0
SELECT SUM(total) FROM sales WHERE CAST(at AS DATE) = '2024-05-06'
SELECT SUM(total) FROM sales WHERE CONVERT(DATE,at)=DATEADD(day,DATEDIFF(day,0,CAST('2024-05-07T12:00' AS datetime)),-1)
SELECT SUM(total) FROM sales WHERE at >= '2024-05-06' AND at <= '2024-05-07'
SELECT MAX(buyer) FROM sales WHERE buyer > 100
SELECT COUNT(id) FROM goods WHERE added BETWEEN '2024-01-01' AND '2024-02-01'
SELECT g.code, s.qty, s.total FROM goods g INNER JOIN sales s ON g.code = s.code ORDER BY s.id
SELECT g.code, s.qty FROM goods g LEFT JOIN sales s ON g.code = s.code ORDER BY g.id, s.id
SELECT s.code, g.price FROM goods g RIGHT OUTER JOIN sales s ON g.code = s.code ORDER BY s.id
SELECT g.code, s.code FROM goods g FULL JOIN sales s ON g.code = s.code ORDER BY g.id, s.id
SELECT COUNT(*) FROM goods, sales
SELECT COUNT(*) FROM goods CROSS JOIN sales
SELECT kind, COUNT(*) AS n, SUM(stock) total, AVG(price) FROM goods GROUP BY kind ORDER BY n DESC, kind
SELECT kind FROM goods GROUP BY kind HAVING COUNT(*) > 1
SELECT kind, code FROM goods GROUP BY kind
SELECT kind, COUNT(*) FROM goods
SELECT DISTINCT kind FROM goods ORDER BY kind
SELECT TOP 2 code FROM goods ORDER BY price DESC
SELECT TOP (1) code, price*2 AS twice FROM goods ORDER BY twice
SELECT TOP 0 code FROM goods
SELECT code FROM goods ORDER BY added DESC, id
SELECT code, price FROM goods ORDER BY 2 DESC
SELECT code FROM goods WHERE price IS NULL OR stock IS NOT NULL AND stock = 0
SELECT code FROM goods WHERE code IN ('a1','B2') ORDER BY id
SELECT code FROM goods WHERE code IN (SELECT code FROM sales) ORDER BY id
SELECT code FROM goods WHERE code NOT IN (SELECT code FROM sales WHERE code IS NOT NULL) ORDER BY id
SELECT code FROM goods g WHERE EXISTS (SELECT 1 FROM sales s WHERE s.code = g.code AND qty > 2)
SELECT code, (SELECT SUM(qty) FROM sales s WHERE s.code = g.code) AS sold FROM goods g ORDER BY id
SELECT id FROM goods WHERE id = (SELECT id FROM goods)
INSERT INTO sales(buyer,code,qty,at) VALUES ((SELECT id FROM goods WHERE code='B2'),(SELECT code FROM goods WHERE id=99),'7',NULL); SELECT buyer, code, qty, total, at FROM sales WHERE id = SCOPE_IDENTITY()
SELECT UPPER(code) FROM goods UNION SELECT UPPER(code) FROM sales ORDER BY 1
SELECT code FROM goods UNION ALL SELECT kind FROM goods
SELECT id, 'x' FROM goods UNION SELECT 1.5, N'y' ORDER BY id
SELECT id FROM goods INTERSECT SELECT buyer FROM sales
SELECT id FROM goods EXCEPT SELECT buyer FROM sales
SELECT id, code FROM goods ORDER BY id OFFSET 1 ROWS FETCH NEXT 2 ROWS ONLY
SELECT t.kind, t.n FROM (SELECT kind, COUNT(*) n FROM goods GROUP BY kind) t WHERE t.n > 1
SELECT id, id FROM goods WHERE id = 1
SELECT g.id, s.id FROM goods g JOIN sales s ON g.id = s.id WHERE id = 1
SELECT goods.id, dbo.goods.code FROM dbo.goods WHERE goods.id = 1
SELECT x.* FROM goods x WHERE x.id = 1
SELECT y.id FROM goods x
SELECT code + ' ' + kind AS both, price * stock AS worth, stock + 1, price + 1, id * 1.5 FROM goods
SELECT code FROM goods WHERE price * stock > 10 ORDER BY code
SELECT code FROM goods WHERE price = '1.50'
SELECT code FROM goods WHERE price = '1,50'
SELECT code FROM goods WHERE stock = '10'
SELECT code FROM goods WHERE stock = ''
SELECT code FROM goods WHERE stock = 'ten'
SELECT code FROM goods WHERE added = '2024-01-01T00:00:00'
SELECT YEAR(at), MONTH(at), SUM(total) FROM sales GROUP BY YEAR(at), MONTH(at)
SELECT COUNT(DISTINCT buyer), COUNT(DISTINCT code) FROM sales
SELECT CASE WHEN stock > 5 THEN 'many' WHEN stock > 0 THEN 'few' ELSE 'none' END AS level, code FROM goods ORDER BY id
SELECT MIN(added), MAX(added) FROM goods
SELECT ISNULL(SUM(price),0), ISNULL(kind,'-') FROM goods GROUP BY kind ORDER BY 2
SELECT code FROM goods WHERE kind LIKE '%OO%' ORDER BY code DESC
SELECT * FROM goods WHERE 1 = 2
SELECT s.*, g.kind FROM sales s, goods g WHERE s.code = g.code AND g.price > 50
DELETE FROM sales WHERE code IN (SELECT code FROM goods WHERE kind = N'tools'); SELECT COUNT(*) FROM sales
UPDATE goods SET price = price * 1.1, stock = stock - 1 WHERE kind = 'food'; SELECT price, stock FROM goods ORDER BY id
UPDATE goods SET kind = (SELECT MAX(code) FROM sales) WHERE id = 4; SELECT kind FROM goods WHERE id = 4
SELECT ROW_NUMBER() OVER (ORDER BY price DESC) FROM goods
SELECT * FROM goods WITH (NOLOCK) WHERE id = 1
WITH c AS (SELECT kind FROM goods) SELECT COUNT(*) FROM c
EXEC sp_helpsort
MERGE goods USING sales ON goods.id = sales.id WHEN MATCHED THEN DELETE;
-- Whether a value that is worked out may be NULL, as an app's columns have it by their names.
CREATE TABLE sure (i int NOT NULL, v varchar(5) NOT NULL, n nvarchar(5) NULL, d datetime NOT NULL, f float NOT NULL, m decimal(5,2) NOT NULL); INSERT INTO sure VALUES (1,'a',NULL,'2024-05-06',1.5,2.5)
SELECT CAST(i AS varchar(9)) AS a, 'x' + v AS b, v + 'x' AS c, CAST(i AS bigint) AS d, i + 1 AS e, f + 1 AS f, m + 1 AS g, ISNULL(n, 'x') AS h, ISNULL(n, v) AS i, COALESCE(n, 'x') AS j, COALESCE(n, v) AS k FROM sure
SELECT ISNULL(n, 'x' + CAST(i AS varchar)) AS a, ISNULL(n, CAST(i AS varchar)) AS b, CAST(v AS varchar(9)) AS c, CAST(v AS nvarchar(9)) AS d, UPPER(v) AS e, LEN(v) AS f, YEAR(d) AS g, CAST(d AS date) AS h, CONVERT(varchar(10), d, 104) AS i, -i AS j, ISNULL(i, 0) AS k, 5 AS l, -f AS m, -m AS n FROM sure
SELECT CASE WHEN i = 1 THEN 'x' ELSE 'y' END AS a, CASE WHEN i = 1 THEN 'x' END AS b, CASE WHEN i = 1 THEN v ELSE 'y' END AS c, CAST(m AS int) AS d, CAST(i AS decimal(9,2)) AS e, CAST(f AS decimal(9,2)) AS f, COUNT(*) AS g, SUM(i) AS h, MAX(v) AS i FROM sure GROUP BY i, v, m, f
-- Grouped by what is worked out, with words and numbers of its own.
SELECT v + ' ' + 'x' AS a, COUNT(*) AS n FROM sure GROUP BY v + ' ' + 'x'; SELECT i * 2 + 1 AS a FROM sure GROUP BY i * 2 + 1 HAVING i * 2 + 1 > 2 ORDER BY i * 2 + 1; SELECT DATEPART(month, d), ISNULL(n, 'none') FROM sure GROUP BY DATEPART(month, d), ISNULL(n, 'none')
SELECT v + ' ' + 'x' FROM sure GROUP BY v + ' ' + 'y'
SELECT ROUND(m, 1), SUM(i) FROM sure GROUP BY ROUND(m, 1); SELECT CASE WHEN i > 0 THEN 'some' ELSE 'none' END, COUNT(*) FROM sure GROUP BY CASE WHEN i > 0 THEN 'some' ELSE 'none' END
-- Grouped by what a variable of any type is part of, and a text whose end is left out.
CREATE TABLE heaps (v float, u uniqueidentifier, b varbinary(4), m money); INSERT INTO heaps VALUES (1, '00000000-0000-0000-0000-000000000001', 0x01, 1), (1.5, '00000000-0000-0000-0000-000000000001', 0x01, 1), (2.5, '00000000-0000-0000-0000-000000000002', 0x02, 2)
DECLARE @u uniqueidentifier = '00000000-0000-0000-0000-000000000001'; SELECT CASE WHEN u = @u THEN 1 ELSE 0 END f, COUNT(*) n FROM heaps GROUP BY CASE WHEN u = @u THEN 1 ELSE 0 END ORDER BY f
DECLARE @b varbinary(4) = 0x01; SELECT CASE WHEN b = @b THEN 1 ELSE 0 END f, COUNT(*) n FROM heaps GROUP BY CASE WHEN b = @b THEN 1 ELSE 0 END ORDER BY f
SELECT FLOOR(v / 1e0) f, COUNT(*) n FROM heaps GROUP BY FLOOR(v / 1e0) ORDER BY FLOOR(v / 1e0)
SELECT ROUND(m / 2.50, 1) f, COUNT(*) n FROM heaps GROUP BY ROUND(m / 2.50, 1) ORDER BY 1
DECLARE @d decimal(38,4) = 2; SELECT m / @d f, COUNT(*) n FROM heaps GROUP BY m / @d HAVING m / @d > 0 ORDER BY m / @d
DECLARE @x int; SELECT ISNULL(v, @x) f, COUNT(*) n FROM heaps GROUP BY ISNULL(v, @x) ORDER BY 1
CREATE TABLE stuffs (a varchar(10), n nvarchar(10), b varchar(20), m varchar(max)); INSERT INTO stuffs VALUES ('abc', N'def', NULL, 'xyz')
DECLARE @x varchar(10) = '', @y varchar(10); SELECT ISNULL(b, @y) c, COUNT(*) n FROM stuffs GROUP BY ISNULL(b, @y) HAVING ISNULL(b, @y) IS NULL
SELECT a + NULL c, NULL + n d, COUNT(*) e FROM stuffs GROUP BY a + NULL, NULL + n
DECLARE @w float = 1; SELECT FLOOR(v / @w) f, COUNT(*) n FROM heaps GROUP BY FLOOR(v / @w) ORDER BY f
SELECT STUFF('abc', 2, 2147483647, 'x') a, STUFF('abc', 1, 2147483647, 'x') b, STUFF('abc', 3, 1, NULL) c, STUFF('abc', 4, 1, 'x') d, STUFF('abc', 0, 1, 'x') e, STUFF('abc', 1, -1, 'x') f, STUFF('abc', 1, 0, 'x') g, STUFF(N'abc', 2, 1, NULL) h
SELECT SUBSTRING('abc', 2147483647, 2147483647) a, SUBSTRING('abc', -2147483647, 2147483647) b, LEFT('abc', 2147483647) c, REPLICATE('ab', 2147483647) d
SELECT STUFF(a, 2, 1, 'x') a, STUFF(n, 2, 1, 'xy') b, STUFF(a, 2, 1, b) c, STUFF(b, 1, 1, 'x') d, STUFF(m, 1, 1, 'x') e, STUFF(a, 1, 1, m) f FROM stuffs
DECLARE @s int = 2; SELECT STUFF(a, @s, @s, 'x') a, STUFF('abc', @s, 2147483647, 'x') b, LEN(STUFF(a, 1, 1, REPLICATE(m, 5000))) c FROM stuffs
SELECT LEN(REPLICATE(CAST('x' AS varchar(max)), 20000)) a, LEN(REPLICATE(CAST(N'x' AS nvarchar(max)), 20000)) b, LEN(REPLICATE('x', 20000)) c, LEN(REPLICATE(N'xy', 20000)) d, REPLICATE(CAST('' AS varchar(max)), 5) e
-- Sums over what asks by itself, and first rows that are no number of rows.
CREATE TABLE sums (id int, v int); INSERT INTO sums VALUES (1, 5), (1, 6), (2, NULL)
SELECT SUM(CASE WHEN id IN (SELECT 1) THEN v END) FROM sums
SELECT SUM(COUNT(*)) FROM sums GROUP BY id
SELECT MAX((SELECT 1)) FROM sums
SELECT (SELECT SUM(v) FROM sums) a, (SELECT MAX(s) FROM (SELECT SUM(v) s FROM sums GROUP BY id) x) b
SELECT id, SUM(v) s FROM sums GROUP BY id HAVING SUM(v) > (SELECT MIN(v) FROM sums)
SELECT COUNT(*) OVER () n, SUM(v) s FROM sums GROUP BY id ORDER BY s
CREATE TABLE rows_of (v int NOT NULL PRIMARY KEY CHECK (v > 0)); INSERT INTO rows_of VALUES (1), (2), (3)
DECLARE @p int = 0, @s int = 2; SELECT v FROM rows_of ORDER BY v OFFSET (@p - 1) * @s ROWS FETCH NEXT @s ROWS ONLY
DECLARE @p int = 2, @s int = 2; SELECT v FROM rows_of ORDER BY v OFFSET (@p - 1) * @s ROWS FETCH NEXT @s ROWS ONLY
DECLARE @s int = 0; SELECT v FROM rows_of ORDER BY v OFFSET 0 ROWS FETCH NEXT @s ROWS ONLY
DECLARE @s int = -2; SELECT v FROM rows_of ORDER BY v OFFSET 0 ROWS FETCH NEXT @s ROWS ONLY
DECLARE @s int; SELECT v FROM rows_of ORDER BY v OFFSET 0 ROWS FETCH NEXT @s ROWS ONLY
DECLARE @s decimal(5,2) = 1; SELECT v FROM rows_of ORDER BY v OFFSET @s ROWS
DECLARE @s decimal(5,2) = 1; SELECT v FROM rows_of ORDER BY v OFFSET 0 ROWS FETCH NEXT @s ROWS ONLY
SELECT v FROM rows_of ORDER BY v OFFSET 1.5 ROWS
SELECT TOP (0) v FROM rows_of
SELECT TOP 0 v FROM rows_of
SELECT TOP (NULL) v FROM rows_of
SELECT TOP (1 + 1) v FROM rows_of ORDER BY v
SELECT TOP ('2') v FROM rows_of ORDER BY v
DECLARE @s varchar(3) = '2'; SELECT TOP (@s) v FROM rows_of ORDER BY v
DECLARE @s tinyint = 2, @b bigint = 1; SELECT TOP (@s) v FROM rows_of ORDER BY v; SELECT TOP (@b) v FROM rows_of ORDER BY v
SELECT v FROM rows_of WHERE v IN (SELECT TOP (-1) v FROM rows_of)
DECLARE @n int = -1; SELECT (SELECT TOP (@n) v FROM rows_of)
SELECT v FROM rows_of UNION SELECT 9 ORDER BY v OFFSET 1 ROWS FETCH NEXT 2 ROWS ONLY
SELECT TOP (SELECT 2) v FROM rows_of ORDER BY v
TOGETHER SELECT TOP (@n) v FROM rows_of ORDER BY v | @n Int -3
