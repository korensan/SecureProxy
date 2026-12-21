using Microsoft.EntityFrameworkCore;
using SecureProxy.Api.Entities;

namespace SecureProxy.Api.Data;

// This class talks to the database.
// Each DbSet is one table.
public class ProxyDbContext : DbContext
{
    public ProxyDbContext(DbContextOptions<ProxyDbContext> options)
        : base(options)
    {
    }

    public DbSet<Destination> Destinations => Set<Destination>();

    public DbSet<Operation> Operations => Set<Operation>();

    public DbSet<ParameterRule> ParameterRules => Set<ParameterRule>();

    public DbSet<HeaderRule> HeaderRules => Set<HeaderRule>();

    public DbSet<EncryptionProfile> EncryptionProfiles => Set<EncryptionProfile>();

    public DbSet<RequestLog> RequestLogs => Set<RequestLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Operation>()
            .HasIndex(operation => operation.Key)
            .IsUnique();

        var rowVersion = modelBuilder.Entity<Operation>()
            .Property(operation => operation.RowVersion)
            .IsConcurrencyToken();

        // SQL Server fills this itself. SQLite tests set it in SaveChanges.
        if (Database.IsSqlServer())
        {
            rowVersion.IsRowVersion();
        }

        modelBuilder.Entity<ParameterRule>()
            .HasIndex(rule => new { rule.OperationId, rule.Name })
            .IsUnique();

        modelBuilder.Entity<HeaderRule>()
            .HasIndex(rule => new { rule.OperationId, rule.Name })
            .IsUnique();
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        TouchRowVersions();
        return await base.SaveChangesAsync(cancellationToken);
    }

    private void TouchRowVersions()
    {
        if (Database.IsSqlServer())
        {
            return;
        }

        foreach (var entry in ChangeTracker.Entries<Operation>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                entry.Entity.RowVersion = Guid.NewGuid().ToByteArray();
            }
        }
    }
}
