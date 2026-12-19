using System.Numerics;
using System.Text.Json;

namespace PG;

/// <summary>Префаб. В «Свойствах» — поле, куда перетаскивают файл .pgprefab. В коде: <c>Enemy.Instantiate(place)</c>.</summary>
[AssetFiles("pgprefab")]
public readonly struct PrefabLink(string path) : IAssetLink
{
    public string Path => path ?? "";

    /// <summary>Файл выбран.</summary>
    public bool Exists => Path.Length > 0;

    /// <summary>Поставить копию в мир. Появится в конце кадра; ссылкой можно пользоваться сразу, она оживёт вместе с копией.</summary>
    /// <summary>Имя файла без папки и .pgprefab: «Prefabs/Cards/Window.pgprefab» → «Window».</summary>
    public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);

    /// <summary>Есть ли у главного объекта префаба такой компонент. Копию не создаёт.</summary>
    public bool Has(string component) => Root(component) is not null;

    /// <summary>Текст из поля компонента главного объекта, как в «Свойствах» префаба. Нет — пусто. Копию не создаёт.</summary>
    public string Text(string component, string field) =>
        Root(component) is { } values && values.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";

    /// <summary>Список префабов из поля компонента главного объекта (<c>public PrefabLink[] Parts;</c>). Копию не создаёт.</summary>
    public PrefabLink[] Prefabs(string component, string field)
    {
        if (Root(component) is not { } values || !values.TryGetProperty(field, out var list) || list.ValueKind != JsonValueKind.Array) return [];
        return [.. list.EnumerateArray().Select(PathOf).Where(path => path.Length > 0).Select(path => new PrefabLink(path))];
    }

    /// <summary>Элемент списка в сцене: {"Value": "путь"} (так пишут «Свойства») или просто строка.</summary>
    private static string PathOf(JsonElement item) => item.ValueKind switch
    {
        JsonValueKind.String => item.GetString()!,
        JsonValueKind.Object when item.TryGetProperty("Value", out var value) && value.ValueKind == JsonValueKind.String => value.GetString()!,
        _ => "",
    };

    /// <summary>Компонент главного объекта из файла префаба (файл читается один раз за игру).</summary>
    private JsonElement? Root(string component)
    {
        if (!Exists || World.Current?.Data.Read(Path) is not { ValueKind: JsonValueKind.Object } prefab) return null;
        var root = new PG.Core.ComponentReader(prefab).Text("root", "");
        return prefab.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Object && items.TryGetProperty(root, out var record)
            && record.TryGetProperty("components", out var components) && components.ValueKind == JsonValueKind.Object
            && components.TryGetProperty(component, out var values) && values.ValueKind == JsonValueKind.Object ? values : null;
    }

    public ObjectLink Instantiate(Vector3 position) => Instantiate(position, null, default);

    public ObjectLink Instantiate(Vector3 position, Quaternion rotation) => Instantiate(position, rotation, default);

    /// <param name="position">Где.</param>
    /// <param name="rotation">Куда повёрнут; null — как в префабе.</param>
    /// <param name="velocity">С какой скоростью летит: пуля, граната. Нужен RigidBody.</param>
    public ObjectLink Instantiate(Vector3 position, Quaternion? rotation, Vector3 velocity)
    {
        if (!Exists || World.Current is not { } world) return default;
        var id = world.Copies.Take(path);
        world.Spawn(new SpawnOrder(id, path, position, rotation, velocity));
        return new ObjectLink(id, world.Copies.LifeOf(id));
    }
}

/// <summary>Просьба поставить копию префаба.</summary>
public readonly record struct SpawnOrder(string Id, string Prefab, Vector3 Position, Quaternion? Rotation, Vector3 Velocity);
