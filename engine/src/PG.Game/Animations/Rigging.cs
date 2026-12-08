using System.Numerics;
using Friflo.Engine.ECS;
using PG.Core.Animation;

namespace PG;

/// <summary>
/// Кто чью позу правит. Компоненты висят на персонаже или на его детях; персонаж — ближайший сверху, у кого есть Animator.
/// Порядок один: сначала конечности тянутся, потом взгляд, последними качаются волосы — они висят на уже готовой позе.
/// </summary>
public sealed class Rigging(World world)
{
    private sealed class Owner
    {
        public readonly List<Entity> Parts = [];
        public readonly Dictionary<int, (SpringSettings Settings, SpringChain Chain)> Springs = [];
        public readonly List<SpringShape> Shapes = [];
    }

    private readonly Dictionary<int, Owner> owners = [];

    /// <summary>Раз в кадр: найти всех заново. Таких объектов бывает немного.</summary>
    public void Collect()
    {
        foreach (var owner in owners.Values) owner.Parts.Clear();
        Add<SpringBone>();
        Add<SpringCollider>();
        Add<TwoBoneIK>();
        Add<ChainIK>();
        Add<AimIK>();
    }

    private void Add<T>() where T : struct, IComponent
    {
        foreach (var entity in world.Store.Query<T>().Entities)
        {
            if (OwnerOf(entity) is not { IsNull: false } top) continue;
            if (!owners.TryGetValue(top.Id, out var owner)) owners[top.Id] = owner = new Owner();
            if (!owner.Parts.Contains(entity)) owner.Parts.Add(entity);
        }
    }

    private Entity OwnerOf(Entity entity)
    {
        for (int depth = 0; !entity.IsNull && depth < 64; depth++, entity = world.ParentOf(entity))
            if (entity.HasComponent<Animator>()) return entity;
        return default;
    }

    /// <summary>Есть ли что править у этого персонажа.</summary>
    public bool Moves(Entity self) => owners.TryGetValue(self.Id, out var owner) && owner.Parts.Count > 0;

    /// <summary>Разные персонажи считаются разными ядрами: каждый трогает только свои кости.</summary>
    public void Apply(BonePose pose, Entity self, float delta)
    {
        if (!owners.TryGetValue(self.Id, out var owner)) return;
        var place = world.PlaceOf(self);
        if (!Matrix4x4.Invert(place, out var back)) return;
        foreach (var part in owner.Parts)
            if (!part.IsNull) Reach(part, pose, place, back);
        owner.Shapes.Clear();
        foreach (var part in owner.Parts)
            if (!part.IsNull && part.HasComponent<SpringCollider>()) owner.Shapes.Add(ShapeOf(part, pose, place));
        foreach (var part in owner.Parts)
            if (!part.IsNull && part.HasComponent<SpringBone>()) Swing(owner, part, pose, place, delta);
    }

    private void Reach(Entity part, BonePose pose, in Matrix4x4 place, in Matrix4x4 back)
    {
        if (part.HasComponent<TwoBoneIK>() && part.GetComponent<TwoBoneIK>() is var two && two.Target.Entity is { IsNull: false } target)
        {
            var hint = two.Hint.Entity is { IsNull: false } elbow ? Vector3.Transform(world.PlaceOf(elbow).Translation, back) : (Vector3?)null;
            pose.Reach(two.Bone, Vector3.Transform(world.PlaceOf(target).Translation, back), two.Weight, hint);
            if (two.Rotate && Matrix4x4.Decompose(world.PlaceOf(target) * back, out _, out var turn, out _)) pose.Face(two.Bone, turn, two.Weight);
        }
        if (part.HasComponent<ChainIK>() && part.GetComponent<ChainIK>() is var chain && chain.Target.Entity is { IsNull: false } far)
            pose.ReachChain(chain.Root, chain.Tip, Vector3.Transform(world.PlaceOf(far).Translation, back), chain.Weight);
        if (part.HasComponent<AimIK>() && part.GetComponent<AimIK>() is var aim && aim.Target.Entity is { IsNull: false } seen)
            Aim(aim, pose, Vector3.Transform(world.PlaceOf(seen).Translation, back));
    }

    /// <summary>От шеи к голове: каждая кость забирает свою долю поворота.</summary>
    private static void Aim(in AimIK aim, BonePose pose, Vector3 point)
    {
        var bones = aim.Bones.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        foreach (var bone in bones) pose.Look(bone, point, -Vector3.UnitZ, aim.Weight / bones.Length, aim.Limit * MathF.PI / 180);
    }

    private SpringShape ShapeOf(Entity part, BonePose pose, in Matrix4x4 place)
    {
        ref readonly var c = ref part.GetComponent<SpringCollider>();
        int bone = c.Bone.Length > 0 ? pose.Find(c.Bone) : -1;
        var at = bone >= 0 ? pose.PlaceOf(bone) * place : world.PlaceOf(part);
        float size = Math.Max(Vector3.TransformNormal(Vector3.UnitX, at).Length(), Math.Max(Vector3.TransformNormal(Vector3.UnitY, at).Length(), Vector3.TransformNormal(Vector3.UnitZ, at).Length()));
        return new SpringShape(Vector3.Transform(c.Offset, at), Vector3.Transform(c.Offset + c.Tail, at), c.Radius * size);
    }

    private void Swing(Owner owner, Entity part, BonePose pose, in Matrix4x4 place, float delta)
    {
        ref readonly var c = ref part.GetComponent<SpringBone>();
        if (!owner.Springs.TryGetValue(part.Id, out var now) || now.Settings != c.Settings) owner.Springs[part.Id] = now = (c.Settings, new SpringChain(c.Settings));
        now.Chain.Step(pose, place, delta, owner.Shapes, c.EndObject.Entity is { IsNull: false } hook ? world.PlaceOf(hook).Translation : null);
    }
}
