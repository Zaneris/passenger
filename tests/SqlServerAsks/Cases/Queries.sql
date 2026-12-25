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
EXEC sp_who
MERGE goods USING sales ON goods.id = sales.id WHEN MATCHED THEN DELETE;
