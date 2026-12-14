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
        Add<BoneAttach>();
    }

    private void Add<T>() where T : struct, IComponent
    {
        foreach (var entity in world.Store.Query<T>().Entities)
        {
            var named = typeof(T) == typeof(BoneAttach) ? entity.GetComponent<BoneAttach>().Owner.Entity : default;
            if ((named.IsNull ? OwnerOf(entity) : named) is not { IsNull: false } top) continue;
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
        Hold(owner, pose, place);              // предметы — к костям: вторая рука потянется уже к их рукоятям
        foreach (var part in owner.Parts)
            if (!part.IsNull) Reach(part, pose, place, back);
        Hold(owner, pose, place);              // и снова: рука, которая держит, могла дотянуться куда-то сама
        owner.Shapes.Clear();
        foreach (var part in owner.Parts)
            if (!part.IsNull && part.HasComponent<SpringCollider>())
                owner.Shapes.Add(RigComponents.ShapeOf(part.GetComponent<SpringCollider>(), pose, place, world.PlaceOf(part)));
        foreach (var part in owner.Parts)
            if (!part.IsNull && part.HasComponent<SpringBone>()) Swing(owner, part, pose, place, delta);
    }

    private void Reach(Entity part, BonePose pose, in Matrix4x4 place, in Matrix4x4 back)
    {
        if (part.HasComponent<TwoBoneIK>() && part.GetComponent<TwoBoneIK>() is var two && two.Target.Entity is { IsNull: false } target)
        {
            var hint = two.Hint.Entity is { IsNull: false } elbow ? Vector3.Transform(world.PlaceOf(elbow).Translation, back) : (Vector3?)null;
            pose.Reach(two.Bone, Vector3.Transform(world.PlaceOf(target).Translation, back), two.Weight, hint);
            if (two.Rotate && Matrix4x4.Decompose(world.PlaceOf(target) * back, out _, out var turn, out _))
                pose.Face(two.Bone, turn, two.Weight);
        }
        if (part.HasComponent<ChainIK>() && part.GetComponent<ChainIK>() is var chain && chain.Target.Entity is { IsNull: false } far)
            pose.ReachChain(chain.Root, chain.Tip, Vector3.Transform(world.PlaceOf(far).Translation, back), chain.Weight);
        if (part.HasComponent<AimIK>() && part.GetComponent<AimIK>() is var aim && aim.Target.Entity is { IsNull: false } seen)
            Aim(aim, pose, Vector3.Transform(world.PlaceOf(seen).Translation, back));
    }

    /// <summary>Предметы с BoneAttach — туда, где сейчас их кость. Место пишется в Transform предмета относительно его родителя.</summary>
    private void Hold(Owner owner, BonePose pose, in Matrix4x4 place)
    {
        foreach (var part in owner.Parts)
        {
            if (part.IsNull || !part.HasComponent<BoneAttach>() || !part.HasComponent<Transform>()) continue;
            ref readonly var held = ref part.GetComponent<BoneAttach>();
            int bone = pose.Find(held.Bone);
            if (bone < 0) continue;
            var there = Matrix4x4.CreateFromQuaternion(held.Turn) * Matrix4x4.CreateTranslation(held.Offset) * pose.PlaceOf(bone) * place;
            var parent = world.ParentOf(part);
            if (!parent.IsNull && Matrix4x4.Invert(world.PlaceOf(parent), out var up)) there *= up;
            if (!Matrix4x4.Decompose(there, out _, out var turn, out var at)) continue;
            ref var t = ref part.GetComponent<Transform>();
            (t.Position, t.Rotation) = (at, turn);           // масштаб предмета — свой, кость его не меняет
        }
    }

    /// <summary>От шеи к голове: каждая кость забирает свою долю поворота.</summary>
    private static void Aim(in AimIK aim, BonePose pose, Vector3 point)
    {
        var bones = aim.Bones.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        foreach (var bone in bones)
            pose.Look(bone, point, -Vector3.UnitZ, aim.Weight / bones.Length, aim.Limit * MathF.PI / 180);
    }

    private void Swing(Owner owner, Entity part, BonePose pose, in Matrix4x4 place, float delta)
    {
        ref readonly var c = ref part.GetComponent<SpringBone>();
        if (!owner.Springs.TryGetValue(part.Id, out var now) || now.Settings != c.Settings)
            owner.Springs[part.Id] = now = (c.Settings, new SpringChain(c.Settings));
        now.Chain.Step(pose, place, delta, owner.Shapes, c.EndObject.Entity is { IsNull: false } hook ? world.PlaceOf(hook).Translation : null);
    }
}
