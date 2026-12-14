namespace PG;

/// <summary>
/// Граф VFX — файл .pgvfx, как VisualEffectAsset. Поле в скрипте: <c>public VfxLink Sparks;</c> — в «Свойствах» выбор графа.
/// </summary>
[AssetFiles("pgvfx")]
public readonly struct VfxLink(string path) : IAssetLink
{
    public string Path => path ?? "";

    public bool Exists => Path.Length > 0;

    public override string ToString() => Path;
}
