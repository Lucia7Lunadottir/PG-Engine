using System.Collections.Concurrent;
using System.Numerics;

namespace PG;

/// <summary>Рендерер объектов. Мир о том, как он устроен, ничего не знает.</summary>
public interface IRenderControl
{
    void Set(string id, string field, Vector3 value);

    void SetMaterial(string id, string material);

    /// <summary>Меш из кода (MeshData): объект рисует его вместо готовой формы или модели.</summary>
    void SetMesh(string id, PG.Core.Meshes.RuntimeMesh mesh);

    /// <summary>Поле компонента сцены: «Light», «Intensity». kind — что это: number, color или bool.</summary>
    void SetField(string id, string component, string field, Vector3 value, string kind);

    /// <summary>Текстовое поле компонента сцены: «SpriteRenderer», «Sprite» — путь к картинке.</summary>
    void SetText(string id, string component, string field, string value);

    /// <summary>Картинка материала объекта из кода: путь к файлу или ключ Texture2D.</summary>
    void SetTexture(string id, string texture);

    /// <summary>Пиксели файла картинки проекта; null — нет такого или не читается.</summary>
    PG.Core.Meshes.RuntimePicture? LoadPicture(string file);
}

/// <summary>
/// Материал объекта из кода: первая правка даёт объекту личную копию материала,
/// остальные, кто носит тот же материал, не меняются. Шейдер не пересобирается: видеокарте уходят только новые числа.
/// <code>
/// Renderer.Set(Lamp, "Color", new Vector3(1, .2f, .2f));      // цвет — от 0 до 1
/// Renderer.Set(Lamp, "EmissionPower", 4);
/// Renderer.Set(Lamp, "Values.Speed", 2);                       // число из Shader Graph (узел с этим именем)
/// Renderer.SetMaterial(Lamp, Red);                            // public MaterialAssetLink Red; — выбран в «Свойствах»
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

    /// <summary>Цвет: <c>Renderer.Set(lamp, "Color", Color.red)</c>. Прозрачность цвета не используется: для неё поле Opacity.</summary>
    public static void Set(ObjectLink who, string field, Color value) => Send(who, field, value.RGB);

    /// <summary>Картинка на объекте вместо картинки материала (Texture в материале). Объект получает личную копию материала.</summary>
    public static void SetTexture(ObjectLink who, GameTexture texture) => Control?.SetTexture(who.Id, texture.Key);

    /// <summary>Картинка из файла на объекте: <c>Renderer.SetTexture(obj, Photo)</c>, где <c>public TextureLink Photo;</c>.</summary>
    public static void SetTexture(ObjectLink who, TextureLink texture) => Control?.SetTexture(who.Id, texture.Path);

    /// <summary>Надеть другой материал. Личные правки, сделанные раньше, при этом пропадают.</summary>
    public static void SetMaterial(ObjectLink who, MaterialAssetLink material) => Control?.SetMaterial(who.Id, material.Path);

    private static void Send(ObjectLink who, string field, Vector3 value)
    {
        if (!Fields.Contains(field) && !(field.StartsWith("Values.", StringComparison.Ordinal) && field.Length > 7))
            throw new ArgumentException($"у материала нет поля «{field}»: можно {string.Join(", ", Fields)} или Values.<имя из Shader Graph>", nameof(field));
        Control?.Set(who.Id, field, value);
    }
}

/// <summary>MeshRenderer объекта: <c>self.MeshRenderer</c>.</summary>
/// <remarks>Класс, а не структура: иначе <c>self.MeshRenderer.Material.Color = …</c> правил бы временную копию и не компилировался.</remarks>
public sealed class MeshRendererLink
{
    private static readonly ConcurrentDictionary<string, MeshRendererLink> known = new();
    private readonly ObjectLink owner;

    private MeshRendererLink(ObjectLink owner) => (this.owner, Material) = (owner, new MaterialLink(owner));

    /// <summary>Один на объект: каждый кадр новых не появляется, мусора нет.</summary>
    internal static MeshRendererLink Of(ObjectLink owner) => owner.Id is { Length: > 0 } id ? known.GetOrAdd(id, _ => new MeshRendererLink(new ObjectLink(id))) : new MeshRendererLink(owner);

    /// <summary>Материал объекта. Первая правка даёт объекту личную копию.</summary>
    public MaterialLink Material { get; }

    /// <summary>Надеть другой материал (ассет .pgmat): <c>self.MeshRenderer.SetMaterial(Gold);</c>. Личные правки при этом пропадают.</summary>
    public void SetMaterial(MaterialAssetLink material) => Renderer.SetMaterial(owner, material);

    /// <summary>Картинка из кода на объекте: <c>self.MeshRenderer.SetTexture(map);</c> (Texture2D или RenderTexture).</summary>
    public void SetTexture(GameTexture texture) => Renderer.SetTexture(owner, texture);

    /// <summary>Картинка из файла на объекте.</summary>
    public void SetTexture(TextureLink texture) => Renderer.SetTexture(owner, texture);

    /// <summary>
    /// Меш из кода: <c>self.MeshRenderer.SetMesh(mesh);</c>. Объект рисует его вместо готовой формы или модели; у объекта без
    /// MeshRenderer он появится. Поправила вершины — зови снова. Ошибку в данных (номер вершины за краем) назовёт сразу.
    /// </summary>
    public void SetMesh(MeshData mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        World.Current?.Renderer?.SetMesh(owner.Id, mesh.Build());
    }
}

/// <summary>
/// Личный материал объекта: <c>self.MeshRenderer.Material</c>. Поля только записываются: прочитать нельзя,
/// потому что системы идут в нескольких потоках, а сам материал живёт у рендерера.
/// </summary>
public sealed class MaterialLink
{
    private readonly ObjectLink owner;

    internal MaterialLink(ObjectLink owner) => this.owner = owner;

    /// <summary>Цвет: <c>Color.red</c>, <c>Color.Lerp(a, b, t)</c> или три числа от 0 до 1.</summary>
    public Color Color { set => Renderer.Set(owner, "Color", value.RGB); }

    /// <summary>Цвет свечения, от 0 до 1. Светится, если EmissionPower больше нуля.</summary>
    public Color Emission { set => Renderer.Set(owner, "Emission", value.RGB); }

    public float EmissionPower { set => Renderer.Set(owner, "EmissionPower", value); }

    public float Metallic { set => Renderer.Set(owner, "Metallic", value); }

    public float Roughness { set => Renderer.Set(owner, "Roughness", value); }

    /// <summary>Непрозрачность, от 0 до 1. Непрозрачный материал станет прозрачным.</summary>
    public float Opacity { set => Renderer.Set(owner, "Opacity", value); }

    /// <summary>Число из Shader Graph: узел Float с этим именем.</summary>
    public void Set(string name, float value) => Renderer.Set(owner, "Values." + name, value);

    /// <summary>Цвет или вектор из Shader Graph: узел Color или Vector3 с этим именем.</summary>
    public void Set(string name, Vector3 value) => Renderer.Set(owner, "Values." + name, value);

    public void Set(string name, Color value) => Renderer.Set(owner, "Values." + name, value.RGB);
}
