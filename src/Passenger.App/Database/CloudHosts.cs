using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>Whose a database's host is, by what signs its certificate.</summary>
public enum CloudHost
{
    /// <summary>No cloud's own: the person's server, an address, or a name of their own for a cloud's.</summary>
    None,

    /// <summary>Azure's, whose certificates public authorities sign.</summary>
    Azure,

    /// <summary>Amazon's Redshift or RDS Proxy, whose certificates public authorities sign.</summary>
    Aws,

    /// <summary>Amazon's RDS or Aurora, whose certificates Amazon's own RDS authorities sign, which no system knows.</summary>
    Rds,
}

/// <summary>The hosts Azure's and Amazon's databases are reached at, every cloud of theirs (the governments', China's,
/// Europe's sovereign one) among them: names under domains only Microsoft or Amazon gives a server.</summary>
public static class CloudHosts
{
    /// <summary>Whose this machine's own localhost and 127.0.0.1 stand for in a test run: azure, aws or rds.</summary>
    [IdentifierHome]
    public const string Variable = "PASSENGER_CLOUD_HOST";

    /// <summary>Whose localhost is: no cloud's but where <see cref="Variable"/> says.</summary>
    [VerbatimWords("a stand-in variable's value refused as Passenger starts, read in English by the developer or test run that set it")]
    public static CloudHost Localhost => Environment.GetEnvironmentVariable(Variable) switch
    {
        null or "" => CloudHost.None,
        "azure" => CloudHost.Azure,
        "aws" => CloudHost.Aws,
        "rds" => CloudHost.Rds,
        string other => throw new InvalidOperationException($"{Variable} is \"{other}\": it takes only azure, aws or rds"),
    };

    /// <summary>Azure SQL, Synapse and Fabric; PostgreSQL's and MySQL's servers lie under the same domains or azure.com's.</summary>
    private static readonly string[] Azure =
    [
        ".database.windows.net", ".database.usgovcloudapi.net", ".database.chinacloudapi.cn", ".database.azure.com", ".postgres.cosmos.azure.com",
        ".sql.azuresynapse.net", ".sql.azuresynapse.usgovcloudapi.net", ".sql.azuresynapse.azure.cn",
        ".database.fabric.microsoft.com", ".datawarehouse.fabric.microsoft.com", ".datawarehouse.pbidedicated.windows.net",
    ];

    /// <summary>Amazon's clouds, each with a domain of its own.</summary>
    private static readonly string[] Amazon =
        [".amazonaws.com", ".amazonaws.com.cn", ".amazonaws.eu", ".c2s.ic.gov", ".sc2s.sgov.gov", ".cloud.adc-e.uk", ".csp.hci.ic.gov"];

    /// <summary>Whose a connection's host is; of several (a driver's list to try in turn), a cloud's where any is, since each is
    /// given the same sign-in.</summary>
    public static CloudHost Of(string hosts)
    {
        CloudHost[] each = [.. hosts.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(One)];
        return each.Where(h => h != CloudHost.None).DefaultIfEmpty(CloudHost.None).Min();
    }

    private static CloudHost One(string host)
    {
        string named = host.Split(':')[0].TrimEnd('.');
        if (named is "localhost" or "127.0.0.1")
        {
            return Localhost;
        }
        if (Azure.Any(domain => named.EndsWith(domain, StringComparison.OrdinalIgnoreCase)))
        {
            return CloudHost.Azure;
        }
        if (Amazon.FirstOrDefault(domain => named.EndsWith(domain, StringComparison.OrdinalIgnoreCase)) is not { } amazon)
        {
            return CloudHost.None;
        }
        // NAME.ID.REGION.rds.amazonaws.com, the region after the service in China; a proxy's ID begins with proxy-.
        string[] labels = named[..^amazon.Length].ToLowerInvariant().Split('.');
        return labels.Any(l => l is "redshift" or "redshift-serverless") || labels.Contains("rds") && labels.Any(l => l.StartsWith("proxy-", StringComparison.Ordinal)) ? CloudHost.Aws
            : labels.Contains("rds") ? CloudHost.Rds
            : CloudHost.None;
    }
}
