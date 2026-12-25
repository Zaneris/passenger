-- What a query makes of columns that are never NULL, of NULLs, and of rows that meet none.
CREATE TABLE teams (id int NOT NULL PRIMARY KEY, name varchar(20) NOT NULL, founded date NOT NULL, fee decimal(9,2) NOT NULL, open_ bit NOT NULL, code uniqueidentifier NOT NULL, paid money NOT NULL, share float NOT NULL)
CREATE TABLE players (id int NOT NULL PRIMARY KEY, team int NULL, name nvarchar(20) NOT NULL, goals smallint NOT NULL, born datetime NOT NULL)
INSERT INTO teams VALUES (1,'red','2001-02-03',1.5,1,'6F9619FF-8B86-D011-B42D-00C04FC964FF',2.5,0.5),(2,'blue','2002-03-04',2.5,0,'00000000-0000-0000-0000-000000000001',3.5,1.5)
INSERT INTO players VALUES (1,1,N'Ann',3,'1990-01-01'),(2,1,N'Bob',0,'1991-01-01'),(3,NULL,N'Cyd',7,'1992-01-01'),(4,9,N'Dee',1,'1993-01-01')
SELECT p.name, t.* FROM players p LEFT JOIN teams t ON p.team = t.id ORDER BY p.id
SELECT p.id, p.goals, p.born, t.name FROM players p RIGHT JOIN teams t ON p.team = t.id ORDER BY t.id, p.id
SELECT p.id, t.id FROM players p FULL JOIN teams t ON p.team = t.id ORDER BY p.id, t.id
SELECT a.id, b.id, c.id FROM teams a LEFT JOIN players b ON b.team = a.id LEFT JOIN players c ON c.id = b.id + 100 ORDER BY a.id, b.id
SELECT a.id, b.id FROM teams a LEFT JOIN (players b JOIN teams c ON c.id = b.team) ON b.team = a.id ORDER BY a.id, b.id
SELECT x.id, x.name FROM players p LEFT JOIN (SELECT id, name FROM teams) x ON x.id = p.team ORDER BY p.id
SELECT p.name, t.name, ISNULL(t.name, 'none'), COALESCE(t.fee, 0), t.fee + 1, CASE WHEN t.id IS NULL THEN 'no' ELSE 'yes' END FROM players p LEFT JOIN teams t ON p.team = t.id ORDER BY p.id
SELECT p.id FROM players p LEFT JOIN teams t ON p.team = t.id WHERE t.id IS NULL ORDER BY p.id
SELECT p.id FROM players p LEFT JOIN teams t ON p.team = t.id AND t.name = 'blue' ORDER BY p.id
SELECT t.name, COUNT(p.id), COUNT(*), SUM(p.goals), MAX(p.name) FROM teams t LEFT JOIN players p ON p.team = t.id GROUP BY t.name ORDER BY t.name
SELECT team, COUNT(*) FROM players GROUP BY team ORDER BY team
SELECT team, SUM(goals) FROM players GROUP BY team HAVING SUM(goals) > 2 ORDER BY 2
SELECT id FROM players WHERE team <> 1
SELECT id FROM players WHERE NOT (team = 1)
SELECT id FROM players WHERE team NOT IN (SELECT id FROM teams) ORDER BY id
SELECT id FROM teams WHERE id NOT IN (SELECT team FROM players)
SELECT id FROM players WHERE team = NULL
SELECT id, (SELECT name FROM teams WHERE id = p.team) FROM players p ORDER BY id
SELECT (SELECT name FROM teams)
SELECT (SELECT MAX(goals) FROM players WHERE id > 99), (SELECT COUNT(*) FROM players WHERE id > 99)
SELECT id FROM (SELECT id FROM teams UNION SELECT id FROM players) u ORDER BY id DESC
SELECT id, name FROM teams UNION ALL SELECT NULL, NULL
SELECT AVG(goals), AVG(CAST(goals AS decimal(5,2))), AVG(goals * 1.0) FROM players
SELECT COUNT(DISTINCT team), COUNT(team), COUNT(*) FROM players
SELECT MIN(team) FROM players WHERE team IS NULL
SELECT DISTINCT team FROM players ORDER BY team
SELECT TOP 1 name FROM players WHERE goals = (SELECT MAX(goals) FROM players)
SELECT p.name FROM players p, teams t WHERE p.team = t.id AND t.name = N'RED' ORDER BY p.name DESC
SELECT name FROM players WHERE name IN ('ann', N'BOB') ORDER BY name
SELECT id FROM players WHERE goals BETWEEN 1 AND 3 AND born >= '19900101' ORDER BY id
SELECT id FROM players WHERE born BETWEEN '1990-01-01' AND '1991-12-31' ORDER BY id
SELECT a.id, b.id FROM players a JOIN players b ON a.id < b.id AND a.team = b.team
SELECT id + goals AS total FROM players ORDER BY total DESC, id
SELECT goals % 2 AS odd, COUNT(*) FROM players GROUP BY goals % 2 ORDER BY odd
UPDATE players SET goals = goals + (SELECT COUNT(*) FROM teams) WHERE team IS NOT NULL; SELECT id, goals FROM players ORDER BY id
UPDATE players SET team = NULL, name = name + N'!' WHERE team = (SELECT MAX(team) FROM players); SELECT id, team, name FROM players ORDER BY id
DELETE FROM players WHERE NOT EXISTS (SELECT 1 FROM teams t WHERE t.id = players.team); SELECT id FROM players ORDER BY id
INSERT INTO players(id, team, name, goals, born) SELECT id + 10, id, name, 0, founded FROM teams; SELECT id, team, name, goals, born FROM players ORDER BY id
SELECT * FROM players p JOIN teams t ON t.id = p.team WHERE p.id = 11
