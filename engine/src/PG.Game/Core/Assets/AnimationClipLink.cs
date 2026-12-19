namespace PG;

/// <summary>
/// Клип анимации: файл .anim, .pganim или клип внутри модели (<c>Model.glb#Run</c>). Поле: <c>public AnimationClipLink Run;</c> —
/// в «Свойствах» выбор файла. Так клипы лежат у состояний «Аниматора».
/// </summary>
[AssetFiles("anim", "pganim", "glb", "gltf")]
public readonly struct AnimationClipLink(string path) : IAssetLink
{
    public string Path => path ?? "";

    public bool Exists => Path.Length > 0;

    public override string ToString() => Path;
}
