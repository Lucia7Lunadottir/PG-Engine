using PG.Core;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering.Colors;
using Stride.Rendering.Lights;

namespace PG.Rendering.Views;

/// <summary>Небо: плавный переход цветов и рассеянный свет от него.</summary>
public sealed class SkyView(GraphicsDevice device, ProbeLight light, FogView fog) : IComponentView
{
    private BackgroundComponent? shown;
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

        float power = Math.Max(0f, c.Float("Intensity", 1f));
        System.Numerics.Vector3 Bright(Vector3 c)
        {
            var linear = new Color3(c.X, c.Y, c.Z).ToLinear();
            return new System.Numerics.Vector3(linear.R, linear.G, linear.B) * power;
        }
        light.ShowSky(Bright(top), Bright(horizon), Bright(ground));
        var average = (top + horizon * 2 + ground) / 4;
        (colors, brightness) = ((top, horizon, ground), power * 1.4f);
        entity.Add(shown = new BackgroundComponent());
        Fogged();
        if (!listening) fog.Changed += Fogged;
        listening = true;
        entity.Add(new LightComponent
        {
            Type = new LightAmbient { Color = new ColorRgbProvider(new Color3(average.X, average.Y, average.Z)) },
            Intensity = power * LightPower,
        });
    }

    /// <summary>Туман закрывает небо: вдали он густой до конца, поэтому небо — просто его цвет.</summary>
    private void Fogged()
    {
        if (shown is null) return;
        if (fog.Sky is { } c) (shown.Texture, shown.Intensity) = (Picture((c, c, c)), 1);
        else (shown.Texture, shown.Intensity) = (Picture(colors), brightness);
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
                pixels[face][y * FaceSize + x] = At(Direction(face, x, y).Y, top, horizon, ground);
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

    private static Vector3 Direction(int face, int x, int y)
    {
        float u = (x + .5f) / FaceSize * 2 - 1, v = 1 - (y + .5f) / FaceSize * 2;
        return Vector3.Normalize(face switch
        {
            0 => new Vector3(1, v, -u), 1 => new Vector3(-1, v, u),
            2 => new Vector3(u, 1, -v), 3 => new Vector3(u, -1, v),
            4 => new Vector3(u, v, 1), _ => new Vector3(-u, v, -1),
        });
    }
}
