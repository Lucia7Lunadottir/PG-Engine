using PG.Rendering.Views;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;

namespace PG.Rendering.Water;

/// <summary>
/// Брызги воды (её 17.12: «брызг должен быть»): кто-то быстро вошёл в воду или вышел из неё (это замечает рябь,
/// WaterRipples) — вверх и в стороны летят капли, падают назад и пропадают у поверхности. Капель немного (до
/// <see cref="Most"/>), поэтому считает их процессор, а рисует готовый показ частиц (ParticlePart).
/// </summary>
public sealed class SplashSpray(GraphicsDevice device, Scene scene)
    : ParticlePart(device, scene, ParticleStyle.Billboard, Square(device), Paint(device, false, null, ParticleStyle.Billboard))
{
    public const int Most = 8192;

    private struct Drop
    {
        public Vector3 Place, Speed;
        public float Life, Size, Floor, Wait, Drag, Full;
    }

    private readonly Drop[] drops = new Drop[Most];
    private readonly System.Numerics.Vector4[] rows = new System.Numerics.Vector4[Most * RowsEach];
    private readonly Random random = new(17);
    private int next, alive, debug;

    /// <summary>Сколько капель сейчас в воздухе: для проверок.</summary>
    public int Alive => alive;

    /// <summary>
    /// Всплеск в place на поверхности высотой surface. strength — насколько быстро вошли (м/с поперёк воды): капель больше и
    /// летят выше; size — ширина того, кто вошёл, метры (капли — по кругу такого размера).
    /// </summary>
    public void Burst(Vector3 place, float surface, float strength, float size, float many = 1)
    {
        float up = Math.Clamp(strength * .9f, 1.5f, 7f);
        float wide = Math.Max(.2f, size);
        int count = (int)(Math.Clamp(strength * 14, 10, 120) * Math.Clamp(many, 0, 8));
        // венец: тонкая стенка капель по кругу, крупные летят ниже, мелкие — выше и дальше
        for (int k = 0; k < count; k++)
        {
            float big = (float)random.NextDouble();
            big *= big;
            var side = Side();
            Add(new Vector3(place.X, surface, place.Z) + side * wide * .5f,
                side * up * (.3f + .25f * (float)random.NextDouble()) + Vector3.UnitY * up * (.55f + .35f * (1 - big)),
                .025f + .09f * big * Math.Min(1, wide), surface, 0, .4f);
        }
        // столб (струя Уортингтона): поднимается из ямки чуть позже венца, узкий, капли крупные
        int column = count / 5;
        for (int k = 0; k < column; k++)
            Add(new Vector3(place.X, surface, place.Z) + Side() * wide * .08f,
                Side() * .25f + Vector3.UnitY * up * (1.1f + .5f * (float)random.NextDouble()),
                .05f + .05f * (float)random.NextDouble(), surface, .18f + .1f * (float)random.NextDouble(), .3f);
        // водяная пыль: много мелких, быстро тормозит воздухом и тает
        for (int k = 0; k < count; k++)
            Add(new Vector3(place.X, surface + .05f, place.Z) + Side() * wide * .4f * (float)random.NextDouble(),
                Side() * up * .5f * (float)random.NextDouble() + Vector3.UnitY * up * .5f * (float)random.NextDouble(),
                .012f + .015f * (float)random.NextDouble(), surface, 0, 3.5f, 1.2f);
    }

    private Vector3 Side()
    {
        float angle = (float)random.NextDouble() * MathF.Tau;
        return new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
    }

    private void Add(Vector3 place, Vector3 speed, float size, float floor, float wait, float drag, float life = 3)
    {
        ref var d = ref drops[next];
        next = (next + 1) % Most;
        d = new Drop { Place = place, Speed = speed, Size = size, Floor = floor, Wait = wait, Drag = drag, Life = life, Full = life };
    }

    /// <summary>Капли, что в этом кадре упали обратно в воду: место и размер — от них круги (WaterView отдаёт их WaterRipples).</summary>
    public List<(Vector3 Place, float Size)> Landed { get; } = [];

    /// <summary>Перед кадром: капли летят и падают назад в воду.</summary>
    public void Step(float delta)
    {
        alive = 0;
        Landed.Clear();
        var low = new Vector3(float.MaxValue);
        var high = new Vector3(float.MinValue);
        for (int k = 0; k < Most; k++)
        {
            ref var d = ref drops[k];
            if (d.Life > 0 && d.Wait > 0)
            {
                d.Wait -= delta;
                rows[k * RowsEach] = new(0, -1000, 0, 0);
                rows[k * RowsEach + 1] = default;
                continue;
            }
            if (d.Life > 0)
            {
                d.Speed.Y -= 9.81f * delta;
                d.Speed *= Math.Max(0, 1 - d.Drag * delta);                    // воздух
                d.Place += d.Speed * delta;
                d.Life -= delta;
                if (d.Place.Y < d.Floor && d.Speed.Y < 0)
                {
                    d.Life = 0;
                    if (d.Size > .04f && Landed.Count < 24) Landed.Add((d.Place, d.Size));
                }
            }
            bool on = d.Life > 0;
            if (on)
            {
                alive++;
                low = Vector3.Min(low, d.Place);
                high = Vector3.Max(high, d.Place);
            }
            int r = k * RowsEach;
            rows[r] = on ? new(d.Place.X, d.Place.Y, d.Place.Z, d.Size) : new(0, -1000, 0, 0);
            float fade = on ? Math.Min(1, d.Life / Math.Min(d.Full, .6f)) : 0;
            rows[r + 1] = new(.92f, .97f, 1, (d.Size < .03f ? .45f : .85f) * fade);
            rows[r + 2] = new(0, 0, 1, 1);
            rows[r + 3] = new(d.Speed.X * .02f, d.Speed.Y * .02f, d.Speed.Z * .02f, 0);     // вытянуты по полёту
        }
        // PG_SPLASH_DEBUG=1 — в журнал: сколько капель в воздухе и где самая высокая (проверка без глаз)
        if (alive > 0 && Environment.GetEnvironmentVariable("PG_SPLASH_DEBUG") == "1" && debug++ % 10 == 0)
            Console.Error.WriteLine($"SPLASH alive={alive} top={high.Y:F2} low={low.Y:F2}");
        Shown = alive > 0;
        if (alive > 0) Around(low - new Vector3(1), high + new Vector3(1));
    }

    protected override void Fill(RenderDrawContext context)
    {
        var table = Table(Most);
        Orders.SetData(context.CommandList, (ReadOnlySpan<uint>)[(uint)Corners, Most, 0, 0, 0]);
        table.SetData(context.CommandList, (ReadOnlySpan<System.Numerics.Vector4>)rows);
    }
}
