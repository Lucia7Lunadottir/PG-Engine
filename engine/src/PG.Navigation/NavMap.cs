using System.Numerics;
using DotRecast.Core.Numerics;
using DotRecast.Detour;
using DotRecast.Recast;
using DotRecast.Recast.Geom;

namespace PG.Navigation;

/// <summary>Кто ходит: от этого зависит, куда он пролезет.</summary>
public sealed record NavSettings(float Radius = .4f, float Height = 1.6f, float Slope = 45, float Step = .4f, float Cell = .2f)
{
    public static NavSettings Read(PG.Core.ComponentReader c) => new(Math.Max(.05f, c.Float("AgentRadius", .4f)), Math.Max(.2f, c.Float("AgentHeight", 1.6f)), Math.Clamp(c.Float("MaxSlope", 45), 0, 85), Math.Max(0, c.Float("StepHeight", .4f)), Math.Clamp(c.Float("CellSize", .2f), .05f, 2));
}

/// <summary>Карта проходимых мест. Считается один раз, дальше только читается, поэтому спрашивать можно из любого потока.</summary>
public sealed partial class NavMap
{
    private const int Tile = 64, Corners = 6, Walkable = 1, MostPolygons = 512, MostTurns = 256;

    private readonly DtNavMesh mesh;
    private readonly DtNavMeshParams plan;
    private readonly List<DtNavMeshCreateParams> tiles;          // из чего собрана: это и пишется в запечённый файл
    private readonly ThreadLocal<DtNavMeshQuery> query;
    private readonly IDtQueryFilter filter = new DtQueryDefaultFilter();

    private NavMap(DtNavMesh mesh, DtNavMeshParams plan, List<DtNavMeshCreateParams> tiles)
    {
        (this.mesh, this.plan, this.tiles) = (mesh, plan, tiles);
        query = new(() => new DtNavMeshQuery(mesh));
    }

    /// <summary>null — ходить негде.</summary>
    public static NavMap? Build(NavGeometry geometry, NavSettings s, int threads, CancellationToken stop)
    {
        if (geometry.Empty) return null;
        var input = new RcSampleInputGeomProvider(geometry.Points, geometry.Triangles);
        float cell = s.Cell, high = Math.Max(.05f, s.Cell / 2);
        var config = new RcConfig(true, Tile, Tile, RcConfig.CalcBorder(s.Radius, cell), RcPartition.WATERSHED, cell, high, s.Slope, s.Height, s.Radius, s.Step,
            64 * cell * cell, 400 * cell * cell, 12, 1.3f, Corners, 6, 1, true, true, true, new RcAreaModification(63), true);
        var parts = new RcBuilder().BuildTiles(input, config, false, true, threads, Task.Factory, stop);
        stop.ThrowIfCancellationRequested();
        RcVec3f low = input.GetMeshBoundsMin(), top = input.GetMeshBoundsMax();
        int across = (int)MathF.Ceiling((top.X - low.X) / (Tile * cell)) + 1, down = (int)MathF.Ceiling((top.Z - low.Z) / (Tile * cell)) + 1;
        var plan = new DtNavMeshParams { orig = low, tileWidth = Tile * cell, tileHeight = Tile * cell, maxTiles = Math.Max(1, across * down), maxPolys = 1 << 14 };
        var tiles = parts.Select(part => Piece(part, s, cell, high)).OfType<DtNavMeshCreateParams>().ToList();
        return Assemble(plan, tiles);
    }

    /// <summary>Карта из готовых плиток: после постройки или из запечённого файла.</summary>
    private static NavMap? Assemble(DtNavMeshParams plan, List<DtNavMeshCreateParams> tiles)
    {
        var mesh = new DtNavMesh();
        mesh.Init(in plan, Corners);
        int added = 0;
        foreach (var tile in tiles)
            if (DtNavMeshBuilder.CreateNavMeshData(tile) is { } data && mesh.AddTile(data, 0, 0, out _).Succeeded())
                added++;
        return added > 0 ? new NavMap(mesh, plan, tiles) : null;
    }

    private static DtNavMeshCreateParams? Piece(RcBuilderResult part, NavSettings s, float cell, float high)
    {
        var (m, d) = (part.Mesh, part.MeshDetail);
        if (m is null || m.npolys == 0) return null;
        for (int i = 0; i < m.npolys; i++) m.flags[i] = Walkable;
        var p = new DtNavMeshCreateParams
        {
            verts = m.verts, vertCount = m.nverts, polys = m.polys, polyAreas = m.areas, polyFlags = m.flags, polyCount = m.npolys, nvp = m.nvp, walkableHeight = s.Height, walkableRadius = s.Radius, walkableClimb = s.Step,
            bmin = m.bmin, bmax = m.bmax, cs = cell, ch = high, buildBvTree = true, tileX = part.TileX, tileZ = part.TileZ,
        };
        if (d is not null)
            (p.detailMeshes, p.detailVerts, p.detailVertsCount, p.detailTris, p.detailTriCount) = (d.meshes, d.verts, d.nverts, d.tris, d.ntris);
        return p;
    }

    private static RcVec3f To(Vector3 v) => new(v.X, v.Y, v.Z);

    private static Vector3 From(RcVec3f v) => new(v.X, v.Y, v.Z);

    // --- вопросы -------------------------------------------------------------------------------------------
    /// <summary>Ближайшее проходимое место и номер участка; null — рядом нет.</summary>
    public (long Place, Vector3 At)? Nearest(Vector3 at, float reach)
    {
        query.Value!.FindNearestPoly(To(at), new RcVec3f(reach, Math.Max(reach, 2), reach), filter, out long place, out var point, out _);
        return place != 0 ? (place, From(point)) : null;
    }

    /// <summary>true — путь доходит до самого места.</summary>
    public bool Path(Vector3 from, Vector3 to, List<Vector3> into)
    {
        into.Clear();
        if (Nearest(from, 2) is not { } start || Nearest(to, 4) is not { } end) return false;
        var q = query.Value!;
        Span<long> polygons = stackalloc long[MostPolygons];
        var status = q.FindPath(start.Place, end.Place, To(start.At), To(end.At), filter, polygons, out int count, MostPolygons);
        if (status.Failed() || count == 0) return false;
        bool whole = polygons[count - 1] == end.Place;
        var goal = To(end.At);
        if (!whole) q.ClosestPointOnPoly(polygons[count - 1], goal, out goal, out _);
        var turns = new DtStraightPath[MostTurns];
        q.FindStraightPath(To(start.At), goal, polygons, count, turns, out int corners, MostTurns, 0);
        for (int i = 0; i < corners; i++) into.Add(From(turns[i].pos));
        return whole && Vector3.Distance(end.At, to) < 4;
    }

    public Vector3? Random(Vector3 center, float radius, System.Random random)
    {
        if (Nearest(center, 4) is not { } start) return null;
        Span<long> polygons = stackalloc long[MostPolygons];
        // точка в круге: участок карты бывает больше круга, поэтому проверяем сами
        for (int i = 0; i < 12; i++)
        {
            var (sin, cos) = MathF.SinCos(random.NextSingle() * MathF.Tau);
            float far = MathF.Sqrt(random.NextSingle()) * radius;
            var wish = start.At + new Vector3(cos * far, 0, sin * far);
            if (Nearest(wish, 1) is not { } found || Vector3.Distance(found.At, start.At) > radius + 1)
                continue;
            query.Value!.FindPath(start.Place, found.Place, To(start.At), To(found.At), filter, polygons, out int count, MostPolygons);
            if (count > 0 && polygons[count - 1] == found.Place) return found.At;
        }
        return start.At;
    }

    /// <summary>Идти напрямик; null — ничто не мешает.</summary>
    public Vector3? Blocked(Vector3 from, Vector3 to)
    {
        if (Nearest(from, 2) is not { } start) return from;
        Span<long> polygons = stackalloc long[MostPolygons];
        query.Value!.Raycast(start.Place, To(start.At), To(to), filter, out float t, out _, polygons, out _, MostPolygons);
        return t >= 1 ? null : Vector3.Lerp(start.At, to, t);
    }

    /// <summary>Шаг: упёрся в край — скользит вдоль него. null — стоит не на карте.</summary>
    public Vector3? Slide(Vector3 from, Vector3 to)
    {
        if (Nearest(from, 1) is not { } start) return null;
        Span<long> visited = stackalloc long[16];
        query.Value!.MoveAlongSurface(start.Place, To(start.At), To(to), filter, out var end, visited, out int count, visited.Length);
        var result = From(end);
        if (count > 0 && query.Value.GetPolyHeight(visited[count - 1], end, out float y).Succeeded())
            result.Y = y;
        return result;
    }

    /// <summary>Проходимые места треугольниками: показать в редакторе.</summary>
    public List<Vector3> Triangles()
    {
        var result = new List<Vector3>();
        for (int t = 0; t < mesh.GetMaxTiles(); t++)
        {
            var tile = mesh.GetTile(t);
            if (tile?.data?.header is null) continue;
            for (int i = 0; i < tile.data.header.polyCount; i++)
            {
                var poly = tile.data.polys[i];
                Vector3 Corner(int n) => new(tile.data.verts[poly.verts[n] * 3], tile.data.verts[poly.verts[n] * 3 + 1], tile.data.verts[poly.verts[n] * 3 + 2]);
                for (int n = 2; n < poly.vertCount; n++)
                    result.AddRange([Corner(0), Corner(n - 1), Corner(n)]);
            }
        }
        return result;
    }
}
