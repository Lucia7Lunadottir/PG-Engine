using PG.Core;
using PG.Rendering;
using PG.Rendering.Animation;
using Stride.Core.Mathematics;

namespace PG.EditorHost;

/// <summary>Вкладка «Сцена»: камера редактора и сетка, игра стоит.</summary>
public sealed class EditorGame(Messages messages, FrameMemory memory) : HostGame(messages, memory)
{
    private readonly System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
    private NavPreview? walkable;
    private EditorGrid? grid;
    private SelectionOutline? outline;
    private ColliderPreview? colliders;
    private RigPreview? rigs;
    private string[] selected = [];

    protected override void Listen(Commands to)
    {
        to.On("select", m => Select(m.GetProperty("ids").EnumerateArray().Select(i => i.GetString() ?? "")));
        to.On("preview", m => Preview(new ComponentReader(m)));
        to.On("timeline", m => Timelines.Show(m));
    }

    private void Select(IEnumerable<string> ids)
    {
        selected = ids.ToArray();
        outline?.Select(selected);
    }

    private (string Id, BatchedModel? Model)? previewed;

    private FieldAnimation? fields;

    private FieldAnimation Fields => fields ??= new FieldAnimation(SceneView, Assets.Materials.Animated, null);

    private Timeline.TimelinePreview? timelines;

    private Timeline.TimelinePreview Timelines => timelines ??= new Timeline.TimelinePreview(SceneView, Assets, Fields);

    protected override void SceneChanged(IEnumerable<string> ids)
    {
        foreach (var id in ids) Fields.Forget(id);
        walkable?.Changed(watch.Elapsed.TotalSeconds);
    }

    /// <summary>Показать объект в какой-то момент анимации.</summary>
    private void Preview(ComponentReader request)
    {
        var id = request.Text("id", "");
        if (previewed is { } old && old.Id != id) Restore(old.Id, old.Model);
        previewed = null;
        if (SceneView.Find(id) is not { } entity) return;
        var model = entity.Get<BatchedModel>();
        if (Assets.Clip(request.Text("clip", "")) is not { } clip)
        {
            Restore(id, model);
            return;
        }
        previewed = (id, model);
        int frame = (int)MathF.Round(Math.Clamp(request.Float("time", 0) / clip.Length, 0, 1) * (clip.Frames - 1));
        if (model is not null)
        {
            model.Pose.Bank.Preview(clip, frame);
            model.Pose.Show(PoseBank.PreviewFrame);
            model.ShowShapes(clip.Shapes.Select(s => (Shape: IndexOf(model.File.Shapes, s.Key), s.Value)).Where(s => s.Shape >= 0).ToList(), (float)frame / (clip.Frames - 1));
        }
        Fields.Apply(id, clip, (float)frame / (clip.Frames - 1));
        if (clip.Own.Positions is { } p) entity.Transform.Position = p[frame].ToStride();
        if (clip.Own.Rotations is { } r) entity.Transform.Rotation = r[frame].ToStride();
        if (clip.Own.Scales is { } s) entity.Transform.Scale = s[frame].ToStride();
    }

    /// <summary>Вернуть объект таким, какой он в сцене.</summary>
    private void Restore(string id, BatchedModel? model)
    {
        if (model is not null)
        {
            model.Pose.Show(0);
            model.ShowShapes([], 0);
        }
        Fields.Restore(id);
        SceneView.PlaceBack(id);
    }

    private static int IndexOf(IReadOnlyList<string> list, string name)
    {
        for (int i = 0; i < list.Count; i++)
            if (list[i] == name) return i;
        return -1;
    }

    protected override void Prepare(ComponentReader request)
    {
        Vector3 eye = ToVector(request, "eye"), target = ToVector(request, "target");
        Camera.VerticalFieldOfView = request.Float("fov", 60);
        Camera.ViewMatrix = Matrix.LookAtRH(eye, target, Vector3.UnitY);
        if (outline is null)
        {
            outline = new SelectionOutline(GraphicsDevice);
            outline.Select(selected);
        }
        outline.Update(SceneView, request.Bool("outline", true));
        colliders ??= new ColliderPreview(GraphicsDevice, Scene, SceneView);
        colliders.Update(selected, request.Bool("colliders", true));
        rigs ??= new RigPreview(GraphicsDevice, Scene, SceneView);
        rigs.Update(selected, request.Bool("colliders", true));
        if (walkable is null)
        {
            walkable = new NavPreview(GraphicsDevice, Scene, SceneView, Assets.Materials);
            walkable.Changed(watch.Elapsed.TotalSeconds);
        }
        if (walkable.Step(watch.Elapsed.TotalSeconds, request.Bool("navigation", true))) Messages.Send(new { type = "again" });
        grid ??= new EditorGrid(GraphicsDevice, Scene);
        grid.Follow(target, (eye - target).Length(), request.Bool("grid", true));
    }

    private static Vector3 ToVector(ComponentReader c, string name)
    {
        var v = c.Vector(name, default);
        return new Vector3(v.X, v.Y, v.Z);
    }
}
