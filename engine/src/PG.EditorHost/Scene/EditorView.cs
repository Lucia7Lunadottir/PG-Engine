using PG.Core;
using PG.Rendering;
using PG.Rendering.Animation;
using PG.Rendering.Assets;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;

namespace PG.EditorHost;

/// <summary>
/// Вид «Сцены» поверх мира режима редактирования: камера редактора, сетка, рамки выделения, коллайдеры, кости, навигация и показ клипа
/// из окна «Анимация». Тот же мир показывает и окно Game — из игровой камеры, без всего этого.
/// </summary>
public sealed class EditorView(GraphicsDevice device, Scene scene, SceneView view, AssetLibrary assets, FieldAnimation fields, Action<string> holdPose, Func<string, Friflo.Engine.ECS.Entity?> inWorld, Action<string> putBack)
{
    private readonly System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
    private NavPreview? walkable;
    private EditorGrid? grid;
    private SelectionOutline? outline;
    private ColliderPreview? colliders;
    private RigPreview? rigs;
    private string[] selected = [];
    private (string Id, BatchedModel? Model)? previewed;
    private readonly HashSet<string> movedChildren = [];

    /// <summary>Кадр «Сцены», а не Game: request без view или с view = scene.</summary>
    /// <summary>Кадр для «Сцены»: в просьбе камера редактора (eye). Окно Game в игре просит канал scene без камеры — это кадр игры.</summary>
    public static bool Wants(ComponentReader request) =>
        request.Json("eye").ValueKind == System.Text.Json.JsonValueKind.Array && request.Text("view", "scene") != "game";

    public void Listen(Commands to)
    {
        to.On("select", m => Select(m.GetProperty("ids").EnumerateArray().Select(i => i.GetString() ?? "")));
        to.On("preview", m => Preview(new ComponentReader(m)));
    }

    private void Select(IEnumerable<string> ids)
    {
        selected = ids.ToArray();
        outline?.Select(selected);
        if (World.Current is { } world) world.Selected = new HashSet<string>(selected);       // OnDrawGizmosSelected
    }

    /// <summary>Что выделено в редакторе.</summary>
    public IReadOnlyList<string> Selected => selected;

    /// <summary>
    /// Выделен ли в редакторе этот объект или кто-то из его родителей. По этому частицы без Play On Awake показывают себя
    /// в «Сцене»: выделила — играют, сняла выделение — стихают (как предпросмотр Particle System при выделении).
    /// </summary>
    public bool Chosen(Entity entity)
    {
        foreach (var id in selected)
        {
            if (view.Find(id) is not { } picked) continue;
            for (var now = entity.Transform; now is not null; now = now.Parent)
                if (now.Entity == picked) return true;
        }
        return false;
    }

    public void SceneChanged(IEnumerable<string> ids)
    {
        foreach (var id in ids) fields.Forget(id);
        walkable?.Changed(watch.Elapsed.TotalSeconds);
    }

    /// <summary>Кадр «Сцены»: камера редактора и всё, что видно только в редакторе. show = false — кадр Game: всё это спрятать.</summary>
    /// <returns>Просить ли ещё кадр: навигация ещё строится.</returns>
    public bool Prepare(CameraComponent camera, ComponentReader request, bool show)
    {
        // как рисовать: «Сцена» — как выбрали в её меню, Game — всегда обычно
        PG.Rendering.SceneLook.Now = show && Enum.TryParse<PG.Rendering.SceneDraw>(request.Text("draw", "Shaded"), true, out var draw) ? draw : PG.Rendering.SceneDraw.Shaded;
        if (show)
        {
            Vector3 eye = ToVector(request, "eye"), target = ToVector(request, "target");
            camera.VerticalFieldOfView = request.Float("fov", 60);
            float half = request.Float("orthographic", 0);          // вид 2D: половина высоты кадра в метрах
            camera.Projection = half > 0 ? Stride.Engine.Processors.CameraProjectionMode.Orthographic : Stride.Engine.Processors.CameraProjectionMode.Perspective;
            if (half > 0) camera.OrthographicSize = half * 2;
            camera.ViewMatrix = Matrix.LookAtRH(eye, target, Vector3.UnitY);
            grid ??= new EditorGrid(device, scene);
            grid.Follow(target, (eye - target).Length(), request.Bool("grid", true));
        }
        else grid?.Follow(Vector3.Zero, 1, false);
        if (outline is null)
        {
            outline = new SelectionOutline(device);
            outline.Select(selected);
        }
        outline.Update(view, show && request.Bool("outline", true));
        colliders ??= new ColliderPreview(device, scene, view);
        colliders.Update(selected, show && request.Bool("colliders", true));
        rigs ??= new RigPreview(device, scene, view);
        rigs.Update(selected, show && request.Bool("colliders", true));
        if (walkable is null)
        {
            walkable = new NavPreview(device, scene, view, assets.Materials, assets.Folder);
            walkable.Changed(watch.Elapsed.TotalSeconds);
        }
        return walkable.Step(watch.Elapsed.TotalSeconds, show && request.Bool("navigation", true));
    }

    /// <summary>Показать объект в какой-то момент анимации (окно «Анимация»).</summary>
    private void Preview(ComponentReader request)
    {
        var id = request.Text("id", "");
        if (previewed is { } old && old.Id != id) Restore(old.Id, old.Model);
        previewed = null;
        if (view.Find(id) is not { } entity) return;
        var model = entity.Get<BatchedModel>();
        if (assets.Clip(request.Text("clip", "")) is not { } clip)
        {
            Restore(id, model);
            return;
        }
        previewed = (id, model);
        holdPose(id);
        int frame = (int)MathF.Round(Math.Clamp(request.Float("time", 0) / clip.Length, 0, 1) * (clip.Frames - 1));
        if (model is not null)
        {
            // поза — тем же маленьким буфером, что и поза, посчитанная процессором: раньше каждый показ заново отправлял
            // видеокарте все запечённые клипы модели (мегабайты на каждый тик проигрывания и движение гизмо — её «лаги» 10.12)
            model.Pose.ShowMixed(model.Pose.Bank.Rig.Bake(clip, frame));
            model.ShowShapes(clip.Shapes.Select(s => (Shape: IndexOf(model.File.Shapes, s.Key), s.Value)).Where(s => s.Shape >= 0).ToList(), (float)frame / (clip.Frames - 1));
        }
        fields.Apply(id, clip, (float)frame / (clip.Frames - 1));
        if (inWorld(id) is { IsNull: false } own && own.HasComponent<Transform>())      // картинку каждый кадр ставит мир: двигать надо его объект
        {
            ClipMotion.Place(clip.Own, ref own.GetComponent<Transform>(), frame);
        }
        ClipMotion.Children(clip, id, frame, fields.Child, inWorld, movedChildren);
    }

    /// <summary>Вернуть объект таким, какой он в сцене.</summary>
    private void Restore(string id, BatchedModel? model)
    {
        if (model is not null)
        {
            model.Pose.Show(0);
            model.ShowShapes([], 0);
        }
        fields.Restore(id);
        putBack(id);
        foreach (var child in movedChildren) putBack(child);        // дети — такими, как в сцене
        movedChildren.Clear();
        holdPose("");
    }

    /// <summary>Какой объект сейчас показывает клип: его позу аниматор не трогает.</summary>
    public string Previewed => previewed?.Id ?? "";

    private static int IndexOf(IReadOnlyList<string> list, string name)
    {
        for (int i = 0; i < list.Count; i++)
            if (list[i] == name) return i;
        return -1;
    }

    private static Vector3 ToVector(ComponentReader c, string name)
    {
        var v = c.Vector(name, default);
        return new Vector3(v.X, v.Y, v.Z);
    }
}
