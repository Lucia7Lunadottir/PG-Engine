using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace PG.Core.Baking;

/// <summary>
/// Таблица кластеров живого света на диске (её 16.12: «посчитанное заранее»). Разбиение на кластеры и связи лучами зависят
/// только от стен сцены и области вокруг камеры — на каждом Play одинаковые, а строились 31 с на её сцене при процессоре
/// 1,1 ГГц: всё это время лучи видеокарты считали весь мир, кадр 15–80 мс. Теперь — один раз, дальше чтение за доли секунды.
/// Ключ — сами стены, цвета, свечение, область, размер кластера и число лучей: поменялось хоть что-то — строится заново.
/// Лежит в кэше пользователя (не в проекте), хранятся две последние таблицы: каждая — до ~200 МБ.
/// </summary>
public static class ClusterCache
{
    private const int Version = 2, Kept = 2;
    private static readonly byte[] Magic = "PGCL"u8.ToArray();

    /// <summary>Папка кэша; null — не хранить (тесты, нет места).</summary>
    public static string? Folder { get; set; } =
        Path.Combine(Environment.GetEnvironmentVariable("XDG_CACHE_HOME") is { Length: > 0 } cache ? cache : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache"), "pg-engine", "light");

    public static string Key(BakeScene scene, Vector3 low, Vector3 high, float size, int rays) => Key(scene, low, high, ClusterRings.Single(size), rays);

    public static string Key(BakeScene scene, Vector3 low, Vector3 high, ClusterRings rings, int rays)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(MemoryMarshal.AsBytes(scene.Points.AsSpan()));
        hash.AppendData(MemoryMarshal.AsBytes(scene.Colors.AsSpan()));
        hash.AppendData(MemoryMarshal.AsBytes((scene.Glows ?? []).AsSpan()));
        Span<float> rest = [low.X, low.Y, low.Z, high.X, high.Y, high.Z, rays, Version, ClusterScene.Samples, ClusterScene.LightSamples, ClusterLinks.Budget];
        hash.AppendData(MemoryMarshal.AsBytes(rest));
        hash.AppendData(MemoryMarshal.AsBytes(rings.Numbers().AsSpan()));
        return Convert.ToHexStringLower(hash.GetHashAndReset())[..32];
    }

    private static string? PathOf(string key) => Folder is { } folder ? Path.Combine(folder, key + ".pgcl") : null;

    /// <summary>Готовая таблица для этих стен и области или null.</summary>
    public static (ClusterScene Scene, ClusterLinks Links)? Load(BakeScene scene, string key)
    {
        if (PathOf(key) is not { } path || !File.Exists(path)) return null;
        try
        {
            using var r = new BinaryReader(new BufferedStream(File.OpenRead(path), 1 << 20));
            if (!r.ReadBytes(4).AsSpan().SequenceEqual(Magic) || r.ReadInt32() != Version) return null;
            var made = ClusterScene.Read(r, scene);
            var links = ClusterLinks.Read(r);
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow);       // самой свежей и оставаться
            return (made, links);
        }
        catch (Exception e) when (e is IOException or EndOfStreamException or InvalidDataException or UnauthorizedAccessException or OverflowException or ArgumentException)
        {
            return null;                    // испорчена или от другой версии — построится заново
        }
    }

    /// <summary>Сохранить в стороне и подменить: читающий не увидит файл наполовину записанным. Старые — прочь, кроме Kept.</summary>
    public static void Save(string key, ClusterScene scene, ClusterLinks links)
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
                scene.Write(w);
                links.Write(w);
            }
            File.Move(draft, path, true);
            foreach (var old in new DirectoryInfo(Path.GetDirectoryName(path)!).GetFiles("*.pgcl").OrderByDescending(f => f.LastWriteTimeUtc).Skip(Kept))
                old.Delete();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"light cache: {e.Message}");      // нет места — просто без кэша
        }
    }

    // --- массивы ---------------------------------------------------------------------------------------
    internal static void Put<T>(BinaryWriter w, T[] items) where T : unmanaged
    {
        w.Write(items.Length);
        w.Write(MemoryMarshal.AsBytes(items.AsSpan()));
    }

    internal static T[] Take<T>(BinaryReader r) where T : unmanaged
    {
        int count = r.ReadInt32();
        if (count < 0 || count > 1 << 28) throw new InvalidDataException("bad length");
        var items = new T[count];
        var bytes = MemoryMarshal.AsBytes(items.AsSpan());
        if (r.Read(bytes) != bytes.Length) throw new EndOfStreamException();
        return items;
    }

    internal static void PutJagged(BinaryWriter w, int[][] rows)
    {
        var start = new int[rows.Length + 1];
        for (int i = 0; i < rows.Length; i++) start[i + 1] = start[i] + rows[i].Length;
        Put(w, start);
        Put(w, rows.SelectMany(x => x).ToArray());
    }

    internal static int[][] TakeJagged(BinaryReader r)
    {
        var start = Take<int>(r);
        var all = Take<int>(r);
        var rows = new int[Math.Max(0, start.Length - 1)][];
        for (int i = 0; i < rows.Length; i++) rows[i] = all[start[i]..start[i + 1]];
        return rows;
    }
}

public sealed partial class ClusterScene
{
    private ClusterScene(BakeScene scene, BinaryReader r)
    {
        (Scene, Tree) = (scene, scene.Tree);
        (Fine, Coarse, rings) = (r.ReadInt32(), r.ReadInt32(), ClusterRings.Read(r));
        seeds = ClusterCache.Take<Vector3>(r);
        owns = [.. ClusterCache.Take<long>(r)];
        (Normals, Albedo, Glow) = (ClusterCache.Take<Vector3>(r), ClusterCache.Take<Vector3>(r), ClusterCache.Take<Vector3>(r));
        (Area, Parent) = (ClusterCache.Take<float>(r), ClusterCache.Take<int>(r));
        (Points, LightPoints) = (ClusterCache.Take<Vector3>(r), ClusterCache.Take<Vector3>(r));
        Neighbours = ClusterCache.TakeJagged(r);
        var places = ClusterCache.Take<(int, int, int, int)>(r);
        var groups = ClusterCache.TakeJagged(r);
        if (places.Length != groups.Length) throw new InvalidDataException("bad groups");
        keys = new Dictionary<(int, int, int, int), int[]>(places.Length);
        for (int i = 0; i < places.Length; i++) keys[places[i]] = groups[i];
    }

    internal static ClusterScene Read(BinaryReader r, BakeScene scene) => new(scene, r);

    internal void Write(BinaryWriter w)
    {
        w.Write(Fine);
        w.Write(Coarse);
        rings.Write(w);
        ClusterCache.Put(w, seeds);
        ClusterCache.Put(w, owns.ToArray());
        ClusterCache.Put(w, Normals);
        ClusterCache.Put(w, Albedo);
        ClusterCache.Put(w, Glow);
        ClusterCache.Put(w, Area);
        ClusterCache.Put(w, Parent);
        ClusterCache.Put(w, Points);
        ClusterCache.Put(w, LightPoints);
        ClusterCache.PutJagged(w, Neighbours);
        ClusterCache.Put(w, keys.Keys.ToArray());
        ClusterCache.PutJagged(w, [.. keys.Values]);
    }
}

public sealed partial class ClusterLinks
{
    private ClusterLinks(BinaryReader r)
    {
        (Start, Target, Weight) = (ClusterCache.Take<int>(r), ClusterCache.Take<int>(r), ClusterCache.Take<Vector4>(r));
        (Open, Inside) = (ClusterCache.Take<float>(r), ClusterCache.Take<bool>(r));
    }

    internal static ClusterLinks Read(BinaryReader r) => new(r);

    internal void Write(BinaryWriter w)
    {
        ClusterCache.Put(w, Start);
        ClusterCache.Put(w, Target);
        ClusterCache.Put(w, Weight);
        ClusterCache.Put(w, Open);
        ClusterCache.Put(w, Inside);
    }
}
