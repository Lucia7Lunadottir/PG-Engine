using PG.Rendering;
using PG.Rendering.Animation;
using PG.Rendering.Memory;
using PG.Rendering.Assets;
using PG.Rendering.Mirrors;
using PG.Rendering.Shadows;
using PG.Rendering.Views;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Compositing;
using Stride.Rendering.Lights;

namespace PG.EditorHost;

/// <summary>Всё, что превращает сцену в картинку: виды компонентов, свет, тени, зеркала. Новый вид компонента — строка в списке views.</summary>
public sealed class SceneDrawing
{
    private readonly LodSwitch lods = new();
    private readonly AssetLibrary assets;
    private readonly Messages messages;
    private readonly SceneFaces faces;
    private readonly TerrainView lands;
    private readonly GrassView grass;
    private readonly Occlusion occlusion;
    private readonly CalmShadows shadows;
    private readonly GizmoLayer gizmos;
    private readonly Mirrors mirrors;
    private readonly FogView fog;
    private readonly AtmosphereSky atmosphere;
    private readonly SkyLayers skyLayers;
    private readonly DepthKeepingEffects effects;
    private readonly TemporalAntialiasing temporal = new();
    private readonly MotionBlur motion = new();
    private readonly MotionVectors vectors;
    private readonly FogRays rays;
    private readonly Upscaler upscaler;
    private readonly ParticleLamps sparks;
    private readonly WaterView water;
    private readonly PG.Rendering.Fluid.FluidView fluids;
    private readonly PG.Rendering.Water.SplashSpray spray;
    private readonly PG.Rendering.Water.WaterRipples ripples;
    private readonly bool inGame;
    private readonly LineRendererView lines;
    private readonly EdgeView edges;
    private readonly CameraPictures cameraPictures;
    private readonly TrailRendererView trails;
    private readonly PG.Rendering.Views.Decals.DecalView decals;
    private readonly LightZoneView zones;
    private readonly VideoMemoryGuard memory = new();
    private Quality asked = Quality.Now;

    /// <summary>inGame — идёт игра: не рисовать тех, кто за стеной, и увеличивать картинку через FSR.</summary>
    public SceneDrawing(GraphicsDevice device, Scene scene, AssetLibrary assets, Messages messages, bool inGame)
    {
        (this.assets, this.messages, this.inGame) = (assets, messages, inGame);
        VideoMemory.Watch(device.Adapter.Description);
        Batches = new ModelBatches(device, scene, assets.Materials.ExtrasOf);
        var probes = new ProbeLight(device);
        var live = new LiveLight(device, probes);
        var baked = new LightProbesView(probes, live, assets);
        var primitives = new Primitives(device);
        Marks = new GroundMarks(device);
        lands = new TerrainView(device, assets, Marks);
        grass = new GrassView(device, scene, lands);
        Trees = new TreesView(assets, () => Batches, lands);
        Particles = new ParticleView(device, scene, assets, primitives);
        Effects = new VfxView(device, scene, assets, primitives, lands);
        lines = new LineRendererView(device, scene, assets);
        edges = new EdgeView(device, scene, assets);
        trails = new TrailRendererView(device, scene, assets);
        decals = new PG.Rendering.Views.Decals.DecalView(device, scene, assets, lands);
        fog = new FogView(probes);
        atmosphere = new AtmosphereSky();
        skyLayers = new SkyLayers(fog);
        rays = new FogRays(device, scene, primitives);
        View = new SceneView(scene,
        [
            new MeshView(primitives, assets, lods, Batches),
            new LightView(),
            lands,
            grass,
            Trees,
            new ScatterView(Trees, lands),
            Particles,
            Effects,
            lines,
            edges,
            trails,
            decals,
            zones = new LightZoneView(probes),
            Sprites = new SpriteView(device, assets),
            new TilemapView(device, assets),
            new Light2DView(),
            baked,
            new SkyView(device, probes, fog, atmosphere, skyLayers, assets.Find),
            water = new WaterView(primitives, assets.Materials, ripples = new PG.Rendering.Water.WaterRipples(device), spray = new PG.Rendering.Water.SplashSpray(device, scene), new PG.Rendering.Water.GpuSplash(device, scene), new PG.Rendering.Water.Bubbles(device, scene)),
            fluids = new PG.Rendering.Fluid.FluidView(device, scene),
        ]);
        Particles.Find = id => View.Find(id);
        (edges.Find, edges.Records) = (id => View.Find(id), View.Records);
        decals.View = View;
        Skins = new PG.Rendering.Views.Skin2D.SpriteSkins(device, View);
        faces = new SceneFaces(View);
        sparks = new ParticleLamps(Particles, new GlowLamps(scene, shadows: false));
        Light = new SceneLight(View, assets, lands, new GlowLamps(scene), sparks, baked, probes, live, messages);

        Compositor = GraphicsCompositorHelper.CreateDefault(true);
        PG.Rendering.Lights2D.FlatLights.AddTo(Compositor);           // свет 2D: лампы без ячеек кадра, верные и для камеры 2D
        PG.Rendering.AreaLights.RectLights.AddTo(Compositor);         // прямоугольные лампы: окна, экраны
        var prepass = DepthPrepass.Replace(Compositor);
        Compositor.Game = upscaler = new Upscaler(Compositor.Game);
        occlusion = GpuAnimationFeature.AddTo(Compositor, probes, live);
        gizmos = new GizmoLayer(device);
        gizmos.AddTo(Compositor);
        prepass.Contact = new PG.Rendering.Shadows.ContactShadows(device);
        prepass.AddTo(Compositor);
        vectors = new MotionVectors(device);
        vectors.AddTo(Compositor);
        rays.AddTo(Compositor);
        foreach (var feature in Compositor.RenderFeatures.OfType<MeshRenderFeature>())
            feature.RenderFeatures.Add(new PG.Rendering.Water.RippleFeature(ripples));        // шаги ряби — в кадре, до рисования
        var forward = (ForwardRenderer)Compositor.SingleView;
        temporal.Strangers = motion.Strangers = skyLayers.Strangers = occlusion.Strangers;
        effects = new DepthKeepingEffects((Stride.Rendering.Images.PostProcessingEffects)forward.PostEffects, occlusion, assets.Materials.Screen, gizmos, rays, temporal, motion, vectors, skyLayers);
        forward.PostEffects = effects;
        foreach (var feature in Compositor.RenderFeatures.OfType<IndirectMeshFeature>())
            feature.Screen = assets.Materials.Screen;
        shadows = Calm(Compositor);
        mirrors = new Mirrors(device, scene, View, assets, Compositor, forward, occlusion, shadows, gizmos);
        cameraPictures = new CameraPictures(device, scene, Compositor, forward, occlusion, shadows, gizmos, assets.Materials);
        assets.CodePictures.Cameras = cameraPictures.Picture;
        // вычисления кода игры (ComputeShader) — первыми в кадре: их буферы могут понадобиться рисованию
        // небо Atmosphere — тоже до рисования: фон и отражения берут его куб
        Compositor.Game = new SceneRendererCollection { new PG.Rendering.Compute.ComputeJobs(assets.Materials.Shaders, assets.ReadText), atmosphere, Compositor.Game };
        var post = new PostProcessingView(forward);
        post.ExposureChanged += () => View.Refresh("Light");       // свет в люксах и люменах зависит от экспозиции
        View.UseWorldViews([fog, post, new LampShadowLimit(scene), new CloudsView(skyLayers.Clouds)]);
        HideBehindWalls();
    }

    public SceneView View { get; }
    public SceneLight Light { get; }
    public ModelBatches Batches { get; }
    public ParticleView Particles { get; }

    /// <summary>Спрайты: по ним идёт анимация кадрами.</summary>
    public SpriteView Sprites { get; }
    public VfxView Effects { get; }
    public TreesView Trees { get; }
    public GroundMarks Marks { get; }
    /// <summary>Скиннинг спрайтов за костями Bone2D: сетки гнутся перед кадром.</summary>
    public PG.Rendering.Views.Skin2D.SpriteSkins Skins { get; }
    public TerrainView Lands => lands;
    public PG.Rendering.Fluid.FluidView Fluids => fluids;
    public GraphicsCompositor Compositor { get; }

    private SceneDraw drawn;

    /// <summary>Перед каждым кадром. alive — в сцене кто-то движется сам; passed — сколько секунд прошло для частиц.</summary>
    public void Update(CameraComponent camera, Texture picture, bool alive, float passed, double time)
    {
        if (memory.Watch(asked)) Apply(memory.Fit(asked));          // видеопамяти мало — ступенью ниже (Memory/VideoMemoryGuard.cs)
        var eye = Matrix.Invert(camera.ViewMatrix).TranslationVector;
        float aspect = (float)picture.Width / picture.Height;
        lods.Update(eye, camera.VerticalFieldOfView);
        assets.Materials.Tick(time);
        grass.Update();
        Trees.Update();
        Particles.Eye = eye.ToNumerics();
        Particles.Update(passed);
        (lines.Eye, trails.Eye) = (eye.ToNumerics(), eye.ToNumerics());
        lines.Update(passed);
        edges.Eye = eye.ToNumerics();
        edges.Update(passed);
        cameraPictures.Update(View.Find);
        trails.Update(passed);
        decals.Update();
        zones.Update();
        Effects.Update(passed);
        sparks.Update();
        Light.Follow(alive, eye.ToNumerics());
        fog.Light(Light.Around);
        lands.Update(eye, camera.VerticalFieldOfView, picture.Height);
        faces.Update();
        Skins.Update();                                             // спрайты гнутся за костями (Skin2D/SpriteSkins.cs)
        water.Step(View, eye.ToNumerics(), passed);           // рябь: кто в воде (Water/WaterRipples.cs)
        fog.Underwater(water.Under, water.UnderLevel, water.UnderBox.Middle, water.UnderBox.Half);                                // камера под водой — туман толщи воды
        rays.Update(eye, camera.FarClipPlane, fog.HasRays);
        fluids.Update(View, passed);                                // настоящая вода в коробках (Fluid/FluidSim.cs)
        shadows.Every = alive ? 1000.0 / Quality.Now.ShadowsPerSecond : 0;     // в редакторе кадры редки: там всегда свежие
        shadows.Distance = Math.Min(Quality.Now.ShadowDistance, fog.Veil);
        (occlusion.Veil, effects.Mist) = (fog.Veil, fog.Mist);
        shadows.Off = SceneLook.Now == SceneDraw.NoShadows;
        if (SceneLook.Now != drawn)                     // каркас и обратно: Stride помнит, как рисовать модель, — попросить пересчитать
        {
            drawn = SceneLook.Now;
            gizmos.ShowWires(drawn == SceneDraw.ShadedWireframe);
            foreach (var feature in Compositor.RenderFeatures.OfType<RootEffectRenderFeature>())
            {
                var found = feature.RenderData.GetData(feature.RenderEffectKey);     // как в Stride: объект × место эффекта
                foreach (var item in feature.RenderObjects)
                    for (int slot = 0; slot < feature.EffectPermutationSlotCount; slot++)
                        found[item.StaticObjectNode * feature.EffectPermutationSlotCount + slot]?.InvalidatePipelineState();
            }
        }
        shadows.Scale = mirrors.Scale = upscaler.Scale = inGame ? Quality.Now.Scale : 1;         // в редакторе — всегда чётко
        motion.Allowed = inGame && Quality.Now.PostProcessing;
        temporal.Enabled = inGame && Quality.Now.Antialiasing == "TAA";       // в редакторе камера не дрожит: гизмо и линии ровные
        mirrors.Update(camera, aspect, alive);
        if (mirrors.Unfinished) messages.Send(new { type = "again" });
        var others = cameraPictures.Cones is null ? mirrors.Cones : mirrors.Cones is null ? cameraPictures.Cones : [.. mirrors.Cones, .. cameraPictures.Cones];
        Batches.Collect(new CameraCone(camera.ViewMatrix, camera.VerticalFieldOfView, aspect, camera.FarClipPlane) { Others = others });
    }

    /// <summary>Материалы правят: что зеркала помнят, могло устареть.</summary>
    public void ForgetMirrors() => mirrors.Forget();

    /// <summary>Качество картинки из «Настроек»; если видеопамяти было мало, пройденные ступени ложатся поверх.</summary>
    public void Use(Quality quality)
    {
        asked = quality;
        Apply(memory.Fit(quality));
    }

    private void Apply(Quality quality)
    {
        if (quality == Quality.Now) return;
        Quality.Now = quality;
        HideBehindWalls();
        Light.QualityChanged();
        foreach (var component in (string[])["Light", "Grass", "ParticleSystem", "VisualEffect", "PostProcessing"])
            View.Refresh(component);
        View.ShowWorld();
    }

    /// <summary>Кадр для «Сцены» в игре: камера редактора, глубину игры не трогать и по ней не судить.</summary>
    public bool EditorCamera { set => occlusion.Aside = temporal.Aside = motion.Aside = value; }

    /// <summary>Для профайлера: состояние отсечения за стенами за отчёт; счётчики обнуляются.</summary>
    public object TakeOcclusion()
    {
        var said = new { enabled = occlusion.Enabled, ready = occlusion.Ready, kept = occlusion.Kept, skipped = new Dictionary<string, int>(occlusion.Skips), shadows = shadows.Redrawn, shadows_last = shadows.LastRedrawn, mirrors = mirrors.Busy };
        shadows.Redrawn = 0;
        occlusion.Kept = 0;
        occlusion.Skips.Clear();
        return said;
    }

    private void HideBehindWalls() => occlusion.Enabled = inGame && Quality.Now.HideBehindWalls;

    /// <summary>Тени считаем не каждый кадр.</summary>
    private static CalmShadows Calm(GraphicsCompositor compositor)
    {
        CalmShadows? calm = null;
        foreach (var lighting in compositor.RenderFeatures.OfType<MeshRenderFeature>().SelectMany(f => f.RenderFeatures).OfType<ForwardLightingRenderFeature>())
            if (lighting.ShadowMapRenderer is Stride.Rendering.Shadows.ShadowMapRenderer usual)
                lighting.ShadowMapRenderer = calm = new(usual);
        return calm ?? throw new InvalidOperationException("no shadow renderer");
    }
}
