using Microsoft.EntityFrameworkCore;
using StandUp.Data.Entities;

namespace StandUp.Data;

public class AppDbContext : DbContext
{
    public DbSet<UserConfig> UserConfigs { get; set; } = null!;
    public DbSet<SessionRecord> SessionRecords { get; set; } = null!;

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        var dbDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "StandUp");
        Directory.CreateDirectory(dbDir);
        options.UseSqlite($"Data Source={Path.Combine(dbDir, "standup.db")}");
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SessionRecord>()
            .Property(e => e.Status)
            .HasConversion<string>();
    }
}
