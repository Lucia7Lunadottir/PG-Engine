using PG.Core;
using PG.Core.Sky;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering.Colors;
using Stride.Rendering.Lights;

namespace PG.Rendering.Views;

/// <summary>Небо: плавный переход цветов или картинка (<see cref="SkyPicture"/>) и рассеянный свет от него. find — полный путь файла проекта.</summary>
public sealed class SkyView(GraphicsDevice device, ProbeLight light, FogView fog, AtmosphereSky atmosphere, SkyLayers layers, Func<string, string?> find) : IComponentView
{
    private BackgroundComponent? shown;
    private LightComponent? ambient;
    private float power = 1f;
    private Texture? picture;
    private (Vector3 Top, Vector3 Horizon, Vector3 Ground) colors;
    private float brightness;
    private bool listening;

    /// <summary>Во сколько раз рассеянный свет слабее самой картинки неба.</summary>
    public const float LightPower = .8f;
    private const int FaceSize = 128;
    private const int Remembered = 8;       // столько последних картинок неба: за смену дня и ночи их бывают тысячи
    private readonly List<((Vector3, Vector3, Vector3) Key, Texture Picture)> cache = [];

    public string Component => "Sky";

    public void Show(Entity entity, ComponentReader c)
    {
        var top = c.Color("TopColor", new(.25f, .5f, .9f)).ToStride();
        var horizon = c.Color("HorizonColor", new(.8f, .88f, .95f)).ToStride();
        var ground = c.Color("GroundColor", new(.4f, .4f, .4f)).ToStride();

        power = Math.Max(0f, c.Float("Intensity", 1f));
        System.Numerics.Vector3 Bright(Vector3 c)
        {
            var linear = new Color3(c.X, c.Y, c.Z).ToLinear();
            return new System.Numerics.Vector3(linear.R, linear.G, linear.B) * power;
        }
        bool atmospheric = c.Text("Type", "Gradient") == "Atmosphere";
        atmosphere.Wanted = atmospheric;
        atmosphere.Haze = Math.Clamp(c.Float("Haze", .3f), 0f, 1f);
        atmosphere.Ground = Bright(ground) / Math.Max(power, .0001f);
        var image = atmospheric ? null : SkyPicture.Of(c, find);
        layers.Stars = Math.Max(0f, c.Float("Stars", 1f));
        layers.Clouds.Coverage = atmospheric ? Math.Clamp(c.Float("Clouds", 0f), 0f, 1f) : 0f;      // облака — только у неба Atmosphere: им нужно солнце
        layers.Clouds.Wind = c.Float("Wind", 10f);
        layers.Clouds.SkyCube = atmospheric ? atmosphere.Cube(device) : null;
        layers.Clouds.SkyBrightness = power * 1.4f;          // как фон (brightness ниже)
        layers.Rotation = c.Float("Rotation", 0f);
        layers.Night = image is null ? DarkSky(Bright(top) / Math.Max(power, .0001f)) : 0f;     // у картинки свои звёзды
        if (image is null) light.ShowSky(Bright(top), Bright(horizon), Bright(ground));
        else light.ShowSky(image.Bands.Top * power, image.Bands.Horizon * power, image.Bands.Ground * power);       // свет — из самой картинки
        picture = atmospheric ? atmosphere.Cube(device) : image?.Cube(device);
        var bands = image?.Bands;
        var average = bands is { } b ? Gamma((b.Top + b.Horizon * 2 + b.Ground) / 4) : (top + horizon * 2 + ground) / 4;
        (colors, brightness) = ((top, horizon, ground), image is null ? power * 1.4f : power);
        entity.Add(shown = new BackgroundComponent());
        Fogged();
        if (!listening)
        {
            fog.Changed += Fogged;
            atmosphere.Changed += SunMoved;
        }
        listening = true;
        entity.Add(ambient = new LightComponent
        {
            Type = new LightAmbient { Color = new ColorRgbProvider(new Color3(average.X, average.Y, average.Z)) },
            Intensity = power * LightPower,
        });
        if (atmospheric) SunMoved();
    }

    /// <summary>Небо Atmosphere: солнце сдвинулось — рассеянный свет и общий свет окружения считаются заново из неба.</summary>
    private void SunMoved()
    {
        if (!atmosphere.Wanted) return;
        var bands = Atmosphere.Bands(atmosphere.Sun, atmosphere.Haze, atmosphere.Ground);
        layers.Night = Math.Clamp((.05f - atmosphere.Sun.Y) / .2f, 0f, 1f);       // звёзды проступают, когда солнце ушло за горизонт
        layers.Clouds.Light(atmosphere.Sun, atmosphere.Haze, bands);
        light.ShowSky(bands.Top * power, bands.Horizon * power, bands.Ground * power);
        var average = Gamma((bands.Top + bands.Horizon * 2 + bands.Ground) / 4);
        if (ambient?.Type is LightAmbient sky) sky.Color = new ColorRgbProvider(new Color3(average.X, average.Y, average.Z));
    }

    private void Fogged()
    {
        if (shown is null) return;
        if (fog.Sky is { } c) (shown.Texture, shown.Intensity) = (Picture((c, c, c)), 1);
        else (shown.Texture, shown.Intensity) = (picture ?? Picture(colors), brightness);
    }

    private Texture Picture((Vector3 Top, Vector3 Horizon, Vector3 Ground) key)
    {
        int at = cache.FindIndex(c => c.Key == key);
        var found = at >= 0 ? cache[at] : (key, Paint(key.Top, key.Horizon, key.Ground));
        if (at >= 0) cache.RemoveAt(at);
        cache.Add(found);           // последняя — самая нужная
        if (cache.Count > Remembered)
        {
            cache[0].Picture.Dispose();
            cache.RemoveAt(0);
        }
        return found.Item2;
    }

    private Texture Paint(Vector3 top, Vector3 horizon, Vector3 ground)
    {
        var faces = new DataBox[6];
        var pixels = new Color[6][];
        var handles = new System.Runtime.InteropServices.GCHandle[6];
        for (int face = 0; face < 6; face++)
        {
            pixels[face] = new Color[FaceSize * FaceSize];
            for (int y = 0; y < FaceSize; y++)
            for (int x = 0; x < FaceSize; x++)
                pixels[face][y * FaceSize + x] = At(Direction(face, x, y, FaceSize).Y, top, horizon, ground);
            handles[face] = System.Runtime.InteropServices.GCHandle.Alloc(pixels[face], System.Runtime.InteropServices.GCHandleType.Pinned);
            faces[face] = new DataBox(handles[face].AddrOfPinnedObject(), FaceSize * 4, FaceSize * FaceSize * 4);
        }
        try
        {
            return Texture.New(device, TextureDescription.NewCube(FaceSize, PixelFormat.R8G8B8A8_UNorm_SRgb, TextureFlags.ShaderResource), faces);
        }
        finally
        {
            foreach (var handle in handles) handle.Free();
        }
    }

    private static Color At(float height, Vector3 top, Vector3 horizon, Vector3 ground)
    {
        var c = height >= 0
            ? Vector3.Lerp(horizon, top, MathF.Pow(height, .55f))
            : Vector3.Lerp(horizon, ground, MathF.Min(1f, -height * 6f));
        return new Color(c.X, c.Y, c.Z, 1f);
    }

    /// <summary>Свет окружения считается в цвете экрана, как у градиента.</summary>
    /// <summary>Небо Gradient: звёзды видны, только если верх неба тёмный (ночной переход цветов), — дневное небо их скрывает.</summary>
    private static float DarkSky(System.Numerics.Vector3 top)
    {
        float brightness = top.X * .2126f + top.Y * .7152f + top.Z * .0722f;
        return Math.Clamp(1f - brightness * 20f, 0f, 1f);
    }

    private static Vector3 Gamma(System.Numerics.Vector3 linear) => new(MathF.Pow(linear.X, 1 / 2.2f), MathF.Pow(linear.Y, 1 / 2.2f), MathF.Pow(linear.Z, 1 / 2.2f));

    /// <summary>Куда смотрит точка (x, y) стороны face кубической текстуры: стороны +X, −X, +Y, −Y, +Z, −Z, как у видеокарты.</summary>
    public static System.Numerics.Vector3 Direction(int face, int x, int y, int size)
    {
        float u = (x + .5f) / size * 2 - 1, v = 1 - (y + .5f) / size * 2;
        return System.Numerics.Vector3.Normalize(face switch
        {
            0 => new System.Numerics.Vector3(1, v, -u), 1 => new System.Numerics.Vector3(-1, v, u),
            2 => new System.Numerics.Vector3(u, 1, -v), 3 => new System.Numerics.Vector3(u, -1, v),
            4 => new System.Numerics.Vector3(u, v, 1), _ => new System.Numerics.Vector3(-u, v, -1),
        });
    }
}
