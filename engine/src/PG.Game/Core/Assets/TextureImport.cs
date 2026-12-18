namespace PG;

/// <summary>
/// Настройки картинки в «Свойствах», как Texture Import Settings (её 14.12): видны, когда картинка выделена в «Проекте»,
/// хранятся в её паспорте .meta («import»). Движок читает их в PG.Rendering/Assets/TextureSettings.cs.
/// </summary>
public struct TextureImport
{
    [Choice("Default", "NormalMap", "UI")]
    [Tooltip("Default — цвет; NormalMap — карта нормалей (данные, без поправки цвета); UI — интерфейс, без уменьшенных копий")]
    public string Type;

    [Choice("256", "512", "1024", "2048", "4096", "8192")]
    [Default("8192")]
    [Tooltip("больше этого по стороне не будет: крупная картинка грузится уменьшенной (телефону и шлему 4K не нужен)")]
    public string MaxSize;

    [Choice("Smooth", "Pixel")]
    [Tooltip("Smooth — сглаженная; Pixel — по пикселям, для пиксель-арта")]
    public string Filter;

    [Choice("Repeat", "Clamp", "Mirror")]
    [Tooltip("Repeat — плиткой по кругу (земля, стены); Clamp — край тянется (небо, интерфейс); Mirror — плиткой с отражением")]
    public string Wrap;

    /// <summary>Спрайты, вырезанные из картинки в «Редакторе спрайтов» (окно на C#: PG.Editor/Sprites).</summary>
    [HideInInspector]
    public SpriteSliceRow[] Sprites;
}
