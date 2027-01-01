SELECT SUBSTRING('abc',0,2), SUBSTRING('abc',2,5), SUBSTRING('abc',5,1), SUBSTRING('abc',-1,3), SUBSTRING(N'žluť',2,2), SUBSTRING(0x010203,2,1)
SELECT SUBSTRING('abc',1,-1)
SELECT LEFT('abc',2), RIGHT('abc',2), LEFT('abc',9), RIGHT('abc',0), LEFT(12345,2), RIGHT(N'žluť',3)
SELECT LEFT('abc',-1)
SELECT UPPER('žluť'), UPPER(N'žluťß'), LOWER('ÁBČ'), LOWER(N'ÁBČİ'), UPPER(N'ıÿ'), UPPER('ÿ')
SELECT LTRIM('  a '), RTRIM(' a  '), TRIM('  a  '), LTRIM(5), '['+RTRIM('a  ')+']', '['+LTRIM('  ')+']'
SELECT REPLACE('abcABC','b','x'), REPLACE('abc','','x'), REPLACE('abc','c',''), REPLACE('áa','a','-'), REPLACE(N'straße',N'ss',N'x'), REPLACE('abc',NULL,'x')
SELECT CHARINDEX('B','abc'), CHARINDEX('x','abc'), CHARINDEX('b','abcb',3), CHARINDEX('','abc'), CHARINDEX('é','cafe'), CHARINDEX('b','abc',-5)
SELECT PATINDEX('%b%','abc'), PATINDEX('%[0-9]%','ab5'), PATINDEX('b','abc'), PATINDEX('a%','abc')
SELECT REVERSE('abc'), REPLICATE('ab',3), CAST(REPLICATE('a',0) AS varchar(9)), CAST(REPLICATE('a',-1) AS varchar(9)), SPACE(3)+'|', CAST(STUFF('abcdef',2,3,'xy') AS varchar(9)), STUFF('abc',9,1,'x'), CHAR(65), NCHAR(382), ASCII('A'), UNICODE(N'ž'), CHAR(300), ASCII('')
SELECT STR(123.456,8,2), STR(5), STR(123456,3), STR(1.5,5), STR(-7.125,10,2)
SELECT CASE WHEN 'A' LIKE 'a' THEN 1 ELSE 0 END, CASE WHEN 'É' LIKE 'é' THEN 1 ELSE 0 END, CASE WHEN 'é' LIKE 'e' THEN 1 ELSE 0 END, CASE WHEN 'x5' LIKE 'x[0-9]' THEN 1 ELSE 0 END, CASE WHEN 'xa' LIKE 'x[^0-9]' THEN 1 ELSE 0 END, CASE WHEN 'x5' LIKE 'x[^0-9]' THEN 1 ELSE 0 END
SELECT CASE WHEN 'ab ' LIKE 'ab' THEN 1 ELSE 0 END, CASE WHEN 'ab' LIKE 'ab ' THEN 1 ELSE 0 END, CASE WHEN N'ab ' LIKE N'ab' THEN 1 ELSE 0 END, CASE WHEN N'ab' LIKE N'ab ' THEN 1 ELSE 0 END, CASE WHEN CAST('ab' AS char(5)) LIKE 'ab' THEN 1 ELSE 0 END, CASE WHEN CAST(N'ab' AS nchar(5)) LIKE N'ab' THEN 1 ELSE 0 END
SELECT CASE WHEN 'a%b' LIKE 'a[%]b' THEN 1 ELSE 0 END, CASE WHEN 'a%b' LIKE 'a!%b' ESCAPE '!' THEN 1 ELSE 0 END, CASE WHEN 'axb' LIKE 'a!%b' ESCAPE '!' THEN 1 ELSE 0 END, CASE WHEN 'a_b' LIKE 'a[_]b' THEN 1 ELSE 0 END, CASE WHEN 'a[b' LIKE 'a[[]b' THEN 1 ELSE 0 END, CASE WHEN 'a]b' LIKE 'a]b' THEN 1 ELSE 0 END
SELECT CASE WHEN '' LIKE '' THEN 1 ELSE 0 END, CASE WHEN '' LIKE '%' THEN 1 ELSE 0 END, CASE WHEN 'a' LIKE '' THEN 1 ELSE 0 END, CASE WHEN ' ' LIKE '' THEN 1 ELSE 0 END, CASE WHEN 'abc' LIKE '%' THEN 1 ELSE 0 END, CASE WHEN 'abc' LIKE '_b_' THEN 1 ELSE 0 END, CASE WHEN 'abc' LIKE '__' THEN 1 ELSE 0 END, CASE WHEN 'aXbXc' LIKE '%x%x%' THEN 1 ELSE 0 END
SELECT CASE WHEN 'abc' LIKE 'a[' THEN 1 ELSE 0 END, CASE WHEN 'b' LIKE '[a-c]' THEN 1 ELSE 0 END, CASE WHEN 'B' LIKE '[a-c]' THEN 1 ELSE 0 END, CASE WHEN 'á' LIKE '[a-c]' THEN 1 ELSE 0 END, CASE WHEN '-' LIKE '[a-]' THEN 1 ELSE 0 END, CASE WHEN 'c' LIKE '[abc]' THEN 1 ELSE 0 END, CASE WHEN 'Z' LIKE '[a-z]' THEN 1 ELSE 0 END, CASE WHEN 'ž' LIKE '[a-z]' THEN 1 ELSE 0 END
SELECT CASE WHEN 12 LIKE '1%' THEN 1 ELSE 0 END, CASE WHEN NULL LIKE 'a' THEN 1 ELSE 0 END, CASE WHEN 'a' NOT LIKE 'b' THEN 1 ELSE 0 END, CASE WHEN CAST('2024-05-06' AS date) LIKE '2024%' THEN 1 ELSE 0 END
SELECT CASE WHEN 'ª'='a' THEN 1 ELSE 0 END, CASE WHEN '²'='2' THEN 1 ELSE 0 END, CASE WHEN 'ÿ'='Ÿ' THEN 1 ELSE 0 END, CASE WHEN 'æ'='ae' THEN 1 ELSE 0 END, CASE WHEN N'æ'=N'ae' THEN 1 ELSE 0 END, CASE WHEN N'Æ'=N'æ' THEN 1 ELSE 0 END, CASE WHEN 'ß'='ss' THEN 1 ELSE 0 END, CASE WHEN N'ñ'=N'n' THEN 1 ELSE 0 END
SELECT CASE WHEN 'a-b'='ab' THEN 1 ELSE 0 END, CASE WHEN N'a-b'=N'ab' THEN 1 ELSE 0 END, CASE WHEN N'co-op'<N'coop' THEN 1 ELSE 0 END, CASE WHEN 'co-op'<'coop' THEN 1 ELSE 0 END, CASE WHEN N''''=N'' THEN 1 ELSE 0 END, CASE WHEN 'a'<'B' THEN 1 ELSE 0 END, CASE WHEN 'á'<'b' THEN 1 ELSE 0 END, CASE WHEN 'a'='a'+CHAR(9) THEN 1 ELSE 0 END, CASE WHEN 'a'>'a'+CHAR(9) THEN 1 ELSE 0 END
SELECT x FROM (VALUES ('a'),('B'),('Z'),('é'),('z'),('Á'),('_'),('1'),('-a'),('ab'),('a b'),('a-b'),('A'),('10'),('9'),(''),(' x'),('ž'),('Ž')) v(x) ORDER BY x, DATALENGTH(x)
SELECT x FROM (VALUES (N'a'),(N'B'),(N'é'),(N'Á'),(N'_'),(N'1'),(N'-a'),(N'ab'),(N'a b'),(N'a-b'),(N'10'),(N'9'),(N''),(N' x'),(N'ž'),(N'č'),(N'c'),(N'd'),(N'ch'),(N'h'),(N'ß'),(N'st'),(N'日本'),(N'Привет')) v(x) ORDER BY x
SELECT MAX(UPPER(x)), COUNT(*) FROM (VALUES ('Novák'),('NOVÁK'),('novak'),('Novák ')) v(x) GROUP BY x ORDER BY COUNT(*) DESC
SELECT DISTINCT x FROM (VALUES (N'one'),(N'two'),(N'three')) v(x) ORDER BY x
SELECT MAX(x), MIN(x) FROM (VALUES ('b'),('C'),('a')) v(x)
SELECT CAST('abcdef' AS varchar(3)), CAST('ab' AS char(4))+'|', CAST(N'žluť' AS varchar(10)), CAST(N'日本' AS varchar(10)), CAST('x' AS varchar), CAST(REPLICATE('x',40) AS varchar), CAST(12345 AS varchar(5))
SELECT CAST(12345 AS varchar(3)), CAST(-5 AS varchar(1)), CAST(CAST(5 AS smallint) AS varchar(1))
SELECT CAST(12345 AS nvarchar(3))
SELECT CAST(123.45 AS varchar(4))
SELECT CAST(CAST(5 AS money) AS varchar(2))
SELECT 'a'+CAST('b' AS char(3))+'c', CAST('a' AS char(3))+CAST('b' AS char(3))+'|'
SELECT DATALENGTH(CAST('ab' AS char(5))), LEN(CAST('ab' AS char(5))), DATALENGTH(CAST('' AS varchar(5)))
SELECT ISNUMERIC('12'), ISNUMERIC('1e5'), ISNUMERIC('abc'), ISNUMERIC('$5'), ISNUMERIC(''), ISNUMERIC('-'), ISNUMERIC(NULL), ISNUMERIC('1,000')
SELECT STRING_AGG(x,',') FROM (VALUES ('a'),('b')) v(x)
SELECT QUOTENAME('a]b'), FORMAT(5,'00')
-- Half of a letter beyond 16 bits is a letter of its own to nvarchar, which keeps any unit.
SELECT CAST(NCHAR(55357) AS varbinary(10)), CAST(NCHAR(56832) AS varbinary(10)), LEN(NCHAR(55357)), UNICODE(NCHAR(55357)), DATALENGTH(NCHAR(55357))
SELECT CAST(LEFT(N'a😀b',2) AS varbinary(10)), CAST(RIGHT(N'a😀b',2) AS varbinary(10)), CAST(SUBSTRING(N'a😀b',2,1) AS varbinary(10)), CAST(REVERSE(N'a😀b') AS varbinary(10))
SELECT CAST(STUFF(N'a😀b',2,1,N'x') AS varbinary(10)), CAST(CAST(N'a😀' AS nvarchar(2)) AS varbinary(10)), CAST(UPPER(LEFT(N'😀',1) + N'a') AS varbinary(10)), CAST(LOWER(N'A' + LEFT(N'😀',1)) AS varbinary(10))
SELECT CAST(REPLICATE(LEFT(N'😀',1),2) AS varbinary(10)), CAST(REPLACE(N'x' + LEFT(N'😀',1),N'x',N'y') AS varbinary(10)), CAST(LTRIM(N' ' + LEFT(N'😀',1)) AS varbinary(10)), CAST(CONCAT(LEFT(N'😀',1), RIGHT(N'😀',1)) AS varbinary(10))
SELECT CAST(CAST(0x3DD8 AS nvarchar(5)) AS varbinary(10)), CAST(CAST(0x00DE3DD8 AS nvarchar(5)) AS varbinary(10)), CAST(CAST(0x410000004200 AS nvarchar(5)) AS varbinary(10))
SELECT CASE WHEN LEFT(N'😀',1) + RIGHT(N'😀',1) = N'😀' THEN 1 ELSE 0 END, CASE WHEN N'x' + NCHAR(55357) = N'x' + NCHAR(56832) THEN 1 ELSE 0 END, CASE WHEN N'x' + NCHAR(55357) LIKE N'x_' THEN 1 ELSE 0 END, CHARINDEX(N'b', NCHAR(55357) + N'b')
SELECT CAST(CAST(NCHAR(55357) AS varchar(5)) AS varbinary(10)), CAST(CAST(N'a😀b' AS varchar(5)) AS varbinary(10)), CAST(CAST(N'😀' AS varchar(1)) AS varbinary(10))
CREATE TABLE units (id int PRIMARY KEY, v nvarchar(10) NULL, m nvarchar(max) NULL, k nvarchar(10) NOT NULL DEFAULT NCHAR(55357) + N'd'); INSERT INTO units(id, v, m) VALUES (1, NCHAR(55357) + N'a', NCHAR(56832) + NCHAR(55357)),(2, N'a' + NCHAR(0) + N'b', N'x' + NCHAR(0))
SELECT id, CAST(v AS varbinary(20)), CAST(m AS varbinary(20)), CAST(k AS varbinary(20)), LEN(v), DATALENGTH(m) FROM units ORDER BY id
SELECT id FROM units WHERE v = NCHAR(55357) + N'a'
UPDATE units SET v = v + NCHAR(56832); SELECT CAST(MAX(v) AS varbinary(20)), COUNT(DISTINCT v) FROM units; SELECT id FROM units WHERE v LIKE N'%' + NCHAR(56832)
SELECT CAST(CAST(0x410042 AS nvarchar(5)) AS varbinary(10)), CAST(CAST(0x41 AS nvarchar(5)) AS varbinary(10)), CAST(CAST(0x4100E9 AS nvarchar(max)) AS varbinary(10))
-- Letters without a weight, as emoji are, where a text is looked for in another.

SELECT CASE WHEN N'x😀' LIKE N'x' THEN 1 ELSE 0 END, CASE WHEN N'x😀' LIKE N'x_' THEN 1 ELSE 0 END, CASE WHEN N'x😀' LIKE N'x__' THEN 1 ELSE 0 END, CASE WHEN N'x😀' LIKE N'x___' THEN 1 ELSE 0 END, CASE WHEN N'x😀' LIKE N'x%' THEN 1 ELSE 0 END, CASE WHEN N'x😀' LIKE N'%😀' THEN 1 ELSE 0 END, CASE WHEN N'x😀' LIKE N'x😀' THEN 1 ELSE 0 END, CASE WHEN N'x😀' LIKE N'_' THEN 1 ELSE 0 END, CASE WHEN N'x😀' LIKE N'__' THEN 1 ELSE 0 END
SELECT CASE WHEN N'😀x' LIKE N'x' THEN 1 ELSE 0 END, CASE WHEN N'😀x' LIKE N'_x' THEN 1 ELSE 0 END, CASE WHEN N'😀x' LIKE N'__x' THEN 1 ELSE 0 END, CASE WHEN N'😀x' LIKE N'_' THEN 1 ELSE 0 END, CASE WHEN N'😀x' LIKE N'%x' THEN 1 ELSE 0 END, CASE WHEN N'😀x' LIKE N'😀%' THEN 1 ELSE 0 END
SELECT CASE WHEN N'x😀y' LIKE N'xy' THEN 1 ELSE 0 END, CASE WHEN N'x😀y' LIKE N'x_y' THEN 1 ELSE 0 END, CASE WHEN N'x😀y' LIKE N'x__y' THEN 1 ELSE 0 END, CASE WHEN N'x😀y' LIKE N'x%y' THEN 1 ELSE 0 END, CASE WHEN N'x😀y' LIKE N'x😀y' THEN 1 ELSE 0 END, CASE WHEN N'x😀y' LIKE N'x[😀]y' THEN 1 ELSE 0 END
SELECT CASE WHEN N'xy' LIKE N'x😀y' THEN 1 ELSE 0 END, CASE WHEN N'xy' LIKE N'x_y' THEN 1 ELSE 0 END, CASE WHEN N'xy' LIKE N'x%😀y' THEN 1 ELSE 0 END
SELECT CASE WHEN N'😀' LIKE N'' THEN 1 ELSE 0 END, CASE WHEN N'😀' LIKE N'_' THEN 1 ELSE 0 END, CASE WHEN N'😀' LIKE N'__' THEN 1 ELSE 0 END, CASE WHEN N'😀' LIKE N'%' THEN 1 ELSE 0 END, CASE WHEN N'😀' LIKE N'[a-z]' THEN 1 ELSE 0 END
SELECT CASE WHEN N'' LIKE N'😀' THEN 1 ELSE 0 END, CASE WHEN N'' LIKE N'_' THEN 1 ELSE 0 END
SELECT CASE WHEN N'x' + NCHAR(173) LIKE N'x' THEN 1 ELSE 0 END, CASE WHEN N'x' + NCHAR(173) LIKE N'x_' THEN 1 ELSE 0 END
SELECT CASE WHEN N'x' + NCHAR(8205) + N'y' LIKE N'xy' THEN 1 ELSE 0 END, CASE WHEN N'x' + NCHAR(8205) + N'y' LIKE N'x_y' THEN 1 ELSE 0 END
SELECT CASE WHEN N'e' + NCHAR(769) LIKE N'e' THEN 1 ELSE 0 END, CASE WHEN N'e' + NCHAR(769) LIKE N'e_' THEN 1 ELSE 0 END, CASE WHEN N'e' + NCHAR(769) LIKE N'é' THEN 1 ELSE 0 END, CASE WHEN N'e' + NCHAR(769) LIKE N'_' THEN 1 ELSE 0 END, CASE WHEN N'e' + NCHAR(769) LIKE N'__' THEN 1 ELSE 0 END
SELECT CASE WHEN N'é' LIKE N'e' + NCHAR(769) THEN 1 ELSE 0 END, CASE WHEN N'é' LIKE N'_' THEN 1 ELSE 0 END
SELECT CHARINDEX(N'b', N'😀b'), CHARINDEX(N'b', N'a😀b'), CHARINDEX(N'😀', N'a😀'), CHARINDEX(N'😀b', N'a😀b'), CHARINDEX(N'ab', N'a😀b'), CHARINDEX(N'😀', N'ab'), CHARINDEX(N'a😀', N'xab'), CHARINDEX(N'', N'ab'), CHARINDEX(N'b', N'a😀b', 3), CHARINDEX(N'b', NCHAR(173) + N'b')
SELECT REPLACE(N'a😀b', N'b', N'c'), REPLACE(N'a😀b', N'a', N'c'), REPLACE(N'a😀b', N'😀', N'c'), REPLACE(N'a😀b', N'ab', N'c'), REPLACE(N'ab', N'😀', N'c'), REPLACE(N'e' + NCHAR(769) + N'x', N'e', N'c'), REPLACE(N'xe' + NCHAR(769), N'x', N'c')
SELECT PATINDEX(N'%b%', N'a😀b'), PATINDEX(N'%😀%', N'a😀b'), PATINDEX(N'%[😀]%', N'a😀b'), PATINDEX(N'%[^a]%', N'a😀b'), CHARINDEX(N'e', N'xe' + NCHAR(769)), CHARINDEX(N'é', N'xe' + NCHAR(769)), CHARINDEX(N'x', NCHAR(769) + N'x')
-- Letters that are two, and marks on letters.
SELECT CASE WHEN N'ß' LIKE N'ss' THEN 1 ELSE 0 END, CASE WHEN N'ß' LIKE N'_' THEN 1 ELSE 0 END, CASE WHEN N'ß' LIKE N'__' THEN 1 ELSE 0 END, CASE WHEN N'ß' LIKE N's_' THEN 1 ELSE 0 END, CASE WHEN N'ß' LIKE N's%' THEN 1 ELSE 0 END, CASE WHEN N'ß' LIKE N'%s' THEN 1 ELSE 0 END, CASE WHEN N'ß' LIKE N'[s]' THEN 1 ELSE 0 END, CASE WHEN N'ß' LIKE N'[ß]' THEN 1 ELSE 0 END, CASE WHEN N'ß' LIKE N'%' THEN 1 ELSE 0 END, CASE WHEN N'ß' LIKE N'ß' THEN 1 ELSE 0 END
SELECT CASE WHEN N'ss' LIKE N'ß' THEN 1 ELSE 0 END, CASE WHEN N'ss' LIKE N'_ß' THEN 1 ELSE 0 END, CASE WHEN N'ss' LIKE N'%ß' THEN 1 ELSE 0 END, CASE WHEN N'ss' LIKE N'[ß]' THEN 1 ELSE 0 END, CASE WHEN N'ss' LIKE N'[ß]s' THEN 1 ELSE 0 END
SELECT CASE WHEN N'xßy' LIKE N'xssy' THEN 1 ELSE 0 END, CASE WHEN N'xßy' LIKE N'x_y' THEN 1 ELSE 0 END, CASE WHEN N'xßy' LIKE N'x__y' THEN 1 ELSE 0 END, CASE WHEN N'xßy' LIKE N'xs%' THEN 1 ELSE 0 END, CASE WHEN N'xßy' LIKE N'x[^a]y' THEN 1 ELSE 0 END
SELECT CASE WHEN N'æ' LIKE N'ae' THEN 1 ELSE 0 END, CASE WHEN N'æ' LIKE N'_' THEN 1 ELSE 0 END, CASE WHEN N'æ' LIKE N'__' THEN 1 ELSE 0 END, CASE WHEN N'æ' LIKE N'a_' THEN 1 ELSE 0 END
SELECT CASE WHEN NCHAR(769)+N'x' LIKE N'x' THEN 1 ELSE 0 END, CASE WHEN NCHAR(769)+N'x' LIKE N'_x' THEN 1 ELSE 0 END, CASE WHEN NCHAR(769)+N'x' LIKE N'_' THEN 1 ELSE 0 END, CASE WHEN NCHAR(769)+N'x' LIKE N'__' THEN 1 ELSE 0 END, CASE WHEN NCHAR(769)+N'x' LIKE N'%x' THEN 1 ELSE 0 END, CASE WHEN NCHAR(769)+N'x' LIKE NCHAR(769)+N'x' THEN 1 ELSE 0 END
SELECT CASE WHEN N'e'+NCHAR(769)+NCHAR(769) LIKE N'_' THEN 1 ELSE 0 END, CASE WHEN N'e'+NCHAR(769)+NCHAR(769) LIKE N'é' THEN 1 ELSE 0 END, CASE WHEN N'e'+NCHAR(769)+NCHAR(769) LIKE N'é'+NCHAR(769) THEN 1 ELSE 0 END, CASE WHEN N'e'+NCHAR(769)+NCHAR(769) LIKE N'__' THEN 1 ELSE 0 END
SELECT CASE WHEN N'e'+NCHAR(173)+NCHAR(769) LIKE N'_' THEN 1 ELSE 0 END, CASE WHEN N'e'+NCHAR(173)+NCHAR(769) LIKE N'é' THEN 1 ELSE 0 END, CASE WHEN N'e'+NCHAR(173)+NCHAR(769) LIKE N'__' THEN 1 ELSE 0 END
SELECT CASE WHEN NCHAR(769) LIKE N'_' THEN 1 ELSE 0 END, CASE WHEN NCHAR(769) LIKE N'' THEN 1 ELSE 0 END, CASE WHEN NCHAR(769) LIKE N'%' THEN 1 ELSE 0 END, CASE WHEN NCHAR(769) LIKE NCHAR(769) THEN 1 ELSE 0 END
SELECT CASE WHEN N'é'+NCHAR(769) LIKE N'_' THEN 1 ELSE 0 END, CASE WHEN N'é'+NCHAR(769) LIKE N'é' THEN 1 ELSE 0 END
SELECT CASE WHEN N'xe'+NCHAR(769)+N'y' LIKE N'xéy' THEN 1 ELSE 0 END, CASE WHEN N'xe'+NCHAR(769)+N'y' LIKE N'x_y' THEN 1 ELSE 0 END, CASE WHEN N'xe'+NCHAR(769)+N'y' LIKE N'x[é]y' THEN 1 ELSE 0 END, CASE WHEN N'xe'+NCHAR(769)+N'y' LIKE N'x[e]y' THEN 1 ELSE 0 END, CASE WHEN N'xe'+NCHAR(769)+N'y' LIKE N'x[^e]y' THEN 1 ELSE 0 END, CASE WHEN N'xe'+NCHAR(769)+N'y' LIKE N'x[a-z]y' THEN 1 ELSE 0 END, CASE WHEN N'xe'+NCHAR(769)+N'y' LIKE N'xe%' THEN 1 ELSE 0 END, CASE WHEN N'xe'+NCHAR(769)+N'y' LIKE N'%y' THEN 1 ELSE 0 END, CASE WHEN N'xe'+NCHAR(769)+N'y' LIKE N'xe'+NCHAR(769)+N'%' THEN 1 ELSE 0 END
SELECT CASE WHEN N'xéy' LIKE N'x[a-z]y' THEN 1 ELSE 0 END, CASE WHEN N'xéy' LIKE N'xe%' THEN 1 ELSE 0 END, CASE WHEN N'xéy' LIKE N'x[e'+NCHAR(769)+N']y' THEN 1 ELSE 0 END
SELECT CASE WHEN N'é' = N'e'+NCHAR(769) THEN 1 ELSE 0 END, CASE WHEN N'xéy' = N'xe'+NCHAR(769)+N'y' THEN 1 ELSE 0 END, CASE WHEN NCHAR(769) = N'' THEN 1 ELSE 0 END, CASE WHEN NCHAR(769)+N'x' = N'x' THEN 1 ELSE 0 END, CASE WHEN N'e'+NCHAR(173)+NCHAR(769) = N'é' THEN 1 ELSE 0 END
SELECT CHARINDEX(N's', N'xßy'), CHARINDEX(N'ss', N'xßy'), CHARINDEX(N'ß', N'xssy'), CHARINDEX(N'sy', N'xßy'), CHARINDEX(N'xs', N'xßy'), CHARINDEX(N'ß', N'xsssy'), CHARINDEX(N'a', N'xæy'), CHARINDEX(N'ae', N'xæy'), CHARINDEX(N'ssy', N'xsßy'), CHARINDEX(N'sssy', N'xsßy')
SELECT REPLACE(N'xßy', N's', N'c'), REPLACE(N'xßy', N'ss', N'c'), REPLACE(N'xssy', N'ß', N'c'), REPLACE(N'xsssy', N'ß', N'c'), REPLACE(N'xæy', N'ae', N'c'), REPLACE(N'xßßy', N'ss', N'c'), REPLACE(N'xéy', N'e'+NCHAR(769), N'c'), REPLACE(N'xe'+NCHAR(769)+N'y', N'é', N'c'), REPLACE(N'xe'+NCHAR(769)+N'y', N'x', N'c'), REPLACE(N'x'+NCHAR(173)+N'y', N'xy', N'c'), REPLACE(N'x'+NCHAR(173)+N'y', N'x'+NCHAR(173), N'c')
SELECT CHARINDEX(NCHAR(769), N'xe'+NCHAR(769)), CHARINDEX(NCHAR(769), NCHAR(769)+N'x'), CHARINDEX(N'xe', N'xe'+NCHAR(769)), CHARINDEX(N'x', N'x'+NCHAR(173)+NCHAR(769)), CHARINDEX(N'e'+NCHAR(769), N'xéy'), CHARINDEX(N' ', N'a b'), CHARINDEX(N'b ', N'ab'), CHARINDEX(N' ', N'ab'), CHARINDEX(N'a ', N'a')
SELECT CHARINDEX(N'-', N'a-b'), CHARINDEX(N'b', N'a-b'), CHARINDEX(N'''', N'a''b'), CHARINDEX(N'ab', N'a-b'), CHARINDEX(N'a-b', N'xab')
SELECT PATINDEX(N'%_y%', N'xßy'), PATINDEX(N'%y', N'x😀y'), PATINDEX(N'x%', N'😀x'), PATINDEX(N'%[é]%', N'xe'+NCHAR(769)), PATINDEX(N'%e%', N'xe'+NCHAR(769)), PATINDEX(N'%[^x]%', N'xx😀'), PATINDEX(N'%_%', N'😀x'), PATINDEX(N'%%', N'😀x'), PATINDEX(N'%', N''), PATINDEX(N'%-%', N'a-b'), PATINDEX(N'%ab%', N'a-b')
SELECT CASE WHEN N'a-b' LIKE N'ab' THEN 1 ELSE 0 END, CASE WHEN N'a-b' LIKE N'a_b' THEN 1 ELSE 0 END, CASE WHEN N'a-b' LIKE N'a-b' THEN 1 ELSE 0 END, CASE WHEN N'a-b' LIKE N'a[-]b' THEN 1 ELSE 0 END, CASE WHEN N'a-b' LIKE N'a[^x]b' THEN 1 ELSE 0 END, CASE WHEN N'a-b' LIKE N'a%b' THEN 1 ELSE 0 END, CASE WHEN N'a-b' LIKE N'_-_' THEN 1 ELSE 0 END
SELECT CASE WHEN N'it''s' LIKE N'it_s' THEN 1 ELSE 0 END, CASE WHEN N'it''s' LIKE N'its' THEN 1 ELSE 0 END, CASE WHEN N'it''s' LIKE N'it''s' THEN 1 ELSE 0 END
SELECT CASE WHEN N'its' LIKE N'it''s' THEN 1 ELSE 0 END, CASE WHEN N'its' LIKE N'it[''s]' THEN 1 ELSE 0 END
SELECT REPLACE(N'a-b-c', N'-', N'+'), REPLACE(N'abc', N'-', N'+'), REPLACE(N'a-b', N'ab', N'+'), REPLACE(N'x  y', N' ', N''), REPLACE(N'👩‍💻 and 👩', N'and', N'&'), REPLACE(N'I ❤️ it', N'it', N'you'), REPLACE(N'I ❤️ it', N'❤', N'love'), LEN(REPLACE(N'I ❤️ it', N'❤️', N'love'))
CREATE TABLE notes (id int PRIMARY KEY, said nvarchar(50)); INSERT INTO notes VALUES (1,N'👍 fine'),(2,N'fine 👍'),(3,N'👍'),(4,N'née'),(5,N'nee'),(6,N''); SELECT id FROM notes WHERE said LIKE N'%fine%' ORDER BY id
SELECT id FROM notes WHERE said LIKE N'%👍%' ORDER BY id
SELECT id FROM notes WHERE said LIKE N'fine%' ORDER BY id
UPDATE notes SET said = REPLACE(said, N'fine', N'good'); SELECT id, said, LEN(said) FROM notes ORDER BY id
-- A float and a money by the styles of CONVERT, and a number there is no room for.
DECLARE @f float = 3.14159265358979; SELECT CONVERT(varchar(50), @f, 0) a, CONVERT(varchar(50), @f, 1) b, CONVERT(varchar(50), @f, 2) c, CONVERT(varchar(50), @f, 3) d
DECLARE @f real = 3.14159265358979; SELECT CONVERT(varchar(50), @f, 0) a, CONVERT(varchar(50), @f, 1) b, CONVERT(varchar(50), @f, 2) c, CONVERT(varchar(50), @f, 3) d
DECLARE @f float = 0.1; SELECT CONVERT(varchar(50), @f, 1) b, CONVERT(varchar(50), @f, 2) c, CONVERT(varchar(50), @f, 3) d, CONVERT(nvarchar(50), @f, 3) e
DECLARE @f float = -123456789.125; SELECT CONVERT(varchar(50), @f, 1) b, CONVERT(varchar(50), @f, 2) c, CONVERT(varchar(50), @f, 3) d
DECLARE @f float = 0; SELECT CONVERT(varchar(50), @f, 1) b, CONVERT(varchar(50), @f, 2) c, CONVERT(varchar(50), @f, 3) d
DECLARE @f float = 1e300; SELECT CONVERT(varchar(50), @f, 1) b, CONVERT(varchar(50), @f, 2) c, CONVERT(varchar(50), @f, 3) d
DECLARE @f float = 1e-300; SELECT CONVERT(varchar(50), @f, 1) b, CONVERT(varchar(50), @f, 2) c, CONVERT(varchar(50), @f, 3) d
DECLARE @f float = 5; SELECT CONVERT(varchar(50), @f, 1) b, CONVERT(varchar(50), @f, 2) c, CONVERT(varchar(50), @f, 3) d, CONVERT(varchar(50), @f, 126) e, CONVERT(varchar(50), @f, 128) g, CONVERT(varchar(50), @f, 129) h
DECLARE @f float = 5; SELECT CONVERT(varchar(50), @f, 4)
DECLARE @f float = 5; SELECT CONVERT(varchar(50), @f, 101)
DECLARE @f float = 1e15; SELECT CONVERT(varchar(50), @f, 1) b, CONVERT(varchar(50), @f, 3) d
DECLARE @f float = 123456.789; SELECT CONVERT(varchar(50), @f, 1) b, CONVERT(varchar(50), @f, 3) d
DECLARE @f real = 0.1; SELECT CONVERT(varchar(50), @f, 1) b, CONVERT(varchar(50), @f, 2) c, CONVERT(varchar(50), @f, 3) d
DECLARE @f float = 2.5; SELECT CONVERT(varchar(10), @f, 1)
DECLARE @f float = 2.5; SELECT CONVERT(varchar(10), @f, 2)
SELECT CONVERT(varchar(20), 5, 1) a, CONVERT(varchar(20), 5.25, 1) b, CONVERT(varchar(20), 5, 77) c
DECLARE @m money = 1234567.5678; SELECT CONVERT(varchar(50), @m, 0) a, CONVERT(varchar(50), @m, 1) b, CONVERT(varchar(50), @m, 2) c, CONVERT(varchar(50), @m, 3) d, CONVERT(varchar(50), @m, 4) e, CONVERT(varchar(50), @m, 5) f, CONVERT(varchar(50), @m, 99) g, CONVERT(varchar(50), @m, 101) h, CONVERT(varchar(50), @m, 127) i, CONVERT(varchar(50), @m, 128) j, CONVERT(varchar(50), @m, 129) k, CONVERT(varchar(50), @m, 130) l, CONVERT(varchar(50), @m, 120) m
SELECT CONVERT(varchar(50), CAST(0 AS money), 1) a, CONVERT(varchar(50), CAST(-999.99 AS money), 1) b, CONVERT(varchar(50), CAST(-0.005 AS money), 1) c, CONVERT(varchar(50), CAST(999.995 AS money), 1) d, CONVERT(varchar(50), CAST(-0.001 AS money)) e, CONVERT(varchar(50), CAST(-1000 AS smallmoney), 1) f
DECLARE @r float = 5; SELECT CONVERT(varchar(50), @r, 127) a, CONVERT(varchar(50), @r, 120) b
DECLARE @d decimal(10,2) = 1234567.5; SELECT CONVERT(varchar(50), @d, 1) a, CONVERT(varchar(50), @d, 126) b
SELECT CONVERT(char(2), CAST(123.45 AS decimal(5,2)))
SELECT CONVERT(nchar(2), CAST(123.45 AS decimal(5,2)))
SELECT CONVERT(char(2), CAST(123.45 AS money))
SELECT CONVERT(nchar(2), CAST(123.45 AS money))
SELECT CONVERT(char(1), 12345) a, CONVERT(varchar(1), CAST(12 AS smallint)) b
SELECT CONVERT(nchar(1), 12345)
SELECT CONVERT(char(4), CAST(12345 AS bigint))
SELECT CONVERT(nchar(4), 1.5e0) a, CONVERT(char(4), 1.5e0) b
SELECT CONVERT(nchar(2), 1.5e0)
DECLARE @r real = 3.5; SELECT CONVERT(varchar(50), @r, 126) a
DECLARE @r float = 3.5; SELECT CONVERT(nvarchar(50), @r, 126) a, CONVERT(nvarchar(50), @r, 130) b, CONVERT(nvarchar(50), @r, 21) c, CONVERT(char(25), @r, 2) d
DECLARE @r float = 2.5; SELECT CONVERT(nvarchar(10), @r, 1)
DECLARE @r float = 2.5; SELECT CONVERT(varchar(2), @r)
DECLARE @r float = -1234567.5; SELECT CONVERT(varchar(5), @r)
DECLARE @r float = 2.5; SELECT TRY_CONVERT(varchar(10), @r, 1) a, TRY_CONVERT(varchar(2), @r) b
SELECT CONVERT(varchar(50), CAST(1234.5678 AS money), 126) a, CONVERT(nvarchar(50), CAST(1234.5678 AS smallmoney), 2) b
SELECT CONVERT(varchar(2), 2.5e0); SELECT 1
-- A text without an N has the letters of its code page alone.
CREATE TABLE plainly (n nvarchar(20), v varchar(20)); INSERT INTO plainly VALUES ('Dvořák', 'Dvořák'), (N'Dvořák', N'Dvořák'); SELECT n, v FROM plainly ORDER BY n; SELECT COUNT(*) FROM plainly WHERE n = 'Dvořák'
SELECT CAST('12' + CHAR(9) AS money) a, TRY_CAST('12' + CHAR(9) AS float) b, CAST(CHAR(9) + '12' AS float) c, ISNUMERIC('12' + CHAR(9)) d, ISNUMERIC(CHAR(9)) e, CAST('-' AS int) f, CAST('£5' AS money) g, TRY_CAST('5$' AS money) h
SELECT ISNUMERIC(SPACE(7999) + 'x') a, ISNUMERIC('+' + SPACE(7000) + 'x') b, ISNUMERIC('-' + SPACE(7000) + '5') c, TRY_CAST('$' + SPACE(7000) + '-5' AS money) d
-- What is put together or replaced is cut where its type ends, unless a value of it has no end.
DECLARE @a nvarchar(4000) = REPLICATE(N'a', 4000), @b nvarchar(4000) = REPLICATE(N'b', 1000), @m nvarchar(max) = N'm'; SELECT LEN(CONCAT(@a, @b)) a, LEN(@a + @b) b, LEN(CONCAT(@a, @b, @m)) c, RIGHT(CONCAT(@b, @a, @b), 1) d
DECLARE @a varchar(8000) = REPLICATE('a', 8000), @b varchar(8000) = REPLICATE('b', 1000), @m varchar(max) = 'm', @n nvarchar(10) = N'n'; SELECT LEN(CONCAT(@a, @b)) a, LEN(@a + @b) b, LEN(CONCAT(@a, @b, @m)) c, LEN(CONCAT(@a, @n)) d
DECLARE @a nvarchar(4000) = REPLICATE(N'a', 4000), @m nvarchar(max) = REPLICATE(N'a', 4000); SELECT LEN(REPLACE(@a, N'a', N'bc')) a, LEN(REPLACE(@m, N'a', N'bc')) b, RIGHT(REPLACE(@a, N'a', N'bcd'), 3) c
DECLARE @a varchar(8000) = REPLICATE('a', 8000), @m varchar(max) = REPLICATE('a', 8000); SELECT LEN(REPLACE(@a, 'a', 'bc')) a, LEN(REPLACE(@m, 'a', 'bc')) b
DECLARE @x nvarchar(10) = N'x', @z varchar(10) = 'z', @i int = 5; SELECT CONCAT(@x, @x) a, CONCAT(@z, @z) b, CONCAT(@x, @z) c, CONCAT(@z, @i) d, REPLACE(@x, N'x', N'yy') e, REPLACE(@z, 'z', 'yy') f
