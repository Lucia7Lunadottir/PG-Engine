namespace PG;

/// <summary>
/// Модель (.glb, .gltf) или префаб (.pgprefab) — в одном поле. У префаба берётся его MeshRenderer: модель и материалы.
/// Так выбирают дерево у Trees (Kinds → Model): что перетащили, то и сажается.
/// </summary>
[AssetFiles("glb", "gltf", "pgprefab")]
public readonly struct ModelOrPrefabLink(string path) : IAssetLink
{
    public string Path => path ?? "";

    public bool Exists => Path.Length > 0;

    /// <summary>Это префаб, а не модель.</summary>
    public bool IsPrefab => Path.EndsWith(".pgprefab", StringComparison.OrdinalIgnoreCase);

    public override string ToString() => Path;
}
