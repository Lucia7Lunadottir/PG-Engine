using System.IO.Compression;
using System.Text;

namespace PG.Import.Fbx;

/// <summary>
/// Чтение двоичного FBX (так его пишут Unity-пакеты, Maya, 3ds Max, Blender) — по описанию формата: заголовок
/// «Kaydara FBX Binary», версия, потом записи узлов: где кончается, сколько значений, длина значений, имя, значения, дети.
/// С версии 7500 длины и смещения 64-битные. Массивы бывают сжаты zlib. Своё чтение, без Autodesk FBX SDK и без кода Blender.
/// </summary>
public static class FbxReader
{
    private static readonly byte[] Magic = "Kaydara FBX Binary  \0"u8.ToArray();

    /// <summary>Корень: его дети — FBXHeaderExtension, GlobalSettings, Objects, Connections…; версия файла (7400, 7500…).</summary>
    public static (FbxNode Root, int Version) Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length < 27 || !bytes.AsSpan(0, Magic.Length).SequenceEqual(Magic)) throw new InvalidDataException("not a binary FBX");
        int version = BitConverter.ToInt32(bytes, 23);
        using var reader = new BinaryReader(new MemoryStream(bytes), Encoding.UTF8);
        reader.BaseStream.Position = 27;
        var top = new List<FbxNode>();
        while (Node(reader, version) is { } node) top.Add(node);
        return (new FbxNode("", [], top), version);
    }

    /// <summary>Одна запись узла; null — пустая запись (конец списка детей) или конец файла.</summary>
    private static FbxNode? Node(BinaryReader r, int version)
    {
        bool wide = version >= 7500;
        if (r.BaseStream.Length - r.BaseStream.Position < (wide ? 25 : 13)) return null;
        long end = wide ? (long)r.ReadUInt64() : r.ReadUInt32();
        long count = wide ? (long)r.ReadUInt64() : r.ReadUInt32();
        _ = wide ? (long)r.ReadUInt64() : r.ReadUInt32();          // длина значений: читаем по ним самим
        int nameLength = r.ReadByte();
        if (end == 0) return null;                                  // пустая запись
        var name = Encoding.UTF8.GetString(r.ReadBytes(nameLength));
        var values = new List<object>();
        for (long n = 0; n < count; n++) values.Add(Value(r));
        var children = new List<FbxNode>();
        while (r.BaseStream.Position < end)
        {
            if (Node(r, version) is { } child) children.Add(child);
            else break;
        }
        r.BaseStream.Position = end;
        return new FbxNode(name, values, children);
    }

    private static object Value(BinaryReader r)
    {
        char kind = (char)r.ReadByte();
        return kind switch
        {
            'Y' => r.ReadInt16(),
            'C' => r.ReadByte() != 0,
            'I' => r.ReadInt32(),
            'F' => r.ReadSingle(),
            'D' => r.ReadDouble(),
            'L' => r.ReadInt64(),
            'S' => Name(r.ReadBytes(r.ReadInt32())),
            'R' => r.ReadBytes(r.ReadInt32()),
            'f' => Array(r, 4, b => Cast<float>(b)),
            'd' => Array(r, 8, b => Cast<double>(b)),
            'l' => Array(r, 8, b => Cast<long>(b)),
            'i' => Array(r, 4, b => Cast<int>(b)),
            'b' => Array(r, 1, b => b.Select(x => x != 0).ToArray()),
            _ => throw new InvalidDataException($"unknown FBX value kind '{kind}'"),
        };
    }

    /// <summary>
    /// Строка FBX. Имена объектов пишутся «Имя\0\u0001Класс» (Model::Имя в текстовом виде): оставляем «Класс::Имя»,
    /// чтобы было как в текстовом FBX.
    /// </summary>
    private static string Name(byte[] raw)
    {
        var text = Encoding.UTF8.GetString(raw);
        int split = text.IndexOf("\0\u0001", StringComparison.Ordinal);
        return split < 0 ? text : $"{text[(split + 2)..]}::{text[..split]}";
    }

    private static T[] Cast<T>(byte[] bytes) where T : struct => System.Runtime.InteropServices.MemoryMarshal.Cast<byte, T>(bytes).ToArray();

    private static object Array(BinaryReader r, int size, Func<byte[], object> make)
    {
        int length = r.ReadInt32();
        int encoding = r.ReadInt32();
        int packed = r.ReadInt32();
        var raw = r.ReadBytes(packed);
        if (encoding == 1)
        {
            using var zip = new ZLibStream(new MemoryStream(raw), CompressionMode.Decompress);
            var unpacked = new byte[length * size];
            zip.ReadExactly(unpacked);
            raw = unpacked;
        }
        return make(raw);
    }
}
