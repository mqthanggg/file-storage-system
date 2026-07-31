using FileStorageApi.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FileStorageApi.Infrastructure.Data.Configurations;

public class FileItemConfiguration : IEntityTypeConfiguration<FileItem>
{
    public void Configure(EntityTypeBuilder<FileItem> builder)
    {
        builder.ToTable("files");

        builder.HasKey(f => f.Id);

        builder.Property(f => f.ContainerId)
            .IsRequired();

        builder.Property(f => f.OwnerId)
            .IsRequired();

        builder.Property(f => f.ParentDirectoryId)
            .IsRequired();

        builder.Property(f => f.Path)
            .IsRequired()
            .HasMaxLength(4000);

        builder.Property(f => f.DisplayName)
            .IsRequired()
            .HasMaxLength(255);

        builder.Property(f => f.BlobName)
            .IsRequired()
            .HasMaxLength(4000);

        builder.Property(f => f.SizeBytes)
            .IsRequired();

        builder.Property(f => f.ContentType)
            .IsRequired()
            .HasMaxLength(255);

        builder.Property(f => f.Version)
            .IsRequired()
            .HasDefaultValue(1);

        builder.Property(f => f.ConflictGroupId)
            .IsRequired(false);

        builder.Property(f => f.ConflictType)
            .HasMaxLength(20)
            .IsRequired(false);

        builder.Property(f => f.OriginalFileName)
            .HasMaxLength(255)
            .IsRequired(false);

        builder.Property(f => f.CreatedAt)
            .IsRequired();

        builder.Property(f => f.UpdatedAt)
            .IsRequired();

        // Unique index on (ContainerId, ParentDirectoryId, BlobName)
        builder.HasIndex(f => new { f.ContainerId, f.ParentDirectoryId, f.BlobName })
            .IsUnique();

        // Unique index on (ContainerId, Path, DisplayName)
        builder.HasIndex(f => new { f.ContainerId, f.Path, f.DisplayName })
            .IsUnique();

        // Index on Path for hierarchy queries
        builder.HasIndex(f => new { f.ContainerId, f.Path });

        // Index on BlobName for Event Grid callbacks
        builder.HasIndex(f => new { f.ContainerId, f.BlobName });

        builder.HasIndex(f => f.ConflictGroupId);

        // Navigation relationships
        builder.HasOne(f => f.Container)
            .WithMany()
            .HasForeignKey(f => f.ContainerId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(f => f.Owner)
            .WithMany()
            .HasForeignKey(f => f.OwnerId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(f => f.ParentDirectory)
            .WithMany(d => d.Files)
            .HasForeignKey(f => f.ParentDirectoryId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
