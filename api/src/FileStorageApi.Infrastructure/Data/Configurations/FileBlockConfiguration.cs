using FileStorageApi.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FileStorageApi.Infrastructure.Data.Configurations;

public class FileBlockConfiguration : IEntityTypeConfiguration<FileBlock>
{
    public void Configure(EntityTypeBuilder<FileBlock> builder)
    {
        builder.ToTable("file_blocks");

        builder.HasKey(fb => new { fb.FileId, fb.BlockId, fb.SequenceNumber });

        builder.Property(fb => fb.SequenceNumber)
            .IsRequired();

        builder.HasOne(fb => fb.File)
            .WithMany(f => f.FileBlocks)
            .HasForeignKey(fb => fb.FileId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(fb => fb.Block)
            .WithMany(b => b.FileBlocks)
            .HasForeignKey(fb => fb.BlockId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
