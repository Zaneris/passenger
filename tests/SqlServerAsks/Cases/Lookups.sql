-- What a script asks of the database about itself, before it makes or drops something.
CREATE TABLE goods (id int IDENTITY(1,1) NOT NULL CONSTRAINT goods_key PRIMARY KEY, name nvarchar(50) NOT NULL CONSTRAINT goods_name UNIQUE, price decimal(9,2) NULL CONSTRAINT goods_price DEFAULT 0, note varchar(max) NULL, made datetime NULL, code char(4) NULL, photo varbinary(20) NULL, CONSTRAINT goods_fair CHECK (price >= 0)); CREATE TABLE sales (id int PRIMARY KEY, good int NOT NULL, CONSTRAINT sales_good FOREIGN KEY (good) REFERENCES goods(id)); CREATE INDEX sales_goods ON sales(good); CREATE TABLE heap (a int)
SELECT name FROM sys.tables ORDER BY name
SELECT name FROM sys.Tables WHERE name LIKE 's%'
SELECT t.name, t.type, t.type_desc, t.schema_id FROM sys.tables t ORDER BY t.name
SELECT name, type, type_desc FROM sys.objects WHERE type IN ('U','PK','UQ','F','C','D') AND name LIKE 'goods%' ORDER BY name
SELECT name, type FROM sys.objects WHERE parent_object_id = OBJECT_ID('goods') ORDER BY name
SELECT name, xtype, type, uid FROM sysobjects WHERE name LIKE 'goods%' OR name IN ('sales','sales_good') ORDER BY name
SELECT name, xtype FROM dbo.sysobjects WHERE id = OBJECT_ID(N'[dbo].[goods]') AND OBJECTPROPERTY(id, N'IsUserTable') = 1
SELECT TABLE_CATALOG, TABLE_SCHEMA, TABLE_NAME, TABLE_TYPE FROM INFORMATION_SCHEMA.TABLES ORDER BY TABLE_NAME
SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'goods' AND TABLE_TYPE = 'BASE TABLE'
SELECT COLUMN_NAME, ORDINAL_POSITION, IS_NULLABLE, DATA_TYPE, CHARACTER_MAXIMUM_LENGTH, NUMERIC_PRECISION, NUMERIC_SCALE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = 'goods' ORDER BY ORDINAL_POSITION
SELECT name, column_id, max_length, precision, scale, is_nullable, is_identity FROM sys.columns WHERE object_id = OBJECT_ID('goods') ORDER BY column_id
SELECT name, colid, length, isnullable FROM syscolumns WHERE id = OBJECT_ID('goods') ORDER BY colid
IF NOT EXISTS (select * from [sysobjects] as T inner join syscolumns C on T.ID = C.ID where t.name = 'goods' and C.name = 'price') SELECT 'no price' ELSE SELECT 'a price'
IF NOT EXISTS (SELECT * FROM sys.columns WHERE Name = N'size' AND Object_ID = Object_ID(N'dbo.goods')) SELECT 'no size' ELSE SELECT 'a size'
SELECT name, is_unique, is_primary_key, is_unique_constraint FROM sys.indexes WHERE object_id = OBJECT_ID('goods') ORDER BY name
IF NOT EXISTS (SELECT * FROM sys.indexes WHERE name='sales_goods' AND object_id = OBJECT_ID('sales')) SELECT 'no index' ELSE SELECT 'an index'
SELECT COUNT(*) FROM sys.indexes WHERE object_id = OBJECT_ID('heap')
SELECT name FROM sys.foreign_keys WHERE object_id = OBJECT_ID(N'[dbo].[sales_good]') AND parent_object_id = OBJECT_ID(N'[dbo].[sales]') AND referenced_object_id = OBJECT_ID('goods')
SELECT CASE WHEN OBJECT_ID('goods') IS NULL THEN 0 ELSE 1 END, CASE WHEN OBJECT_ID('dbo.GOODS', 'U') IS NULL THEN 0 ELSE 1 END, CASE WHEN OBJECT_ID('goods', 'P') IS NULL THEN 0 ELSE 1 END, CASE WHEN OBJECT_ID('nothing') IS NULL THEN 0 ELSE 1 END, CASE WHEN OBJECT_ID('goods_key', 'PK') IS NULL THEN 0 ELSE 1 END, CASE WHEN OBJECT_ID('goods_fair', 'C') IS NULL THEN 0 ELSE 1 END, CASE WHEN OBJECT_ID('goods_price', 'D') IS NULL THEN 0 ELSE 1 END, CASE WHEN OBJECT_ID('sales_good', 'F') IS NULL THEN 0 ELSE 1 END, CASE WHEN OBJECT_ID('goods_name', 'UQ') IS NULL THEN 0 ELSE 1 END
SELECT CASE WHEN OBJECT_ID(NULL) IS NULL THEN 0 ELSE 1 END, CASE WHEN OBJECT_ID('tempdb..#none') IS NULL THEN 0 ELSE 1 END, CASE WHEN OBJECT_ID('Cases.dbo.goods') IS NULL THEN 0 ELSE 1 END, CASE WHEN OBJECT_ID('sales_goods') IS NULL THEN 0 ELSE 1 END, CASE WHEN OBJECT_ID('other.goods') IS NULL THEN 0 ELSE 1 END
DECLARE @t nvarchar(20) = 'goods'; SELECT CASE WHEN OBJECT_ID(@t, 'U') = OBJECT_ID('goods') THEN 1 ELSE 0 END
IF OBJECT_ID('heap', 'U') IS NOT NULL DROP TABLE heap; IF OBJECT_ID('heap', 'U') IS NOT NULL DROP TABLE heap
SELECT COL_LENGTH('goods', 'name'), COL_LENGTH('goods', 'note'), COL_LENGTH('goods', 'id'), COL_LENGTH('goods', 'price'), COL_LENGTH('goods', 'none'), COL_LENGTH('none', 'id'), COL_LENGTH(N'dbo.goods', N'made'), COL_LENGTH('goods', 'photo')
IF COL_LENGTH('goods', 'size') IS NULL ALTER TABLE goods ADD size NVARCHAR(10) NOT NULL CONSTRAINT goods_size DEFAULT N'm'
IF COL_LENGTH('goods', 'size') IS NULL ALTER TABLE goods ADD size NVARCHAR(10) NULL
INSERT INTO goods(name) VALUES ('Pen'); SELECT name, price, size FROM goods
SELECT CASE WHEN DB_ID('Cases') IS NULL THEN 0 ELSE 1 END, DB_ID('master'), DB_ID('nothing'), CASE WHEN DB_ID() = DB_ID(N'cases') THEN 1 ELSE 0 END, DB_NAME()
SELECT name, database_id FROM sys.databases WHERE database_id < 5 ORDER BY database_id
SELECT COUNT(*) FROM master.sys.databases WHERE name IN ('master', 'Cases'); SELECT name FROM master..sysdatabases WHERE name = 'cases'; SELECT name FROM master.dbo.sysdatabases WHERE dbid = 1
SELECT OBJECTPROPERTY(OBJECT_ID('goods'), 'IsTable'), OBJECTPROPERTY(OBJECT_ID('goods'), 'IsProcedure'), OBJECTPROPERTY(OBJECT_ID('sales_good'), 'IsForeignKey'), OBJECTPROPERTY(OBJECT_ID('goods_key'), 'IsPrimaryKey'), OBJECTPROPERTY(OBJECT_ID('goods_key'), 'IsUserTable'), OBJECTPROPERTY(OBJECT_ID('none'), 'IsTable')
SELECT nothing FROM sys.tables
SELECT COUNT(*) FROM sys.tables a CROSS JOIN sys.tables b
CREATE TABLE sysdata (a int); INSERT INTO sysdata VALUES (1); SELECT a FROM sysdata; SELECT name FROM sys.tables WHERE name LIKE 'sys%'
