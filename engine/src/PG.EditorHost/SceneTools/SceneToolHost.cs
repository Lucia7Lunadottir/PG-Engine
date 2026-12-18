using System.Numerics;
using PG.Core;
using PG.Pages;
using PG.Rendering;
using PG.Rendering.Interface;
using Stride.Graphics;

namespace PG.EditorHost.SceneTools;

/// <summary>
/// Инструменты окна «Сцена» на стороне движка (её решение 16.12: всё, что рисуется поверх сцены, рисует движок, как Handles
/// в Unity). Сам хозяин об инструментах ничего не знает: у каждого свой класс (<see cref="ISceneTool"/>), здесь их список.
/// <para>
/// Редактор говорит, какой инструмент и у какого объекта (scene_tool), и шлёт мышь (tool_mouse). Движок отвечает:
/// tool_grab — что взяли («» — мимо ручек: редактор выбирает объекты сам), tool_change — что сделать с объектами.
/// Запись в сцену (с Ctrl+Z) делает редактор. Сообщения — docs/PROTOCOL.md.
/// </para>
/// </summary>
public sealed class SceneToolHost(SceneView view, Messages messages, Func<string?> folder, Profiler? profiler = null)
{
    /// <summary>Пометки поверх «Сцены», по порядку рисования: значки объектов, имя, потом ручки, рамка выбора, кубик, подсказка.</summary>
    private static readonly Marks.ISceneMark[] under =
    [
        new Marks.LightZoneMark(), new Marks.ProbesMark(),
        new Marks.WheelMark(), new Marks.SizedBoxMark("ReflectionProbe", "zones", "#9fd8f0", new(10, 5, 10)), new Marks.SizedBoxMark("Decal", "zones", "#f0a35a", new(2, 1, 2)), new Marks.FluidMark(), new Marks.AreaMark("VolumetricFog", "zones", "#b8c6e0", "☁"),
        new Marks.AreaMark("MusicZone", "sounds", "#b08ae0"), new Marks.AreaMark("ReverbZone", "sounds", "#6fb0d8"), new Marks.SoundMark(),
        new Marks.CrowdMark(), new Marks.RailMark("CameraPath", "cameras"), new Marks.RailMark("TerrainSpline", "splines"),
        new Marks.LightMark(), new Marks.CameraMark("Camera", "#d8cfe0"), new Marks.CameraMark("VirtualCamera", "#8bd5ca"), new Marks.NameMark(),
    ];
    private static readonly Marks.ISceneMark[] over = [new Marks.BandMark(), new Marks.ViewCubeMark(), new Marks.HintMark()];

    private Marks.MarkState marks = Marks.MarkState.None;
    private readonly Marks.ShapesMark shapes = new();           // фигуры инструментов редактора: кисти, линейка, кости
    /// <summary>Как близко к ручке надо попасть, в точках окна.</summary>
    private const float Grab = 10;

    /// <summary>Инструменты движка. Новый — класс с <see cref="ISceneTool"/> и строка здесь.</summary>
    private static readonly Dictionary<string, ISceneTool> tools = new ISceneTool[] { new MoveTool(), new RotateTool(), new ScaleTool() }.ToDictionary(t => t.Name);

    private readonly SceneLens lens = new();
    private ISceneTool? tool;

    /// <summary>Кисти движка (инструменты без ручек). Новая — класс с <see cref="Brushes.ISceneBrush"/> и строка здесь.</summary>
    private readonly Dictionary<string, Brushes.ISceneBrush> brushes = new Brushes.ISceneBrush[] { new Brushes.LandBrushTool(view), new Brushes.TreeBrushTool(view), new Brushes.TileBrushTool(view) }.ToDictionary(b => b.Name);
    private Brushes.ISceneBrush? brush;
    private bool painting;

    /// <summary>
    /// Мазок уходит редактору не на каждое движение мыши, а не чаще раза в SendEvery мс и только изменившимися полосами
    /// строк (её 16.12: «завис при рисовании, утечка памяти» — на каждое движение шли целые строки высот по ~6 МБ).
    /// </summary>
    private const int SendEvery = 50;
    private readonly System.Diagnostics.Stopwatch sent = System.Diagnostics.Stopwatch.StartNew();

    private void Flush()
    {
        if (brush?.Take() is { } change) messages.Send(new { type = "tool_change", tool = brush.Name, change, gesture });
        sent.Restart();
    }
    private string anchor = "";
    private bool shown;
    private float scale = 1;
    private ToolSnap snap = ToolSnap.None;
    private IToolDrag? drag;
    private int gesture;
    private UiRenderer? renderer;

    public SceneLens Lens => lens;

    /// <summary>Ручки сейчас: пусто, если инструмента нет, объекта нет или ручки спрятаны.</summary>
    public List<ScreenHandle> Handles()
    {
        if (tool is null || !shown || Place() is not { } place) return [];
        return tool.Handles(lens, place, snap, scale);
    }

    public void Listen(Commands to)
    {
        to.On("scene_tool", m => Use(new ComponentReader(m)));
        to.On("tool_mouse", m => Mouse(new ComponentReader(m)));
        to.On("scene_marks", m => marks = Marks.MarkState.Read(new ComponentReader(m)));
        to.On("scene_shapes", shapes.Read);
    }

    /// <summary>Какой инструмент, у какого объекта, оси и привязка, показаны ли ручки, во сколько раз картинка крупнее окна.</summary>
    public void Use(ComponentReader r)
    {
        tool = tools.GetValueOrDefault(r.Text("tool", ""));
        brush = brushes.GetValueOrDefault(r.Text("tool", ""));
        brush?.Use(r);
        if (brush is null) painting = false;
        anchor = r.Text("anchor", "");
        shown = r.Bool("shown", true);
        scale = Math.Max(.25f, r.Float("scale", 1));
        snap = new ToolSnap(r.Bool("snap", false), r.Bool("held", false), r.Float("step", .5f), r.Float("angle", 15), r.Float("scale_step", .1f), r.Text("space", "global"));
        if (tool is null) drag = null;
    }

    /// <summary>Кадр «Сцены»: камера для ручек.</summary>
    public void Look(ComponentReader request) => lens.Look(request);

    private void Mouse(ComponentReader r)
    {
        var at = new Vector2(r.Float("x", 0), r.Float("y", 0)) * scale;
        switch (r.Text("kind", ""))
        {
            case "down" when brush is not null:
                gesture++;
                painting = brush.Down(at, lens, r.Bool("additive", false));
                messages.Send(new { type = "tool_grab", handle = painting ? "brush" : "", gesture });
                if (painting)
                {
                    brush.Move(at, lens);
                    Flush();
                }
                break;
            case "move" when painting && brush is not null:
                long touch = profiler?.Start() ?? 0;
                brush.Move(at, lens);
                profiler?.End("brush/touch", touch);
                if (sent.ElapsedMilliseconds >= SendEvery)
                {
                    long pack = profiler?.Start() ?? 0;
                    Flush();
                    profiler?.End("brush/pack", pack);
                }
                break;
            case "down":
                Down(at);
                break;
            case "move" when drag is not null:
                if (drag.Change(lens, at) is { } change) messages.Send(new { type = "tool_change", tool = tool?.Name ?? "", change, gesture });
                break;
            case "up":
                drag = null;
                if (painting) Flush();                          // последний кусок мазка — сразу
                painting = false;
                break;
        }
    }

    private void Down(Vector2 at)
    {
        drag = null;
        var handle = HandleShapes.At(Handles(), at, Grab * scale);
        if (handle is not null && tool is not null && Place() is { } place)
        {
            gesture++;
            drag = tool.Begin(handle, at, lens, place, snap);
        }
        messages.Send(new { type = "tool_grab", handle = handle?.Name ?? "", gesture });
    }

    /// <summary>Где объект и куда смотрят оси: мира и самого объекта.</summary>
    private ToolPlace? Place()
    {
        if (anchor.Length == 0 || view.Find(anchor) is not { } entity) return null;
        var world = entity.Transform.WorldMatrix;
        var pivot = new Vector3(world.TranslationVector.X, world.TranslationVector.Y, world.TranslationVector.Z);
        Vector3 Axis(Stride.Core.Mathematics.Vector3 row, Vector3 usual)
        {
            var v = new Vector3(row.X, row.Y, row.Z);
            return v.LengthSquared() > 1e-12f ? Vector3.Normalize(v) : usual;
        }
        var own = new Dictionary<string, Vector3>
        {
            ["x"] = Axis(world.Right, Vector3.UnitX), ["y"] = Axis(world.Up, Vector3.UnitY), ["z"] = Axis(world.Backward, Vector3.UnitZ),
        };
        return new ToolPlace(pivot, ToolPlace.WorldAxes, own);
    }

    /// <summary>Нарисовать ручки поверх кадра «Сцены».</summary>
    public void Draw(GraphicsContext context, Texture target, GraphicsDevice device, Stride.Rendering.EffectSystem effects)
    {
        var screen = new Vector2(target.Width, target.Height);
        if (renderer is null)
        {
            renderer = new UiRenderer(device, effects, _ => null);
            renderer.UseFonts(new UiFonts(folder).Read);
        }
        var scene = new Marks.MarkScene(lens, view, marks, screen, scale, renderer);
        List<UiDraw> draws = [];
        foreach (var mark in under) mark.Paint(scene, draws);
        shapes.Paint(scene, draws);
        draws.AddRange(HandleDrawing.Of(Handles(), drag?.Handle.Name ?? "", scale, screen));
        foreach (var mark in over) mark.Paint(scene, draws);
        if (draws.Count == 0) return;
        renderer.Begin(target, 1);
        renderer.Add(draws);
        renderer.End(context, target);
    }
}
