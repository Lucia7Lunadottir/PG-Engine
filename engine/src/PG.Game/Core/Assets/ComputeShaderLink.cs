namespace PG;

/// <summary>Файл вычисления на видеокарте (.pgcompute). Поле в скрипте: <c>public ComputeShaderLink Simulate;</c> — в «Свойствах» выбор файла.</summary>
[AssetFiles("pgcompute")]
public readonly struct ComputeShaderLink(string path) : IAssetLink
{
    public string Path => path ?? "";

    public bool Exists => Path.Length > 0;

    public override string ToString() => Path;
}
