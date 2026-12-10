using System.Numerics;
using PG.Core.Baking;
using PG.Rendering.Views;

namespace PG.EditorHost;

/// <summary>Частицы, которым велено светить (CastLight): у каждого источника одна лампа там, где его частицы ярче всего. Теней она не даёт: так дешевле.</summary>
public sealed class ParticleLamps(ParticleView particles, GlowLamps lamps)
{
    /// <summary>Столько источников светит разом, самые яркие.</summary>
    public const int Most = 16;

    private const float Dimmest = .005f, Farthest = 30;        // тусклее глаз не заметит: дальше лампа не светит

    private readonly List<GlowSource> all = [];

    public void Update()
    {
        all.Clear();
        foreach (var (place, light) in particles.Shining())
        {
            float power = Math.Max(light.X, Math.Max(light.Y, light.Z));
            if (power > 1e-5f) all.Add(new GlowSource(place, light, Math.Clamp(MathF.Sqrt(power / Dimmest), .5f, Farthest)));
        }
        all.Sort(static (a, b) => b.Range.CompareTo(a.Range));
        if (all.Count > Most) all.RemoveRange(Most, all.Count - Most);
        lamps.Show(all);
    }

    /// <summary>Чтобы их свет ещё и отражался: для Plasma.</summary>
    public void AddTo(List<BakeLamp> to)
    {
        foreach (var lamp in all) to.Add(new BakeLamp(lamp.Place, Vector3.Zero, lamp.Color, lamp.Range, -1, -1));
    }
}
