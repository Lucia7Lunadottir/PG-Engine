using System.Text.Json;
using PG.Core;
using PG.Rendering;
using PG.Rendering.Assets;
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
    protected AssetLibrary Assets { get; private set; } = null!;
    protected SceneView SceneView { get; private set; } = null!;
    protected CameraComponent Camera { get; } = new() { NearClipPlane = .1f, FarClipPlane = 3000f, UseCustomViewMatrix = true };

    /// <summary>Редактор просит кадр: подготовить камеру и мир.</summary>
    protected abstract void Prepare(ComponentReader request);

    /// <summary>Сцена загружена целиком.</summary>
    protected virtual void SceneLoaded() { }

    /// <summary>В редакторе изменили объекты.</summary>
    protected virtual void SceneChanged(IEnumerable<string> ids) { }

    protected override void BeginRun()
    {
        base.BeginRun();
        new ShaderSources(EffectSystem).AddBuiltIn();
        IsFixedTimeStep = false;        // темп задаёт редактор
        TreatNotFocusedLikeMinimized = false;
        Scene = new Scene();
        SceneSystem.SceneInstance = new SceneInstance(Services, Scene);
        Scene.Entities.Add(new Entity("Camera") { Camera });

        var materials = new Materials(GraphicsDevice);
        Assets = new AssetLibrary(GraphicsDevice, materials);
        Assets.ModelLoaded += (name, model) => messages.Send(new
        {
            type = "model", name,
            min = new[] { model.Min.X, model.Min.Y, model.Min.Z },
            max = new[] { model.Max.X, model.Max.Y, model.Max.Z },
        });
        SceneView = new SceneView(Scene,
        [
            new MeshView(new Primitives(GraphicsDevice), Assets),
            new LightView(GraphicsDevice),
            new TerrainView(GraphicsDevice, materials),
            new SkyView(GraphicsDevice),
        ]);
        SetupDrawing();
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
                    if (m.TryGetProperty("project", out var project) && project.GetString() is { } folder) Assets.Open(folder);
                    EditMaterials(m);
                    UseActions(m);
                    SceneView.Apply(m.GetProperty("entities"));
                    SceneLoaded();
                    return false;
                case "change":
                    SceneView.Apply(m.GetProperty("entities"));
                    SceneChanged(m.GetProperty("entities").EnumerateObject().Select(e => e.Name));
                    return false;
                case "materials":
                    EditMaterials(m);
                    SceneView.Refresh("MeshRenderer");
                    return false;
                case "actions":
                    UseActions(m);
                    return false;
                case "input":
                    InputChanged(m);
                    return false;
                case "refresh":
                    if (Assets.Refresh()) SceneView.Refresh("MeshRenderer");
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

    private void UseActions(JsonElement message)
    {
        if (message.TryGetProperty("actions", out var actions)) ActionsChanged(actions.Clone());
    }

    /// <summary>Изменились действия на вкладке «Управление».</summary>
    protected virtual void ActionsChanged(JsonElement actions) { }

    /// <summary>Клавиатура и мышь из окна редактора.</summary>
    protected virtual void InputChanged(JsonElement state) { }

    private void EditMaterials(JsonElement message)
    {
        if (message.TryGetProperty("materials", out var all))
            foreach (var material in all.EnumerateObject()) Assets.Edit(material.Name, material.Value);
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

    /// <summary>Собрать всё, что превращает сцену в картинку: камеру, свет, эффекты.</summary>
    private void SetupDrawing()
    {
        var compositor = SceneSystem.GraphicsCompositor = GraphicsCompositorHelper.CreateDefault(true);
        var forward = (ForwardRenderer)compositor.SingleView;
        forward.LightShafts = new Stride.Rendering.Images.LightShafts();
        Camera.Slot = compositor.Cameras[0].ToSlotId();
        SceneView.UseWorldViews(
        [
            new FogView((Stride.Rendering.Images.PostProcessingEffects)forward.PostEffects),
            new PostProcessingView(forward),
            new LampShadowLimit(Scene),
        ]);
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
