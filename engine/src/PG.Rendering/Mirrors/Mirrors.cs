using PG.Core;
using PG.Rendering.Assets;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Extensions;
using Stride.Graphics;
using Stride.Graphics.GeometricPrimitives;
using Stride.Rendering;
using Stride.Rendering.Compositing;
using Stride.Rendering.Images;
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
/// Отражения того, чего нет на экране. Сам находит гладкие металлические предметы: для плоских рисует сцену с той стороны, вокруг остальных снимает окружение.
/// Что не движется, не перерисовывает. Включается вместе с Reflections.
/// </summary>
public sealed class Mirrors
{
    private const float Lift = .004f, Bold = 1.4f;       // Bold — насколько новый предмет должен быть заметнее прежнего
    private const int Longest = 30;                     // столько кадров можно показывать старое: свет мог поменяться

    /// <summary>Одно плоское зеркало: картинка и стекло, на котором её видно.</summary>
    private sealed class Pane(MirrorPass pass, Material material, Entity glass, ModelComponent surface)
    {
        public MirrorPass Pass => pass;
        public Material Material => material;
        public Entity Glass => glass;
        public ModelComponent Surface => surface;
        public int Seen, Age;
        public Matrix Eye;
        public Vector3 Point, Normal;
    }

    private readonly SceneView view;
    private readonly Materials materials;
    private readonly SmoothThings things;
    private readonly List<Pane> panes = [];
    private readonly SoftPanes soft = new();
    private readonly CapturePass capture;
    private readonly Spot[] spots = [new(), new()];
    private readonly List<Animation.CameraCone> cones = [];
    private int frame;

    public Mirrors(GraphicsDevice device, Scene scene, SceneView view, AssetLibrary assets, GraphicsCompositor compositor, ForwardRenderer forward, Animation.Occlusion occlusion, Shadows.CalmShadows shadows, GizmoLayer gizmos)
    {
        (this.view, things, materials) = (view, new SmoothThings(view, assets), assets.Materials);
        var store = new SideStore(((Animation.DepthKeepingEffects)forward.PostEffects).Inner.Fog);
        for (int i = 0; i < SoftPanes.Most; i++)
            panes.Add(MakePane(device, scene, new MirrorPass(device, scene, compositor, forward, store)));
        capture = new CapturePass(device, scene, compositor, forward, store);
        var late = new SideFeature();
        foreach (SidePass pass in (SidePass[])[capture, .. panes.Select(p => p.Pass)])
        {
            late.Passes.Add(pass);
            occlusion.Strangers.Add(pass.View);
            shadows.Borrowers.Add(pass.View);
            gizmos.Strangers.Add(pass.View);
            assets.Materials.Screen.Strangers.Add(pass.View);
        }
        foreach (var feature in compositor.RenderFeatures.OfType<MeshRenderFeature>())
            feature.RenderFeatures.Add(late);
        reflections = ((Animation.DepthKeepingEffects)forward.PostEffects).Inner.LocalReflections;
    }

    private static readonly System.Reflection.FieldInfo? Hidden = typeof(LocalReflections).GetField("combinePassShader", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    private readonly LocalReflections reflections;

    /// <summary>Сборку отражений Stride наружу не отдаёт, а создаёт её только при первом кадре.</summary>
    private ImageEffectShader? Combine => Hidden?.GetValue(reflections) as ImageEffectShader;

    private static Pane MakePane(GraphicsDevice device, Scene scene, MirrorPass pass)
    {
        var material = Material.New(device, new MaterialDescriptor
        {
            Attributes = { CullMode = CullMode.None, Emissive = new MaterialEmissiveMapFeature(new ComputeShaderClassColor { MixinReference = "PgMirror" }) { Intensity = new ComputeFloat(1) } },
        });
        var model = new Model { new Mesh { Draw = GeometricPrimitive.Plane.New(device, 1, 1, 1, 1, 1, 1, false, false, NormalDirection.UpZ).ToMeshDraw(), BoundingBox = new(new(-.5f, -.5f, -.01f), new(.5f, .5f, .01f)), BoundingSphere = new(Vector3.Zero, .71f) } };
        model.Materials.Add(material);
        var surface = new ModelComponent(model) { IsShadowCaster = false, Enabled = false, RenderGroup = SidePass.Glass };
        var glass = new Entity("Mirror") { surface };
        glass.Transform.UseTRS = false;
        scene.Entities.Add(glass);
        return new Pane(pass, material, glass, surface);
    }

    /// <summary>Что видно в отражениях: тех, кто за спиной у камеры, выкидывать нельзя.</summary>
    public Animation.CameraCone[]? Cones { get; private set; }

    /// <summary>Для профайлера: сколько проходов отражений рисуется в этом кадре (17.12).</summary>
    public string Busy => $"плоскостей {panes.Count(p => p.Pass.Enabled)}, снимок {(capture.Enabled ? 1 : 0)}";

    /// <summary>Снимок ещё не весь: нужен новый кадр.</summary>
    public bool Unfinished { get; private set; }

    /// <summary>Какую часть экрана рисует игра: зеркалу больше не нужно.</summary>
    public float Scale { get; set; } = 1;

    /// <summary>Материалы поправили.</summary>
    public void Forget() => things.Forget();

    /// <summary>alive — идёт игра: кто-то движется сам.</summary>
    public void Update(CameraComponent camera, float aspect, bool alive)
    {
        cones.Clear();
        frame++;
        var quality = view.Records.First("PostProcessing") is { } c ? Quality.Now.ReflectionsFor(c.Text("Reflections", "Off")) : "Off";
        bool on = quality != "Off";
        if (on) things.Look(alive);
        var faces = on ? things.Faces(camera, aspect, quality switch { "Full" => 3, "Half" => 2, _ => 1 }) : [];
        ShowPanes(faces, camera, aspect);
        ShowWaters(faces);
        ShowSpots(on ? things.Round(camera, aspect, spots.Select(s => s.Id), Bold) : [], quality switch { "Full" => 512, "Half" => 320, _ => 192 });
        Cones = cones.Count > 0 ? [.. cones] : null;
        if (reflections.Enabled && Combine is { } combine)
            soft.Tell(combine.Parameters, panes[0].Pass.Blank, camera.VerticalFieldOfView, panes[0].Pass.Width, panes[0].Pass.Height);
    }

    // --- плоские ------------------------------------------------------------------------------------
    private void ShowPanes(List<Face> faces, CameraComponent camera, float aspect)
    {
        for (int i = 0; i < panes.Count; i++)
        {
            var pane = panes[i];
            bool glass = i < faces.Count && !faces[i].Matte && faces[i].Water is null;     // матовой плоскости стекло не нужно (SoftPanes), воде — тоже
            if (pane.Surface.Enabled != glass) pane.Surface.Enabled = glass;
            pane.Pass.Enabled = false;
            if (i >= faces.Count)
            {
                pane.Age = Longest;
                soft.Use(i, null);
                continue;
            }
            var face = faces[i];
            if (Window(face, camera, aspect) is not { } window)
            {
                pane.Age = Longest;         // грани на экране нет: и рисовать нечего
                continue;
            }
            Place(pane, face);
            if (pane.Pass.Matte != face.Matte) (pane.Pass.Matte, pane.Age) = (face.Matte, Longest);
            soft.Use(i, face.Matte ? pane.Pass : null, face.Point, face.Normal);
            // смотрим оттуда же, и никто не сдвинулся — картинка прежняя
            bool same = pane.Pass.Drawn && pane.Seen == things.State && pane.Eye == camera.ViewMatrix && pane.Point == face.Point && pane.Normal == face.Normal && pane.Age++ < Longest;
            if (same) continue;
            (pane.Seen, pane.Eye, pane.Point, pane.Normal, pane.Age) = (things.State, camera.ViewMatrix, face.Point, face.Normal, 0);
            pane.Pass.Look(camera, face.Point, face.Normal, Scale, window);
            pane.Pass.Enabled = true;
            cones.Add(new Animation.CameraCone(pane.Pass.Camera.ViewMatrix, camera.VerticalFieldOfView, aspect, camera.FarClipPlane));
        }
    }

    private const float WindowRoom = .1f;      // запас по краям окна: матовому зеркалу размытие берёт соседние точки

    /// <summary>
    /// Где на экране видна грань (NDC: левый, нижний, правый, верхний), с запасом; null — её не видно совсем.
    /// Углы грани обрезаются ближней плоскостью камеры: у воды под ногами часть углов позади.
    /// </summary>
    internal static Vector4? Window(in Face face, CameraComponent camera, float aspect)
    {
        var projection = Matrix.PerspectiveFovRH(MathUtil.DegreesToRadians(camera.VerticalFieldOfView), aspect, camera.NearClipPlane, camera.FarClipPlane);
        var sight = camera.ViewMatrix * projection;
        Vector3 a = face.Along / 2, u = face.Up / 2;
        Span<Vector4> corners = [
            Vector4.Transform(new Vector4(face.Point - a - u, 1), sight), Vector4.Transform(new Vector4(face.Point + a - u, 1), sight),
            Vector4.Transform(new Vector4(face.Point + a + u, 1), sight), Vector4.Transform(new Vector4(face.Point - a + u, 1), sight)];
        const float Near = 1e-3f;
        float left = 1, bottom = 1, right = -1, top = -1;
        bool any = false;
        for (int i = 0; i < 4; i++)
        {
            var (p, q) = (corners[i], corners[(i + 1) % 4]);
            if (p.W > Near) Take(p);
            if ((p.W > Near) != (q.W > Near)) Take(Vector4.Lerp(p, q, (Near - p.W) / (q.W - p.W)));     // ребро пересекает ближнюю плоскость
        }
        if (!any) return null;
        (left, bottom, right, top) = (Math.Max(left - WindowRoom, -1), Math.Max(bottom - WindowRoom, -1), Math.Min(right + WindowRoom, 1), Math.Min(top + WindowRoom, 1));
        return left < right && bottom < top ? new Vector4(left, bottom, right, top) : null;

        void Take(Vector4 c)
        {
            float x = c.X / c.W, y = c.Y / c.W;
            (left, right, bottom, top) = (Math.Min(left, x), Math.Max(right, x), Math.Min(bottom, y), Math.Max(top, y));
            any = true;
        }
    }

    private static void Place(Pane pane, in Face face)
    {
        var place = Matrix.Identity;
        place.Row1 = new Vector4(face.Along, 0);
        place.Row2 = new Vector4(face.Up, 0);
        place.Row3 = new Vector4(face.Normal, 0);
        place.TranslationVector = face.Point + face.Normal * Lift;
        pane.Glass.Transform.LocalMatrix = place;
        foreach (var p in pane.Material.Passes)
        {
            p.Parameters.Set(PgMirrorKeys.PgMirrorPicture, pane.Pass.Picture);
            p.Parameters.Set(PgMirrorKeys.PgMirrorTint, new Vector4(face.Tint.R, face.Tint.G, face.Tint.B, 1));
        }
    }

    private readonly HashSet<string> waters = [];

    /// <summary>Воде — снимок её плоскости (шейдер берёт его через SceneReflection); у кого плоскости больше нет — снимка нет.</summary>
    private void ShowWaters(List<Face> faces)
    {
        var now = new Dictionary<string, Texture>();
        for (int i = 0; i < faces.Count && i < panes.Count; i++)
            if (faces[i].Water is { } id && panes[i].Pass.Drawn) now.TryAdd(id, panes[i].Pass.Picture);
        foreach (var id in waters.Where(w => !now.ContainsKey(w)).ToList()) Tell(id, null);
        foreach (var (id, picture) in now) Tell(id, picture);
        waters.Clear();
        waters.UnionWith(now.Keys);
    }

    private void Tell(string id, Texture? picture)
    {
        if (view.Find(id)?.Get<ModelComponent>()?.Model is not { } model) return;
        foreach (var material in model.Materials.Select(m => m.Material).OfType<Material>())
            if (picture is null) materials.Reflections.Remove(material);
            else materials.Reflections[material] = picture;
    }

    // --- остальные -----------------------------------------------------------------------------------
    private void ShowSpots(List<(string Id, Vector3 Center, float Size, bool Probe)> wanted, int side)
    {
        for (int i = 0; i < spots.Length; i++)
        {
            if (i >= wanted.Count || spots[i].Id != wanted[i].Id && !wanted.Any(w => w.Id == spots[i].Id))
                spots[i].Id = "";
        }
        foreach (var (id, center, size, probe) in wanted)
        {
            var spot = spots.FirstOrDefault(s => s.Id == id);
            if (spot is null)
            {
                if ((spot = spots.FirstOrDefault(s => s.Id.Length == 0)) is null) continue;
                (spot.Id, spot.Done, spot.Next, spot.Calm, spot.Seen) = (id, 0, 0, 0, things.State);
            }
            (spot.Size, spot.Probe) = (size, probe);
            if (Vector3.DistanceSquared(spot.Center, center) > 1e-4f) (spot.Center, spot.Calm) = (center, 0);
            if (spot.Seen != things.State) (spot.Seen, spot.Calm) = (things.State, 0);
        }
        // кому нужнее: сначала недоснятый, потом тот, вокруг кого движение; спокойному — изредка одна сторона
        var due = spots.Where(s => s.Id.Length > 0).OrderBy(s => s.Ready).ThenBy(s => s.Calm >= Spot.Faces).ThenBy(s => s.Next).FirstOrDefault(s => !s.Ready || s.Calm < Spot.Faces || frame % Longest == 0);
        capture.Enabled = due is not null;
        if (due is not null) cones.Add(capture.Look(due, side));
        Unfinished = spots.Any(s => s.Id.Length > 0 && (!s.Ready || s.Calm < Spot.Faces));
        if (!reflections.Enabled || Combine is not { } combine) return;
        var to = combine.Parameters;
        to.Set(PgCaptureKeys.PgSpot0, About(spots[0]));
        to.Set(PgCaptureKeys.PgSpot1, About(spots[1]));
        to.Set(PgCaptureKeys.PgSpotSize, new Vector4(.5f / side, spots[0].Size, spots[1].Size, 0));
        to.Set(PgCaptureKeys.PgAround0, Picture(spots[0]));
        to.Set(PgCaptureKeys.PgAround1, Picture(spots[1]));
    }

    /// <summary>w: 0 — снимка нет, 1 — снят вокруг предмета, 2 — снят из середины Reflection Probe.</summary>
    private static Vector4 About(Spot spot) => new(spot.Center, spot is { Ready: true, Id.Length: > 0 } ? spot.Probe ? 2 : 1 : 0);

    private Texture Picture(Spot spot) => spot.Picture ?? spots[0].Picture ?? panes[0].Pass.Blank;
}
