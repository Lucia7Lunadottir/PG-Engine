using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace PG.Core.Baking;

/// <summary>
/// Точки сетки живого света на диске, рядом с таблицей кластеров (<see cref="ClusterCache"/>): «какие кластеры видит точка»
/// для слоёв вокруг места старта. Её 17.12: Play «бесконечно грузится» — таблица приходила с диска за секунды, а точки
/// считались лучами 24 с каждый запуск, и всё это время лучи видеокарты светили весь мир (Plasma 44 мс на кадр). Камера на
/// старте Play всегда на одном месте — те же слои, те же точки: посчитать один раз.
/// </summary>
public static class PointCache
{
    private const int Version = 1, Kept = 2;
    private static readonly byte[] Magic = "PGPT"u8.ToArray();

    /// <summary>Порция точек: клетки (слой, x, y, z), их места и строки связей.</summary>
    public sealed record Batch((int, int, int, int)[] Cells, Vector3[] Places, ClusterLinks Links);

    /// <summary>Та же таблица (её ключ), те же слои, столько же лучей на точку.</summary>
    public static string Key(string table, IReadOnlyList<Cascade> plan, int rays)
    {
        var text = new StringBuilder(table).Append('|').Append(rays).Append('|').Append(Version);
        foreach (var c in plan) text.Append('|').Append(c.ToString());
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))[..32];
    }

    private static string? PathOf(string key) => ClusterCache.Folder is { } folder ? Path.Combine(folder, key + ".pgpt") : null;

    public static List<Batch>? Load(string key)
    {
        if (PathOf(key) is not { } path || !File.Exists(path)) return null;
        try
        {
            using var r = new BinaryReader(new BufferedStream(File.OpenRead(path), 1 << 20));
            if (!r.ReadBytes(4).AsSpan().SequenceEqual(Magic) || r.ReadInt32() != Version) return null;
            int count = r.ReadInt32();
            var all = new List<Batch>(Math.Clamp(count, 0, 1 << 16));
            for (int i = 0; i < count; i++)
                all.Add(new Batch(ClusterCache.Take<(int, int, int, int)>(r), ClusterCache.Take<Vector3>(r), ClusterLinks.Read(r)));
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
            return all;
        }
        catch (Exception e) when (e is IOException or EndOfStreamException or InvalidDataException or UnauthorizedAccessException or OverflowException or ArgumentException)
        {
            return null;                    // испорчен или от другой версии — точки посчитаются заново
        }
    }

    /// <summary>Сохранить в стороне и подменить, как таблицу. Старые — прочь, кроме Kept.</summary>
    public static void Save(string key, IReadOnlyList<Batch> batches)
    {
        if (PathOf(key) is not { } path) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var draft = path + ".saving";
            using (var w = new BinaryWriter(new BufferedStream(File.Create(draft), 1 << 20)))
            {
                w.Write(Magic);
                w.Write(Version);
                w.Write(batches.Count);
                foreach (var b in batches)
                {
                    ClusterCache.Put(w, b.Cells);
                    ClusterCache.Put(w, b.Places);
                    b.Links.Write(w);
                }
            }
            File.Move(draft, path, true);
            foreach (var old in new DirectoryInfo(Path.GetDirectoryName(path)!).GetFiles("*.pgpt").OrderByDescending(f => f.LastWriteTimeUtc).Skip(Kept))
                old.Delete();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"light point cache: {e.Message}");
        }
    }
}
