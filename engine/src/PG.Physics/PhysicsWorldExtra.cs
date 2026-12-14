using System.Numerics;
using Friflo.Engine.ECS;

namespace PG.Simulation;

/// <summary>Объекты, у которых тел много: земля из кусков и лес.</summary>
public sealed unsafe partial class PhysicsWorld
{
    /// <summary>Клеток в куске земли: после лопаты пересчитывается только задетый.</summary>
    public const int LandCells = 64;

    private const float Deep = 100;                 // насколько можно копать и насыпать, не перекладывая всю землю

    private sealed record Land(BodySetup Setup, Vector3 Position, int Side, float Low, float High, int[] Places);

    private readonly Dictionary<int, Land> lands = [];
    private readonly Dictionary<int, int[]> groves = [];

    private void AddLand(Entity entity, BodySetup setup, Vector3 position)
    {
        var heights = setup.Heights!;
        int side = (int)Math.Sqrt(heights.Length), across = (side - 2 + LandCells) / LandCells;
        var land = lands[entity.Id] = new Land(setup, position, side, heights.Min() - Deep, heights.Max() + Deep, [.. Enumerable.Range(0, across * across).Select(_ => NewPlace())]);
        byEntity[entity.Id] = land.Places[0];
        for (int i = 0; i < land.Places.Length; i++)
            MakeTile(entity, land, heights, i % across, i / across, land.Places[i]);
    }

    private void MakeTile(Entity entity, Land land, float[] heights, int tileX, int tileZ, int place)
    {
        int left = tileX * LandCells, top = tileZ * LandCells, x = Math.Min(LandCells, land.Side - 1 - left) + 1, z = Math.Min(LandCells, land.Side - 1 - top) + 1;
        var step = land.Setup.Size / (land.Side - 1);
        var setup = land.Setup with { Size = new Vector3(step.X * (x - 1), 1, step.Z * (z - 1)), Offset = land.Setup.Offset + new Vector3(step.X * left, 0, step.Z * top), Heights = null };
        var desc = Describe(place, setup, land.Position, Quaternion.Identity);
        (desc.CountX, desc.CountZ, desc.Low, desc.High) = (x, z, land.Low, land.High);
        var part = new float[x * z];
        for (int row = 0; row < z; row++)
            heights.AsSpan((top + row) * land.Side + left, x).CopyTo(part.AsSpan(row * x));
        fixed (float* list = part)
        {
            desc.Heights = list;
            Make(place, entity, setup, desc);
        }
    }

    /// <summary>Землю копают прямо в игре. Изменились точки с (x0, z0) по (x1, z1) включительно.</summary>
    public void Reshape(Entity entity, float[] heights, int x0, int z0, int x1, int z1)
    {
        if (entity.IsNull || !lands.TryGetValue(entity.Id, out var land) || heights.Length != land.Side * land.Side)
            return;
        for (int z = z0; z <= z1; z++)
            foreach (float h in heights.AsSpan(z * land.Side + x0, x1 - x0 + 1))
                if (h <= land.Low || h >= land.High)
                {
                    Add(entity, land.Setup with { Heights = heights }, land.Position, Quaternion.Identity);          // такой глубины не ждали
                    return;
                }
        int across = (land.Side - 2 + LandCells) / LandCells;
        int Tile(int at) => Math.Clamp(at / LandCells, 0, across - 1);
        for (int z = Tile(z0 - 1); z <= Tile(z1); z++)
            for (int x = Tile(x0 - 1); x <= Tile(x1); x++)
            {
                int place = land.Places[z * across + x];
                if (bodies[place] is { } old) Destroy(old);
                contacts.Forget(place);
                MakeTile(entity, land, heights, x, z, place);
            }
    }

    /// <summary>Неподвижные тела одного объекта: стволы леса. Прежние уходят. Луч, попавший в ствол, отвечает: попал в этот объект.</summary>
    public void SetMany(Entity entity, BodySetup setup, IReadOnlyList<Vector3> positions)
    {
        if (groves.Remove(entity.Id, out var old))
            foreach (int place in old) Forget(place);
        if (positions.Count == 0) return;
        var own = setup with { Follows = false };
        groves[entity.Id] = [.. positions.Select(at =>
        {
            int place = NewPlace();
            Make(place, entity, own, Describe(place, own, at, Quaternion.Identity));
            return place;
        })];
    }

    /// <summary>
    /// Объект леса или земли убрали из игры: его стволы и куски не «живые» и в обходе кадра их не видно — проверяем
    /// хозяев (их единицы) и убираем всё разом.
    /// </summary>
    private readonly List<int> orphans = [];

    private void ForgetOrphans()
    {
        orphans.Clear();
        foreach (var (owner, places) in groves)
            if (places.Length > 0 && bodies[places[0]] is { } first && Gone(first.Entity)) orphans.Add(owner);
        foreach (int owner in orphans)
            if (groves.Remove(owner, out var places))
                foreach (int place in places) Forget(place);
        orphans.Clear();
        foreach (var (owner, land) in lands)
            if (land.Places.Length > 0 && bodies[land.Places[0]] is { } first && Gone(first.Entity))
                orphans.Add(owner);
        foreach (int owner in orphans)
            if (lands.Remove(owner, out var land))
            {
                if (byEntity.TryGetValue(owner, out int own) && own == land.Places[0]) byEntity.Remove(owner);
                foreach (int place in land.Places) Forget(place);
            }
    }

    private static bool Gone(Entity entity) => entity.IsNull || !entity.HasComponent<Transform>();

    private void RemoveExtra(Entity entity)
    {
        if (lands.Remove(entity.Id, out var land))
            foreach (int place in land.Places.Skip(1)) Forget(place);         // первый кусок уберут как обычное тело
        if (groves.Remove(entity.Id, out var grove))
            foreach (int place in grove) Forget(place);
    }
}
