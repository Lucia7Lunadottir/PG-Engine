using System.Numerics;
using PG.Core.Animation;
using Xunit;

namespace PG.Core.Tests;

/// <summary>Её жалоба 10.12: «SpringBone движется неадекватно быстро» — после остановки хвост хлестал далеко вперёд, как кнут.</summary>
public class SpringFeel
{
    /// <summary>
    /// Её жалобы 10.12: «SpringBone движется неадекватно быстро», потом «застревает и будто веса нет». Образец — её SpringBoneManager
    /// из World without Time дословно (шаг 1/60, по шагу на кадр при 60 кадрах): тело разгоняется и встаёт, первые три кости
    /// идут тем же путём. При 30 и 144 кадрах хвост ведёт себя так же, как при 60: заброс вперёд после остановки почти тот же.
    /// </summary>
    [Fact]
    public void Stopping_moves_the_tail_like_her_game_at_any_frame_rate()
    {
        var (ours, hers) = (Whip(60, out var path60), HerChain(60));
        float worst = 0;
        for (int f = 0; f < ours.Count; f++)
            for (int i = 0; i < 3; i++) worst = Math.Max(worst, Vector3.Distance(ours[f][i], hers[f][i]));
        Assert.True(worst < .003f, $"при 60 кадрах хвост расходится с её SpringBone на {worst} м");
        float Ahead(List<(float Time, float Lag)> path) => path.Where(p => p.Time > 1).Max(p => p.Lag);
        foreach (int fps in (int[])[30, 144])
        {
            Whip(fps, out var path);
            Assert.True(MathF.Abs(Ahead(path) - Ahead(path60)) < .05f, $"при {fps} кадрах заброс {Ahead(path)}, при 60 — {Ahead(path60)}");
        }
    }

    private const float Stiff = .15f, Damp = .08f, Grav = .02f, Inertia = .6f, Piece = .2f;

    private static SpringSettings WhipSettings() =>
        new("Hair", "", "", Stiff, Damp, Grav, 60 * MathF.PI / 180, .02f, Inertia, Vector3.Zero, new(1, .4f), new(.6f, 1.2f), new(.5f, 1.5f), new(1.2f, .6f));

    private static float BodyAt(float time) => 4 * Math.Min(time, 1);

    /// <summary>Наш хвост: кончики первых трёх костей в каждом кадре и отставание кончика последней.</summary>
    private static List<Vector3[]> Whip(int fps, out List<(float Time, float Lag)> path)
    {
        var nodes = new List<RigNode>
        {
            new("Armature", -1, Vector3.Zero, Quaternion.Identity, Vector3.One, false),
            new("Hair", 0, new(0, 2, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI), Vector3.One, true),
            new("Hair.001", 1, new(0, Piece, 0), Quaternion.Identity, Vector3.One, true),
            new("Hair.002", 2, new(0, Piece, 0), Quaternion.Identity, Vector3.One, true),
            new("Hair.003", 3, new(0, Piece, 0), Quaternion.Identity, Vector3.One, true),
        };
        var rig = new Rig(nodes, [.. nodes.Select((_, i) => new RigBone(i, Matrix4x4.Identity))], Matrix4x4.Identity);
        var chain = new SpringChain(WhipSettings());
        var tips = new List<Vector3[]>();
        path = [];
        for (int f = 0; f <= fps * 3; f++)
        {
            float time = f / (float)fps, x = BodyAt(time);
            var world = new Matrix4x4[nodes.Count];
            var rest = rig.RestPose();
            for (int i = 0; i < nodes.Count; i++)
                world[i] = Matrix4x4.CreateFromQuaternion(rest[i].Rotation) * Matrix4x4.CreateTranslation(rest[i].Position) * (nodes[i].Parent < 0 ? Matrix4x4.Identity : world[nodes[i].Parent]);
            chain.Step(new BonePose(nodes, n => nodes.FindIndex(k => k.Name == n), world), Matrix4x4.CreateTranslation(x, 0, 0), f == 0 ? 0 : 1f / fps, [], null);
            tips.Add([chain.Tips[0], chain.Tips[1], chain.Tips[2]]);
            path.Add((time, chain.Tips[2].X - x));
        }
        return tips;
    }

    /// <summary>Её IntegrateAndApplyJob и UploadInputsAndColliders для прямой цепочки из трёх костей, шаг на кадр.</summary>
    private static List<Vector3[]> HerChain(int fps)
    {
        float dt = 1f / fps;
        var down = -Vector3.UnitY;
        var cur = Enumerable.Range(1, 3).Select(i => new Vector3(0, 2 - Piece * i, 0)).ToArray();
        var prev = (Vector3[])cur.Clone();
        var (rootVelocity, before) = (Vector3.Zero, new Vector3(0, 2, 0));
        var tips = new List<Vector3[]> { (Vector3[])cur.Clone() };
        for (int f = 1; f <= fps * 3; f++)
        {
            var head = new Vector3(BodyAt(f * dt), 2, 0);
            rootVelocity = Vector3.Lerp(rootVelocity, (head - before) / dt, .35f);
            before = head;
            var (at, restDir) = (head, down);
            for (int i = 0; i < 3; i++)
            {
                float t = i / 3f;
                float s = Stiff * (1 + (.4f - 1) * t), d = Damp * (.6f + .6f * t), gp = Grav * (.5f + t);
                var wind = -rootVelocity * Inertia * (.4f + .8f * t);
                var next = cur[i] + (cur[i] - prev[i]) * (1 - d) + (at + restDir * Piece - cur[i]) * s * dt + down * (gp * dt) + wind * dt;
                var dir = Vector3.Normalize(next - at);
                if (MathF.Acos(Math.Clamp(Vector3.Dot(dir, restDir), -1, 1)) > MathF.PI / 3)
                    dir = Vector3.Transform(restDir, Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(restDir, dir)), MathF.PI / 3));
                (prev[i], cur[i]) = (cur[i], at + dir * Piece);
                (at, restDir) = (cur[i], dir);
            }
            tips.Add((Vector3[])cur.Clone());
        }
        return tips;
    }

    /// <summary>
    /// Её жалоба 10.12: «SpringBone трясётся». Тело едет ровно, кадры неровные (как в живом редакторе): кончик должен ехать
    /// ровно. Было 8,5 мм дрожи (в кадре без шага тело уходило, а хвост стоял, и в следующем кадре его дёргало).
    /// </summary>
    [Fact]
    public void Uneven_frames_do_not_shake_the_tail()
    {
        var path = Run([1 / 144f, 1 / 50f, 1 / 90f, 1 / 144f, 1 / 60f, 1 / 120f], t => t);
        float shake = path.Where(u => u.Time > 1.5f && u.Time < 2.4f).Max(u => MathF.Abs(u.Lag - path.Where(v => MathF.Abs(v.Time - u.Time) <= .03f).Average(v => v.Lag)));
        Assert.True(shake < .001f, $"кончик дрожит на {shake} м");
    }

    /// <summary>Тело едет по way(время); отставание кончика по X во времени.</summary>
    private static List<(float Time, float Lag)> Run(float[] frames, Func<float, float> way)
    {
        var s = new SpringSettings("Hair", "", "", .15f, .08f, .02f, 60 * MathF.PI / 180, .02f, .6f, Vector3.Zero, new(1, .4f), new(.6f, 1.2f), new(.5f, 1.5f), new(1.2f, .6f));
        var nodes = new List<RigNode>
        {
            new("Armature", -1, Vector3.Zero, Quaternion.Identity, Vector3.One, false),
            new("Hair", 0, new(0, 2, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI), Vector3.One, true),
            new("Hair.001", 1, new(0, .2f, 0), Quaternion.Identity, Vector3.One, true),
            new("Hair.002", 2, new(0, .2f, 0), Quaternion.Identity, Vector3.One, true),
            new("Hair.003", 3, new(0, .2f, 0), Quaternion.Identity, Vector3.One, true),
        };
        var rig = new Rig(nodes, [.. nodes.Select((_, i) => new RigBone(i, Matrix4x4.Identity))], Matrix4x4.Identity);
        var chain = new SpringChain(s);
        var path = new List<(float, float)>();
        float time = 0;
        for (int f = 0; time < 2.5f; f++)
        {
            float dt = f == 0 ? 0 : frames[f % frames.Length];
            time += dt;
            float x = way(time);
            var world = new Matrix4x4[nodes.Count];
            var rest = rig.RestPose();
            for (int i = 0; i < nodes.Count; i++)
                world[i] = Matrix4x4.CreateFromQuaternion(rest[i].Rotation) * Matrix4x4.CreateTranslation(rest[i].Position) * (nodes[i].Parent < 0 ? Matrix4x4.Identity : world[nodes[i].Parent]);
            chain.Step(new BonePose(nodes, n => nodes.FindIndex(k => k.Name == n), world), Matrix4x4.CreateTranslation(x, 0, 0), dt, [], null);
            path.Add((time, chain.Tips[^1].X - x));
        }
        return path;
    }

    /// <summary>
    /// Её жалоба 10.12: хвост «застревает и ведёт себя так, будто веса там никакого нет». Образец — её SpringBoneManager из
    /// World without Time дословно (шаг 1/60, настройки хвоста Пони из PLAYER.prefab): при 60 кадрах кончик идёт тем же путём.
    /// </summary>
    [Fact]
    public void Tail_moves_like_her_spring_bone_in_her_game()
    {
        const float stiffness = .1f, damping = .2f, gravity = .1f, length = .2f, dt = 1 / 60f;
        var s = new SpringSettings("Hair", "", "", stiffness, damping, gravity, 60 * MathF.PI / 180, .02f, 0, Vector3.Zero, new(1, .4f), new(.6f, 1.2f), new(.5f, 1.5f), new(1.2f, .6f));
        var nodes = new List<RigNode>
        {
            new("Armature", -1, Vector3.Zero, Quaternion.Identity, Vector3.One, false),
            new("Hair", 0, new(0, 2, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI), Vector3.One, true),
            new("Hair.001", 1, new(0, length, 0), Quaternion.Identity, Vector3.One, true),
        };
        var rig = new Rig(nodes, [.. nodes.Select((_, i) => new RigBone(i, Matrix4x4.Identity))], Matrix4x4.Identity);
        var chain = new SpringChain(s);
        var (cur, prev) = (new Vector3(0, 2 - length, 0), new Vector3(0, 2 - length, 0));
        float worst = 0;
        for (int f = 0; f <= 180; f++)
        {
            float x = MathF.Sin(f * dt * 5) * .6f;            // тело качается из стороны в сторону
            var world = new Matrix4x4[nodes.Count];
            var rest = rig.RestPose();
            for (int i = 0; i < nodes.Count; i++)
                world[i] = Matrix4x4.CreateFromQuaternion(rest[i].Rotation) * Matrix4x4.CreateTranslation(rest[i].Position) * (nodes[i].Parent < 0 ? Matrix4x4.Identity : world[nodes[i].Parent]);
            chain.Step(new BonePose(nodes, n => nodes.FindIndex(k => k.Name == n), world), Matrix4x4.CreateTranslation(x, 0, 0), f == 0 ? 0 : dt, [], null);
            if (f == 0) continue;
            // её IntegrateAndApplyJob: корень цепочки, начало кривых (t = 0)
            var head = new Vector3(x, 2, 0);
            var next = cur + (cur - prev) * (1 - damping * .6f) + (head - Vector3.UnitY * length - cur) * stiffness * dt - Vector3.UnitY * (gravity * .5f * dt);
            var dir = Vector3.Normalize(next - head);
            if (MathF.Acos(Math.Clamp(Vector3.Dot(dir, -Vector3.UnitY), -1, 1)) > MathF.PI / 3)      // её предел угла: 60°
                dir = Vector3.Transform(-Vector3.UnitY, Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(-Vector3.UnitY, dir)), MathF.PI / 3));
            next = head + dir * length;
            (prev, cur) = (cur, next);
            worst = Math.Max(worst, Vector3.Distance(chain.Tips[0], cur));
        }
        Assert.True(worst < .002f, $"кончик расходится с её SpringBone на {worst} м");
    }
}
