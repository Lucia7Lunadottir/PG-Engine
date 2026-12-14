using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace PG.Core;

/// <summary>Все файлы собранной игры одним зашифрованным файлом. Читать можно из нескольких потоков.</summary>
public sealed class GamePack
{
    private const int HeadSize = 8 + SaltSize + 4, SaltSize = 8;
    private static ReadOnlySpan<byte> Mark => "PGPACK01"u8;

    /// <summary>Где лежит, сколько занимает, сколько было до сжатия.</summary>
    private readonly record struct Entry(long At, int Size, int Full, uint Number);

    private readonly string file;
    private readonly byte[] key, salt;
    private readonly Dictionary<string, Entry> entries = new(StringComparer.Ordinal);

    private GamePack(string file, byte[] key, byte[] salt) => (this.file, this.key, this.salt) = (file, key, salt);

    public IEnumerable<string> Names => entries.Keys;

    public bool Has(string name) => entries.ContainsKey(name);

    public int Size(string name) => entries.TryGetValue(name, out var e) ? e.Full : 0;

    /// <summary>InvalidDataException — файл испорчен или ключ не тот.</summary>
    public static GamePack Open(string path, byte[] key)
    {
        using var from = File.OpenRead(path);
        var head = new byte[HeadSize];
        from.ReadExactly(head);
        if (!head.AsSpan(0, 8).SequenceEqual(Mark)) throw new InvalidDataException("not a game pack");
        var pack = new GamePack(path, key, head[8..(8 + SaltSize)]);
        int size = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(8 + SaltSize));
        if (size <= 0 || size > from.Length) throw new InvalidDataException("bad game pack");
        from.Position = from.Length - size;
        var list = new byte[size];
        from.ReadExactly(list);
        pack.Cipher(list, 0);
        try
        {
            using var json = JsonDocument.Parse(list);
            uint number = 0;
            foreach (var e in json.RootElement.EnumerateArray())
                pack.entries[e[0].GetString()!] = new Entry(e[1].GetInt64(), e[2].GetInt32(), e[3].GetInt32(), ++number);
        }
        catch (JsonException)
        {
            throw new InvalidDataException("wrong key");
        }
        return pack;
    }

    /// <summary>У каждого файла своя гамма: одинаковые файлы зашифрованы по-разному.</summary>
    private void Cipher(Span<byte> data, uint number)
    {
        Span<byte> nonce = stackalloc byte[ChaCha.NonceSize];
        salt.CopyTo(nonce);
        BinaryPrimitives.WriteUInt32LittleEndian(nonce[SaltSize..], number);
        ChaCha.Apply(data, key, nonce);
    }

    public byte[] Read(string name)
    {
        if (!entries.TryGetValue(name, out var e)) throw new FileNotFoundException(name);
        var data = new byte[e.Size];
        using (var from = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16))
        {
            from.Position = e.At;
            from.ReadExactly(data);
        }
        Cipher(data, e.Number);
        if (e.Size == e.Full) return data;
        var full = new byte[e.Full];
        using var zip = new DeflateStream(new MemoryStream(data), CompressionMode.Decompress);
        zip.ReadExactly(full);
        return full;
    }

    /// <summary>files — имя в игре и где взять.</summary>
    public static void Write(string path, byte[] key, IEnumerable<(string Name, byte[] Data)> files)
    {
        var pack = new GamePack(path, key, RandomNumberGenerator.GetBytes(SaltSize));
        using var to = File.Create(path);
        to.Position = HeadSize;
        var list = new List<object[]>();
        uint number = 0;
        foreach (var (name, data) in files)
        {
            var stored = Squeeze(data);
            pack.Cipher(stored, ++number);
            list.Add([name, to.Position, stored.Length, data.Length]);
            to.Write(stored);
        }
        var index = JsonSerializer.SerializeToUtf8Bytes(list);
        pack.Cipher(index, 0);
        to.Write(index);
        to.Position = 0;
        to.Write(Mark);
        to.Write(pack.salt);
        Span<byte> size = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(size, index.Length);
        to.Write(size);
    }

    /// <summary>Картинки и музыка уже сжаты: если не стало заметно меньше, кладём как есть.</summary>
    private static byte[] Squeeze(byte[] data)
    {
        var small = new MemoryStream();
        using (var zip = new DeflateStream(small, CompressionLevel.Fastest, true)) zip.Write(data);
        return small.Length < data.Length * .9 ? small.ToArray() : (byte[])data.Clone();
    }
}
