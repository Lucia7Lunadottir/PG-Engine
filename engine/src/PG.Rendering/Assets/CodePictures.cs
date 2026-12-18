using PG.Core.Meshes;
using Stride.Graphics;

namespace PG.Rendering.Assets;

/// <summary>
/// Картинки из кода игры (Texture2D) на видеокарте. Одна текстура на картинку навсегда — материал держит её же,
/// а пиксели обновляются раз в кадр, если код позвал Apply.
/// </summary>
public sealed class CodePictures(GraphicsDevice device) : IDisposable
{
    /// <summary>Текстура и какую версию пикселей она уже показывает.</summary>
    private sealed class Shown(Texture texture, RuntimePicture picture)
    {
        public Texture Texture { get; } = texture;
        public RuntimePicture Picture { get; } = picture;
        public int Version = -1;
    }

    private readonly Dictionary<string, Shown> shown = [];

    /// <summary>Картинки камер (RenderTexture): их рисует сцена, а не пиксели из кода.</summary>
    public Func<string, Texture?> Cameras { get; set; } = static _ => null;

    /// <summary>Текстура картинки по ключу; null — такой картинки нет.</summary>
    public Texture? Picture(string key)
    {
        if (shown.TryGetValue(key, out var known)) return known.Texture;
        if (RuntimeTextures.Camera(key) is not null) return Cameras(key);
        if (RuntimeTextures.Get(key) is not { } picture) return null;
        var texture = Texture.New2D(device, picture.Width, picture.Height, PixelFormat.R8G8B8A8_UNorm_SRgb, usage: GraphicsResourceUsage.Default);
        shown[key] = new Shown(texture, picture);
        return texture;
    }

    /// <summary>Перед кадром: отправить пиксели, поменявшиеся с прошлого раза; забыть картинки, которых больше нет.</summary>
    public void Upload(CommandList commands)
    {
        if (shown.Count == 0) return;
        List<string>? gone = null;
        foreach (var (key, one) in shown)
        {
            if (RuntimeTextures.Get(key) != one.Picture)
            {
                (gone ??= []).Add(key);
                continue;
            }
            lock (one.Picture)
            {
                if (one.Picture.Version == one.Version) continue;
                one.Texture.SetData(commands, one.Picture.Pixels);
                one.Version = one.Picture.Version;
            }
        }
        foreach (var key in gone ?? [])
        {
            shown.Remove(key, out var old);
            old!.Texture.Dispose();
        }
    }

    public void Dispose()
    {
        foreach (var one in shown.Values) one.Texture.Dispose();
        shown.Clear();
    }
}
