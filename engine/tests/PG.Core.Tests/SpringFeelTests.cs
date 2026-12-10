using System.Numerics;
using PG.Core.Animation;
using Xunit;

namespace PG.Core.Tests;

/// <summary>Её жалоба 10.12: «SpringBone движется неадекватно быстро» — после остановки хвост хлестал далеко вперёд, как кнут.</summary>
public class SpringFeel
{
    [Theory]
    [InlineData(30)]
    [InlineData(50)]
    [InlineData(300)]
    public void Stopping_does_not_whip_the_tail_forward(int fps)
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
        float dt = 1f / fps;
        float ahead = 0, behind = 0;
        for (int f = 0; f <= fps * 3; f++)
        {
            float time = f * dt, x = 4 * Math.Min(time, 1);
            var world = new Matrix4x4[nodes.Count];
            var rest = rig.RestPose();
            for (int i = 0; i < nodes.Count; i++)
                world[i] = Matrix4x4.CreateFromQuaternion(rest[i].Rotation) * Matrix4x4.CreateTranslation(rest[i].Position) * (nodes[i].Parent < 0 ? Matrix4x4.Identity : world[nodes[i].Parent]);
            chain.Step(new BonePose(nodes, n => nodes.FindIndex(k => k.Name == n), world), Matrix4x4.CreateTranslation(x, 0, 0), f == 0 ? 0 : dt, [], null);
            float lag = chain.Tips[^1].X - x;
            if (time < 1) behind = Math.Min(behind, lag);
            else ahead = Math.Max(ahead, lag);
        }
        Assert.True(behind < -.3f, $"на бегу отстаёт: {behind}");
        Assert.True(ahead < .1f, $"после остановки улетел вперёд на {ahead}");        // как в её игре: возвращается назад плавно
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
}
