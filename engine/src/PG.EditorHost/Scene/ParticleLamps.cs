using System.Numerics;
using PG.Core.Baking;
using PG.Rendering.Views;

namespace PG.EditorHost;

/// <summary>
/// Частицы, которым велено светить (CastLight): лампа у каждой светящейся частицы (Emitter.Lights), гаснет вместе с ней.
/// Теней они не дают: так дешевле. Всех вместе — не больше Most, самые яркие.
/// </summary>
public sealed class ParticleLamps(ParticleView particles, GlowLamps lamps)
{
    /// <summary>Столько ламп частиц светит разом, самые яркие.</summary>
    public const int Most = 64;

    private readonly List<GlowSource> all = [];
    private readonly List<(Vector3 Place, Vector3 Color, float Range)> found = [];

    public void Update()
    {
        all.Clear();
        found.Clear();
        particles.Lights(found);
        foreach (var (place, color, range) in found) all.Add(new GlowSource(place, color, range));
        all.Sort(static (a, b) => Bright(b).CompareTo(Bright(a)));
        if (all.Count > Most) all.RemoveRange(Most, all.Count - Most);
        lamps.Show(all);
    }

    private static float Bright(GlowSource g) => Math.Max(g.Color.X, Math.Max(g.Color.Y, g.Color.Z)) * g.Range;

    /// <summary>Чтобы их свет ещё и отражался: для Plasma.</summary>
    public void AddTo(List<BakeLamp> to)
    {
        foreach (var lamp in all)
            to.Add(new BakeLamp(lamp.Place, Vector3.Zero, lamp.Color, lamp.Range, -1, -1));
    }
}
