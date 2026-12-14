using System.Numerics;
using Friflo.Engine.ECS;
using PG.Core;
using PG.Core.Animation;

namespace PG;

/// <summary>Ноги стоят на земле и на ступеньках, а не висят в воздухе. Вешается рядом с Animator.</summary>
[AddComponentMenu("hero")]
public struct FootIK : IComponent
{
    /// <summary>Кости ступней или копыт через запятую.</summary>
    [Kind("bones")]
    public string Feet;

    /// <summary>Кость таза: опустится, если одной ноге не дотянуться. Можно не указывать.</summary>
    [Kind("bone")]
    public string Hips;

    [Default(1f)]
    [Min(0f)]
    [Max(1f)]
    public float Weight;

    /// <summary>На сколько метров нога может подняться или опуститься.</summary>
    [Default(0.4f)]
    [Min(0.01f)]
    [Max(2f)]
    public float Reach;
}

/// <summary>Куда тянутся кости одного персонажа: цели из кода и земля под ногами.</summary>
public sealed class BoneGoals
{
    private readonly record struct Goal(Vector3 Point, float Weight, float Limit);     // Limit меньше нуля — дотянуться, иначе смотреть

    private const float FootTime = .06f;

    private readonly Dictionary<string, Goal> goals = [];
    private float[] offsets = [];
    private (string Text, string[] Names) feet = ("", []);

    public bool Any => goals.Count > 0;

    public void Reach(string bone, Vector3 point, float weight) => goals[bone] = new Goal(point, weight, -1);

    public void Look(string bone, Vector3 point, float weight, float degrees) => goals[bone] = new Goal(point, weight, Math.Clamp(degrees, 0, 180) * MathF.PI / 180);

    public void Release(string bone) => goals.Remove(bone);

    /// <summary>place — где персонаж стоит в мире.</summary>
    public void Apply(BonePose pose, Entity self, in Matrix4x4 place, IPhysics? physics, float delta)
    {
        if (!Matrix4x4.Invert(place, out var back)) return;
        if (physics is not null && Grounding(self, pose) is { } foot)
            Stand(pose, foot, self, physics, place, back, delta);
        foreach (var (bone, goal) in goals)
        {
            var point = Vector3.Transform(goal.Point, back);
            if (goal.Limit < 0) pose.Reach(bone, point, goal.Weight);
            else pose.Look(bone, point, -Vector3.UnitZ, goal.Weight, goal.Limit);
        }
    }

    /// <summary>Ставит ли кто ноги персонажа на землю: свой FootIK главнее; иначе Rig с галочкой — ноги по типу скелета.</summary>
    public static FootIK? Grounding(Entity self, BonePose? pose = null)
    {
        if (self.HasComponent<FootIK>()) return self.GetComponent<FootIK>();
        if (!self.HasComponent<CharacterRig>() || self.GetComponent<CharacterRig>() is not { FootIK: true } rig)
            return null;
        var kind = rig.Type is null or "" or PG.Core.Animation.RigMap.Auto ? pose?.Kind ?? PG.Core.Animation.RigMap.Generic : rig.Type;
        return new FootIK { Feet = string.Join(',', PG.Core.Animation.RigMap.Feet(kind)), Hips = "Hips", Weight = 1, Reach = rig.Reach };
    }

    private void Stand(BonePose pose, FootIK foot, Entity self, IPhysics physics, in Matrix4x4 place, in Matrix4x4 back, float delta)
    {
        if (string.IsNullOrEmpty(foot.Feet)) return;
        if (feet.Text != foot.Feet)
            feet = (foot.Feet, foot.Feet.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        if (offsets.Length != feet.Names.Length) offsets = new float[feet.Names.Length];
        bool air = self.HasComponent<CharacterController>() && !self.GetComponent<CharacterController>().IsGrounded;
        float floor = place.Translation.Y, lowest = 0;
        for (int i = 0; i < feet.Names.Length; i++)
        {
            float wanted = 0;
            if (!air && pose.Place(feet.Names[i]) is { } at)
            {
                var from = Vector3.Transform(at, place) with { Y = floor + foot.Reach };
                if (physics.Sweep(self, from, -2 * foot.Reach * Vector3.UnitY, 0) is { } hit)
                    wanted = hit.Point.Y - floor;
            }
            offsets[i] += (wanted - offsets[i]) * (1 - MathF.Exp(-delta / FootTime));
            lowest = Math.Min(lowest, offsets[i]);
        }
        // сначала запомнить, где ноги в анимации: таз унесёт их с собой
        Span<Vector3> targets = stackalloc Vector3[feet.Names.Length];
        for (int i = 0; i < targets.Length; i++)
            targets[i] = Vector3.Transform(Vector3.Transform(pose.Place(feet.Names[i]) ?? default, place) + Vector3.UnitY * offsets[i], back);
        if (!string.IsNullOrEmpty(foot.Hips))
            pose.Move(foot.Hips, Vector3.TransformNormal(Vector3.UnitY * lowest * foot.Weight, back));
        for (int i = 0; i < targets.Length; i++) pose.Reach(feet.Names[i], targets[i], foot.Weight);
    }
}
