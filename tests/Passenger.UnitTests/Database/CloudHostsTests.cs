using Passenger.App.Database;

namespace Passenger.UnitTests.Database;

/// <summary>Whose a database's host is told by its name alone, in every cloud of Azure's and Amazon's.</summary>
public sealed class CloudHostsTests
{
    [Fact]
    public void A_clouds_own_hosts_are_told_from_any_other() => Cases.Each(
        ((string Host, CloudHost Whose)[])
        [
            ("shop.database.windows.net", CloudHost.Azure),
            ("SHOP.privatelink.DATABASE.windows.net.", CloudHost.Azure),
            ("shop.0a1b2c3d.database.windows.net", CloudHost.Azure),
            ("shop.postgres.database.azure.com", CloudHost.Azure),
            ("shop.mysql.database.chinacloudapi.cn", CloudHost.Azure),
            ("shop.postgres.database.usgovcloudapi.net", CloudHost.Azure),
            ("shop-ondemand.sql.azuresynapse.net", CloudHost.Azure),
            ("shop.database.fabric.microsoft.com", CloudHost.Azure),
            ("shop.abc123.us-east-1.rds.amazonaws.com", CloudHost.Rds),
            ("shop.cluster-abc123.us-gov-west-1.rds.amazonaws.com", CloudHost.Rds),
            ("shop.abc123.rds.cn-north-1.amazonaws.com.cn", CloudHost.Rds),
            ("shop.abc123.eusc-de-east-1.rds.amazonaws.eu", CloudHost.Rds),
            ("shop.proxy-abc123.us-east-1.rds.amazonaws.com", CloudHost.Aws),
            ("read.endpoint.proxy-abc123.us-east-1.rds.amazonaws.com", CloudHost.Aws),
            ("shop.abc123.us-west-2.redshift.amazonaws.com", CloudHost.Aws),
            ("shop.111122223333.us-east-1.redshift-serverless.amazonaws.com", CloudHost.Aws),
            ("127.0.0.1,shop.postgres.database.azure.com:5432", CloudHost.Azure),
            ("ec2-1-2-3-4.compute-1.amazonaws.com", CloudHost.None),
            ("shop.eastus.cloudapp.azure.com", CloudHost.None),
            ("database.windows.net.example.com", CloudHost.None),
            ("shopdatabase.windows.net", CloudHost.None),
            ("localhost", CloudHost.None),
            ("", CloudHost.None),
        ],
        row => Assert.Equal(row.Whose, CloudHosts.Of(row.Host)));
}
