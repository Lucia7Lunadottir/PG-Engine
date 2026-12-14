namespace PG;

/// <summary>
/// Модель — файл glb или gltf (FBX и OBJ при переносе в проект становятся glb). Поле в скрипте: <c>public ModelLink Body;</c> — в «Свойствах» выбор модели.
/// </summary>
[AssetFiles("glb", "gltf")]
public readonly struct ModelLink(string path) : IAssetLink
{
    public string Path => path ?? "";

    public bool Exists => Path.Length > 0;

    public override string ToString() => Path;
}
