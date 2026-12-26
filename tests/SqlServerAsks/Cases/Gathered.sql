-- Values gathered over rows, each made from the one before it, and variables that become more.
CREATE TABLE names (id int PRIMARY KEY, name varchar(10) NULL)
INSERT INTO names VALUES (1, 'c'), (2, 'a'), (3, NULL), (4, 'b')
DECLARE @s varchar(50) = ''; SELECT @s = @s + name FROM names WHERE name IS NOT NULL; SELECT @s
DECLARE @s varchar(50); SELECT @s = COALESCE(@s + ', ', '') + name FROM names WHERE name IS NOT NULL; SELECT @s, @@ROWCOUNT
DECLARE @s varchar(50) = '', @n int = 0; SELECT @s = @s + ISNULL(name, '-'), @n = @n + id FROM names; SELECT @s, @n
DECLARE @s varchar(4) = ''; SELECT @s += name + ';' FROM names WHERE name IS NOT NULL; SELECT @s
DECLARE @s varchar(50) = 'as it was'; SELECT @s = @s + name FROM names WHERE id > 9; SELECT @s
DECLARE @a int = 1, @b int = 10; SELECT @a = @b, @b = @a; SELECT @a, @b
DECLARE @a int = 1, @b int = 10; SELECT @a = @b + id, @b = @a FROM names WHERE id < 3; SELECT @a, @b
DECLARE @i int = 3; SET @i -= 1; SET @i *= 5; SET @i /= 3; SET @i %= 2; SELECT @i
DECLARE @s varchar(5) = 'ab'; SET @s += 'cdef'; SELECT @s; SELECT @s += 'x'; SELECT @s
-- In an order: what a server does with it, which nothing promises.
DECLARE @s varchar(50) = ''; SELECT @s = @s + name FROM names WHERE name IS NOT NULL ORDER BY name; SELECT @s
DECLARE @s varchar(50) = ''; SELECT @s = @s + name FROM names WHERE name IS NOT NULL ORDER BY name DESC; SELECT @s
DECLARE @s varchar(50) = ''; SELECT @s = @s + name + ', ' FROM names WHERE id <> 3 ORDER BY id DESC; SELECT @s
DECLARE @s varchar(50); SELECT @s = COALESCE(@s + ', ', '') + name FROM names WHERE name IS NOT NULL ORDER BY name; SELECT @s
DECLARE @s varchar(50); SELECT @s = ISNULL(@s + ', ', '') + name FROM names n WHERE n.name IS NOT NULL ORDER BY n.name DESC, n.id; SELECT @s
DECLARE @s varchar(50) = ''; SELECT @s = @s + ISNULL(name, '-') FROM names ORDER BY name; SELECT @s
DECLARE @s varchar(50) = ''; SELECT @s = @s + UPPER(name) FROM names WHERE name IS NOT NULL ORDER BY name; SELECT @s
DECLARE @s varchar(50) = ''; SELECT @s = @s + CAST(id AS varchar(5)) FROM names ORDER BY name DESC; SELECT @s
DECLARE @s varchar(50) = ''; SELECT @s = @s + name FROM names WHERE name IS NOT NULL ORDER BY UPPER(name); SELECT @s
DECLARE @s varchar(50) = ''; SELECT @s = @s + name FROM names WHERE name IS NOT NULL ORDER BY LEN(name), name; SELECT @s
DECLARE @s varchar(50) = '', @n int = 0; SELECT @s = @s + name, @n = @n + id FROM names WHERE name IS NOT NULL ORDER BY name; SELECT @s, @n
DECLARE @s varchar(50) = ''; SELECT TOP 2 @s = @s + name FROM names WHERE name IS NOT NULL ORDER BY name; SELECT @s
DECLARE @s varchar(50) = ''; SELECT @s += name + ';' FROM names WHERE name IS NOT NULL ORDER BY name; SELECT @s
