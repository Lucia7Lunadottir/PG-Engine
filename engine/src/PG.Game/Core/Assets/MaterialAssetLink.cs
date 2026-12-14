namespace PG;

/// <summary>
/// Ассет материала — файл .pgmat, как Material в проекте Unity. Поле в скрипте: <c>public MaterialAssetLink Gold;</c> —
/// в «Свойствах» выбор материала; надеть: <c>self.MeshRenderer.SetMaterial(Gold);</c>.
/// Не путать с <see cref="MaterialLink"/> — это материал, который уже надет на объект в игре (<c>self.MeshRenderer.Material.Color</c>).
/// </summary>
[AssetFiles("pgmat")]
public readonly struct MaterialAssetLink(string path) : IAssetLink
{
    public string Path => path ?? "";

    public bool Exists => Path.Length > 0;

    public override string ToString() => Path;
}
