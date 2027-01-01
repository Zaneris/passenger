-- An index that passes over a row whose key is there already, which nothing here does (SqlServerAsks --file).
GO
CREATE TABLE Once (id int NOT NULL, name varchar(10));
CREATE UNIQUE INDEX UX_once ON Once(id) WITH (IGNORE_DUP_KEY = ON);
INSERT INTO Once VALUES (1, 'one'), (1, 'other'), (2, 'two')
GO
