using System.Diagnostics;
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
        LookThroughCamera();
    }

    private static void Place(Entity shown, in Transform t)
    {
        shown.Transform.Position = new Vector3(t.Position.X, t.Position.Y, t.Position.Z);
        shown.Transform.Rotation = new Quaternion(t.Rotation.X, t.Rotation.Y, t.Rotation.Z, t.Rotation.W);
        shown.Transform.Scale = new Vector3(t.Scale.X, t.Scale.Y, t.Scale.Z);
    }

    private void LookThroughCamera()
    {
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
