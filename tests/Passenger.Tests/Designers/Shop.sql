CREATE TABLE dbo.Customers (
    CustomerID nchar(5) NOT NULL CONSTRAINT PK_Customers PRIMARY KEY, CompanyName nvarchar(40) NOT NULL, ContactName nvarchar(30) NULL, ContactTitle nvarchar(30) NULL, Address nvarchar(60) NULL, City nvarchar(15) NULL,
    Region nvarchar(15) NULL, PostalCode nvarchar(10) NULL, Country nvarchar(15) NULL, Phone nvarchar(24) NULL, Fax nvarchar(24) NULL)
GO
CREATE TABLE dbo.Orders (
    OrderID int IDENTITY(10248, 1) NOT NULL CONSTRAINT PK_Orders PRIMARY KEY, CustomerID nchar(5) NULL CONSTRAINT FK_Orders_Customers REFERENCES dbo.Customers (CustomerID), EmployeeID int NULL, OrderDate datetime NULL,
    RequiredDate datetime NULL, ShippedDate datetime NULL, ShipVia int NULL, Freight money NULL CONSTRAINT DF_Orders_Freight DEFAULT (0), ShipName nvarchar(40) NULL, ShipAddress nvarchar(60) NULL, ShipCity nvarchar(15) NULL,
    ShipRegion nvarchar(15) NULL, ShipPostalCode nvarchar(10) NULL, ShipCountry nvarchar(15) NULL)
GO
CREATE INDEX CustomerID ON dbo.Orders (CustomerID)
GO
CREATE SCHEMA SalesLT
GO
CREATE TABLE SalesLT.SalesOrderDetail (
    SalesOrderID int NOT NULL, SalesOrderDetailID int IDENTITY(1, 1) NOT NULL, OrderQty smallint NOT NULL, ProductID int NOT NULL, UnitPrice money NOT NULL, UnitPriceDiscount money NOT NULL DEFAULT (0), LineTotal numeric(38, 6) NOT NULL,
    CONSTRAINT PK_SalesOrderDetail PRIMARY KEY (SalesOrderID, SalesOrderDetailID))
GO
INSERT INTO dbo.Customers (CustomerID, CompanyName, ContactName, City, Country) VALUES (N'ZLUTY', N'Žlutý kůň', N'Jan Novák', N'Praha', N'Česko'), (N'BERG ', N'Bergs', NULL, N'Luleå', N'Sverige')
GO
INSERT INTO dbo.Orders (CustomerID, EmployeeID, OrderDate, Freight, ShipName) VALUES (N'ZLUTY', 1, '2024-05-06T07:08:09.123', 32.38, N'Žlutý kůň')
GO
INSERT INTO SalesLT.SalesOrderDetail (SalesOrderID, OrderQty, ProductID, UnitPrice, UnitPriceDiscount, LineTotal) VALUES (10248, 2, 7, 19.99, 0, 39.98)
GO
CREATE TABLE SalesLT.Orders (
    OrderID int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Orders PRIMARY KEY, CustomerID nchar(5) NOT NULL CONSTRAINT FK_Orders_Customers REFERENCES dbo.Customers (CustomerID), Kept int NULL CONSTRAINT FK_Orders_Kept REFERENCES dbo.Orders (OrderID))
GO
CREATE INDEX CustomerID ON SalesLT.Orders (CustomerID)
GO
INSERT INTO SalesLT.Orders (CustomerID, Kept) VALUES (N'BERG ', 10248), (N'BERG ', NULL)
GO
CREATE PROCEDURE SalesLT.Counted AS SELECT COUNT(*) FROM Orders
GO
CREATE TRIGGER SalesLT.Followed ON SalesLT.Orders AFTER DELETE AS UPDATE dbo.Customers SET Fax = N'none' WHERE CustomerID IN (SELECT CustomerID FROM deleted)
