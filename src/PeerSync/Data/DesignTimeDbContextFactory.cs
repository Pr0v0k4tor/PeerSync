using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
namespace PeerSync.Data;

// Нужна только для миграций
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<PeerSyncDbContext>
{
    public PeerSyncDbContext CreateDbContext(string[] args)
    {
        var cs = Environment.GetEnvironmentVariable("PEERSYNC_CONNECTION")
                 ?? @"Server=(localdb)\MSSQLLocalDB;Database=PeerSync;Trusted_Connection=True;TrustServerCertificate=True;";
        var options = new DbContextOptionsBuilder<PeerSyncDbContext>().UseSqlServer(cs).Options;
        return new PeerSyncDbContext(options);
    }
}
