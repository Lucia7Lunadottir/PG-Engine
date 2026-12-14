using System.Buffers.Binary;

namespace PG.Core;

/// <summary>Шифр ChaCha20 (RFC 8439). Свой, чтобы собранной игре не нужны были библиотеки системы. Зашифровать и расшифровать — одно и то же.</summary>
public static class ChaCha
{
    public const int KeySize = 32, NonceSize = 12;
    private const int Block = 64;

    public static void Apply(Span<byte> data, ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, uint counter = 1)
    {
        Span<uint> start = stackalloc uint[16], now = stackalloc uint[16];
        (start[0], start[1], start[2], start[3]) = (0x61707865, 0x3320646e, 0x79622d32, 0x6b206574);
        for (int i = 0; i < 8; i++) start[4 + i] = BinaryPrimitives.ReadUInt32LittleEndian(key[(i * 4)..]);
        for (int i = 0; i < 3; i++) start[13 + i] = BinaryPrimitives.ReadUInt32LittleEndian(nonce[(i * 4)..]);
        Span<byte> stream = stackalloc byte[Block];
        for (int at = 0; at < data.Length; at += Block)
        {
            start[12] = counter++;
            start.CopyTo(now);
            for (int round = 0; round < 10; round++)
            {
                Mix(now, 0, 4, 8, 12);
                Mix(now, 1, 5, 9, 13);
                Mix(now, 2, 6, 10, 14);
                Mix(now, 3, 7, 11, 15);
                Mix(now, 0, 5, 10, 15);
                Mix(now, 1, 6, 11, 12);
                Mix(now, 2, 7, 8, 13);
                Mix(now, 3, 4, 9, 14);
            }
            for (int i = 0; i < 16; i++)
                BinaryPrimitives.WriteUInt32LittleEndian(stream[(i * 4)..], now[i] + start[i]);
            var part = data.Slice(at, Math.Min(Block, data.Length - at));
            for (int i = 0; i < part.Length; i++) part[i] ^= stream[i];
        }
    }

    private static void Mix(Span<uint> s, int a, int b, int c, int d)
    {
        s[a] += s[b];
        s[d] = uint.RotateLeft(s[d] ^ s[a], 16);
        s[c] += s[d];
        s[b] = uint.RotateLeft(s[b] ^ s[c], 12);
        s[a] += s[b];
        s[d] = uint.RotateLeft(s[d] ^ s[a], 8);
        s[c] += s[d];
        s[b] = uint.RotateLeft(s[b] ^ s[c], 7);
    }
}
