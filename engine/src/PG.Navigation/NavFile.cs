using DotRecast.Core.Numerics;
using DotRecast.Detour;

namespace PG.Navigation;

/// <summary>
/// Запечённая карта (кнопка «Запечь» у NavMesh): плитки Recast как есть. Игра берёт готовую и не строит её при запуске;
/// большая сцена строилась бы секунды. Формат свой, простой: заголовок, потом плитки массивами.
/// </summary>
public sealed partial class NavMap
{
    private const int Magic = 0x5641_4E50, Version = 1;           // "PNAV"

    public void Save(string path)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path) ?? ".");
        using var w = new BinaryWriter(File.Create(path));
        w.Write(Magic);
        w.Write(Version);
        Write(w, plan.orig);
        w.Write(plan.tileWidth);
        w.Write(plan.tileHeight);
        w.Write(plan.maxTiles);
        w.Write(plan.maxPolys);
        w.Write(tiles.Count);
        foreach (var t in tiles) WriteTile(w, t);
    }

    /// <summary>null — файла нет или он не наш.</summary>
    public static NavMap? Load(string path)
    {
        if (!File.Exists(path)) return null;
        using var r = new BinaryReader(File.OpenRead(path));
        if (r.ReadInt32() != Magic || r.ReadInt32() != Version) return null;
        var plan = new DtNavMeshParams { orig = Vector(r), tileWidth = r.ReadSingle(), tileHeight = r.ReadSingle(), maxTiles = r.ReadInt32(), maxPolys = r.ReadInt32() };
        var tiles = new List<DtNavMeshCreateParams>();
        for (int n = r.ReadInt32(); n > 0; n--) tiles.Add(ReadTile(r));
        return Assemble(plan, tiles);
    }

    private static void WriteTile(BinaryWriter w, DtNavMeshCreateParams t)
    {
        Ints(w, t.verts);
        w.Write(t.vertCount);
        w.Write(t.polyCount);
        w.Write(t.nvp);
        Ints(w, t.polys);
        Ints(w, t.polyAreas);
        Ints(w, t.polyFlags);
        Ints(w, t.detailMeshes);
        Floats(w, t.detailVerts);
        w.Write(t.detailVertsCount);
        w.Write(t.detailTriCount);
        Ints(w, t.detailTris);
        w.Write(t.walkableHeight);
        w.Write(t.walkableRadius);
        w.Write(t.walkableClimb);
        w.Write(t.cs);
        w.Write(t.ch);
        w.Write(t.tileX);
        w.Write(t.tileZ);
        Write(w, t.bmin);
        Write(w, t.bmax);
    }

    private static DtNavMeshCreateParams ReadTile(BinaryReader r)
    {
        var t = new DtNavMeshCreateParams { verts = Ints(r), vertCount = r.ReadInt32(), polyCount = r.ReadInt32(), nvp = r.ReadInt32() };
        (t.polys, t.polyAreas, t.polyFlags, t.detailMeshes, t.detailVerts) = (Ints(r), Ints(r), Ints(r), NullIfEmpty(Ints(r)), NullIfEmpty(Floats(r)));
        (t.detailVertsCount, t.detailTriCount, t.detailTris) = (r.ReadInt32(), r.ReadInt32(), NullIfEmpty(Ints(r)));
        (t.walkableHeight, t.walkableRadius, t.walkableClimb, t.cs, t.ch, t.tileX, t.tileZ) = (r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadInt32(), r.ReadInt32());
        (t.bmin, t.bmax, t.buildBvTree) = (Vector(r), Vector(r), true);
        return t;
    }

    private static T[]? NullIfEmpty<T>(T[] list) => list.Length == 0 ? null : list;

    private static void Ints(BinaryWriter w, int[]? list)
    {
        w.Write(list?.Length ?? 0);
        foreach (int v in list ?? []) w.Write(v);
    }

    private static void Floats(BinaryWriter w, float[]? list)
    {
        w.Write(list?.Length ?? 0);
        foreach (float v in list ?? []) w.Write(v);
    }

    private static int[] Ints(BinaryReader r) => [.. Enumerable.Range(0, r.ReadInt32()).Select(_ => r.ReadInt32())];

    private static float[] Floats(BinaryReader r) => [.. Enumerable.Range(0, r.ReadInt32()).Select(_ => r.ReadSingle())];

    private static void Write(BinaryWriter w, RcVec3f v)
    {
        w.Write(v.X);
        w.Write(v.Y);
        w.Write(v.Z);
    }

    private static RcVec3f Vector(BinaryReader r) => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
}
