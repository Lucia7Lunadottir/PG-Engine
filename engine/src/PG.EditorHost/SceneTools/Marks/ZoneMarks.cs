using System.Numerics;
using PG.Core;
using PG.Pages;

namespace PG.EditorHost.SceneTools.Marks;

/// <summary>Значок, который прячется галочкой «Гизмо» kind (zones, sounds, crowds).</summary>
public abstract class KindMark(string component, string kind) : ComponentMark(component)
{
    protected override bool Shown(MarkState state) => state.Kinds.Contains(kind);
}

/// <summary>Зона света — коробка цвета света; зона темноты — тёмная, пунктиром.</summary>
public sealed class LightZoneMark() : KindMark("LightZone", "zones")
{
    protected override Vector4 Own(ComponentReader values) => Colors.Hex(values.Text("Color", "#ffd27a"));

    protected override void Draw(MarkScene scene, List<UiDraw> into, Pose pose, ComponentReader values, Vector4 color, float thick, bool chosen)
    {
        bool dark = values.Text("Mode", "Light") == "Darkness";
        var fill = dark ? Colors.Hex("#05050f") with { W = 80 / 255f } : Own(values) with { W = 22 / 255f };
        scene.Box(into, MarkScene.Corners(World, values.Vector("Size", new Vector3(10, 4, 10))), color, fill, chosen ? 2 : 2, dark);
    }
}

/// <summary>Light Probes: коробка, где считается свет; у выделенного — точки сетки (не больше <see cref="Most"/>).</summary>
public sealed class ProbesMark() : KindMark("LightProbes", "zones")
{
    private const int Most = 1200;

    protected override Vector4 Own(ComponentReader values) => Colors.Hex("#f0c94a");

    protected override void Draw(MarkScene scene, List<UiDraw> into, Pose pose, ComponentReader values, Vector4 color, float thick, bool chosen)
    {
        var size = values.Vector("Size", new Vector3(20, 6, 20));
        scene.Box(into, MarkScene.Corners(World, size), color, Own(values) with { W = 12 / 255f }, 1.6f, true);
        if (!chosen) return;
        float step = Math.Max(values.Float("Step", 1), .1f);
        int[] counts = [Math.Max((int)(size.X / step), 1), Math.Max((int)(size.Y / step), 1), Math.Max((int)(size.Z / step), 1)];
        while (counts[0] * counts[1] * counts[2] > Most) counts = [.. counts.Select(c => Math.Max(c / 2, 1))];
        float r = 2.2f * scene.Scale;
        for (int i = 0; i <= counts[0]; i++)
            for (int j = 0; j <= counts[1]; j++)
                for (int k = 0; k <= counts[2]; k++)
                {
                    var local = new Vector3(size.X * (i / (float)counts[0] - .5f), size.Y * (j / (float)counts[1] - .5f), size.Z * (k / (float)counts[2] - .5f));
                    var at = Stride.Core.Mathematics.Vector3.TransformCoordinate(new Stride.Core.Mathematics.Vector3(local.X, local.Y, local.Z), World);
                    if (scene.Lens.Point(new Vector3(at.X, at.Y, at.Z)) is { } dot)
                        into.Add(new UiDraw(new UiBox(dot.X - r, dot.Y - r, r * 2, r * 2), scene.All, Own(values)) { Radius = r });
                }
    }
}

/// <summary>Зона размером с объект: туман, музыка, эхо. Туман — ещё и значок «☁».</summary>
public sealed class AreaMark(string component, string kind, string hex, string sign = "") : KindMark(component, kind)
{
    protected override Vector4 Own(ComponentReader values) => Colors.Hex(hex);

    protected override void Draw(MarkScene scene, List<UiDraw> into, Pose pose, ComponentReader values, Vector4 color, float thick, bool chosen)
    {
        if (sign.Length > 0)
        {
            if (scene.Lens.Point(pose.Origin) is { } at)
                into.Add(scene.Words(sign, at + new Vector2(-7, 5) * scene.Scale, 14 * scene.Scale, color));
            return;
        }
        scene.Box(into, MarkScene.Corners(World, Vector3.One), color, Own(values) with { W = 22 / 255f }, 1.6f);
    }
}

/// <summary>Источник звука: «♪»; у выделенного с 3D — сферы, где слышно в полную силу и где уже тихо.</summary>
public sealed class SoundMark() : KindMark("AudioSource", "sounds")
{
    protected override Vector4 Own(ComponentReader values) => Colors.Hex("#e8925a");

    protected override void Draw(MarkScene scene, List<UiDraw> into, Pose pose, ComponentReader values, Vector4 color, float thick, bool chosen)
    {
        if (scene.Lens.Point(pose.Origin) is { } at) into.Add(scene.Words("♪", at + new Vector2(-5, 5) * scene.Scale, 14 * scene.Scale, color));
        if (!chosen || !values.Bool("Spatial", true)) return;
        var own = Own(values);
        foreach (var (radius, dashed) in new[] { (values.Float("MinDistance", 1), false), (values.Float("MaxDistance", 30), true) })
            foreach (var (a, b) in new[] { (Vector3.UnitX, Vector3.UnitZ), (Vector3.UnitX, Vector3.UnitY), (Vector3.UnitZ, Vector3.UnitY) })
            {
                var ring = Pose.Circle(pose.Origin, radius, a, b);
                for (int i = 0; i + 1 < ring.Count; i++)
                    if (!dashed || i % 2 == 0) scene.Line(into, ring[i], ring[i + 1], 1.4f, own);
            }
    }
}

/// <summary>Толпа: круг, по которому она расходится, пунктиром.</summary>
public sealed class CrowdMark() : KindMark("Crowd", "crowds")
{
    protected override Vector4 Own(ComponentReader values) => Colors.Hex("#c8b0e8");

    protected override void Draw(MarkScene scene, List<UiDraw> into, Pose pose, ComponentReader values, Vector4 color, float thick, bool chosen)
    {
        var ring = Pose.Circle(pose.Origin, values.Float("Radius", 50), Vector3.UnitX, Vector3.UnitZ);
        for (int i = 0; i + 1 < ring.Count; i += 2) scene.Line(into, ring[i], ring[i + 1], 1.4f, color);
    }
}

/// <summary>
/// Рельсы камеры (CameraPath) и сплайны земли (TerrainSpline): плавная линия через точки-детей и их номера.
/// Та же кривая Катмулла — Рома, что у движка и редактора (scene/rails.py).
/// </summary>
public sealed class RailMark(string component, string kind) : KindMark(component, kind)
{
    private const int Steps = 16;

    private static readonly Dictionary<string, string> SplineColors = new() { ["Road"] = "#c9a46a", ["River"] = "#4aa3e0", ["Mask"] = "#8fc24f" };

    private readonly bool spline = component == "TerrainSpline";

    protected override Vector4 Own(ComponentReader values) =>
        Colors.Hex(spline ? SplineColors.GetValueOrDefault(values.Text("Mode", "Road"), "#45b8ac") : "#45b8ac");

    private string id = "";

    protected override void Draw(MarkScene scene, List<UiDraw> into, Pose pose, ComponentReader values, Vector4 color, float thick, bool chosen)
    {
        var color2 = Own(values);
        var points = Points(scene);
        if (values.Bool("Closed", false) && points.Count > 2) points.Add(points[0]);
        scene.Path(into, Curve(points), 2.5f, color2);
        float r = 5 * scene.Scale;
        for (int n = 0; n < points.Count; n++)
        {
            if (scene.Lens.Point(points[n]) is not { } at) continue;
            into.Add(new UiDraw(new UiBox(at.X - r, at.Y - r, r * 2, r * 2), scene.All, color2) { Radius = r });
            into.Add(scene.Words((n + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), at + new Vector2(8, -6) * scene.Scale, 12 * scene.Scale, color2));
        }
    }

    protected override void Begin(string owner) => id = owner;

    /// <summary>Точки — дети объекта по порядку в «Иерархии».</summary>
    private List<Vector3> Points(MarkScene scene) =>
        [.. scene.View.Records.All.Where(r => r.Value.Parent == id && r.Value.Components.ContainsKey("Transform")).OrderBy(r => r.Value.Order)
            .Select(r => scene.View.Find(r.Key)).Where(e => e is not null)
            .Select(e => e!.Transform.WorldMatrix.TranslationVector).Select(v => new Vector3(v.X, v.Y, v.Z))];

    /// <summary>Точки плавной линии (Катмулл — Ром).</summary>
    public static List<Vector3> Curve(List<Vector3> points)
    {
        if (points.Count < 2) return points;
        List<Vector3> result = [];
        for (int i = 0; i + 1 < points.Count; i++)
        {
            var (a, b, c, d) = (points[Math.Max(0, i - 1)], points[i], points[i + 1], points[Math.Min(points.Count - 1, i + 2)]);
            for (int n = 0; n < Steps; n++)
            {
                float t = n / (float)Steps;
                result.Add((b * 2 + (c - a) * t + (a * 2 - b * 5 + c * 4 - d) * (t * t) + (b * 3 - a - c * 3 + d) * (t * t * t)) * .5f);
            }
        }
        result.Add(points[^1]);
        return result;
    }
}

/// <summary>
/// Вода Fluid: коробка, где она считается (голубая), уровень, до которого налита (Fill), источник у −X и
/// открытая сторона стока у +X. Повернуть объект — повернуть всё это вместе с ним.
/// </summary>
public sealed class FluidMark() : KindMark("Fluid", "zones")
{
    protected override Vector4 Own(ComponentReader values) => Colors.Hex("#4aa3e0");

    protected override void Draw(MarkScene scene, List<UiDraw> into, Pose pose, ComponentReader values, Vector4 color, float thick, bool chosen)
    {
        var size = values.Vector("Size", new Vector3(4, 2, 4));
        var own = Own(values);
        var world = Unscaled(World);            // вода масштаб объекта не берёт: размер — только Size
        scene.Box(into, MarkScene.Corners(world, size), color, own with { W = 14 / 255f }, chosen ? 2 : 1.6f);
        Vector3 At(float x, float y, float z)
        {
            var p = Stride.Core.Mathematics.Vector3.TransformCoordinate(new Stride.Core.Mathematics.Vector3(size.X * (x - .5f), size.Y * (y - .5f), size.Z * (z - .5f)), world);
            return new Vector3(p.X, p.Y, p.Z);
        }
        float fill = Math.Clamp(values.Float("Fill", .3f), 0, 1);
        if (fill > 0)            // налито у края −X, до 45 % длины
            foreach (var (a, b) in new[] { ((0f, 0f), (.45f, 0f)), ((.45f, 0f), (.45f, 1f)), ((.45f, 1f), (0f, 1f)), ((0f, 1f), (0f, 0f)) })
                scene.Line(into, At(a.Item1, fill, a.Item2), At(b.Item1, fill, b.Item2), 1.6f, own);
        if (values.Bool("Source", false))
        {
            float w = Math.Min(values.Float("SourceWidth", .6f) / Math.Max(size.Z, .01f), 1) * .5f;
            scene.Line(into, At(0, .05f, .5f), At(.15f, .05f, .5f), 2.5f, own);          // вода прибывает у −X (на дно или на то, что там стоит)
            scene.Line(into, At(0, .05f, .5f - w), At(0, .05f, .5f + w), 2.5f, own);      // ширина источника
        }
        if (values.Bool("Outlet", false))         // открытая сторона +X — пунктир крест-накрест
            for (int i = 0; i < 6; i += 2)
                scene.Line(into, At(1, i / 6f, 0), At(1, (i + 1) / 6f, 1), 1.4f, own);
    }

    private static Stride.Core.Mathematics.Matrix Unscaled(Stride.Core.Mathematics.Matrix m)
    {
        var (x, y, z) = (Stride.Core.Mathematics.Vector3.Normalize(new Stride.Core.Mathematics.Vector3(m.Row1.X, m.Row1.Y, m.Row1.Z)), Stride.Core.Mathematics.Vector3.Normalize(new Stride.Core.Mathematics.Vector3(m.Row2.X, m.Row2.Y, m.Row2.Z)), Stride.Core.Mathematics.Vector3.Normalize(new Stride.Core.Mathematics.Vector3(m.Row3.X, m.Row3.Y, m.Row3.Z)));
        var t = m.TranslationVector;
        return new(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, t.X, t.Y, t.Z, 1);
    }
}

/// <summary>Коробка размером из поля Size компонента (Reflection Probe, декаль): где он действует.</summary>
public sealed class SizedBoxMark(string component, string kind, string hex, Vector3 standard) : KindMark(component, kind)
{
    protected override Vector4 Own(ComponentReader values) => Colors.Hex(hex);

    protected override void Draw(MarkScene scene, List<UiDraw> into, Pose pose, ComponentReader values, Vector4 color, float thick, bool chosen) =>
        scene.Box(into, MarkScene.Corners(World, values.Vector("Size", standard)), color, Own(values) with { W = 14 / 255f }, chosen ? 2 : 1.4f, false);
}

/// <summary>Колесо: круг колеса на всю пружину вниз и линия её хода — как оно будет стоять, когда машина висит.</summary>
public sealed class WheelMark() : KindMark("WheelCollider", "colliders")
{
    protected override Vector4 Own(ComponentReader values) => Colors.Hex("#8fd18f");

    protected override void Draw(MarkScene scene, List<UiDraw> into, Pose pose, ComponentReader values, Vector4 color, float thick, bool chosen)
    {
        float radius = values.Float("Radius", .35f), travel = values.Float("SuspensionDistance", .3f);
        var low = pose.Origin - pose.Up * travel;
        var ring = Pose.Circle(low, radius, pose.Forward, pose.Up, 32);
        for (int i = 0; i + 1 < ring.Count; i++) scene.Line(into, ring[i], ring[i + 1], chosen ? 2 : 1.4f, color);
        scene.Line(into, pose.Origin, low - pose.Up * radius, 1.2f, color);
    }
}
