using System.Numerics;
using System.Text.Json;
using PG.Core;
using PG.Pages;

namespace PG.EditorHost.SceneTools.Marks;

/// <summary>Где объект и куда смотрит: место и оси без размера. Вперёд — минус Z, как у камер и света.</summary>
public readonly record struct Pose(Vector3 Origin, Vector3 Right, Vector3 Up, Vector3 Forward)
{
    public Vector3 At(float forward = 0, float right = 0, float up = 0) => Origin + Forward * forward + Right * right + Up * up;

    public static Pose Of(Stride.Core.Mathematics.Matrix m)
    {
        static Vector3 V(Stride.Core.Mathematics.Vector3 v)
        {
            var n = new Vector3(v.X, v.Y, v.Z);
            return n.LengthSquared() > 1e-12f ? Vector3.Normalize(n) : Vector3.UnitY;
        }
        return new Pose(new Vector3(m.TranslationVector.X, m.TranslationVector.Y, m.TranslationVector.Z), V(m.Right), V(m.Up), -V(m.Backward));
    }

    /// <summary>Окружность в плоскости осей across и up.</summary>
    public static List<Vector3> Circle(Vector3 center, float radius, Vector3 across, Vector3 up, int steps = 48) =>
        [.. Enumerable.Range(0, steps + 1).Select(i => center + (across * MathF.Cos(MathF.Tau * i / steps) + up * MathF.Sin(MathF.Tau * i / steps)) * radius)];
}

/// <summary>
/// Значки объектов одного вида компонента (свет, камера): проходит по включённым объектам сцены с этим компонентом.
/// Выделенный — цветом акцента и потолще. Наследник рисует один значок.
/// </summary>
public abstract class ComponentMark(string component) : ISceneMark
{
    protected abstract bool Shown(MarkState state);

    /// <summary>Нарисовать значок одного объекта. world — его матрица в мире (с размером), pose — то же без размера.</summary>
    protected abstract void Draw(MarkScene scene, List<UiDraw> into, Pose pose, ComponentReader values, Vector4 color, float thick, bool chosen);

    /// <summary>Перед значком объекта owner: кому нужен его id (рельсам — найти точки-детей).</summary>
    protected virtual void Begin(string owner)
    {
    }

    /// <summary>Матрица объекта сейчас, для тех, кому нужен его размер (коробки зон).</summary>
    protected Stride.Core.Mathematics.Matrix World { get; private set; }

    public void Paint(MarkScene scene, List<UiDraw> into)
    {
        if (!Shown(scene.State)) return;
        foreach (var (id, record) in scene.View.Records.All)
        {
            if (!record.Components.TryGetValue(component, out var json) || !scene.View.Records.IsActive(id)) continue;
            if (StageLight.IsOwn(id)) continue;                   // солнце и небо режима префаба — без значков
            if (scene.View.Find(id) is not { } entity) continue;
            bool chosen = scene.State.Chosen.Contains(id);
            var values = new ComponentReader(json);
            var color = chosen ? scene.State.Accent : Own(values);
            World = entity.Transform.WorldMatrix;
            Begin(id);
            Draw(scene, into, Pose.Of(World), values, color, chosen ? 2 : 1.4f, chosen);
        }
    }

    /// <summary>Свой цвет значка, когда он не выделен.</summary>
    protected abstract Vector4 Own(ComponentReader values);
}

/// <summary>Свет: солнце — кружок и лучи; точка — сферы дальности; прожектор — конус; прямоугольная — рамка. Посередине — «☀».</summary>
public sealed class LightMark() : ComponentMark("Light")
{
    private const float SunRadius = .45f, SunLength = 1.6f, Short = 1;

    protected override bool Shown(MarkState state) => state.Lights;

    protected override Vector4 Own(ComponentReader values) => Colors.Hex(values.Text("Color", "#fff2cc"));

    protected override void Draw(MarkScene scene, List<UiDraw> into, Pose pose, ComponentReader values, Vector4 color, float thick, bool chosen)
    {
        switch (values.Text("Type", "Directional"))
        {
            case "Directional":
                Sun(scene, into, pose, color, thick);
                break;
            case "Spot":
                Spot(scene, into, pose, values, color, thick, chosen);
                break;
            case "Rect":
                Rect(scene, into, pose, values, color, thick);
                break;
            default:
                Point(scene, into, pose, values, color, thick, chosen);
                break;
        }
        if (scene.Lens.Point(pose.Origin) is { } at)
        {
            float size = 14 * scene.Scale;
            into.Add(scene.Words("☀", at + new Vector2(-size * .45f, size * .36f), size, color));
        }
    }

    private static void Sun(MarkScene scene, List<UiDraw> into, Pose pose, Vector4 color, float thick)
    {
        var ring = Pose.Circle(pose.Origin, SunRadius, pose.Right, pose.Up, 24);
        scene.Path(into, ring, thick, color);
        for (int i = 0; i < ring.Count - 1; i += 3) scene.Line(into, ring[i], ring[i] + pose.Forward * SunLength, thick, color);
        var tip = pose.At(SunLength * 1.5f);
        scene.Line(into, pose.Origin, tip, thick, color);
        foreach (var side in new[] { pose.Right, pose.Up })
            scene.Path(into, [tip - pose.Forward * .3f + side * .15f, tip, tip - pose.Forward * .3f - side * .15f], thick, color);
    }

    private static void Point(MarkScene scene, List<UiDraw> into, Pose pose, ComponentReader values, Vector4 color, float thick, bool chosen)
    {
        float range = values.Float("Range", 12);
        float[] radii = chosen ? [range, range * .1f] : [.25f];
        foreach (float radius in radii)
            foreach (var (a, b) in new[] { (Vector3.UnitX, Vector3.UnitY), (Vector3.UnitY, Vector3.UnitZ), (Vector3.UnitZ, Vector3.UnitX) })
                scene.Path(into, Pose.Circle(pose.Origin, radius, a, b), thick, color);
    }

    /// <summary>Прямоугольная лампа: её рамка в настоящий размер и стрелка туда, куда она светит.</summary>
    private static void Rect(MarkScene scene, List<UiDraw> into, Pose pose, ComponentReader values, Vector4 color, float thick)
    {
        var side = pose.Right * Math.Max(.01f, values.Float("Width", 1)) * .5f;
        var up = pose.Up * Math.Max(.01f, values.Float("Height", 1)) * .5f;
        var origin = pose.Origin;
        scene.Path(into, [origin - side - up, origin + side - up, origin + side + up, origin - side + up, origin - side - up], thick, color);
        scene.Line(into, origin, pose.At(Short), thick, color);
    }

    private static void Spot(MarkScene scene, List<UiDraw> into, Pose pose, ComponentReader values, Vector4 color, float thick, bool chosen)
    {
        float range = values.Float("Range", 12);
        float length = chosen ? range : Math.Min(Short, range);
        float outer = Math.Min(170, values.Float("Angle", 45)) / 2 * MathF.PI / 180;
        float inner = outer * (1 - values.Float("Softness", .3f));
        foreach (float half in chosen ? new[] { outer, inner } : [outer])
        {
            var center = pose.At(length * MathF.Cos(half));          // край конуса лежит на сфере дальности
            var ring = Pose.Circle(center, length * MathF.Sin(half), pose.Right, pose.Up, 36);
            scene.Path(into, ring, thick, color);
            if (half == outer)
                for (int i = 0; i < ring.Count - 1; i += 9) scene.Line(into, pose.Origin, ring[i], thick, color);
        }
        scene.Line(into, pose.Origin, pose.At(length), thick, color);
    }
}

/// <summary>Камера: пирамида того, что она видит; треугольник сверху — где у неё верх.</summary>
public sealed class CameraMark(string component, string hex) : ComponentMark(component)
{
    private const float Length = 2.2f;

    protected override bool Shown(MarkState state) => state.Cameras;

    protected override Vector4 Own(ComponentReader values) => Colors.Hex(hex);

    protected override void Draw(MarkScene scene, List<UiDraw> into, Pose pose, ComponentReader values, Vector4 color, float thick, bool chosen)
    {
        float half = Length * MathF.Tan(Math.Min(150, values.Float("FieldOfView", 60)) / 2 * MathF.PI / 180);
        float wide = half * 16 / 9;
        Vector3[] corners = [.. new[] { (-1, 1), (1, 1), (1, -1), (-1, -1) }.Select(c => pose.At(Length, c.Item1 * wide, c.Item2 * half))];
        scene.Path(into, [.. corners, corners[0]], thick, color);
        foreach (var corner in corners) scene.Line(into, pose.Origin, corner, thick, color);
        scene.Path(into, [pose.At(Length, -wide * .3f, half * 1.1f), pose.At(Length, 0, half * 1.5f), pose.At(Length, wide * .3f, half * 1.1f),
                          pose.At(Length, -wide * .3f, half * 1.1f)], thick, color);
        scene.Line(into, pose.Origin, pose.At(Length * 1.4f), thick, color);
    }
}
