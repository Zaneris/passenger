using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Migrations;

namespace Passenger.Tests;

/// <summary>A console app with a SQLite context, as a test of migrations writes it: EF Core's SQLite provider at the
/// version the tests pin, the Design package or not, the local tool at a version or none, restored from the run's local
/// feed, which holds the tool and the Design package copied from the package cache.</summary>
internal static class ShopApp
{
    public static string Version { get; } = AvaloniaApp.Metadata("EfCoreVersion");

    public static string Older { get; } = AvaloniaApp.Metadata("EfCoreOlderVersion");

    /// <summary>The stand-in provider's id: a provider of EF Core of another maker, as the feed's metadata describes it.
    /// Named for the EF Core versions its ranges name, since the package cache keeps it by id and version: one made for
    /// the versions pinned before a move would be taken for it, its ranges naming those.</summary>
    public static string Provider { get; } = $"Passenger.EntityFrameworkCore.StandIn.Ef{Older.Replace('.', '_')}.Ef{Version.Replace('.', '_')}";

    /// <summary>The app in a folder of its own: the Design package and the relational one or not, the local tool at a version or
    /// none, the stand-in provider at a version (in a feed of the test's own, with the <paramref name="fed"/> packages of the cache,
    /// each version with the range of EF Core it supports, the <paramref name="unrestorable"/> one needing a package no feed holds,
    /// the feed asking 72 hours of age, <paramref name="young"/> alone younger), and the test's Program.cs; restored from the UI thread,
    /// its loop running. <paramref name="central"/> keeps the versions in a Directory.Packages.props, with a Reports library beside.</summary>
    public static string Make(bool design, string? tool, string? provider = null, IReadOnlyList<(string Version, string Range)>? providers = null, string? program = null,
        string? ef = null, string? unrestorable = null, bool central = false, bool relational = false, IReadOnlyList<(string Id, string Version)>? fed = null,
        string? young = null)
    {
        string folder = Write(design, tool, provider, providers, program, ef, unrestorable, central, relational, fed, young);
        Restore.Run(Path.Combine(folder, "Shop.csproj"));
        return folder;
    }

    /// <inheritdoc cref="Make"/>
    public static async Task<string> MakeAsync(bool design, string? tool, string? provider = null, IReadOnlyList<(string Version, string Range)>? providers = null,
        string? ef = null, bool relational = false)
    {
        string folder = Write(design, tool, provider, providers, null, ef, null, false, relational, null);
        await Restore.RunAsync(Path.Combine(folder, "Shop.csproj"));
        return folder;
    }

    private static string Write(bool design, string? tool, string? provider, IReadOnlyList<(string Version, string Range)>? providers, string? program, string? ef,
        string? unrestorable, bool central, bool relational, IReadOnlyList<(string Id, string Version)>? fed, string? young = null) =>
        WriteInto(TestFolders.Create("shop"), TestFolders.Create("standins"), design, tool, provider, providers, program, ef, unrestorable, central, relational, fed, young);

    internal static (string Folder, string Target, string StandIns) WriteUnowned(bool design, string? tool, string? provider = null,
        IReadOnlyList<(string Version, string Range)>? providers = null, string? program = null, string? ef = null, string? unrestorable = null, bool central = false,
        bool relational = false, IReadOnlyList<(string Id, string Version)>? fed = null, string? young = null)
    {
        string folder = TestFolders.Unowned("shop");
        string standIns = TestFolders.Unowned("standins");
        WriteInto(folder, standIns, design, tool, provider, providers, program, ef, unrestorable, central, relational, fed, young);
        return (folder, Path.Combine(folder, "Shop.csproj"), standIns);
    }

    private static string WriteInto(string folder, string standIns, bool design, string? tool, string? provider, IReadOnlyList<(string Version, string Range)>? providers,
        string? program, string? ef, string? unrestorable, bool central, bool relational, IReadOnlyList<(string Id, string Version)>? fed, string? young = null)
    {
        ef ??= Version;
        string feed = ShopFeed();
        foreach ((string version, string range) in providers ?? [])
        {
            StandIn(standIns, version, range, version == unrestorable);
            if (young is not null && version != young)
            {
                File.SetLastWriteTimeUtc(Path.Combine(standIns, $"{Provider}.{version}.nupkg"), new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            }
        }
        CopyInto(standIns, [.. fed ?? []]);
        File.WriteAllText(Path.Combine(folder, "nuget.config"), $"""
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <packageSources>
                <clear />
                <add key="feed" value="{System.Security.SecurityElement.Escape(feed)}" />
                <add key="standins" value="{System.Security.SecurityElement.Escape(standIns)}"{(young is null ? string.Empty : " minPublishAgeHours=\"72\"")} />
              </packageSources>
            </configuration>
            """);
        string Versioned(string version) => central ? string.Empty : $" Version=\"{version}\"";
        string packages = $"    <PackageReference Include=\"Microsoft.EntityFrameworkCore.Sqlite\"{Versioned(ef)} />\n"
            + (design ? $"    <PackageReference Include=\"Microsoft.EntityFrameworkCore.Design\"{Versioned(ef)} PrivateAssets=\"all\" />\n" : string.Empty)
            + (relational ? $"    <PackageReference Include=\"Microsoft.EntityFrameworkCore.Relational\"{Versioned(ef)} />\n" : string.Empty)
            + (provider is null ? string.Empty : $"    <PackageReference Include=\"{Provider}\"{Versioned(provider)} />\n");
        if (central)
        {
            TestFolders.Write(folder, "Directory.Packages.props", "<Project>\n  <PropertyGroup>\n    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>\n  </PropertyGroup>\n"
                + $"  <ItemGroup>\n    <PackageVersion Include=\"Microsoft.EntityFrameworkCore.Sqlite\" Version=\"{ef}\" />\n"
                + $"    <PackageVersion Include=\"Microsoft.EntityFrameworkCore.Design\" Version=\"{ef}\" />\n"
                + $"    <PackageVersion Include=\"Microsoft.EntityFrameworkCore.Relational\" Version=\"{ef}\" />\n"
                + (provider is null ? string.Empty : $"    <PackageVersion Include=\"{Provider}\" Version=\"{provider}\" />\n") + "  </ItemGroup>\n</Project>\n");
            TestFolders.Write(folder, "Reports/Reports.csproj", TestProjects.Library().With("  <ItemGroup>\n    <PackageReference Include=\"Microsoft.EntityFrameworkCore.Relational\" />\n  </ItemGroup>\n"));
        }
        TestFolders.Write(folder, "Shop.csproj", TestProjects.Console("<Nullable>enable</Nullable>", "<ImplicitUsings>enable</ImplicitUsings>")
            .With($"  <ItemGroup>\n{packages}  </ItemGroup>\n"));
        TestFolders.Write(folder, "Program.cs", program ?? """
            using Microsoft.EntityFrameworkCore;

            using ShopContext context = new();
            Console.WriteLine(context.Products.Count());

            public sealed class Product
            {
                public int Id { get; set; }
                public string Name { get; set; } = "";
            }

            public sealed class ShopContext : DbContext
            {
                public DbSet<Product> Products => Set<Product>();

                protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseSqlite("Data Source=shop.db");
            }

            """);
        if (tool is not null)
        {
            TestFolders.Write(folder, "dotnet-tools.json", $$"""
                {
                  "version": 1,
                  "isRoot": true,
                  "tools": {
                    "dotnet-ef": {
                      "version": "{{tool}}",
                      "commands": [ "dotnet-ef" ],
                      "rollForward": false
                    }
                  }
                }

                """);
        }
        return folder;
    }

    public static string Ef11 { get; } = AvaloniaApp.Metadata("EfCore11Version");

    internal static (string Folder, string Target) WriteEf11Unowned() => WriteEf11Into(TestFolders.Unowned("shop11"));

    private static (string Folder, string Target) WriteEf11Into(string folder)
    {
        UseShopFeed(folder);
        string Ef(string package, bool design = false) =>
            $"    <PackageReference Include=\"Microsoft.EntityFrameworkCore.{package}\" Version=\"{Ef11}\"{(design ? " PrivateAssets=\"all\"" : string.Empty)} />\n";
        string App(string packages) =>
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    <TargetFramework>net11.0</TargetFramework>\n  </PropertyGroup>\n"
            + $"  <ItemGroup>\n    <ProjectReference Include=\"../Data/Data.csproj\" />\n{packages}  </ItemGroup>\n</Project>\n";
        TestFolders.Write(folder, "Shop.slnx", "<Solution>\n  <Project Path=\"Api/Api.csproj\" />\n  <Project Path=\"Data/Data.csproj\" />\n  <Project Path=\"Web/Web.csproj\" />\n</Solution>\n");
        TestFolders.Write(folder, "Data/Data.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net11.0</TargetFramework>\n    <Nullable>enable</Nullable>\n"
            + $"  </PropertyGroup>\n  <ItemGroup>\n{Ef("Sqlite")}  </ItemGroup>\n</Project>\n");
        // A file of the database's name that is no database: the tool finds it there and cannot read it.
        string database = Path.Combine(folder, "sales.db");
        TestFolders.Write(folder, "sales.db", "not a database\n");
        TestFolders.Write(folder, "Data/Contexts.cs", $$"""
            using Microsoft.EntityFrameworkCore;

            namespace Data;

            public sealed class Product
            {
                public int Id { get; set; }
                public string Name { get; set; } = "";
            }

            public sealed class ShopContext : DbContext
            {
                public DbSet<Product> Products => Set<Product>();

                protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseSqlite(@"Data Source={{database}}");
            }

            public sealed class SalesContext : DbContext
            {
                public DbSet<Product> Sold => Set<Product>();

                protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseSqlite(@"Data Source={{database}}");
            }

            """);
        TestFolders.Write(folder, "Api/Api.csproj", App(string.Empty));
        TestFolders.Write(folder, "Api/Program.cs", "System.Console.WriteLine(\"Api\");\n");
        TestFolders.Write(folder, "Web/Web.csproj", App(Ef("Design", design: true)));
        TestFolders.Write(folder, "Web/Program.cs", "System.Console.WriteLine(\"Web\");\n");
        TestFolders.Write(folder, ".config/dotnet-ef.json", "{\n  \"project\": \"Data\",\n  \"startupProject\": \"Web/Web.csproj\",\n  \"context\": \"SalesContext\"\n}\n");
        TestFolders.Write(folder, "dotnet-tools.json", $$"""
            {
              "version": 1,
              "isRoot": true,
              "tools": {
                "dotnet-ef": {
                  "version": "{{Ef11}}",
                  "commands": [ "dotnet-ef" ],
                  "rollForward": false
                }
              }
            }

            """);
        // By its real path: NuGet reaches Data by that too, and two spellings of one project restored at once collide.
        return (folder, Passenger.Core.PathNames.Canonical(Path.Combine(folder, "Shop.slnx")));
    }

    internal static (string Folder, string Target) WriteLayeredUnowned() => WriteLayeredInto(TestFolders.Unowned("layered"));

    private static (string Folder, string Target) WriteLayeredInto(string folder)
    {
        UseShopFeed(folder);
        string Ef(string package, bool design = false) =>
            $"    <PackageReference Include=\"Microsoft.EntityFrameworkCore.{package}\" Version=\"{Version}\"{(design ? " PrivateAssets=\"all\"" : string.Empty)} />\n";
        string Referencing(params string[] projects) => string.Concat(projects.Select(p => $"    <ProjectReference Include=\"../{p}/{p}.csproj\" />\n"));
        string[] names = ["MyApp.Api", "MyApp.Data", "MyApp.Domain", "MyApp.Services"];
        TestFolders.Write(folder, "MyApp.slnx", $"<Solution>\n{string.Concat(names.Select(n => $"  <Project Path=\"{n}/{n}.csproj\" />\n"))}</Solution>\n");
        TestFolders.Write(folder, "MyApp.Api/MyApp.Api.csproj", TestProjects.Web().With($"  <ItemGroup>\n{Referencing("MyApp.Data", "MyApp.Services")}{Ef("Design", design: true)}  </ItemGroup>\n"));
        TestFolders.Write(folder, "MyApp.Api/Program.cs", "Microsoft.AspNetCore.Builder.WebApplication.Create(args).Run();\n");
        TestFolders.Write(folder, "MyApp.Data/MyApp.Data.csproj", TestProjects.Library().With($"  <ItemGroup>\n{Referencing("MyApp.Domain")}{Ef("Sqlite")}  </ItemGroup>\n"));
        TestFolders.Write(folder, "MyApp.Data/AppDbContext.cs", """
            using Microsoft.EntityFrameworkCore;
            using MyApp.Domain;

            namespace MyApp.Data;

            public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
            {
                public DbSet<Product> Products => Set<Product>();
            }

            """);
        TestFolders.Write(folder, "MyApp.Domain/MyApp.Domain.csproj", TestProjects.Library());
        TestFolders.Write(folder, "MyApp.Domain/Product.cs", "namespace MyApp.Domain;\n\npublic sealed class Product\n{\n    public int Id { get; set; }\n}\n");
        TestFolders.Write(folder, "MyApp.Services/MyApp.Services.csproj", TestProjects.Library().With($"  <ItemGroup>\n{Referencing("MyApp.Data")}  </ItemGroup>\n"));
        TestFolders.Write(folder, "MyApp.Services/Catalog.cs", "namespace MyApp.Services;\n\npublic sealed class Catalog(MyApp.Data.AppDbContext context)\n{\n}\n");
        // By its real path: NuGet reaches the libraries by that too, and two spellings of one project restored at once collide.
        return (folder, Passenger.Core.PathNames.Canonical(Path.Combine(folder, "MyApp.slnx")));
    }

    internal static (string Folder, string Target) WriteSetsUnowned() => WriteSetsInto(TestFolders.Unowned("sets"));

    /// <summary>A context whose migrations for SQLite and for PostgreSQL are in a project each, the app choosing SQLite, which
    /// has one migration more; PostgreSQL's project first in the solution.</summary>
    internal static (string Folder, string Target) WriteProvidersUnowned()
    {
        string folder = TestFolders.Unowned("depot");
        UseShopFeed(folder);
        string npgsql = AvaloniaApp.Metadata("NpgsqlEfVersion");
        string sqlite = $"    <PackageReference Include=\"Microsoft.EntityFrameworkCore.Sqlite\" Version=\"{Version}\" />\n";
        string postgres = $"    <PackageReference Include=\"Npgsql.EntityFrameworkCore.PostgreSQL\" Version=\"{npgsql}\" />\n";
        string[] names = ["Depot.Data", "Depot.PostgreSql", "Depot.Sqlite", "Depot"];
        TestFolders.Write(folder, "Depot.slnx", $"<Solution>\n{string.Concat(names.Select(n => $"  <Project Path=\"{n}/{n}.csproj\" />\n"))}</Solution>\n");
        TestFolders.Write(folder, "Depot.Data/Depot.Data.csproj",
            TestProjects.Library().With($"  <ItemGroup>\n    <PackageReference Include=\"Microsoft.EntityFrameworkCore.Relational\" Version=\"{Version}\" />\n  </ItemGroup>\n"));
        TestFolders.Write(folder, "Depot.Data/StockContext.cs", """
            using Microsoft.EntityFrameworkCore;

            namespace Depot.Data;

            public sealed class Item
            {
                public int Id { get; set; }
            }

            public sealed class StockContext(DbContextOptions<StockContext> options) : DbContext(options)
            {
                public DbSet<Item> Items => Set<Item>();
            }

            """);
        foreach ((string set, string package) in new[] { ("PostgreSql", postgres), ("Sqlite", sqlite) })
        {
            TestFolders.Write(folder, $"Depot.{set}/Depot.{set}.csproj",
                TestProjects.Library().With($"  <ItemGroup>\n    <ProjectReference Include=\"../Depot.Data/Depot.Data.csproj\" />\n{package}  </ItemGroup>\n"));
            TestFolders.Write(folder, $"Depot.{set}/Migrations.cs", Migrated(set, set == "Sqlite" ? ["20260102000000_InitialCreate", "20260103000000_AddItemShelf"] : ["20260101000000_InitialCreate"]));
        }
        TestFolders.Write(folder, "Depot/Depot.csproj", TestProjects.Web().With("  <ItemGroup>\n" + string.Concat(names.SkipLast(1).Select(n => $"    <ProjectReference Include=\"../{n}/{n}.csproj\" />\n"))
            + $"    <PackageReference Include=\"Microsoft.EntityFrameworkCore.Design\" Version=\"{Version}\" PrivateAssets=\"all\" />\n  </ItemGroup>\n"));
        TestFolders.Write(folder, "Depot/Program.cs", """
            using Depot.Data;
            using Microsoft.AspNetCore.Builder;
            using Microsoft.EntityFrameworkCore;
            using Microsoft.Extensions.Configuration;
            using Microsoft.Extensions.DependencyInjection;

            WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
            builder.Services.AddDbContext<StockContext>(options =>
            {
                if (builder.Configuration["Provider"] == "PostgreSql")
                {
                    options.UseNpgsql("Host=127.0.0.1;Port=1;Database=depot", o => o.MigrationsAssembly("Depot.PostgreSql"));
                }
                else
                {
                    options.UseSqlite("Data Source=depot.db", o => o.MigrationsAssembly("Depot.Sqlite"));
                }
            });
            builder.Build().Run();

            """);
        TestFolders.Write(folder, "dotnet-tools.json", $$"""
            {
              "version": 1,
              "isRoot": true,
              "tools": {
                "dotnet-ef": {
                  "version": "{{Version}}",
                  "commands": [ "dotnet-ef" ],
                  "rollForward": false
                }
              }
            }

            """);
        // By its real path: NuGet reaches the libraries by that too, and two spellings of one project restored at once collide.
        return (folder, Passenger.Core.PathNames.Canonical(Path.Combine(folder, "Depot.slnx")));
    }

    /// <summary>Migrations of StockContext by their ids, which change nothing, and its snapshot.</summary>
    private static string Migrated(string set, string[] ids) => $$"""
        using Depot.Data;
        using Microsoft.EntityFrameworkCore;
        using Microsoft.EntityFrameworkCore.Infrastructure;
        using Microsoft.EntityFrameworkCore.Migrations;

        namespace Depot.{{set}};

        {{string.Join("\n\n", ids.Select(id => $"[DbContext(typeof(StockContext))]\n[Migration(\"{id}\")]\npublic sealed class {EfMigrationSet.NameOf(id)} : Migration\n{{\n    protected override void Up(MigrationBuilder migrationBuilder)\n    {{\n    }}\n}}"))}}

        [DbContext(typeof(StockContext))]
        public sealed class StockContextModelSnapshot : ModelSnapshot
        {
            protected override void BuildModel(ModelBuilder modelBuilder)
            {
            }
        }

        """;

    private static (string Folder, string Target) WriteSetsInto(string folder)
    {
        UseShopFeed(folder);
        string Ef(string package, bool design = false) =>
            $"    <PackageReference Include=\"Microsoft.EntityFrameworkCore.{package}\" Version=\"{Version}\"{(design ? " PrivateAssets=\"all\"" : string.Empty)} />\n";
        TestFolders.Write(folder, "Sets.slnx", "<Solution>\n  <Project Path=\"Api/Api.csproj\" />\n  <Project Path=\"Data/Data.csproj\" />\n</Solution>\n");
        TestFolders.Write(folder, "Data/Data.csproj", TestProjects.Library().With($"  <ItemGroup>\n{Ef("Sqlite")}  </ItemGroup>\n"));
        string Database(string name) => Path.Combine(Passenger.Core.PathNames.Canonical(folder), name);
        TestFolders.Write(folder, "Data/Contexts.cs", $$"""
            using Microsoft.EntityFrameworkCore;

            namespace Data;

            public sealed class Product
            {
                public int Id { get; set; }
            }

            public sealed class PostgresContext : DbContext
            {
                public DbSet<Product> Products => Set<Product>();

                protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseSqlite(@"Data Source={{Database("postgres.db")}}");
            }

            public sealed class SqlServerContext : DbContext
            {
                public DbSet<Product> Products => Set<Product>();

                protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseSqlite(@"Data Source={{Database("sqlserver.db")}}");
            }

            """);
        TestFolders.Write(folder, "Api/Api.csproj", TestProjects.Console().With($"  <ItemGroup>\n    <ProjectReference Include=\"../Data/Data.csproj\" />\n{Ef("Design", design: true)}  </ItemGroup>\n"));
        TestFolders.Write(folder, "Api/Program.cs", "System.Console.WriteLine(\"Api\");\n");
        TestFolders.Write(folder, "dotnet-tools.json", $$"""
            {
              "version": 1,
              "isRoot": true,
              "tools": {
                "dotnet-ef": {
                  "version": "{{Version}}",
                  "commands": [ "dotnet-ef" ],
                  "rollForward": false
                }
              }
            }

            """);
        // By its real path: NuGet reaches Data by that too, and two spellings of one project restored at once collide.
        return (folder, Passenger.Core.PathNames.Canonical(Path.Combine(folder, "Sets.slnx")));
    }

    /// <summary>The model changed: a product has a price, which no migration covers yet.</summary>
    public static void AddPrice(string folder)
    {
        string program = Path.Combine(folder, "Program.cs");
        File.WriteAllText(program, File.ReadAllText(program).Replace("    public string Name { get; set; } = \"\";\n", "    public string Name { get; set; } = \"\";\n    public decimal Price { get; set; }\n", StringComparison.Ordinal));
    }

    /// <summary>A stand-in provider's package in a feed: a nuspec alone, depending on EF Core's relational layer within the
    /// range given, as a provider that trails EF Core's releases does; <paramref name="unrestorable"/>, on a package no
    /// feed holds too, so no restore takes it.</summary>
    private static void StandIn(string feed, string version, string range, bool unrestorable)
    {
        string missing = unrestorable ? "\n                    <dependency id=\"Passenger.Missing\" version=\"1.0.0\" />" : string.Empty;
        using System.IO.Compression.ZipArchive package = System.IO.Compression.ZipFile.Open(Path.Combine(feed, $"{Provider}.{version}.nupkg"), System.IO.Compression.ZipArchiveMode.Create);
        using StreamWriter nuspec = new(package.CreateEntry($"{Provider}.nuspec").Open());
        nuspec.Write($"""
            <?xml version="1.0" encoding="utf-8"?>
            <package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">
              <metadata>
                <id>{Provider}</id>
                <version>{version}</version>
                <authors>Passenger's tests</authors>
                <description>A stand-in provider of EF Core that supports {range}</description>
                <dependencies>
                  <group targetFramework="{TestProjects.Framework}">
                    <dependency id="Microsoft.EntityFrameworkCore.Relational" version="{range}" />{missing}
                  </group>
                </dependencies>
              </metadata>
            </package>
            """);
    }

    private static readonly (string Id, string Version)[] FeedPackages =
    [
        ("dotnet-ef", Version), ("dotnet-ef", Older), ("microsoft.entityframeworkcore.design", Version), ("microsoft.entityframeworkcore.design", Older),
        ("microsoft.entityframeworkcore", Version), ("microsoft.entityframeworkcore", Older),
        ("microsoft.entityframeworkcore.relational", Version), ("microsoft.entityframeworkcore.relational", Older),
        ("microsoft.entityframeworkcore.sqlite", Version), ("microsoft.entityframeworkcore.sqlite", Older),
    ];

    private static readonly (string Id, string Version)[] AllFeedPackages = [.. FeedPackages, ("dotnet-ef", Ef11)];

    private static readonly Lazy<string> SharedFeedFolder = new(PrepareShopFeed, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The tool, the Design package, EF Core, its relational layer and SQLite's provider at both versions, copied from
    /// the package cache into the run's local feed, whose metadata the window reads for the versions that fit, and whose
    /// versions say which of EF Core's packages move with another.</summary>
    internal static void Feed() => CopyInto(AvaloniaApp.Feed, FeedPackages);

    /// <summary>Ensures every EF Core package and dotnet-ef tool (including EF 11) is in the shared shop feed before
    /// parallel restores begin.</summary>
    internal static void EnsureFeeds() => _ = ShopFeed();

    private static string ShopFeed() => SharedFeedFolder.Value;

    private static void UseShopFeed(string folder) => File.WriteAllText(Path.Combine(folder, "nuget.config"), $"""
        <?xml version="1.0" encoding="utf-8"?>
        <configuration>
          <packageSources>
            <clear />
            <add key="feed" value="{System.Security.SecurityElement.Escape(ShopFeed())}" />
          </packageSources>
        </configuration>
        """);

    private static string PrepareShopFeed()
    {
        if (TestRun.SharedCache is { } shared)
        {
            return AvaloniaApp.EnsureSharedDirectory(shared, Path.Combine(shared, "shop-feed"), ".shop-feed.lock",
                $"{Version}|{Older}|{Ef11}", staging => CopyInto(staging, AllFeedPackages));
        }
        CopyInto(AvaloniaApp.Feed, AllFeedPackages);
        return AvaloniaApp.Feed;
    }

    /// <summary>Packages copied from the package cache into a feed's folder.</summary>
    private static void CopyInto(string feed, IReadOnlyList<(string Id, string Version)> packages)
    {
        string cache = AvaloniaApp.Metadata("NuGetPackageRoot");
        foreach ((string id, string version) in packages)
        {
            string package = Path.Combine(cache, id, version, $"{id}.{version}.nupkg");
            Assert.True(File.Exists(package), $"{id} {version} is not in the package cache at {package}: restore the tests first");
            string fed = Path.Combine(feed, Path.GetFileName(package));
            if (!File.Exists(fed))
            {
                File.Copy(package, fed, overwrite: true);
            }
        }
    }
}
