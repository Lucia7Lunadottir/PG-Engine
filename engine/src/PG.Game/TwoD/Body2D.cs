using System.Numerics;
using Friflo.Engine.ECS;
using PG.Core;

namespace PG;

/// <summary>Тело 2D-объекта: половина ширины и высоты Collider2D с масштабом, сдвиг, доля силы тяжести.</summary>
public readonly record struct Body2D(Vector2 Half, Vector2 Offset, float GravityScale)
{
    /// <summary>Сила тяжести физики, м/с².</summary>
    public const float Earth = 9.81f;

    /// <summary>Середина тела в мире.</summary>
    public Vector2 Center(in Transform place) => new Vector2(place.Position.X, place.Position.Y) + Offset;

    /// <summary>Где ноги: низ тела.</summary>
    public Vector2 Feet(in Transform place) => Center(place) - new Vector2(0, Half.Y);

    public static Body2D Of(World world, Entity entity)
    {
        var size = Vector2.One;
        var offset = Vector2.Zero;
        float gravity = 1;
        if (world.RecordOf(entity) is { } record)
        {
            if (record.Components.TryGetValue("Collider2D", out var shape))
            {
                var collider = new ComponentReader(shape);
                size = collider.Vector2("Size", Vector2.One);
                offset = collider.Vector2("Offset", Vector2.Zero);
                if (collider.Text("Shape", "Box") == "Circle") size = new Vector2(Math.Max(size.X, size.Y));
            }
            if (record.Components.TryGetValue("Rigidbody2D", out var body)) gravity = new ComponentReader(body).Float("GravityScale", 1);
        }
        var scale = entity.HasComponent<Transform>() ? entity.GetComponent<Transform>().Scale : Vector3.One;
        var stretch = new Vector2(MathF.Abs(scale.X), MathF.Abs(scale.Y));
        return new Body2D(size * stretch / 2, offset * new Vector2(scale.X, scale.Y), gravity);
    }
}
