using System.Numerics;

namespace PG;

/// <summary>Префаб. В «Свойствах» — поле, куда перетаскивают файл .pgprefab. В коде: <c>Enemy.Instantiate(place)</c>.</summary>
[AssetFiles("pgprefab")]
public readonly struct PrefabLink(string path) : IAssetLink
{
    public string Path => path ?? "";

    /// <summary>Файл выбран.</summary>
    public bool Exists => Path.Length > 0;

    /// <summary>Поставить копию в мир. Появится в конце кадра; ссылкой можно пользоваться сразу, она оживёт вместе с копией.</summary>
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
