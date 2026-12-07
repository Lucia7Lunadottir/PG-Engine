using System.Text.Json;
using PG.Core;
using PG.Rendering;
using PG.Rendering.Views;
using Stride.Engine;
using Stride.Games;
using Stride.Graphics;
using Stride.Rendering.Compositing;
using Scene = Stride.Engine.Scene;

namespace PG.EditorHost;

/// <summary>Общее для редактора и игры: сцена, сообщения, передача картинки. Кадр — только по просьбе.</summary>
public abstract class HostGame(Messages messages, FrameMemory memory) : Stride.Engine.Game
{
    private const int MaxSize = 4096;
    private Texture? staging;
    private byte[] pixels = [];

    protected Messages Messages => messages;
    protected Scene Scene { get; private set; } = null!;
    protected SceneView SceneView { get; private set; } = null!;
    protected CameraComponent Camera { get; } = new() { NearClipPlane = .1f, FarClipPlane = 3000f, UseCustomViewMatrix = true };

    /// <summary>Редактор просит кадр: подготовить камеру и мир.</summary>
    protected abstract void Prepare(ComponentReader request);

    /// <summary>Сцена загружена целиком.</summary>
    protected virtual void SceneLoaded() { }

    protected override void BeginRun()
    {
        base.BeginRun();
        IsFixedTimeStep = false;        // темп задаёт редактор
        TreatNotFocusedLikeMinimized = false;
        Scene = new Scene();
        SceneSystem.SceneInstance = new SceneInstance(Services, Scene);
        SceneSystem.GraphicsCompositor = GraphicsCompositorHelper.CreateDefault(true);
        Camera.Slot = SceneSystem.GraphicsCompositor.Cameras[0].ToSlotId();
        Scene.Entities.Add(new Entity("Camera") { Camera });

        var materials = new Materials(GraphicsDevice);
        SceneView = new SceneView(Scene,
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
                case "reset":
                    SceneView.Clear();
                    SceneView.Apply(m.GetProperty("entities"));
                    SceneLoaded();
                    return false;
                case "change":
                    SceneView.Apply(m.GetProperty("entities"));
                    return false;
                case "frame":
                    Resize(new ComponentReader(m));
                    Prepare(new ComponentReader(m));
                    return true;
                default:
                    return false;
            }
        }
        catch (Exception e) when (e is InvalidOperationException or KeyNotFoundException or FormatException)
        {
            Console.Error.WriteLine($"message failed: {e.Message}");
            return false;
        }
    }

    private void Resize(ComponentReader request)
    {
        int width = Math.Clamp((int)request.Float("width", 1280), 16, MaxSize);
        int height = Math.Clamp((int)request.Float("height", 720), 16, MaxSize);
        var back = GraphicsDevice.Presenter.BackBuffer;
        if (back.Width == width && back.Height == height) return;
        GraphicsDeviceManager.PreferredBackBufferWidth = width;
        GraphicsDeviceManager.PreferredBackBufferHeight = height;
        GraphicsDeviceManager.ApplyChanges();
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
        messages.Send(new { type = "frame", width = back.Width, height = back.Height });
        base.EndDraw(present);
    }
}
