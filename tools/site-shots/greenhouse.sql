-- The Greenhouse API's database as EF Core's EnsureCreated and its Seed make it: six plants, each watered four times.
CREATE TABLE "Plants" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_Plants" PRIMARY KEY AUTOINCREMENT,
    "Name" TEXT NOT NULL,
    "Bench" TEXT NOT NULL,
    "DailyUseLitres" REAL NOT NULL
);
CREATE TABLE "Waterings" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_Waterings" PRIMARY KEY AUTOINCREMENT,
    "PlantId" INTEGER NOT NULL,
    "At" TEXT NOT NULL,
    "Litres" REAL NOT NULL,
    CONSTRAINT "FK_Waterings_Plants_PlantId" FOREIGN KEY ("PlantId") REFERENCES "Plants" ("Id") ON DELETE CASCADE
);
CREATE INDEX "IX_Waterings_PlantId" ON "Waterings" ("PlantId");
INSERT INTO "Plants" ("Name", "Bench", "DailyUseLitres") VALUES
    ('Basil', 'North', 0.2), ('Tomato', 'South', 0.6), ('Fig', 'South', 0.45),
    ('Fern', 'Shade', 0.15), ('Chilli', 'North', 0.3), ('Lemon', 'Glasshouse', 0.5);
INSERT INTO "Waterings" ("PlantId", "At", "Litres")
    SELECT p."Id", strftime('%Y-%m-%d %H:%M:%S', '2026-10-01 07:00:00', '+' || (d.n * 2) || ' days'), p."DailyUseLitres" * 2
    FROM "Plants" p, (SELECT 0 AS n UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3) d
    ORDER BY p."Id", d.n;
