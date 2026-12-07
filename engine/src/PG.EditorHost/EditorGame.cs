using System.Text.Json;
using PG.Core;
using PG.Rendering;
using PG.Rendering.Views;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Games;
using Stride.Graphics;
using Stride.Rendering.Compositing;

namespace PG.EditorHost;

/// <summary>Рисует сцену для редактора. Кадр — только по просьбе: в покое видеокарта свободна.</summary>
public sealed class EditorGame(Messages messages, FrameMemory memory) : Game
{
    private const int MaxSize = 4096;
    private readonly CameraComponent camera = new() { NearClipPlane = .1f, FarClipPlane = 3000f, UseCustomViewMatrix = true };
    private SceneView sceneView = null!;
    private EditorGrid grid = null!;
    private Texture? staging;
    private byte[] pixels = [];
    private long frameId;

    protected override void BeginRun()
    {
        base.BeginRun();
        IsFixedTimeStep = false;        // темп задаёт редактор
        TreatNotFocusedLikeMinimized = false;
        var scene = new Scene();
        SceneSystem.SceneInstance = new SceneInstance(Services, scene);
        SceneSystem.GraphicsCompositor = GraphicsCompositorHelper.CreateDefault(true);
        camera.Slot = SceneSystem.GraphicsCompositor.Cameras[0].ToSlotId();
        scene.Entities.Add(new Entity("Editor camera") { camera });

        grid = new EditorGrid(GraphicsDevice, scene);
        var materials = new Materials(GraphicsDevice);
        sceneView = new SceneView(scene,
        [
            new MeshView(new Primitives(GraphicsDevice), materials),
            new LightView(),
            new TerrainView(GraphicsDevice, materials),
            new SkyView(GraphicsDevice),
        ]);
        messages.Send(new { type = "ready", device = GraphicsDevice.Adapter.Description });
    }

    protected override void Update(GameTime time)
    {
        while (!Handle(messages.Take())) { }
        base.Update(time);
    }

    /// <summary>true — пора рисовать (или выходить).</summary>
    private bool Handle(JsonElement? message)
    {
        if (message is not { } m)
        {
            Exit();
            return true;
        }
        try
        {
            switch (m.GetProperty("type").GetString())
            {
                case "reset": sceneView.Clear(); sceneView.Apply(m.GetProperty("entities")); return false;
                case "change": sceneView.Apply(m.GetProperty("entities")); return false;
                case "frame": Aim(m); return true;
                default: return false;
            }
        }
        catch (Exception e) when (e is InvalidOperationException or KeyNotFoundException or FormatException)
        {
            Console.Error.WriteLine($"message failed: {e.Message}");
            return false;
        }
    }

    private void Aim(JsonElement m)
    {
        var c = new ComponentReader(m);
        int width = Math.Clamp((int)c.Float("width", 1280), 16, MaxSize), height = Math.Clamp((int)c.Float("height", 720), 16, MaxSize);
        var back = GraphicsDevice.Presenter.BackBuffer;
        if (back.Width != width || back.Height != height)
        {
            GraphicsDeviceManager.PreferredBackBufferWidth = width;
            GraphicsDeviceManager.PreferredBackBufferHeight = height;
            GraphicsDeviceManager.ApplyChanges();
        }
        frameId = (long)c.Float("id", 0);
        camera.VerticalFieldOfView = c.Float("fov", 60);
        Vector3 eye = ToVector(c, "eye"), target = ToVector(c, "target");
        camera.ViewMatrix = Matrix.LookAtRH(eye, target, Vector3.UnitY);
        grid.Follow(target, (eye - target).Length(), c.Bool("grid", true));
    }

    private static Vector3 ToVector(ComponentReader c, string name)
    {
        var v = c.Vector(name, default);
        return new Vector3(v.X, v.Y, v.Z);
    }

    protected override void EndDraw(bool present)
    {
        var back = GraphicsDevice.Presenter.BackBuffer;
        if (staging is null || staging.Width != back.Width || staging.Height != back.Height)
        {
            staging?.Dispose();
            staging = back.ToStaging();
            pixels = new byte[back.Width * back.Height * 4];
        }
        GraphicsContext.CommandList.Copy(back, staging);
        staging.GetData(GraphicsContext.CommandList, staging, pixels);
        memory.Write(pixels);
        messages.Send(new { type = "frame", id = frameId, width = back.Width, height = back.Height, format = back.Format.ToString() });
        base.EndDraw(present);
    }
}
