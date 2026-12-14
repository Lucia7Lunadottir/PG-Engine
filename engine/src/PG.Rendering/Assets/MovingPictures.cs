using StbImageSharp;
using Stride.Graphics;

namespace PG.Rendering.Assets;

/// <summary>
/// Движущиеся картинки (GIF): каждый кадр — своя текстура. Кадр зовут «logo.gif#3», и его можно отдать в &lt;img src&gt;.
/// find — полный путь файла проекта; null — нет такого.
/// </summary>
public sealed class MovingPictures(GraphicsDevice device, Func<string, string?> find) : IDisposable
{
    private const int MostFrames = 600;                 // 20 с при 30 кадрах: дальше — память, а не заставка
    private const float LeastDelay = .02f;              // GIF с задержкой 0 браузеры тоже показывают как 0,1 с; 0,02 — самый быстрый честный

    /// <summary>Кадры и сколько секунд показывать каждый.</summary>
    public sealed record Film(Texture[] Frames, float[] Seconds)
    {
        public float Length => Seconds.Sum();

        /// <summary>Какой кадр в момент time (по кругу).</summary>
        public int At(float time)
        {
            time %= Math.Max(Length, LeastDelay);
            for (int i = 0; i < Seconds.Length; i++)
                if ((time -= Seconds[i]) < 0) return i;
            return Seconds.Length - 1;
        }
    }

    private readonly Dictionary<string, Film?> films = [];

    public static bool Moves(string name) => name.EndsWith(".gif", StringComparison.OrdinalIgnoreCase);

    /// <summary>Все кадры; null — не GIF или не читается.</summary>
    public Film? Get(string name)
    {
        if (!Moves(name)) return null;
        if (films.TryGetValue(name, out var known)) return known;
        Film? made = null;
        try
        {
            if (find(name) is { } path && PG.Core.GameFiles.Exists(path))
                made = Read(PG.Core.GameFiles.ReadAllBytes(path));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException or ArgumentException)
        {
            Console.Error.WriteLine($"[Warning] {name}: {e.Message}");
        }
        return films[name] = made;
    }

    /// <summary>«logo.gif#3» — третий кадр; иначе null: обычная картинка, её даёт AssetLibrary.</summary>
    public Texture? Picture(string name)
    {
        int cut = name.LastIndexOf('#');
        if (cut < 0 || !int.TryParse(name.AsSpan(cut + 1), out int frame) || Get(name[..cut]) is not { } film)
            return null;
        return film.Frames[Math.Clamp(frame, 0, film.Frames.Length - 1)];
    }

    private Film? Read(byte[] file)
    {
        var (frames, seconds) = (new List<Texture>(), new List<float>());
        using var stream = new MemoryStream(file);
        foreach (var frame in ImageResult.AnimatedGifFramesFromStream(stream, ColorComponents.RedGreenBlueAlpha).Take(MostFrames))
        {
            frames.Add(Texture.New2D(device, frame.Width, frame.Height, PixelFormat.R8G8B8A8_UNorm_SRgb, (byte[])frame.Data.Clone()));   // буфер у кадров общий
            seconds.Add(Math.Max(frame.DelayInMs / 1000f, LeastDelay));
        }
        return frames.Count == 0 ? null : new Film([.. frames], [.. seconds]);
    }

    public void Dispose()
    {
        foreach (var film in films.Values)
            foreach (var frame in film?.Frames ?? []) frame.Dispose();
        films.Clear();
    }
}
