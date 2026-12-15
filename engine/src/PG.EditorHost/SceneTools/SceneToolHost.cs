using System.Numerics;
using PG.Core;
using PG.Pages;
using PG.Rendering;
using PG.Rendering.Interface;
using Stride.Graphics;

namespace PG.EditorHost.SceneTools;

/// <summary>
/// Инструменты окна «Сцена» на стороне движка (её решение 16.12: всё, что рисуется поверх сцены, рисует движок, как Handles
/// в Unity). Сейчас — ручки «Двигать» у объектов: движок их рисует, по ним ловит мышь и считает сдвиг.
/// <para>
/// Редактор говорит, какой инструмент и у какого объекта (scene_tool), и шлёт мышь (tool_mouse). Движок отвечает:
/// tool_grab — что взяли («» — мимо ручек: редактор выбирает объекты сам), tool_shift — на сколько сдвинуть в мире.
/// Запись в сцену (с Ctrl+Z) делает редактор. Сообщения — docs/PROTOCOL.md.
/// </para>
/// </summary>
public sealed class SceneToolHost(SceneView view, Messages messages)
{
    /// <summary>Как близко к ручке надо попасть, в точках окна.</summary>
    private const float Grab = 10;

    private readonly SceneLens lens = new();
    private string tool = "";
    private string anchor = "";
    private bool shown;
    private float scale = 1;
    private ToolSnap snap = ToolSnap.None;
    private MoveDrag? drag;
    private int gesture;
    private UiRenderer? renderer;

    public SceneLens Lens => lens;

    /// <summary>Ручки сейчас: пусто, если инструмента нет, объекта нет или ручки спрятаны.</summary>
    public List<ScreenHandle> Handles()
    {
        if (tool != "move" || !shown || Place() is not { } place) return [];
        return MoveHandles.Build(lens, place.Pivot, place.Axes, scale);
    }

    public void Listen(Commands to)
    {
        to.On("scene_tool", m => Use(new ComponentReader(m)));
        to.On("tool_mouse", m => Mouse(new ComponentReader(m)));
    }

    /// <summary>Какой инструмент, у какого объекта, оси и привязка, показаны ли ручки, во сколько раз картинка крупнее окна.</summary>
    public void Use(ComponentReader r)
    {
        tool = r.Text("tool", "");
        anchor = r.Text("anchor", "");
        shown = r.Bool("shown", true);
        scale = Math.Max(.25f, r.Float("scale", 1));
        snap = new ToolSnap(r.Bool("snap", false), r.Bool("held", false), r.Float("step", .5f), r.Text("space", "global"));
        if (tool != "move") drag = null;
    }

    /// <summary>Кадр «Сцены»: камера для ручек.</summary>
    public void Look(ComponentReader request) => lens.Look(request);

    private void Mouse(ComponentReader r)
    {
        var at = new Vector2(r.Float("x", 0), r.Float("y", 0)) * scale;
        switch (r.Text("kind", ""))
        {
            case "down":
                Down(at);
                break;
            case "move" when drag is not null:
                if (drag.Shift(lens, at) is { } shift) messages.Send(new { type = "tool_shift", shift = new[] { shift.X, shift.Y, shift.Z }, gesture });
                break;
            case "up":
                drag = null;
                break;
        }
    }

    private void Down(Vector2 at)
    {
        drag = null;
        var handle = MoveHandles.At(Handles(), at, Grab * scale);
        if (handle is not null && handle.Name != "free" && Place() is { } place)
        {
            gesture++;
            drag = new MoveDrag(handle, at, place.Pivot, place.Axes, MoveHandles.Length(lens, place.Pivot), snap);
        }
        messages.Send(new { type = "tool_grab", handle = handle?.Name ?? "", gesture });
    }

    /// <summary>Где объект и куда смотрят оси ручек: мира или самого объекта (local).</summary>
    private (Vector3 Pivot, Dictionary<string, Vector3> Axes)? Place()
    {
        if (anchor.Length == 0 || view.Find(anchor) is not { } entity) return null;
        var world = entity.Transform.WorldMatrix;
        var pivot = new Vector3(world.TranslationVector.X, world.TranslationVector.Y, world.TranslationVector.Z);
        if (snap.Space != "local") return (pivot, new() { ["x"] = Vector3.UnitX, ["y"] = Vector3.UnitY, ["z"] = Vector3.UnitZ });
        Vector3 Axis(Stride.Core.Mathematics.Vector3 row)
        {
            var v = new Vector3(row.X, row.Y, row.Z);
            return v.LengthSquared() > 1e-12f ? Vector3.Normalize(v) : Vector3.UnitX;
        }
        return (pivot, new() { ["x"] = Axis(world.Right), ["y"] = Axis(world.Up), ["z"] = Axis(world.Backward) });
    }

    /// <summary>Нарисовать ручки поверх кадра «Сцены».</summary>
    public void Draw(GraphicsContext context, Texture target, GraphicsDevice device, Stride.Rendering.EffectSystem effects)
    {
        var handles = Handles();
        if (handles.Count == 0) return;
        renderer ??= new UiRenderer(device, effects, _ => null);
        renderer.Begin(target, 1);
        renderer.Add(HandleDrawing.Of(handles, drag?.Handle.Name ?? "", scale, new Vector2(target.Width, target.Height)));
        renderer.End(context, target);
    }
}
