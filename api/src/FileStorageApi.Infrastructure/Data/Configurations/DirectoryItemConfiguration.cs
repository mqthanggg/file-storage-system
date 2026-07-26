using FileStorageApi.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FileStorageApi.Infrastructure.Data.Configurations;

public class DirectoryItemConfiguration : IEntityTypeConfiguration<DirectoryItem>
{
    public void Configure(EntityTypeBuilder<DirectoryItem> builder)
    {
        builder.ToTable("directories");

        builder.HasKey(d => d.Id);

        builder.Property(d => d.ContainerId)
            .IsRequired();

        builder.Property(d => d.OwnerId)
            .IsRequired();

        builder.Property(d => d.ParentDirectoryId)
            .IsRequired(false);

        builder.Property(d => d.Path)
            .IsRequired()
            .HasMaxLength(4000);

        builder.Property(d => d.Name)
            .IsRequired()
            .HasMaxLength(255);

        builder.Property(d => d.BlobPrefix)
            .IsRequired()
            .HasMaxLength(4000);

        builder.Property(d => d.Version)
            .IsRequired()
            .HasDefaultValue(1);

        builder.Property(d => d.CreatedAt)
            .IsRequired();

        builder.Property(d => d.UpdatedAt)
            .IsRequired();

        // Unique index on (ContainerId, ParentDirectoryId, Name)
        builder.HasIndex(d => new { d.ContainerId, d.ParentDirectoryId, d.Name })
            .IsUnique();

        // Index on Path for fast prefix/hierarchy queries
        builder.HasIndex(d => new { d.ContainerId, d.Path });

        // Navigation relationships
        builder.HasOne(d => d.Container)
            .WithMany()
            .HasForeignKey(d => d.ContainerId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(d => d.Owner)
            .WithMany()
            .HasForeignKey(d => d.OwnerId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(d => d.ParentDirectory)
            .WithMany(d => d.SubDirectories)
            .HasForeignKey(d => d.ParentDirectoryId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
