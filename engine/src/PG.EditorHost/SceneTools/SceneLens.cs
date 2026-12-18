using System.Numerics;
using PG.Core;

namespace PG.EditorHost.SceneTools;

/// <summary>
/// Камера окна «Сцена» для инструментов: точка мира ↔ точка экрана (в точках картинки). Считает так же, как камера редактора
/// (editor/pg_editor/scene/camera.py): угол обзора по высоте 60°, ближе <see cref="Near"/> метра — позади камеры.
/// </summary>
public sealed class SceneLens
{
    private const float Near = .1f;
    private static readonly float HalfFov = MathF.Tan(MathF.PI / 6);

    private Matrix4x4 view = Matrix4x4.Identity;
    private Matrix4x4 back = Matrix4x4.Identity;
    private float focal = 1;

    public Vector3 Eye { get; private set; }

    /// <summary>Вид 2D: половина высоты кадра в метрах; null — обычная камера с перспективой.</summary>
    public float? Half { get; private set; }

    private Vector3 forward = -Vector3.UnitZ;
    public float Width { get; private set; } = 1;
    public float Height { get; private set; } = 1;

    /// <summary>Взять камеру из просьбы о кадре: eye, target, width, height.</summary>
    public void Look(ComponentReader request)
    {
        var eye = Vector(request.Json("eye"));
        var target = Vector(request.Json("target"));
        if (eye is null || target is null) return;
        float half = request.Float("orthographic", 0);
        Look(eye.Value, target.Value, request.Float("width", 1), request.Float("height", 1), half > 0 ? half : null);
    }

    public void Look(Vector3 eye, Vector3 target, float width, float height, float? half = null)
    {
        Eye = eye;
        Half = half;
        forward = Vector3.Normalize(target - eye);
        (Width, Height) = (Math.Max(1, width), Math.Max(1, height));
        view = Matrix4x4.CreateLookAt(eye, target, Vector3.UnitY);
        Matrix4x4.Invert(view, out back);
        focal = Height / 2 / HalfFov;
    }

    private static Vector3? Vector(System.Text.Json.JsonElement list)
    {
        if (list.ValueKind != System.Text.Json.JsonValueKind.Array || list.GetArrayLength() < 3) return null;
        return new Vector3(list[0].GetSingle(), list[1].GetSingle(), list[2].GetSingle());
    }

    private Vector2 Flat(Vector3 v)
    {
        float k = Half is { } half ? Height / 2 / half : focal / -v.Z;
        return new Vector2(Width / 2 + v.X * k, Height / 2 - v.Y * k);
    }

    /// <summary>Точка на экране; null — она позади камеры.</summary>
    public Vector2? Point(Vector3 world)
    {
        var v = Vector3.Transform(world, view);
        return v.Z < -Near ? Flat(v) : null;
    }

    /// <summary>Направление мира в осях камеры (x вправо, y вверх, z к зрителю) — для кубика осей.</summary>
    public Vector3 Turned(Vector3 way) => Vector3.TransformNormal(way, view);

    /// <summary>Отрезок на экране; часть позади камеры отрезается. null — он весь позади.</summary>
    public (Vector2 A, Vector2 B)? Segment(Vector3 from, Vector3 to)
    {
        var a = Vector3.Transform(from, view);
        var b = Vector3.Transform(to, view);
        if (a.Z > -Near && b.Z > -Near) return null;
        if (a.Z > -Near) (a, b) = (b, a);
        if (b.Z > -Near) b = a + (b - a) * ((-Near - a.Z) / (b.Z - a.Z));
        return (Flat(a), Flat(b));
    }

    /// <summary>Куда смотрит луч из точки экрана.</summary>
    public Vector3 Direction(Vector2 at)
    {
        if (Half is not null) return forward;           // у ортокамеры лучи параллельны
        var local = new Vector3((at.X - Width / 2) / focal, (Height / 2 - at.Y) / focal, -1);
        return Vector3.Normalize(Vector3.TransformNormal(local, back));
    }

    /// <summary>
    /// Где луч из точки экрана пересекает плоскость (через center, с нормалью normal); null — не пересекает или позади.
    /// </summary>
    public Vector3? OnPlane(Vector2 at, Vector3 center, Vector3 normal)
    {
        var way = Direction(at);
        var start = Origin(at);
        float across = Vector3.Dot(way, normal);
        if (MathF.Abs(across) <= 1e-4f) return null;
        float t = Vector3.Dot(center - start, normal) / across;
        return t > 0 ? start + way * t : null;
    }

    /// <summary>Откуда идёт луч через точку экрана: из глаза, а у ортокамеры — из своей точки плоскости камеры.</summary>
    public Vector3 Origin(Vector2 at)
    {
        if (Half is not { } half) return Eye;
        float metres = half * 2 / Height;
        return Eye + Vector3.TransformNormal(new Vector3((at.X - Width / 2) * metres, (Height / 2 - at.Y) * metres, 0), back);
    }

    /// <summary>Как далеко точка «для размера ручек»: у ортокамеры — одинаково везде, как у обычной на цели.</summary>
    public float Reach(Vector3 world) => Half is { } half ? half / HalfFov : Vector3.Distance(world, Eye);

    /// <summary>Куда камера смотрит на эту точку.</summary>
    public Vector3 LookAt(Vector3 world) => Half is null ? Vector3.Normalize(world - Eye) : forward;
}
