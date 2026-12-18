using PG.Emitters;
using Stride.Engine;
using Stride.Graphics;
using Vector3 = System.Numerics.Vector3;
using Vector4 = System.Numerics.Vector4;

namespace PG.Rendering.Views;

/// <summary>
/// Лента через точки: каждый отрезок — полоска, повёрнутая к камере (тот же способ, что у следов частиц).
/// Видеокарте уходят только строки отрезков; массивы переиспользуются, мусора в кадре нет.
/// </summary>
public sealed class Ribbon(GraphicsDevice device, Scene scene, RibbonLook look, Texture? picture) : IDisposable
{
    private readonly ParticleRowsPart part = new(device, scene, ParticleStyle.Trail, ParticlePart.Square(device), ParticlePart.Paint(device, look.Additive, picture, ParticleStyle.Trail, !look.SoftEdges));

    public RibbonLook Look => look;

    /// <summary>Нарисовать ленту через count точек. part(i) — где точка i вдоль ленты, от 0 (начало) до 1 (конец).</summary>
    public void Draw(ReadOnlySpan<Vector3> points, Func<int, float> along, Vector3 eye)
    {
        int segments = Math.Max(points.Length - 1, 0);
        var rows = part.Room(segments);
        var low = new Vector3(float.MaxValue);
        var high = new Vector3(float.MinValue);
        for (int i = 0; i < segments; i++)
        {
            var from = points[i];
            var to = points[i + 1];
            float start = along(i);
            float end = along(i + 1);
            float middle = (start + end) / 2;
            float width = look.WidthAt(middle);
            var way = to - from;
            float length = way.Length();
            if (!look.SoftEdges && length > 0) way *= (length + width) / length;    // сплошная: отрезки заходят друг в друга, на изгибе нет щели
            rows[i] = new ParticleRows
            {
                Place = (from + to) / 2,
                Size = width,
                Color = look.ColorAt(middle),
                Frame = new Vector4(0, end, 1, start - end),     // поперёк картинки — x; вдоль — y, у отрезка она идёт от конца к началу
                Way = new Vector4(way, 0),
            };
            low = Vector3.Min(low, Vector3.Min(from, to));
            high = Vector3.Max(high, Vector3.Max(from, to));
        }
        if (!look.Additive) part.Sort(eye);
        var margin = new Vector3(Math.Max(look.StartWidth, look.EndWidth));
        part.Show(Convert(low - margin), Convert(high + margin));
    }

    public void Hide() => part.Shown = false;

    public void Dispose() => part.Dispose();

    private static Stride.Core.Mathematics.Vector3 Convert(Vector3 value) => new(value.X, value.Y, value.Z);
}
