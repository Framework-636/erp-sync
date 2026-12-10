using Microsoft.EntityFrameworkCore;

namespace ErpSync.Api.Data;

/// <summary>
/// EF Core's view of the cloud database. Each DbSet is one table;
/// EF reads the classes above to know the columns, keys and types.
/// </summary>
public class CloudDbContext(DbContextOptions<CloudDbContext> options) : DbContext(options)
{
    public DbSet<Item> Items => Set<Item>();
    public DbSet<ItemWarehouse> ItemWarehouses => Set<ItemWarehouse>();
    public DbSet<SyncRun> SyncRuns => Set<SyncRun>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Name the tables like the ERP (Item, not Items), so the two databases read the same.
        modelBuilder.Entity<Item>().ToTable("Item");
        modelBuilder.Entity<ItemWarehouse>().ToTable("ItemWarehouse");
        modelBuilder.Entity<SyncRun>().ToTable("SyncRun");
    }
}
