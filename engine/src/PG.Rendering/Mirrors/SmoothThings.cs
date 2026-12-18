using PG.Core;
using PG.Rendering.Assets;
using Stride.Core.Mathematics;
using Stride.Engine;

namespace PG.Rendering.Mirrors;

/// <summary>Гладкая плоская грань: точка, куда смотрит, её стороны и цвет. Matte — не зеркало, а тусклый металл или полировка.
/// Water — id воды: стекла поверх не нужно, снимок берёт её шейдер (SceneReflection).</summary>
public readonly record struct Face(Vector3 Point, Vector3 Normal, Vector3 Along, Vector3 Up, Color3 Tint, float Worth, bool Matte, string? Water = null);

/// <summary>Ищет в сцене гладкие металлические предметы и следит, сдвинулось ли что-нибудь.</summary>
public sealed class SmoothThings(SceneView view, AssetLibrary assets)
{
    private const float WaterSide = 10;          // плоскость Water — 10 × 10 м при масштабе 1 (Primitives)
    private const float Glass = .15f, Smooth = .4f, Metal = .7f, HalfMetal = .5f, Dull = .5f, Trace = .15f, Thin = .2f;

    /// <summary>Shine — насколько заметно отражение, от 0 до 1. IsModel — размер берём у самой модели: годится, только если она плоская, как пол или плита.</summary>
    private sealed record Wall(string Id, bool OnlyTop, Vector3 Size, Color3 Tint, bool Matte, float Shine, bool IsModel = false, bool Water = false);

    private readonly List<Wall> walls = [];
    private readonly List<string> others = [];
    private object? known, knownWaters;

    /// <summary>Меняется, когда в сцене что-то сдвинулось.</summary>
    public int State { get; private set; }

    public void Forget() => known = null;

    public void Look(bool alive)
    {
        Find();
        var now = new HashCode();
        foreach (var component in (string[])["VolumetricFog", "Sky", "Light", "LightProbes", "ReflectionProbe"])
            foreach (var (_, record) in view.Records.With(component))
                now.Add(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(record));
        foreach (var (id, record) in view.Records.With("MeshRenderer"))
        {
            now.Add(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(record));        // записи не меняются, а заменяются: новая — значит, что-то поправили
            if (view.Find(id) is not { } entity) continue;
            now.Add(entity.Transform.Position);
            now.Add(entity.Transform.Rotation);
            now.Add(entity.Transform.Scale);
        }
        // анимация двигает кости, а не объект: по месту её не заметить
        if (alive && view.Records.With("Animator").Count > 0) now.Add(Environment.TickCount64);
        State = now.ToHashCode();
    }

    private void Find()
    {
        var all = view.Records.With("MeshRenderer");
        var waters = view.Records.With("Water");
        if (ReferenceEquals(all, known) && ReferenceEquals(waters, knownWaters)) return;
        (known, knownWaters) = (all, waters);
        walls.Clear();
        others.Clear();
        foreach (var (id, record) in all)
        {
            var c = new ComponentReader(record.Components["MeshRenderer"]);
            var shape = c.Text("Mesh", "Cube");
            bool model = c.Text("Model", "").Length > 0;
            var look = assets.Look(c.Text("Material", "")) ?? new MaterialLook { Color = c.Color("Color", System.Numerics.Vector3.One).ToColor(), Metallic = model ? 0 : c.Float("Metallic", 0), Roughness = c.Float("Roughness", .6f) };
            if (look.Blend != "Opaque") continue;
            bool flat = !model && shape is "Cube" or "Plane";
            if ((flat || model) && look.Roughness <= Dull && look.Metallic >= Trace)
            {
                // чёткое зеркало — своё стекло поверх грани; у модели и у шейдера своя поверхность, её стеклом не закрыть
                bool mirror = flat && look.Graph is null && look.Roughness <= Glass && look.Metallic >= Metal;
                walls.Add(new Wall(id, shape == "Plane" && !model, shape == "Plane" ? new(10, 0, 10) : Vector3.One, look.Color.ToLinear(), !mirror, mirror ? 1 : look.Metallic * (1 - look.Roughness), model));
            }
            if (!flat && look.Graph is null && look.Roughness <= Smooth && look.Metallic >= HalfMetal)
                others.Add(id);
        }
        foreach (var (id, record) in view.Records.With("Water"))           // вода (её 11.12): отражает берег и героя
            if (new ComponentReader(record.Components["Water"]).Float("Reflect", 1) > 0)
                walls.Add(new Wall(id, true, new(WaterSide, 0, WaterSide), new Color3(1, 1, 1), false, 1, Water: true));
    }

    /// <summary>Самые заметные плоские грани: большие, близкие, повёрнутые к камере.</summary>
    public List<Face> Faces(CameraComponent camera, float aspect, int most)
    {
        var found = new List<Face>();
        if (walls.Count == 0) return found;
        var eye = Matrix.Invert(camera.ViewMatrix).TranslationVector;
        var cone = new Animation.CameraCone(camera.ViewMatrix, camera.VerticalFieldOfView, aspect, camera.FarClipPlane);
        foreach (var wall in walls)
        {
            if (!view.Records.IsActive(wall.Id) || view.Find(wall.Id) is not { } entity) continue;
            entity.Transform.UpdateWorldMatrix();
            var m = entity.Transform.WorldMatrix;
            var (shape, only) = (wall, wall.OnlyTop ? 1 : -1);
            if (wall.IsModel)
            {
                if (ThinSide(wall.Id) is not { } thin) continue;
                var box = view.BoxOf(wall.Id)!.Value;
                (shape, only) = (wall with { Size = box.Extent * 2 }, thin);
                m.TranslationVector = Vector3.TransformCoordinate(box.Center, m);
            }
            for (int axis = 0; axis < 3; axis++)
                for (int side = -1; side <= 1; side += 2)
                    if (only < 0 || axis == only && (side == 1 || !wall.OnlyTop))
                        if (FaceOf(shape, m, axis, side, eye) is { } face && cone.Sees(face.Point, (face.Along.Length() + face.Up.Length()) / 2, out _))
                            found.Add(face);
        }
        const float Tiny = .004f;       // узкий край стены картинки не стоит
        return [.. found.Where(f => f.Worth > Tiny).OrderByDescending(f => f.Worth).Take(most)];
    }

    /// <summary>Поперёк какой оси модель плоская; null — она не плоская.</summary>
    private int? ThinSide(string id)
    {
        if (view.BoxOf(id) is not { } box || view.Find(id) is not { } entity) return null;
        var s = entity.Transform.Scale;
        var e = box.Extent * new Vector3(MathF.Abs(s.X), MathF.Abs(s.Y), MathF.Abs(s.Z));
        float most = Math.Max(e.X, Math.Max(e.Y, e.Z)), least = Math.Min(e.X, Math.Min(e.Y, e.Z));
        return most > 0 && least < most * Thin ? least == e.X ? 0 : least == e.Y ? 1 : 2 : null;
    }

    private static Face? FaceOf(Wall wall, Matrix m, int axis, int side, Vector3 eye)
    {
        Vector3 Axis(int n) => n switch { 0 => m.Row1.XYZ() * wall.Size.X, 1 => m.Row2.XYZ() * wall.Size.Y, _ => m.Row3.XYZ() * wall.Size.Z };
        Vector3 along = Axis((axis + 1) % 3), up = Axis((axis + 2) % 3);
        var normal = Vector3.Cross(along, up);
        float area = normal.Length();
        if (area < 1e-4f) return null;
        normal = normal / area * side;
        // у наклонённых и растянутых фигур грань не там, где ось: берём саму грань
        if (Vector3.Dot(normal, Axis(axis)) * side < 0) normal = -normal;
        var point = m.TranslationVector + Axis(axis) * (side / 2f);
        var to = eye - point;
        float away = to.Length(), facing = Vector3.Dot(to, normal);
        return facing > .02f ? new Face(point, normal, along, up, wall.Tint, area * facing / (away * away * away + .1f) * wall.Shine, wall.Matte, wall.Water ? wall.Id : null) : null;
    }

    /// <summary>Самые заметные неплоские предметы. Кто уже выбран, тот держится: иначе снимки прыгали бы с предмета на предмет.</summary>
    public List<(string Id, Vector3 Center, float Size, bool Probe)> Round(CameraComponent camera, float aspect, IEnumerable<string> held, float bold)
    {
        var probes = view.Records.With("ReflectionProbe");
        if (others.Count == 0 && probes.Count == 0) return [];
        var cone = new Animation.CameraCone(camera.ViewMatrix, camera.VerticalFieldOfView, aspect, camera.FarClipPlane);
        var now = held.ToHashSet();
        var found = new List<(string Id, Vector3 Center, float Size, bool Probe, float Worth)>();
        AddProbes(probes, camera, cone, now, bold, found);
        foreach (var id in others)
        {
            if (!view.Records.IsActive(id) || view.Find(id) is not { } entity) continue;
            if (ThinSide(id) is not null && view.Find(id)!.Get<Animation.BatchedModel>() is not null) continue;        // плоской модели снимок из её середины только навредит
            entity.Transform.UpdateWorldMatrix();
            var box = view.BoxOf(id);
            var middle = box?.Center ?? Vector3.Zero;
            Vector3.TransformCoordinate(in middle, in entity.Transform.WorldMatrix, out var center);
            var scale = entity.Transform.Scale;
            float size = (box?.Extent.Length() ?? .5f) * Math.Max(MathF.Abs(scale.X), Math.Max(MathF.Abs(scale.Y), MathF.Abs(scale.Z)));
            if (cone.Sees(center, size, out float part))
                found.Add((id, center, size, false, part * (now.Contains(id) ? bold : 1)));
        }
        return [.. found.OrderByDescending(f => f.Worth).Take(2).Select(f => (f.Id, f.Center, f.Size, f.Probe))];
    }

    /// <summary>
    /// Reflection Probe: снимок из середины её коробки. Камера внутри — она важнее любого предмета: комнату отражает всё
    /// гладкое в ней. Size — радиус коробки: снимок дополняет SSR там, где луч ушёл за край экрана.
    /// </summary>
    private void AddProbes(IReadOnlyList<KeyValuePair<string, EntityRecord>> probes, CameraComponent camera, Animation.CameraCone cone, HashSet<string> now, float bold, List<(string, Vector3, float, bool, float)> found)
    {
        var eye = Matrix.Invert(camera.ViewMatrix).TranslationVector;
        foreach (var (id, record) in probes)
        {
            if (!view.Records.IsActive(id) || view.Find(id) is not { } entity) continue;
            entity.Transform.UpdateWorldMatrix();
            var center = entity.Transform.WorldMatrix.TranslationVector;
            var size = new ComponentReader(record.Components["ReflectionProbe"]).Vector("Size", new System.Numerics.Vector3(10, 5, 10));
            var half = new Vector3(size.X, size.Y, size.Z) * entity.Transform.Scale / 2;
            var away = eye - center;
            bool inside = MathF.Abs(away.X) <= MathF.Abs(half.X) && MathF.Abs(away.Y) <= MathF.Abs(half.Y) && MathF.Abs(away.Z) <= MathF.Abs(half.Z);
            float worth = inside ? ProbeInside : cone.Sees(center, half.Length(), out float part) ? part * ProbeOutside : 0;
            if (worth > 0) found.Add((id, center, half.Length(), true, worth * (now.Contains(id) ? bold : 1)));
        }
    }

    private const float ProbeInside = 10, ProbeOutside = .5f;
}
