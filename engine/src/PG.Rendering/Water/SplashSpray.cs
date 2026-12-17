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
    public const int Most = 1024;

    private struct Drop
    {
        public Vector3 Place, Speed;
        public float Life, Size, Floor;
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
    public void Burst(Vector3 place, float surface, float strength, float size)
    {
        int count = (int)Math.Clamp(strength * 18, 12, 160);
        float up = Math.Clamp(strength * .9f, 1.5f, 7f);
        for (int k = 0; k < count; k++)
        {
            float angle = (float)random.NextDouble() * MathF.Tau;
            float out_ = .3f + (float)random.NextDouble();
            float column = k < count / 4 ? 1.6f : 1f;          // четверть — столбом посередине, остальные венцом
            var side = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
            ref var d = ref drops[next];
            next = (next + 1) % Most;
            d.Place = new Vector3(place.X, surface, place.Z) + side * size * .5f * (column > 1 ? .3f : 1);
            d.Speed = side * out_ * up * (column > 1 ? .25f : .45f) + Vector3.UnitY * up * column * (.6f + .4f * (float)random.NextDouble());
            d.Life = 3;
            d.Size = .04f + .08f * (float)random.NextDouble() * Math.Min(1, size);
            d.Floor = surface;
        }
    }

    /// <summary>Перед кадром: капли летят и падают назад в воду.</summary>
    public void Step(float delta)
    {
        alive = 0;
        var low = new Vector3(float.MaxValue);
        var high = new Vector3(float.MinValue);
        for (int k = 0; k < Most; k++)
        {
            ref var d = ref drops[k];
            if (d.Life > 0)
            {
                d.Speed.Y -= 9.81f * delta;
                d.Speed *= 1 - .4f * delta;                    // воздух
                d.Place += d.Speed * delta;
                d.Life -= delta;
                if (d.Place.Y < d.Floor && d.Speed.Y < 0) d.Life = 0;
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
            rows[r + 1] = new(.92f, .97f, 1, on ? .85f : 0);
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
