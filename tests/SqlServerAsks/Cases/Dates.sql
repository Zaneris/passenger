SELECT CAST('2024-13-01' AS date)
SELECT CAST('2024-02-30' AS datetime)
SELECT CAST('2024-02-30' AS datetime2)
SELECT CAST('nonsense' AS datetime)
SELECT CAST('01/02/2024' AS date), CAST('1/2/24' AS date), CAST('2024/01/02' AS date), CAST('20240102' AS date), CAST('2024-01-02' AS date), CAST('02-01-2024' AS date), CAST('01.02.2024' AS date)
SELECT CAST('Jan 2 2024' AS date), CAST('January 2, 2024' AS date), CAST('2 January 2024' AS date), CAST('2 Jan 2024' AS date), CAST('2024 Jan 2' AS date), CAST('Jan 2024' AS date)
SELECT CAST('13/02/2024' AS date)
SELECT CAST('13/02/2024' AS datetime)
SELECT CAST('2024-01-02 03:04:05' AS datetime), CAST('2024-01-02T03:04:05' AS datetime), CAST('2024-01-02 03:04:05.997' AS datetime), CAST('2024-01-02 03:04' AS datetime), CAST('20240102 03:04' AS datetime), CAST('2024-01-02 3:04 PM' AS datetime), CAST('2024-01-02 3PM' AS datetime), CAST('2024-01-02 12:30 AM' AS datetime)
SELECT CAST('2024-01-02 03:04:05.1234567' AS datetime2), CAST('2024-01-02T03:04:05.1234567' AS datetime2(3)), CAST('2024-01-02' AS datetime2(0)), CAST('2024-01-02 03:04:05.5' AS datetime2(0)), CAST('12:34' AS datetime2(0))
SELECT CAST('2024-01-02 03:04:05.1234567' AS datetime)
SELECT CAST('2024-01-01T00:00:00.999' AS datetime), CAST('2024-01-01T00:00:00.994' AS datetime), CAST('2024-01-01T00:00:00.995' AS datetime), CAST('2024-01-01T00:00:00.998' AS datetime), CAST('2024-01-01T00:00:00.001' AS datetime), CAST('2024-01-01T00:00:00.002' AS datetime)
SELECT CAST('' AS date), CAST('' AS datetime), CAST('12:34' AS datetime), CAST('12:34:56' AS time), CAST('3 PM' AS time(0)), CAST('2024-01-02 03:04:05' AS time(3)), CAST('' AS time)
SELECT CAST('1752-12-31' AS datetime)
SELECT CAST('1752-12-31' AS date), CAST('0001-01-01' AS date), CAST('9999-12-31' AS date), CAST('1753-01-01' AS datetime), CAST('9999-12-31 23:59:59.997' AS datetime)
SELECT CAST(0 AS datetime), CAST(45000 AS datetime), CAST(45000.5 AS datetime), CAST(-1 AS datetime), CAST(1.25e0 AS datetime)
SELECT CAST(45000 AS date)
SELECT CAST(CAST('2024-05-06T07:08:09' AS datetime) AS int), CAST(CAST('2024-05-06T18:08:09' AS datetime) AS int), CAST(CAST('2024-05-06T07:08:09' AS datetime) AS float), CAST(CAST('2024-05-06T12:00:00' AS datetime) AS decimal(10,2))
SELECT CAST(CAST('2024-05-06T07:08:09.997' AS datetime) AS date), CAST(CAST('2024-05-06T07:08:09.997' AS datetime) AS time), CAST(CAST('2024-05-06T07:08:09.997' AS datetime) AS time(0)), CAST(CAST('2024-05-06T07:08:09.997' AS datetime) AS datetime2), CAST(CAST('2024-05-06' AS date) AS datetime), CAST(CAST('07:08' AS time) AS datetime), CAST(CAST('2024-05-06T07:08:29.998' AS datetime) AS smalldatetime), CAST(CAST('2024-05-06T07:08:30' AS datetime) AS smalldatetime)
SELECT CAST(CAST('2024-05-06T07:08:09.1234567' AS datetime2) AS datetime), CAST(CAST('2024-05-06T07:08:09.1234567' AS datetime2) AS datetime2(3)), CAST(CAST('2024-05-06T23:59:59.9999999' AS datetime2) AS datetime2(0)), CAST(CAST('2024-05-06T23:59:59.9999999' AS datetime2) AS date), CAST(CAST('23:59:59.9999999' AS time) AS time(0))
SELECT CAST(CAST('0001-01-01' AS date) AS datetime)
SELECT CONVERT(varchar,CAST('2024-05-06T07:08:09.123' AS datetime)), CONVERT(varchar,CAST('2024-05-16T17:08:09' AS datetime)), CONVERT(varchar,CAST('2024-05-06' AS date)), CONVERT(varchar,CAST('07:08:09.12' AS time(3))), CONVERT(varchar,CAST('2024-05-06T07:08:09.123' AS datetime2)), CONVERT(varchar,CAST('2024-05-06T07:08:09' AS smalldatetime)), CONVERT(varchar,CAST('2024-05-06T00:08:09' AS datetime))
SELECT CONVERT(varchar,CAST('2024-05-06T17:08:09.123' AS datetime),1), CONVERT(varchar,CAST('2024-05-06T17:08:09.123' AS datetime),3), CONVERT(varchar,CAST('2024-05-06T17:08:09.123' AS datetime),101), CONVERT(varchar,CAST('2024-05-06T17:08:09.123' AS datetime),102), CONVERT(varchar,CAST('2024-05-06T17:08:09.123' AS datetime),103), CONVERT(varchar,CAST('2024-05-06T17:08:09.123' AS datetime),104), CONVERT(varchar,CAST('2024-05-06T17:08:09.123' AS datetime),105), CONVERT(varchar,CAST('2024-05-06T17:08:09.123' AS datetime),106)
SELECT CONVERT(varchar,CAST('2024-05-06T17:08:09.123' AS datetime),107), CONVERT(varchar,CAST('2024-05-06T17:08:09.123' AS datetime),108), CONVERT(varchar,CAST('2024-05-06T17:08:09.123' AS datetime),109), CONVERT(varchar,CAST('2024-05-06T17:08:09.123' AS datetime),110), CONVERT(varchar,CAST('2024-05-06T17:08:09.123' AS datetime),111), CONVERT(varchar,CAST('2024-05-06T17:08:09.123' AS datetime),112), CONVERT(varchar,CAST('2024-05-06T17:08:09.123' AS datetime),113), CONVERT(varchar,CAST('2024-05-06T17:08:09.123' AS datetime),114)
SELECT CONVERT(varchar,CAST('2024-05-06T17:08:09.123' AS datetime),120), CONVERT(varchar,CAST('2024-05-06T17:08:09.123' AS datetime),121), CONVERT(varchar,CAST('2024-05-06T17:08:09.123' AS datetime),126), CONVERT(varchar(10),CAST('2024-05-06T17:08:09.123' AS datetime),120), CONVERT(varchar(5),CAST('2024-05-06T17:08:09.123' AS datetime),108), CONVERT(varchar,CAST('2024-05-06' AS date),103), CONVERT(varchar,CAST('2024-05-06T17:08:09.1234567' AS datetime2),121), CONVERT(varchar,CAST('2024-05-06T17:08:09.1234567' AS datetime2),120)
SELECT CONVERT(datetime,'06/05/2024',103), CONVERT(date,'06.05.2024',104), CONVERT(date,'05/06/2024',101), CONVERT(date,'20240506',112), CONVERT(datetime,'2024-05-06 17:08:09',120), CONVERT(date,'2024-05-06T00:00:00',126)
SELECT CONVERT(date,'25/12/2024',101)
SELECT DATEDIFF(year,'2023-12-31','2024-01-01'), DATEDIFF(month,'2024-01-31','2024-02-01'), DATEDIFF(day,'2024-01-01T23:59','2024-01-02T00:01'), DATEDIFF(hour,'2024-01-01T01:59','2024-01-01T02:01'), DATEDIFF(minute,'2024-01-01T00:00:59','2024-01-01T00:01:00'), DATEDIFF(second,'2024-01-01','2024-01-02'), DATEDIFF(week,'2024-01-06','2024-01-07'), DATEDIFF(quarter,'2024-03-31','2024-04-01'), DATEDIFF(millisecond,'2024-01-01T00:00:00','2024-01-01T00:00:01.123')
SELECT DATEDIFF(day,'2024-01-02','2024-01-01'), DATEDIFF(day,0,'2024-01-01'), DATEDIFF(yy,'2020-01-01','2024-01-01'), DATEDIFF(dd,'2020-01-01','2024-01-01'), DATEDIFF(day,NULL,'2024-01-01'), DATEDIFF(day,CAST('2024-01-01' AS date),CAST('2024-03-01' AS date))
SELECT DATEDIFF(second,'1900-01-01','2024-01-01')
SELECT DATEADD(month,1,'2024-01-31'), DATEADD(month,-1,'2024-03-31'), DATEADD(year,1,'2024-02-29'), DATEADD(day,1,CAST('2024-02-28' AS date)), DATEADD(hour,25,CAST('2024-02-28' AS datetime2(0))), DATEADD(day,-1,0), DATEADD(week,1,CAST('2024-01-01' AS datetime)), DATEADD(quarter,1,CAST('2024-11-30' AS date)), DATEADD(day,1.9,CAST('2024-01-01' AS date))
SELECT DATEADD(day,DATEDIFF(day,0,CAST('2024-05-06T07:08:09' AS datetime)),0), DATEADD(day,DATEDIFF(day,0,CAST('2024-05-06T07:08:09' AS datetime)),-1), DATEADD(month,DATEDIFF(month,0,CAST('2024-05-06' AS datetime)),0)
SELECT DATEADD(hour,1,CAST('2024-01-01' AS date))
SELECT DATEADD(millisecond,2,CAST('2024-01-01' AS datetime)), DATEADD(second,30,CAST('07:08' AS time(0))), DATEADD(minute,1,CAST('2024-01-01T00:00:30' AS smalldatetime))
SELECT DATEADD(year,9000,CAST('2024-01-01' AS datetime))
SELECT YEAR('2024-05-06'), MONTH('2024-05-06'), DAY('2024-05-06'), YEAR(0), DATEPART(year,CAST('2024-05-06T17:08:09.123' AS datetime)), DATEPART(month,'2024-05-06'), DATEPART(day,'2024-05-06'), DATEPART(hour,'2024-05-06T17:08'), DATEPART(minute,'2024-05-06T17:08'), DATEPART(second,'2024-05-06T17:08:09'), DATEPART(millisecond,CAST('2024-05-06T17:08:09.123' AS datetime))
SELECT DATEPART(weekday,'2024-05-06'), DATEPART(weekday,'2024-05-05'), DATEPART(dayofyear,'2024-12-31'), DATEPART(week,'2024-01-07'), DATEPART(week,'2024-12-31'), DATEPART(iso_week,'2024-12-31'), DATEPART(iso_week,'2021-01-01'), DATEPART(quarter,'2024-05-06')
SELECT DATENAME(month,'2024-05-06'), DATENAME(weekday,'2024-05-06'), DATENAME(year,'2024-05-06'), DATENAME(day,'2024-05-06'), EOMONTH('2024-02-10'), EOMONTH('2024-01-31',1), DATEFROMPARTS(2024,2,29)
SELECT CAST('2024-05-06' AS datetime)+1, CAST('2024-05-06' AS datetime)-1.5, CAST('2024-05-06' AS datetime)-CAST('2024-05-01' AS datetime)
SELECT CAST('2024-05-06' AS date)+1
SELECT CASE WHEN CAST('2024-05-06' AS date)='2024-05-06' THEN 1 ELSE 0 END, CASE WHEN CAST('2024-05-06T00:00:01' AS datetime)>CAST('2024-05-06' AS date) THEN 1 ELSE 0 END, CASE WHEN CAST('2024-05-06T00:00:00.123' AS datetime)=CAST('2024-05-06T00:00:00.123' AS datetime2) THEN 1 ELSE 0 END, CASE WHEN CAST('2024-05-06' AS datetime)='05/06/2024' THEN 1 ELSE 0 END, CASE WHEN '2024-05-06'<CAST('2024-05-07' AS date) THEN 1 ELSE 0 END
SELECT MAX(x), MIN(x) FROM (VALUES (CAST('2024-01-01' AS date)),('2023-01-01')) v(x)
SELECT ISDATE('2024-05-06'), ISDATE('2024-13-06'), ISDATE('x')
SELECT 'on '+CAST('2024-05-06' AS datetime)
SELECT 'on '+CONVERT(varchar(10),CAST('2024-05-06' AS datetime),103)
SELECT CASE WHEN ABS(DATEDIFF(second,GETDATE(),SYSDATETIME()))<2 THEN 1 ELSE 0 END, CASE WHEN CURRENT_TIMESTAMP>'2020-01-01' THEN 1 ELSE 0 END, CASE WHEN CAST(GETDATE() AS date)>'2020-01-01' THEN 1 ELSE 0 END
SELECT CONVERT(varchar,CAST(1.0 AS float)), CONVERT(varchar,CAST(1234567.891 AS float)), CONVERT(varchar,CAST(0.1 AS float)), CONVERT(varchar,CAST(1e100 AS float)), CONVERT(varchar,CAST(1234.5 AS money)), CONVERT(varchar,CAST(1234567.8912 AS money)), CONVERT(varchar,CAST(1234567.8912 AS money),1), CONVERT(varchar,CAST(1234567.8912 AS money),2), CONVERT(varchar,CAST(0.1 AS real)), CONVERT(varchar,CAST(123456 AS float)), CONVERT(varchar,CAST(0.000012 AS float)), CONVERT(varchar,CAST(-0.5 AS float))
SELECT CONVERT(varchar,1.50), CONVERT(varchar,CAST(1.5 AS decimal(9,4))), CONVERT(varchar,0.5), CONVERT(varchar,-0.5), CONVERT(varchar,CAST(1 AS bit)), CONVERT(varchar(20),0x4142), CONVERT(varchar(20),0x4142,1), CONVERT(varchar(20),0x4142,2)
-- The last ticks of a day, in the types that hold none of them, and long runs of digits that are no day.
SELECT CAST(CAST('2025-01-31 23:59:59.9999999' AS datetime2) AS datetime) a, CAST(CAST('2025-01-31 23:59:59.9983' AS datetime2) AS datetime) b, CAST(CAST('2025-01-31 23:59:59.99833' AS datetime2) AS datetime) c, CAST(CAST('1899-12-31 23:59:59.9999999' AS datetime2) AS datetime) d, CAST(CAST('1753-01-01 23:59:59.9999999' AS datetime2) AS datetime) e, CAST(CAST('1899-12-31 23:59:59.99' AS datetime2) AS datetime) f
SELECT CAST(CAST('9999-12-31 23:59:59.9999999' AS datetime2) AS datetime)
SELECT CAST(CAST('9999-12-31 23:59:59.997' AS datetime2) AS datetime) a, CAST(CAST('9999-12-31 23:59:59.998' AS datetime2) AS datetime) b
CREATE TABLE lasts (d datetime, s smalldatetime, x date); INSERT INTO lasts SELECT CAST('2025-02-28 23:59:59.9999999' AS datetime2), CAST('2025-02-28 23:59:59.9999999' AS datetime2), CAST('2025-02-28 23:59:59.9999999' AS datetime2); SELECT * FROM lasts
SELECT CAST(CAST('2025-01-31 23:59:59.9999999' AS datetime2) AS datetime2(3)) a, CAST(CAST('2025-01-31 23:59:59.9999999' AS datetime2) AS datetime2(0)) b, CAST(CAST('2025-01-31 23:59:59.9999999' AS datetime2) AS time(3)) c, CAST(CAST('23:59:59.9999999' AS time) AS datetime) d, CAST(CAST('23:59:59.9999999' AS time) AS smalldatetime) e, CAST(CAST('2025-01-31 23:59:59.997' AS datetime) AS smalldatetime) f, CAST(CAST('2025-01-31 23:59:29.998' AS datetime2) AS smalldatetime) g, CAST(CAST('2025-01-31 23:59:29.9999999' AS datetime2) AS smalldatetime) h
SELECT ISDATE('5551234567') a, ISDATE('20240131120000') b, ISDATE('99999999999999999999') c, ISDATE('12345678') d, ISDATE('1/99999999999/2020') e, ISDATE('20240131') f, ISDATE('2024') g, ISDATE('202401') h, ISDATE('20241') i, ISDATE('Jan 99999999999 2020') j
SELECT TRY_CAST('20240131120000' AS datetime) a, TRY_CAST('5551234567' AS date) b, TRY_CAST('5551234567' AS datetime2) c, TRY_CONVERT(datetime, '5551234567', 103) d, TRY_CAST('5551234567' AS smalldatetime) e, TRY_CAST('5551234567' AS time) f
SELECT CAST('20240131120000' AS datetime)
SELECT CAST('5551234567' AS date)
SELECT CAST('5551234567' AS smalldatetime)
SELECT CAST(CAST('2025-01-31 23:59:29.998' AS datetime2) AS smalldatetime) a, CAST(CAST('2025-01-31 23:59:29.9983333' AS datetime2) AS smalldatetime) b, CAST(CAST('2025-01-31 23:59:29.999' AS datetime2) AS smalldatetime) c, CAST(CAST('2025-01-31 23:59:30' AS datetime2) AS smalldatetime) d, CAST(CAST('23:59:29.9999999' AS time) AS smalldatetime) e, CAST(CAST('2025-01-31 23:59:29.997' AS datetime) AS smalldatetime) f, CAST(CAST('2025-01-31 23:59:29.999' AS datetime) AS smalldatetime) g, CAST('2025-01-31 23:59:29.998' AS smalldatetime) h, CAST('2025-01-31 23:59:29.999' AS smalldatetime) i
SELECT CAST('9999-12-31 23:59:59.999' AS datetime)
SELECT CAST('9999-12-31 23:59:59.998' AS datetime)
SELECT CAST('2025-12-31 23:59:59.999' AS datetime) a, CAST('2025-12-31 23:59:59.998' AS datetime) b, CAST('2024-02-28 23:59:59.999' AS datetime) c
SELECT CAST('2025-12-31 23:59:59.9999999' AS datetime)
SELECT DATEADD(ms, 2, CAST('9999-12-31 23:59:59.997' AS datetime))
SELECT DATEADD(ms, 1, CAST('2025-12-31 23:59:59.997' AS datetime)) a, DATEADD(ms, 2, CAST('2025-12-31 23:59:59.997' AS datetime)) b, DATEADD(ms, 3, CAST('2025-12-31 23:59:59.997' AS datetime)) c, DATEADD(ms, -1, CAST('2025-12-31' AS datetime)) d, DATEADD(ms, -2, CAST('2025-12-31' AS datetime)) e, DATEADD(ms, -3, CAST('2025-12-31' AS datetime)) f
SELECT CAST(CAST('9999-12-31 23:59:59.9999999' AS datetime2) AS datetime2(3))
SELECT CAST(CAST('9999-12-31 23:59:59.9999999' AS datetime2) AS datetime2(0))
SELECT CAST(CAST('2079-06-06 23:59:30' AS datetime2) AS smalldatetime)
-- Moments of several types and precisions beside one another.
CREATE TABLE moments (id int, d datetime, d2 datetime2(3), d7 datetime2, d0 datetime2(0), s smalldatetime, da date, t0 time(0), t7 time); INSERT INTO moments VALUES (1, '2024-02-29 23:59:59.997', '2024-02-29 23:59:59.997', '2024-02-29 23:59:59.997', '2024-02-29 23:59:59', '2024-02-29 23:59', '2024-02-29', '23:59:59', '23:59:59.997')
SELECT CASE WHEN d = d2 THEN 1 ELSE 0 END a, CASE WHEN d = d7 THEN 1 ELSE 0 END b, CASE WHEN d2 = d7 THEN 1 ELSE 0 END c, CASE WHEN d0 < d2 THEN 1 ELSE 0 END e, CASE WHEN d2 > d THEN 1 ELSE 0 END f, CASE WHEN d0 = s THEN 1 ELSE 0 END g, CASE WHEN t0 < t7 THEN 1 ELSE 0 END h, CASE WHEN da < d THEN 1 ELSE 0 END i FROM moments
SELECT CASE WHEN d2 = '2024-02-29 23:59:59.9970001' THEN 1 ELSE 0 END a, CASE WHEN d0 = '2024-02-29 23:59:59.4' THEN 1 ELSE 0 END b, CASE WHEN t0 = '23:59:59.4' THEN 1 ELSE 0 END c, CASE WHEN d = '2024-02-29 23:59:59.998' THEN 1 ELSE 0 END e, CASE WHEN s = '2024-02-29 23:59:10' THEN 1 ELSE 0 END f, CASE WHEN da = '2024-02-29 10:00' THEN 1 ELSE 0 END g FROM moments
SELECT CASE WHEN 1 = 1 THEN d ELSE d2 END a, COALESCE(d0, d7) b, COALESCE(d0, d) c, COALESCE(s, d) e, COALESCE(da, d) f, COALESCE(da, s) g, COALESCE(da, d0) h, COALESCE(t0, t7) i, ISNULL(d0, d7) j FROM moments
SELECT d a FROM moments UNION ALL SELECT d2 FROM moments
SELECT d0 a FROM moments UNION ALL SELECT d FROM moments
SELECT da a FROM moments UNION ALL SELECT d FROM moments
SELECT COALESCE(da, t0) a FROM moments
SELECT CASE WHEN t0 = d THEN 1 ELSE 0 END FROM moments
SELECT CASE WHEN d = 45350 THEN 1 ELSE 0 END FROM moments
SELECT COALESCE(d0, '2024-01-01 10:00:00.6') a, CASE WHEN 1 = 0 THEN d0 ELSE '2024-01-01 10:00:00.6' END b, CASE WHEN 1 = 0 THEN da ELSE '2024-01-01 10:00:00.6' END c, CASE WHEN 1 = 0 THEN d ELSE '2024-01-01' END e FROM moments
SELECT CAST(d AS datetime2) a, CAST(d AS datetime2(3)) b, CAST(d AS time) c, CAST(d AS time(0)) e, CAST(d7 AS time(0)) f, CAST(d AS varchar(40)) g, CAST(d7 AS varchar(40)) h, CAST(t7 AS varchar(40)) i, CAST(s AS varchar(40)) j, CAST(da AS varchar(40)) k, CAST(d0 AS nvarchar(40)) l FROM moments
SELECT MAX(d2) a, MIN(d0) b, COUNT(DISTINCT d) c FROM moments
SELECT CAST('yes' AS bit)
SELECT CASE WHEN CAST(1 AS bit) = 'true' THEN 1 ELSE 0 END a, CASE WHEN CAST(1 AS bit) = 1 THEN 1 ELSE 0 END b, CASE WHEN CAST(1 AS bit) = 2 THEN 1 ELSE 0 END c
SELECT CASE WHEN 1.10 = '1.1' THEN 1 ELSE 0 END a, CASE WHEN 1.1e0 = '1.10' THEN 1 ELSE 0 END b, CASE WHEN 10 = '10 ' THEN 1 ELSE 0 END c, CASE WHEN 0.1e0 + 0.2e0 = 0.3e0 THEN 1 ELSE 0 END e, CASE WHEN CAST(0.1 AS real) = 0.1 THEN 1 ELSE 0 END f, CASE WHEN CAST(0.1 AS real) = CAST(0.1 AS float) THEN 1 ELSE 0 END g, CASE WHEN CAST(1.23 AS money) = 1.23 THEN 1 ELSE 0 END h, CASE WHEN CAST(1.23 AS money) = 1.23e0 THEN 1 ELSE 0 END i
SELECT CASE WHEN t0 = s THEN 1 ELSE 0 END FROM moments
SELECT CASE WHEN t0 < d7 THEN 1 ELSE 0 END FROM moments
SELECT CASE WHEN t0 = da THEN 1 ELSE 0 END FROM moments
SELECT 1 FROM moments WHERE t0 IN (d)
SELECT 1 FROM moments WHERE d0 IN ('2024-02-29 23:59:59.4', '2024-02-29 23:59:58.6')
SELECT 1 FROM moments WHERE d0 IN ('2024-02-29 23:59:59.0', '2024-02-29 23:59:58.6')
SELECT 1 FROM moments WHERE d0 BETWEEN '2024-02-29 23:59:59.1' AND '2024-02-29 23:59:59.9'
SELECT 1 FROM moments WHERE d2 IN (SELECT d FROM moments)
SELECT 1 FROM moments WHERE d0 IN (SELECT CAST(d AS smalldatetime) FROM moments)
SELECT 1 FROM moments a JOIN moments b ON a.d2 = b.d
SELECT CASE d2 WHEN d THEN 1 ELSE 0 END, NULLIF(d2, d) n FROM moments
SELECT COALESCE(d0, s) a, COALESCE(d2, s) b, COALESCE(d0, t7) c, COALESCE(s, t7) e, COALESCE(d, t7) f FROM moments
SELECT COALESCE(d, '2024-01-01 10:00:00.1234567') FROM moments
SELECT CASE WHEN 1 = 0 THEN d2 ELSE '2024-01-01 10:00:00.1236' END a, CASE WHEN 1 = 0 THEN t0 ELSE '10:00:00.6' END b FROM moments
SELECT t0 a FROM moments UNION SELECT d FROM moments
SELECT d a FROM moments UNION SELECT s FROM moments
SELECT CASE WHEN GETDATE() > t0 THEN 1 ELSE 0 END FROM moments
-- Each style of CONVERT for each type of a moment, and the parts of one that it has.
SELECT LTRIM(CAST('2024-01-01' AS date)) a, LTRIM(CAST('2024-01-01' AS datetime)) b, LTRIM(CAST('2024-01-01' AS smalldatetime)) c, LTRIM(CAST('2024-01-01' AS datetime2)) d, LTRIM(CAST('2024-01-01' AS datetime2(0))) e, LTRIM(CAST('10:00' AS time)) f, LTRIM(CAST('10:00' AS time(0))) g, LTRIM(CAST('00000000-0000-0000-0000-000000000001' AS uniqueidentifier)) h
SELECT LEN(0x4100) a, LEN(CAST('2024-01-01' AS datetime)) b, LEN(1.50) c, LEN(CAST(1.5 AS money)) d, UPPER(CAST('2024-01-01' AS datetime)) e, REVERSE(123) f, LEN(1e0/3) g
SELECT CONVERT(varchar(30), CAST('10:11:12.5' AS time(1)), 0) a, CONVERT(varchar(30), CAST('10:11:12.5' AS time(1)), 8) b, CONVERT(varchar(30), CAST('10:11:12.5' AS time(1)), 100) c, CONVERT(varchar(30), CAST('10:11:12.5' AS time(1)), 109) d, CONVERT(varchar(30), CAST('10:11:12.5' AS time(1)), 114) e, CONVERT(varchar(30), CAST('10:11:12.5' AS time(1)), 120) f, CONVERT(varchar(30), CAST('10:11:12.5' AS time(1)), 121) g, CONVERT(varchar(30), CAST('10:11:12.5' AS time(1)), 126) h, CONVERT(varchar(30), CAST('10:11:12.5' AS time(1)), 113) i, CONVERT(varchar(30), CAST('10:11:12.5' AS time(1)), 127) j
SELECT CONVERT(varchar(30), CAST('2024-02-29' AS date), 0) a, CONVERT(varchar(30), CAST('2024-02-29' AS date), 100) b, CONVERT(varchar(30), CAST('2024-02-29' AS date), 109) c, CONVERT(varchar(30), CAST('2024-02-29' AS date), 113) d, CONVERT(varchar(30), CAST('2024-02-29' AS date), 120) e, CONVERT(varchar(30), CAST('2024-02-29' AS date), 121) f, CONVERT(varchar(30), CAST('2024-02-29' AS date), 126) g, CONVERT(varchar(30), CAST('2024-02-29' AS date), 23) h, CONVERT(varchar(30), CAST('2024-02-29' AS date), 107) i
SELECT CONVERT(varchar(30), CAST('10:11' AS time(1)), 1)
SELECT CONVERT(varchar(30), CAST('10:11' AS time(1)), 2)
SELECT CONVERT(varchar(30), CAST('10:11' AS time(1)), 3)
SELECT CONVERT(varchar(30), CAST('10:11' AS time(1)), 4)
SELECT CONVERT(varchar(30), CAST('10:11' AS time(1)), 5)
SELECT CONVERT(varchar(30), CAST('10:11' AS time(1)), 6)
SELECT CONVERT(varchar(30), CAST('10:11' AS time(1)), 7)
SELECT CONVERT(varchar(30), CAST('10:11' AS time(1)), 10)
SELECT CONVERT(varchar(30), CAST('10:11' AS time(1)), 11)
SELECT CONVERT(varchar(30), CAST('10:11' AS time(1)), 12)
SELECT CONVERT(varchar(30), CAST('10:11' AS time(1)), 101)
SELECT CONVERT(varchar(30), CAST('10:11' AS time(1)), 102)
SELECT CONVERT(varchar(30), CAST('10:11' AS time(1)), 103)
SELECT CONVERT(varchar(30), CAST('10:11' AS time(1)), 104)
SELECT CONVERT(varchar(30), CAST('10:11' AS time(1)), 105)
SELECT CONVERT(varchar(30), CAST('10:11' AS time(1)), 106)
SELECT CONVERT(varchar(30), CAST('10:11' AS time(1)), 107)
SELECT CONVERT(varchar(30), CAST('10:11' AS time(1)), 110)
SELECT CONVERT(varchar(30), CAST('10:11' AS time(1)), 111)
SELECT CONVERT(varchar(30), CAST('10:11' AS time(1)), 112)
SELECT CONVERT(varchar(30), CAST('10:11' AS time(1)), 23)
SELECT CONVERT(varchar(30), CAST('2024-02-29' AS date), 8)
SELECT CONVERT(varchar(30), CAST('2024-02-29' AS date), 24)
SELECT CONVERT(varchar(30), CAST('2024-02-29' AS date), 108)
SELECT CONVERT(varchar(30), CAST('2024-02-29' AS date), 14)
SELECT CONVERT(varchar(30), CAST('2024-02-29' AS date), 114)
SELECT CONVERT(varchar(40), CAST('2024-02-09 08:07:06.005' AS datetime), 9) a, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.0050000' AS datetime2), 9) b, CONVERT(varchar(40), CAST('2024-02-09 00:07:06' AS datetime2(0)), 9) c, CONVERT(varchar(40), CAST('2024-02-09 12:07' AS smalldatetime), 9) d, CONVERT(varchar(40), CAST('2024-02-09 20:07:06' AS datetime), 9) e
SELECT CONVERT(varchar(40), CAST('2024-02-09 08:07:06.005' AS datetime), 13) a, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.0050000' AS datetime2), 13) b, CONVERT(varchar(40), CAST('2024-02-09 00:07:06' AS datetime2(0)), 13) c, CONVERT(varchar(40), CAST('2024-02-09 12:07' AS smalldatetime), 13) d, CONVERT(varchar(40), CAST('2024-02-09 20:07:06' AS datetime), 13) e
SELECT CONVERT(varchar(40), CAST('2024-02-09 08:07:06.005' AS datetime), 20) a, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.0050000' AS datetime2), 20) b, CONVERT(varchar(40), CAST('2024-02-09 00:07:06' AS datetime2(0)), 20) c, CONVERT(varchar(40), CAST('2024-02-09 12:07' AS smalldatetime), 20) d, CONVERT(varchar(40), CAST('2024-02-09 20:07:06' AS datetime), 20) e
SELECT CONVERT(varchar(40), CAST('2024-02-09 08:07:06.005' AS datetime), 21) a, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.0050000' AS datetime2), 21) b, CONVERT(varchar(40), CAST('2024-02-09 00:07:06' AS datetime2(0)), 21) c, CONVERT(varchar(40), CAST('2024-02-09 12:07' AS smalldatetime), 21) d, CONVERT(varchar(40), CAST('2024-02-09 20:07:06' AS datetime), 21) e
SELECT CONVERT(varchar(40), CAST('2024-02-09 08:07:06.005' AS datetime), 22) a, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.0050000' AS datetime2), 22) b, CONVERT(varchar(40), CAST('2024-02-09 00:07:06' AS datetime2(0)), 22) c, CONVERT(varchar(40), CAST('2024-02-09 12:07' AS smalldatetime), 22) d, CONVERT(varchar(40), CAST('2024-02-09 20:07:06' AS datetime), 22) e
SELECT CONVERT(varchar(40), CAST('2024-02-09 08:07:06.005' AS datetime), 24) a, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.0050000' AS datetime2), 24) b, CONVERT(varchar(40), CAST('2024-02-09 00:07:06' AS datetime2(0)), 24) c, CONVERT(varchar(40), CAST('2024-02-09 12:07' AS smalldatetime), 24) d, CONVERT(varchar(40), CAST('2024-02-09 20:07:06' AS datetime), 24) e
SELECT CONVERT(varchar(40), CAST('2024-02-09 08:07:06.005' AS datetime), 25) a, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.0050000' AS datetime2), 25) b, CONVERT(varchar(40), CAST('2024-02-09 00:07:06' AS datetime2(0)), 25) c, CONVERT(varchar(40), CAST('2024-02-09 12:07' AS smalldatetime), 25) d, CONVERT(varchar(40), CAST('2024-02-09 20:07:06' AS datetime), 25) e
SELECT CONVERT(varchar(40), CAST('2024-02-09 08:07:06.005' AS datetime), 126) a, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.0050000' AS datetime2), 126) b, CONVERT(varchar(40), CAST('2024-02-09 00:07:06' AS datetime2(0)), 126) c, CONVERT(varchar(40), CAST('2024-02-09 12:07' AS smalldatetime), 126) d, CONVERT(varchar(40), CAST('2024-02-09 20:07:06' AS datetime), 126) e
SELECT CONVERT(varchar(40), CAST('2024-02-09 08:07:06.005' AS datetime), 127) a, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.0050000' AS datetime2), 127) b, CONVERT(varchar(40), CAST('2024-02-09 00:07:06' AS datetime2(0)), 127) c, CONVERT(varchar(40), CAST('2024-02-09 12:07' AS smalldatetime), 127) d, CONVERT(varchar(40), CAST('2024-02-09 20:07:06' AS datetime), 127) e
SELECT CONVERT(varchar(40), CAST('2024-02-09 08:07:06.005' AS datetime), 2) a, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.0050000' AS datetime2), 2) b, CONVERT(varchar(40), CAST('2024-02-09 00:07:06' AS datetime2(0)), 2) c, CONVERT(varchar(40), CAST('2024-02-09 12:07' AS smalldatetime), 2) d, CONVERT(varchar(40), CAST('2024-02-09 20:07:06' AS datetime), 2) e
SELECT CONVERT(varchar(40), CAST('2024-02-09 08:07:06.005' AS datetime), 3) a, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.0050000' AS datetime2), 3) b, CONVERT(varchar(40), CAST('2024-02-09 00:07:06' AS datetime2(0)), 3) c, CONVERT(varchar(40), CAST('2024-02-09 12:07' AS smalldatetime), 3) d, CONVERT(varchar(40), CAST('2024-02-09 20:07:06' AS datetime), 3) e
SELECT CONVERT(varchar(40), CAST('2024-02-09 08:07:06.005' AS datetime), 6) a, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.0050000' AS datetime2), 6) b, CONVERT(varchar(40), CAST('2024-02-09 00:07:06' AS datetime2(0)), 6) c, CONVERT(varchar(40), CAST('2024-02-09 12:07' AS smalldatetime), 6) d, CONVERT(varchar(40), CAST('2024-02-09 20:07:06' AS datetime), 6) e
SELECT CONVERT(varchar(40), CAST('2024-02-09 08:07:06.005' AS datetime), 7) a, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.0050000' AS datetime2), 7) b, CONVERT(varchar(40), CAST('2024-02-09 00:07:06' AS datetime2(0)), 7) c, CONVERT(varchar(40), CAST('2024-02-09 12:07' AS smalldatetime), 7) d, CONVERT(varchar(40), CAST('2024-02-09 20:07:06' AS datetime), 7) e
SELECT CONVERT(varchar(40), CAST('2024-02-09 08:07:06.005' AS datetime), 10) a, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.0050000' AS datetime2), 10) b, CONVERT(varchar(40), CAST('2024-02-09 00:07:06' AS datetime2(0)), 10) c, CONVERT(varchar(40), CAST('2024-02-09 12:07' AS smalldatetime), 10) d, CONVERT(varchar(40), CAST('2024-02-09 20:07:06' AS datetime), 10) e
SELECT CONVERT(varchar(40), CAST('2024-02-09 08:07:06.005' AS datetime), 11) a, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.0050000' AS datetime2), 11) b, CONVERT(varchar(40), CAST('2024-02-09 00:07:06' AS datetime2(0)), 11) c, CONVERT(varchar(40), CAST('2024-02-09 12:07' AS smalldatetime), 11) d, CONVERT(varchar(40), CAST('2024-02-09 20:07:06' AS datetime), 11) e
SELECT CONVERT(varchar(40), CAST('2024-02-09 08:07:06.005' AS datetime), 12) a, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.0050000' AS datetime2), 12) b, CONVERT(varchar(40), CAST('2024-02-09 00:07:06' AS datetime2(0)), 12) c, CONVERT(varchar(40), CAST('2024-02-09 12:07' AS smalldatetime), 12) d, CONVERT(varchar(40), CAST('2024-02-09 20:07:06' AS datetime), 12) e
SELECT CONVERT(varchar(40), CAST('2024-02-09 08:07:06.005' AS datetime), 14) a, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.0050000' AS datetime2), 14) b, CONVERT(varchar(40), CAST('2024-02-09 00:07:06' AS datetime2(0)), 14) c, CONVERT(varchar(40), CAST('2024-02-09 12:07' AS smalldatetime), 14) d, CONVERT(varchar(40), CAST('2024-02-09 20:07:06' AS datetime), 14) e
SELECT CONVERT(varchar(40), CAST('2024-02-09 08:07:06.005' AS datetime), 23) a, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.0050000' AS datetime2), 23) b, CONVERT(varchar(40), CAST('2024-02-09 00:07:06' AS datetime2(0)), 23) c, CONVERT(varchar(40), CAST('2024-02-09 12:07' AS smalldatetime), 23) d, CONVERT(varchar(40), CAST('2024-02-09 20:07:06' AS datetime), 23) e
SELECT CONVERT(varchar(40), CAST('2024-02-09 08:07:06.005' AS datetime), 105) a, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.0050000' AS datetime2), 105) b, CONVERT(varchar(40), CAST('2024-02-09 00:07:06' AS datetime2(0)), 105) c, CONVERT(varchar(40), CAST('2024-02-09 12:07' AS smalldatetime), 105) d, CONVERT(varchar(40), CAST('2024-02-09 20:07:06' AS datetime), 105) e
SELECT CONVERT(varchar(40), CAST('2024-02-09 08:07:06.005' AS datetime), 106) a, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.0050000' AS datetime2), 106) b, CONVERT(varchar(40), CAST('2024-02-09 00:07:06' AS datetime2(0)), 106) c, CONVERT(varchar(40), CAST('2024-02-09 12:07' AS smalldatetime), 106) d, CONVERT(varchar(40), CAST('2024-02-09 20:07:06' AS datetime), 106) e
SELECT CONVERT(varchar(40), CAST('2024-02-09 08:07:06.005' AS datetime), 107) a, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.0050000' AS datetime2), 107) b, CONVERT(varchar(40), CAST('2024-02-09 00:07:06' AS datetime2(0)), 107) c, CONVERT(varchar(40), CAST('2024-02-09 12:07' AS smalldatetime), 107) d, CONVERT(varchar(40), CAST('2024-02-09 20:07:06' AS datetime), 107) e
SELECT CONVERT(varchar(40), CAST('2024-02-09 08:07:06.005' AS datetime), 110) a, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.0050000' AS datetime2), 110) b, CONVERT(varchar(40), CAST('2024-02-09 00:07:06' AS datetime2(0)), 110) c, CONVERT(varchar(40), CAST('2024-02-09 12:07' AS smalldatetime), 110) d, CONVERT(varchar(40), CAST('2024-02-09 20:07:06' AS datetime), 110) e
SELECT CONVERT(varchar(40), CAST('2024-02-09 08:07:06.005' AS datetime), 111) a, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.0050000' AS datetime2), 111) b, CONVERT(varchar(40), CAST('2024-02-09 00:07:06' AS datetime2(0)), 111) c, CONVERT(varchar(40), CAST('2024-02-09 12:07' AS smalldatetime), 111) d, CONVERT(varchar(40), CAST('2024-02-09 20:07:06' AS datetime), 111) e
SELECT CONVERT(varchar(40), CAST('2024-02-09 08:07:06.005' AS datetime), 113) a, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.0050000' AS datetime2), 113) b, CONVERT(varchar(40), CAST('2024-02-09 00:07:06' AS datetime2(0)), 113) c, CONVERT(varchar(40), CAST('2024-02-09 12:07' AS smalldatetime), 113) d, CONVERT(varchar(40), CAST('2024-02-09 20:07:06' AS datetime), 113) e
SELECT CONVERT(varchar(40), CAST('2024-02-09 08:07:06.005' AS datetime), 114) a, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.0050000' AS datetime2), 114) b, CONVERT(varchar(40), CAST('2024-02-09 00:07:06' AS datetime2(0)), 114) c, CONVERT(varchar(40), CAST('2024-02-09 12:07' AS smalldatetime), 114) d, CONVERT(varchar(40), CAST('2024-02-09 20:07:06' AS datetime), 114) e
SELECT CONVERT(varchar(40), CAST('2024-02-09 20:07:06.005' AS datetime2)) a, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.005' AS datetime2), 0) b, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.005' AS datetime2), 100) c, CONVERT(varchar(40), CAST('2024-02-09 20:07:06.005' AS datetime), 0) d, CONVERT(varchar(40), CAST('2024-02-09' AS date)) e, CONVERT(varchar(40), CAST('20:07:06.005' AS time)) f, CONVERT(varchar(40), CAST('20:07:06.005' AS time), 0) g, TRY_CONVERT(varchar(40), CAST('20:07:06.005' AS time), 101) h
SELECT CONVERT(varchar(40), CAST('00:07:06' AS time(0)), 0) a, CONVERT(varchar(40), CAST('12:07:06.123' AS time(3)), 9) b, CONVERT(varchar(40), CAST('01:07:06.123' AS time(3)), 14) c, CONVERT(varchar(40), CAST('01:07:06.100' AS time(3)), 126) d, CONVERT(varchar(40), CAST('01:07:06' AS time(0)), 109) e, CONVERT(varchar(40), CAST('01:07:06' AS time(3)), 126) f, CONVERT(varchar(40), CAST('01:07:06.1' AS time(3)), 13) g
SELECT CONVERT(varchar(40), CAST('01:07:06.1' AS time(3)), 9)
SELECT CONVERT(varchar(40), CAST('01:07:06.1' AS time(3)), 13)
SELECT CONVERT(varchar(40), CAST('01:07:06.1' AS time(3)), 20)
SELECT CONVERT(varchar(40), CAST('01:07:06.1' AS time(3)), 21)
SELECT CONVERT(varchar(40), CAST('01:07:06.1' AS time(3)), 22)
SELECT CONVERT(varchar(40), CAST('01:07:06.1' AS time(3)), 24)
SELECT CONVERT(varchar(40), CAST('01:07:06.1' AS time(3)), 25)
SELECT CONVERT(varchar(40), CAST('01:07:06.1' AS time(3)), 126)
SELECT CONVERT(varchar(40), CAST('01:07:06.1' AS time(3)), 127)
SELECT CONVERT(varchar(40), CAST('01:07:06.1' AS time(3)), 113)
SELECT CONVERT(varchar(40), CAST('01:07:06.1' AS time(3)), 99)
SELECT CONVERT(varchar(40), CAST('01:07:06.1' AS time(3)), 200)
SELECT CONVERT(varchar(40), CAST('2024-02-09' AS date), 9)
SELECT CONVERT(varchar(40), CAST('2024-02-09' AS date), 13)
SELECT CONVERT(varchar(40), CAST('2024-02-09' AS date), 20)
SELECT CONVERT(varchar(40), CAST('2024-02-09' AS date), 21)
SELECT CONVERT(varchar(40), CAST('2024-02-09' AS date), 22)
SELECT CONVERT(varchar(40), CAST('2024-02-09' AS date), 24)
SELECT CONVERT(varchar(40), CAST('2024-02-09' AS date), 25)
SELECT CONVERT(varchar(40), CAST('2024-02-09' AS date), 126)
SELECT CONVERT(varchar(40), CAST('2024-02-09' AS date), 127)
SELECT CONVERT(varchar(40), CAST('2024-02-09' AS date), 113)
SELECT CONVERT(varchar(40), CAST('2024-02-09' AS date), 99)
SELECT CONVERT(varchar(40), CAST('2024-02-09' AS date), 200)
SELECT CONVERT(varchar(40), CAST('2024-02-09' AS datetime), 99)
SELECT CONVERT(varchar(40), CAST('2024-02-09' AS datetime), 126); SELECT 1
SELECT CONVERT(varchar(40), CAST('10:00' AS time), 101); SELECT 1
SELECT CONVERT(nvarchar(40), CAST('10:00' AS time(0)), 101)
SELECT CONVERT(char(40), CAST('2024-02-09' AS date), 8)
CREATE TABLE clocks (t time(3), d date, dt datetime, c char(4), n nchar(4), v varchar(6), w nvarchar(6)); INSERT INTO clocks VALUES ('10:11:12.5', '2024-02-29', '2024-02-29 10:11:12', 'ab', N'cd', 'ef', N'gh')
SELECT c a FROM clocks UNION ALL SELECT n FROM clocks
SELECT v a FROM clocks UNION ALL SELECT n FROM clocks
SELECT c a FROM clocks UNION ALL SELECT v FROM clocks
SELECT c + n a, c + v b, n + v e, c + c f, v + c g FROM clocks
SELECT DATEPART(year, t) x FROM clocks
SELECT DATEPART(year, d) x FROM clocks
SELECT DATENAME(year, t) x FROM clocks
SELECT DATEADD(year, 1, t) x FROM clocks
SELECT DATEADD(year, 1, d) x FROM clocks
SELECT DATEDIFF(year, t, t) x FROM clocks
SELECT DATEDIFF(year, d, d) x FROM clocks
SELECT DATEDIFF(year, d, dt) x FROM clocks
SELECT DATEPART(quarter, t) x FROM clocks
SELECT DATEPART(quarter, d) x FROM clocks
SELECT DATENAME(quarter, t) x FROM clocks
SELECT DATEADD(quarter, 1, t) x FROM clocks
SELECT DATEADD(quarter, 1, d) x FROM clocks
SELECT DATEDIFF(quarter, t, t) x FROM clocks
SELECT DATEDIFF(quarter, d, d) x FROM clocks
SELECT DATEDIFF(quarter, d, dt) x FROM clocks
SELECT DATEPART(month, t) x FROM clocks
SELECT DATEPART(month, d) x FROM clocks
SELECT DATENAME(month, t) x FROM clocks
SELECT DATEADD(month, 1, t) x FROM clocks
SELECT DATEADD(month, 1, d) x FROM clocks
SELECT DATEDIFF(month, t, t) x FROM clocks
SELECT DATEDIFF(month, d, d) x FROM clocks
SELECT DATEDIFF(month, d, dt) x FROM clocks
SELECT DATEPART(dayofyear, t) x FROM clocks
SELECT DATEPART(dayofyear, d) x FROM clocks
SELECT DATENAME(dayofyear, t) x FROM clocks
SELECT DATEADD(dayofyear, 1, t) x FROM clocks
SELECT DATEADD(dayofyear, 1, d) x FROM clocks
SELECT DATEDIFF(dayofyear, t, t) x FROM clocks
SELECT DATEDIFF(dayofyear, d, d) x FROM clocks
SELECT DATEDIFF(dayofyear, d, dt) x FROM clocks
SELECT DATEPART(day, t) x FROM clocks
SELECT DATEPART(day, d) x FROM clocks
SELECT DATENAME(day, t) x FROM clocks
SELECT DATEADD(day, 1, t) x FROM clocks
SELECT DATEADD(day, 1, d) x FROM clocks
SELECT DATEDIFF(day, t, t) x FROM clocks
SELECT DATEDIFF(day, d, d) x FROM clocks
SELECT DATEDIFF(day, d, dt) x FROM clocks
SELECT DATEPART(week, t) x FROM clocks
SELECT DATEPART(week, d) x FROM clocks
SELECT DATENAME(week, t) x FROM clocks
SELECT DATEADD(week, 1, t) x FROM clocks
SELECT DATEADD(week, 1, d) x FROM clocks
SELECT DATEDIFF(week, t, t) x FROM clocks
SELECT DATEDIFF(week, d, d) x FROM clocks
SELECT DATEDIFF(week, d, dt) x FROM clocks
SELECT DATEPART(iso_week, t) x FROM clocks
SELECT DATEPART(iso_week, d) x FROM clocks
SELECT DATENAME(iso_week, t) x FROM clocks
SELECT DATEADD(iso_week, 1, t) x FROM clocks
SELECT DATEADD(iso_week, 1, d) x FROM clocks
SELECT DATEDIFF(iso_week, t, t) x FROM clocks
SELECT DATEDIFF(iso_week, d, d) x FROM clocks
SELECT DATEDIFF(iso_week, d, dt) x FROM clocks
SELECT DATEPART(weekday, t) x FROM clocks
SELECT DATEPART(weekday, d) x FROM clocks
SELECT DATENAME(weekday, t) x FROM clocks
SELECT DATEADD(weekday, 1, t) x FROM clocks
SELECT DATEADD(weekday, 1, d) x FROM clocks
SELECT DATEDIFF(weekday, t, t) x FROM clocks
SELECT DATEDIFF(weekday, d, d) x FROM clocks
SELECT DATEDIFF(weekday, d, dt) x FROM clocks
SELECT DATEPART(hour, t) x FROM clocks
SELECT DATEPART(hour, d) x FROM clocks
SELECT DATENAME(hour, t) x FROM clocks
SELECT DATEADD(hour, 1, t) x FROM clocks
SELECT DATEADD(hour, 1, d) x FROM clocks
SELECT DATEDIFF(hour, t, t) x FROM clocks
SELECT DATEDIFF(hour, d, d) x FROM clocks
SELECT DATEDIFF(hour, d, dt) x FROM clocks
SELECT DATEPART(minute, t) x FROM clocks
SELECT DATEPART(minute, d) x FROM clocks
SELECT DATENAME(minute, t) x FROM clocks
SELECT DATEADD(minute, 1, t) x FROM clocks
SELECT DATEADD(minute, 1, d) x FROM clocks
SELECT DATEDIFF(minute, t, t) x FROM clocks
SELECT DATEDIFF(minute, d, d) x FROM clocks
SELECT DATEDIFF(minute, d, dt) x FROM clocks
SELECT DATEPART(second, t) x FROM clocks
SELECT DATEPART(second, d) x FROM clocks
SELECT DATENAME(second, t) x FROM clocks
SELECT DATEADD(second, 1, t) x FROM clocks
SELECT DATEADD(second, 1, d) x FROM clocks
SELECT DATEDIFF(second, t, t) x FROM clocks
SELECT DATEDIFF(second, d, d) x FROM clocks
SELECT DATEDIFF(second, d, dt) x FROM clocks
SELECT DATEPART(millisecond, t) x FROM clocks
SELECT DATEPART(millisecond, d) x FROM clocks
SELECT DATENAME(millisecond, t) x FROM clocks
SELECT DATEADD(millisecond, 1, t) x FROM clocks
SELECT DATEADD(millisecond, 1, d) x FROM clocks
SELECT DATEDIFF(millisecond, t, t) x FROM clocks
SELECT DATEDIFF(millisecond, d, d) x FROM clocks
SELECT DATEDIFF(millisecond, d, dt) x FROM clocks
SELECT DATEPART(microsecond, t) x FROM clocks
SELECT DATEPART(microsecond, d) x FROM clocks
SELECT DATENAME(microsecond, t) x FROM clocks
SELECT DATEADD(microsecond, 1, t) x FROM clocks
SELECT DATEADD(microsecond, 1, d) x FROM clocks
SELECT DATEDIFF(microsecond, t, t) x FROM clocks
SELECT DATEDIFF(microsecond, d, d) x FROM clocks
SELECT DATEDIFF(microsecond, d, dt) x FROM clocks
SELECT DATEPART(nanosecond, t) x FROM clocks
SELECT DATEPART(nanosecond, d) x FROM clocks
SELECT DATENAME(nanosecond, t) x FROM clocks
SELECT DATEADD(nanosecond, 1, t) x FROM clocks
SELECT DATEADD(nanosecond, 1, d) x FROM clocks
SELECT DATEDIFF(nanosecond, t, t) x FROM clocks
SELECT DATEDIFF(nanosecond, d, d) x FROM clocks
SELECT DATEDIFF(nanosecond, d, dt) x FROM clocks
SELECT YEAR(t) FROM clocks
SELECT MONTH(d), DAY(dt) FROM clocks
SELECT DATEDIFF(day, t, d) FROM clocks
SELECT DATEDIFF(hour, t, dt) FROM clocks
-- An hour that is the same number as the day is the clock's still.
SELECT CAST('May 5 2024 5 PM' AS datetime) a, CAST('5 May 2024 5 PM' AS datetime) b, CAST('2-Jan-2024 2 PM' AS datetime) c, CAST('May 5 2024 5 PM' AS datetime2(0)) d, ISDATE('May 5 2024 5 PM') e, CAST('12 December 2012 12 AM' AS datetime) f, TRY_CAST('5 5 PM' AS datetime) g, TRY_CAST('May 5 5 PM' AS datetime) h, CAST('5 PM May 5 2024' AS datetime) i, CAST('05 May 2024 5 PM' AS datetime) j
