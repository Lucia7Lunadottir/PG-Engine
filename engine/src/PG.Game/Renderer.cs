using System.Numerics;

namespace PG;

/// <summary>Рендерер объектов. Мир о том, как он устроен, ничего не знает.</summary>
public interface IRenderControl
{
    void Set(string id, string field, Vector3 value);

    void SetMaterial(string id, string material);
}

/// <summary>
/// Материал объекта из кода, как <c>renderer.material</c> в Unity: первая правка даёт объекту личную копию материала,
/// остальные, кто носит тот же материал, не меняются. Шейдер не пересобирается: видеокарте уходят только новые числа.
/// <code>
/// Renderer.Set(Lamp, "Color", new Vector3(1, .2f, .2f));      // цвет — от 0 до 1
/// Renderer.Set(Lamp, "EmissionPower", 4);
/// Renderer.Set(Lamp, "Values.Speed", 2);                       // число из Shader Graph (узел с этим именем)
/// Renderer.SetMaterial(Lamp, "Materials/Red.pgmat");
/// </code>
/// Звать можно из любой системы и любого потока: правки применятся в этом же кадре, перед рисованием.
/// </summary>
public static class Renderer
{
    /// <summary>Что из полей материала меняется на ходу. Ещё — «Values.Имя»: числа и цвета Shader Graph.</summary>
    public static readonly IReadOnlyList<string> Fields = ["Color", "Metallic", "Roughness", "Emission", "EmissionPower", "Opacity"];

    private static IRenderControl? Control => World.Current?.Renderer;

    /// <summary>Число: Metallic, Roughness, EmissionPower, Opacity или число графа.</summary>
    public static void Set(ObjectLink who, string field, float value) => Send(who, field, new Vector3(value));

    /// <summary>Цвет (Color, Emission) или вектор графа. Цвет — от 0 до 1.</summary>
    public static void Set(ObjectLink who, string field, Vector3 value) => Send(who, field, value);

    /// <summary>Надеть другой материал. Личные правки, сделанные раньше, при этом пропадают, как в Unity.</summary>
    public static void SetMaterial(ObjectLink who, string material) => Control?.SetMaterial(who.Id, material ?? "");

    private static void Send(ObjectLink who, string field, Vector3 value)
    {
        if (!Fields.Contains(field) && !(field.StartsWith("Values.", StringComparison.Ordinal) && field.Length > 7))
            throw new ArgumentException($"у материала нет поля «{field}»: можно {string.Join(", ", Fields)} или Values.<имя из Shader Graph>", nameof(field));
        Control?.Set(who.Id, field, value);
    }
}
