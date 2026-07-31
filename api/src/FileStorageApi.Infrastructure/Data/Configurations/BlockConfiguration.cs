using FileStorageApi.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FileStorageApi.Infrastructure.Data.Configurations;

public class BlockConfiguration : IEntityTypeConfiguration<Block>
{
    public void Configure(EntityTypeBuilder<Block> builder)
    {
        builder.ToTable("blocks");

        builder.HasKey(b => b.Id);

        builder.Property(b => b.Hash)
            .IsRequired()
            .HasMaxLength(64);

        builder.HasIndex(b => b.Hash)
            .IsUnique();

        builder.Property(b => b.SizeBytes)
            .IsRequired();

        builder.Property(b => b.BlobBlockId)
            .IsRequired()
            .HasMaxLength(255);

        builder.Property(b => b.CreatedAt)
            .IsRequired();

        builder.HasMany(b => b.FileBlocks)
            .WithOne(fb => fb.Block)
            .HasForeignKey(fb => fb.BlockId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
