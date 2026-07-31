using FileStorageApi.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FileStorageApi.Infrastructure.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<User> Users { get; set; } = null!;
    public DbSet<Container> Containers { get; set; } = null!;
    public DbSet<DirectoryItem> Directories { get; set; } = null!;
    public DbSet<FileItem> Files { get; set; } = null!;
    public DbSet<Block> Blocks { get; set; } = null!;
    public DbSet<FileBlock> FileBlocks { get; set; } = null!;

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        base.OnConfiguring(optionsBuilder);
        optionsBuilder.UseSnakeCaseNamingConvention();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
