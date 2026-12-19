using System.Numerics;

namespace PG.Core.Animation;

/// <summary>
/// Клип Unity типа Humanoid: вместо поворотов костей — «мышцы» (Spine Front-Back, Left Arm Down-Up…), числа от −1 до 1,
/// и место тела RootT/RootQ. Здесь мышцы становятся поворотами костей обычного человеческого скелета в T-позе
/// (<see cref="Skeleton"/>); на модель клип переносится по цепочкам, как любой клип чужого скелета (<see cref="Retarget"/>).
/// Углы мышц — пределы Unity по умолчанию; ноль мышцы у рук и ног — не T-поза (сверено с её клипами: стоя Upper Leg
/// Front-Back ≈ 0,6, Lower Leg Stretch ≈ 1). Пальцы, глаза и челюсть пока не переносятся: у цепочек их нет.
/// </summary>
public static class HumanoidClip
{
    private const float Radians = MathF.PI / 180f;

    /// <summary>Есть ли такая мышца или место тела в Humanoid-клипе.</summary>
    public static bool IsHumanCurve(string attribute) =>
        Muscles.ContainsKey(attribute) || attribute.StartsWith("RootT.", StringComparison.Ordinal) || attribute.StartsWith("RootQ.", StringComparison.Ordinal)
        || attribute.Contains("Hand.", StringComparison.Ordinal) || attribute is "Jaw Close" or "Jaw Left-Right" || attribute.Contains(" Eye ", StringComparison.Ordinal);

    // --- скелет ------------------------------------------------------------------------------------
    /// <summary>Кость обычного человека: имя, родитель, место от родителя в осях Unity (X вправо, Y вверх, Z вперёд), метры.</summary>
    private readonly record struct HumanBone(string Name, string? Parent, Vector3 Offset);

    // рост ~1,7 м, бёдра на высоте 1 м — так RootT.y ≈ 1 стоя
    private static readonly HumanBone[] Bones =
    [
        new("Hips", null, new(0, 1, 0)),
        new("Spine", "Hips", new(0, .1f, 0)),
        new("Chest", "Spine", new(0, .15f, 0)),
        new("UpperChest", "Chest", new(0, .15f, 0)),
        new("Neck", "UpperChest", new(0, .15f, 0)),
        new("Head", "Neck", new(0, .1f, 0)),
        .. Side("Left", -1),
        .. Side("Right", 1),
    ];

    private static IEnumerable<HumanBone> Side(string side, float outward) =>
    [
        new($"{side}Shoulder", "UpperChest", new(.05f * outward, .1f, 0)),
        new($"{side}UpperArm", $"{side}Shoulder", new(.12f * outward, 0, 0)),
        new($"{side}LowerArm", $"{side}UpperArm", new(.28f * outward, 0, 0)),
        new($"{side}Hand", $"{side}LowerArm", new(.26f * outward, 0, 0)),
        new($"{side}UpperLeg", "Hips", new(.1f * outward, -.05f, 0)),
        new($"{side}LowerLeg", $"{side}UpperLeg", new(0, -.45f, 0)),
        new($"{side}Foot", $"{side}LowerLeg", new(0, -.43f, 0)),
        new($"{side}ToeBase", $"{side}Foot", new(0, -.07f, .13f)),
    ];

    private static readonly Lazy<Rig> skeleton = new(Build);

    /// <summary>Скелет, на котором играют все Humanoid-клипы: T-поза, лицом вперёд, кости без поворотов.</summary>
    public static Rig Skeleton => skeleton.Value;

    private static Rig Build()
    {
        var names = Bones.Select(b => b.Name).ToList();
        var nodes = Bones.Select(b => new RigNode(b.Name, b.Parent is null ? -1 : names.IndexOf(b.Parent), FromUnity(b.Offset), Quaternion.Identity, Vector3.One, true)).ToList();
        return new Rig(nodes, [], Matrix4x4.Identity);
    }

    /// <summary>Место из осей Unity в оси движка: Unity зеркальна по X (как <see cref="UnityClip"/>).</summary>
    private static Vector3 FromUnity(Vector3 place) => new(-place.X, place.Y, place.Z);

    // --- мышцы -------------------------------------------------------------------------------------
    /// <summary>
    /// Мышца: кость, как она поворачивает (кость смотрит From — при плюсе поворачивается к To), пределы Unity по умолчанию
    /// (минус — до Low градусов, плюс — до High) и Zero — где стоит кость при нуле мышцы, градусов от T-позы.
    /// Имена Unity — «отрицательное-положительное»: Front-Back — минус вперёд, плюс назад.
    /// </summary>
    private readonly record struct Muscle(string Bone, Vector3 From, Vector3 To, float Low, float High, float Zero);

    private static readonly Vector3 Up = Vector3.UnitY, Down = -Vector3.UnitY, Forward = Vector3.UnitZ, Back = -Vector3.UnitZ, Right = Vector3.UnitX, Left = -Vector3.UnitX;

    private static readonly Dictionary<string, Muscle> Muscles = Make();

    private static Dictionary<string, Muscle> Make()
    {
        var all = new Dictionary<string, Muscle>();
        foreach (var (bone, range) in new[] { ("Spine", 40f), ("Chest", 40f), ("UpperChest", 20f) })
        {
            all[$"{bone} Front-Back"] = new(bone, Up, Back, range, range, 0);
            all[$"{bone} Left-Right"] = new(bone, Up, Right, range, range, 0);
            all[$"{bone} Twist Left-Right"] = new(bone, Forward, Right, range, range, 0);
        }
        foreach (var bone in new[] { "Neck", "Head" })
        {
            all[$"{bone} Nod Down-Up"] = new(bone, Forward, Up, 40, 40, 0);
            all[$"{bone} Tilt Left-Right"] = new(bone, Up, Right, 40, 40, 0);
            all[$"{bone} Turn Left-Right"] = new(bone, Forward, Right, 40, 40, 0);
        }
        foreach (var (side, outside) in new[] { ("Left", Left), ("Right", Right) })
        {
            // ноги: ноль — бедро на 30° вперёд, колено согнуто на 80° (стоя Upper Leg Front-Back ≈ 0,6, Lower Leg Stretch ≈ 1)
            all[$"{side} Upper Leg Front-Back"] = new($"{side}UpperLeg", Down, Back, 90, 50, -30);
            all[$"{side} Upper Leg In-Out"] = new($"{side}UpperLeg", Down, outside, 60, 60, 0);
            all[$"{side} Upper Leg Twist In-Out"] = new($"{side}UpperLeg", Forward, outside, 60, 60, 0);
            all[$"{side} Lower Leg Stretch"] = new($"{side}LowerLeg", Down, Forward, 80, 80, -80);
            all[$"{side} Lower Leg Twist In-Out"] = new($"{side}LowerLeg", Forward, outside, 90, 90, 0);
            all[$"{side} Foot Up-Down"] = new($"{side}Foot", Forward, Down, 50, 50, 0);
            all[$"{side} Foot Twist In-Out"] = new($"{side}Foot", Forward, outside, 30, 30, 0);
            all[$"{side} Toes Up-Down"] = new($"{side}ToeBase", Forward, Down, 50, 50, 0);
            // руки: ноль — рука на 40° ниже T-позы и на 30° вперёд, локоть согнут на 80° (стоя Arm Down-Up ≈ −0,8, Forearm Stretch ≈ 1)
            all[$"{side} Shoulder Down-Up"] = new($"{side}Shoulder", outside, Up, 15, 30, 0);
            all[$"{side} Shoulder Front-Back"] = new($"{side}Shoulder", outside, Back, 15, 15, 0);
            all[$"{side} Arm Down-Up"] = new($"{side}UpperArm", outside, Up, 60, 100, -40);
            all[$"{side} Arm Front-Back"] = new($"{side}UpperArm", outside, Back, 100, 100, -30);
            all[$"{side} Arm Twist In-Out"] = new($"{side}UpperArm", Up, Back, 90, 90, 0);
            all[$"{side} Forearm Stretch"] = new($"{side}LowerArm", outside, Back, 80, 80, -80);
            all[$"{side} Forearm Twist In-Out"] = new($"{side}LowerArm", Up, Back, 90, 90, 0);
            all[$"{side} Hand Down-Up"] = new($"{side}Hand", outside, Up, 80, 80, 0);
            all[$"{side} Hand In-Out"] = new($"{side}Hand", outside, Back, 40, 40, 0);
        }
        return all;
    }

    /// <summary>Поворот, который ведёт направление from к to на angle градусов (в осях Unity).</summary>
    private static Quaternion Toward(Vector3 from, Vector3 to, float angle) =>
        Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(from, to)), angle * Radians);

    private static float Angle(Muscle muscle, float value) => muscle.Zero + value * (value < 0 ? muscle.Low : muscle.High);

    /// <summary>
    /// RootQ — поворот тела целиком (от таза до груди), а не таза: спина согнута вперёд — значит, таз наклонён назад.
    /// Поворот таза, при котором линия «таз → шея» смотрит вверх тела (сидя: спина −0,8, таз отклонён на ~25°, бёдра — на 90°).
    /// </summary>
    private static Quaternion TorsoUp(Dictionary<string, Quaternion[]> turns, int frame)
    {
        var (place, turn) = (Vector3.Zero, Quaternion.Identity);
        foreach (var name in new[] { "Spine", "Chest", "UpperChest", "Neck" })
        {
            place += Vector3.Transform(Bones.First(b => b.Name == name).Offset, turn);
            if (turns.TryGetValue(name, out var own)) turn = Quaternion.Concatenate(own[frame], turn);
        }
        var torso = Vector3.Normalize(place);
        var axis = Vector3.Cross(torso, Up);
        float sine = axis.Length();
        return sine < 1e-5f ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(axis / sine, MathF.Atan2(sine, Vector3.Dot(torso, Up)));
    }

    // --- клип --------------------------------------------------------------------------------------
    /// <summary>Клип по кривым мышц (секция m_FloatCurves .anim). Играет на <see cref="Skeleton"/>; переносится на любой человеческий скелет.</summary>
    internal static Clip Make(string name, List<UnityClip.Curve> curves, float length, bool loop, List<ClipEvent> events)
    {
        length = UnityClip.LengthOf(curves, length);
        var byName = curves.Where(c => c.Keys.Count > 0).GroupBy(c => c.Attribute).ToDictionary(g => g.Key, g => g.First());
        int frames = Clip.FramesIn(length);
        float[] Values(string attribute, float otherwise) =>
            byName.TryGetValue(attribute, out var curve) ? UnityClip.Sample([curve], length, curve.Section, (_, v) => v[0])! : Enumerable.Repeat(otherwise, frames).ToArray();

        var tracks = new List<ClipTrack>();
        var unityTurns = new Dictionary<string, Quaternion[]>();
        foreach (var bone in Bones)
        {
            var own = Muscles.Where(m => m.Value.Bone == bone.Name).ToList();
            var values = own.Select(m => (m.Value, Samples: Values(m.Key, 0))).ToList();
            var rotations = new Quaternion[frames];
            for (int frame = 0; frame < frames; frame++)
            {
                var turn = Quaternion.Identity;
                foreach (var (muscle, samples) in values)
                    turn = Quaternion.Concatenate(Toward(muscle.From, muscle.To, Angle(muscle, samples[frame])), turn);      // сначала скручивание, потом наклоны
                rotations[frame] = turn;
            }
            unityTurns[bone.Name] = rotations;
            tracks.Add(new ClipTrack(bone.Name) { Rotations = [.. rotations.Select(UnityClip.Turn)] });
        }
        var (x, y, z) = (Values("RootT.x", 0), Values("RootT.y", 1), Values("RootT.z", 0));
        var (qx, qy, qz, qw) = (Values("RootQ.x", 0), Values("RootQ.y", 0), Values("RootQ.z", 0), Values("RootQ.w", 1));
        var hips = tracks[0];
        tracks[0] = hips with
        {
            Positions = [.. Enumerable.Range(0, frames).Select(f => FromUnity(new Vector3(x[f], y[f], z[f])))],
            Rotations = [.. Enumerable.Range(0, frames).Select(f => UnityClip.Turn(Quaternion.Concatenate(TorsoUp(unityTurns, f), new Quaternion(qx[f], qy[f], qz[f], qw[f]))))],
        };
        return new Clip(name, length, loop, tracks) { Events = events, Source = Skeleton };
    }
}
