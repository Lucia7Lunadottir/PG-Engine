using System.Diagnostics;
using PG.Cameras;
using PG.Core;
using Stride.Core.Mathematics;
using Entity = Stride.Engine.Entity;

namespace PG.EditorHost;

/// <summary>Вкладка «Игра»: работают системы, смотрим из камеры сцены.</summary>
public sealed class PlayGame(Messages messages, FrameMemory memory, GameCode code) : HostGame(messages, memory)
{
    private const float LongestStep = .1f;      // после зависания мир не прыгает далеко вперёд
    private readonly Stopwatch clock = new();
    private World? world;
    private string? cameraId;
    private CameraDirector? director;

    protected override void SceneLoaded()
    {
        world?.Dispose();
        world = new World(code);
        world.Failed += (system, e) => Messages.Send(new { type = "error", text = $"{system}: {e.Message}\n{UserLines(e)}" });
        world.Load(SceneView.Records);
        FindCamera();
        if (cameraId is null) Messages.Send(new { type = "error", key = "play.no_camera" });
        clock.Restart();
    }

    protected override void SceneChanged(IEnumerable<string> ids)
    {
        foreach (var id in ids)
            world?.Put(id, SceneView.Records.IsActive(id) ? SceneView.Records.All.GetValueOrDefault(id) : null);
        FindCamera();
    }

    private void FindCamera()
    {
        var records = SceneView.Records;
        director ??= new CameraDirector(PlaceOf);
        director.Use(records.All.Where(e => records.IsActive(e.Key) && e.Value.Components.ContainsKey("VirtualCamera"))
            .Select(e => VirtualCamera.Read(e.Key, new ComponentReader(e.Value.Components["VirtualCamera"]))));
        cameraId = records.All.Keys.FirstOrDefault(id => records.IsActive(id) && records.All[id].Components.ContainsKey("Camera"));
    }

    protected override void Prepare(ComponentReader request)
    {
        if (world is null) return;
        float delta = Math.Min((float)clock.Elapsed.TotalSeconds, LongestStep);
        clock.Restart();
        world.Step(delta);
        foreach (var (id, entity) in world.Entities())
            if (SceneView.Find(id) is { } shown) Place(shown, entity.GetComponent<Transform>());
        LookThroughCamera(delta);
    }

    private static void Place(Entity shown, in Transform t)
    {
        shown.Transform.Position = new Vector3(t.Position.X, t.Position.Y, t.Position.Z);
        shown.Transform.Rotation = new Quaternion(t.Rotation.X, t.Rotation.Y, t.Rotation.Z, t.Rotation.W);
        shown.Transform.Scale = new Vector3(t.Scale.X, t.Scale.Y, t.Scale.Z);
    }

    private Place? PlaceOf(string id)
    {
        if (SceneView.Find(id) is not { Scene: not null } entity) return null;
        entity.Transform.UpdateWorldMatrix();
        entity.Transform.WorldMatrix.Decompose(out _, out Quaternion q, out var p);
        return new Place(new(p.X, p.Y, p.Z), new(q.X, q.Y, q.Z, q.W));
    }

    private void Look(in CameraPose pose)
    {
        Camera.VerticalFieldOfView = pose.FieldOfView;
        var rotation = new Quaternion(pose.Rotation.X, pose.Rotation.Y, pose.Rotation.Z, pose.Rotation.W);
        Camera.ViewMatrix = Matrix.Invert(Matrix.RotationQuaternion(rotation) * Matrix.Translation(pose.Position.X, pose.Position.Y, pose.Position.Z));
    }

    private void LookThroughCamera(float delta)
    {
        if (director?.Step(delta) is { } pose)
        {
            Look(pose);
            return;
        }
        if (cameraId is null || SceneView.Find(cameraId) is not { } entity)
        {
            Camera.ViewMatrix = Matrix.LookAtRH(new Vector3(6, 5, 9), Vector3.UnitY, Vector3.UnitY);
            return;
        }
        var values = new ComponentReader(SceneView.Records.All[cameraId].Components["Camera"]);
        Camera.VerticalFieldOfView = Math.Clamp(values.Float("FieldOfView", 60), 1, 179);
        Camera.NearClipPlane = Math.Max(.001f, values.Float("Near", .1f));
        Camera.FarClipPlane = Math.Max(Camera.NearClipPlane + 1, values.Float("Far", 500));
        entity.Transform.UpdateWorldMatrix();
        entity.Transform.WorldMatrix.Decompose(out _, out Quaternion rotation, out var position);
        Camera.ViewMatrix = Matrix.Invert(Matrix.RotationQuaternion(rotation) * Matrix.Translation(position));
    }

    /// <summary>Из всей трассы — только строки из файлов игры.</summary>
    private static string UserLines(Exception e) =>
        string.Join('\n', (e.ToString().Split('\n')).Where(line => line.Contains(".cs:line") && !line.Contains("PG.Generated")).Take(3).Select(l => l.Trim()));

    protected override void Destroy()
    {
        world?.Dispose();
        base.Destroy();
    }
}
