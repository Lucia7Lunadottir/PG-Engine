using PG.Rendering.Views;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;

namespace PG.Rendering.Water;

/// <summary>
/// Пузырьки под водой (её 17.12: вид под водой): камера под водой — вокруг неё медленно поднимаются пузырьки, покачиваются и
/// лопаются у поверхности; всплеск — облачко пузырей под водой там, где вошли. Пузырьков немного — считает процессор.
/// </summary>
public sealed class Bubbles(GraphicsDevice device, Scene scene)
    : ParticlePart(device, scene, ParticleStyle.Billboard, Square(device), Paint(device, true, null, ParticleStyle.Billboard))
{
    public const int Most = 2048;
    private const int Near = 160;                       // сколько вокруг камеры
    private const float Reach = 6;                      // на сколько метров вокруг камеры

    private struct Bubble
    {
        public Vector3 Place;
        public float Rise, Size, Life, Phase, Level;
    }

    private readonly Bubble[] all = new Bubble[Most];
    private readonly System.Numerics.Vector4[] rows = new System.Numerics.Vector4[Most * RowsEach];
    private readonly Random random = new(29);
    private int next;
    private float time;

    /// <summary>Облачко пузырей под водой: place — где вошли, level — высота воды, strength — м/с, сколько.</summary>
    public void Burst(Vector3 place, float level, float strength, float size)
    {
        int count = (int)Math.Clamp(strength * 8, 10, 120);
        for (int k = 0; k < count; k++)
        {
            var at = new Vector3(place.X, level, place.Z) + new Vector3(Spread(size), -(float)random.NextDouble() * Math.Min(2, strength * .2f), Spread(size));
            Add(at, level, .01f + .04f * (float)random.NextDouble(), 1.5f + (float)random.NextDouble() * 2);
        }
    }

    private float Spread(float size) => ((float)random.NextDouble() - .5f) * Math.Max(.3f, size) * 1.2f;

    private void Add(Vector3 at, float level, float size, float life)
    {
        ref var b = ref all[next];
        next = (next + 1) % Most;
        b = new Bubble { Place = at, Level = level, Size = size, Life = life, Rise = .25f + size * 12, Phase = (float)random.NextDouble() * 6.3f };
    }

    /// <summary>Перед кадром. under — высота воды, если камера под ней; null — над водой: вокруг камеры пузырьков нет.</summary>
    public void Step(Vector3 eye, float? under, float delta)
    {
        time += delta;
        if (under is { } level)
        {
            int near = 0;
            for (int k = 0; k < Most; k++)
                if (all[k].Life > 0 && Vector3.DistanceSquared(all[k].Place, eye) < Reach * Reach) near++;
            for (int k = near; k < Near && k < near + 4; k++)            // добирать понемногу: не облаком разом
            {
                var at = eye + new Vector3(((float)random.NextDouble() - .5f) * Reach * 2, -(float)random.NextDouble() * Reach, ((float)random.NextDouble() - .5f) * Reach * 2);
                if (at.Y < level - .1f) Add(at, level, .012f + .025f * (float)random.NextDouble(), 4 + 6 * (float)random.NextDouble());
            }
        }
        bool any = false;
        var low = new Vector3(float.MaxValue);
        var high = new Vector3(float.MinValue);
        for (int k = 0; k < Most; k++)
        {
            ref var b = ref all[k];
            if (b.Life > 0)
            {
                b.Life -= delta;
                b.Place.Y += b.Rise * delta;
                b.Place.X += MathF.Sin(time * 3 + b.Phase) * .15f * delta;        // покачиваются, как настоящие
                b.Place.Z += MathF.Cos(time * 2.6f + b.Phase) * .15f * delta;
                if (b.Place.Y >= b.Level) b.Life = 0;                            // лопнул у поверхности
            }
            bool on = b.Life > 0;
            int r = k * RowsEach;
            rows[r] = on ? new(b.Place.X, b.Place.Y, b.Place.Z, b.Size) : new(0, -1000, 0, 0);
            rows[r + 1] = new(.75f, .9f, 1, on ? .55f * Math.Min(1, b.Life) : 0);
            rows[r + 2] = new(0, 0, 1, 1);
            rows[r + 3] = default;
            if (!on) continue;
            any = true;
            low = Vector3.Min(low, b.Place);
            high = Vector3.Max(high, b.Place);
        }
        Shown = any;
        if (any) Around(low - Vector3.One, high + Vector3.One);
    }

    protected override void Fill(RenderDrawContext context)
    {
        var table = Table(Most);
        Orders.SetData(context.CommandList, (ReadOnlySpan<uint>)[(uint)Corners, Most, 0, 0, 0]);
        table.SetData(context.CommandList, (ReadOnlySpan<System.Numerics.Vector4>)rows);
    }
}
