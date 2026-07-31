using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace FileStorageApi.SyncClient;

public record CdcChunk(long Offset, int Size, string HashHex, byte[] Data);

public static class FastCdcEngine
{
    private static readonly uint[] GEAR = new uint[256]
    {
        0x038c117d, 0x15f1fb04, 0x93110292, 0xd0e835e5, 0x4864c39b, 0x5a18a994, 0x2287c8ea, 0x51c360be,
        0x56a64426, 0x3d30b91e, 0x37a6b8c9, 0xa15cc8f5, 0xef7a7e7a, 0x4e6526eb, 0x82f2545d, 0x501a3eb2,
        0x1927e1a3, 0x38ebf5ad, 0x446d3e75, 0xb8022a10, 0x1712a4df, 0x4b7e804f, 0x6e2f1fbb, 0x6e9f195d,
        0x4544d62e, 0x195155f8, 0x76b6697b, 0xa376c66d, 0xd11624cb, 0x0ef9ee46, 0x47e38714, 0x54e7d4bc,
        0x3648eb3a, 0xa518db62, 0x1bb6f4f2, 0x1810ee32, 0x5d46ecf7, 0x27f58d04, 0x72a56976, 0x49ca3a42,
        0x9c3e98eb, 0x4296715f, 0xa9c362ab, 0x05466826, 0xd23e5900, 0x6737bb96, 0x759a22f3, 0x672d5473,
        0x5057a627, 0xc7c920f7, 0x91d90e0b, 0x71790933, 0x3f5c7198, 0x6d9f9c7e, 0x8085d7b5, 0x5a188f58,
        0x503023e3, 0x10f639ff, 0x3708aeb5, 0x0cbfa515, 0x344b1c7f, 0x0286efdf, 0x4a47a13d, 0x5e56d47b,
        0x0113c0b1, 0x8a92350a, 0xb03b749d, 0xf6cfed65, 0x651c6c51, 0x71b6982b, 0x629c118e, 0x07dc4c99,
        0x5393b4f6, 0x52467d30, 0xc9f94f9e, 0x7e83b487, 0x369622d1, 0xc8766c6b, 0x1634b0fb, 0xa7b830d9,
        0x0986eeef, 0xc107bb47, 0x7e84ef2a, 0x4a4f89d3, 0xd31c19b0, 0xb6fb8533, 0x82f2545d, 0x501a3eb2,
        0x1927e1a3, 0x38ebf5ad, 0x446d3e75, 0xb8022a10, 0x1712a4df, 0x4b7e804f, 0x6e2f1fbb, 0x6e9f195d,
        0x9c3e98eb, 0x4296715f, 0xa9c362ab, 0x05466826, 0xd23e5900, 0x6737bb96, 0x759a22f3, 0x672d5473,
        0x5057a627, 0xc7c920f7, 0x91d90e0b, 0x71790933, 0x3f5c7198, 0x6d9f9c7e, 0x8085d7b5, 0x5a188f58,
        0x0113c0b1, 0x8a92350a, 0xb03b749d, 0xf6cfed65, 0x651c6c51, 0x71b6982b, 0x629c118e, 0x07dc4c99,
        0x5393b4f6, 0x52467d30, 0xc9f94f9e, 0x7e83b487, 0x369622d1, 0xc8766c6b, 0x1634b0fb, 0xa7b830d9,
        0x2e061803, 0x738d8f99, 0xb65529f7, 0x72a56976, 0x49ca3a42, 0xd0e835e5, 0x4864c39b, 0x5a18a994,
        0x2287c8ea, 0x51c360be, 0x56a64426, 0x3d30b91e, 0x37a6b8c9, 0xa15cc8f5, 0xef7a7e7a, 0x4e6526eb,
        0x503023e3, 0x10f639ff, 0x3708aeb5, 0x0cbfa515, 0x344b1c7f, 0x0286efdf, 0x4a47a13d, 0x5e56d47b,
        0x0986eeef, 0xc107bb47, 0x7e84ef2a, 0x4a4f89d3, 0xd31c19b0, 0xb6fb8533, 0x82f2545d, 0x501a3eb2,
        0x038c117d, 0x15f1fb04, 0x93110292, 0xd0e835e5, 0x4864c39b, 0x5a18a994, 0x2287c8ea, 0x51c360be,
        0x56a64426, 0x3d30b91e, 0x37a6b8c9, 0xa15cc8f5, 0xef7a7e7a, 0x4e6526eb, 0x82f2545d, 0x501a3eb2,
        0x1927e1a3, 0x38ebf5ad, 0x446d3e75, 0xb8022a10, 0x1712a4df, 0x4b7e804f, 0x6e2f1fbb, 0x6e9f195d,
        0x4544d62e, 0x195155f8, 0x76b6697b, 0xa376c66d, 0xd11624cb, 0x0ef9ee46, 0x47e38714, 0x54e7d4bc,
        0x3648eb3a, 0xa518db62, 0x1bb6f4f2, 0x1810ee32, 0x5d46ecf7, 0x27f58d04, 0x72a56976, 0x49ca3a42,
        0x9c3e98eb, 0x4296715f, 0xa9c362ab, 0x05466826, 0xd23e5900, 0x6737bb96, 0x759a22f3, 0x672d5473,
        0x5057a627, 0xc7c920f7, 0x91d90e0b, 0x71790933, 0x3f5c7198, 0x6d9f9c7e, 0x8085d7b5, 0x5a188f58,
        0x503023e3, 0x10f639ff, 0x3708aeb5, 0x0cbfa515, 0x344b1c7f, 0x0286efdf, 0x4a47a13d, 0x5e56d47b,
        0x0113c0b1, 0x8a92350a, 0xb03b749d, 0xf6cfed65, 0x651c6c51, 0x71b6982b, 0x629c118e, 0x07dc4c99,
        0x5393b4f6, 0x52467d30, 0xc9f94f9e, 0x7e83b487, 0x369622d1, 0xc8766c6b, 0x1634b0fb, 0xa7b830d9,
        0x0986eeef, 0xc107bb47, 0x7e84ef2a, 0x4a4f89d3, 0xd31c19b0, 0xb6fb8533, 0x82f2545d, 0x501a3eb2,
        0x1927e1a3, 0x38ebf5ad, 0x446d3e75, 0xb8022a10, 0x1712a4df, 0x4b7e804f, 0x6e2f1fbb, 0x6e9f195d
    };

    public const int MinSize = 256 * 1024;        // 256 KB
    public const int TargetSize = 1 * 1024 * 1024; // 1 MB
    public const int MaxSize = 4 * 1024 * 1024;    // 4 MB

    public const uint MaskS = 0x001fffff;
    public const uint MaskL = 0x0007ffff;

    public static List<CdcChunk> ChunkBuffer(byte[] bytes)
    {
        var chunks = new List<CdcChunk>();
        int totalSize = bytes.Length;
        int offset = 0;

        Console.WriteLine($"[FastCDC] ⚙️ Starting FastCDC rolling hash chunking on buffer ({totalSize} bytes)...");

        using var sha256 = SHA256.Create();

        while (offset < totalSize)
        {
            int remaining = totalSize - offset;
            if (remaining <= MinSize)
            {
                var chunkData = new byte[remaining];
                Array.Copy(bytes, offset, chunkData, 0, remaining);
                string lastHashHex = Convert.ToHexStringLower(sha256.ComputeHash(chunkData));
                var chunk = new CdcChunk(offset, remaining, lastHashHex, chunkData);
                chunks.Add(chunk);
                Console.WriteLine($"[FastCDC] 📦 Final Chunk #{chunks.Count}: Offset={offset}, Size={remaining} B, SHA-256={lastHashHex.Substring(0, 16)}...");
                break;
            }

            int chunkSize = MinSize;
            uint hash = 0;

            for (int i = 0; i < MinSize; i++)
            {
                byte b = bytes[offset + i];
                hash = (hash << 1) + GEAR[b];
            }

            int maxChunkLength = Math.Min(MaxSize, remaining);

            while (chunkSize < maxChunkLength)
            {
                byte b = bytes[offset + chunkSize];
                hash = (hash << 1) + GEAR[b];
                chunkSize++;

                uint mask = chunkSize < TargetSize ? MaskS : MaskL;
                if ((hash & mask) == 0)
                {
                    break;
                }
            }

            var data = new byte[chunkSize];
            Array.Copy(bytes, offset, data, 0, chunkSize);
            string hashHex = Convert.ToHexStringLower(sha256.ComputeHash(data));
            var c = new CdcChunk(offset, chunkSize, hashHex, data);
            chunks.Add(c);
            Console.WriteLine($"[FastCDC] 📦 Chunk #{chunks.Count}: Offset={offset}, Size={chunkSize} B, SHA-256={hashHex.Substring(0, 16)}...");

            offset += chunkSize;
        }

        Console.WriteLine($"[FastCDC] ✅ Chunking completed. Total generated blocks: {chunks.Count}");
        return chunks;
    }

    public static List<CdcChunk> ChunkFile(string filePath)
    {
        Console.WriteLine($"[FastCDC] Reading file bytes for FastCDC: {filePath}");
        byte[] bytes = File.ReadAllBytes(filePath);
        return ChunkBuffer(bytes);
    }
}
