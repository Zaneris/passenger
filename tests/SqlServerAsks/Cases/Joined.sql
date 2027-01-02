-- Rows changed and deleted by what other tables say of them.
CREATE TABLE goods (id int PRIMARY KEY, name varchar(10), price int, maker int); CREATE TABLE makers (id int PRIMARY KEY, name varchar(10), rate int NOT NULL); INSERT INTO goods VALUES (1,'pen',10,1),(2,'ink',20,1),(3,'cap',30,2),(4,'box',40,NULL); INSERT INTO makers VALUES (1,'Ann',2),(2,'Bob',3),(3,'Cyd',4)
UPDATE goods SET price = price * m.rate FROM goods INNER JOIN makers m ON goods.maker = m.id WHERE m.name = 'Ann'; SELECT id, price FROM goods ORDER BY id
UPDATE g SET g.price = g.price + m.rate, name = m.name FROM goods AS g JOIN makers AS m ON m.id = g.maker; SELECT id, name, price FROM goods ORDER BY id
UPDATE g SET price = ISNULL(m.rate, 0) FROM dbo.goods g LEFT JOIN dbo.makers m ON m.id = g.maker; SELECT id, price FROM goods ORDER BY id
UPDATE goods SET price = 100 + makers.rate FROM makers WHERE makers.id = goods.maker; SELECT id, price FROM goods ORDER BY id
UPDATE goods SET price = 1 FROM goods WHERE id = 4; SELECT price FROM goods WHERE id = 4
UPDATE g SET price = x.total FROM goods g JOIN (SELECT maker, SUM(price) AS total FROM goods GROUP BY maker) x ON x.maker = g.maker; SELECT id, price FROM goods ORDER BY id
UPDATE nothing SET price = 1 FROM goods g
UPDATE g SET id = id + 10 FROM goods g JOIN makers m ON m.id = g.maker; SELECT id FROM goods ORDER BY id
UPDATE goods SET price = 7 FROM goods JOIN makers ON makers.rate > 1 WHERE goods.id = 4; SELECT price FROM goods WHERE id = 4
UPDATE goods WITH (ROWLOCK) SET price = 8 WHERE id = 4; SELECT price FROM goods WITH (NOLOCK) WHERE id = 4; SELECT price FROM goods g (nolock) WHERE id = 4; BEGIN TRAN; SELECT price FROM goods WITH (UPDLOCK, HOLDLOCK) WHERE id = 4; COMMIT
UPDATE goods SET price = NULL FROM goods g JOIN makers m ON m.id = g.maker WHERE m.name = 'Bob'; SELECT id, price FROM goods ORDER BY id
DELETE g FROM goods g JOIN makers m ON m.id = g.maker WHERE m.name = 'Bob'; SELECT id FROM goods ORDER BY id
DELETE FROM g FROM goods AS g WHERE g.id = 4; SELECT id FROM goods ORDER BY id
DELETE goods FROM goods INNER JOIN makers ON makers.id = goods.maker WHERE makers.rate = 9
DELETE FROM goods FROM makers WHERE makers.id = goods.maker; SELECT COUNT(*) FROM goods
DELETE makers WHERE id = 3; SELECT COUNT(*) FROM makers
