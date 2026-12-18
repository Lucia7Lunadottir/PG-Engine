using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using PG.Core;
using Xunit;
using Xunit.Abstractions;

namespace PG.Emitters.Tests;

public sealed class EmitterTests(ITestOutputHelper output)
{
    private const string Plain = "\"LifetimeSpread\":0,\"SpeedSpread\":0,\"SizeSpread\":0,\"Radius\":0,\"Angle\":0,\"StartSize\":1,";

    private static Emitter Make(string json) => new(ParticleSettings.Read(new ComponentReader(JsonDocument.Parse("{" + Plain + json + "}").RootElement.Clone())), 7);

    private static void Run(Emitter e, float seconds, Func<float, Matrix4x4>? at = null, ParticleHit? hit = null, float step = 1f / 60)
    {
        for (float t = 0; t < seconds - step / 2; t += step) e.Step(at?.Invoke(t) ?? Matrix4x4.Identity, step, hit);
    }

    private static ParticleRows[] Rows(Emitter e, Matrix4x4? at = null)
    {
        var rows = new ParticleRows[e.Count];
        e.Write(rows, at ?? Matrix4x4.Identity);
        return rows;
    }

    [Theory]
    [InlineData(60)]
    [InlineData(15)]
    public void StreamKeepsRateAtAnyFrameRate(int fps)
    {
        var e = Make("\"Rate\":40,\"Lifetime\":1");
        Run(e, 3, step: 1f / fps);
        Assert.InRange(e.Count, 37, 43);
    }

    [Fact]
    public void BurstsOnceOrInCircles()
    {
        var once = Make("\"Emission\":\"Burst\",\"Count\":30,\"Loop\":false,\"Lifetime\":1");
        Run(once, .1f);
        Assert.Equal((30, false), (once.Count, once.Over));
        Run(once, 1.2f);
        Assert.Equal((0, true), (once.Count, once.Over));
        var loop = Make("\"Emission\":\"Burst\",\"Count\":10,\"Duration\":0.5,\"Lifetime\":9,\"Delay\":0.25");
        Run(loop, .2f);
        Assert.Equal(0, loop.Count);
        Run(loop, 1.1f);
        Assert.Equal(30, loop.Count);
        Assert.False(loop.Over);
    }

    [Fact]
    public void DistanceEmitsAlongTheWay()
    {
        var e = Make("\"Rate\":0,\"RateOverDistance\":10,\"Speed\":0,\"Lifetime\":9");
        Run(e, 1, t => Matrix4x4.CreateTranslation(t * 10, 0, 0), step: .1f);
        var xs = Rows(e).Select(r => r.Place.X).Order().ToArray();
        Assert.InRange(xs.Length, 85, 95);
        Assert.True(xs.Zip(xs.Skip(1), (a, b) => b - a).Max() < .25f);
    }

    [Fact]
    public void GravityDragLimitAndWind()
    {
        float Height(string more)
        {
            var e = Make("\"Emission\":\"Burst\",\"Count\":1,\"Loop\":false,\"Lifetime\":9,\"Speed\":10," + more);
            Run(e, 1, step: 1f / 240);
            return Rows(e)[0].Place.Y;
        }
        Assert.Equal(10, Height("\"Gravity\":0"), .1f);
        Assert.Equal(5, Height("\"Gravity\":10"), .15f);
        Assert.Equal(10 * (1 - MathF.Exp(-2)) / 2, Height("\"Drag\":2"), .1f);
        Assert.Equal(3, Height("\"SpeedLimit\":3"), .1f);
        Assert.Equal(12, Height("\"Wind\":[0,2,0]"), .1f);
    }

    [Fact]
    public void ColorAndSizeFollowCurves()
    {
        var e = Make("\"Emission\":\"Burst\",\"Count\":1,\"Loop\":false,\"Lifetime\":2,\"Speed\":0,\"Colors\":[[0,\"#ff0000\",1],[1,\"#0000ff\",0]],\"SizeOverLife\":[[0,0],[0.5,2],[1,0]]");
        Run(e, 1);
        var row = Rows(e)[0];
        Assert.Equal(.5f, row.Color.X, .03f);
        Assert.Equal(.5f, row.Color.Z, .03f);
        Assert.Equal(.5f, row.Color.W, .03f);
        Assert.Equal(2f, row.Size, .05f);
        Assert.True(Ramp.Read(JsonDocument.Parse("[[0,0],[0.5,2],[1,0]]").RootElement).Top <= 2.001f);      // без перелёта
    }

    [Fact]
    public void BouncesOffTheFloor()
    {
        static (Vector3, Vector3)? Floor(Vector3 from, Vector3 way) => from.Y >= 0 && from.Y + way.Y < 0 ? (from + way * (from.Y / -way.Y), Vector3.UnitY) : null;
        var e = Make("\"Rate\":100,\"Lifetime\":4,\"Speed\":3,\"Gravity\":9.8,\"Angle\":30,\"Collision\":true,\"StartSize\":0.1");
        float lowest = 0;
        for (int i = 0; i < 300; i++)
        {
            e.Step(Matrix4x4.CreateTranslation(0, 1, 0), 1f / 60, Floor);
            foreach (var r in Rows(e)) lowest = Math.Min(lowest, r.Place.Y);
        }
        Assert.True(lowest > -.1f && e.Count > 100, $"{lowest} {e.Count}");
        var gone = Make("\"Rate\":100,\"Lifetime\":4,\"Speed\":0,\"Gravity\":9.8,\"Collision\":true,\"LifeLoss\":1");
        Run(gone, 3, _ => Matrix4x4.CreateTranslation(0, 1, 0), Floor);
        Assert.InRange(gone.Count, 10, 60);             // живут только пока падают
    }

    [Fact]
    public void ManyCollidingStayAboveFloor()
    {
        int rays = 0;
        (Vector3, Vector3)? Floor(Vector3 from, Vector3 way)
        {
            rays++;
            return from.Y >= 0 && from.Y + way.Y < 0 ? (from + way * (from.Y / -way.Y), Vector3.UnitY) : null;
        }
        var e = Make("\"Rate\":1500,\"MaxParticles\":5000,\"Lifetime\":3,\"Speed\":3,\"Gravity\":9.8,\"Angle\":30,\"Collision\":true,\"StartSize\":0.1");
        Run(e, 3, _ => Matrix4x4.CreateTranslation(0, 1, 0), Floor);
        rays = 0;
        e.Step(Matrix4x4.CreateTranslation(0, 1, 0), 1f / 60, Floor);
        Assert.InRange(rays, 1, 420);
        Assert.True(Rows(e).Count(r => r.Place.Y < -.3f) < e.Count / 20, $"{Rows(e).Count(r => r.Place.Y < -.3f)} из {e.Count}");
    }

    [Fact]
    public void LocalOnesTravelWithSource()
    {
        var far = Matrix4x4.CreateTranslation(100, 0, 0);
        foreach (var (space, x) in new[] { ("World", 0f), ("Local", 100f) })
        {
            var e = Make($"\"Emission\":\"Burst\",\"Count\":1,\"Loop\":false,\"Lifetime\":9,\"Speed\":0,\"Space\":\"{space}\"");
            Run(e, .1f);
            e.Step(far, 1f / 60);
            Assert.Equal(x, Rows(e, far)[0].Place.X, .01f);
        }
    }

    [Fact]
    public void TrailsFollowAndDeathsAreTold()
    {
        var e = Make("\"Emission\":\"Burst\",\"Count\":3,\"Loop\":false,\"Lifetime\":1,\"Speed\":5,\"Trails\":true,\"TrailTime\":0.5,\"OnDeath\":\"x\"");
        Run(e, .8f);
        var rows = new ParticleRows[e.TrailCount];
        e.WriteTrails(rows, Matrix4x4.Identity);
        Assert.Equal(3 * (Emitter.TrailPoints - 1), rows.Length);
        Assert.Equal(2.5f, rows.Take(Emitter.TrailPoints - 1).Sum(r => new Vector3(r.Way.X, r.Way.Y, r.Way.Z).Length()), .4f);
        int told = 0;
        Run(e, .5f, t => { told += e.Dead.Count; return Matrix4x4.Identity; });
        Assert.Equal(3, told);
    }

    [Fact]
    public void FramesGoThroughThePicture()
    {
        var e = Make("\"Emission\":\"Burst\",\"Count\":1,\"Loop\":false,\"Lifetime\":1,\"TilesX\":2,\"TilesY\":2");
        var seen = new HashSet<(float, float)>();
        Run(e, .95f, _ => { foreach (var r in Rows(e)) seen.Add((r.Frame.X, r.Frame.Y)); return Matrix4x4.Identity; });
        Assert.Equal(4, seen.Count);
    }

    [Fact]
    public void PlayStopEmitAndPrewarm()
    {
        var e = Make("\"Rate\":50,\"Lifetime\":1");
        Run(e, 1);
        e.Stop();
        Run(e, 1.5f);
        Assert.Equal((0, true), (e.Count, e.Over));
        e.Emit(5, new(9, 0, 0));
        Assert.True(e.Count == 5 && Rows(e).All(r => r.Place.X > 8));
        e.Play();
        Run(e, 1);
        Assert.True(e.Count > 40);
        var warm = Make("\"Rate\":50,\"Lifetime\":2,\"Prewarm\":true");
        warm.Step(Matrix4x4.Identity, 0);
        Assert.InRange(warm.Count, 80, 105);
    }

    [Theory]
    [InlineData("\"Rate\":1e9,\"Lifetime\":1e9,\"MaxParticles\":1e9")]
    [InlineData("\"Rate\":-5,\"Lifetime\":-1,\"Duration\":0,\"StartSize\":-1")]
    [InlineData("\"Colors\":5,\"SizeOverLife\":[[1],[\"a\",2],7],\"Shape\":\"?\",\"Render\":3,\"TilesX\":0,\"Cycles\":-1")]
    [InlineData("\"Colors\":[[0,\"red\",1]],\"Trails\":true,\"TrailTime\":0,\"Speed\":\"x\"")]
    public void NonsenseIsHarmless(string json)
    {
        var e = Make(json);
        Run(e, .5f, _ => default);          // и вырожденное место тоже
        Assert.InRange(e.Count, 0, ParticleSettings.Most);
        Assert.Equal(e.Count, Rows(e).Length);
    }

    /// <summary>Поверхность-пример: квадрат 2×2 на высоте 5, смотрит вдоль X.</summary>
    private sealed class Wall : IEmitSurface
    {
        public (Vector3 Place, Vector3 Normal)? Sample(Random random) => (new Vector3(0, 5 + random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1), Vector3.UnitX);
    }

    [Fact]
    public void MeshShapeBornsOnTheSurfaceAlongItsNormal()
    {
        // её 12.12: «частицам нельзя настроить Mesh как Shape»
        var e = Make("\"Shape\":\"Mesh\",\"Emission\":\"Burst\",\"Count\":50,\"Loop\":false,\"Lifetime\":5,\"Speed\":1,\"SpeedSpread\":0,\"Angle\":0,\"Radius\":0");
        e.Surface = new Wall();
        Run(e, .5f);
        Assert.Equal(50, e.Count);
        Assert.All(Rows(e), r => Assert.True(r.Place.X > .4f && r.Place.X < .6f && r.Place.Y > 3.9f && r.Place.Y < 6.1f));     // с квадрата и полсекунды вдоль X
        var none = Make("\"Shape\":\"Mesh\",\"Emission\":\"Burst\",\"Count\":5,\"Speed\":0");
        Run(none, .1f);
        Assert.All(Rows(none), r => Assert.True(r.Place.Length() < 1e-3f));                                              // поверхности нет — из середины
        Assert.False(ParticleSettings.Read(new ComponentReader(JsonDocument.Parse("{\"Shape\":\"Mesh\",\"Simulation\":\"GPU\"}").RootElement)).Gpu);
    }

    private const string Lit = "\"Emission\":\"Burst\",\"Count\":10,\"Lifetime\":2,\"Speed\":2,\"Colors\":[[0,\"#ff0000\",1]],\"SizeOverLife\":[[0,1]],\"CastLight\":true,\"LightPower\":2";

    private static List<(Vector3 Place, Vector3 Color, float Range)> Lamps(Emitter e, Matrix4x4? at = null)
    {
        var found = new List<(Vector3, Vector3, float)>();
        e.Lights(at ?? Matrix4x4.Identity, found);
        return found;
    }

    [Fact]
    public void LampsSitOnTheParticles()
    {
        // её 12.12: «свет резко пропадает, а не по частицам»: лампа — у каждой частицы, не больше LightsMax
        var e = Make(Lit + ",\"LightsMax\":4,\"LightRange\":3");
        Run(e, .5f);
        var lamps = Lamps(e);
        var places = Rows(e).Select(r => r.Place).ToArray();
        Assert.Equal(4, lamps.Count);
        Assert.All(lamps, l => Assert.Contains(places, p => Vector3.Distance(p, l.Place) < 1e-3f));
        Assert.All(lamps, l => Assert.True(l.Color.X > 0 && l.Color.Y == 0 && l.Range == 3));          // красный свет частицы
        Assert.Empty(Lamps(Make(Lit.Replace("true", "false"))));
    }

    [Fact]
    public void LightFadesWithItsParticle()
    {
        var e = Make(Lit + ",\"Loop\":false,\"LifetimeSpread\":0,\"LightOverLife\":[[0,1],[1,0]]");
        var powers = new List<float>();
        for (int i = 0; i < 12; i++)
        {
            Run(e, .2f);
            powers.Add(Lamps(e).Sum(l => l.Color.X));
        }
        for (int i = 1; i < powers.Count; i++) Assert.True(powers[i] <= powers[i - 1] + 1e-4f);      // только тише
        Assert.True(powers[8] > 0 && powers[8] < powers[0] * .3f);                                       // гаснет понемногу, а не разом
        Assert.Equal(0, powers[^1]);                                                                      // частицы кончились — света нет
    }

    [Fact]
    public void RatioPicksAPartOfParticles()
    {
        var e = Make(Lit.Replace("\"Count\":10", "\"Count\":200") + ",\"LightRatio\":0.25,\"LightsMax\":64,\"LightColorFrom\":\"Own\",\"LightColor\":\"#00ff00\"");
        Run(e, .3f);
        var lamps = Lamps(e);
        Assert.InRange(lamps.Count, 35, 64);                    // примерно четверть от 200, и не больше предела
        Assert.All(lamps, l => Assert.True(l.Color.Y > 0 && l.Color.X == 0));       // свой цвет, а не частицы
    }

    /// <summary>Не проверка, а замер.</summary>
    [Fact]
    public void TwentyThousandFit()
    {
        var e = Make("\"Rate\":20000,\"MaxParticles\":20000,\"Lifetime\":2,\"Turbulence\":1,\"Gravity\":1");
        Run(e, 2.5f);
        var rows = new ParticleRows[ParticleSettings.Most];
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < 60; i++)
        {
            e.Step(Matrix4x4.Identity, 1f / 60);
            e.Write(rows, Matrix4x4.Identity);
        }
        output.WriteLine($"{e.Count} частиц: {clock.Elapsed.TotalMilliseconds / 60:0.00} мс на кадр");
        Assert.True(clock.Elapsed.TotalMilliseconds / 60 < 60);
    }

    // --- 2D: Flat2D ---------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Flat2DKeepsEveryParticleInThePlane(bool flat)
    {
        // шар, вихрь, ветер в глубину — всё, что обычно уносит частицы по Z
        var e = Make($"\"Shape\":\"Sphere\",\"Radius\":2,\"Speed\":3,\"Turbulence\":2,\"Wind\":[0,0,4],\"Rate\":200,\"Lifetime\":2,\"Flat2D\":{(flat ? "true" : "false")}");
        var at = Matrix4x4.CreateTranslation(1, 2, -3);
        Run(e, 1.5f, _ => at);
        float deepest = Rows(e).Max(row => MathF.Abs(row.Place.Z - -3));
        if (flat) Assert.True(deepest < 1e-3f, $"{deepest}");
        else Assert.True(deepest > 1, $"{deepest}");
        Assert.True(Rows(e).Max(row => MathF.Abs(row.Place.X - 1)) > 1, "в плоскости при этом разлетаются");
    }

    [Fact]
    public void Flat2DSortingOrderBringsParticlesCloser()
    {
        var e = Make("\"Rate\":50,\"Lifetime\":2,\"Flat2D\":true,\"SortingOrder\":5");
        Run(e, .5f);
        Assert.All(Rows(e), row => Assert.Equal(5 * ParticleSettings.OrderStep, row.Place.Z, 1e-5f));
    }

    [Fact]
    public void Flat2DParticlesBounceOffAFloorInThePlane()
    {
        // земля 2D: полоса Y < 0 толщиной 2 м по Z (как Collider2D); частицы падают на неё
        ParticleHit floor = (from, way) =>
        {
            var end = from + way;
            if (end.Y >= 0 || from.Y < 0 || MathF.Abs(from.Z) > 1) return null;
            float part = from.Y / (from.Y - end.Y);
            return (from + way * part, Vector3.UnitY);
        };
        var e = Make("\"Shape\":\"Sphere\",\"Speed\":2,\"Gravity\":9.8,\"Rate\":60,\"Lifetime\":3,\"Collision\":true,\"Bounce\":0.3,\"Flat2D\":true");
        Run(e, 2.5f, _ => Matrix4x4.CreateTranslation(0, 2, 0), floor);
        Assert.True(Rows(e).Min(row => row.Place.Y) > -.3f, $"{Rows(e).Min(row => row.Place.Y)}");
    }
}
