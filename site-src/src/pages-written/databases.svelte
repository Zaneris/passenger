<script module>
    export const title = "DB Deck: free database tools in Passenger, the C# IDE";
    export const description = "Browse, query and edit SQL Server, PostgreSQL, MySQL, SQLite, MongoDB, Redis, DynamoDB and more, Azure's and AWS's included, in a free and open-source .NET IDE.";
    export const modified = "2026-12-25";
    export const nav = {
        label: "Pages",
        links: [
            ["/", "Home"],
            ["#databases", "Databases"],
            ["#sql", "SQL and data"],
            ["#tied", "Your app's"],
        ],
    };
</script>

<script>
    import Card from "../components/Card.svelte";
    import Shot from "../components/Shot.svelte";
</script>

<main id="main">
    <div class="hero page-hero">
        <div class="wrap">
            <p class="kicker">DB Deck</p>
            <h1>Your databases, beside your code</h1>
            <p class="lede">DB Deck is Passenger's database tools: connect to the databases you use, in the cloud too,
                browse their schemas, write SQL with completion from the live database, and read and edit their data, without
                a second tool or a second license. It finds the connections your app already uses. Free and open source, on
                Windows, macOS and Linux.</p>
            <div class="actions">
                <a class="button primary" href="/#download">Download Passenger</a>
                <a class="button" href="https://github.com/Zaneris/passenger/releases/tag/v0.5.10">What's new in 0.5.10</a>
            </div>
        </div>
    </div>

    <div class="wrap page-body">
        <Shot name="db-deck" first alt="DB Deck in Passenger: the API's SQLite database, found from the connection string in its appsettings.json, open in the tree on the right with its Plants and Waterings tables, and the Plants table's rows in a grid among the editor's tabs, with the grid's tools to add, delete, filter and submit" />

        <section id="databases">
            <h2>Every common database</h2>
            <p class="intro">Each through an open-source driver Passenger carries, nothing to install. Nothing connects until
                you ask, and passwords stay in your system's credential store, never in a file.</p>
            <div class="grid">
                <Card title="Relational">
                    <p>SQLite, PostgreSQL, SQL Server, MySQL and MariaDB, each with its own dialect's colors, completion
                        and checks. A partitioned PostgreSQL table stands once, its partitions under it, and SQL Server's
                        <code>geography</code>, <code>geometry</code> and <code>hierarchyid</code> read as text.</p>
                </Card>
                <Card title="Analytics">
                    <p>DuckDB, which opens a database file or the Parquet and CSV files in your folder, ClickHouse,
                        Snowflake, Amazon Redshift and IBM Netezza.</p>
                </Card>
                <Card title="Azure">
                    <p>Azure SQL Database and Managed Instance, and Azure Database for PostgreSQL and MySQL, found from the
                        subscriptions you sign in to and connected with Entra ID.</p>
                </Card>
                <Card title="AWS">
                    <p>RDS and Aurora, PostgreSQL, MySQL or SQL Server, with IAM authentication or a Secrets Manager secret
                        from your AWS profile.</p>
                </Card>
                <Card title="Documents and keys">
                    <p>Cosmos DB's and MongoDB's documents as a JSON tree beside a grid, Redis's keys by type with their time
                        to live, DynamoDB through PartiQL, and Cassandra through CQL.</p>
                </Card>
                <Card title="Secure paths">
                    <p>SSL with client certificates, and SSH tunnels through a bastion that read your
                        <code>ssh-agent</code> and <code>~/.ssh/config</code> as ssh does.</p>
                </Card>
            </div>
        </section>

        <section id="sql">
            <h2>SQL and data, done properly</h2>
            <div class="grid two">
                <Card title="A console that knows the schema">
                    <p>As many consoles on a connection as you want, completed and checked against the live schema as you
                        type, formatted by your <code>.editorconfig</code>, parameters asked for, several result sets, and a
                        history to search.
                        A <code>.sql</code> file runs from the Explorer.</p>
                </Card>
                <Card title="Edits you submit">
                    <p>A table's rows open among your files, sorted, filtered and in pages of the size you choose, with a
                        jump to any page and a count of the matching rows when you ask. Edits, added and deleted rows wait
                        until you submit them in one transaction, and a console commits by hand or by itself.</p>
                </Card>
                <Card title="Plans and schemas">
                    <p>Explain plans drawn as a tree, each object's DDL shown and written, triggers in the tree, a schema
                        compare that writes the statements making one schema the other, and an entity-relationship diagram
                        to zoom, pan and arrange.</p>
                </Card>
                <Card title="Production, guarded">
                    <p>Mark a connection read-only, or production, which asks before any statement that changes data.</p>
                </Card>
                <Card title="Data in and out">
                    <p>A result or a table exported as CSV, JSON or SQL inserts, a CSV or JSON file imported into a table
                        with its columns mapped, and any of them copied.</p>
                </Card>
                <Card title="Your agent, read-only">
                    <p>Through Passenger's <a href="/agents">MCP server</a>, a coding agent lists the connections, reads a
                        schema and runs a query, and is refused any statement that would change data, and any connection
                        an agent wrote into your files until you've connected it yourself. For now it can't query IBM
                        Netezza, Snowflake or Amazon Redshift.</p>
                </Card>
            </div>
        </section>

        <section id="tied">
            <h2>Your app's databases, found</h2>
            <div class="feature flip">
                <div class="text">
                    <p>DB Deck lists the connection strings your projects read, from <code>appsettings.json</code>, user
                        secrets and your run configurations, and every database a Compose or Aspire run starts, while it
                        runs, at the port it was given, and finds them again as those files change.</p>
                    <p>A migration's database opens from the Migrations window, and a request's SQL in the Requests window
                        opens in a console of its connection, so what your app ran is a click from running it yourself.</p>
                    <a class="more" href="/#web">Requests, SQL and migrations</a>
                </div>
                <Shot name="requests" alt="Passenger's Requests window following an ASP.NET Core API as it runs: each GET /plants/thirsty request marked N+1, its repeated SQL query marked with its reads and times" />
            </div>
        </section>

        <section id="limits">
            <h2>Good to know</h2>
            <ul class="limits">
                <li><strong>DuckDB's engine</strong> downloads once from Passenger's own release, the first time you open a
                    DuckDB database, checked against the release's checksums.</li>
                <li><strong>SQLite and DuckDB</strong> run inside Passenger, so they're held to your open folder: no
                    file outside it, none before you trust it, no network and no extension.</li>
                <li><strong>Cloud sign-in</strong> uses Azure's and AWS's own sign-in flows and your AWS profiles; Passenger
                    runs no cloud command line.</li>
            </ul>
        </section>
    </div>
</main>
