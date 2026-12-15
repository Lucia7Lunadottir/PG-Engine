using System.Numerics;

namespace PG.EditorHost.SceneTools;

/// <summary>
/// Где стоят ручки: точка объекта и оси — мира (World) и самого объекта (Own). Какие оси брать, решает инструмент:
/// «Двигать» и «Повернуть» — по режиму (мира или объекта), «Растянуть» — всегда свои.
/// </summary>
public sealed record ToolPlace(Vector3 Pivot, IReadOnlyDictionary<string, Vector3> World, IReadOnlyDictionary<string, Vector3> Own)
{
    public static readonly IReadOnlyDictionary<string, Vector3> WorldAxes = new Dictionary<string, Vector3>
    {
        ["x"] = Vector3.UnitX, ["y"] = Vector3.UnitY, ["z"] = Vector3.UnitZ,
    };

    /// <summary>Оси по режиму: local — объекта, global и grid — мира.</summary>
    public IReadOnlyDictionary<string, Vector3> In(string space) => space == "local" ? Own : World;
}

/// <summary>
/// Инструмент окна «Сцена» на стороне движка, как EditorTool в Unity: какие у него ручки и что значит «потянули».
/// Новый инструмент — класс с этим интерфейсом и строка в <see cref="SceneToolHost"/> (список tools).
/// </summary>
public interface ISceneTool
{
    /// <summary>Имя, как у инструмента редактора: move, rotate, scale.</summary>
    string Name { get; }

    /// <summary>Ручки вокруг объекта на экране. scale — во сколько раз точка картинки меньше точки окна.</summary>
    List<ScreenHandle> Handles(SceneLens lens, ToolPlace place, ToolSnap snap, float scale);

    /// <summary>Начали тянуть ручку в точке at. null — эту ручку тянет не движок (крестик «Двигать» — редактор).</summary>
    IToolDrag? Begin(ScreenHandle handle, Vector2 at, SceneLens lens, ToolPlace place, ToolSnap snap);
}

/// <summary>Одно перетаскивание ручки: что взяли и что получилось, когда мышь в точке now (от начала жеста).</summary>
public interface IToolDrag
{
    ScreenHandle Handle { get; }

    /// <summary>Что сделать с объектами — редактор запишет в сцену: {shift}, {axis, angle} или {factor}. null — ничего.</summary>
    Dictionary<string, object>? Change(SceneLens lens, Vector2 now);
}
