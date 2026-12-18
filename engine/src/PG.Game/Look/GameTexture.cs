namespace PG;

/// <summary>Картинка, которую сделал код: Texture2D (пиксели) или RenderTexture (снимок камеры). Как Texture в Unity.</summary>
public abstract class GameTexture : IDisposable
{
    protected GameTexture(int width, int height)
    {
        if (width <= 0 || height <= 0 || width > 8192 || height > 8192)
            throw new ArgumentOutOfRangeException(nameof(width), $"размер картинки {width}×{height}: можно от 1 до 8192");
        Width = width;
        Height = height;
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Ключ картинки для движка: его кладут туда, где обычно путь к файлу.</summary>
    public string Key { get; protected init; } = "";

    /// <summary>Как ссылка на картинку: годится везде, где принимают TextureLink.</summary>
    public TextureLink Link => new(Key);

    /// <summary>Картинка больше не нужна: движок её забудет.</summary>
    public void Dispose() => PG.Core.Meshes.RuntimeTextures.Remove(Key);
}
