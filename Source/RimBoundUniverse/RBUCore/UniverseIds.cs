using System;
using System.Text;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// Deterministic identity and seed derivation for the RBU universe.
    ///
    /// Design notes (see docs/宇宙模组_方案评估与细化.md, section 3.2):
    /// - Coordinates stay in the Starbound int32 range; all intermediate math uses long.
    /// - 64-bit hashes are required: Verse.StableStringHash is only 32-bit and would
    ///   collide noticeably across the ~1.8e19 coordinate space.
    /// - MurmurHash3 x64 128 is used and the low 64 bits are kept. The implementation
    ///   below is endian-independent (explicit little-endian reads).
    /// </summary>
    public static class UniverseIds
    {
        private const ulong C1 = 0x87c37b91114253d5UL;
        private const ulong C2 = 0x4cf5ad432745937fUL;
        private const ulong DefaultSeed = 0x5242554e49565631UL; // "RBUNIV1"

        // v7.4: per-thread scratch buffer. Hash64 runs per tile during worldgen;
        // allocating a UTF-8 byte[] each call was a major GC source.
        [ThreadStatic] private static byte[] utf8Scratch;

        public static ulong Hash64(string text)
        {
            if (text == null) text = string.Empty;
            int needed = Encoding.UTF8.GetMaxByteCount(text.Length);
            byte[] buffer = utf8Scratch;
            if (buffer == null || buffer.Length < needed)
            {
                buffer = new byte[Math.Max(needed, 256)];
                utf8Scratch = buffer;
            }
            int byteCount = Encoding.UTF8.GetBytes(text, 0, text.Length, buffer, 0);
            // The historical implementation mixed with the CHARACTER count,
            // not the byte count. Keep it so every existing seed is unchanged.
            return Hash64(buffer, byteCount, text.Length);
        }

        /// <summary>
        /// Allocation-free equivalent of Hash64(prefix + value) for hot loops
        /// (e.g. per-tile biome hashing). Produces exactly the same 64-bit
        /// result as the string overload, including the historical character
        /// count mixing.
        /// </summary>
        public static ulong Hash64(string prefix, int value)
        {
            if (prefix == null) prefix = string.Empty;
            long number = value < 0 ? -(long)value : value;
            int digitCount = value < 0 ? 1 : 0;
            long count = number;
            do
            {
                digitCount++;
                count /= 10;
            } while (count > 0);
            int needed = Encoding.UTF8.GetMaxByteCount(prefix.Length) + digitCount;
            byte[] buffer = utf8Scratch;
            if (buffer == null || buffer.Length < needed)
            {
                buffer = new byte[Math.Max(needed, 256)];
                utf8Scratch = buffer;
            }
            int byteCount = Encoding.UTF8.GetBytes(prefix, 0, prefix.Length, buffer, 0);
            int digitStart = byteCount;
            if (value < 0) buffer[byteCount++] = (byte)'-';
            int end = digitStart + digitCount;
            int pos = end;
            long digits = number;
            do
            {
                buffer[--pos] = (byte)('0' + (int)(digits % 10));
                digits /= 10;
            } while (digits > 0);
            return Hash64(buffer, end, (long)prefix.Length + digitCount);
        }

        public static ulong Hash64(long a, long b)
        {
            byte[] buffer = longScratch ?? (longScratch = new byte[8 * 4]);
            WriteUInt64LE(buffer, 0, unchecked((ulong)a));
            WriteUInt64LE(buffer, 8, unchecked((ulong)b));
            return Hash64(buffer, 16, 16);
        }

        public static ulong Hash64(long a, long b, long c)
        {
            byte[] buffer = longScratch ?? (longScratch = new byte[8 * 4]);
            WriteUInt64LE(buffer, 0, unchecked((ulong)a));
            WriteUInt64LE(buffer, 8, unchecked((ulong)b));
            WriteUInt64LE(buffer, 16, unchecked((ulong)c));
            return Hash64(buffer, 24, 24);
        }

        public static ulong Hash64(long a, long b, long c, long d)
        {
            byte[] buffer = longScratch ?? (longScratch = new byte[8 * 4]);
            WriteUInt64LE(buffer, 0, unchecked((ulong)a));
            WriteUInt64LE(buffer, 8, unchecked((ulong)b));
            WriteUInt64LE(buffer, 16, unchecked((ulong)c));
            WriteUInt64LE(buffer, 24, unchecked((ulong)d));
            return Hash64(buffer, 32, 32);
        }

        [ThreadStatic] private static byte[] longScratch;

        public static ulong Hash64(params long[] values)
        {
            if (values == null || values.Length == 0) return Hash64(new byte[0], 0, 0L);
            int byteCount = checked(values.Length * 8);
            byte[] bytes = new byte[byteCount];
            for (int i = 0; i < values.Length; i++)
            {
                WriteUInt64LE(bytes, i * 8, unchecked((ulong)values[i]));
            }
            return Hash64(bytes, byteCount, byteCount);
        }

        public static ulong Hash64(ulong value)
        {
            byte[] buffer = longScratch ?? (longScratch = new byte[8 * 4]);
            WriteUInt64LE(buffer, 0, value);
            return Hash64(buffer, 8, 8);
        }

        /// <summary>Hash of a byte buffer with an explicit byte count (UTF-8 char count for strings).</summary>
        private static ulong Hash64(byte[] data, int byteCount, long length)
        {
            ulong h1 = DefaultSeed;
            ulong h2 = DefaultSeed;
            int nblocks = byteCount / 16;

            for (int i = 0; i < nblocks; i++)
            {
                int off = i * 16;
                ulong k1 = ReadUInt64LE(data, off);
                ulong k2 = ReadUInt64LE(data, off + 8);

                k1 *= C1;
                k1 = Rotl(k1, 31);
                k1 *= C2;
                h1 ^= k1;

                h1 = Rotl(h1, 27);
                h1 += h2;
                h1 = h1 * 5UL + 0x52dce729UL;

                k2 *= C2;
                k2 = Rotl(k2, 33);
                k2 *= C1;
                h2 ^= k2;

                h2 = Rotl(h2, 31);
                h2 += h1;
                h2 = h2 * 5UL + 0x38495ab5UL;
            }

            int tailOff = nblocks * 16;
            ulong t1 = 0UL;
            ulong t2 = 0UL;
            int tailLen = byteCount - tailOff;
            if (tailLen == 15) t2 ^= (ulong)data[tailOff + 14] << 48;
            if (tailLen >= 14) t2 ^= (ulong)data[tailOff + 13] << 40;
            if (tailLen >= 13) t2 ^= (ulong)data[tailOff + 12] << 32;
            if (tailLen >= 12) t2 ^= (ulong)data[tailOff + 11] << 24;
            if (tailLen >= 11) t2 ^= (ulong)data[tailOff + 10] << 16;
            if (tailLen >= 10) t2 ^= (ulong)data[tailOff + 9] << 8;
            if (tailLen >= 9)
            {
                t2 ^= data[tailOff + 8];
                t2 *= C2;
                t2 = Rotl(t2, 33);
                t2 *= C1;
                h2 ^= t2;
            }
            if (tailLen == 8) t1 ^= (ulong)data[tailOff + 7] << 56;
            if (tailLen >= 7) t1 ^= (ulong)data[tailOff + 6] << 48;
            if (tailLen >= 6) t1 ^= (ulong)data[tailOff + 5] << 40;
            if (tailLen >= 5) t1 ^= (ulong)data[tailOff + 4] << 32;
            if (tailLen >= 4) t1 ^= (ulong)data[tailOff + 3] << 24;
            if (tailLen >= 3) t1 ^= (ulong)data[tailOff + 2] << 16;
            if (tailLen >= 2) t1 ^= (ulong)data[tailOff + 1] << 8;
            if (tailLen >= 1)
            {
                t1 ^= data[tailOff];
                t1 *= C1;
                t1 = Rotl(t1, 31);
                t1 *= C2;
                h1 ^= t1;
            }

            h1 ^= unchecked((ulong)length);
            h2 ^= unchecked((ulong)length);
            h1 += h2;
            h2 += h1;
            h1 = Fmix(h1);
            h2 = Fmix(h2);
            h1 += h2;
            return h1;
        }

        /// <summary>
        /// v7.48: actual user seed for a new universe. Same seed text is
        /// reproducible by default; timeDifferential mixes in the caller's
        /// machine ticks so otherwise identical seeds diverge.
        /// </summary>
        public static ulong UserSeed(string seedText, bool timeDifferential, long utcTicks)
        {
            ulong seed = Hash64("RBU:USERSEED:" + (seedText ?? string.Empty));
            if (!timeDifferential) return seed;
            return Hash64(unchecked((long)seed), utcTicks);
        }

        public static string NewUniverseId(string seedText)
        {
            return NewUniverseId(seedText, false, 0L);
        }

        public static string NewUniverseId(string seedText, bool timeDifferential, long utcTicks)
        {
            return "U-" + UserSeed(seedText, timeDifferential, utcTicks).ToString("x16");
        }

        public static ulong UniverseSeed(string universeId)
        {
            return Hash64("RBU:SEED:" + (universeId ?? string.Empty));
        }

        /// <summary>Deterministic seed for a star system at a coordinate.</summary>
        public static ulong SystemSeed(string universeId, int x, int y)
        {
            ulong seed = UniverseSeed(universeId);
            return Hash64(unchecked((long)seed), (long)x, (long)y);
        }

        public static string SystemId(string universeId, int x, int y)
        {
            return "S-" + SystemSeed(universeId, x, y).ToString("x16");
        }

        /// <summary>Number of planets in a system (1..7), derived from the system seed.</summary>
        public static int PlanetCount(string systemId)
        {
            ulong h = Hash64("RBU:PLANETCOUNT:" + (systemId ?? string.Empty));
            return 1 + (int)(h % 7UL);
        }

        /// <summary>Number of moons for a planet (0..2), derived from its seed.</summary>
        public static int MoonCount(ulong planetSeed)
        {
            ulong h = Hash64(unchecked((long)planetSeed), 0x4D4F4F4EL);
            return (int)(h % 3UL);
        }

        public static ulong PlanetSeed(string systemId, int planetIndex)
        {
            return Hash64("RBU:PLANET:" + (systemId ?? string.Empty) + ":" + planetIndex);
        }

        public static ulong MoonSeed(ulong planetSeed, int moonIndex)
        {
            return Hash64(unchecked((long)planetSeed), (long)moonIndex, 0x4D4F4F4EL); // "MOON"
        }

        public static string PlanetId(string systemId, int planetIndex)
        {
            return "P-" + PlanetSeed(systemId, planetIndex).ToString("x16");
        }

        public static string MoonId(ulong planetSeed, int moonIndex)
        {
            // v3.8: distinct prefix keeps moon catalog files separate from
            // planet .world files even though both are hash-derived.
            return "M-" + MoonSeed(planetSeed, moonIndex).ToString("x16");
        }

        /// <summary>Seed string to feed into World.info.seedString for a planet.</summary>
        public static string WorldSeedString(ulong planetSeed)
        {
            return "RBU-" + planetSeed.ToString("x16");
        }

        private static ulong Rotl(ulong x, int r)
        {
            return (x << r) | (x >> (64 - r));
        }

        private static ulong Fmix(ulong k)
        {
            k ^= k >> 33;
            k *= 0xff51afd7ed558ccdUL;
            k ^= k >> 33;
            k *= 0xc4ceb9fe1a85ec53UL;
            k ^= k >> 33;
            return k;
        }

        private static ulong ReadUInt64LE(byte[] data, int offset)
        {
            ulong result = 0UL;
            for (int i = 0; i < 8; i++) result |= (ulong)data[offset + i] << (i * 8);
            return result;
        }

        private static void WriteUInt64LE(byte[] data, int offset, ulong value)
        {
            for (int i = 0; i < 8; i++) data[offset + i] = (byte)(value >> (i * 8));
        }
    }
}
