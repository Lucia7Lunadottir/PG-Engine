using System.Collections.Concurrent;
using System.Numerics;
using Friflo.Engine.ECS;
using PG.Core.Animation;
using PG.Simulation;

namespace PG.EditorHost;

/// <summary>
/// Тряпичные куклы (Ragdoll) в игре. Поза костей снимается в кадре, когда кукле велели упасть, — из неё делаются капсулы;
/// дальше каждый кадр кости ставятся туда, где их капсулы, а объект персонажа едет за тазом.
/// Поправка позы идёт в потоках аниматоров, поэтому всё, что ей нужно, считается заранее, в Step.
/// </summary>
public sealed class SceneRagdolls(World world, ScenePhysics physics)
{
    /// <summary>Какие цепочки скелета становятся капсулами и насколько толстые они от длины кости.</summary>
    private static readonly Dictionary<string, float> Thick = new()
    {
        ["Spine"] = .55f, ["Neck"] = .35f, ["Head"] = .6f, ["Tail"] = .2f,
        ["LeftArm"] = .22f, ["RightArm"] = .22f, ["LeftLeg"] = .24f, ["RightLeg"] = .24f,
    };

    private sealed class Doll
    {
        public Matrix4x4[]? Snapshot;
        public IReadOnlyList<RigNode>? Nodes;
        public RigMap? Map;
        public int[] Bones = [];
        public Matrix4x4[] Offsets = [];
        public Matrix4x4[] Targets = [];
        public (Vector3 Position, Quaternion Rotation)[] Poses = [];
        /// <summary>Где был объект персонажа от середины таза: по горизонтали он едет за тазом.</summary>
        public Vector3 Lift;
        public bool Built;
    }

    private readonly ConcurrentDictionary<int, Doll> dolls = new();

    /// <summary>Кукле нужна поза костей: аниматор считает её на процессоре и зовёт Apply.</summary>
    public static bool Wants(Entity entity) => entity.HasComponent<Ragdoll>() && entity.GetComponent<Ragdoll>().Active;

    /// <summary>Из потока аниматора: снять позу для новой куклы или поставить кости по капсулам.</summary>
    public void Apply(Entity entity, BonePose pose)
    {
        var doll = dolls.GetOrAdd(entity.Id, _ => new Doll());
        if (!doll.Built)
        {
            (doll.Nodes, doll.Map) = (pose.Nodes, pose.Map);
            doll.Snapshot = [.. Enumerable.Range(0, pose.Nodes.Count).Select(pose.PlaceOf)];
            return;
        }
        for (int i = 0; i < doll.Bones.Length; i++) pose.Set(doll.Bones[i], doll.Targets[i]);
    }

    /// <summary>До аниматоров: собрать новые куклы, разобрать отпущенные, посчитать, где сейчас кости.</summary>
    public void Step()
    {
        foreach (var (id, doll) in dolls)
        {
            var entity = world.Store.GetEntityById(id);
            bool active = !entity.IsNull && Wants(entity);
            if (!active)
            {
                Release(entity, id, doll);
                continue;
            }
            if (!doll.Built && doll.Snapshot is not null) Build(entity, doll);
            if (doll.Built) Follow(entity, doll);
        }
    }

    private void Release(Entity entity, int id, Doll doll)
    {
        dolls.TryRemove(id, out _);
        if (!doll.Built) return;
        physics.Simulation.RemoveRagdoll(entity);
        if (!entity.IsNull && world.IdOf(entity) is { Length: > 0 } recordId) physics.Rebuild(recordId);         // встал: снова своё тело
    }

    private void Build(Entity entity, Doll doll)
    {
        var place = world.PlaceOf(entity);
        var settings = entity.GetComponent<Ragdoll>();
        var map = doll.Map ?? RigMap.Guess(doll.Nodes!);
        var chosen = Choose(map);
        if (chosen.Count == 0) return;
        var bones = chosen.Keys.Order().ToArray();
        var parts = new List<RagdollPart>();
        foreach (int bone in bones)
        {
            var (chain, next) = chosen[bone];
            var from = Vector3.Transform(doll.Snapshot![bone].Translation, place);
            var to = Vector3.Transform(End(doll, bone, next), place);
            float radius = Math.Clamp(Vector3.Distance(from, to) * Thick[chain] * settings.Thickness, .015f, .3f);
            parts.Add(new RagdollPart(from, to, radius, Parent(doll, bones, bone)));
        }
        var velocity = entity.HasComponent<Velocity>() ? entity.GetComponent<Velocity>().Linear : Vector3.Zero;
        physics.Simulation.Remove(entity);          // своё тело персонажа мешало бы кукле
        physics.Simulation.MakeRagdoll(entity, parts, settings.Mass, velocity);
        doll.Bones = bones;
        doll.Offsets = [.. parts.Select((part, i) => doll.Snapshot![bones[i]] * place * Inverse(PartMatrix(part)))];
        doll.Targets = new Matrix4x4[bones.Length];
        doll.Poses = new (Vector3, Quaternion)[bones.Length];
        doll.Lift = entity.GetComponent<Transform>().Position - (parts[0].From + parts[0].To) / 2;
        doll.Built = true;
    }

    /// <summary>Кости куклы: кость → её цепочка и следующая кость в цепочке (−1 — последняя).</summary>
    private static Dictionary<int, (string Chain, int Next)> Choose(RigMap map)
    {
        var chosen = new Dictionary<int, (string, int)>();
        foreach (var (chain, bones) in map.Of)
        {
            if (!Thick.ContainsKey(chain)) continue;
            for (int index = 0; index < bones.Length; index++)
                chosen.TryAdd(bones[index], (chain, index + 1 < bones.Length ? bones[index + 1] : -1));
        }
        return chosen;
    }

    /// <summary>Куда смотрит кость: на следующую в цепочке, иначе на своего первого ребёнка, иначе продолжает родителя.</summary>
    private static Vector3 End(Doll doll, int bone, int next)
    {
        if (next >= 0) return doll.Snapshot![next].Translation;
        var at = doll.Snapshot![bone].Translation;
        for (int child = bone + 1; child < doll.Nodes!.Count; child++)
            if (doll.Nodes[child].Parent == bone && Vector3.Distance(doll.Snapshot[child].Translation, at) > 1e-3f) return doll.Snapshot[child].Translation;
        int parent = doll.Nodes[bone].Parent;
        return parent >= 0 ? at + (at - doll.Snapshot[parent].Translation) * .6f : at + Vector3.UnitY * .1f;
    }

    private static int Parent(Doll doll, int[] bones, int bone)
    {
        for (int up = doll.Nodes![bone].Parent; up >= 0; up = doll.Nodes[up].Parent)
            if (Array.IndexOf(bones, up) is var index and >= 0) return index;
        return bone == bones[0] ? -1 : 0;
    }

    private void Follow(Entity entity, Doll doll)
    {
        if (!physics.Simulation.RagdollPoses(entity, doll.Poses)) return;
        ref var transform = ref entity.GetComponent<Transform>();
        // объект персонажа едет за тазом и стоит у самой низкой кости: встанет там, где лежал, и не пропадёт из кадра
        if (world.ParentOf(entity).IsNull)
        {
            float lowest = doll.Poses.Min(pose => pose.Position.Y);
            var hips = doll.Poses[0].Position;
            transform.Position = new Vector3(hips.X + doll.Lift.X, lowest - .05f, hips.Z + doll.Lift.Z);
        }
        var back = Inverse(world.PlaceOf(entity));
        for (int i = 0; i < doll.Bones.Length; i++)
        {
            var part = Matrix4x4.CreateFromQuaternion(doll.Poses[i].Rotation) * Matrix4x4.CreateTranslation(doll.Poses[i].Position);
            doll.Targets[i] = doll.Offsets[i] * part * back;
        }
    }

    private static Matrix4x4 PartMatrix(RagdollPart part) =>
        Matrix4x4.CreateFromQuaternion(PhysicsWorld.RagdollTurn(part)) * Matrix4x4.CreateTranslation((part.From + part.To) / 2);

    private static Matrix4x4 Inverse(in Matrix4x4 matrix) => Matrix4x4.Invert(matrix, out var back) ? back : Matrix4x4.Identity;
}
