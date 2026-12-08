using PG.Core;
using PG.Rendering.Assets;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Extensions;
using Stride.Graphics;
using Stride.Graphics.GeometricPrimitives;
using Stride.Rendering;
using Stride.Rendering.Compositing;
using Stride.Rendering.Materials;
using Stride.Rendering.Materials.ComputeColors;

namespace PG.Rendering.Mirrors;

/// <summary>Поля шейдера PgMirror.</summary>
public static class PgMirrorKeys
{
    public static readonly ValueParameterKey<Vector4> PgMirrorTint = ParameterKeys.NewValue<Vector4>();
    public static readonly ObjectParameterKey<Texture> PgMirrorPicture = ParameterKeys.NewObject<Texture>();
}

/// <summary>
/// Отражения того, чего нет на экране. Сам находит гладкие металлические стены и полы и для одной из них — самой заметной — рисует сцену с той стороны.
/// Включается вместе с Reflections.
/// </summary>
public sealed class Mirrors
{
    private const float Smooth = .15f, Metal = .7f, Lift = .004f;

    private sealed record Wall(string Id, bool OnlyTop, Vector3 Size, Color3 Tint);

    private readonly SceneView view;
    private readonly AssetLibrary assets;
    private readonly MirrorPass pass;
    private readonly Material material;
    private readonly Entity glass;
    private readonly ModelComponent surface;
    private List<Wall> walls = [];
    private object? known;

    public Mirrors(GraphicsDevice device, Scene scene, SceneView view, AssetLibrary assets, GraphicsCompositor compositor, ForwardRenderer forward)
    {
        (this.view, this.assets) = (view, assets);
        pass = new MirrorPass(device, scene, compositor, forward);
        material = Material.New(device, new MaterialDescriptor
        {
            Attributes = { CullMode = CullMode.None, Emissive = new MaterialEmissiveMapFeature(new ComputeShaderClassColor { MixinReference = "PgMirror" }) { Intensity = new ComputeFloat(1) } },
        });
        var model = new Model { new Mesh { Draw = GeometricPrimitive.Plane.New(device, 1, 1, 1, 1, 1, 1, false, false, NormalDirection.UpZ).ToMeshDraw(), BoundingBox = new(new(-.5f, -.5f, -.01f), new(.5f, .5f, .01f)), BoundingSphere = new(Vector3.Zero, .71f) } };
        model.Materials.Add(material);
        surface = new ModelComponent(model) { IsShadowCaster = false, Enabled = false };
        glass = new Entity("Mirror") { surface };
        scene.Entities.Add(glass);
    }

    /// <summary>Чей это взгляд; null — сейчас никто никуда не смотрится.</summary>
    public RenderView? View => pass.Enabled ? pass.View : null;

    /// <summary>Что видно в отражении: тех, кто за спиной у камеры, выкидывать нельзя.</summary>
    public Animation.CameraCone? Cone { get; private set; }

    /// <summary>Материалы поправили.</summary>
    public void Forget() => known = null;

    public void Update(CameraComponent camera, float aspect)
    {
        Cone = null;
        bool on = Wanted() && Choose(camera, aspect) is { } best && Show(camera, aspect, best);
        pass.Enabled = surface.Enabled = on;
    }

    private bool Wanted() => Quality.Now.Reflections && view.Records.First("PostProcessing") is { } c && c.Text("Reflections", "Off") != "Off";

    // --- кто годится --------------------------------------------------------------------------------
    private void Find()
    {
        var all = view.Records.With("MeshRenderer");
        if (ReferenceEquals(all, known)) return;
        known = all;
        walls = [];
        foreach (var (id, record) in all)
        {
            var c = new ComponentReader(record.Components["MeshRenderer"]);
            var shape = c.Text("Mesh", "Cube");
            if (c.Text("Model", "").Length > 0 || shape is not ("Cube" or "Plane")) continue;
            var look = assets.Look(c.Text("Material", "")) ?? new MaterialLook { Color = c.Color("Color", System.Numerics.Vector3.One).ToColor(), Metallic = c.Float("Metallic", 0), Roughness = c.Float("Roughness", .6f) };
            if (look.Roughness > Smooth || look.Metallic < Metal || look.Blend != "Opaque" || look.Graph is not null) continue;
            walls.Add(new Wall(id, shape == "Plane", shape == "Plane" ? new(10, 0, 10) : Vector3.One, look.Color.ToLinear()));
        }
    }

    private readonly record struct Face(Wall Wall, Vector3 Point, Vector3 Normal, Vector3 Along, Vector3 Up, float Worth);

    /// <summary>Самая заметная гладкая грань: большая, близкая, повёрнутая к камере.</summary>
    private Face? Choose(CameraComponent camera, float aspect)
    {
        Find();
        if (walls.Count == 0) return null;
        var eye = Matrix.Invert(camera.ViewMatrix).TranslationVector;
        var cone = new Animation.CameraCone(camera.ViewMatrix, camera.VerticalFieldOfView, aspect, camera.FarClipPlane);
        Face? best = null;
        foreach (var wall in walls)
        {
            if (!view.Records.IsActive(wall.Id) || view.Find(wall.Id) is not { } entity) continue;
            entity.Transform.UpdateWorldMatrix();
            var m = entity.Transform.WorldMatrix;
            for (int axis = 0; axis < 3; axis++)
                for (int side = -1; side <= 1; side += 2)
                    if (!wall.OnlyTop || axis == 1 && side == 1)
                        if (FaceOf(wall, m, axis, side, eye) is { } face && cone.Sees(face.Point, (face.Along.Length() + face.Up.Length()) / 2, out _) && face.Worth > (best?.Worth ?? 0)) best = face;
        }
        return best;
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
        return facing > .02f ? new Face(wall, point, normal, along, up, area * facing / (away * away * away + .1f)) : null;
    }

    // --- показать ------------------------------------------------------------------------------------
    private bool Show(CameraComponent camera, float aspect, in Face face)
    {
        pass.Look(camera, face.Point, face.Normal);
        Cone = new Animation.CameraCone(pass.Camera.ViewMatrix, camera.VerticalFieldOfView, aspect, camera.FarClipPlane);
        float wide = face.Along.Length(), tall = face.Up.Length();
        if (wide < 1e-4f || tall < 1e-4f) return false;
        var place = Matrix.Identity;
        place.Row1 = new Vector4(face.Along, 0);
        place.Row2 = new Vector4(face.Up, 0);
        place.Row3 = new Vector4(face.Normal, 0);
        place.TranslationVector = face.Point + face.Normal * Lift;
        glass.Transform.UseTRS = false;
        glass.Transform.LocalMatrix = place;
        foreach (var p in material.Passes)
        {
            p.Parameters.Set(PgMirrorKeys.PgMirrorPicture, pass.Picture);
            p.Parameters.Set(PgMirrorKeys.PgMirrorTint, new Vector4(face.Wall.Tint.R, face.Wall.Tint.G, face.Wall.Tint.B, 1));
        }
        return true;
    }
}
