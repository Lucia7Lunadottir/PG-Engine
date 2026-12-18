using System.Text.Json;
using PG.Core;
using Stride.Graphics;

namespace PG.Rendering.Assets;

/// <summary>
/// Настройки картинки, как Texture Import Settings (её 14.12): хранятся в её паспорте .meta («import»), правятся в «Свойствах»,
/// когда картинка выделена в «Проекте». Поля для «Свойств» описаны в PG.Game/Core/Assets/TextureImport.cs.
/// </summary>
public sealed record TextureSettings
{
    /// <summary>Default — цвет; NormalMap — данные (карта нормалей, без поправки цвета); UI — интерфейс, без уменьшенных копий.</summary>
    public string Type { get; init; } = "Default";

    /// <summary>Больше этого по стороне не бывает: крупная картинка грузится уменьшенной копией (телефону 4K не нужен).</summary>
    public int MaxSize { get; init; } = 8192;

    /// <summary>Smooth — сглаженная; Pixel — по пикселям, для пиксель-арта.</summary>
    public string Filter { get; init; } = "Smooth";

    /// <summary>Repeat — плиткой по кругу (земля, стены); Clamp — край тянется (небо, интерфейс); Mirror — плиткой с отражением.</summary>
    public string Wrap { get; init; } = "Repeat";

    /// <summary>Спрайты, вырезанные из картинки в «Редакторе спрайтов», по именам.</summary>
    public IReadOnlyDictionary<string, SpriteSlice> Sprites { get; init; } = new Dictionary<string, SpriteSlice>();

    public bool Linear => Type == "NormalMap";

    public bool Mipmaps => Type != "UI";

    public TextureFilter Filtering => Filter == "Pixel" ? TextureFilter.Point : TextureFilter.Linear;

    public TextureAddressMode Address => Wrap switch
    {
        "Clamp" => TextureAddressMode.Clamp,
        "Mirror" => TextureAddressMode.Mirror,
        _ => TextureAddressMode.Wrap,
    };

    public static TextureSettings Read(JsonElement values)
    {
        var c = new ComponentReader(values);
        int size = int.TryParse(c.Text("MaxSize", "8192"), out var parsed) ? parsed : 8192;
        return new TextureSettings
        {
            Type = c.Text("Type", "Default"),
            MaxSize = Math.Clamp(size, 32, 8192),
            Filter = c.Text("Filter", "Smooth"),
            Wrap = c.Text("Wrap", "Repeat"),
            Sprites = SpriteSlice.ReadAll(c),
        };
    }
}
