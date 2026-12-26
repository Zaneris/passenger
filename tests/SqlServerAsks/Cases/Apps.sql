-- What Windows Forms apps with a database of their own say to it, as their scripts and forms write it.
IF NOT EXISTS (SELECT name FROM sys.databases WHERE name = 'OtherDB')
 BEGIN
     CREATE DATABASE OtherDB;
 END
IF NOT EXISTS (SELECT name FROM sys.databases WHERE name = 'OtherDB') SELECT 'made again' ELSE SELECT 'there'
USE OtherDB
IF NOT EXISTS (SELECT * FROM sysobjects WHERE name='Members' AND xtype='U')
 BEGIN
     CREATE TABLE Members (
         MemberID INT IDENTITY(1,1) PRIMARY KEY,
         Username NVARCHAR(50) NOT NULL UNIQUE, -- Prevents duplicate usernames
         Email NVARCHAR(100) NOT NULL UNIQUE,   -- Prevents duplicate emails
         PasswordHash NVARCHAR(256) NOT NULL,
         CreatedAt DATETIME DEFAULT GETDATE()
     );
 END
IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'members') SELECT 'not there' ELSE SELECT 'there'
IF NOT EXISTS (SELECT * FROM sysobjects WHERE name='WorkLog' AND xtype='U') BEGIN CREATE TABLE WorkLog (LogID INT IDENTITY(1,1) PRIMARY KEY, Member NVARCHAR(100) NOT NULL, WorkedOn DATETIME NOT NULL, Hours DECIMAL(10, 2) DEFAULT 0, Status NVARCHAR(50) DEFAULT 'Pending'); END
INSERT INTO WorkLog (Member, WorkedOn, Hours, Status) VALUES ('Ann', '2025-01-15', 4.5, 'Done'), ('Ann', '2025-01-20', 2.0, 'Pending'), ('Bob', '2025-02-10', 0, 'Upcoming');
SELECT SUM(Hours) FROM WorkLog
UPDATE WorkLog SET Status = 'Pending' WHERE Status IS NULL; SELECT * FROM WorkLog
USE Cases
DROP DATABASE OtherDB
IF EXISTS (SELECT 1 FROM sys.databases WHERE name = 'OtherDB') SELECT 'there' ELSE SELECT 'gone'
CREATE TABLE users ( id int PRIMARY KEY IDENTITY(1,1), username VARCHAR(MAX) NULL, password VARCHAR (MAX) NULL, role VARCHAR (MAX) NULL, status VARCHAR(MAX) NULL, date DATE NULL )
INSERT INTO users (username, password, role, status, date) VALUES('main', 'secret1', 'Admin', 'Active', '2024-10-11' ) INSERT INTO users (username, password, role, status) VALUES('testing1', 'secret2', 'Cashier', 'Active')
SELECT COUNT(*) FROM users WHERE username = 'main' AND password = 'secret1'; SELECT COUNT(id) FROM users WHERE status = 'Active'; SELECT *FROM users
CREATE TABLE products ( id INT PRIMARY KEY IDENTITY(1,1), prod_id VARCHAR(MAX) NULL, prod_name VARCHAR(MAX) NULL, price FLOAT NULL, stock INT NULL, date_insert DATE NULL, )
INSERT INTO products (prod_id, prod_name, price, stock, date_insert) VALUES ('P1', 'Pen', '1.5', '10', '2024-10-18'), ('P2', 'Ink', '7.25', '3', '2024-10-19')
DECLARE @Quantity int = 4, @ProdId varchar(10) = 'P1'; UPDATE products SET stock = stock - @Quantity WHERE prod_id = @ProdId AND stock >= @Quantity; UPDATE products SET stock = stock - @Quantity WHERE prod_id = 'P2' AND stock >= @Quantity; SELECT prod_id, price, stock FROM products
CREATE TABLE orders ( id int PRIMARY KEY IDENTITY(1,1), qty INT NULL, total_price FLOAT NULL, order_date DATE NULL, ); ALTER TABLE ORDERS ADD customer_id INT NULL
INSERT INTO orders (customer_id, qty, total_price, order_date) VALUES (1, 2, 3, '2024-10-18'), (1, 1, 7.25, '2024-10-19'), (2, 5, 7.5, '2024-10-19')
SELECT SUM(total_price) FROM orders WHERE CAST(order_date AS DATE) = '2024-10-19'; SELECT MAX(customer_id) FROM orders; SELECT SUM(total_price) FROM orders WHERE customer_id = 9
ALTER TABLE orders DROP COLUMN qty; SELECT * FROM orders
CREATE TABLE entries ( id INT PRIMARY KEY IDENTITY(1,1), category NVARCHAR(100) NOT NULL, amount DECIMAL(18,2) NOT NULL, description NVARCHAR(MAX), old TEXT NULL, made DATE NOT NULL ); INSERT INTO entries (category, amount, made) VALUES ('Food', 12.5, GETDATE()), ('Food', 7, DATEADD(day,-1,GETDATE())), ('Travel', 100, '2020-01-01')
SELECT SUM(amount) FROM entries WHERE CONVERT(DATE,made)=DATEADD(day,DATEDIFF(day,0,GETDATE()),-1)
SELECT SUM(amount) FROM entries WHERE made >='2020-01-01' AND made <= '2020-12-31'
CREATE TABLE teams (Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY, name VARCHAR(50) NULL, wins INT NULL, points INT NULL); insert into teams(name,wins,points) values('Red','0','0') insert into teams(name,wins,points) values('Blue','2','6')
CREATE TABLE [dbo].[players] ([Id] INT IDENTITY (1, 1) NOT NULL, [name] VARCHAR (50) NULL, [shirt] INT NULL, [team] INT NULL, PRIMARY KEY CLUSTERED ([Id] ASC), CONSTRAINT [plays] FOREIGN KEY ([team]) REFERENCES [dbo].[teams] ([Id]))
insert into players(name,shirt,team)values('Ann','7',(select id from teams where name='Red'))
insert into players(name,shirt,team)values('Bob','8',(select id from teams where name='Nobody'));select name,shirt,team from players order by name
select shirt,team from players where shirt='7'and team=(select id from teams where name='Red')
CREATE TABLE games (Id INT IDENTITY(1,1) PRIMARY KEY, home INT NULL, away INT NULL, played INT NULL); insert into games(home,away,played)values((select id from teams where name='Red'),(select id from teams where name='Blue'),'0')
select (select name from teams where id=home), (select name from teams where id=away) from games where played='0' order by id
CREATE TABLE goals (Id INT IDENTITY(1,1) PRIMARY KEY, game INT, minute INT, player INT); insert into goals(game,minute,player)values((select id from games where home=(select id from teams where name='Red') and away=(select id from teams where name='Blue')),'12',(select id from players where name='Ann' and shirt='7')); select game, minute, player from goals
update teams set wins = wins + '1' where name='Red'; update teams set points=points + '3' where name='Red'; select * from teams order by name
Select * from teams where name like '%u%'
CREATE TABLE accounts (id_User int, Level int, Balance money, AccountID varchar(20)); INSERT INTO accounts (id_User, Level, AccountID) VALUES ('5','1','Ab10cD'); UPDATE accounts set Balance='12.50' WHERE AccountID='Ab10cD'; select * from accounts where AccountID='Ab10cD'and Level='1'
SELECT players.Id, players.name, teams.name FROM players INNER JOIN teams ON players.team = teams.Id ORDER BY teams.name DESC
SELECT YEAR(orders.order_date) AS OrderYear, SUM(orders.total_price * 2) AS Extended, (teams.name + ' ' + 'x') AS FullName FROM orders INNER JOIN teams ON orders.customer_id = teams.Id GROUP BY YEAR(orders.order_date), (teams.name + ' ' + 'x') ORDER BY FullName
SELECT DATEPART(q, order_date) AS OrderQuarter, COUNT(*) FROM orders GROUP BY DATEPART(q, order_date)
SELECT TOP 1 name FROM teams ORDER BY LEN(name) DESC, name DESC
SELECT CAST(SCOPE_IDENTITY() AS INT)
SELECT id, ISNULL(username + ' ' + role, 'ID: ' + CAST(id AS VARCHAR)) AS shown FROM users ORDER BY username
DROP TABLE users; SELECT * FROM users
