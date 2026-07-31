/**
 * FastCDC (Fast Content-Defined Chunking) implementation in JavaScript
 * Min Chunk: 256 KB, Target Chunk: 1 MB, Max Chunk: 4 MB
 */

const FastCDC = (() => {
    // 256-element GEAR lookup table (32-bit unsigned integers)
    const GEAR = new Uint32Array([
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
    ]);

    const MIN_SIZE = 256 * 1024;       // 256 KB
    const TARGET_SIZE = 1 * 1024 * 1024; // 1 MB
    const MAX_SIZE = 4 * 1024 * 1024;   // 4 MB

    const MASK_S = 0x001fffff; // 21 bits for size < Target
    const MASK_L = 0x0007ffff; // 19 bits for size >= Target

    /**
     * Chunks an ArrayBuffer using FastCDC and calculates SHA-256 hashes per chunk.
     * @param {ArrayBuffer} arrayBuffer 
     * @returns {Promise<Array<{offset: number, size: number, hashHex: string, data: Uint8Array}>>}
     */
    async function chunkBuffer(arrayBuffer) {
        const bytes = new Uint8Array(arrayBuffer);
        const totalSize = bytes.length;
        const chunks = [];
        let offset = 0;

        while (offset < totalSize) {
            const remaining = totalSize - offset;

            // If remaining bytes are <= MIN_SIZE, form the last chunk directly
            if (remaining <= MIN_SIZE) {
                const chunkData = bytes.subarray(offset, totalSize);
                const hashHex = await computeSha256Hex(chunkData);
                chunks.push({
                    offset,
                    size: chunkData.length,
                    hashHex,
                    data: chunkData
                });
                break;
            }

            let chunkSize = MIN_SIZE;
            let hash = 0;

            // Compute initial rolling hash for MIN_SIZE
            for (let i = 0; i < MIN_SIZE; i++) {
                const b = bytes[offset + i];
                hash = (((hash << 1) >>> 0) + GEAR[b]) >>> 0;
            }

            const maxChunkLength = Math.min(MAX_SIZE, remaining);

            // Roll hash beyond MIN_SIZE up to maxChunkLength
            while (chunkSize < maxChunkLength) {
                const b = bytes[offset + chunkSize];
                hash = (((hash << 1) >>> 0) + GEAR[b]) >>> 0;
                chunkSize++;

                const mask = chunkSize < TARGET_SIZE ? MASK_S : MASK_L;
                if ((hash & mask) === 0) {
                    break; // Cut point found
                }
            }

            const chunkData = bytes.subarray(offset, offset + chunkSize);
            const hashHex = await computeSha256Hex(chunkData);
            chunks.push({
                offset,
                size: chunkSize,
                hashHex,
                data: chunkData
            });

            offset += chunkSize;
        }

        return chunks;
    }

    /**
     * Computes hex SHA-256 hash using Web Crypto API.
     * @param {Uint8Array} data 
     * @returns {Promise<string>}
     */
    async function computeSha256Hex(data) {
        const hashBuf = await crypto.subtle.digest('SHA-256', data);
        const hashArray = Array.from(new Uint8Array(hashBuf));
        return hashArray.map(b => b.toString(16).padStart(2, '0')).join('');
    }

    return {
        chunkBuffer,
        computeSha256Hex,
        MIN_SIZE,
        TARGET_SIZE,
        MAX_SIZE
    };
})();
